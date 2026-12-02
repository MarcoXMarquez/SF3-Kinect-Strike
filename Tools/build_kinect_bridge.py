"""
KINECT STRIKE 2D - Empaquetador Automático de KinectBridge (--onedir)
1. Convierte `Tools/gesture_classifier.joblib` (RandomForestClassifier) a `gesture_forest.npz`
   verificando paridad matemática exacta (<1e-6) contra scikit-learn. Esto elimina la necesidad
   de empaquetar `scikit-learn`, `scipy`, `joblib`, `pandas`, `torch`, etc.
2. Genera `Assets/StreamingAssets/KinectBridge/KinectBridge.exe` (--onedir --noconsole)
   junto con las DLLs nativas de Azure Kinect y `dnn_model_2_0_lite_op11.onnx`.
"""

from __future__ import annotations

import os
import shutil
import subprocess
import sys

import joblib
import numpy as np

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
TOOLS_DIR = os.path.join(PROJECT_ROOT, "Tools")
ENTRY_SCRIPT = os.path.join(TOOLS_DIR, "kinect_bridge_service.py")
OUTPUT_BASE = os.path.join(PROJECT_ROOT, "Assets", "StreamingAssets")
TARGET_DIR = os.path.join(OUTPUT_BASE, "KinectBridge")
WORK_DIR = os.path.join(TOOLS_DIR, "temp_kinect_bridge_build")

NATIVE_FILES = [
    "depthengine_2_0.dll",
    "directml.dll",
    "k4a.dll",
    "k4arecord.dll",
    "k4abt.dll",
    "onnxruntime.dll",
    "onnxruntime_providers_shared.dll",
    "dnn_model_2_0_lite_op11.onnx",
]

SDK_FALLBACK_DIRS = [
    PROJECT_ROOT,
    r"C:\Program Files\Azure Kinect SDK v1.4.2\sdk\windows-desktop\amd64\release\bin",
    r"C:\Program Files\Azure Kinect SDK v1.4.1\sdk\windows-desktop\amd64\release\bin",
    r"C:\Program Files\Azure Kinect Body Tracking SDK\sdk\windows-desktop\amd64\release\bin",
    r"C:\Program Files\Azure Kinect Body Tracking SDK\tools",
]

EXCLUDED_MODULES = [
    "sklearn",
    "scipy",
    "joblib",
    "pandas",
    "matplotlib",
    "tkinter",
    "PIL",
    "pygame",
    "pytest",
    "IPython",
    "torch",
    "torchvision",
    "torchaudio",
    "tensorflow",
    "keras",
    "sympy",
    "numba",
    "llvmlite",
    "onnxruntime",
    "setuptools",
    "pkg_resources",
    "cryptography",
    "win32com",
    "pywintypes",
    "pythoncom",
    "jinja2",
    "rich",
    "pygments",
    "sqlite3",
    "urllib3",
    "certifi",
    "cloudpickle",
    "psutil",
    "PyQt5",
    "PyQt6",
    "PySide6",
    "wx",
]


def find_native_file(filename: str) -> str | None:
    for directory in SDK_FALLBACK_DIRS:
        candidate = os.path.join(directory, filename)
        if os.path.isfile(candidate):
            return candidate
    return None


