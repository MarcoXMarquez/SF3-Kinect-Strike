using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using StreetFighter3.AI;

namespace StreetFighter3.Core
{
    /// <summary>
    /// Peldaño individual (combate) dentro de una Torre del Modo Historia estilo Ultimate Mortal Kombat 3.
    /// Completamente desacoplado de los Minijuegos del Menú Principal.
    /// </summary>
    public class StoryTowerStage
    {
        public int floorIndex;
        public string opponentId;
        public string opponentDisplayName;
        public string opponentHudName;
        public string stageTitle;
        public string sceneName;
        public string bgmResourcePath;
        public string portraitResourcePath;
        public StoryAIDifficulty difficulty;
        public string rivalQuote;
    }

    /// <summary>
    /// Definición de una columna/torre en la pantalla "CHOOSE YOUR DESTINY" (MK3).
    /// </summary>
    public class DestinyTowerDefinition
    {
        public string tierName;
        public string subtitle;
        public int floorCount;
        public StoryAIDifficulty baseDifficultyCap;
    }

    /// <summary>
    /// Estado global de la Torre del Modo Historia (estilo UMK3 "Choose Your Destiny").
    /// 6 escenarios y 6 oponentes únicos: Ken, Chun-Li, Alex, Ibuki, Urien y Akuma (Jefe Final).
    /// </summary>
    public static class StoryCampaignProgress
    {
        public const string StorySceneName = "StoryMode_Scene";
        public const string MainMenuSceneName = "MainMenu_Scene";

        private static readonly StoryTowerStage[] FullRosterLadder =
        {
            new StoryTowerStage
            {
                floorIndex = 0,
                opponentId = "Ken",
                opponentDisplayName = "KEN MASTERS",
                opponentHudName = "KEN",
                stageTitle = "Castillo Suzaku — Japón",
                sceneName = "Sandbox_Sebas",
                bgmResourcePath = "Audio/BGM_Japan",
                portraitResourcePath = "Portraits/Ken",
                difficulty = StoryAIDifficulty.Chapter1_Calibration,
                rivalQuote = "«¡Ryu! Veamos si tus puños están listos para escalar la torre. ¡Muéstrame tu Hadou!»"
            },
            new StoryTowerStage
            {
                floorIndex = 1,
                opponentId = "ChunLi",
                opponentDisplayName = "CHUN-LI",
                opponentHudName = "CHUN-LI",
                stageTitle = "Mercado de Shanghái — China",
                sceneName = "Sandbox_China",
                bgmResourcePath = "Audio/BGM_China",
                portraitResourcePath = "Portraits/ChunLi",
                difficulty = StoryAIDifficulty.Chapter1_Calibration,
                rivalQuote = "«Nadie pasa por Shanghái sin demostrar verdadero espíritu marcial. ¡En guardia!»"
            },
            new StoryTowerStage
            {
                floorIndex = 2,
                opponentId = "Alex",
                opponentDisplayName = "ALEX",
                opponentHudName = "ALEX",
                stageTitle = "Calles de Nueva York — EE.UU.",
                sceneName = "Sandbox_USA",
                bgmResourcePath = "Audio/BGM_USA",
                portraitResourcePath = "Portraits/Alex",
                difficulty = StoryAIDifficulty.Chapter3_Tactical,
                rivalQuote = "«He escuchado hablar de ti en las calles de Nueva York. ¡Veamos cuánto aguantas!»"
            },
            new StoryTowerStage
            {
                floorIndex = 3,
                opponentId = "Ibuki",
                opponentDisplayName = "IBUKI",
                opponentHudName = "IBUKI",
                stageTitle = "Aldea Ninja al Atardecer — Japón",
                sceneName = "Sandbox_Ibuki",
                bgmResourcePath = "Audio/BGM_Ibuki",
                portraitResourcePath = "Portraits/Ibuki",
                difficulty = StoryAIDifficulty.Chapter3_Tactical,
                rivalQuote = "«¡No parpadees, Ryu! Mi entrenamiento ninja pondrá a prueba tus reflejos.»"
            },
            new StoryTowerStage
            {
                floorIndex = 4,
                opponentId = "Urien",
                opponentDisplayName = "URIEN",
                opponentHudName = "URIEN",
                stageTitle = "Tumba Olímpica — Grecia",
                sceneName = "Sandbox_Tomb",
                bgmResourcePath = "Audio/BGM_Tomb",
                portraitResourcePath = "Portraits/Urien",
                difficulty = StoryAIDifficulty.Chapter6_BossAdaptive,
                rivalQuote = "«¡Insolente mortal! Arrodíllate ante el poder de Olympus en la Tumba Olímpica.»"
            },
            new StoryTowerStage
            {
                floorIndex = 5,
                opponentId = "Akuma",
                opponentDisplayName = "AKUMA (GOUKI)",
                opponentHudName = "AKUMA",
                stageTitle = "Santuario de la Luna Roja",
                sceneName = "Sandbox_Akuma",
                bgmResourcePath = "Audio/BGM_Akuma",
                portraitResourcePath = "Portraits/Akuma",
                difficulty = StoryAIDifficulty.Chapter6_BossAdaptive,
                rivalQuote = "«¡El cielo se tiñe de carmesí! Solo el verdadero maestro del puño saldrá con vida.»"
            }
        };

