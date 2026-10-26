using System;
using System.Collections;
using UnityEngine;

namespace StreetFighter3.Loading
{
    public enum LoadingMinigameState
    {
        Ready,
        Playing,
        Caught,
        Respawning
    }

    // Administrador principal del minijuego en la pantalla de carga
    public class LoadingMinigameRunner : MonoBehaviour
    {
        [Header("Area de Juego")]
        [SerializeField] private Rect arenaBounds = new Rect(-6.5f, -3.5f, 13f, 7f);
        [SerializeField] private Vector2 ryuSpawnPosition = new Vector2(-5f, -2.5f);
        [SerializeField] private Vector2 kenSpawnPosition = new Vector2(5f, 2.5f);

        [Header("Referencias")]
        [SerializeField] private LoadingPlayerRyu playerRyu;
        [SerializeField] private LoadingChaserKen chaserKen;
        [SerializeField] private LoadingItemSpawner itemSpawner;

        [Header("Audio")]
        [SerializeField] private AudioClip caughtSfx;
        [SerializeField] private AudioClip itemCollectSfx;
        [SerializeField] private AudioSource localAudioSource;

        // Estado y métricas
        private LoadingMinigameState currentState = LoadingMinigameState.Ready;
        private float currentSurvivalTime = 0f;
        private float bestSurvivalTime = 0f;
        private int totalScore = 0;
        private int timesCaught = 0;
        private int itemsCollected = 0;

        // Eventos para UI desacoplada
        public event Action<float> OnSurvivalTimeUpdated;
        public event Action<int> OnScoreUpdated;
        public event Action<int> OnCaughtEvent;
        public event Action OnRoundRespawnEvent;

        public LoadingMinigameState CurrentState => currentState;
        public float CurrentSurvivalTime => currentSurvivalTime;
        public float BestSurvivalTime => bestSurvivalTime;
        public int TotalScore => totalScore;
        public int TimesCaught => timesCaught;
        public Rect ArenaBounds => arenaBounds;

        private void Awake()
        {
            if (localAudioSource == null)
            {
                localAudioSource = GetComponent<AudioSource>();
            }
        }

        private void Start()
        {
            InitializeMinigame();
            StartMinigame();
        }

        private void Update()
        {
            if (currentState == LoadingMinigameState.Playing)
            {
                currentSurvivalTime += Time.deltaTime;
                if (currentSurvivalTime > bestSurvivalTime)
                {
                    bestSurvivalTime = currentSurvivalTime;
                }

                // 10 puntos por segundo de supervivencia
                totalScore = (int)(currentSurvivalTime * 10f) + (itemsCollected * 100);

                OnSurvivalTimeUpdated?.Invoke(currentSurvivalTime);
                OnScoreUpdated?.Invoke(totalScore);
            }
        }

        public void InitializeMinigame()
        {
            if (playerRyu != null)
            {
                playerRyu.SetBounds(arenaBounds);
            }

            if (chaserKen != null)
            {
                chaserKen.SetBounds(arenaBounds);
                chaserKen.SetTarget(playerRyu);
                chaserKen.SetCatchCallback(HandlePlayerCaught);
            }

            if (itemSpawner != null)
            {
                itemSpawner.Initialize(arenaBounds, playerRyu, chaserKen, HandleItemCollectedScore);
            }
        }

        public void StartMinigame()
        {
            ResetCharactersToCorners();
            currentState = LoadingMinigameState.Playing;

            if (chaserKen != null) chaserKen.StartChasing();
            if (itemSpawner != null) itemSpawner.StartSpawning();
        }

        private void ResetCharactersToCorners()
        {
            if (playerRyu != null)
            {
                playerRyu.ResetPosition(ryuSpawnPosition);
            }

            if (chaserKen != null)
            {
                chaserKen.ResetPosition(kenSpawnPosition);
            }
        }

        private void HandlePlayerCaught()
        {
            if (currentState != LoadingMinigameState.Playing) return;

            currentState = LoadingMinigameState.Caught;
            timesCaught++;

            if (playerRyu != null)
            {
                playerRyu.OnCaughtByKen();
            }

            PlaySound(caughtSfx);
            if (SF3SoundManager.Instance != null && SF3SoundManager.Instance.heavyHitSound != null)
            {
                SF3SoundManager.Instance.PlaySFX(SF3SoundManager.Instance.heavyHitSound);
            }

            OnCaughtEvent?.Invoke(timesCaught);

            // Reiniciar posiciones tras pausa
            StartCoroutine(RespawnRoutine(1.2f));
        }

        private IEnumerator RespawnRoutine(float delay)
        {
            yield return new WaitForSeconds(delay);

            currentState = LoadingMinigameState.Respawning;
            ResetCharactersToCorners();

            yield return new WaitForSeconds(0.3f);

            currentState = LoadingMinigameState.Playing;
            if (chaserKen != null) chaserKen.StartChasing();

            OnRoundRespawnEvent?.Invoke();
        }

        private void HandleItemCollectedScore(int points)
        {
            itemsCollected++;
            totalScore += points;

            PlaySound(itemCollectSfx);
            if (SF3SoundManager.Instance != null && SF3SoundManager.Instance.parrySound != null)
            {
                SF3SoundManager.Instance.PlayParry();
            }

            OnScoreUpdated?.Invoke(totalScore);
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip != null)
            {
                if (localAudioSource != null)
                {
                    localAudioSource.PlayOneShot(clip);
                }
                else if (SF3SoundManager.Instance != null)
                {
                    SF3SoundManager.Instance.PlaySFX(clip);
                }
            }
        }

        public void StopMinigame()
        {
            currentState = LoadingMinigameState.Ready;
            if (chaserKen != null) chaserKen.StopChasing();
            if (itemSpawner != null) itemSpawner.StopSpawning();
        }

        private void OnDrawGizmosSelected()
        {
            // Limites del area
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(
                new Vector3(arenaBounds.center.x, arenaBounds.center.y, 0f),
                new Vector3(arenaBounds.width, arenaBounds.height, 0.1f)
            );

            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(new Vector3(ryuSpawnPosition.x, ryuSpawnPosition.y, 0f), 0.5f);

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(new Vector3(kenSpawnPosition.x, kenSpawnPosition.y, 0f), 0.5f);
        }
    }
}
