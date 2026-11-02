using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Cono de visión volumétrico 2D en tiempo real estilo Hunter Assassin.
    /// Proyecta sombras exactas tras pilares, muros y cajas con 72 rayos libres de GC (Zero-GC).
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    public class DynamicVisionCone2D : MonoBehaviour, IVisionCone
    {
        [Header("Geometría de la Linterna")]
        [SerializeField] private float fovAngle = 64f;
        [SerializeField] private float viewDistance = 5.0f;
        [SerializeField] private int rayCount = 72;
        [SerializeField] private LayerMask obstacleMask = ~0;

        [Header("Colores Fieles a Hunter Assassin")]
        [SerializeField] private Color patrolColor = new Color(1.0f, 0.98f, 0.86f, 0.44f);
        [SerializeField] private Color suspiciousColor = new Color(1.0f, 0.62f, 0.16f, 0.50f);
        [SerializeField] private Color alertCombatColor = new Color(1.0f, 0.20f, 0.20f, 0.58f);

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Mesh coneMesh;

        private Vector2 facingDirection = Vector2.up;
        private VisionAlertState currentAlertState = VisionAlertState.Patrol;
        private Color currentDisplayColor;
        private Color targetDisplayColor;
        private bool isVisible = true;

        private Vector3[] vertices;
        private int[] triangles;
        private Vector2[] uvs;
        private Color[] vertexColors;

        private readonly RaycastHit2D[] rayHits = new RaycastHit2D[8];
        private ContactFilter2D rayFilter;

        public float ViewDistance => viewDistance;
        public float FovAngle => fovAngle;

        private void Awake()
        {
            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();

            coneMesh = new Mesh { name = "HunterFlashlightConeMesh" };
            coneMesh.MarkDynamic();
            meshFilter.mesh = coneMesh;

            SetupConeMaterial();

            rayFilter = new ContactFilter2D();
            rayFilter.useTriggers = false;
            rayFilter.SetLayerMask(obstacleMask);
            rayFilter.useLayerMask = true;

            currentDisplayColor = patrolColor;
            targetDisplayColor = patrolColor;

            AllocateBuffers();
        }

        private void SetupConeMaterial()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("UI/Default");

            Material mat = new Material(shader);
            meshRenderer.material = mat;
            meshRenderer.sortingOrder = 5;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
        }

        private void AllocateBuffers()
        {
            if (rayCount < 8) rayCount = 8;
            int vertexCount = rayCount + 2;
            vertices = new Vector3[vertexCount];
            uvs = new Vector2[vertexCount];
            vertexColors = new Color[vertexCount];
            triangles = new int[rayCount * 3];

            for (int i = 0; i < rayCount; i++)
            {
                int triIdx = i * 3;
                triangles[triIdx] = 0;
                triangles[triIdx + 1] = i + 2;
                triangles[triIdx + 2] = i + 1;
            }
        }

        private void LateUpdate()
        {
            if (!isVisible) return;

            currentDisplayColor = Color.Lerp(currentDisplayColor, targetDisplayColor, Time.deltaTime * 14f);
            UpdateVisionMesh();
        }

        private void UpdateVisionMesh()
        {
            if (vertices == null || vertices.Length != rayCount + 2)
            {
                AllocateBuffers();
            }

            Vector2 originWorld = transform.position;
            float baseAngle = Mathf.Atan2(facingDirection.y, facingDirection.x) * Mathf.Rad2Deg;
            float halfFov = fovAngle * 0.5f;
            float angleStep = fovAngle / rayCount;

            vertices[0] = Vector3.zero;
            Color centerColor = currentDisplayColor;
            centerColor.a = Mathf.Clamp01(currentDisplayColor.a * 1.30f);
            vertexColors[0] = centerColor;
            uvs[0] = new Vector2(0.5f, 0.5f);

            Color edgeColor = currentDisplayColor;
            edgeColor.a = currentDisplayColor.a * 0.24f;

            for (int i = 0; i <= rayCount; i++)
            {
                float currentAngle = (baseAngle - halfFov) + (i * angleStep);
                float rad = currentAngle * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

                float hitDist = viewDistance;
                int count = Physics2D.Raycast(originWorld, dir, rayFilter, rayHits, viewDistance);
                for (int h = 0; h < count; h++)
                {
                    RaycastHit2D rh = rayHits[h];
                    Collider2D col = rh.collider;
                    if (col == null || col.isTrigger) continue;
                    if (CharacterColliderRegistry.IsCharacter(col)) continue;

                    if (rh.distance < hitDist)
                    {
                        hitDist = rh.distance;
                    }
                }

                Vector3 worldHitPoint = new Vector3(originWorld.x + dir.x * hitDist, originWorld.y + dir.y * hitDist, 0f);
                vertices[i + 1] = transform.InverseTransformPoint(worldHitPoint);
                vertexColors[i + 1] = edgeColor;
                uvs[i + 1] = new Vector2((float)i / rayCount, 1f);
            }

            coneMesh.vertices = vertices;
            coneMesh.colors = vertexColors;
            coneMesh.uv = uvs;
            coneMesh.triangles = triangles;
            coneMesh.RecalculateBounds();
        }

        public bool CanSeeTarget(Vector2 targetPos, LayerMask layerMask, Collider2D targetCollider = null)
        {
            Vector2 origin = transform.position;
            Vector2 toTarget = targetPos - origin;
            float dist = toTarget.magnitude;

            if (dist > viewDistance) return false;
            if (dist < 0.25f) return true;

            float angle = Vector2.Angle(facingDirection, toTarget);
            if (angle > fovAngle * 0.5f) return false;

            rayFilter.SetLayerMask(layerMask);
            int count = Physics2D.Raycast(origin, toTarget / dist, rayFilter, rayHits, dist);
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = rayHits[i];
                Collider2D col = hit.collider;
                if (col == null || col.isTrigger) continue;
                if (col == targetCollider) continue;
                if (CharacterColliderRegistry.IsCharacter(col)) continue;

                if (hit.distance < dist - 0.18f)
                {
                    return false;
                }
            }

            return true;
        }

        public void SetFacingDirection(Vector2 direction)
        {
            if (direction.sqrMagnitude > 0.001f)
            {
                facingDirection = direction.normalized;
            }
        }

        public void SetAlertState(VisionAlertState state)
        {
            currentAlertState = state;
            switch (state)
            {
                case VisionAlertState.Patrol:
                    targetDisplayColor = patrolColor;
                    break;
                case VisionAlertState.Suspicious:
                    targetDisplayColor = suspiciousColor;
                    break;
                case VisionAlertState.AlertCombat:
                    targetDisplayColor = alertCombatColor;
                    break;
            }
        }

        public void SetVisible(bool visible)
        {
            isVisible = visible;
            if (meshRenderer != null)
            {
                meshRenderer.enabled = visible;
            }
        }

        public void Configure(float fov, float dist, LayerMask mask)
        {
            fovAngle = fov;
            viewDistance = dist;
            obstacleMask = mask;
            rayFilter.SetLayerMask(mask);
        }
    }
}
