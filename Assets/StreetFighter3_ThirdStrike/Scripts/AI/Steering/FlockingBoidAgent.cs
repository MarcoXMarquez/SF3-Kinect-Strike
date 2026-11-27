using System.Collections.Generic;
using UnityEngine;
using StreetFighter3.Loading;

namespace StreetFighter3.AI.Steering
{
    /// <summary>
    /// Agente individual 2D (Boid) que implementa ISteeringAgent para el minijuego de Flocking.
    /// Incluye estela luminosa (TrailRenderer), rotación suave hacia el vector de velocidad,
    /// evasión física de pilares de roca y feedback visual al recibir un Parry Pulse.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class FlockingBoidAgent : MonoBehaviour, ISteeringAgent
    {
        [Header("Parámetros Cinemáticos")]
        [SerializeField] private float maxSpeed = 3.9f;
        [SerializeField] private float minSpeed = 1.6f;
        [SerializeField] private float maxForce = 6.2f;
        [SerializeField] private float boundaryMargin = 0.85f;
        [SerializeField] private float boundaryTurnForce = 10.5f;

        private SpriteRenderer spriteRenderer;
        private SpriteFrameAnimator frameAnimator;
        private TrailRenderer trailRenderer;
        private FlockingBehavior flockingBehavior;

        private Vector2 velocity;
        private Rect arenaBounds = new Rect(-6.8f, -3.5f, 13.6f, 7.0f);
        private List<Rect> obstacleRects;
        private float parryStunTimer = 0f;
        private Vector3 baseScale = new Vector3(0.75f, 0.75f, 1f);

        private static readonly Color NormalTint = new Color(1f, 0.55f, 0.95f, 1f);
        private static readonly Color ParriedTint = new Color(0.28f, 0.96f, 1f, 1f);
        private static Material sharedTrailMaterial;

        public Vector2 Position => transform.position;
        public Vector2 Velocity => velocity;
        public float MaxSpeed => maxSpeed;
        public float MaxForce => maxForce;
        public Vector2 Forward => velocity.sqrMagnitude > 0.0001f ? velocity.normalized : Vector2.right;
        public bool IsParried => parryStunTimer > 0f;

        private void Awake()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            TryGetComponent(out frameAnimator);
        }

        public void Initialize(FlockingBehavior behavior, Rect bounds, List<Rect> obstacles, Sprite[] animFrames, Vector2 initialVelocity)
        {
            flockingBehavior = behavior;
            arenaBounds = bounds;
            obstacleRects = obstacles;
            baseScale = transform.localScale;
            velocity = initialVelocity.sqrMagnitude > 0.01f ? initialVelocity : Random.insideUnitCircle.normalized * maxSpeed * 0.7f;

            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer != null)
            {
                spriteRenderer.color = NormalTint;
                spriteRenderer.sortingOrder = 12;
            }

            if (animFrames != null && animFrames.Length > 0)
            {
                if (frameAnimator == null) frameAnimator = gameObject.AddComponent<SpriteFrameAnimator>();
                frameAnimator.PlayAnimation(animFrames, true);
            }

