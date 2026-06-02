using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DefaultExecutionOrder(-500)]
public class RuntimeFurnitureObstacleBinder : MonoBehaviour
{
    [Header("Activation")]
    public bool runOnStart = true;

    [Header("Targets")]
    public string[] obstacleNameKeywords = {
        "SchoolChair",
        "SchoolDesk",
        "metal_office_desk",
        "Chair",
        "Desk",
        "Table"
    };

    [Header("Collider")]
    public bool addBoxColliderWhenMissing = true;
    public float horizontalPadding = 0.02f;
    public float verticalPadding = 0.02f;
    public bool clampPaddingForNarrowPassages = true;
    public float maxHorizontalPadding = 0.025f;
    public float minObstacleHeight = 0.25f;

    [Header("NavMesh Obstacle")]
    // LIDAR 시스템이 가구 회피를 담당하므로 NavMesh 카빙 비활성화
    // (활성화 시 가구 제거 후에도 NavMesh 구멍이 남는 문제 발생)
    public bool addNavMeshObstacle = false;
    public bool carveNavMesh = false;

    [Header("Debug")]
    public bool logSummary = true;

    void Awake()
    {
        // LIDAR 시스템이 가구 회피를 담당하므로 NavMesh 카빙을 런타임에서 강제 비활성화
        // Inspector 직렬화 값이 true여도 덮어씀
        addNavMeshObstacle = false;
        carveNavMesh = false;

        if (runOnStart) {
            RegisterFurnitureObstacles();
        }
    }

    [ContextMenu("Register Furniture Obstacles")]
    public void RegisterFurnitureObstacles()
    {
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);
        HashSet<Transform> processedRoots = new HashSet<Transform>();
        int colliderCount = 0;
        int obstacleCount = 0;

        for (int i = 0; i < renderers.Length; i++) {
            Transform root = FindObstacleRoot(renderers[i].transform);
            if (root == null || !processedRoots.Add(root)) {
                continue;
            }

            if (!TryCalculateLocalBounds(root, out Vector3 localCenter, out Vector3 localSize)) {
                continue;
            }

            BoxCollider boxCollider = null;
            if (addBoxColliderWhenMissing) {
                boxCollider = EnsureBoxCollider(root, localCenter, localSize);
                if (boxCollider != null) {
                    colliderCount++;
                }
            }

            if (addNavMeshObstacle) {
                EnsureNavMeshObstacle(root, boxCollider, localCenter, localSize);
                obstacleCount++;
            }
        }

        if (logSummary) {
            Debug.Log($"[RuntimeFurnitureObstacleBinder] Registered {processedRoots.Count} furniture root(s), {colliderCount} collider(s), {obstacleCount} NavMeshObstacle(s).");
        }
    }

    Transform FindObstacleRoot(Transform start)
    {
        Transform current = start;
        Transform match = null;

        while (current != null) {
            if (NameMatches(current.name)) {
                match = current;
            }

            current = current.parent;
        }

        return match;
    }

    bool NameMatches(string objectName)
    {
        if (string.IsNullOrEmpty(objectName) || obstacleNameKeywords == null) {
            return false;
        }

        for (int i = 0; i < obstacleNameKeywords.Length; i++) {
            string keyword = obstacleNameKeywords[i];
            if (!string.IsNullOrEmpty(keyword) && objectName.Contains(keyword)) {
                return true;
            }
        }

        return false;
    }

    bool TryCalculateLocalBounds(Transform root, out Vector3 localCenter, out Vector3 localSize)
    {
        localCenter = Vector3.zero;
        localSize = Vector3.zero;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) {
            return false;
        }

        bool hasBounds = false;
        Vector3 localMin = Vector3.zero;
        Vector3 localMax = Vector3.zero;

        for (int i = 0; i < renderers.Length; i++) {
            Bounds bounds = renderers[i].bounds;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;

            Vector3[] corners = {
                new Vector3(min.x, min.y, min.z),
                new Vector3(min.x, min.y, max.z),
                new Vector3(min.x, max.y, min.z),
                new Vector3(min.x, max.y, max.z),
                new Vector3(max.x, min.y, min.z),
                new Vector3(max.x, min.y, max.z),
                new Vector3(max.x, max.y, min.z),
                new Vector3(max.x, max.y, max.z)
            };

            for (int j = 0; j < corners.Length; j++) {
                Vector3 localPoint = root.InverseTransformPoint(corners[j]);
                if (!hasBounds) {
                    localMin = localPoint;
                    localMax = localPoint;
                    hasBounds = true;
                    continue;
                }

                localMin = Vector3.Min(localMin, localPoint);
                localMax = Vector3.Max(localMax, localPoint);
            }
        }

        if (!hasBounds) {
            return false;
        }

        localCenter = (localMin + localMax) * 0.5f;
        localSize = localMax - localMin;
        float effectiveHorizontalPadding = clampPaddingForNarrowPassages
            ? Mathf.Min(horizontalPadding, maxHorizontalPadding)
            : horizontalPadding;

        localSize.x += effectiveHorizontalPadding;
        localSize.y = Mathf.Max(minObstacleHeight, localSize.y + verticalPadding);
        localSize.z += effectiveHorizontalPadding;
        return true;
    }

    BoxCollider EnsureBoxCollider(Transform root, Vector3 localCenter, Vector3 localSize)
    {
        Collider[] existingColliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < existingColliders.Length; i++) {
            if (existingColliders[i] != null && !existingColliders[i].isTrigger) {
                return existingColliders[i] as BoxCollider;
            }
        }

        BoxCollider boxCollider = root.gameObject.AddComponent<BoxCollider>();
        boxCollider.center = localCenter;
        boxCollider.size = localSize;
        boxCollider.isTrigger = false;
        return boxCollider;
    }

    void EnsureNavMeshObstacle(Transform root, BoxCollider boxCollider, Vector3 localCenter, Vector3 localSize)
    {
        NavMeshObstacle obstacle = root.GetComponent<NavMeshObstacle>();
        if (obstacle == null) {
            obstacle = root.gameObject.AddComponent<NavMeshObstacle>();
        }

        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = boxCollider != null ? boxCollider.center : localCenter;
        obstacle.size = boxCollider != null ? boxCollider.size : localSize;
        obstacle.carving = carveNavMesh;
    }
}
