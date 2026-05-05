using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

[Serializable]
public sealed class RobotViewDatasetFrameRecord
{
    public int frameIndex;
    public string sessionId;
    public string rgbFileName;
    public string maskFileName;
    public string predictionFileName;
    public string segmentationFileName;
    public int width;
    public int height;
    public string capturedAtUtc;
    public SerializableVector2 cameraEuler;
    public Vector3 cameraPosition;
    public List<RobotViewLiquidDetection> detections = new List<RobotViewLiquidDetection>();
}

[Serializable]
public sealed class RobotViewPredictionRecord
{
    public int frameIndex;
    public string sessionId;
    public int width;
    public int height;
    public string capturedAtUtc;
    public float matchIouThreshold;
    public int groundTruthCount;
    public int predictionCount;
    public int truePositiveCount;
    public int falsePositiveCount;
    public int falseNegativeCount;
    public float bestIou;
    public float meanMatchedIou;
    public List<YoloDetectionResult> detections = new List<YoloDetectionResult>();
    public List<RobotViewPredictionMatchRecord> matches = new List<RobotViewPredictionMatchRecord>();
}

[Serializable]
public sealed class RobotViewPredictionMatchRecord
{
    public string status;
    public string groundTruthLabel;
    public string predictionLabel;
    public float confidence;
    public float iou;
    public SerializableRect groundTruthNormalizedRect;
    public SerializableRect predictionNormalizedRect;
}

[Serializable]
public sealed class RobotViewSegmentationRecord
{
    public int frameIndex;
    public string sessionId;
    public int width;
    public int height;
    public string capturedAtUtc;
    public string modelType;
    public string modelFileName;
    public string maskFileName;
    public string detectionStatus;
    public float confidence;
    public SerializableRect normalizedBounds;
    public RobotViewSegmentationMetrics metrics;
}

[Serializable]
public sealed class RobotViewExperimentConditionRecord
{
    public string capturedAtUtc;
    public string sceneName;
    public string modelType;
    public string modelFileName;
    public string backend;
    public string inputResolution;
    public string outputName;
    public string outputMode;
    public string lightingProfileName;
    public int activeLiquidCount;
    public int robotViewWidth;
    public int robotViewHeight;
    public bool segmentationPrimary;
    public bool yoloFallbackAvailable;
}

public sealed class RobotViewDatasetCaptureService
{
    private const float PredictionMatchIouThreshold = 0.45f;

    private readonly string rootDirectory;
    private readonly string sessionId;
    private readonly string predictionSummaryCsvPath;
    private readonly string segmentationSummaryCsvPath;
    private readonly bool _captureEnabled;
    private Texture2D rgbTexture;
    private int frameIndex;

    public string SessionDirectory { get; }

    public RobotViewDatasetCaptureService(string rootDirectoryPath, bool captureEnabled = false)
    {
        _captureEnabled = captureEnabled;
        rootDirectory = rootDirectoryPath;
        sessionId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        SessionDirectory = Path.Combine(rootDirectory, sessionId);
        predictionSummaryCsvPath = Path.Combine(SessionDirectory, "prediction_summary.csv");
        segmentationSummaryCsvPath = Path.Combine(SessionDirectory, "segmentation_summary.csv");

        if (!_captureEnabled) {
            return;
        }

        Directory.CreateDirectory(SessionDirectory);
        EnsurePredictionSummaryCsv();
        EnsureSegmentationSummaryCsv();
    }

    public void WriteSessionConfig(RobotViewExperimentConditionRecord record)
    {
        if (!_captureEnabled) {
            return;
        }

        if (record == null) {
            return;
        }

        string path = Path.Combine(SessionDirectory, "experiment_conditions.json");
        File.WriteAllText(path, JsonUtility.ToJson(record, true));
    }

    public void Capture(
        Camera robotCamera,
        RenderTexture sourceTexture,
        RobotViewAnalysisResult analysisResult,
        IReadOnlyList<YoloDetectionResult> predictionResults)
    {
        if (!_captureEnabled) {
            return;
        }

        Capture(robotCamera, sourceTexture, analysisResult, predictionResults, null);
    }