        private static readonly DestinyTowerDefinition[] DestinyTowers =
        {
            new DestinyTowerDefinition { tierName = "NOVICE",       subtitle = "3 COMBATES · FÁCIL",  floorCount = 3, baseDifficultyCap = StoryAIDifficulty.Chapter1_Calibration },
            new DestinyTowerDefinition { tierName = "WARRIOR",      subtitle = "4 COMBATES · NORMAL", floorCount = 4, baseDifficultyCap = StoryAIDifficulty.Chapter3_Tactical },
            new DestinyTowerDefinition { tierName = "MASTER",       subtitle = "5 COMBATES · TÁCTICO", floorCount = 5, baseDifficultyCap = StoryAIDifficulty.Chapter6_BossAdaptive },
            new DestinyTowerDefinition { tierName = "GRAND MASTER", subtitle = "6 COMBATES · COMPLETA", floorCount = 6, baseDifficultyCap = StoryAIDifficulty.Chapter6_BossAdaptive },
        };

        private static readonly List<StoryTowerStage> ActiveTowerCache = new List<StoryTowerStage>();

        public static IReadOnlyList<StoryTowerStage> FullLadder => FullRosterLadder;
        public static IReadOnlyList<DestinyTowerDefinition> AllDestinyTowers => DestinyTowers;

        public static IReadOnlyList<StoryTowerStage> Tower
        {
            get
            {
                EnsureActiveTowerPopulated();
                return ActiveTowerCache;
            }
        }

        public static int TotalPlayableChapters => Tower.Count;
        public static int EpilogueIndex => Tower.Count;

        public static bool IsCampaignActive { get; private set; } = false;
        public static bool HasChosenTower { get; private set; } = false;
        public static int SelectedTowerIndex { get; private set; } = 3; // Grand Master por defecto
        public static int CurrentChapterIndex { get; private set; } = 0;
        public static int PreviousChapterIndex { get; private set; } = 0;
        public static int HighestUnlockedFloor { get; private set; } = 0;
        public static bool TowerCompleted { get; private set; } = false;

        public static StoryTowerStage CurrentStage
        {
            get
            {
                EnsureActiveTowerPopulated();
                if (ActiveTowerCache.Count == 0) return null;
                return ActiveTowerCache[Mathf.Clamp(CurrentChapterIndex, 0, ActiveTowerCache.Count - 1)];
            }
        }

        public static DestinyTowerDefinition ActiveTowerDefinition =>
            DestinyTowers[Mathf.Clamp(SelectedTowerIndex, 0, DestinyTowers.Length - 1)];

        private static void EnsureActiveTowerPopulated()
        {
            if (ActiveTowerCache.Count > 0) return;
            RebuildActiveTower(SelectedTowerIndex);
        }

