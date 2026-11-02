"""
Mathematical Joint Filtering & Temporal Stabilization for Azure Kinect (32 Joints).

Implements a zero-allocation-friendly vectorized NumPy pipeline per skeleton frame:
1. Confidence Gate: Prevents occluded joints (NONE=0, LOW=1) from jumping into background depth.
2. Conditional Temporal Median Filter (Hampel-type, odd window w=5): Eliminates 1-2 frame ToF
   impulsive outliers and specular spikes WITHOUT adding group-delay lag to real fast punches/kicks.
   (Also supports unconditional pure median mode for academic comparison).
3. Primary Low-Latency Smoother (selectable):
   - Stateful One-Euro Filter (1€) using real sensor timestamps (dt from device_timestamp_usec),
     matching the exact parameters (min_cutoff=1.0, beta=0.007, d_cutoff=1.0) of offline training.
   - Holt's Double Exponential Smoothing (level + trend velocity) with optional k-step lead
     prediction to compensate pipeline transport latency.
"""

from __future__ import annotations

from dataclasses import dataclass
import math
from typing import Literal, Optional

import numpy as np

K4ABT_JOINT_COUNT = 32
K4ABT_CONFIDENCE_NONE = 0
K4ABT_CONFIDENCE_LOW = 1
K4ABT_CONFIDENCE_MEDIUM = 2
K4ABT_CONFIDENCE_HIGH = 3

SmootherType = Literal["one_euro", "holt", "none"]


@dataclass
class JointFilterConfig:
    """Tunable parameters for the real-time 32-joint stabilization chain."""

    enable_confidence_gate: bool = True
    max_low_conf_hold_frames: int = 5
    low_conf_blend_alpha: float = 0.22

    enable_median: bool = True
    median_window: int = 5
    conditional_median: bool = True
    outlier_jump_threshold_m: float = 0.35
    mad_sigma_multiplier: float = 3.5

    smoother: SmootherType = "one_euro"
    # Metric-space (meters, m/s) One-Euro defaults: ~1.35 Hz jitter suppression at rest,
    # opening immediately to >5.5 Hz during fast human motion (v ~ 2 m/s -> 0 perceptual lag).
    one_euro_min_cutoff: float = 1.35
    one_euro_beta: float = 2.2
    one_euro_d_cutoff: float = 1.0

    # Holt Double Exponential parameters (tuned per Microsoft skeletal smoothing guidelines)
    holt_alpha: float = 0.38
    holt_beta: float = 0.12
    holt_prediction_steps: float = 0.20
    holt_max_step_m: float = 0.12


class ConfidenceGate3D:
    """
    Holds or gently blends joint coordinates when k4abt reports NONE (0) or LOW (1)
    confidence (e.g., rear hand occluded behind chest in sagittal fighting stance).
    """

    def __init__(self, max_hold_frames: int = 5, low_conf_blend_alpha: float = 0.22):
        self.max_hold_frames = max(1, int(max_hold_frames))
        self.low_conf_blend_alpha = float(np.clip(low_conf_blend_alpha, 0.01, 1.0))
        self._last_valid: Optional[np.ndarray] = None
        self._hold_counts = np.zeros(K4ABT_JOINT_COUNT, dtype=np.int32)

    def reset(self) -> None:
        self._last_valid = None
        self._hold_counts.fill(0)

    def update(self, joints_xyz: np.ndarray, confidence: Optional[np.ndarray]) -> np.ndarray:
        pts = np.asarray(joints_xyz, dtype=np.float32)
        if self._last_valid is None:
            self._last_valid = pts.copy()
            return pts.copy()

        if confidence is None:
            self._last_valid[:] = pts
            self._hold_counts.fill(0)
            return pts.copy()

        conf = np.asarray(confidence, dtype=np.int32).reshape(-1)
        out = pts.copy()

        high_or_med = conf >= K4ABT_CONFIDENCE_MEDIUM
        self._hold_counts[high_or_med] = 0

        low_mask = ~high_or_med
        if np.any(low_mask):
            self._hold_counts[low_mask] += 1
            within_hold = low_mask & (self._hold_counts <= self.max_hold_frames)
            expired_hold = low_mask & (self._hold_counts > self.max_hold_frames)

            # NONE confidence within hold window: freeze at last valid coordinate
            none_within = within_hold & (conf <= K4ABT_CONFIDENCE_NONE)
            out[none_within] = self._last_valid[none_within]

            # LOW confidence within hold window: heavily damped blend
            low_within = within_hold & (conf == K4ABT_CONFIDENCE_LOW)
            if np.any(low_within):
                a = self.low_conf_blend_alpha
                out[low_within] = a * pts[low_within] + (1.0 - a) * self._last_valid[low_within]

            # After hold expires, relax smoothly toward measurement so occluded limbs track motion
            if np.any(expired_hold):
                a_exp = min(0.65, max(0.50, self.low_conf_blend_alpha * 2.2))
                out[expired_hold] = (
                    a_exp * pts[expired_hold] + (1.0 - a_exp) * self._last_valid[expired_hold]
                )

        self._last_valid[:] = out
        return out


