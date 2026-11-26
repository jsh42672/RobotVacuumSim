using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Simulation 페이지 전용 UI 표시 로직.
/// 상태 표시, 감지 오버레이, 뷰 전환을 담당합니다.
/// </summary>
[DisallowMultipleComponent]
public class SimulationPanelUI : MonoBehaviour
{
    enum SimulationViewMode { TopView, Scene3D, RobotCamera }

    [Header("Preview")]
    [Range(0f, 0.2f)] public float robotCameraPreviewBottomCrop = 0f;
    [Tooltip("마스크 오버레이 표시 방식")]
    public MaskDisplayMode maskDisplayMode = MaskDisplayMode.GroundWarp;
    Material maskWarpMaterial;
    LiquidManager warpLiquidManager;
    bool maskOverlayShown;

    // ── UI References ───────────────────────────────────────────────────
    [Header("UI — Viewport")]
    [SerializeField] RawImage   simulationViewportImage;
    [SerializeField] RectTransform simulationDetectionOverlay;
    [SerializeField] RawImage   simulationMaskOverlayImage;

    [Header("UI — Status")]
    [SerializeField] Text  simulationCenterTitle;
    [SerializeField] Text  simulationCenterSub;
    [SerializeField] Text  simulationStateText;
    [SerializeField] Image simulationStateBg;

    [Header("UI — Info Bar")]
    [SerializeField] Text mapValueText;
    [SerializeField] Text lightValueText;
    [SerializeField] Text furnitureValueText;
    [SerializeField] Text liquidValueText;
    [SerializeField] Text floorValueText;
    [SerializeField] Text onnxValueText;
    /// <summary>감지 여부 Panel의 Value 텍스트 — 감지 상태/거부 이유 실시간 표시</summary>
    [SerializeField] Text detectionStatusValueText;
    /// <summary>감지된 액체 Panel의 Value 텍스트 — "X / N" 진행 표시</summary>
    [SerializeField] Text detectedLiquidCountText;

    [Header("UI — Progress")]
    [SerializeField] Text  progressText;
    [SerializeField] Image progressFill;
    [SerializeField] Text  batchProgressText;

    [Header("UI — Controls")]
    [SerializeField] Button topViewButton;
    [SerializeField] Button sceneViewButton;
    [SerializeField] Button robotViewButton;
    [SerializeField] TopViewCameraController topViewCamera;
    [SerializeField] Button simulationActionButton;
    [SerializeField] Text   simulationActionButtonText;
    [SerializeField] Image[] speedChipsArray = new Image[0];

    [Header("UI — Log")]
    [SerializeField] Text[] logRowTexts = new Text[0];

    // ── Colors ──────────────────────────────────────────────────────────
    static readonly Color Active       = new Color(0.06f, 0.06f, 0.06f, 1f);
    static readonly Color Surface      = Color.white;
    static readonly Color Chrome       = new Color(0.942f, 0.936f, 0.910f, 1f);
    static readonly Color TextPrimary  = new Color(0.08f, 0.08f, 0.08f, 1f);
    static readonly Color TextSecondary= new Color(0.36f, 0.36f, 0.36f, 1f);
    static readonly Color Ok    = new Color(0.23f, 0.43f, 0.07f, 1f);
    static readonly Color OkBg  = new Color(0.918f, 0.957f, 0.870f, 1f);
    static readonly Color Warn  = new Color(0.52f, 0.31f, 0.04f, 1f);
    static readonly Color WarnBg= new Color(0.980f, 0.930f, 0.840f, 1f);
    static readonly Color Info  = new Color(0.09f, 0.37f, 0.64f, 1f);
    static readonly Color InfoBg= new Color(0.900f, 0.945f, 0.985f, 1f);

    readonly List<Image>  speedChips = new List<Image>();
    readonly List<Text>   logRows    = new List<Text>();
    readonly List<string> eventLog   = new List<string>();

    // 3등급 로그 — 상위 2행 고정, 나머지는 이벤트 FIFO
    string _statusLine     = "";
    string _diagnosticLine = "";
    readonly List<GameObject> detectionBoxes = new List<GameObject>();
    readonly float[] speedOptions = { 1f, 2f, 4f, 8f, 16f };

    SimulationViewMode viewMode = SimulationViewMode.RobotCamera;
    Font _font;

