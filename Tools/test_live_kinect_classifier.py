"""
KINECT STRIKE 2D - Live Azure Kinect Static Posture Classifier
Detector somatosensorial en vivo con soporte para hardware físico Azure Kinect DK y simulador:
- Auto-selección de GPU dedicada (NVIDIA RTX 3050) incluso en ahorro de batería (gpu_power_guard).
- Captura e inferencia asíncrona no bloqueante (latest-wins) desacoplada de OpenCV.
- Estabilización matemática articular: Compuerta de Confianza + Mediana Temporal Condicional + 1€ / Holt.
- Persistencia de jugador por body_id en rango ToF [0.5, 3.5] m + auditoría IR y plano de suelo (IMU+RANSAC).
- Esqueleto Dual en tiempo real (Vista Frontal X-Y + Vista Sagital Z-Y de Perfil) y telemetría UDP a Unity.
"""

import os
import sys
import time
import socket
import json
import argparse
import collections
import threading
import numpy as np
import pandas as pd
import cv2
import joblib

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8")
        sys.stderr.reconfigure(encoding="utf-8")
    except Exception:
        pass

# Importar módulos posturales y estabilizador de hardware/señal
TOOLS_DIR = os.path.dirname(os.path.abspath(__file__))
if TOOLS_DIR not in sys.path:
    sys.path.insert(0, TOOLS_DIR)

