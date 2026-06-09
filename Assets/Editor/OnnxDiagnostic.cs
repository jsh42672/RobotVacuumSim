
#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.IO;

public static class OnnxDiagnostic
{
    [MenuItem("RobotVacuum/ONNX Diagnostic/1. Log Detector Status")]
    static void LogDetectorStatus()
    {
        var detector = Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (detector == null) { Debug.LogError("[ONNX Diag] Detector not found in scene."); return; }

        var cfg = detector.config;
        Debug.Log(
            $"[ONNX Diag] === Detector Status ===\n" +
            $"  GO: {detector.gameObject.name}\n" +
            $"  InferenceEnabled: {detector.inferenceEnabled}\n" +
            $"  HasValidModel: {detector.HasValidModel}\n" +
            $"  IsInitialized: {detector.IsInitialized}\n" +
            $"  Status: {detector.LastRuntimeStatus}\n" +
            $"  Error: {detector.LastRuntimeError}\n" +
            $"  Total/OK/Fail: {detector.TotalInferenceCount}/{detector.SuccessfulInferenceCount}/{detector.FailedInferenceCount}\n" +
            $"  LiquidHit: {detector.RawLiquidDetectionCount}  NoLiquid: {detector.RawNoLiquidDetectionCount}\n" +
            $"  BestConfidence: {detector.BestRawLiquidConfidence:0.0000}\n" +
            $"  Backend: {detector.ActiveBackendLabel}\n" +
            $"  RuntimeInputRes: {detector.RuntimeInputResolution}\n" +
            $"  --- Config: {(cfg != null ? cfg.name : "NULL")} ---\n" +
            (cfg == null ? "" :
            $"  Model: {(cfg.modelAsset != null ? cfg.modelAsset.name : "NULL")}\n" +
            $"  InputValueMode: {cfg.inputValueMode}\n" +
            $"  InputChannelOrder: {cfg.inputChannelOrder}\n" +
            $"  InputGamma: {cfg.inputGamma}  Contrast: {cfg.inputContrast}\n" +
            $"  ProbabilityThreshold: {cfg.probabilityThreshold}\n" +
            $"  UseROI: {cfg.useRoiLetterboxPreprocessing}  TopRemove: {cfg.roiTopRemoveRatio}\n" +
            $"  OutputIsLogits: {cfg.outputIsLogits}\n" +
            $"  OutputIsClassIndexMask: {cfg.outputIsClassIndexMask}\n" +
            $"  LiquidClassIndex: {cfg.liquidClassIndex}\n" +
            $"  FlipVerticalOutput: {cfg.flipVerticalOutput}\n" +
            $"  MinLiquidPixelRatio: {cfg.minLiquidPixelRatio}\n" +
            $"  MaxLiquidPixelRatio: {cfg.maxLiquidPixelRatio}\n" +
            $"  FilterComponents: {cfg.filterSegmentationComponents}\n" +
            $"  OutputName: '{cfg.outputName}'\n" +
            $"  AutoDetectLayout: {cfg.autoDetectOutputLayout}")
        );
    }

    [MenuItem("RobotVacuum/ONNX Diagnostic/2. Save Prepared Input PNG")]
    static void SavePreparedInputPng()
    {
        var detector = Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (detector == null) { Debug.LogError("[ONNX Diag] Detector not found."); return; }

        RenderTexture debugTex = detector.DebugPreparedInputTexture;
        RenderTexture sourceTex = detector.DebugInputTexture;

        string folder = "Assets/Screenshots/OnnxDiag";
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

        if (sourceTex != null)
            SaveRT(sourceTex, folder + "/source_roi_cropped.png");
        else
            Debug.LogWarning("[ONNX Diag] Source texture null (run inference first).");

        if (debugTex != null)
            SaveRT(debugTex, folder + "/prepared_input.png");
        else
            Debug.LogWarning("[ONNX Diag] Prepared input texture null (run inference first).");

        AssetDatabase.Refresh();
        Debug.Log($"[ONNX Diag] PNGs saved to {folder}/");
    }

    [MenuItem("RobotVacuum/ONNX Diagnostic/3. Enable Debug Stats + Run Once")]
    static void EnableDebugAndRun()
    {
        var detector = Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (detector == null) { Debug.LogError("[ONNX Diag] Detector not found."); return; }

        detector.collectInputDebugStats = true;
        detector.logInputDebugStats = true;
        detector.verboseLogging = true;
        detector.RunInference();
        Debug.Log("[ONNX Diag] Debug stats enabled + RunInference() called. Check console.");
    }

    [MenuItem("RobotVacuum/ONNX Diagnostic/4. Lower Threshold to 0.05 + Run Once")]
    static void LowerThresholdAndRun()
    {
        var detector = Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (detector == null) { Debug.LogError("[ONNX Diag] Detector not found."); return; }
        if (detector.config == null) { Debug.LogError("[ONNX Diag] Config is null."); return; }

        float old = detector.config.probabilityThreshold;
        detector.config.probabilityThreshold = 0.05f;
        detector.RunInference();
        Debug.Log($"[ONNX Diag] Threshold lowered {old:0.###} -> 0.05, RunInference() called.");
    }

    [MenuItem("RobotVacuum/ONNX Diagnostic/5. Log Latest Result")]
    static void LogLatestResult()
    {
        var detector = Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (detector == null) { Debug.LogError("[ONNX Diag] Detector not found."); return; }

        var result = detector.LatestResult;
        if (result == null) { Debug.LogWarning("[ONNX Diag] No result yet."); return; }

        Debug.Log(
            $"[ONNX Diag] === Latest Result ===\n" +
            $"  isDetected: {result.isDetected}\n" +
            $"  HasLiquid: {result.HasLiquid}\n" +
            $"  detectionStatus: {result.detectionStatus}\n" +
            $"  confidence: {result.confidence:0.0000}\n" +
            $"  normalizedBounds: {result.normalizedBounds}\n" +
            $"  hasRawCandidate: {result.hasRawCandidate}\n" +
            $"  rawConfidence: {result.rawConfidence:0.0000}\n" +
            $"  rawPixelRatio: {result.rawLiquidPixelRatio:0.00000}\n" +
            $"  rawRejection: {result.rawRejectionReason}\n" +
            $"  modelType: {result.modelType}\n" +
            $"  maskSize: {result.width}x{result.height}"
        );

        var stats = detector.LastInputDebugStats;
        if (stats != null)
        {
            Debug.Log(
                $"[ONNX Diag] === Input Stats ===\n" +
                FormatStat("Source RT", stats.sourceRenderTexture) +
                FormatStat("Prepared", stats.preparedInputTexture) +
                FormatStat("Tensor", stats.inputTensor)
            );
        }
    }

    static string FormatStat(string label, RobotViewInputChannelStats s)
    {
        if (s == null) return $"  {label}: null\n";
        return $"  {label} {s.width}x{s.height}: min={s.min:0.###} max={s.max:0.###} mean={s.mean:0.###} R={s.rMean:0.###} G={s.gMean:0.###} B={s.bMean:0.###}\n";
    }

    static void SaveRT(RenderTexture rt, string path)
    {
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Debug.Log($"[ONNX Diag] Saved: {path}");
    }
}
#endif
