using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using StreetFighter3.Core;

namespace StreetFighter3.UI
{
    /// <summary>
    /// Pantalla "CHOOSE YOUR DESTINY" y Torre de Bloques de Piedra estilo Ultimate Mortal Kombat 3.
    /// Fase 1: Selección entre 4 torres de piedra ascendentes (NOVICE 3, WARRIOR 4, MASTER 5, GRAND MASTER 6)
    ///         sobre un vórtice dimensional púrpura.
    /// Fase 2: Ascenso animado de Ryu peldaño por peldaño al derrotar a cada rival.
    /// </summary>
    public class StoryPrologueController : MonoBehaviour
    {
        [Header("Escena de Combate (Fallback)")]
        [SerializeField] private string battleSceneName = "Sandbox_Sebas";
        [SerializeField] private string mainMenuSceneName = "MainMenu_Scene";

        [Header("Referencias de UI (Legacy Canvas, oculto por la Torre MK3)")]
        [SerializeField] private Text headerTitleText;
        [SerializeField] private Text episodeTitleText;
        [SerializeField] private Text bodyStoryText;
        [SerializeField] private Text promptIndicatorText;
        [SerializeField] private Button skipToFightButton;
        [SerializeField] private Button returnToMenuButton;
        [SerializeField] private Image blackoutFadeImage;

        [Header("Audio")]
        [SerializeField] private AudioSource bgmAudioSource;
        [SerializeField] private AudioSource sfxAudioSource;
        [SerializeField] private AudioClip typeSfx;
        [SerializeField] private AudioClip confirmSfx;
        [SerializeField] private AudioClip fightCallSfx;

        [Header("Configuración (Compatibilidad)")]
#pragma warning disable 0414
        [SerializeField] private float charactersPerSecond = 44f;
#pragma warning restore 0414

        private int hoveredTowerIndex = 3; // 0=Novice, 1=Warrior, 2=Master, 3=Grand Master
        private int selectedFloorIndex = 0;
        private float animatedRyuFloor = 0f;
        private bool isTransitioning = false;
        private float fadeAlpha = 1f;

        private Texture2D vortexBackgroundTex;
        private Texture2D stoneBlockTex;
        private Texture2D ryuPortrait;
        private readonly Dictionary<string, Texture2D> portraitCache = new Dictionary<string, Texture2D>();

        private void Awake()
        {
            if (sfxAudioSource == null) sfxAudioSource = gameObject.AddComponent<AudioSource>();
            if (bgmAudioSource == null) bgmAudioSource = gameObject.AddComponent<AudioSource>();

            if (typeSfx == null) typeSfx = Resources.Load<AudioClip>("Audio/Menu_Cursor_Select");
            if (confirmSfx == null) confirmSfx = Resources.Load<AudioClip>("Audio/Menu_Confirm_Start");
            if (fightCallSfx == null) fightCallSfx = Resources.Load<AudioClip>("Audio/SFX/06_Announcer/05_Now_Fight");

            ryuPortrait = Resources.Load<Texture2D>("Portraits/Ryu");
            foreach (StoryTowerStage st in StoryCampaignProgress.FullLadder)
            {
                if (!string.IsNullOrEmpty(st.portraitResourcePath) && !portraitCache.ContainsKey(st.portraitResourcePath))
                {
                    portraitCache[st.portraitResourcePath] = Resources.Load<Texture2D>(st.portraitResourcePath);
                }
            }

            vortexBackgroundTex = GenerateMK3VortexTexture(320, 180);
            stoneBlockTex = GenerateChiseledStoneTexture(160, 48);
        }

        private void OnDestroy()
        {
            if (vortexBackgroundTex != null) Destroy(vortexBackgroundTex);
            if (stoneBlockTex != null) Destroy(stoneBlockTex);
        }

        private void Start()
        {
            Canvas legacyCanvas = FindFirstObjectByType<Canvas>();
            if (legacyCanvas != null)
            {
                legacyCanvas.gameObject.SetActive(false);
            }

            if (!StoryCampaignProgress.IsCampaignActive)
            {
                StoryCampaignProgress.StartNewCampaign();
            }

            hoveredTowerIndex = StoryCampaignProgress.SelectedTowerIndex;
            selectedFloorIndex = Mathf.Clamp(
                StoryCampaignProgress.CurrentChapterIndex,
                0,
                Mathf.Max(0, StoryCampaignProgress.Tower.Count - 1));
            animatedRyuFloor = StoryCampaignProgress.PreviousChapterIndex;

            PlaySelectedStageBgm();
            StartCoroutine(FadeFromBlackRoutine());
        }

