using UnityEngine;
using StreetFighter3.AI;
using StreetFighter3.Core;
using StreetFighter3.Environment;

// Self-contained two-player sandbox. Physics and overlap queries use Unity Physics2D.
public class JapanDuel : MonoBehaviour
{
    [Header("Configuración del Combate (Escenario y Oponente)")]
    [SerializeField] private string defaultOpponentId = "Ken";
    [SerializeField] private string defaultBgmResource = "Audio/BGM_Japan";

    private DuelFighter ken, ryu;
    private string enemyHudName = "KEN";
    private bool ryuWonRound = false;
    private KinectFighterInput kinectInput;
    private StoryEnemyAIInput storyEnemyAI;
    private ARCameraMirrorBackground arMirrorBackground;
    private bool roundReportedToGenetics = false;
    private float countdown;
    private float roundTimer = 99f;
    private string result;

    // Transición previa de posicionamiento y calibración con Azure Kinect (Paso 1: Zona + Paso 2: Pose)
    private const float ZoneMinZ = 1.45f;
    private const float ZoneMaxZ = 2.85f;
    private const float ZoneMaxAbsX = 0.42f;
    private const float CalibrationHoldRequired = 1.0f;
    private bool waitingKinectCalibration = false;
    private bool hasTriggeredInitialKinectGate = false;
    private bool calibrationZoneLocked = false;
    private float calibrationHoldTimer = 0f;
    private float calSumX = 0f;
    private float calSumY = 0f;
    private float calSumTilt = 0f;
    private int calSamples = 0;

    public float FloorY { get; private set; } = -0.32f;
    public bool IsPaused { get; private set; } = false;
    public bool Fighting => !waitingKinectCalibration && countdown <= 0 && result == null && !IsPaused;

    private AudioSource bgmSource;
    private AudioSource sfxSource;
    private AudioClip cursorSfx;
    private AudioClip confirmSfx;
    private AudioClip fightCallSfx;
    private int pauseSelectedIndex = 0;
    private readonly string[] pauseOptions = { "REANUDAR", "MODO AR ESPEJO", "RECALIBRAR KINECT", "REINICIAR RONDA", "VOLVER AL MENÚ" };

    private void Start()
    {
        DuelRoster roster = Resources.Load<DuelRoster>("JapanDuelRoster");
        if (roster == null) { Debug.LogError("JapanDuelRoster missing."); enabled = false; return; }
        StageParallaxTester tester = GetComponent<StageParallaxTester>();
        if (tester != null) tester.enabled = false;
        bool isChinaStage = gameObject.scene.name.Contains("China");
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            if (!root.name.StartsWith("Stage_")) continue;
            if (root.name.Contains("China")) isChinaStage = true;
            Transform ground = root.transform.Find("Ground_Collider");
            if (ground == null) continue;
            BoxCollider2D floor = ground.GetComponent<BoxCollider2D>();
            if (floor != null) ground.position += Vector3.up * (FloorY - floor.bounds.max.y);
        }

        // Resolver oponente y música desde la Torre del Modo Historia o desde el escenario actual
        string opponentId = !string.IsNullOrEmpty(defaultOpponentId) ? defaultOpponentId : "Ken";
        string bgmPath = !string.IsNullOrEmpty(defaultBgmResource) ? defaultBgmResource : "Audio/BGM_Japan";
        if (isChinaStage && opponentId == "Ken")
        {
            opponentId = "ChunLi";
            bgmPath = "Audio/BGM_China";
        }
        StoryTowerStage activeTowerStage = StoryCampaignProgress.IsCampaignActive ? StoryCampaignProgress.CurrentStage : null;
        if (activeTowerStage != null && string.Equals(activeTowerStage.sceneName, gameObject.scene.name, System.StringComparison.OrdinalIgnoreCase))
        {
            opponentId = activeTowerStage.opponentId;
            bgmPath = activeTowerStage.bgmResourcePath;
        }

