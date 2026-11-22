using UnityEngine;

public readonly struct OnnxSmokePoseMeasurement
{
    public readonly float cameraDistance;
    public readonly Rect viewportBounds;
    public readonly float viewportCenterX;
    public readonly float viewportCenterY;
    public readonly float centerError;
    public readonly float projectedArea;
    public readonly bool clippedByViewport;

    OnnxSmokePoseMeasurement(Rect viewportBounds, float cameraDistance)
    {
        this.cameraDistance = cameraDistance;
        this.viewportBounds = viewportBounds;
        viewportCenterX = viewportBounds.center.x;
        viewportCenterY = viewportBounds.center.y;
        centerError = Vector2.Distance(viewportBounds.center, new Vector2(0.5f, 0.5f));
        projectedArea = Mathf.Max(0f, viewportBounds.width) * Mathf.Max(0f, viewportBounds.height);
        clippedByViewport = viewportBounds.xMin < 0f
            || viewportBounds.yMin < 0f
            || viewportBounds.xMax > 1f
            || viewportBounds.yMax > 1f;
    }

    public static OnnxSmokePoseMeasurement FromViewportRect(Rect viewportBounds, float cameraDistance)
    {
        return new OnnxSmokePoseMeasurement(viewportBounds, cameraDistance);
    }

    public static bool TryMeasure(Camera camera, Bounds worldBounds, out OnnxSmokePoseMeasurement measurement)
    {
        measurement = default;
        if (camera == null) {
            return false;
        }

        Vector3 center = worldBounds.center;
        Vector3 extents = worldBounds.extents;
        float minX = float.PositiveInfinity;
        float minY = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float maxY = float.NegativeInfinity;

        for (int x = -1; x <= 1; x += 2) {
            for (int y = -1; y <= 1; y += 2) {
                for (int z = -1; z <= 1; z += 2) {
                    Vector3 corner = center + Vector3.Scale(extents, new Vector3(x, y, z));
                    Vector3 viewport = camera.WorldToViewportPoint(corner);
                    if (viewport.z <= 0f) {
                        return false;
                    }

                    minX = Mathf.Min(minX, viewport.x);
                    minY = Mathf.Min(minY, viewport.y);
                    maxX = Mathf.Max(maxX, viewport.x);
                    maxY = Mathf.Max(maxY, viewport.y);
                }
            }
        }

        float distance = camera.WorldToViewportPoint(center).z;
        measurement = FromViewportRect(Rect.MinMaxRect(minX, minY, maxX, maxY), distance);
        return true;
    }
}
