using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Controlador táctico cenital de Ryu para el minijuego de Waypoints estilo Hunter Assassin.
    /// Integra navegación A* rodeando muros/cajas/pilares con trayectoria curva naranja + punta de flecha,
    /// fijación de objetivo al hacer clic sobre un guardia, control híbrido WASD + teclas de ataque,
    /// y barra de salud flotante (1000 HP) independiente de la rotación del personaje.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(CircleCollider2D))]
    public class HunterPlayerController : MonoBehaviour
    {
        [Header("Movimiento Táctico")]
        [SerializeField] private float moveSpeed = 4.9f;
        [SerializeField] private Rect moveBounds = new Rect(-13.2f, -10.2f, 26.4f, 20.4f);
        [SerializeField] private LayerMask obstacleLayerMask = ~0;

        [Header("Combate y Sigilo (Estilo Hunter Assassin)")]
        [SerializeField] private int maxHealth = 1000;
        [SerializeField] private float assassinationRange = 2.25f;
        [SerializeField] private float autoMeleeRange = 1.22f;
        [SerializeField] private float assassinationCooldown = 0.24f;

        [Header("Sprites Top-Down")]
        [SerializeField] private Sprite idleSprite;
        [SerializeField] private Sprite[] walkSprites;
        [SerializeField] private Sprite attackSprite;
        [SerializeField] private Sprite deadSprite;

        [Header("Visuales de Ruta Waypoint (A*)")]
        [SerializeField] private LineRenderer pathLine;
        [SerializeField] private Sprite arrowHeadSprite;
        [SerializeField] private Sprite targetLockSprite;

        [Header("Referencias")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Rigidbody2D rb;
        [SerializeField] private CircleCollider2D circleCollider;

        private bool canControl = true;
        private bool isMoving = false;
        private bool isAttacking = false;
        private int currentHealth;
        private Vector2 movementInput = Vector2.zero;
        private float lastAttackTime = -10f;
        private float walkCycleTimer = 0f;
        private Camera mainCamera;

        // Estado de navegación por Waypoints A*
        private readonly List<Vector2> currentPath = new List<Vector2>(64);
        private int pathIndex = 0;
        private bool hasActivePath = false;
        private Vector2 lastRequestedClickPos;
        private float nextDragPathTime = 0f;
        private float nextTargetRepathTime = 0f;
        private HunterGuardNPC lockedTargetGuard;

        // Visuales auxiliares sin rotación acoplada al jugador
        private Transform arrowHeadTransform;
        private SpriteRenderer arrowHeadRenderer;
        private Transform targetLockTransform;
        private SpriteRenderer targetLockRenderer;

        // Barra de vida flotante (1000 HP) sobre el jugador
        private Transform healthBarAnchor;
        private Transform healthFillTransform;
        private SpriteRenderer healthFillRenderer;
        private TextMesh healthValueText;
        private static Sprite cachedSolidSprite;

        // Registro libre de GC de los guardias de la escena
        private readonly List<HunterGuardNPC> knownGuards = new List<HunterGuardNPC>(16);

        private const float COLLIDER_RADIUS = 0.27f;
        private readonly RaycastHit2D[] hitResults = new RaycastHit2D[8];
        private ContactFilter2D contactFilter;

        public bool IsAlive => currentHealth > 0;
        public bool CanControl => canControl && !isAttacking && currentHealth > 0;
        public Vector2 Position => rb != null ? rb.position : (Vector2)transform.position;
        public Collider2D Collider => circleCollider;
        public int CurrentHealth => currentHealth;
        public int MaxHealth => maxHealth;

        public event Action<int, int> OnHealthChanged;
        public event Action OnPlayerDied;
        public event Action<Vector2> OnAssassinationExecuted;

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
                circleCollider.radius = COLLIDER_RADIUS;
                circleCollider.offset = Vector2.zero;
                circleCollider.isTrigger = false;
                CharacterColliderRegistry.Register(circleCollider);
            }

            contactFilter = new ContactFilter2D();
            contactFilter.useTriggers = false;
            contactFilter.SetLayerMask(obstacleLayerMask);
            contactFilter.useLayerMask = true;

            currentHealth = maxHealth;
            ResolveMainCamera();
            EnsureTacticalVisuals();
            EnsureWorldHealthBar();
        }

        private void OnEnable()
        {
            if (circleCollider == null) circleCollider = GetComponent<CircleCollider2D>();
            CharacterColliderRegistry.Register(circleCollider);
        }

        private void Start()
        {
            ResolveMainCamera();

            if (knownGuards.Count == 0)
            {
                HunterGuardNPC[] found = FindObjectsByType<HunterGuardNPC>(FindObjectsSortMode.None);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] != null) knownGuards.Add(found[i]);
                }
            }

            UpdateWorldHealthBarVisual();
            ApplyIdleVisual();
        }

        private void OnDisable()
        {
            CharacterColliderRegistry.Unregister(circleCollider);
            SetPathVisualsVisible(false);
            if (targetLockRenderer != null) targetLockRenderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (arrowHeadTransform != null) Destroy(arrowHeadTransform.gameObject);
            if (targetLockTransform != null) Destroy(targetLockTransform.gameObject);
            if (healthBarAnchor != null) Destroy(healthBarAnchor.gameObject);
        }

        private void ResolveMainCamera()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) mainCamera = FindFirstObjectByType<Camera>();
        }

        private void EnsureTacticalVisuals()
        {
            if (pathLine == null)
            {
                pathLine = GetComponent<LineRenderer>();
                if (pathLine == null)
                {
                    GameObject lineObj = new GameObject("TacticalPathLine");
                    lineObj.transform.SetParent(transform);
                    pathLine = lineObj.AddComponent<LineRenderer>();
                }
            }

            if (pathLine != null)
            {
                pathLine.startWidth = 0.11f;
                pathLine.endWidth = 0.09f;
                pathLine.numCornerVertices = 6;
                pathLine.numCapVertices = 4;
                Shader s = Shader.Find("Sprites/Default");
                if (s == null) s = Shader.Find("UI/Default");
                if (s != null) pathLine.material = new Material(s);
                pathLine.startColor = new Color(1.0f, 0.50f, 0.04f, 0.94f);
                pathLine.endColor = new Color(1.0f, 0.62f, 0.08f, 0.94f);
                pathLine.sortingOrder = 7;
                pathLine.useWorldSpace = true;
                pathLine.enabled = false;
            }

            if (arrowHeadTransform == null)
            {
                GameObject arrowObj = new GameObject("HunterPathArrowHead");
                if (transform.parent != null) arrowObj.transform.SetParent(transform.parent);
                arrowObj.transform.localScale = new Vector3(0.78f, 0.78f, 1f);
                arrowHeadTransform = arrowObj.transform;
                arrowHeadRenderer = arrowObj.AddComponent<SpriteRenderer>();
                arrowHeadRenderer.sprite = arrowHeadSprite;
                arrowHeadRenderer.sortingOrder = 8;
                arrowHeadRenderer.enabled = false;
            }

            if (targetLockTransform == null)
            {
                GameObject lockObj = new GameObject("HunterTargetLockRing");
                if (transform.parent != null) lockObj.transform.SetParent(transform.parent);
                targetLockTransform = lockObj.transform;
                targetLockRenderer = lockObj.AddComponent<SpriteRenderer>();
                targetLockRenderer.sprite = targetLockSprite;
                targetLockRenderer.sortingOrder = 3;
                targetLockRenderer.enabled = false;
            }
        }

        private void EnsureWorldHealthBar()
        {
            if (healthBarAnchor != null) return;

            Sprite solid = GetSolidPixelSprite();

            GameObject anchorObj = new GameObject("RyuWorldHealthBar");
            if (transform.parent != null) anchorObj.transform.SetParent(transform.parent);
            healthBarAnchor = anchorObj.transform;

            GameObject bgObj = new GameObject("BarBG");
            bgObj.transform.SetParent(healthBarAnchor, false);
            bgObj.transform.localPosition = Vector3.zero;
            bgObj.transform.localScale = new Vector3(0.76f, 0.13f, 1f);
            SpriteRenderer bgSr = bgObj.AddComponent<SpriteRenderer>();
            bgSr.sprite = solid;
            bgSr.color = new Color(0.05f, 0.08f, 0.12f, 0.92f);
            bgSr.sortingOrder = 18;

            GameObject fillObj = new GameObject("BarFill");
            fillObj.transform.SetParent(healthBarAnchor, false);
            fillObj.transform.localPosition = Vector3.zero;
            fillObj.transform.localScale = new Vector3(0.70f, 0.085f, 1f);
            healthFillTransform = fillObj.transform;
            healthFillRenderer = fillObj.AddComponent<SpriteRenderer>();
            healthFillRenderer.sprite = solid;
            healthFillRenderer.color = new Color(0.22f, 0.94f, 0.42f, 0.98f);
            healthFillRenderer.sortingOrder = 19;

            GameObject textObj = new GameObject("HPValue");
            textObj.transform.SetParent(healthBarAnchor, false);
            textObj.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            textObj.transform.localScale = new Vector3(0.065f, 0.065f, 1f);
            healthValueText = textObj.AddComponent<TextMesh>();
            healthValueText.text = maxHealth.ToString();
            healthValueText.fontSize = 36;
            healthValueText.fontStyle = FontStyle.Bold;
            healthValueText.anchor = TextAnchor.MiddleCenter;
            healthValueText.alignment = TextAlignment.Center;
            healthValueText.color = Color.white;
            MeshRenderer mr = textObj.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 20;
        }

        private static Sprite GetSolidPixelSprite()
        {
            if (cachedSolidSprite != null) return cachedSolidSprite;

            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];
            for (int i = 0; i < 16; i++) pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();
            cachedSolidSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            return cachedSolidSprite;
        }

        private void Update()
        {
            if (!canControl || isAttacking || currentHealth <= 0)
            {
                movementInput = Vector2.zero;
                SetPathVisualsVisible(false);
                return;
            }

            CheckForAssassination();
            if (isAttacking) return;

            HandleMouseWaypointsAndTargetLock();

            float horizontal = Input.GetAxisRaw("Horizontal");
            float vertical = Input.GetAxisRaw("Vertical");
            Vector2 keyboardInput = new Vector2(horizontal, vertical);

            if (keyboardInput.sqrMagnitude > 0.01f)
            {
                ClearNavigationState();
                movementInput = keyboardInput.normalized;
            }
            else if (hasActivePath && pathIndex < currentPath.Count)
            {
                FollowActiveWaypointPath();
            }
            else
            {
                movementInput = Vector2.zero;
                SetPathVisualsVisible(false);
            }

            if (movementInput.sqrMagnitude > 0.01f)
            {
                float targetAngle = Mathf.Atan2(movementInput.y, movementInput.x) * Mathf.Rad2Deg - 90f;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, 0f, targetAngle), Time.deltaTime * 18f);

                if (!isMoving) isMoving = true;
                StepWalkCycle();
            }
            else
            {
                if (isMoving)
                {
                    isMoving = false;
                    ApplyIdleVisual();
                }
            }
        }

        private void LateUpdate()
        {
            if (healthBarAnchor != null)
            {
                bool showBar = currentHealth > 0;
                if (healthBarAnchor.gameObject.activeSelf != showBar)
                {
                    healthBarAnchor.gameObject.SetActive(showBar);
                }

                if (showBar)
                {
                    Vector2 p = Position;
                    healthBarAnchor.position = new Vector3(p.x, p.y + 0.56f, 0f);
                    healthBarAnchor.rotation = Quaternion.identity;
                }
            }

            if (lockedTargetGuard != null && lockedTargetGuard.IsAlive && targetLockTransform != null && targetLockRenderer != null)
            {
                targetLockRenderer.enabled = true;
                Vector2 gp = lockedTargetGuard.Position;
                targetLockTransform.position = new Vector3(gp.x, gp.y, 0f);
                float pulse = 0.92f + 0.10f * Mathf.Sin(Time.time * 10f);
                targetLockTransform.localScale = new Vector3(pulse, pulse, 1f);
                targetLockTransform.Rotate(0f, 0f, 75f * Time.deltaTime);
            }
            else if (targetLockRenderer != null)
            {
                targetLockRenderer.enabled = false;
            }

            UpdatePathVisuals();
        }

        private void HandleMouseWaypointsAndTargetLock()
        {
            if (mainCamera == null) ResolveMainCamera();
            if (mainCamera == null) return;

            if (Input.GetMouseButtonDown(0))
            {
                Vector3 rawWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
                Vector2 mousePos = new Vector2(rawWorld.x, rawWorld.y);

                HunterGuardNPC clickedGuard = FindGuardNearPoint(mousePos, 0.80f);
                if (clickedGuard != null)
                {
                    lockedTargetGuard = clickedGuard;
                    RecalculatePathTo(clickedGuard.Position);
                    nextTargetRepathTime = Time.time + 0.14f;
                }
                else
                {
                    lockedTargetGuard = null;
                    RecalculatePathTo(mousePos);
                    lastRequestedClickPos = mousePos;
                    nextDragPathTime = Time.time + 0.07f;
                }
            }
            else if (Input.GetMouseButton(0) && lockedTargetGuard == null && Time.time >= nextDragPathTime)
            {
                Vector3 rawWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
                Vector2 mousePos = new Vector2(rawWorld.x, rawWorld.y);
                if ((mousePos - lastRequestedClickPos).sqrMagnitude >= 0.05f)
                {
                    RecalculatePathTo(mousePos);
                    lastRequestedClickPos = mousePos;
                    nextDragPathTime = Time.time + 0.07f;
                }
            }

            // Si tenemos un guardia marcado con clic, actualizar la ruta A* mientras el guardia camina
            if (lockedTargetGuard != null)
            {
                if (!lockedTargetGuard.IsAlive)
                {
                    lockedTargetGuard = null;
                    ClearNavigationState();
                }
                else if (Time.time >= nextTargetRepathTime)
                {
                    RecalculatePathTo(lockedTargetGuard.Position);
                    nextTargetRepathTime = Time.time + 0.14f;
                }
            }
        }

        private HunterGuardNPC FindGuardNearPoint(Vector2 worldPoint, float maxRadius)
        {
            float bestSq = maxRadius * maxRadius;
            HunterGuardNPC best = null;

            for (int i = 0; i < knownGuards.Count; i++)
            {
                HunterGuardNPC g = knownGuards[i];
                if (g == null || !g.IsAlive) continue;

                float dSq = (g.Position - worldPoint).sqrMagnitude;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    best = g;
                }
            }

            return best;
        }

        private void RecalculatePathTo(Vector2 destination)
        {
            currentPath.Clear();
            if (TacticalPathfinder2D.Instance != null)
            {
                TacticalPathfinder2D.Instance.TryFindPath(Position, destination, currentPath, true);
            }
            else
            {
                currentPath.Add(Position);
                currentPath.Add(destination);
            }

            if (currentPath.Count > 0)
            {
                pathIndex = currentPath.Count > 1 ? 1 : 0;
                hasActivePath = true;
            }
            else
            {
                hasActivePath = false;
            }
        }

        private void FollowActiveWaypointPath()
        {
            Vector2 pos = Position;

            while (pathIndex < currentPath.Count - 1)
            {
                if ((currentPath[pathIndex] - pos).sqrMagnitude <= 0.085f)
                {
                    pathIndex++;
                }
                else
                {
                    break;
                }
            }

            Vector2 targetWp = currentPath[pathIndex];
            Vector2 diff = targetWp - pos;

            if (pathIndex == currentPath.Count - 1 && diff.sqrMagnitude <= 0.0225f)
            {
                ClearNavigationState();
                movementInput = Vector2.zero;
                return;
            }

            movementInput = diff.sqrMagnitude > 0.0001f ? diff.normalized : Vector2.zero;
        }

        private void UpdatePathVisuals()
        {
            if (!canControl || isAttacking || !hasActivePath || pathIndex >= currentPath.Count)
            {
                SetPathVisualsVisible(false);
                return;
            }

            int remainingCount = currentPath.Count - pathIndex;
            Vector2 pos = Position;

            if (pathLine != null)
            {
                pathLine.enabled = true;
                pathLine.positionCount = remainingCount + 1;
                pathLine.SetPosition(0, new Vector3(pos.x, pos.y, 0f));

                for (int i = 0; i < remainingCount; i++)
                {
                    Vector2 wp = currentPath[pathIndex + i];
                    pathLine.SetPosition(i + 1, new Vector3(wp.x, wp.y, 0f));
                }
            }

            if (arrowHeadTransform != null && arrowHeadRenderer != null && arrowHeadSprite != null)
            {
                Vector2 endPt = currentPath[currentPath.Count - 1];
                Vector2 prevPt = (currentPath.Count - 1 > pathIndex) ? currentPath[currentPath.Count - 2] : pos;
                Vector2 seg = endPt - prevPt;

                if (seg.sqrMagnitude > 0.001f)
                {
                    arrowHeadRenderer.enabled = true;
                    arrowHeadTransform.position = new Vector3(endPt.x, endPt.y, 0f);
                    float ang = Mathf.Atan2(seg.y, seg.x) * Mathf.Rad2Deg - 90f;
                    arrowHeadTransform.rotation = Quaternion.Euler(0f, 0f, ang);
                }
                else
                {
                    arrowHeadRenderer.enabled = false;
                }
            }
        }

        private void SetPathVisualsVisible(bool visible)
        {
            if (pathLine != null) pathLine.enabled = visible;
            if (arrowHeadRenderer != null) arrowHeadRenderer.enabled = visible;
        }

        private void ClearNavigationState()
        {
            hasActivePath = false;
            currentPath.Clear();
            pathIndex = 0;
            lockedTargetGuard = null;
            SetPathVisualsVisible(false);
        }

        private void FixedUpdate()
        {
            if (rb == null) return;

            if (!canControl || isAttacking || currentHealth <= 0 || movementInput.sqrMagnitude < 0.001f)
            {
                rb.linearVelocity = Vector2.zero;
                return;
            }

            Vector2 desiredVel = movementInput * moveSpeed;
            float castDistance = moveSpeed * Time.fixedDeltaTime + 0.05f;

            int hitCount = rb.Cast(movementInput, contactFilter, hitResults, castDistance);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit2D hit = hitResults[i];
                Collider2D col = hit.collider;
                if (col != null && !col.isTrigger && col != circleCollider && !CharacterColliderRegistry.IsCharacter(col))
                {
                    Vector2 normal = hit.normal;
                    float dotNormal = Vector2.Dot(desiredVel, normal);
                    if (dotNormal < 0f)
                    {
                        desiredVel -= normal * dotNormal;
                    }
                    break;
                }
            }

            rb.linearVelocity = desiredVel;

            Vector2 pos = rb.position;
            if (moveBounds.width > 0f && moveBounds.height > 0f)
            {
                float clampedX = Mathf.Clamp(pos.x, moveBounds.xMin, moveBounds.xMax);
                float clampedY = Mathf.Clamp(pos.y, moveBounds.yMin, moveBounds.yMax);

                if (clampedX != pos.x || clampedY != pos.y)
                {
                    rb.position = new Vector2(clampedX, clampedY);
                }
            }
        }

        private void CheckForAssassination()
        {
            if (Time.time - lastAttackTime < assassinationCooldown) return;

            bool attackKeyPressed = Input.GetKeyDown(KeyCode.Space) ||
                                    Input.GetKeyDown(KeyCode.E) ||
                                    Input.GetKeyDown(KeyCode.J) ||
                                    Input.GetKeyDown(KeyCode.F) ||
                                    Input.GetMouseButtonDown(1);

            Vector2 myPos = Position;
            HunterGuardNPC bestTarget = null;
            float closestDist = float.MaxValue;

            for (int i = 0; i < knownGuards.Count; i++)
            {
                HunterGuardNPC guard = knownGuards[i];
                if (guard == null || !guard.IsAlive) continue;

                float d = Vector2.Distance(myPos, guard.Position);
                if (d > assassinationRange) continue;

                bool isLockedTargetInStrikeRange = (guard == lockedTargetGuard && d <= 1.50f);
                if (attackKeyPressed || d <= autoMeleeRange || isLockedTargetInStrikeRange)
                {
                    if (d < closestDist && HasUnobstructedAttackLine(myPos, guard.Position))
                    {
                        closestDist = d;
                        bestTarget = guard;
                    }
                }
            }

            if (bestTarget != null)
            {
                StartCoroutine(ExecuteAssassinationRoutine(bestTarget));
            }
        }

        private bool HasUnobstructedAttackLine(Vector2 from, Vector2 to)
        {
            Vector2 diff = to - from;
            float dist = diff.magnitude;
            if (dist < 0.1f) return true;

            int hits = Physics2D.Raycast(from, diff / dist, contactFilter, hitResults, dist);
            for (int i = 0; i < hits; i++)
            {
                Collider2D col = hitResults[i].collider;
                if (col != null && !col.isTrigger && !CharacterColliderRegistry.IsCharacter(col))
                {
                    return false;
                }
            }
            return true;
        }

        private IEnumerator ExecuteAssassinationRoutine(IHunterTarget target)
        {
            isAttacking = true;
            lastAttackTime = Time.time;

            if (ReferenceEquals(target, lockedTargetGuard))
            {
                lockedTargetGuard = null;
            }
            ClearNavigationState();

            if (rb != null) rb.linearVelocity = Vector2.zero;

            Vector2 toTarget = target.Position - Position;
            float dist = toTarget.magnitude;
            if (dist > 0.001f)
            {
                float targetAngle = Mathf.Atan2(toTarget.y, toTarget.x) * Mathf.Rad2Deg - 90f;
                transform.rotation = Quaternion.Euler(0f, 0f, targetAngle);

                Vector2 lungePos = target.Position - (toTarget / dist) * 0.38f;
                transform.position = new Vector3(lungePos.x, lungePos.y, 0f);
                if (rb != null) rb.position = lungePos;
            }

            ApplyAttackVisual();
            target.TakeAssassination();

            if (OnAssassinationExecuted != null)
            {
                OnAssassinationExecuted.Invoke(target.Position);
            }

            yield return new WaitForSeconds(0.18f);

            isAttacking = false;
            if (canControl && currentHealth > 0)
            {
                ApplyIdleVisual();
            }
        }

        public void TakeBulletDamage(int damage)
        {
            TakeDamage(damage);
        }

        public void TakeDamage(int damage)
        {
            if (!canControl || currentHealth <= 0) return;

            currentHealth = Mathf.Max(0, currentHealth - damage);
            UpdateWorldHealthBarVisual();

            if (OnHealthChanged != null)
            {
                OnHealthChanged.Invoke(currentHealth, maxHealth);
            }

            if (HunterVFXManager.Instance != null)
            {
                HunterVFXManager.Instance.SpawnFloatingText(Position + new Vector2(0f, 0.35f), "-" + damage, new Color(1f, 0.30f, 0.25f, 1f));
            }

            StartCoroutine(FlashDamageFeedback());

            if (currentHealth <= 0)
            {
                OnCaught();
                if (OnPlayerDied != null)
                {
                    OnPlayerDied.Invoke();
                }
            }
        }

        private void UpdateWorldHealthBarVisual()
        {
            EnsureWorldHealthBar();
            float ratio = maxHealth > 0 ? Mathf.Clamp01((float)currentHealth / maxHealth) : 0f;

            if (healthFillTransform != null)
            {
                float fullWidth = 0.70f;
                float currentWidth = fullWidth * ratio;
                healthFillTransform.localScale = new Vector3(currentWidth, 0.085f, 1f);
                healthFillTransform.localPosition = new Vector3(-0.5f * (fullWidth - currentWidth), 0f, 0f);
            }

            if (healthFillRenderer != null)
            {
                healthFillRenderer.color = ratio > 0.38f
                    ? new Color(0.22f, 0.94f, 0.42f, 0.98f)
                    : new Color(1.0f, 0.28f, 0.22f, 0.98f);
            }

            if (healthValueText != null)
            {
                healthValueText.text = currentHealth.ToString();
            }
        }

        private IEnumerator FlashDamageFeedback()
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.color = new Color(1f, 0.28f, 0.28f, 1f);
                yield return new WaitForSeconds(0.10f);
                if (spriteRenderer != null) spriteRenderer.color = Color.white;
            }
        }

        public void SetGuardsRegistry(List<HunterGuardNPC> guards)
        {
            knownGuards.Clear();
            if (guards == null) return;
            for (int i = 0; i < guards.Count; i++)
            {
                if (guards[i] != null) knownGuards.Add(guards[i]);
            }
        }

        public void ConfigureTopDownSprites(Sprite idle, Sprite[] walk, Sprite attack, Sprite dead)
        {
            idleSprite = idle;
            walkSprites = walk;
            attackSprite = attack;
            deadSprite = dead;
            ApplyIdleVisual();
        }

        public void ConfigurePathVisualSprites(Sprite arrowSprite, Sprite lockSprite)
        {
            arrowHeadSprite = arrowSprite;
            targetLockSprite = lockSprite;
            EnsureTacticalVisuals();
            if (arrowHeadRenderer != null) arrowHeadRenderer.sprite = arrowSprite;
            if (targetLockRenderer != null) targetLockRenderer.sprite = lockSprite;
        }

        public void SetBounds(Rect bounds)
        {
            moveBounds = bounds;
        }

        public void OnCaught()
        {
            canControl = false;
            isMoving = false;
            isAttacking = false;
            movementInput = Vector2.zero;
            ClearNavigationState();

            if (rb != null) rb.linearVelocity = Vector2.zero;
            ApplyDeadVisual();
        }

        public void OnVictory()
        {
            canControl = false;
            isMoving = false;
            isAttacking = false;
            movementInput = Vector2.zero;
            ClearNavigationState();

            if (rb != null) rb.linearVelocity = Vector2.zero;
            ApplyIdleVisual();
        }

        public void ResetPosition(Vector3 position)
        {
            StopAllCoroutines();
            transform.position = position;
            transform.rotation = Quaternion.identity;
            if (rb != null)
            {
                rb.position = position;
                rb.linearVelocity = Vector2.zero;
            }

            if (circleCollider != null)
            {
                circleCollider.enabled = true;
                CharacterColliderRegistry.Register(circleCollider);
            }

            canControl = true;
            isMoving = false;
            isAttacking = false;
            movementInput = Vector2.zero;
            ClearNavigationState();

            currentHealth = maxHealth;
            UpdateWorldHealthBarVisual();

            if (OnHealthChanged != null)
            {
                OnHealthChanged.Invoke(currentHealth, maxHealth);
            }

            if (spriteRenderer != null) spriteRenderer.color = Color.white;
            ApplyIdleVisual();
        }

        private void StepWalkCycle()
        {
            if (walkSprites != null && walkSprites.Length > 0 && spriteRenderer != null)
            {
                walkCycleTimer += Time.deltaTime * 9.0f;
                int idx = ((int)walkCycleTimer) % walkSprites.Length;
                spriteRenderer.sprite = walkSprites[idx];
            }
        }

        private void ApplyIdleVisual()
        {
            if (idleSprite != null && spriteRenderer != null)
            {
                spriteRenderer.sprite = idleSprite;
            }
        }

        private void ApplyAttackVisual()
        {
            if (attackSprite != null && spriteRenderer != null)
            {
                spriteRenderer.sprite = attackSprite;
            }
        }

        private void ApplyDeadVisual()
        {
            if (deadSprite != null && spriteRenderer != null)
            {
                spriteRenderer.sprite = deadSprite;
            }
        }
    }
}
