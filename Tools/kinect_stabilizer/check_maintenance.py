"""
Maintenance & Compatibility Auditor for Azure Kinect Sensor SDK + Body Tracking SDK + GPU.

Run directly from terminal:
    python Tools/kinect_stabilizer/check_maintenance.py
"""

from __future__ import annotations

import ctypes
import os
import shutil
import subprocess
import sys
from typing import Dict, List

if __package__ in (None, ""):
    sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..")))
    from kinect_stabilizer.gpu_power_guard import apply_gpu_power_guard
    from kinect_stabilizer.tracker_configurator import resolve_sdk_paths
else:
    from .gpu_power_guard import apply_gpu_power_guard
    from .tracker_configurator import resolve_sdk_paths


def _get_pe_file_version(filepath: Optional[str]) -> str:
    """Reads Windows PE FileVersion string via ctypes `version.dll` without spawning processes."""
    if not filepath or not os.path.isfile(filepath) or sys.platform != "win32":
        return "NO ENCONTRADO"

    try:
        ver_dll = ctypes.windll.version
        size = ver_dll.GetFileVersionInfoSizeW(filepath, None)
        if not size:
            return "DESCONOCIDA"
        buf = ctypes.create_string_buffer(size)
        if not ver_dll.GetFileVersionInfoW(filepath, 0, size, buf):
            return "DESCONOCIDA"

        ptr = ctypes.c_void_p()
        length = ctypes.c_uint()
        if not ver_dll.VerQueryValueW(buf, "\\", ctypes.byref(ptr), ctypes.byref(length)):
            return "DESCONOCIDA"

        class _VS_FIXEDFILEINFO(ctypes.Structure):
            _fields_ = [
                ("dwSignature", ctypes.c_uint32),
                ("dwStrucVersion", ctypes.c_uint32),
                ("dwFileVersionMS", ctypes.c_uint32),
                ("dwFileVersionLS", ctypes.c_uint32),
            ]

        info = ctypes.cast(ptr, ctypes.POINTER(_VS_FIXEDFILEINFO)).contents
        major = (info.dwFileVersionMS >> 16) & 0xFFFF
        minor = info.dwFileVersionMS & 0xFFFF
        build = (info.dwFileVersionLS >> 16) & 0xFFFF
        rev = info.dwFileVersionLS & 0xFFFF
        return f"{major}.{minor}.{build}.{rev}"
    except Exception:
        return "DESCONOCIDA"


def _find_dll(dll_name: str, extra_dirs: List[str]) -> Optional[str]:
    found = shutil.which(dll_name)
    if found:
        return found
    for d in extra_dirs:
        if d and os.path.isfile(os.path.join(d, dll_name)):
            return os.path.join(d, dll_name)
    return None


def _query_nvidia_smi() -> str:
    smi = shutil.which("nvidia-smi")
    if not smi:
        return "nvidia-smi no encontrado en PATH"
    try:
        proc = subprocess.run(
            [smi, "--query-gpu=name,driver_version,memory.total,pstate", "--format=csv,noheader"],
            capture_output=True,
            text=True,
            timeout=3.0,
        )
        if proc.returncode == 0 and proc.stdout.strip():
            return proc.stdout.strip().splitlines()[0]
        return f"nvidia-smi sin acceso o GPU en reposo ({proc.stderr.strip()[:80]})"
    except Exception as ex:
        return f"Error consultando nvidia-smi: {ex}"


def _query_kinect_firmware(sensor_bin_dir: Optional[str]) -> str:
    candidates = [
        r"C:\Program Files\Azure Kinect SDK v1.4.2\tools\AzureKinectFirmwareTool.exe",
        r"C:\Program Files\Azure Kinect SDK v1.4.1\tools\AzureKinectFirmwareTool.exe",
    ]
    if sensor_bin_dir:
        candidates.insert(0, os.path.abspath(os.path.join(sensor_bin_dir, "..", "..", "..", "..", "tools", "AzureKinectFirmwareTool.exe")))
    exe = next((p for p in candidates if os.path.isfile(p)), None)
    if not exe:
        return "AzureKinectFirmwareTool.exe no encontrado"
    try:
        proc = subprocess.run([exe, "-q"], capture_output=True, text=True, timeout=3.5)
        out = (proc.stdout or "") + (proc.stderr or "")
        for line in out.splitlines():
            if any(k in line for k in ("RGB", "Depth", "Audio", "Serial", "No_Device", "0 devices")):
                return " | ".join(l.strip() for l in out.splitlines() if l.strip())[:220]
        return out.strip()[:220] or "Sin respuesta del sensor USB 3.0"
    except Exception as ex:
        return f"No se pudo consultar firmware: {ex}"


