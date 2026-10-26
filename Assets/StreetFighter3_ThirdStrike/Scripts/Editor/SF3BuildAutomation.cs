#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace StreetFighter3.Editor
{
    [InitializeOnLoad]
    public static class SF3BuildAutomation
    {
        private const string SCENE_PATH = "Assets/StreetFighter3_ThirdStrike/Scenes/LoadingScreen_Minigame.unity";
        private const string OUTPUT_DIR = "tarea1";
        private const string EXE_NAME = "LoadingMinigame.exe";
        private const string TRIGGER_FILE = "build_trigger.txt";
        private const string RESULT_FILE = "build_result.txt";

        static SF3BuildAutomation()
        {
            EditorApplication.delayCall += CheckAndRunBuild;
        }

        private static void CheckAndRunBuild()
        {
            string triggerPath = Path.Combine(Directory.GetCurrentDirectory(), TRIGGER_FILE);
            if (!File.Exists(triggerPath)) return;

            try
            {
                File.Delete(triggerPath);
                PerformBuild();
            }
            catch (Exception ex)
            {
                string resultPath = Path.Combine(Directory.GetCurrentDirectory(), RESULT_FILE);
                File.WriteAllText(resultPath, "EXCEPTION: " + ex.Message + "\n" + ex.StackTrace);
                Debug.LogError("[SF3 Build] Error durante la construccion: " + ex.Message);
            }
        }

        [MenuItem("SF3 Tools/Minijuego/Construir Ejecutable Tarea 1")]
        public static void PerformBuild()
        {
            string projectRoot = Directory.GetCurrentDirectory();
            string outputFolder = Path.Combine(projectRoot, OUTPUT_DIR);
            if (!Directory.Exists(outputFolder))
            {
                Directory.CreateDirectory(outputFolder);
            }

            string exePath = Path.Combine(outputFolder, EXE_NAME);

            BuildPlayerOptions buildOptions = new BuildPlayerOptions
            {
                scenes = new[] { SCENE_PATH },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            Debug.Log($"[SF3 Build] Iniciando build en {exePath}...");
            BuildReport report = BuildPipeline.BuildPlayer(buildOptions);
            BuildSummary summary = report.summary;

            string resultSummary = $"Result: {summary.result}\n" +
                                  $"Errors: {summary.totalErrors}\n" +
                                  $"Warnings: {summary.totalWarnings}\n" +
                                  $"TotalTime: {summary.totalTime}\n" +
                                  $"TotalSize: {summary.totalSize}\n" +
                                  $"ExePath: {exePath}\n";

            string resultFile = Path.Combine(projectRoot, RESULT_FILE);
            File.WriteAllText(resultFile, resultSummary);
            Debug.Log($"[SF3 Build] Build completado: {summary.result} (Errores: {summary.totalErrors})");
        }
    }
}
#endif
