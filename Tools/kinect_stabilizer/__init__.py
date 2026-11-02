"""
Kinect Stabilizer Package for SF3-Kinect-Strike.

Provides production-ready optimization modules for Azure Kinect DK Body Tracking:
- gpu_power_guard: Forces discrete NVIDIA GPU (RTX 3050) even on Windows Battery Saver.
- tracker_configurator: Explicit k4abt_tracker_configuration_t, GPU fallback & Multi-camera sync.
- body_selector: Persistent body_id lock within recommended ToF range [0.5, 3.5] m.
- joint_filters: Confidence gate + Conditional Temporal Median + Stateful One-Euro / Holt filters.
- floor_estimator: Gravity-aligned floor plane detection via IMU + RANSAC depth cloud fitting.
- environment_ir_check: ToF infrared saturation, specular dropout, and range verification.
- async_pipeline: Non-blocking capture/tracker/UDP worker decoupled from OpenCV rendering.
- check_maintenance: SDK, firmware, GPU driver, and CUDA/cuDNN/DirectML compatibility audit.
"""

from .gpu_power_guard import (
    DxgiAdapterInfo,
    GpuGuardReport,
    apply_gpu_power_guard,
    enumerate_dxgi_adapters,
    select_optimal_dxgi_gpu,
)
from .joint_filters import (
    ConditionalTemporalMedian3D,
    HoltDoubleExponentialFilter3D,
    JointFilterChain,
    JointFilterConfig,
    StatefulOneEuroFilter3D,
)
from .body_selector import BodyCandidate, PersistentBodySelector
from .floor_estimator import FloorPlane, FloorPlaneEstimator
from .environment_ir_check import EnvironmentAuditResult, ToFEnvironmentChecker
from .tracker_configurator import (
    ConfiguredBodyTracker,
    SyncRole,
    TrackerBackendResult,
    configure_multi_camera_sync,
    preload_kinect_Runtime_dlls,
)
from .async_pipeline import AsyncKinectWorker, StabilizedFrameSnapshot

__all__ = [
    "DxgiAdapterInfo",
    "GpuGuardReport",
    "apply_gpu_power_guard",
    "enumerate_dxgi_adapters",
    "select_optimal_dxgi_gpu",
    "ConditionalTemporalMedian3D",
    "HoltDoubleExponentialFilter3D",
    "JointFilterChain",
    "JointFilterConfig",
    "StatefulOneEuroFilter3D",
    "BodyCandidate",
    "PersistentBodySelector",
    "FloorPlane",
    "FloorPlaneEstimator",
    "EnvironmentAuditResult",
    "ToFEnvironmentChecker",
    "ConfiguredBodyTracker",
    "SyncRole",
    "TrackerBackendResult",
    "configure_multi_camera_sync",
    "preload_kinect_Runtime_dlls",
    "AsyncKinectWorker",
    "StabilizedFrameSnapshot",
]
