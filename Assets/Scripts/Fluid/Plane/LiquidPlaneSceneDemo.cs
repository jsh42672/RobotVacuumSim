using UnityEngine;

public class LiquidPlaneSceneDemo : MonoBehaviour
{
    [Header("References")]
    public LiquidPlanePuddle puddlePrefab;
    public Material waterMaterial;
    public Transform center;

    [Header("Demo Spawn")]
    public bool spawnOnStart = true;
    public bool clearPreviousDemoPuddles = true;
    public bool ensureDirectionalLight = true;
    public Vector3[] offsets =
    {
        new Vector3(0.65f, 0f, -0.35f)
    };

    private LiquidPlaneSpawner spawner;

    void Awake()
    {
        spawner = GetComponent<LiquidPlaneSpawner>();
        if (spawner == null)
        {
            spawner = gameObject.AddComponent<LiquidPlaneSpawner>();
        }

        SyncSpawnerReferences();
        EnsureDirectionalLight();
    }

    void Start()
    {
        if (spawnOnStart)
        {
            SpawnDemoPuddles();
        }
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            SpawnDemoPuddles();
        }

        if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            ClearDemoChildren();
        }
    }

    [ContextMenu("Spawn Plane Water Puddle")]
    public void SpawnDemoPuddles()
    {
        SyncSpawnerReferences();

        if (clearPreviousDemoPuddles)
        {
            ClearDemoChildren();
        }

        Vector3 basePosition = center != null ? center.position : transform.position;
        foreach (Vector3 offset in offsets)
        {
            LiquidPlanePuddle puddle = spawner.Spawn(basePosition + offset, 0.85f, 0.55f);
            if (puddle == null)
            {
                continue;
            }

            puddle.name = "PlanePuddle_Water";
            puddle.transform.SetParent(transform, true);
        }
    }

    void SyncSpawnerReferences()
    {
        if (spawner == null)
        {
            return;
        }

        spawner.puddlePrefab = puddlePrefab;
        spawner.waterMaterial = waterMaterial;
    }

    void ClearDemoChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (!child.name.StartsWith("PlanePuddle_"))
            {
                continue;
            }

            Destroy(child.gameObject);
        }
    }

    void EnsureDirectionalLight()
    {
        if (!ensureDirectionalLight)
        {
            return;
        }

        Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach (Light light in lights)
        {
            if (light != null && light.type == LightType.Directional && light.enabled)
            {
                return;
            }
        }

        GameObject lightGO = new GameObject("DirectionalLight_PlaneWater");
        Light directionalLight = lightGO.AddComponent<Light>();
        directionalLight.type = LightType.Directional;
        directionalLight.intensity = 1.2f;
        directionalLight.color = new Color(1f, 0.98f, 0.95f);
        lightGO.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
        Debug.Log("[PlaneLiquid] Added Directional Light for transparent water highlight.");
    }
}
