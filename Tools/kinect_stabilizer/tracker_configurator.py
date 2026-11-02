"""
SDK & Hardware Configurator for Azure Kinect Sensor + Body Tracking (`k4a` / `k4abt`).

Solves key limitations of `pykinect_azure 0.0.4`:
1. Preloads `depthengine_2_0.dll`, `directml.dll`, `onnxruntime.dll`, and `k4abt.dll` from
   official SDK `bin/` or project root (fixing `pykinect_azure`'s hardcoded `tools/directml.dll` lookup).
2. Builds `k4abt_tracker_configuration_t` explicitly (`processing_mode`, `gpu_device_id`,
   `sensor_orientation`, `model_path`) with automatic discrete-GPU selection (`gpu_power_guard`)
   and graceful fallback (`TensorRT -> CUDA -> DirectML(dGPU) -> DirectML(0) -> CPU`) without `sys.exit(1)`.
3. Sets `k4abt_tracker_set_temporal_smoothing(0.0)` by default so SDK smoothing never compounds
   latency with our external One-Euro / Holt filter.
4. Implements safe timeout-aware `enqueue_capture` / `pop_result` (`K4A_WAIT_RESULT_TIMEOUT` handled
   cleanly instead of `pykinect_azure`'s fatal `VERIFY -> sys.exit(1)`).
5. Configures physical 3.5 mm jack synchronization (`Standalone` default for 1 sensor, plus
   `Master` / `Subordinate` with `>= 160 us` optical ToF laser separation).
"""

from __future__ import annotations

import ctypes
from dataclasses import dataclass, field
import os
import shutil
import sys
import time
from typing import List, Literal, Optional, Tuple

import numpy as np

from .body_selector import BodyCandidate, K4ABT_JOINT_PELVIS
from .gpu_power_guard import GpuGuardReport, apply_gpu_power_guard

_SKELETON_JOINT_DTYPE = np.dtype(
    [
        ("xyz", "<f4", (3,)),
        ("quat", "<f4", (4,)),
        ("conf", "<i4"),
    ]
)

SyncRole = Literal["standalone", "master", "subordinate"]
BackendChoice = Literal["auto", "directml", "cuda", "tensorrt", "cpu"]
ModelVariant = Literal["lite", "default"]

K4A_WAIT_RESULT_SUCCEEDED = 0
K4A_WAIT_RESULT_TIMEOUT = 1
K4A_WAIT_RESULT_FAILED = 2

K4ABT_MODE_GPU = 0
K4ABT_MODE_CPU = 1
K4ABT_MODE_CUDA = 2
K4ABT_MODE_TENSORRT = 3
K4ABT_MODE_DIRECTML = 4

MODE_ID_TO_NAME = {
    K4ABT_MODE_GPU: "GPU_DEFAULT",
    K4ABT_MODE_CPU: "CPU",
    K4ABT_MODE_CUDA: "GPU_CUDA",
    K4ABT_MODE_TENSORRT: "GPU_TENSORRT",
    K4ABT_MODE_DIRECTML: "GPU_DIRECTML",
}

MIN_OPTICAL_TOF_OFFSET_USEC = 160

_DLL_DIR_HANDLES: List[object] = []


@dataclass
class LoadedSdkPaths:
    k4a_dll: Optional[str] = None
    k4abt_dll: Optional[str] = None
    sensor_bin_dir: Optional[str] = None
    body_bin_dir: Optional[str] = None
    model_path: Optional[str] = None


@dataclass
class TrackerBackendResult:
    backend_mode_id: int
    backend_name: str
    gpu_device_id: int
    gpu_adapter_name: str
    model_path: str
    sdk_temporal_smoothing: float
    attempted_modes: List[str] = field(default_factory=list)


