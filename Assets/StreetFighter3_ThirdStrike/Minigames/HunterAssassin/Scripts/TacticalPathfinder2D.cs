using System.Collections.Generic;
using UnityEngine;

namespace Minigame.HunterAssassin
{
    /// <summary>
    /// Motor de búsqueda de rutas A* sobre grilla táctica 2D con String-Pulling (Theta*)
    /// y redondeo de esquinas Chaikin para reproducir la trayectoria curva naranja de Hunter Assassin.
    /// Cero asignaciones de memoria (Zero-GC) durante las consultas en tiempo real.
    /// </summary>
    public class TacticalPathfinder2D : MonoBehaviour, ITacticalPathfinder
    {
        public static TacticalPathfinder2D Instance { get; private set; }

        [Header("Dimensiones del Mapa Táctico")]
        [SerializeField] private Vector2 worldMin = new Vector2(-14.0f, -11.0f);
        [SerializeField] private Vector2 worldMax = new Vector2(14.0f, 11.0f);
        [SerializeField] private float cellSize = 0.5f;
        [SerializeField] private float agentClearance = 0.29f;
        [SerializeField] private LayerMask obstacleMask = ~0;

        private int cols;
        private int rows;
        private int totalNodes;
        private bool[] walkable;

        // Buffers A* pre-asignados (Zero-GC)
        private float[] gScore;
        private float[] fScore;
        private int[] parentIndex;
        private int[] visitedSearchId;
        private bool[] inClosedSet;
        private int[] openHeap;
        private int openCount;
        private int currentSearchId = 1;

        private readonly List<Vector2> rawPath = new List<Vector2>(128);
        private readonly List<Vector2> pulledPath = new List<Vector2>(64);
        private readonly Collider2D[] overlapBuffer = new Collider2D[8];
        private readonly RaycastHit2D[] castBuffer = new RaycastHit2D[8];
        private ContactFilter2D solidFilter;
        private bool isInitialized = false;

        private static readonly int[] DirX = { 0, 1, 0, -1, 1, 1, -1, -1 };
        private static readonly int[] DirY = { 1, 0, -1, 0, 1, -1, -1, 1 };
        private static readonly float[] DirCost = { 1f, 1f, 1f, 1f, 1.4142f, 1.4142f, 1.4142f, 1.4142f };

        private void Awake()
        {
            Instance = this;
            InitializeGrid();
        }

        private void Start()
        {
            // Re-hornear en Start cuando todos los personajes ya registraron sus colliders
            RebuildWalkability();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ConfigureArena(Vector2 min, Vector2 max, float gridCellSize = 0.5f, float clearance = 0.29f)
        {
            worldMin = min;
            worldMax = max;
            cellSize = Mathf.Max(0.25f, gridCellSize);
            agentClearance = clearance;
            InitializeGrid();
        }

        public void InitializeGrid()
        {
            cols = Mathf.Max(4, Mathf.RoundToInt((worldMax.x - worldMin.x) / cellSize));
            rows = Mathf.Max(4, Mathf.RoundToInt((worldMax.y - worldMin.y) / cellSize));
            totalNodes = cols * rows;

            walkable = new bool[totalNodes];
            gScore = new float[totalNodes];
            fScore = new float[totalNodes];
            parentIndex = new int[totalNodes];
            visitedSearchId = new int[totalNodes];
            inClosedSet = new bool[totalNodes];
            openHeap = new int[totalNodes + 1];

            solidFilter = new ContactFilter2D();
            solidFilter.useTriggers = false;
            solidFilter.SetLayerMask(obstacleMask);
            solidFilter.useLayerMask = true;

            isInitialized = true;
            RebuildWalkability();
        }

        public void RebuildWalkability()
        {
            if (!isInitialized) InitializeGrid();

            Physics2D.SyncTransforms();

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    Vector2 center = GridToWorld(c, r);
                    int count = Physics2D.OverlapCircle(center, agentClearance, solidFilter, overlapBuffer);
                    bool blocked = false;
                    for (int i = 0; i < count; i++)
                    {
                        Collider2D col = overlapBuffer[i];
                        if (col != null && !col.isTrigger && !CharacterColliderRegistry.IsCharacter(col))
                        {
                            blocked = true;
                            break;
                        }
                    }
                    walkable[r * cols + c] = !blocked;
                }
            }
        }

        public bool IsWalkableWorld(Vector2 worldPos)
        {
            if (!isInitialized) InitializeGrid();
            WorldToGrid(worldPos, out int c, out int r);
            if (c < 0 || c >= cols || r < 0 || r >= rows) return false;
            return walkable[r * cols + c];
        }

