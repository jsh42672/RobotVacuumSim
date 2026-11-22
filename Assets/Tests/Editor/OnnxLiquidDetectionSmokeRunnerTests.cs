using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class OnnxLiquidDetectionSmokeRunnerTests
{
    [Test]
    public void SentisConfigExposesOptionalRawCandidateMaskCapture()
    {
        FieldInfo field = typeof(RobotViewSegmentationSentisConfig).GetField(
            "generateRawCandidateMaskTexture",
            BindingFlags.Public | BindingFlags.Instance);

        Assert.That(field, Is.Not.Null);
    }

    [Test]
    public void FindPreviewLiquidReturnsExistingSmokePreview()
    {
        GameObject scenePreview = GameObject.Find("SmokeTest_Liquid_Preview");
        string originalName = scenePreview != null ? scenePreview.name : null;
        if (scenePreview != null) {
            scenePreview.name = "SmokeTest_Liquid_Preview_SceneBackup";
        }

        var expected = new GameObject("SmokeTest_Liquid_Preview");
        try {
            MethodInfo method = typeof(OnnxLiquidDetectionSmokeRunner).GetMethod(
                "FindPreviewLiquid",
                BindingFlags.Public | BindingFlags.Static);

            Assert.That(method, Is.Not.Null, "Smoke runner must reuse the scene preview liquid.");
            Assert.That(method.Invoke(null, null), Is.SameAs(expected));
        }
        finally {
            Object.DestroyImmediate(expected);
            if (scenePreview != null) {
                scenePreview.name = originalName;
            }
        }
    }

    [Test]
    public void SmokeResultRowCsvIncludesRawAndAcceptedDetectionFields()
    {
        var row = new OnnxLiquidDetectionSmokeRunner.SmokeResultRow {
            modelSlot = "SegFormer Existing",
            positionLabel = "center",
            hasRawCandidate = true,
            acceptedDetection = false,
            detectionStatus = "Missed",
            rawRejectionReason = "bounds area too large",
            confidence = 0.42f,
            rawConfidence = 0.71f,
            rawLiquidPixelRatio = 0.12f,
            precision = 0.1f,
            recall = 0.2f,
            f1Score = 0.1333f,
            meanIou = 0.09f,
            rgbPath = "rgb/frame.png",
            gtMaskPath = "gt/frame.png",
            predictionMaskPath = "pred/frame.png",
            liquidWorldPosition = new Vector3(1.25f, 0f, -0.5f),
            poseMeasurement = OnnxSmokePoseMeasurement.FromViewportRect(
                new Rect(0.4f, 0.3f, 0.2f, 0.25f),
                0.85f),
            liquidYawDegrees = 25f,
            liquidScale = new Vector3(0.6f, 1f, 0.9f)
        };

        string header = OnnxLiquidDetectionSmokeRunner.BuildCsvHeader();
        string line = row.ToCsvLine();
        FieldInfo rawMaskPathField = typeof(OnnxLiquidDetectionSmokeRunner.SmokeResultRow).GetField(
            "rawCandidateMaskPath",
            BindingFlags.Public | BindingFlags.Instance);

        StringAssert.Contains("model_slot", header);
        StringAssert.Contains("has_raw_candidate", header);
        StringAssert.Contains("accepted_detection", header);
        StringAssert.Contains("raw_rejection_reason", header);
        StringAssert.Contains("gt_recall", header);
        StringAssert.Contains("capture_prediction_path", header);
        StringAssert.Contains("capture_raw_candidate_mask_path", header);
        StringAssert.Contains("camera_distance", header);
        StringAssert.Contains("viewport_center_x", header);
        StringAssert.Contains("viewport_bounds", header);
        StringAssert.Contains("projected_area", header);
        StringAssert.Contains("clipped_by_viewport", header);
        StringAssert.Contains("liquid_yaw_degrees", header);
        StringAssert.Contains("liquid_scale_x", header);
        StringAssert.Contains("probability_threshold", header);
        StringAssert.Contains("min_liquid_pixel_ratio", header);
        Assert.That(rawMaskPathField, Is.Not.Null);
        StringAssert.Contains("SegFormer Existing", line);
        StringAssert.Contains("False", line);
        StringAssert.Contains("bounds area too large", line);
        StringAssert.Contains("rgb/frame.png", line);
    }

    [Test]
    public void SmokeRunnerExposesOptionalMinimumPixelRatioOverride()
    {
        FieldInfo enabledField = typeof(OnnxLiquidDetectionSmokeRunner).GetField(
            "overrideMinLiquidPixelRatio",
            BindingFlags.Public | BindingFlags.Instance);
        FieldInfo valueField = typeof(OnnxLiquidDetectionSmokeRunner).GetField(
            "minLiquidPixelRatioOverride",
            BindingFlags.Public | BindingFlags.Instance);

        Assert.That(enabledField, Is.Not.Null);
        Assert.That(valueField, Is.Not.Null);
    }

    [Test]
    public void SmokePoseSupportsNoLiquidControlCase()
    {
        FieldInfo field = typeof(OnnxLiquidDetectionSmokeRunner.SmokePose).GetField(
            "disableLiquid",
            BindingFlags.Public | BindingFlags.Instance);

        Assert.That(field, Is.Not.Null);
    }

    [Test]
    public void ResolveSelectionIndicesStartsAtRequestedIndexAndLimitsCount()
    {
        MethodInfo method = typeof(OnnxLiquidDetectionSmokeRunner).GetMethod(
            "ResolveSelectionIndices",
            BindingFlags.Public | BindingFlags.Static);

        Assert.That(method, Is.Not.Null, "Smoke runner must expose selection filtering.");

        int[] indices = (int[])method.Invoke(null, new object[] { 4, 2, 1 });

        CollectionAssert.AreEqual(new[] { 2 }, indices);
    }

    [Test]
    public void ResolveSelectionIndicesUsesAllRemainingItemsWhenCountIsZero()
    {
        MethodInfo method = typeof(OnnxLiquidDetectionSmokeRunner).GetMethod(
            "ResolveSelectionIndices",
            BindingFlags.Public | BindingFlags.Static);

        Assert.That(method, Is.Not.Null, "Smoke runner must expose selection filtering.");

        int[] indices = (int[])method.Invoke(null, new object[] { 4, 1, 0 });

        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, indices);
    }
}
