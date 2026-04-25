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
    private readonly List<Vector2> polygonBuffer = new List<Vector2>(48);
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

        IReadOnlyList<LiquidInstanceController> instances = LiquidInstanceController.ActiveInstances;
        for (int i = 0; i < instances.Count; i++) {
            LiquidInstanceController instance = instances[i];
            if (instance == null || !instance.isActiveAndEnabled) {
                continue;
            }

            if (!instance.TryGetDebugFootprint(out LiquidDebugFootprint footprint)) {
                continue;
            }

            polygonBuffer.Clear();
            if (!ProjectFootprint(robotCamera, footprint, width, height, polygonBuffer)) {
                continue;
            }

            Rect pixelRect = GetPixelRect(polygonBuffer, width, height);
            if (pixelRect.width <= 1f || pixelRect.height <= 1f) {
                continue;
            }

            FillPolygon(polygonBuffer, width, height, MakeMaskColor(footprint.debugColor));

            RobotViewLiquidDetection detection = new RobotViewLiquidDetection {
                label = footprint.label,
                debugColor = footprint.debugColor,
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

    bool ProjectFootprint(Camera camera, LiquidDebugFootprint footprint, int width, int height, List<Vector2> polygon)
    {
        const int segmentCount = 28;
        bool hasVisiblePoint = false;

        Quaternion rotation = Quaternion.Euler(0f, footprint.rotationDegrees, 0f);

        for (int i = 0; i < segmentCount; i++) {
            float angle = (i / (float)segmentCount) * Mathf.PI * 2f;
            Vector3 local = new Vector3(
                Mathf.Cos(angle) * footprint.radiusX,
                0f,
                Mathf.Sin(angle) * footprint.radiusZ
            );

            Vector3 worldPoint = footprint.center + rotation * local;
            Vector3 viewport = camera.WorldToViewportPoint(worldPoint);

            if (viewport.z <= 0f) {
                continue;
            }

            hasVisiblePoint = true;
            polygon.Add(new Vector2(
                Mathf.Clamp01(viewport.x) * width,
                Mathf.Clamp01(viewport.y) * height
            ));
        }

        return hasVisiblePoint && polygon.Count >= 3;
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
