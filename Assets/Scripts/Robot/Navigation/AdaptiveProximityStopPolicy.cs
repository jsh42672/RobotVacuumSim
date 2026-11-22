using UnityEngine;

public enum AdaptiveProximityStopDecision
{
    ContinueApproach,
    StopOnAlignedOnnx,
    StopOnFramingOpportunity,
    StopOnFallbackDistance
}

public readonly struct AdaptiveProximityStopObservation
{
    public readonly float horizontalDistance;
    public readonly float fallbackDistance;
    public readonly bool hasFreshResult;
    public readonly bool isDetected;
    public readonly Rect detectionBounds;
    public readonly Rect projectedLiquidBounds;
    public readonly float minBoundsIou;
    public readonly float maxCenterDistance;
    public readonly bool framingReady;

    public AdaptiveProximityStopObservation(
        float horizontalDistance,
        float fallbackDistance,
        bool hasFreshResult,
        bool isDetected,
        Rect detectionBounds,
        Rect projectedLiquidBounds,
        float minBoundsIou,
        float maxCenterDistance,
        bool framingReady)
    {
        this.horizontalDistance = horizontalDistance;
        this.fallbackDistance = fallbackDistance;
        this.hasFreshResult = hasFreshResult;
        this.isDetected = isDetected;
        this.detectionBounds = detectionBounds;
        this.projectedLiquidBounds = projectedLiquidBounds;
        this.minBoundsIou = minBoundsIou;
        this.maxCenterDistance = maxCenterDistance;
        this.framingReady = framingReady;
    }
}

public static class AdaptiveProximityStopPolicy
{
    public static AdaptiveProximityStopDecision Evaluate(AdaptiveProximityStopObservation observation)
    {
        if (observation.horizontalDistance <= observation.fallbackDistance) {
            return AdaptiveProximityStopDecision.StopOnFallbackDistance;
        }

        if (!observation.hasFreshResult || !observation.isDetected) {
            return observation.framingReady
                ? AdaptiveProximityStopDecision.StopOnFramingOpportunity
                : AdaptiveProximityStopDecision.ContinueApproach;
        }

        float iou = ComputeRectIou(observation.detectionBounds, observation.projectedLiquidBounds);
        float centerDistance = Vector2.Distance(
            observation.detectionBounds.center,
            observation.projectedLiquidBounds.center);

        bool aligned = iou >= Mathf.Max(0f, observation.minBoundsIou)
            || centerDistance <= Mathf.Max(0f, observation.maxCenterDistance);
        if (aligned) {
            return AdaptiveProximityStopDecision.StopOnAlignedOnnx;
        }

        return observation.framingReady
            ? AdaptiveProximityStopDecision.StopOnFramingOpportunity
            : AdaptiveProximityStopDecision.ContinueApproach;
    }

    static float ComputeRectIou(Rect a, Rect b)
    {
        float xMin = Mathf.Max(a.xMin, b.xMin);
        float yMin = Mathf.Max(a.yMin, b.yMin);
        float xMax = Mathf.Min(a.xMax, b.xMax);
        float yMax = Mathf.Min(a.yMax, b.yMax);
        float intersection = xMax > xMin && yMax > yMin
            ? (xMax - xMin) * (yMax - yMin)
            : 0f;
        float union = Mathf.Max(0f, a.width) * Mathf.Max(0f, a.height)
            + Mathf.Max(0f, b.width) * Mathf.Max(0f, b.height)
            - intersection;
        return union > 0f ? intersection / union : 0f;
    }
}
