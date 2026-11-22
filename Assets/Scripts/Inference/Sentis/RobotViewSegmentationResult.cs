using System;
using UnityEngine;

[Serializable]
public sealed class RobotViewSegmentationMetrics
{
    public int truePositivePixels;
    public int falsePositivePixels;
    public int falseNegativePixels;
    public int trueNegativePixels;
    public float meanIou;
    public float precision;
    public float recall;
    public float f1Score;
    public float fps;
    public float predictedLiquidPixelRatio;
    public float groundTruthLiquidPixelRatio;
}

public sealed class RobotViewSegmentationResult
{
    public int width;
    public int height;
    public string modelType;
    public string modelFileName;
    public Texture2D maskTexture;
    public Texture2D rawCandidateMaskTexture;
    public Rect normalizedBounds;
    public float confidence;
    public bool isDetected;
    public string detectionStatus;
    public bool hasRawCandidate;
    public Rect rawNormalizedBounds;
    public float rawConfidence;
    public float rawLiquidPixelRatio;
    public string rawRejectionReason;
    public bool hasGroundTruthMetrics;
    public RobotViewSegmentationMetrics metrics = new RobotViewSegmentationMetrics();

    public bool HasLiquid => isDetected;
}
