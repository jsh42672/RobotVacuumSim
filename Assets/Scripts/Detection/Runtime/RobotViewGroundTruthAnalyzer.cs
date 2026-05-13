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

public sealed class RobotViewGroundTruthAnalyzer
{
    private const string LiquidTag = "Liquid";
    private readonly List<Vector2> polygonBuffer = new List<Vector2>(8);
    private Color32[] maskPixels;
    private Texture2D maskTexture;

    public RobotViewAnalysisResult Analyze(Camera robotCamera, RenderTexture sourceTexture)
    {
        RobotViewAnalysisResult result = new RobotViewAnalysisResult();
        if (robotCamera == null || sourceTexture == null) {
            return result;
        }

        int width = Mathf.Max(1, sourceTexture.width);
        int height = Mathf.Max(1, sourceTexture.height);

        EnsureMaskTexture(width, height);
        ClearMaskPixels();

        result.width = width;
        result.height = height;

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

            BuildRectPolygon(pixelRect, polygonBuffer);
            Color debugColor = ResolveDebugColor(liquidObject, i);
            FillPolygon(polygonBuffer, width, height, MakeMaskColor(debugColor));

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
                normalizedPolygon = BuildNormalizedPolygon(polygonBuffer, width, height)
            };

            result.detections.Add(detection);
        }

        maskTexture.SetPixels32(maskPixels);
        maskTexture.Apply(false, false);
        result.maskTexture = maskTexture;
        return result;
    }

    GameObject[] FindTaggedLiquidObjects()
    {
        try {
            return GameObject.FindGameObjectsWithTag(LiquidTag);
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

    void BuildRectPolygon(Rect rect, List<Vector2> polygon)
    {
        polygon.Clear();
        polygon.Add(new Vector2(rect.xMin, rect.yMin));
        polygon.Add(new Vector2(rect.xMax, rect.yMin));
        polygon.Add(new Vector2(rect.xMax, rect.yMax));
        polygon.Add(new Vector2(rect.xMin, rect.yMax));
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

    void EnsureMaskTexture(int width, int height)
    {
        if (maskTexture != null && maskTexture.width == width && maskTexture.height == height && maskPixels != null && maskPixels.Length == width * height) {
            return;
        }

        maskTexture = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
        maskTexture.name = "RobotViewMaskRuntime";
        maskTexture.wrapMode = TextureWrapMode.Clamp;
        maskTexture.filterMode = FilterMode.Point;
        maskPixels = new Color32[width * height];
    }

    void ClearMaskPixels()
    {
        if (maskPixels == null) {
            return;
        }

        Array.Clear(maskPixels, 0, maskPixels.Length);
    }

    void FillPolygon(List<Vector2> polygon, int width, int height, Color32 color)
    {
        Rect bounds = GetPixelRect(polygon, width, height);
        int minX = Mathf.Clamp(Mathf.FloorToInt(bounds.xMin), 0, width - 1);
        int maxX = Mathf.Clamp(Mathf.CeilToInt(bounds.xMax), 0, width - 1);
        int minY = Mathf.Clamp(Mathf.FloorToInt(bounds.yMin), 0, height - 1);
        int maxY = Mathf.Clamp(Mathf.CeilToInt(bounds.yMax), 0, height - 1);

        for (int y = minY; y <= maxY; y++) {
            for (int x = minX; x <= maxX; x++) {
                if (!IsPointInsidePolygon(polygon, new Vector2(x + 0.5f, y + 0.5f))) {
                    continue;
                }

                int pixelIndex = y * width + x;
                maskPixels[pixelIndex] = Blend(maskPixels[pixelIndex], color);
            }
        }
    }

    Rect GetPixelRect(List<Vector2> polygon, int width, int height)
    {
        float minX = width;
        float minY = height;
        float maxX = 0f;
        float maxY = 0f;

        for (int i = 0; i < polygon.Count; i++) {
            Vector2 point = polygon[i];
            minX = Mathf.Min(minX, point.x);
            minY = Mathf.Min(minY, point.y);
            maxX = Mathf.Max(maxX, point.x);
            maxY = Mathf.Max(maxY, point.y);
        }

        return Rect.MinMaxRect(minX, minY, maxX, maxY);
    }

    bool IsPointInsidePolygon(List<Vector2> polygon, Vector2 point)
    {
        bool inside = false;
        int j = polygon.Count - 1;

        for (int i = 0; i < polygon.Count; j = i++) {
            Vector2 a = polygon[i];
            Vector2 b = polygon[j];

            bool intersects = ((a.y > point.y) != (b.y > point.y)) &&
                (point.x < (b.x - a.x) * (point.y - a.y) / Mathf.Max(0.0001f, b.y - a.y) + a.x);

            if (intersects) {
                inside = !inside;
            }
        }

        return inside;
    }

    SerializableVector2[] BuildNormalizedPolygon(List<Vector2> polygon, int width, int height)
    {
        SerializableVector2[] normalized = new SerializableVector2[polygon.Count];
        for (int i = 0; i < polygon.Count; i++) {
            normalized[i] = new SerializableVector2(new Vector2(
                polygon[i].x / width,
                polygon[i].y / height
            ));
        }

        return normalized;
    }

    Color32 MakeMaskColor(Color color)
    {
        Color maskColor = color;
        maskColor.a = 0.32f;
        return maskColor;
    }

    Color32 Blend(Color32 bottom, Color32 top)
    {
        float topAlpha = top.a / 255f;
        float bottomAlpha = bottom.a / 255f;
        float outAlpha = topAlpha + bottomAlpha * (1f - topAlpha);

        if (outAlpha <= 0.0001f) {
            return new Color32(0, 0, 0, 0);
        }

        float outR = (top.r / 255f * topAlpha + bottom.r / 255f * bottomAlpha * (1f - topAlpha)) / outAlpha;
        float outG = (top.g / 255f * topAlpha + bottom.g / 255f * bottomAlpha * (1f - topAlpha)) / outAlpha;
        float outB = (top.b / 255f * topAlpha + bottom.b / 255f * bottomAlpha * (1f - topAlpha)) / outAlpha;

        return new Color(outR, outG, outB, outAlpha);
    }
}
