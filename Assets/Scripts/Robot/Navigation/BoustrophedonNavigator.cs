using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class BoustrophedonNavigator : MonoBehaviour
{
    [Header("Debug Visualization")]
    [SerializeField] private bool showGizmos = false;

    [SerializeField] private float rowSpacing = 0.5f;
    [SerializeField] private float marginFromWall = 0.3f;
    [SerializeField] private bool enableWallFollowFirst = false;

    private Vector3 _roomCenter;
    private Vector2 _roomSize;
    private List<Vector3[]> _rows = new List<Vector3[]>();
    private int _currentRowIndex;
    private bool _goingRight = true;
    private bool _planComplete;

    public bool IsPlanComplete => _planComplete;

    public void Initialize(Vector3 roomCenter, Vector2 roomSize)
    {
        _roomCenter = roomCenter;
        _roomSize = roomSize;
        BuildRows();

        _currentRowIndex = 0;
        _goingRight = !enableWallFollowFirst || transform.position.x <= _roomCenter.x;
        _planComplete = _rows.Count == 0;
    }

    public Vector3 GetCurrentWaypoint()
    {
        if (_planComplete) {
            return transform.position;
        }

        if (_currentRowIndex >= _rows.Count) {
            _planComplete = true;
            return transform.position;
        }

        Vector3[] row = _rows[_currentRowIndex];
        return _goingRight ? row[1] : row[0];
    }

    public Vector3 AdvanceAndGetWaypoint()
    {
        if (_planComplete) {
            return transform.position;
        }

        _currentRowIndex++;
        _goingRight = !_goingRight;
        if (_currentRowIndex >= _rows.Count) {
            _planComplete = true;
            return transform.position;
        }

        return GetCurrentWaypoint();
    }

    [System.Obsolete("Use GetCurrentWaypoint() for the active row or AdvanceAndGetWaypoint() when a row is completed.")]
    public Vector3 GetNextWaypoint()
    {
        return AdvanceAndGetWaypoint();
    }

    public void SkipCurrentRow()
    {
        if (_planComplete) {
            return;
        }

        _currentRowIndex++;
        _goingRight = !_goingRight;

        if (_currentRowIndex >= _rows.Count) {
            _planComplete = true;
        }
    }

    private void BuildRows()
    {
        _rows.Clear();

        float safeSpacing = Mathf.Max(0.05f, rowSpacing);
        float safeMargin = Mathf.Max(0f, marginFromWall);
        float usableWidth = Mathf.Max(0f, _roomSize.x - safeMargin * 2f);
        float usableDepth = Mathf.Max(0f, _roomSize.y - safeMargin * 2f);
        if (usableWidth <= 0f || usableDepth <= 0f) {
            return;
        }

        float minX = _roomCenter.x - _roomSize.x * 0.5f + safeMargin;
        float maxX = _roomCenter.x + _roomSize.x * 0.5f - safeMargin;
        float minZ = _roomCenter.z - _roomSize.y * 0.5f + safeMargin;
        float maxZ = _roomCenter.z + _roomSize.y * 0.5f - safeMargin;
        int rowCount = Mathf.Max(1, Mathf.FloorToInt(usableDepth / safeSpacing) + 1);

        for (int i = 0; i < rowCount; i++) {
            float z = Mathf.Min(minZ + i * safeSpacing, maxZ);
            Vector3 start = SampleValidNavMeshPoint(new Vector3(minX, _roomCenter.y, z));
            Vector3 end = SampleValidNavMeshPoint(new Vector3(maxX, _roomCenter.y, z));
            _rows.Add(new[] { start, end });
        }
    }

    private Vector3 SampleValidNavMeshPoint(Vector3 target)
    {
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 1.0f, NavMesh.AllAreas)) {
            return hit.position;
        }

        for (float radius = 0.5f; radius <= 4.0f; radius += 0.5f) {
            for (int i = 0; i < 12; i++) {
                float angle = i * 30f;
                Vector3 offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
                Vector3 candidate = target + offset;
                if (NavMesh.SamplePosition(candidate, out hit, 1.0f, NavMesh.AllAreas)) {
                    return hit.position;
                }
            }
        }

        return target;
    }

    private bool TryGetFloorBounds(out Vector3 center, out Vector2 size)
    {
        center = Vector3.zero;
        size = Vector2.zero;

        GameObject floor = null;
        try {
            floor = GameObject.FindGameObjectWithTag("Floor");
        }
        catch (UnityException) {
            floor = null;
        }

        if (floor == null) {
            floor = GameObject.Find("Plane");
        }

        if (floor == null) {
            return false;
        }

        Renderer renderer = floor.GetComponent<Renderer>();
        if (renderer == null) {
            return false;
        }

        center = new Vector3(renderer.bounds.center.x, 0f, renderer.bounds.center.z);
        size = new Vector2(renderer.bounds.size.x, renderer.bounds.size.z);
        return true;
    }

    private void OnValidate()
    {
        rowSpacing = Mathf.Max(0.05f, rowSpacing);
        marginFromWall = Mathf.Max(0f, marginFromWall);
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos) {
            return;
        }

        if ((_rows == null || _rows.Count == 0) && TryGetFloorBounds(out Vector3 center, out Vector2 size)) {
            _roomCenter = center;
            _roomSize = size;
            BuildRows();
        }

        if (_rows == null) {
            return;
        }

        for (int i = 0; i < _rows.Count; i++) {
            if (i < _currentRowIndex) {
                Gizmos.color = Color.gray;
            }
            else if (i == _currentRowIndex) {
                Gizmos.color = Color.yellow;
            }
            else {
                Gizmos.color = Color.cyan;
            }

            Vector3 start = _rows[i][0] + Vector3.up * 0.03f;
            Vector3 end = _rows[i][1] + Vector3.up * 0.03f;
            Gizmos.DrawLine(start, end);
            Gizmos.DrawSphere(start, 0.05f);
            Gizmos.DrawSphere(end, 0.05f);
        }
    }
}
