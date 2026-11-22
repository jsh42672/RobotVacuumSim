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
    public string captureReason;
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
    public string lightingTemperatureMode;
    public float lightingColorTemperatureKelvin;
    public int activeLiquidCount;
    public int robotViewWidth;
    public int robotViewHeight;
    public int datasetExportWidth;
    public int datasetExportHeight;
    public bool segmentationPrimary;
    public bool yoloFallbackAvailable;
}

public sealed class RobotViewDatasetCaptureService
{
    private const float PredictionMatchIouThreshold = 0.45f;
    private const int DefaultExportResolution = 512;

    private readonly string rootDirectory;
    private readonly string sessionId;
    private readonly string capturesDirectory;
    private readonly string predictionsDirectory;
    private readonly string metadataDirectory;
    private readonly string resultDirectory;
    private readonly string predictionSummaryCsvPath;
    private readonly string segmentationSummaryCsvPath;
    private readonly bool _captureEnabled;
    private readonly Vector2Int exportResolution;
    private Texture2D rgbTexture;
    private Texture2D groundTruthMaskTexture;
    private Texture2D segmentationMaskTexture;
    private int frameIndex;
    private Color32[] resizeBuffer;

    public string SessionDirectory { get; }
    public Vector2Int ExportResolution => exportResolution;
    public string LastCapturedFrameBasename { get; private set; } = "";

    public RobotViewDatasetCaptureService(string rootDirectoryPath, bool captureEnabled = false)
        : this(rootDirectoryPath, captureEnabled, new Vector2Int(DefaultExportResolution, DefaultExportResolution))
    {
    }

    public RobotViewDatasetCaptureService(string rootDirectoryPath, bool captureEnabled, Vector2Int exportResolution, bool useRootAsSessionDirectory = false)
    {
        _captureEnabled = captureEnabled;
        rootDirectory = rootDirectoryPath;
        this.exportResolution = ResolveExportResolution(exportResolution);
        if (useRootAsSessionDirectory) {
            SessionDirectory = rootDirectoryPath;
            sessionId = new DirectoryInfo(SessionDirectory).Name;
        } else {
            sessionId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            SessionDirectory = Path.Combine(rootDirectory, sessionId);
        }
        capturesDirectory = Path.Combine(SessionDirectory, "captures");
        predictionsDirectory = Path.Combine(SessionDirectory, "predictions");
        metadataDirectory = Path.Combine(SessionDirectory, "metadata");
        resultDirectory = Path.Combine(SessionDirectory, "result");
        predictionSummaryCsvPath = Path.Combine(resultDirectory, "prediction_summary.csv");
        segmentationSummaryCsvPath = Path.Combine(resultDirectory, "segmentation_summary.csv");

        if (!_captureEnabled) {
            return;
        }

        EnsureOutputDirectories();
        EnsurePredictionSummaryCsv();
        EnsureSegmentationSummaryCsv();
    }

    private void EnsureOutputDirectories()
    {
        Directory.CreateDirectory(SessionDirectory);
        Directory.CreateDirectory(capturesDirectory);
        Directory.CreateDirectory(predictionsDirectory);
        Directory.CreateDirectory(metadataDirectory);
        Directory.CreateDirectory(resultDirectory);
    }

    public void WriteSessionConfig(RobotViewExperimentConditionRecord record)
    {
        if (!_captureEnabled) {
            return;
        }

        if (record == null) {
            return;
        }

        EnsureOutputDirectories();
        string path = Path.Combine(metadataDirectory, "experiment_conditions.json");
        File.WriteAllText(path, JsonUtility.ToJson(record, true));
    }

    public void EnsureSessionArtifacts(RobotViewExperimentConditionRecord record)
    {
        if (!_captureEnabled) {
            return;
        }

        EnsureOutputDirectories();
        EnsurePredictionSummaryCsv();
        EnsureSegmentationSummaryCsv();

        if (record != null) {
            WriteSessionConfig(record);
        }
    }

