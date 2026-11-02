using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Minigame.Waypoints;

namespace Minigame.HunterAssassin
{
    public enum HunterGameState
    {
        Playing,
        GameOver,
        Victory
    }

    /// <summary>
    /// Orquestador principal del minijuego de Waypoints estilo Hunter Assassin (nivel único autocontenido).
    /// Controla el conteo de objetivos (0/10), gemas recolectadas magnéticamente, cronómetro,
    /// estados de Victoria / Derrota y reinicio limpio con [R] o retorno al menú con [ESC].
    /// </summary>
    public class HunterAssassinManager : MonoBehaviour
    {
        [Header("Referencias Principales")]
        [SerializeField] private HunterPlayerController player;
        [SerializeField] private List<HunterGuardNPC> hunterGuards = new List<HunterGuardNPC>();
        [SerializeField] private StealthGoal goal;

        [Header("Punto de Inicio (Celda S del Laberinto)")]
        [SerializeField] private Vector3 playerStartPos = new Vector3(-11.5f, -8.5f, 0f);

        [Header("UI Canvas")]
        [SerializeField] private Text statusText;
        [SerializeField] private Text targetsCounterText;
        [SerializeField] private Text timerText;
        [SerializeField] private Text helperHintText;
        [SerializeField] private Text healthText;
        [SerializeField] private Text gemsText;
        [SerializeField] private GameObject centerBannerObj;
        [SerializeField] private Text centerBannerTitle;
        [SerializeField] private Text centerBannerSub;

        private HunterGameState currentState = HunterGameState.Playing;
        private int eliminatedTargetsCount = 0;
        private int collectedGemsCount = 0;
        private float gameTimer = 0f;

        public HunterGameState CurrentState => currentState;
        public int EliminatedTargetsCount => eliminatedTargetsCount;
        public int TotalTargetsCount => hunterGuards.Count;
        public int CollectedGemsCount => collectedGemsCount;

        private void Start()
        {
            SetupGame();
        }

        private void OnDisable()
        {
            if (HunterVFXManager.Instance != null)
            {
                HunterVFXManager.Instance.OnGemsAbsorbed -= HandleGemsAbsorbed;
            }
        }

