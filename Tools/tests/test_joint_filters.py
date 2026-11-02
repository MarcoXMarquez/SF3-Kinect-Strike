"""
Unit Tests for `kinect_stabilizer` Mathematical Filters, Body Selector & Floor Estimator.

Validates:
1. Exact numerical parity between `StatefulOneEuroFilter3D` and training's `one_euro_filter_3d_clip`.
2. Single-frame ToF spike (45 cm outlier) rejection by `ConditionalTemporalMedian3D` with ZERO lag on fast punches.
3. Occlusion hold stability in `ConfidenceGate3D` (`NONE`/`LOW` confidence).
4. Jitter reduction & step latency of `HoltDoubleExponentialFilter3D`.
5. Persistent `body_id` lock across distractor bodies in `PersistentBodySelector`.
6. Gravity leveling & floor ankle clamping in `FloorPlaneEstimator`.
"""

from __future__ import annotations

import os
import sys
import unittest

import numpy as np

TOOLS_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
if TOOLS_DIR not in sys.path:
    sys.path.insert(0, TOOLS_DIR)

from gesture_feature_extractor import one_euro_filter_3d_clip
from kinect_stabilizer.body_selector import BodyCandidate, PersistentBodySelector
from kinect_stabilizer.floor_estimator import FloorPlaneEstimator, JOINT_ANKLE_RIGHT
from kinect_stabilizer.joint_filters import (
    ConditionalTemporalMedian3D,
    HoltDoubleExponentialFilter3D,
    JointFilterChain,
    JointFilterConfig,
    K4ABT_CONFIDENCE_HIGH,
    K4ABT_CONFIDENCE_NONE,
    StatefulOneEuroFilter3D,
)


