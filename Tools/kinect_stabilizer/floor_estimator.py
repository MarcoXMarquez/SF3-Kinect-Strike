"""
Gravitational & Geometric Floor Plane Detection for Azure Kinect DK.

Technical note on Azure Kinect Body Tracking SDK (`k4abt`):
Unlike Kinect v2, `k4abt_tracker_configuration_t` does NOT expose a built-in floor vector.
Following Microsoft's official `floor_detector_sample` methodology, we combine:
1. Accelerometer (`k4a_imu_sample_t`) mapped to Depth Camera space via factory extrinsics
   `extrinsics[K4A_CALIBRATION_TYPE_ACCEL][K4A_CALIBRATION_TYPE_DEPTH]` to obtain the exact
   upward floor normal `n_up` (resolving camera pitch/roll tilt).
2. Gravity-constrained RANSAC over a decimated lower-FOV 3D point cloud (or lowest high-confidence
   foot/ankle contacts as fallback) to estimate floor plane offset `d` in `n_up · p + d = 0`
   (where `h(p) = n_up · p + d` is the signed height in meters above the physical floor).
3. Optional gravity-leveling rotation + lower-limb ground penetration clamp (`h >= min_clearance`).
"""

from __future__ import annotations

from dataclasses import dataclass
import math
from typing import Optional

import numpy as np

K4A_CALIBRATION_TYPE_DEPTH = 0
K4A_CALIBRATION_TYPE_ACCEL = 3

JOINT_ANKLE_LEFT = 20
JOINT_FOOT_LEFT = 21
JOINT_ANKLE_RIGHT = 24
JOINT_FOOT_RIGHT = 25


@dataclass(frozen=True)
class FloorPlane:
    """
    Floor plane `normal_up · p + offset_m = 0` in Depth Camera metric space (+X right, +Y down, +Z fwd).
    Because +Y points down in Depth space, `normal_up` has `ny < 0` (approx [0, -1, 0] when level).
    Height of any 3D point `p` above the floor is `height_m = normal_up · p + offset_m`.
    """

    normal_up: np.ndarray       # unit vector (3,), ny < 0
    offset_m: float             # scalar d so n·p_floor + d = 0 (typically d > 0, equals sensor height)
    sensor_height_m: float      # perpendicular height of sensor origin above floor
    tilt_pitch_deg: float       # camera pitch relative to horizon
    tilt_roll_deg: float        # camera roll relative to horizon
    inlier_count: int

    def signed_height(self, points_m: np.ndarray) -> np.ndarray:
        return np.dot(points_m, self.normal_up) + np.float32(self.offset_m)