def resolve_sdk_paths(
    project_root: Optional[str] = None,
    model_variant: ModelVariant = "lite",
) -> LoadedSdkPaths:
    """Locates Sensor SDK (`k4a.dll`), Body Tracking SDK (`k4abt.dll`), and ONNX weights."""
    if project_root is None:
        project_root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))

    sensor_candidates = [
        os.environ.get("AZURE_KINECT_SDK_BIN", ""),
        r"C:\Program Files\Azure Kinect SDK v1.4.2\sdk\windows-desktop\amd64\release\bin",
        r"C:\Program Files\Azure Kinect SDK v1.4.1\sdk\windows-desktop\amd64\release\bin",
        project_root,
    ]
    body_candidates = [
        os.environ.get("AZURE_KINECT_BODY_SDK_BIN", ""),
        r"C:\Program Files\Azure Kinect Body Tracking SDK\sdk\windows-desktop\amd64\release\bin",
        r"C:\Program Files\Azure Kinect Body Tracking SDK\tools",
        project_root,
    ]

    paths = LoadedSdkPaths()
    for d in sensor_candidates:
        if d and os.path.isfile(os.path.join(d, "k4a.dll")):
            paths.sensor_bin_dir = d
            paths.k4a_dll = os.path.join(d, "k4a.dll")
            break

    for d in body_candidates:
        if d and os.path.isfile(os.path.join(d, "k4abt.dll")):
            paths.body_bin_dir = d
            paths.k4abt_dll = os.path.join(d, "k4abt.dll")
            break

    preferred_onnx = (
        "dnn_model_2_0_lite_op11.onnx"
        if model_variant == "lite"
        else "dnn_model_2_0_op11.onnx"
    )
    fallback_onnx = (
        "dnn_model_2_0_op11.onnx"
        if model_variant == "lite"
        else "dnn_model_2_0_lite_op11.onnx"
    )

    search_dirs = [d for d in [project_root, paths.body_bin_dir] if d]
    for onnx_name in (preferred_onnx, fallback_onnx):
        for d in search_dirs:
            candidate = os.path.join(d, onnx_name)
            if os.path.isfile(candidate):
                paths.model_path = candidate
                break
        if paths.model_path:
            break

    return paths


def preload_kinect_Runtime_dlls(
    project_root: Optional[str] = None,
    model_variant: ModelVariant = "lite",
) -> Tuple[LoadedSdkPaths, GpuGuardReport]:
    """
    Applies GPU power overrides (`gpu_power_guard`) and preloads native Sensor + Body Tracking
    libraries in exact dependency order before `pykinect.initialize_libraries`.
    """
    gpu_report = apply_gpu_power_guard()
    sdk_paths = resolve_sdk_paths(project_root=project_root, model_variant=model_variant)

    if sys.platform == "win32":
        dirs_to_register = [
            d
            for d in [sdk_paths.sensor_bin_dir, sdk_paths.body_bin_dir, project_root]
            if d and os.path.isdir(d)
        ]
        current_path_env = os.environ.get("PATH", "")
        for d in dirs_to_register:
            if hasattr(os, "add_dll_directory"):
                try:
                    _DLL_DIR_HANDLES.append(os.add_dll_directory(d))
                except Exception:
                    pass
            if d.lower() not in current_path_env.lower():
                current_path_env = d + os.pathsep + current_path_env
        os.environ["PATH"] = current_path_env

        preload_order = []
        if sdk_paths.sensor_bin_dir:
            preload_order.extend(
                [
                    os.path.join(sdk_paths.sensor_bin_dir, "depthengine_2_0.dll"),
                    os.path.join(sdk_paths.sensor_bin_dir, "k4a.dll"),
                ]
            )
        if sdk_paths.body_bin_dir:
            preload_order.extend(
                [
                    os.path.join(sdk_paths.body_bin_dir, "directml.dll"),
                    os.path.join(sdk_paths.body_bin_dir, "onnxruntime.dll"),
                    os.path.join(sdk_paths.body_bin_dir, "onnxruntime_providers_shared.dll"),
                    os.path.join(sdk_paths.body_bin_dir, "k4abt.dll"),
                ]
            )
        for dll_file in preload_order:
            if os.path.isfile(dll_file):
                try:
                    ctypes.WinDLL(dll_file)
                except Exception:
                    pass

    return sdk_paths, gpu_report


# Alias with PEP8 snake_case
preload_kinect_runtime_dlls = preload_kinect_Runtime_dlls


def _has_dll_on_path(dll_name: str) -> bool:
    """Checks whether a shared library (e.g. cudnn64_8.dll, nvinfer.dll) is resolvable on PATH."""
    if shutil.which(dll_name):
        return True
    for entry in os.environ.get("PATH", "").split(os.pathsep):
        if entry and os.path.isfile(os.path.join(entry, dll_name)):
            return True
    return False


