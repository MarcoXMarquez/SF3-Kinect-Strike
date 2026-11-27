using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using StreetFighter3.Core;
using StreetFighter3.Environment;
using StreetFighter3.Loading;

namespace StreetFighter3.AI.Steering
{
    /// <summary>
    /// Controlador principal del minijuego "Tormenta de Gou-Hadou (Parry Swarm)".
    /// Versión visual completa estilo arcade CPS-3:
    /// - Pilares de roca físicos que la bandada rodea usando Evasión + Flocking (Separación, Alineación, Cohesión).
    /// - Estelas luminosas en los 26 proyectiles Gou-Hadou de Akuma.
    /// - Portal dimensional Rinnegan que se desbloquea al recolectar 5 Orbes Denjin.
    /// - Explosiones VFX (Super Art Flash, Critical Sparks, Parry Azul), Screen Shake y Audio SFX/BGM.
    /// - Integración directa con Modo Espejo AR (F8) y Modo Historia (Capítulo V).
    /// </summary>
    public class FlockingSwarmMinigame : MonoBehaviour
    {
        [Header("Sprites del Minijuego (Asignados por FlockingMinigameBuilder)")]
        [SerializeField] private Sprite[] ryuIdleFrames;
        [SerializeField] private Sprite[] ryuWalkFrames;
        [SerializeField] private Sprite[] gouHadouFrames;
        [SerializeField] private Sprite[] parryFlashFrames;
        [SerializeField] private Sprite[] denjinOrbFrames;
        [SerializeField] private Sprite[] burstVfxFrames;
        [SerializeField] private Sprite[] hitSparkFrames;

        [Header("Configuración de Arena y Enjambre")]
        [SerializeField] private Rect arenaBounds = new Rect(-9.15f, -4.55f, 18.3f, 8.85f);
        [SerializeField] private int swarmSize = 32;
        [SerializeField] private int requiredOrbsForPortal = 5;
        [SerializeField] private float playerMoveSpeed = 6.2f;
        [SerializeField] private int maxPlayerHealth = 4;
        [SerializeField] private float parryRadius = 3.2f;
        [SerializeField] private float parryCooldown = 1.45f;
        [SerializeField] private float playerHitRadius = 0.42f;
        [SerializeField] private float orbCollectRadius = 0.72f;
        [SerializeField] private float portalReachRadius = 1.05f;

        [Header("Referencias de Escena")]
        [SerializeField] private ARCameraMirrorBackground arMirrorBackground;
        [SerializeField] private Transform portalTransform;
        [SerializeField] private Renderer portalRenderer;
        [SerializeField] private List<Rect> obstacleRects = new List<Rect>();

        private readonly List<ISteeringAgent> steeringAgents = new List<ISteeringAgent>();
        private readonly List<FlockingBoidAgent> boidAgents = new List<FlockingBoidAgent>();
        private FlockingBehavior flockingBehavior;

        private Camera cachedCamera;
        private Vector3 cameraBasePosition;
        private float screenShakeTimer = 0f;
        private float screenShakeIntensity = 0f;

        private Transform playerTransform;
        private SpriteRenderer playerRenderer;
        private SpriteFrameAnimator playerAnimator;

        private Transform parryEffectTransform;
        private SpriteRenderer parryEffectRenderer;
        private SpriteFrameAnimator parryEffectAnimator;

        private Transform burstVfxTransform;
        private SpriteRenderer burstVfxRenderer;
        private SpriteFrameAnimator burstVfxAnimator;
        private float burstVfxTimer = 0f;

        private Transform orbTransform;
        private SpriteRenderer orbRenderer;
        private SpriteFrameAnimator orbAnimator;

        private AudioSource bgmSource;
        private AudioSource sfxSource;
        private AudioClip collectSfx;
        private AudioClip parrySfx;

        private int currentHealth;
        private int score;
        private int orbsCollected;
        private int parriedCount;
        private float survivalTime;
        private float parryCooldownTimer;
        private float parryRepelTimer;
        private float invulnerabilityTimer;
        private bool portalUnlocked;
        private bool isVictory;
        private bool isGameOver;

        private GUIStyle titleStyle;
        private GUIStyle hudStyle;
        private GUIStyle ruleStyle;
        private GUIStyle hintStyle;

