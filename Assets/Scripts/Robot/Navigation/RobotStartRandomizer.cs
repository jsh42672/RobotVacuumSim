using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[AddComponentMenu("RobotVacuumSim/Robot/Robot Start Randomizer")]
public class RobotStartRandomizer : MonoBehaviour
{
    [Header("Targets")]
    [SerializeField] private Transform robotRoot;

    [Header("Bounds")]
    [SerializeField] private Collider floorCollider;
    [SerializeField] private Renderer floorRenderer;
    [SerializeField] private Transform fallbackBoundsTransform;
    [SerializeField] private float roomPadding = 0.7f;
    [SerializeField] private float floorHeightOffset = 0.02f;

    [Header("NavMesh")]
    [SerializeField] private bool sampleOnNavMesh = true;
    [SerializeField] private float navMeshSampleRadius = 2.5f;

    [Header("Obstacle Clearance")]
    [SerializeField] private float clearanceCheckRadius = 0.32f;
    [SerializeField] private float clearanceCheckHeight = 0.18f;
    [SerializeField] private LayerMask obstacleMask = ~0;
    [SerializeField] private int placementAttempts = 64;

    [Header("Rotation")]
    [SerializeField] private bool randomizeYaw = true;
    [SerializeField] private Vector2 yawRange = new Vector2(0f, 360f);

    [Header("Physics")]
    [SerializeField] private bool clearRigidbodyVelocity = true;

    public void ConfigureDefaults(Transform robot, Collider floor, Renderer floorSurface, Transform fallbackBounds)
    {
        if (robotRoot == null) {
            robotRoot = robot;
        }

        if (floorCollider == null) {
            floorCollider = floor;
        }

        if (floorRenderer == null) {
            floorRenderer = floorSurface;
        }

        if (fallbackBoundsTransform == null) {
            fallbackBoundsTransform = fallbackBounds;
        }
    }

    [ContextMenu("Randomize Robot Start")]
    public void RandomizeRobotStart()
    {
        TryRandomizeStart(out _, out _);
    }

    public bool TryRandomizeStart(out Vector3 position, out Quaternion rotation)
    {
        Transform target = robotRoot != null ? robotRoot : transform;
        position = target.position;
        rotation = target.rotation;

        if (!TryGetBounds(out Bounds bounds)) {
            Debug.LogWarning($"{name}: RobotStartRandomizer could not determine floor bounds.");
            return false;
        }

        float minX = bounds.min.x + roomPadding;
        float maxX = bounds.max.x - roomPadding;
        float minZ = bounds.min.z + roomPadding;
        float maxZ = bounds.max.z - roomPadding;

        if (minX >= maxX || minZ >= maxZ) {
            Debug.LogWarning($"{name}: Robot start bounds are too tight. Reduce roomPadding.");
            return false;
        }

        for (int attempt = 0; attempt < Mathf.Max(1, placementAttempts); attempt++) {
            Vector3 candidate = new Vector3(
                Random.Range(minX, maxX),
                bounds.max.y + floorHeightOffset,
                Random.Range(minZ, maxZ)
            );

            if (sampleOnNavMesh) {
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit navHit, navMeshSampleRadius, NavMesh.AllAreas)) {
                    continue;
                }

                candidate = navHit.position;
                candidate.y += floorHeightOffset;
            }

            if (!HasEnoughClearance(candidate, target)) {
                continue;
            }

            float yaw = randomizeYaw
                ? Random.Range(Mathf.Min(yawRange.x, yawRange.y), Mathf.Max(yawRange.x, yawRange.y))
                : target.eulerAngles.y;

            position = candidate;
            rotation = Quaternion.Euler(0f, yaw, 0f);
            ApplyTransform(target, position, rotation);
            return true;
        }

        Debug.LogWarning($"{name}: Failed to find a valid randomized robot start position.");
        return false;
    }

    private bool TryGetBounds(out Bounds bounds)
    {
        if (floorCollider != null) {
            bounds = floorCollider.bounds;
            return true;
        }

        if (floorRenderer != null) {
            bounds = floorRenderer.bounds;
            return true;
        }

        if (fallbackBoundsTransform != null) {
            bounds = new Bounds(fallbackBoundsTransform.position, fallbackBoundsTransform.lossyScale);
            return true;
        }

        GameObject floor = GameObject.Find("Plane");
        if (floor != null) {
            if (floor.TryGetComponent(out Collider foundCollider)) {
                floorCollider = foundCollider;
                bounds = foundCollider.bounds;
                return true;
            }

            if (floor.TryGetComponent(out Renderer foundRenderer)) {
                floorRenderer = foundRenderer;
                bounds = foundRenderer.bounds;
                return true;
            }
        }

        bounds = default;
        return false;
    }

    private bool HasEnoughClearance(Vector3 position, Transform target)
    {
        Vector3 checkCenter = position + Vector3.up * clearanceCheckHeight;
        Collider[] hits = Physics.OverlapSphere(
            checkCenter,
            clearanceCheckRadius,
            obstacleMask,
            QueryTriggerInteraction.Ignore
        );

        for (int i = 0; i < hits.Length; i++) {
            Collider hit = hits[i];
            if (hit == null) {
                continue;
            }

            if (hit == floorCollider) {
                continue;
            }

            if (target != null && (hit.transform == target || hit.transform.IsChildOf(target))) {
                continue;
            }

            LiquidInstanceController liquid = hit.GetComponentInParent<LiquidInstanceController>();
            if (liquid != null) {
                continue;
            }

            return false;
        }

        return true;
    }

    private void ApplyTransform(Transform target, Vector3 position, Quaternion rotation)
    {
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body != null && clearRigidbodyVelocity) {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        if (body != null && body.isKinematic) {
            body.MovePosition(position);
            body.MoveRotation(rotation);
        }
        else {
            target.SetPositionAndRotation(position, rotation);
        }
    }
}
