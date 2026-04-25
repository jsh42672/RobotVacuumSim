using System.Collections.Generic;
using UnityEngine;

public class LiquidSpawner : MonoBehaviour
{
    public LiquidInstanceController liquidPrefab;
    public Transform spawnParent;
    public List<LiquidPreset> presets = new List<LiquidPreset>();
    public bool spawnOnStart = true;
    public int spawnCount = 3;
    public bool clearPreviouslySpawned = true;

    [Header("Spawn Sources")]
    public bool useSpawnPoints = true;
    public List<Transform> spawnPoints = new List<Transform>();
    public bool includeDirectChildrenAsSpawnPoints;

    [Header("Random Area")]
    public Vector3 areaCenter = Vector3.zero;
    public Vector3 areaSize = new Vector3(4f, 0f, 4f);
    public float spawnHeightOffset = 0f;
    public Vector2 globalSizeMultiplierRange = new Vector2(1f, 1f);
    public Vector2 yawRange = new Vector2(0f, 360f);

    private readonly List<LiquidInstanceController> spawnedInstances = new List<LiquidInstanceController>();

    void Start()
    {
        if (spawnOnStart) {
            SpawnLiquids();
        }
    }

    [ContextMenu("Spawn Liquids")]
    public void SpawnLiquids()
    {
        if (liquidPrefab == null) {
            Debug.LogWarning($"{name}: assign a LiquidInstanceController prefab before spawning liquids.");
            return;
        }

        if (presets == null || presets.Count == 0) {
            Debug.LogWarning($"{name}: add at least one LiquidPreset before spawning liquids.");
            return;
        }

        if (clearPreviouslySpawned) {
            ClearSpawned();
        }

        Transform parent = spawnParent != null ? spawnParent : transform;
        List<Transform> candidates = CollectSpawnPoints();

        for (int i = 0; i < Mathf.Max(0, spawnCount); i++) {
            Vector3 spawnPosition = ResolveSpawnPosition(candidates, i);
            Quaternion rotation = Quaternion.Euler(0f, Random.Range(yawRange.x, yawRange.y), 0f);
            LiquidInstanceController instance = Instantiate(liquidPrefab, spawnPosition, rotation, parent);
            LiquidPreset preset = presets[Random.Range(0, presets.Count)];

            float globalMultiplier = Random.Range(
                Mathf.Min(globalSizeMultiplierRange.x, globalSizeMultiplierRange.y),
                Mathf.Max(globalSizeMultiplierRange.x, globalSizeMultiplierRange.y)
            );

            instance.Configure(preset, preset.GetRandomSizeMultiplier() * globalMultiplier, true);
            spawnedInstances.Add(instance);
        }
    }

    [ContextMenu("Clear Spawned")]
    public void ClearSpawned()
    {
        for (int i = spawnedInstances.Count - 1; i >= 0; i--) {
            LiquidInstanceController instance = spawnedInstances[i];
            if (instance == null) {
                continue;
            }

            if (Application.isPlaying) {
                Destroy(instance.gameObject);
            }
            else {
                DestroyImmediate(instance.gameObject);
            }
        }

        spawnedInstances.Clear();
    }

    List<Transform> CollectSpawnPoints()
    {
        List<Transform> results = new List<Transform>();

        if (useSpawnPoints) {
            for (int i = 0; i < spawnPoints.Count; i++) {
                if (spawnPoints[i] != null) {
                    results.Add(spawnPoints[i]);
                }
            }
        }

        if (includeDirectChildrenAsSpawnPoints) {
            for (int i = 0; i < transform.childCount; i++) {
                Transform child = transform.GetChild(i);
                if (child.GetComponent<LiquidInstanceController>() != null) {
                    continue;
                }

                if (!results.Contains(child)) {
                    results.Add(child);
                }
            }
        }

        return results;
    }

    Vector3 ResolveSpawnPosition(List<Transform> candidates, int index)
    {
        if (candidates.Count > 0) {
            Transform point = candidates[index % candidates.Count];
            return point.position + Vector3.up * spawnHeightOffset;
        }

        Vector3 halfExtents = areaSize * 0.5f;
        Vector3 localOffset = new Vector3(
            Random.Range(-halfExtents.x, halfExtents.x),
            spawnHeightOffset,
            Random.Range(-halfExtents.z, halfExtents.z)
        );

        return transform.TransformPoint(areaCenter + localOffset);
    }
}