        public void ConfigureAssets(
            Sprite[] ryuIdle,
            Sprite[] ryuWalk,
            Sprite[] akumaGouHadou,
            Sprite[] parryFlash,
            Sprite[] denjinOrb,
            Sprite[] superBurst,
            Sprite[] critSparks,
            ARCameraMirrorBackground arController,
            Transform portalTr,
            Renderer portalRend,
            List<Rect> pillarRects)
        {
            ryuIdleFrames = ryuIdle;
            ryuWalkFrames = ryuWalk;
            gouHadouFrames = akumaGouHadou;
            parryFlashFrames = parryFlash;
            denjinOrbFrames = denjinOrb;
            burstVfxFrames = superBurst;
            hitSparkFrames = critSparks;
            arMirrorBackground = arController;
            portalTransform = portalTr;
            portalRenderer = portalRend;
            obstacleRects = pillarRects != null ? new List<Rect>(pillarRects) : new List<Rect>();
        }

        private void Start()
        {
            cachedCamera = Camera.main;
            if (cachedCamera == null) cachedCamera = FindFirstObjectByType<Camera>();
            if (cachedCamera != null) cameraBasePosition = cachedCamera.transform.position;

            if (arMirrorBackground == null)
            {
                TryGetComponent(out arMirrorBackground);
                if (arMirrorBackground == null)
                {
                    arMirrorBackground = gameObject.AddComponent<ARCameraMirrorBackground>();
                }
            }

            SetupAudio();

            flockingBehavior = new FlockingBehavior(steeringAgents);
            flockingBehavior.SetObstacles(obstacleRects);
            BuildRuntimeEntities();
            RestartGame();
        }

        private void SetupAudio()
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            collectSfx = Resources.Load<AudioClip>("Audio/Menu_Confirm_Start");
            parrySfx = Resources.Load<AudioClip>("Audio/Menu_Cursor_Select");

            AudioClip bgm = Resources.Load<AudioClip>("Audio/BGM_Japan");
            if (bgm != null)
            {
                bgmSource = gameObject.AddComponent<AudioSource>();
                bgmSource.clip = bgm;
                bgmSource.loop = true;
                bgmSource.volume = 0.42f;
                bgmSource.Play();
            }
        }

        private void BuildRuntimeEntities()
        {
            // 1. Jugador (Ryu) proporcionado a la arena táctica amplia
            GameObject playerObj = new GameObject("Player_Ryu");
            playerObj.transform.SetParent(transform, false);
            playerTransform = playerObj.transform;
            playerTransform.localScale = new Vector3(0.74f, 0.74f, 1f);

            playerRenderer = playerObj.AddComponent<SpriteRenderer>();
            playerRenderer.sortingOrder = 16;
            playerAnimator = playerObj.AddComponent<SpriteFrameAnimator>();
            if (ryuIdleFrames != null && ryuIdleFrames.Length > 0)
            {
                playerAnimator.PlayAnimation(ryuIdleFrames, true);
            }

            // 2. Efecto visual de Parry Azul (hijo de Ryu)
            GameObject parryObj = new GameObject("Parry_Blue_Flash_VFX");
            parryObj.transform.SetParent(playerTransform, false);
            parryEffectTransform = parryObj.transform;
            parryEffectTransform.localScale = new Vector3(2.8f, 2.8f, 1f);

            parryEffectRenderer = parryObj.AddComponent<SpriteRenderer>();
            parryEffectRenderer.sortingOrder = 22;
            parryEffectRenderer.enabled = false;
            parryEffectAnimator = parryObj.AddComponent<SpriteFrameAnimator>();

            // 3. Efecto de explosión reutilizable (recolección de orbes / daño / portal)
            GameObject burstObj = new GameObject("Burst_Impact_VFX");
            burstObj.transform.SetParent(transform, false);
            burstVfxTransform = burstObj.transform;
            burstVfxTransform.localScale = new Vector3(1.8f, 1.8f, 1f);

            burstVfxRenderer = burstObj.AddComponent<SpriteRenderer>();
            burstVfxRenderer.sortingOrder = 24;
            burstVfxRenderer.enabled = false;
            burstVfxAnimator = burstObj.AddComponent<SpriteFrameAnimator>();

            // 4. Orbe coleccionable de energía (09_Guard_Block_Sparks tintado cian/dorado brillante)
            GameObject orbObj = new GameObject("Collectible_Denjin_Orb");
            orbObj.transform.SetParent(transform, false);
            orbTransform = orbObj.transform;
            orbTransform.localScale = new Vector3(1.15f, 1.15f, 1f);

            orbRenderer = orbObj.AddComponent<SpriteRenderer>();
            orbRenderer.color = new Color(0.35f, 0.95f, 1f, 1f);
            orbRenderer.sortingOrder = 14;
            orbAnimator = orbObj.AddComponent<SpriteFrameAnimator>();
            if (denjinOrbFrames != null && denjinOrbFrames.Length > 0)
            {
                orbAnimator.PlayAnimation(denjinOrbFrames, true);
            }

            // 5. Enjambre de Boids (Proyectiles Gou-Hadou de Akuma con estelas luminosas)
            GameObject swarmContainer = new GameObject("GouHadou_Swarm_Container");
            swarmContainer.transform.SetParent(transform, false);

            steeringAgents.Clear();
            boidAgents.Clear();

            for (int i = 0; i < swarmSize; i++)
            {
                GameObject boidObj = new GameObject("GouHadou_Boid_" + i.ToString("D2"));
                boidObj.transform.SetParent(swarmContainer.transform, false);
                boidObj.transform.localScale = new Vector3(0.42f, 0.42f, 1f);

                FlockingBoidAgent agent = boidObj.AddComponent<FlockingBoidAgent>();
                agent.Initialize(flockingBehavior, arenaBounds, obstacleRects, gouHadouFrames, Vector2.right);

                boidAgents.Add(agent);
                steeringAgents.Add(agent);
            }
        }

