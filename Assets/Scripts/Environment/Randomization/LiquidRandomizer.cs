using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class LiquidRandomizer : MonoBehaviour
{
    [Header("Liquid Prefabs")]
    [Tooltip("각 프리팹이 하나의 형태 변형입니다. 스폰 시 랜덤 선택됩니다.\n" +
             "새 형태 추가 = 프리팹 하나 더 만들어서 배열에 추가.")]
    public GameObject[] liquidPrefabs;

    [Header("Material Overrides")]
    [Tooltip("스폰 후 MeshRenderer에 랜덤 적용할 Material 에셋.\n" +
             "비어있으면 프리팹 기본 재질 그대로 사용.")]
    public Material[] liquidMaterials;

    [Header("Spawn Settings")]
    [Range(1, 30)] public int liquidCountMin = 2;
    [Range(1, 30)] public int liquidCountMax = 5;
    public Transform liquidParent;

    [Header("Scale Randomization (X/Z only)")]
    [Tooltip("Y축은 MetaballLiquidFloorContact가 자동 조정합니다.")]
    public float scaleMin = 0.5f;
    public float scaleMax = 0.7f;

    [Header("Surface Placement")]
    [Tooltip("바닥 파고들기 깊이. 음수일수록 아래로 더 파고듭니다. (-0.025 ~ 0)")]
    [Range(-0.025f, 0.005f)] public float floorSinkOffset = -0.025f;
    [Range(-0.02f, 0.02f)] public float spawnHeightOffset = 0.006f;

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
        foreach (GameObject liquid in existingLiquids)
        {
            if (Application.isPlaying) Destroy(liquid);
            else DestroyImmediate(liquid);
        }
        _spawned.Clear();

        if (liquidPrefabs == null || liquidPrefabs.Length == 0)
        {
            Debug.LogWarning("[LiquidRandomizer] No prefabs assigned.");
            return;
        }

        float minX = roomCenter.x - roomSize.x * 0.5f + wallMargin;
        float maxX = roomCenter.x + roomSize.x * 0.5f - wallMargin;
        float minZ = roomCenter.z - roomSize.y * 0.5f + wallMargin;
        float maxZ = roomCenter.z + roomSize.y * 0.5f - wallMargin;

        liquidCountMin = Mathf.Clamp(liquidCountMin, 1, 30);
        liquidCountMax = Mathf.Clamp(liquidCountMax, liquidCountMin, 30);
        int count = Random.Range(liquidCountMin, liquidCountMax + 1);

        List<Vector3> placedPositions = new List<Vector3>();

        for (int i = 0; i < count; i++)
        {
            Vector3 spawnPosition = Vector3.zero;
            bool found = false;

            for (int spacingPass = 0; spacingPass < 4 && !found; spacingPass++)
            {
                float requiredDistance = minDistanceBetweenLiquids * (
                    spacingPass == 0 ? 1.00f :
                    spacingPass == 1 ? 0.65f :
                    spacingPass == 2 ? 0.35f : 0f);

                for (int attempt = 0; attempt < maxRetries; attempt++)
                {
                    float x = Random.Range(minX, maxX);
                    float z = Random.Range(minZ, maxZ);
                    Vector3 candidate = new Vector3(x, 0f, z);

                    Vector3 position;
                    if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                        position = new Vector3(hit.position.x, hit.position.y + spawnHeightOffset, hit.position.z);
                    else
                        position = new Vector3(candidate.x, roomCenter.y + spawnHeightOffset, candidate.z);

                    bool tooClose = false;
                    foreach (Vector3 placed in placedPositions)
                    {
                        if (Vector3.Distance(position, placed) < requiredDistance)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (tooClose) continue;

                    spawnPosition = position;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                Debug.LogWarning($"[LiquidRandomizer] Could not place liquid {i}.");
                continue;
            }

            GameObject prefab = liquidPrefabs[Random.Range(0, liquidPrefabs.Length)];
            float yaw = Random.Range(0f, 360f);
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;

            GameObject spawned = Instantiate(prefab, spawnPosition, rotation, liquidParent);

            float scl = Random.Range(Mathf.Min(scaleMin, scaleMax), Mathf.Max(scaleMin, scaleMax));
            Vector3 origScale = spawned.transform.localScale;
            spawned.transform.localScale = new Vector3(origScale.x * scl, origScale.y, origScale.z * scl);

            spawned.tag = "Liquid";

            ApplyRandomMaterial(spawned);

            if (spawned.TryGetComponent(out MetaballLiquidFloorContact floorContact))
                floorContact.ContactOffset = floorSinkOffset;

            _spawned.Add(spawned);
            placedPositions.Add(spawnPosition);
        }

        Debug.Log($"[LiquidRandomizer] Spawned {_spawned.Count}/{count} liquids.");
    }

    void ApplyRandomMaterial(GameObject spawned)
    {
        if (liquidMaterials == null || liquidMaterials.Length == 0) return;

        Material mat = liquidMaterials[Random.Range(0, liquidMaterials.Length)];
        if (mat == null) return;

        Renderer[] renderers = spawned.GetComponentsInChildren<Renderer>(false);
        foreach (Renderer r in renderers)
            r.sharedMaterial = mat;
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => Randomize();

    [ContextMenu("Clear All Liquids")]
    public void ClearAll()
    {
        GameObject[] existingLiquids = GameObject.FindGameObjectsWithTag("Liquid");
        foreach (GameObject liquid in existingLiquids)
        {
            if (Application.isPlaying) Destroy(liquid);
            else DestroyImmediate(liquid);
        }
        _spawned.Clear();
        Debug.Log("[LiquidRandomizer] All liquids cleared.");
    }
}