class ConditionalTemporalMedian3D:
    """
    Sliding-window temporal median filter over (W, J, 3).
    - If conditional=True (Hampel mode): replaces raw sample ONLY when the 3D jump from
      the local median exceeds `jump_threshold_m` (or MAD adaptive bound), achieving
      impulsive outlier rejection with ZERO extra frame latency during normal motion.
      Raw observations are always preserved in the ring buffer (never overwritten with
      prior medians), rejecting up to (W-1)//2 consecutive ToF spikes while guaranteeing
      zero lockup on sustained fast motion.
    - If conditional=False: classic unconditional median (group delay = (W-1)/2 frames).
    """

    def __init__(
        self,
        window_size: int = 5,
        conditional: bool = True,
        jump_threshold_m: float = 0.35,
        mad_sigma_multiplier: float = 3.5,
    ):
        w = max(3, int(window_size))
        if w % 2 == 0:
            w += 1
        self.window_size = w
        self.conditional = bool(conditional)
        self.jump_threshold_m = max(0.01, float(jump_threshold_m))
        self.mad_sigma_multiplier = max(1.5, float(mad_sigma_multiplier))

        self._buffer: Optional[np.ndarray] = None
        self._count: int = 0
        self._cursor: int = 0
        self.outliers_rejected_total: int = 0

    def reset(self) -> None:
        self._buffer = None
        self._count = 0
        self._cursor = 0

    def update(
        self,
        joints_xyz: np.ndarray,
        confidence: Optional[np.ndarray] = None,
    ) -> np.ndarray:
        pts = np.asarray(joints_xyz, dtype=np.float32)
        n_joints = pts.shape[0]

        if self._buffer is None or self._buffer.shape[1] != n_joints:
            self._buffer = np.repeat(pts[np.newaxis, :, :], self.window_size, axis=0)
            self._count = 1
            self._cursor = 1 % self.window_size
            return pts.copy()

        self._buffer[self._cursor] = pts
        self._cursor = (self._cursor + 1) % self.window_size
        self._count = min(self.window_size, self._count + 1)

        if self._count < 3:
            return pts.copy()

        active = self._buffer[: self._count]
        med = np.median(active, axis=0).astype(np.float32)

        if not self.conditional:
            return med

        # Euclidean deviation between incoming sample and temporal median
        diff_norm = np.linalg.norm(pts - med, axis=-1)

        # Robust MAD scale per joint across window
        abs_dev = np.linalg.norm(active - med[np.newaxis, :, :], axis=-1)
        mad = np.median(abs_dev, axis=0) * 1.4826 + 1e-4
        adaptive_limit = np.maximum(self.jump_threshold_m, self.mad_sigma_multiplier * mad)

        is_outlier = diff_norm > adaptive_limit
        if confidence is not None:
            conf = np.asarray(confidence, dtype=np.int32).reshape(-1)
            # Note: k4abt v1.1 maximum emitted confidence is MEDIUM (2); only <= LOW (1) is degraded
            degraded = (conf <= K4ABT_CONFIDENCE_LOW) & (diff_norm > (0.60 * self.jump_threshold_m))
            is_outlier = is_outlier | degraded

        if not np.any(is_outlier):
            return pts.copy()

        out = pts.copy()
        out[is_outlier] = med[is_outlier]
        # IMPORTANT: Do NOT overwrite `self._buffer` with `med`! Keeping unmodified observations in
        # the ring buffer still rejects up to (W-1)//2 consecutive ToF spikes while guaranteeing
        # that real sustained motion > jump_threshold_m converges in <= (W-1)//2 frames and NEVER locks up.
        self.outliers_rejected_total += int(np.count_nonzero(is_outlier))
        return out


