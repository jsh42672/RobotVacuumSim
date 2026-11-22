using NUnit.Framework;
using UnityEngine;

public sealed class OnnxSmokePoseMeasurementTests
{
    [Test]
    public void FromViewportRectMeasuresCenterAreaAndNoClipping()
    {
        OnnxSmokePoseMeasurement measurement = OnnxSmokePoseMeasurement.FromViewportRect(
            new Rect(0.4f, 0.3f, 0.2f, 0.25f),
            0.85f);

        Assert.That(measurement.viewportCenterX, Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(measurement.viewportCenterY, Is.EqualTo(0.425f).Within(0.0001f));
        Assert.That(measurement.centerError, Is.EqualTo(0.075f).Within(0.0001f));
        Assert.That(measurement.projectedArea, Is.EqualTo(0.05f).Within(0.0001f));
        Assert.That(measurement.cameraDistance, Is.EqualTo(0.85f).Within(0.0001f));
        Assert.That(measurement.clippedByViewport, Is.False);
    }

    [Test]
    public void FromViewportRectFlagsAnyImageEdgeClipping()
    {
        OnnxSmokePoseMeasurement measurement = OnnxSmokePoseMeasurement.FromViewportRect(
            new Rect(-0.03f, 0.1f, 0.2f, 0.3f),
            0.5f);

        Assert.That(measurement.clippedByViewport, Is.True);
    }
}
