using System;
using System.Collections.Generic;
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
    public List<YoloDetectionResult> detections = new List<YoloDetectionResult>();
}

public sealed class RobotViewDatasetCaptureService
{
    private readonly string rootDirectory;
    private readonly string sessionId;
    private Texture2D rgbTexture;
    private int frameIndex;

    public string SessionDirectory { get; }

    public RobotViewDatasetCaptureService(string rootDirectoryPath)
    {
        rootDirectory = rootDirectoryPath;
        sessionId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        SessionDirectory = Path.Combine(rootDirectory, sessionId);
        Directory.CreateDirectory(SessionDirectory);
    }

    public void Capture(
        Camera robotCamera,
        RenderTexture sourceTexture,
        RobotViewAnalysisResult analysisResult,
        IReadOnlyList<YoloDetectionResult> predictionResults)
    {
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

        File.WriteAllBytes(rgbPath, rgbTexture.EncodeToPNG());

        if (analysisResult.maskTexture != null) {
            File.WriteAllBytes(maskPath, analysisResult.maskTexture.EncodeToPNG());
        }

        RobotViewPredictionRecord predictionRecord = new RobotViewPredictionRecord {
            frameIndex = frameIndex,
            sessionId = sessionId,
            width = sourceTexture.width,
            height = sourceTexture.height,
            capturedAtUtc = DateTime.UtcNow.ToString("o"),
            detections = predictionResults != null ? new List<YoloDetectionResult>(predictionResults) : new List<YoloDetectionResult>()
        };
        File.WriteAllText(predictionPath, JsonUtility.ToJson(predictionRecord, true));

        RobotViewDatasetFrameRecord record = new RobotViewDatasetFrameRecord {
            frameIndex = frameIndex,
            sessionId = sessionId,
            rgbFileName = Path.GetFileName(rgbPath),
            maskFileName = analysisResult.maskTexture != null ? Path.GetFileName(maskPath) : string.Empty,
            predictionFileName = Path.GetFileName(predictionPath),
            width = sourceTexture.width,
            height = sourceTexture.height,
            capturedAtUtc = DateTime.UtcNow.ToString("o"),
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
}
