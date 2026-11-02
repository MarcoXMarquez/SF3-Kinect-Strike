using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Minigame.Waypoints;

namespace Minigame.HunterAssassin
{
    public enum HunterGuardState
    {
        Patrolling,
        WaitingAtWaypoint,
        Investigating,
        ReturningToPatrol,
        EngageShooting,
        Dead
    }

    [RequireComponent(typeof(SpriteRenderer))]
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(CircleCollider2D))]
    public class HunterGuardNPC : MonoBehaviour, IHunterTarget, IStealthAlertListener
    {
        [Header("Patrulla por Waypoints")]
        [SerializeField] private WaypointCircuit circuit;
        [SerializeField] private float patrolSpeed = 2.15f;
        [SerializeField] private float investigateSpeed = 3.25f;
        [SerializeField] private float reachThreshold = 0.25f;
        [SerializeField] private float waitTimeAtWaypoint = 1.25f;
        [SerializeField] private float sweepAngle = 38f;
        [SerializeField] private float sweepSpeed = 2.6f;

        [Header("Combate y Ráfagas")]
        [SerializeField] private int bulletDamage = 125;
        [SerializeField] private float shootCooldown = 0.32f;
        [SerializeField] private float aimDelay = 0.16f;
        [SerializeField] private LayerMask obstacleMask = ~0;

        [Header("Sprites Top-Down")]
        [SerializeField] private Sprite idleSprite;
        [SerializeField] private Sprite[] walkSprites;
        [SerializeField] private Sprite shootSprite;
        [SerializeField] private Sprite deadSprite;

        [Header("Referencias")]
        [SerializeField] private DynamicVisionCone2D visionCone;
        [SerializeField] private HunterPlayerController targetPlayer;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Rigidbody2D rb;
        [SerializeField] private CircleCollider2D circleCollider;
        [SerializeField] private GameObject alertBadge;
        [SerializeField] private TextMesh alertBadgeText;

        private HunterGuardState currentState = HunterGuardState.Patrolling;
        private int currentWaypointIndex = 0;
        private int pingPongDirection = 1;
        private float waitTimer = 0f;
        private float shootTimer = 0f;
        private float aimTimer = 0f;
        private float sweepTimer = 0f;
        private float walkCycleTimer = 0f;
        private float investigateTimer = 0f;

        private Vector2 desiredMoveVelocity = Vector2.zero;
        private Vector2 baseFacingDirection = Vector2.up;
        private Vector2 currentFacingDirection = Vector2.up;
        private Vector2 lastKnownTargetPos;

        // Buffer de ruta A* para rodear obstáculos al investigar y regresar a patrulla
        private readonly List<Vector2> navPath = new List<Vector2>(32);
        private int navPathIndex = 0;

        private ContactFilter2D contactFilter;
        private readonly RaycastHit2D[] hitResults = new RaycastHit2D[6];
        private bool isAlive = true;

        public bool IsAlive => isAlive;
        public Vector2 Position => rb != null ? rb.position : (Vector2)transform.position;
        public Transform TargetTransform => transform;
        public HunterGuardState CurrentState => currentState;

        public event Action<IHunterTarget> OnEliminated;

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();

            if (rb == null) rb = GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.bodyType = RigidbodyType2D.Dynamic;
                rb.gravityScale = 0f;
                rb.freezeRotation = true;
                rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            }

            if (circleCollider == null) circleCollider = GetComponent<CircleCollider2D>();
            if (circleCollider != null)
            {
                circleCollider.radius = 0.28f;
                circleCollider.offset = Vector2.zero;
                circleCollider.isTrigger = false;
            }

            contactFilter = new ContactFilter2D();
            contactFilter.useTriggers = false;
            contactFilter.SetLayerMask(obstacleMask);
            contactFilter.useLayerMask = true;

            if (visionCone == null)
            {
                visionCone = GetComponentInChildren<DynamicVisionCone2D>();
            }

            CreateAlertBadgeIfNeeded();
        }

        private void OnEnable()
        {
            if (circleCollider == null) circleCollider = GetComponent<CircleCollider2D>();
            CharacterColliderRegistry.Register(circleCollider);
            if (StealthAlertManager.Instance != null)
            {
                StealthAlertManager.Instance.RegisterListener(this);
            }
        }

        private void Start()
        {
            if (StealthAlertManager.Instance != null)
            {
                StealthAlertManager.Instance.RegisterListener(this);
            }

            if (circuit != null && circuit.WaypointCount > 0)
            {
                currentWaypointIndex = circuit.GetClosestWaypointIndex(transform.position);
                transform.position = circuit.GetPosition(currentWaypointIndex);
                if (rb != null) rb.position = transform.position;

                int nextIdx = circuit.WaypointCount > 1 ? 1 : 0;
                Vector2 initDir = (Vector2)(circuit.GetPosition(nextIdx) - transform.position);
                if (initDir.sqrMagnitude > 0.01f) UpdateFacingImmediate(initDir.normalized);
            }

            SetAlertBadge(false, "");
            ApplyIdleVisual();
        }

        private void OnDisable()
        {
            CharacterColliderRegistry.Unregister(circleCollider);
            if (StealthAlertManager.Instance != null)
            {
                StealthAlertManager.Instance.UnregisterListener(this);
            }
        }

        private void Update()
        {
            if (!isAlive)
            {
                desiredMoveVelocity = Vector2.zero;
                return;
            }

            if (alertBadge != null && alertBadge.activeSelf)
            {
                alertBadge.transform.rotation = Quaternion.identity;
                alertBadge.transform.position = transform.position + new Vector3(0f, 0.68f, 0f);
            }

            EvaluateLineOfSight();

            switch (currentState)
            {
                case HunterGuardState.Patrolling:
                    ExecutePatrol();
                    break;

                case HunterGuardState.WaitingAtWaypoint:
                    ExecuteWaitAndSweep();
                    break;

                case HunterGuardState.Investigating:
                    ExecuteInvestigate();
                    break;

                case HunterGuardState.ReturningToPatrol:
                    ExecuteReturnToPatrol();
                    break;

                case HunterGuardState.EngageShooting:
                    ExecuteEngageCombat();
                    break;
            }
        }

        private void FixedUpdate()
        {
            if (rb == null) return;

            if (!isAlive || currentState == HunterGuardState.WaitingAtWaypoint || currentState == HunterGuardState.Dead)
            {
                rb.linearVelocity = Vector2.zero;
                return;
            }

            Vector2 vel = desiredMoveVelocity;
            if (vel.sqrMagnitude > 0.001f)
            {
                float castDist = vel.magnitude * Time.fixedDeltaTime + 0.05f;
                int hitCount = rb.Cast(vel.normalized, contactFilter, hitResults, castDist);
                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit2D hit = hitResults[i];
                    Collider2D col = hit.collider;
                    if (col != null && !col.isTrigger && col != circleCollider && !CharacterColliderRegistry.IsCharacter(col))
                    {
                        Vector2 normal = hit.normal;
                        float dotNormal = Vector2.Dot(vel, normal);
                        if (dotNormal < 0f)
                        {
                            vel -= normal * dotNormal;
                        }
                        break;
                    }
                }
            }

            rb.linearVelocity = vel;
        }

        private void EvaluateLineOfSight()
        {
            if (targetPlayer == null || !targetPlayer.IsAlive || visionCone == null) return;

            bool canSee = visionCone.CanSeeTarget(targetPlayer.Position, obstacleMask, targetPlayer.Collider);

            if (canSee)
            {
                lastKnownTargetPos = targetPlayer.Position;

                if (currentState != HunterGuardState.EngageShooting)
                {
                    currentState = HunterGuardState.EngageShooting;
                    visionCone.SetAlertState(VisionAlertState.AlertCombat);
                    aimTimer = aimDelay;
                    shootTimer = 0f;
                    desiredMoveVelocity = Vector2.zero;
                    SetAlertBadge(true, "!");
                    ApplyShootVisual();
                    StealthAlertManager.EmitNoiseGlobal(transform.position, 6.5f);
                }
            }
            else if (currentState == HunterGuardState.EngageShooting)
            {
                // Perdió línea de visión porque Ryu se ocultó tras un pilar/muro: ¡ir a cazarlo usando A*!
                BeginInvestigation(lastKnownTargetPos, 6.0f);
            }
        }

        private void BeginInvestigation(Vector2 targetSpot, float timeout)
        {
            lastKnownTargetPos = targetSpot;
            investigateTimer = timeout;
            currentState = HunterGuardState.Investigating;

            if (visionCone != null)
            {
                visionCone.SetAlertState(VisionAlertState.Suspicious);
            }
            SetAlertBadge(true, "?");

            navPath.Clear();
            navPathIndex = 0;
            if (TacticalPathfinder2D.Instance != null)
            {
                TacticalPathfinder2D.Instance.TryFindPath(Position, targetSpot, navPath, false);
                if (navPath.Count > 1) navPathIndex = 1;
            }
            else
            {
                navPath.Add(targetSpot);
            }
        }

        private void ExecutePatrol()
        {
            if (circuit == null || circuit.WaypointCount == 0) return;

            Vector2 targetPos = circuit.GetPosition(currentWaypointIndex);
            Vector2 diff = targetPos - Position;
            float dist = diff.magnitude;

            if (dist <= reachThreshold)
            {
                desiredMoveVelocity = Vector2.zero;
                currentState = HunterGuardState.WaitingAtWaypoint;
                waitTimer = waitTimeAtWaypoint;
                sweepTimer = 0f;
                baseFacingDirection = currentFacingDirection;
                ApplyIdleVisual();
                return;
            }

            Vector2 moveDir = diff / dist;
            UpdateFacing(moveDir, 12f);
            desiredMoveVelocity = moveDir * patrolSpeed;
            StepWalkCycle();
        }

        private void ExecuteWaitAndSweep()
        {
            desiredMoveVelocity = Vector2.zero;
            waitTimer -= Time.deltaTime;
            sweepTimer += Time.deltaTime * sweepSpeed;

            float angleOffset = Mathf.Sin(sweepTimer) * sweepAngle;
            float baseAngle = Mathf.Atan2(baseFacingDirection.y, baseFacingDirection.x) * Mathf.Rad2Deg - 90f;
            transform.rotation = Quaternion.Euler(0f, 0f, baseAngle + angleOffset);

            currentFacingDirection = (Vector2)transform.up;
            if (visionCone != null) visionCone.SetFacingDirection(currentFacingDirection);

            if (waitTimer <= 0f)
            {
                if (circuit != null && circuit.WaypointCount > 0)
                {
                    currentWaypointIndex = circuit.GetNextIndex(currentWaypointIndex, ref pingPongDirection);
                }

                // Si terminó de barrer tras una alerta sospechosa, regresar a su circuito usando A*
                if (alertBadge != null && alertBadge.activeSelf)
                {
                    BeginReturnToPatrol();
                }
                else
                {
                    currentState = HunterGuardState.Patrolling;
                    if (visionCone != null) visionCone.SetAlertState(VisionAlertState.Patrol);
                }
            }
        }

        private void ExecuteInvestigate()
        {
            investigateTimer -= Time.deltaTime;
            if (investigateTimer <= 0f || navPathIndex >= navPath.Count)
            {
                desiredMoveVelocity = Vector2.zero;
                currentState = HunterGuardState.WaitingAtWaypoint;
                waitTimer = 2.1f;
                sweepTimer = 0f;
                baseFacingDirection = currentFacingDirection;
                ApplyIdleVisual();
                return;
            }

            Vector2 wp = navPath[navPathIndex];
            Vector2 diff = wp - Position;
            float dist = diff.magnitude;

            if (dist <= reachThreshold)
            {
                navPathIndex++;
                return;
            }

            Vector2 moveDir = diff / dist;
            UpdateFacing(moveDir, 15f);
            desiredMoveVelocity = moveDir * investigateSpeed;
            StepWalkCycle();
        }

        private void BeginReturnToPatrol()
        {
            SetAlertBadge(false, "");
            if (visionCone != null) visionCone.SetAlertState(VisionAlertState.Patrol);

            if (circuit == null || circuit.WaypointCount == 0)
            {
                currentState = HunterGuardState.Patrolling;
                return;
            }

            currentWaypointIndex = circuit.GetClosestWaypointIndex(Position);
            Vector2 patrolTarget = circuit.GetPosition(currentWaypointIndex);

            navPath.Clear();
            navPathIndex = 0;
            if (TacticalPathfinder2D.Instance != null)
            {
                TacticalPathfinder2D.Instance.TryFindPath(Position, patrolTarget, navPath, false);
                if (navPath.Count > 1) navPathIndex = 1;
            }
            else
            {
                navPath.Add(patrolTarget);
            }

            currentState = HunterGuardState.ReturningToPatrol;
        }

        private void ExecuteReturnToPatrol()
        {
            if (navPathIndex >= navPath.Count)
            {
                currentState = HunterGuardState.Patrolling;
                return;
            }

            Vector2 wp = navPath[navPathIndex];
            Vector2 diff = wp - Position;
            float dist = diff.magnitude;

            if (dist <= reachThreshold)
            {
                navPathIndex++;
                return;
            }

            Vector2 moveDir = diff / dist;
            UpdateFacing(moveDir, 12f);
            desiredMoveVelocity = moveDir * patrolSpeed;
            StepWalkCycle();
        }

        private void ExecuteEngageCombat()
        {
            desiredMoveVelocity = Vector2.zero;
            if (targetPlayer == null || !targetPlayer.IsAlive)
            {
                BeginReturnToPatrol();
                return;
            }

            Vector2 toTarget = targetPlayer.Position - Position;
            if (toTarget.sqrMagnitude > 0.001f)
            {
                UpdateFacing(toTarget.normalized, 22f);
            }

            if (aimTimer > 0f)
            {
                aimTimer -= Time.deltaTime;
                return;
            }

            shootTimer -= Time.deltaTime;
            if (shootTimer <= 0f)
            {
                shootTimer = shootCooldown;
                FireBulletTracer();
            }
        }

        private void FireBulletTracer()
        {
            ApplyShootVisual();
            Vector2 muzzlePos = Position + currentFacingDirection * 0.48f;

            if (HunterVFXManager.Instance != null)
            {
                HunterVFXManager.Instance.SpawnGuardBullet(muzzlePos, currentFacingDirection, bulletDamage, circleCollider);
            }
            else if (targetPlayer != null)
            {
                targetPlayer.TakeBulletDamage(bulletDamage);
            }
        }

        public void OnDisturbanceHeard(Vector2 soundOrigin, float radius)
        {
            if (!isAlive || currentState == HunterGuardState.EngageShooting) return;

            float dist = Vector2.Distance(Position, soundOrigin);
            if (dist <= radius)
            {
                BeginInvestigation(soundOrigin, 5.5f);
            }
        }

        public void TakeDamage(int damage)
        {
            if (damage > 0)
            {
                TakeAssassination();
            }
        }

        public void TakeAssassination()
        {
            if (!isAlive) return;

            isAlive = false;
            currentState = HunterGuardState.Dead;
            desiredMoveVelocity = Vector2.zero;

            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.bodyType = RigidbodyType2D.Kinematic;
            }

            if (circleCollider != null) circleCollider.enabled = false;
            if (visionCone != null) visionCone.SetVisible(false);
            SetAlertBadge(false, "");

            ApplyDeadVisual();

            // Efectos viscerales idénticos al video: sangre en piso, anillo naranja y explosión de gemas celestes
            if (HunterVFXManager.Instance != null)
            {
                Transform magnet = targetPlayer != null ? targetPlayer.transform : null;
                HunterVFXManager.Instance.SpawnAssassinationEffects(Position, magnet, 12);
            }

            // Alerta acústica corta: los guardias muy cercanos oyen el derribo y vienen a investigar
            StealthAlertManager.EmitNoiseGlobal(Position, 3.6f);

            if (OnEliminated != null)
            {
                OnEliminated.Invoke(this);
            }

            StartCoroutine(FadeOutDeadBody());
        }

        private IEnumerator FadeOutDeadBody()
        {
            yield return new WaitForSeconds(0.95f);
            if (spriteRenderer != null)
            {
                for (float t = 0f; t < 0.45f; t += Time.deltaTime)
                {
                    Color c = spriteRenderer.color;
                    c.a = Mathf.Lerp(1f, 0f, t / 0.45f);
                    spriteRenderer.color = c;
                    yield return null;
                }
            }
            gameObject.SetActive(false);
        }

        private void UpdateFacing(Vector2 dir, float rotSpeed)
        {
            float targetAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, 0f, targetAngle), Time.deltaTime * rotSpeed);
            currentFacingDirection = (Vector2)transform.up;
            if (visionCone != null) visionCone.SetFacingDirection(currentFacingDirection);
        }

        private void UpdateFacingImmediate(Vector2 dir)
        {
            float targetAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
            transform.rotation = Quaternion.Euler(0f, 0f, targetAngle);
            currentFacingDirection = dir;
            baseFacingDirection = dir;
            if (visionCone != null) visionCone.SetFacingDirection(currentFacingDirection);
        }

        private void StepWalkCycle()
        {
            if (walkSprites != null && walkSprites.Length > 0 && spriteRenderer != null)
            {
                walkCycleTimer += Time.deltaTime * 7.5f;
                int idx = ((int)walkCycleTimer) % walkSprites.Length;
                spriteRenderer.sprite = walkSprites[idx];
            }
        }

        private void ApplyIdleVisual()
        {
            if (idleSprite != null && spriteRenderer != null) spriteRenderer.sprite = idleSprite;
        }

        private void ApplyShootVisual()
        {
            if (shootSprite != null && spriteRenderer != null) spriteRenderer.sprite = shootSprite;
        }

        private void ApplyDeadVisual()
        {
            if (deadSprite != null && spriteRenderer != null) spriteRenderer.sprite = deadSprite;
        }

        private void CreateAlertBadgeIfNeeded()
        {
            if (alertBadge != null) return;

            alertBadge = new GameObject("AlertBadge");
            alertBadge.transform.SetParent(transform);
            alertBadge.transform.localPosition = new Vector3(0f, 0.68f, 0f);
            alertBadge.transform.localScale = new Vector3(0.14f, 0.14f, 1f);

            alertBadgeText = alertBadge.AddComponent<TextMesh>();
            alertBadgeText.text = "!";
            alertBadgeText.fontSize = 48;
            alertBadgeText.fontStyle = FontStyle.Bold;
            alertBadgeText.anchor = TextAnchor.MiddleCenter;
            alertBadgeText.alignment = TextAlignment.Center;
            alertBadgeText.color = new Color(1f, 0.2f, 0.2f, 1f);

            MeshRenderer mr = alertBadge.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 25;

            alertBadge.SetActive(false);
        }

        private void SetAlertBadge(bool visible, string symbol)
        {
            if (alertBadge == null) return;
            alertBadge.SetActive(visible);
            if (visible && alertBadgeText != null)
            {
                alertBadgeText.text = symbol;
                alertBadgeText.color = symbol == "!"
                    ? new Color(1f, 0.20f, 0.20f, 1f)
                    : new Color(1f, 0.72f, 0.15f, 1f);
            }
        }

        public void ConfigureTopDownSprites(Sprite idle, Sprite[] walk, Sprite shoot, Sprite dead)
        {
            idleSprite = idle;
            walkSprites = walk;
            shootSprite = shoot;
            deadSprite = dead;
            ApplyIdleVisual();
        }

        public void SetTargetPlayer(HunterPlayerController player)
        {
            targetPlayer = player;
        }

        public void ResetToWaypoint(int index)
        {
            gameObject.SetActive(true);
            StopAllCoroutines();

            isAlive = true;
            currentState = HunterGuardState.Patrolling;
            currentWaypointIndex = index;
            pingPongDirection = 1;
            waitTimer = 0f;
            aimTimer = 0f;
            shootTimer = 0f;
            desiredMoveVelocity = Vector2.zero;
            navPath.Clear();
            navPathIndex = 0;

            if (rb != null)
            {
                rb.bodyType = RigidbodyType2D.Dynamic;
                rb.linearVelocity = Vector2.zero;
            }

            if (circleCollider != null)
            {
                circleCollider.enabled = true;
                CharacterColliderRegistry.Register(circleCollider);
            }

            if (circuit != null && circuit.WaypointCount > 0)
            {
                int safeIdx = Mathf.Clamp(index, 0, circuit.WaypointCount - 1);
                Vector3 wpPos = circuit.GetPosition(safeIdx);
                transform.position = wpPos;
                if (rb != null) rb.position = wpPos;

                int nextIdx = circuit.WaypointCount > 1 ? (safeIdx + 1) % circuit.WaypointCount : safeIdx;
                Vector2 dir = (Vector2)(circuit.GetPosition(nextIdx) - wpPos);
                if (dir.sqrMagnitude > 0.01f) UpdateFacingImmediate(dir.normalized);
            }

            if (visionCone != null)
            {
                visionCone.SetVisible(true);
                visionCone.SetAlertState(VisionAlertState.Patrol);
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }

            SetAlertBadge(false, "");
            ApplyIdleVisual();
        }
    }
}