        private static void RebuildActiveTower(int towerIdx)
        {
            SelectedTowerIndex = Mathf.Clamp(towerIdx, 0, DestinyTowers.Length - 1);
            DestinyTowerDefinition def = DestinyTowers[SelectedTowerIndex];
            ActiveTowerCache.Clear();
            int count = Mathf.Clamp(def.floorCount, 1, FullRosterLadder.Length);
            for (int i = 0; i < count; i++)
            {
                StoryTowerStage src = FullRosterLadder[i];
                // Respetar el tope de dificultad de la torre elegida (p. ej. Novice se queda en dificultad cómoda)
                StoryAIDifficulty cappedDiff = src.difficulty > def.baseDifficultyCap ? def.baseDifficultyCap : src.difficulty;
                ActiveTowerCache.Add(new StoryTowerStage
                {
                    floorIndex = i,
                    opponentId = src.opponentId,
                    opponentDisplayName = src.opponentDisplayName,
                    opponentHudName = src.opponentHudName,
                    stageTitle = src.stageTitle,
                    sceneName = src.sceneName,
                    bgmResourcePath = src.bgmResourcePath,
                    portraitResourcePath = src.portraitResourcePath,
                    difficulty = cappedDiff,
                    rivalQuote = src.rivalQuote
                });
            }
        }

        public static void StartNewCampaign()
        {
            IsCampaignActive = true;
            HasChosenTower = false;
            CurrentChapterIndex = 0;
            PreviousChapterIndex = 0;
            HighestUnlockedFloor = 0;
            TowerCompleted = false;
            RebuildActiveTower(SelectedTowerIndex);
        }

        public static void SelectDestinyTower(int towerIndex)
        {
            IsCampaignActive = true;
            HasChosenTower = true;
            CurrentChapterIndex = 0;
            PreviousChapterIndex = 0;
            HighestUnlockedFloor = 0;
            TowerCompleted = false;
            RebuildActiveTower(towerIndex);
        }

        public static void ResetToTowerSelect()
        {
            IsCampaignActive = true;
            HasChosenTower = false;
            TowerCompleted = false;
            CurrentChapterIndex = 0;
            PreviousChapterIndex = 0;
            HighestUnlockedFloor = 0;
        }

        public static void SetChapter(int index)
        {
            EnsureActiveTowerPopulated();
            PreviousChapterIndex = CurrentChapterIndex;
            CurrentChapterIndex = Mathf.Clamp(index, 0, Mathf.Max(0, ActiveTowerCache.Count - 1));
            IsCampaignActive = true;
            TowerCompleted = false;
        }

        public static void ExitCampaign()
        {
            IsCampaignActive = false;
            HasChosenTower = false;
        }

        /// <summary>
        /// Registra la victoria sobre el rival actual, sube un peldaño en la torre
        /// y regresa a StoryMode_Scene para animar el ascenso de Ryu.
        /// </summary>
        public static void RecordVictoryAndAdvance()
        {
            EnsureActiveTowerPopulated();
            if (!IsCampaignActive)
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(MainMenuSceneName);
                return;
            }

            PreviousChapterIndex = CurrentChapterIndex;
            if (CurrentChapterIndex + 1 >= ActiveTowerCache.Count)
            {
                HighestUnlockedFloor = ActiveTowerCache.Count;
                TowerCompleted = true;
            }
            else
            {
                CurrentChapterIndex++;
                if (CurrentChapterIndex > HighestUnlockedFloor)
                {
                    HighestUnlockedFloor = CurrentChapterIndex;
                }
                TowerCompleted = false;
            }

            Time.timeScale = 1f;
            SceneManager.LoadScene(StorySceneName);
        }

        public static void AdvanceToNextChapter()
        {
            RecordVictoryAndAdvance();
        }

        public static string GetCurrentChapterLabel()
        {
            if (TowerCompleted) return "TORRE COMPLETADA — CAMPEÓN";
            StoryTowerStage st = CurrentStage;
            if (st == null) return "MODO HISTORIA";
            return $"{ActiveTowerDefinition.tierName} · COMBATE {st.floorIndex + 1}/{TotalPlayableChapters} — {st.opponentHudName}";
        }
    }
}
