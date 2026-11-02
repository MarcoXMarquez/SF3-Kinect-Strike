using UnityEngine;

/// <summary>
/// Adaptador de entrada Somatosensorial (Kinect + Machine Learning) para las 7 poses definidas:
/// idle, punch_left, punch_right, kick_left, kick_right, crouch, block.
/// Modo Disparo Único (SIN bucle continuo):
/// - Cada pose de ataque (puño/patada) reproduce su animación EXACTAMENTE UNA VEZ al adoptarla.
/// - Para volver a golpear, el jugador regresa a guardia (idle) o cambia a otra pose distinta.
/// - Las posturas defensivas (crouch, block) se mantienen activas mientras se conserve la postura física.
/// </summary>
public class KinectFighterInput : MonoBehaviour, IFighterInput
{
    [Header("Receptor de Telemetría UDP")]
    [SerializeField] private KinectUDPReceiver receiver;

    [Header("Detección de las 7 Poses (Disparo Único)")]
    [Tooltip("Umbral mínimo de certeza del clasificador postural para validar la pose (48%).")]
    [SerializeField] private float minConfidenceThreshold = 0.48f;

    [Tooltip("Breve estabilización inicial al entrar al campo del Kinect (default: 0.4s).")]
    [SerializeField] private float bodyWarmupGracePeriod = 0.4f;

    [Header("Auto-Spacing Asistido (Opcional con F2)")]
    [Tooltip("Desactivado por defecto para que Ryu no camine solo al iniciar la pelea. Activar con [F2].")]
    [SerializeField] private bool autoSpacingEnabled = false;
    [Tooltip("Transform del oponente (Ken) para calcular la distancia de combate.")]
    [SerializeField] private Transform opponent;
    [SerializeField] private float optimalDistanceMin = 0.90f;
    [SerializeField] private float optimalDistanceMax = 1.45f;

    [Header("HUD de Telemetría Somatosensorial")]
    [SerializeField] private bool showHUD = true;

    [Header("Estado en Tiempo Real (Debug)")]
    [SerializeField] private string currentPose = "idle";
    [SerializeField] private string pendingAttackPose = "";
    [SerializeField] private bool attackConsumedForCurrentPose = false;
    [SerializeField] private float bodyWarmupTimer = 0f;
    [SerializeField] private bool isCalibratingBody = true;

    private string previousDetectedPose = "idle";
    private int lastConsumedTriggerId = -1;

    // Caché de teclas de teclado (Fallback híbrido P2 / Ryu)
    private readonly KeyCode[] ryuLightPunchKeys = { KeyCode.Keypad1, KeyCode.Alpha7, KeyCode.B, KeyCode.J };
    private readonly KeyCode[] ryuHeavyPunchKeys = { KeyCode.Keypad2, KeyCode.Alpha8, KeyCode.N, KeyCode.K };
    private readonly KeyCode[] ryuLightKickKeys  = { KeyCode.Keypad4, KeyCode.Alpha9, KeyCode.M, KeyCode.L };
    private readonly KeyCode[] ryuHeavyKickKeys  = { KeyCode.Keypad5, KeyCode.Alpha0, KeyCode.Comma, KeyCode.O };

    private void Awake()
    {
        EnsureReceiver();
    }

    private void Start()
    {
        EnsureReceiver();
        if (opponent == null)
        {
            DuelFighter fighter = GetComponent<DuelFighter>();
            if (fighter != null && fighter.opponent != null)
            {
                opponent = fighter.opponent.transform;
            }
        }
    }

    public void SetOpponent(Transform targetOpponent)
    {
        opponent = targetOpponent;
    }

    public void SetAutoSpacing(bool enabled)
    {
        autoSpacingEnabled = enabled;
    }

    public void SetPoseHoldRequiredTime(float seconds)
    {
        // Mantenido por retrocompatibilidad de API; el modo continuo fue eliminado.
    }

