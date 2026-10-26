using System.Collections;
using UnityEngine;

namespace StreetFighter3.Loading
{
    // Control del personaje perseguidor (Ken)
    [RequireComponent(typeof(SpriteRenderer))]
    public class LoadingChaserKen : MonoBehaviour
    {
        [Header("Persecucion")]
        [SerializeField] private float chaseSpeed = 4.6f;
        [SerializeField] private float speedIncreaseRate = 0.04f;
        [SerializeField] private float catchDistance = 0.95f;

        [Header("Animaciones")]
        [SerializeField] private Sprite[] idleFrames;
        [SerializeField] private Sprite[] walkFrames;
        [SerializeField] private Sprite[] dashFrames;
        [SerializeField] private Sprite[] attackFrames;

        [Header("Referencias")]
        [SerializeField] private LoadingPlayerRyu targetRyu;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private SpriteFrameAnimator frameAnimator;

        private Rect playBounds;
        private float currentSpeed;
        private bool isChasing = false;
        private bool hasCaughtTarget = false;
        private System.Action onTargetCaughtCallback;
        private Coroutine attackAnimCoroutine;

        public bool IsChasing => isChasing;
        public float CurrentSpeed => currentSpeed;
        public Vector2 Position => transform.position;

        private void Awake()
        {
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
            }

            if (frameAnimator == null)
            {
                frameAnimator = GetComponent<SpriteFrameAnimator>();
                if (frameAnimator == null)
                {
                    frameAnimator = gameObject.AddComponent<SpriteFrameAnimator>();
                }
            }
        }

        private void Start()
        {
            currentSpeed = chaseSpeed;
            PlayIdle();
        }

        private void Update()
        {
            if (!isChasing || targetRyu == null || hasCaughtTarget) return;

            // Aumento gradual de velocidad durante la persecución
            currentSpeed += speedIncreaseRate * Time.deltaTime;

            Vector2 ryuPos = targetRyu.Position;
            Vector2 kenPos = transform.position;
            Vector2 toTarget = ryuPos - kenPos;
            float distSqr = toTarget.sqrMagnitude;

            // Comprobar si alcanzo al jugador
            if (distSqr <= catchDistance * catchDistance)
            {
                TriggerCatch();
                return;
            }

            Vector2 moveDir = toTarget.normalized;
            Vector3 delta = (Vector3)(moveDir * (currentSpeed * Time.deltaTime));
            Vector3 newPos = transform.position + delta;

            // Delimitar dentro del area
            if (playBounds.width > 0f && playBounds.height > 0f)
            {
                newPos.x = Mathf.Clamp(newPos.x, playBounds.xMin, playBounds.xMax);
                newPos.y = Mathf.Clamp(newPos.y, playBounds.yMin, playBounds.yMax);
            }

            transform.position = newPos;

            // Orientacion visual
            if (moveDir.x > 0.05f)
            {
                spriteRenderer.flipX = false;
            }
            else if (moveDir.x < -0.05f)
            {
                spriteRenderer.flipX = true;
            }

            // Seleccion de animacion segun velocidad
            if (currentSpeed > chaseSpeed * 1.25f && dashFrames != null && dashFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(dashFrames, true);
            }
            else if (walkFrames != null && walkFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(walkFrames, true);
            }
        }

        private void TriggerCatch()
        {
            hasCaughtTarget = true;
            isChasing = false;

            // Animacion de captura
            if (attackAnimCoroutine != null)
            {
                StopCoroutine(attackAnimCoroutine);
            }
            attackAnimCoroutine = StartCoroutine(CatchCelebrationRoutine());

            onTargetCaughtCallback?.Invoke();
        }

        private IEnumerator CatchCelebrationRoutine()
        {
            if (attackFrames != null && attackFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(attackFrames, false);
            }
            yield return new WaitForSeconds(0.9f);
            PlayIdle();
            attackAnimCoroutine = null;
        }

        public void PlayIdle()
        {
            if (frameAnimator == null) frameAnimator = GetComponent<SpriteFrameAnimator>();
            if (frameAnimator != null && idleFrames != null && idleFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(idleFrames, true);
            }
        }

        public void SetTarget(LoadingPlayerRyu ryu)
        {
            targetRyu = ryu;
        }

        public void SetBounds(Rect bounds)
        {
            playBounds = bounds;
        }

        public void SetCatchCallback(System.Action callback)
        {
            onTargetCaughtCallback = callback;
        }

        public void StartChasing()
        {
            isChasing = true;
            hasCaughtTarget = false;
        }

        public void StopChasing()
        {
            isChasing = false;
            PlayIdle();
        }

        public void ResetPosition(Vector2 spawnPosition)
        {
            transform.position = spawnPosition;
            currentSpeed = chaseSpeed;
            hasCaughtTarget = false;
            isChasing = true;

            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
                spriteRenderer.flipX = true;
            }

            PlayIdle();
        }

        public void SetFrames(Sprite[] idle, Sprite[] walk, Sprite[] dash, Sprite[] attack)
        {
            idleFrames = idle;
            walkFrames = walk;
            dashFrames = dash;
            attackFrames = attack;
            PlayIdle();
        }
    }
}