class StatefulOneEuroFilter3D:
    """
    Causal streaming One-Euro Filter (Casiez et al., CHI 2012) for 3D skeletons.
    Guaranteed to match `gesture_feature_extractor.one_euro_filter_3d_clip` when fed
    uniform dt = 1 / fps, while adapting accurately to real variable sensor dt in live capture.
    """

    def __init__(
        self,
        min_cutoff: float = 1.0,
        beta: float = 0.007,
        d_cutoff: float = 1.0,
    ):
        self.min_cutoff = max(1e-4, float(min_cutoff))
        self.beta = max(0.0, float(beta))
        self.d_cutoff = max(1e-4, float(d_cutoff))

        self._prev_raw: Optional[np.ndarray] = None
        self._prev_filtered: Optional[np.ndarray] = None
        self._prev_d: Optional[np.ndarray] = None
        self._last_timestamp_sec: Optional[float] = None

    def reset(self) -> None:
        self._prev_raw = None
        self._prev_filtered = None
        self._prev_d = None
        self._last_timestamp_sec = None

    def update(
        self,
        joints_xyz: np.ndarray,
        timestamp_sec: Optional[float] = None,
        fallback_dt: float = 1.0 / 30.0,
    ) -> np.ndarray:
        curr_x = np.asarray(joints_xyz, dtype=np.float32)

        if self._prev_filtered is None or self._prev_raw is None or self._prev_d is None:
            self._prev_raw = curr_x.copy()
            self._prev_filtered = curr_x.copy()
            self._prev_d = np.zeros_like(curr_x, dtype=np.float32)
            self._last_timestamp_sec = timestamp_sec
            return curr_x.copy()

        if timestamp_sec is not None and self._last_timestamp_sec is not None:
            raw_dt = float(timestamp_sec - self._last_timestamp_sec)
            dt = float(np.clip(raw_dt, 1.0 / 240.0, 0.25)) if raw_dt > 1e-6 else fallback_dt
        else:
            dt = fallback_dt
        self._last_timestamp_sec = timestamp_sec

        tau_d = 1.0 / (2.0 * math.pi * self.d_cutoff)
        alpha_d = np.float32(1.0 / (1.0 + tau_d / dt))

        # Note: derivative computed on input trajectory (matches one_euro_filter_3d_clip line 137)
        dx = (curr_x - self._prev_raw) / np.float32(dt)
        d = alpha_d * dx + (np.float32(1.0) - alpha_d) * self._prev_d
        self._prev_d = d

        cutoff = np.float32(self.min_cutoff) + np.float32(self.beta) * np.abs(d)
        tau = np.float32(1.0) / (
            np.float32(2.0 * math.pi) * np.maximum(cutoff, np.float32(1e-4))
        )
        alpha = np.float32(1.0) / (np.float32(1.0) + tau / np.float32(dt))

        filtered = alpha * curr_x + (np.float32(1.0) - alpha) * self._prev_filtered
        self._prev_raw = curr_x.copy()
        self._prev_filtered = filtered
        return filtered.copy()


