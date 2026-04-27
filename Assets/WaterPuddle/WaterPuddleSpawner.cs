using UnityEngine;
using UnityEngine.Events;

[System.Serializable]
public class WaterPuddleSpawnedEvent : UnityEvent<WaterPuddle> { }

[DisallowMultipleComponent]
public class WaterPuddleSpawner : MonoBehaviour
{
    public Camera raycastCamera;
    public LayerMask surfaceMask = ~0;
    public Transform puddleParent;
    public Material materialTemplate;

    [Header("Spawn Input")]
    public bool allowMouseSpawn = true;
    public KeyCode spawnKey = KeyCode.Mouse0;
    public float rayDistance = 100f;

    [Header("Puddle Defaults")]
    public float defaultSize = 1f;
    [Range(0f, 1f)] public float defaultOpacity = 0.38f;
    public float defaultSpreadDuration = 0.35f;

    [Header("Hit Offset")]
    public float floorOffset = 0.002f;

    public WaterPuddleSpawnedEvent onPuddleSpawned;

    public static WaterPuddleSpawner DefaultSpawner { get; private set; }

    void Awake()
    {
        if (DefaultSpawner == null) {
            DefaultSpawner = this;
        }

        if (raycastCamera == null) {
            raycastCamera = Camera.main;
        }
    }

    void OnDestroy()
    {
        if (DefaultSpawner == this) {
            DefaultSpawner = null;
        }
    }

    void Update()
    {
        if (!allowMouseSpawn || !Input.GetKeyDown(spawnKey)) {
            return;
        }

        TrySpawnFromPointer();
    }

    public WaterPuddle SpawnPuddle(Vector3 worldPosition)
    {
        return SpawnPuddle(worldPosition, Vector3.up, defaultSize, defaultOpacity, defaultSpreadDuration);
    }

    public WaterPuddle SpawnPuddle(Vector3 worldPosition, Vector3 surfaceNormal)
    {
        return SpawnPuddle(worldPosition, surfaceNormal, defaultSize, defaultOpacity, defaultSpreadDuration);
    }

    public WaterPuddle SpawnPuddle(Vector3 worldPosition, Vector3 surfaceNormal, float size, float opacity)
    {
        return SpawnPuddle(worldPosition, surfaceNormal, size, opacity, defaultSpreadDuration);
    }

    public WaterPuddle SpawnPuddle(Vector3 worldPosition, Vector3 surfaceNormal, float size, float opacity, float spreadDuration)
    {
        Vector3 spawnPosition = worldPosition + surfaceNormal.normalized * floorOffset;
        WaterPuddle puddle = WaterPuddle.CreateAt(spawnPosition, surfaceNormal, size, opacity, spreadDuration, puddleParent, materialTemplate);
        onPuddleSpawned?.Invoke(puddle);
        return puddle;
    }

    public bool TrySpawnFromPointer()
    {
        Camera targetCamera = raycastCamera != null ? raycastCamera : Camera.main;
        if (targetCamera == null) {
            return false;
        }

        Ray ray = targetCamera.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, rayDistance, surfaceMask, QueryTriggerInteraction.Ignore)) {
            return false;
        }

        SpawnPuddle(hit.point, hit.normal);
        return true;
    }

    public static WaterPuddle SpawnAt(Vector3 worldPosition, Vector3 surfaceNormal, float size = 1f, float opacity = 0.38f, float spreadDuration = 0.35f, Transform parent = null, Material template = null)
    {
        if (DefaultSpawner != null) {
            return DefaultSpawner.SpawnPuddle(worldPosition, surfaceNormal, size, opacity, spreadDuration);
        }

        return WaterPuddle.CreateAt(worldPosition, surfaceNormal, size, opacity, spreadDuration, parent, template);
    }
}