    public void Capture(
        Camera robotCamera,
        RenderTexture sourceTexture,
        RobotViewAnalysisResult analysisResult,
        IReadOnlyList<YoloDetectionResult> predictionResults,
        RobotViewSegmentationResult segmentationResult)
    {
        if (!_captureEnabled) {
            return;
        }

        if (robotCamera == null || sourceTexture == null || analysisResult == null) {
            return;
        }

        EnsureRgbTexture(sourceTexture.width, sourceTexture.height);

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = sourceTexture;
        rgbTexture.ReadPixels(new Rect(0, 0, sourceTexture.width, sourceTexture.height), 0, 0);
        rgbTexture.Apply(false, false);
        RenderTexture.active = previous;

        string frameName = $"frame_{frameIndex:D5}";
        string rgbPath = Path.Combine(SessionDirectory, $"{frameName}_rgb.png");
        string maskPath = Path.Combine(SessionDirectory, $"{frameName}_mask.png");
        string metaPath = Path.Combine(SessionDirectory, $"{frameName}_meta.json");
        string predictionPath = Path.Combine(SessionDirectory, $"{frameName}_prediction.json");
        string segmentationPath = Path.Combine(SessionDirectory, $"{frameName}_segmentation.json");
        string segmentationMaskPath = Path.Combine(SessionDirectory, $"{frameName}_segmentation_mask.png");
        string capturedAtUtc = DateTime.UtcNow.ToString("o");

        File.WriteAllBytes(rgbPath, rgbTexture.EncodeToPNG());

        if (analysisResult.maskTexture != null) {
            File.WriteAllBytes(maskPath, analysisResult.maskTexture.EncodeToPNG());
        }

        List<YoloDetectionResult> predictions = predictionResults != null
            ? new List<YoloDetectionResult>(predictionResults)
            : new List<YoloDetectionResult>();
        List<RobotViewPredictionMatchRecord> matches = BuildPredictionMatches(
            analysisResult,
            predictions,
            PredictionMatchIouThreshold,
            out int truePositiveCount,
            out int falsePositiveCount,
            out int falseNegativeCount,
            out float bestIou,
            out float meanMatchedIou
        );

        RobotViewPredictionRecord predictionRecord = new RobotViewPredictionRecord {
            frameIndex = frameIndex,
            sessionId = sessionId,
            width = sourceTexture.width,
            height = sourceTexture.height,
            capturedAtUtc = capturedAtUtc,
            matchIouThreshold = PredictionMatchIouThreshold,
            groundTruthCount = analysisResult.detections.Count,
            predictionCount = predictions.Count,
            truePositiveCount = truePositiveCount,
            falsePositiveCount = falsePositiveCount,
            falseNegativeCount = falseNegativeCount,
            bestIou = bestIou,
            meanMatchedIou = meanMatchedIou,
            detections = predictions,
            matches = matches
        };
        File.WriteAllText(predictionPath, JsonUtility.ToJson(predictionRecord, true));
        AppendPredictionSummaryCsv(
            frameIndex,
            capturedAtUtc,
            predictionRecord.groundTruthCount,
            predictionRecord.predictionCount,
            truePositiveCount,
            falsePositiveCount,
            falseNegativeCount,
            bestIou,
            meanMatchedIou
        );

        string segmentationFileName = string.Empty;
        if (segmentationResult != null) {
            segmentationFileName = Path.GetFileName(segmentationPath);
            string segmentationMaskFileName = string.Empty;
            if (segmentationResult.maskTexture != null) {
                File.WriteAllBytes(segmentationMaskPath, segmentationResult.maskTexture.EncodeToPNG());
                segmentationMaskFileName = Path.GetFileName(segmentationMaskPath);
            }

            RobotViewSegmentationRecord segmentationRecord = new RobotViewSegmentationRecord {
                frameIndex = frameIndex,
                sessionId = sessionId,
                width = sourceTexture.width,
                height = sourceTexture.height,
                capturedAtUtc = capturedAtUtc,
                modelType = segmentationResult.modelType,
                modelFileName = segmentationResult.modelFileName,
                maskFileName = segmentationMaskFileName,
                detectionStatus = segmentationResult.detectionStatus,
                confidence = segmentationResult.confidence,
                normalizedBounds = new SerializableRect(segmentationResult.normalizedBounds),
                metrics = segmentationResult.metrics
            };

            File.WriteAllText(segmentationPath, JsonUtility.ToJson(segmentationRecord, true));
            AppendSegmentationSummaryCsv(frameIndex, capturedAtUtc, segmentationRecord);
        }

        RobotViewDatasetFrameRecord record = new RobotViewDatasetFrameRecord {
            frameIndex = frameIndex,
            sessionId = sessionId,
            rgbFileName = Path.GetFileName(rgbPath),
            maskFileName = analysisResult.maskTexture != null ? Path.GetFileName(maskPath) : string.Empty,
            predictionFileName = Path.GetFileName(predictionPath),
            segmentationFileName = segmentationFileName,
            width = sourceTexture.width,
            height = sourceTexture.height,
            capturedAtUtc = capturedAtUtc,
            cameraPosition = robotCamera.transform.position,
            cameraEuler = new SerializableVector2(new Vector2(robotCamera.transform.eulerAngles.x, robotCamera.transform.eulerAngles.y)),
            detections = new List<RobotViewLiquidDetection>(analysisResult.detections)
        };

        File.WriteAllText(metaPath, JsonUtility.ToJson(record, true));
        frameIndex++;
    }

