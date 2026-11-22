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
    [SerializeField] Text fpsText;
    [Tooltip("fpsText의 부모 카드 레이블 (자동탐색). '게임 FPS'로 표시.")]
    [SerializeField] Text fpsLabelText;
    [SerializeField] Text onnxConditionText;
    [SerializeField] Text resultCoverageText;

    [Header("UI — Detection Summary")]
    [SerializeField] Text successText;
    [SerializeField] Text missedText;
    [SerializeField] Text falsePositiveText;
    [SerializeField] Text elapsedText;
    [SerializeField] Text captureText;
    [SerializeField] Text seedText;

    // ── Frozen snapshot state ────────────────────────────────────────────
    bool   snapshotFrozen;
    ResultSnapshot frozenSnapshot;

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
        public int    seed;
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
    string _sessionDir = "";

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

    public void SetSessionDirectory(string dir) { _sessionDir = dir ?? ""; }

    public void SetRunContext(int seed, float startTime, bool started)
    {
        currentSeed  = seed;
        runStartedAt = startTime;
        runStarted   = started;
    }

    /// <summary>
    /// 시뮬레이션 완료 시점에 스냅샷을 고정.
    /// 이후 Refresh()는 live 재계산 없이 이 스냅샷을 사용.
    /// </summary>
    public void FreezeSnapshot(string mapLabel = null, float elapsedOverride = -1f, float fpsOverride = -1f)
    {
        frozenSnapshot = BuildSnapshot();
        // 완료 시점에 전달된 값으로 덮어씀 (live 증가 방지)
        if (elapsedOverride >= 0f) frozenSnapshot.elapsedSeconds = elapsedOverride;
        if (fpsOverride > 0f) frozenSnapshot.fps = fpsOverride;
        if (!string.IsNullOrEmpty(mapLabel)) frozenSnapshot.mapLabel = mapLabel;
        snapshotFrozen = true;
        Debug.Log($"[ResultPanelUI] Snapshot frozen — elapsed={frozenSnapshot.elapsedSeconds:F1}s  fps={frozenSnapshot.fps:F2}  map={frozenSnapshot.mapLabel}");
    }

    /// <summary>스냅샷 동결 해제 (Setup 화면으로 돌아갈 때 호출)</summary>
    public void UnfreezeSnapshot()
    {
        snapshotFrozen = false;
    }

    // ── Public Refresh ───────────────────────────────────────────────────
    public void Refresh()
    {
        // FPS 카드 레이블 자동 설정 (한 번만)
        if (fpsLabelText == null && fpsText != null)
        {
            // fpsText의 부모(Metric_FPS) 하위에서 MetricLabel 탐색
            var parent = fpsText.transform.parent;
            if (parent != null)
            {
                var labelT = parent.Find("MetricLabel");
                if (labelT != null) fpsLabelText = labelT.GetComponent<Text>();
            }
        }
        if (fpsLabelText != null && fpsLabelText.text != "게임 FPS")
            fpsLabelText.text = "게임 FPS";

        // 스냅샷이 동결된 경우 live 재계산 없이 고정값 사용
        var snap = snapshotFrozen ? frozenSnapshot : BuildSnapshot();

        if (conditionText       != null) conditionText.text       = BuildConditionLine(snap);
        if (miouText            != null) miouText.text            = snap.hasEvalMetrics ? (snap.meanIou  * 100f).ToString("0.0") + "%" : "-";
        if (precisionText       != null) precisionText.text       = snap.hasEvalMetrics ? (snap.precision* 100f).ToString("0.0") + "%" : "-";
        if (recallText          != null) recallText.text          = snap.hasEvalMetrics ? (snap.recall   * 100f).ToString("0.0") + "%" : "-";
        if (f1Text              != null) f1Text.text              = snap.hasEvalMetrics ? (snap.f1Score  * 100f).ToString("0.0") + "%" : "-";
        if (fpsText             != null) fpsText.text             = snap.fps > 0f ? snap.fps.ToString("0.0") : "-";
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
    public void SaveFinalSummaryCsv()
    {
        var snap   = snapshotFrozen ? frozenSnapshot : BuildSnapshot();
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
            snap.seed.ToString(),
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

        string summaryCsv = sb.ToString();
        WriteToFile("summary.csv", summaryCsv);
        WriteToFile("detection_summary.csv", summaryCsv);
        SaveMissedLiquidsCsv(snap);
        SaveDetectionReadableText(snap);
    }

    public void SaveExperimentJson()
    {
        var snap   = snapshotFrozen ? frozenSnapshot : BuildSnapshot();
        var config = segmentationDetector != null ? segmentationDetector.config : null;
        var sb     = new StringBuilder();

        sb.AppendLine("{");
        sb.AppendLine("  \"timestamp\": \"" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\",");
        sb.AppendLine("  \"seed\": " + snap.seed + ",");
        sb.AppendLine("  \"environment\": {");
        sb.AppendLine("    \"mapLayout\": \""  + snap.mapLabel   + "\",");
        sb.AppendLine("    \"floor\": \""      + snap.floorLabel + "\",");
        sb.AppendLine("    \"lighting\": \""   + snap.lightingLabel + "\",");
        sb.AppendLine("    \"liquidType\": \"" + (setupPanel != null ? setupPanel.SelectedLiquidSummaryLabel() : "-") + "\",");
        sb.AppendLine("    \"liquidCount\": "  + (setupPanel != null ? setupPanel.ResolveActiveLiquidCount() : 0) + ",");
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

        string experimentJson = sb.ToString();
        WriteToFile("experiment.json", experimentJson);
        WriteToFile("final_result.json", experimentJson);
    }

    void SaveMissedLiquidsCsv(ResultSnapshot snap)
    {
        var missed = ResolveMissedLiquidPositions();
        var sb = new StringBuilder();
        sb.AppendLine("liquid_index,liquid_type,pos_x,pos_z");
        for (int i = 0; i < missed.Count; i++) {
            Vector3 p = missed[i];
            sb.AppendLine(string.Join(",",
                i.ToString(),
                CsvEscape(snap.liquidType),
                p.x.ToString("F2"),
                p.z.ToString("F2")));
        }

        WriteToFile("missed_liquids.csv", sb.ToString());
    }

    void SaveDetectionReadableText(ResultSnapshot snap)
    {
        var missed = ResolveMissedLiquidPositions();
        int total = ResolveTotalLiquidObjects();
        int detected = Mathf.Max(0, total - missed.Count);
        float rate = total > 0 ? detected / (float)total * 100f : 0f;

        var sb = new StringBuilder();
        sb.AppendLine("Experiment Result Summary");
        sb.AppendLine("- Model: " + (segmentationDetector != null && segmentationDetector.config != null ? segmentationDetector.config.modelType.ToString() : "-"));
        sb.AppendLine("- Model file: " + (segmentationDetector != null && segmentationDetector.config != null && segmentationDetector.config.modelAsset != null ? segmentationDetector.config.modelAsset.name : "-"));
        sb.AppendLine("- Liquid: " + snap.liquidType);
        sb.AppendLine("- Floor: " + snap.floorLabel);
        sb.AppendLine("- Lighting: " + snap.lightingLabel);
        sb.AppendLine();
        sb.AppendLine("Detection Results");
        sb.AppendLine("- Total liquids: " + total);
        sb.AppendLine("- Detected liquids: " + detected);
        sb.AppendLine("- Missed liquids: " + missed.Count);
        sb.AppendLine("- Detection rate: " + rate.ToString("0.0") + "%");
        sb.AppendLine("- ONNX runs: " + snap.onnxRuns);
        sb.AppendLine("- False positive frames: " + snap.falsePositiveFrames);
        sb.AppendLine();
        sb.AppendLine("Missed Positions");
        if (missed.Count == 0) {
            sb.AppendLine("- none");
        } else {
            for (int i = 0; i < missed.Count; i++) {
                Vector3 p = missed[i];
                sb.AppendLine("- (" + p.x.ToString("F1") + ", " + p.z.ToString("F1") + ")");
            }
        }

        WriteToFile("detection_readable.txt", sb.ToString());
    }

    // ── Snapshot builder ─────────────────────────────────────────────────
    int ResolveTotalLiquidObjects()
    {
        try {
            GameObject[] liquids = GameObject.FindGameObjectsWithTag("Liquid");
            return liquids != null ? liquids.Length : 0;
        }
        catch (UnityException) {
            return setupPanel != null ? setupPanel.ResolveActiveLiquidCount() : 0;
        }
    }

    List<Vector3> ResolveMissedLiquidPositions()
    {
        var missed = new List<Vector3>();
        GameObject[] liquids;
        try { liquids = GameObject.FindGameObjectsWithTag("Liquid"); }
        catch (UnityException) { return missed; }

        if (liquids == null || liquids.Length == 0) {
            return missed;
        }

        var handled = robotMovement != null ? robotMovement.GetHandledLiquidSnapshot() : new List<GameObject>();
        const float matchDistance = 0.75f;

        for (int i = 0; i < liquids.Length; i++) {
            GameObject liquid = liquids[i];
            if (liquid == null) continue;

            bool detected = handled.Contains(liquid);
            if (!detected) {
                Vector3 pos = liquid.transform.position;
                for (int h = 0; h < handled.Count; h++) {
                    GameObject handledLiquid = handled[h];
                    if (handledLiquid == null) continue;
                    Vector2 a = new Vector2(pos.x, pos.z);
                    Vector2 b = new Vector2(handledLiquid.transform.position.x, handledLiquid.transform.position.z);
                    if (Vector2.Distance(a, b) <= matchDistance) {
                        detected = true;
                        break;
                    }
                }
            }

            if (!detected) {
                missed.Add(liquid.transform.position);
            }
        }

        return missed;
    }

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
        s.liquidType = !string.IsNullOrEmpty(configuredSummary) ? configuredSummary : "None";

        // 누적 메트릭 우선 사용 (전체 GT 프레임 합산 → 오감지/미감지 정확히 반영)
        // 없으면 단일 최고 프레임(BestMetrics) 폴백
        bool useAccumulated = det != null && det.HasAccumulatedMetrics;
        bool useBest        = det != null && det.HasBestMetrics;
        var evalMetrics = useAccumulated ? det.AccumulatedMetrics
                        : useBest        ? det.BestMetrics
                        : metrics;
        // FPS: 실제 추론 속도 (횟수/경과시간) 우선 → lastInferenceFps 폴백
        float liveElapsed = runStarted ? Time.unscaledTime - runStartedAt : 0f;
        if (det != null && det.SuccessfulInferenceCount > 0 && liveElapsed > 0f)
            s.fps = det.SuccessfulInferenceCount / liveElapsed;
        else if (det != null && det.LastInferenceFps > 0f)
            s.fps = det.LastInferenceFps;
        else
            s.fps = metrics != null && metrics.fps > 0f ? metrics.fps : 0f;

        s.hasEvalMetrics= useAccumulated || useBest || (result != null && result.hasGroundTruthMetrics && metrics != null);
        s.meanIou       = evalMetrics != null ? evalMetrics.meanIou   : 0f;
        s.precision     = evalMetrics != null ? evalMetrics.precision  : 0f;
        s.recall        = evalMetrics != null ? evalMetrics.recall     : 0f;
        s.f1Score       = evalMetrics != null ? evalMetrics.f1Score    : 0f;
        s.groundTruthCount = ResolveGtCount();
        s.elapsedSeconds   = liveElapsed;
        s.seed             = currentSeed;
        s.onnxStatus   = setupPanel != null ? setupPanel.ResolveOnnxShortStatus() : "-";
        // mapLabel: 방 크기 선택 인덱스 기반 (고정 프리셋 폐기 후 대체)
        s.mapLabel     = setupPanel != null ? setupPanel.ResolveMapLabel() : "-";
        s.floorLabel   = setupPanel != null ? setupPanel.ResolveCurrentFloorLabel() : "-";
        s.lightingLabel= setupPanel != null ? setupPanel.ResolveLightingLabel()     : "-";
        s.coveragePercent = ResolveCoveragePercent();
        s.falsePositiveRate   = det != null ? det.FalsePositiveRate   : 0f;
        s.falsePositiveFrames = det != null ? det.FalsePositiveFrames : 0;
        s.noLiquidFrames      = det != null ? det.NoLiquidFrames      : 0;
        int confirmedGtMatches = hasRobotInfo ? robotMovement.DetectionEventCount : s.acceptedDetections;
        int rawGtEvents = det != null ? det.GtDetectionEventCount : 0;
        s.gtDetectionEvents        = Mathf.Min(rawGtEvents, Mathf.Max(0, confirmedGtMatches));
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

        string modelName     = "-";
        string inferenceRate = "-";
        string threshold     = "-";
        string minPixel      = "-";
        string proxStop      = "-";

        if (config != null) {
            if (config.modelAsset != null) {
                string n = config.modelAsset.name;
                modelName = n.Length > 22 ? n.Substring(0, 22) + "…" : n;
            } else {
                modelName = config.modelType.ToString();
            }
        }
        if (det != null) {
            int rateHz = Mathf.RoundToInt(1f / Mathf.Max(0.01f, det.inferenceInterval));
            inferenceRate = rateHz + "/s";
        }
        if (config != null) {
            threshold = config.probabilityThreshold.ToString("F2");
            minPixel  = config.minLiquidPixelRatio.ToString("F4");
        }
        if (rm != null)
            proxStop = rm.enableProximityLiquidStop ? "ON" : "OFF";

        return modelName
            + "  |  추론량 " + inferenceRate
            + "  |  임계값 " + threshold
            + "  |  민감도 " + minPixel
            + "  |  근접정지 " + proxStop;
    }

    string BuildConditionLine(ResultSnapshot s)
    {
        // 스냅샷 값 우선, live fallback 없음 (frozen 상태에서 변동 방지)
        string map   = !string.IsNullOrEmpty(s.mapLabel)     ? s.mapLabel    : "-";
        string floor = !string.IsNullOrEmpty(s.floorLabel)   ? s.floorLabel  : "-";
        string light = !string.IsNullOrEmpty(s.lightingLabel)? s.lightingLabel: "-";
        var det    = segmentationDetector;
        var config = det != null ? det.config : null;
        string model = config != null && config.modelAsset != null ? config.modelAsset.name : (config != null ? config.modelType.ToString() : "-");
        if (model.Length > 22) model = model.Substring(0, 22) + "…";

        // 임계값·민감도·추론량 (FPS는 하단 게임FPS 카드와 혼동 방지를 위해 헤더에서 제외)
        string thr      = config != null ? "thr=" + config.probabilityThreshold.ToString("F2") : "thr=-";
        string sens     = config != null ? "sens=" + config.minLiquidPixelRatio.ToString("F4") : "sens=-";
        string count    = s.onnxRuns > 0 ? s.onnxRuns + "회" : "-";
        string onnxPart = thr + " " + sens + " " + count;

        return model + " | " + map + " | " + floor + " | " + light + " | " + onnxPart;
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
        if (setupPanel != null) return setupPanel.ResolveActiveLiquidCount();
        var analysis = simulationManager != null ? simulationManager.LatestRobotViewAnalysis : null;
        return analysis != null && analysis.detections != null ? analysis.detections.Count : 0;
    }

    void WriteToFile(string filename, string content)
    {
        string dir = !string.IsNullOrEmpty(_sessionDir)
            ? Path.Combine(_sessionDir, "result")
            : Path.Combine(Application.persistentDataPath, "Logs", System.DateTime.Now.ToString("yyyy-MM-dd"), "adhoc", "result");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, filename);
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
