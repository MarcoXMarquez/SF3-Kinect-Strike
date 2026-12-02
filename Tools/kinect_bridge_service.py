"""
KINECT STRIKE 2D - Embedded Headless Azure Kinect Bridge Service
Servicio ligero sin ventana GUI pensado para ejecutarse automáticamente en segundo plano
desde el ejecutable de Unity (`Assets/StreamingAssets/KinectBridge/KinectBridge.exe`).

Características clave:
- Reutiliza exactamente el mismo pipeline estabilizado + clasificador ML de 7 poses +
  telemetría cinemática 3D (`pelvis_x`, `pelvis_y`, `torso_lean_x`) que `test_live_kinect_classifier.py`.
- Watchdog de PID padre (`--parent-pid`): si el ejecutable de Unity se cierra o crashea,
  este servicio detiene el Kinect y finaliza automáticamente en <0.5 s (cero procesos fantasma).
- Si no hay un Azure Kinect DK físico conectado (y no se pasa `--mock`), sale limpiamente con
  código 2 para que el juego continúe con teclado sin consumir recursos en segundo plano.
"""

from __future__ import annotations

import argparse
import collections
import ctypes
import json
import os
import signal
import socket
import sys
import threading
import time
from typing import Optional

import numpy as np

if sys.platform == "win32":
    try:
        if sys.stdout is not None:
            sys.stdout.reconfigure(encoding="utf-8")
        if sys.stderr is not None:
            sys.stderr.reconfigure(encoding="utf-8")
    except Exception:
        pass


def get_bundle_dir() -> str:
    """Retorna la carpeta base donde viven el ejecutable (PyInstaller) o los scripts (Tools/)."""
    if getattr(sys, "frozen", False):
        return os.path.dirname(os.path.abspath(sys.executable))
    return os.path.dirname(os.path.abspath(__file__))


BUNDLE_DIR = get_bundle_dir()
if BUNDLE_DIR not in sys.path:
    sys.path.insert(0, BUNDLE_DIR)

# Priorizar DLLs nativas empaquetadas junto a KinectBridge.exe para portabilidad en otras PCs
if os.path.isfile(os.path.join(BUNDLE_DIR, "k4a.dll")):
    os.environ["AZURE_KINECT_SDK_BIN"] = BUNDLE_DIR
if os.path.isfile(os.path.join(BUNDLE_DIR, "k4abt.dll")):
    os.environ["AZURE_KINECT_BODY_SDK_BIN"] = BUNDLE_DIR

from kinect_stabilizer import (  # noqa: E402
    AsyncKinectWorker,
    ConfiguredBodyTracker,
    FloorPlaneEstimator,
    JointFilterChain,
    JointFilterConfig,
    PersistentBodySelector,
    StabilizedFrameSnapshot,
    ToFEnvironmentChecker,
    configure_multi_camera_sync,
    preload_kinect_Runtime_dlls,
)
from gesture_feature_extractor import (  # noqa: E402
    ACTION_ID_TO_NAME,
    ACTION_NAME_TO_ID,
    FEATURE_NAMES,
    detect_crouch_attack_override,
    extract_clip_features,
    validate_posture_biomechanics,
)

HAS_PYKINECT = False
try:
    import pykinect_azure as pykinect

    HAS_PYKINECT = True
except ImportError:
    pykinect = None
    HAS_PYKINECT = False


class _Logger:
    """Logger simple compatible con --noconsole (escribe a archivo opcional + stdout si existe)."""

    def __init__(self, log_path: Optional[str]):
        self._fp = None
        if log_path:
            try:
                os.makedirs(os.path.dirname(os.path.abspath(log_path)), exist_ok=True)
                self._fp = open(log_path, "w", encoding="utf-8", buffering=1)
            except Exception:
                self._fp = None

    def info(self, msg: str) -> None:
        line = f"[{time.strftime('%H:%M:%S')}] {msg}"
        if self._fp is not None:
            try:
                self._fp.write(line + "\n")
            except Exception:
                pass
        if sys.stdout is not None:
            try:
                print(line, flush=True)
            except Exception:
                pass

    def close(self) -> None:
        if self._fp is not None:
            try:
                self._fp.close()
            except Exception:
                pass
            self._fp = None