def configure_multi_camera_sync(
    pykinect_config,
    role: SyncRole = "standalone",
    subordinate_index: int = 1,
    depth_delay_off_color_usec: int = 0,
):
    """
    Configures physical 3.5 mm audio-jack synchronization on `pykinect_azure` Configuration:
    - standalone (0): Default single-camera mode (active for SF3-Kinect-Strike 1-sensor setup).
    - master (1): Emits sync pulse via 'Sync Out' jack. Must be started LAST after all subordinates.
    - subordinate (2): Receives pulse on 'Sync In' jack. Applies `>= 160 us * index` ToF laser
      offset to prevent cross-camera 940 nm VCSEL interference. Must be started FIRST.
    """
    K4A_WIRED_SYNC_STANDALONE = 0
    K4A_WIRED_SYNC_MASTER = 1
    K4A_WIRED_SYNC_SUBORDINATE = 2

    pykinect_config.depth_delay_off_color_usec = int(depth_delay_off_color_usec)

    if role == "master":
        pykinect_config.wired_sync_mode = K4A_WIRED_SYNC_MASTER
        pykinect_config.subordinate_delay_off_master_usec = 0
        if int(pykinect_config.color_resolution) != 0:
            pykinect_config.synchronized_images_only = True
    elif role == "subordinate":
        sub_idx = max(1, int(subordinate_index))
        pykinect_config.wired_sync_mode = K4A_WIRED_SYNC_SUBORDINATE
        pykinect_config.subordinate_delay_off_master_usec = sub_idx * MIN_OPTICAL_TOF_OFFSET_USEC
        if int(pykinect_config.color_resolution) != 0:
            pykinect_config.synchronized_images_only = True
    else:
        pykinect_config.wired_sync_mode = K4A_WIRED_SYNC_STANDALONE
        pykinect_config.subordinate_delay_off_master_usec = 0

    return pykinect_config


