using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class FurnitureManager : MonoBehaviour
{
    [Header("Furniture Prefabs")]
    public GameObject[] furniturePrefabs;

    [Header("Spawn Settings")]
    [Range(0, 20)]
    public int furnitureCount = 8;
    [Range(0, 20)]
    public int furnitureCountMin = 8;
    [Range(0, 20)]
    public int furnitureCountMax = 8;
    public Transform furnitureParent;

    [Header("Room Bounds")]
    public Vector3 roomCenter = Vector3.zero;
    public Vector2 roomSize = new Vector2(8f, 8f);
    public float wallMargin = 1.0f;

    [Header("Floor Detection")]
    public string floorTag = "Floor";
    public string floorName = "Plane";

    [Header("Manual Override (0 = auto)")]
    public Vector2 roomSizeOverride = Vector2.zero;

    [Header("Placement Rules")]
    public float minDistance = 2.0f;
    public int maxRetries = 200;

    private readonly List<GameObject> _spawnedFurniture = new List<GameObject>();
    public bool PreferPerimeterPlacement { get; set; }
    public Vector2 PerimeterRoomSize { get; set; }

    public void Randomize()
    {
        DetectRoomBounds();
        ClearAll();
        furnitureCount = Mathf.Clamp(furnitureCount, 0, 20);
        furnitureCountMin = Mathf.Clamp(furnitureCountMin, 0, 20);
        furnitureCountMax = Mathf.Clamp(furnitureCountMax, furnitureCountMin, 20);
        int targetFurnitureCount = Random.Range(furnitureCountMin, furnitureCountMax + 1);

        if (furniturePrefabs == null || furniturePrefabs.Length == 0) {
            Debug.LogWarning("[FurnitureManager] No prefabs assigned.");
            return;
        }
        if (PreferPerimeterPlacement)
        {
            PlaceAlongWalls(targetFurnitureCount);
            furnitureCount = targetFurnitureCount;
            return;
        }

        float minX = roomCenter.x - roomSize.x * 0.5f + wallMargin;
        float maxX = roomCenter.x + roomSize.x * 0.5f - wallMargin;
        float minZ = roomCenter.z - roomSize.y * 0.5f + wallMargin;
        float maxZ = roomCenter.z + roomSize.y * 0.5f - wallMargin;

        List<Vector3> placedPositions = new List<Vector3>();

        for (int i = 0; i < targetFurnitureCount; i++) {
            Vector3 spawnPosition = Vector3.zero;
            bool found = false;

            for (int spacingPass = 0; spacingPass < 4 && !found; spacingPass++) {
                float requiredDistance = minDistance * (spacingPass == 0 ? 1f : spacingPass == 1 ? 0.65f : spacingPass == 2 ? 0.35f : 0f);
                for (int attempt = 0; attempt < maxRetries; attempt++) {
                    float x = Random.Range(minX, maxX);
                    float z = Random.Range(minZ, maxZ);
                    Vector3 candidate = new Vector3(x, 0f, z);

                    Vector3 position;
                    if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                        position = new Vector3(hit.position.x, 0f, hit.position.z);
                    else
                        position = new Vector3(candidate.x, 0f, candidate.z);

                    bool tooClose = false;
                    foreach (Vector3 placedPosition in placedPositions) {
                        if (Vector3.Distance(position, placedPosition) < requiredDistance) {
                            tooClose = true;
                            break;
                        }
                    }

                    if (tooClose) {
                        continue;
                    }

                    spawnPosition = position;
                    found = true;
                    break;
                }
            }

            if (!found) {
                Debug.LogWarning($"[FurnitureManager] Could not place furniture {i}, skipping.");
                continue;
            }

            GameObject prefab = furniturePrefabs[Random.Range(0, furniturePrefabs.Length)];
            float yaw = Random.Range(0, 4) * 90f;
            Quaternion spawnRotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;
            GameObject spawned = Instantiate(
                prefab,
                spawnPosition,
                spawnRotation,
                furnitureParent);

            _spawnedFurniture.Add(spawned);
            placedPositions.Add(spawnPosition);
        }

        furnitureCount = targetFurnitureCount;
        Debug.Log($"[FurnitureManager] Spawned {_spawnedFurniture.Count}/{targetFurnitureCount} furniture.");
    }

    void PlaceAlongWalls(int target)
    {
        const float wallGap = 0.08f, furnitureGap = 0.10f;
        Vector2 placementSize = PerimeterRoomSize.x > 0f ? PerimeterRoomSize : roomSize;
        var occupied = new List<Rect>();
        var choices = new List<(GameObject prefab, Bounds bounds)>();
        foreach (var prefab in furniturePrefabs)
        {
            if (prefab == null) continue;
            var renderers = prefab.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) continue;
            Bounds bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            choices.Add((prefab, bounds));
        }
        if (choices.Count == 0) return;
        if (placementSize.x <= 4f && target > 2 && choices.Count > 4)
        {
            choices.Sort((a, b) => (a.bounds.size.x * a.bounds.size.z).CompareTo(b.bounds.size.x * b.bounds.size.z));
            choices.RemoveRange(4, choices.Count - 4);
        }
        var pool = new List<(GameObject prefab, Bounds bounds)>(choices);
        for (int i = 0; i < target; i++)
        {
            if (pool.Count == 0) pool.AddRange(choices);
            int selected = Random.Range(0, pool.Count);
            var (prefab, bounds) = pool[selected];
            pool.RemoveAt(selected);
            for (int t = 0; t < maxRetries; t++)
            {
                int side = Random.Range(0, 4);
                float yaw = side * 90f;
                var rotation = Quaternion.Euler(0f, yaw, 0f);
                var half = rotation * bounds.extents;
                float ex = Mathf.Abs(half.x), ez = Mathf.Abs(half.z);
                float edgeX = placementSize.x * 0.5f - ex - wallGap;
                float edgeZ = placementSize.y * 0.5f - ez - wallGap;
                if (edgeX <= 0 || edgeZ <= 0) break;
                float x = side == 0 ? -edgeX : side == 2 ? edgeX : Random.Range(-edgeX, edgeX);
                float z = side == 1 ? -edgeZ : side == 3 ? edgeZ : Random.Range(-edgeZ, edgeZ);
                var center = roomCenter + new Vector3(x, 0f, z);
                var footprint = new Rect(center.x - ex - furnitureGap, center.z - ez - furnitureGap,
                    (ex + furnitureGap) * 2f, (ez + furnitureGap) * 2f);
                if (occupied.Exists(other => footprint.Overlaps(other))) continue;
                SpawnAt(prefab, center - rotation * (bounds.center - prefab.transform.position), yaw);
                occupied.Add(footprint);
                break;
            }
        }
        Debug.Log($"[FurnitureManager] Placed {_spawnedFurniture.Count}/{target} furniture along walls.");
    }

    private void DetectRoomBounds()
    {
        if (roomSizeOverride.x > 0f && roomSizeOverride.y > 0f) {
            roomSize = roomSizeOverride;
            Debug.Log($"[FurnitureManager] Using manual roomSize: {roomSize}");
            return;
        }

        GameObject floor = FindFloorObject();
        if (floor == null) {
            Debug.LogWarning("[FurnitureManager] Floor not found. Using default roomSize.");
            return;
        }

        Renderer renderer = floor.GetComponent<Renderer>();
        if (renderer == null) {
            Debug.LogWarning($"[FurnitureManager] Floor renderer not found on {floor.name}. Using default roomSize.");
            return;
        }

        roomCenter = new Vector3(renderer.bounds.center.x, 0f, renderer.bounds.center.z);
        roomSize = new Vector2(renderer.bounds.size.x, renderer.bounds.size.z);
        Debug.Log($"[FurnitureManager] Auto-detected floor: center={roomCenter}, size={roomSize}");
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

    public IReadOnlyList<GameObject> Spawned => _spawnedFurniture;

    /// <summary>지정 위치·방향에 가구 1개 생성 (캡처 러너가 시야 배치에 사용)</summary>
    public GameObject SpawnAt(GameObject prefab, Vector3 position, float yaw)
    {
        if (prefab == null) return null;
        var rot = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;
        var go = Instantiate(prefab, new Vector3(position.x, 0f, position.z), rot, furnitureParent);
        _spawnedFurniture.Add(go);
        return go;
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => Randomize();

    [ContextMenu("Clear All Furniture")]
    public void ClearAll()
    {
        foreach (GameObject spawned in _spawnedFurniture) {
            if (spawned == null) {
                continue;
            }

            if (Application.isPlaying) {
                spawned.SetActive(false);
                Destroy(spawned);
            }
            else {
                DestroyImmediate(spawned);
            }
        }

        _spawnedFurniture.Clear();
    }
}
