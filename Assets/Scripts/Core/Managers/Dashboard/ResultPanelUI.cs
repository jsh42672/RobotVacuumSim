using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Result 페이지 전용 UI 표시 및 데이터 내보내기.
/// Fallback 메트릭 값 없음 — 실제 추론 결과만 표시합니다.
/// </summary>
[DisallowMultipleComponent]
public class ResultPanelUI : MonoBehaviour
{
    // ── UI References ───────────────────────────────────────────────────
    [Header("UI — Metrics")]
    [SerializeField] Text conditionText;
    [SerializeField] Text miouText;
    [SerializeField] Text precisionText;
    [SerializeField] Text recallText;
    [SerializeField] Text f1Text;
    [SerializeField] Text onnxConditionText;
    [SerializeField] Text resultCoverageText;

    [Header("UI — Detection Summary")]
    [SerializeField] Text successText;
    [SerializeField] Text missedText;
    [SerializeField] Text falsePositiveText;
    [SerializeField] Text elapsedText;
    [SerializeField] Text captureText;
    [SerializeField] Text seedText;

    // ── Internal snapshot ────────────────────────────────────────────────
    struct ResultSnapshot
    {
        public int    onnxRuns, onnxAttempts, rawLiquidFrames, acceptedDetections;
        public float  confidence;
        public bool   hasAnyOnnxDetection, hasAcceptedDetection;
        public string liquidType, onnxStatus, mapLabel, floorLabel, lightingLabel;
        public float  fps, coveragePercent, falsePositiveRate;
        public int    falsePositiveFrames, noLiquidFrames;
        public int    gtDetectionEvents;
        public bool   hasFirstGtDetection;
        public float  firstGtDetectionElapsed, gtDetectionAvgDuration, gtDetectionTotalDuration;
        public float  elapsedSeconds;
        public bool   hasEvalMetrics;
        public float  meanIou, precision, recall, f1Score;
        public int    groundTruthCount;
    }

    // Scene refs — set by coordinator
    SimulationManager simulationManager;
    BasicRobotNavMovement robotMovement;
    ExplorationCoverageTracker coverageTracker;
    RobotViewSegmentationSentisDetector segmentationDetector;
    SetupPanelUI setupPanel;

    int    currentSeed;
    float  runStartedAt;
    bool   runStarted;

    public void SetReferences(SimulationManager sm, BasicRobotNavMovement rm,
        ExplorationCoverageTracker ct, RobotViewSegmentationSentisDetector sd,
        SetupPanelUI sp)
    {
        simulationManager    = sm;
        robotMovement        = rm;
        coverageTracker      = ct;
        segmentationDetector = sd;
        setupPanel           = sp;
    }

    public void SetRunContext(int seed, float startTime, bool started)
    {
        currentSeed  = seed;
        runStartedAt = startTime;
        runStarted   = started;
    }

    // ── Public Refresh ───────────────────────────────────────────────────
    public void Refresh()
    {
        var snap = BuildSnapshot();

        if (conditionText       != null) conditionText.text       = BuildConditionLine(snap);
        if (miouText            != null) miouText.text            = snap.hasEvalMetrics ? (snap.meanIou  * 100f).ToString("0.0") + "%" : "-";
        if (precisionText       != null) precisionText.text       = snap.hasEvalMetrics ? (snap.precision* 100f).ToString("0.0") + "%" : "-";
        if (recallText          != null) recallText.text          = snap.hasEvalMetrics ? (snap.recall   * 100f).ToString("0.0") + "%" : "-";
        if (f1Text              != null) f1Text.text              = snap.hasEvalMetrics ? (snap.f1Score  * 100f).ToString("0.0") + "%" : "-";
        if (onnxConditionText   != null) onnxConditionText.text   = BuildOnnxConditionLine();
        if (resultCoverageText  != null) resultCoverageText.text  = snap.coveragePercent > 0f ? snap.coveragePercent.ToString("0.0") + "%" : "0%";

        if (successText      != null) successText.text      = snap.hasAcceptedDetection ? "Detected" : snap.hasAnyOnnxDetection ? "Candidate only" : "No liquid";
        if (missedText       != null) missedText.text       = snap.gtDetectionEvents > 0 ? snap.gtDetectionEvents + "회" : "0회";
        if (falsePositiveText!= null) {
            falsePositiveText.text = snap.noLiquidFrames > 0
                ? (snap.falsePositiveRate * 100f).ToString("0.0") + "% (" + snap.falsePositiveFrames + "/" + snap.noLiquidFrames + ")"
                : "-";
        }
        if (elapsedText  != null) elapsedText.text  = FormatElapsed(snap.elapsedSeconds);
        if (captureText  != null) captureText.text  = snap.hasFirstGtDetection ? snap.firstGtDetectionElapsed.ToString("0.0") + "s" : "-";
        if (seedText     != null) seedText.text     = ResolveResultLiquidDisplay(snap);
    }

