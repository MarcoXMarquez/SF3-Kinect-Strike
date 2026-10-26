using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StreetFighter3.Loading
{
    // Generador de coleccionables en el area de juego
    public class LoadingItemSpawner : MonoBehaviour
    {
        [Header("Configuracion")]
        [SerializeField] private LoadingCollectible collectibleTemplate;
        [SerializeField] private int maxActiveItems = 3;
        [SerializeField] private float respawnDelay = 1.5f;

        [Header("Referencias")]
        [SerializeField] private LoadingPlayerRyu playerRyu;
        [SerializeField] private LoadingChaserKen chaserKen;

        private Rect spawnBounds;
        private readonly List<LoadingCollectible> itemPool = new List<LoadingCollectible>();
        private System.Action<int> onItemCollectedScoreCallback;
        private Coroutine respawnRoutine;
        private bool isSpawningActive = false;

        public void Initialize(Rect bounds, LoadingPlayerRyu ryu, LoadingChaserKen ken, System.Action<int> onScoreGained)
        {
            spawnBounds = bounds;
            playerRyu = ryu;
            chaserKen = ken;
            onItemCollectedScoreCallback = onScoreGained;

            // Margen interior respecto a los bordes
            spawnBounds.xMin += 0.8f;
            spawnBounds.xMax -= 0.8f;
            spawnBounds.yMin += 0.8f;
            spawnBounds.yMax -= 0.8f;
        }

        public void StartSpawning()
        {
            isSpawningActive = true;
            for (int i = 0; i < maxActiveItems; i++)
            {
                SpawnSingleItem();
            }
        }

        public void StopSpawning()
        {
            isSpawningActive = false;
            if (respawnRoutine != null)
            {
                StopCoroutine(respawnRoutine);
                respawnRoutine = null;
            }

            for (int i = 0; i < itemPool.Count; i++)
            {
                if (itemPool[i] != null)
                {
                    itemPool[i].gameObject.SetActive(false);
                }
            }
        }

        public void ClearAll()
        {
            StopSpawning();
        }

        private void SpawnSingleItem()
        {
            if (!isSpawningActive) return;

            LoadingCollectible item = GetAvailableItem();
            if (item == null) return;

            Vector2 spawnPos = GetSafeSpawnPosition();
            item.SpawnAt(spawnPos, playerRyu, HandleItemCollected);
        }

        private LoadingCollectible GetAvailableItem()
        {
            for (int i = 0; i < itemPool.Count; i++)
            {
                if (itemPool[i] != null && !itemPool[i].gameObject.activeSelf)
                {
                    return itemPool[i];
                }
            }

            // Si no hay disponibles, instanciar uno nuevo
            if (collectibleTemplate != null && itemPool.Count < maxActiveItems + 2)
            {
                LoadingCollectible newItem = Instantiate(collectibleTemplate, transform);
                itemPool.Add(newItem);
                return newItem;
            }

            return null;
        }

        private Vector2 GetSafeSpawnPosition()
        {
            Vector2 pos = Vector2.zero;
            int attempts = 0;

            while (attempts < 10)
            {
                pos = new Vector2(
                    Random.Range(spawnBounds.xMin, spawnBounds.xMax),
                    Random.Range(spawnBounds.yMin, spawnBounds.yMax)
                );

                // Evitar spawn muy cerca de los personajes
                bool tooCloseToRyu = playerRyu != null && (playerRyu.Position - pos).sqrMagnitude < 2.5f;
                bool tooCloseToKen = chaserKen != null && (chaserKen.Position - pos).sqrMagnitude < 2.5f;

                if (!tooCloseToRyu && !tooCloseToKen)
                {
                    break;
                }
                attempts++;
            }

            return pos;
        }

        private void HandleItemCollected(LoadingCollectible item)
        {
            if (item != null)
            {
                onItemCollectedScoreCallback?.Invoke(item.ScoreValue);
            }

            if (isSpawningActive && gameObject.activeInHierarchy)
            {
                StartCoroutine(RespawnAfterDelay(respawnDelay));
            }
        }

        private IEnumerator RespawnAfterDelay(float delay)
        {
            yield return new WaitForSeconds(delay);
            if (isSpawningActive)
            {
                SpawnSingleItem();
            }
        }
    }
}