class FloorPlaneEstimator:
    """
    Estimates and smooths the physical floor plane from IMU gravity + depth point cloud RANSAC,
    providing gravity-aligned coordinate rotation and lower-limb floor stabilization.
    """

    def __init__(
        self,
        imu_warmup_samples: int = 20,
        ransac_iterations: int = 28,
        inlier_threshold_m: float = 0.018,
        min_inliers: int = 120,
    ):
        self.imu_warmup_samples = max(5, int(imu_warmup_samples))
        self.ransac_iterations = max(8, int(ransac_iterations))
        self.inlier_threshold_m = float(inlier_threshold_m)
        self.min_inliers = int(min_inliers)

        self._acc_depth_accum = np.zeros(3, dtype=np.float64)
        self._acc_count: int = 0
        self._normal_up: Optional[np.ndarray] = None
        self._leveling_rot: Optional[np.ndarray] = None
        self._current_plane: Optional[FloorPlane] = None
        self._rng = np.random.default_rng(42)

    @property
    def current_plane(self) -> Optional[FloorPlane]:
        return self._current_plane

    @property
    def is_calibrated(self) -> bool:
        return self._current_plane is not None

    def reset(self) -> None:
        self._acc_depth_accum.fill(0.0)
        self._acc_count = 0
        self._normal_up = None
        self._leveling_rot = None
        self._current_plane = None

    @staticmethod
    def extract_accel_to_depth_rotation(pykinect_calibration) -> np.ndarray:
        """
        Extracts the factory 3x3 extrinsic rotation matrix mapping IMU accelerometer axes
        (+X fwd, +Y left, +Z up) into Depth camera axes (+X right, +Y down, +Z fwd).
        Falls back to the nominal Azure Kinect DK 6-degree NFOV tilt matrix if unavailable.
        """
        try:
            ext = pykinect_calibration.handle().extrinsics[K4A_CALIBRATION_TYPE_ACCEL][
                K4A_CALIBRATION_TYPE_DEPTH
            ]
            rot = np.array(list(ext.rotation), dtype=np.float32).reshape((3, 3))
            if np.all(np.isfinite(rot)) and abs(np.linalg.det(rot) - 1.0) < 0.15:
                return rot
        except Exception:
            pass

        # Nominal mapping IMU (+X fwd, +Y left, +Z up) -> Depth (+X right, +Y down, +Z fwd) with 6° pitch
        theta = math.radians(6.0)
        c, s = math.cos(theta), math.sin(theta)
        r_axes = np.array(
            [
                [0.0, -1.0, 0.0],
                [0.0, 0.0, -1.0],
                [1.0, 0.0, 0.0],
            ],
            dtype=np.float32,
        )
        r_pitch = np.array(
            [
                [1.0, 0.0, 0.0],
                [0.0, c, s],
                [0.0, -s, c],
            ],
            dtype=np.float32,
        )
        return r_pitch @ r_axes

    def update_imu_acceleration(
        self,
        acc_imu_mps2: np.ndarray,
        rot_accel_to_depth: Optional[np.ndarray] = None,
    ) -> Optional[np.ndarray]:
        """
        Integrates a stationary accelerometer sample (in m/s^2) and updates the upward unit
        gravity vector `normal_up` in Depth Camera coordinates (`ny < 0`).
        """
        acc = np.asarray(acc_imu_mps2, dtype=np.float64).reshape(3)
        mag = float(np.linalg.norm(acc))
        # Reject corrupted or high-vibration samples far from 1g (~9.81 m/s^2)
        if not (7.5 <= mag <= 12.2):
            return self._normal_up

        rot = (
            np.asarray(rot_accel_to_depth, dtype=np.float64)
            if rot_accel_to_depth is not None
            else self.extract_accel_to_depth_rotation(None).astype(np.float64)
        )
        acc_depth = rot @ acc

        # Ensure vector points UPWARD against gravity in Depth frame (+Y is down -> upward has ny < 0)
        if acc_depth[1] > 0.0:
            acc_depth = -acc_depth

        if self._acc_count < self.imu_warmup_samples:
            self._acc_depth_accum += acc_depth
            self._acc_count += 1
            mean_vec = self._acc_depth_accum / float(self._acc_count)
        else:
            # Slow exponential tracking after warmup in case tripod shifts slightly
            mean_vec = 0.98 * self._normal_up.astype(np.float64) + 0.02 * (
                acc_depth / np.linalg.norm(acc_depth)
            )

        norm = float(np.linalg.norm(mean_vec))
        if norm > 1e-6:
            self._normal_up = (mean_vec / norm).astype(np.float32)
            self._leveling_rot = self._compute_leveling_matrix(self._normal_up)

        return self._normal_up

    @staticmethod
    def _compute_leveling_matrix(normal_up: np.ndarray) -> np.ndarray:
        """
        Builds a 3x3 Rodrigues rotation matrix aligning `normal_up` with ideal Depth up `[0, -1, 0]`.
        """
        target = np.array([0.0, -1.0, 0.0], dtype=np.float32)
        u = normal_up / max(1e-6, float(np.linalg.norm(normal_up)))
        v = np.cross(u, target)
        c = float(np.clip(np.dot(u, target), -1.0, 1.0))
        s = float(np.linalg.norm(v))
        if s < 1e-6:
            return np.eye(3, dtype=np.float32)

        vx = np.array(
            [
                [0.0, -v[2], v[1]],
                [v[2], 0.0, -v[0]],
                [-v[1], v[0], 0.0],
            ],
            dtype=np.float32,
        )
        rot = np.eye(3, dtype=np.float32) + vx + (vx @ vx) * np.float32((1.0 - c) / (s * s))
        return rot

    def update_floor_from_pointcloud_mm(self, points_mm: np.ndarray) -> Optional[FloorPlane]:
        """
        Gravity-guided 1D/3D RANSAC on decimated depth camera point cloud `(N, 3)` in mm.
        """
        if self._normal_up is None or points_mm is None or len(points_mm) == 0:
            return self._current_plane

        # Decimate aggressively for <1 ms CPU cost
        pts = np.asarray(points_mm[::16], dtype=np.float32) * 0.001
        # Keep valid lower-half points inside ToF operating range [0.5, 3.8] m and y > 0.15 m (below optical axis)
        valid = (pts[:, 2] >= 0.50) & (pts[:, 2] <= 3.80) & (pts[:, 1] > 0.15)
        cand = pts[valid]
        if len(cand) < self.min_inliers:
            return self._current_plane

        n_up = self._normal_up
        # Because normal direction is already known accurately from the IMU, plane fitting reduces
        # to robust RANSAC mode-finding on scalar projection `proj = -n_up · p` (sensor height > 0)!
        projections = -np.dot(cand, n_up)
        # Filter plausible sensor mounting heights [0.25 m .. 2.40 m]
        plausible = projections[(projections >= 0.25) & (projections <= 2.40)]
        if len(plausible) < self.min_inliers:
            return self._current_plane

        sample_idx = self._rng.integers(0, len(plausible), size=self.ransac_iterations)
        best_d = 0.0
        best_count = 0
        best_mask = None

        for idx in sample_idx:
            d_cand = float(plausible[idx])
            inliers = np.abs(plausible - d_cand) <= self.inlier_threshold_m
            cnt = int(np.count_nonzero(inliers))
            if cnt > best_count:
                best_count = cnt
                best_d = d_cand
                best_mask = inliers

        if best_count < self.min_inliers or best_mask is None:
            return self._current_plane

        refined_d = float(np.median(plausible[best_mask]))
        if self._current_plane is not None:
            refined_d = 0.90 * self._current_plane.offset_m + 0.10 * refined_d

        pitch_deg = math.degrees(math.atan2(float(n_up[2]), float(-n_up[1])))
        roll_deg = math.degrees(math.atan2(float(n_up[0]), float(-n_up[1])))

        self._current_plane = FloorPlane(
            normal_up=n_up.copy(),
            offset_m=refined_d,
            sensor_height_m=refined_d,
            tilt_pitch_deg=pitch_deg,
            tilt_roll_deg=roll_deg,
            inlier_count=best_count,
        )
        return self._current_plane

    def stabilize_skeleton(
        self,
        joints_xyz_m: np.ndarray,
        apply_tilt_correction: bool = True,
        clamp_feet_to_floor: bool = True,
        foot_clearance_m: float = 0.0,
    ) -> np.ndarray:
        """
        Optionally rotates the 32 joints into a gravity-leveled frame and prevents ankles/feet
        from penetrating below the detected floor plane due to ToF multipath bounce at the floor.
        """
        out = np.asarray(joints_xyz_m, dtype=np.float32).copy()

        if clamp_feet_to_floor and self._current_plane is not None:
            plane = self._current_plane
            for j_id in (JOINT_ANKLE_LEFT, JOINT_FOOT_LEFT, JOINT_ANKLE_RIGHT, JOINT_FOOT_RIGHT):
                h = float(np.dot(out[j_id], plane.normal_up) + plane.offset_m)
                if h < foot_clearance_m:
                    out[j_id] = out[j_id] + (foot_clearance_m - h) * plane.normal_up

        if apply_tilt_correction and self._leveling_rot is not None:
            out = (out @ self._leveling_rot.T).astype(np.float32)

        return out