        public void RestartGame()
        {
            currentHealth = maxPlayerHealth;
            score = 0;
            orbsCollected = 0;
            parriedCount = 0;
            survivalTime = 0f;
            parryCooldownTimer = 0f;
            parryRepelTimer = 0f;
            invulnerabilityTimer = 1.0f;
            portalUnlocked = false;
            isVictory = false;
            isGameOver = false;

            if (playerTransform != null)
            {
                playerTransform.position = new Vector3(-8.0f, -3.5f, 0f);
            }
            if (playerRenderer != null)
            {
                playerRenderer.color = Color.white;
            }
            if (orbRenderer != null)
            {
                orbRenderer.enabled = true;
            }

            UpdatePortalVisual(false);

            // Distribuir la bandada en el cuadrante opuesto al inicio de Ryu
            for (int i = 0; i < boidAgents.Count; i++)
            {
                float angle = (i / (float)Mathf.Max(1, boidAgents.Count)) * Mathf.PI * 2f;
                Vector2 spawnPos = new Vector2(
                    Mathf.Clamp(2.2f + Mathf.Cos(angle) * 3.2f, arenaBounds.xMin + 0.6f, arenaBounds.xMax - 0.6f),
                    Mathf.Clamp(0.6f + Mathf.Sin(angle) * 2.3f, arenaBounds.yMin + 0.6f, arenaBounds.yMax - 0.6f));
                boidAgents[i].transform.position = new Vector3(spawnPos.x, spawnPos.y, 0f);
                Vector2 tangent = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * 2.8f;
                boidAgents[i].ResetVelocity(tangent);
            }

            RespawnDenjinOrb();
        }

