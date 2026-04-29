using UnityEngine;

public class DecalLiquidSceneDemo : MonoBehaviour
{
    [Header("References")]
    public LiquidDecalPuddle puddlePrefab;
    public Material[] decalMaterials;
    public Transform center;

    [Header("Demo Spawn")]
    public bool spawnOnStart = true;
    public bool clearPreviousDemoPuddles = true;
    public Vector3[] offsets =
    {
        new Vector3(-1.2f, 0f, -0.7f),
        new Vector3(0.6f, 0f, -0.4f),
        new Vector3(-0.4f, 0f, 0.9f),
        new Vector3(1.25f, 0f, 0.85f)
    };

    private LiquidDecalSpawner spawner;

    void Awake()
    {
        spawner = GetComponent<LiquidDecalSpawner>();
        if (spawner == null)
        {
            spawner = gameObject.AddComponent<LiquidDecalSpawner>();
        }

        SyncSpawnerReferences();
    }

    void Start()
    {
        if (spawnOnStart)
        {
            SpawnDemoPuddles();
        }
    }

    [ContextMenu("Spawn Demo Puddles")]
    public void SpawnDemoPuddles()
    {
        SyncSpawnerReferences();

        if (spawner == null || puddlePrefab == null)
        {
            Debug.LogWarning("DecalLiquidSceneDemo needs a puddlePrefab before spawning demo puddles.");
            return;
        }

        if (clearPreviousDemoPuddles)
        {
            ClearDemoChildren();
        }

        Vector3 basePosition = center != null ? center.position : transform.position;
        int count = Mathf.Min(offsets.Length, 4);

        for (int i = 0; i < count; i++)
        {
            DecalLiquidType type = (DecalLiquidType)i;
            float width = i == 0 ? 1.2f : 0.58f;
            float height = i == 0 ? 1.0f : 0.42f;
            LiquidDecalPuddle puddle = spawner.Spawn(basePosition + offsets[i], type, width, height);

            if (puddle != null)
            {
                puddle.name = $"DecalPuddle_{type}";
                puddle.transform.SetParent(transform, true);
            }
        }
    }

    void SyncSpawnerReferences()
    {
        if (spawner == null)
        {
            return;
        }

        spawner.puddlePrefab = puddlePrefab;
        spawner.decalMaterials = decalMaterials;
    }

    void ClearDemoChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (!child.name.StartsWith("DecalPuddle_"))
            {
                continue;
            }

            Destroy(child.gameObject);
        }
    }
}