def run_maintenance_audit() -> Dict[str, object]:
    if sys.platform == "win32":
        try:
            sys.stdout.reconfigure(encoding="utf-8")
        except Exception:
            pass

    gpu_report = apply_gpu_power_guard()
    sdk = resolve_sdk_paths()
    extra_dirs = [d for d in [sdk.sensor_bin_dir, sdk.body_bin_dir] if d]

    k4a_ver = _get_pe_file_version(sdk.k4a_dll)
    k4abt_ver = _get_pe_file_version(sdk.k4abt_dll)
    dml_path = _find_dll("directml.dll", extra_dirs)
    ort_path = _find_dll("onnxruntime.dll", extra_dirs)
    cudart_path = _find_dll("cudart64_110.dll", extra_dirs)
    cudnn_path = _find_dll("cudnn64_8.dll", extra_dirs)
    trt_path = _find_dll("nvinfer.dll", extra_dirs)

    try:
        import importlib.metadata as meta

        pyk_ver = meta.version("pykinect-azure")
    except Exception:
        pyk_ver = "NO INSTALADO"

    audit = {
        "python": sys.version.split()[0],
        "pykinect_azure": pyk_ver,
        "k4a_dll_version": k4a_ver,
        "k4abt_dll_version": k4abt_ver,
        "directml_dll": _get_pe_file_version(dml_path),
        "onnxruntime_dll": _get_pe_file_version(ort_path),
        "cuda_11_runtime": cudart_path or "NO INSTALADO (DirectML recomendado en Windows)",
        "cudnn_8_runtime": cudnn_path or "NO INSTALADO (Solo requerido para GPU_CUDA/GPU_TENSORRT)",
        "tensorrt_runtime": trt_path or "NO INSTALADO (Solo requerido para GPU_TENSORRT)",
        "selected_dxgi_gpu": f"id={gpu_report.selected_dxgi_id} | {gpu_report.selected_name} ({gpu_report.selected_vram_mb} MB)",
        "nvidia_smi": _query_nvidia_smi(),
        "eco_mode_blocked": gpu_report.eco_mode_hardware_off_detected,
        "firmware": _query_kinect_firmware(sdk.sensor_bin_dir),
    }

    print("=" * 82)
    print("🛠️  AUDITORÍA DE MANTENIMIENTO Y COMPATIBILIDAD — AZURE KINECT + GPU")
    print("=" * 82)
    print(f"• Python / pykinect-azure : {audit['python']} / v{audit['pykinect_azure']}")
    print(f"• Azure Kinect Sensor SDK : k4a.dll v{k4a_ver} (Recomendado: 1.4.1 / 1.4.2)")
    print(f"• Body Tracking SDK       : k4abt.dll v{k4abt_ver} (Recomendado: 1.1.2)")
    print(f"• DirectML / ONNX Runtime : v{audit['directml_dll']} / v{audit['onnxruntime_dll']}")
    print(f"• Modelo ONNX resuelto    : {sdk.model_path or 'NO ENCONTRADO'}")
    print("-" * 82)
    print("🎮 ADAPTADORES DXGI DETECTADOS (ORDEN DE DirectML gpu_device_id):")
    for ad in gpu_report.adapters:
        tag = "  <-- SELECCIONADO" if ad.index == gpu_report.selected_dxgi_id else ""
        print(
            f"   [gpu_device_id={ad.index}] {ad.description} | VRAM={ad.dedicated_vram_mb} MB "
            f"| Vendor=0x{ad.vendor_id:04X}{tag}"
        )
    print(f"• Preferencia Alto Rendim.: Registrada en HKCU para {len(gpu_report.registered_executables)} ejecutable(s)")
    print(f"• Estado nvidia-smi       : {audit['nvidia_smi']}")
    print(f"• CUDA 11.x / cuDNN 8.x   : {audit['cuda_11_runtime']} | {audit['cudnn_8_runtime']}")
    print(f"• Firmware Sensor USB 3.0 : {audit['firmware']}")
    if gpu_report.warnings:
        print("-" * 82)
        for w in gpu_report.warnings:
            print(f"⚠️  {w}")
    else:
        print("-" * 82)
        print("✅ Lista de verificación aprobada: RTX dedicada lista para inferencia DirectML de baja latencia.")
    print("=" * 82)
    return audit


if __name__ == "__main__":
    run_maintenance_audit()