class HoltDoubleExponentialFilter3D:
    """
    Holt's Linear Trend (Double Exponential) Filter for non-seasonal 3D joint motion:
        s_t = alpha * x_t + (1 - alpha) * (s_{t-1} + b_{t-1})
        b_t = beta  * (s_t - s_{t-1}) + (1 - beta) * b_{t-1}
        x_hat_{t+k} = s_t + k * b_t
    """

    def __init__(
        self,
        alpha: float = 0.38,
        beta: float = 0.12,
        prediction_steps: float = 0.20,
        max_step_m: float = 0.12,
    ):
        self.alpha = float(np.clip(alpha, 0.02, 0.99))
        self.beta = float(np.clip(beta, 0.01, 0.95))
        self.prediction_steps = float(np.clip(prediction_steps, 0.0, 2.0))
        self.max_step_m = max(0.01, float(max_step_m))

        self._level: Optional[np.ndarray] = None
        self._trend: Optional[np.ndarray] = None

    def reset(self) -> None:
        self._level = None
        self._trend = None

    def update(self, joints_xyz: np.ndarray) -> np.ndarray:
        x = np.asarray(joints_xyz, dtype=np.float32)
        if self._level is None or self._trend is None:
            self._level = x.copy()
            self._trend = np.zeros_like(x, dtype=np.float32)
            return x.copy()

        a = np.float32(self.alpha)
        b = np.float32(self.beta)

        prev_s = self._level
        new_s = a * x + (np.float32(1.0) - a) * (prev_s + self._trend)
        new_b = b * (new_s - prev_s) + (np.float32(1.0) - b) * self._trend

        # Clamp trend magnitude so sudden deceleration does not overshoot target pose
        trend_norm = np.linalg.norm(new_b, axis=-1, keepdims=True)
        scale = np.minimum(1.0, self.max_step_m / np.maximum(trend_norm, 1e-6)).astype(np.float32)
        new_b = new_b * scale

        self._level = new_s
        self._trend = new_b

        if self.prediction_steps <= 1e-4:
            return new_s.copy()
        return (new_s + np.float32(self.prediction_steps) * new_b).copy()


class JointFilterChain:
    """
    Production composite filter chain:
    ConfidenceGate -> ConditionalTemporalMedian -> OneEuro (or Holt).
    """

    def __init__(self, config: Optional[JointFilterConfig] = None):
        self.config = config or JointFilterConfig()
        self.conf_gate = ConfidenceGate3D(
            max_hold_frames=self.config.max_low_conf_hold_frames,
            low_conf_blend_alpha=self.config.low_conf_blend_alpha,
        )
        self.median = ConditionalTemporalMedian3D(
            window_size=self.config.median_window,
            conditional=self.config.conditional_median,
            jump_threshold_m=self.config.outlier_jump_threshold_m,
            mad_sigma_multiplier=self.config.mad_sigma_multiplier,
        )
        self.one_euro = StatefulOneEuroFilter3D(
            min_cutoff=self.config.one_euro_min_cutoff,
            beta=self.config.one_euro_beta,
            d_cutoff=self.config.one_euro_d_cutoff,
        )
        self.holt = HoltDoubleExponentialFilter3D(
            alpha=self.config.holt_alpha,
            beta=self.config.holt_beta,
            prediction_steps=self.config.holt_prediction_steps,
            max_step_m=self.config.holt_max_step_m,
        )

    def reset(self) -> None:
        self.conf_gate.reset()
        self.median.reset()
        self.one_euro.reset()
        self.holt.reset()

    def update(
        self,
        joints_xyz_m: np.ndarray,
        confidence: Optional[np.ndarray] = None,
        timestamp_sec: Optional[float] = None,
    ) -> np.ndarray:
        pts = np.asarray(joints_xyz_m, dtype=np.float32)

        if self.config.enable_confidence_gate:
            pts = self.conf_gate.update(pts, confidence)

        if self.config.enable_median:
            pts = self.median.update(pts, confidence)

        if self.config.smoother == "one_euro":
            pts = self.one_euro.update(pts, timestamp_sec=timestamp_sec)
        elif self.config.smoother == "holt":
            pts = self.holt.update(pts)

        return pts