            SetupEnergyTrail();
        }

        private void SetupEnergyTrail()
        {
            if (!TryGetComponent(out trailRenderer))
            {
                trailRenderer = gameObject.AddComponent<TrailRenderer>();
            }

            if (sharedTrailMaterial == null)
            {
                Shader s = Shader.Find("Sprites/Default");
                if (s != null) sharedTrailMaterial = new Material(s);
            }

            trailRenderer.time = 0.32f;
            trailRenderer.startWidth = 0.13f;
            trailRenderer.endWidth = 0.015f;
            trailRenderer.minVertexDistance = 0.07f;
            trailRenderer.sortingOrder = 10;
            if (sharedTrailMaterial != null) trailRenderer.sharedMaterial = sharedTrailMaterial;
            ApplyTrailColor(false);
        }

        private void ApplyTrailColor(bool parried)
        {
            if (trailRenderer == null) return;
            Gradient grad = new Gradient();
            if (parried)
            {
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(0.2f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.1f, 0.45f, 1f), 1f) },
                    new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            }
            else
            {
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(0.85f, 0.25f, 1f), 0f), new GradientColorKey(new Color(0.35f, 0.05f, 0.65f), 1f) },
                    new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0f, 1f) });
            }
            trailRenderer.colorGradient = grad;
        }

        public void ApplyParryImpulse(Vector2 impulse, float stunDuration = 0.85f)
        {
            velocity = Vector2.ClampMagnitude(velocity + impulse, maxSpeed * 1.95f);
            parryStunTimer = stunDuration;
            if (spriteRenderer != null) spriteRenderer.color = ParriedTint;
            ApplyTrailColor(true);
        }

        public void ResetVelocity(Vector2 newVelocity)
        {
            velocity = newVelocity;
            parryStunTimer = 0f;
            transform.localScale = baseScale;
            if (spriteRenderer != null) spriteRenderer.color = NormalTint;
            if (trailRenderer != null)
            {
                trailRenderer.Clear();
                ApplyTrailColor(false);
            }
        }

        public void TickAgent(float dt)
        {
            if (flockingBehavior == null || dt <= 0f) return;

            if (parryStunTimer > 0f)
            {
                parryStunTimer -= dt;
                float pulse = 1f + Mathf.Sin(Time.time * 28f) * 0.14f;
                transform.localScale = baseScale * pulse;

                if (parryStunTimer <= 0f)
                {
                    transform.localScale = baseScale;
                    if (spriteRenderer != null) spriteRenderer.color = NormalTint;
                    ApplyTrailColor(false);
                }
            }

            Vector2 steering = flockingBehavior.CalculateSteering(this);
            steering += ComputeBoundarySteering();

            velocity += steering * dt;

            float speed = velocity.magnitude;
            float activeMax = parryStunTimer > 0f ? maxSpeed * 1.65f : maxSpeed;
            if (speed > activeMax)
            {
                velocity = (velocity / speed) * activeMax;
            }
            else if (speed < minSpeed && speed > 0.001f)
            {
                velocity = (velocity / speed) * minSpeed;
            }

            Vector3 pos = transform.position;
            pos.x += velocity.x * dt;
            pos.y += velocity.y * dt;

            // Clamp defensivo en bordes
            pos.x = Mathf.Clamp(pos.x, arenaBounds.xMin, arenaBounds.xMax);
            pos.y = Mathf.Clamp(pos.y, arenaBounds.yMin, arenaBounds.yMax);

            // Empuje físico fuera de pilares de roca si llegaran a penetrar
            if (obstacleRects != null)
            {
                for (int i = 0; i < obstacleRects.Count; i++)
                {
                    Rect r = obstacleRects[i];
                    if (pos.x > r.xMin - 0.18f && pos.x < r.xMax + 0.18f &&
                        pos.y > r.yMin - 0.18f && pos.y < r.yMax + 0.18f)
                    {
                        float dxLeft = Mathf.Abs(pos.x - (r.xMin - 0.18f));
                        float dxRight = Mathf.Abs((r.xMax + 0.18f) - pos.x);
                        float dyBottom = Mathf.Abs(pos.y - (r.yMin - 0.18f));
                        float dyTop = Mathf.Abs((r.yMax + 0.18f) - pos.y);
                        float minPen = Mathf.Min(Mathf.Min(dxLeft, dxRight), Mathf.Min(dyBottom, dyTop));

                        if (minPen == dxLeft) { pos.x = r.xMin - 0.18f; velocity.x = -Mathf.Abs(velocity.x); }
                        else if (minPen == dxRight) { pos.x = r.xMax + 0.18f; velocity.x = Mathf.Abs(velocity.x); }
                        else if (minPen == dyBottom) { pos.y = r.yMin - 0.18f; velocity.y = -Mathf.Abs(velocity.y); }
                        else { pos.y = r.yMax + 0.18f; velocity.y = Mathf.Abs(velocity.y); }
                    }
                }
            }

            transform.position = pos;

            if (velocity.sqrMagnitude > 0.02f)
            {
                float angle = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        private Vector2 ComputeBoundarySteering()
        {
            Vector2 pos = transform.position;
            Vector2 force = Vector2.zero;

            if (pos.x < arenaBounds.xMin + boundaryMargin) force.x += boundaryTurnForce;
            else if (pos.x > arenaBounds.xMax - boundaryMargin) force.x -= boundaryTurnForce;

            if (pos.y < arenaBounds.yMin + boundaryMargin) force.y += boundaryTurnForce;
            else if (pos.y > arenaBounds.yMax - boundaryMargin) force.y -= boundaryTurnForce;

            return force;
        }
    }
}