# Aplicar guardia de energía GPU antes de cargar librerías nativas de Kinect / ONNX
from kinect_stabilizer import (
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

from gesture_feature_extractor import (
    ACTION_CLASSES,
    ACTION_ID_TO_NAME,
    ACTION_NAME_TO_ID,
    FEATURE_NAMES,
    detect_crouch_attack_override,
    extract_clip_features,
    validate_posture_biomechanics,
)

# Intentar importar pykinect_azure
HAS_PYKINECT = False
try:
    import pykinect_azure as pykinect
    HAS_PYKINECT = True
except ImportError:
    HAS_PYKINECT = False

# 18 articulaciones clave para visualización
SIMPLIFIED_JOINTS = {
    "pelvis": 0, "pecho": 2, "cuello": 3, "cabeza": 26,
    "hombro_izq": 5, "codo_izq": 6, "muneca_izq": 7, "mano_izq": 8,
    "hombro_der": 12, "codo_der": 13, "muneca_der": 14, "mano_der": 15,
    "cadera_izq": 18, "rodilla_izq": 19, "tobillo_izq": 20, "pie_izq": 21,
    "cadera_der": 22, "rodilla_der": 23, "tobillo_der": 24, "pie_der": 25
}

SIMPLIFIED_BONES = [
    ("pelvis", "pecho", (0, 220, 255)),
    ("pecho", "cuello", (0, 220, 255)),
    ("cuello", "cabeza", (0, 255, 255)),
    ("pecho", "hombro_izq", (255, 120, 0)),
    ("hombro_izq", "codo_izq", (255, 80, 0)),
    ("codo_izq", "muneca_izq", (255, 40, 0)),
    ("muneca_izq", "mano_izq", (255, 20, 0)),
    ("pecho", "hombro_der", (0, 100, 255)),
    ("hombro_der", "codo_der", (0, 60, 255)),
    ("codo_der", "muneca_der", (0, 20, 255)),
    ("muneca_der", "mano_der", (0, 10, 255)),
    ("pelvis", "cadera_izq", (255, 140, 30)),
    ("cadera_izq", "rodilla_izq", (255, 90, 0)),
    ("rodilla_izq", "tobillo_izq", (255, 40, 0)),
    ("tobillo_izq", "pie_izq", (255, 30, 0)),
    ("pelvis", "cadera_der", (30, 80, 255)),
    ("cadera_der", "rodilla_der", (0, 50, 255)),
    ("rodilla_der", "tobillo_der", (0, 20, 255)),
    ("tobillo_der", "pie_der", (0, 10, 255))
]


# -----------------------------------------------------------------------------
# SIMULADOR PROCEDURAL (FALLBACK / MOCK)
# -----------------------------------------------------------------------------
class MockKinematicSensor:
    def __init__(self):
        self.base_skeleton = np.zeros((32, 3), dtype=np.float32)
        self._init_base_pose()
        self.current_action = "idle"
        self.target_action = "idle"

    def _init_base_pose(self):
        # Coordenadas en metros estilo Azure Kinect (+Y hacia abajo, +Z profundidad)
        self.base_skeleton[0] = [0.0, 0.05, 2.20]     # Pelvis
        self.base_skeleton[1] = [0.0, -0.12, 2.19]    # Spine Navel
        self.base_skeleton[2] = [0.0, -0.28, 2.18]    # Spine Chest
        self.base_skeleton[3] = [0.0, -0.44, 2.18]    # Neck
        self.base_skeleton[26] = [0.0, -0.58, 2.16]   # Head
        # Brazo izquierdo en guardia neutral relajada
        self.base_skeleton[5] = [-0.18, -0.38, 2.18]  # Shoulder Left
        self.base_skeleton[6] = [-0.24, -0.12, 2.12]  # Elbow Left
        self.base_skeleton[7] = [-0.18, -0.24, 1.98]  # Wrist Left
        self.base_skeleton[8] = [-0.16, -0.26, 1.92]  # Hand Left
        # Brazo derecho en guardia neutral relajada
        self.base_skeleton[12] = [0.18, -0.38, 2.18]  # Shoulder Right
        self.base_skeleton[13] = [0.24, -0.12, 2.12]  # Elbow Right
        self.base_skeleton[14] = [0.18, -0.22, 2.02]  # Wrist Right
        self.base_skeleton[15] = [0.16, -0.24, 1.96]  # Hand Right
        # Piernas de pie
        self.base_skeleton[18] = [-0.10, 0.05, 2.20]  # Hip Left
        self.base_skeleton[19] = [-0.12, 0.44, 2.20]  # Knee Left
        self.base_skeleton[20] = [-0.13, 0.82, 2.22]  # Ankle Left
        self.base_skeleton[21] = [-0.13, 0.88, 2.12]  # Foot Left
        self.base_skeleton[22] = [0.10, 0.05, 2.20]   # Hip Right
        self.base_skeleton[23] = [0.12, 0.44, 2.20]   # Knee Right
        self.base_skeleton[24] = [0.13, 0.82, 2.22]   # Ankle Right
        self.base_skeleton[25] = [0.13, 0.88, 2.12]   # Foot Right

    def trigger_action(self, target_act: str):
        self.current_action = target_act
        self.target_action = target_act

    def get_frame(self) -> np.ndarray:
        frame = self.base_skeleton.copy()
        t = time.time()
        frame[:, 1] += np.sin(t * 2.2) * 0.003

        act = self.target_action
        if act == "punch_right":
            frame[13] = [0.22, -0.36, 1.92]
            frame[14] = [0.20, -0.38, 1.62]
            frame[15] = [0.20, -0.38, 1.54]
        elif act == "punch_left":
            frame[6] = [-0.22, -0.36, 1.92]
            frame[7] = [-0.20, -0.38, 1.62]
            frame[8] = [-0.20, -0.38, 1.54]
        elif act == "kick_right":
            frame[23] = [0.14, 0.15, 1.92]
            frame[24] = [0.15, 0.25, 1.65]
            frame[25] = [0.15, 0.22, 1.55]
        elif act == "kick_left":
            frame[19] = [-0.14, 0.15, 1.92]
            frame[20] = [-0.15, 0.25, 1.65]
            frame[21] = [-0.15, 0.22, 1.55]
        elif act == "crouch":
            # Pelvis y torso bajan (+Y), tobillos permanecen en el piso
            frame[[0, 1, 2, 3, 5, 6, 7, 8, 12, 13, 14, 15, 18, 22, 26], 1] += 0.36
            frame[19] = [-0.18, 0.58, 2.02]
            frame[23] = [0.18, 0.58, 2.02]
        elif act == "block":
            # Ambos brazos arriba cubriendo pecho y cabeza
            frame[13] = [0.22, -0.28, 1.95]
            frame[14] = [0.10, -0.48, 1.90]
            frame[15] = [0.08, -0.54, 1.88]
            frame[6] = [-0.22, -0.28, 1.95]
            frame[7] = [-0.10, -0.48, 1.90]
            frame[8] = [-0.08, -0.54, 1.88]

        return frame


def draw_skeleton(canvas, joint_screen_pts):
    for start_name, end_name, b_color in SIMPLIFIED_BONES:
        if start_name in joint_screen_pts and end_name in joint_screen_pts:
            pt1 = tuple(joint_screen_pts[start_name].astype(int))
            pt2 = tuple(joint_screen_pts[end_name].astype(int))
            cv2.line(canvas, pt1, pt2, b_color, 3, cv2.LINE_AA)

    for name, pt in joint_screen_pts.items():
        c = tuple(pt.astype(int))
        if "_der" in name:
            cv2.circle(canvas, c, 5, (0, 40, 255), -1, cv2.LINE_AA)
        elif "_izq" in name:
            cv2.circle(canvas, c, 5, (255, 60, 0), -1, cv2.LINE_AA)
        else:
            cv2.circle(canvas, c, 6, (0, 240, 255), -1, cv2.LINE_AA)


# -----------------------------------------------------------------------------
# PROGRAMA PRINCIPAL
# -----------------------------------------------------------------------------
def main():
    parser = argparse.ArgumentParser(description="KINECT STRIKE 2D - Live Azure Kinect Static Posture Classifier")
    parser.add_argument("--mock", action="store_true", default=False,
                        help="Forzar modo simulador procedural (sin sensor físico)")
    parser.add_argument("--model", type=str, default=os.path.join(TOOLS_DIR, "gesture_classifier.joblib"),
                        help="Ruta al modelo entrenado (.joblib)")
    parser.add_argument("--unity-ip", type=str, default="127.0.0.1",
                        help="Dirección IP de destino para transmisión UDP a Unity (default: 127.0.0.1)")
    parser.add_argument("--unity-port", type=int, default=5005,
                        help="Puerto UDP de destino para Unity (default: 5005)")
    parser.add_argument("--confirm-ticks", type=int, default=2,
                        help="Evaluaciones consecutivas (~50ms c/u) para confirmar cambio de pose sin falsos disparos (default: 2)")
    parser.add_argument("--warmup-time", type=float, default=0.6,
                        help="Tiempo breve de estabilización inicial al detectar cuerpo (default: 0.6s)")
    parser.add_argument("--min-conf", type=float, default=0.48,
                        help="Confianza mínima requerida del clasificador postural (default: 0.48)")
    parser.add_argument("--no-stream", action="store_true", default=False,
                        help="Desactivar transmisión de paquetes UDP a Unity")
    # Opciones nuevas de optimización de hardware, sincronización y filtrado matemático
    parser.add_argument("--backend", type=str, choices=["auto", "directml", "cuda", "tensorrt", "cpu"],
                        default="auto", help="Backend GPU de k4abt (default: auto -> RTX dedicada)")
    parser.add_argument("--gpu-id", type=int, default=None,
                        help="Índice explícito de GPU (default: auto-detección DXGI NVIDIA 0x10DE)")
    parser.add_argument("--dnn-model", type=str, choices=["lite", "default"], default="lite",
                        help="Modelo neuronal ONNX de k4abt: 'lite' (menor latencia) o 'default' (máxima precisión)")
    parser.add_argument("--filter", type=str, choices=["one_euro", "holt", "none"], default="one_euro",
                        help="Filtro de suavizado articular tras mediana temporal (default: one_euro)")
    parser.add_argument("--median-window", type=int, default=5,
                        help="Ventana impar del filtro de mediana temporal contra outliers (default: 5)")
    parser.add_argument("--enable-floor", action="store_true", default=False,
                        help="Activar estabilización gravitacional de suelo por IMU + RANSAC")
    parser.add_argument("--sync-mode", type=str, choices=["standalone", "master", "subordinate"],
                        default="standalone", help="Modo de sincronización Jack 3.5mm (default: standalone)")
    parser.add_argument("--subordinate-index", type=int, default=1,
                        help="Índice de cámara subordinada (>=1, aplica offset 160us * idx)")
    parser.add_argument("--headless", action="store_true", default=False,
                        help="Ejecutar sin ventana OpenCV (solo inferencia y transmisión UDP)")
    parser.add_argument("--max-seconds", type=float, default=0.0,
                        help="Detener automáticamente tras N segundos (0 = infinito)")
    args = parser.parse_args()

    print("=" * 80)
    print("🥊 KINECT STRIKE 2D - DETECTOR EN VIVO: CLASIFICADOR DE 7 POSES")
    print("=" * 80)

    # 1. Cargar modelo ML entrenado
    if not os.path.exists(args.model):
        print(f"❌ No se encontró el modelo: {args.model}")
        print("💡 Ejecuta primero: python Tools/train_gesture_classifier.py")
        sys.exit(1)

    model = joblib.load(args.model)
    model_classes = model.classes_
    print(f"🤖 Modelo ML cargado: {os.path.basename(args.model)}")
    print(f"   Clases registradas ({len(model_classes)}): {[ACTION_ID_TO_NAME[c] for c in model_classes]}")

    # 2. Pre-cargar librerías nativas y forzar GPU dedicada (incluso en ahorro de batería)
    sdk_paths, gpu_report = preload_kinect_Runtime_dlls(model_variant=args.dnn_model)
    print(
        f"⚡ Guardia GPU activa -> DXGI gpu_device_id={gpu_report.selected_dxgi_id}: "
        f"{gpu_report.selected_name} ({gpu_report.selected_vram_mb} MB VRAM)"
    )
    for warn_msg in gpu_report.warnings:
        print(f"⚠️  {warn_msg}")

    # 3. Inicializar Sensor (Azure Kinect DK o Mockup)
    use_mock = args.mock
    device = None
    configured_tracker = None
    mock_sensor = MockKinematicSensor()

    if not use_mock and HAS_PYKINECT:
        try:
            print("🔌 Inicializando librerías del Azure Kinect SDK...")
            pykinect.initialize_libraries(
                module_k4a_path=sdk_paths.k4a_dll,
                module_k4abt_path=sdk_paths.k4abt_dll,
                track_body=True,
            )
            device_config = pykinect.default_configuration
            device_config.color_resolution = pykinect.K4A_COLOR_RESOLUTION_OFF
            device_config.depth_mode = pykinect.K4A_DEPTH_MODE_NFOV_UNBINNED
            device_config.camera_fps = pykinect.K4A_FRAMES_PER_SECOND_30
            configure_multi_camera_sync(
                device_config,
                role=args.sync_mode,
                subordinate_index=args.subordinate_index,
            )

            print(f"🔌 Conectando con Azure Kinect DK (Sync={args.sync_mode}, NFOV_UNBINNED 30 FPS)...")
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
            print(
                f"✅ Body Tracker activo en [{bi.backend_name}] sobre GPU #{bi.gpu_device_id} "
                f"({bi.gpu_adapter_name}) | Modelo: {os.path.basename(bi.model_path)}"
            )
        except Exception as ex:
            print(f"⚠️ No se pudo inicializar Azure Kinect físico ({ex}).")
            print("🔄 Activando automáticamente el simulador procedural interactivo (--mock).")
            if device is not None:
                try:
                    device.close()
                except Exception:
                    pass
                device = None
            use_mock = True
    else:
        use_mock = True
        print("🎮 Iniciando en modo simulador procedural (--mock).")

    # Configuración de transmisión UDP en tiempo real a Unity
    stream_sock = None
    if not args.no_stream:
        try:
            stream_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            print(f"📡 Transmisor UDP hacia Unity inicializado -> {args.unity_ip}:{args.unity_port}")
        except Exception as ex:
            print(f"⚠️ Error al crear socket UDP ({ex}). Transmisión desactivada.")
            stream_sock = None
    else:
        print("ℹ️ Transmisión UDP desactivada (--no-stream).")

    # 4. Configurar cadena matemática de filtrado y estado compartido thread-safe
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
    # Evitar doble filtrado si el flujo en tiempo real ya aplica One-Euro / Holt
    apply_batch_filter_in_extractor = (args.filter == "none")

    state_lock = threading.Lock()
    shared_state = {
        "rolling_buffer": collections.deque(maxlen=12),
        "last_ml_time": 0.0,
        "last_stream_time": 0.0,
        "pred_action": "idle",
        "pred_conf": 1.0,
        "pred_probs": np.zeros(len(model_classes), dtype=np.float32),
        "current_feats": {},
        "body_detected_since": 0.0,
        "is_calibrating": True,
        "candidate_action": "idle",
        "candidate_ticks": 0,
        "confirmed_action": "idle",
        "trigger_id": 0,
        "last_triggered_attack": "idle",
        "is_crouching": False,
    }

    def on_worker_snapshot(snap: StabilizedFrameSnapshot) -> None:
        """
        Ejecutado inmediatamente en el hilo de captura al llegar cada frame estabilizado:
        evalúa las 7 poses definidas en modo DISPARO ÚNICO (1 pose = 1 animación, sin bucle continuo).
        """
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

            # Inferencia postural de las 7 clases cada ~50ms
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
                    sorted_p_idx = np.argsort(raw_probs)[::-1]
                    raw_top_idx = sorted_p_idx[0]
                    raw_class_id = model_classes[raw_top_idx]
                    raw_action = ACTION_ID_TO_NAME.get(raw_class_id, "idle")
                    raw_conf = float(raw_probs[raw_top_idx])

                    shared_state["current_feats"] = feats
                    shared_state["pred_probs"] = raw_probs.copy()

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

                        # Confirmación anti-parpadeo (~2 ticks = ~100ms) y disparo único por transición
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
                                shared_state["last_triggered_attack"] = pred_act
                                print(
                                    f"⚡ [POSE -> ANIMACIÓN (1x)]: {pred_act.upper()} "
                                    f"({pred_c*100:.0f}%) | Trigger #{shared_state['trigger_id']}"
                                )

                        conf_now = shared_state["confirmed_action"]
                        shared_state["is_crouching"] = bool(
                            conf_now == "crouch"
                            or (posture_is_low and conf_now in attack_poses)
                        )

                    shared_state["last_ml_time"] = now
                except Exception:
                    pass

            # Transmisión UDP directa desde el hilo productor (~30 Hz, mínima latencia)
            if stream_sock is not None and (now - shared_state["last_stream_time"]) >= 0.030:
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
                    "z_distance": float(round(snap.joints_xyz_m[0, 2], 2))
                    if has_joints
                    else 0.0,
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

    WINDOW_NAME = "KINECT STRIKE 2D - Static Posture Studio"
    if not args.headless:
        cv2.namedWindow(WINDOW_NAME, cv2.WINDOW_AUTOSIZE)

    WIDTH = 1380
    HEIGHT = 780
    LEFT_W = 750

    print("\n🟢 TRANSMISIÓN EN VIVO INICIADA (7 Poses Definidas | Disparo Único Sin Bucle Continuo).")
    if use_mock:
        print("🎮 Teclas numéricas en ventana para probar las 7 poses:")
        print("   [1] Idle  [2] Puño Der  [3] Puño Izq  [4] Patada Der  [5] Patada Izq  [6] Crouch  [7] Block")
    else:
        print("🥋 Colócate frente al sensor a 1.5m - 3.2m: cada pose ejecuta su animación 1 sola vez (sin bucle continuo).")
    if not args.headless:
        print("Presiona [Q] o [ESC] para salir.\n")

    loop_t0 = time.time()
    try:
        while True:
            now = time.time()
            if args.max_seconds > 0.0 and (now - loop_t0) >= args.max_seconds:
                break

            snap = worker.get_latest_snapshot()
            if args.headless:
                time.sleep(0.015)
                continue

            has_body = bool(snap.has_body) if snap is not None else False
            joints_xyz_m = snap.joints_xyz_m if snap is not None else None
            display_fps = snap.capture_fps if snap is not None else 30.0
            infer_ms = snap.tracker_inference_ms if snap is not None else 0.0
            ir_badge = snap.env_audit.severity if (snap and snap.env_audit) else "OK"

            with state_lock:
                pred_action = shared_state["confirmed_action"]
                pred_conf = shared_state["pred_conf"]
                pred_probs = shared_state["pred_probs"].copy()
                current_feats = dict(shared_state["current_feats"])
                is_calibrating = shared_state["is_calibrating"]
                body_detected_since = shared_state["body_detected_since"]
                trigger_id = shared_state["trigger_id"]

            # -------------------------------------------------------------
            # DIBUJAR LIENZO EN OPENCV
            # -------------------------------------------------------------
            canvas = np.zeros((HEIGHT, WIDTH, 3), dtype=np.uint8)
            canvas[:] = (18, 22, 28)

            cv2.line(canvas, (LEFT_W, 0), (LEFT_W, HEIGHT), (50, 60, 75), 2)

            # -------------------------------------------------------------
            # PANEL IZQUIERDO: VISUALIZACIÓN DUAL DEL ESQUELETO (3D)
            # -------------------------------------------------------------
            cv2.rectangle(canvas, (0, 0), (LEFT_W, 46), (28, 35, 48), -1)
            dist_z_str = f"Z: {joints_xyz_m[0, 2]:.2f}m" if (has_body and joints_xyz_m is not None) else "Buscando jugador..."
            z_col = (0, 255, 200) if has_body and joints_xyz_m is not None and (0.5 <= joints_xyz_m[0, 2] <= 3.5) else (0, 180, 255)

            mode_tag = "MOCK" if use_mock else f"KINECT ({configured_tracker.backend_info.backend_name})"
            stream_tag = f"UDP:{args.unity_port}" if stream_sock is not None else "UDP:OFF"
            cv2.putText(canvas, f"{mode_tag} | {dist_z_str} | IR:{ir_badge} | {stream_tag}", (14, 30),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.42, z_col, 1, cv2.LINE_AA)
            cv2.putText(canvas, f"{display_fps:.0f}FPS ({infer_ms:.1f}ms)", (LEFT_W - 150, 30),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.43, (160, 175, 195), 1, cv2.LINE_AA)

            if has_body and joints_xyz_m is not None:
                pelvis_pos = joints_xyz_m[SIMPLIFIED_JOINTS["pelvis"]]
                scale = 230.0
                cy = 410
                half_left = LEFT_W // 2

                cv2.line(canvas, (half_left, 46), (half_left, HEIGHT), (40, 48, 60), 1)

                # 1. Vista Frontal (X-Y)
                cx_front = half_left // 2
                cv2.putText(canvas, "VISTA FRONTAL (X-Y)", (cx_front - 80, 75),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.42, (0, 255, 200), 1, cv2.LINE_AA)
                f_pts = {}
                for j_name, j_id in SIMPLIFIED_JOINTS.items():
                    rx_pt = (joints_xyz_m[j_id, 0] - pelvis_pos[0]) * scale
                    ry_pt = (joints_xyz_m[j_id, 1] - pelvis_pos[1]) * scale
                    f_pts[j_name] = np.array([cx_front + rx_pt, cy + ry_pt])
                draw_skeleton(canvas, f_pts)

                # 2. Vista Sagital / Perfil (Z-Y)
                cx_sag = half_left + (half_left // 2)
                cv2.putText(canvas, "VISTA SAGITAL (Z-Y)", (cx_sag - 80, 75),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.42, (0, 200, 255), 1, cv2.LINE_AA)
                s_pts = {}
                for j_name, j_id in SIMPLIFIED_JOINTS.items():
                    rz_pt = (joints_xyz_m[j_id, 2] - pelvis_pos[2]) * scale
                    ry_pt = (joints_xyz_m[j_id, 1] - pelvis_pos[1]) * scale
                    s_pts[j_name] = np.array([cx_sag + rz_pt, cy + ry_pt])
                draw_skeleton(canvas, s_pts)
            else:
                cv2.putText(canvas, "PARATE FRENTE AL AZURE KINECT PARA INICIAR", (80, 380),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.62, (0, 150, 255), 2, cv2.LINE_AA)

            # -------------------------------------------------------------
            # PANEL DERECHO: DETECCIÓN, BARRA DE RETENCIÓN Y PROBABILIDADES
            # -------------------------------------------------------------
            rx = LEFT_W + 16

            # 1. TARJETA PRINCIPAL DE DETECCIÓN
            card_h = 92
            cv2.rectangle(canvas, (LEFT_W + 12, 12), (WIDTH - 12, 12 + card_h), (25, 32, 45), -1)
            conf_col = (0, 190, 255) if is_calibrating else ((0, 240, 120) if pred_conf >= 0.70 else (0, 210, 255))
            cv2.rectangle(canvas, (LEFT_W + 12, 12), (WIDTH - 12, 12 + card_h), conf_col, 2)

            cv2.putText(canvas, "POSTURA DETECTADA EN VIVO:", (rx, 35),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.42, (170, 185, 205), 1, cv2.LINE_AA)
            disp_title = "CALIBRANDO..." if is_calibrating else pred_action.upper()
            cv2.putText(canvas, disp_title, (rx, 72),
                        cv2.FONT_HERSHEY_DUPLEX, 1.0, conf_col, 2, cv2.LINE_AA)

            conf_str = f"Certeza: {pred_conf*100:.1f}%"
            cv2.putText(canvas, conf_str, (WIDTH - 230, 72),
                        cv2.FONT_HERSHEY_DUPLEX, 0.62, (255, 255, 255), 2, cv2.LINE_AA)

            # 2. ESTADO DE DISPARO ÚNICO (7 POSES DEFINIDAS, SIN BUCLE CONTINUO)
            trans_y = 12 + card_h + 10
            trans_h = 74
            cv2.rectangle(canvas, (LEFT_W + 12, trans_y), (WIDTH - 12, trans_y + trans_h), (22, 28, 38), -1)

            is_active_pose = (not is_calibrating) and (pred_action != "idle")
            hold_bdr_col = (0, 255, 120) if is_active_pose else (60, 70, 85)
            cv2.rectangle(canvas, (LEFT_W + 12, trans_y), (WIDTH - 12, trans_y + trans_h), hold_bdr_col, 2 if is_active_pose else 1)

            if is_calibrating and has_body:
                cal_elapsed = now - body_detected_since
                pct_cal = min(1.0, cal_elapsed / warmup_duration)
                bar_w = int((WIDTH - LEFT_W - 50) * pct_cal)
                cv2.rectangle(canvas, (rx, trans_y + 46), (rx + bar_w, trans_y + 62), (0, 180, 255), -1)
                cv2.rectangle(canvas, (rx, trans_y + 46), (WIDTH - 30, trans_y + 62), (70, 80, 95), 1)
                cv2.putText(canvas, f"ESTABILIZANDO ESQUELETO INICIAL ({cal_elapsed:.1f}s / {warmup_duration:.1f}s)",
                            (rx, trans_y + 24), cv2.FONT_HERSHEY_DUPLEX, 0.42, (0, 210, 255), 1, cv2.LINE_AA)
                cv2.putText(canvas, "Evitando animaciones fantasma al entrar al campo del Kinect...",
                            (rx, trans_y + 38), cv2.FONT_HERSHEY_SIMPLEX, 0.34, (160, 180, 200), 1, cv2.LINE_AA)
            else:
                bar_full = WIDTH - LEFT_W - 50
                cv2.rectangle(canvas, (rx, trans_y + 46), (WIDTH - 30, trans_y + 62), (70, 80, 95), 1)
                if pred_action in attack_poses:
                    cv2.rectangle(canvas, (rx, trans_y + 46), (rx + bar_full, trans_y + 62), (0, 240, 100), -1)
                    cv2.putText(canvas, f"GOLPE DISPARADO 1 VEZ: {pred_action.upper()} (#{trigger_id})",
                                (rx, trans_y + 24), cv2.FONT_HERSHEY_DUPLEX, 0.44, (0, 255, 120), 1, cv2.LINE_AA)
                    cv2.putText(canvas, "Sin repeticion continua. Vuelve a IDLE o cambia de pose para otro golpe.",
                                (rx, trans_y + 38), cv2.FONT_HERSHEY_SIMPLEX, 0.34, (180, 230, 200), 1, cv2.LINE_AA)
                elif pred_action in ("crouch", "block"):
                    cv2.rectangle(canvas, (rx, trans_y + 46), (rx + bar_full, trans_y + 62), (0, 200, 255), -1)
                    cv2.putText(canvas, f"POSTURA ACTIVA: {pred_action.upper()}",
                                (rx, trans_y + 24), cv2.FONT_HERSHEY_DUPLEX, 0.44, (0, 220, 255), 1, cv2.LINE_AA)
                    cv2.putText(canvas, "El personaje mantiene agachado/bloqueo hasta volver a IDLE.",
                                (rx, trans_y + 38), cv2.FONT_HERSHEY_SIMPLEX, 0.34, (170, 210, 235), 1, cv2.LINE_AA)
                else:
                    cv2.putText(canvas, "GUARDIA NEUTRAL (IDLE): Haz cualquiera de las 7 poses",
                                (rx, trans_y + 24), cv2.FONT_HERSHEY_SIMPLEX, 0.42, (150, 170, 190), 1, cv2.LINE_AA)
                    cv2.putText(canvas, "Cada pose de ataque reproduce su animacion 1 sola vez al instante.",
                                (rx, trans_y + 38), cv2.FONT_HERSHEY_SIMPLEX, 0.34, (130, 145, 165), 1, cv2.LINE_AA)

            # 3. GRÁFICO DE BARRAS DE PROBABILIDAD (7 CLASES DE COMBATE)
            bar_start_y = trans_y + trans_h + 18
            cv2.putText(canvas, "DISTRIBUCION DE PROBABILIDAD (% POR POSE):", (rx, bar_start_y),
                        cv2.FONT_HERSHEY_DUPLEX, 0.44, (0, 220, 255), 1, cv2.LINE_AA)

            sorted_idx = np.argsort(pred_probs)[::-1]
            max_bar_w = 360

            for i, idx in enumerate(sorted_idx):
                prob = float(pred_probs[idx])
                cid = model_classes[idx]
                act_str = ACTION_ID_TO_NAME.get(cid, "unknown")
                y_pos = bar_start_y + 14 + i * 32

                is_winner = (i == 0)
                is_runner_up = (i == 1)

                if is_winner:
                    b_color = (0, 220, 120) if is_active_pose else (0, 200, 255)
                    txt_col = (255, 255, 255)
                elif is_runner_up:
                    b_color = (0, 140, 200)
                    txt_col = (0, 200, 240)
                else:
                    b_color = (45, 60, 80)
                    txt_col = (160, 175, 190)

                cv2.putText(canvas, f"{act_str:12s}", (rx, y_pos + 15),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.42, txt_col, 1, cv2.LINE_AA)

                bar_x = rx + 120
                bar_w = int(prob * max_bar_w)
                cv2.rectangle(canvas, (bar_x, y_pos), (bar_x + max_bar_w, y_pos + 18), (30, 36, 48), -1)
                cv2.rectangle(canvas, (bar_x, y_pos), (bar_x + bar_w, y_pos + 18), b_color, -1)
                cv2.rectangle(canvas, (bar_x, y_pos), (bar_x + max_bar_w, y_pos + 18), (55, 65, 80), 1)

                pct_str = f"{prob*100:5.1f}%"
                cv2.putText(canvas, pct_str, (bar_x + max_bar_w + 10, y_pos + 14),
                            cv2.FONT_HERSHEY_DUPLEX, 0.40, txt_col, 1, cv2.LINE_AA)

            # 4. AUDITOR DE CERTEZA Y SEPARABILIDAD POSTURAL
            bias_y = bar_start_y + 14 + len(sorted_idx) * 32 + 10
            top_prob = float(pred_probs[sorted_idx[0]]) if len(sorted_idx) > 0 else 0.0
            second_prob = float(pred_probs[sorted_idx[1]]) if len(sorted_idx) > 1 else 0.0
            margin = top_prob - second_prob

            cv2.rectangle(canvas, (LEFT_W + 12, bias_y), (WIDTH - 12, bias_y + 48), (25, 30, 42), -1)

            if margin < 0.20:
                second_name = ACTION_ID_TO_NAME.get(model_classes[sorted_idx[1]], "") if len(sorted_idx) > 1 else ""
                cv2.rectangle(canvas, (LEFT_W + 12, bias_y), (WIDTH - 12, bias_y + 48), (0, 140, 255), 2)
                cv2.putText(canvas, f"POSTURA EN TRANSICION (Margen: {margin*100:.1f}%)", (rx, bias_y + 20),
                            cv2.FONT_HERSHEY_DUPLEX, 0.42, (0, 180, 255), 1, cv2.LINE_AA)
                cv2.putText(canvas, f"Entre '{pred_action}' ({top_prob*100:.0f}%) y '{second_name}' ({second_prob*100:.0f}%)",
                            (rx, bias_y + 38), cv2.FONT_HERSHEY_SIMPLEX, 0.36, (200, 215, 230), 1, cv2.LINE_AA)
            else:
                cv2.rectangle(canvas, (LEFT_W + 12, bias_y), (WIDTH - 12, bias_y + 48), (0, 200, 100), 1)
                second_name = ACTION_ID_TO_NAME.get(model_classes[sorted_idx[1]], "") if len(sorted_idx) > 1 else ""
                cv2.putText(canvas, f"POSTURA DEFINIDA (+{margin*100:.1f}% sobre '{second_name}')", (rx, bias_y + 20),
                            cv2.FONT_HERSHEY_DUPLEX, 0.42, (0, 255, 140), 1, cv2.LINE_AA)
                cv2.putText(canvas, "Geometria estatica validada (Invariante a velocidad).",
                            (rx, bias_y + 38), cv2.FONT_HERSHEY_SIMPLEX, 0.36, (170, 190, 205), 1, cv2.LINE_AA)

            # 5. TELEMETRÍA GEOMÉTRICA POSTURAL EN VIVO
            tele_y = bias_y + 60
            cv2.putText(canvas, "GEOMETRIA POSTURAL EN VIVO (SIN DEPENDENCIA DE VELOCIDAD):", (rx, tele_y),
                        cv2.FONT_HERSHEY_DUPLEX, 0.40, (0, 220, 255), 1, cv2.LINE_AA)

            h_wr_r = current_feats.get("horiz_wr_r_mean", 0.0)
            h_wr_l = current_feats.get("horiz_wr_l_mean", 0.0)
            ank_asym = current_feats.get("ank_elevation_asym", 0.0)
            max_ank_d = current_feats.get("max_ank_depth", 0.90)
            wr_chest = current_feats.get("mean_wr_rel_chest", 0.0)

            cv2.putText(canvas, f"• Extension Horiz. Punos: Der {h_wr_r:.2f} | Izq {h_wr_l:.2f} (Umbral >= 0.50)",
                        (rx, tele_y + 20), cv2.FONT_HERSHEY_SIMPLEX, 0.38, (210, 220, 230), 1, cv2.LINE_AA)
            cv2.putText(canvas, f"• Asimetria Piernas (Patadas): {ank_asym:+.2f} (Der > +0.14 | Izq < -0.14)",
                        (rx, tele_y + 38), cv2.FONT_HERSHEY_SIMPLEX, 0.38, (210, 220, 230), 1, cv2.LINE_AA)
            cv2.putText(canvas, f"• Altura Pelvis-Piso: {max_ank_d:.2f} (Crouch <= 0.72) | Guardia Pecho: {wr_chest:+.2f}",
                        (rx, tele_y + 56), cv2.FONT_HERSHEY_SIMPLEX, 0.38, (210, 220, 230), 1, cv2.LINE_AA)

            # Barra inferior con ayuda y métricas de filtrado
            cv2.rectangle(canvas, (0, HEIGHT - 26), (WIDTH, HEIGHT), (14, 16, 22), -1)
            outliers_n = filter_chain.median.outliers_rejected_total
            help_txt = (
                f"GPU: {gpu_report.selected_name} | Filtro: Mediana(w={filter_cfg.median_window})+{args.filter} "
                f"(Outliers={outliers_n}) | [Q]/[ESC] Salir | Mock:[1-7]"
            )
            cv2.putText(canvas, help_txt, (16, HEIGHT - 8), cv2.FONT_HERSHEY_SIMPLEX, 0.36, (140, 155, 175), 1, cv2.LINE_AA)

            cv2.imshow(WINDOW_NAME, canvas)

            key = cv2.waitKey(1) & 0xFF
            if key in (ord('q'), 27):
                break

            if use_mock:
                action_keys = {
                    ord('1'): "idle",
                    ord('2'): "punch_right",
                    ord('3'): "punch_left",
                    ord('4'): "kick_right",
                    ord('5'): "kick_left",
                    ord('6'): "crouch",
                    ord('7'): "block"
                }
                if key in action_keys:
                    mock_sensor.trigger_action(action_keys[key])

    finally:
        print("\n🛑 Deteniendo Live Classifier...")
        worker.stop()
        if configured_tracker is not None:
            configured_tracker.close()
        if stream_sock is not None:
            try:
                stream_sock.close()
            except Exception:
                pass
        if not use_mock and device is not None:
            try:
                device.close()
            except Exception:
                pass
        if not args.headless:
            cv2.destroyAllWindows()
        print("✅ Hilo asíncrono, tracker GPU, sensor y ventana liberados exitosamente.")


if __name__ == "__main__":
    main()
