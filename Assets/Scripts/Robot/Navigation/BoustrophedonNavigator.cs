using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 중앙에서 바깥으로 나선형으로 확장하며 방을 커버하는 내비게이터.
/// 웨이포인트를 그리드 셀로 생성한 뒤 중심 거리 기준으로 정렬해
/// NavMeshAgent가 자연스러운 나선 궤적을 따르도록 합니다.
/// </summary>
public class BoustrophedonNavigator : MonoBehaviour
{
    [Header("Debug Visualization")]
    [SerializeField] private bool showGizmos = false;

    [SerializeField] private float rowSpacing = 0.5f;
    [SerializeField] private float marginFromWall = 0.3f;

    // legacy field — not used in spiral mode, kept for inspector compatibility
    [SerializeField] private bool enableWallFollowFirst = false;

    private Vector3 _roomCenter;
    private Vector2 _roomSize;
    private Vector3 _spiralOrigin;   // 나선 시작점 (로봇 초기 위치)

    // Spiral waypoints: flat list sorted from spiral origin outward
    private List<Vector3> _waypoints = new List<Vector3>();
    private int _currentIndex;
    private bool _planComplete;

    public bool IsPlanComplete => _planComplete;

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

        _currentIndex++;
        if (_currentIndex >= _waypoints.Count)
            _planComplete = true;
    }

    // ── Waypoint Generation ───────────────────────────────────────────────────

    private void BuildWaypoints()
    {
        _waypoints.Clear();

        float safeSpacing = Mathf.Max(0.05f, rowSpacing);
        float safeMargin  = Mathf.Max(0f, marginFromWall);
        float usableW     = _roomSize.x - safeMargin * 2f;
        float usableD     = _roomSize.y - safeMargin * 2f;

        if (usableW <= 0f || usableD <= 0f) return;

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

        foreach (var (col, row, _, _) in cells)
        {
            float x = minX + col * safeSpacing;
            float z = minZ + row * safeSpacing;
            Vector3 world = new Vector3(x, _roomCenter.y, z);
            _waypoints.Add(SampleValidNavMeshPoint(world));
        }
    }

    // ── NavMesh Sampling ──────────────────────────────────────────────────────

    private Vector3 SampleValidNavMeshPoint(Vector3 target)
    {
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 1.0f, NavMesh.AllAreas))
            return hit.position;

        for (float radius = 0.5f; radius <= 4.0f; radius += 0.5f)
        {
            for (int i = 0; i < 12; i++)
            {
                float   angle     = i * 30f;
                Vector3 candidate = target + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
                if (NavMesh.SamplePosition(candidate, out hit, 1.0f, NavMesh.AllAreas))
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

        if (floor == null) floor = GameObject.Find("Plane");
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
