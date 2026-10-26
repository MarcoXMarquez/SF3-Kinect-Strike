using UnityEngine;

namespace StreetFighter3.Loading
{
    // Animador de sprites por cuadros para personajes y objetos
    [RequireComponent(typeof(SpriteRenderer))]
    public class SpriteFrameAnimator : MonoBehaviour
    {
        [Header("Animacion")]
        [SerializeField] private float frameRate = 14f;
        [SerializeField] private Sprite[] currentFrames;
        [SerializeField] private bool loop = true;

        [Header("Referencias")]
        [SerializeField] private SpriteRenderer spriteRenderer;

        private int currentFrameIndex = 0;
        private float frameTimer = 0f;
        private bool isPlaying = true;
        private System.Action onAnimationFinished;

        public bool IsPlaying => isPlaying;
        public int FrameCount => currentFrames != null ? currentFrames.Length : 0;

        private void Awake()
        {
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
            }
        }

        private void Update()
        {
            if (!isPlaying || currentFrames == null || currentFrames.Length == 0) return;

            frameTimer += Time.deltaTime;
            float frameDuration = 1f / Mathf.Max(frameRate, 1f);

            if (frameTimer >= frameDuration)
            {
                frameTimer -= frameDuration;
                AdvanceFrame();
            }
        }

        private void AdvanceFrame()
        {
            currentFrameIndex++;

            if (currentFrameIndex >= currentFrames.Length)
            {
                if (loop)
                {
                    currentFrameIndex = 0;
                }
                else
                {
                    currentFrameIndex = currentFrames.Length - 1;
                    isPlaying = false;
                    onAnimationFinished?.Invoke();
                    return;
                }
            }

            ApplyCurrentFrame();
        }

        private void ApplyCurrentFrame()
        {
            if (spriteRenderer != null && currentFrames != null && currentFrameIndex < currentFrames.Length)
            {
                Sprite sprite = currentFrames[currentFrameIndex];
                if (sprite != null)
                {
                    spriteRenderer.sprite = sprite;
                }
            }
        }

        // Cambiar la secuencia de sprites
        public void PlayAnimation(Sprite[] frames, bool loopAnimation = true, System.Action onComplete = null)
        {
            if (frames == null || frames.Length == 0) return;

            // Evitar reiniciar si ya se esta reproduciendo la misma animacion
            if (currentFrames == frames && isPlaying) return;

            currentFrames = frames;
            loop = loopAnimation;
            onAnimationFinished = onComplete;
            currentFrameIndex = 0;
            frameTimer = 0f;
            isPlaying = true;

            ApplyCurrentFrame();
        }

        public void Stop()
        {
            isPlaying = false;
        }

        public void Resume()
        {
            if (currentFrames != null && currentFrames.Length > 0)
            {
                isPlaying = true;
            }
        }

        public void SetFrameRate(float fps)
        {
            frameRate = Mathf.Max(1f, fps);
        }
    }
}