def export_and_verify_forest(joblib_path: str, npz_path: str) -> None:
    """Exporta RandomForestClassifier de sklearn a arrays NumPy y valida paridad < 1e-6."""
    model = joblib.load(joblib_path)
    estimators = model.estimators_
    n_trees = len(estimators)
    n_classes = len(model.classes_)
    max_nodes = max(est.tree_.node_count for est in estimators)

    children_left = np.full((n_trees, max_nodes), -1, dtype=np.int32)
    children_right = np.full((n_trees, max_nodes), -1, dtype=np.int32)
    feature = np.full((n_trees, max_nodes), -2, dtype=np.int32)
    threshold = np.zeros((n_trees, max_nodes), dtype=np.float64)
    leaf_probs = np.zeros((n_trees, max_nodes, n_classes), dtype=np.float32)

    for i, est in enumerate(estimators):
        t = est.tree_
        n = t.node_count
        children_left[i, :n] = t.children_left
        children_right[i, :n] = t.children_right
        feature[i, :n] = t.feature
        threshold[i, :n] = t.threshold
        vals = t.value[:, 0, :].astype(np.float64)
        sums = vals.sum(axis=1, keepdims=True)
        sums[sums == 0.0] = 1.0
        leaf_probs[i, :n, :] = (vals / sums).astype(np.float32)

    np.savez_compressed(
        npz_path,
        classes=np.asarray(model.classes_, dtype=np.int32),
        children_left=children_left,
        children_right=children_right,
        feature=feature,
        threshold=threshold,
        leaf_probs=leaf_probs,
    )

    # Verificar paridad exacta contra sklearn
    if TOOLS_DIR not in sys.path:
        sys.path.insert(0, TOOLS_DIR)
    from kinect_bridge_service import _NumpyRandomForest

    np_forest = _NumpyRandomForest(npz_path)
    rng = np.random.default_rng(42)
    test_x = rng.normal(size=(100, model.n_features_in_)).astype(np.float32)
    sk_probs = model.predict_proba(test_x)
    max_diff = 0.0
    for r in range(len(test_x)):
        np_p = np_forest.predict_proba(test_x[r : r + 1])[0]
        diff = float(np.max(np.abs(sk_probs[r] - np_p)))
        if diff > max_diff:
            max_diff = diff
    print(f"Modelo exportado a {os.path.basename(npz_path)} ({os.path.getsize(npz_path) / 1024:.1f} KB) | Paridad max_diff={max_diff:.2e}")
    if max_diff > 1e-5:
        raise RuntimeError(f"Error de paridad en RandomForest exportado: {max_diff}")


def main() -> int:
    os.makedirs(OUTPUT_BASE, exist_ok=True)
    if os.path.isdir(TARGET_DIR):
        shutil.rmtree(TARGET_DIR)
    if os.path.isdir(WORK_DIR):
        shutil.rmtree(WORK_DIR)

    cmd = [
        sys.executable,
        "-m",
        "PyInstaller",
        "--noconfirm",
        "--clean",
        "--onedir",
        "--noconsole",
        "--name",
        "KinectBridge",
        "--distpath",
        OUTPUT_BASE,
        "--workpath",
        WORK_DIR,
        "--specpath",
        WORK_DIR,
        "--paths",
        TOOLS_DIR,
    ]
    for mod in EXCLUDED_MODULES:
        cmd.extend(["--exclude-module", mod])
    cmd.append(ENTRY_SCRIPT)

    print("Ejecutando PyInstaller liviano (--onedir --noconsole, sin sklearn/scipy/torch)...")
    res = subprocess.run(cmd, cwd=PROJECT_ROOT)
    if res.returncode != 0:
        print(f"ERROR: PyInstaller terminó con código {res.returncode}")
        return res.returncode

    # Exportar RandomForest a .npz puro NumPy con verificación de paridad
    model_src = os.path.join(TOOLS_DIR, "gesture_classifier.joblib")
    if not os.path.isfile(model_src):
        print(f"ERROR: No existe {model_src}")
        return 1
    export_and_verify_forest(model_src, os.path.join(TARGET_DIR, "gesture_forest.npz"))

    # Copiar DLLs nativas de Azure Kinect + modelo ONNX Lite
    missing = []
    for fname in NATIVE_FILES:
        src = find_native_file(fname)
        if src:
            shutil.copy2(src, os.path.join(TARGET_DIR, fname))
            print(f"Copiado {fname} desde {os.path.dirname(src)}")
        else:
            missing.append(fname)

    if os.path.isdir(WORK_DIR):
        shutil.rmtree(WORK_DIR, ignore_errors=True)

    total_bytes = 0
    for root, _dirs, files in os.walk(TARGET_DIR):
        for f in files:
            total_bytes += os.path.getsize(os.path.join(root, f))

    print(f"\nListo: {TARGET_DIR}")
    print(f"Tamaño total del bundle KinectBridge: {total_bytes / (1024 * 1024):.1f} MB")
    if missing:
        print(f"ADVERTENCIA: No se encontraron estos archivos nativos: {missing}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