        private void PlaySelectedStageBgm()
        {
            if (bgmAudioSource == null) return;
            StoryTowerStage st = StoryCampaignProgress.HasChosenTower ? GetSelectedStage() : null;
            string path = st != null ? st.bgmResourcePath : "Audio/BGM_Japan";
            AudioClip bgm = Resources.Load<AudioClip>(path) ?? Resources.Load<AudioClip>("Audio/BGM_Japan");
            if (bgm != null && bgmAudioSource.clip != bgm)
            {
                bgmAudioSource.clip = bgm;
                bgmAudioSource.loop = true;
                bgmAudioSource.volume = 0.36f;
                bgmAudioSource.Play();
            }
        }

        private StoryTowerStage GetSelectedStage()
        {
            IReadOnlyList<StoryTowerStage> tower = StoryCampaignProgress.Tower;
            if (tower == null || tower.Count == 0) return null;
            return tower[Mathf.Clamp(selectedFloorIndex, 0, tower.Count - 1)];
        }

        private void Update()
        {
            if (isTransitioning) return;

            // Animación suave del marcador de Ryu subiendo por la torre de piedra
            animatedRyuFloor = Mathf.MoveTowards(animatedRyuFloor, selectedFloorIndex, Time.unscaledDeltaTime * 2.6f);

            if (!StoryCampaignProgress.HasChosenTower)
            {
                // FASE 1: CHOOSE YOUR DESTINY (elegir entre las 4 torres de piedra)
                int towerCount = StoryCampaignProgress.AllDestinyTowers.Count;
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
                {
                    hoveredTowerIndex = (hoveredTowerIndex + 1) % towerCount;
                    PlaySFX(typeSfx, 0.75f);
                }
                else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
                {
                    hoveredTowerIndex = (hoveredTowerIndex - 1 + towerCount) % towerCount;
                    PlaySFX(typeSfx, 0.75f);
                }
                else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.KeypadEnter))
                {
                    ConfirmTowerChoice(hoveredTowerIndex);
                }
                else if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M))
                {
                    ReturnToMainMenu();
                }
                return;
            }

            // FASE 2: TORRE ACTIVA (ascenso peldaño a peldaño o victoria final)
            if (StoryCampaignProgress.TowerCompleted)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.KeypadEnter))
                {
                    PlaySFX(confirmSfx, 0.85f);
                    StoryCampaignProgress.ResetToTowerSelect();
                }
                else if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M))
                {
                    ReturnToMainMenu();
                }
                return;
            }

            int floorCount = StoryCampaignProgress.Tower.Count;
            if (floorCount > 1)
            {
                if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
                {
                    selectedFloorIndex = (selectedFloorIndex + 1) % floorCount;
                    StoryCampaignProgress.SetChapter(selectedFloorIndex);
                    PlaySFX(typeSfx, 0.75f);
                    PlaySelectedStageBgm();
                }
                else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
                {
                    selectedFloorIndex = (selectedFloorIndex - 1 + floorCount) % floorCount;
                    StoryCampaignProgress.SetChapter(selectedFloorIndex);
                    PlaySFX(typeSfx, 0.75f);
                    PlaySelectedStageBgm();
                }
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                StartCombatImmediate();
            }
            else if (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.Backspace))
            {
                PlaySFX(typeSfx, 0.75f);
                StoryCampaignProgress.ResetToTowerSelect();
            }
            else if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M))
            {
                ReturnToMainMenu();
            }
        }

        private void ConfirmTowerChoice(int towerIndex)
        {
            StoryCampaignProgress.SelectDestinyTower(towerIndex);
            selectedFloorIndex = 0;
            animatedRyuFloor = 0f;
            PlaySFX(confirmSfx, 0.9f);
            PlaySelectedStageBgm();
        }

        public void StartCombatImmediate()
        {
            if (isTransitioning) return;
            StoryTowerStage st = GetSelectedStage();
            if (st == null) return;

            StoryCampaignProgress.SetChapter(selectedFloorIndex);
            isTransitioning = true;
            PlaySFX(fightCallSfx != null ? fightCallSfx : confirmSfx, 0.9f);
            StartCoroutine(TransitionToSceneRoutine(st.sceneName));
        }

        public void ReturnToMainMenu()
        {
            if (isTransitioning) return;
            isTransitioning = true;
            StoryCampaignProgress.ExitCampaign();
            Time.timeScale = 1f;
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private IEnumerator FadeFromBlackRoutine()
        {
            fadeAlpha = 1f;
            float elapsed = 0f;
            const float duration = 0.42f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                fadeAlpha = 1f - Mathf.Clamp01(elapsed / duration);
                yield return null;
            }
            fadeAlpha = 0f;
        }

        private IEnumerator TransitionToSceneRoutine(string targetScene)
        {
            float elapsed = 0f;
            const float duration = 0.60f;
            float startVol = bgmAudioSource != null ? bgmAudioSource.volume : 0.35f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                fadeAlpha = t;
                if (bgmAudioSource != null) bgmAudioSource.volume = Mathf.Lerp(startVol, 0f, t);
                yield return null;
            }

            Time.timeScale = 1f;
            SceneManager.LoadScene(string.IsNullOrEmpty(targetScene) ? battleSceneName : targetScene);
        }

        private void PlaySFX(AudioClip clip, float vol = 0.85f)
        {
            if (clip != null && sfxAudioSource != null)
            {
                sfxAudioSource.PlayOneShot(clip, vol);
            }
        }

        private void OnGUI()
        {
            float scale = Mathf.Min(Screen.width / 960f, Screen.height / 540f);
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(
                new Vector3((Screen.width - 960f * scale) / 2f, (Screen.height - 540f * scale) / 2f, 0f),
                Quaternion.identity,
                Vector3.one * scale);

            // Fondo dimensional púrpura estilo UMK3
            if (vortexBackgroundTex != null)
            {
                GUI.DrawTexture(new Rect(0, 0, 960, 540), vortexBackgroundTex, ScaleMode.StretchToFill);
            }
            else
            {
                DrawRect(new Rect(0, 0, 960, 540), new Color(0.08f, 0.03f, 0.16f, 1f));
            }

            if (!StoryCampaignProgress.HasChosenTower)
            {
                DrawChooseYourDestinyScreen();
            }
            else
            {
                DrawActiveTowerClimbScreen();
            }

            if (fadeAlpha > 0.005f)
            {
                DrawRect(new Rect(0, 0, 960, 540), new Color(0f, 0f, 0f, fadeAlpha));
            }

            GUI.color = Color.white;
            GUI.matrix = old;
        }

        /// <summary>
        /// Pantalla idéntica al concepto UMK3 "CHOOSE YOUR DESTINY":
        /// 4 columnas de piedra ascendentes (3, 4, 5 y 6 bloques) con retratos incrustados.
        /// </summary>
        private void DrawChooseYourDestinyScreen()
        {
            // Título metálico estilo MK3 con sombra negra
            DrawShadowedLabel(new Rect(0, 10, 960, 44), "CHOOSE YOUR DESTINY", 34, FontStyle.BoldAndItalic,
                new Color(0.95f, 0.96f, 1f), TextAnchor.MiddleCenter);
            DrawShadowedLabel(new Rect(0, 48, 960, 20), "MODO HISTORIA  —  ELIGE TU TORRE DE COMBATE", 12, FontStyle.Bold,
                new Color(0.88f, 0.78f, 1f), TextAnchor.MiddleCenter);

            IReadOnlyList<DestinyTowerDefinition> towers = StoryCampaignProgress.AllDestinyTowers;
            IReadOnlyList<StoryTowerStage> ladder = StoryCampaignProgress.FullLadder;

            float colWidth = 176f;
            float colGap = 32f;
            float totalW = towers.Count * colWidth + (towers.Count - 1) * colGap;
            float startX = (960f - totalW) * 0.5f;
            float baseBottomY = 456f;
            float blockH = 56f;
            float blockGap = 2f;
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);

            for (int t = 0; t < towers.Count; t++)
            {
                DestinyTowerDefinition def = towers[t];
                bool isSel = (t == hoveredTowerIndex);
                float colX = startX + t * (colWidth + colGap);
                int floors = Mathf.Clamp(def.floorCount, 1, ladder.Count);
                float towerH = floors * (blockH + blockGap);
                float towerTopY = baseBottomY - towerH;

                // Resplandor exterior para la torre seleccionada
                if (isSel)
                {
                    DrawRect(new Rect(colX - 6, towerTopY - 6, colWidth + 12, towerH + 38),
                        new Color(0.65f, 0.35f, 1f, 0.25f * pulse));
                    DrawBorder(new Rect(colX - 4, towerTopY - 4, colWidth + 8, towerH + 34),
                        new Color(1f, 0.86f, 0.22f, 0.95f), 3f);

                    DrawShadowedLabel(new Rect(colX, towerTopY - 30, colWidth, 24), "▼  ELEGIR  ▼", 13, FontStyle.Bold,
                        new Color(1f, 0.90f, 0.25f), TextAnchor.MiddleCenter);
                }

                // Dibujar bloques de piedra de abajo hacia arriba (Piso 1 abajo .. Jefe arriba)
                for (int f = 0; f < floors; f++)
                {
                    StoryTowerStage st = ladder[f];
                    float blockY = baseBottomY - (f + 1) * (blockH + blockGap);
                    Rect blockRect = new Rect(colX, blockY, colWidth, blockH);
                    bool isTopBoss = (f == floors - 1);

                    DrawStoneBlock(blockRect, isSel, isTopBoss);

                    // Nombre del oponente al lado izquierdo del bloque de piedra
                    GUIStyle numStyle = new GUIStyle(GUI.skin.label) { fontSize = 9, fontStyle = FontStyle.Bold };
                    numStyle.normal.textColor = isTopBoss ? new Color(1f, 0.45f, 0.35f) : new Color(0.75f, 0.78f, 0.85f);
                    GUI.Label(new Rect(blockRect.x + 8, blockRect.y + 7, 102, 14),
                        isTopBoss ? $"★ JEFE #{f + 1}" : $"COMBATE {f + 1}", numStyle);

                    DrawShadowedLabel(new Rect(blockRect.x + 8, blockRect.y + 22, 102, 24), st.opponentHudName, 14, FontStyle.Bold,
                        isSel ? Color.white : new Color(0.84f, 0.84f, 0.88f), TextAnchor.MiddleLeft);

                    // Retrato encastrado al lado derecho del bloque (igual a la imagen MK3!)
                    Rect portBox = new Rect(blockRect.x + blockRect.width - 52, blockRect.y + 5, 44, 46);
                    DrawRect(portBox, new Color(0.05f, 0.03f, 0.08f, 1f));
                    if (!string.IsNullOrEmpty(st.portraitResourcePath) && portraitCache.TryGetValue(st.portraitResourcePath, out Texture2D tex) && tex != null)
                    {
                        GUI.DrawTexture(new Rect(portBox.x + 2, portBox.y + 2, portBox.width - 4, portBox.height - 4), tex, ScaleMode.ScaleToFit);
                    }
                    DrawBorder(portBox, isTopBoss ? new Color(1f, 0.35f, 0.25f) : new Color(0.35f, 0.35f, 0.42f), 1.5f);
                }

                // Pedestal inferior con nombre de la torre (NOVICE / WARRIOR / MASTER / GRAND MASTER)
                Rect ped = new Rect(colX, baseBottomY + 2, colWidth, 26);
                DrawRect(ped, isSel ? new Color(0.45f, 0.12f, 0.14f, 0.98f) : new Color(0.14f, 0.13f, 0.18f, 0.95f));
                DrawBorder(ped, isSel ? new Color(1f, 0.86f, 0.22f) : new Color(0.42f, 0.40f, 0.48f), 1.5f);
                DrawShadowedLabel(ped, def.tierName, 12, FontStyle.Bold,
                    isSel ? new Color(1f, 0.92f, 0.30f) : new Color(0.85f, 0.85f, 0.90f), TextAnchor.MiddleCenter);

                // Clic directo para elegir torre
                Rect clickZone = new Rect(colX, towerTopY, colWidth, towerH + 30);
                if (GUI.Button(clickZone, GUIContent.none, GUIStyle.none))
                {
                    if (hoveredTowerIndex == t)
                    {
                        ConfirmTowerChoice(t);
                    }
                    else
                    {
                        hoveredTowerIndex = t;
                        PlaySFX(typeSfx, 0.75f);
                    }
                }
            }

            // Franja inferior de información + controles
            DrawRect(new Rect(0, 492, 960, 48), new Color(0.05f, 0.03f, 0.09f, 0.94f));
            DrawRect(new Rect(0, 490, 960, 2), new Color(0.75f, 0.45f, 1f, 0.9f));

            DestinyTowerDefinition selDef = towers[Mathf.Clamp(hoveredTowerIndex, 0, towers.Count - 1)];
            DrawShadowedLabel(new Rect(18, 495, 620, 20),
                $"TORRE: {selDef.tierName}  ({selDef.subtitle})", 13, FontStyle.Bold,
                new Color(1f, 0.88f, 0.28f), TextAnchor.MiddleLeft);
            DrawShadowedLabel(new Rect(18, 515, 650, 18),
                "[← / →] Cambiar Torre   ||   [ENTER / ESPACIO] Confirmar Torre   ||   [ESC] Menú", 11, FontStyle.Bold,
                new Color(0.85f, 0.85f, 0.92f), TextAnchor.MiddleLeft);

            if (DrawArcadeButton(new Rect(706, 498, 236, 36), $"INICIAR {selDef.tierName} [ENTER]", new Color(0.68f, 0.14f, 0.22f)))
            {
                ConfirmTowerChoice(hoveredTowerIndex);
            }
        }

        /// <summary>
        /// Pantalla de Ascenso de la Torre seleccionada: columna de piedra con Ryu subiendo
        /// de bloque en bloque + panel de VS del combate actual.
        /// </summary>
        private void DrawActiveTowerClimbScreen()
        {
            DestinyTowerDefinition def = StoryCampaignProgress.ActiveTowerDefinition;
            IReadOnlyList<StoryTowerStage> tower = StoryCampaignProgress.Tower;

            DrawShadowedLabel(new Rect(0, 8, 960, 38), $"DESTINY TOWER  —  {def.tierName}", 28, FontStyle.BoldAndItalic,
                new Color(0.96f, 0.96f, 1f), TextAnchor.MiddleCenter);
            DrawShadowedLabel(new Rect(0, 44, 960, 18),
                StoryCampaignProgress.TowerCompleted
                    ? "¡HAS CONQUISTADO LA CIMA DE LA TORRE!"
                    : "DERROTA A CADA OPONENTE PARA SUBIR AL SIGUIENTE BLOQUE DE PIEDRA",
                11, FontStyle.Bold, new Color(0.88f, 0.80f, 1f), TextAnchor.MiddleCenter);

            // Columna de piedra activa (izquierda)
            float colX = 114f;
            float colW = 290f;
            float baseBottomY = 478f;
            int floors = tower.Count;
            float blockH = Mathf.Min(64f, (400f / Mathf.Max(1, floors)) - 4f);
            float blockGap = 4f;
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5.5f);

            for (int f = 0; f < floors; f++)
            {
                StoryTowerStage st = tower[f];
                float blockY = baseBottomY - (f + 1) * (blockH + blockGap);
                Rect blockRect = new Rect(colX, blockY, colW, blockH);

                bool isSelected = (f == selectedFloorIndex && !StoryCampaignProgress.TowerCompleted);
                bool isDefeated = StoryCampaignProgress.TowerCompleted || (f < StoryCampaignProgress.HighestUnlockedFloor);
                bool isTopBoss = (f == floors - 1);

                DrawStoneBlock(blockRect, isSelected, isTopBoss);

                if (isSelected)
                {
                    DrawBorder(new Rect(blockRect.x - 2, blockRect.y - 2, blockRect.width + 4, blockRect.height + 4),
                        new Color(1f, 0.86f * pulse + 0.14f, 0.20f, 1f), 3f);
                }
                else if (isDefeated)
                {
                    DrawRect(blockRect, new Color(0.05f, 0.22f, 0.12f, 0.45f));
                }

                // Retrato del rival a la derecha del bloque
                float pSize = blockH - 10f;
                Rect portRect = new Rect(blockRect.x + blockRect.width - pSize - 8f, blockRect.y + 5f, pSize, pSize);
                DrawRect(portRect, new Color(0.04f, 0.03f, 0.07f, 1f));
                if (!string.IsNullOrEmpty(st.portraitResourcePath) && portraitCache.TryGetValue(st.portraitResourcePath, out Texture2D tex) && tex != null)
                {
                    Color prev = GUI.color;
                    GUI.color = isDefeated ? new Color(0.55f, 0.65f, 0.58f, 0.85f) : Color.white;
                    GUI.DrawTexture(new Rect(portRect.x + 2, portRect.y + 2, portRect.width - 4, portRect.height - 4), tex, ScaleMode.ScaleToFit);
                    GUI.color = prev;
                }
                DrawBorder(portRect, isTopBoss ? new Color(1f, 0.35f, 0.25f) : new Color(0.45f, 0.45f, 0.52f), 1.5f);

                // Texto dentro del bloque
                string floorLabel = isTopBoss ? $"★ PISO {f + 1} · JEFE" : $"PISO {f + 1}  —  {st.stageTitle.Split('—')[0].Trim()}";
                GUIStyle fStyle = new GUIStyle(GUI.skin.label) { fontSize = 9, fontStyle = FontStyle.Bold };
                fStyle.normal.textColor = isTopBoss ? new Color(1f, 0.50f, 0.35f) : new Color(0.85f, 0.82f, 0.95f);
                GUI.Label(new Rect(blockRect.x + 10, blockRect.y + 5, colW - pSize - 24, 14), floorLabel, fStyle);

                DrawShadowedLabel(new Rect(blockRect.x + 10, blockRect.y + 18, colW - pSize - 24, 22), st.opponentDisplayName, 15, FontStyle.Bold,
                    isDefeated ? new Color(0.65f, 1f, 0.72f) : Color.white, TextAnchor.MiddleLeft);

                GUIStyle stStyle = new GUIStyle(GUI.skin.label) { fontSize = 9, fontStyle = FontStyle.Bold };
                stStyle.normal.textColor = isDefeated
                    ? new Color(0.32f, 1f, 0.56f)
                    : isSelected ? new Color(1f, 0.90f, 0.25f) : new Color(0.70f, 0.72f, 0.80f);
                GUI.Label(new Rect(blockRect.x + 10, blockRect.y + blockH - 18, colW - pSize - 24, 15),
                    isDefeated ? "✓ DERROTADO" : isSelected ? "⚔ COMBATE ACTUAL" : "PENDIENTE", stStyle);

                if (!StoryCampaignProgress.TowerCompleted && GUI.Button(blockRect, GUIContent.none, GUIStyle.none))
                {
                    selectedFloorIndex = f;
                    StoryCampaignProgress.SetChapter(f);
                    PlaySFX(typeSfx, 0.75f);
                    PlaySelectedStageBgm();
                }
            }

            // Marcador animado de RYU subiendo por el lado izquierdo de la torre de piedra
            if (!StoryCampaignProgress.TowerCompleted)
            {
                float ryuY = baseBottomY - (animatedRyuFloor + 1f) * (blockH + blockGap);
                Rect ryuBox = new Rect(32f, ryuY, 72f, blockH);
                DrawRect(ryuBox, new Color(0.08f, 0.14f, 0.24f, 0.98f));
                DrawBorder(ryuBox, new Color(0.28f, 0.92f, 1f, 1f), 2.5f);
                if (ryuPortrait != null)
                {
                    GUI.DrawTexture(new Rect(ryuBox.x + 4, ryuBox.y + 3, ryuBox.width - 8, ryuBox.height - 18), ryuPortrait, ScaleMode.ScaleToFit);
                }
                DrawShadowedLabel(new Rect(ryuBox.x, ryuBox.y + ryuBox.height - 17, ryuBox.width, 16), "RYU ►", 10, FontStyle.Bold,
                    new Color(0.38f, 0.95f, 1f), TextAnchor.MiddleCenter);
            }

            // Panel derecho: VS o Victoria final
            DrawMatchDetailPanel(new Rect(434f, 74f, 496f, 408f));

            // Barra inferior
            DrawRect(new Rect(0, 498, 960, 42), new Color(0.05f, 0.03f, 0.09f, 0.95f));
            DrawRect(new Rect(0, 496, 960, 2), new Color(0.75f, 0.45f, 1f, 0.9f));
            string foot = StoryCampaignProgress.TowerCompleted
                ? "[ENTER] Elegir otra Torre   ||   [ESC / M] Menú Principal"
                : "[ENTER / ESPACIO] Pelear   ||   [↑ / ↓] Revisar Pisos   ||   [C] Cambiar Torre   ||   [ESC] Menú";
            DrawShadowedLabel(new Rect(0, 502, 960, 32), foot, 12, FontStyle.Bold,
                new Color(0.95f, 0.90f, 0.72f), TextAnchor.MiddleCenter);
        }

        private void DrawMatchDetailPanel(Rect panel)
        {
            DrawRect(panel, new Color(0.06f, 0.04f, 0.10f, 0.92f));
            DrawBorder(panel, new Color(0.85f, 0.68f, 0.22f, 0.95f), 2f);

            if (StoryCampaignProgress.TowerCompleted)
            {
                DrawShadowedLabel(new Rect(panel.x + 12, panel.y + 28, panel.width - 24, 38),
                    "🏆  ¡TORRE CONQUISTADA!  🏆", 26, FontStyle.Bold, new Color(1f, 0.88f, 0.22f), TextAnchor.MiddleCenter);

                if (ryuPortrait != null)
                {
                    GUI.DrawTexture(new Rect(panel.x + 183, panel.y + 82, 130, 145), ryuPortrait, ScaleMode.ScaleToFit);
                }

                GUIStyle body = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, alignment = TextAnchor.MiddleCenter };
                body.normal.textColor = new Color(0.94f, 0.94f, 0.98f);
                GUI.Label(new Rect(panel.x + 28, panel.y + 238, panel.width - 56, 72),
                    $"¡Ryu ha superado la torre {StoryCampaignProgress.ActiveTowerDefinition.tierName} derrotando a todos los rivales!\n¿Listo para un destino mayor?",
                    body);

                if (DrawArcadeButton(new Rect(panel.x + 42, panel.y + 332, 200, 50), "ELEGIR OTRA TORRE", new Color(0.65f, 0.18f, 0.28f)))
                {
                    PlaySFX(confirmSfx, 0.85f);
                    StoryCampaignProgress.ResetToTowerSelect();
                }

                if (DrawArcadeButton(new Rect(panel.x + 258, panel.y + 332, 196, 50), "MENÚ PRINCIPAL", new Color(0.22f, 0.24f, 0.34f)))
                {
                    ReturnToMainMenu();
                }
                return;
            }

            StoryTowerStage st = GetSelectedStage();
            if (st == null) return;

            DrawShadowedLabel(new Rect(panel.x + 10, panel.y + 12, panel.width - 20, 24),
                $"COMBATE {st.floorIndex + 1} / {StoryCampaignProgress.Tower.Count}  —  {st.stageTitle.ToUpper()}",
                14, FontStyle.Bold, new Color(1f, 0.86f, 0.26f), TextAnchor.MiddleCenter);

            Rect leftPort = new Rect(panel.x + 34, panel.y + 48, 158, 162);
            Rect rightPort = new Rect(panel.x + panel.width - 192, panel.y + 48, 158, 162);

            DrawRect(leftPort, new Color(0.05f, 0.10f, 0.18f, 1f));
            DrawBorder(leftPort, new Color(0.25f, 0.88f, 1f, 1f), 2f);
            if (ryuPortrait != null)
            {
                GUI.DrawTexture(new Rect(leftPort.x + 6, leftPort.y + 6, leftPort.width - 12, leftPort.height - 30), ryuPortrait, ScaleMode.ScaleToFit);
            }
            DrawShadowedLabel(new Rect(leftPort.x, leftPort.y + leftPort.height - 25, leftPort.width, 22), "RYU (TÚ)", 14, FontStyle.Bold,
                new Color(0.35f, 0.95f, 1f), TextAnchor.MiddleCenter);

            DrawRect(rightPort, new Color(0.18f, 0.05f, 0.09f, 1f));
            DrawBorder(rightPort, new Color(1f, 0.35f, 0.25f, 1f), 2f);
            if (!string.IsNullOrEmpty(st.portraitResourcePath) && portraitCache.TryGetValue(st.portraitResourcePath, out Texture2D oppTex) && oppTex != null)
            {
                GUI.DrawTexture(new Rect(rightPort.x + 6, rightPort.y + 6, rightPort.width - 12, rightPort.height - 30), oppTex, ScaleMode.ScaleToFit);
            }
            DrawShadowedLabel(new Rect(rightPort.x, rightPort.y + rightPort.height - 25, rightPort.width, 22), st.opponentHudName, 14, FontStyle.Bold,
                new Color(1f, 0.45f, 0.35f), TextAnchor.MiddleCenter);

            DrawShadowedLabel(new Rect(panel.x + 194, panel.y + 92, 108, 56), "VS", 38, FontStyle.BoldAndItalic,
                new Color(1f, 0.85f, 0.18f), TextAnchor.MiddleCenter);

            Rect quoteBox = new Rect(panel.x + 24, panel.y + 224, panel.width - 48, 92);
            DrawRect(quoteBox, new Color(0.03f, 0.02f, 0.06f, 0.92f));
            DrawBorder(quoteBox, new Color(0.55f, 0.38f, 0.78f, 0.85f), 1.5f);

            string diffText = st.difficulty == StreetFighter3.AI.StoryAIDifficulty.Chapter1_Calibration
                ? "DIFICULTAD: ACCESIBLE (RITMO KINECT)"
                : st.difficulty == StreetFighter3.AI.StoryAIDifficulty.Chapter3_Tactical
                    ? "DIFICULTAD: TÁCTICO EQUILIBRADO"
                    : "DIFICULTAD: RETO FINAL JUSTO";
            DrawShadowedLabel(new Rect(quoteBox.x + 8, quoteBox.y + 6, quoteBox.width - 16, 18), diffText, 11, FontStyle.Bold,
                new Color(1f, 0.78f, 0.28f), TextAnchor.MiddleCenter);

            GUIStyle qStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Italic, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            qStyle.normal.textColor = new Color(0.92f, 0.92f, 0.96f);
            GUI.Label(new Rect(quoteBox.x + 14, quoteBox.y + 26, quoteBox.width - 28, 60), st.rivalQuote, qStyle);

            if (DrawArcadeButton(new Rect(panel.x + 24, panel.y + 334, 290, 52), $"⚔ PELEAR VS {st.opponentHudName} [ENTER]", new Color(0.75f, 0.14f, 0.18f)))
            {
                StartCombatImmediate();
            }

            if (DrawArcadeButton(new Rect(panel.x + 328, panel.y + 334, 144, 52), "TORRES [C]", new Color(0.24f, 0.18f, 0.38f)))
            {
                PlaySFX(typeSfx, 0.75f);
                StoryCampaignProgress.ResetToTowerSelect();
            }
        }

        private void DrawStoneBlock(Rect rect, bool highlighted, bool isBoss)
        {
            if (stoneBlockTex != null)
            {
                Color prev = GUI.color;
                GUI.color = highlighted
                    ? (isBoss ? new Color(1.05f, 0.88f, 0.88f, 1f) : new Color(1.02f, 1.02f, 1.08f, 1f))
                    : new Color(0.76f, 0.74f, 0.80f, 0.96f);
                GUI.DrawTexture(rect, stoneBlockTex, ScaleMode.StretchToFill);
                GUI.color = prev;
            }
            else
            {
                DrawRect(rect, new Color(0.25f, 0.24f, 0.28f, 1f));
            }

            // Bisel 3D de bloque de piedra MK3 (luz arriba/izq, sombra abajo/der)
            DrawRect(new Rect(rect.x, rect.y, rect.width, 2), new Color(0.72f, 0.70f, 0.76f, 0.75f));
            DrawRect(new Rect(rect.x, rect.y, 2, rect.height), new Color(0.62f, 0.60f, 0.66f, 0.75f));
            DrawRect(new Rect(rect.x, rect.y + rect.height - 2, rect.width, 2), new Color(0.08f, 0.07f, 0.10f, 0.95f));
            DrawRect(new Rect(rect.x + rect.width - 2, rect.y, 2, rect.height), new Color(0.10f, 0.09f, 0.12f, 0.95f));
        }

        private static Texture2D GenerateMK3VortexTexture(int w, int h)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false) { filterMode = FilterMode.Bilinear };
            Color[] pixels = new Color[w * h];
            float cx = w * 0.50f;
            float cy = h * 0.54f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = (x - cx) / (w * 0.5f);
                    float dy = (y - cy) / (h * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float angle = Mathf.Atan2(dy, dx);

                    // Remolino dimensional púrpura estilo Ultimate Mortal Kombat 3
                    float swirl = Mathf.Sin(angle * 4f + r * 7.5f) * 0.5f + 0.5f;
                    float clouds = Mathf.Sin(dx * 6f + swirl * 2.5f) * Mathf.Cos(dy * 5f - r * 4f) * 0.5f + 0.5f;
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.68f) * 1.15f);
                    float coreDark = Mathf.Clamp01(r * 1.65f);

                    float red = Mathf.Clamp01((0.18f + 0.42f * swirl * ring + 0.18f * clouds) * coreDark);
                    float grn = Mathf.Clamp01((0.08f + 0.24f * clouds * ring) * coreDark);
                    float blu = Mathf.Clamp01((0.30f + 0.58f * ring + 0.16f * swirl) * coreDark);

                    // Suelo oscuro de piedra del portal en la parte inferior
                    if (y < h * 0.24f)
                    {
                        float floorT = 1f - (y / (h * 0.24f));
                        float stone = 0.08f + 0.06f * Mathf.Sin(x * 0.35f + y * 0.9f);
                        red = Mathf.Lerp(red, stone * 1.15f, floorT * 0.85f);
                        grn = Mathf.Lerp(grn, stone * 0.95f, floorT * 0.85f);
                        blu = Mathf.Lerp(blu, stone * 1.25f, floorT * 0.85f);
                    }

                    pixels[y * w + x] = new Color(red, grn, blu, 1f);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D GenerateChiseledStoneTexture(int w, int h)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false) { filterMode = FilterMode.Point };
            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.16f + 3.1f, y * 0.22f + 7.4f);
                    float grit = Mathf.PerlinNoise(x * 0.55f, y * 0.55f) * 0.12f;
                    float baseV = 0.22f + n * 0.16f + grit;
                    // Hendidura sutil horizontal de bloque tallado
                    if (y == 3 || y == h - 4) baseV *= 0.82f;
                    pixels[y * w + x] = new Color(baseV * 0.98f, baseV * 0.96f, baseV * 1.03f, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static bool DrawArcadeButton(Rect rect, string text, Color fill)
        {
            bool hover = rect.Contains(Event.current.mousePosition);
            DrawRect(rect, hover ? fill * 1.22f : fill);
            DrawBorder(rect, hover ? new Color(1f, 0.92f, 0.28f) : new Color(0.95f, 0.78f, 0.25f, 0.85f), 2f);
            DrawShadowedLabel(rect, text, 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        private static void DrawShadowedLabel(Rect rect, string text, int fontSize, FontStyle style, Color color, TextAnchor align)
        {
            GUIStyle s = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                fontStyle = style,
                alignment = align
            };
            s.normal.textColor = new Color(0f, 0f, 0f, 0.92f);
            GUI.Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), text, s);
            s.normal.textColor = color;
            GUI.Label(rect, text, s);
        }

        private static void DrawRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prev;
        }

        private static void DrawBorder(Rect rect, Color color, float thickness)
        {
            DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.y + rect.height - thickness, rect.width, thickness), color);
            DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            DrawRect(new Rect(rect.x + rect.width - thickness, rect.y, thickness, rect.height), color);
        }
    }
}
