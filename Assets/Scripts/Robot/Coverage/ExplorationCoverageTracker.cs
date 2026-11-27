using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class ExplorationCoverageTracker : MonoBehaviour
{
    [Header("Debug")]
    public bool verboseLog = false;

    [Header("Grid Settings")]
    [Tooltip("셀 크기 (m). 작을수록 정밀하지만 메모리 증가")]
    public float cellSize = 0.15f;
    [Tooltip("로봇 위치 기준 마킹 반경 (m). 실제 로봇 크기보다 약간 크게 설정.")]
    [Range(0.1f, 1f)] public float markRadius = 0.35f;

    [Header("Room Bounds")]
    public Vector3 roomCenter = Vector3.zero;
    public Vector2 roomSize = new Vector2(8f, 8f);

    [Header("Floor Detection")]
    public string floorTag = "Floor";
    public string floorName = "Plane";

    [Header("Manual Override (0 = auto)")]
    public Vector2 roomSizeOverride = Vector2.zero;

    [Header("Debug Visualization")]
    public bool showGizmos = false;
    public Color exploredColor = new Color(0f, 1f, 0f, 0.3f);
    public Color unexploredColor = new Color(1f, 0f, 0f, 0.1f);
    public float logIntervalSeconds = 5f;

    private readonly HashSet<Vector2Int> _visitedCells = new HashSet<Vector2Int>();
    private readonly HashSet<Vector2Int> _validCells = new HashSet<Vector2Int>();
    // 경로로 못 간 칸: 목적지 후보에서만 빼고 방문으로 세지 않음(예전 ForceMarkVisited 는 순회율을 부풀렸음)
    private readonly HashSet<Vector2Int> _skipCells = new HashSet<Vector2Int>();
    public int ValidCellCount => _totalCells;
    public int VisitedCellCount => _visitedCells.Count;
    public int SkippedCellCount => _skipCells.Count;
    private int _totalCells;
    private float _logTimer;

    private void Start()
    {
        DetectRoomBounds();
        CalculateTotalCells();
        _logTimer = logIntervalSeconds;
    }

    private void DetectRoomBounds()
    {
        if (roomSizeOverride.x > 0f && roomSizeOverride.y > 0f) {
            roomSize = roomSizeOverride;
            Debug.Log($"[Coverage] Using manual roomSize: {roomSize}");
            return;
        }

        GameObject floor = FindFloorObject();
        if (floor == null) {
            Debug.LogWarning("[Coverage] Floor not found. Using default roomSize.");
            return;
        }

        Renderer renderer = floor.GetComponent<Renderer>();
        if (renderer == null) {
            Debug.LogWarning($"[Coverage] Floor renderer not found on {floor.name}. Using default roomSize.");
            return;
        }

        roomCenter = new Vector3(renderer.bounds.center.x, 0f, renderer.bounds.center.z);
        roomSize = new Vector2(renderer.bounds.size.x, renderer.bounds.size.z);
        Debug.Log($"[Coverage] Auto-detected floor: center={roomCenter}, size={roomSize}");
    }

    private GameObject FindFloorObject()
    {
        GameObject floor = null;
        if (!string.IsNullOrEmpty(floorTag)) {
            try {
                floor = GameObject.FindGameObjectWithTag(floorTag);
            }
            catch (UnityException) {
                floor = null;
            }
        }

        if (floor == null && !string.IsNullOrEmpty(floorName)) {
            floor = SceneSearchUtils.Find(floorName);
        }

        return floor;
    }

    private void Update()
    {
        if (_validCells.Count == 0) {
            CalculateTotalCells();
        }

        Vector2Int center = WorldToCell(transform.position);
        int radiusCells = Mathf.CeilToInt(markRadius / Mathf.Max(0.01f, cellSize));
        for (int dx = -radiusCells; dx <= radiusCells; dx++) {
            for (int dz = -radiusCells; dz <= radiusCells; dz++) {
                Vector2Int candidate = new Vector2Int(center.x + dx, center.y + dz);
                if (_validCells.Contains(candidate)) {
                    _visitedCells.Add(candidate);
                }
            }
        }

        _logTimer -= Time.deltaTime;
        if (_logTimer <= 0f) {
            LogCoverage();
            _logTimer = logIntervalSeconds;
        }
    }

    private void CalculateTotalCells()
    {
        _validCells.Clear();
        float safeCellSize = Mathf.Max(0.01f, cellSize);
        int cols = Mathf.CeilToInt(roomSize.x / safeCellSize);
        int rows = Mathf.CeilToInt(roomSize.y / safeCellSize);

        for (int c = 0; c < cols; c++) {
            for (int r = 0; r < rows; r++) {
                Vector2Int cell = new Vector2Int(c, r);
                Vector3 worldPosition = CellToWorld(cell);

                if (NavMesh.SamplePosition(worldPosition, out _, safeCellSize, NavMesh.AllAreas)
                    && !IsCellBlockedByObstacle(worldPosition, safeCellSize)) {
                    _validCells.Add(cell);
                }
            }
        }

        _totalCells = _validCells.Count;
        Debug.Log($"[Coverage] Valid cells: {_totalCells} (furniture/wall areas excluded)");
    }

    private Vector2Int WorldToCell(Vector3 worldPosition)
    {
        float safeCellSize = Mathf.Max(0.01f, cellSize);
        float relX = worldPosition.x - (roomCenter.x - roomSize.x * 0.5f);
        float relZ = worldPosition.z - (roomCenter.z - roomSize.y * 0.5f);
        int col = Mathf.FloorToInt(relX / safeCellSize);
        int row = Mathf.FloorToInt(relZ / safeCellSize);
        return new Vector2Int(col, row);
    }

    private Vector3 CellToWorld(Vector2Int cell)
    {
        float safeCellSize = Mathf.Max(0.01f, cellSize);
        float x = roomCenter.x - roomSize.x * 0.5f + (cell.x + 0.5f) * safeCellSize;
        float z = roomCenter.z - roomSize.y * 0.5f + (cell.y + 0.5f) * safeCellSize;
        return new Vector3(x, 0.01f, z);
    }

    private bool IsCellInBounds(Vector2Int cell)
    {
        float safeCellSize = Mathf.Max(0.01f, cellSize);
        int cols = Mathf.CeilToInt(roomSize.x / safeCellSize);
        int rows = Mathf.CeilToInt(roomSize.y / safeCellSize);
        return cell.x >= 0 && cell.x < cols && cell.y >= 0 && cell.y < rows;
    }

    private void LogCoverage()
    {
        float percent = GetCoveragePercent();
        if (verboseLog) Debug.Log($"[Coverage] {_visitedCells.Count}/{_totalCells} cells ({percent:F1}%) explored.");
    }

    /// <summary>경로로 갈 수 없었던 칸: 목적지 후보에서 뺌(방문으로 세지 않음)</summary>
    public void MarkUnreachable(Vector3 worldPosition)
    {
        Vector2Int cell = WorldToCell(worldPosition);
        if (_validCells.Contains(cell)) _skipCells.Add(cell);
    }

    /// <summary>
    /// 도달 가능 칸 다시 계산: 바닥 칸 중 NavMesh 위이고 장애물에 막히지 않으며 from 에서 경로가 완전히 이어지는 칸만 남김
    /// (가구 NavMeshObstacle 구멍이 반영된 뒤 호출). 이미 방문한 칸은 남는 칸만 유지
    /// </summary>
    public int RecomputeReachable(Vector3 from)
    {
        DetectRoomBounds();
        CalculateTotalCells();
        if (!NavMesh.SamplePosition(from, out NavMeshHit start, 1f, NavMesh.AllAreas)) return _totalCells;
        float safeCellSize = Mathf.Max(0.01f, cellSize);
        var path = new NavMeshPath();
        var keep = new List<Vector2Int>();
        foreach (Vector2Int cell in _validCells) {
            if (NavMesh.SamplePosition(CellToWorld(cell), out NavMeshHit hit, safeCellSize, NavMesh.AllAreas)
                && NavMesh.CalculatePath(start.position, hit.position, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete) {
                keep.Add(cell);
            }
        }
        int before = _validCells.Count;
        _validCells.Clear();
        foreach (var c in keep) _validCells.Add(c);
        _visitedCells.IntersectWith(_validCells);
        _skipCells.Clear();
        _totalCells = _validCells.Count;
        Debug.Log($"[Coverage] 도달 가능 칸 {_totalCells}/{before} (경로로 못 가는 칸 제외)");
        return _totalCells;
    }

    // 실제 충돌체와 NavMesh 양쪽을 고려한 배치 전후 비교용 연결 성분.
    public int CountConnectedPlacementCells(Vector3 from, float footprintRadius)
    {
        DetectRoomBounds();
        float size = Mathf.Max(0.01f, cellSize);
        int columns = Mathf.CeilToInt(roomSize.x / size);
        int rows = Mathf.CeilToInt(roomSize.y / size);
        int count = columns * rows;
        var nodes = new Vector3[count];
        var free = new bool[count];
        int start = -1;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var p = CellToWorld(new Vector2Int(i % columns, i / columns));
            if (!NavMesh.SamplePosition(p, out var hit, size * 0.5f, NavMesh.AllAreas) ||
                IsCellBlockedByObstacle(hit.position, Mathf.Max(size, footprintRadius / 0.45f)))
                continue;
            free[i] = true;
            nodes[i] = hit.position;
            float distance = (hit.position - from).sqrMagnitude;
            if (distance < nearest) { nearest = distance; start = i; }
        }
        if (start < 0 || nearest > 1f) return 0;

        var queue = new Queue<int>();
        free[start] = false;
        queue.Enqueue(start);
        int visited = 0;
        void Connect(int i, int next)
        {
            if (!free[next] || NavMesh.Raycast(nodes[i], nodes[next], out _, NavMesh.AllAreas)) return;
            free[next] = false;
            queue.Enqueue(next);
        }
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            visited++;
            int column = i % columns;
            if (column > 0) Connect(i, i - 1);
            if (column + 1 < columns) Connect(i, i + 1);
            if (i >= columns) Connect(i, i - columns);
            if (i + columns < count) Connect(i, i + columns);
        }
        return visited;
    }

    public void ResetCoverage()
    {
        _visitedCells.Clear();
        _skipCells.Clear();
        CalculateTotalCells();
        Debug.Log("[Coverage] Reset.");
    }

    public float GetCoveragePercent()
    {
        if (_totalCells == 0) {
            CalculateTotalCells();
        }

        return _totalCells > 0 ? _visitedCells.Count / (float)_totalCells * 100f : 0f;
    }

    public Vector3? GetNearestUnvisitedCell(Vector3 robotPosition)
    {
        if (_validCells.Count == 0) {
            CalculateTotalCells();
        }

        List<(float distance, Vector3 position)> candidates = new List<(float distance, Vector3 position)>();

        foreach (Vector2Int cell in _validCells) {
            if (_visitedCells.Contains(cell) || _skipCells.Contains(cell)) {
                continue;
            }

            Vector3 worldPosition = CellToWorld(cell);
            float distance = Vector3.Distance(robotPosition, worldPosition);
            candidates.Add((distance, worldPosition));
        }

        candidates.Sort((a, b) => a.distance.CompareTo(b.distance));

        int checkCount = Mathf.Min(10, candidates.Count);
        for (int i = 0; i < checkCount; i++) {
            Vector3 position = candidates[i].position;
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, 1f, NavMesh.AllAreas)) {
                return hit.position;
            }
        }

        return null;
    }

    public void ForceMarkVisited(Vector3 worldPosition)
    {
        Vector2Int cell = WorldToCell(worldPosition);
        _visitedCells.Add(cell);
    }

    private bool IsCellBlockedByObstacle(Vector3 worldPosition, float safeCellSize)
    {
        Collider[] colliders = Physics.OverlapBox(
            worldPosition + Vector3.up * 0.1f,
            new Vector3(safeCellSize * 0.45f, 0.1f, safeCellSize * 0.45f),
            Quaternion.identity,
            ~0,
            QueryTriggerInteraction.Ignore);

        foreach (Collider col in colliders) {
            if (col == null || col.transform == transform || col.transform.IsChildOf(transform)) {
                continue;
            }

            Bounds bounds = col.bounds;
            bool broadAndFlat = bounds.size.x >= roomSize.x * 0.75f
                && bounds.size.z >= roomSize.y * 0.75f
                && bounds.size.y <= 0.2f;

            if (!broadAndFlat) {
                return true;
            }
        }

        return false;
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos) return;

        float safeCellSize = Mathf.Max(0.01f, cellSize);
        int cols = Mathf.CeilToInt(roomSize.x / safeCellSize);
        int rows = Mathf.CeilToInt(roomSize.y / safeCellSize);

        if (Application.isPlaying) {
            foreach (Vector2Int cell in _validCells) {
                bool visited = _visitedCells.Contains(cell);
                Gizmos.color = visited ? exploredColor : unexploredColor;
                Gizmos.DrawCube(CellToWorld(cell), new Vector3(safeCellSize * 0.9f, 0.01f, safeCellSize * 0.9f));
            }
        }
        else {
            Gizmos.color = unexploredColor;
            for (int c = 0; c < cols; c++) {
                for (int r = 0; r < rows; r++) {
                    Gizmos.DrawCube(CellToWorld(new Vector2Int(c, r)), new Vector3(safeCellSize * 0.9f, 0.01f, safeCellSize * 0.9f));
                }
            }
        }
    }
}