        // BGM del escenario
        AudioClip bgmClip = Resources.Load<AudioClip>(bgmPath) ?? Resources.Load<AudioClip>(isChinaStage ? "Audio/BGM_China" : "Audio/BGM_Japan") ?? Resources.Load<AudioClip>("Audio/BGM_Japan");
        if (bgmClip != null)
        {
            bgmSource = gameObject.AddComponent<AudioSource>();
            bgmSource.clip = bgmClip;
            bgmSource.loop = true;
            bgmSource.volume = 0.55f;
            bgmSource.playOnAwake = true;
            bgmSource.Play();
        }

        cursorSfx = Resources.Load<AudioClip>("Audio/Menu_Cursor_Select");
        confirmSfx = Resources.Load<AudioClip>("Audio/Menu_Confirm_Start");
        fightCallSfx = Resources.Load<AudioClip>("Audio/SFX/06_Announcer/05_Now_Fight");
        sfxSource = gameObject.AddComponent<AudioSource>();

        DuelRoster.Motion[] enemyMotions = roster.GetMotions(opponentId, out string resolvedEnemyName, out string resolvedEnemyVoice);
        enemyHudName = resolvedEnemyName;

        ken = Create(opponentId, enemyMotions, true, resolvedEnemyName, resolvedEnemyVoice);
        ryu = Create("Ryu", roster.ryu, false, "RYU", "Ryu_");
        ken.opponent = ryu;
        ryu.opponent = ken;

        // Integración Somatosensorial (Kinect + ML en Python) para Ryu con Teclado en Paralelo
        kinectInput = ryu.gameObject.AddComponent<KinectFighterInput>();
        kinectInput.SetOpponent(ken.transform);
        kinectInput.SetAutoSpacing(false);
        ryu.inputProvider = kinectInput;

        // IA Táctica y Adaptativa para el rival en Modo Historia (o al probar directo una escena de rival de la Torre)
        if (StoryCampaignProgress.IsCampaignActive || !string.Equals(opponentId, "Ken", System.StringComparison.OrdinalIgnoreCase))
        {
            storyEnemyAI = ken.gameObject.AddComponent<StoryEnemyAIInput>();
            StoryAIDifficulty aiProfile = activeTowerStage != null
                ? activeTowerStage.difficulty
                : (gameObject.scene.name.Contains("Akuma") || gameObject.scene.name.Contains("Tomb")
                    ? StoryAIDifficulty.Chapter6_BossAdaptive
                    : StoryAIDifficulty.Chapter3_Tactical);
            storyEnemyAI.Initialize(ken, ryu, aiProfile);
            storyEnemyAI.ApplyGenome(GeneticEnemyEvolver.GetActiveGenome(aiProfile));
            ken.inputProvider = storyEnemyAI;
        }

        // Integración de Realidad Aumentada (Modo Espejo AR con F8 o desde Menú de Pausa)
        if (!TryGetComponent(out arMirrorBackground))
        {
            arMirrorBackground = gameObject.AddComponent<ARCameraMirrorBackground>();
        }

