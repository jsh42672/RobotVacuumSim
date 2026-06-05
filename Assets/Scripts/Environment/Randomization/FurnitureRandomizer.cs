using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class FurnitureRandomizer : MonoBehaviour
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

    public void Randomize()
    {
        DetectRoomBounds();
        ClearAll();
        furnitureCount = Mathf.Clamp(furnitureCount, 0, 20);
        furnitureCountMin = Mathf.Clamp(furnitureCountMin, 0, 20);
        furnitureCountMax = Mathf.Clamp(furnitureCountMax, furnitureCountMin, 20);
        int targetFurnitureCount = Random.Range(furnitureCountMin, furnitureCountMax + 1);

        if (furniturePrefabs == null || furniturePrefabs.Length == 0) {
            Debug.LogWarning("[FurnitureRandomizer] No prefabs assigned.");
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
                Debug.LogWarning($"[FurnitureRandomizer] Could not place furniture {i}, skipping.");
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
        Debug.Log($"[FurnitureRandomizer] Spawned {_spawnedFurniture.Count}/{targetFurnitureCount} furniture.");
    }

    private void DetectRoomBounds()
    {
        if (roomSizeOverride.x > 0f && roomSizeOverride.y > 0f) {
            roomSize = roomSizeOverride;
            Debug.Log($"[FurnitureRandomizer] Using manual roomSize: {roomSize}");
            return;
        }

        GameObject floor = FindFloorObject();
        if (floor == null) {
            Debug.LogWarning("[FurnitureRandomizer] Floor not found. Using default roomSize.");
            return;
        }

        Renderer renderer = floor.GetComponent<Renderer>();
        if (renderer == null) {
            Debug.LogWarning($"[FurnitureRandomizer] Floor renderer not found on {floor.name}. Using default roomSize.");
            return;
        }

        roomCenter = new Vector3(renderer.bounds.center.x, 0f, renderer.bounds.center.z);
        roomSize = new Vector2(renderer.bounds.size.x, renderer.bounds.size.z);
        Debug.Log($"[FurnitureRandomizer] Auto-detected floor: center={roomCenter}, size={roomSize}");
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
            floor = GameObject.Find(floorName);
        }

        return floor;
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
                Destroy(spawned);
            }
            else {
                DestroyImmediate(spawned);
            }
        }

        _spawnedFurniture.Clear();
    }
}