    // ── Export ───────────────────────────────────────────────────────────
    public void SaveDetectionCsv()
    {
        var snap = BuildSnapshot();
        var sb   = new StringBuilder();
        sb.AppendLine("field,value");
        sb.AppendLine("onnx_runs,"        + snap.onnxRuns + "/" + snap.onnxAttempts);
        sb.AppendLine("raw_detects,"      + snap.rawLiquidFrames);
        sb.AppendLine("accepted,"         + snap.acceptedDetections);
        sb.AppendLine("fps,"              + snap.fps.ToString("F1"));
        sb.AppendLine("elapsed,"          + FormatElapsed(snap.elapsedSeconds));
        sb.AppendLine("seed,"             + currentSeed);
        sb.AppendLine("map,"              + CsvEscape(snap.mapLabel));
        sb.AppendLine("floor,"            + CsvEscape(snap.floorLabel));
        sb.AppendLine("lighting,"         + CsvEscape(snap.lightingLabel));
        sb.AppendLine("coverage_percent," + snap.coveragePercent.ToString("F1"));
        if (snap.hasEvalMetrics) {
            sb.AppendLine("mean_iou,"  + snap.meanIou.ToString("F4"));
            sb.AppendLine("precision," + snap.precision.ToString("F4"));
            sb.AppendLine("recall,"    + snap.recall.ToString("F4"));
            sb.AppendLine("f1_score,"  + snap.f1Score.ToString("F4"));
        }
        WriteToFile("detection_", ".csv", sb.ToString());
    }