        Restart();
    }

    private DuelFighter Create(string fighterName, DuelRoster.Motion[] motions, bool first, string displayName = null, string voicePrefix = null)
    {
        GameObject root = new GameObject("Fighter_" + fighterName);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        DuelFighter fighter = root.AddComponent<DuelFighter>();
        fighter.Initialize(this, motions, first, displayName, voicePrefix);
        return fighter;
    }

    public void Restart()
    {
        IsPaused = false;
        Time.timeScale = 1f;
        result = null;
        ryuWonRound = false;
        roundReportedToGenetics = false;
        roundTimer = 99f;
        ken.ResetFighter(-1.35f);
        ryu.ResetFighter(1.35f);
        if (storyEnemyAI != null)
        {
            storyEnemyAI.ApplyGenome(GeneticEnemyEvolver.GetActiveGenome(storyEnemyAI.Difficulty));
        }

        // Activar transición de posicionamiento automáticamente solo si Azure Kinect está conectado
        bool kinectOnline = KinectUDPReceiver.Instance != null && KinectUDPReceiver.Instance.IsConnected;
        hasTriggeredInitialKinectGate = kinectOnline;
        if (kinectOnline)
        {
            BeginKinectCalibrationGate();
        }
        else
        {
            waitingKinectCalibration = false;
            countdown = 0.5f;
        }
    }

    public void BeginKinectCalibrationGate()
    {
        waitingKinectCalibration = true;
        calibrationZoneLocked = false;
        calibrationHoldTimer = 0f;
        calSumX = 0f;
        calSumY = 0f;
        calSumTilt = 0f;
        calSamples = 0;
        countdown = 1.2f;
    }

    private static bool IsCalibrationConfirmPose(string action)
    {
        return action == "block" ||
               action == "punch_left" ||
               action == "punch_right" ||
               action == "kick_left" ||
               action == "kick_right";
    }

    private void UpdateKinectCalibrationGate()
    {
        // Permitir omitir en cualquier momento con ESPACIO o ENTER
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            waitingKinectCalibration = false;
            countdown = 0.6f;
            if (confirmSfx != null && sfxSource != null) sfxSource.PlayOneShot(confirmSfx, 0.8f);
            return;
        }

        KinectUDPReceiver rx = KinectUDPReceiver.Instance;
        if (rx == null || !rx.IsConnected)
        {
            // Si el sensor se desconecta durante la calibración, no bloquear al jugador
            waitingKinectCalibration = false;
            countdown = 0.5f;
            return;
        }

        // PASO 1: Ubicarse en la zona verde en reposo (fija el centro baseX / baseY)
        if (!calibrationZoneLocked)
        {
            bool inZone = rx.HasBody
                          && rx.ZDistance >= ZoneMinZ && rx.ZDistance <= ZoneMaxZ
                          && Mathf.Abs(rx.PelvisX) <= ZoneMaxAbsX;

            if (inZone)
            {
                calibrationHoldTimer += Time.deltaTime;
                calSumX += rx.PelvisX;
                calSumY += rx.PelvisY;
                calSumTilt += rx.ShoulderTilt;
                calSamples++;

                if (calibrationHoldTimer >= CalibrationHoldRequired)
                {
                    if (kinectInput != null && calSamples > 0)
                    {
                        kinectInput.SetCalibratedBaseline(calSumX / calSamples, calSumY / calSamples, calSumTilt / calSamples);
                    }
                    calibrationZoneLocked = true;
                    if (cursorSfx != null && sfxSource != null) sfxSource.PlayOneShot(cursorSfx, 0.9f);
                }
            }
            else
            {
                calibrationHoldTimer = Mathf.Max(0f, calibrationHoldTimer - Time.deltaTime * 2.5f);
                if (calibrationHoldTimer <= 0.01f)
                {
                    calSumX = 0f;
                    calSumY = 0f;
                    calSumTilt = 0f;
                    calSamples = 0;
                }
            }
            return;
        }

        // PASO 2: Validar reconocimiento ML realizando una pose de combate (Bloqueo o Golpe)
        if (rx.HasBody && rx.CurrentConfidence >= 0.48f && IsCalibrationConfirmPose(rx.CurrentAction))
        {
            waitingKinectCalibration = false;
            countdown = 1.25f;
            if (fightCallSfx != null && sfxSource != null) sfxSource.PlayOneShot(fightCallSfx, 0.9f);
            else if (confirmSfx != null && sfxSource != null) sfxSource.PlayOneShot(confirmSfx, 0.9f);
        }
    }

    public void TogglePause()
    {
        IsPaused = !IsPaused;
        Time.timeScale = IsPaused ? 0f : 1f;
        pauseSelectedIndex = 0;
        if (IsPaused && cursorSfx != null && sfxSource != null)
        {
            sfxSource.PlayOneShot(cursorSfx, 0.8f);
        }
    }

    public void ReturnToMainMenu()
    {
        if (arMirrorBackground != null)
        {
            arMirrorBackground.SetARMode(false);
        }
        StoryCampaignProgress.ExitCampaign();
        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu_Scene");
    }

    private void Update()
    {
        if (ken == null || ryu == null) return;

        // Toggle Pausa con Escape o P
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))
        {
            TogglePause();
        }

        if (IsPaused)
        {
            // Navegación en Menú de Pausa
            if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow))
            {
                pauseSelectedIndex = (pauseSelectedIndex - 1 + pauseOptions.Length) % pauseOptions.Length;
                if (cursorSfx != null && sfxSource != null) sfxSource.PlayOneShot(cursorSfx, 0.7f);
            }
            else if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow))
            {
                pauseSelectedIndex = (pauseSelectedIndex + 1) % pauseOptions.Length;
                if (cursorSfx != null && sfxSource != null) sfxSource.PlayOneShot(cursorSfx, 0.7f);
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                ConfirmPauseOption(pauseSelectedIndex);
            }
            return;
        }

        // Si Kinect conecta en los primeros instantes tras cargar la escena, activar la zona de posicionamiento
        if (!hasTriggeredInitialKinectGate && !waitingKinectCalibration && result == null && roundTimer > 97.5f &&
            KinectUDPReceiver.Instance != null && KinectUDPReceiver.Instance.IsConnected)
        {
            hasTriggeredInitialKinectGate = true;
            BeginKinectCalibrationGate();
        }

        if (waitingKinectCalibration)
        {
            UpdateKinectCalibrationGate();
            return;
        }

        countdown = Mathf.Max(0, countdown - Time.deltaTime);
        if (Fighting && roundTimer > 0f)
        {
            roundTimer -= Time.deltaTime;
            if (roundTimer <= 0f && result == null)
            {
                roundTimer = 0f;
                ryuWonRound = ryu.Health > ken.Health;
                result = ken.Health == ryu.Health ? "DRAW GAME" : (ken.Health > ryu.Health ? enemyHudName + " WINS" : "RYU WINS");
                ken.EndRound(ken.Health > ryu.Health);
                ryu.EndRound(ryu.Health > ken.Health);
                ReportGeneticRoundIfNeeded();
            }
        }
        if (Input.GetKeyDown(KeyCode.Return) && !IsPaused && !waitingKinectCalibration) Restart();
        if (result != null && StoryCampaignProgress.IsCampaignActive && ryuWonRound &&
            (Input.GetKeyDown(KeyCode.N) || Input.GetKeyDown(KeyCode.Space)))
        {
            if (arMirrorBackground != null) arMirrorBackground.SetARMode(false);
            StoryCampaignProgress.RecordVictoryAndAdvance();
            return;
        }
        if (result == null && (ken.Health <= 0 || ryu.Health <= 0))
        {
            ryuWonRound = ryu.Health > 0 && ken.Health <= 0;
            result = ken.Health == ryu.Health ? "DOUBLE K.O." : ken.Health > 0 ? enemyHudName + " WINS" : "RYU WINS";
            ken.EndRound(ken.Health > 0);
            ryu.EndRound(ryu.Health > 0);
            ReportGeneticRoundIfNeeded();
        }
    }

    private void ReportGeneticRoundIfNeeded()
    {
        if (roundReportedToGenetics || storyEnemyAI == null || ken == null || ryu == null) return;
        roundReportedToGenetics = true;

        int damageDealtToPlayer = Mathf.Max(0, 100 - ryu.Health);
        bool aiWon = ken.Health > ryu.Health;
        float elapsedSeconds = Mathf.Max(0f, 99f - roundTimer);
        GeneticEnemyEvolver.ReportRoundOutcome(damageDealtToPlayer, ken.Health, aiWon, elapsedSeconds);
    }

    private void ConfirmPauseOption(int index)
    {
        if (confirmSfx != null && sfxSource != null) sfxSource.PlayOneShot(confirmSfx, 0.8f);

        switch (index)
        {
            case 0: // Reanudar
                TogglePause();
                break;
            case 1: // Modo AR Espejo
                if (arMirrorBackground != null)
                {
                    arMirrorBackground.ToggleARMode();
                }
                break;
            case 2: // Recalibrar Kinect
                TogglePause();
                BeginKinectCalibrationGate();
                break;
            case 3: // Reiniciar Ronda
                Restart();
                break;
            case 4: // Volver al Menú
                ReturnToMainMenu();
                break;
        }
    }

    private void OnGUI()
    {
        if (ken == null || ryu == null) return;
        float scale = Mathf.Min(Screen.width / 960f, Screen.height / 540f);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 960 * scale) / 2, 0), Quaternion.identity, Vector3.one * scale);
        GUIStyle label = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };

        if (IsPaused)
        {
            // Fondo oscuro semitransparente completo
            GUI.color = new Color(0.02f, 0.03f, 0.06f, 0.85f);
            GUI.DrawTexture(new Rect(0, 0, 960, 540), Texture2D.whiteTexture);

            // Marco central del Menú de Pausa
            GUI.color = new Color(0.08f, 0.10f, 0.16f, 0.95f);
            GUI.DrawTexture(new Rect(280, 75, 400, 390), Texture2D.whiteTexture);

            // Borde dorado
            GUI.color = new Color(1f, 0.82f, 0.15f, 0.9f);
            GUI.DrawTexture(new Rect(280, 75, 400, 4), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(280, 461, 400, 4), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(280, 75, 4, 390), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(676, 75, 4, 390), Texture2D.whiteTexture);

            // Título
            GUIStyle pauseTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            pauseTitleStyle.normal.textColor = new Color(1f, 0.85f, 0.2f);
            GUI.Label(new Rect(280, 92, 400, 40), "— PAUSA —", pauseTitleStyle);

            // Opciones
            GUIStyle optionStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 19,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            for (int i = 0; i < pauseOptions.Length; i++)
            {
                bool isSel = (i == pauseSelectedIndex);
                optionStyle.normal.textColor = isSel ? new Color(1f, 0.9f, 0.2f) : new Color(0.75f, 0.8f, 0.85f);

                Rect optRect = new Rect(300, 144 + i * 52, 360, 44);
                if (isSel)
                {
                    GUI.color = new Color(0.2f, 0.25f, 0.35f, 0.75f);
                    GUI.DrawTexture(optRect, Texture2D.whiteTexture);
                }

                string labelText = pauseOptions[i];
                if (i == 1 && arMirrorBackground != null)
                {
                    labelText = arMirrorBackground.IsARActive ? "MODO AR ESPEJO: ON" : "MODO AR ESPEJO: OFF";
                }

                string prefix = isSel ? ">>  " : "    ";
                string suffix = isSel ? "  <<" : "";
                if (GUI.Button(optRect, prefix + labelText + suffix, optionStyle))
                {
                    pauseSelectedIndex = i;
                    ConfirmPauseOption(i);
                }
            }

            // Pie de página de ayuda
            GUIStyle hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };
            hintStyle.normal.textColor = new Color(0.6f, 0.65f, 0.75f);
            GUI.Label(new Rect(280, 422, 400, 30), "[W/S/Flechas]: Navegar | [ENTER]: Elegir | [ESC/P]: Reanudar", hintStyle);

            GUI.color = Color.white;
            GUI.matrix = old;
            return;
        }

        if (waitingKinectCalibration)
        {
            DrawKinectCalibrationOverlay();
            GUI.matrix = old;
            return;
        }

        GUI.color = new Color(0.04f, 0.04f, 0.04f, 0.85f);
        GUI.DrawTexture(new Rect(20, 8, 400, 61), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(540, 8, 400, 61), Texture2D.whiteTexture);
        GUI.color = Color.white;
        Bar(new Rect(30, 42, 380, 19), ken.Health, new Color(0.95f, 0.25f, 0.2f));
        Bar(new Rect(550, 42, 380, 19), ryu.Health, new Color(0.2f, 0.8f, 0.8f));

        // Caja Central del Contador de Tiempo (99s)
        Rect timerBox = new Rect(436, 12, 88, 54);
        GUI.color = new Color(0.04f, 0.05f, 0.09f, 0.95f);
        GUI.DrawTexture(timerBox, Texture2D.whiteTexture);
        GUI.color = new Color(0.95f, 0.78f, 0.2f, 1f);
        GUI.DrawTexture(new Rect(timerBox.x, timerBox.y, timerBox.width, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(timerBox.x, timerBox.y + timerBox.height - 2, timerBox.width, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(timerBox.x, timerBox.y, 2, timerBox.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(timerBox.x + timerBox.width - 2, timerBox.y, 2, timerBox.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        int secLeft = Mathf.CeilToInt(roundTimer);
        GUIStyle tStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 32,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        tStyle.normal.textColor = secLeft <= 15 ? new Color(1f, 0.22f, 0.2f) : new Color(1f, 0.88f, 0.15f);
        GUI.Label(timerBox, secLeft.ToString("D2"), tStyle);
        GUI.Label(new Rect(30, 12, 300, 30), enemyHudName + "   " + ken.Health, label);
        label.alignment = TextAnchor.UpperRight;
        GUI.Label(new Rect(630, 12, 300, 30), "RYU   " + ryu.Health, label);
        label.alignment = TextAnchor.MiddleCenter;
        label.fontSize = 30;
        if (result != null || countdown > 0)
        {
            GUI.color = new Color(0.04f, 0.04f, 0.04f, 0.85f);
            GUI.DrawTexture(new Rect(270, 80, 420, 60), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        GUI.Label(new Rect(270, 80, 420, 60), result ?? (countdown > 0 ? (countdown <= 0.45f ? "FIGHT!" : "READY") : ""), label);
        if (result != null)
        {
            if (StoryCampaignProgress.IsCampaignActive)
            {
                if (ryuWonRound)
                {
                    if (GUI.Button(new Rect(275, 145, 150, 36), "Revancha [ENTER]")) Restart();
                    if (GUI.Button(new Rect(435, 145, 255, 36), "Subir en la Torre [N / ESPACIO]"))
                    {
                        if (arMirrorBackground != null) arMirrorBackground.SetARMode(false);
                        StoryCampaignProgress.RecordVictoryAndAdvance();
                    }
                }
                else
                {
                    if (GUI.Button(new Rect(335, 145, 290, 36), "Derrota — Reintentar Combate [ENTER]")) Restart();
                }
            }
            else if (GUI.Button(new Rect(410, 145, 140, 36), "Revancha"))
            {
                Restart();
            }
        }

        // Banner informativo de controles en vivo
        GUI.color = new Color(0.04f, 0.05f, 0.08f, 0.85f);
        GUI.DrawTexture(new Rect(80, 498, 800, 34), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUIStyle controlHint = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        controlHint.normal.textColor = new Color(1f, 0.92f, 0.4f);
        string bottomHint = storyEnemyAI != null
            ? "RIVAL: [" + storyEnemyAI.GetDifficultyLabel() + "]   ||   RYU: [KINECT / Flechas + NumPad]   ||   [F8] Espejo AR | [ESC] Pausa"
            : "KEN: [WASD] Mover | [J/K/L/O] Ataques   ||   RYU: [KINECT / Flechas]   ||   [F8] Espejo AR | [ESC] Pausa";
        GUI.Label(new Rect(80, 498, 800, 34), bottomHint, controlHint);

        GUI.matrix = old;
    }

    private void DrawKinectCalibrationOverlay()
    {
        KinectUDPReceiver rx = KinectUDPReceiver.Instance;
        bool hasBody = rx != null && rx.HasBody;
        float z = hasBody ? rx.ZDistance : 0f;
        float rawX = hasBody ? rx.PelvisX : 0f;
        bool invX = kinectInput == null || kinectInput.IsHorizontalInverted;
        float displayX = invX ? -rawX : rawX;

        bool zOk = hasBody && z >= ZoneMinZ && z <= ZoneMaxZ;
        bool xOk = hasBody && Mathf.Abs(rawX) <= ZoneMaxAbsX;
        bool inZone = zOk && xOk;

        // Fondo oscuro semitransparente
        GUI.color = new Color(0.03f, 0.04f, 0.07f, 0.86f);
        GUI.DrawTexture(new Rect(0, 0, 960, 540), Texture2D.whiteTexture);

        // Panel central estilo CPS-3
        Rect panel = new Rect(180, 55, 600, 430);
        GUI.color = new Color(0.07f, 0.09f, 0.14f, 0.96f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);

        Color frameCol = (calibrationZoneLocked || inZone) ? new Color(0.18f, 0.95f, 0.45f, 1f) : new Color(1f, 0.82f, 0.15f, 1f);
        GUI.color = frameCol;
        GUI.DrawTexture(new Rect(panel.x, panel.y, panel.width, 4), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(panel.x, panel.y + panel.height - 4, panel.width, 4), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(panel.x, panel.y, 4, panel.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(panel.x + panel.width - 4, panel.y, 4, panel.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 22,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        titleStyle.normal.textColor = frameCol;
        string headerText = calibrationZoneLocked
            ? "PASO 2/2: ¡CONFIRMA CON UNA POSE!"
            : "PASO 1/2: ZONA DE COMBATE AZURE KINECT";
        GUI.Label(new Rect(panel.x, panel.y + 16, panel.width, 32), headerText, titleStyle);

        GUIStyle subStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleCenter
        };
        subStyle.normal.textColor = new Color(0.8f, 0.85f, 0.92f);
        string subText = calibrationZoneLocked
            ? "Posición fijada. Haz BLOQUEO o un PUÑETAZO / PATADA para verificar detección e iniciar"
            : "Ubícate dentro del recuadro verde para fijar tu centro antes de pelear";
        GUI.Label(new Rect(panel.x, panel.y + 48, panel.width, 22), subText, subStyle);

        // Radar cenital de piso (X en [-1.2, 1.2]m, Z en [0.6, 3.6]m)
        Rect radar = new Rect(panel.x + 120, panel.y + 84, 360, 185);
        GUI.color = new Color(0.04f, 0.06f, 0.10f, 1f);
        GUI.DrawTexture(radar, Texture2D.whiteTexture);

        // Barra del sensor arriba del radar
        GUI.color = new Color(0.3f, 0.85f, 1f, 0.9f);
        GUI.DrawTexture(new Rect(radar.x + radar.width * 0.5f - 45, radar.y + 4, 90, 6), Texture2D.whiteTexture);
        GUIStyle tinyStyle = new GUIStyle(GUI.skin.label) { fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        tinyStyle.normal.textColor = new Color(0.55f, 0.9f, 1f);
        GUI.Label(new Rect(radar.x, radar.y + 10, radar.width, 16), "SENSOR AZURE KINECT", tinyStyle);

        // Zona óptima verde proyectada en el radar
        float mapMinZ = 0.6f, mapMaxZ = 3.6f, mapHalfX = 1.2f;
        float zoneX0 = radar.x + ((mapHalfX - ZoneMaxAbsX) / (2f * mapHalfX)) * radar.width;
        float zoneW = ((2f * ZoneMaxAbsX) / (2f * mapHalfX)) * radar.width;
        float zoneY0 = radar.y + 26f + ((ZoneMinZ - mapMinZ) / (mapMaxZ - mapMinZ)) * (radar.height - 34f);
        float zoneH = ((ZoneMaxZ - ZoneMinZ) / (mapMaxZ - mapMinZ)) * (radar.height - 34f);
        Rect targetZone = new Rect(zoneX0, zoneY0, zoneW, zoneH);

        GUI.color = inZone ? new Color(0.15f, 0.85f, 0.38f, 0.35f) : new Color(0.15f, 0.75f, 0.35f, 0.18f);
        GUI.DrawTexture(targetZone, Texture2D.whiteTexture);
        GUI.color = new Color(0.2f, 0.95f, 0.45f, 0.95f);
        GUI.DrawTexture(new Rect(targetZone.x, targetZone.y, targetZone.width, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(targetZone.x, targetZone.y + targetZone.height - 2, targetZone.width, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(targetZone.x, targetZone.y, 2, targetZone.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(targetZone.x + targetZone.width - 2, targetZone.y, 2, targetZone.height), Texture2D.whiteTexture);

        tinyStyle.normal.textColor = new Color(0.55f, 1f, 0.7f);
        GUI.Label(targetZone, "ZONA ÓPTIMA\n1.5m - 2.8m", tinyStyle);

        // Punto del jugador en vivo dentro del radar
        if (hasBody)
        {
            float normX = Mathf.Clamp01((displayX + mapHalfX) / (2f * mapHalfX));
            float normZ = Mathf.Clamp01((z - mapMinZ) / (mapMaxZ - mapMinZ));
            float px = radar.x + normX * radar.width;
            float py = radar.y + 26f + normZ * (radar.height - 34f);

            GUI.color = inZone ? new Color(0.2f, 1f, 0.5f, 1f) : new Color(1f, 0.4f, 0.25f, 1f);
            GUI.DrawTexture(new Rect(px - 8, py - 8, 16, 16), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;

        // Instrucción direccional clara (Paso 1: Posición | Paso 2: Pose de confirmación)
        string guidance;
        if (calibrationZoneLocked)
        {
            string livePose = hasBody ? (rx.CurrentAction ?? "idle").ToUpper() : "SIN CUERPO";
            guidance = $"⚡ HAZ BLOQUEO (🛡️) O UN GOLPE (🥊) PARA EMPEZAR  [Pose actual: {livePose}]";
        }
        else if (!hasBody)
        {
            guidance = "PÁRATE FRENTE AL KINECT PARA DETECTAR TU CUERPO";
        }
        else if (z < ZoneMinZ)
        {
            guidance = $"↓ DA UN PASO ATRÁS  (Muy cerca: {z:F2}m | Ideal: 1.5–2.8m)";
        }
        else if (z > ZoneMaxZ)
        {
            guidance = $"↑ ACÉRCATE UN POCO AL SENSOR  (Lejos: {z:F2}m | Ideal: 1.5–2.8m)";
        }
        else if (displayX < -ZoneMaxAbsX)
        {
            guidance = $"MUÉVETE A LA DERECHA →  (Desvío: {displayX:+0.00;-0.00}m)";
        }
        else if (displayX > ZoneMaxAbsX)
        {
            guidance = $"← MUÉVETE A LA IZQUIERDA  (Desvío: {displayX:+0.00;-0.00}m)";
        }
        else
        {
            guidance = $"✓ ¡POSICIÓN PERFECTA! FIJANDO CENTRO... ({calibrationHoldTimer:F1}s / {CalibrationHoldRequired:F1}s)";
        }

        GUIStyle guideStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        guideStyle.normal.textColor = (calibrationZoneLocked || inZone) ? new Color(0.25f, 1f, 0.55f) : new Color(1f, 0.85f, 0.25f);
        GUI.Label(new Rect(panel.x + 20, panel.y + 282, panel.width - 40, 30), guidance, guideStyle);

        // Barra de progreso de calibración (0–50% zona, 50–100% pose confirmada)
        float pct = calibrationZoneLocked ? 0.75f : Mathf.Clamp01(calibrationHoldTimer / CalibrationHoldRequired) * 0.5f;
        Rect barBg = new Rect(panel.x + 90, panel.y + 322, panel.width - 180, 22);
        GUI.color = new Color(0.12f, 0.15f, 0.22f, 1f);
        GUI.DrawTexture(barBg, Texture2D.whiteTexture);
        GUI.color = calibrationZoneLocked ? new Color(0.2f, 0.85f, 1f, 1f) : new Color(0.18f, 0.92f, 0.45f, 1f);
        GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * pct, barBg.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUIStyle pctStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        pctStyle.normal.textColor = Color.white;
        string barLabel = calibrationZoneLocked
            ? "CENTRO CALIBRADO ✓ — ESPERANDO POSE DE COMBATE..."
            : $"PASO 1/2 CALIBRANDO CENTRO: {Mathf.RoundToInt((calibrationHoldTimer / CalibrationHoldRequired) * 100f)}%";
        GUI.Label(barBg, barLabel, pctStyle);

        // Pie de ayuda
        GUIStyle footStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter };
        footStyle.normal.textColor = new Color(0.68f, 0.74f, 0.84f);
        GUI.Label(new Rect(panel.x + 20, panel.y + 365, panel.width - 40, 24),
            hasBody ? $"Telemetría en vivo — Distancia Z: {z:F2}m | Lateral X: {displayX:+0.00;-0.00}m" : "Esperando cuerpo frente al sensor...",
            footStyle);
        GUI.Label(new Rect(panel.x + 20, panel.y + 392, panel.width - 40, 24),
            "[ESPACIO / ENTER]: Omitir y empezar combate ahora  |  [ESC]: Pausa",
            footStyle);
    }

    private static void Bar(Rect rect, int health, Color color)
    {
        GUI.color = new Color(0.08f, 0.08f, 0.08f, 0.9f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        rect.width *= health / 100f;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private void OnDestroy()
    {
        if (ken != null) Destroy(ken.gameObject);
        if (ryu != null) Destroy(ryu.gameObject);
    }
}
