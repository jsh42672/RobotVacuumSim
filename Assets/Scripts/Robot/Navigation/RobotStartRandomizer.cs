using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[AddComponentMenu("RobotVacuumSim/Robot/Robot Start Randomizer")]
public class RobotStartRandomizer : MonoBehaviour
{
    [Header("Robot")]
    public NavMeshAgent robotAgent;
    public Transform robotTransform;

    [Header("Room Bounds")]
    public Vector3 roomCenter = Vector3.zero;
    public Vector2 roomSize = new Vector2(7f, 7f);
    public float wallMargin = 0.8f;

    [Header("Floor Detection")]
    public string floorTag = "Floor";
    public string floorName = "Plane";

    [Header("Manual Override (0 = auto)")]
    public Vector2 roomSizeOverride = Vector2.zero;

    [Header("Settings")]
    public int maxRetries = 30;

    private Collider floorCollider;
    private Renderer floorRenderer;
    private Transform fallbackBoundsTransform;

    public void ConfigureDefaults(Transform robot, Collider floor, Renderer floorSurface, Transform fallbackBounds)
    {
        if (robotTransform == null) {
            robotTransform = robot;
        }

        if (robotAgent == null && robotTransform != null) {
            robotAgent = robotTransform.GetComponent<NavMeshAgent>();
        }

        floorCollider ??= floor;
        floorRenderer ??= floorSurface;
        fallbackBoundsTransform ??= fallbackBounds;
    }

    public void Randomize()
    {
        TryRandomizeStart(out _, out _);
    }

    public bool TryRandomizeStart(out Vector3 position, out Quaternion rotation)
    {
        DetectRoomBounds();
        position = robotTransform != null ? robotTransform.position : transform.position;
        rotation = robotTransform != null ? robotTransform.rotation : transform.rotation;

        if (robotTransform == null) {
            robotTransform = transform;
        }

        if (robotAgent == null) {
            robotAgent = robotTransform.GetComponent<NavMeshAgent>();
        }

        if (robotAgent == null || robotTransform == null) {
            Debug.LogWarning("[RobotStartRandomizer] robotAgent or robotTransform not assigned.");
            return false;
        }

        Vector3 newPosition = FindValidPosition();

        // NavMeshAgent must be moved with Warp so its internal path state stays valid.
        bool warped = robotAgent.Warp(newPosition);

        float randomYaw = Random.Range(0f, 360f);
        robotTransform.rotation = Quaternion.Euler(0f, randomYaw, 0f);

        position = newPosition;
        rotation = robotTransform.rotation;

        Debug.Log($"[RobotStartRandomizer] Robot placed at {newPosition}, yaw={randomYaw:F1}");
        return warped;
    }

    private void DetectRoomBounds()
    {
        if (roomSizeOverride.x > 0f && roomSizeOverride.y > 0f) {
            roomSize = roomSizeOverride;
            Debug.Log($"[RobotStartRandomizer] Using manual roomSize: {roomSize}");
            return;
        }

        GameObject floor = FindFloorObject();
        if (floor == null) {
            return;
        }

        if (floorCollider == null) {
            floorCollider = floor.GetComponent<Collider>();
        }

        if (floorRenderer == null) {
            floorRenderer = floor.GetComponent<Renderer>();
        }

        Renderer renderer = floorRenderer != null ? floorRenderer : floor.GetComponent<Renderer>();
        if (renderer == null) {
            return;
        }

        roomCenter = new Vector3(renderer.bounds.center.x, 0f, renderer.bounds.center.z);
        roomSize = new Vector2(renderer.bounds.size.x, renderer.bounds.size.z);
        Debug.Log($"[RobotStartRandomizer] Auto-detected floor: center={roomCenter}, size={roomSize}");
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

    private Vector3 FindValidPosition()
    {
        Bounds bounds = ResolvePlacementBounds();
        float halfX = Mathf.Max(0.1f, bounds.size.x * 0.5f - wallMargin);
        float halfZ = Mathf.Max(0.1f, bounds.size.z * 0.5f - wallMargin);

        for (int i = 0; i < maxRetries; i++) {
            float x = Random.Range(bounds.center.x - halfX, bounds.center.x + halfX);
            float z = Random.Range(bounds.center.z - halfZ, bounds.center.z + halfZ);
            Vector3 candidate = new Vector3(x, 0f, z);

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas)) {
                continue;
            }

            if (!IsBlocked(hit.position)) {
                return hit.position;
            }
        }

        Debug.LogWarning("[RobotStartRandomizer] Could not find valid position, keeping current.");
        return robotTransform.position;
    }

    private Bounds ResolvePlacementBounds()
    {
        if (roomSizeOverride.x > 0f && roomSizeOverride.y > 0f) {
            return new Bounds(roomCenter, new Vector3(roomSize.x, 0.1f, roomSize.y));
        }

        if (floorCollider != null) {
            return floorCollider.bounds;
        }

        if (floorRenderer != null) {
            return floorRenderer.bounds;
        }

        if (fallbackBoundsTransform != null) {
            return new Bounds(fallbackBoundsTransform.position, fallbackBoundsTransform.lossyScale);
        }

        return new Bounds(roomCenter, new Vector3(roomSize.x, 0.1f, roomSize.y));
    }

    private bool IsBlocked(Vector3 position)
    {
        Collider[] colliders = Physics.OverlapSphere(position + Vector3.up * 0.1f, 0.4f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < colliders.Length; i++) {
            Collider col = colliders[i];
            if (col == null) {
                continue;
            }

            if (robotTransform != null && col.transform.IsChildOf(robotTransform)) {
                continue;
            }

            if (IsFloorLikeCollider(col, position)) {
                continue;
            }

            if (col.gameObject != robotTransform.gameObject) {
                return true;
            }
        }

        return false;
    }

    private bool IsFloorLikeCollider(Collider col, Vector3 sampledPosition)
    {
        string objectName = col.gameObject.name;
        if (objectName.Contains("Plane") || objectName.Contains("Floor") || objectName.Contains("Ground")) {
            return true;
        }

        Bounds bounds = col.bounds;
        bool isFlat = bounds.size.y <= 0.2f;
        bool isBelowRobot = bounds.max.y <= sampledPosition.y + 0.08f;
        bool isLargeSurface = bounds.size.x >= 2f || bounds.size.z >= 2f;
        return isFlat && isBelowRobot && isLargeSurface;
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => Randomize();
}