    public void Capture(
        Camera robotCamera,
        RenderTexture sourceTexture,
        RobotViewAnalysisResult analysisResult,
        IReadOnlyList<YoloDetectionResult> predictionResults,
        string captureReason = "")
    {
        if (!_captureEnabled) {
            return;
        }

        Capture(robotCamera, sourceTexture, analysisResult, predictionResults, null, captureReason);
    }

    public void Capture(
        Camera robotCamera,
        RenderTexture sourceTexture,
        RobotViewAnalysisResult analysisResult,
        IReadOnlyList<YoloDetectionResult> predictionResults,
        RobotViewSegmentationResult segmentationResult,
        string captureReason = "")
    {
        if (!_captureEnabled) {
            return;
        }

        if (robotCamera == null || sourceTexture == null || analysisResult == null) {
            return;
        }

        int exportWidth = exportResolution.x;
        int exportHeight = exportResolution.y;
        EnsureRgbTexture(exportWidth, exportHeight);
        ReadRobotViewRgb(sourceTexture, exportWidth, exportHeight);

        string frameName = $"frame_{frameIndex:D5}";
        LastCapturedFrameBasename = frameName;
        EnsureOutputDirectories();
        string rgbPath = Path.Combine(capturesDirectory, $"{frameName}_rgb.png");
        string maskPath = Path.Combine(capturesDirectory, $"{frameName}_mask.png");
        string metaPath = Path.Combine(metadataDirectory, $"{frameName}_meta.json");
        string predictionPath = Path.Combine(predictionsDirectory, $"{frameName}_prediction.json");
        string segmentationPath = Path.Combine(predictionsDirectory, $"{frameName}_segmentation.json");
        string segmentationMaskPath = Path.Combine(capturesDirectory, $"{frameName}_segmentation_mask.png");
        string capturedAtUtc = DateTime.UtcNow.ToString("o");

        File.WriteAllBytes(rgbPath, rgbTexture.EncodeToPNG());

        if (analysisResult.maskTexture != null) {
            WriteTexturePngNearest(analysisResult.maskTexture, maskPath, ref groundTruthMaskTexture, exportWidth, exportHeight, "RobotViewGroundTruthMaskExport");
        }

        List<YoloDetectionResult> predictions = predictionResults != null
            ? new List<YoloDetectionResult>(predictionResults)
            : new List<YoloDetectionResult>();
        List<YoloDetectionResult> exportPredictions = BuildExportPredictions(
            predictions,
            sourceTexture.width,
            sourceTexture.height,
            exportWidth,
            exportHeight
        );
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
            width = exportWidth,
            height = exportHeight,
            capturedAtUtc = capturedAtUtc,
            matchIouThreshold = PredictionMatchIouThreshold,
            groundTruthCount = analysisResult.detections.Count,
            predictionCount = predictions.Count,
            truePositiveCount = truePositiveCount,
            falsePositiveCount = falsePositiveCount,
            falseNegativeCount = falseNegativeCount,
            bestIou = bestIou,
            meanMatchedIou = meanMatchedIou,
            detections = exportPredictions,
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
            segmentationFileName = ToSessionRelativePath(segmentationPath);
            string segmentationMaskFileName = string.Empty;
            if (segmentationResult.maskTexture != null) {
                WriteTexturePngNearest(segmentationResult.maskTexture, segmentationMaskPath, ref segmentationMaskTexture, exportWidth, exportHeight, "RobotViewSegmentationMaskExport");
                segmentationMaskFileName = ToSessionRelativePath(segmentationMaskPath);
            }

            RobotViewSegmentationRecord segmentationRecord = new RobotViewSegmentationRecord {
                frameIndex = frameIndex,
                sessionId = sessionId,
                width = exportWidth,
                height = exportHeight,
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
            AppendSegmentationSummaryCsv(frameIndex, capturedAtUtc, captureReason, segmentationRecord);
        }

        RobotViewDatasetFrameRecord record = new RobotViewDatasetFrameRecord {
            frameIndex = frameIndex,
            sessionId = sessionId,
            rgbFileName = ToSessionRelativePath(rgbPath),
            maskFileName = analysisResult.maskTexture != null ? ToSessionRelativePath(maskPath) : string.Empty,
            predictionFileName = ToSessionRelativePath(predictionPath),
            segmentationFileName = segmentationFileName,
            width = exportWidth,
            height = exportHeight,
            capturedAtUtc = capturedAtUtc,
            captureReason = captureReason,
            cameraPosition = robotCamera.transform.position,
            cameraEuler = new SerializableVector2(new Vector2(robotCamera.transform.eulerAngles.x, robotCamera.transform.eulerAngles.y)),
            detections = BuildExportDetections(analysisResult.detections, analysisResult.width, analysisResult.height, exportWidth, exportHeight)
        };

        File.WriteAllText(metaPath, JsonUtility.ToJson(record, true));
        frameIndex++;
    }

