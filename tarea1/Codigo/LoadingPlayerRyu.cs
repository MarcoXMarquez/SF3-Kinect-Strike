using System.Collections;
using UnityEngine;

namespace StreetFighter3.Loading
{
    // Controlador del jugador (Ryu) en el minijuego de carga
    [RequireComponent(typeof(SpriteRenderer))]
    public class LoadingPlayerRyu : MonoBehaviour
    {
        [Header("Movimiento")]
        [SerializeField] private float moveSpeed = 5.5f;
        [SerializeField] private float boostMultiplier = 1.45f;

        [Header("Animaciones")]
        [SerializeField] private Sprite[] idleFrames;
        [SerializeField] private Sprite[] walkFrames;
        [SerializeField] private Sprite[] dashFrames;
        [SerializeField] private Sprite[] hitFrames;

        [Header("Componentes")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private SpriteFrameAnimator frameAnimator;

        private Vector2 movementInput;
        private Vector2 currentVelocity;
        private Rect playBounds;
        private bool canControl = true;
        private bool isBoosted = false;
        private float boostTimer = 0f;
        private Coroutine boostCoroutine;
        private Coroutine hitReactionCoroutine;

        public bool CanControl => canControl;
        public bool IsBoosted => isBoosted;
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
            PlayIdle();
        }

        private void Update()
        {
            if (!canControl) return;

            ReadInput();
            HandleMovement();
            UpdateVisuals();
        }

        // Lectura de controles
        private void ReadInput()
        {
            float horizontal = 0f;
            float vertical = 0f;

            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) horizontal -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) horizontal += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) vertical += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) vertical -= 1f;

            if (Mathf.Approximately(horizontal, 0f) && Mathf.Approximately(vertical, 0f))
            {
                horizontal = Input.GetAxisRaw("Horizontal");
                vertical = Input.GetAxisRaw("Vertical");
            }

            movementInput = new Vector2(horizontal, vertical);
            if (movementInput.sqrMagnitude > 1f)
            {
                movementInput.Normalize();
            }
        }

        private void HandleMovement()
        {
            float currentSpeed = moveSpeed;
            if (isBoosted)
            {
                currentSpeed *= boostMultiplier;
            }

            Vector3 delta = (Vector3)(movementInput * (currentSpeed * Time.deltaTime));
            Vector3 targetPosition = transform.position + delta;

            // Mantener dentro de los limites de la pantalla
            if (playBounds.width > 0f && playBounds.height > 0f)
            {
                targetPosition.x = Mathf.Clamp(targetPosition.x, playBounds.xMin, playBounds.xMax);
                targetPosition.y = Mathf.Clamp(targetPosition.y, playBounds.yMin, playBounds.yMax);
            }

            transform.position = targetPosition;
        }

        private void UpdateVisuals()
        {
            // Girar sprite segun direccion horizontal
            if (movementInput.x > 0.05f)
            {
                spriteRenderer.flipX = false;
            }
            else if (movementInput.x < -0.05f)
            {
                spriteRenderer.flipX = true;
            }

            if (movementInput.sqrMagnitude > 0.01f)
            {
                if (isBoosted && dashFrames != null && dashFrames.Length > 0)
                {
                    frameAnimator.PlayAnimation(dashFrames, true);
                }
                else if (walkFrames != null && walkFrames.Length > 0)
                {
                    frameAnimator.PlayAnimation(walkFrames, true);
                }
            }
            else
            {
                PlayIdle();
            }
        }

        private void PlayIdle()
        {
            if (frameAnimator == null) frameAnimator = GetComponent<SpriteFrameAnimator>();
            if (frameAnimator != null && idleFrames != null && idleFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(idleFrames, true);
            }
        }

        // Limites de movimiento
        public void SetBounds(Rect bounds)
        {
            playBounds = bounds;
        }

        // Reiniciar posicion al punto inicial
        public void ResetPosition(Vector2 spawnPosition)
        {
            transform.position = spawnPosition;
            movementInput = Vector2.zero;
            canControl = true;
            isBoosted = false;
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
                spriteRenderer.flipX = false;
            }
            PlayIdle();
        }

        // Aplicar aumento de velocidad temporal
        public void ApplySpeedBoost(float duration = 2.5f)
        {
            if (boostCoroutine != null)
            {
                StopCoroutine(boostCoroutine);
            }
            boostCoroutine = StartCoroutine(SpeedBoostRoutine(duration));
        }

        private IEnumerator SpeedBoostRoutine(float duration)
        {
            isBoosted = true;
            Color boostColor = new Color(0.4f, 0.8f, 1f, 1f);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float pulse = 0.8f + Mathf.PingPong(elapsed * 6f, 0.2f);
                if (spriteRenderer != null)
                {
                    spriteRenderer.color = boostColor * pulse;
                }
                yield return null;
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
            isBoosted = false;
            boostCoroutine = null;
        }

        // Respuesta visual al ser atrapado
        public void OnCaughtByKen()
        {
            canControl = false;
            movementInput = Vector2.zero;

            if (hitReactionCoroutine != null)
            {
                StopCoroutine(hitReactionCoroutine);
            }
            hitReactionCoroutine = StartCoroutine(HitReactionRoutine());
        }

        private IEnumerator HitReactionRoutine()
        {
            if (hitFrames != null && hitFrames.Length > 0)
            {
                frameAnimator.PlayAnimation(hitFrames, false);
            }

            Color originalColor = Color.white;
            Color hitColor = new Color(1f, 0.3f, 0.3f, 1f);

            for (int i = 0; i < 4; i++)
            {
                if (spriteRenderer != null) spriteRenderer.color = hitColor;
                yield return new WaitForSeconds(0.08f);
                if (spriteRenderer != null) spriteRenderer.color = originalColor;
                yield return new WaitForSeconds(0.08f);
            }

            hitReactionCoroutine = null;
        }

        public void SetFrames(Sprite[] idle, Sprite[] walk, Sprite[] dash, Sprite[] hit)
        {
            idleFrames = idle;
            walkFrames = walk;
            dashFrames = dash;
            hitFrames = hit;
            PlayIdle();
        }
    }
}
