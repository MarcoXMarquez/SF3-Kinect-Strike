"""
GPU Power & Adapter Guard for Hybrid Laptops (AMD Radeon iGPU + NVIDIA RTX dGPU).

Automates three user-mode mechanisms (no Administrator rights required) so Azure Kinect
Body Tracking always runs on the discrete NVIDIA GPU even when Windows Battery Saver is on:
1. DirectX 12 per-application High-Performance preference in HKCU\\Software\\Microsoft\\DirectX\\UserGpuPreferences
   (GpuPreference=2;).
2. NVIDIA Optimus High-Performance environment shims before loading k4abt.dll / onnxruntime.dll.
3. Live IDXGIFactory1::EnumAdapters1 enumeration to resolve the exact DXGI gpu_device_id of
   VendorId 0x10DE (NVIDIA), avoiding DXGI adapter 0 when adapter 0 is an integrated GPU.
4. Detection of hardware MUX/ACPI power-off (e.g., ASUS Eco Mode where the PCIe slot is off).
"""

from __future__ import annotations

import ctypes
from ctypes import wintypes
from dataclasses import dataclass, field
import os
import subprocess
import sys
from typing import List, Optional

VENDOR_NVIDIA = 0x10DE
VENDOR_AMD = 0x1002
VENDOR_INTEL = 0x8086
VENDOR_MICROSOFT_BASIC = 0x1414
DXGI_ADAPTER_FLAG_SOFTWARE = 2


@dataclass(frozen=True)
class DxgiAdapterInfo:
    """Metadata of a DirectX Graphics Infrastructure (DXGI) adapter."""

    index: int
    description: str
    vendor_id: int
    device_id: int
    dedicated_vram_mb: int
    flags: int

    @property
    def is_software(self) -> bool:
        return bool(self.flags & DXGI_ADAPTER_FLAG_SOFTWARE) or (
            self.vendor_id == VENDOR_MICROSOFT_BASIC
        )

    @property
    def is_nvidia(self) -> bool:
        return self.vendor_id == VENDOR_NVIDIA


@dataclass
class GpuGuardReport:
    """Result of applying GPU power preferences and selecting the optimal adapter."""

    adapters: List[DxgiAdapterInfo] = field(default_factory=list)
    selected_dxgi_id: int = 0
    selected_name: str = "Default Adapter 0"
    selected_vram_mb: int = 0
    is_discrete_nvidia_active: bool = False
    eco_mode_hardware_off_detected: bool = False
    registered_executables: List[str] = field(default_factory=list)
    warnings: List[str] = field(default_factory=list)


class _DXGI_ADAPTER_DESC1(ctypes.Structure):
    _fields_ = [
        ("Description", ctypes.c_wchar * 128),
        ("VendorId", wintypes.UINT),
        ("DeviceId", wintypes.UINT),
        ("SubSysId", wintypes.UINT),
        ("Revision", wintypes.UINT),
        ("DedicatedVideoMemory", ctypes.c_size_t),
        ("DedicatedSystemMemory", ctypes.c_size_t),
        ("SharedSystemMemory", ctypes.c_size_t),
        ("AdapterLuid", wintypes.DWORD * 2),
        ("Flags", wintypes.UINT),
    ]


def _release_com_ptr(ptr: ctypes.c_void_p) -> None:
    """Calls IUnknown::Release (vtable slot 2) on a non-null COM interface pointer."""
    if not ptr or not ptr.value:
        return
    try:
        vtable = ctypes.cast(
            ctypes.cast(ptr, ctypes.POINTER(ctypes.c_void_p))[0],
            ctypes.POINTER(ctypes.c_void_p),
        )
        release_fn = ctypes.WINFUNCTYPE(wintypes.ULONG, ctypes.c_void_p)(vtable[2])
        release_fn(ptr)
    except Exception:
        pass