    void EnsureRgbTexture(int width, int height)
    {
        if (rgbTexture != null && rgbTexture.width == width && rgbTexture.height == height) {
            return;
        }

        rgbTexture = new Texture2D(width, height, TextureFormat.RGB24, false, false);
        rgbTexture.name = "RobotViewRgbCaptureRuntime";
        rgbTexture.wrapMode = TextureWrapMode.Clamp;
        rgbTexture.filterMode = FilterMode.Bilinear;
    }

    private List<RobotViewPredictionMatchRecord> BuildPredictionMatches(
        RobotViewAnalysisResult analysisResult,
        IReadOnlyList<YoloDetectionResult> predictions,
        float matchIouThreshold,
        out int truePositiveCount,
        out int falsePositiveCount,
        out int falseNegativeCount,
        out float bestIou,
        out float meanMatchedIou)
    {
        List<RobotViewPredictionMatchRecord> matches = new List<RobotViewPredictionMatchRecord>();
        truePositiveCount = 0;
        falsePositiveCount = 0;
        falseNegativeCount = 0;
        bestIou = 0f;
        meanMatchedIou = 0f;

        List<RobotViewLiquidDetection> groundTruths = analysisResult != null
            ? analysisResult.detections
            : null;
        int groundTruthCount = groundTruths != null ? groundTruths.Count : 0;
        bool[] matchedGroundTruths = new bool[groundTruthCount];
        float matchedIouSum = 0f;

        int predictionCount = predictions != null ? predictions.Count : 0;
        for (int predictionIndex = 0; predictionIndex < predictionCount; predictionIndex++) {
            YoloDetectionResult prediction = predictions[predictionIndex];
            int bestGroundTruthIndex = -1;
            float predictionBestIou = 0f;

            for (int gtIndex = 0; gtIndex < groundTruthCount; gtIndex++) {
                if (matchedGroundTruths[gtIndex]) {
                    continue;
                }

                Rect gtRect = ToRect(groundTruths[gtIndex].normalizedRect);
                float iou = YoloDetectionPostProcessor.ComputeIou(prediction.normalizedRect, gtRect);
                if (iou > predictionBestIou) {
                    predictionBestIou = iou;
                    bestGroundTruthIndex = gtIndex;
                }
            }

            bestIou = Mathf.Max(bestIou, predictionBestIou);
            if (bestGroundTruthIndex >= 0 && predictionBestIou >= matchIouThreshold) {
                RobotViewLiquidDetection groundTruth = groundTruths[bestGroundTruthIndex];
                matchedGroundTruths[bestGroundTruthIndex] = true;
                truePositiveCount++;
                matchedIouSum += predictionBestIou;
                matches.Add(new RobotViewPredictionMatchRecord {
                    status = "TP",
                    groundTruthLabel = groundTruth.label,
                    predictionLabel = prediction.label,
                    confidence = prediction.confidence,
                    iou = predictionBestIou,
                    groundTruthNormalizedRect = groundTruth.normalizedRect,
                    predictionNormalizedRect = new SerializableRect(prediction.normalizedRect)
                });
            }
            else {
                falsePositiveCount++;
                matches.Add(new RobotViewPredictionMatchRecord {
                    status = "FP",
                    groundTruthLabel = string.Empty,
                    predictionLabel = prediction.label,
                    confidence = prediction.confidence,
                    iou = predictionBestIou,
                    groundTruthNormalizedRect = new SerializableRect(Rect.zero),
                    predictionNormalizedRect = new SerializableRect(prediction.normalizedRect)
                });
            }
        }

        for (int gtIndex = 0; gtIndex < groundTruthCount; gtIndex++) {
            if (matchedGroundTruths[gtIndex]) {
                continue;
            }

            falseNegativeCount++;
            RobotViewLiquidDetection groundTruth = groundTruths[gtIndex];
            matches.Add(new RobotViewPredictionMatchRecord {
                status = "FN",
                groundTruthLabel = groundTruth.label,
                predictionLabel = string.Empty,
                confidence = 0f,
                iou = 0f,
                groundTruthNormalizedRect = groundTruth.normalizedRect,
                predictionNormalizedRect = new SerializableRect(Rect.zero)
            });
        }

        meanMatchedIou = truePositiveCount > 0 ? matchedIouSum / truePositiveCount : 0f;
        return matches;
    }