    // Panel references (set by coordinator)
    SimulationManager simulationManager;
    BasicRobotNavMovement robotMovement;
    ExplorationCoverageTracker coverageTracker;
    RobotViewSegmentationSentisDetector segmentationDetector;
    RobotDownCameraController robotDownCamera;
    SetupPanelUI setupPanel;

    void Start()
    {
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        CopyToList(speedChipsArray, speedChips);
        BuildLogRows();
        SyncTopViewCamera(); // 초기 모드(RobotCamera)에서 TopView 카메라 비활성화
    }

    /// <summary>
    /// Inspector 배열(logRowTexts)과 씬에서 이름으로 탐색한 LogRow를 합쳐
    /// 최대 8개의 로그 행을 구성합니다.
    /// </summary>
    void BuildLogRows()
    {
        logRows.Clear();

        // 1) Inspector에 연결된 항목 먼저 추가 (null 제외)
        if (logRowTexts != null)
        {
            foreach (var t in logRowTexts)
                if (t != null) logRows.Add(t);
        }

        // 2) 이름으로 자동 탐색 — Inspector에 없는 LogRow0~7 보충
        for (int i = 0; i < 8; i++)
        {
            string goName = "LogRow" + i;
            // 이미 같은 이름의 행이 있으면 건너뜀
            bool alreadyAdded = false;
            foreach (var existing in logRows)
            {
                if (existing != null && existing.gameObject.name == goName)
                {
                    alreadyAdded = true;
                    break;
                }
            }
            if (alreadyAdded) continue;

            var go = GameObject.Find(goName);
            if (go == null) continue;
            var txt = go.GetComponent<Text>();
            if (txt != null) logRows.Add(txt);
        }

        // 3) 순서 보장: LogRow0, LogRow1, ..., LogRow7
        logRows.Sort((a, b) =>
        {
            int ia = ExtractRowIndex(a);
            int ib = ExtractRowIndex(b);
            return ia.CompareTo(ib);
        });
    }

    static int ExtractRowIndex(Text t)
    {
        if (t == null) return 99;
        string name = t.gameObject.name;
        // "LogRow5" → 5
        if (name.StartsWith("LogRow") && int.TryParse(name.Substring(6), out int idx))
            return idx;
        return 99;
    }

    /// <summary>코디네이터가 씬 레퍼런스를 주입합니다.</summary>
    public void SetReferences(SimulationManager sm, BasicRobotNavMovement rm,
        ExplorationCoverageTracker ct, RobotViewSegmentationSentisDetector sd,
        RobotDownCameraController rdc, SetupPanelUI sp)
    {
        simulationManager    = sm;
        robotMovement        = rm;
        coverageTracker      = ct;
        segmentationDetector = sd;
        robotDownCamera      = rdc;
        setupPanel           = sp;
        // Inspector 미연결 시 이름으로 자동 탐색. GameObject.Find 는 페이지가 꺼져 있을 때(시작 시점) 못 찾아 칸이 비어 있었음 → 비활성 포함 자식 탐색
        if (detectionStatusValueText == null) detectionStatusValueText = FindChildText(transform, "Value_감지여부");
        if (detectedLiquidCountText == null) detectedLiquidCountText = FindChildText(transform, "Value_감지");
    }

