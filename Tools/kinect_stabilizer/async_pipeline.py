"""
Non-Blocking Asynchronous Capture & Tracking Worker (`latest-wins` Architecture).

Decouples sensor I/O (`k4a_device_get_capture`) + GPU neural inference (`k4abt`) from the
main OpenCV GUI thread (`cv2.imshow` / `cv2.waitKey`), eliminating render-induced frame queuing
and guaranteeing minimal sensor-to-UDP latency.
"""

from __future__ import annotations

import ctypes
from dataclasses import dataclass
import threading
import time
from typing import Callable, Optional

import numpy as np

from .body_selector import PersistentBodySelector
from .environment_ir_check import EnvironmentAuditResult, ToFEnvironmentChecker
from .floor_estimator import FloorPlane, FloorPlaneEstimator
from .joint_filters import JointFilterChain
from .tracker_configurator import (
    ConfiguredBodyTracker,
    K4A_WAIT_RESULT_SUCCEEDED,
    K4A_WAIT_RESULT_TIMEOUT,
)


@dataclass
class StabilizedFrameSnapshot:
    """Immutable snapshot published by the capture worker for zero-stall consumption."""

    seq: int
    wall_timestamp: float
    device_timestamp_sec: float
    has_body: bool
    body_id: Optional[int]
    joints_xyz_m: Optional[np.ndarray]          # Filtered (32, 3) in meters
    raw_joints_xyz_m: Optional[np.ndarray]      # Unfiltered (32, 3) in meters (for telemetry)
    joints_confidence: Optional[np.ndarray]     # (32,) int32 in [0..3]
    tracker_inference_ms: float
    capture_fps: float
    backend_label: str
    floor_plane: Optional[FloorPlane] = None
    env_audit: Optional[EnvironmentAuditResult] = None


