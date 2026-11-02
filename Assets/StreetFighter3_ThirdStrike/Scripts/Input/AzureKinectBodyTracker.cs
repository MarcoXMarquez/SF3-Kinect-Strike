using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using Microsoft.Azure.Kinect.Sensor;
using Microsoft.Azure.Kinect.BodyTracking;

/// <summary>
/// Controlador principal optimizado de Azure Kinect DK para Unity.
/// - Fuerza preferencia de GPU dedicada (NVIDIA RTX) incluso en ahorro de batería.
/// - Auto-detecta el índice DXGI real del adaptador NVIDIA (0x10DE) para DirectML.
/// - Ejecuta captura no bloqueante con timeout finito, persistencia por Body.Id en [0.5, 3.5]m
///   y filtrado matemático articular (KinectJointFilterChain: Mediana + One-Euro / Holt).
/// - Soporta configuración Standalone (1 sensor) y sincronización Master/Subordinate (Jack 3.5mm).
/// </summary>
public class AzureKinectBodyTracker : MonoBehaviour
{
    private const uint VendorIdNvidia = 0x10DE;
    private const int MinOpticalTofOffsetUsec = 160;
    private const uint InvalidBodyId = 0xFFFFFFFF;

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool SetDllDirectory(string lpPathName);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string lpLibFileName);

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegCreateKeyExW(
        UIntPtr hKey,
        string lpSubKey,
        uint Reserved,
        string lpClass,
        uint dwOptions,
        uint samDesired,
        IntPtr lpSecurityAttributes,
        out IntPtr phkResult,
        out uint lpdwDisposition);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegSetValueExW(
        IntPtr hKey,
        string lpValueName,
        uint Reserved,
        uint dwType,
        string lpData,
        uint cbData);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern int RegCloseKey(IntPtr hKey);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public UIntPtr DedicatedVideoMemory;
        public UIntPtr DedicatedSystemMemory;
        public UIntPtr SharedSystemMemory;
        public uint AdapterLuidLow;
        public int AdapterLuidHigh;
        public uint Flags;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters1Delegate(IntPtr thisPtr, uint index, out IntPtr ppAdapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1Delegate(IntPtr thisPtr, out DxgiAdapterDesc1 pDesc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReleaseComDelegate(IntPtr thisPtr);
#endif

    [Header("Conexión con Adaptador de Entrada y Filtros")]
    [SerializeField] private AzureKinectInput targetInput;
    [SerializeField] private KinectJointFilterChain jointFilterChain;

    [Header("Configuración Óptima del Sensor ToF")]
    [SerializeField] private DepthMode depthMode = DepthMode.NFOV_Unbinned;
    [SerializeField] private ColorResolution colorResolution = ColorResolution.Off;
    [SerializeField] private FPS cameraFps = FPS.FPS30;
    [SerializeField, Range(1, 20)] private int captureTimeoutMs = 5;

    [Header("Rango Operativo ToF y Persistencia de Jugador")]
    [SerializeField] private float minOperatingZ = 0.50f;
    [SerializeField] private float maxOperatingZ = 3.50f;
    [SerializeField] private float maxLateralX = 1.35f;

    [Header("Aceleración por GPU y Modelo Neuronal")]
    [SerializeField] private TrackerProcessingMode preferredProcessingMode = TrackerProcessingMode.DirectML;
    [Tooltip("-1 = auto-detectar adaptador discreto NVIDIA (0x10DE) mediante DXGI.")]
    [SerializeField] private int explicitGpuDeviceId = -1;
    [SerializeField] private bool preferLiteModel = true;
    [Tooltip("Se mantiene en 0.0 para no duplicar latencia con KinectJointFilterChain.")]
    [SerializeField, Range(0f, 1f)] private float sdkTemporalSmoothing = 0.0f;

    [Header("Sincronización Física Multicámara (Jack 3.5mm)")]
    [SerializeField] private WiredSyncMode wiredSyncMode = WiredSyncMode.Standalone;
    [SerializeField, Range(1, 8)] private int subordinateIndex = 1;
    [SerializeField] private int depthDelayOffColorUsec = 0;

    [Header("Telemetría de Salud (Solo Lectura)")]
    [SerializeField] private string activeBackendSummary = "No inicializado";
    [SerializeField] private uint lockedBodyId = InvalidBodyId;
    [SerializeField] private int captureTimeouts = 0;
    [SerializeField] private int runtimeErrors = 0;

    [Header("Visualización de Diagnóstico")]
    [SerializeField] private bool drawGizmos = true;
    [SerializeField] private float jointGizmoRadius = 0.04f;
    [SerializeField] private Color skeletonColor = Color.cyan;

    private Device kinectDevice;
    private Tracker bodyTracker;
    private IKinectJointFilter activeFilter;
    private bool isInitialized = false;

    private Skeleton currentSkeleton;
    private bool hasValidBody = false;
    private float lastErrorLogTime = -999f;

    public bool IsInitialized => isInitialized;
    public bool HasDetectedBody => hasValidBody;
    public string ActiveBackendSummary => activeBackendSummary;
    public uint LockedBodyId => lockedBodyId;

    private void Awake()
    {
        if (targetInput == null)
        {
            TryGetComponent(out targetInput);
        }

        if (jointFilterChain == null)
        {
            TryGetComponent(out jointFilterChain);
            if (jointFilterChain == null)
            {
                jointFilterChain = gameObject.AddComponent<KinectJointFilterChain>();
            }
        }
        activeFilter = jointFilterChain;

        ApplyWindowsDiscreteGpuGuard();
        PreloadNativeLibraries();
    }

    private void ApplyWindowsDiscreteGpuGuard()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        try
        {
            Environment.SetEnvironmentVariable("SHIM_MCCOMPAT", "0x800000001");
            Environment.SetEnvironmentVariable("CUDA_MODULE_LOADING", "LAZY");

            string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            if (!string.IsNullOrEmpty(exePath))
            {
                // HKCU = 0x80000001, KEY_WRITE = 0x20006, REG_SZ = 1
                UIntPtr hkcu = new UIntPtr(0x80000001u);
                if (RegCreateKeyExW(
                        hkcu,
                        @"Software\Microsoft\DirectX\UserGpuPreferences",
                        0,
                        null,
                        0,
                        0x20006u,
                        IntPtr.Zero,
                        out IntPtr hKey,
                        out _) == 0 && hKey != IntPtr.Zero)
                {
                    const string prefValue = "GpuPreference=2;";
                    uint byteCount = (uint)((prefValue.Length + 1) * 2);
                    RegSetValueExW(hKey, exePath, 0, 1u, prefValue, byteCount);
                    RegCloseKey(hKey);
                }
            }
        }
        catch (Exception)
        {
            // No bloquear inicialización si el entorno restringe acceso al registro de usuario
        }
#endif
    }

    private int ResolveOptimalDxgiGpuId(out string adapterLabel)
    {
        adapterLabel = "Default Adapter 0";
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        IntPtr factory = IntPtr.Zero;
        try
        {
            Guid iidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            if (CreateDXGIFactory1(ref iidFactory1, out factory) != 0 || factory == IntPtr.Zero)
            {
                return 0;
            }

            IntPtr factoryVTable = Marshal.ReadIntPtr(factory);
            IntPtr enumPtr = Marshal.ReadIntPtr(factoryVTable, 12 * IntPtr.Size);
            EnumAdapters1Delegate enumAdapters1 = Marshal.GetDelegateForFunctionPointer<EnumAdapters1Delegate>(enumPtr);

            int bestIndex = 0;
            ulong bestVram = 0;
            bool foundNvidia = false;

            for (uint i = 0; i < 8; i++)
            {
                if (enumAdapters1(factory, i, out IntPtr adapter) != 0 || adapter == IntPtr.Zero)
                {
                    break;
                }

                try
                {
                    IntPtr adapterVTable = Marshal.ReadIntPtr(adapter);
                    IntPtr getDescPtr = Marshal.ReadIntPtr(adapterVTable, 10 * IntPtr.Size);
                    GetDesc1Delegate getDesc1 = Marshal.GetDelegateForFunctionPointer<GetDesc1Delegate>(getDescPtr);

                    if (getDesc1(adapter, out DxgiAdapterDesc1 desc) == 0)
                    {
                        bool isSoftware = (desc.Flags & 2u) != 0 || desc.VendorId == 0x1414u;
                        if (isSoftware) continue;

                        ulong vramMb = desc.DedicatedVideoMemory.ToUInt64() / (1024UL * 1024UL);
                        bool isNvidia = desc.VendorId == VendorIdNvidia;

                        if ((isNvidia && !foundNvidia) ||
                            (isNvidia == foundNvidia && vramMb > bestVram))
                        {
                            foundNvidia = isNvidia;
                            bestVram = vramMb;
                            bestIndex = (int)i;
                            adapterLabel = $"{desc.Description} ({vramMb} MB)";
                        }
                    }
                }
                finally
                {
                    ReleaseComObject(adapter);
                }
            }

            return bestIndex;
        }
        catch (Exception)
        {
            return 0;
        }
        finally
        {
            ReleaseComObject(factory);
        }
#else
        return 0;
#endif
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    private static void ReleaseComObject(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return;
        try
        {
            IntPtr vtable = Marshal.ReadIntPtr(ptr);
            IntPtr releasePtr = Marshal.ReadIntPtr(vtable, 2 * IntPtr.Size);
            ReleaseComDelegate release = Marshal.GetDelegateForFunctionPointer<ReleaseComDelegate>(releasePtr);
            release(ptr);
        }
        catch (Exception)
        {
        }
    }
#endif

    private static string ResolveSdkBinDirectory(string envVarName, string[] fallbacks, string requiredDll)
    {
        string fromEnv = Environment.GetEnvironmentVariable(envVarName);
        if (!string.IsNullOrEmpty(fromEnv) && File.Exists(Path.Combine(fromEnv, requiredDll)))
        {
            return fromEnv;
        }

        for (int i = 0; i < fallbacks.Length; i++)
        {
            string candidate = fallbacks[i];
            if (!string.IsNullOrEmpty(candidate) && File.Exists(Path.Combine(candidate, requiredDll)))
            {
                return candidate;
            }
        }
        return null;
    }

    private void PreloadNativeLibraries()
    {
        try
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string sensorSdkBin = ResolveSdkBinDirectory(
                "AZURE_KINECT_SDK_BIN",
                new[]
                {
                    @"C:\Program Files\Azure Kinect SDK v1.4.2\sdk\windows-desktop\amd64\release\bin",
                    @"C:\Program Files\Azure Kinect SDK v1.4.1\sdk\windows-desktop\amd64\release\bin",
                    projectRoot
                },
                "k4a.dll");

            string bodySdkBin = ResolveSdkBinDirectory(
                "AZURE_KINECT_BODY_SDK_BIN",
                new[]
                {
                    @"C:\Program Files\Azure Kinect Body Tracking SDK\sdk\windows-desktop\amd64\release\bin",
                    @"C:\Program Files\Azure Kinect Body Tracking SDK\tools",
                    projectRoot
                },
                "k4abt.dll");

            if (!string.IsNullOrEmpty(sensorSdkBin))
            {
                SetDllDirectory(sensorSdkBin);
                LoadLibrary(Path.Combine(sensorSdkBin, "depthengine_2_0.dll"));
                LoadLibrary(Path.Combine(sensorSdkBin, "k4a.dll"));
            }

            if (!string.IsNullOrEmpty(bodySdkBin))
            {
                SetDllDirectory(bodySdkBin);
                LoadLibrary(Path.Combine(bodySdkBin, "directml.dll"));
                LoadLibrary(Path.Combine(bodySdkBin, "onnxruntime.dll"));
                LoadLibrary(Path.Combine(bodySdkBin, "onnxruntime_providers_shared.dll"));
                LoadLibrary(Path.Combine(bodySdkBin, "k4abt.dll"));
            }

            SetDllDirectory(projectRoot);
            Debug.Log("[AzureKinectBodyTracker] Librerías nativas pre-cargadas con guardia de GPU dedicada.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AzureKinectBodyTracker] Advertencia al pre-cargar librerías nativas: {ex.Message}");
        }
    }

    private void Start()
    {
        InitializeKinect();
    }

    private void InitializeKinect()
    {
        try
        {
            int deviceCount = Device.GetInstalledCount();
            if (deviceCount == 0)
            {
                Debug.LogWarning("[AzureKinectBodyTracker] No se detectó ningún Azure Kinect conectado por USB 3.0.");
                return;
            }

            kinectDevice = Device.Open(0);
            Debug.Log($"[AzureKinectBodyTracker] Sensor abierto (Serial: {kinectDevice.SerialNum}).");

            TimeSpan subordinateDelay = (wiredSyncMode == WiredSyncMode.Subordinate)
                ? TimeSpan.FromTicks(Math.Max(1, subordinateIndex) * MinOpticalTofOffsetUsec * 10L)
                : TimeSpan.Zero;

            DeviceConfiguration deviceConfig = new DeviceConfiguration
            {
                CameraFPS = cameraFps,
                ColorResolution = colorResolution,
                DepthMode = depthMode,
                SynchronizedImagesOnly = (colorResolution != ColorResolution.Off && wiredSyncMode != WiredSyncMode.Standalone),
                WiredSyncMode = wiredSyncMode,
                SuboridinateDelayOffMaster = subordinateDelay,
                DepthDelayOffColor = TimeSpan.FromTicks(depthDelayOffColorUsec * 10L)
            };

            kinectDevice.StartCameras(deviceConfig);

            Calibration calibration = kinectDevice.GetCalibration(deviceConfig.DepthMode, deviceConfig.ColorResolution);

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string bodySdkBin = @"C:\Program Files\Azure Kinect Body Tracking SDK\sdk\windows-desktop\amd64\release\bin";
            string primaryModelName = preferLiteModel ? "dnn_model_2_0_lite_op11.onnx" : "dnn_model_2_0_op11.onnx";
            string secondaryModelName = preferLiteModel ? "dnn_model_2_0_op11.onnx" : "dnn_model_2_0_lite_op11.onnx";

            string modelToUse = ResolveModelFile(projectRoot, bodySdkBin, primaryModelName)
                                ?? ResolveModelFile(projectRoot, bodySdkBin, secondaryModelName);

            int dxgiGpuId;
            string detectedGpuName;
            if (explicitGpuDeviceId >= 0)
            {
                dxgiGpuId = explicitGpuDeviceId;
                detectedGpuName = $"GPU explícita #{explicitGpuDeviceId}";
            }
            else
            {
                dxgiGpuId = ResolveOptimalDxgiGpuId(out detectedGpuName);
            }

            Debug.Log($"[AzureKinectBodyTracker] Adaptador DXGI objetivo: id={dxgiGpuId} -> {detectedGpuName}");

            (TrackerProcessingMode mode, int gpuId)[] attempts = new[]
            {
                (preferredProcessingMode, preferredProcessingMode == TrackerProcessingMode.DirectML ? dxgiGpuId : Math.Max(0, explicitGpuDeviceId)),
                (TrackerProcessingMode.TensorRT, 0),
                (TrackerProcessingMode.Cuda, 0),
                (TrackerProcessingMode.DirectML, dxgiGpuId),
                (TrackerProcessingMode.DirectML, 0),
                (TrackerProcessingMode.Cpu, 0)
            };

            bool trackerCreated = false;
            for (int i = 0; i < attempts.Length; i++)
            {
                TrackerProcessingMode mode = attempts[i].mode;
                int gpuId = attempts[i].gpuId;
                try
                {
                    TrackerConfiguration trackerConfig = new TrackerConfiguration
                    {
                        ModelPath = modelToUse,
                        SensorOrientation = SensorOrientation.Default,
                        ProcessingMode = mode,
                        GpuDeviceId = gpuId
                    };

                    bodyTracker = Tracker.Create(calibration, trackerConfig);
                    bodyTracker.SetTemporalSmooting(Mathf.Clamp01(sdkTemporalSmoothing));
                    activeBackendSummary = $"{mode} (GpuDeviceId={gpuId}: {detectedGpuName})";
                    Debug.Log($"[AzureKinectBodyTracker] Body Tracker activo en {activeBackendSummary} | Modelo: {Path.GetFileName(modelToUse)}");
                    trackerCreated = true;
                    break;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[AzureKinectBodyTracker] Intento {mode} (gpu={gpuId}) no disponible: {ex.Message}");
                }
            }

            if (!trackerCreated)
            {
                throw new InvalidOperationException("No fue posible inicializar el Body Tracker en ningún backend.");
            }

            if (activeFilter != null)
            {
                activeFilter.ResetFilter();
            }
            lockedBodyId = InvalidBodyId;
            isInitialized = true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[AzureKinectBodyTracker] Error crítico al inicializar Azure Kinect: {ex.Message}");
            ShutdownKinect();
        }
    }

    private static string ResolveModelFile(string projectRoot, string sdkBin, string fileName)
    {
        string p1 = Path.Combine(projectRoot, fileName);
        if (File.Exists(p1)) return p1;
        string p2 = Path.Combine(sdkBin, fileName);
        if (File.Exists(p2)) return p2;
        return null;
    }

    private void Update()
    {
        if (!isInitialized || kinectDevice == null || bodyTracker == null) return;

        try
        {
            // 1. Captura no bloqueante con timeout finito para nunca congelar el hilo principal de Unity
            try
            {
                using (Capture capture = kinectDevice.GetCapture(TimeSpan.FromMilliseconds(captureTimeoutMs)))
                {
                    if (capture != null)
                    {
                        bodyTracker.EnqueueCapture(capture, TimeSpan.FromMilliseconds(captureTimeoutMs));
                    }
                }
            }
            catch (TimeoutException)
            {
                captureTimeouts++;
            }

            // 2. Drenar el frame más reciente disponible sin bloquear
            using (Microsoft.Azure.Kinect.BodyTracking.Frame frame = bodyTracker.PopResult(TimeSpan.Zero, throwOnTimeout: false))
            {
                if (frame == null) return;

                uint numBodies = frame.NumberOfBodies;
                if (numBodies == 0)
                {
                    if (hasValidBody && activeFilter != null)
                    {
                        activeFilter.ResetFilter();
                    }
                    hasValidBody = false;
                    lockedBodyId = InvalidBodyId;
                    return;
                }

                uint selectedIdx = SelectPersistentBodyIndex(frame, numBodies, out uint chosenBodyId, out bool switchedBody);
                if (switchedBody && activeFilter != null)
                {
                    activeFilter.ResetFilter();
                }

                lockedBodyId = chosenBodyId;
                currentSkeleton = frame.GetBodySkeleton(selectedIdx);
                hasValidBody = true;

                double tsSec = frame.DeviceTimestamp.TotalSeconds;
                if (tsSec <= 0.0) tsSec = Time.unscaledTimeAsDouble;

                Vector3 pelvis = GetFilteredJoint(JointId.Pelvis, tsSec);
                Vector3 chest = GetFilteredJoint(JointId.SpineChest, tsSec);
                Vector3 rShoulder = GetFilteredJoint(JointId.ShoulderRight, tsSec);
                Vector3 rWrist = GetFilteredJoint(JointId.WristRight, tsSec);
                Vector3 lShoulder = GetFilteredJoint(JointId.ShoulderLeft, tsSec);
                Vector3 lWrist = GetFilteredJoint(JointId.WristLeft, tsSec);
                Vector3 rKnee = GetFilteredJoint(JointId.KneeRight, tsSec);
                Vector3 rAnkle = GetFilteredJoint(JointId.AnkleRight, tsSec);
                Vector3 lKnee = GetFilteredJoint(JointId.KneeLeft, tsSec);
                Vector3 lAnkle = GetFilteredJoint(JointId.AnkleLeft, tsSec);

                if (targetInput != null)
                {
                    targetInput.ProcessSkeletonData(
                        pelvis, chest, rShoulder, rWrist, lShoulder, lWrist,
                        rKnee, rAnkle, lKnee, lAnkle);
                }
            }
        }
        catch (Exception ex)
        {
            runtimeErrors++;
            if (Time.unscaledTime - lastErrorLogTime > 3.0f)
            {
                lastErrorLogTime = Time.unscaledTime;
                Debug.LogWarning($"[AzureKinectBodyTracker] Excepción controlada en captura (#{runtimeErrors}): {ex.Message}");
            }
        }
    }

    private uint SelectPersistentBodyIndex(
        Microsoft.Azure.Kinect.BodyTracking.Frame frame,
        uint numBodies,
        out uint chosenBodyId,
        out bool switchedBody)
    {
        // 1. Mantener bloqueo en el jugador activo mientras permanezca en rango ToF con histéresis
        if (lockedBodyId != InvalidBodyId)
        {
            for (uint i = 0; i < numBodies; i++)
            {
                if (frame.GetBodyId(i) == lockedBodyId)
                {
                    Skeleton skel = frame.GetBodySkeleton(i);
                    float zMeters = skel.GetJoint(JointId.Pelvis).Position.Z * 0.001f;
                    if (zMeters >= (minOperatingZ - 0.20f) && zMeters <= (maxOperatingZ + 0.20f))
                    {
                        chosenBodyId = lockedBodyId;
                        switchedBody = false;
                        return i;
                    }
                    break;
                }
            }
        }

        // 2. Seleccionar el candidato más centrado dentro de la ventana recomendada [0.5, 3.5] m
        uint bestIndex = 0;
        float bestScore = float.MaxValue;
        bool foundInZone = false;

        for (uint i = 0; i < numBodies; i++)
        {
            System.Numerics.Vector3 pelvisMm = frame.GetBodySkeleton(i).GetJoint(JointId.Pelvis).Position;
            float xM = Mathf.Abs(pelvisMm.X * 0.001f);
            float zM = pelvisMm.Z * 0.001f;
            bool inZone = (zM >= minOperatingZ && zM <= maxOperatingZ && xM <= maxLateralX);

            float score = zM + 0.65f * xM + (inZone ? 0f : 100f);
            if (score < bestScore)
            {
                bestScore = score;
                bestIndex = i;
                foundInZone = inZone;
            }
        }

        chosenBodyId = frame.GetBodyId(bestIndex);
        switchedBody = (lockedBodyId != InvalidBodyId) && (chosenBodyId != lockedBodyId);
        return foundInZone ? bestIndex : 0u;
    }

    private Vector3 GetFilteredJoint(JointId jointId, double timestampSec)
    {
        Vector3 rawUnity = ToUnityVector(currentSkeleton.GetJoint(jointId).Position);
        if (activeFilter != null)
        {
            return activeFilter.FilterJoint((int)jointId, rawUnity, 3, timestampSec);
        }
        return rawUnity;
    }

    /// <summary>
    /// Convierte coordenadas de milímetros de Azure Kinect a metros en el sistema de coordenadas de Unity.
    /// Kinect: X derecha, Y abajo, Z adelante.
    /// Unity:  X derecha, Y arriba, Z adelante.
    /// </summary>
    private Vector3 ToUnityVector(System.Numerics.Vector3 positionInMm)
    {
        return new Vector3(positionInMm.X * 0.001f, -positionInMm.Y * 0.001f, positionInMm.Z * 0.001f);
    }

    private void OnDisable()
    {
        ShutdownKinect();
    }

    private void OnDestroy()
    {
        ShutdownKinect();
    }

    private void OnApplicationQuit()
    {
        ShutdownKinect();
    }

    private void ShutdownKinect()
    {
        if (bodyTracker != null)
        {
            try
            {
                bodyTracker.Shutdown();
            }
            catch { }

            try
            {
                bodyTracker.Dispose();
            }
            catch { }

            bodyTracker = null;
        }

        if (kinectDevice != null)
        {
            try
            {
                kinectDevice.StopCameras();
            }
            catch { }

            try
            {
                kinectDevice.Dispose();
            }
            catch { }

            kinectDevice = null;
        }

        isInitialized = false;
        hasValidBody = false;
        lockedBodyId = InvalidBodyId;
    }

    private void OnDrawGizmos()
    {
        if (!drawGizmos || !hasValidBody) return;

        Gizmos.color = skeletonColor;
        for (int i = 0; i < (int)JointId.Count; i++)
        {
            Vector3 pos = ToUnityVector(currentSkeleton.GetJoint((JointId)i).Position);
            Gizmos.DrawSphere(transform.position + pos, jointGizmoRadius);
        }
    }
}
