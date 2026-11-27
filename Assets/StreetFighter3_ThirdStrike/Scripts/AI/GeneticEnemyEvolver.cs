using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace StreetFighter3.AI
{
    /// <summary>
    /// Cromosoma de 7 genes que define el comportamiento táctico de un enemigo en combate.
    /// </summary>
    [Serializable]
    public class FighterGenome
    {
        public float reactionInterval = 0.30f; // [0.12, 0.50] s
        public float guardChance = 0.40f;      // [0.10, 0.85]
        public float aggression = 0.55f;       // [0.25, 0.90]
        public float heavyBias = 0.45f;        // [0.10, 0.85]
        public float kickBias = 0.50f;         // [0.15, 0.85]
        public float jumpChance = 0.08f;       // [0.02, 0.25]
        public float retreatBias = 0.30f;      // [0.10, 0.65]

        public float fitness = 0f;
        public bool evaluated = false;

        public FighterGenome Clone()
        {
            return new FighterGenome
            {
                reactionInterval = reactionInterval,
                guardChance = guardChance,
                aggression = aggression,
                heavyBias = heavyBias,
                kickBias = kickBias,
                jumpChance = jumpChance,
                retreatBias = retreatBias,
                fitness = fitness,
                evaluated = evaluated
            };
        }

        public void ClampGenes()
        {
            reactionInterval = Mathf.Clamp(reactionInterval, 0.12f, 0.50f);
            guardChance = Mathf.Clamp(guardChance, 0.10f, 0.85f);
            aggression = Mathf.Clamp(aggression, 0.25f, 0.90f);
            heavyBias = Mathf.Clamp(heavyBias, 0.10f, 0.85f);
            kickBias = Mathf.Clamp(kickBias, 0.15f, 0.85f);
            jumpChance = Mathf.Clamp(jumpChance, 0.02f, 0.25f);
            retreatBias = Mathf.Clamp(retreatBias, 0.10f, 0.65f);
        }
    }

    [Serializable]
    internal class GeneticPopulationData
    {
        public int generation = 1;
        public int currentIndividualIndex = 0;
        public float bestFitnessEver = 0f;
        public FighterGenome bestGenome = new FighterGenome();
        public List<FighterGenome> population = new List<FighterGenome>();
    }

    /// <summary>
    /// Motor de Algoritmo Genético para los enemigos del Modo Historia.
    /// - Población de 8 individuos con 7 genes cada uno.
    /// - Evaluación de aptitud (Fitness) al finalizar cada ronda.
    /// - Elitismo (Top-2) + Selección por Torneo + Cruce Uniforme/Aritmético + Mutación.
    /// - Persistencia automática en JSON (Application.persistentDataPath) compatible con el .exe.
    /// </summary>
    public static class GeneticEnemyEvolver
    {
        private const int PopulationSize = 8;
        private const int EliteCount = 2;
        private const float MutationRate = 0.28f;
        private const float MutationStep = 0.14f;
        private const string SaveFileName = "story_ai_genetics.json";

        private static GeneticPopulationData data;
        private static bool isLoaded = false;

        public static int Generation
        {
            get { EnsureInitialized(); return data.generation; }
        }

        public static int CurrentIndividualIndex
        {
            get { EnsureInitialized(); return data.currentIndividualIndex; }
        }

        public static float BestFitnessEver
        {
            get { EnsureInitialized(); return data.bestFitnessEver; }
        }

        /// <summary>
        /// Obtiene el genoma activo de la generación actual adaptado suavemente al piso de dificultad del capítulo.
        /// </summary>
        public static FighterGenome GetActiveGenome(StoryAIDifficulty chapterProfile)
        {
            EnsureInitialized();
            if (data.population.Count == 0) SeedInitialPopulation();

            int idx = Mathf.Clamp(data.currentIndividualIndex, 0, data.population.Count - 1);
            FighterGenome raw = data.population[idx].Clone();

            // Modular ligeramente según el capítulo para mantener curva de dificultad narrativa
            switch (chapterProfile)
            {
                case StoryAIDifficulty.Chapter1_Calibration:
                    raw.reactionInterval = Mathf.Clamp(raw.reactionInterval + 0.08f, 0.24f, 0.50f);
                    raw.guardChance = Mathf.Clamp(raw.guardChance * 0.75f, 0.12f, 0.55f);
                    break;

                case StoryAIDifficulty.Chapter6_BossAdaptive:
                    raw.reactionInterval = Mathf.Clamp(raw.reactionInterval - 0.06f, 0.12f, 0.30f);
                    raw.guardChance = Mathf.Clamp(raw.guardChance + 0.12f, 0.35f, 0.85f);
                    raw.aggression = Mathf.Clamp(raw.aggression + 0.10f, 0.45f, 0.90f);
                    break;
            }

            raw.ClampGenes();
            return raw;
        }

        /// <summary>
        /// Evalúa el desempeño del individuo actual al terminar una ronda y evoluciona la población
        /// al completar la evaluación de todos los individuos de la generación.
        /// </summary>
        public static float ReportRoundOutcome(int damageDealtToPlayer, int aiRemainingHealth, bool aiWon, float roundDurationSeconds)
        {
            EnsureInitialized();
            if (data.population.Count == 0) SeedInitialPopulation();

            int idx = Mathf.Clamp(data.currentIndividualIndex, 0, data.population.Count - 1);
            FighterGenome individual = data.population[idx];

            float fitness =
                Mathf.Max(0, damageDealtToPlayer) * 1.4f +
                Mathf.Max(0, aiRemainingHealth) * 1.0f +
                (aiWon ? 40f : 0f) +
                Mathf.Clamp(roundDurationSeconds * 0.25f, 0f, 15f);

            individual.fitness = fitness;
            individual.evaluated = true;

            if (fitness >= data.bestFitnessEver)
            {
                data.bestFitnessEver = fitness;
                data.bestGenome = individual.Clone();
            }

            Debug.Log($"[GeneticEnemyEvolver] Gen #{data.generation} Ind {idx + 1}/{PopulationSize} -> Fitness = {fitness:F1} (Best: {data.bestFitnessEver:F1})");

            data.currentIndividualIndex++;
            if (data.currentIndividualIndex >= data.population.Count)
            {
                EvolveNextGeneration();
            }

            SaveToDisk();
            return fitness;
        }

        public static string GetHudTelemetry()
        {
            EnsureInitialized();
            return $"GEN #{data.generation} | IND {data.currentIndividualIndex + 1}/{PopulationSize} | BEST FIT: {data.bestFitnessEver:F0}";
        }

        public static void ResetEvolution()
        {
            data = new GeneticPopulationData();
            SeedInitialPopulation();
            SaveToDisk();
        }

        private static void EvolveNextGeneration()
        {
            // Ordenar población por fitness descendente
            data.population.Sort((a, b) => b.fitness.CompareTo(a.fitness));

            List<FighterGenome> nextGen = new List<FighterGenome>(PopulationSize);

            // 1. Elitismo: conservar los Top-2 mejores individuos sin mutar
            int elites = Mathf.Min(EliteCount, data.population.Count);
            for (int i = 0; i < elites; i++)
            {
                FighterGenome eliteCopy = data.population[i].Clone();
                eliteCopy.evaluated = false;
                eliteCopy.fitness = 0f;
                nextGen.Add(eliteCopy);
            }

            // 2. Selección por Torneo + Cruce + Mutación para el resto de la población
            while (nextGen.Count < PopulationSize)
            {
                FighterGenome parentA = SelectByTournament(data.population);
                FighterGenome parentB = SelectByTournament(data.population);
                FighterGenome child = Crossover(parentA, parentB);
                Mutate(child);
                child.ClampGenes();
                child.evaluated = false;
                child.fitness = 0f;
                nextGen.Add(child);
            }

            data.population = nextGen;
            data.generation++;
            data.currentIndividualIndex = 0;

            Debug.Log($"[GeneticEnemyEvolver] ¡Evolución completada! Avanzando a Generación #{data.generation} (Best Fitness histórico: {data.bestFitnessEver:F1})");
        }

        private static FighterGenome SelectByTournament(List<FighterGenome> pool)
        {
            int idxA = UnityEngine.Random.Range(0, pool.Count);
            int idxB = UnityEngine.Random.Range(0, pool.Count);
            int idxC = UnityEngine.Random.Range(0, pool.Count);

            FighterGenome best = pool[idxA];
            if (pool[idxB].fitness > best.fitness) best = pool[idxB];
            if (pool[idxC].fitness > best.fitness) best = pool[idxC];
            return best;
        }

        private static FighterGenome Crossover(FighterGenome a, FighterGenome b)
        {
            float alpha = UnityEngine.Random.Range(0.25f, 0.75f);
            return new FighterGenome
            {
                reactionInterval = Mathf.Lerp(a.reactionInterval, b.reactionInterval, alpha),
                guardChance = UnityEngine.Random.value < 0.5f ? a.guardChance : b.guardChance,
                aggression = Mathf.Lerp(a.aggression, b.aggression, 1f - alpha),
                heavyBias = UnityEngine.Random.value < 0.5f ? a.heavyBias : b.heavyBias,
                kickBias = UnityEngine.Random.value < 0.5f ? a.kickBias : b.kickBias,
                jumpChance = Mathf.Lerp(a.jumpChance, b.jumpChance, alpha),
                retreatBias = UnityEngine.Random.value < 0.5f ? a.retreatBias : b.retreatBias
            };
        }

        private static void Mutate(FighterGenome genome)
        {
            if (UnityEngine.Random.value < MutationRate) genome.reactionInterval += UnityEngine.Random.Range(-0.06f, 0.06f);
            if (UnityEngine.Random.value < MutationRate) genome.guardChance += UnityEngine.Random.Range(-MutationStep, MutationStep);
            if (UnityEngine.Random.value < MutationRate) genome.aggression += UnityEngine.Random.Range(-MutationStep, MutationStep);
            if (UnityEngine.Random.value < MutationRate) genome.heavyBias += UnityEngine.Random.Range(-MutationStep, MutationStep);
            if (UnityEngine.Random.value < MutationRate) genome.kickBias += UnityEngine.Random.Range(-MutationStep, MutationStep);
            if (UnityEngine.Random.value < MutationRate) genome.jumpChance += UnityEngine.Random.Range(-0.04f, 0.04f);
            if (UnityEngine.Random.value < MutationRate) genome.retreatBias += UnityEngine.Random.Range(-MutationStep, MutationStep);
        }

        private static void EnsureInitialized()
        {
            if (isLoaded && data != null) return;
            isLoaded = true;

            string path = GetSavePath();
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    data = JsonUtility.FromJson<GeneticPopulationData>(json);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GeneticEnemyEvolver] No se pudo leer JSON genético, creando población nueva: " + ex.Message);
                data = null;
            }

            if (data == null || data.population == null || data.population.Count != PopulationSize)
            {
                data = new GeneticPopulationData();
                SeedInitialPopulation();
                SaveToDisk();
            }
        }

        private static void SeedInitialPopulation()
        {
            data.population = new List<FighterGenome>(PopulationSize);
            for (int i = 0; i < PopulationSize; i++)
            {
                FighterGenome g = new FighterGenome
                {
                    reactionInterval = UnityEngine.Random.Range(0.18f, 0.42f),
                    guardChance = UnityEngine.Random.Range(0.20f, 0.65f),
                    aggression = UnityEngine.Random.Range(0.35f, 0.80f),
                    heavyBias = UnityEngine.Random.Range(0.25f, 0.70f),
                    kickBias = UnityEngine.Random.Range(0.30f, 0.70f),
                    jumpChance = UnityEngine.Random.Range(0.04f, 0.16f),
                    retreatBias = UnityEngine.Random.Range(0.18f, 0.48f)
                };
                g.ClampGenes();
                data.population.Add(g);
            }
            data.generation = 1;
            data.currentIndividualIndex = 0;
        }

        private static void SaveToDisk()
        {
            try
            {
                string json = JsonUtility.ToJson(data, true);
                File.WriteAllText(GetSavePath(), json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GeneticEnemyEvolver] No se pudo guardar JSON genético: " + ex.Message);
            }
        }

        private static string GetSavePath()
        {
            return Path.Combine(Application.persistentDataPath, SaveFileName);
        }
    }
}