    private void EnsureReceiver()
    {
        if (receiver == null)
        {
            receiver = KinectUDPReceiver.Instance;
            if (receiver == null)
            {
                receiver = FindFirstObjectByType<KinectUDPReceiver>();
                if (receiver == null)
                {
                    GameObject rxObj = new GameObject("[KinectUDPReceiver_Auto]");
                    receiver = rxObj.AddComponent<KinectUDPReceiver>();
                }
            }
        }
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F1)) showHUD = !showHUD;
        if (Input.GetKeyDown(KeyCode.F2)) autoSpacingEnabled = !autoSpacingEnabled;

        UpdateSingleShotPoseTracking();
    }

    private static bool IsAttackPose(string action)
    {
        return action == "punch_left" ||
               action == "punch_right" ||
               action == "kick_left" ||
               action == "kick_right";
    }

    private static bool IsDefinedPose(string action)
    {
        return action == "idle" ||
               action == "punch_left" ||
               action == "punch_right" ||
               action == "kick_left" ||
               action == "kick_right" ||
               action == "crouch" ||
               action == "block";
    }

    /// <summary>
    /// Evalúa las 7 poses definidas en modo Disparo Único (Edge-Triggered):
    /// cada entrada a una pose de ataque arma un único golpe sin repetición continua.
    /// </summary>
    private void UpdateSingleShotPoseTracking()
    {
        if (receiver == null || !receiver.IsConnected || !receiver.HasBody)
        {
            bodyWarmupTimer = 0f;
            isCalibratingBody = true;
            currentPose = "idle";
            previousDetectedPose = "idle";
            pendingAttackPose = "";
            attackConsumedForCurrentPose = false;
            return;
        }

        if (bodyWarmupTimer < bodyWarmupGracePeriod)
        {
            bodyWarmupTimer += Time.deltaTime;
            isCalibratingBody = true;
            currentPose = "idle";
            previousDetectedPose = "idle";
            pendingAttackPose = "";
            attackConsumedForCurrentPose = false;
            lastConsumedTriggerId = receiver.TriggerId;
            return;
        }

        isCalibratingBody = false;

        string detectedAction = receiver.CurrentAction;
        float conf = receiver.CurrentConfidence;

        if (!IsDefinedPose(detectedAction) || conf < minConfidenceThreshold)
        {
            detectedAction = "idle";
        }

        currentPose = detectedAction;
        int remoteTriggerId = receiver.TriggerId;

        // Rearmar disparo único únicamente al entrar a una nueva pose de ataque (o nuevo trigger_id)
        bool poseChanged = (detectedAction != previousDetectedPose);
        bool newRemoteTrigger = (remoteTriggerId > 0 && remoteTriggerId != lastConsumedTriggerId);

        if (IsAttackPose(detectedAction))
        {
            if (poseChanged || newRemoteTrigger)
            {
                pendingAttackPose = detectedAction;
                attackConsumedForCurrentPose = false;
            }
        }
        else
        {
            // Al volver a idle, crouch o block se limpia el ataque pendiente y queda listo para el siguiente golpe
            pendingAttackPose = "";
            attackConsumedForCurrentPose = false;
        }

        previousDetectedPose = detectedAction;
    }

    private bool ConsumeSingleAttackIfMatching(string expectedPose)
    {
        if (!isCalibratingBody && !attackConsumedForCurrentPose && pendingAttackPose == expectedPose)
        {
            attackConsumedForCurrentPose = true;
            pendingAttackPose = "";
            if (receiver != null)
            {
                lastConsumedTriggerId = receiver.TriggerId;
            }
            return true;
        }
        return false;
    }

    #region Implementación de IFighterInput (Solo 7 Poses Definidas)

    public bool IsKinectCrouching => !isCalibratingBody && currentPose == "crouch";
    public bool IsKinectBlocking => !isCalibratingBody && currentPose == "block";

    public bool TryConsumeKinectAttack(out FighterAttackType attackType)
    {
        if (ConsumeSingleAttackIfMatching("punch_left"))  { attackType = FighterAttackType.LightPunch; return true; }
        if (ConsumeSingleAttackIfMatching("punch_right")) { attackType = FighterAttackType.HeavyPunch; return true; }
        if (ConsumeSingleAttackIfMatching("kick_left"))   { attackType = FighterAttackType.LightKick;  return true; }
        if (ConsumeSingleAttackIfMatching("kick_right"))  { attackType = FighterAttackType.HeavyKick;  return true; }
        attackType = FighterAttackType.None;
        return false;
    }

    public float GetHorizontalAxis()
    {
        bool kbdRight = Input.GetKey(KeyCode.RightArrow);
        bool kbdLeft  = Input.GetKey(KeyCode.LeftArrow);
        if (kbdRight || kbdLeft)
        {
            return (kbdRight ? 1f : 0f) - (kbdLeft ? 1f : 0f);
        }

        if (autoSpacingEnabled && !isCalibratingBody && opponent != null)
        {
            if (IsCrouching() || IsBlocking())
            {
                return 0f;
            }

            float dx = opponent.position.x - transform.position.x;
            float absDist = Mathf.Abs(dx);
            float dir = Mathf.Sign(dx);

            if (absDist > optimalDistanceMax) return dir * 1.0f;
            if (absDist < optimalDistanceMin) return -dir * 1.0f;
            return 0f;
        }

        return 0f;
    }

    public float GetHorizontalMove()
    {
        return GetHorizontalAxis();
    }

    public bool IsCrouching()
    {
        bool kinectCrouch = !isCalibratingBody && currentPose == "crouch";
        bool kbdCrouch = Input.GetKey(KeyCode.DownArrow);
        return kinectCrouch || kbdCrouch;
    }

    public bool IsJumping()
    {
        // Salto solo por teclado (no forma parte de las 7 poses definidas del clasificador)
        return Input.GetKeyDown(KeyCode.UpArrow);
    }

    public bool IsBlocking()
    {
        bool kinectBlock = !isCalibratingBody && currentPose == "block";
        bool kbdBlock = Input.GetKey(KeyCode.RightShift) || Input.GetKey(KeyCode.Keypad0);
        return kinectBlock || kbdBlock;
    }

    public bool WasLightPunchPressed()
    {
        bool gesture = ConsumeSingleAttackIfMatching("punch_left");
        bool kbd = CheckKeyList(ryuLightPunchKeys);
        return gesture || kbd;
    }

    public bool WasHeavyPunchPressed()
    {
        bool gesture = ConsumeSingleAttackIfMatching("punch_right");
        bool kbd = CheckKeyList(ryuHeavyPunchKeys);
        return gesture || kbd;
    }

    public bool WasLightKickPressed()
    {
        bool gesture = ConsumeSingleAttackIfMatching("kick_left");
        bool kbd = CheckKeyList(ryuLightKickKeys);
        return gesture || kbd;
    }

    public bool WasHeavyKickPressed()
    {
        bool gesture = ConsumeSingleAttackIfMatching("kick_right");
        bool kbd = CheckKeyList(ryuHeavyKickKeys);
        return gesture || kbd;
    }

    public bool IsAttacking(out FighterAttackType attackType)
    {
        if (WasLightPunchPressed()) { attackType = FighterAttackType.LightPunch; return true; }
        if (WasHeavyPunchPressed()) { attackType = FighterAttackType.HeavyPunch; return true; }
        if (WasLightKickPressed())  { attackType = FighterAttackType.LightKick;  return true; }
        if (WasHeavyKickPressed())  { attackType = FighterAttackType.HeavyKick;  return true; }

        attackType = FighterAttackType.None;
        return false;
    }

    public bool WasHadoukenGestureDetected() => false;
    public bool WasShoryukenGestureDetected() => false;
    public bool WasParryStanceDetected() => false;

    #endregion

    #region Auxiliares de Teclado

    private static bool CheckKeyList(KeyCode[] keys)
    {
        if (keys == null) return false;
        for (int i = 0; i < keys.Length; i++)
        {
            if (Input.GetKeyDown(keys[i])) return true;
        }
        return false;
    }

    #endregion

    #region Telemetría Somatosensorial en Pantalla (OnGUI)

    private void OnGUI()
    {
        if (!showHUD) return;

        float scale = Mathf.Min(Screen.width / 960f, Screen.height / 540f);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 960 * scale) / 2, 0), Quaternion.identity, Vector3.one * scale);

        bool online = (receiver != null && receiver.IsConnected);
        bool hasBody = (receiver != null && receiver.HasBody);
        float confidence = receiver != null ? receiver.CurrentConfidence : 0f;
        float distZ = receiver != null ? receiver.ZDistance : 0f;

        Rect hudRect = new Rect(650, 72, 290, 120);
        GUI.color = new Color(0.04f, 0.05f, 0.08f, 0.90f);
        GUI.DrawTexture(hudRect, Texture2D.whiteTexture);

        Color borderColor = !online
            ? new Color(0.8f, 0.4f, 0.2f, 1f)
            : isCalibratingBody
                ? new Color(0.3f, 0.8f, 1.0f, 1f)
                : currentPose != "idle"
                    ? new Color(0.1f, 1.0f, 0.45f, 1f)
                    : new Color(0.4f, 0.75f, 1.0f, 1f);

        GUI.color = borderColor;
        GUI.DrawTexture(new Rect(hudRect.x, hudRect.y, hudRect.width, 3), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(hudRect.x, hudRect.y + hudRect.height - 2, hudRect.width, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(hudRect.x, hudRect.y, 2, hudRect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(hudRect.x + hudRect.width - 2, hudRect.y, 2, hudRect.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold
        };
        titleStyle.normal.textColor = borderColor;
        string statusText = online ? "● KINECT STRIKE 2D: 7 POSES (1x GOLPE)" : "○ KINECT STRIKE 2D: ESPERANDO PYTHON...";
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 6, 275, 18), statusText, titleStyle);

        GUIStyle bodyStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            fontStyle = FontStyle.Normal
        };
        bodyStyle.normal.textColor = Color.white;

        string gestureLine = !online
            ? "Ejecuta: python Tools/test_live_kinect_classifier.py"
            : isCalibratingBody
                ? (hasBody ? $"Estabilizando esqueleto... ({bodyWarmupTimer:F1}s)" : "Párate frente al Kinect (1.5m - 3.2m)")
                : $"Pose Activa: {currentPose.ToUpper()} ({confidence * 100:F0}%) | Z: {distZ:F2}m";
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 26, 275, 16), gestureLine, bodyStyle);

        string modeDetail = !online || isCalibratingBody
            ? "Modo Disparo Único: sin bucle continuo."
            : IsAttackPose(currentPose)
                ? "⚡ Golpe ejecutado 1 vez (vuelve a IDLE para otro)"
                : currentPose == "crouch" || currentPose == "block"
                    ? $"🛡️ Manteniendo {currentPose.ToUpper()}"
                    : "🥋 Guardia neutral (IDLE) lista";

        GUIStyle holdStyle = new GUIStyle(bodyStyle)
        {
            fontSize = 9,
            fontStyle = FontStyle.Bold
        };
        holdStyle.normal.textColor = currentPose != "idle" ? new Color(0.2f, 1f, 0.5f) : new Color(0.7f, 0.8f, 0.9f);
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 48, 275, 16), modeDetail, holdStyle);

        string spacingLine = autoSpacingEnabled ? "Auto-Spacing: ON [F2]" : "Auto-Spacing: OFF [F2]";
        GUIStyle spacingStyle = new GUIStyle(bodyStyle);
        spacingStyle.normal.textColor = autoSpacingEnabled ? new Color(0.4f, 0.85f, 1f) : new Color(0.7f, 0.7f, 0.7f);
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 70, 275, 16), spacingLine + " | Flechas: Mover", spacingStyle);

        GUIStyle footerStyle = new GUIStyle(bodyStyle) { fontSize = 8 };
        footerStyle.normal.textColor = new Color(0.6f, 0.65f, 0.75f);
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 94, 275, 14), "[F1] Ocultar HUD | [F2] Auto-Walk", footerStyle);

        GUI.matrix = old;
    }

    #endregion
}
