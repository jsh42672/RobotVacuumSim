using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

public enum RobotCoveragePattern
{
    Spiral,
    WallZigzag
}

/// <summary>
/// 중앙에서 바깥으로 나선형으로 확장하며 방을 커버하는 내비게이터.
/// 웨이포인트를 그리드 셀로 생성한 뒤 중심 거리 기준으로 정렬해
/// NavMeshAgent가 자연스러운 나선 궤적을 따르도록 합니다.
/// </summary>
public class BoustrophedonNavigator : MonoBehaviour
{
    [Header("Debug Visualization")]
    [SerializeField] private bool showGizmos = false;

    [Header("Coverage Pattern")]
    [SerializeField] private RobotCoveragePattern coveragePattern = RobotCoveragePattern.Spiral;
    [SerializeField] private float rowSpacing = 0.35f;
    [SerializeField] private float marginFromWall = 0.3f;
    [SerializeField] private bool zigzagSweepAlongLongerAxis = true;

    // legacy field — not used in spiral mode, kept for inspector compatibility
#pragma warning disable CS0414
    [SerializeField] private bool enableWallFollowFirst = false;
#pragma warning restore CS0414

    private Vector3 _roomCenter;
    private Vector2 _roomSize;
    private Vector3 _spiralOrigin;   // 나선 시작점 (로봇 초기 위치)

    // Spiral waypoints: flat list sorted from spiral origin outward
    private List<Vector3> _waypoints = new List<Vector3>();
    private List<int> _waypointRows = new List<int>();
    private int _currentIndex;
    private bool _planComplete;

    public bool IsPlanComplete => _planComplete;
    public RobotCoveragePattern CoveragePattern
    {
        get => coveragePattern;
        set => coveragePattern = value;
    }

    /// <summary>
    /// 현재 빌드된 웨이포인트 목록을 반환합니다. (읽기 전용)
    /// Initialize() 호출 전에는 빈 목록을 반환합니다.
    /// </summary>
    public IReadOnlyList<Vector3> GetWaypoints() => _waypoints;

    /// <summary>경로 행 간격 (LiquidManager가 독립적으로 격자 생성할 때 참조)</summary>
    public float RowSpacing    => rowSpacing;
    public float MarginFromWall => marginFromWall;

    // ── Public API ────────────────────────────────────────────────────────────

    public void Initialize(Vector3 roomCenter, Vector2 roomSize)
    {
        _roomCenter   = roomCenter;
        _roomSize     = roomSize;
        _spiralOrigin = transform.position;   // 로봇 현재 위치를 나선 기준점으로 사용
        BuildWaypoints();

        _currentIndex = 0;
        _planComplete = _waypoints.Count == 0;
    }

    public Vector3 GetCurrentWaypoint()
    {
        if (_planComplete || _currentIndex >= _waypoints.Count)
            return transform.position;

        return _waypoints[_currentIndex];
    }

    public Vector3 AdvanceAndGetWaypoint()
    {
        if (_planComplete)
            return transform.position;

        _currentIndex++;

        if (_currentIndex >= _waypoints.Count)
        {
            _planComplete = true;
            return transform.position;
        }

        return GetCurrentWaypoint();
    }

    /// <summary>현재 웨이포인트를 건너뛰고 다음으로 이동합니다.</summary>
    public void SkipCurrentRow()
    {
        if (_planComplete) return;

        if (coveragePattern == RobotCoveragePattern.WallZigzag
            && _waypointRows != null
            && _currentIndex >= 0
            && _currentIndex < _waypointRows.Count)
        {
            int row = _waypointRows[_currentIndex];
            while (_currentIndex < _waypoints.Count && _waypointRows[_currentIndex] == row)
                _currentIndex++;

            if (_currentIndex >= _waypoints.Count)
                _planComplete = true;
            return;
        }

        _currentIndex++;
        if (_currentIndex >= _waypoints.Count)
            _planComplete = true;
    }

    // ── Waypoint Generation ───────────────────────────────────────────────────

