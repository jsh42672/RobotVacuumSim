using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct SerializableRect
{
    public float x;
    public float y;
    public float width;
    public float height;

    public SerializableRect(Rect rect)
    {
        x = rect.x;
        y = rect.y;
        width = rect.width;
        height = rect.height;
    }
}

[Serializable]
public struct SerializableVector2
{
    public float x;
    public float y;

    public SerializableVector2(Vector2 value)
    {
        x = value.x;
        y = value.y;
    }
}

[Serializable]
public sealed class RobotViewLiquidDetection
{
    public string label;
    public string objectName;
    public Vector3 worldPosition;
    public Color debugColor;
    public SerializableRect pixelRect;
    public SerializableRect normalizedRect;
    public SerializableVector2[] normalizedPolygon;
}

public sealed class RobotViewAnalysisResult
{
    public int width;
    public int height;
    public Texture2D maskTexture;
    public readonly List<RobotViewLiquidDetection> detections = new List<RobotViewLiquidDetection>();
}

public sealed class RobotViewGroundTruthAnalyzer : IDisposable
{
    private const string LiquidTag = "Liquid";
    private readonly LiquidMeshGroundTruthRenderer meshRenderer = new LiquidMeshGroundTruthRenderer();

    private GameObject[] cachedLiquidObjects = System.Array.Empty<GameObject>();
    private float liquidCacheTime = -999f;
    private const float LiquidCacheTtl = 1.0f; // 1초마다 갱신 (씬 변경 대응)

    public RobotViewAnalysisResult Analyze(Camera robotCamera, RenderTexture sourceTexture, bool logEnabled = false)
    {
        RobotViewAnalysisResult result = new RobotViewAnalysisResult();
        if (robotCamera == null || sourceTexture == null) {
            return result;
        }

        int width = Mathf.Max(1, sourceTexture.width);
        int height = Mathf.Max(1, sourceTexture.height);
        result.width = width;
        result.height = height;

        result.maskTexture = meshRenderer.Render(robotCamera, width, height, logEnabled);

        GameObject[] liquidObjects = FindTaggedLiquidObjects();
        for (int i = 0; i < liquidObjects.Length; i++) {
            GameObject liquidObject = liquidObjects[i];
            if (liquidObject == null || !liquidObject.activeInHierarchy) {
                continue;
            }

            if (!TryGetRendererBounds(liquidObject, out Bounds bounds)) {
                continue;
            }

            if (!ProjectBoundsToRect(robotCamera, bounds, width, height, out Rect pixelRect)) {
                continue;
            }

            if (pixelRect.width <= 1f || pixelRect.height <= 1f) {
                continue;
            }

            Color debugColor = ResolveDebugColor(liquidObject, i);
            RobotViewLiquidDetection detection = new RobotViewLiquidDetection {
                label = ResolveLabel(liquidObject),
                objectName = liquidObject.name,
                worldPosition = bounds.center,
                debugColor = debugColor,
                pixelRect = new SerializableRect(pixelRect),
                normalizedRect = new SerializableRect(new Rect(
                    pixelRect.x / width,
                    pixelRect.y / height,
                    pixelRect.width / width,
                    pixelRect.height / height
                )),
                normalizedPolygon = null
            };

            result.detections.Add(detection);
        }

        return result;
    }

    // 가장 최근 GT readback이 완료된 Unity 프레임 번호 (-1 = 아직 없음)
    public int LastGTReadbackFrame => meshRenderer.LastReadbackFrame;

    public void InvalidateLiquidCache() => liquidCacheTime = -999f;

    public void Dispose()
    {
        meshRenderer.Dispose();
    }

    GameObject[] FindTaggedLiquidObjects()
    {
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (now - liquidCacheTime < LiquidCacheTtl && cachedLiquidObjects != null)
            return cachedLiquidObjects;

        try {
            cachedLiquidObjects = GameObject.FindGameObjectsWithTag(LiquidTag);
            liquidCacheTime = now;
            return cachedLiquidObjects;
        }
        catch (UnityException) {
            return Array.Empty<GameObject>();
        }
    }

    bool TryGetRendererBounds(GameObject root, out Bounds bounds)
    {
        bounds = default;
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        bool hasBounds = false;

        for (int i = 0; i < renderers.Length; i++) {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled) {
                continue;
            }

            if (!hasBounds) {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds;
    }

    bool ProjectBoundsToRect(Camera camera, Bounds bounds, int width, int height, out Rect pixelRect)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        Vector3[] corners = {
            new Vector3(min.x, min.y, min.z), new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z)
        };

        float minX = width;
        float minY = height;
        float maxX = 0f;
        float maxY = 0f;
        bool hasVisiblePoint = false;

        for (int i = 0; i < corners.Length; i++) {
            Vector3 viewport = camera.WorldToViewportPoint(corners[i]);
            if (viewport.z <= 0f) {
                continue;
            }

            hasVisiblePoint = true;
            float x = Mathf.Clamp01(viewport.x) * width;
            float y = Mathf.Clamp01(viewport.y) * height;
            minX = Mathf.Min(minX, x);
            minY = Mathf.Min(minY, y);
            maxX = Mathf.Max(maxX, x);
            maxY = Mathf.Max(maxY, y);
        }

        pixelRect = hasVisiblePoint ? Rect.MinMaxRect(minX, minY, maxX, maxY) : Rect.zero;
        return hasVisiblePoint;
    }

    Color ResolveDebugColor(GameObject liquidObject, int index)
    {
        Renderer renderer = liquidObject.GetComponentInChildren<Renderer>(false);
        if (renderer != null && renderer.sharedMaterial != null) {
            Material material = renderer.sharedMaterial;
            if (material.HasProperty("_BaseColor")) {
                Color color = material.GetColor("_BaseColor");
                color.a = 1f;
                return color;
            }

            if (material.HasProperty("_Color")) {
                Color color = material.GetColor("_Color");
                color.a = 1f;
                return color;
            }
        }

        Color[] fallbackColors = {
            new Color(0.2f, 0.85f, 1f, 1f),
            new Color(1f, 0.95f, 0.25f, 1f),
            new Color(1f, 0.4f, 0.15f, 1f),
            new Color(0.45f, 1f, 0.55f, 1f)
        };
        return fallbackColors[Mathf.Abs(index) % fallbackColors.Length];
    }

    string ResolveLabel(GameObject liquidObject)
    {
        string objectName = liquidObject != null ? liquidObject.name : LiquidTag;
        if (objectName.Contains("Water")) return "Water";
        if (objectName.Contains("Milk")) return "Milk";
        if (objectName.Contains("Honey")) return "Honey";
        if (objectName.Contains("Aloe")) return "Aloe";
        return LiquidTag;
    }
}
