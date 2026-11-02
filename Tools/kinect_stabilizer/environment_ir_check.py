"""
Time-of-Flight (ToF) Environment & Infrared Verification Protocol for Azure Kinect DK.

Diagnoses optical boundary conditions that degrade `k4abt` joint accuracy:
1. Solar / parasitic 940 nm IR saturation (`ir >= 60000` ADU on active/passive IR stream).
2. Specular reflectance dropouts & multipath holes (`depth == 0` in the central combat ROI).
3. Operating range enforcement: Azure Kinect NFOV Unbinned nominal range is [0.50, 3.86] m,
   with recommended body-tracking window [0.50, 3.50] m and full-body combat sweet spot [1.50, 3.20] m.
"""

from __future__ import annotations

from dataclasses import dataclass, field
from typing import List, Literal, Optional

import numpy as np

AuditSeverity = Literal["OK", "WARN", "CRITICAL"]


@dataclass
class EnvironmentAuditResult:
    """Quantitative audit of a single or aggregated ToF depth + IR frame."""

    severity: AuditSeverity
    ir_saturated_pct: float
    roi_invalid_depth_pct: float
    subject_pelvis_z_m: Optional[float]
    in_recommended_tof_range: bool
    in_combat_sweet_spot: bool
    recommendations: List[str] = field(default_factory=list)


class ToFEnvironmentChecker:
    """
    Evaluates depth (`uint16` mm) and active IR (`uint16` ADU) frames against Azure Kinect
    best-practice thresholds. Designed to run either once at startup (`--check-ir`) or
    periodically every N seconds in live gameplay (<0.4 ms overhead on decimated images).
    """

    def __init__(
        self,
        min_tof_z_m: float = 0.50,
        max_tof_z_m: float = 3.50,
        sweet_min_z_m: float = 1.50,
        sweet_max_z_m: float = 3.20,
        ir_saturation_adu: int = 60000,
        warn_ir_sat_pct: float = 0.35,
        crit_ir_sat_pct: float = 1.50,
        warn_roi_invalid_pct: float = 38.0,
        crit_roi_invalid_pct: float = 65.0,
    ):
        self.min_tof_z_m = float(min_tof_z_m)
        self.max_tof_z_m = float(max_tof_z_m)
        self.sweet_min_z_m = float(sweet_min_z_m)
        self.sweet_max_z_m = float(sweet_max_z_m)
        self.ir_saturation_adu = int(ir_saturation_adu)
        self.warn_ir_sat_pct = float(warn_ir_sat_pct)
        self.crit_ir_sat_pct = float(crit_ir_sat_pct)
        self.warn_roi_invalid_pct = float(warn_roi_invalid_pct)
        self.crit_roi_invalid_pct = float(crit_roi_invalid_pct)

    def evaluate(
        self,
        depth_mm: Optional[np.ndarray],
        ir_adu: Optional[np.ndarray],
        pelvis_z_m: Optional[float] = None,
    ) -> EnvironmentAuditResult:
        recs: List[str] = []
        severity: AuditSeverity = "OK"

        ir_sat_pct = 0.0
        if ir_adu is not None and ir_adu.size > 0:
            ir_sub = ir_adu[::2, ::2]
            ir_sat_pct = float(np.count_nonzero(ir_sub >= self.ir_saturation_adu)) * (
                100.0 / float(ir_sub.size)
            )
            if ir_sat_pct >= self.crit_ir_sat_pct:
                severity = "CRITICAL"
                recs.append(
                    f"Saturación IR crítica ({ir_sat_pct:.2f}% píxeles >= {self.ir_saturation_adu} ADU): "
                    "cierra cortinas contra luz solar directa, apaga focos halógenos/incandescentes "
                    "y retira espejos o superficies metálicas frente al sensor."
                )
            elif ir_sat_pct >= self.warn_ir_sat_pct:
                severity = "WARN"
                recs.append(
                    f"Saturación IR moderada ({ir_sat_pct:.2f}%): hay reflejos especulares o entrada parcial de sol."
                )

        roi_invalid_pct = 0.0
        if depth_mm is not None and depth_mm.ndim == 2 and depth_mm.size > 0:
            h, w = depth_mm.shape
            # Central 60% ROI where the fighter stands
            y0, y1 = int(h * 0.15), int(h * 0.85)
            x0, x1 = int(w * 0.20), int(w * 0.80)
            roi = depth_mm[y0:y1:2, x0:x1:2]
            if roi.size > 0:
                roi_invalid_pct = float(np.count_nonzero(roi == 0)) * (100.0 / float(roi.size))
                if roi_invalid_pct >= self.crit_roi_invalid_pct:
                    severity = "CRITICAL"
                    recs.append(
                        f"Pérdida severa de profundidad ToF en zona central ({roi_invalid_pct:.1f}% inválida): "
                        "revisa si la lente del Kinect está obstruida, si el fondo está a >3.86 m sin sujeto "
                        "o si el piso/ropa negra brillante absorbe el láser de 940 nm."
                    )
                elif roi_invalid_pct >= self.warn_roi_invalid_pct and severity == "OK":
                    severity = "WARN"
                    recs.append(
                        f"Huecos de profundidad moderados ({roi_invalid_pct:.1f}%): evita esquinas cerradas "
                        "(error multipath) y pisos cerámicos tipo espejo (usa tapete mate si los tobillos tiemblan)."
                    )

        in_tof = True
        in_sweet = True
        if pelvis_z_m is not None and pelvis_z_m > 0.01:
            in_tof = self.min_tof_z_m <= pelvis_z_m <= self.max_tof_z_m
            in_sweet = self.sweet_min_z_m <= pelvis_z_m <= self.sweet_max_z_m
            if not in_tof:
                severity = "CRITICAL"
                recs.append(
                    f"Jugador fuera del rango operativo ToF ({pelvis_z_m:.2f} m; permitido "
                    f"{self.min_tof_z_m:.1f}–{self.max_tof_z_m:.1f} m en NFOV)."
                )
            elif not in_sweet:
                if severity == "OK":
                    severity = "WARN"
                recs.append(
                    f"Distancia subóptima para cuerpo completo ({pelvis_z_m:.2f} m); "
                    f"ubícate entre {self.sweet_min_z_m:.1f} m y {self.sweet_max_z_m:.1f} m para ver cabeza y pies sin recorte."
                )

        return EnvironmentAuditResult(
            severity=severity,
            ir_saturated_pct=round(ir_sat_pct, 3),
            roi_invalid_depth_pct=round(roi_invalid_pct, 2),
            subject_pelvis_z_m=round(pelvis_z_m, 3) if pelvis_z_m is not None else None,
            in_recommended_tof_range=in_tof,
            in_combat_sweet_spot=in_sweet,
            recommendations=recs,
        )