        private void Update()
        {
            HandleGlobalHotkeys();
            UpdateCameraShake(Time.unscaledDeltaTime);

            if (burstVfxTimer > 0f)
            {
                burstVfxTimer -= Time.deltaTime;
                if (burstVfxTimer <= 0f && burstVfxRenderer != null)
                {
                    burstVfxRenderer.enabled = false;
                }
            }

            if (isVictory)
            {
                if (StoryCampaignProgress.IsCampaignActive && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.N)))
                {
                    if (arMirrorBackground != null) arMirrorBackground.SetARMode(false);
                    StoryCampaignProgress.AdvanceToNextChapter();
                }
                return;
            }

            if (isGameOver) return;

            float dt = Time.deltaTime;
            survivalTime += dt;

            if (parryCooldownTimer > 0f) parryCooldownTimer -= dt;
            if (parryRepelTimer > 0f)
            {
                parryRepelTimer -= dt;
                if (parryRepelTimer <= 0f && parryEffectRenderer != null)
                {
                    parryEffectRenderer.enabled = false;
                }
            }

            if (invulnerabilityTimer > 0f)
            {
                invulnerabilityTimer -= dt;
                if (playerRenderer != null)
                {
                    float blink = Mathf.PingPong(Time.time * 18f, 1f) > 0.5f ? 1f : 0.35f;
                    playerRenderer.color = invulnerabilityTimer > 0f
                        ? new Color(1f, 0.45f, 0.45f, blink)
                        : Color.white;
                }
            }

            // Pulso suave del orbe y del portal
            if (orbTransform != null && orbRenderer != null && orbRenderer.enabled)
            {
                float orbPulse = 1.0f + Mathf.Sin(Time.time * 6.5f) * 0.14f;
                orbTransform.localScale = new Vector3(orbPulse, orbPulse, 1f);
            }

            if (portalTransform != null && portalUnlocked)
            {
                float pPulse = 1.75f + Mathf.Sin(Time.time * 5f) * 0.15f;
                portalTransform.localScale = new Vector3(pPulse, pPulse, 1f);
            }

            UpdatePlayerMovement(dt);

            if (Input.GetKeyDown(KeyCode.Space) && parryCooldownTimer <= 0f)
            {
                TriggerParryPulse();
            }

            if (flockingBehavior != null && playerTransform != null)
            {
                flockingBehavior.SetTarget(playerTransform.position, true, parryRepelTimer > 0f);
            }

            Vector2 playerPos = playerTransform != null ? (Vector2)playerTransform.position : Vector2.zero;
            float hitRadSq = playerHitRadius * playerHitRadius;

            for (int i = 0; i < boidAgents.Count; i++)
            {
                FlockingBoidAgent boid = boidAgents[i];
                boid.TickAgent(dt);

                if (invulnerabilityTimer <= 0f && !boid.IsParried)
                {
                    Vector2 delta = boid.Position - playerPos;
                    if (delta.sqrMagnitude <= hitRadSq)
                    {
                        HandlePlayerHit(boid);
                    }
                }
            }

            // Recolección de Orbes Denjin
            if (!portalUnlocked && orbTransform != null)
            {
                Vector2 toOrb = (Vector2)orbTransform.position - playerPos;
                if (toOrb.sqrMagnitude <= orbCollectRadius * orbCollectRadius)
                {
                    orbsCollected++;
                    score += 150;
                    PlayBurstVfx(orbTransform.position, burstVfxFrames, new Color(0.35f, 0.95f, 1f, 1f), 0.42f);
                    TriggerShake(0.14f, 0.10f);
                    if (collectSfx != null && sfxSource != null) sfxSource.PlayOneShot(collectSfx, 0.85f);

                    if (orbsCollected >= requiredOrbsForPortal)
                    {
                        portalUnlocked = true;
                        if (orbRenderer != null) orbRenderer.enabled = false;
                        UpdatePortalVisual(true);
                        if (portalTransform != null)
                        {
                            PlayBurstVfx(portalTransform.position, burstVfxFrames, new Color(0.85f, 0.4f, 1f, 1f), 0.65f);
                        }
                        TriggerShake(0.28f, 0.18f);
                    }
                    else
                    {
                        RespawnDenjinOrb();
                    }
                }
            }

            // Llegada al Portal Rinnegan desbloqueado -> Victoria
            if (portalUnlocked && portalTransform != null)
            {
                Vector2 toPortal = (Vector2)portalTransform.position - playerPos;
                if (toPortal.sqrMagnitude <= portalReachRadius * portalReachRadius)
                {
                    isVictory = true;
                    score += 500 + currentHealth * 100;
                    PlayBurstVfx(portalTransform.position, burstVfxFrames, new Color(1f, 0.9f, 0.35f, 1f), 0.7f);
                    if (collectSfx != null && sfxSource != null) sfxSource.PlayOneShot(collectSfx, 1.0f);
                }
            }
        }

        private void HandleGlobalHotkeys()
        {
            if (flockingBehavior != null)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) flockingBehavior.EnableSeparation = !flockingBehavior.EnableSeparation;
                if (Input.GetKeyDown(KeyCode.Alpha2)) flockingBehavior.EnableAlignment = !flockingBehavior.EnableAlignment;
                if (Input.GetKeyDown(KeyCode.Alpha3)) flockingBehavior.EnableCohesion = !flockingBehavior.EnableCohesion;
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                RestartGame();
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (arMirrorBackground != null) arMirrorBackground.SetARMode(false);
                StoryCampaignProgress.ExitCampaign();
                Time.timeScale = 1f;
                SceneManager.LoadScene("MainMenu_Scene");
            }
        }

        private void UpdatePlayerMovement(float dt)
        {
            if (playerTransform == null) return;

            float moveX = 0f;
            float moveY = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) moveX -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) moveX += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) moveY -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) moveY += 1f;

            Vector2 moveDir = new Vector2(moveX, moveY);
            bool isMoving = moveDir.sqrMagnitude > 0.01f;

            if (isMoving)
            {
                moveDir.Normalize();
                Vector3 pos = playerTransform.position;
                float nextX = Mathf.Clamp(pos.x + moveDir.x * playerMoveSpeed * dt, arenaBounds.xMin + 0.42f, arenaBounds.xMax - 0.42f);
                float nextY = Mathf.Clamp(pos.y + moveDir.y * playerMoveSpeed * dt, arenaBounds.yMin + 0.42f, arenaBounds.yMax - 0.42f);

                // Colisión deslizante con los pilares de roca
                if (!IsInsideAnyObstacle(nextX, pos.y, 0.36f)) pos.x = nextX;
                if (!IsInsideAnyObstacle(pos.x, nextY, 0.36f)) pos.y = nextY;

                playerTransform.position = pos;

                if (playerRenderer != null && Mathf.Abs(moveDir.x) > 0.05f)
                {
                    playerRenderer.flipX = moveDir.x < 0f;
                }

                if (playerAnimator != null && ryuWalkFrames != null && ryuWalkFrames.Length > 0)
                {
                    playerAnimator.PlayAnimation(ryuWalkFrames, true);
                }
            }
            else if (playerAnimator != null && ryuIdleFrames != null && ryuIdleFrames.Length > 0)
            {
                playerAnimator.PlayAnimation(ryuIdleFrames, true);
            }
        }

        private bool IsInsideAnyObstacle(float x, float y, float padding)
        {
            for (int i = 0; i < obstacleRects.Count; i++)
            {
                Rect r = obstacleRects[i];
                if (x > r.xMin - padding && x < r.xMax + padding &&
                    y > r.yMin - padding && y < r.yMax + padding)
                {
                    return true;
                }
            }
            return false;
        }

        private void TriggerParryPulse()
        {
            parryCooldownTimer = parryCooldown;
            parryRepelTimer = 0.58f;
            TriggerShake(0.18f, 0.14f);
            if (parrySfx != null && sfxSource != null) sfxSource.PlayOneShot(parrySfx, 0.9f);

            if (parryEffectRenderer != null)
            {
                parryEffectRenderer.enabled = true;
                if (parryEffectAnimator != null && parryFlashFrames != null && parryFlashFrames.Length > 0)
                {
                    parryEffectAnimator.PlayAnimation(parryFlashFrames, false);
                }
            }

            Vector2 playerPos = playerTransform.position;
            float parryRadSq = parryRadius * parryRadius;
            int hitInPulse = 0;

            for (int i = 0; i < boidAgents.Count; i++)
            {
                FlockingBoidAgent boid = boidAgents[i];
                Vector2 away = boid.Position - playerPos;
                float distSq = away.sqrMagnitude;

                if (distSq <= parryRadSq)
                {
                    Vector2 dir = distSq > 0.0001f ? away.normalized : Random.insideUnitCircle.normalized;
                    boid.ApplyParryImpulse(dir * 8.2f, 0.95f);
                    hitInPulse++;
                }
            }

            if (hitInPulse > 0)
            {
                parriedCount += hitInPulse;
                score += hitInPulse * 35;
            }
        }

        private void HandlePlayerHit(FlockingBoidAgent attacker)
        {
            currentHealth = Mathf.Max(0, currentHealth - 1);
            invulnerabilityTimer = 1.25f;
            TriggerShake(0.26f, 0.22f);
            PlayBurstVfx(playerTransform.position, hitSparkFrames, Color.white, 0.35f);

            Vector2 pushDir = (attacker.Position - (Vector2)playerTransform.position).normalized;
            if (pushDir.sqrMagnitude < 0.01f) pushDir = Vector2.up;
            attacker.ApplyParryImpulse(pushDir * 6.8f, 0.55f);

            if (currentHealth <= 0)
            {
                isGameOver = true;
                if (playerRenderer != null) playerRenderer.color = new Color(1f, 0.28f, 0.28f, 0.85f);
            }
        }

        private void PlayBurstVfx(Vector3 worldPos, Sprite[] frames, Color tint, float duration)
        {
            if (burstVfxRenderer == null || frames == null || frames.Length == 0) return;
            burstVfxTransform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            burstVfxRenderer.color = tint;
            burstVfxRenderer.enabled = true;
            burstVfxTimer = duration;
            if (burstVfxAnimator != null) burstVfxAnimator.PlayAnimation(frames, false);
        }

        private void UpdatePortalVisual(bool unlocked)
        {
            if (portalTransform != null)
            {
                portalTransform.localScale = unlocked ? new Vector3(1.95f, 1.95f, 1f) : new Vector3(0.85f, 0.85f, 1f);
            }
            if (portalRenderer != null)
            {
                portalRenderer.enabled = true;
            }
        }

        private void TriggerShake(float duration, float intensity)
        {
            screenShakeTimer = Mathf.Max(screenShakeTimer, duration);
            screenShakeIntensity = Mathf.Max(screenShakeIntensity, intensity);
        }

        private void UpdateCameraShake(float dt)
        {
            if (cachedCamera == null) return;
            if (screenShakeTimer > 0f)
            {
                screenShakeTimer -= dt;
                Vector2 offset = Random.insideUnitCircle * screenShakeIntensity;
                cachedCamera.transform.position = cameraBasePosition + new Vector3(offset.x, offset.y, 0f);
                if (screenShakeTimer <= 0f)
                {
                    cachedCamera.transform.position = cameraBasePosition;
                    screenShakeIntensity = 0f;
                }
            }
        }

        private void RespawnDenjinOrb()
        {
            if (orbTransform == null) return;

            Vector2 playerPos = playerTransform != null ? (Vector2)playerTransform.position : Vector2.zero;
            Vector2 candidate = Vector2.zero;

            for (int attempt = 0; attempt < 24; attempt++)
            {
                candidate = new Vector2(
                    Random.Range(arenaBounds.xMin + 0.9f, arenaBounds.xMax - 0.9f),
                    Random.Range(arenaBounds.yMin + 0.8f, arenaBounds.yMax - 0.8f));

                if (IsInsideAnyObstacle(candidate.x, candidate.y, 0.55f)) continue;
                if ((candidate - playerPos).sqrMagnitude >= 6.5f) break;
            }

            orbTransform.position = new Vector3(candidate.x, candidate.y, 0f);
        }

        private void OnGUI()
        {
            EnsureGuiStyles();

            float scale = Mathf.Min(Screen.width / 960f, Screen.height / 540f);
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 960f * scale) * 0.5f, 0f, 0f), Quaternion.identity, Vector3.one * scale);

            // Marco superior CPS-3 compacto (sin tapar el borde de la arena)
            DrawArcadeBox(new Rect(18, 6, 924, 34), new Color(0.04f, 0.05f, 0.10f, 0.88f), new Color(1f, 0.82f, 0.18f, 0.92f));

            string portalState = portalUnlocked ? "¡PORTAL ABIERTO!" : ("ORBES: " + orbsCollected + "/" + requiredOrbsForPortal);
            string parryStatus = parryCooldownTimer <= 0f ? "PARRY LISTO [ESPACIO]" : ("PARRY " + parryCooldownTimer.ToString("F1") + "s");
            string hudLine =
                "VIDA: " + currentHealth + "/" + maxPlayerHealth +
                "   |   " + portalState +
                "   |   PUNTOS: " + score +
                "   |   " + parryStatus +
                "   |   " + survivalTime.ToString("F1") + "s";
            GUI.Label(new Rect(24, 8, 912, 30), hudLine, hudStyle);

            // Panel táctico de reglas de Flocking (Craig Reynolds) + Espejo AR centrado bajo la barra superior
            if (flockingBehavior != null)
            {
                DrawArcadeBox(new Rect(185, 44, 590, 26), new Color(0.04f, 0.07f, 0.13f, 0.84f), new Color(0.22f, 0.85f, 1f, 0.85f));
                string rulesText =
                    "FLOCKING  [1] Sep: " + (flockingBehavior.EnableSeparation ? "ON" : "OFF") +
                    "  |  [2] Ali: " + (flockingBehavior.EnableAlignment ? "ON" : "OFF") +
                    "  |  [3] Coh: " + (flockingBehavior.EnableCohesion ? "ON" : "OFF") +
                    "  |  [F8] Espejo AR: " + (arMirrorBackground != null && arMirrorBackground.IsARActive ? "ON" : "OFF");
                GUI.Label(new Rect(195, 45, 570, 24), rulesText, ruleStyle);
            }

            // Barra inferior de controles
            DrawArcadeBox(new Rect(40, 500, 880, 30), new Color(0.04f, 0.05f, 0.10f, 0.86f), new Color(1f, 0.82f, 0.18f, 0.7f));
            GUI.Label(new Rect(40, 502, 880, 26), "[WASD/Flechas] Mover Ryu  |  [ESPACIO] Parry Azul  |  [1/2/3] Reglas Flocking  |  [F8] Espejo AR  |  [R] Reiniciar  |  [ESC] Menú", hintStyle);

            // Modal de Victoria
            if (isVictory)
            {
                DrawArcadeBox(new Rect(220, 145, 520, 235), new Color(0.03f, 0.05f, 0.10f, 0.94f), new Color(0.25f, 0.95f, 1f, 1f));
                string rank = currentHealth >= maxPlayerHealth ? "S" : currentHealth >= 2 ? "A" : "B";
                GUI.Label(new Rect(220, 165, 520, 44), "¡PORTAL RINNEGAN ALCANZADO!", titleStyle);
                GUI.Label(
                    new Rect(220, 215, 520, 75),
                    "RANGO " + rank + "   |   PUNTAJE: " + score + "\nParries realizados: " + parriedCount + "  |  Tiempo: " + survivalTime.ToString("F1") + " s",
                    hudStyle);

                if (StoryCampaignProgress.IsCampaignActive)
                {
                    if (GUI.Button(new Rect(320, 305, 320, 44), "BATALLA FINAL (CAP. VI) [ENTER]"))
                    {
                        if (arMirrorBackground != null) arMirrorBackground.SetARMode(false);
                        StoryCampaignProgress.AdvanceToNextChapter();
                    }
                }
                else
                {
                    if (GUI.Button(new Rect(265, 305, 200, 42), "JUGAR DE NUEVO [R]")) RestartGame();
                    if (GUI.Button(new Rect(495, 305, 200, 42), "MENÚ PRINCIPAL [ESC]"))
                    {
                        if (arMirrorBackground != null) arMirrorBackground.SetARMode(false);
                        SceneManager.LoadScene("MainMenu_Scene");
                    }
                }
            }
            else if (isGameOver)
            {
                DrawArcadeBox(new Rect(240, 155, 480, 215), new Color(0.06f, 0.03f, 0.05f, 0.94f), new Color(1f, 0.3f, 0.25f, 1f));
                GUI.Label(new Rect(240, 175, 480, 44), "CONSUMIDO POR EL ENJAMBRE", titleStyle);
                GUI.Label(
                    new Rect(240, 225, 480, 65),
                    "Puntaje: " + score + "  |  Orbes: " + orbsCollected + "/" + requiredOrbsForPortal + "  |  Parries: " + parriedCount,
                    hudStyle);

                if (GUI.Button(new Rect(360, 305, 240, 42), "REINTENTAR [R]"))
                {
                    RestartGame();
                }
            }

            GUI.matrix = prevMatrix;
        }

        private static void DrawArcadeBox(Rect rect, Color bg, Color border)
        {
            Color prev = GUI.color;
            GUI.color = bg;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = border;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - 2, rect.width, 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, 2, rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax - 2, rect.y, 2, rect.height), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        private void EnsureGuiStyles()
        {
            if (titleStyle != null) return;

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 24,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            titleStyle.normal.textColor = new Color(1f, 0.85f, 0.2f);

            hudStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            hudStyle.normal.textColor = Color.white;

            ruleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            ruleStyle.normal.textColor = new Color(0.35f, 0.94f, 1f);

            hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            hintStyle.normal.textColor = new Color(1f, 0.92f, 0.45f);
        }
    }
}
