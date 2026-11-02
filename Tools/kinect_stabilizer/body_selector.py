"""
Persistent Body Selector for Azure Kinect DK.

Replaces naive `get_body(0)` indexing with persistent `body_id` tracking constrained
to the recommended ToF operating window [0.5 m, 3.5 m]. Prevents sudden skeleton swaps
caused by background passersby, mirrors, or secondary IR reflections.
"""

from __future__ import annotations

from dataclasses import dataclass
from typing import List, Optional, Tuple

import numpy as np

K4ABT_JOINT_PELVIS = 0
K4ABT_JOINT_COUNT = 32


@dataclass
class BodyCandidate:
    """Extracted metric skeleton and tracking metadata for a single candidate body."""

    body_id: int
    index_in_frame: int
    joints_xyz_m: np.ndarray        # shape (32, 3), float32 in meters
    joints_quat_wxyz: np.ndarray    # shape (32, 4), float32 quaternion
    joints_confidence: np.ndarray   # shape (32,), int32 in [0..3]
    pelvis_z_m: float
    pelvis_x_m: float


class PersistentBodySelector:
    """
    Maintains lock on the active fighter's `body_id` within [min_z_m, max_z_m].
    Signals `switched_body=True` whenever lock transitions to a new `body_id` so
    downstream temporal filters can reset cleanly without interpolating across two people.
    """

    def __init__(
        self,
        min_z_m: float = 0.50,
        max_z_m: float = 3.50,
        max_abs_x_m: float = 1.35,
        hysteresis_z_margin_m: float = 0.20,
    ):
        self.min_z_m = float(min_z_m)
        self.max_z_m = float(max_z_m)
        self.max_abs_x_m = float(max_abs_x_m)
        self.hysteresis_z_margin_m = float(hysteresis_z_margin_m)
        self.active_body_id: Optional[int] = None

    def reset(self) -> None:
        self.active_body_id = None

    def select_from_candidates(
        self,
        candidates: List[BodyCandidate],
    ) -> Tuple[Optional[BodyCandidate], bool]:
        """
        Returns (chosen_candidate, switched_body).
        """
        if not candidates:
            return None, False

        # 1. Keep locked fighter if still inside operating zone (with hysteresis margin)
        if self.active_body_id is not None:
            for cand in candidates:
                if cand.body_id == self.active_body_id:
                    z_ok = (self.min_z_m - self.hysteresis_z_margin_m) <= cand.pelvis_z_m <= (
                        self.max_z_m + self.hysteresis_z_margin_m
                    )
                    if z_ok:
                        return cand, False
                    break

        # 2. Filter candidates inside recommended [0.5, 3.5] m ToF zone
        in_zone = [
            c
            for c in candidates
            if (self.min_z_m <= c.pelvis_z_m <= self.max_z_m)
            and (abs(c.pelvis_x_m) <= self.max_abs_x_m)
        ]
        pool = in_zone if in_zone else candidates

        # Prefer closest to sensor optical center & nearest Z
        best = min(pool, key=lambda c: c.pelvis_z_m + 0.65 * abs(c.pelvis_x_m))
        switched = (self.active_body_id is not None) and (best.body_id != self.active_body_id)
        self.active_body_id = best.body_id
        return best, switched

    @staticmethod
    def extract_candidates_from_pykinect_frame(body_frame) -> List[BodyCandidate]:
        """
        Extracts all bodies from a `pykinect_azure.k4abt.Frame` preserving xyz (m),
        quaternion (wxyz), confidence_level (0..3), and persistent `body_id`.
        """
        if body_frame is None:
            return []

        num_bodies = int(body_frame.get_num_bodies())
        if num_bodies <= 0:
            return []

        candidates: List[BodyCandidate] = []
        for idx in range(num_bodies):
            body_id = int(body_frame.get_body_id(idx))
            body_obj = body_frame.get_body(idx)
            raw = body_obj.numpy()  # shape (32, 8): [x_mm, y_mm, z_mm, qw, qx, qy, qz, conf]
            xyz_m = (raw[:, 0:3] * 0.001).astype(np.float32)
            quat = raw[:, 3:7].astype(np.float32)
            conf = raw[:, 7].astype(np.int32)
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
        return candidates