    static Text FindChildText(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Text>(true)) if (t.gameObject.name == name) return t;
        return null;
    }

    /// <summary>액체 단위 감지 수(GT 비교 기준, 없으면 로봇 감지 횟수)</summary>
    public System.Func<string> DetectedLiquidLabel { get; set; }
    public System.Func<string> RepeatProgressLabel { get; set; }

    // ── Public Refresh ───────────────────────────────────────────────────
    public void Refresh(SimulationDashboard.DashboardStage stage, bool disableSpeedControl, int speedIndex)
    {
        bool rawOnnxDetected = HasRawOnnxDetection();

        if (simulationStateText != null) {
            bool showRaw = stage == SimulationDashboard.DashboardStage.Exploring && rawOnnxDetected;
            simulationStateText.text  = showRaw ? "ONNX 감지" : StageLabel(stage);
            simulationStateText.color = showRaw ? Info : StageTextColor(stage);
        }
        if (simulationStateBg != null)
            simulationStateBg.color = stage == SimulationDashboard.DashboardStage.Exploring && rawOnnxDetected ? InfoBg : StageBgColor(stage);

        // ── 뷰포트 텍스처 ──────────────────────────────────────────────
        // 추론은 RobotCamera에서 항상 독립 동작 — 뷰 전환과 무관
        Texture robotTexture  = ResolveRobotTexture();
        if (segmentationDetector != null) segmentationDetector.keepSyncedFrames = maskDisplayMode == MaskDisplayMode.Synced;
        // 동기화 모드: 마스크를 만든 바로 그 프레임을 보여 준다
        if (maskDisplayMode == MaskDisplayMode.Synced && IsOverlayMask() && segmentationDetector != null && segmentationDetector.LatestSyncedFrame != null)
            robotTexture = segmentationDetector.LatestSyncedFrame;
        Texture topTexture    = topViewCamera != null ? topViewCamera.TargetTexture : null;
        bool showRobotTexture = viewMode == SimulationViewMode.RobotCamera && robotTexture != null;
        bool showTopTexture   = viewMode == SimulationViewMode.TopView      && topTexture  != null;
        Texture activeTexture = showRobotTexture ? robotTexture : showTopTexture ? (Texture)topTexture : null;
        bool showTexture      = activeTexture != null;
        float bottomCrop      = showRobotTexture ? Mathf.Clamp01(robotCameraPreviewBottomCrop) : 0f;
        if (simulationViewportImage != null) {
            simulationViewportImage.enabled = showTexture;
            simulationViewportImage.texture = showTexture ? activeTexture : null;
            simulationViewportImage.uvRect  = new Rect(0f, bottomCrop, 1f, 1f - bottomCrop);
        }

        // 감지 오버레이는 로봇 카메라 뷰에서만 표시 (탑뷰에서는 숨김)
        var uvRect = new Rect(0f, bottomCrop, 1f, 1f - bottomCrop);
        RefreshDetectionOverlay(stage, showRobotTexture, uvRect);

        if (simulationCenterTitle != null) simulationCenterTitle.text = ViewModeLabel(viewMode);
        if (simulationCenterSub   != null) {
            if (showRobotTexture)
                simulationCenterSub.text = stage == SimulationDashboard.DashboardStage.Detection
                    ? (UsesManualDetectionContinue()
                        ? "감지 결과 확인 중 - 탐색 재개를 누르면 재개"
                        : "감지됨 - 잠시 후 자동으로 탐색 재개") : "";
            else if (showTopTexture)
                simulationCenterSub.text = "";
            else if (viewMode == SimulationViewMode.RobotCamera)
                simulationCenterSub.text = "로봇 카메라 RenderTexture 없음";
            else if (viewMode == SimulationViewMode.TopView)
                simulationCenterSub.text = topViewCamera == null ? "TopViewCamera 없음" : "";
            else
                simulationCenterSub.text = "";
        }

        if (setupPanel != null) {
            if (mapValueText       != null) mapValueText.text       = setupPanel.ResolveMapLabel();
            if (lightValueText     != null) lightValueText.text     = setupPanel.ResolveLightingLabel();
            if (furnitureValueText != null) furnitureValueText.text = setupPanel.configuredFurnitureCount + "개";
            if (liquidValueText    != null) liquidValueText.text    = setupPanel.SelectedLiquidSummaryLabel() + " " + setupPanel.ResolveActiveLiquidCount() + "개";
            if (floorValueText     != null) floorValueText.text     = setupPanel.ResolveCurrentFloorLabel();
            if (onnxValueText      != null) onnxValueText.text      = setupPanel.BuildOnnxConditionLine();
        }
        if (detectionStatusValueText != null)
            detectionStatusValueText.text = BuildDetectionStatusText();
        if (detectedLiquidCountText != null && setupPanel != null) {
            if (DetectedLiquidLabel != null) detectedLiquidCountText.text = DetectedLiquidLabel();
            else {
                int detected = robotMovement != null ? robotMovement.DetectionEventCount : 0;
                int total    = setupPanel.ResolveActiveLiquidCount();
                detectedLiquidCountText.text = detected + " / " + total;
            }
        }

        float coverage01 = ResolveCoverage01();
        if (progressFill != null) progressFill.rectTransform.anchorMax = new Vector2(coverage01, 1f);
        if (progressText != null) progressText.text = Mathf.RoundToInt(coverage01 * 100f) + "%";

        // 반복 회차는 RepeatTestRunner 기준(예전 SimulationLoop 의 totalIterations 는 쓰지 않음)
        if (batchProgressText != null) batchProgressText.text = RepeatProgressLabel != null ? RepeatProgressLabel() : string.Empty;

        RefreshViewButtons();
        RefreshChips(speedChips, speedIndex);
        if (disableSpeedControl) RefreshDisabledChips(speedChips);
        RefreshActionButton(stage);
        RefreshLogs();
    }

    // ── View Mode ─────────────────────────────────────────────────────────
    public void SetTopView()   { viewMode = SimulationViewMode.TopView;    SyncTopViewCamera(); }
    // 3인칭 모드는 표시할 텍스처가 없어 빈 화면이었음 → 로봇 카메라로 대체
    public void SetSceneView() { viewMode = SimulationViewMode.RobotCamera; SyncTopViewCamera(); }
    public void SetRobotView() { viewMode = SimulationViewMode.RobotCamera; SyncTopViewCamera(); }
    public void CycleView()    { viewMode = viewMode == SimulationViewMode.TopView ? SimulationViewMode.RobotCamera : SimulationViewMode.TopView; SyncTopViewCamera(); }

    /// <summary>새 시뮬레이션 화면(SimulationLiveView)이 탑뷰를 항상 보여 주면 true</summary>
    public bool KeepTopViewActive { get; set; }
    public TopViewCameraController TopViewCamera => topViewCamera;

    void SyncTopViewCamera()
    {
        if (topViewCamera != null)
            topViewCamera.SetRenderingActive(KeepTopViewActive || viewMode == SimulationViewMode.TopView);
    }

    public void ForceTopViewActive() { KeepTopViewActive = true; SyncTopViewCamera(); }

    // ── Logging — 3등급 ──────────────────────────────────────────────────
    /// <summary>Tier 1: 중요 이벤트. 타임스탬프와 함께 FIFO에 추가.</summary>
    public void AddLog(string message)
    {
        int maxEvents = Mathf.Max(12, logRows.Count - 2);
        eventLog.Insert(0, "[" + System.DateTime.Now.ToString("HH:mm:ss") + "] " + message);
        while (eventLog.Count > maxEvents) eventLog.RemoveAt(eventLog.Count - 1);
    }

    public IReadOnlyList<string> RecentLogs => eventLog;
    public string StatusLine => _statusLine;

    /// <summary>Tier 2: 현재 상태 한 줄. 매 호출마다 덮어씀.</summary>
    public void SetStatus(string message) => _statusLine = message ?? "";

    /// <summary>Tier 3: 진단 카운터 한 줄. 매 호출마다 덮어씀.</summary>
    public void SetDiagnostic(string message) => _diagnosticLine = message ?? "";

    public void ClearLog()
    {
        eventLog.Clear();
        _statusLine     = "";
        _diagnosticLine = "";
    }

    // ── Detection overlay ─────────────────────────────────────────────────
    void RefreshDetectionOverlay(SimulationDashboard.DashboardStage stage, bool showRobotTexture, Rect uvRect)
    {
        if (simulationDetectionOverlay == null) return;

        var maskOverlay = EnsureMaskOverlayImage();
        Texture maskTex = IsOverlayMask() && showRobotTexture ? ResolveMaskTexture() : null;
        if (maskOverlay != null) {
            maskOverlay.gameObject.SetActive(maskTex != null);
            maskOverlay.texture = maskTex;
            maskOverlayShown = maskTex != null;
            bool warp = maskDisplayMode == MaskDisplayMode.GroundWarp;
            if (warp && maskWarpMaterial == null) maskWarpMaterial = MaskGroundWarp.CreateMaterial();
            maskOverlay.material = warp ? maskWarpMaterial : null;
            maskOverlay.uvRect  = uvRect;
        }

        if (IsOverlayNone()) {
            simulationDetectionOverlay.gameObject.SetActive(false);
            HideBoxes();
            return;
        }

        bool rawDetected   = HasRawOnnxDetection();
        bool shouldShowBox = IsOverlayBox() && showRobotTexture
            && (stage == SimulationDashboard.DashboardStage.Detection || rawDetected);
        bool shouldShow = shouldShowBox || maskTex != null;
        simulationDetectionOverlay.gameObject.SetActive(shouldShow);
        if (!shouldShowBox) { HideBoxes(); return; }

        if (stage == SimulationDashboard.DashboardStage.Detection && TryShowRobotStopBox(uvRect)) return;
        if (TryShowRawOnnxBox(uvRect)) return;
        if (stage == SimulationDashboard.DashboardStage.Detection && TryShowPredictionBox(uvRect)) return;
        HideBoxes();
    }

    bool TryShowRobotStopBox(Rect uvRect)
    {
        if (simulationManager == null || !simulationManager.HasLastRobotStopDetection) return false;
        var d = simulationManager.LastRobotStopDetection;
        Color c = d.label != null && d.label.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0
            ? new Color(0.2f, 0.85f, 1f, 1f) : new Color(1f, 0.78f, 0.1f, 1f);
        if (!DrawBox(0, d.normalizedRect, uvRect, "DETECTED " + d.label, c)) return false;
        HideBoxes(1);
        return true;
    }

    bool TryShowRawOnnxBox(Rect uvRect)
    {
        var result = ResolveSegmentationResult();
        if (result == null || !result.HasLiquid) return false;
        var nr = result.normalizedBounds;
        if (nr.width <= 0f || nr.height <= 0f) return false;
        string label = "ONNX " + Mathf.RoundToInt(result.confidence * 100f) + "%";
        if (!DrawBox(0, nr, uvRect, label, new Color(0.1f, 0.85f, 1f, 1f))) return false;
        HideBoxes(1);
        return true;
    }

    bool TryShowPredictionBox(Rect uvRect)
    {
        var preds = simulationManager != null ? simulationManager.LatestPredictionResults : null;
        if (preds == null || preds.Count == 0) return false;
        int best = 0; float bestConf = preds[0].confidence;
        for (int i = 1; i < preds.Count; i++) if (preds[i].confidence > bestConf) { bestConf = preds[i].confidence; best = i; }
        var p = preds[best];
        string label = "DETECTED " + p.label + (p.confidence >= 0f ? " " + Mathf.RoundToInt(p.confidence * 100f) + "%" : "");
        if (!DrawBox(0, p.normalizedRect, uvRect, label, new Color(0.1f, 0.85f, 1f, 1f))) return false;
        HideBoxes(1);
        return true;
    }

    bool DrawBox(int index, Rect normalizedRect, Rect uvRect, string label, Color color)
    {
        if (!TryMapToDisplay(normalizedRect, uvRect, out Rect display)) return false;
        var box = GetOrCreateBox(index);
        box.SetActive(true);
        var rt = box.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(display.xMin, display.yMin);
        rt.anchorMax = new Vector2(display.xMax, display.yMax);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = box.GetComponent<Image>();
        if (img != null) img.color = Color.clear;
        SetBorderColor(box.transform, color);
        var txt = box.GetComponentInChildren<Text>(true);
        if (txt != null) txt.gameObject.SetActive(false);
        var lbg = box.transform.Find("LabelBg");
        if (lbg != null) lbg.gameObject.SetActive(false);
        return true;
    }

    bool TryMapToDisplay(Rect src, Rect uvRect, out Rect result)
    {
        float uw = Mathf.Max(0.0001f, uvRect.width);
        float uh = Mathf.Max(0.0001f, uvRect.height);
        float xMin = (src.xMin - uvRect.xMin) / uw;
        float xMax = (src.xMax - uvRect.xMin) / uw;
        float yMin = (src.yMin - uvRect.yMin) / uh;
        float yMax = (src.yMax - uvRect.yMin) / uh;
        if (xMax <= 0f || xMin >= 1f || yMax <= 0f || yMin >= 1f) { result = Rect.zero; return false; }
        xMin = Mathf.Clamp01(xMin); xMax = Mathf.Clamp01(xMax);
        yMin = Mathf.Clamp01(yMin); yMax = Mathf.Clamp01(yMax);
        if (xMax - xMin < 0.01f || yMax - yMin < 0.01f) { result = Rect.zero; return false; }
        result = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        return true;
    }

    GameObject GetOrCreateBox(int index)
    {
        while (detectionBoxes.Count <= index) {
            var box = CreateRect("DetectionBox_" + detectionBoxes.Count, simulationDetectionOverlay);
            var img = box.gameObject.AddComponent<Image>();
            img.color = Color.clear; img.raycastTarget = false;
            CreateBorder(box, new Color(1f, 0.78f, 0.1f, 0.95f), 2f);
            var lbg = CreateRect("LabelBg", box);
            lbg.anchorMin = new Vector2(0f, 1f); lbg.anchorMax = new Vector2(0f, 1f);
            lbg.pivot = new Vector2(0f, 0f); lbg.anchoredPosition = new Vector2(0f, 3f);
            lbg.sizeDelta = new Vector2(142f, 20f);
            lbg.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);
            lbg.gameObject.SetActive(false);
            var lr = CreateRect("Label", lbg);
            lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(6f, 0f); lr.offsetMax = new Vector2(-6f, 0f);
            var lt = lr.gameObject.AddComponent<Text>();
            lt.font = _font; lt.fontSize = 11; lt.color = Color.white;
            lt.alignment = TextAnchor.MiddleLeft; lt.text = "DETECTED";
            lt.raycastTarget = false; lt.horizontalOverflow = HorizontalWrapMode.Overflow;
            detectionBoxes.Add(box.gameObject);
        }
        return detectionBoxes[index];
    }

    // 로봇이 움직인 뒤의 카메라 자세로 마스크 위치 보정 행렬 갱신
    void LateUpdate()
    {
        if (!maskOverlayShown || maskDisplayMode != MaskDisplayMode.GroundWarp || maskWarpMaterial == null || segmentationDetector == null || robotDownCamera == null) return;
        if (warpLiquidManager == null) warpLiquidManager = FindAnyObjectByType<LiquidManager>();
        float planeY = warpLiquidManager != null ? warpLiquidManager.SurfaceHeight : 0f;
        MaskGroundWarp.Apply(maskWarpMaterial, robotDownCamera.CaptureCamera, segmentationDetector.LatestResultViewProj, planeY, true);
    }

    void OnDestroy()
    {
        if (maskWarpMaterial != null) Destroy(maskWarpMaterial);
    }

    RawImage EnsureMaskOverlayImage()
    {
        if (simulationDetectionOverlay == null) return null;
        if (simulationMaskOverlayImage != null) return simulationMaskOverlayImage;
        var existing = simulationDetectionOverlay.Find("MaskOverlay");
        if (existing != null) { simulationMaskOverlayImage = existing.GetComponent<RawImage>(); return simulationMaskOverlayImage; }
        var rt = CreateRect("MaskOverlay", simulationDetectionOverlay);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        simulationMaskOverlayImage = rt.gameObject.AddComponent<RawImage>();
        simulationMaskOverlayImage.raycastTarget = false;
        simulationMaskOverlayImage.color = new Color(1f, 1f, 1f, 0.82f);
        simulationMaskOverlayImage.gameObject.SetActive(false);
        return simulationMaskOverlayImage;
    }

    void CreateBorder(RectTransform parent, Color color, float t)
    {
        CreateBorderLine(parent, "BorderTop",    color, new Vector2(0f,1f), new Vector2(1f,1f), new Vector2(0f,-t), Vector2.zero);
        CreateBorderLine(parent, "BorderBottom", color, Vector2.zero,       new Vector2(1f,0f), Vector2.zero,       new Vector2(0f,t));
        CreateBorderLine(parent, "BorderLeft",   color, Vector2.zero,       new Vector2(0f,1f), Vector2.zero,       new Vector2(t,0f));
        CreateBorderLine(parent, "BorderRight",  color, new Vector2(1f,0f), Vector2.one,        new Vector2(-t,0f), Vector2.zero);
    }

    void CreateBorderLine(RectTransform parent, string name, Color color, Vector2 ancMin, Vector2 ancMax, Vector2 offMin, Vector2 offMax)
    {
        var line = CreateRect(name, parent);
        line.anchorMin = ancMin; line.anchorMax = ancMax;
        line.offsetMin = offMin; line.offsetMax = offMax;
        line.gameObject.AddComponent<Image>().color = color;
    }

    void SetBorderColor(Transform box, Color color)
    {
        color.a = 0.95f;
        SetLineColor(box, "BorderTop",    color);
        SetLineColor(box, "BorderBottom", color);
        SetLineColor(box, "BorderLeft",   color);
        SetLineColor(box, "BorderRight",  color);
    }

    void SetLineColor(Transform box, string lineName, Color color)
    {
        var line = box != null ? box.Find(lineName) : null;
        var img  = line != null ? line.GetComponent<Image>() : null;
        if (img != null) img.color = color;
    }

    void HideBoxes(int startIndex = 0)
    {
        for (int i = startIndex; i < detectionBoxes.Count; i++)
            if (detectionBoxes[i] != null) detectionBoxes[i].SetActive(false);
    }

    RectTransform CreateRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    // ── UI Refresh helpers ────────────────────────────────────────────────
    void RefreshViewButtons()
    {
        RefreshButton(topViewButton,   viewMode == SimulationViewMode.TopView);
        RefreshButton(sceneViewButton, viewMode == SimulationViewMode.Scene3D);
        RefreshButton(robotViewButton, viewMode == SimulationViewMode.RobotCamera);
    }

    void RefreshButton(Button btn, bool active)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null) img.color = active ? Chrome : Surface;
        var txt = btn.GetComponentInChildren<Text>(true);
        if (txt != null) txt.color = active ? TextPrimary : TextSecondary;
    }

    /// <summary>
    /// 구 컴포넌트(SimulationDashboardUI) 삭제로 Inspector onClick이 끊어진 경우
    /// Dashboard가 Awake에서 런타임으로 재연결합니다.
    /// </summary>
    public void WireActionButton(UnityEngine.Events.UnityAction action)
    {
        if (simulationActionButton == null) return;
        simulationActionButton.onClick.RemoveListener(action);
        simulationActionButton.onClick.AddListener(action);
    }

    void RefreshActionButton(SimulationDashboard.DashboardStage stage)
    {
        bool showManualDetectionContinue = stage == SimulationDashboard.DashboardStage.Detection && UsesManualDetectionContinue();
        if (simulationActionButtonText != null)
            simulationActionButtonText.text = showManualDetectionContinue ? "탐색 재개"
                : Mathf.Approximately(Time.timeScale, 0f) ? "재개" : "일시정지";
        if (simulationActionButton != null) {
            var img = simulationActionButton.GetComponent<Image>();
            if (img != null) img.color = showManualDetectionContinue ? WarnBg : Surface;
        }
    }

    bool UsesManualDetectionContinue()
    {
        return setupPanel == null || !setupPanel.autoResumeAfterDetectionInSimulation;
    }

    void RefreshChips(List<Image> chips, int activeIndex)
    {
        if (chips == null) return;
        for (int i = 0; i < chips.Count; i++) {
            var chip = chips[i];
            if (chip == null) continue;
            bool active = i == activeIndex;
            chip.color = active ? Active : Surface;
            var txt = chip.GetComponentInChildren<Text>(true);
            if (txt != null) txt.color = active ? Color.white : TextSecondary;
            // 비활성화 복원 (RefreshDisabledChips가 덮어쓰기 전 기본값 보장)
            var btn = chip.GetComponent<Button>();
            if (btn != null) btn.interactable = true;
        }
    }

    void RefreshDisabledChips(List<Image> chips)
    {
        if (chips == null) return;
        foreach (var chip in chips) {
            if (chip == null) continue;
            chip.color = Chrome;
            var txt = chip.GetComponentInChildren<Text>(true);
            // 텍스트를 반투명하게 처리해 비활성 상태를 시각적으로 명확히 표현
            if (txt != null) txt.color = new Color(TextSecondary.r, TextSecondary.g, TextSecondary.b, 0.38f);
            // 클릭 완전 차단 — hover 효과도 사라짐
            var btn = chip.GetComponent<Button>();
            if (btn != null) btn.interactable = false;
        }
    }

    void RefreshLogs()
    {
        if (logRows.Count == 0) return;

        // Row 0: Status (Tier 2)
        if (logRows.Count > 0) {
            logRows[0].text  = _statusLine;
            logRows[0].color = string.IsNullOrEmpty(_statusLine) ? TextSecondary : Info;
        }

        // Row 1: Diagnostic (Tier 3)
        if (logRows.Count > 1) {
            logRows[1].text  = _diagnosticLine;
            logRows[1].color = TextSecondary;
        }

        // Row 2+: Events FIFO (Tier 1)
        for (int i = 2; i < logRows.Count; i++) {
            int ei = i - 2;
            logRows[i].text  = ei < eventLog.Count ? eventLog[ei] : "";
            logRows[i].color = TextPrimary;
        }
    }

    // ── Resolve helpers ───────────────────────────────────────────────────
    float ResolveCoverage01()
    {
        if (coverageTracker == null) return 0f;
        return Mathf.Clamp01(coverageTracker.GetCoveragePercent() / 100f);
    }

    Texture ResolveRobotTexture()
    {
        // 카메라 고해상도 Display 텍스처 우선; robotViewDebugTexture는 ONNX 디버그 fallback
        if (robotDownCamera != null && robotDownCamera.targetTexture != null)
            return robotDownCamera.targetTexture;
        if (simulationManager != null && simulationManager.robotViewDebugTexture != null)
            return simulationManager.robotViewDebugTexture;
        return null;
    }

    RobotViewSegmentationResult ResolveSegmentationResult()
    {
        if (simulationManager != null && simulationManager.LatestSegmentationResult != null)
            return simulationManager.LatestSegmentationResult;
        return segmentationDetector != null ? segmentationDetector.LatestResult : null;
    }

    Texture ResolveMaskTexture()
    {
        var seg = ResolveSegmentationResult();
        if (seg != null && seg.maskTexture != null) return seg.maskTexture;
        var analysis = simulationManager != null ? simulationManager.LatestRobotViewAnalysis : null;
        return analysis != null ? analysis.maskTexture : null;
    }

    bool HasRawOnnxDetection()
    {
        var r = ResolveSegmentationResult();
        return r != null && r.HasLiquid && r.normalizedBounds.width > 0f && r.normalizedBounds.height > 0f;
    }

    bool IsOverlayBox()  => setupPanel != null && setupPanel.selectedOverlayModeIndex == 0;
    bool IsOverlayMask() => setupPanel != null && setupPanel.selectedOverlayModeIndex == 1;
    bool IsOverlayNone() => setupPanel != null && setupPanel.selectedOverlayModeIndex == 2;

    // ── Detection status text ─────────────────────────────────────────────
    string BuildDetectionStatusText()
    {
        var det    = segmentationDetector ?? (simulationManager != null ? simulationManager.robotViewSegmentationDetector : null);
        var result = det != null ? det.LatestResult : ResolveSegmentationResult();
        if (result == null) return "추론 대기";

        if (result.isDetected)
            return $"감지됨 ({result.confidence * 100f:F0}%)";

        if (result.hasRawCandidate) {
            string reason = string.IsNullOrEmpty(result.rawRejectionReason) ? "알 수 없음" : result.rawRejectionReason;
            return $"후보 감지 — 거부: {reason}\nrawRatio={result.rawLiquidPixelRatio * 100f:F2}%  conf={result.rawConfidence * 100f:F0}%";
        }

        return "미감지";
    }

    // ── Stage labels ──────────────────────────────────────────────────────
    static string StageLabel(SimulationDashboard.DashboardStage s)
    {
        switch (s) {
            case SimulationDashboard.DashboardStage.Detection: return "탐지됨";
            case SimulationDashboard.DashboardStage.Paused:    return "일시정지 됨";
            case SimulationDashboard.DashboardStage.Complete:  return "순회 완료";
            default:                        return "탐색 중";
        }
    }

    static Color StageTextColor(SimulationDashboard.DashboardStage s) =>
        s == SimulationDashboard.DashboardStage.Detection ? Warn
        : s == SimulationDashboard.DashboardStage.Paused  ? TextSecondary
        : s == SimulationDashboard.DashboardStage.Complete? Info : Ok;

    static Color StageBgColor(SimulationDashboard.DashboardStage s) =>
        s == SimulationDashboard.DashboardStage.Detection ? WarnBg
        : s == SimulationDashboard.DashboardStage.Paused  ? Chrome
        : s == SimulationDashboard.DashboardStage.Complete? InfoBg : OkBg;

    static string ViewModeLabel(SimulationViewMode m)
    {
        switch (m) {
            case SimulationViewMode.TopView: return "탑뷰";
            case SimulationViewMode.Scene3D: return "3인칭";
            default:                         return "로봇 카메라";
        }
    }

    static void CopyToList(Image[] src, List<Image> dst)
    {
        dst.Clear();
        if (src == null) return;
        foreach (var img in src) { if (img != null) dst.Add(img); }
    }
}
