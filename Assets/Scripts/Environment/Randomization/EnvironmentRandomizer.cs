using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class EnvironmentRandomizer : MonoBehaviour
{
    [System.Serializable]
    public class RandomizationTarget
    {
        public Transform target;
        public bool randomizeYaw = true;
        public bool useQuarterTurns = true;
        public Vector2 footprintOverride = Vector2.zero;
        public float clearancePadding = 0.15f;
        public float reservedRadiusOverride = 0f;
    }

    [Header("Bounds")]
    public Collider floorCollider;
    public Renderer floorRenderer;
    public Transform fallbackBoundsTransform;
    public float roomPadding = 0.45f;

    [Header("Targets")]
    public Transform targetRoot;
    public bool includeInactiveChildren;
    public List<RandomizationTarget> targets = new List<RandomizationTarget>();

    [Header("Reserved Areas")]
    public Transform reservedTransform;
    public float reservedTransformRadius = 1.1f;

    [Header("Placement")]
    public int placementAttemptsPerTarget = 48;
    public bool keepOriginalYPosition = true;

    private readonly List<Transform> gatheredTargets = new List<Transform>();
    private readonly List<PlacedItem> placedItems = new List<PlacedItem>();

    struct PlacedItem
    {
        public Vector3 position;
        public float radius;
    }

    [ContextMenu("Apply Randomization")]
    public void ApplyRandomization()
    {
        if (!TryGetPlacementBounds(out Bounds placementBounds)) {
            Debug.LogWarning($"{name}: EnvironmentRandomizer could not determine floor bounds. Assign floorCollider or floorRenderer.");
            return;
        }

        GatherTargets();
        placedItems.Clear();

        if (reservedTransform != null) {
            placedItems.Add(new PlacedItem {
                position = reservedTransform.position,
                radius = Mathf.Max(0.1f, reservedTransformRadius)
            });
        }

        for (int i = 0; i < gatheredTargets.Count; i++) {
            Transform target = gatheredTargets[i];
            RandomizationTarget config = FindConfig(target);
            if (config == null || config.target == null) {
                config = new RandomizationTarget { target = target };
            }

            PlaceTarget(config, placementBounds);
        }
    }

    void GatherTargets()
    {
        gatheredTargets.Clear();

        for (int i = 0; i < targets.Count; i++) {
            Transform target = targets[i] != null ? targets[i].target : null;
            if (target != null && !gatheredTargets.Contains(target)) {
                gatheredTargets.Add(target);
            }
        }

        if (gatheredTargets.Count > 0 || targetRoot == null) {
            return;
        }

        Transform[] children = targetRoot.GetComponentsInChildren<Transform>(includeInactiveChildren);
        for (int i = 0; i < children.Length; i++) {
            Transform child = children[i];
            if (child == targetRoot || child.parent != targetRoot) {
                continue;
            }

            gatheredTargets.Add(child);
        }
    }

    RandomizationTarget FindConfig(Transform target)
    {
        for (int i = 0; i < targets.Count; i++) {
            if (targets[i] != null && targets[i].target == target) {
                return targets[i];
            }
        }

        return null;
    }

    void PlaceTarget(RandomizationTarget config, Bounds placementBounds)
    {
        Transform target = config.target;
        float radius = ComputePlacementRadius(config);
        float innerPadding = Mathf.Max(0f, roomPadding + radius + config.clearancePadding);
        float minX = placementBounds.min.x + innerPadding;
        float maxX = placementBounds.max.x - innerPadding;
        float minZ = placementBounds.min.z + innerPadding;
        float maxZ = placementBounds.max.z - innerPadding;

        if (minX >= maxX || minZ >= maxZ) {
            Debug.LogWarning($"{name}: Randomization bounds are too tight for {target.name}. Reduce roomPadding or object padding.");
            return;
        }

        Vector3 originalPosition = target.position;
        Quaternion originalRotation = target.rotation;

        for (int attempt = 0; attempt < Mathf.Max(1, placementAttemptsPerTarget); attempt++) {
            float yaw = originalRotation.eulerAngles.y;
            if (config.randomizeYaw) {
                yaw = config.useQuarterTurns ? 90f * Random.Range(0, 4) : Random.Range(0f, 360f);
            }

            Vector3 candidate = new Vector3(
                Random.Range(minX, maxX),
                keepOriginalYPosition ? originalPosition.y : placementBounds.center.y,
                Random.Range(minZ, maxZ)
            );

            if (OverlapsExisting(candidate, radius)) {
                continue;
            }

            target.SetPositionAndRotation(candidate, Quaternion.Euler(originalRotation.eulerAngles.x, yaw, originalRotation.eulerAngles.z));
            placedItems.Add(new PlacedItem {
                position = candidate,
                radius = radius
            });
            return;
        }

        target.SetPositionAndRotation(originalPosition, originalRotation);
        placedItems.Add(new PlacedItem {
            position = originalPosition,
            radius = radius
        });
        Debug.LogWarning($"{name}: Failed to randomize {target.name} without overlap. Keeping its original position.");
    }

    bool OverlapsExisting(Vector3 candidate, float radius)
    {
        float radiusWithMargin = Mathf.Max(0.05f, radius);
        for (int i = 0; i < placedItems.Count; i++) {
            float requiredDistance = radiusWithMargin + placedItems[i].radius;
            Vector2 a = new Vector2(candidate.x, candidate.z);
            Vector2 b = new Vector2(placedItems[i].position.x, placedItems[i].position.z);
            if ((a - b).sqrMagnitude < requiredDistance * requiredDistance) {
                return true;
            }
        }

        return false;
    }

    float ComputePlacementRadius(RandomizationTarget config)
    {
        if (config.reservedRadiusOverride > 0f) {
            return config.reservedRadiusOverride;
        }

        if (config.footprintOverride.x > 0f || config.footprintOverride.y > 0f) {
            return Mathf.Max(config.footprintOverride.x, config.footprintOverride.y) * 0.5f;
        }

        Bounds bounds = default;
        bool hasBounds = false;

        Collider[] colliders = config.target.GetComponentsInChildren<Collider>(includeInactiveChildren);
        for (int i = 0; i < colliders.Length; i++) {
            if (!hasBounds) {
                bounds = colliders[i].bounds;
                hasBounds = true;
            }
            else {
                bounds.Encapsulate(colliders[i].bounds);
            }
        }

        if (!hasBounds) {
            Renderer[] renderers = config.target.GetComponentsInChildren<Renderer>(includeInactiveChildren);
            for (int i = 0; i < renderers.Length; i++) {
                if (!hasBounds) {
                    bounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }
        }

        if (!hasBounds) {
            Vector3 scale = config.target.lossyScale;
            return Mathf.Max(0.2f, Mathf.Max(scale.x, scale.z) * 0.5f);
        }

        return Mathf.Max(0.2f, Mathf.Max(bounds.extents.x, bounds.extents.z));
    }

    bool TryGetPlacementBounds(out Bounds placementBounds)
    {
        if (floorCollider != null) {
            placementBounds = floorCollider.bounds;
            return true;
        }

        if (floorRenderer != null) {
            placementBounds = floorRenderer.bounds;
            return true;
        }

        if (fallbackBoundsTransform != null) {
            if (fallbackBoundsTransform.TryGetComponent(out Collider fallbackCollider)) {
                placementBounds = fallbackCollider.bounds;
                return true;
            }

            if (fallbackBoundsTransform.TryGetComponent(out Renderer fallbackRenderer)) {
                placementBounds = fallbackRenderer.bounds;
                return true;
            }

            placementBounds = new Bounds(fallbackBoundsTransform.position, fallbackBoundsTransform.lossyScale);
            return true;
        }

        placementBounds = default;
        return false;
    }

    void OnDrawGizmosSelected()
    {
        if (!TryGetPlacementBounds(out Bounds bounds)) {
            return;
        }

        Vector3 center = bounds.center;
        Vector3 size = bounds.size;
        float padding = Mathf.Max(0f, roomPadding * 2f);
        size.x = Mathf.Max(0.1f, size.x - padding);
        size.z = Mathf.Max(0.1f, size.z - padding);
        center.y += 0.05f;

        Gizmos.color = new Color(0.2f, 0.85f, 0.95f, 0.5f);
        Gizmos.DrawWireCube(center, size);

        if (reservedTransform != null) {
            Gizmos.color = new Color(1f, 0.65f, 0.15f, 0.5f);
            Gizmos.DrawWireSphere(reservedTransform.position, reservedTransformRadius);
        }
    }
}
