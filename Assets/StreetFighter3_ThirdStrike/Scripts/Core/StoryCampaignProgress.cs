using UnityEngine;
using UnityEngine.SceneManagement;

namespace StreetFighter3.Core
{
    /// <summary>
    /// Estado global ligero de la Campaña del Modo Historia (6 Capítulos + Epílogo Final).
    /// Conecta todos los escenarios de combate y minijuegos del proyecto en una historia continua
    /// sin alterar el comportamiento de los modos Versus ni Minijuegos independientes.
    /// </summary>
    public static class StoryCampaignProgress
    {
        public const int TotalPlayableChapters = 6;
        public const int EpilogueIndex = 6;
        public const string StorySceneName = "StoryMode_Scene";
        public const string MainMenuSceneName = "MainMenu_Scene";

        public static bool IsCampaignActive { get; private set; } = false;
        public static int CurrentChapterIndex { get; private set; } = 0;

        public static void StartNewCampaign()
        {
            IsCampaignActive = true;
            CurrentChapterIndex = 0;
        }

        public static void SetChapter(int index)
        {
            CurrentChapterIndex = Mathf.Clamp(index, 0, EpilogueIndex);
            IsCampaignActive = true;
        }

        public static void ExitCampaign()
        {
            IsCampaignActive = false;
        }

        /// <summary>
        /// Avanza al siguiente capítulo de la historia (o al Epílogo tras el Capítulo VI)
        /// y carga la pantalla narrativa StoryMode_Scene.
        /// </summary>
        public static void AdvanceToNextChapter()
        {
            if (!IsCampaignActive)
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(MainMenuSceneName);
                return;
            }

            CurrentChapterIndex = Mathf.Min(CurrentChapterIndex + 1, EpilogueIndex);
            Time.timeScale = 1f;
            SceneManager.LoadScene(StorySceneName);
        }

        public static string GetCurrentChapterLabel()
        {
            switch (CurrentChapterIndex)
            {
                case 0: return "CAPÍTULO I — JAPÓN (SUZAKU CASTLE)";
                case 1: return "CAPÍTULO II — SIGILO & WAYPOINTS";
                case 2: return "CAPÍTULO III — CHINA (SHANGHÁI)";
                case 3: return "CAPÍTULO IV — NEON SIEGE (HONG KONG)";
                case 4: return "CAPÍTULO V — TORMENTA DE FLOCKING";
                case 5: return "CAPÍTULO VI — TUMBA OLÍMPICA (FINAL)";
                default: return "EPÍLOGO — HISTORIA COMPLETADA";
            }
        }
    }
}
