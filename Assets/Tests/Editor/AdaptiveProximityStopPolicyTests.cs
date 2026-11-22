using NUnit.Framework;
using UnityEngine;

public class AdaptiveProximityStopPolicyTests
{
    [Test]
    public void FallsBackAtConfiguredDistanceEvenWithoutOnnxResult()
    {
        var observation = CreateObservation(horizontalDistance: 0.60f);

        AdaptiveProximityStopDecision decision = AdaptiveProximityStopPolicy.Evaluate(observation);

        Assert.That(decision, Is.EqualTo(AdaptiveProximityStopDecision.StopOnFallbackDistance));
    }

    [Test]
    public void ContinuesWhenAcceptedResultIsStale()
    {
        var observation = CreateObservation(
            horizontalDistance: 0.80f,
            hasFreshResult: false,
            isDetected: true,
            detectionBounds: new Rect(0.40f, 0.30f, 0.20f, 0.15f));

        AdaptiveProximityStopDecision decision = AdaptiveProximityStopPolicy.Evaluate(observation);

        Assert.That(decision, Is.EqualTo(AdaptiveProximityStopDecision.ContinueApproach));
    }

    [Test]
    public void ContinuesWhenAcceptedMaskDoesNotAlignWithProjectedLiquid()
    {
        var observation = CreateObservation(
            horizontalDistance: 0.80f,
            hasFreshResult: true,
            isDetected: true,
            detectionBounds: new Rect(0.05f, 0.75f, 0.10f, 0.10f));

        AdaptiveProximityStopDecision decision = AdaptiveProximityStopPolicy.Evaluate(observation);

        Assert.That(decision, Is.EqualTo(AdaptiveProximityStopDecision.ContinueApproach));
    }

    [Test]
    public void StopsWhenFreshAcceptedMaskAlignsWithProjectedLiquid()
    {
        var observation = CreateObservation(
            horizontalDistance: 0.80f,
            hasFreshResult: true,
            isDetected: true,
            detectionBounds: new Rect(0.42f, 0.31f, 0.18f, 0.14f));

        AdaptiveProximityStopDecision decision = AdaptiveProximityStopPolicy.Evaluate(observation);

        Assert.That(decision, Is.EqualTo(AdaptiveProximityStopDecision.StopOnAlignedOnnx));
    }

    [Test]
    public void StopsAtGoodFramingBeforeSideLiquidLeavesViewport()
    {
        var observation = CreateObservation(
            horizontalDistance: 0.81f,
            hasFreshResult: false,
            isDetected: false,
            framingReady: true);

        AdaptiveProximityStopDecision decision = AdaptiveProximityStopPolicy.Evaluate(observation);

        Assert.That(decision, Is.EqualTo(AdaptiveProximityStopDecision.StopOnFramingOpportunity));
    }

    static AdaptiveProximityStopObservation CreateObservation(
        float horizontalDistance,
        bool hasFreshResult = false,
        bool isDetected = false,
        Rect? detectionBounds = null,
        bool framingReady = false)
    {
        return new AdaptiveProximityStopObservation(
            horizontalDistance,
            0.60f,
            hasFreshResult,
            isDetected,
            detectionBounds ?? Rect.zero,
            new Rect(0.40f, 0.28f, 0.22f, 0.18f),
            0.05f,
            0.18f,
            framingReady);
    }
}