    private void EnsurePredictionSummaryCsv()
    {
        if (File.Exists(predictionSummaryCsvPath)) {
            return;
        }

        File.WriteAllText(
            predictionSummaryCsvPath,
            "frame_index,captured_at_utc,gt_count,prediction_count,tp,fp,fn,best_iou,mean_matched_iou" + Environment.NewLine
        );
    }

    private void AppendPredictionSummaryCsv(
        int currentFrameIndex,
        string capturedAtUtc,
        int groundTruthCount,
        int predictionCount,
        int truePositiveCount,
        int falsePositiveCount,
        int falseNegativeCount,
        float bestIou,
        float meanMatchedIou)
    {
        string line = string.Join(
            ",",
            currentFrameIndex.ToString(CultureInfo.InvariantCulture),
            capturedAtUtc,
            groundTruthCount.ToString(CultureInfo.InvariantCulture),
            predictionCount.ToString(CultureInfo.InvariantCulture),
            truePositiveCount.ToString(CultureInfo.InvariantCulture),
            falsePositiveCount.ToString(CultureInfo.InvariantCulture),
            falseNegativeCount.ToString(CultureInfo.InvariantCulture),
            bestIou.ToString("0.####", CultureInfo.InvariantCulture),
            meanMatchedIou.ToString("0.####", CultureInfo.InvariantCulture)
        );

        File.AppendAllText(predictionSummaryCsvPath, line + Environment.NewLine);
    }

    private void EnsureSegmentationSummaryCsv()
    {
        if (File.Exists(segmentationSummaryCsvPath)) {
            return;
        }

        File.WriteAllText(
            segmentationSummaryCsvPath,
            "frame_index,captured_at_utc,model_type,model_file,status,confidence,miou,precision,recall,f1_score,fps,predicted_pixel_ratio,gt_pixel_ratio,tp_pixels,fp_pixels,fn_pixels,tn_pixels" + Environment.NewLine
        );
    }

    private void AppendSegmentationSummaryCsv(
        int currentFrameIndex,
        string capturedAtUtc,
        RobotViewSegmentationRecord record)
    {
        RobotViewSegmentationMetrics metrics = record.metrics ?? new RobotViewSegmentationMetrics();
        string line = string.Join(
            ",",
            currentFrameIndex.ToString(CultureInfo.InvariantCulture),
            capturedAtUtc,
            EscapeCsv(record.modelType),
            EscapeCsv(record.modelFileName),
            EscapeCsv(record.detectionStatus),
            record.confidence.ToString("0.####", CultureInfo.InvariantCulture),
            metrics.meanIou.ToString("0.####", CultureInfo.InvariantCulture),
            metrics.precision.ToString("0.####", CultureInfo.InvariantCulture),
            metrics.recall.ToString("0.####", CultureInfo.InvariantCulture),
            metrics.f1Score.ToString("0.####", CultureInfo.InvariantCulture),
            metrics.fps.ToString("0.####", CultureInfo.InvariantCulture),
            metrics.predictedLiquidPixelRatio.ToString("0.####", CultureInfo.InvariantCulture),
            metrics.groundTruthLiquidPixelRatio.ToString("0.####", CultureInfo.InvariantCulture),
            metrics.truePositivePixels.ToString(CultureInfo.InvariantCulture),
            metrics.falsePositivePixels.ToString(CultureInfo.InvariantCulture),
            metrics.falseNegativePixels.ToString(CultureInfo.InvariantCulture),
            metrics.trueNegativePixels.ToString(CultureInfo.InvariantCulture)
        );

        File.AppendAllText(segmentationSummaryCsvPath, line + Environment.NewLine);
    }

    private static Rect ToRect(SerializableRect rect)
    {
        return new Rect(rect.x, rect.y, rect.width, rect.height);
    }

    private static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value)) {
            return string.Empty;
        }

        if (!value.Contains(",") && !value.Contains("\"") && !value.Contains("\n")) {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
