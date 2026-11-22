using NUnit.Framework;

public class ProximityPauseDiagnosticsTests
{
    [Test]
    public void EndPauseCountsVisibleGtRawCandidateAndPostProcessingRejectionOnce()
    {
        var diagnostics = new ProximityPauseDiagnostics();
        diagnostics.BeginPause("Liquid_A");

        var rejected = new RobotViewSegmentationResult {
            hasGroundTruthMetrics = true,
            hasRawCandidate = true,
            isDetected = false,
            rawRejectionReason = "area below minimum",
            metrics = new RobotViewSegmentationMetrics {
                groundTruthLiquidPixelRatio = 0.003f
            }
        };

        diagnostics.ObserveResult(rejected, 0.001f, gtValidationPass: false, registeredDetection: false);
        diagnostics.ObserveResult(rejected, 0.001f, gtValidationPass: false, registeredDetection: false);

        ProximityPauseSummary summary = diagnostics.EndPause();

        Assert.That(summary.liquidName, Is.EqualTo("Liquid_A"));
        Assert.That(summary.inferenceSamples, Is.EqualTo(2));
        Assert.That(summary.hadVisibleGroundTruth, Is.True);
        Assert.That(summary.hadRawCandidate, Is.True);
        Assert.That(summary.hadPostProcessingRejection, Is.True);
        Assert.That(summary.registeredDetection, Is.False);

        Assert.That(diagnostics.TotalPauseCount, Is.EqualTo(1));
        Assert.That(diagnostics.PausesWithVisibleGroundTruth, Is.EqualTo(1));
        Assert.That(diagnostics.PausesWithRawCandidate, Is.EqualTo(1));
        Assert.That(diagnostics.PausesWithPostProcessingRejection, Is.EqualTo(1));
        Assert.That(diagnostics.PausesWithRegisteredDetection, Is.EqualTo(0));
    }

    [Test]
    public void EndPauseCountsGtValidationAndRegistration()
    {
        var diagnostics = new ProximityPauseDiagnostics();
        diagnostics.BeginPause("Liquid_B");

        var accepted = new RobotViewSegmentationResult {
            hasGroundTruthMetrics = true,
            hasRawCandidate = true,
            isDetected = true,
            rawRejectionReason = "accepted",
            metrics = new RobotViewSegmentationMetrics {
                groundTruthLiquidPixelRatio = 0.01f,
                recall = 0.42f,
                predictedLiquidPixelRatio = 0.004f
            }
        };

        diagnostics.ObserveResult(accepted, 0.001f, gtValidationPass: true, registeredDetection: true);

        ProximityPauseSummary summary = diagnostics.EndPause();

        Assert.That(summary.hadAcceptedMask, Is.True);
        Assert.That(summary.hadGtValidationPass, Is.True);
        Assert.That(summary.registeredDetection, Is.True);
        Assert.That(diagnostics.PausesWithAcceptedMask, Is.EqualTo(1));
        Assert.That(diagnostics.PausesWithGtValidationPass, Is.EqualTo(1));
        Assert.That(diagnostics.PausesWithRegisteredDetection, Is.EqualTo(1));
    }

    [Test]
    public void EndPauseCategorizesRawRejectionReason()
    {
        var diagnostics = new ProximityPauseDiagnostics();
        diagnostics.BeginPause("Liquid_C");

        var rejectedByMinArea = new RobotViewSegmentationResult {
            hasRawCandidate = true,
            isDetected = false,
            rawRejectionReason = "area below minimum"
        };

        diagnostics.ObserveResult(rejectedByMinArea, 0.001f, gtValidationPass: false, registeredDetection: false);

        ProximityPauseSummary summary = diagnostics.EndPause();

        Assert.That(summary.lastRawRejectionCategory, Is.EqualTo("min_area"));
        Assert.That(diagnostics.PausesRejectedByMinArea, Is.EqualTo(1));
        Assert.That(diagnostics.PausesRejectedByGeometry, Is.EqualTo(0));
    }

    [Test]
    public void EndPauseUsesMostRecentRawRejectionCategory()
    {
        var diagnostics = new ProximityPauseDiagnostics();
        diagnostics.BeginPause("Liquid_D");

        diagnostics.ObserveResult(new RobotViewSegmentationResult {
            hasRawCandidate = true,
            isDetected = false,
            rawRejectionReason = "bbox too large"
        }, 0.001f, gtValidationPass: false, registeredDetection: false);

        diagnostics.ObserveResult(new RobotViewSegmentationResult {
            hasRawCandidate = true,
            isDetected = false,
            rawRejectionReason = "touches side/top edge"
        }, 0.001f, gtValidationPass: false, registeredDetection: false);

        ProximityPauseSummary summary = diagnostics.EndPause();

        Assert.That(summary.lastRawRejectionCategory, Is.EqualTo("edge"));
        Assert.That(diagnostics.PausesRejectedByEdge, Is.EqualTo(1));
        Assert.That(diagnostics.PausesRejectedByGeometry, Is.EqualTo(0));
    }

    [Test]
    public void ProximityPauseEventCsvEscapesAndWritesSummaryFields()
    {
        var summary = new ProximityPauseSummary {
            liquidName = "Liquid, A",
            inferenceSamples = 3,
            hadVisibleGroundTruth = true,
            hadRawCandidate = true,
            hadAcceptedMask = false,
            hadPostProcessingRejection = true,
            hadGtValidationPass = false,
            hadGtValidationFailure = true,
            registeredDetection = false,
            bestConfidence = 0.8123f,
            bestRawConfidence = 0.9345f,
            maxGroundTruthPixelRatio = 0.01234f,
            maxRawPixelRatio = 0.04567f,
            bestF1 = 0.4567f,
            lastRawRejectionReason = "bbox too large",
            lastRawRejectionCategory = "geometry"
        };

        string line = ProximityPauseEventCsv.ToCsvLine(
            sessionStartUtc: "2026-06-20T01:02:03Z",
            pauseIndex: 2,
            elapsedSeconds: 12.345f,
            simTimeSeconds: 67.89f,
            robotPosX: 1.234f,
            robotPosZ: -5.678f,
            modelType: "DeepLabV3+",
            modelFile: "model.onnx",
            liquidType: "water",
            floor: "laminate",
            lighting: "bright",
            summary: summary);

        Assert.That(ProximityPauseEventCsv.Header, Does.Contain("reject_category"));
        Assert.That(line, Does.Contain("\"Liquid, A\""));
        Assert.That(line, Does.Contain(",3,1,1,0,1,0,1,0,"));
        Assert.That(line, Does.Contain(",0.812,0.935,0.01234,0.04567,0.457,"));
        Assert.That(line, Does.EndWith("bbox too large,geometry"));
    }
}