    private void BuildWaypoints()
    {
        _waypoints.Clear();
        _waypointRows.Clear();

        float safeSpacing = Mathf.Max(0.05f, rowSpacing);
        float safeMargin  = ResolveEffectiveWallMargin();
        float usableW     = _roomSize.x - safeMargin * 2f;
        float usableD     = _roomSize.y - safeMargin * 2f;

        if (usableW <= 0f || usableD <= 0f) return;

        if (coveragePattern == RobotCoveragePattern.WallZigzag)
        {
            BuildWallZigzagWaypoints(safeSpacing, safeMargin, usableW, usableD);
            return;
        }

        float minX = _roomCenter.x - _roomSize.x * 0.5f + safeMargin;
        float minZ = _roomCenter.z - _roomSize.y * 0.5f + safeMargin;

        int cols = Mathf.Max(1, Mathf.RoundToInt(usableW / safeSpacing) + 1);
        int rows = Mathf.Max(1, Mathf.RoundToInt(usableD / safeSpacing) + 1);

        // _spiralOrigin을 그리드 좌표로 변환 (나선 기준점)
        float originCol = (_spiralOrigin.x - minX) / safeSpacing;
        float originRow = (_spiralOrigin.z - minZ) / safeSpacing;

        // 각 셀의 거리(링)와 각도를 로봇 초기 위치 기준으로 계산
        var cells = new List<(int col, int row, int ring, float angle)>(cols * rows);
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                float dx   = c - originCol;
                float dz   = r - originRow;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                int   ring = Mathf.RoundToInt(dist);  // 링 번호 = 반올림된 거리

                // 각도: -180~180 → 0~360
                float angle = Mathf.Atan2(dz, dx) * Mathf.Rad2Deg;
                if (angle < 0f) angle += 360f;

                cells.Add((c, r, ring, angle));
            }
        }

        // 링 순 정렬, 같은 링 내에서는 각도 순 (짝수 링=시계방향, 홀수 링=반시계 → 부드러운 나선)
        cells.Sort((a, b) =>
        {
            int cmp = a.ring.CompareTo(b.ring);
            if (cmp != 0) return cmp;
            return (a.ring % 2 == 0)
                ? a.angle.CompareTo(b.angle)   // 시계방향
                : b.angle.CompareTo(a.angle);  // 반시계방향
        });

        foreach (var (col, row, ring, _) in cells)
        {
            float x = minX + col * safeSpacing;
            float z = minZ + row * safeSpacing;
            Vector3 world = new Vector3(x, _roomCenter.y, z);
            _waypoints.Add(SampleValidNavMeshPoint(world));
            _waypointRows.Add(ring);
        }
    }

    private float ResolveEffectiveWallMargin()
    {
        float configuredMargin = Mathf.Max(0f, marginFromWall);
        NavMeshAgent navAgent = GetComponent<NavMeshAgent>();
        if (navAgent == null)
            return configuredMargin;

        float agentSafeMargin = Mathf.Max(0.02f, navAgent.radius + 0.01f);
        if (configuredMargin <= 0f)
            return agentSafeMargin;

        return Mathf.Min(configuredMargin, agentSafeMargin);
    }

    private void BuildWallZigzagWaypoints(float safeSpacing, float safeMargin, float usableW, float usableD)
    {
        bool sweepAlongX = !zigzagSweepAlongLongerAxis || usableW >= usableD;
        float boundaryProbe = ResolveBoundaryProbeDistance();
        float laneBoundaryProbe = ResolveLaneBoundaryProbeDistance(safeSpacing, safeMargin);

        // ── 방 전체 경계 ──────────────────────────────────────────────────────
        float fullMinX = _roomCenter.x - _roomSize.x * 0.5f;
        float fullMaxX = _roomCenter.x + _roomSize.x * 0.5f;
        float fullMinZ = _roomCenter.z - _roomSize.y * 0.5f;
        float fullMaxZ = _roomCenter.z + _roomSize.y * 0.5f;

        // 스윕 방향 끝점: 벽 경계까지 최대한 접근
        //   → NavMesh Agent 반경만큼만 자동 제한되므로 별도 margin 불필요
        // 레인 방향:  safeMargin 적용 (첫·마지막 레인이 벽에서 margin만큼 안쪽)
        float sweepA, sweepB, laneMin, laneMax;
        if (sweepAlongX)
        {
            sweepA  = fullMinX;                    // 스윕: 좌 벽
            sweepB  = fullMaxX;                    // 스윕: 우 벽
            laneMin = fullMinZ + safeMargin;       // 레인: 하단 여백
            laneMax = fullMaxZ - safeMargin;       // 레인: 상단 여백
        }
        else
        {
            sweepA  = fullMinZ;                    // 스윕: 하 벽
            sweepB  = fullMaxZ;                    // 스윕: 상 벽
            laneMin = fullMinX + safeMargin;       // 레인: 좌 여백
            laneMax = fullMaxX - safeMargin;       // 레인: 우 여백
        }

        if (sweepAlongX)
        {
            sweepA = fullMinX - boundaryProbe;
            sweepB = fullMaxX + boundaryProbe;
            laneMin = fullMinZ - laneBoundaryProbe;
            laneMax = fullMaxZ + laneBoundaryProbe;
        }
        else
        {
            sweepA = fullMinZ - boundaryProbe;
            sweepB = fullMaxZ + boundaryProbe;
            laneMin = fullMinX - laneBoundaryProbe;
            laneMax = fullMaxX + laneBoundaryProbe;
        }

        float laneLength = laneMax - laneMin;
        if (laneLength <= 0f) return;

        // FloorToInt + 1: lane 0 = laneMin, lane n-1 = laneMax를 보장
        int lanes = Mathf.Max(1, Mathf.FloorToInt(laneLength / safeSpacing) + 1);

        // 시작 레인: 로봇 현재 위치에서 가장 가까운 레인
        float robotLaneCoord = sweepAlongX ? _spiralOrigin.z : _spiralOrigin.x;
        int startLane = Mathf.Clamp(
            Mathf.RoundToInt((robotLaneCoord - laneMin) / safeSpacing),
            0, lanes - 1);

        List<int> orderedLanes = BuildLaneOrder(startLane, lanes);

        // 로봇이 스윕A(한쪽 벽)에 더 가까운지 판단 → 첫 레인 진입 방향 결정
        float robotSweepCoord = sweepAlongX ? _spiralOrigin.x : _spiralOrigin.z;
        bool enterFromA = Mathf.Abs(robotSweepCoord - sweepA)
                       <= Mathf.Abs(robotSweepCoord - sweepB);

        for (int i = 0; i < orderedLanes.Count; i++)
        {
            int lane = orderedLanes[i];
            float t = lanes <= 1 ? 0f : (float)lane / (lanes - 1);
            float laneCoord = Mathf.Lerp(laneMin, laneMax, t);
            bool aToB = (i % 2 == 0) == enterFromA;

            Vector3 first, second;
            if (sweepAlongX)
            {
                first  = new Vector3(aToB ? sweepA : sweepB, _roomCenter.y, laneCoord);
                second = new Vector3(aToB ? sweepB : sweepA, _roomCenter.y, laneCoord);
            }
            else
            {
                first  = new Vector3(laneCoord, _roomCenter.y, aToB ? sweepA : sweepB);
                second = new Vector3(laneCoord, _roomCenter.y, aToB ? sweepB : sweepA);
            }

            AddSampledWaypoint(first, lane);
            AddSampledWaypoint(second, lane);
        }
    }

    private float ResolveBoundaryProbeDistance()
    {
        NavMeshAgent navAgent = GetComponent<NavMeshAgent>();
        if (navAgent == null)
            return 0.25f;

        return Mathf.Max(0.25f, navAgent.radius * 1.75f);
    }

    private float ResolveLaneBoundaryProbeDistance(float safeSpacing, float safeMargin)
    {
        float spacingProbe = Mathf.Max(0.04f, safeSpacing * 0.35f);
        float marginProbe = Mathf.Max(0.04f, safeMargin * 0.5f);
        return Mathf.Max(spacingProbe, marginProbe);
    }

    private List<int> BuildLaneOrder(int startLane, int laneCount)
    {
        // 시작 레인에서 가까운 쪽 끝→먼 쪽 끝으로 순서 생성
        // 예) startLane=3, laneCount=7 → [3,2,1,0, 4,5,6]
        List<int> order = new List<int>(laneCount);
        int distanceToMin = startLane;
        int distanceToMax = laneCount - 1 - startLane;
        int direction = distanceToMin <= distanceToMax ? -1 : 1;  // 짧은 쪽 먼저

        for (int lane = startLane; lane >= 0 && lane < laneCount; lane += direction)
            order.Add(lane);

        int restartLane = startLane - direction;
        for (int lane = restartLane; lane >= 0 && lane < laneCount; lane -= direction)
            order.Add(lane);

        return order;
    }

    private void AddSampledWaypoint(Vector3 target, int row)
    {
        Vector3 sampled = SampleValidNavMeshPoint(target);
        if (_waypoints.Count > 0 && Vector3.Distance(_waypoints[_waypoints.Count - 1], sampled) < 0.05f)
            return;

        _waypoints.Add(sampled);
        _waypointRows.Add(row);
    }

    // ── NavMesh Sampling ──────────────────────────────────────────────────────

    private Vector3 SampleValidNavMeshPoint(Vector3 target)
    {
        // 작은 반경으로 먼저 시도: 벽 끝점이 NavMesh 경계에서 크게 끌리지 않도록
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 0.3f, NavMesh.AllAreas))
            return hit.position;

        // 조금 넓게
        if (NavMesh.SamplePosition(target, out hit, 1.0f, NavMesh.AllAreas))
            return hit.position;

        // 주변 12방향으로 확장 탐색
        for (float radius = 0.5f; radius <= 4.0f; radius += 0.5f)
        {
            for (int i = 0; i < 12; i++)
            {
                float   angle     = i * 30f;
                Vector3 candidate = target + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
                if (NavMesh.SamplePosition(candidate, out hit, 0.5f, NavMesh.AllAreas))
                    return hit.position;
            }
        }

        return target;
    }

    // ── Floor Bounds Helper (Gizmos용) ────────────────────────────────────────

    private bool TryGetFloorBounds(out Vector3 center, out Vector2 size)
    {
        center = Vector3.zero;
        size   = Vector2.zero;

        GameObject floor = null;
        try   { floor = GameObject.FindGameObjectWithTag("Floor"); }
        catch (UnityEngine.UnityException) { floor = null; }

        if (floor == null) floor = SceneSearchUtils.Find("Plane");
        if (floor == null) return false;

        Renderer renderer = floor.GetComponent<Renderer>();
        if (renderer == null) return false;

        center = new Vector3(renderer.bounds.center.x, 0f, renderer.bounds.center.z);
        size   = new Vector2(renderer.bounds.size.x, renderer.bounds.size.z);
        return true;
    }

    // ── Validation & Gizmos ───────────────────────────────────────────────────

    private void OnValidate()
    {
        rowSpacing     = Mathf.Max(0.05f, rowSpacing);
        marginFromWall = Mathf.Max(0f, marginFromWall);
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos) return;

        if ((_waypoints == null || _waypoints.Count == 0) &&
            TryGetFloorBounds(out Vector3 center, out Vector2 size))
        {
            _roomCenter   = center;
            _roomSize     = size;
            _spiralOrigin = transform.position;   // 에디터 미리보기: 오브젝트 현재 위치 기준
            BuildWaypoints();
        }

        if (_waypoints == null) return;

        for (int i = 0; i < _waypoints.Count; i++)
        {
            if (i < _currentIndex)
                Gizmos.color = Color.gray;
            else if (i == _currentIndex)
                Gizmos.color = Color.yellow;
            else
                Gizmos.color = Color.cyan;

            Vector3 pt = _waypoints[i] + Vector3.up * 0.03f;
            Gizmos.DrawSphere(pt, 0.04f);

            if (i + 1 < _waypoints.Count)
                Gizmos.DrawLine(pt, _waypoints[i + 1] + Vector3.up * 0.03f);
        }
    }
}
