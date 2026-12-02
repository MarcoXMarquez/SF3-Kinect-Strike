using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Lanzador automático y persistente de `Assets/StreamingAssets/KinectBridge/KinectBridge.exe`.
/// Se ejecuta una sola vez al iniciar el juego (sin necesidad de modificar escenas):
/// - Arranca el servicio headless de Azure Kinect en segundo plano (sin ventana de consola).
/// - Pasa `--parent-pid` para que el servicio se auto-cierre incluso si el juego crashea.
/// - Si no hay Azure Kinect físico conectado, el servicio sale con código 2 y el juego
///   continúa con teclado sin errores ni consumo en segundo plano.
/// - Permite reintentar la conexión en caliente con [F6].
/// </summary>
public class KinectBridgeLauncher : MonoBehaviour
{
    public static KinectBridgeLauncher Instance { get; private set; }

    private const int DefaultUdpPort = 5005;
    private const string BridgeFolderName = "KinectBridge";
    private const string BridgeExeName = "KinectBridge.exe";

    private Process bridgeProcess;
    private bool shutdownRequested = false;

    public bool IsBridgeRunning
    {
        get
        {
            try
            {
                return bridgeProcess != null && !bridgeProcess.HasExited;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance != null) return;

        // No lanzar en modo batch/tests sin ventana gráfica
        if (Application.isBatchMode) return;

        GameObject host = new GameObject("[KinectBridgeLauncher]");
        DontDestroyOnLoad(host);
        host.AddComponent<KinectBridgeLauncher>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        AppDomain.CurrentDomain.ProcessExit += OnDomainProcessExit;

        TryLaunchBridge();
    }

    private void Update()
    {
        // Atajo opcional para reconectar el Azure Kinect si se enchufó después de abrir el juego
        if (Input.GetKeyDown(KeyCode.F6) && !IsBridgeRunning)
        {
            Debug.Log("[KinectBridgeLauncher] Reintentando conexión con Azure Kinect ([F6])...");
            TryLaunchBridge();
        }
    }

    public bool TryLaunchBridge(int udpPort = DefaultUdpPort)
    {
        if (shutdownRequested) return false;
        if (IsBridgeRunning) return true;

        string bridgeDir = Path.Combine(Application.streamingAssetsPath, BridgeFolderName);
        string bridgeExe = Path.Combine(bridgeDir, BridgeExeName);

        if (!File.Exists(bridgeExe))
        {
            Debug.Log($"[KinectBridgeLauncher] No se encontró {bridgeExe}. Modo teclado / emisor externo.");
            return false;
        }

        // Evitar duplicar si ya existe un KinectBridge activo
        try
        {
            Process[] existing = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(BridgeExeName));
            if (existing != null && existing.Length > 0)
            {
                Debug.Log("[KinectBridgeLauncher] Ya existe una instancia activa de KinectBridge. Se reutilizará.");
                return true;
            }
        }
        catch (Exception)
        {
            // Continuar normalmente si el sistema restringe consulta de procesos
        }

        try
        {
            int unityPid = Process.GetCurrentProcess().Id;
            string logPath = Path.Combine(Application.persistentDataPath, "kinect_bridge.log");
            string args = $"--parent-pid {unityPid} --unity-port {udpPort} --log-file \"{logPath}\"";

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = bridgeExe,
                Arguments = args,
                WorkingDirectory = bridgeDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            bridgeProcess = new Process
            {
                StartInfo = psi,
                EnableRaisingEvents = true
            };
            bridgeProcess.Exited += OnBridgeExited;

            bool started = bridgeProcess.Start();
            if (started)
            {
                Debug.Log($"[KinectBridgeLauncher] KinectBridge iniciado en segundo plano (PID={bridgeProcess.Id}, ParentPID={unityPid}, Log={logPath}).");
            }
            return started;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[KinectBridgeLauncher] No se pudo lanzar KinectBridge.exe: {ex.Message}");
            bridgeProcess = null;
            return false;
        }
    }

    private void OnBridgeExited(object sender, EventArgs e)
    {
        try
        {
            int code = bridgeProcess != null ? bridgeProcess.ExitCode : -1;
            if (code == 2)
            {
                Debug.Log("[KinectBridgeLauncher] No se detectó Azure Kinect físico; el juego continúa en modo teclado. Pulsa [F6] si lo conectas.");
            }
            else if (code != 0 && !shutdownRequested)
            {
                Debug.LogWarning($"[KinectBridgeLauncher] KinectBridge finalizó con código {code}. Revisa kinect_bridge.log en persistentDataPath.");
            }
        }
        catch (Exception)
        {
            // Ignorar si ya fue liberado
        }
    }

    private void OnDomainProcessExit(object sender, EventArgs e)
    {
        StopBridge();
    }

    private void OnApplicationQuit()
    {
        StopBridge();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            StopBridge();
            AppDomain.CurrentDomain.ProcessExit -= OnDomainProcessExit;
            Instance = null;
        }
    }

    public void StopBridge()
    {
        shutdownRequested = true;
        if (bridgeProcess == null) return;

        try
        {
            if (!bridgeProcess.HasExited)
            {
                // El watchdog por --parent-pid cerrará el proceso al salir Unity,
                // pero forzamos terminación inmediata en cierre normal/Editor para liberar el USB al instante.
                bridgeProcess.Kill();
                bridgeProcess.WaitForExit(1500);
            }
        }
        catch (Exception)
        {
            // Ignorar si el proceso ya finalizó
        }
        finally
        {
            try { bridgeProcess.Dispose(); } catch (Exception) { }
            bridgeProcess = null;
        }
    }
}