        private void Update()
        {
            if (currentState == HunterGameState.Playing)
            {
                gameTimer += Time.deltaTime;
                UpdateTimerDisplay();
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                RestartGame();
            }

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M))
            {
                ReturnToMainMenu();
            }
        }

        public void ReturnToMainMenu()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene("MainMenu_Scene");
        }

        private void SetupGame()
        {
            currentState = HunterGameState.Playing;
            eliminatedTargetsCount = 0;
            collectedGemsCount = 0;
            gameTimer = 0f;

            if (HunterVFXManager.Instance != null)
            {
                HunterVFXManager.Instance.ClearAllRuntimeEffects();
                HunterVFXManager.Instance.OnGemsAbsorbed -= HandleGemsAbsorbed;
                HunterVFXManager.Instance.OnGemsAbsorbed += HandleGemsAbsorbed;
            }

            if (centerBannerObj != null)
            {
                centerBannerObj.SetActive(false);
            }

            if (player != null)
            {
                player.SetGuardsRegistry(hunterGuards);
                player.ResetPosition(playerStartPos);
                player.OnHealthChanged -= HandlePlayerHealthChanged;
                player.OnHealthChanged += HandlePlayerHealthChanged;
                player.OnPlayerDied -= HandlePlayerDied;
                player.OnPlayerDied += HandlePlayerDied;
            }

            for (int i = 0; i < hunterGuards.Count; i++)
            {
                HunterGuardNPC guard = hunterGuards[i];
                if (guard != null)
                {
                    guard.gameObject.SetActive(true);
                    guard.ResetToWaypoint(0);
                    guard.SetTargetPlayer(player);
                    guard.OnEliminated -= HandleTargetEliminated;
                    guard.OnEliminated += HandleTargetEliminated;
                }
            }

            if (TacticalPathfinder2D.Instance != null)
            {
                TacticalPathfinder2D.Instance.RebuildWalkability();
            }

            if (goal != null)
            {
                goal.gameObject.SetActive(false);
            }

            UpdateUI();
            UpdateTimerDisplay();
        }

        private void HandleGemsAbsorbed(int count)
        {
            collectedGemsCount += count;
            if (gemsText != null)
            {
                gemsText.text = collectedGemsCount.ToString();
            }
        }

        private void HandleTargetEliminated(IHunterTarget target)
        {
            eliminatedTargetsCount++;
            UpdateUI();

            if (eliminatedTargetsCount >= hunterGuards.Count && hunterGuards.Count > 0)
            {
                OnVictoryReached();
            }
        }

        private void HandlePlayerHealthChanged(int current, int max)
        {
            if (healthText != null)
            {
                healthText.text = string.Format("VIDA: {0}/{1}", current, max);
                healthText.color = current > (max * 0.35f)
                    ? new Color(0.25f, 0.96f, 0.48f)
                    : new Color(1.0f, 0.28f, 0.22f);
            }
        }

        private void HandlePlayerDied()
        {
            if (currentState != HunterGameState.Playing) return;

            currentState = HunterGameState.GameOver;

            if (player != null)
            {
                player.OnCaught();
            }

            if (statusText != null)
            {
                statusText.text = "¡ABATIDO EN COMBATE!  [R] REINTENTAR  |  [ESC] MENÚ";
                statusText.color = new Color(1f, 0.28f, 0.22f);
            }

            ShowCenterBanner(
                "¡MISIÓN FALLIDA!",
                "Las ráfagas enemigas te abatieron.\nPresiona [R] para reintentar o [ESC] para volver al Menú",
                new Color(1f, 0.28f, 0.24f)
            );
        }

        private void OnVictoryReached()
        {
            if (currentState != HunterGameState.Playing) return;

            currentState = HunterGameState.Victory;

            if (player != null)
            {
                player.OnVictory();
            }

            if (statusText != null)
            {
                statusText.text = string.Format("¡NIVEL COMPLETADO! {0}/{1} ELIMINADOS | GEMAS: {2} | TIEMPO: {3:F1}s",
                    eliminatedTargetsCount, hunterGuards.Count, collectedGemsCount, gameTimer);
                statusText.color = new Color(0.30f, 1.0f, 0.58f);
            }

            ShowCenterBanner(
                "¡NIVEL COMPLETADO!",
                string.Format("Objetivos eliminados: {0}/{1}   •   Gemas: +{2}   •   Tiempo: {3:F1}s\n[R] Jugar de nuevo   |   [ESC] Volver al Menú Principal",
                    eliminatedTargetsCount, hunterGuards.Count, collectedGemsCount, gameTimer),
                new Color(0.28f, 0.98f, 0.54f)
            );
        }

        private void ShowCenterBanner(string title, string subtitle, Color accentColor)
        {
            if (centerBannerObj == null) return;
            centerBannerObj.SetActive(true);
            if (centerBannerTitle != null)
            {
                centerBannerTitle.text = title;
                centerBannerTitle.color = accentColor;
            }
            if (centerBannerSub != null)
            {
                centerBannerSub.text = subtitle;
            }
        }

        public void RestartGame()
        {
            SetupGame();
        }

        private void UpdateUI()
        {
            if (targetsCounterText != null)
            {
                targetsCounterText.text = string.Format("{0}/{1}", eliminatedTargetsCount, hunterGuards.Count);
            }

            if (gemsText != null)
            {
                gemsText.text = collectedGemsCount.ToString();
            }

            if (healthText != null && player != null)
            {
                healthText.text = string.Format("VIDA: {0}/{1}", player.CurrentHealth, player.MaxHealth);
                healthText.color = player.CurrentHealth > (player.MaxHealth * 0.35f)
                    ? new Color(0.25f, 0.96f, 0.48f)
                    : new Color(1.0f, 0.28f, 0.22f);
            }

            if (currentState == HunterGameState.Playing && eliminatedTargetsCount < hunterGuards.Count && statusText != null)
            {
                statusText.text = "TRAZA TU RUTA CON CLIC O MARCA UN GUARDIA PARA EMBOSCARLO";
                statusText.color = new Color(1f, 0.90f, 0.28f);
            }

            if (helperHintText != null)
            {
                helperHintText.text = "[Clic en piso / Guardia] Ruta A*  |  [WASD] Mover  |  [Espacio / E / Clic Der] Asesinar  |  [R] Reiniciar  |  [ESC] Menú";
            }
        }

        private void UpdateTimerDisplay()
        {
            if (timerText != null)
            {
                int minutes = Mathf.FloorToInt(gameTimer / 60f);
                int seconds = Mathf.FloorToInt(gameTimer % 60f);
                timerText.text = string.Format("{0:00}:{1:00}", minutes, seconds);
            }
        }

        public void SetReferences(HunterPlayerController p, List<HunterGuardNPC> hGuards, StealthGoal gl, Vector3? startPos = null)
        {
            player = p;
            hunterGuards = hGuards;
            goal = gl;
            if (startPos.HasValue) playerStartPos = startPos.Value;
            else if (p != null) playerStartPos = p.transform.position;
        }

        public void SetUIReferences(Text status, Text counter, Text timer, Text hint, Text hp = null,
            Text gems = null, GameObject bannerObj = null, Text bannerTitle = null, Text bannerSub = null)
        {
            statusText = status;
            targetsCounterText = counter;
            timerText = timer;
            helperHintText = hint;
            healthText = hp;
            gemsText = gems;
            centerBannerObj = bannerObj;
            centerBannerTitle = bannerTitle;
            centerBannerSub = bannerSub;
        }
    }
}
