using UnityEngine;

namespace StreetFighter3.Loading
{
    // Objeto coleccionable que otorga puntos y velocidad temporal
    [RequireComponent(typeof(SpriteRenderer))]
    public class LoadingCollectible : MonoBehaviour
    {
        [Header("Parametros")]
        [SerializeField] private float pickupRadius = 0.8f;
        [SerializeField] private int scoreValue = 100;
        [SerializeField] private float speedBoostDuration = 2.5f;

        [Header("Animacion")]
        [SerializeField] private Sprite[] orbFrames;
        [SerializeField] private float floatSpeed = 4f;
        [SerializeField] private float floatAmplitude = 0.15f;

        [Header("Referencias")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private SpriteFrameAnimator frameAnimator;

        private LoadingPlayerRyu playerTarget;
        private System.Action<LoadingCollectible> onCollectedCallback;
        private Vector3 basePosition;
        private bool isCollected = false;

        public int ScoreValue => scoreValue;

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (frameAnimator == null) frameAnimator = GetComponent<SpriteFrameAnimator>();
        }

        private void Start()
        {
            basePosition = transform.position;
            if (frameAnimator != null && orbFrames != null && orbFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(orbFrames, true);
            }
        }

        private void Update()
        {
            if (isCollected) return;

            // Movimiento oscilatorio vertical
            transform.position = basePosition + new Vector3(0f, Mathf.Sin(Time.time * floatSpeed) * floatAmplitude, 0f);

            // Comprobar cercania con el jugador
            if (playerTarget != null && playerTarget.CanControl)
            {
                float distSqr = (playerTarget.Position - (Vector2)transform.position).sqrMagnitude;
                if (distSqr <= pickupRadius * pickupRadius)
                {
                    Collect();
                }
            }
        }

        private void Collect()
        {
            isCollected = true;
            if (playerTarget != null)
            {
                playerTarget.ApplySpeedBoost(speedBoostDuration);
            }

            onCollectedCallback?.Invoke(this);
            gameObject.SetActive(false);
        }

        public void SpawnAt(Vector2 position, LoadingPlayerRyu player, System.Action<LoadingCollectible> onCollected)
        {
            basePosition = position;
            transform.position = position;
            playerTarget = player;
            onCollectedCallback = onCollected;
            isCollected = false;
            gameObject.SetActive(true);

            if (frameAnimator != null && orbFrames != null && orbFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(orbFrames, true);
            }
        }

        public void SetFrames(Sprite[] frames)
        {
            orbFrames = frames;
            if (frameAnimator == null) frameAnimator = GetComponent<SpriteFrameAnimator>();
            if (frameAnimator != null && orbFrames != null && orbFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(orbFrames, true);
            }
        }
    }
}