def enumerate_dxgi_adapters(max_adapters: int = 8) -> List[DxgiAdapterInfo]:
    """
    Enumerates DXGI adapters in the exact order used by DirectML (gpu_device_id).
    Returns an empty list on non-Windows platforms or if dxgi.dll is unavailable.
    """
    if sys.platform != "win32":
        return []

    adapters: List[DxgiAdapterInfo] = []
    factory = ctypes.c_void_p()
    try:
        dxgi = ctypes.windll.dxgi
        # IID_IDXGIFactory1 = {770aae78-f26f-4dba-a829-253c83d1b387}
        iid_factory1 = (ctypes.c_ubyte * 16)(
            0x78, 0xAE, 0x0A, 0x77,
            0x6F, 0xF2, 0xBA, 0x4D,
            0xA8, 0x29, 0x25, 0x3C, 0x83, 0xD1, 0xB3, 0x87,
        )
        hr = dxgi.CreateDXGIFactory1(ctypes.byref(iid_factory1), ctypes.byref(factory))
        if hr != 0 or not factory.value:
            return []

        factory_vt = ctypes.cast(
            ctypes.cast(factory, ctypes.POINTER(ctypes.c_void_p))[0],
            ctypes.POINTER(ctypes.c_void_p),
        )
        # IDXGIFactory1::EnumAdapters1 is vtable slot 12
        enum_adapters1 = ctypes.WINFUNCTYPE(
            ctypes.c_long,
            ctypes.c_void_p,
            wintypes.UINT,
            ctypes.POINTER(ctypes.c_void_p),
        )(factory_vt[12])

        for idx in range(max_adapters):
            adapter = ctypes.c_void_p()
            hr_enum = enum_adapters1(factory, idx, ctypes.byref(adapter))
            if hr_enum != 0 or not adapter.value:
                break
            try:
                adapter_vt = ctypes.cast(
                    ctypes.cast(adapter, ctypes.POINTER(ctypes.c_void_p))[0],
                    ctypes.POINTER(ctypes.c_void_p),
                )
                # IDXGIAdapter1::GetDesc1 is vtable slot 10
                get_desc1 = ctypes.WINFUNCTYPE(
                    ctypes.c_long,
                    ctypes.c_void_p,
                    ctypes.POINTER(_DXGI_ADAPTER_DESC1),
                )(adapter_vt[10])
                desc = _DXGI_ADAPTER_DESC1()
                if get_desc1(adapter, ctypes.byref(desc)) == 0:
                    adapters.append(
                        DxgiAdapterInfo(
                            index=idx,
                            description=desc.Description.strip(),
                            vendor_id=int(desc.VendorId),
                            device_id=int(desc.DeviceId),
                            dedicated_vram_mb=int(desc.DedicatedVideoMemory // (1024 * 1024)),
                            flags=int(desc.Flags),
                        )
                    )
            finally:
                _release_com_ptr(adapter)
    except Exception:
        return adapters
    finally:
        _release_com_ptr(factory)

    return adapters


def select_optimal_dxgi_gpu(
    adapters: Optional[List[DxgiAdapterInfo]] = None,
    prefer_vendor: int = VENDOR_NVIDIA,
) -> Optional[DxgiAdapterInfo]:
    """
    Selects the best hardware GPU from DXGI adapters:
    1. Preferred discrete vendor (default: NVIDIA 0x10DE) with highest dedicated VRAM.
    2. Otherwise, any non-software hardware GPU with highest dedicated VRAM.
    """
    if adapters is None:
        adapters = enumerate_dxgi_adapters()

    hw_adapters = [a for a in adapters if not a.is_software]
    if not hw_adapters:
        return adapters[0] if adapters else None

    preferred = [a for a in hw_adapters if a.vendor_id == prefer_vendor]
    if preferred:
        # Note: Windows 11 may list a duplicate virtual adapter after the primary; pick the first max-VRAM match
        best_vram = max(a.dedicated_vram_mb for a in preferred)
        for a in preferred:
            if a.dedicated_vram_mb == best_vram:
                return a

    best_vram = max(a.dedicated_vram_mb for a in hw_adapters)
    for a in hw_adapters:
        if a.dedicated_vram_mb == best_vram:
            return a
    return hw_adapters[0]


def _register_directx_high_perf_preference(executable_paths: List[str]) -> List[str]:
    """
    Registers executables in HKCU\\Software\\Microsoft\\DirectX\\UserGpuPreferences
    with 'GpuPreference=2;' (High Performance GPU), overriding Windows Battery Saver
    demotion without requiring Administrator privileges.
    """
    if sys.platform != "win32":
        return []

    registered: List[str] = []
    try:
        import winreg

        key_path = r"Software\Microsoft\DirectX\UserGpuPreferences"
        with winreg.CreateKeyEx(
            winreg.HKEY_CURRENT_USER,
            key_path,
            0,
            winreg.KEY_READ | winreg.KEY_WRITE,
        ) as key:
            for raw_path in executable_paths:
                if not raw_path:
                    continue
                norm_path = os.path.normpath(os.path.abspath(raw_path))
                if not os.path.exists(norm_path):
                    continue
                desired = "GpuPreference=2;"
                try:
                    existing, _ = winreg.QueryValueEx(key, norm_path)
                except FileNotFoundError:
                    existing = ""

                if "GpuPreference=2;" not in str(existing):
                    winreg.SetValueEx(key, norm_path, 0, winreg.REG_SZ, desired)
                registered.append(norm_path)
    except Exception:
        pass

    return registered


def _detect_asus_eco_mode_dgpu_off() -> bool:
    """
    Checks if an NVIDIA display device exists in PnP with Status != 'OK'
    (typical when ASUS Armoury Crate / G-Helper Eco Mode cuts PCIe slot power).
    """
    if sys.platform != "win32":
        return False

    try:
        cmd = [
            "powershell",
            "-NoProfile",
            "-NonInteractive",
            "-Command",
            (
                "Get-PnpDevice -Class Display -ErrorAction SilentlyContinue | "
                "Where-Object { $_.FriendlyName -match 'NVIDIA' -and $_.Status -ne 'OK' } | "
                "Select-Object -First 1 -ExpandProperty Status"
            ),
        ]
        proc = subprocess.run(
            cmd,
            capture_output=True,
            text=True,
            timeout=3.5,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )
        return bool(proc.stdout and proc.stdout.strip())
    except Exception:
        return False


def apply_gpu_power_guard(extra_executables: Optional[List[str]] = None) -> GpuGuardReport:
    """
    Applies all user-mode GPU power overrides and returns the resolved DXGI target adapter.
    Safe to call at the very start of any Python script before loading k4abt.dll.
    """
    report = GpuGuardReport()

    if sys.platform == "win32":
        # Wake NVIDIA Optimus shim for current & child native modules
        os.environ.setdefault("SHIM_MCCOMPAT", "0x800000001")
        os.environ.setdefault("CUDA_MODULE_LOADING", "LAZY")

        exe_candidates = [sys.executable]
        # Also include pythonw.exe next to python.exe if present
        pyw = os.path.join(os.path.dirname(sys.executable), "pythonw.exe")
        if os.path.exists(pyw):
            exe_candidates.append(pyw)
        if extra_executables:
            exe_candidates.extend(extra_executables)

        report.registered_executables = _register_directx_high_perf_preference(exe_candidates)

    adapters = enumerate_dxgi_adapters()
    report.adapters = adapters

    chosen = select_optimal_dxgi_gpu(adapters, prefer_vendor=VENDOR_NVIDIA)
    if chosen is not None:
        report.selected_dxgi_id = chosen.index
        report.selected_name = chosen.description
        report.selected_vram_mb = chosen.dedicated_vram_mb
        report.is_discrete_nvidia_active = chosen.is_nvidia

    if sys.platform == "win32" and not report.is_discrete_nvidia_active:
        if _detect_asus_eco_mode_dgpu_off():
            report.eco_mode_hardware_off_detected = True
            report.warnings.append(
                "La GPU dedicada NVIDIA está apagada eléctricamente por Modo Eco (Armoury Crate / G-Helper). "
                "Cambia el modo de GPU a 'Estándar' una sola vez para que el proyecto pueda despertarla "
                "automáticamente incluso usando batería."
            )
        else:
            report.warnings.append(
                f"No se detectó GPU NVIDIA activa en DXGI; usando '{report.selected_name}' "
                f"(gpu_device_id={report.selected_dxgi_id})."
            )

    return report