class ConfiguredBodyTracker:
    """
    Production wrapper around `k4abt_tracker_t` with explicit GPU backend & device ID control,
    safe timeout handling, and zero `sys.exit(1)` traps.
    """

    def __init__(
        self,
        pykinect_module,
        calibration,
        gpu_report: GpuGuardReport,
        sdk_paths: LoadedSdkPaths,
        requested_backend: BackendChoice = "auto",
        explicit_gpu_id: Optional[int] = None,
        sensor_orientation: int = 0,
        sdk_temporal_smoothing: float = 0.0,
    ):
        self._pyk = pykinect_module
        self._k4abt = pykinect_module.k4abt._k4abt
        self._FrameCls = pykinect_module.k4abt.Frame
        self.calibration = calibration
        self._handle = None
        self._model_path_bytes: Optional[bytes] = None
        self.backend_info: Optional[TrackerBackendResult] = None

        self._initialize_tracker(
            gpu_report=gpu_report,
            sdk_paths=sdk_paths,
            requested_backend=requested_backend,
            explicit_gpu_id=explicit_gpu_id,
            sensor_orientation=sensor_orientation,
            sdk_temporal_smoothing=sdk_temporal_smoothing,
        )

    def _build_candidate_plan(
        self,
        requested_backend: BackendChoice,
        gpu_report: GpuGuardReport,
        explicit_gpu_id: Optional[int],
    ) -> List[Tuple[int, int, str]]:
        """Returns ordered list of `(processing_mode_id, gpu_device_id, adapter_label)`."""
        dgpu_dxgi_id = (
            explicit_gpu_id if explicit_gpu_id is not None else gpu_report.selected_dxgi_id
        )
        cuda_gpu_id = explicit_gpu_id if explicit_gpu_id is not None else 0
        dgpu_label = gpu_report.selected_name

        has_cudnn = _has_dll_on_path("cudnn64_8.dll")
        has_trt = has_cudnn and _has_dll_on_path("nvinfer.dll")

        plan: List[Tuple[int, int, str]] = []

        if requested_backend == "tensorrt":
            plan.append((K4ABT_MODE_TENSORRT, cuda_gpu_id, f"NVIDIA CUDA/TRT #{cuda_gpu_id}"))
        elif requested_backend == "cuda":
            plan.append((K4ABT_MODE_CUDA, cuda_gpu_id, f"NVIDIA CUDA #{cuda_gpu_id}"))
        elif requested_backend == "directml":
            plan.append((K4ABT_MODE_DIRECTML, dgpu_dxgi_id, dgpu_label))
        elif requested_backend == "cpu":
            plan.append((K4ABT_MODE_CPU, 0, "CPU"))
        else:
            # "auto": prioritize TensorRT / CUDA if their runtimes exist on PATH, else DirectML on RTX dGPU!
            if gpu_report.is_discrete_nvidia_active and has_trt:
                plan.append((K4ABT_MODE_TENSORRT, cuda_gpu_id, dgpu_label))
            if gpu_report.is_discrete_nvidia_active and has_cudnn:
                plan.append((K4ABT_MODE_CUDA, cuda_gpu_id, dgpu_label))
            plan.append((K4ABT_MODE_DIRECTML, dgpu_dxgi_id, dgpu_label))

        # Safe fallbacks so initialization never crashes completely
        if (K4ABT_MODE_DIRECTML, dgpu_dxgi_id, dgpu_label) not in plan and requested_backend != "cpu":
            plan.append((K4ABT_MODE_DIRECTML, dgpu_dxgi_id, dgpu_label))
        if dgpu_dxgi_id != 0 and requested_backend != "cpu":
            plan.append((K4ABT_MODE_DIRECTML, 0, "DXGI Adapter 0 (Fallback)"))
        if all(m != K4ABT_MODE_CPU for m, _, _ in plan):
            plan.append((K4ABT_MODE_CPU, 0, "CPU Fallback"))

        return plan

    def _initialize_tracker(
        self,
        gpu_report: GpuGuardReport,
        sdk_paths: LoadedSdkPaths,
        requested_backend: BackendChoice,
        explicit_gpu_id: Optional[int],
        sensor_orientation: int,
        sdk_temporal_smoothing: float,
    ) -> None:
        model_str = sdk_paths.model_path or ""
        if model_str:
            # Normalize forward slashes as expected by ONNX Runtime C API on Windows
            self._model_path_bytes = model_str.replace("\\", "/").encode("utf-8")

        plan = self._build_candidate_plan(requested_backend, gpu_report, explicit_gpu_id)
        attempted: List[str] = []

        for mode_id, gpu_id, label in plan:
            mode_name = MODE_ID_TO_NAME.get(mode_id, str(mode_id))
            attempt_desc = f"{mode_name}(gpu_id={gpu_id}: {label})"
            attempted.append(attempt_desc)

            cfg = self._k4abt.k4abt_tracker_configuration_t()
            cfg.sensor_orientation = int(sensor_orientation)
            cfg.processing_mode = int(mode_id)
            cfg.gpu_device_id = int(gpu_id)
            if self._model_path_bytes is not None:
                cfg.model_path = self._model_path_bytes

            handle = self._k4abt.k4abt_tracker_t()
            res = self._k4abt.k4abt_tracker_create(
                self.calibration.handle(),
                cfg,
                ctypes.byref(handle),
            )
            if res == 0 and bool(handle):
                self._handle = handle
                smooth_clamped = float(max(0.0, min(1.0, sdk_temporal_smoothing)))
                self._k4abt.k4abt_tracker_set_temporal_smoothing(self._handle, smooth_clamped)
                self.backend_info = TrackerBackendResult(
                    backend_mode_id=mode_id,
                    backend_name=mode_name,
                    gpu_device_id=gpu_id,
                    gpu_adapter_name=label,
                    model_path=model_str or "<SDK Default>",
                    sdk_temporal_smoothing=smooth_clamped,
                    attempted_modes=attempted,
                )
                return

        raise RuntimeError(
            f"No se pudo inicializar k4abt_tracker_t en ningún modo. Intentos: {attempted}"
        )

    @property
    def is_valid(self) -> bool:
        return bool(self._handle)

    def enqueue_capture(self, capture_handle, timeout_ms: int = 100) -> int:
        """Returns K4A_WAIT_RESULT_SUCCEEDED (0), TIMEOUT (1), or FAILED (2)."""
        if not self.is_valid:
            return K4A_WAIT_RESULT_FAILED
        return int(
            self._k4abt.k4abt_tracker_enqueue_capture(
                self._handle, capture_handle, int(timeout_ms)
            )
        )

    def pop_bodies_and_timestamp(
        self, timeout_ms: int = 500
    ) -> Tuple[int, List[BodyCandidate], float]:
        """
        Zero-overhead, zero-leak extraction directly from native `k4abt_frame_t`.
        Bypasses `pykinect_azure.k4abt.Frame` (which otherwise calls `k4a_transformation_create`
        taking ~90 ms per frame and double-increments `k4abt_frame_reference`).
        Returns `(wait_result, candidates, device_timestamp_sec)`.
        """
        if not self.is_valid:
            return K4A_WAIT_RESULT_FAILED, [], 0.0

        frame_handle = self._k4abt.k4abt_frame_t()
        res = int(
            self._k4abt.k4abt_tracker_pop_result(
                self._handle, ctypes.byref(frame_handle), int(timeout_ms)
            )
        )
        if res != K4A_WAIT_RESULT_SUCCEEDED or not bool(frame_handle):
            return res, [], 0.0

        try:
            dev_ts_usec = int(self._k4abt.k4abt_frame_get_device_timestamp_usec(frame_handle))
            dev_ts_sec = dev_ts_usec * 1e-6 if dev_ts_usec > 0 else time.time()

            num_bodies = int(self._k4abt.k4abt_frame_get_num_bodies(frame_handle))
            candidates: List[BodyCandidate] = []
            for idx in range(num_bodies):
                body_id = int(self._k4abt.k4abt_frame_get_body_id(frame_handle, idx))
                skeleton = self._k4abt.k4abt_skeleton_t()
                sk_res = int(
                    self._k4abt.k4abt_frame_get_body_skeleton(
                        frame_handle, idx, ctypes.byref(skeleton)
                    )
                )
                if sk_res != 0:
                    continue
                view = np.frombuffer(skeleton, dtype=_SKELETON_JOINT_DTYPE, count=32)
                xyz_m = (view["xyz"] * 0.001).astype(np.float32, copy=True)
                quat = view["quat"].astype(np.float32, copy=True)
                conf = view["conf"].astype(np.int32, copy=True)
                candidates.append(
                    BodyCandidate(
                        body_id=body_id,
                        index_in_frame=idx,
                        joints_xyz_m=xyz_m,
                        joints_quat_wxyz=quat,
                        joints_confidence=conf,
                        pelvis_z_m=float(xyz_m[K4ABT_JOINT_PELVIS, 2]),
                        pelvis_x_m=float(xyz_m[K4ABT_JOINT_PELVIS, 0]),
                    )
                )
            return K4A_WAIT_RESULT_SUCCEEDED, candidates, dev_ts_sec
        finally:
            self._k4abt.k4abt_frame_release(frame_handle)

    def pop_result(self, timeout_ms: int = 250):
        """
        Pops a tracked body frame with finite timeout.
        Returns `(wait_result, Frame | None)`. Caller should call `frame.reset()` when done.
        """
        if not self.is_valid:
            return K4A_WAIT_RESULT_FAILED, None

        frame_handle = self._k4abt.k4abt_frame_t()
        res = int(
            self._k4abt.k4abt_tracker_pop_result(
                self._handle, ctypes.byref(frame_handle), int(timeout_ms)
            )
        )
        if res == K4A_WAIT_RESULT_SUCCEEDED and bool(frame_handle):
            frame_obj = self._FrameCls(frame_handle, self.calibration)
            # Balance extra k4abt_frame_reference added inside pykinect_azure Frame.__init__
            self._k4abt.k4abt_frame_release(frame_handle)
            return K4A_WAIT_RESULT_SUCCEEDED, frame_obj
        return res, None

    def close(self) -> None:
        if self._handle:
            try:
                self._k4abt.k4abt_tracker_shutdown(self._handle)
            except Exception:
                pass
            try:
                self._k4abt.k4abt_tracker_destroy(self._handle)
            except Exception:
                pass
            self._handle = None

    def __del__(self):
        self.close()
