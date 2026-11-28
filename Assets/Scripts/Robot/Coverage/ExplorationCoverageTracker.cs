using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class ExplorationCoverageTracker : MonoBehaviour
{
    [Header("Debug")]
    public bool verboseLog = false;

    [Header("Grid Settings")]
    [Tooltip("배치 연결성 검사(CountConnectedPlacementCells)용 칸 크기 (m). 순회율에는 쓰지 않음 — 바꾸면 시드별 배치가 달라진다")]
    public float cellSize = 0.15f;
    [Tooltip("예전 순회율 칠하기 반경 (m). 쓰지 않음(로봇 몸체 반경으로 바뀜)")]
    [Range(0.1f, 1f)] public float markRadius = 0.35f;

    [Header("Coverage (body footprint)")]
    [Tooltip("순회율 칸 크기 (m)")]
    public float coverageCellSize = 0.05f;
    [Tooltip("몸체 반경 (m). 0 이면 NavMeshAgent.radius")]
    public float bodyRadiusOverride = 0f;
    [Tooltip("한 프레임 이동이 이보다 길면 순간이동으로 보고 선분을 칠하지 않음 (m)")]
    public float teleportDistance = 1f;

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

    // ── 순회율 격자(coverageCellSize) ─────────────────────────────────────
    // 분모(valid): 로봇 몸체가 덮을 수 있는 바닥 칸 = 도달 가능한 NavMesh 위 중심점에서 몸체 반경 이내이고 장애물 아래가 아닌 칸
    // 분자(visited): 프레임 사이 이동 선분(이전 위치→현재 위치)에서 몸체 반경 이내에 중심이 드는 칸
    int _cols, _rows;
    float _cs = 0.05f;
    Vector3 _origin;                 // 격자 (0,0) 칸의 모서리(x,z)
    bool[] _nav = new bool[0];       // 칸 중심이 NavMesh 위(로봇 중심이 설 수 있음)
    bool[] _valid = new bool[0];     // 분모
    bool[] _visited = new bool[0];
    bool[] _skip = new bool[0];      // 경로로 못 간 칸: 목적지 후보에서만 빼고 방문으로 세지 않음
    int _totalCells, _visitedCount, _skipCount;
    bool _hasPrev;
    Vector3 _prevPos;
    float _logTimer;
    readonly Dictionary<Vector3, int> _targetSource = new Dictionary<Vector3, int>();
    // 안 간 칸(분모 안·미방문·미건너뜀) 수를 16×16칸(0.8m) 묶음별로 유지 → 가까운 안 간 칸 찾기에서 먼 묶음을 건너뜀
    const int Block = 16;
    int _bCols, _bRows;
    int[] _blockAvail = new int[0];
    bool Avail(int i) => _valid[i] && !_visited[i] && !_skip[i];
    int BlockOf(int i) => (i / _cols) / Block * _bCols + (i % _cols) / Block;
    void RebuildBlocks()
    {
        _bCols = Mathf.Max(1, (_cols + Block - 1) / Block); _bRows = Mathf.Max(1, (_rows + Block - 1) / Block);
        _blockAvail = new int[_bCols * _bRows];
        for (int i = 0; i < _valid.Length; i++) if (Avail(i)) _blockAvail[BlockOf(i)]++;
    }
    void SetVisited(int i) { if (_visited[i]) return; if (Avail(i)) _blockAvail[BlockOf(i)]--; _visited[i] = true; _visitedCount++; }
    void SetSkip(int i) { if (_skip[i]) return; if (Avail(i)) _blockAvail[BlockOf(i)]--; _skip[i] = true; _skipCount++; }

    public int ValidCellCount => _totalCells;
    public int VisitedCellCount => _visitedCount;
    public int SkippedCellCount => _skipCount;
    public float CoverageCellSize => _cs;
    public float BodyRadius
    {
        get {
            if (bodyRadiusOverride > 0f) return bodyRadiusOverride;
            var agent = GetComponent<NavMeshAgent>();
            return agent != null ? agent.radius : 0.2f;
        }
    }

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
        if (_totalCells == 0) {
            CalculateTotalCells();
        }

        Vector3 pos = transform.position;
        if (!_hasPrev || (pos - _prevPos).sqrMagnitude > teleportDistance * teleportDistance) _prevPos = pos;
        MarkSegment(_prevPos, pos);
        _prevPos = pos;
        _hasPrev = true;

        _logTimer -= Time.deltaTime;
        if (_logTimer <= 0f) {
            LogCoverage();
            _logTimer = logIntervalSeconds;
        }
    }

    // 선분 a→b 에서 몸체 반경 이내에 중심이 드는 칸을 방문으로 칠함
    private void MarkSegment(Vector3 a, Vector3 b)
    {
        if (_valid.Length == 0) return;
        float r = BodyRadius, r2 = r * r;
        Vector2 p0 = new Vector2(a.x, a.z), p1 = new Vector2(b.x, b.z), d = p1 - p0;
        float len2 = d.sqrMagnitude;
        int c0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(p0.x, p1.x) - r - _origin.x) / _cs));
        int c1 = Mathf.Min(_cols - 1, Mathf.FloorToInt((Mathf.Max(p0.x, p1.x) + r - _origin.x) / _cs));
        int r0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(p0.y, p1.y) - r - _origin.z) / _cs));
        int r1 = Mathf.Min(_rows - 1, Mathf.FloorToInt((Mathf.Max(p0.y, p1.y) + r - _origin.z) / _cs));
        for (int row = r0; row <= r1; row++) {
            for (int col = c0; col <= c1; col++) {
                int i = row * _cols + col;
                if (!_valid[i] || _visited[i]) continue;
                Vector2 c = new Vector2(_origin.x + (col + 0.5f) * _cs, _origin.z + (row + 0.5f) * _cs);
                float t = len2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c - p0, d) / len2) : 0f;
                if ((p0 + d * t - c).sqrMagnitude <= r2) SetVisited(i);
            }
        }
    }

    private void SetupGrid()
    {
        _cs = Mathf.Max(0.01f, coverageCellSize);
        _cols = Mathf.CeilToInt(roomSize.x / _cs);
        _rows = Mathf.CeilToInt(roomSize.y / _cs);
        _origin = new Vector3(roomCenter.x - roomSize.x * 0.5f, 0f, roomCenter.z - roomSize.y * 0.5f);
        int n = _cols * _rows;
        if (_nav.Length != n) { _nav = new bool[n]; _valid = new bool[n]; _visited = new bool[n]; _skip = new bool[n]; }
        else { System.Array.Clear(_nav, 0, n); System.Array.Clear(_valid, 0, n); System.Array.Clear(_visited, 0, n); System.Array.Clear(_skip, 0, n); }
        _totalCells = _visitedCount = _skipCount = 0;
        _hasPrev = false;
        _targetSource.Clear();
    }

    private Vector3 CoverageCellCenter(int i) =>
        new Vector3(_origin.x + (i % _cols + 0.5f) * _cs, 0.01f, _origin.z + (i / _cols + 0.5f) * _cs);

    private int CoverageCellIndex(Vector3 world)
    {
        int col = Mathf.FloorToInt((world.x - _origin.x) / _cs), row = Mathf.FloorToInt((world.z - _origin.z) / _cs);
        return col < 0 || row < 0 || col >= _cols || row >= _rows ? -1 : row * _cols + col;
    }

    // NavMesh 삼각형을 격자에 래스터화해 중심이 NavMesh 위인 칸을 찾음(바닥 높이 ±0.3m 삼각형만)
    private void RasterizeNavMesh()
    {
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        if (tri.vertices == null || tri.vertices.Length == 0) return;
        float floorY = transform.position.y;
        if (NavMesh.SamplePosition(new Vector3(roomCenter.x, transform.position.y, roomCenter.z), out NavMeshHit fh, 3f, NavMesh.AllAreas)) floorY = fh.position.y;
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit rh, 0.5f, NavMesh.AllAreas)) floorY = rh.position.y;
        var v = tri.vertices; var idx = tri.indices;
        for (int k = 0; k + 2 < idx.Length; k += 3) {
            Vector3 a = v[idx[k]], b = v[idx[k + 1]], c = v[idx[k + 2]];
            if (Mathf.Abs(a.y - floorY) > 0.3f || Mathf.Abs(b.y - floorY) > 0.3f || Mathf.Abs(c.y - floorY) > 0.3f) continue;
            int c0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - _origin.x) / _cs));
            int c1 = Mathf.Min(_cols - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - _origin.x) / _cs));
            int r0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - _origin.z) / _cs));
            int r1 = Mathf.Min(_rows - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - _origin.z) / _cs));
            for (int row = r0; row <= r1; row++) {
                float z = _origin.z + (row + 0.5f) * _cs;
                for (int col = c0; col <= c1; col++) {
                    float x = _origin.x + (col + 0.5f) * _cs;
                    if (InTriangle(x, z, a, b, c)) _nav[row * _cols + col] = true;
                }
            }
        }
    }

    private static bool InTriangle(float px, float pz, Vector3 a, Vector3 b, Vector3 c)
    {
        float d1 = (px - b.x) * (a.z - b.z) - (a.x - b.x) * (pz - b.z);
        float d2 = (px - c.x) * (b.z - c.z) - (b.x - c.x) * (pz - c.z);
        float d3 = (px - a.x) * (c.z - a.z) - (c.x - a.x) * (pz - a.z);
        bool neg = d1 < 0f || d2 < 0f || d3 < 0f, pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }

    // 중심 칸 집합(nav)에서 몸체 반경 원을 찍어 분모를 만들고 장애물 아래 칸을 뺌
    private void BuildValidFromNav()
    {
        float r = BodyRadius;
        int rc = Mathf.CeilToInt(r / _cs);
        float r2 = r * r;
        var offsets = new List<Vector2Int>();
        for (int dz = -rc; dz <= rc; dz++)
            for (int dx = -rc; dx <= rc; dx++)
                if ((dx * dx + dz * dz) * _cs * _cs <= r2) offsets.Add(new Vector2Int(dx, dz));
        for (int i = 0; i < _nav.Length; i++) {
            if (!_nav[i]) continue;
            int col = i % _cols, row = i / _cols;
            foreach (var o in offsets) {
                int cc = col + o.x, rr = row + o.y;
                if (cc < 0 || rr < 0 || cc >= _cols || rr >= _rows) continue;
                _valid[rr * _cols + cc] = true;
            }
        }
        _totalCells = 0;
        for (int i = 0; i < _valid.Length; i++) {
            if (!_valid[i]) continue;
            if (IsCellBlockedByObstacle(CoverageCellCenter(i), _cs)) { _valid[i] = false; continue; }
            _totalCells++;
        }
        RebuildBlocks();
    }

    private void CalculateTotalCells()
    {
        SetupGrid();
        RasterizeNavMesh();
        BuildValidFromNav();
        Debug.Log($"[Coverage] Valid cells: {_totalCells} ({_cs:F2}m, body r={BodyRadius:F2}m; furniture/wall areas excluded)");
    }

    // 배치 검사용 (cellSize 격자)
    private Vector3 CellToWorld(Vector2Int cell)
    {
        float safeCellSize = Mathf.Max(0.01f, cellSize);
        float x = roomCenter.x - roomSize.x * 0.5f + (cell.x + 0.5f) * safeCellSize;
        float z = roomCenter.z - roomSize.y * 0.5f + (cell.y + 0.5f) * safeCellSize;
        return new Vector3(x, 0.01f, z);
    }

    private void LogCoverage()
    {
        float percent = GetCoveragePercent();
        if (verboseLog) Debug.Log($"[Coverage] {_visitedCount}/{_totalCells} cells ({percent:F1}%) explored.");
    }

    static Vector3 RoundKey(Vector3 p) => new Vector3(Mathf.Round(p.x * 100f), Mathf.Round(p.y * 100f), Mathf.Round(p.z * 100f));

    /// <summary>경로로 갈 수 없었던 목적지: 그 점의 칸과, 그 점을 목적지로 낸 칸을 목적지 후보에서 뺌(방문으로 세지 않음)</summary>
    public void MarkUnreachable(Vector3 worldPosition)
    {
        int i = CoverageCellIndex(worldPosition);
        if (i >= 0 && _valid[i]) SetSkip(i);
        if (_targetSource.TryGetValue(RoundKey(worldPosition), out int src) && _valid[src]) SetSkip(src);
    }

    /// <summary>
    /// 도달 가능 칸 다시 계산: from 에서 NavMesh 로 이어진 중심 칸만 남기고(8방향 연결) 그 몸체 반경 칸을 분모로 함
    /// (가구 NavMeshObstacle 구멍이 반영된 뒤 호출). 방문 기록은 지움
    /// </summary>
    public int RecomputeReachable(Vector3 from)
    {
        DetectRoomBounds();
        SetupGrid();
        RasterizeNavMesh();
        int before = 0;
        foreach (bool b in _nav) if (b) before++;
        if (NavMesh.SamplePosition(from, out NavMeshHit start, 1f, NavMesh.AllAreas)) {
            int s = CoverageCellIndex(start.position);
            if (s < 0 || !_nav[s]) {
                // 시작점 칸 중심이 NavMesh 밖이면 가장 가까운 중심 칸
                float best = float.MaxValue; int bi = -1;
                for (int i = 0; i < _nav.Length; i++) {
                    if (!_nav[i]) continue;
                    float dd = (CoverageCellCenter(i) - start.position).sqrMagnitude;
                    if (dd < best) { best = dd; bi = i; }
                }
                s = bi;
            }
            if (s >= 0) {
                var reach = new bool[_nav.Length];
                var q = new Queue<int>();
                reach[s] = true; q.Enqueue(s);
                while (q.Count > 0) {
                    int i = q.Dequeue();
                    int col = i % _cols, row = i / _cols;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++) {
                            int cc = col + dx, rr = row + dz;
                            if ((dx == 0 && dz == 0) || cc < 0 || rr < 0 || cc >= _cols || rr >= _rows) continue;
                            int j = rr * _cols + cc;
                            if (!_nav[j] || reach[j]) continue;
                            reach[j] = true; q.Enqueue(j);
                        }
                }
                _nav = reach;
            }
        }
        BuildValidFromNav();
        Debug.Log($"[Coverage] 도달 가능 칸 {_totalCells} (중심 칸 {before} 중 연결된 것의 몸체 반경, {_cs:F2}m 칸)");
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
        CalculateTotalCells();
        Debug.Log("[Coverage] Reset.");
    }

    public float GetCoveragePercent()
    {
        if (_totalCells == 0) {
            CalculateTotalCells();
        }

        return _totalCells > 0 ? _visitedCount / (float)_totalCells * 100f : 0f;
    }

    /// <summary>
    /// 가까운 안 간 칸 최대 10개(거리, 같으면 칸 번호 순). 전체 칸을 도는 대신 안 간 칸이 있는 묶음만 가까운 순으로 보고,
    /// 묶음까지의 최소 거리가 10번째 후보보다 멀면 멈춘다 — 결과는 전체 순회와 같다.
    /// </summary>
    public List<int> NearestUnvisitedCandidates(Vector3 robotPosition)
    {
        const int K = 10;
        var best = new List<(float d, int i)>(K + 1);
        if (_blockAvail.Length == 0) return new List<int>();
        Vector3 rp = new Vector3(robotPosition.x, 0.01f, robotPosition.z);
        var blocks = new List<(float lb, int b)>();
        for (int bi = 0; bi < _blockAvail.Length; bi++)
        {
            if (_blockAvail[bi] <= 0) continue;
            int bc = bi % _bCols, br = bi / _bCols;
            float x0 = _origin.x + (bc * Block + 0.5f) * _cs, x1 = _origin.x + (Mathf.Min(_cols, (bc + 1) * Block) - 0.5f) * _cs;
            float z0 = _origin.z + (br * Block + 0.5f) * _cs, z1 = _origin.z + (Mathf.Min(_rows, (br + 1) * Block) - 0.5f) * _cs;
            float dx = Mathf.Max(0f, Mathf.Max(x0 - rp.x, rp.x - x1)), dz = Mathf.Max(0f, Mathf.Max(z0 - rp.z, rp.z - z1));
            blocks.Add((dx * dx + dz * dz, bi));
        }
        blocks.Sort((p, q) => p.lb != q.lb ? p.lb.CompareTo(q.lb) : p.b.CompareTo(q.b));
        foreach (var (lb, bi) in blocks)
        {
            // 경계 오차를 감안해 살짝 여유를 둠(같은 거리 후보를 놓치지 않게)
            if (best.Count == K && lb > best[K - 1].d * 1.0001f + 1e-6f) break;
            int bc = bi % _bCols, br = bi / _bCols;
            int cEnd = Mathf.Min(_cols, (bc + 1) * Block), rEnd = Mathf.Min(_rows, (br + 1) * Block);
            for (int row = br * Block; row < rEnd; row++)
                for (int col = bc * Block; col < cEnd; col++)
                {
                    int i = row * _cols + col;
                    if (!Avail(i)) continue;
                    float d = (CoverageCellCenter(i) - rp).sqrMagnitude;
                    if (best.Count == K && (d > best[K - 1].d || (d == best[K - 1].d && i > best[K - 1].i))) continue;
                    int at = best.Count;
                    while (at > 0 && (best[at - 1].d > d || (best[at - 1].d == d && best[at - 1].i > i))) at--;
                    best.Insert(at, (d, i));
                    if (best.Count > K) best.RemoveAt(K);
                }
        }
        var res = new List<int>(best.Count);
        foreach (var x in best) res.Add(x.i);
        return res;
    }

    public Vector3? GetNearestUnvisitedCell(Vector3 robotPosition)
    {
        if (_totalCells == 0) {
            CalculateTotalCells();
        }

        foreach (int i in NearestUnvisitedCandidates(robotPosition)) {
            if (!NavMesh.SamplePosition(CoverageCellCenter(i), out NavMeshHit hit, 1f, NavMesh.AllAreas)) continue;
            // 이미 그 목적지에 와 있는데도 칸이 안 칠해졌으면 몸체로 덮을 수 없는 칸으로 보고 뺌(같은 칸을 계속 고르는 것을 막음)
            Vector2 flat = new Vector2(robotPosition.x - hit.position.x, robotPosition.z - hit.position.z);
            if (flat.magnitude <= 0.12f) { SetSkip(i); continue; }
            _targetSource[RoundKey(hit.position)] = i;
            return hit.position;
        }

        return null;
    }

    public void ForceMarkVisited(Vector3 worldPosition)
    {
        int i = CoverageCellIndex(worldPosition);
        if (i >= 0 && _valid[i]) SetVisited(i);
    }

    /// <summary>디버그·캡처용: 0 = 분모 밖, 1 = 안 간 칸, 2 = 방문 칸, 3 = 건너뛴 칸</summary>
    public byte[] GetCoverageGrid(out int cols, out int rows, out float size, out Vector3 origin)
    {
        cols = _cols; rows = _rows; size = _cs; origin = _origin;
        var g = new byte[_valid.Length];
        for (int i = 0; i < g.Length; i++) g[i] = (byte)(!_valid[i] ? 0 : _visited[i] ? 2 : _skip[i] ? 3 : 1);
        return g;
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
        if (!showGizmos || !Application.isPlaying || _valid.Length == 0) return;
        for (int i = 0; i < _valid.Length; i++) {
            if (!_valid[i]) continue;
            Gizmos.color = _visited[i] ? exploredColor : unexploredColor;
            Gizmos.DrawCube(CoverageCellCenter(i), new Vector3(_cs * 0.9f, 0.01f, _cs * 0.9f));
        }
    }
}