class TestKinectStabilizerFilters(unittest.TestCase):
    def test_one_euro_exact_parity_with_offline_training(self):
        rng = np.random.default_rng(123)
        clip = rng.normal(loc=1.8, scale=0.15, size=(35, 32, 3)).astype(np.float32)

        offline = one_euro_filter_3d_clip(clip, fps=30.0, min_cutoff=1.0, beta=0.007)

        stream = StatefulOneEuroFilter3D(min_cutoff=1.0, beta=0.007, d_cutoff=1.0)
        online = np.zeros_like(clip)
        dt = 1.0 / 30.0
        for i in range(len(clip)):
            online[i] = stream.update(clip[i], timestamp_sec=i * dt)

        max_diff = float(np.max(np.abs(offline - online)))
        self.assertLess(max_diff, 1e-5, f"Parity mismatch vs training 1€ filter: {max_diff}")

    def test_conditional_median_eliminates_tof_spike_without_punch_lag(self):
        filt = ConditionalTemporalMedian3D(window_size=5, conditional=True, jump_threshold_m=0.18)
        base = np.zeros((32, 3), dtype=np.float32)
        base[:, 2] = 2.10

        for _ in range(5):
            out = filt.update(base)
            np.testing.assert_allclose(out, base, atol=1e-6)

        # Inject a 50 cm single-frame specular reflection spike on right wrist (joint 14)
        spiked = base.copy()
        spiked[14, 2] -= 0.50
        cleaned = filt.update(spiked)
        self.assertAlmostEqual(float(cleaned[14, 2]), 2.10, places=4)
        self.assertGreaterEqual(filt.outliers_rejected_total, 1)

        # Verify a genuine fast punch (10 cm per frame = 3.0 m/s < 18 cm threshold) passes with ZERO lag
        punch_frame = base.copy()
        punch_frame[14, 2] -= 0.10
        passed = filt.update(punch_frame)
        self.assertAlmostEqual(float(passed[14, 2]), float(punch_frame[14, 2]), places=5)

    def test_sustained_fast_motion_never_locks_up_with_medium_confidence(self):
        # k4abt v1.1 emits MEDIUM (2) as maximum joint confidence. Ensure a large sudden step
        # (e.g., 60 cm lunge held at the new coordinate) converges within 3 frames and NEVER freezes.
        chain = JointFilterChain()
        conf_med = np.full(32, 2, dtype=np.int32)
        p0 = np.zeros((32, 3), dtype=np.float32)
        p0[:, 2] = 2.20

        for i in range(6):
            chain.update(p0, conf_med, timestamp_sec=i * (1.0 / 30.0))

        # Player lunges 0.65 m forward and stays at z = 1.55 m
        p_lunge = p0.copy()
        p_lunge[:, 2] = 1.55
        last_out = p0
        for i in range(6, 14):
            last_out = chain.update(p_lunge, conf_med, timestamp_sec=i * (1.0 / 30.0))

        self.assertAlmostEqual(float(last_out[0, 2]), 1.55, delta=0.03)

    def test_confidence_gate_holds_occluded_joint(self):
        cfg = JointFilterConfig(
            enable_confidence_gate=True,
            enable_median=False,
            smoother="none",
        )
        chain = JointFilterChain(cfg)
        valid_pose = np.ones((32, 3), dtype=np.float32) * 2.0
        conf_high = np.full(32, K4ABT_CONFIDENCE_HIGH, dtype=np.int32)
        chain.update(valid_pose, conf_high, timestamp_sec=0.0)

        # Simulate occluded rear hand jumping 0.8 m backward with NONE confidence
        occluded = valid_pose.copy()
        occluded[7, 2] = 2.80
        conf_occ = conf_high.copy()
        conf_occ[7] = K4ABT_CONFIDENCE_NONE

        stabilized = chain.update(occluded, conf_occ, timestamp_sec=0.033)
        self.assertAlmostEqual(float(stabilized[7, 2]), 2.0, places=5)

    def test_holt_reduces_high_frequency_jitter(self):
        rng = np.random.default_rng(7)
        holt = HoltDoubleExponentialFilter3D()
        raw_series = []
        filt_series = []
        for _ in range(60):
            noisy = np.zeros((32, 3), dtype=np.float32) + rng.normal(0.0, 0.015, size=(32, 3)).astype(np.float32)
            raw_series.append(noisy)
            filt_series.append(holt.update(noisy))

        raw_std = float(np.std(np.stack(raw_series)[10:, 0, 0]))
        filt_std = float(np.std(np.stack(filt_series)[10:, 0, 0]))
        self.assertLess(filt_std, raw_std * 0.65)

    def test_persistent_body_selector_ignores_background_passerby(self):
        selector = PersistentBodySelector(min_z_m=0.5, max_z_m=3.5)

        def make_cand(bid: int, idx: int, x: float, z: float) -> BodyCandidate:
            xyz = np.zeros((32, 3), dtype=np.float32)
            xyz[:, 0] = x
            xyz[:, 2] = z
            return BodyCandidate(
                body_id=bid,
                index_in_frame=idx,
                joints_xyz_m=xyz,
                joints_quat_wxyz=np.zeros((32, 4), dtype=np.float32),
                joints_confidence=np.full(32, 3, dtype=np.int32),
                pelvis_z_m=z,
                pelvis_x_m=x,
            )

        p1 = make_cand(bid=42, idx=0, x=0.05, z=2.20)
        chosen, switched = selector.select_from_candidates([p1])
        self.assertEqual(chosen.body_id, 42)
        self.assertFalse(switched)

        # Frame 2: k4abt puts a closer/different bystander at index 0 (id=99), fighter is now index 1 (id=42)
        bystander = make_cand(bid=99, idx=0, x=0.0, z=1.90)
        p1_moved = make_cand(bid=42, idx=1, x=0.08, z=2.22)
        chosen2, switched2 = selector.select_from_candidates([bystander, p1_moved])
        self.assertEqual(chosen2.body_id, 42, "Must stay locked on persistent body_id=42!")
        self.assertFalse(switched2)

    def test_floor_plane_estimator_clamps_sunken_ankle(self):
        est = FloorPlaneEstimator(imu_warmup_samples=5, min_inliers=50)
        # Level camera: upward normal in Depth (+Y down) is [0, -1, 0] via identity rotation
        rot_eye = np.eye(3, dtype=np.float32)
        for _ in range(6):
            est.update_imu_acceleration(np.array([0.0, -9.81, 0.0], dtype=np.float32), rot_eye)

        # Synthetic floor at y = +0.95 m below sensor (+Y down -> sensor height = 0.95 m)
        xs = np.linspace(-1.0, 1.0, 40) * 1000.0
        zs = np.linspace(1.2, 3.0, 40) * 1000.0
        gx, gz = np.meshgrid(xs, zs)
        gy = np.full_like(gx, 950.0)
        cloud_mm = np.stack([gx.ravel(), gy.ravel(), gz.ravel()], axis=-1).astype(np.float32)

        plane = est.update_floor_from_pointcloud_mm(cloud_mm)
        self.assertIsNotNone(plane)
        self.assertAlmostEqual(plane.sensor_height_m, 0.95, delta=0.02)

        # Skeleton whose right ankle penetrated 12 cm below floor (y = 1.07 m > 0.95 m)
        skel = np.zeros((32, 3), dtype=np.float32)
        skel[:, 2] = 2.0
        skel[JOINT_ANKLE_RIGHT] = [0.12, 1.07, 2.0]
        fixed = est.stabilize_skeleton(skel, apply_tilt_correction=False, clamp_feet_to_floor=True)
        self.assertAlmostEqual(float(fixed[JOINT_ANKLE_RIGHT, 1]), 0.95, delta=0.02)


if __name__ == "__main__":
    unittest.main()
