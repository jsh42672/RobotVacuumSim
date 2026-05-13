using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class LiquidRandomizer : MonoBehaviour
{
    [Header("Liquid Prefabs")]
    public GameObject[] liquidPrefabs;

    [Header("Spawn Settings")]
    [Range(1, 20)]
    public int liquidCountMin = 2;
    [Range(1, 20)]
    public int liquidCountMax = 5;
    public Transform liquidParent;

    [Header("Size Randomization")]
    public float scaleMin = 1f;
    public float scaleMax = 1.6f;

    [Header("Surface Placement")]
    [Min(0f)]
    public float spawnHeightOffset = 0.004f;

    [Header("Room Bounds")]
    public Vector3 roomCenter = Vector3.zero;
    public Vector2 roomSize = new Vector2(7f, 7f);
    public float wallMargin = 0.5f;

    [Header("Placement Rules")]
    public float minDistanceBetweenLiquids = 0.8f;
    public int maxRetries = 200;

    private readonly List<GameObject> _spawned = new List<GameObject>();

    public void Randomize()
    {
        GameObject[] existingLiquids = GameObject.FindGameObjectsWithTag("Liquid");
        foreach (GameObject liquid in existingLiquids) {
            if (Application.isPlaying) {
                Destroy(liquid);
            }
            else {
                DestroyImmediate(liquid);
            }
        }

        _spawned.Clear();

        if (liquidPrefabs == null || liquidPrefabs.Length == 0) {
            Debug.LogWarning("[LiquidRandomizer] No prefabs assigned.");
            return;
        }

        float minX = roomCenter.x - roomSize.x * 0.5f + wallMargin;
        float maxX = roomCenter.x + roomSize.x * 0.5f - wallMargin;
        float minZ = roomCenter.z - roomSize.y * 0.5f + wallMargin;
        float maxZ = roomCenter.z + roomSize.y * 0.5f - wallMargin;

        liquidCountMin = Mathf.Clamp(liquidCountMin, 1, 20);
        liquidCountMax = Mathf.Clamp(liquidCountMax, liquidCountMin, 20);
        int count = Random.Range(liquidCountMin, liquidCountMax + 1);
        List<Vector3> placedPositions = new List<Vector3>();

        for (int i = 0; i < count; i++) {
            Vector3 spawnPosition = Vector3.zero;
            bool found = false;

            for (int spacingPass = 0; spacingPass < 4 && !found; spacingPass++) {
                float requiredDistance = minDistanceBetweenLiquids * (spacingPass == 0 ? 1f : spacingPass == 1 ? 0.65f : spacingPass == 2 ? 0.35f : 0f);
                for (int attempt = 0; attempt < maxRetries; attempt++) {
                    float x = Random.Range(minX, maxX);
                    float z = Random.Range(minZ, maxZ);
                    Vector3 candidate = new Vector3(x, 0f, z);

                    if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas)) {
                        continue;
                    }

                    Vector3 position = new Vector3(
                        hit.position.x,
                        hit.position.y + spawnHeightOffset,
                        hit.position.z);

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
                Debug.LogWarning($"[LiquidRandomizer] Could not place liquid {i}.");
                continue;
            }

            GameObject prefab = liquidPrefabs[Random.Range(0, liquidPrefabs.Length)];
            float yaw = Random.Range(0f, 360f);
            Quaternion spawnRotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;
            GameObject spawned = Instantiate(
                prefab,
                spawnPosition,
                spawnRotation,
                liquidParent);

            float minScale = Mathf.Min(scaleMin, scaleMax);
            float maxScale = Mathf.Max(scaleMin, scaleMax);
            float scale = Random.Range(minScale, maxScale);
            Vector3 originalScale = spawned.transform.localScale;
            spawned.transform.localScale = new Vector3(
                originalScale.x * scale,
                originalScale.y,
                originalScale.z * scale);

            spawned.tag = "Liquid";
            _spawned.Add(spawned);
            placedPositions.Add(spawnPosition);
        }

        Debug.Log($"[LiquidRandomizer] Spawned {_spawned.Count}/{count} liquids.");
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => Randomize();

    [ContextMenu("Clear All Liquids")]
    public void ClearAll()
    {
        GameObject[] existingLiquids = GameObject.FindGameObjectsWithTag("Liquid");
        foreach (GameObject liquid in existingLiquids) {
            if (Application.isPlaying) {
                Destroy(liquid);
            }
            else {
                DestroyImmediate(liquid);
            }
        }

        _spawned.Clear();
        Debug.Log("[LiquidRandomizer] All liquids cleared.");
    }
}