        public Vector2 ClampToNearestWalkable(Vector2 worldPos)
        {
            if (!isInitialized) InitializeGrid();
            WorldToGrid(worldPos, out int sc, out int sr);
            sc = Mathf.Clamp(sc, 0, cols - 1);
            sr = Mathf.Clamp(sr, 0, rows - 1);

            if (walkable[sr * cols + sc]) return worldPos;

            float bestDistSq = float.MaxValue;
            Vector2 bestPos = GridToWorld(sc, sr);

            for (int radius = 1; radius <= 8; radius++)
            {
                bool foundInRing = false;
                for (int dr = -radius; dr <= radius; dr++)
                {
                    for (int dc = -radius; dc <= radius; dc++)
                    {
                        if (Mathf.Abs(dc) != radius && Mathf.Abs(dr) != radius) continue;
                        int nc = sc + dc;
                        int nr = sr + dr;
                        if (nc < 0 || nc >= cols || nr < 0 || nr >= rows) continue;
                        if (walkable[nr * cols + nc])
                        {
                            Vector2 candidate = GridToWorld(nc, nr);
                            float dSq = (candidate - worldPos).sqrMagnitude;
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                bestPos = candidate;
                                foundInRing = true;
                            }
                        }
                    }
                }
                if (foundInRing) return bestPos;
            }
            return bestPos;
        }

        public bool TryFindPath(Vector2 worldStart, Vector2 worldEnd, List<Vector2> outWaypoints, bool smoothCorners = true)
        {
            outWaypoints.Clear();
            if (!isInitialized) InitializeGrid();

            Vector2 cleanStart = ClampToNearestWalkable(worldStart);
            Vector2 cleanEnd = ClampToNearestWalkable(worldEnd);

            if ((cleanEnd - cleanStart).sqrMagnitude < 0.04f)
            {
                outWaypoints.Add(cleanEnd);
                return true;
            }

            // Si hay línea directa despejada, ir directo sin coste A*
            if (HasClearCorridor(worldStart, cleanEnd))
            {
                outWaypoints.Add(worldStart);
                outWaypoints.Add(cleanEnd);
                return true;
            }

            WorldToGrid(cleanStart, out int startC, out int startR);
            WorldToGrid(cleanEnd, out int goalC, out int goalR);
            startC = Mathf.Clamp(startC, 0, cols - 1);
            startR = Mathf.Clamp(startR, 0, rows - 1);
            goalC = Mathf.Clamp(goalC, 0, cols - 1);
            goalR = Mathf.Clamp(goalR, 0, rows - 1);

            int startIdx = startR * cols + startC;
            int goalIdx = goalR * cols + goalC;

            currentSearchId++;
            if (currentSearchId >= int.MaxValue - 2)
            {
                System.Array.Clear(visitedSearchId, 0, totalNodes);
                currentSearchId = 1;
            }

            openCount = 0;
            visitedSearchId[startIdx] = currentSearchId;
            inClosedSet[startIdx] = false;
            gScore[startIdx] = 0f;
            fScore[startIdx] = OctileHeuristic(startC, startR, goalC, goalR);
            parentIndex[startIdx] = -1;
            HeapPush(startIdx);

            bool found = false;
            int closestFallbackIdx = startIdx;
            float closestFallbackH = fScore[startIdx];

            while (openCount > 0)
            {
                int current = HeapPop();
                if (inClosedSet[current] && visitedSearchId[current] == currentSearchId)
                    continue;

                inClosedSet[current] = true;

                if (current == goalIdx)
                {
                    found = true;
                    break;
                }

                int cc = current % cols;
                int cr = current / cols;
                float curH = OctileHeuristic(cc, cr, goalC, goalR);
                if (curH < closestFallbackH)
                {
                    closestFallbackH = curH;
                    closestFallbackIdx = current;
                }

                float curG = gScore[current];

                for (int d = 0; d < 8; d++)
                {
                    int nc = cc + DirX[d];
                    int nr = cr + DirY[d];
                    if (nc < 0 || nc >= cols || nr < 0 || nr >= rows) continue;

                    int nIdx = nr * cols + nc;
                    if (!walkable[nIdx]) continue;

                    // Evitar cortar esquinas diagonales pegadas a un bloque sólido
                    if (d >= 4)
                    {
                        int adj1 = cr * cols + nc;
                        int adj2 = nr * cols + cc;
                        if (!walkable[adj1] || !walkable[adj2]) continue;
                    }

                    if (visitedSearchId[nIdx] == currentSearchId && inClosedSet[nIdx])
                        continue;

                    float tentativeG = curG + DirCost[d];
                    if (visitedSearchId[nIdx] != currentSearchId || tentativeG < gScore[nIdx])
                    {
                        visitedSearchId[nIdx] = currentSearchId;
                        inClosedSet[nIdx] = false;
                        parentIndex[nIdx] = current;
                        gScore[nIdx] = tentativeG;
                        fScore[nIdx] = tentativeG + OctileHeuristic(nc, nr, goalC, goalR);
                        HeapPush(nIdx);
                    }
                }
            }

            int traceIdx = found ? goalIdx : closestFallbackIdx;
            if (traceIdx == startIdx)
            {
                outWaypoints.Add(cleanEnd);
                return false;
            }

            rawPath.Clear();
            int safety = totalNodes;
            while (traceIdx != -1 && safety-- > 0)
            {
                int tc = traceIdx % cols;
                int tr = traceIdx / cols;
                rawPath.Add(GridToWorld(tc, tr));
                traceIdx = parentIndex[traceIdx];
            }
            rawPath.Reverse();
            rawPath[0] = worldStart;
            if (found) rawPath[rawPath.Count - 1] = cleanEnd;

            // String-Pulling con comprobación de corredor físico libre
            StringPullPath(rawPath, pulledPath);

            if (smoothCorners && pulledPath.Count >= 3)
            {
                SmoothCornersSafe(pulledPath, outWaypoints);
            }
            else
            {
                for (int i = 0; i < pulledPath.Count; i++)
                {
                    outWaypoints.Add(pulledPath[i]);
                }
            }

            return found;
        }

        private void StringPullPath(List<Vector2> input, List<Vector2> output)
        {
            output.Clear();
            if (input.Count == 0) return;

            output.Add(input[0]);
            int anchor = 0;

            while (anchor < input.Count - 1)
            {
                int furthest = anchor + 1;
                for (int test = input.Count - 1; test > anchor + 1; test--)
                {
                    if (HasClearCorridor(input[anchor], input[test]))
                    {
                        furthest = test;
                        break;
                    }
                }
                output.Add(input[furthest]);
                anchor = furthest;
            }
        }

        private void SmoothCornersSafe(List<Vector2> corners, List<Vector2> result)
        {
            result.Clear();
            result.Add(corners[0]);

            for (int i = 1; i < corners.Count - 1; i++)
            {
                Vector2 prev = corners[i - 1];
                Vector2 curr = corners[i];
                Vector2 next = corners[i + 1];

                Vector2 toPrev = prev - curr;
                Vector2 toNext = next - curr;
                float lenPrev = toPrev.magnitude;
                float lenNext = toNext.magnitude;

                float bevelDist = Mathf.Min(0.55f, lenPrev * 0.35f, lenNext * 0.35f);
                if (bevelDist > 0.12f)
                {
                    Vector2 pA = curr + toPrev.normalized * bevelDist;
                    Vector2 pMid = 0.25f * pA + 0.5f * curr + 0.25f * (curr + toNext.normalized * bevelDist);
                    Vector2 pB = curr + toNext.normalized * bevelDist;

                    if (HasClearCorridor(pA, pB) && IsWalkableWorld(pMid))
                    {
                        result.Add(pA);
                        result.Add(pMid);
                        result.Add(pB);
                        continue;
                    }
                }
                result.Add(curr);
            }

            result.Add(corners[corners.Count - 1]);
        }

        private bool HasClearCorridor(Vector2 a, Vector2 b)
        {
            Vector2 diff = b - a;
            float dist = diff.magnitude;
            if (dist < 0.05f) return true;

            int hits = Physics2D.CircleCast(a, agentClearance * 0.88f, diff / dist, solidFilter, castBuffer, dist);
            for (int i = 0; i < hits; i++)
            {
                Collider2D col = castBuffer[i].collider;
                if (col != null && !col.isTrigger && !CharacterColliderRegistry.IsCharacter(col))
                {
                    return false;
                }
            }
            return true;
        }

        private static float OctileHeuristic(int c1, int r1, int c2, int r2)
        {
            int dx = Mathf.Abs(c1 - c2);
            int dy = Mathf.Abs(r1 - r2);
            int minD = dx < dy ? dx : dy;
            int maxD = dx > dy ? dx : dy;
            return 1.4142f * minD + (maxD - minD);
        }

        private void HeapPush(int nodeIdx)
        {
            openCount++;
            openHeap[openCount] = nodeIdx;
            int i = openCount;
            while (i > 1)
            {
                int parent = i >> 1;
                if (fScore[openHeap[i]] < fScore[openHeap[parent]])
                {
                    int tmp = openHeap[i];
                    openHeap[i] = openHeap[parent];
                    openHeap[parent] = tmp;
                    i = parent;
                }
                else break;
            }
        }

        private int HeapPop()
        {
            int best = openHeap[1];
            openHeap[1] = openHeap[openCount];
            openCount--;
            int i = 1;
            while (true)
            {
                int left = i << 1;
                int right = left + 1;
                int smallest = i;

                if (left <= openCount && fScore[openHeap[left]] < fScore[openHeap[smallest]])
                    smallest = left;
                if (right <= openCount && fScore[openHeap[right]] < fScore[openHeap[smallest]])
                    smallest = right;

                if (smallest != i)
                {
                    int tmp = openHeap[i];
                    openHeap[i] = openHeap[smallest];
                    openHeap[smallest] = tmp;
                    i = smallest;
                }
                else break;
            }
            return best;
        }

        private Vector2 GridToWorld(int c, int r)
        {
            return new Vector2(
                worldMin.x + (c + 0.5f) * cellSize,
                worldMin.y + (r + 0.5f) * cellSize
            );
        }

        private void WorldToGrid(Vector2 worldPos, out int c, out int r)
        {
            c = Mathf.FloorToInt((worldPos.x - worldMin.x) / cellSize);
            r = Mathf.FloorToInt((worldPos.y - worldMin.y) / cellSize);
        }
    }
}
