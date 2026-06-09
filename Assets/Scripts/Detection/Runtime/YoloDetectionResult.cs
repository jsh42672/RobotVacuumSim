using System;
using UnityEngine;

[Serializable]
public struct YoloDetectionResult
{
    public string label;
    public int classIndex;
    public float confidence;
    public Rect normalizedRect;
    public Rect pixelRect;
    public bool hasWorldPosition;
    public Vector3 worldPosition;

    public Vector2 NormalizedCenter => normalizedRect.center;
}