    public void SaveFinalSummaryCsv()
    {
        var snap   = BuildSnapshot();
        var config = segmentationDetector != null ? segmentationDetector.config : null;
        var det    = segmentationDetector;

        var sb = new StringBuilder();
        sb.AppendLine("timestamp,seed,map_layout,floor,lighting,liquid_type,liquid_count,furniture_count,batch_mode,iterations," +
                      "onnx_status,onnx_runs,onnx_attempts,raw_liquid_frames,gt_detection_events," +
                      "first_detection_elapsed_s,gt_avg_duration_s,gt_total_duration_s," +
                      "fp_rate,fp_frames,no_liquid_frames,coverage_percent," +
                      "mean_iou,precision,recall,f1_score,fps,elapsed_seconds,model_type,model_file,input_resolution");
        sb.AppendLine(string.Join(",",
            CsvEscape(System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
            currentSeed.ToString(),
            CsvEscape(snap.mapLabel),
            CsvEscape(snap.floorLabel),
            CsvEscape(snap.lightingLabel),
            CsvEscape(setupPanel != null ? setupPanel.SelectedLiquidSummaryLabel() : "-"),
            setupPanel != null ? setupPanel.ResolveActiveLiquidCount().ToString() : "0",
            setupPanel != null ? setupPanel.configuredFurnitureCount.ToString() : "0",
            setupPanel != null ? (setupPanel.batchModeEnabled ? "true" : "false") : "false",
            setupPanel != null ? Mathf.Max(1, setupPanel.configuredIterations).ToString() : "1",
            CsvEscape(snap.onnxStatus),
            snap.onnxRuns.ToString(),
            snap.onnxAttempts.ToString(),
            snap.rawLiquidFrames.ToString(),
            snap.gtDetectionEvents.ToString(),
            snap.hasFirstGtDetection ? snap.firstGtDetectionElapsed.ToString("F2") : string.Empty,
            snap.gtDetectionEvents > 0 ? snap.gtDetectionAvgDuration.ToString("F2") : string.Empty,
            snap.gtDetectionTotalDuration > 0f ? snap.gtDetectionTotalDuration.ToString("F2") : string.Empty,
            snap.noLiquidFrames > 0 ? snap.falsePositiveRate.ToString("F4") : string.Empty,
            snap.falsePositiveFrames.ToString(),
            snap.noLiquidFrames.ToString(),
            snap.coveragePercent.ToString("F1"),
            snap.hasEvalMetrics ? snap.meanIou.ToString("F4") : string.Empty,
            snap.hasEvalMetrics ? snap.precision.ToString("F4") : string.Empty,
            snap.hasEvalMetrics ? snap.recall.ToString("F4") : string.Empty,
            snap.hasEvalMetrics ? snap.f1Score.ToString("F4") : string.Empty,
            snap.fps.ToString("F2"),
            snap.elapsedSeconds.ToString("F2"),
            CsvEscape(config != null ? config.modelType.ToString() : "unknown"),
            CsvEscape(config != null && config.modelAsset != null ? config.modelAsset.name : "none"),
            CsvEscape(det != null ? $"{det.RuntimeInputResolution.x}x{det.RuntimeInputResolution.y}" : "unknown")));

        WriteToFile("summary_", ".csv", sb.ToString());
    }

    public void SaveExperimentJson()
    {
        var snap   = BuildSnapshot();
        var config = segmentationDetector != null ? segmentationDetector.config : null;
        var sb     = new StringBuilder();

        sb.AppendLine("{");
        sb.AppendLine("  \"timestamp\": \"" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\",");
        sb.AppendLine("  \"seed\": " + currentSeed + ",");
        sb.AppendLine("  \"environment\": {");
        sb.AppendLine("    \"mapLayout\": \""  + snap.mapLabel   + "\",");
        sb.AppendLine("    \"floor\": \""      + snap.floorLabel + "\",");
        sb.AppendLine("    \"lighting\": \""   + snap.lightingLabel + "\",");
        sb.AppendLine("    \"liquidType\": \"" + (setupPanel != null ? setupPanel.SelectedLiquidSummaryLabel() : "-") + "\",");
        sb.AppendLine("    \"liquidCount\": "  + (setupPanel != null ? setupPanel.configuredLiquidCount : 0) + ",");
        sb.AppendLine("    \"furnitureCount\": "  + (setupPanel != null ? setupPanel.configuredFurnitureCount : 0) + ",");
        sb.AppendLine("    \"nightMode\": false,");
        sb.AppendLine("    \"batchMode\": "    + (setupPanel != null && setupPanel.batchModeEnabled  ? "true" : "false") + ",");
        sb.AppendLine("    \"iterations\": "   + (setupPanel != null ? Mathf.Max(1, setupPanel.configuredIterations) : 1));
        sb.AppendLine("  },");
        sb.AppendLine("  \"model\": {");
        if (config != null) {
            sb.AppendLine("    \"type\": \""             + config.modelType + "\",");
            sb.AppendLine("    \"file\": \""             + (config.modelAsset != null ? config.modelAsset.name : "none") + "\",");
            sb.AppendLine("    \"inputResolution\": \""  + config.inputResolution.x + "x" + config.inputResolution.y + "\",");
            sb.AppendLine("    \"probabilityThreshold\": " + config.probabilityThreshold.ToString("F3") + ",");
            sb.AppendLine("    \"minLiquidPixelRatio\": "  + config.minLiquidPixelRatio.ToString("F4") + ",");
            sb.AppendLine("    \"iouSuccessThreshold\": "  + config.iouSuccessThreshold.ToString("F3"));
        } else {
            sb.AppendLine("    \"type\": \"unknown\"");
        }
        sb.AppendLine("  },");
        sb.AppendLine("  \"results\": {");
        sb.AppendLine("    \"onnxRuns\": "            + snap.onnxRuns + ",");
        sb.AppendLine("    \"onnxAttempts\": "        + snap.onnxAttempts + ",");
        sb.AppendLine("    \"rawLiquidFrames\": "     + snap.rawLiquidFrames + ",");
        sb.AppendLine("    \"gtDetectionEvents\": "   + snap.gtDetectionEvents + ",");
        sb.AppendLine("    \"coveragePercent\": "     + snap.coveragePercent.ToString("F1") + ",");
        sb.AppendLine("    \"fps\": "                 + snap.fps.ToString("F2") + ",");
        sb.AppendLine("    \"elapsedSeconds\": "      + snap.elapsedSeconds.ToString("F1") + ",");
        sb.AppendLine("    \"hasEvalMetrics\": "      + snap.hasEvalMetrics.ToString().ToLower() + ",");
        sb.AppendLine("    \"meanIou\": "             + snap.meanIou.ToString("F4") + ",");
        sb.AppendLine("    \"precision\": "           + snap.precision.ToString("F4") + ",");
        sb.AppendLine("    \"recall\": "              + snap.recall.ToString("F4") + ",");
        sb.AppendLine("    \"f1Score\": "             + snap.f1Score.ToString("F4"));
        sb.AppendLine("  }");
        sb.AppendLine("}");

        WriteToFile("experiment_", ".json", sb.ToString());
    }

    // ── Snapshot builder ─────────────────────────────────────────────────
    ResultSnapshot BuildSnapshot()
    {
        var result   = ResolveSegmentationResult();
        var metrics  = result != null ? result.metrics : null;
        var det      = segmentationDetector ?? (simulationManager != null ? simulationManager.robotViewSegmentationDetector : null);
        var detInfo  = robotMovement != null ? robotMovement.LastLiquidDetectionInfo : default;
        bool hasRobotInfo   = detInfo.sequence > 0;
        bool hasOnnxStop    = simulationManager != null && simulationManager.HasLastOnnxDetection;
        var  onnxDetection  = hasOnnxStop ? simulationManager.LastOnnxDetection : default;

        var s = new ResultSnapshot();
        s.onnxRuns          = det != null ? det.SuccessfulInferenceCount : result != null ? 1 : 0;
        s.onnxAttempts      = det != null ? det.TotalInferenceCount : s.onnxRuns;
        s.rawLiquidFrames   = det != null ? det.RawLiquidDetectionCount : (result != null && result.HasLiquid ? 1 : 0);
        s.hasAnyOnnxDetection = result != null && result.HasLiquid || s.rawLiquidFrames > 0;
        s.acceptedDetections  = simulationManager != null ? simulationManager.OnnxDetectionCount : hasOnnxStop ? 1 : 0;
        s.hasAcceptedDetection= hasRobotInfo || hasOnnxStop || s.acceptedDetections > 0;
        s.confidence = det != null && det.BestRawLiquidConfidence >= 0f ? det.BestRawLiquidConfidence
            : result != null ? result.confidence
            : hasOnnxStop && onnxDetection.confidence >= 0f ? onnxDetection.confidence : -1f;
        if (!s.hasAnyOnnxDetection) s.confidence = -1f;

        string configuredSummary = setupPanel != null ? setupPanel.SelectedLiquidSummaryLabel() : string.Empty;
        string detectedLabel     = hasRobotInfo && !string.IsNullOrEmpty(detInfo.liquidType) ? detInfo.liquidType : string.Empty;
        s.liquidType = !string.IsNullOrEmpty(detectedLabel) ? detectedLabel
            : !string.IsNullOrEmpty(configuredSummary) ? configuredSummary : "None";

        // 누적 메트릭 우선 사용 (전체 GT 프레임 합산 → 오감지/미감지 정확히 반영)
        // 없으면 단일 최고 프레임(BestMetrics) 폴백
        bool useAccumulated = det != null && det.HasAccumulatedMetrics;
        bool useBest        = det != null && det.HasBestMetrics;
        var evalMetrics = useAccumulated ? det.AccumulatedMetrics
                        : useBest        ? det.BestMetrics
                        : metrics;
        s.fps           = det != null && det.LastInferenceFps > 0f ? det.LastInferenceFps
            : metrics != null && metrics.fps > 0f ? metrics.fps : 0f;
        s.hasEvalMetrics= useAccumulated || useBest || (result != null && result.hasGroundTruthMetrics && metrics != null);
        s.meanIou       = evalMetrics != null ? evalMetrics.meanIou   : 0f;
        s.precision     = evalMetrics != null ? evalMetrics.precision  : 0f;
        s.recall        = evalMetrics != null ? evalMetrics.recall     : 0f;
        s.f1Score       = evalMetrics != null ? evalMetrics.f1Score    : 0f;
        s.groundTruthCount = ResolveGtCount();
        s.elapsedSeconds   = runStarted ? Time.unscaledTime - runStartedAt : 0f;
        s.onnxStatus   = setupPanel != null ? setupPanel.ResolveOnnxShortStatus() : "-";
        s.mapLabel     = "-";
        s.floorLabel   = setupPanel != null ? setupPanel.ResolveCurrentFloorLabel() : "-";
        s.lightingLabel= setupPanel != null ? setupPanel.ResolveLightingLabel()     : "-";
        s.coveragePercent = ResolveCoveragePercent();
        s.falsePositiveRate   = det != null ? det.FalsePositiveRate   : 0f;
        s.falsePositiveFrames = det != null ? det.FalsePositiveFrames : 0;
        s.noLiquidFrames      = det != null ? det.NoLiquidFrames      : 0;
        s.gtDetectionEvents        = det != null ? det.GtDetectionEventCount       : 0;
        s.hasFirstGtDetection      = det != null && det.HasFirstGtDetection;
        s.firstGtDetectionElapsed  = det != null ? det.FirstGtDetectionElapsedSeconds  : -1f;
        s.gtDetectionAvgDuration   = det != null ? det.GtDetectionAvgDurationSeconds   : 0f;
        s.gtDetectionTotalDuration = det != null ? det.GtDetectionTotalDurationSeconds : 0f;
        return s;
    }

    // ── Helpers ───────────────────────────────────────────────────────────
    string BuildOnnxConditionLine()
    {
        var det    = segmentationDetector;
        var config = det != null ? det.config : null;
        var rm     = robotMovement;

        string inferenceRate = "-";
        string threshold     = "-";
        string minPixel      = "-";
        string proxStop      = "-";

        if (det != null) {
            float interval = det.inferenceInterval;
            int rateHz = Mathf.RoundToInt(1f / Mathf.Max(0.01f, interval));
            inferenceRate = rateHz + "/s";
        }
        if (config != null) {
            threshold = config.probabilityThreshold.ToString("F2");
            minPixel  = config.minLiquidPixelRatio.ToString("F4");
        }
        if (rm != null)
            proxStop = rm.enableProximityLiquidStop ? "ON" : "OFF";

        return "추론량 " + inferenceRate
            + "  |  임계값 " + threshold
            + "  |  민감도 " + minPixel
            + "  |  근접정지 " + proxStop;
    }

    string BuildConditionLine(ResultSnapshot s)
    {
        string map   = !string.IsNullOrEmpty(s.mapLabel) ? s.mapLabel : "-";
        string floor = !string.IsNullOrEmpty(s.floorLabel)    ? s.floorLabel    : setupPanel != null ? setupPanel.ResolveCurrentFloorLabel() : "-";
        string light = !string.IsNullOrEmpty(s.lightingLabel) ? s.lightingLabel : setupPanel != null ? setupPanel.ResolveLightingLabel()     : "-";
        return map + " | " + floor + " | " + light + " | ONNX " + s.onnxStatus;
    }

    string ResolveResultLiquidDisplay(ResultSnapshot s)
    {
        if (!string.IsNullOrEmpty(s.liquidType) && !s.liquidType.Equals("None", System.StringComparison.OrdinalIgnoreCase))
            return s.liquidType;
        return setupPanel != null ? setupPanel.SelectedLiquidSummaryLabel() : "None";
    }

    RobotViewSegmentationResult ResolveSegmentationResult()
    {
        if (simulationManager != null && simulationManager.LatestSegmentationResult != null)
            return simulationManager.LatestSegmentationResult;
        return segmentationDetector != null ? segmentationDetector.LatestResult : null;
    }

    float ResolveCoveragePercent()
    {
        float v = coverageTracker != null ? coverageTracker.GetCoveragePercent() : 0f;
        if (simulationManager != null && simulationManager.LastIterationCoveragePercent > v)
            v = simulationManager.LastIterationCoveragePercent;
        return Mathf.Clamp(v, 0f, 100f);
    }

    int ResolveGtCount()
    {
        var analysis = simulationManager != null ? simulationManager.LatestRobotViewAnalysis : null;
        return analysis != null && analysis.detections != null ? analysis.detections.Count : 0;
    }

    void WriteToFile(string prefix, string ext, string content)
    {
        string dir  = Path.Combine(Application.persistentDataPath, "Logs");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, prefix + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ext);
        File.WriteAllText(path, content, System.Text.Encoding.UTF8);
        Debug.Log("[ResultPanelUI] 저장 완료: " + path);
    }

    static string FormatElapsed(float seconds)
    {
        seconds = Mathf.Max(0f, seconds);
        return Mathf.FloorToInt(seconds / 60f) + "m " + Mathf.FloorToInt(seconds % 60f).ToString("00") + "s";
    }

    static string CsvEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