def is_process_alive(pid: int) -> bool:
    """Verifica de forma nativa en Windows si el proceso padre (Unity) sigue vivo."""
    if pid <= 0:
        return True
    if sys.platform == "win32":
        SYNCHRONIZE = 0x00100000
        PROCESS_QUERY_LIMITED_INFORMATION = 0x1000
        STILL_ACTIVE = 259
        kernel32 = ctypes.windll.kernel32
        handle = kernel32.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, False, int(pid))
        if not handle:
            # Si OpenProcess devuelve 0, el proceso ya no existe (o acceso denegado; revisar GetLastError)
            err = ctypes.get_last_error()
            return err == 5  # ERROR_ACCESS_DENIED => proceso existe pero protegido
        try:
            exit_code = ctypes.c_ulong(0)
            if kernel32.GetExitCodeProcess(handle, ctypes.byref(exit_code)):
                return exit_code.value == STILL_ACTIVE
            return False
        finally:
            kernel32.CloseHandle(handle)
    try:
        os.kill(pid, 0)
        return True
    except OSError:
        return False


class _HeadlessMockSensor:
    """Simulador mínimo solo para pruebas explícitas con --mock."""

    def __init__(self):
        self.base = np.zeros((32, 3), dtype=np.float32)
        self.base[0] = [0.0, 0.05, 2.20]
        self.base[1] = [0.0, -0.12, 2.19]
        self.base[2] = [0.0, -0.28, 2.18]
        self.base[3] = [0.0, -0.44, 2.18]
        self.base[26] = [0.0, -0.58, 2.16]
        self.base[5] = [-0.18, -0.38, 2.18]
        self.base[6] = [-0.24, -0.12, 2.12]
        self.base[7] = [-0.18, -0.24, 1.98]
        self.base[8] = [-0.16, -0.26, 1.92]
        self.base[12] = [0.18, -0.38, 2.18]
        self.base[13] = [0.24, -0.12, 2.12]
        self.base[14] = [0.18, -0.22, 2.02]
        self.base[15] = [0.16, -0.24, 1.96]
        self.base[18] = [-0.10, 0.05, 2.20]
        self.base[19] = [-0.12, 0.44, 2.20]
        self.base[20] = [-0.13, 0.82, 2.22]
        self.base[21] = [-0.13, 0.88, 2.12]
        self.base[22] = [0.10, 0.05, 2.20]
        self.base[23] = [0.12, 0.44, 2.20]
        self.base[24] = [0.13, 0.82, 2.22]
        self.base[25] = [0.13, 0.88, 2.12]

    def get_frame(self) -> np.ndarray:
        frame = self.base.copy()
        frame[:, 1] += np.sin(time.time() * 2.0) * 0.003
        return frame


class _NumpyRandomForest:
    """Evaluador puro en NumPy para RandomForestClassifier exportado a .npz (exacto vs sklearn)."""

    def __init__(self, npz_path: str):
        data = np.load(npz_path)
        self.classes_ = data["classes"]
        self._children_left = data["children_left"]      # (n_trees, max_nodes) int32
        self._children_right = data["children_right"]    # (n_trees, max_nodes) int32
        self._feature = data["feature"]                  # (n_trees, max_nodes) int32
        self._threshold = data["threshold"]              # (n_trees, max_nodes) float64
        self._probs = data["leaf_probs"]                 # (n_trees, max_nodes, n_classes) float32
        self._tree_idx = np.arange(self._children_left.shape[0], dtype=np.int32)

    def predict_proba(self, x_2d: np.ndarray) -> np.ndarray:
        x = np.asarray(x_2d[0], dtype=np.float32)
        nodes = np.zeros(self._tree_idx.shape[0], dtype=np.int32)
        while True:
            left = self._children_left[self._tree_idx, nodes]
            active = left != -1
            if not np.any(active):
                break
            ti = self._tree_idx[active]
            ni = nodes[active]
            feat_idx = self._feature[ti, ni]
            thresh = self._threshold[ti, ni]
            go_left = x[feat_idx] <= thresh
            nodes[active] = np.where(go_left, left[active], self._children_right[ti, ni])
        mean_probs = self._probs[self._tree_idx, nodes].mean(axis=0, dtype=np.float64)
        return mean_probs.astype(np.float32)[np.newaxis, :]


