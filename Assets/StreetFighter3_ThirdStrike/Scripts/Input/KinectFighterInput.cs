using UnityEngine;

public enum KinectLocomotionMode
{
    ShoulderHeadTilt,
    HybridStepOrLean,
    LateralStep,
    TorsoLean,
    Disabled
}

/// <summary>
/// Adaptador de entrada Somatosensorial (Kinect + Machine Learning) para las 7 poses definidas:
/// idle, punch_left, punch_right, kick_left, kick_right, crouch, block.
/// + Locomoción cinemática 3D en tiempo real (Paso Lateral / Inclinación de Torso + Salto por elevación de pelvis).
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

    [Header("Locomoción Somatosensorial (Caminar + Saltar)")]
    [Tooltip("Modo de movimiento lateral con Kinect: Hombros/Cabeza (estable sin pelvis), Híbrido, Solo Paso, Solo Torso o OFF. Alternar con [F4].")]
    [SerializeField] private KinectLocomotionMode locomotionMode = KinectLocomotionMode.ShoulderHeadTilt;
    [Tooltip("Invierte el eje X del sensor para que tu derecha física coincida con la derecha en pantalla (efecto espejo). Alternar con [F5].")]
    [SerializeField] private bool invertHorizontalAxis = true;
    [Tooltip("Zona muerta de inclinación de hombros/cabeza normalizada (default: 0.13 ≈ 8-10° de inclinación lateral).")]
    [SerializeField] private float shoulderTiltDeadzone = 0.13f;
    [Tooltip("Zona muerta de paso lateral desde el centro calibrado en metros (default: 0.10m = 10cm).")]
    [SerializeField] private float lateralDeadzoneMeters = 0.10f;
    [Tooltip("Zona muerta de inclinación del pecho respecto a la pelvis en metros (default: 0.06m = 6cm).")]
    [SerializeField] private float torsoLeanDeadzoneMeters = 0.06f;
    [Tooltip("Permite saltar elevando la pelvis respecto a tu altura base calibrada.")]
    [SerializeField] private bool enableKinectJump = true;
    [Tooltip("Elevación mínima de pelvis sobre la altura base para disparar salto (metros, eje -Y de Azure Kinect).")]
    [SerializeField] private float jumpElevationThresholdMeters = 0.075f;
    [Tooltip("Velocidad ascendente mínima de pelvis (m/s) para detectar despegue rápido (>= 3.5cm sobre base).")]
    [SerializeField] private float jumpUpwardVelocityThreshold = 0.34f;
    [SerializeField] private float jumpCooldownSeconds = 0.50f;
    [Tooltip("Solo suprime falsos saltos si el jugador sostuvo agachado al menos este tiempo (no bloquea la flexión natural antes de saltar).")]
    [SerializeField] private float minHeldCrouchToSuppressSeconds = 0.50f;
    [SerializeField] private float crouchJumpSuppressionSeconds = 0.25f;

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
    [SerializeField] private float calibratedBaseX = 0f;
    [SerializeField] private float calibratedBaseY = 0f;
    [SerializeField] private float calibratedBaseTilt = 0f;
    [SerializeField] private float currentMoveAxis = 0f;

    private string previousDetectedPose = "idle";
    private int lastConsumedTriggerId = -1;

    // Estado interno de calibración de centro y detección de salto
    private float warmupSumX = 0f;
    private float warmupSumY = 0f;
    private float warmupSumTilt = 0f;
    private int warmupSamples = 0;
    private bool hasCalibratedBase = false;
    private bool pendingKinectJump = false;
    private float pendingJumpExpireTime = 0f;
    private bool wasAboveJumpThreshold = false;
    private float lastKinectJumpTime = -999f;
    private float jumpBannerUntilTime = -999f;
    private float crouchHoldDuration = 0f;
    private float suppressJumpUntilTime = -999f;
    private float prevPelvisY = 0f;
    private float prevPelvisSampleTime = -1f;
    private int lastKinematicsSeq = -1;
    private float lastUpwardVelocity = 0f;
    private float lastLateralDeltaMeters = 0f;
    private float lastJumpElevationMeters = 0f;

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
        if (Input.GetKeyDown(KeyCode.F3)) RecalibrateLocomotionCenter();
        if (Input.GetKeyDown(KeyCode.F4)) CycleLocomotionMode();
        if (Input.GetKeyDown(KeyCode.F5)) invertHorizontalAxis = !invertHorizontalAxis;

        UpdateSingleShotPoseTracking();
        UpdateKinectLocomotionAndJump();
    }

    public bool IsHorizontalInverted => invertHorizontalAxis;

    public void SetCalibratedBaseline(float baseX, float baseY, float baseTilt = 0f)
    {
        calibratedBaseX = baseX;
        calibratedBaseY = baseY;
        calibratedBaseTilt = baseTilt;
        prevPelvisY = baseY;
        prevPelvisSampleTime = Time.time;
        lastKinematicsSeq = receiver != null ? receiver.LatestSequence : -1;
        lastUpwardVelocity = 0f;
        crouchHoldDuration = 0f;
        lastLateralDeltaMeters = 0f;
        lastJumpElevationMeters = 0f;
        hasCalibratedBase = true;
        isCalibratingBody = false;
        bodyWarmupTimer = bodyWarmupGracePeriod;
        wasAboveJumpThreshold = false;
        pendingKinectJump = false;
        Debug.Log($"[KinectFighterInput] Baseline fijado tras transición pre-combate -> baseX={calibratedBaseX:F3}m, baseY={calibratedBaseY:F3}m, baseTilt={calibratedBaseTilt:F3}");
    }

    public void RecalibrateLocomotionCenter()
    {
        if (receiver == null || !receiver.IsConnected || !receiver.HasBody) return;
        calibratedBaseX = receiver.PelvisX;
        calibratedBaseY = receiver.PelvisY;
        calibratedBaseTilt = receiver.ShoulderTilt;
        prevPelvisY = receiver.PelvisY;
        prevPelvisSampleTime = Time.time;
        lastKinematicsSeq = receiver.LatestSequence;
        lastUpwardVelocity = 0f;
        crouchHoldDuration = 0f;
        lastLateralDeltaMeters = 0f;
        lastJumpElevationMeters = 0f;
        hasCalibratedBase = true;
        wasAboveJumpThreshold = false;
        pendingKinectJump = false;
        Debug.Log($"[KinectFighterInput] Centro recalibrado -> baseX={calibratedBaseX:F3}m, baseY={calibratedBaseY:F3}m, baseTilt={calibratedBaseTilt:F3}");
    }

    private void CycleLocomotionMode()
    {
        locomotionMode = locomotionMode == KinectLocomotionMode.ShoulderHeadTilt
            ? KinectLocomotionMode.HybridStepOrLean
            : locomotionMode == KinectLocomotionMode.HybridStepOrLean
                ? KinectLocomotionMode.LateralStep
                : locomotionMode == KinectLocomotionMode.LateralStep
                    ? KinectLocomotionMode.TorsoLean
                    : locomotionMode == KinectLocomotionMode.TorsoLean
                        ? KinectLocomotionMode.Disabled
                        : KinectLocomotionMode.ShoulderHeadTilt;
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
            warmupSumX = 0f;
            warmupSumY = 0f;
            warmupSumTilt = 0f;
            warmupSamples = 0;
            hasCalibratedBase = false;
            currentMoveAxis = 0f;
            lastLateralDeltaMeters = 0f;
            lastJumpElevationMeters = 0f;
            prevPelvisSampleTime = -1f;
            lastKinematicsSeq = -1;
            lastUpwardVelocity = 0f;
            crouchHoldDuration = 0f;
            pendingKinectJump = false;
            wasAboveJumpThreshold = false;
            currentPose = "idle";
            previousDetectedPose = "idle";
            pendingAttackPose = "";
            attackConsumedForCurrentPose = false;
            return;
        }

        if (bodyWarmupTimer < bodyWarmupGracePeriod)
        {
            bodyWarmupTimer += Time.deltaTime;
            warmupSumX += receiver.PelvisX;
            warmupSumY += receiver.PelvisY;
            warmupSumTilt += receiver.ShoulderTilt;
            warmupSamples++;
            calibratedBaseX = warmupSumX / warmupSamples;
            calibratedBaseY = warmupSumY / warmupSamples;
            calibratedBaseTilt = warmupSumTilt / warmupSamples;
            prevPelvisY = receiver.PelvisY;
            prevPelvisSampleTime = Time.time;
            lastKinematicsSeq = receiver.LatestSequence;
            lastUpwardVelocity = 0f;
            hasCalibratedBase = true;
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

    private void UpdateKinectLocomotionAndJump()
    {
        if (receiver == null || !receiver.IsConnected || !receiver.HasBody || isCalibratingBody)
        {
            currentMoveAxis = 0f;
            pendingKinectJump = false;
            return;
        }

        if (!hasCalibratedBase)
        {
            calibratedBaseX = receiver.PelvisX;
            calibratedBaseY = receiver.PelvisY;
            calibratedBaseTilt = receiver.ShoulderTilt;
            prevPelvisY = receiver.PelvisY;
            prevPelvisSampleTime = Time.time;
            lastKinematicsSeq = receiver.LatestSequence;
            lastUpwardVelocity = 0f;
            hasCalibratedBase = true;
        }

        if (pendingKinectJump && Time.time > pendingJumpExpireTime)
        {
            pendingKinectJump = false;
        }

        // Solo suprimir salto si el jugador sostuvo crouch intencionalmente (>= 0.50s),
        // evitando que la flexión natural de rodillas justo antes de saltar cancele el salto.
        bool crouchedNow = IsKinectCrouching;
        if (crouchedNow)
        {
            crouchHoldDuration += Time.deltaTime;
            if (crouchHoldDuration >= minHeldCrouchToSuppressSeconds)
            {
                suppressJumpUntilTime = Time.time + crouchJumpSuppressionSeconds;
            }
        }
        else
        {
            crouchHoldDuration = 0f;
        }

        // Calcular velocidad vertical únicamente cuando llega un paquete UDP nuevo (~30 Hz)
        int currentSeq = receiver.LatestSequence;
        if (currentSeq != lastKinematicsSeq)
        {
            float dt = Time.time - prevPelvisSampleTime;
            if (prevPelvisSampleTime > 0f && dt > 0.005f && dt < 0.5f)
            {
                float instantUpVel = (prevPelvisY - receiver.PelvisY) / dt;
                lastUpwardVelocity = Mathf.Lerp(lastUpwardVelocity, instantUpVel, 0.65f);
            }
            prevPelvisY = receiver.PelvisY;
            prevPelvisSampleTime = Time.time;
            lastKinematicsSeq = currentSeq;
        }

        // Seguimiento lento de altura base solo cuando el jugador está quieto de pie (nunca persigue un salto hacia arriba)
        float rawDeltaYFromBase = Mathf.Abs(receiver.PelvisY - calibratedBaseY);
        if (currentPose == "idle" &&
            rawDeltaYFromBase < 0.045f &&
            Mathf.Abs(lastUpwardVelocity) < 0.12f &&
            (Time.time - lastKinectJumpTime) > jumpCooldownSeconds)
        {
            calibratedBaseY = Mathf.Lerp(calibratedBaseY, receiver.PelvisY, Mathf.Clamp01(Time.deltaTime * 0.8f));
        }

        // 1. Movimiento horizontal con histéresis (evita vibración en el borde de la zona muerta)
        if (locomotionMode == KinectLocomotionMode.Disabled ||
            crouchedNow ||
            currentPose == "block" ||
            IsAttackPose(currentPose))
        {
            currentMoveAxis = 0f;
        }
        else if (locomotionMode == KinectLocomotionMode.ShoulderHeadTilt)
        {
            // shoulder_tilt ya está orientado en espejo (>0 = derecha física = derecha en pantalla)
            float tilt = receiver.ShoulderTilt - calibratedBaseTilt;
            if (!invertHorizontalAxis)
            {
                tilt = -tilt;
            }

            float enterTilt = shoulderTiltDeadzone;
            float exitTilt = shoulderTiltDeadzone * 0.62f;
            lastLateralDeltaMeters = tilt;
            currentMoveAxis = EvaluateAxisWithHysteresis(tilt, currentMoveAxis, enterTilt, exitTilt);
        }
        else
        {
            float dx = receiver.PelvisX - calibratedBaseX;
            float lean = receiver.TorsoLeanX;
            if (invertHorizontalAxis)
            {
                dx = -dx;
                lean = -lean;
            }

            float enterStep = lateralDeadzoneMeters;
            float exitStep = lateralDeadzoneMeters * 0.65f;
            float enterLean = torsoLeanDeadzoneMeters;
            float exitLean = torsoLeanDeadzoneMeters * 0.65f;

            float stepAxis = EvaluateAxisWithHysteresis(dx, currentMoveAxis, enterStep, exitStep);
            float leanAxis = EvaluateAxisWithHysteresis(lean, currentMoveAxis, enterLean, exitLean);

            if (locomotionMode == KinectLocomotionMode.HybridStepOrLean)
            {
                lastLateralDeltaMeters = Mathf.Abs(dx) >= Mathf.Abs(lean) ? dx : lean;
                currentMoveAxis = Mathf.Abs(stepAxis) > 0.1f ? stepAxis : leanAxis;
            }
            else if (locomotionMode == KinectLocomotionMode.LateralStep)
            {
                lastLateralDeltaMeters = dx;
                currentMoveAxis = stepAxis;
            }
            else if (locomotionMode == KinectLocomotionMode.TorsoLean)
            {
                lastLateralDeltaMeters = lean;
                currentMoveAxis = leanAxis;
            }
        }

        // 2. Detección de salto (en Azure Kinect, subir disminuye Y -> elevación = baseY - pelvisY)
        if (enableKinectJump)
        {
            float elevationUp = calibratedBaseY - receiver.PelvisY;
            lastJumpElevationMeters = elevationUp;

            bool heightJump = elevationUp >= jumpElevationThresholdMeters;
            bool velocityJump = lastUpwardVelocity >= jumpUpwardVelocityThreshold && elevationUp >= 0.035f;
            bool aboveThreshold = heightJump || velocityJump;
            bool crouchSuppressed = Time.time < suppressJumpUntilTime;
            bool jumpCooldownReady = (Time.time - lastKinectJumpTime) >= jumpCooldownSeconds;

            if (aboveThreshold && !wasAboveJumpThreshold && !crouchSuppressed && jumpCooldownReady && !crouchedNow)
            {
                pendingKinectJump = true;
                pendingJumpExpireTime = Time.time + 0.25f;
                lastKinectJumpTime = Time.time;
                jumpBannerUntilTime = Time.time + 0.65f;
            }

            wasAboveJumpThreshold = aboveThreshold;
        }
        else
        {
            pendingKinectJump = false;
            wasAboveJumpThreshold = false;
            lastJumpElevationMeters = 0f;
        }
    }

    private static float EvaluateAxisWithHysteresis(float value, float prevAxis, float enterThreshold, float exitThreshold)
    {
        if (prevAxis > 0.1f)
        {
            if (value >= exitThreshold) return 1f;
            if (value <= -enterThreshold) return -1f;
            return 0f;
        }
        if (prevAxis < -0.1f)
        {
            if (value <= -exitThreshold) return -1f;
            if (value >= enterThreshold) return 1f;
            return 0f;
        }

        if (value >= enterThreshold) return 1f;
        if (value <= -enterThreshold) return -1f;
        return 0f;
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

    public bool IsKinectCrouching => !isCalibratingBody && (currentPose == "crouch" || (receiver != null && receiver.IsCrouchingPosture));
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

        if (!isCalibratingBody && locomotionMode != KinectLocomotionMode.Disabled && Mathf.Abs(currentMoveAxis) > 0.01f)
        {
            return currentMoveAxis;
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
        bool kinectCrouch = IsKinectCrouching;
        bool kbdCrouch = Input.GetKey(KeyCode.DownArrow);
        return kinectCrouch || kbdCrouch;
    }

    public bool IsJumping()
    {
        bool kbdJump = Input.GetKeyDown(KeyCode.UpArrow);
        bool kinectJump = false;
        if (!isCalibratingBody && pendingKinectJump)
        {
            kinectJump = true;
            pendingKinectJump = false;
        }
        return kbdJump || kinectJump;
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

        Rect hudRect = new Rect(640, 72, 305, 136);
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
                ? (IsKinectCrouching
                    ? $"⚡ Golpe agachado (CROUCH + {currentPose.ToUpper()})"
                    : "⚡ Golpe ejecutado 1 vez (vuelve a IDLE para otro)")
                : IsKinectCrouching || currentPose == "block"
                    ? $"🛡️ Manteniendo {(IsKinectCrouching ? "CROUCH" : currentPose.ToUpper())}"
                    : "🥋 Guardia neutral (IDLE) lista";

        GUIStyle holdStyle = new GUIStyle(bodyStyle)
        {
            fontSize = 9,
            fontStyle = FontStyle.Bold
        };
        holdStyle.normal.textColor = currentPose != "idle" ? new Color(0.2f, 1f, 0.5f) : new Color(0.7f, 0.8f, 0.9f);
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 48, 275, 16), modeDetail, holdStyle);

        string modeName = locomotionMode == KinectLocomotionMode.ShoulderHeadTilt
            ? "Hombros/Cabeza"
            : locomotionMode == KinectLocomotionMode.HybridStepOrLean
                ? "Híbrido"
                : locomotionMode == KinectLocomotionMode.LateralStep
                    ? "Paso"
                    : locomotionMode == KinectLocomotionMode.TorsoLean
                        ? "Torso"
                        : "OFF";
        string dirBadge = currentMoveAxis < -0.1f ? "<< IZQ" : currentMoveAxis > 0.1f ? "DER >>" : "CENTRO";
        string jumpBadge = Time.time < jumpBannerUntilTime ? "⚡SALTO!" : (enableKinectJump ? "ON" : "OFF");
        string moveLine = $"Mov[F4]: {modeName} ({dirBadge}) | Salto: {jumpBadge}";
        GUIStyle spacingStyle = new GUIStyle(bodyStyle);
        spacingStyle.normal.textColor = locomotionMode != KinectLocomotionMode.Disabled ? new Color(0.4f, 0.9f, 1f) : new Color(0.7f, 0.7f, 0.7f);
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 68, 290, 16), moveLine, spacingStyle);

        string latLabel = locomotionMode == KinectLocomotionMode.ShoulderHeadTilt
            ? $"Tilt:{lastLateralDeltaMeters:+0.00;-0.00;0.00}"
            : $"dX:{lastLateralDeltaMeters:+0.00;-0.00;0.00}m";
        string autoLine = $"{latLabel} | SaltoUp:{lastJumpElevationMeters:+0.00;-0.00;0.00}m | Auto[F2]:{(autoSpacingEnabled ? "ON" : "OFF")}";
        GUIStyle subStyle = new GUIStyle(bodyStyle) { fontSize = 9 };
        subStyle.normal.textColor = new Color(0.75f, 0.8f, 0.9f);
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 88, 290, 15), autoLine, subStyle);

        GUIStyle footerStyle = new GUIStyle(bodyStyle) { fontSize = 8 };
        footerStyle.normal.textColor = new Color(0.6f, 0.65f, 0.75f);
        GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 110, 290, 14), "[F1]HUD [F3]Centrar [F4]Modo [F5]InvX [F8/F9]AR", footerStyle);

        GUI.matrix = old;
    }

    #endregion
}