    string ToSessionRelativePath(string path)
    {
        return Path.GetRelativePath(SessionDirectory, path).Replace('\\', '/');
    }

    void ReadRobotViewRgb(RenderTexture sourceTexture, int exportWidth, int exportHeight)
    {
        RenderTexture readTexture = sourceTexture;
        bool releaseReadTexture = false;

        if (sourceTexture.width != exportWidth || sourceTexture.height != exportHeight) {
            readTexture = RenderTexture.GetTemporary(exportWidth, exportHeight, 0, RenderTextureFormat.ARGB32);
            readTexture.filterMode = FilterMode.Bilinear;
            Graphics.Blit(sourceTexture, readTexture);
            releaseReadTexture = true;
        }

        RenderTexture previous = RenderTexture.active;
        try {
            RenderTexture.active = readTexture;
            rgbTexture.ReadPixels(new Rect(0, 0, exportWidth, exportHeight), 0, 0);
            rgbTexture.Apply(false, false);
        }
        finally {
            RenderTexture.active = previous;
            if (releaseReadTexture) {
                RenderTexture.ReleaseTemporary(readTexture);
            }
        }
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

    void EnsureMaskTexture(ref Texture2D texture, int width, int height, string textureName)
    {
        if (texture != null && texture.width == width && texture.height == height) {
            return;
        }

        texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
        texture.name = textureName;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Point;
    }

    void WriteTexturePngNearest(Texture2D source, string path, ref Texture2D target, int width, int height, string textureName)
    {
        if (source == null) {
            return;
        }

        if (source.width == width && source.height == height) {
            File.WriteAllBytes(path, source.EncodeToPNG());
            return;
        }

        EnsureMaskTexture(ref target, width, height, textureName);

        int resizeLen = width * height;
        if (resizeBuffer == null || resizeBuffer.Length != resizeLen)
            resizeBuffer = new Color32[resizeLen];

        if (source.format == TextureFormat.RGBA32) {
            var sourcePixels = source.GetRawTextureData<Color32>();
            for (int y = 0; y < height; y++) {
                int sourceY = Mathf.Clamp(Mathf.FloorToInt((y + 0.5f) * source.height / height), 0, source.height - 1);
                for (int x = 0; x < width; x++) {
                    int sourceX = Mathf.Clamp(Mathf.FloorToInt((x + 0.5f) * source.width / width), 0, source.width - 1);
                    resizeBuffer[y * width + x] = sourcePixels[sourceY * source.width + sourceX];
                }
            }
        } else {
            Color32[] sourcePixels = source.GetPixels32();
            for (int y = 0; y < height; y++) {
                int sourceY = Mathf.Clamp(Mathf.FloorToInt((y + 0.5f) * source.height / height), 0, source.height - 1);
                for (int x = 0; x < width; x++) {
                    int sourceX = Mathf.Clamp(Mathf.FloorToInt((x + 0.5f) * source.width / width), 0, source.width - 1);
                    resizeBuffer[y * width + x] = sourcePixels[sourceY * source.width + sourceX];
                }
            }
        }

        target.SetPixels32(resizeBuffer);
        target.Apply(false, false);
        File.WriteAllBytes(path, target.EncodeToPNG());
    }

    static List<RobotViewLiquidDetection> BuildExportDetections(
        IReadOnlyList<RobotViewLiquidDetection> detections,
        int sourceWidth,
        int sourceHeight,
        int exportWidth,
        int exportHeight)
    {
        List<RobotViewLiquidDetection> exportDetections = new List<RobotViewLiquidDetection>();
        if (detections == null) {
            return exportDetections;
        }

        float scaleX = ResolveScale(sourceWidth, exportWidth);
        float scaleY = ResolveScale(sourceHeight, exportHeight);
        for (int i = 0; i < detections.Count; i++) {
            RobotViewLiquidDetection detection = detections[i];
            exportDetections.Add(new RobotViewLiquidDetection {
                label = detection.label,
                objectName = detection.objectName,
                worldPosition = detection.worldPosition,
                debugColor = detection.debugColor,
                pixelRect = ScaleRect(detection.pixelRect, scaleX, scaleY),
                normalizedRect = detection.normalizedRect,
                normalizedPolygon = detection.normalizedPolygon
            });
        }

        return exportDetections;
    }

    static List<YoloDetectionResult> BuildExportPredictions(
        IReadOnlyList<YoloDetectionResult> predictions,
        int sourceWidth,
        int sourceHeight,
        int exportWidth,
        int exportHeight)
    {
        List<YoloDetectionResult> exportPredictions = new List<YoloDetectionResult>();
        if (predictions == null) {
            return exportPredictions;
        }

        float scaleX = ResolveScale(sourceWidth, exportWidth);
        float scaleY = ResolveScale(sourceHeight, exportHeight);
        for (int i = 0; i < predictions.Count; i++) {
            YoloDetectionResult prediction = predictions[i];
            prediction.pixelRect = ScaleRect(prediction.pixelRect, scaleX, scaleY);
            exportPredictions.Add(prediction);
        }

        return exportPredictions;
    }

    static SerializableRect ScaleRect(SerializableRect rect, float scaleX, float scaleY)
    {
        return new SerializableRect(new Rect(
            rect.x * scaleX,
            rect.y * scaleY,
            rect.width * scaleX,
            rect.height * scaleY
        ));
    }

    static Rect ScaleRect(Rect rect, float scaleX, float scaleY)
    {
        return new Rect(
            rect.x * scaleX,
            rect.y * scaleY,
            rect.width * scaleX,
            rect.height * scaleY
        );
    }

    static float ResolveScale(int sourceSize, int exportSize)
    {
        return sourceSize > 0 ? exportSize / (float)sourceSize : 1f;
    }

    static Vector2Int ResolveExportResolution(Vector2Int requestedResolution)
    {
        int width = requestedResolution.x > 0 ? requestedResolution.x : DefaultExportResolution;
        int height = requestedResolution.y > 0 ? requestedResolution.y : width;
        return new Vector2Int(width, height);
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
                float iou = DetectionUtils.ComputeIou(prediction.normalizedRect, gtRect);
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
            "frame_index,captured_at_utc,capture_reason,model_type,model_file,status,confidence,miou,precision,recall,f1_score,fps,predicted_pixel_ratio,gt_pixel_ratio,tp_pixels,fp_pixels,fn_pixels,tn_pixels" + Environment.NewLine
        );
    }

    private void AppendSegmentationSummaryCsv(
        int currentFrameIndex,
        string capturedAtUtc,
        string captureReason,
        RobotViewSegmentationRecord record)
    {
        RobotViewSegmentationMetrics metrics = record.metrics ?? new RobotViewSegmentationMetrics();
        string line = string.Join(
            ",",
            currentFrameIndex.ToString(CultureInfo.InvariantCulture),
            capturedAtUtc,
            EscapeCsv(captureReason),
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
