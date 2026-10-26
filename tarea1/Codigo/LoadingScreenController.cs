using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StreetFighter3.Loading
{
    // Controlador de la pantalla de carga
    public class LoadingScreenController : MonoBehaviour
    {
        public static LoadingScreenController Instance { get; private set; }

        [Header("Modo de Carga")]
        [SerializeField] private bool simulateLoading = true;
        [SerializeField] private float simulatedLoadDuration = 12f;
        [SerializeField] private string targetSceneName = "";
        [SerializeField] private bool waitForPlayerConfirmation = false;

        [Header("Referencias del Minijuego")]
        [SerializeField] private LoadingMinigameRunner minigameRunner;

        [Header("Elementos de UI")]
        [SerializeField] private Slider progressBar;
        [SerializeField] private Text progressPercentageText;
        [SerializeField] private Text loadingStatusText;
        [SerializeField] private Text survivalTimeText;
        [SerializeField] private Text scoreText;
        [SerializeField] private Text bannerNotificationText;
        [SerializeField] private Text promptContinueText;

        [Header("Efectos")]
        [SerializeField] private CanvasGroup bannerCanvasGroup;

        private AsyncOperation asyncLoadOperation;
        private float currentProgress = 0f;
        private bool isLoadCompleted = false;
        private Coroutine bannerFadeCoroutine;

        // Cache para evitar actualizar texto innecesariamente
        private int lastDisplayedSecond = -1;
        private int lastDisplayedScore = -1;
        private int lastDisplayedPercent = -1;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            if (minigameRunner == null)
            {
                minigameRunner = GetComponentInChildren<LoadingMinigameRunner>();
            }
        }

        private void OnEnable()
        {
            if (minigameRunner != null)
            {
                minigameRunner.OnSurvivalTimeUpdated += UpdateSurvivalTimeUI;
                minigameRunner.OnScoreUpdated += UpdateScoreUI;
                minigameRunner.OnCaughtEvent += HandlePlayerCaughtBanner;
                minigameRunner.OnRoundRespawnEvent += HandleRespawnBanner;
            }
        }

        private void OnDisable()
        {
            if (minigameRunner != null)
            {
                minigameRunner.OnSurvivalTimeUpdated -= UpdateSurvivalTimeUI;
                minigameRunner.OnScoreUpdated -= UpdateScoreUI;
                minigameRunner.OnCaughtEvent -= HandlePlayerCaughtBanner;
                minigameRunner.OnRoundRespawnEvent -= HandleRespawnBanner;
            }
        }

        private void Start()
        {
            if (promptContinueText != null)
            {
                promptContinueText.gameObject.SetActive(false);
            }

            if (bannerNotificationText != null)
            {
                bannerNotificationText.gameObject.SetActive(false);
            }

            UpdateLoadingProgress(0f);

            if (!string.IsNullOrEmpty(targetSceneName))
            {
                StartCoroutine(LoadSceneRoutine(targetSceneName));
            }
            else if (simulateLoading)
            {
                StartCoroutine(SimulateLoadingRoutine());
            }
        }

        private void Update()
        {
            if (isLoadCompleted && waitForPlayerConfirmation)
            {
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0))
                {
                    ActivateLoadedScene();
                }
            }
        }

        private void UpdateSurvivalTimeUI(float timeSeconds)
        {
            int wholeSeconds = (int)timeSeconds;
            if (wholeSeconds != lastDisplayedSecond && survivalTimeText != null)
            {
                lastDisplayedSecond = wholeSeconds;
                int minutes = wholeSeconds / 60;
                int seconds = wholeSeconds % 60;
                survivalTimeText.text = $"TIEMPO: {minutes:00}:{seconds:00}";
            }
        }

        private void UpdateScoreUI(int score)
        {
            if (score != lastDisplayedScore && scoreText != null)
            {
                lastDisplayedScore = score;
                scoreText.text = $"PUNTOS: {score:0000}";
            }
        }

        private void HandlePlayerCaughtBanner(int catchCount)
        {
            ShowBanner($"¡KEN ATRAPÓ A RYU! (Capturas: {catchCount})", new Color(1f, 0.3f, 0.3f));
        }

        private void HandleRespawnBanner()
        {
            ShowBanner("¡ESCAPA DE KEN! [WASD / FLECHAS]", new Color(0.3f, 0.9f, 1f));
        }

        private void ShowBanner(string message, Color textColor)
        {
            if (bannerNotificationText == null) return;

            bannerNotificationText.text = message;
            bannerNotificationText.color = textColor;
            bannerNotificationText.gameObject.SetActive(true);

            if (bannerFadeCoroutine != null)
            {
                StopCoroutine(bannerFadeCoroutine);
            }
            bannerFadeCoroutine = StartCoroutine(BannerDisplayRoutine());
        }

        private IEnumerator BannerDisplayRoutine()
        {
            if (bannerCanvasGroup != null)
            {
                bannerCanvasGroup.alpha = 1f;
                yield return new WaitForSeconds(1.1f);

                float fade = 1f;
                while (fade > 0f)
                {
                    fade -= Time.deltaTime * 3f;
                    bannerCanvasGroup.alpha = Mathf.Clamp01(fade);
                    yield return null;
                }
            }
            else
            {
                yield return new WaitForSeconds(1.3f);
            }

            if (bannerNotificationText != null)
            {
                bannerNotificationText.gameObject.SetActive(false);
            }
            bannerFadeCoroutine = null;
        }

        private void UpdateLoadingProgress(float progress)
        {
            currentProgress = Mathf.Clamp01(progress);

            if (progressBar != null)
            {
                progressBar.value = currentProgress;
            }

            int percentInt = Mathf.RoundToInt(currentProgress * 100f);
            if (percentInt != lastDisplayedPercent && progressPercentageText != null)
            {
                lastDisplayedPercent = percentInt;
                progressPercentageText.text = $"{percentInt}%";
            }
        }

        private IEnumerator SimulateLoadingRoutine()
        {
            float elapsed = 0f;
            while (elapsed < simulatedLoadDuration)
            {
                elapsed += Time.deltaTime;
                float progress = elapsed / simulatedLoadDuration;
                UpdateLoadingProgress(progress);
                yield return null;
            }

            UpdateLoadingProgress(1f);
            OnLoadingComplete();
        }

        private IEnumerator LoadSceneRoutine(string sceneName)
        {
            yield return null; // Esperar a que el frame inicial dibuje

            asyncLoadOperation = SceneManager.LoadSceneAsync(sceneName);
            if (asyncLoadOperation == null)
            {
                Debug.LogWarning($"[LoadingScreen] No se pudo encontrar la escena '{sceneName}'. Entrando en modo simulado continuo.");
                yield return StartCoroutine(SimulateLoadingRoutine());
                yield break;
            }

            asyncLoadOperation.allowSceneActivation = false;

            while (!asyncLoadOperation.isDone)
            {
                // Progreso normalizado de 0 a 1
                float normalizedProgress = Mathf.Clamp01(asyncLoadOperation.progress / 0.9f);
                UpdateLoadingProgress(normalizedProgress);

                if (asyncLoadOperation.progress >= 0.9f)
                {
                    UpdateLoadingProgress(1f);
                    OnLoadingComplete();

                    if (!waitForPlayerConfirmation)
                    {
                        ActivateLoadedScene();
                    }
                    yield break;
                }

                yield return null;
            }
        }

        private void OnLoadingComplete()
        {
            isLoadCompleted = true;

            if (loadingStatusText != null)
            {
                loadingStatusText.text = "¡LISTO PARA COMBATIR!";
            }

            if (waitForPlayerConfirmation && promptContinueText != null)
            {
                promptContinueText.gameObject.SetActive(true);
            }
        }

        private void ActivateLoadedScene()
        {
            if (asyncLoadOperation != null)
            {
                asyncLoadOperation.allowSceneActivation = true;
            }
        }

        // Metodo publico para cargar una escena
        public void LoadScene(string sceneName, bool requireConfirmation = false)
        {
            targetSceneName = sceneName;
            waitForPlayerConfirmation = requireConfirmation;
            isLoadCompleted = false;
            StartCoroutine(LoadSceneRoutine(sceneName));
        }
    }
}