def _load_classifier(model_path: str):
    if model_path.lower().endswith(".npz"):
        return _NumpyRandomForest(model_path)
    import joblib
    return joblib.load(model_path)


def main() -> int:
    default_npz = os.path.join(BUNDLE_DIR, "gesture_forest.npz")
    default_joblib = os.path.join(BUNDLE_DIR, "gesture_classifier.joblib")
    default_model = default_npz if os.path.isfile(default_npz) else default_joblib

    parser = argparse.ArgumentParser(description="KINECT STRIKE 2D - Embedded Kinect Bridge")
    parser.add_argument("--unity-ip", type=str, default="127.0.0.1")
    parser.add_argument("--unity-port", type=int, default=5005)
    parser.add_argument("--parent-pid", type=int, default=0,
                        help="PID del proceso Unity padre; si muere, el servicio se auto-cierra.")
    parser.add_argument("--model", type=str, default=default_model)
    parser.add_argument("--confirm-ticks", type=int, default=2)
    parser.add_argument("--warmup-time", type=float, default=0.6)
    parser.add_argument("--min-conf", type=float, default=0.48)
    parser.add_argument("--backend", type=str, choices=["auto", "directml", "cuda", "tensorrt", "cpu"], default="auto")
    parser.add_argument("--gpu-id", type=int, default=None)
    parser.add_argument("--dnn-model", type=str, choices=["lite", "default"], default="lite")
    parser.add_argument("--filter", type=str, choices=["one_euro", "holt", "none"], default="one_euro")
    parser.add_argument("--median-window", type=int, default=5)
    parser.add_argument("--enable-floor", action="store_true", default=False)
    parser.add_argument("--sync-mode", type=str, choices=["standalone", "master", "subordinate"], default="standalone")
    parser.add_argument("--subordinate-index", type=int, default=1)
    parser.add_argument("--mock", action="store_true", default=False,
                        help="Solo para pruebas: permite simular sin Azure Kinect físico.")
    parser.add_argument("--max-seconds", type=float, default=0.0)
    parser.add_argument("--log-file", type=str, default=os.path.join(BUNDLE_DIR, "bridge.log"))
    args = parser.parse_args()

    log = _Logger(args.log_file if args.log_file else None)
    stop_event = threading.Event()

    def _handle_signal(_signum, _frame):
        stop_event.set()

    for sig in (signal.SIGINT, signal.SIGTERM):
        try:
            signal.signal(sig, _handle_signal)
        except Exception:
            pass

    log.info(f"Iniciando KinectBridge (bundle={BUNDLE_DIR}, parent_pid={args.parent_pid}, port={args.unity_port})")

    if not os.path.isfile(args.model):
        log.info(f"ERROR: Modelo ML no encontrado en {args.model}")
        log.close()
        return 1

    try:
        model = _load_classifier(args.model)
        model_classes = model.classes_
        log.info(f"Modelo ML cargado ({os.path.basename(args.model)}, {len(model_classes)} clases): {[ACTION_ID_TO_NAME[c] for c in model_classes]}")
    except Exception as ex:
        log.info(f"ERROR cargando modelo ML: {ex}")
        log.close()
        return 1

    # Pre-cargar librerías nativas desde el bundle (o SDK instalado) + guardia GPU
    sdk_paths, gpu_report = preload_kinect_Runtime_dlls(
        project_root=BUNDLE_DIR,
        model_variant=args.dnn_model,
    )
    log.info(
        f"GPU seleccionada: DXGI #{gpu_report.selected_dxgi_id} -> "
        f"{gpu_report.selected_name} ({gpu_report.selected_vram_mb} MB)"
    )

    device = None
    configured_tracker = None
    use_mock = bool(args.mock)
    mock_sensor = _HeadlessMockSensor() if use_mock else None

    if not use_mock:
        if not HAS_PYKINECT:
            log.info("ERROR: pykinect_azure no disponible en este entorno.")
            log.close()
            return 2

        try:
            pykinect.initialize_libraries(
                module_k4a_path=sdk_paths.k4a_dll,
                module_k4abt_path=sdk_paths.k4abt_dll,
                track_body=True,
            )

            # Verificar conteo de dispositivos antes de start_device (pykinect usa VERIFY -> sys.exit(1))
            installed_count = 0
            try:
                installed_count = int(pykinect.Device.device_get_installed_count())
            except BaseException:
                installed_count = 0

            if installed_count <= 0:
                log.info("No se detectó ningún Azure Kinect DK conectado por USB 3.0. Modo teclado activo.")
                log.close()
                return 2

            device_config = pykinect.default_configuration
            device_config.color_resolution = pykinect.K4A_COLOR_RESOLUTION_OFF
            device_config.depth_mode = pykinect.K4A_DEPTH_MODE_NFOV_UNBINNED
            device_config.camera_fps = pykinect.K4A_FRAMES_PER_SECOND_30
            configure_multi_camera_sync(
                device_config,
                role=args.sync_mode,
                subordinate_index=args.subordinate_index,
            )

            device = pykinect.start_device(config=device_config)
            calibration = getattr(device, "calibration", None) or pykinect.Device.calibration

            configured_tracker = ConfiguredBodyTracker(
                pykinect_module=pykinect,
                calibration=calibration,
                gpu_report=gpu_report,
                sdk_paths=sdk_paths,
                requested_backend=args.backend,
                explicit_gpu_id=args.gpu_id,
                sdk_temporal_smoothing=0.0,
            )
            bi = configured_tracker.backend_info
            log.info(
                f"Azure Kinect activo en [{bi.backend_name}] GPU #{bi.gpu_device_id} "
                f"({bi.gpu_adapter_name}) | ONNX: {os.path.basename(bi.model_path)}"
            )
        except BaseException as ex:
            log.info(f"Sin Azure Kinect físico disponible ({type(ex).__name__}: {ex}). Saliendo para modo teclado.")
            if device is not None:
                try:
                    device.close()
                except Exception:
                    pass
            log.close()
            return 2

    stream_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)

    filter_cfg = JointFilterConfig(
        enable_confidence_gate=True,
        enable_median=(args.median_window >= 3),
        median_window=max(3, args.median_window),
        conditional_median=True,
        outlier_jump_threshold_m=0.35,
        smoother=args.filter,
        one_euro_min_cutoff=1.35,
        one_euro_beta=2.2,
        one_euro_d_cutoff=1.0,
    )
    filter_chain = JointFilterChain(filter_cfg)
    body_selector = PersistentBodySelector(min_z_m=0.50, max_z_m=3.50)
    floor_estimator = FloorPlaneEstimator()
    env_checker = ToFEnvironmentChecker()

    warmup_duration = max(0.2, float(args.warmup_time))
    confirm_ticks_required = max(1, int(args.confirm_ticks))
    attack_poses = {"punch_left", "punch_right", "kick_left", "kick_right"}
    apply_batch_filter_in_extractor = (args.filter == "none")

    state_lock = threading.Lock()
    shared_state = {
        "rolling_buffer": collections.deque(maxlen=12),
        "last_ml_time": 0.0,
        "last_stream_time": 0.0,
        "pred_action": "idle",
        "pred_conf": 1.0,
        "body_detected_since": 0.0,
        "is_calibrating": True,
        "candidate_action": "idle",
        "candidate_ticks": 0,
        "confirmed_action": "idle",
        "is_crouching": False,
        "trigger_id": 0,
    }

    def on_worker_snapshot(snap: StabilizedFrameSnapshot) -> None:
        now = snap.wall_timestamp
        with state_lock:
            rb = shared_state["rolling_buffer"]
            if snap.has_body and snap.joints_xyz_m is not None:
                if shared_state["body_detected_since"] <= 0.0:
                    shared_state["body_detected_since"] = now
                    rb.clear()
                rb.append(snap.joints_xyz_m.copy())
                shared_state["is_calibrating"] = (
                    now - shared_state["body_detected_since"]
                ) < warmup_duration
            else:
                shared_state["body_detected_since"] = 0.0
                shared_state["is_calibrating"] = True
                rb.clear()
                shared_state["pred_action"] = "idle"
                shared_state["pred_conf"] = 1.0
                shared_state["candidate_action"] = "idle"
                shared_state["candidate_ticks"] = 0
                shared_state["confirmed_action"] = "idle"
                shared_state["is_crouching"] = False

            if (
                snap.has_body
                and len(rb) >= 4
                and (now - shared_state["last_ml_time"]) > 0.050
            ):
                try:
                    buf_arr = np.array(rb, dtype=np.float32)
                    feats = extract_clip_features(
                        buf_arr,
                        fps=30.0,
                        apply_filter=apply_batch_filter_in_extractor,
                    )
                    feat_vec = np.array(
                        [[feats[fn] for fn in FEATURE_NAMES]], dtype=np.float32
                    )
                    raw_probs = model.predict_proba(feat_vec)[0]
                    raw_top_idx = int(np.argmax(raw_probs))
                    raw_class_id = model_classes[raw_top_idx]
                    raw_action = ACTION_ID_TO_NAME.get(raw_class_id, "idle")
                    raw_conf = float(raw_probs[raw_top_idx])

                    if shared_state["is_calibrating"]:
                        shared_state["pred_action"] = "idle"
                        shared_state["pred_conf"] = 1.0
                        shared_state["candidate_action"] = "idle"
                        shared_state["candidate_ticks"] = 0
                        shared_state["confirmed_action"] = "idle"
                        shared_state["is_crouching"] = False
                    else:
                        is_valid = validate_posture_biomechanics(raw_action, feats)
                        if raw_action != "idle" and (
                            raw_conf < args.min_conf or not is_valid
                        ):
                            pred_act = "idle"
                            pred_c = (
                                float(raw_probs[list(model_classes).index(0)])
                                if 0 in model_classes
                                else raw_conf
                            )
                        else:
                            pred_act = raw_action
                            pred_c = raw_conf

                        # Permitir ataques agachados (crouch_punch / crouch_kick) sin romper la postura crouch
                        posture_is_low = feats.get("max_ank_depth", 1.0) <= 0.86
                        if pred_act == "crouch":
                            crouch_atk = detect_crouch_attack_override(feats)
                            if crouch_atk is not None:
                                pred_act = crouch_atk
                                pred_c = max(pred_c, 0.78)

                        shared_state["pred_action"] = pred_act
                        shared_state["pred_conf"] = pred_c

                        if pred_act == shared_state["candidate_action"]:
                            shared_state["candidate_ticks"] += 1
                        else:
                            shared_state["candidate_action"] = pred_act
                            shared_state["candidate_ticks"] = 1

                        required_ticks = 1 if pred_act == "idle" else confirm_ticks_required
                        if (
                            shared_state["candidate_ticks"] >= required_ticks
                            and pred_act != shared_state["confirmed_action"]
                        ):
                            shared_state["confirmed_action"] = pred_act
                            if pred_act in attack_poses:
                                shared_state["trigger_id"] += 1

                        conf_now = shared_state["confirmed_action"]
                        shared_state["is_crouching"] = bool(
                            conf_now == "crouch"
                            or (posture_is_low and conf_now in attack_poses)
                        )

                    shared_state["last_ml_time"] = now
                except Exception:
                    pass

            if (now - shared_state["last_stream_time"]) >= 0.030:
                shared_state["last_stream_time"] = now
                is_cal = shared_state["is_calibrating"]
                conf_act = "idle" if is_cal else shared_state["confirmed_action"]
                ir_sev = snap.env_audit.severity if snap.env_audit is not None else "OK"
                has_joints = bool(snap.has_body and snap.joints_xyz_m is not None)
                pelvis_x = float(round(snap.joints_xyz_m[0, 0], 4)) if has_joints else 0.0
                pelvis_y = float(round(snap.joints_xyz_m[0, 1], 4)) if has_joints else 0.0
                chest_x = float(round(snap.joints_xyz_m[2, 0], 4)) if has_joints else 0.0
                torso_lean_x = float(round(chest_x - pelvis_x, 4)) if has_joints else 0.0
                if has_joints:
                    sh_l = snap.joints_xyz_m[5]
                    sh_r = snap.joints_xyz_m[12]
                    head = snap.joints_xyz_m[26]
                    sh_w = float(max(0.22, np.linalg.norm(sh_r - sh_l)))
                    sh_roll = float(sh_r[1] - sh_l[1]) / sh_w
                    head_shift = float(chest_x - head[0]) / sh_w
                    shoulder_tilt = float(round(0.55 * sh_roll + 0.45 * head_shift, 4))
                else:
                    shoulder_tilt = 0.0

                payload = {
                    "action": conf_act,
                    "action_id": 0 if is_cal else int(ACTION_NAME_TO_ID.get(conf_act, 0)),
                    "confidence": float(round(shared_state["pred_conf"], 3)),
                    "has_body": bool(snap.has_body and not is_cal),
                    "timestamp": float(now),
                    "hold_duration": 0.0,
                    "is_holding_active": bool(conf_act != "idle" and not is_cal),
                    "z_distance": float(round(snap.joints_xyz_m[0, 2], 2)) if has_joints else 0.0,
                    "pelvis_x": pelvis_x,
                    "pelvis_y": pelvis_y,
                    "torso_lean_x": torso_lean_x,
                    "shoulder_tilt": shoulder_tilt,
                    "is_crouching": bool(not is_cal and shared_state["is_crouching"]),
                    "trigger_id": int(shared_state["trigger_id"]),
                    "seq": int(snap.seq),
                    "tracker_ms": float(round(snap.tracker_inference_ms, 2)),
                    "backend": snap.backend_label,
                    "ir_status": ir_sev,
                }
                try:
                    stream_sock.sendto(
                        json.dumps(payload).encode("utf-8"),
                        (args.unity_ip, args.unity_port),
                    )
                except Exception:
                    pass

    worker = AsyncKinectWorker(
        use_mock=use_mock,
        device=device,
        tracker=configured_tracker,
        pykinect_module=pykinect if HAS_PYKINECT else None,
        mock_sensor=mock_sensor,
        body_selector=body_selector,
        filter_chain=filter_chain,
        floor_estimator=floor_estimator,
        enable_floor=args.enable_floor,
        env_checker=env_checker,
        enable_env_audit=True,
        on_snapshot=on_worker_snapshot,
    )
    worker.start()
    log.info("Transmisión UDP activa. Esperando cierre del juego padre...")

    start_time = time.time()
    try:
        while not stop_event.is_set():
            if args.parent_pid > 0 and not is_process_alive(args.parent_pid):
                log.info(f"Proceso padre Unity (PID {args.parent_pid}) finalizado. Cerrando KinectBridge...")
                break
            if args.max_seconds > 0.0 and (time.time() - start_time) >= args.max_seconds:
                log.info(f"Límite de tiempo ({args.max_seconds}s) alcanzado. Cerrando KinectBridge...")
                break
            time.sleep(0.25)
    finally:
        log.info("Liberando worker, tracker y dispositivo Kinect...")
        try:
            worker.stop(timeout=2.0)
        except Exception:
            pass
        if configured_tracker is not None:
            try:
                configured_tracker.close()
            except Exception:
                pass
        if device is not None:
            try:
                device.close()
            except Exception:
                pass
        try:
            stream_sock.close()
        except Exception:
            pass
        log.info("KinectBridge cerrado limpiamente.")
        log.close()

    return 0


if __name__ == "__main__":
    sys.exit(main())
