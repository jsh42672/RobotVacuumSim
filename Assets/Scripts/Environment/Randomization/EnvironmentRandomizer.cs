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
        public bool useQuarterTurns;
        public Vector2 footprintOverride = Vector2.zero;
        public float clearancePadding = 0.15f;
        public float reservedRadiusOverride = 0f;
        public bool preserveNeighborhood = true;
        public Vector2 localOffsetRange = new Vector2(0.75f, 0.75f);
        public float wallOffsetTolerance = 0.35f;
        public float maxYawJitter = 12f;
    }

    [Header("Bounds")]
    public Collider floorCollider;
    public Renderer floorRenderer;
    public string[] defaultFloorObjectNames = { "Plane", "Plane (1)" };
    public Transform fallbackBoundsTransform;
    public float roomPadding = 0.45f;

    [Header("Targets")]
    public Transform targetRoot;
    public bool includeInactiveChildren;
    public bool autoCollectSceneRootTargets = true;
    public bool filterAutoCollectedRootsByName = true;
    public string[] autoCollectNameKeywords = {
        "SchoolChair",
        "SchoolDesk",
        "metal_office_desk",
        "Chair",
        "Desk",
        "Table"
    };
    public List<string> excludedRootNames = new List<string>();
    public List<RandomizationTarget> targets = new List<RandomizationTarget>();

    [Header("Reserved Areas")]
    public Transform reservedTransform;
    public float reservedTransformRadius = 1.1f;

    [Header("Placement")]
    public int placementAttemptsPerTarget = 48;
    public bool keepOriginalYPosition = true;
    public float wallAnchorThreshold = 1.1f;
    public Vector2 defaultLocalOffsetRange = new Vector2(0.75f, 0.75f);
    public float defaultMaxYawJitter = 12f;

    private readonly List<Transform> gatheredTargets = new List<Transform>();
    private readonly List<PlacedItem> placedItems = new List<PlacedItem>();
    private readonly Dictionary<Transform, AnchorData> anchorCache = new Dictionary<Transform, AnchorData>();

    struct PlacedItem
    {
        public Vector3 position;
        public float radius;
    }

    struct AnchorData
    {
        public Vector3 position;
        public Quaternion rotation;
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
            if (gatheredTargets.Count > 0 || !autoCollectSceneRootTargets) {
                return;
            }
        }

        if (targetRoot == null && autoCollectSceneRootTargets) {
            GameObject[] rootObjects = gameObject.scene.GetRootGameObjects();
            for (int i = 0; i < rootObjects.Length; i++) {
                Transform root = rootObjects[i].transform;
                if (ShouldExcludeRoot(root)) {
                    continue;
                }

                if (!ShouldIncludeAutoCollectedRoot(root)) {
                    continue;
                }

                if (!gatheredTargets.Contains(root)) {
                    gatheredTargets.Add(root);
                }
            }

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

    bool ShouldExcludeRoot(Transform root)
    {
        if (root == null || root == transform) {
            return true;
        }

        if (!root.gameObject.activeSelf) {
            return true;
        }

        if (root.name.StartsWith("__")) {
            return true;
        }

        if (root.GetComponentInChildren<Canvas>(true) != null
            || root.GetComponentInChildren<UnityEngine.EventSystems.EventSystem>(true) != null) {
            return true;
        }

        if (reservedTransform != null && (root == reservedTransform || root.IsChildOf(reservedTransform))) {
            return true;
        }

        if (floorCollider != null && (root == floorCollider.transform || root.IsChildOf(floorCollider.transform))) {
            return true;
        }

        if (floorRenderer != null && (root == floorRenderer.transform || root.IsChildOf(floorRenderer.transform))) {
            return true;
        }

        if (IsDefaultFloorRoot(root)) {
            return true;
        }

        for (int i = 0; i < excludedRootNames.Count; i++) {
            if (!string.IsNullOrWhiteSpace(excludedRootNames[i]) && root.name == excludedRootNames[i]) {
                return true;
            }
        }

        return false;
    }

    bool ShouldIncludeAutoCollectedRoot(Transform root)
    {
        if (!filterAutoCollectedRootsByName) {
            return true;
        }

        if (autoCollectNameKeywords == null || autoCollectNameKeywords.Length == 0) {
            return true;
        }

        for (int i = 0; i < autoCollectNameKeywords.Length; i++) {
            string keyword = autoCollectNameKeywords[i];
            if (!string.IsNullOrWhiteSpace(keyword)
                && root.name.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0) {
                return true;
            }
        }

        return false;
    }

    bool IsDefaultFloorRoot(Transform root)
    {
        if (root == null || defaultFloorObjectNames == null) {
            return false;
        }

        for (int i = 0; i < defaultFloorObjectNames.Length; i++) {
            if (!string.IsNullOrWhiteSpace(defaultFloorObjectNames[i]) && root.name == defaultFloorObjectNames[i]) {
                return true;
            }
        }

        return false;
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
        AnchorData anchor = GetOrCreateAnchor(target);

        for (int attempt = 0; attempt < Mathf.Max(1, placementAttemptsPerTarget); attempt++) {
            float yaw = ResolveYaw(config, anchor.rotation.eulerAngles.y);
            Vector3 candidate = ResolveCandidatePosition(config, placementBounds, minX, maxX, minZ, maxZ, originalPosition, anchor);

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

    Vector3 ResolveCandidatePosition(RandomizationTarget config, Bounds placementBounds, float minX, float maxX, float minZ, float maxZ, Vector3 originalPosition, AnchorData anchor)
    {
        Vector3 candidate;

        if (!config.preserveNeighborhood) {
            candidate = new Vector3(
                Random.Range(minX, maxX),
                keepOriginalYPosition ? originalPosition.y : placementBounds.center.y,
                Random.Range(minZ, maxZ)
            );
            return candidate;
        }

        Vector2 localRange = config.localOffsetRange == Vector2.zero ? defaultLocalOffsetRange : config.localOffsetRange;
        float distanceLeft = Mathf.Abs(anchor.position.x - placementBounds.min.x);
        float distanceRight = Mathf.Abs(placementBounds.max.x - anchor.position.x);
        float distanceBottom = Mathf.Abs(anchor.position.z - placementBounds.min.z);
        float distanceTop = Mathf.Abs(placementBounds.max.z - anchor.position.z);

        bool nearLeft = distanceLeft <= wallAnchorThreshold;
        bool nearRight = distanceRight <= wallAnchorThreshold;
        bool nearBottom = distanceBottom <= wallAnchorThreshold;
        bool nearTop = distanceTop <= wallAnchorThreshold;

        candidate = anchor.position;
        candidate.y = keepOriginalYPosition ? originalPosition.y : placementBounds.center.y;

        if (nearLeft || nearRight) {
            float anchoredX = nearLeft
                ? placementBounds.min.x + Mathf.Clamp(distanceLeft, roomPadding, roomPadding + config.wallOffsetTolerance)
                : placementBounds.max.x - Mathf.Clamp(distanceRight, roomPadding, roomPadding + config.wallOffsetTolerance);
            candidate.x = anchoredX;
            candidate.z = anchor.position.z + Random.Range(-localRange.y, localRange.y);
        }
        else {
            candidate.x = anchor.position.x + Random.Range(-localRange.x, localRange.x);
        }

        if (nearBottom || nearTop) {
            float anchoredZ = nearBottom
                ? placementBounds.min.z + Mathf.Clamp(distanceBottom, roomPadding, roomPadding + config.wallOffsetTolerance)
                : placementBounds.max.z - Mathf.Clamp(distanceTop, roomPadding, roomPadding + config.wallOffsetTolerance);
            candidate.z = anchoredZ;
            if (!(nearLeft || nearRight)) {
                candidate.x = anchor.position.x + Random.Range(-localRange.x, localRange.x);
            }
        }
        else if (!(nearLeft || nearRight)) {
            candidate.z = anchor.position.z + Random.Range(-localRange.y, localRange.y);
        }

        candidate.x = Mathf.Clamp(candidate.x, minX, maxX);
        candidate.z = Mathf.Clamp(candidate.z, minZ, maxZ);
        return candidate;
    }

    float ResolveYaw(RandomizationTarget config, float anchorYaw)
    {
        if (!config.randomizeYaw) {
            return anchorYaw;
        }

        if (config.useQuarterTurns) {
            int[] offsets = { -90, 0, 90, 180 };
            return anchorYaw + offsets[Random.Range(0, offsets.Length)];
        }

        float yawJitter = config.maxYawJitter > 0f ? config.maxYawJitter : defaultMaxYawJitter;
        return anchorYaw + Random.Range(-yawJitter, yawJitter);
    }

    AnchorData GetOrCreateAnchor(Transform target)
    {
        if (anchorCache.TryGetValue(target, out AnchorData cachedAnchor)) {
            return cachedAnchor;
        }

        cachedAnchor = new AnchorData {
            position = target.position,
            rotation = target.rotation
        };
        anchorCache[target] = cachedAnchor;
        return cachedAnchor;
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

    public bool TryGetPlacementBounds(out Bounds placementBounds)
    {
        if (TryGetDefaultFloorBounds(out placementBounds)) {
            return true;
        }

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

    bool TryGetDefaultFloorBounds(out Bounds placementBounds)
    {
        placementBounds = default;

        if (defaultFloorObjectNames == null || defaultFloorObjectNames.Length == 0) {
            return false;
        }

        bool hasBounds = false;
        for (int i = 0; i < defaultFloorObjectNames.Length; i++) {
            string floorName = defaultFloorObjectNames[i];
            if (string.IsNullOrWhiteSpace(floorName)) {
                continue;
            }

            GameObject floorObject = SceneSearchUtils.Find(floorName);
            if (floorObject == null) {
                continue;
            }

            if (floorObject.TryGetComponent(out Collider foundCollider)) {
                if (!hasBounds) {
                    placementBounds = foundCollider.bounds;
                    hasBounds = true;
                }
                else {
                    placementBounds.Encapsulate(foundCollider.bounds);
                }

                if (floorCollider == null) {
                    floorCollider = foundCollider;
                }
                continue;
            }

            if (floorObject.TryGetComponent(out Renderer foundRenderer)) {
                if (!hasBounds) {
                    placementBounds = foundRenderer.bounds;
                    hasBounds = true;
                }
                else {
                    placementBounds.Encapsulate(foundRenderer.bounds);
                }

                if (floorRenderer == null) {
                    floorRenderer = foundRenderer;
                }
            }
        }

        return hasBounds;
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