class AsyncKinectWorker:
    """
    Dedicated background thread reading either physical Azure Kinect DK or `MockKinematicSensor`,
    running `PersistentBodySelector` + `JointFilterChain` (+ optional `FloorPlaneEstimator` and
    `ToFEnvironmentChecker`), and publishing the newest frame in a size-1 `latest-wins` slot.
    """

    def __init__(
        self,
        *,
        use_mock: bool,
        device=None,
        tracker: Optional[ConfiguredBodyTracker] = None,
        pykinect_module=None,
        mock_sensor=None,
        body_selector: Optional[PersistentBodySelector] = None,
        filter_chain: Optional[JointFilterChain] = None,
        floor_estimator: Optional[FloorPlaneEstimator] = None,
        enable_floor: bool = False,
        env_checker: Optional[ToFEnvironmentChecker] = None,
        enable_env_audit: bool = True,
        env_audit_interval_frames: int = 45,
        capture_timeout_ms: int = 100,
        tracker_timeout_ms: int = 500,
        on_snapshot: Optional[Callable[[StabilizedFrameSnapshot], None]] = None,
    ):
        self.use_mock = bool(use_mock)
        self.device = device
        self.tracker = tracker
        self._pyk = pykinect_module
        self.mock_sensor = mock_sensor

        self.body_selector = body_selector or PersistentBodySelector()
        self.filter_chain = filter_chain or JointFilterChain()
        self.floor_estimator = floor_estimator or FloorPlaneEstimator()
        self.enable_floor = bool(enable_floor)
        self.env_checker = env_checker or ToFEnvironmentChecker()
        self.enable_env_audit = bool(enable_env_audit)
        self.env_audit_interval_frames = max(15, int(env_audit_interval_frames))

        self.capture_timeout_ms = int(capture_timeout_ms)
        self.tracker_timeout_ms = int(tracker_timeout_ms)
        self._on_snapshot = on_snapshot

        self._lock = threading.Lock()
        self._latest: Optional[StabilizedFrameSnapshot] = None
        self._stop_event = threading.Event()
        self._thread: Optional[threading.Thread] = None

        self.capture_timeouts: int = 0
        self.tracker_timeouts: int = 0
        self.dropped_captures: int = 0
        self._seq: int = 0
        self._missing_body_streak: int = 0
        self._cached_transformation = None

        self._rot_accel_to_depth: Optional[np.ndarray] = None
        if not self.use_mock and self.tracker is not None:
            self._rot_accel_to_depth = FloorPlaneEstimator.extract_accel_to_depth_rotation(
                self.tracker.calibration
            )
            if self.enable_floor and self._pyk is not None:
                try:
                    self._cached_transformation = self._pyk.k4a.Transformation(
                        self.tracker.calibration
                    )
                except Exception:
                    self._cached_transformation = None

        if self.use_mock:
            self.backend_label = "MOCK_SIMULATOR"
        elif self.tracker is not None and self.tracker.backend_info is not None:
            bi = self.tracker.backend_info
            self.backend_label = f"{bi.backend_name}(gpu={bi.gpu_device_id}:{bi.gpu_adapter_name})"
        else:
            self.backend_label = "K4ABT"

    def start(self) -> None:
        if self._thread is not None and self._thread.is_alive():
            return
        self._stop_event.clear()
        self._thread = threading.Thread(
            target=self._run_loop,
            name="SF3-KinectStabilizerWorker",
            daemon=True,
        )
        self._thread.start()

    def stop(self, join_timeout_sec: float = 1.5) -> None:
        self._stop_event.set()
        if self._thread is not None and self._thread.is_alive():
            self._thread.join(timeout=join_timeout_sec)
        self._thread = None
        if self._cached_transformation is not None:
            try:
                self._cached_transformation.destroy()
            except Exception:
                pass
            self._cached_transformation = None

    def get_latest_snapshot(self) -> Optional[StabilizedFrameSnapshot]:
        with self._lock:
            return self._latest

    def _publish(self, snap: StabilizedFrameSnapshot) -> None:
        with self._lock:
            self._latest = snap
        if self._on_snapshot is not None:
            try:
                self._on_snapshot(snap)
            except Exception:
                pass

    @staticmethod
    def _safe_reset_pyk_image(img) -> None:
        """Releases a `pykinect_azure.k4a.Image` and clears `buffer_pointer` so `__del__` never double-frees."""
        if img is None:
            return
        try:
            if getattr(img, "_handle", None):
                img.reset()
        finally:
            img.buffer_pointer = None
            img._handle = None

    def _poll_imu_nonblocking(self, k4a_mod) -> None:
        try:
            imu_struct = k4a_mod.k4a_imu_sample_t()
            # Drain up to 4 queued IMU samples without blocking (timeout = 0 ms)
            for _ in range(4):
                res = int(
                    k4a_mod.k4a_device_get_imu_sample(
                        self.device.handle(), ctypes.byref(imu_struct), 0
                    )
                )
                if res != K4A_WAIT_RESULT_SUCCEEDED:
                    break
                acc = np.array(
                    [
                        imu_struct.acc_sample.xyz.x,
                        imu_struct.acc_sample.xyz.y,
                        imu_struct.acc_sample.xyz.z,
                    ],
                    dtype=np.float32,
                )
                self.floor_estimator.update_imu_acceleration(acc, self._rot_accel_to_depth)
        except Exception:
            pass

    def _run_loop(self) -> None:
        fps_counter = 0
        fps_t0 = time.perf_counter()
        measured_fps = 30.0
        last_env_audit: Optional[EnvironmentAuditResult] = None

        if self.use_mock:
            while not self._stop_event.is_set():
                t_start = time.perf_counter()
                now = time.time()
                raw_xyz = self.mock_sensor.get_frame()
                conf = np.full(32, 3, dtype=np.int32)
                filt_xyz = self.filter_chain.update(raw_xyz, confidence=conf, timestamp_sec=now)

                fps_counter += 1
                elapsed_fps = t_start - fps_t0
                if elapsed_fps >= 1.0:
                    measured_fps = fps_counter / elapsed_fps
                    fps_counter = 0
                    fps_t0 = t_start

                self._seq += 1
                if self.enable_env_audit and (self._seq % self.env_audit_interval_frames == 1):
                    last_env_audit = self.env_checker.evaluate(
                        None, None, pelvis_z_m=float(filt_xyz[0, 2])
                    )

                self._publish(
                    StabilizedFrameSnapshot(
                        seq=self._seq,
                        wall_timestamp=now,
                        device_timestamp_sec=now,
                        has_body=True,
                        body_id=1,
                        joints_xyz_m=filt_xyz,
                        raw_joints_xyz_m=raw_xyz,
                        joints_confidence=conf,
                        tracker_inference_ms=(time.perf_counter() - t_start) * 1000.0,
                        capture_fps=measured_fps,
                        backend_label=self.backend_label,
                        floor_plane=None,
                        env_audit=last_env_audit,
                    )
                )
                sleep_rem = (1.0 / 30.0) - (time.perf_counter() - t_start)
                if sleep_rem > 0.001:
                    time.sleep(sleep_rem)
            return

        # Physical Azure Kinect DK loop (zero-leak, zero-Transformation-stall, deadlock-proof)
        k4a_mod = self._pyk.k4a._k4a
        ImageCls = self._pyk.k4a.Image
        dev_handle = self.device.handle()

        while not self._stop_event.is_set():
            capture_handle = k4a_mod.k4a_capture_t()
            cap_res = int(
                k4a_mod.k4a_device_get_capture(
                    dev_handle,
                    ctypes.byref(capture_handle),
                    self.capture_timeout_ms,
                )
            )
            if cap_res == K4A_WAIT_RESULT_TIMEOUT:
                self.capture_timeouts += 1
                continue
            if cap_res != K4A_WAIT_RESULT_SUCCEEDED or not bool(capture_handle):
                self.dropped_captures += 1
                time.sleep(0.002)
                continue

            # Drain any stale USB captures (timeout = 0) so we always track the freshest frame
            while not self._stop_event.is_set():
                newer_handle = k4a_mod.k4a_capture_t()
                peek_res = int(
                    k4a_mod.k4a_device_get_capture(
                        dev_handle,
                        ctypes.byref(newer_handle),
                        0,
                    )
                )
                if peek_res == K4A_WAIT_RESULT_SUCCEEDED and bool(newer_handle):
                    k4a_mod.k4a_capture_release(capture_handle)
                    capture_handle = newer_handle
                else:
                    break

            need_periodic_inspect = (self._seq % self.env_audit_interval_frames == 0) and (
                self.enable_env_audit or self.enable_floor
            )
            depth_mm = None
            ir_adu = None
            points_mm = None

            try:
                if self.enable_floor:
                    self._poll_imu_nonblocking(k4a_mod)

                if need_periodic_inspect:
                    # Extract Depth / IR directly via k4a_image_t without allocating Transformation
                    if self.enable_env_audit or (
                        self.enable_floor and self._cached_transformation is not None
                    ):
                        depth_img = ImageCls(k4a_mod.k4a_capture_get_depth_image(capture_handle))
                        try:
                            if self.enable_env_audit:
                                ret_d, depth_mm = depth_img.to_numpy()
                                if not ret_d:
                                    depth_mm = None
                            if (
                                self.enable_floor
                                and self._cached_transformation is not None
                                and depth_img.is_valid()
                            ):
                                pc_img = self._cached_transformation.depth_image_to_point_cloud(
                                    depth_img
                                )
                                try:
                                    ret_pc, raw_pc = pc_img.to_numpy()
                                    if ret_pc and raw_pc is not None:
                                        points_mm = raw_pc.reshape((-1, 3))
                                finally:
                                    self._safe_reset_pyk_image(pc_img)
                        finally:
                            self._safe_reset_pyk_image(depth_img)

                    if self.enable_env_audit:
                        ir_img = ImageCls(k4a_mod.k4a_capture_get_ir_image(capture_handle))
                        try:
                            ret_ir, ir_adu = ir_img.to_numpy()
                            if not ret_ir:
                                ir_adu = None
                        finally:
                            self._safe_reset_pyk_image(ir_img)

                t_infer_start = time.perf_counter()
                enq_res = self.tracker.enqueue_capture(capture_handle, timeout_ms=50)
                if enq_res == K4A_WAIT_RESULT_TIMEOUT:
                    # Queue full: drain one pending result first so tracker can NEVER deadlock!
                    self.tracker.pop_bodies_and_timestamp(timeout_ms=self.tracker_timeout_ms)
                    t_infer_start = time.perf_counter()
                    enq_res = self.tracker.enqueue_capture(capture_handle, timeout_ms=50)
            finally:
                k4a_mod.k4a_capture_release(capture_handle)

            if enq_res != K4A_WAIT_RESULT_SUCCEEDED:
                self.dropped_captures += 1
                # Always attempt a non-blocking drain before continuing
                self.tracker.pop_bodies_and_timestamp(timeout_ms=10)
                continue

            pop_res, candidates, dev_ts_sec = self.tracker.pop_bodies_and_timestamp(
                timeout_ms=self.tracker_timeout_ms
            )
            if pop_res != K4A_WAIT_RESULT_SUCCEEDED:
                self.tracker_timeouts += 1
                continue

            infer_ms = (time.perf_counter() - t_infer_start) * 1000.0

            if self.enable_floor and points_mm is not None:
                self.floor_estimator.update_floor_from_pointcloud_mm(points_mm)

            chosen, switched = self.body_selector.select_from_candidates(candidates)
            if chosen is None:
                self._missing_body_streak += 1
                if self._missing_body_streak >= 6:
                    self.filter_chain.reset()
            else:
                if switched:
                    self.filter_chain.reset()
                self._missing_body_streak = 0

            now = time.time()
            self._seq += 1
            fps_counter += 1
            elapsed_fps = time.perf_counter() - fps_t0
            if elapsed_fps >= 1.0:
                measured_fps = fps_counter / elapsed_fps
                fps_counter = 0
                fps_t0 = time.perf_counter()

            if chosen is not None:
                filt_xyz = self.filter_chain.update(
                    chosen.joints_xyz_m,
                    confidence=chosen.joints_confidence,
                    timestamp_sec=dev_ts_sec,
                )
                if self.enable_floor:
                    filt_xyz = self.floor_estimator.stabilize_skeleton(filt_xyz)

                if need_periodic_inspect and self.enable_env_audit:
                    last_env_audit = self.env_checker.evaluate(
                        depth_mm, ir_adu, pelvis_z_m=float(filt_xyz[0, 2])
                    )

                self._publish(
                    StabilizedFrameSnapshot(
                        seq=self._seq,
                        wall_timestamp=now,
                        device_timestamp_sec=dev_ts_sec,
                        has_body=True,
                        body_id=chosen.body_id,
                        joints_xyz_m=filt_xyz,
                        raw_joints_xyz_m=chosen.joints_xyz_m,
                        joints_confidence=chosen.joints_confidence,
                        tracker_inference_ms=infer_ms,
                        capture_fps=measured_fps,
                        backend_label=self.backend_label,
                        floor_plane=self.floor_estimator.current_plane,
                        env_audit=last_env_audit,
                    )
                )
            else:
                if need_periodic_inspect and self.enable_env_audit:
                    last_env_audit = self.env_checker.evaluate(depth_mm, ir_adu, pelvis_z_m=None)

                self._publish(
                    StabilizedFrameSnapshot(
                        seq=self._seq,
                        wall_timestamp=now,
                        device_timestamp_sec=dev_ts_sec,
                        has_body=False,
                        body_id=None,
                        joints_xyz_m=None,
                        raw_joints_xyz_m=None,
                        joints_confidence=None,
                        tracker_inference_ms=infer_ms,
                        capture_fps=measured_fps,
                        backend_label=self.backend_label,
                        floor_plane=self.floor_estimator.current_plane,
                        env_audit=last_env_audit,
                    )
                )
