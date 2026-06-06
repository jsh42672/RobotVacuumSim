using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class SimulationDashboardUI : MonoBehaviour
{
    enum DashboardPage { Setup, Simulation, Result }
    enum SimulationViewMode { TopView, Scene3D, RobotCamera }
    enum SimulationStage { Exploring, Detection, Paused, Complete }
    enum OverlayDisplayMode { Box, Mask, None }

    // ── Startup ────────────────────────────────────────────────────────
    [Header("Startup")]
    public bool autoBindSceneReferences = true;
    public bool visibleOnStart = true;
    public bool startOnSetupPage = true;
    public bool disableLegacyPresentationWireframeUi = true;
    public bool autoStartConfiguredSimulationOnPlay = false;
    public bool disableDisplayCamerasWhileVisible = true;
    public Camera[] displayCamerasToKeepEnabled = new Camera[0];

    [Header("Shortcuts")]
    public KeyCode toggleOverlayKey = KeyCode.F10;
    public KeyCode setupPageKey = KeyCode.Alpha1;
    public KeyCode simulationPageKey = KeyCode.Alpha2;
    public KeyCode resultPageKey = KeyCode.Alpha3;
    public KeyCode cycleViewKey = KeyCode.F4;
    public KeyCode startSimulationKey = KeyCode.Return;
    public KeyCode continueAfterDetectionKey = KeyCode.Space;

    // ── Scene References ───────────────────────────────────────────────
    [Header("Scene References")]
    public SimulationManager simulationManager;
    public RoomSizeManager roomSizeManager;
    public BasicRobotNavMovement robotMovement;
    public ExplorationCoverageTracker coverageTracker;
    public LightingManager lightingManager;
    public LiquidRandomizer liquidRandomizer;
    public FurnitureRandomizer furnitureRandomizer;
    public FloorRandomizer floorRandomizer;
    public RobotDownCameraController robotDownCamera;
    public RobotViewSegmentationSentisDetector segmentationDetector;

    // ── Setup Defaults ─────────────────────────────────────────────────
    [Header("Setup Defaults")]
    public string environmentLabel = "맵 A (거실형)";
    public string floorSurfaceLabel = "타일";
    public string[] floorLabels = { "랜덤", "실내 타일", "라미네이트", "목재 플랭크", "기본 바닥" };
    public string[] liquidLabels = { "물", "콜라" };
    [Range(0, 4)] public int selectedFloorIndex;
    [Range(0, 3)] public int selectedLiquidIndex;
    [SerializeField] bool[] selectedLiquidTypeFlags = { true, true };
    [Range(1, 20)] public int configuredLiquidCount = 3;
    [Range(0, 20)] public int configuredFurnitureCount = 0;
    [Range(0f, 1f)] public float lightIntensity01 = 0.5f;
    public bool disableSimulationSpeedControl = true;
    public bool lockResultPageUntilSimulationComplete = true;
    public float[] lightBrightnessPresetValues = { 0.15f, 0.35f, 0.7f, 1f };
    public string[] lightBrightnessPresetLabels = { "매우 어두움", "어두움", "밝음", "매우 밝음" };
    public Vector2 lightIntensityRange = new Vector2(0f, 3.2f);
    public Vector2 ambientIntensityRange = new Vector2(0f, 1.35f);
    public Vector2 reflectionIntensityRange = new Vector2(0f, 0.75f);
    public Color darkAmbientColor = new Color(0.003f, 0.004f, 0.006f, 1f);
    public Color brightAmbientColor = Color.white;
    public string[] mapLabels = { "맵 A (거실형)", "맵 B (복도형)", "랜덤" };
    [Range(0, 2)] public int selectedMapIndex;
    [Range(0, 2)] public int selectedRoomSizeIndex = 2;   // 0=4×4, 1=8×8, 2=12×12
    [Range(0f, 1f)] public float nightModeLightMultiplier = 0.18f;
    [Range(0f, 1f)] public float nightModeAmbientMultiplier = 0.06f;
    [Range(0f, 1f)] public float nightModeReflectionMultiplier = 0.05f;
    public Vector2 liquidExposureRange = new Vector2(0.32f, 1f);
    [Range(0f, 1f)] public float nightModeLiquidExposureMultiplier = 0.18f;
    public LightingTemperatureMode lightingTemperatureMode = LightingTemperatureMode.Neutral;
    [Range(0, 4)] public int selectedSimulationSpeedIndex;
    [Range(0, 2)] public int selectedOverlayModeIndex;
    public bool randomLiquidPlacement = true;
    public bool randomLiquidShape = true;
    public bool nightModeEnabled;
    public bool requireManualContinueAfterDetection = true;
    public bool stopRobotWhenOnnxDetectsLiquid = false;
    public bool pauseSimulationWhenOpeningResult = true;

    [Header("Batch Simulation")]
    public bool batchModeEnabled = false;
    [Range(1, 200)] public int configuredIterations = 10;
    [Range(0f, 1f)] public float batchLightIntensityMin01 = 0.35f;
    [Range(0f, 1f)] public float batchLightIntensityMax01 = 0.75f;
    [Range(0, 20)] public int batchFurnitureCountMin = 2;
    [Range(0, 20)] public int batchFurnitureCountMax = 6;
    [Range(1, 5)] public int batchLiquidCountMin = 1;
    [Range(1, 5)] public int batchLiquidCountMax = 3;

    [Header("Preview Layout")]
    [Range(0f, 0.2f)] public float robotCameraPreviewBottomCrop = 0f;

    [Header("Debug Automation")]
    public bool debugPlaceLiquidAheadOfRobotOnStart = true;
    public bool overrideFloorSelectionOnAutoStart = true;
    [Range(0, 4)] public int autoStartFloorIndexOverride = 0;
    [Min(0.2f)] public float debugLiquidForwardDistance = 1.5f;
    [Range(-1f, 1f)] public float debugLiquidLateralOffset = 0f;
    [Min(0.2f)] public float debugLiquidMinimumScale = 1.2f;

    [Header("Result Fallback Values")]
    public float fallbackMiou = 0.82f;
    public float fallbackPrecision = 0.87f;
    public float fallbackRecall = 0.79f;
    public float fallbackF1 = 0.83f;
    public float fallbackFps = 24f;

    // ── UI References — Canvas / Frame ─────────────────────────────────
    [Header("UI — Canvas / Frame")]
    [SerializeField] GameObject canvasRoot;
    [SerializeField] RectTransform screenFrame;

    [Header("UI — Header Texts")]
    [SerializeField] Text sectionTagText;
    [SerializeField] Text sectionTitleText;
    [SerializeField] Text windowTitleText;

    [Header("UI — Pages (root GameObjects)")]
    [SerializeField] GameObject setupRoot;
    [SerializeField] GameObject simulationRoot;
    [SerializeField] GameObject resultRoot;

    // ── UI References — Setup / Model Panel ───────────────────────────
    [Header("UI — Setup: Model Panel")]
    [SerializeField] Text modelFileText;
    [SerializeField] Text inputResolutionText;
    [SerializeField] Text onnxSetupStatusText;
    [SerializeField] Text probabilityThresholdText;
    [SerializeField] Slider probabilityThresholdSlider;
    [SerializeField] Text minPixelRatioText;
    [SerializeField] Slider minPixelRatioSlider;
    // 슬롯 순서대로 (SegFormer=0, DeepLabV3+=1, …)
    [SerializeField] Image[] modelSlotChipsArray = new Image[0];
    [SerializeField] Image[] overlayModeChipsArray = new Image[0];

    // ── UI References — Setup / Environment Panel ──────────────────────
    [Header("UI — Setup: Environment Panel")]
    [SerializeField] Image[] mapChipsArray = new Image[0];
    [SerializeField] Image[] roomSizeChipsArray = new Image[0];  // 4×4=0, 8×8=1, 12×12=2
    [SerializeField] Text lightIntensityText;
    [SerializeField] Slider lightBrightnessSlider;
    [SerializeField] Text lightBrightnessValueText;
    [SerializeField] Text furnitureCountText;
    [SerializeField] Slider furnitureCountSlider;   // 슬라이더 초기값 리셋용
    [SerializeField] Text nightModeButtonText;
    [SerializeField] TMPro.TextMeshProUGUI robotLightButtonText;
    [SerializeField] GameObject colorTempSliderRow;
    [SerializeField] Slider colorTempSlider;
    [SerializeField] Text colorTempKelvinText;
    [SerializeField] Text colorTempSliderValueText;
    // 랜덤=0, 수동=1
    [SerializeField] Image[] temperatureChipsArray = new Image[0];
    // 랜덤=0, 실내타일=1, 라미네이트=2, 목재플랭크=3, 기본바닥=4
    [SerializeField] Image[] floorChipsArray = new Image[0];

    // ── UI References — Setup / Liquid Panel ──────────────────────────
    [Header("UI — Setup: Liquid Panel")]
    [SerializeField] Slider liquidCountSlider;
    [SerializeField] Text liquidCountText;
    // 랜덤=0, 우유=1, 꿀=2, 물=3
    [SerializeField] Image[] liquidChipsArray = new Image[0];
    // 고정=0, 랜덤=1
    [SerializeField] Image[] placementChipsArray = new Image[0];
    // 랜덤=0, 고정A=1
    [SerializeField] Image[] shapeChipsArray = new Image[0];
    // 단일=0, 반복=1
    [SerializeField] Image[] batchModeChipsArray = new Image[0];
    [SerializeField] GameObject batchIterationRow;
    [SerializeField] Text batchIterationText;
    [SerializeField] GameObject batchSettingsRoot;
    [SerializeField] Text batchLightMinText;
    [SerializeField] Text batchLightMaxText;
    [SerializeField] Text batchFurnitureMinText;
    [SerializeField] Text batchFurnitureMaxText;
    [SerializeField] Text batchLiquidMinText;
    [SerializeField] Text batchLiquidMaxText;

    // ── UI References — Simulation Page ───────────────────────────────
    [Header("UI — Simulation")]
    [SerializeField] RawImage simulationViewportImage;
    [SerializeField] RectTransform simulationDetectionOverlay;
    [SerializeField] RawImage simulationMaskOverlayImage;
    [SerializeField] Text simulationCenterTitle;
    [SerializeField] Text simulationCenterSub;
    [SerializeField] Text simulationStateText;
    [SerializeField] Image simulationStateBg;
    [SerializeField] Text mapValueText;
    [SerializeField] Text lightValueText;
    [SerializeField] Text furnitureValueText;
    [SerializeField] Text liquidValueText;
    [SerializeField] Text floorValueText;
    [SerializeField] Text onnxValueText;
    [SerializeField] Text progressText;
    [SerializeField] Image progressFill;
    [SerializeField] Button topViewButton;
    [SerializeField] Button sceneViewButton;
    [SerializeField] Button robotViewButton;
    [SerializeField] Button simulationActionButton;
    [SerializeField] Text simulationActionButtonText;
    // x1=0, x2=1, x4=2, x8=3, x16=4
    [SerializeField] Image[] speedChipsArray = new Image[0];
    [SerializeField] Text batchProgressText;
    [SerializeField] Text[] logRowTexts = new Text[0];

    // ── UI References — Result Page ────────────────────────────────────
    [Header("UI — Result")]
    [SerializeField] Text conditionText;
    [SerializeField] Text miouText;
    [SerializeField] Text precisionText;
    [SerializeField] Text recallText;
    [SerializeField] Text f1Text;
    [SerializeField] Text fpsText;
    [SerializeField] Text resultCoverageText;
    [SerializeField] Text successText;
    [SerializeField] Text missedText;
    [SerializeField] Text falsePositiveText;
    [SerializeField] Text elapsedText;
    [SerializeField] Text captureText;
    [SerializeField] Text seedText;
    /// <summary>감지 여부 Panel의 Value 텍스트 — 감지 상태/거부 이유 표시</summary>
    [SerializeField] Text detectionStatusValueText;

    // ── Colors ────────────────────────────────────────────────────────
    static readonly Color Active = new Color(0.06f, 0.06f, 0.06f, 1f);
    static readonly Color Surface = Color.white;
    static readonly Color Chrome = new Color(0.942f, 0.936f, 0.910f, 1f);
    static readonly Color TextPrimary = new Color(0.08f, 0.08f, 0.08f, 1f);
    static readonly Color TextSecondary = new Color(0.36f, 0.36f, 0.36f, 1f);
    static readonly Color Ok = new Color(0.23f, 0.43f, 0.07f, 1f);
    static readonly Color OkBg = new Color(0.918f, 0.957f, 0.870f, 1f);
    static readonly Color Warn = new Color(0.52f, 0.31f, 0.04f, 1f);
    static readonly Color WarnBg = new Color(0.980f, 0.930f, 0.840f, 1f);
    static readonly Color Info = new Color(0.09f, 0.37f, 0.64f, 1f);
    static readonly Color InfoBg = new Color(0.900f, 0.945f, 0.985f, 1f);

    // ── Internal chip lists ────────────────────────────────────────────
    readonly List<Image> modelSlotChips = new List<Image>();
    readonly List<Image> overlayModeChips = new List<Image>();
    readonly List<Image> mapChips = new List<Image>();
    readonly List<Image> roomSizeChips = new List<Image>();
    readonly List<Image> temperatureChips = new List<Image>();
    readonly List<Image> floorChips = new List<Image>();
    readonly List<Image> liquidChips = new List<Image>();
    readonly List<Image> placementChips = new List<Image>();
    readonly List<Image> shapeChips = new List<Image>();
    readonly List<Image> speedChips = new List<Image>();
    readonly List<Image> batchModeChips = new List<Image>();
    readonly List<Text> logRows = new List<Text>();
    readonly List<string> eventLog = new List<string>();
    readonly List<GameObject> simulationDetectionBoxes = new List<GameObject>();
    readonly List<Camera> disabledDisplayCameras = new List<Camera>();
    readonly float[] simulationSpeedOptions = { 1f, 2f, 4f, 8f, 16f };

    // ── Internal state ─────────────────────────────────────────────────
    DashboardPage page;
    SimulationViewMode viewMode = SimulationViewMode.RobotCamera;
    SimulationStage previousStage = SimulationStage.Exploring;
    bool isVisible;
    bool runStarted;
    float runStartedAt;
    int currentEnvironmentSeed;
    bool hasResultSnapshot;
    DashboardResultSnapshot resultSnapshot;
    BasicRobotNavMovement subscribedRobotMovement;
    int lastLoggedDetectionEventCount;
    float lastRuntimeDebugLogTime = float.NegativeInfinity;
    bool fixedColorTemperatureEnabled;
    float fixedColorTemperatureK = 5000f;
    GameObject[] cachedLiquidPrefabs;
    Font _font;

    struct DashboardResultSnapshot
    {
        public int onnxRuns;
        public int onnxAttempts;
        public int rawLiquidFrames;
        public int acceptedDetections;
        public float confidence;
        public bool hasWorldPosition;
        public Vector3 worldPosition;
        public string liquidType;
        public float fps;
        public bool hasEvalMetrics;
        public float meanIou;
        public float precision;
        public float recall;
        public float f1Score;
        public int groundTruthCount;
        public float elapsedSeconds;
        public bool hasAnyOnnxDetection;
        public bool hasAcceptedDetection;
        public string onnxStatus;
        public string mapLabel;
        public string floorLabel;
        public string lightingLabel;
        public float coveragePercent;
        public float falsePositiveRate;
        public int falsePositiveFrames;
        public int noLiquidFrames;
        public int gtDetectionEvents;
        public bool hasFirstGtDetection;
        public float firstGtDetectionElapsed;
        public float gtDetectionAvgDuration;
        public float gtDetectionTotalDuration;
    }

    // ── Unity lifecycle ────────────────────────────────────────────────
    void Awake()
    {
        if (autoBindSceneReferences) BindReferences();
        if (disableLegacyPresentationWireframeUi) DisableLegacyWireframeUi();
        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();
    }

    void Start()
    {
        EnsureEventSystem();
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureLiquidTypeSelectionInitialized();

        // 가구 수 기본값 0으로 강제 초기화 (Inspector 직렬화 값 무시)
        configuredFurnitureCount = 0;
        if (furnitureCountSlider != null) { furnitureCountSlider.onValueChanged.RemoveListener(OnFurnitureCountChanged); furnitureCountSlider.value = 0f; furnitureCountSlider.onValueChanged.AddListener(OnFurnitureCountChanged); }
        if (furnitureCountText != null) furnitureCountText.text = "0";

        // 밝기 슬라이더 초기값 동기화
        if (lightBrightnessSlider != null) { lightBrightnessSlider.onValueChanged.RemoveListener(OnLightIntensityChanged); lightBrightnessSlider.value = lightIntensity01; lightBrightnessSlider.onValueChanged.AddListener(OnLightIntensityChanged); }
        if (lightBrightnessValueText != null) lightBrightnessValueText.text = Mathf.RoundToInt(lightIntensity01 * 100f) + "%";

        // 색온도 슬라이더 초기값 동기화
        if (colorTempSlider != null) { colorTempSlider.onValueChanged.RemoveListener(OnColorTempChanged); colorTempSlider.value = Mathf.InverseLerp(2700f, 6500f, fixedColorTemperatureK); colorTempSlider.onValueChanged.AddListener(OnColorTempChanged); }

        // 액체 개수 슬라이더 초기값 동기화
        configuredLiquidCount = Mathf.Clamp(configuredLiquidCount, 1, 20);
        if (liquidCountSlider != null) { liquidCountSlider.onValueChanged.RemoveListener(OnLiquidCountChanged); liquidCountSlider.value = (configuredLiquidCount - 1) / 19f; liquidCountSlider.onValueChanged.AddListener(OnLiquidCountChanged); }
        if (liquidCountText != null) liquidCountText.text = configuredLiquidCount.ToString();

        NormalizeBatchSettings();
        PopulateChipLists();
        page = startOnSetupPage ? DashboardPage.Setup : DashboardPage.Simulation;
        SetVisible(visibleOnStart);
        AddLog("대시보드 준비 완료");
        RefreshAll();
        ApplyOverlayModePreferences();

        if (Application.isPlaying && autoStartConfiguredSimulationOnPlay)
            StartConfiguredSimulation(true);
    }

    void OnDestroy()
    {
        RestoreDisplayCameras();
        UnbindRobotMovementEvents();
    }

    void OnDisable()
    {
        RestoreDisplayCameras();
    }

    void Update()
    {
        LogRuntimeDebugHeartbeat();

        if (toggleOverlayKey != KeyCode.None && Input.GetKeyDown(toggleOverlayKey)) SetVisible(!isVisible);
        if (!isVisible) return;

        if (setupPageKey != KeyCode.None && Input.GetKeyDown(setupPageKey)) SetPage(DashboardPage.Setup);
        if (simulationPageKey != KeyCode.None && Input.GetKeyDown(simulationPageKey)) SetPage(DashboardPage.Simulation);
        if (resultPageKey != KeyCode.None && Input.GetKeyDown(resultPageKey)) GoToResultPage();
        if (cycleViewKey != KeyCode.None && Input.GetKeyDown(cycleViewKey)) CycleViewMode();
        if (startSimulationKey != KeyCode.None && Input.GetKeyDown(startSimulationKey) && page == DashboardPage.Setup) StartConfiguredSimulation();
        if (continueAfterDetectionKey != KeyCode.None && Input.GetKeyDown(continueAfterDetectionKey) && page == DashboardPage.Simulation && ResolveStage() == SimulationStage.Detection) ContinueAfterDetection();

        LogSimHeartbeat();
        TrackStageLog();
        RefreshAll();
    }

    void PopulateChipLists()
    {
        CopyToList(modelSlotChipsArray, modelSlotChips);
        CopyToList(overlayModeChipsArray, overlayModeChips);
        CopyToList(mapChipsArray, mapChips);
        CopyToList(roomSizeChipsArray, roomSizeChips);
        CopyToList(temperatureChipsArray, temperatureChips);
        CopyToList(floorChipsArray, floorChips);
        CopyToList(liquidChipsArray, liquidChips);
        CopyToList(placementChipsArray, placementChips);
        CopyToList(shapeChipsArray, shapeChips);
        CopyToList(speedChipsArray, speedChips);
        CopyToList(batchModeChipsArray, batchModeChips);
        logRows.Clear();
        if (logRowTexts != null) logRows.AddRange(logRowTexts);
    }

    static void CopyToList(Image[] src, List<Image> dst)
    {
        dst.Clear();
        if (src == null) return;
        for (int i = 0; i < src.Length; i++) {
            if (src[i] != null) dst.Add(src[i]);
        }
    }

    // ── Public action methods (Button.onClick / Slider.onValueChanged) ─

    public void StartConfiguredSimulation()
    {
        StartConfiguredSimulation(false);
    }

    void StartConfiguredSimulation(bool allowAutoStartOverrides)
    {
        BindReferences();
        NormalizeBatchSettings();
        if (allowAutoStartOverrides && overrideFloorSelectionOnAutoStart) {
            selectedFloorIndex = Mathf.Clamp(autoStartFloorIndexOverride, 0, floorLabels != null && floorLabels.Length > 0 ? floorLabels.Length - 1 : 0);
            floorSurfaceLabel = ResolveSelectedFloorLabel();
            Debug.Log($"[SimulationDashboardUI] Auto-start floor override index={selectedFloorIndex} label={floorSurfaceLabel}");
        }
        currentEnvironmentSeed = UnityEngine.Random.Range(0, int.MaxValue);
        UnityEngine.Random.InitState(currentEnvironmentSeed);
        ApplySetupToSystems();
        hasResultSnapshot = false;
        if (coverageTracker != null) coverageTracker.ResetCoverage();
        Debug.Log($"[SimulationDashboardUI] StartConfiguredSimulation begin page={page} timeScale={Time.timeScale:F2} visible={isVisible} runStarted={runStarted} seed={currentEnvironmentSeed}");
        StartCoroutine(StartConfiguredSimulationAsync());
    }

    private System.Collections.IEnumerator StartConfiguredSimulationAsync()
    {
        yield return null; // 버튼 클릭 프레임과 분리 — 씬 셋업 전 UI 렌더링 허용

        bool simulationHandlesRobotInitialization = batchModeEnabled && simulationManager != null;

        if (simulationManager != null) {
            if (batchModeEnabled) {
                simulationManager.totalIterations = Mathf.Max(1, configuredIterations);
                ApplyConfiguredFloor();
                ApplyLightOverride(true);
                simulationManager.ResetRobotViewSegmentationRuntimeStats();
                simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
                simulationManager.StartSimulation();
            } else {
                yield return StartCoroutine(simulationManager.InitializeScenarioAsync());
                ApplyConfiguredFloor();
                ApplyLightOverride(true);
                simulationManager.ResetRobotViewSegmentationRuntimeStats();
                simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
                simulationManager.RefreshRobotViewAnalysisNow();
            }
        }

        if (segmentationDetector != null) {
            if (!segmentationDetector.IsInitialized) segmentationDetector.Initialize();
            segmentationDetector.SetInferenceEnabled(true);
            AddLog("ONNX " + ResolveOnnxShortStatus());
        }

        if (robotMovement == null) robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        if (robotMovement != null) {
            robotMovement.autoResumeAfterLiquidDetection = !requireManualContinueAfterDetection;
            if (!simulationHandlesRobotInitialization) {
                robotMovement.InitializeRobot();
                if (debugPlaceLiquidAheadOfRobotOnStart) PlaceDebugLiquidAheadOfRobot();
            }
        }

        runStarted = true;
        runStartedAt = Time.unscaledTime;
        previousStage = SimulationStage.Exploring;
        ApplySelectedSimulationSpeed(true);
        AddLog("시뮬레이션 시작");
        Debug.Log($"[SimulationDashboardUI] StartConfiguredSimulation ready page={page} timeScale={Time.timeScale:F2} runStarted={runStarted} stage={ResolveStage()}");
        SetPage(DashboardPage.Simulation);
    }

    public void GoToSetupPage() => SetPage(DashboardPage.Setup);
    public void GoToSimulationPage() => SetPage(DashboardPage.Simulation);
    public void GoToResultPage()
    {
        if (!CanOpenResultPage()) {
            AddLog("결과는 순회 완료 후 확인 가능");
            return;
        }

        SetPage(DashboardPage.Result);
    }
    public void ToggleVisibility() => SetVisible(!isVisible);

    public void ToggleNightMode()
    {
        nightModeEnabled = !nightModeEnabled;
        ApplyLightOverride(false);
    }

    public void ToggleRobotHeadLight()
    {
        if (lightingManager == null) BindReferences();
        if (lightingManager == null) return;
        lightingManager.ToggleRobotHeadLight();
        RefreshRobotLightButton();
    }

    public void SetRobotHeadLightOn(bool on)
    {
        if (lightingManager == null) BindReferences();
        if (lightingManager == null) return;
        lightingManager.SetRobotHeadLight(on);
        RefreshRobotLightButton();
    }

    void RefreshRobotLightButton()
    {
        if (robotLightButtonText == null || lightingManager == null) return;
        robotLightButtonText.text = lightingManager.IsRobotHeadLightOn ? "ON" : "OFF";
    }

    public void HandleSimulationActionButton()
    {
        if (ResolveStage() == SimulationStage.Detection) { ContinueAfterDetection(); return; }
        TogglePause();
    }

    public void ContinueAfterDetection()
    {
        if (robotMovement == null) robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        if (robotMovement == null) { AddLog("로봇 참조 없음"); return; }
        robotMovement.ContinueAfterLiquidDetection();
        SetOnnxInferenceEnabled(true);
        AddLog("계속 탐색");
    }

    public void SetTopView() => SetViewMode(SimulationViewMode.TopView);
    public void SetSceneView() => SetViewMode(SimulationViewMode.Scene3D);
    public void SetRobotView() => SetViewMode(SimulationViewMode.RobotCamera);

    // ── 방 크기 선택 ──────────────────────────────────────────────────
    public void SelectRoom4x4()   => SelectRoomSize(0);
    public void SelectRoom8x8()   => SelectRoomSize(1);
    public void SelectRoom12x12() => SelectRoomSize(2);

    public void SelectRoomSize(int index)
    {
        selectedRoomSizeIndex = Mathf.Clamp(index, 0, 2);
        RefreshChips(roomSizeChips, selectedRoomSizeIndex);

        if (roomSizeManager != null)
        {
            int[] sizeValues = { 4, 8, 12 };
            roomSizeManager.ApplySize(sizeValues[selectedRoomSizeIndex]);
        }
    }

    public void SelectMapA() => SelectMap(0);
    public void SelectMapB() => SelectMap(1);
    public void SelectRandomMap() => SelectMap(2);

    public void SelectMap(int index)
    {
        selectedMapIndex = Mathf.Clamp(index, 0, Mathf.Max(0, mapLabels != null ? mapLabels.Length - 1 : 0));
        ApplyConfiguredMapLayout();
        RefreshChips(mapChips, selectedMapIndex);
        RefreshSetup();
        RefreshSimulation();
    }

    // 색온도 — 랜덤=0, 수동=1
    public void SelectRandomColorTemperature() => SelectTemperatureMode(0);
    public void SelectManualColorTemperature() => SelectTemperatureMode(1);
    public void SelectWarmColorTemperature() => SelectLightingTemperature(LightingTemperatureMode.Warm);
    public void SelectNeutralColorTemperature() => SelectLightingTemperature(LightingTemperatureMode.Neutral);
    public void SelectCoolColorTemperature() => SelectLightingTemperature(LightingTemperatureMode.Cool);
    public void SelectBulbColorTemperature() => SelectFixedColorTemperaturePreset(3000f);
    public void SelectBluishWhiteColorTemperature() => SelectFixedColorTemperaturePreset(6500f);
    public void SelectDaylightColorTemperature() => SelectFixedColorTemperaturePreset(5600f);
    public void SelectWhiteColorTemperature() => SelectFixedColorTemperaturePreset(4000f);

    public void SelectTemperatureMode(int index)
    {
        fixedColorTemperatureEnabled = (index == 1);
        if (!fixedColorTemperatureEnabled) lightingTemperatureMode = LightingTemperatureMode.Random;
        if (fixedColorTemperatureEnabled && colorTempSlider != null) {
            colorTempSlider.onValueChanged.RemoveListener(OnColorTempChanged);
            colorTempSlider.value = Mathf.InverseLerp(2700f, 6500f, fixedColorTemperatureK);
            colorTempSlider.onValueChanged.AddListener(OnColorTempChanged);
        }
        if (colorTempSliderRow != null) colorTempSliderRow.SetActive(fixedColorTemperatureEnabled);
        RefreshChips(temperatureChips, index);
        ApplyLightOverride(true);
    }

    public void SelectLightingTemperature(LightingTemperatureMode mode)
    {
        fixedColorTemperatureEnabled = false;
        lightingTemperatureMode = mode;
        if (colorTempSliderRow != null) colorTempSliderRow.SetActive(false);
        RefreshChips(temperatureChips, (int)mode);
        ApplyLightOverride(true);
        RefreshSetup();
        RefreshSimulation();
    }

    public void SelectFixedColorTemperaturePreset(float kelvin)
    {
        fixedColorTemperatureEnabled = true;
        fixedColorTemperatureK = Mathf.Clamp(kelvin, 2700f, 6500f);
        if (colorTempSlider != null) { colorTempSlider.onValueChanged.RemoveListener(OnColorTempChanged); colorTempSlider.value = Mathf.InverseLerp(2700f, 6500f, fixedColorTemperatureK); colorTempSlider.onValueChanged.AddListener(OnColorTempChanged); }
        if (colorTempKelvinText != null) colorTempKelvinText.text = Mathf.RoundToInt(fixedColorTemperatureK) + "K";
        if (colorTempSliderRow != null) colorTempSliderRow.SetActive(false);
        ApplyLightOverride(true);
        RefreshSetup();
        RefreshSimulation();
    }

    // 바닥 재질
    public void SelectRandomFloor() => SelectFloor(0);
    public void SelectIndoorTileFloor() => SelectFloor(1);
    public void SelectLaminateFloor() => SelectFloor(2);
    public void SelectWoodPlankFloor() => SelectFloor(3);
    public void SelectDefaultFloor() => SelectFloor(4);

    public void SelectFloor(int index)
    {
        selectedFloorIndex = index;
        floorSurfaceLabel = ResolveSelectedFloorLabel();
        RefreshChips(floorChips, index);
        ApplyConfiguredFloor();
    }

    // 액체 종류
    public void SelectAllLiquids() => SelectLiquid(0);
    public void ToggleLiquidType1() => SelectLiquid(1);
    public void ToggleLiquidType2() => SelectLiquid(2);
    public void ToggleLiquidType3() => SelectLiquid(3);

    public void SelectLiquid(int index)
    {
        EnsureLiquidTypeSelectionInitialized();
        if (index <= 0) {
            for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) {
                selectedLiquidTypeFlags[i] = true;
            }
        } else {
            int toggleIndex = Mathf.Clamp(index - 1, 0, selectedLiquidTypeFlags.Length - 1);
            selectedLiquidTypeFlags[toggleIndex] = !selectedLiquidTypeFlags[toggleIndex];
            if (!HasAnySelectedLiquidType()) {
                selectedLiquidTypeFlags[toggleIndex] = true;
            }
        }

        SyncSelectedLiquidIndexFromFlags();
        RefreshLiquidTypeChips();
    }

    // 배치 방식 — 고정=0, 랜덤=1
    public void SelectFixedPlacement() => SelectPlacement(0);
    public void SelectRandomPlacement() => SelectPlacement(1);

    public void SelectPlacement(int index)
    {
        randomLiquidPlacement = (index == 1);
        RefreshChips(placementChips, index);
    }

    // 액체 형상 — 랜덤=0, 고정A=1
    public void SelectRandomLiquidShape() => SelectShape(0);
    public void SelectFixedLiquidShapeA() => SelectShape(1);

    public void SelectShape(int index)
    {
        randomLiquidShape = (index == 0);
        RefreshChips(shapeChips, index);
    }

    // 실행 방식 — 단일=0, 반복=1
    public void SelectSingleRunMode() => SelectBatchMode(0);
    public void SelectBatchRunMode() => SelectBatchMode(1);

    public void SelectBatchMode(int index)
    {
        batchModeEnabled = (index == 1);
        if (batchIterationRow != null) batchIterationRow.SetActive(batchModeEnabled);
        if (batchSettingsRoot != null) batchSettingsRoot.SetActive(batchModeEnabled);
        RefreshChips(batchModeChips, index);
    }

    // 배속 — x1=0, x2=1, x4=2, x8=3, x16=4
    public void SelectSpeedX1() => SelectSimulationSpeed(0);
    public void SelectSpeedX2() => SelectSimulationSpeed(1);
    public void SelectSpeedX4() => SelectSimulationSpeed(2);
    public void SelectSpeedX8() => SelectSimulationSpeed(3);
    public void SelectSpeedX16() => SelectSimulationSpeed(4);

    public void SelectSimulationSpeed(int index) => SetSimulationSpeed(index);

    // 모델 슬롯 전환
    public void SelectSegFormerModel() => SwitchModelSlot(0);
    public void SelectDeepLabV3Model() => SwitchModelSlot(1);

    public void SwitchModelSlot(int index)
    {
        if (segmentationDetector != null) {
            segmentationDetector.SwitchModelSlot(index);
            RefreshChips(modelSlotChips, index);
            RefreshSetup();
        }
    }

    public void PickOnnxModelAsset()
    {
#if UNITY_EDITOR
        RobotViewSegmentationSentisDetector detector = ResolveSegmentationDetector();
        RobotViewSegmentationSentisConfig activeConfig = detector != null ? detector.config : null;
        if (activeConfig == null) {
            AddLog("ONNX config not found");
            Debug.LogWarning("[SimulationDashboardUI] PickOnnxModelAsset failed: no active config.");
            return;
        }

        string initialDirectory = ResolveModelPickerDirectory(activeConfig);
        string pickedPath = UnityEditor.EditorUtility.OpenFilePanel("Select ONNX model", initialDirectory, "onnx");
        if (string.IsNullOrWhiteSpace(pickedPath)) {
            return;
        }

        if (!TryConvertAbsolutePathToAssetPath(pickedPath, out string assetPath)) {
            AddLog("Select an ONNX file inside Assets/");
            Debug.LogWarning($"[SimulationDashboardUI] ONNX selection must stay inside the project Assets folder. Picked: {pickedPath}");
            return;
        }

        UnityEditor.AssetDatabase.ImportAsset(assetPath, UnityEditor.ImportAssetOptions.ForceUpdate);
        var modelAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<Unity.InferenceEngine.ModelAsset>(assetPath);
        if (modelAsset == null) {
            AddLog("Failed to load ONNX asset");
            Debug.LogWarning($"[SimulationDashboardUI] Could not load ModelAsset at '{assetPath}'.");
            return;
        }

        UnityEditor.Undo.RecordObject(activeConfig, "Assign ONNX model");
        activeConfig.modelAsset = modelAsset;
        UnityEditor.EditorUtility.SetDirty(activeConfig);
        detector.Initialize();
        detector.SetInferenceEnabled(true);
        AddLog("ONNX selected: " + modelAsset.name);
        RefreshSetup();
#else
        AddLog("ONNX picker is available in the Unity Editor only");
#endif
    }

    public void SelectBoxOverlay() => SelectOverlayMode(0);
    public void SelectMaskOverlay() => SelectOverlayMode(1);
    public void SelectNoOverlay() => SelectOverlayMode(2);

    public void SelectOverlayMode(int index)
    {
        selectedOverlayModeIndex = Mathf.Clamp(index, 0, 2);
        RefreshChips(overlayModeChips, selectedOverlayModeIndex);
        ApplyOverlayModePreferences();
    }

    // Slider.onValueChanged targets
    public void OnLightIntensityChanged(float v) => HandleLightIntensityChanged(v);

    public void SelectLightBrightnessPreset(int index)
    {
        lightIntensity01 = ResolveLightBrightnessPresetValue(index);
        if (lightBrightnessSlider != null) { lightBrightnessSlider.onValueChanged.RemoveListener(OnLightIntensityChanged); lightBrightnessSlider.value = lightIntensity01; lightBrightnessSlider.onValueChanged.AddListener(OnLightIntensityChanged); }
        if (lightBrightnessValueText != null) lightBrightnessValueText.text = Mathf.RoundToInt(lightIntensity01 * 100f) + "%";
        ApplyLightOverride(false);
        RefreshSetup();
        RefreshSimulation();
    }

    public void SelectVeryDarkLight() => SelectLightBrightnessPreset(0);
    public void SelectDarkLight() => SelectLightBrightnessPreset(1);
    public void SelectBrightLight() => SelectLightBrightnessPreset(2);
    public void SelectVeryBrightLight() => SelectLightBrightnessPreset(3);

    public void OnLiquidCountChanged(float v)
    {
        configuredLiquidCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 20f, v)), 1, 20);
        if (liquidCountText != null) liquidCountText.text = configuredLiquidCount.ToString();
        if (liquidRandomizer != null) {
            liquidRandomizer.liquidCountMin = configuredLiquidCount;
            liquidRandomizer.liquidCountMax = configuredLiquidCount;
        }
        if (simulationManager != null && simulationManager.liquidRandomizer != null && simulationManager.liquidRandomizer != liquidRandomizer) {
            simulationManager.liquidRandomizer.liquidCountMin = configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidCountMax = configuredLiquidCount;
        }
    }

    public void OnFurnitureCountChanged(float v)
    {
        configuredFurnitureCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(0f, 20f, v)), 0, 20);
        if (furnitureCountText != null) furnitureCountText.text = configuredFurnitureCount.ToString();
        if (furnitureRandomizer != null) {
            furnitureRandomizer.furnitureCount = configuredFurnitureCount;
            furnitureRandomizer.furnitureCountMin = configuredFurnitureCount;
            furnitureRandomizer.furnitureCountMax = configuredFurnitureCount;
        }
        if (simulationManager != null && simulationManager.furnitureRandomizer != null) {
            simulationManager.furnitureRandomizer.furnitureCount = configuredFurnitureCount;
            simulationManager.furnitureRandomizer.furnitureCountMin = configuredFurnitureCount;
            simulationManager.furnitureRandomizer.furnitureCountMax = configuredFurnitureCount;
        }
    }

    public void OnIterationCountChanged(float v)
    {
        configuredIterations = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 200f, v)), 1, 200);
        if (batchIterationText != null) batchIterationText.text = configuredIterations.ToString();
    }

    public void OnBatchLightMinChanged(float v)
    {
        batchLightIntensityMin01 = Mathf.Clamp01(v);
        if (batchLightIntensityMin01 > batchLightIntensityMax01) batchLightIntensityMax01 = batchLightIntensityMin01;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchLightMaxChanged(float v)
    {
        batchLightIntensityMax01 = Mathf.Clamp01(v);
        if (batchLightIntensityMax01 < batchLightIntensityMin01) batchLightIntensityMin01 = batchLightIntensityMax01;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchFurnitureMinChanged(float v)
    {
        batchFurnitureCountMin = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(0f, 20f, v)), 0, 20);
        if (batchFurnitureCountMin > batchFurnitureCountMax) batchFurnitureCountMax = batchFurnitureCountMin;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchFurnitureMaxChanged(float v)
    {
        batchFurnitureCountMax = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(0f, 20f, v)), 0, 20);
        if (batchFurnitureCountMax < batchFurnitureCountMin) batchFurnitureCountMin = batchFurnitureCountMax;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchLiquidMinChanged(float v)
    {
        batchLiquidCountMin = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 5f, v)), 1, 5);
        if (batchLiquidCountMin > batchLiquidCountMax) batchLiquidCountMax = batchLiquidCountMin;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchLiquidMaxChanged(float v)
    {
        batchLiquidCountMax = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 5f, v)), 1, 5);
        if (batchLiquidCountMax < batchLiquidCountMin) batchLiquidCountMin = batchLiquidCountMax;
        RefreshBatchSettingsTexts();
    }

    public void OnColorTempChanged(float v)
    {
        fixedColorTemperatureK = Mathf.Round(Mathf.Lerp(2700f, 6500f, v) / 100f) * 100f;
        if (colorTempKelvinText != null) colorTempKelvinText.text = Mathf.RoundToInt(fixedColorTemperatureK) + "K";
        ApplyLightOverride(true);
    }

    // UI-02: 신뢰도 임계값 슬라이더 (0→1 직접 매핑)
    // 슬라이더 최소값(0)은 Unity 초기화 콜백이므로 무시 (config 기본값 보호)
    public void OnProbabilityThresholdChanged(float v)
    {
        if (v <= 0f) return; // 슬라이더 초기화 콜백 무시
        RobotViewSegmentationSentisConfig config = segmentationDetector != null ? segmentationDetector.config : null;
        if (config != null) config.probabilityThreshold = v;
        if (probabilityThresholdText != null) probabilityThresholdText.text = v.ToString("F2");
        Debug.Log($"[UI] 신뢰도 임계값 → {v:F2} | config={config?.name ?? "NULL"}");
    }

    // UI-03: 탐지 민감도 슬라이더 (0→1 슬라이더 → 0→0.25 비율)
    // 슬라이더 최소값(0)은 Unity 초기화 콜백이므로 무시 (config 기본값 보호)
    public void OnMinPixelRatioChanged(float v)
    {
        if (v <= 0f) return; // 슬라이더 초기화 콜백 무시
        float ratio = Mathf.Lerp(0f, 0.25f, v);
        RobotViewSegmentationSentisConfig config = segmentationDetector != null ? segmentationDetector.config : null;
        if (config != null) config.minLiquidPixelRatio = ratio;
        if (minPixelRatioText != null) minPixelRatioText.text = ratio.ToString("F4");
        Debug.Log($"[UI] 탐지 민감도 → slider={v:F2} ratio={ratio:F4} | config={config?.name ?? "NULL"}");
    }

    // LOG-01: 탐지 이벤트를 CSV로 저장
    public void SaveDetectionCsv()
    {
        DashboardResultSnapshot snap = hasResultSnapshot ? resultSnapshot : BuildResultSnapshot();
        var sb = new StringBuilder();
        sb.AppendLine("index,log_entry");
        for (int i = eventLog.Count - 1; i >= 0; i--)
            sb.AppendLine((eventLog.Count - 1 - i) + ",\"" + eventLog[i].Replace("\"", "\"\"") + "\"");
        sb.AppendLine();
        sb.AppendLine("field,value");
        sb.AppendLine("onnx_runs," + snap.onnxRuns + "/" + snap.onnxAttempts);
        sb.AppendLine("raw_detects," + snap.rawLiquidFrames);
        sb.AppendLine("accepted_detections," + snap.acceptedDetections);
        sb.AppendLine("fps," + snap.fps.ToString("F1"));
        sb.AppendLine("elapsed," + FormatElapsed(snap.elapsedSeconds));
        sb.AppendLine("seed," + currentEnvironmentSeed);
        sb.AppendLine("map," + CsvEscape(snap.mapLabel));
        sb.AppendLine("floor," + CsvEscape(snap.floorLabel));
        sb.AppendLine("lighting," + CsvEscape(snap.lightingLabel));
        sb.AppendLine("coverage_percent," + snap.coveragePercent.ToString("F1"));
        if (snap.hasEvalMetrics) {
            sb.AppendLine("mean_iou," + snap.meanIou.ToString("F4"));
            sb.AppendLine("precision," + snap.precision.ToString("F4"));
            sb.AppendLine("recall," + snap.recall.ToString("F4"));
            sb.AppendLine("f1_score," + snap.f1Score.ToString("F4"));
        }
        string dir = System.IO.Path.Combine(Application.persistentDataPath, "Logs");
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, "detection_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
        System.IO.File.WriteAllText(path, sb.ToString(), System.Text.Encoding.UTF8);
        AddLog("CSV 저장: " + System.IO.Path.GetFileName(path));
        Debug.Log("[SimulationDashboardUI] CSV 저장 완료: " + path);
    }

    // LOG-02: 실험 조건을 JSON으로 저장 (LOG-04 최종 요약 포함)
    public void SaveFinalSummaryCsv()
    {
        DashboardResultSnapshot snap = hasResultSnapshot ? resultSnapshot : BuildResultSnapshot();
        RobotViewSegmentationSentisConfig config = segmentationDetector != null ? segmentationDetector.config : null;
        RobotViewSegmentationSentisDetector detector = ResolveSegmentationDetector();

        var sb = new StringBuilder();
        sb.AppendLine("timestamp,seed,map_layout,floor,lighting,liquid_type,liquid_count,furniture_count,batch_mode,iterations,onnx_status,onnx_runs,onnx_attempts,raw_liquid_frames,gt_detection_events,first_detection_elapsed_s,gt_avg_duration_s,gt_total_duration_s,fp_rate,fp_frames,no_liquid_frames,coverage_percent,mean_iou,precision,recall,f1_score,fps,elapsed_seconds,model_type,model_file,input_resolution");
        sb.AppendLine(string.Join(",",
            CsvEscape(System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
            currentEnvironmentSeed.ToString(),
            CsvEscape(snap.mapLabel),
            CsvEscape(snap.floorLabel),
            CsvEscape(snap.lightingLabel),
            CsvEscape(SelectedLiquidSummaryLabel()),
            ResolveActiveLiquidCount().ToString(),
            configuredFurnitureCount.ToString(),
            batchModeEnabled ? "true" : "false",
            Mathf.Max(1, configuredIterations).ToString(),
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
            CsvEscape(detector != null ? $"{detector.RuntimeInputResolution.x}x{detector.RuntimeInputResolution.y}" : "unknown")));

        string dir = Path.Combine(Application.persistentDataPath, "Logs");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "summary_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
        File.WriteAllText(path, sb.ToString(), System.Text.Encoding.UTF8);
        AddLog("Summary ??? " + Path.GetFileName(path));
        Debug.Log("[SimulationDashboardUI] Summary CSV ????꾨즺: " + path);
    }

    public void SaveExperimentJson()
    {
        DashboardResultSnapshot snap = hasResultSnapshot ? resultSnapshot : BuildResultSnapshot();
        RobotViewSegmentationSentisConfig config = segmentationDetector != null ? segmentationDetector.config : null;
        var sb = new StringBuilder();
        sb.AppendLine("{");
        sb.AppendLine("  \"timestamp\": \"" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\",");
        sb.AppendLine("  \"seed\": " + currentEnvironmentSeed + ",");
        sb.AppendLine("  \"environment\": {");
        sb.AppendLine("    \"mapLayout\": \"" + snap.mapLabel + "\",");
        sb.AppendLine("    \"floor\": \"" + snap.floorLabel + "\",");
        sb.AppendLine("    \"lighting\": \"" + snap.lightingLabel + "\",");
        sb.AppendLine("    \"liquidType\": \"" + SelectedLiquidSummaryLabel() + "\",");
        sb.AppendLine("    \"liquidCount\": " + configuredLiquidCount + ",");
        sb.AppendLine("    \"furnitureCount\": " + configuredFurnitureCount + ",");
        sb.AppendLine("    \"nightMode\": " + nightModeEnabled.ToString().ToLower() + ",");
        sb.AppendLine("    \"batchMode\": " + batchModeEnabled.ToString().ToLower() + ",");
        sb.AppendLine("    \"iterations\": " + configuredIterations);
        sb.AppendLine("  },");
        sb.AppendLine("  \"model\": {");
        if (config != null) {
            sb.AppendLine("    \"type\": \"" + config.modelType + "\",");
            sb.AppendLine("    \"file\": \"" + (config.modelAsset != null ? config.modelAsset.name : "none") + "\",");
            sb.AppendLine("    \"inputResolution\": \"" + config.inputResolution.x + "x" + config.inputResolution.y + "\",");
            sb.AppendLine("    \"probabilityThreshold\": " + config.probabilityThreshold.ToString("F3") + ",");
            sb.AppendLine("    \"minLiquidPixelRatio\": " + config.minLiquidPixelRatio.ToString("F4") + ",");
            sb.AppendLine("    \"iouSuccessThreshold\": " + config.iouSuccessThreshold.ToString("F3"));
        } else {
            sb.AppendLine("    \"type\": \"unknown\"");
        }
        sb.AppendLine("  },");
        sb.AppendLine("  \"results\": {");
        sb.AppendLine("    \"onnxRuns\": " + snap.onnxRuns + ",");
        sb.AppendLine("    \"onnxAttempts\": " + snap.onnxAttempts + ",");
        sb.AppendLine("    \"rawLiquidFrames\": " + snap.rawLiquidFrames + ",");
        sb.AppendLine("    \"gtDetectionEvents\": " + snap.gtDetectionEvents + ",");
        sb.AppendLine("    \"firstDetectionElapsedSeconds\": " + (snap.hasFirstGtDetection ? snap.firstGtDetectionElapsed.ToString("F2") : "null") + ",");
        sb.AppendLine("    \"gtAvgDurationSeconds\": " + (snap.gtDetectionEvents > 0 ? snap.gtDetectionAvgDuration.ToString("F2") : "null") + ",");
        sb.AppendLine("    \"gtTotalDurationSeconds\": " + snap.gtDetectionTotalDuration.ToString("F2") + ",");
        sb.AppendLine("    \"falsePositiveRate\": " + (snap.noLiquidFrames > 0 ? snap.falsePositiveRate.ToString("F4") : "null") + ",");
        sb.AppendLine("    \"falsePositiveFrames\": " + snap.falsePositiveFrames + ",");
        sb.AppendLine("    \"noLiquidFrames\": " + snap.noLiquidFrames + ",");
        sb.AppendLine("    \"coveragePercent\": " + snap.coveragePercent.ToString("F1") + ",");
        sb.AppendLine("    \"fps\": " + snap.fps.ToString("F2") + ",");
        sb.AppendLine("    \"elapsedSeconds\": " + snap.elapsedSeconds.ToString("F1") + ",");
        sb.AppendLine("    \"hasEvalMetrics\": " + snap.hasEvalMetrics.ToString().ToLower() + ",");
        sb.AppendLine("    \"meanIou\": " + snap.meanIou.ToString("F4") + ",");
        sb.AppendLine("    \"precision\": " + snap.precision.ToString("F4") + ",");
        sb.AppendLine("    \"recall\": " + snap.recall.ToString("F4") + ",");
        sb.AppendLine("    \"f1Score\": " + snap.f1Score.ToString("F4") + ",");
        sb.AppendLine("    \"groundTruthCount\": " + snap.groundTruthCount);
        sb.AppendLine("  }");
        sb.AppendLine("}");
        string dir = System.IO.Path.Combine(Application.persistentDataPath, "Logs");
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, "experiment_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json");
        System.IO.File.WriteAllText(path, sb.ToString(), System.Text.Encoding.UTF8);
        AddLog("JSON 저장: " + System.IO.Path.GetFileName(path));
        Debug.Log("[SimulationDashboardUI] JSON 저장 완료: " + path);
    }

    // ── Internal wiring ────────────────────────────────────────────────
    void BindReferences()
    {
        if (simulationManager == null) simulationManager = FindAnyObjectByType<SimulationManager>();
        if (robotMovement == null) robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        if (coverageTracker == null) coverageTracker = FindAnyObjectByType<ExplorationCoverageTracker>();
        if (lightingManager == null) lightingManager = FindAnyObjectByType<LightingManager>();
        if (liquidRandomizer == null) liquidRandomizer = FindAnyObjectByType<LiquidRandomizer>();
        if (furnitureRandomizer == null) furnitureRandomizer = FindAnyObjectByType<FurnitureRandomizer>();
        if (floorRandomizer == null) floorRandomizer = FindAnyObjectByType<FloorRandomizer>();
        if (robotDownCamera == null) robotDownCamera = FindAnyObjectByType<RobotDownCameraController>();
        if (segmentationDetector == null) segmentationDetector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();

        if (simulationManager != null) {
            robotMovement ??= simulationManager.robotMovement;
            lightingManager ??= simulationManager.lightingManager;
            liquidRandomizer ??= simulationManager.liquidRandomizer;
            furnitureRandomizer ??= simulationManager.furnitureRandomizer;
            floorRandomizer ??= simulationManager.floorRandomizer;
            robotDownCamera ??= simulationManager.robotDownCamera;
            segmentationDetector ??= simulationManager.robotViewSegmentationDetector;
            // 역방향: SimulationManager 참조가 null이면 UI 참조로 보완
            if (simulationManager.furnitureRandomizer == null) simulationManager.furnitureRandomizer = furnitureRandomizer;
            if (simulationManager.liquidRandomizer == null) simulationManager.liquidRandomizer = liquidRandomizer;
        }

        if (coverageTracker == null && robotMovement != null) {
            coverageTracker = robotMovement.coverageTracker != null
                ? robotMovement.coverageTracker
                : robotMovement.GetComponent<ExplorationCoverageTracker>();
        }

        if (cachedLiquidPrefabs == null && liquidRandomizer != null) cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;
        BindRobotMovementEvents();
    }

    void BindRobotMovementEvents()
    {
        if (subscribedRobotMovement == robotMovement) return;
        UnbindRobotMovementEvents();
        subscribedRobotMovement = robotMovement;
        if (subscribedRobotMovement != null) {
            subscribedRobotMovement.LiquidDetected += HandleRobotLiquidDetected;
            lastLoggedDetectionEventCount = subscribedRobotMovement.DetectionEventCount;
        }
    }

    void UnbindRobotMovementEvents()
    {
        if (subscribedRobotMovement != null) {
            subscribedRobotMovement.LiquidDetected -= HandleRobotLiquidDetected;
            subscribedRobotMovement = null;
        }
    }

    void HandleRobotLiquidDetected(RobotLiquidDetectionInfo info)
    {
        lastLoggedDetectionEventCount = info.sequence;
        if (simulationManager != null) simulationManager.RefreshRobotViewAnalysisNow();
        AddLog(info.ToLogString());
    }

    void DisableLegacyWireframeUi()
    {
        PresentationWireframeUI.runtimeBootstrapEnabled = false;
        PresentationWireframeUI[] legacyComponents = FindObjectsByType<PresentationWireframeUI>(FindObjectsInactive.Include);
        for (int i = 0; i < legacyComponents.Length; i++) {
            if (legacyComponents[i] != null) legacyComponents[i].enabled = false;
        }
        GameObject legacyCanvas = GameObject.Find("PresentationWireframeUI");
        if (legacyCanvas != null) legacyCanvas.SetActive(false);
    }

    // ── Refresh ────────────────────────────────────────────────────────
    void RefreshAll()
    {
        BindReferences();
        RefreshSetup();
        RefreshSimulation();
        RefreshResult();
        RefreshPageVisibility();
    }

    void RefreshSetup()
    {
        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();
        RobotViewSegmentationSentisConfig config = segmentationDetector != null ? segmentationDetector.config : null;
        string modelLabel = config != null
            ? config.modelType + ": " + (config.modelAsset != null ? config.modelAsset.name + ".onnx" : "ONNX 미지정")
            : "ONNX 미지정";
        Vector2Int resolution = segmentationDetector != null && segmentationDetector.RuntimeInputResolution.x > 0
            ? segmentationDetector.RuntimeInputResolution
            : config != null ? config.inputResolution : new Vector2Int(512, 512);

        if (modelFileText != null) modelFileText.text = modelLabel;
        if (inputResolutionText != null) inputResolutionText.text = resolution.x + " x " + resolution.y;
        if (onnxSetupStatusText != null) onnxSetupStatusText.text = ResolveOnnxShortStatus();
        if (config != null) {
            if (probabilityThresholdText != null) probabilityThresholdText.text = config.probabilityThreshold.ToString("F2");
            if (probabilityThresholdSlider != null) probabilityThresholdSlider.SetValueWithoutNotify(config.probabilityThreshold);
            if (minPixelRatioText != null) minPixelRatioText.text = config.minLiquidPixelRatio.ToString("F4");
            if (minPixelRatioSlider != null) minPixelRatioSlider.SetValueWithoutNotify(config.minLiquidPixelRatio / 0.25f);
        } else {
            if (probabilityThresholdText != null) probabilityThresholdText.text = "0.50";
            if (minPixelRatioText != null) minPixelRatioText.text = "0.0025";
        }
        if (lightIntensityText != null) lightIntensityText.text = ResolveLightBrightnessPresetLabel();
        if (lightBrightnessValueText != null) lightBrightnessValueText.text = Mathf.RoundToInt(lightIntensity01 * 100f) + "%";
        if (colorTempSliderValueText != null) colorTempSliderValueText.text = Mathf.RoundToInt(fixedColorTemperatureK) + "K";
        if (liquidCountText != null) liquidCountText.text = configuredLiquidCount.ToString();
        if (furnitureCountText != null) furnitureCountText.text = configuredFurnitureCount.ToString();
        if (nightModeButtonText != null) nightModeButtonText.text = nightModeEnabled ? "ON" : "OFF";
        RefreshRobotLightButton();
        if (batchIterationText != null) batchIterationText.text = configuredIterations.ToString();
        if (batchIterationRow != null) batchIterationRow.SetActive(batchModeEnabled);
        if (batchSettingsRoot != null) batchSettingsRoot.SetActive(batchModeEnabled);
        RefreshBatchSettingsTexts();

        environmentLabel = ResolveCurrentMapLabel();
        RefreshChips(mapChips, selectedMapIndex);
        RefreshChips(roomSizeChips, selectedRoomSizeIndex);
        RefreshChips(temperatureChips, fixedColorTemperatureEnabled ? 1 : 0);
        if (colorTempSliderRow != null) colorTempSliderRow.SetActive(fixedColorTemperatureEnabled);
        RefreshChips(floorChips, selectedFloorIndex);
        RefreshLiquidTypeChips();
        RefreshChips(placementChips, randomLiquidPlacement ? 1 : 0);
        RefreshChips(shapeChips, randomLiquidShape ? 0 : 1);
        RefreshChips(speedChips, selectedSimulationSpeedIndex);
        if (disableSimulationSpeedControl) RefreshDisabledChips(speedChips);
        int activeSlot = segmentationDetector != null ? segmentationDetector.activeSlotIndex : -1;
        RefreshChips(modelSlotChips, activeSlot >= 0 ? activeSlot : 0);
        RefreshChips(overlayModeChips, selectedOverlayModeIndex);
    }

    void RefreshSimulation()
    {
        SimulationStage stage = ResolveStage();
        bool rawOnnxDetected = HasRawOnnxDetection();
        float coverage01 = ResolveCoverage01();

        if (simulationStateText != null) {
            bool showRaw = stage == SimulationStage.Exploring && rawOnnxDetected;
            simulationStateText.text = showRaw ? "ONNX 감지" : StageLabel(stage);
            simulationStateText.color = showRaw ? Info : StageTextColor(stage);
        }
        if (simulationStateBg != null)
            simulationStateBg.color = stage == SimulationStage.Exploring && rawOnnxDetected ? InfoBg : StageBgColor(stage);

        Texture robotTexture = ResolveRobotTexture();
        bool showRobotTexture = viewMode == SimulationViewMode.RobotCamera && robotTexture != null;
        float bottomCrop = 0f;
        if (simulationViewportImage != null) {
            simulationViewportImage.enabled = showRobotTexture;
            simulationViewportImage.texture = showRobotTexture ? robotTexture : null;
            bottomCrop = showRobotTexture ? Mathf.Clamp01(robotCameraPreviewBottomCrop) : 0f;
            simulationViewportImage.uvRect = new Rect(0f, bottomCrop, 1f, 1f - bottomCrop);
        }

        RefreshSimulationDetectionOverlay(stage, showRobotTexture, new Rect(0f, bottomCrop, 1f, 1f - bottomCrop));

        if (simulationCenterTitle != null) simulationCenterTitle.text = ViewModeLabel(viewMode);
        if (simulationCenterSub != null) {
            simulationCenterSub.text = showRobotTexture
                ? (stage == SimulationStage.Detection ? "감지 결과 확인 중 - 계속 탐색을 누르면 재개" : "로봇 시점 RenderTexture 표시 중")
                : viewMode == SimulationViewMode.RobotCamera ? "로봇 카메라 RenderTexture 없음" : "씬 렌더링 연결은 다음 단계에서 확장";
        }

        if (mapValueText != null) mapValueText.text = ResolveCurrentMapLabel();
        if (lightValueText != null) lightValueText.text = ResolveLightingLabel();
        if (furnitureValueText != null) furnitureValueText.text = configuredFurnitureCount + "개";
        if (liquidValueText != null) liquidValueText.text = SelectedLiquidSummaryLabel() + " " + ResolveActiveLiquidCount() + "개";
        if (floorValueText != null) floorValueText.text = ResolveCurrentFloorLabel();
        if (onnxValueText != null) onnxValueText.text = BuildOnnxConditionLine();
        if (detectionStatusValueText != null) detectionStatusValueText.text = BuildDetectionStatusText();

        if (progressFill != null) progressFill.rectTransform.anchorMax = new Vector2(coverage01, 1f);
        if (progressText != null) progressText.text = Mathf.RoundToInt(coverage01 * 100f) + "%";
        if (batchProgressText != null && batchModeEnabled && simulationManager != null) {
            int total = Mathf.Max(1, simulationManager.totalIterations);
            int activeIteration = Mathf.Clamp(
                simulationManager.IsSimulationRunning
                    ? Mathf.Max(simulationManager.currentIteration, simulationManager.CompletedIterations)
                    : simulationManager.CompletedIterations,
                0,
                total);
            batchProgressText.text = $"회차: {activeIteration}/{total}";
        } else if (batchProgressText != null) {
            batchProgressText.text = string.Empty;
        }

        RefreshViewButtons();
        RefreshChips(speedChips, selectedSimulationSpeedIndex);
        if (disableSimulationSpeedControl) RefreshDisabledChips(speedChips);
        RefreshSimulationActionButton(stage);
        RefreshLogs();
    }

    void RefreshResult()
    {
        DashboardResultSnapshot snapshot = hasResultSnapshot ? resultSnapshot : BuildResultSnapshot();

        SetMetricCardLabel(miouText, "mIoU");
        SetMetricCardLabel(precisionText, "Precision");
        SetMetricCardLabel(recallText, "Recall");
        SetMetricCardLabel(f1Text, "F1 Score");
        SetMetricCardLabel(fpsText, "FPS");
        SetMetricCardLabel(resultCoverageText, "Coverage");

        if (conditionText != null)
            conditionText.text = BuildResultConditionLine(snapshot);

        SetPanelTitle(successText, "Detection Summary");
        SetInfoRowLabel(successText, "Detection");
        SetInfoRowLabel(missedText, "탐지횟수");
        SetInfoRowLabel(falsePositiveText, "FP Rate");
        SetPanelTitle(elapsedText, "Run Info");
        SetInfoRowLabel(elapsedText, "Elapsed");
        SetInfoRowLabel(captureText, "첫탐지");
        SetInfoRowLabel(seedText, "Liquid");

        SetMetricText(miouText, snapshot.hasEvalMetrics ? (snapshot.meanIou * 100f).ToString("0.0") + "%" : "-");
        SetMetricText(precisionText, snapshot.hasEvalMetrics ? (snapshot.precision * 100f).ToString("0.0") + "%" : "-");
        SetMetricText(recallText, snapshot.hasEvalMetrics ? (snapshot.recall * 100f).ToString("0.0") + "%" : "-");
        SetMetricText(f1Text, snapshot.hasEvalMetrics ? (snapshot.f1Score * 100f).ToString("0.0") + "%" : "-");
        SetMetricText(fpsText, snapshot.fps > 0f ? snapshot.fps.ToString("0") : "-");
        SetMetricText(resultCoverageText, snapshot.coveragePercent > 0f ? snapshot.coveragePercent.ToString("0.0") + "%" : "0%");

        if (successText != null) successText.text = snapshot.hasAcceptedDetection ? "Detected" : snapshot.hasAnyOnnxDetection ? "Candidate only" : "No liquid";
        if (missedText != null) missedText.text = snapshot.gtDetectionEvents > 0 ? snapshot.gtDetectionEvents + "회" : "0회";
        if (falsePositiveText != null) falsePositiveText.text = snapshot.noLiquidFrames > 0
            ? (snapshot.falsePositiveRate * 100f).ToString("0.0") + "% (" + snapshot.falsePositiveFrames + "/" + snapshot.noLiquidFrames + ")"
            : "-";
        if (elapsedText != null) elapsedText.text = FormatElapsed(snapshot.elapsedSeconds);
        if (captureText != null) captureText.text = snapshot.hasFirstGtDetection
            ? snapshot.firstGtDetectionElapsed.ToString("0.0") + "s"
            : "-";
        if (seedText != null) seedText.text = ResolveResultLiquidDisplay(snapshot);
    }

    DashboardResultSnapshot BuildResultSnapshot()
    {
        RobotViewSegmentationResult result = ResolveSegmentationResult();
        RobotViewSegmentationMetrics metrics = result != null ? result.metrics : null;
        RobotViewSegmentationSentisDetector detector = ResolveSegmentationDetector();
        RobotLiquidDetectionInfo detectionInfo = robotMovement != null ? robotMovement.LastLiquidDetectionInfo : default;
        bool hasRobotDetectionInfo = detectionInfo.sequence > 0;
        bool hasOnnxStopDetection = simulationManager != null && simulationManager.HasLastOnnxDetection;
        YoloDetectionResult onnxDetection = hasOnnxStopDetection ? simulationManager.LastOnnxDetection : default;
        bool hasOnnxResult = result != null && result.HasLiquid;

        DashboardResultSnapshot snapshot = new DashboardResultSnapshot();
        snapshot.onnxRuns = detector != null ? detector.SuccessfulInferenceCount : result != null ? 1 : 0;
        snapshot.onnxAttempts = detector != null ? detector.TotalInferenceCount : snapshot.onnxRuns;
        snapshot.rawLiquidFrames = detector != null ? detector.RawLiquidDetectionCount : hasOnnxResult ? 1 : 0;
        snapshot.hasAnyOnnxDetection = hasOnnxResult || snapshot.rawLiquidFrames > 0;
        snapshot.acceptedDetections = simulationManager != null ? simulationManager.OnnxDetectionCount : hasOnnxStopDetection ? 1 : 0;
        snapshot.hasAcceptedDetection = hasRobotDetectionInfo || hasOnnxStopDetection || snapshot.acceptedDetections > 0;
        snapshot.confidence = detector != null && detector.BestRawLiquidConfidence >= 0f
            ? detector.BestRawLiquidConfidence
            : result != null ? result.confidence : hasOnnxStopDetection && onnxDetection.confidence >= 0f ? onnxDetection.confidence : -1f;
        if (!snapshot.hasAnyOnnxDetection) snapshot.confidence = -1f;
        snapshot.worldPosition = hasRobotDetectionInfo
            ? detectionInfo.worldPosition
            : hasOnnxStopDetection && onnxDetection.hasWorldPosition ? onnxDetection.worldPosition : Vector3.zero;
        snapshot.hasWorldPosition = hasRobotDetectionInfo || (hasOnnxStopDetection && onnxDetection.hasWorldPosition);
        string configuredLiquidSummary = SelectedLiquidSummaryLabel();
        string detectedLiquidLabel = hasRobotDetectionInfo && !string.IsNullOrEmpty(detectionInfo.liquidType)
            ? detectionInfo.liquidType
            : ResolveDetectedLiquidLabel(hasOnnxStopDetection ? onnxDetection.label : string.Empty, configuredLiquidSummary);
        snapshot.liquidType = !string.IsNullOrEmpty(detectedLiquidLabel)
            ? detectedLiquidLabel
            : !string.IsNullOrEmpty(configuredLiquidSummary) ? configuredLiquidSummary : "None";
        // 누적 메트릭 우선 사용 (전체 GT 프레임 합산 → 오감지/미감지 정확히 반영)
        // 없으면 단일 최고 프레임(BestMetrics) 폴백
        RobotViewSegmentationSentisDetector detectorForMetrics = ResolveSegmentationDetector();
        bool useAccumulatedMetrics = detectorForMetrics != null && detectorForMetrics.HasAccumulatedMetrics;
        bool useBestMetrics = detectorForMetrics != null && detectorForMetrics.HasBestMetrics;
        RobotViewSegmentationMetrics evalMetrics = useAccumulatedMetrics
            ? detectorForMetrics.AccumulatedMetrics
            : useBestMetrics ? detectorForMetrics.BestMetrics
            : metrics;
        snapshot.fps = detectorForMetrics != null && detectorForMetrics.LastInferenceFps > 0f
            ? detectorForMetrics.LastInferenceFps
            : (metrics != null && metrics.fps > 0f ? metrics.fps : 0f);
        snapshot.hasEvalMetrics = useAccumulatedMetrics || useBestMetrics || (result != null && result.hasGroundTruthMetrics && metrics != null);
        snapshot.meanIou    = evalMetrics != null ? evalMetrics.meanIou    : 0f;
        snapshot.precision  = evalMetrics != null ? evalMetrics.precision  : 0f;
        snapshot.recall     = evalMetrics != null ? evalMetrics.recall     : 0f;
        snapshot.f1Score    = evalMetrics != null ? evalMetrics.f1Score    : 0f;
        snapshot.groundTruthCount = ResolveGroundTruthDetectionCount();
        snapshot.elapsedSeconds = runStarted ? Time.unscaledTime - runStartedAt : 0f;
        snapshot.onnxStatus = ResolveOnnxShortStatus();
        snapshot.mapLabel = ResolveCurrentMapLabel();
        snapshot.floorLabel = ResolveCurrentFloorLabel();
        snapshot.lightingLabel = ResolveLightingLabel();
        snapshot.coveragePercent = ResolveCoveragePercent();
        RobotViewSegmentationSentisDetector detectorForFp = ResolveSegmentationDetector();
        snapshot.falsePositiveRate = detectorForFp != null ? detectorForFp.FalsePositiveRate : 0f;
        snapshot.falsePositiveFrames = detectorForFp != null ? detectorForFp.FalsePositiveFrames : 0;
        snapshot.noLiquidFrames = detectorForFp != null ? detectorForFp.NoLiquidFrames : 0;
        snapshot.gtDetectionEvents = detectorForFp != null ? detectorForFp.GtDetectionEventCount : 0;
        snapshot.hasFirstGtDetection = detectorForFp != null && detectorForFp.HasFirstGtDetection;
        snapshot.firstGtDetectionElapsed = detectorForFp != null ? detectorForFp.FirstGtDetectionElapsedSeconds : -1f;
        snapshot.gtDetectionAvgDuration = detectorForFp != null ? detectorForFp.GtDetectionAvgDurationSeconds : 0f;
        snapshot.gtDetectionTotalDuration = detectorForFp != null ? detectorForFp.GtDetectionTotalDurationSeconds : 0f;
        return snapshot;
    }

    void LogResultSummary(DashboardResultSnapshot s)
    {
        int mm = (int)(s.elapsedSeconds / 60);
        int ss = (int)(s.elapsedSeconds % 60);
        string detected = s.hasAcceptedDetection ? $"검출O ({s.liquidType})" : "검출X";
        string metrics = s.hasEvalMetrics
            ? $"mIoU={s.meanIou:P1} Precision={s.precision:P1} Recall={s.recall:P1} F1={s.f1Score:P1}"
            : "평가지표없음";
        Debug.Log(
            $"[Result] ===== 시뮬레이션 결과 =====\n" +
            $"  환경  : {s.mapLabel} | {s.floorLabel} | {s.lightingLabel}\n" +
            $"  소요  : {mm}m {ss}s  Coverage={s.coveragePercent:F1}%  FPS={s.fps:F1}\n" +
            $"  추론  : {s.onnxRuns}/{s.onnxAttempts}회  rawFrames={s.rawLiquidFrames}  accepted={s.acceptedDetections}\n" +
            $"  결과  : {detected}  conf={s.confidence:F3}\n" +
            $"  지표  : {metrics}\n" +
            $"  상태  : {s.onnxStatus}"
        );
    }

    string BuildResultConditionLine(DashboardResultSnapshot snapshot)
    {
        string mapLabel = !string.IsNullOrEmpty(snapshot.mapLabel) ? snapshot.mapLabel : ResolveCurrentMapLabel();
        string floorLabel = !string.IsNullOrEmpty(snapshot.floorLabel) ? snapshot.floorLabel : ResolveCurrentFloorLabel();
        string lightingLabel = !string.IsNullOrEmpty(snapshot.lightingLabel) ? snapshot.lightingLabel : ResolveLightingLabel();
        string onnxStatus = !string.IsNullOrEmpty(snapshot.onnxStatus) ? snapshot.onnxStatus : ResolveOnnxShortStatus();
        return mapLabel + " | " + floorLabel + " | " + lightingLabel + " | ONNX " + onnxStatus;
    }

    string ResolveResultLiquidDisplay(DashboardResultSnapshot snapshot)
    {
        if (!string.IsNullOrEmpty(snapshot.liquidType) && !snapshot.liquidType.Equals("None", System.StringComparison.OrdinalIgnoreCase)) {
            return snapshot.liquidType;
        }

        string configuredLiquidSummary = SelectedLiquidSummaryLabel();
        return !string.IsNullOrEmpty(configuredLiquidSummary) ? configuredLiquidSummary : "None";
    }

    string ResolveDetectedLiquidLabel(string detectedLabel, string configuredLiquidSummary)
    {
        if (string.IsNullOrEmpty(detectedLabel)) return string.Empty;
        if ((detectedLabel.Equals("Liquid", System.StringComparison.OrdinalIgnoreCase)
            || detectedLabel.Equals("Unknown", System.StringComparison.OrdinalIgnoreCase))
            && !string.IsNullOrEmpty(configuredLiquidSummary)) {
            return configuredLiquidSummary;
        }

        return detectedLabel;
    }

    void RefreshPageVisibility()
    {
        if (setupRoot != null) setupRoot.SetActive(page == DashboardPage.Setup);
        if (simulationRoot != null) simulationRoot.SetActive(page == DashboardPage.Simulation);
        if (resultRoot != null) resultRoot.SetActive(page == DashboardPage.Result);

        if (page == DashboardPage.Setup)
            SetPageTexts("W-01", "Setup - 시뮬레이션 설정", "Setup");
        else if (page == DashboardPage.Simulation) {
            SimulationStage stage = ResolveStage();
            SetPageTexts(stage == SimulationStage.Detection ? "W-03" : stage == SimulationStage.Complete ? "W-04" : "W-02",
                stage == SimulationStage.Detection ? "Simulation - 액체 탐지 순간" : stage == SimulationStage.Complete ? "Simulation - 순회 완료" : "Simulation - 탐색 중",
                "Simulation");
        } else
            SetPageTexts("W-05", "Result - 성능 지표 비교", "Result");

        ApplyPageLayout();
    }

    void ApplyPageLayout()
    {
        bool embeddedPage = page == DashboardPage.Simulation || page == DashboardPage.Result;
        if (sectionTagText != null) sectionTagText.gameObject.SetActive(!embeddedPage);
        if (sectionTitleText != null) sectionTitleText.gameObject.SetActive(!embeddedPage);
        if (screenFrame == null) return;
        if (embeddedPage) {
            screenFrame.offsetMin = new Vector2(0f, 18f);
            screenFrame.offsetMax = new Vector2(0f, -8f);
        } else {
            screenFrame.offsetMin = new Vector2(0f, 56f);
            screenFrame.offsetMax = new Vector2(0f, -64f);
        }
    }

    // ── Simulation logic ───────────────────────────────────────────────
    void PlaceDebugLiquidAheadOfRobot()
    {
        if (robotMovement == null) return;
        GameObject[] liquids;
        try { liquids = GameObject.FindGameObjectsWithTag("Liquid"); }
        catch (UnityException) { return; }
        if (liquids == null || liquids.Length == 0) return;

        GameObject selected = null;
        float bestDistance = float.MaxValue;
        Vector3 robotPosition = robotMovement.transform.position;
        for (int i = 0; i < liquids.Length; i++) {
            if (liquids[i] == null || !liquids[i].activeInHierarchy) continue;
            float distance = Vector3.Distance(robotPosition, liquids[i].transform.position);
            if (distance < bestDistance) { bestDistance = distance; selected = liquids[i]; }
        }
        if (selected == null) return;

        Vector3 forward = robotMovement.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 right = new Vector3(forward.z, 0f, -forward.x);
        Vector3 targetPosition = robotPosition + forward * Mathf.Max(0.2f, debugLiquidForwardDistance) + right * debugLiquidLateralOffset;
        targetPosition.y = selected.transform.position.y;
        selected.transform.position = targetPosition;
        Vector3 scale = selected.transform.localScale;
        selected.transform.localScale = new Vector3(Mathf.Max(scale.x, debugLiquidMinimumScale), scale.y, Mathf.Max(scale.z, debugLiquidMinimumScale));
        string message = $"Debug liquid placed ahead: {selected.name} @ ({targetPosition.x:F2}, {targetPosition.y:F2}, {targetPosition.z:F2})";
        Debug.Log("[SimulationDashboardUI] " + message);
        AddLog(message);
    }

    void ApplySetupToSystems()
    {
        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();
        configuredLiquidCount = Mathf.Clamp(configuredLiquidCount, 1, 20);
        configuredFurnitureCount = Mathf.Clamp(configuredFurnitureCount, 0, 20);

        if (liquidRandomizer != null) {
            if (cachedLiquidPrefabs == null || cachedLiquidPrefabs.Length == 0) cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;
            liquidRandomizer.liquidCountMin = batchModeEnabled ? batchLiquidCountMin : configuredLiquidCount;
            liquidRandomizer.liquidCountMax = batchModeEnabled ? batchLiquidCountMax : configuredLiquidCount;
            liquidRandomizer.liquidPrefabs = ResolveSelectedLiquidPrefabs();
        }
        if (simulationManager != null && simulationManager.liquidRandomizer != null && simulationManager.liquidRandomizer != liquidRandomizer) {
            simulationManager.liquidRandomizer.liquidCountMin = batchModeEnabled ? batchLiquidCountMin : configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidCountMax = batchModeEnabled ? batchLiquidCountMax : configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidPrefabs = ResolveSelectedLiquidPrefabs();
        }
        if (furnitureRandomizer != null) {
            furnitureRandomizer.furnitureCount = configuredFurnitureCount;
            furnitureRandomizer.furnitureCountMin = batchModeEnabled ? batchFurnitureCountMin : configuredFurnitureCount;
            furnitureRandomizer.furnitureCountMax = batchModeEnabled ? batchFurnitureCountMax : configuredFurnitureCount;
        }
        // SimulationManager의 furnitureRandomizer가 null이면 UI 참조로 자동 보완
        if (simulationManager != null && simulationManager.furnitureRandomizer == null && furnitureRandomizer != null)
            simulationManager.furnitureRandomizer = furnitureRandomizer;
        if (simulationManager != null && simulationManager.furnitureRandomizer != null) {
            simulationManager.furnitureRandomizer.furnitureCount = configuredFurnitureCount;
            simulationManager.furnitureRandomizer.furnitureCountMin = batchModeEnabled ? batchFurnitureCountMin : configuredFurnitureCount;
            simulationManager.furnitureRandomizer.furnitureCountMax = batchModeEnabled ? batchFurnitureCountMax : configuredFurnitureCount;
        }

        ApplyConfiguredMapLayout();
        ApplyConfiguredFloor();
        ApplyLightOverride(true);

        if (simulationManager != null) {
            simulationManager.notifyRobotControllerFromPredictions =
                stopRobotWhenOnnxDetectsLiquid || simulationManager.debugLogSegmentationDetectionsWithoutStoppingRobot;
            simulationManager.notifyRobotControllerFromGroundTruth = false;
            simulationManager.useBatchLightIntensityOverride = batchModeEnabled;
            simulationManager.batchLightPrimaryIntensityMin = ResolvePrimaryLightIntensity(batchLightIntensityMin01);
            simulationManager.batchLightPrimaryIntensityMax = ResolvePrimaryLightIntensity(batchLightIntensityMax01);
            simulationManager.randomizeFloorOnIterationStart = selectedFloorIndex <= 0;
            // UI에서 가구 수를 제어하므로 항상 가구 스폰 활성화
            simulationManager.spawnFurnitureOnStart = true;
            simulationManager.spawnLiquidsOnStart = true;
        }
        ApplyOverlayModePreferences();
    }

    void ApplyConfiguredFloor()
    {
        if (floorRandomizer == null) { floorSurfaceLabel = ResolveSelectedFloorLabel(); return; }
        if (selectedFloorIndex <= 0) floorRandomizer.Randomize();
        else floorRandomizer.ApplyMaterialIndex(selectedFloorIndex - 1);
        floorSurfaceLabel = ResolveCurrentFloorLabel();
    }

    GameObject[] ResolveSelectedLiquidPrefabs()
    {
        if (cachedLiquidPrefabs == null || cachedLiquidPrefabs.Length == 0) return new GameObject[0];
        EnsureLiquidTypeSelectionInitialized();
        if (AreAllLiquidTypesSelected()) return cachedLiquidPrefabs;
        List<string> keywords = new List<string>();
        if (IsLiquidTypeSelected(0)) keywords.Add("Water");  // 물
        if (IsLiquidTypeSelected(1)) keywords.Add("Cola");   // 콜라 (프리팹 추가 시 연동)
        if (keywords.Count == 0) return cachedLiquidPrefabs;
        List<GameObject> filtered = new List<GameObject>();
        for (int i = 0; i < cachedLiquidPrefabs.Length; i++) {
            GameObject prefab = cachedLiquidPrefabs[i];
            if (prefab == null) continue;
            for (int keywordIndex = 0; keywordIndex < keywords.Count; keywordIndex++) {
                if (prefab.name.IndexOf(keywords[keywordIndex], System.StringComparison.OrdinalIgnoreCase) >= 0) {
                    filtered.Add(prefab);
                    break;
                }
            }
        }
        return filtered.Count > 0 ? filtered.ToArray() : new GameObject[0];
    }

    void HandleLightIntensityChanged(float value)
    {
        lightIntensity01 = Mathf.Clamp01(value);
        if (lightIntensityText != null) lightIntensityText.text = ResolveLightBrightnessPresetLabel();
        if (lightBrightnessValueText != null) lightBrightnessValueText.text = Mathf.RoundToInt(lightIntensity01 * 100f) + "%";
        ApplyLightOverride(false);
    }

    float ResolveLightBrightnessPresetValue(int index)
    {
        if (lightBrightnessPresetValues == null || lightBrightnessPresetValues.Length == 0) return Mathf.Clamp01(lightIntensity01);
        return Mathf.Clamp01(lightBrightnessPresetValues[Mathf.Clamp(index, 0, lightBrightnessPresetValues.Length - 1)]);
    }

    float ResolveNearestLightBrightnessPresetValue(float value)
    {
        float clamped = Mathf.Clamp01(value);
        if (lightBrightnessPresetValues == null || lightBrightnessPresetValues.Length == 0) return clamped;

        int nearestIndex = 0;
        float nearestDistance = Mathf.Abs(Mathf.Clamp01(lightBrightnessPresetValues[0]) - clamped);
        for (int i = 1; i < lightBrightnessPresetValues.Length; i++) {
            float distance = Mathf.Abs(Mathf.Clamp01(lightBrightnessPresetValues[i]) - clamped);
            if (distance < nearestDistance) {
                nearestIndex = i;
                nearestDistance = distance;
            }
        }

        return Mathf.Clamp01(lightBrightnessPresetValues[nearestIndex]);
    }

    string ResolveLightBrightnessPresetLabel()
    {
        int index = ResolveNearestLightBrightnessPresetIndex();
        string label = lightBrightnessPresetLabels != null
            && index >= 0
            && index < lightBrightnessPresetLabels.Length
            && !string.IsNullOrEmpty(lightBrightnessPresetLabels[index])
            ? lightBrightnessPresetLabels[index]
            : Mathf.RoundToInt(lightIntensity01 * 100f) + "%";
        return label;
    }

    int ResolveNearestLightBrightnessPresetIndex()
    {
        if (lightBrightnessPresetValues == null || lightBrightnessPresetValues.Length == 0) return 0;

        int nearestIndex = 0;
        float nearestDistance = Mathf.Abs(Mathf.Clamp01(lightBrightnessPresetValues[0]) - Mathf.Clamp01(lightIntensity01));
        for (int i = 1; i < lightBrightnessPresetValues.Length; i++) {
            float distance = Mathf.Abs(Mathf.Clamp01(lightBrightnessPresetValues[i]) - Mathf.Clamp01(lightIntensity01));
            if (distance < nearestDistance) {
                nearestIndex = i;
                nearestDistance = distance;
            }
        }

        return nearestIndex;
    }

    void ApplyLightOverride(bool refreshTemperature)
    {
        if (lightingManager == null) BindReferences();
        if (lightingManager == null) return;

        float b = Mathf.Clamp01(lightIntensity01);
        float intensity = Mathf.Lerp(Mathf.Min(lightIntensityRange.x, lightIntensityRange.y), Mathf.Max(lightIntensityRange.x, lightIntensityRange.y), b);
        float ambientIntensity = Mathf.Lerp(Mathf.Min(ambientIntensityRange.x, ambientIntensityRange.y), Mathf.Max(ambientIntensityRange.x, ambientIntensityRange.y), b);
        float reflectionIntensity = Mathf.Lerp(Mathf.Min(reflectionIntensityRange.x, reflectionIntensityRange.y), Mathf.Max(reflectionIntensityRange.x, reflectionIntensityRange.y), b);
        Color ambientColor = Color.Lerp(darkAmbientColor, brightAmbientColor, b);
        float liquidSceneExposure = Mathf.Lerp(Mathf.Min(liquidExposureRange.x, liquidExposureRange.y), Mathf.Max(liquidExposureRange.x, liquidExposureRange.y), b);

        if (nightModeEnabled) {
            intensity *= nightModeLightMultiplier;
            ambientIntensity *= nightModeAmbientMultiplier;
            reflectionIntensity *= nightModeReflectionMultiplier;
            liquidSceneExposure *= nightModeLiquidExposureMultiplier;
            ambientColor = Color.Lerp(darkAmbientColor, ambientColor, 0.18f);
        }
        lightingManager.ApplyManualBrightness(intensity, ambientIntensity, reflectionIntensity, ambientColor, liquidSceneExposure, false);
        lightingManager.ScaleAllSecondaryLightsByBrightness(b);
        if (refreshTemperature) {
            if (fixedColorTemperatureEnabled) lightingManager.ApplyFixedColorTemperature(fixedColorTemperatureK);
            else lightingManager.ApplyTemperatureMode(lightingTemperatureMode);
        }
    }

    void SetSimulationSpeed(int index)
    {
        if (disableSimulationSpeedControl) {
            selectedSimulationSpeedIndex = 0;
            AddLog("배속 비활성화: ONNX 추론 속도와 미연동");
            RefreshChips(speedChips, selectedSimulationSpeedIndex);
            RefreshDisabledChips(speedChips);
            return;
        }

        selectedSimulationSpeedIndex = Mathf.Clamp(index, 0, simulationSpeedOptions.Length - 1);
        if (!Mathf.Approximately(Time.timeScale, 0f)) ApplySelectedSimulationSpeed(false);
        AddLog("배속 x" + Mathf.RoundToInt(ResolveSelectedSimulationSpeed()));
        RefreshChips(speedChips, selectedSimulationSpeedIndex);
    }

    void ApplySelectedSimulationSpeed(bool forceResume)
    {
        if (!forceResume && Mathf.Approximately(Time.timeScale, 0f)) return;
        if (disableSimulationSpeedControl) {
            Time.timeScale = 1f;
            selectedSimulationSpeedIndex = 0;
            Debug.Log($"[SimulationDashboardUI] Speed control disabled. timeScale fixed at {Time.timeScale:F2}");
            return;
        }

        Time.timeScale = ResolveSelectedSimulationSpeed();
        Debug.Log($"[SimulationDashboardUI] ApplySelectedSimulationSpeed forceResume={forceResume} resolved={Time.timeScale:F2} page={page} runStarted={runStarted}");
    }

    float ResolveSelectedSimulationSpeed()
    {
        if (simulationSpeedOptions == null || simulationSpeedOptions.Length == 0) return 1f;
        return Mathf.Max(0.01f, simulationSpeedOptions[Mathf.Clamp(selectedSimulationSpeedIndex, 0, simulationSpeedOptions.Length - 1)]);
    }

    void SetOnnxInferenceEnabled(bool enabled)
    {
        if (simulationManager != null) { simulationManager.SetRobotViewSegmentationInferenceEnabled(enabled); return; }
        if (segmentationDetector != null) segmentationDetector.SetInferenceEnabled(enabled);
    }

    void ResetOnnxRuntimeStats()
    {
        if (simulationManager != null) { simulationManager.ResetRobotViewSegmentationRuntimeStats(); return; }
        if (segmentationDetector != null) segmentationDetector.ResetRuntimeStats();
    }

    void TogglePause()
    {
        if (Mathf.Approximately(Time.timeScale, 0f)) {
            ApplySelectedSimulationSpeed(true);
            SetOnnxInferenceEnabled(true);
            AddLog("재개 x" + Mathf.RoundToInt(ResolveSelectedSimulationSpeed()));
            return;
        }
        SetOnnxInferenceEnabled(false);
        Time.timeScale = 0f;
        AddLog("일시정지");
    }

    void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
        GameObject es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(es);
        AddLog("EventSystem 생성");
    }

    void CycleViewMode() => SetViewMode((SimulationViewMode)(((int)viewMode + 1) % 3));

    void SetViewMode(SimulationViewMode next)
    {
        viewMode = next;
        RefreshSimulation();
    }

    void SetPage(DashboardPage nextPage)
    {
        Debug.Log($"[SimulationDashboardUI] SetPage {page} -> {nextPage} runStarted={runStarted} timeScale={Time.timeScale:F2}");
        if (nextPage == DashboardPage.Result && page != DashboardPage.Result && !CanOpenResultPage()) {
            AddLog("결과는 순회 완료 후 확인 가능");
            return;
        }

        if (nextPage == DashboardPage.Result && page != DashboardPage.Result) {
            resultSnapshot = BuildResultSnapshot();
            hasResultSnapshot = true;
            LogResultSummary(resultSnapshot);
            SetOnnxInferenceEnabled(false);
            if (pauseSimulationWhenOpeningResult) Time.timeScale = 0f;
        } else if (nextPage == DashboardPage.Setup) {
            hasResultSnapshot = false;
            SetOnnxInferenceEnabled(false);
            ResetOnnxRuntimeStats();
            runStarted = false;
        }
        page = nextPage;
        RefreshPageVisibility();
    }

    void SetVisible(bool visible)
    {
        isVisible = visible;
        Debug.Log($"[SimulationDashboardUI] SetVisible visible={visible} page={page} runStarted={runStarted} timeScale={Time.timeScale:F2}");
        if (canvasRoot != null) canvasRoot.SetActive(visible);
        ApplyDisplayCameraVisibility();
    }

    void ApplyDisplayCameraVisibility()
    {
        if (!disableDisplayCamerasWhileVisible || !isVisible) {
            RestoreDisplayCameras();
            return;
        }

        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Exclude);
        for (int i = 0; i < cameras.Length; i++) {
            Camera camera = cameras[i];
            if (!ShouldDisableDisplayCamera(camera)) continue;

            camera.enabled = false;
            disabledDisplayCameras.Add(camera);
        }
    }

    bool ShouldDisableDisplayCamera(Camera camera)
    {
        if (camera == null || !camera.enabled) return false;
        if (camera.targetTexture != null) return false;
        if (disabledDisplayCameras.Contains(camera)) return false;
        if (robotDownCamera != null && camera == robotDownCamera.GetComponent<Camera>()) return false;
        if (camera.GetComponent<RobotDownCameraController>() != null) return false;
        if (displayCamerasToKeepEnabled != null) {
            for (int i = 0; i < displayCamerasToKeepEnabled.Length; i++) {
                if (camera == displayCamerasToKeepEnabled[i]) return false;
            }
        }
        return true;
    }

    void RestoreDisplayCameras()
    {
        for (int i = disabledDisplayCameras.Count - 1; i >= 0; i--) {
            Camera camera = disabledDisplayCameras[i];
            if (camera != null) camera.enabled = true;
        }
        disabledDisplayCameras.Clear();
    }

    float _simHeartbeatTime = float.NegativeInfinity;

    void LogRuntimeDebugHeartbeat()
    {
        if (simulationManager == null || !simulationManager.debugLogSegmentationDetectionsWithoutStoppingRobot) return;
        if (Time.unscaledTime - lastRuntimeDebugLogTime < 1.0f) return;
        lastRuntimeDebugLogTime = Time.unscaledTime;
        Debug.Log($"[SimulationDashboardUI][Runtime] page={page} visible={isVisible} runStarted={runStarted} stage={ResolveStage()} time={Time.time:F2} unscaled={Time.unscaledTime:F2} timeScale={Time.timeScale:F2} frame={Time.frameCount} active={gameObject.activeInHierarchy} enabled={enabled}");
    }

    void LogSimHeartbeat()
    {
        if (!runStarted) return;
        if (Time.unscaledTime - _simHeartbeatTime < 10f) return;
        _simHeartbeatTime = Time.unscaledTime;

        var det = ResolveSegmentationDetector();
        float coverage = ResolveCoveragePercent();
        SimulationStage stage = ResolveStage();
        string detStr = det != null
            ? $"infer={det.SuccessfulInferenceCount}/{det.TotalInferenceCount} raw={det.RawLiquidDetectionCount} th={det.config?.probabilityThreshold:F3} fps={det.LastInferenceFps:F1}"
            : "det=null";
        int activeLiquids = 0;
        try { activeLiquids = GameObject.FindGameObjectsWithTag("Liquid").Length; } catch {}
        Debug.Log($"[SIM] t={Time.unscaledTime:F0}s stage={stage} coverage={coverage:F1}% accepted={simulationManager?.OnnxDetectionCount ?? 0} liquids={activeLiquids} | {detStr} | isVisible={isVisible}");
    }

    void TrackStageLog()
    {
        SimulationStage stage = ResolveStage();
        if (stage == previousStage) return;
        SimulationStage prev = previousStage;
        previousStage = stage;
        if (stage == SimulationStage.Detection && robotMovement != null) {
            if (robotMovement.DetectionEventCount != lastLoggedDetectionEventCount && !string.IsNullOrEmpty(robotMovement.LastLiquidDetectionSummary)) {
                lastLoggedDetectionEventCount = robotMovement.DetectionEventCount;
                AddLog(robotMovement.LastLiquidDetectionSummary);
            }
            return;
        }
        AddLog(StageLabel(stage));
        // 순회 완료 시 결과창 자동 전환
        if (stage == SimulationStage.Complete && prev != SimulationStage.Complete) {
            Debug.Log("[SimulationDashboardUI] 순회 완료 → 결과창 자동 전환");
            GoToResultPage();
        }
    }

    void AddLog(string message)
    {
        eventLog.Insert(0, "[" + System.DateTime.Now.ToString("HH:mm:ss") + "] " + message);
        while (eventLog.Count > 8) eventLog.RemoveAt(eventLog.Count - 1);
    }

    void RefreshLogs()
    {
        for (int i = 0; i < logRows.Count; i++)
            logRows[i].text = i < eventLog.Count ? eventLog[i] : "";
    }

    // ── Resolve helpers ────────────────────────────────────────────────
    SimulationStage ResolveStage()
    {
        if (robotMovement != null && robotMovement.IsLiquidCurrentlyDetected) return SimulationStage.Detection;
        bool explorationDone = (runStarted && ResolveCoverage01() >= 0.97f)
            || (runStarted && robotMovement != null && robotMovement.HasCompletedExploration);
        if (explorationDone) return SimulationStage.Complete;
        if (runStarted && Mathf.Approximately(Time.timeScale, 0f)) return SimulationStage.Paused;
        return SimulationStage.Exploring;
    }

    bool CanOpenResultPage()
    {
        return !lockResultPageUntilSimulationComplete || ResolveStage() == SimulationStage.Complete;
    }

    float ResolveCoverage01()
    {
        if (coverageTracker == null) return 0f;
        return Mathf.Clamp01(coverageTracker.GetCoveragePercent() / 100f);
    }

    float ResolveCoveragePercent()
    {
        float runtimeCoverage = ResolveCoverage01() * 100f;
        if (simulationManager != null && simulationManager.LastIterationCoveragePercent > runtimeCoverage) {
            runtimeCoverage = simulationManager.LastIterationCoveragePercent;
        }

        return Mathf.Clamp(runtimeCoverage, 0f, 100f);
    }

    int ResolveActiveLiquidCount()
    {
        int fallbackCount = batchModeEnabled ? batchLiquidCountMax : configuredLiquidCount;
        try { int c = GameObject.FindGameObjectsWithTag("Liquid").Length; return c > 0 ? c : fallbackCount; }
        catch (UnityException) { return fallbackCount; }
    }

    Texture ResolveRobotTexture()
    {
        if (simulationManager != null && simulationManager.robotViewDebugTexture != null) return simulationManager.robotViewDebugTexture;
        if (robotDownCamera != null && robotDownCamera.targetTexture != null) return robotDownCamera.targetTexture;
        return null;
    }

    SceneAutoLayout ResolveSceneAutoLayout()
    {
        if (simulationManager != null && simulationManager.sceneAutoLayout != null) {
            return simulationManager.sceneAutoLayout;
        }

        return FindAnyObjectByType<SceneAutoLayout>();
    }

    void ApplyConfiguredMapLayout()
    {
        SceneAutoLayout sceneAutoLayout = ResolveSceneAutoLayout();
        if (sceneAutoLayout == null) {
            environmentLabel = ResolveSelectedMapLabel();
            return;
        }

        if (selectedMapIndex == RandomMapSelectionIndex()) {
            SceneAutoLayout.LayoutPreset appliedPreset = sceneAutoLayout.ApplyRandomLayout();
            environmentLabel = SceneAutoLayout.GetPresetLabel(appliedPreset);
            return;
        }

        SceneAutoLayout.LayoutPreset preset = (SceneAutoLayout.LayoutPreset)Mathf.Clamp(selectedMapIndex, 0, 1);
        sceneAutoLayout.ConfigurePreset(preset);
        sceneAutoLayout.ApplyLayout(preset);
        environmentLabel = sceneAutoLayout.CurrentPresetLabel;
    }

    RobotViewSegmentationResult ResolveSegmentationResult()
    {
        if (simulationManager != null && simulationManager.LatestSegmentationResult != null) return simulationManager.LatestSegmentationResult;
        return segmentationDetector != null ? segmentationDetector.LatestResult : null;
    }

    RobotViewSegmentationSentisDetector ResolveSegmentationDetector() =>
        segmentationDetector != null ? segmentationDetector : simulationManager != null ? simulationManager.robotViewSegmentationDetector : null;

    bool HasRawOnnxDetection()
    {
        RobotViewSegmentationResult result = ResolveSegmentationResult();
        return result != null && result.HasLiquid && result.normalizedBounds.width > 0f && result.normalizedBounds.height > 0f;
    }

    OverlayDisplayMode ResolveOverlayMode() => (OverlayDisplayMode)Mathf.Clamp(selectedOverlayModeIndex, 0, 2);

    void ApplyOverlayModePreferences()
    {
        OverlayDisplayMode mode = ResolveOverlayMode();
        bool useMask = mode == OverlayDisplayMode.Mask;
        bool hideAll = mode == OverlayDisplayMode.None;

        if (simulationManager != null) {
            simulationManager.showRobotViewAnalysisOverlay = useMask;
            simulationManager.enableRobotViewMaskOverlay = useMask;
            simulationManager.enableGroundTruthBoundingBoxes = !hideAll && !useMask;
            simulationManager.enableModelPredictionBoundingBoxes = !hideAll && !useMask;
        }

        if (simulationMaskOverlayImage != null) {
            simulationMaskOverlayImage.gameObject.SetActive(false);
            simulationMaskOverlayImage.texture = null;
        }

        if (simulationDetectionOverlay != null && hideAll) {
            simulationDetectionOverlay.gameObject.SetActive(false);
        }
    }

    string ResolveOnnxShortStatus()
    {
        RobotViewSegmentationSentisDetector detector = ResolveSegmentationDetector();
        if (detector == null) return "No detector";
        RobotViewSegmentationSentisConfig config = detector.config;
        if (config == null) return "No config";
        if (config.modelAsset == null) return "No model";
        if (!detector.IsInferenceEnabled) {
            if (detector.TotalInferenceCount <= 0) return detector.IsInitialized ? "Ready" : "Loaded";
            string pFps = detector.LastInferenceFps > 0f ? " " + detector.LastInferenceFps.ToString("0") + "FPS" : string.Empty;
            return "Paused OK " + detector.SuccessfulInferenceCount + "/" + detector.TotalInferenceCount + pFps;
        }
        if (detector.TotalInferenceCount <= 0) return detector.IsInitialized ? "Loaded" : "Ready";
        string fps = detector.LastInferenceFps > 0f ? " " + detector.LastInferenceFps.ToString("0") + "FPS" : string.Empty;
        string fail = detector.FailedInferenceCount > 0 ? " F" + detector.FailedInferenceCount : string.Empty;
        return "OK " + detector.SuccessfulInferenceCount + "/" + detector.TotalInferenceCount + fail + fps;
    }

    string BuildOnnxConditionLine()
    {
        var det    = ResolveSegmentationDetector();
        var config = det != null ? det.config : null;
        var rm     = robotMovement;

        string inferenceRate = "-", threshold = "-", minPixel = "-", proxStop = "-";
        if (det != null) {
            int rateHz = Mathf.RoundToInt(1f / Mathf.Max(0.01f, det.inferenceInterval));
            inferenceRate = rateHz + "/s";
        }
        if (config != null) {
            threshold = config.probabilityThreshold.ToString("F2");
            minPixel  = config.minLiquidPixelRatio.ToString("F4");
        }
        if (rm != null) proxStop = rm.enableProximityLiquidStop ? "ON" : "OFF";

        return "추론량 " + inferenceRate + "  |  임계값 " + threshold
             + "  |  민감도 " + minPixel + "  |  근접정지 " + proxStop;
    }

    /// <summary>
    /// 감지 여부 Panel에 표시할 상태 텍스트.
    /// - 감지 성공: "감지됨 (신뢰도 XX%)"
    /// - 후보 있음(거부): "후보 감지 — 거부: REASON  rawRatio=X.XX%"
    /// - 감지 없음: "미감지"
    /// </summary>
    string BuildDetectionStatusText()
    {
        var det = ResolveSegmentationDetector();
        var result = det != null ? det.LatestResult : ResolveSegmentationResult();
        if (result == null) return "추론 대기";

        if (result.isDetected) {
            return $"감지됨 ({result.confidence * 100f:F0}%)";
        }

        if (result.hasRawCandidate) {
            string reason = string.IsNullOrEmpty(result.rawRejectionReason)
                ? "알 수 없음"
                : result.rawRejectionReason;
            return $"후보 감지 — 거부: {reason}\nrawRatio={result.rawLiquidPixelRatio * 100f:F2}%  conf={result.rawConfidence * 100f:F0}%";
        }

        return "미감지";
    }

    string SelectedLiquidLabel()
    {
        if (liquidLabels == null || liquidLabels.Length == 0) return "랜덤";
        return liquidLabels[Mathf.Clamp(selectedLiquidIndex, 0, liquidLabels.Length - 1)];
    }

    string SelectedLiquidSummaryLabel()
    {
        EnsureLiquidTypeSelectionInitialized();
        if (AreAllLiquidTypesSelected()) {
            return "전체";
        }

        List<string> selectedLabels = new List<string>();
        for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) {
            if (!selectedLiquidTypeFlags[i]) {
                continue;
            }

            selectedLabels.Add(liquidLabels != null && i < liquidLabels.Length ? liquidLabels[i] : $"Type {i}");
        }

        return selectedLabels.Count > 0 ? string.Join(" / ", selectedLabels) : "없음";
    }

    void EnsureLiquidTypeSelectionInitialized()
    {
        if (selectedLiquidTypeFlags == null || selectedLiquidTypeFlags.Length != 2) {
            selectedLiquidTypeFlags = new[] { true, true };
        }

        if (!HasAnySelectedLiquidType()) {
            for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) {
                selectedLiquidTypeFlags[i] = true;
            }
        }

        SyncSelectedLiquidIndexFromFlags();
    }

    bool HasAnySelectedLiquidType()
    {
        if (selectedLiquidTypeFlags == null) return false;
        for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) {
            if (selectedLiquidTypeFlags[i]) return true;
        }

        return false;
    }

    bool AreAllLiquidTypesSelected()
    {
        if (selectedLiquidTypeFlags == null || selectedLiquidTypeFlags.Length == 0) return true;
        for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) {
            if (!selectedLiquidTypeFlags[i]) return false;
        }

        return true;
    }

    bool IsLiquidTypeSelected(int index)
    {
        return selectedLiquidTypeFlags != null
            && index >= 0
            && index < selectedLiquidTypeFlags.Length
            && selectedLiquidTypeFlags[index];
    }

    void SyncSelectedLiquidIndexFromFlags()
    {
        selectedLiquidIndex = AreAllLiquidTypesSelected() ? 0 : FirstSelectedLiquidIndex() + 1;
    }

    int FirstSelectedLiquidIndex()
    {
        if (selectedLiquidTypeFlags == null) return 0;
        for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) {
            if (selectedLiquidTypeFlags[i]) return i;
        }

        return 0;
    }

    void RefreshLiquidTypeChips()
    {
        if (liquidChips == null) return;
        for (int i = 0; i < liquidChips.Count; i++) {
            Image chip = liquidChips[i];
            if (chip == null) continue;
            bool active = IsLiquidTypeSelected(i);
            chip.color = active ? Active : Surface;
            Text text = chip.GetComponentInChildren<Text>(true);
            if (text != null) {
                string baseLabel = liquidLabels != null && i < liquidLabels.Length ? liquidLabels[i] : $"Type {i}";
                text.text = baseLabel;
                text.color = active ? Color.white : TextSecondary;
            }
        }
    }

    void NormalizeBatchSettings()
    {
        configuredLiquidCount = Mathf.Clamp(configuredLiquidCount, 1, 20);
        batchLightIntensityMin01 = Mathf.Clamp01(batchLightIntensityMin01);
        batchLightIntensityMax01 = Mathf.Clamp01(batchLightIntensityMax01);
        if (batchLightIntensityMin01 > batchLightIntensityMax01) batchLightIntensityMax01 = batchLightIntensityMin01;

        batchFurnitureCountMin = Mathf.Clamp(batchFurnitureCountMin, 0, 20);
        batchFurnitureCountMax = Mathf.Clamp(batchFurnitureCountMax, batchFurnitureCountMin, 20);

        batchLiquidCountMin = Mathf.Clamp(batchLiquidCountMin, 1, 5);
        batchLiquidCountMax = Mathf.Clamp(batchLiquidCountMax, batchLiquidCountMin, 5);
    }

    void RefreshBatchSettingsTexts()
    {
        if (batchLightMinText != null) batchLightMinText.text = Mathf.RoundToInt(batchLightIntensityMin01 * 100f) + "%";
        if (batchLightMaxText != null) batchLightMaxText.text = Mathf.RoundToInt(batchLightIntensityMax01 * 100f) + "%";
        if (batchFurnitureMinText != null) batchFurnitureMinText.text = batchFurnitureCountMin.ToString();
        if (batchFurnitureMaxText != null) batchFurnitureMaxText.text = batchFurnitureCountMax.ToString();
        if (batchLiquidMinText != null) batchLiquidMinText.text = batchLiquidCountMin.ToString();
        if (batchLiquidMaxText != null) batchLiquidMaxText.text = batchLiquidCountMax.ToString();
    }

    float ResolvePrimaryLightIntensity(float normalizedValue)
    {
        float min = Mathf.Min(lightIntensityRange.x, lightIntensityRange.y);
        float max = Mathf.Max(lightIntensityRange.x, lightIntensityRange.y);
        return Mathf.Lerp(min, max, Mathf.Clamp01(normalizedValue));
    }

    int RandomMapSelectionIndex()
    {
        return Mathf.Max(0, (mapLabels != null ? mapLabels.Length : 1) - 1);
    }

    string ResolveSelectedMapLabel()
    {
        if (mapLabels == null || mapLabels.Length == 0) {
            return "맵";
        }

        return mapLabels[Mathf.Clamp(selectedMapIndex, 0, mapLabels.Length - 1)];
    }

    string ResolveCurrentMapLabel()
    {
        SceneAutoLayout sceneAutoLayout = ResolveSceneAutoLayout();
        if (sceneAutoLayout != null) {
            if (selectedMapIndex == RandomMapSelectionIndex()) {
                return sceneAutoLayout.CurrentPresetLabel;
            }

            return sceneAutoLayout.ConfiguredPresetLabel;
        }

        return string.IsNullOrEmpty(environmentLabel) ? ResolveSelectedMapLabel() : environmentLabel;
    }

    string ResolveSelectedFloorLabel()
    {
        if (floorLabels == null || floorLabels.Length == 0) return "랜덤";
        return floorLabels[Mathf.Clamp(selectedFloorIndex, 0, floorLabels.Length - 1)];
    }

    string ResolveCurrentFloorLabel()
    {
        if (floorRandomizer != null && floorRandomizer.LastAppliedIndex >= 0) return floorRandomizer.CurrentFloorLabel;
        return string.IsNullOrEmpty(floorSurfaceLabel) ? ResolveSelectedFloorLabel() : floorSurfaceLabel;
    }

    string ResolveLightingLabel()
    {
        string temperatureLabel = fixedColorTemperatureEnabled ? Mathf.RoundToInt(fixedColorTemperatureK) + "K" : LightingManager.TemperatureModeToLabel(lightingTemperatureMode);
        if (lightingManager != null && runStarted) temperatureLabel = Mathf.RoundToInt(lightingManager.AppliedColorTemperature) + "K";
        return ResolveLightBrightnessPresetLabel() + " / " + temperatureLabel;
    }

    int ResolveGroundTruthDetectionCount()
    {
        RobotViewAnalysisResult analysis = simulationManager != null ? simulationManager.LatestRobotViewAnalysis : null;
        return analysis != null && analysis.detections != null ? analysis.detections.Count : 0;
    }

    // ── Detection overlay (runtime-created boxes) ──────────────────────
    void RefreshSimulationDetectionOverlay(SimulationStage stage, bool showRobotTexture, Rect sourceUvRect)
    {
        if (simulationDetectionOverlay == null) return;
        RawImage maskOverlay = EnsureSimulationMaskOverlayImage();
        Texture maskTexture = ResolveOverlayMode() == OverlayDisplayMode.Mask && showRobotTexture
            ? ResolveMaskOverlayTexture()
            : null;
        if (maskOverlay != null) {
            maskOverlay.gameObject.SetActive(maskTexture != null);
            maskOverlay.texture = maskTexture;
            maskOverlay.uvRect = sourceUvRect;
        }

        if (ResolveOverlayMode() == OverlayDisplayMode.None) {
            simulationDetectionOverlay.gameObject.SetActive(false);
            HideSimulationDetectionBoxes();
            return;
        }

        bool rawOnnxDetected = HasRawOnnxDetection();
        bool shouldShowBoxes = ResolveOverlayMode() == OverlayDisplayMode.Box
            && showRobotTexture
            && (stage == SimulationStage.Detection || rawOnnxDetected);
        bool shouldShow = shouldShowBoxes || maskTexture != null;
        simulationDetectionOverlay.gameObject.SetActive(shouldShow);
        if (!shouldShowBoxes) { HideSimulationDetectionBoxes(); return; }
        if (stage == SimulationStage.Detection && TryShowLastRobotStopDetectionBox(sourceUvRect)) return;
        if (TryShowRawOnnxDetectionBox(sourceUvRect)) return;
        if (stage == SimulationStage.Detection && TryShowPredictionDetectionBox(sourceUvRect)) return;
        if (stage != SimulationStage.Detection) { HideSimulationDetectionBoxes(); return; }

        RobotViewAnalysisResult analysis = simulationManager != null ? simulationManager.LatestRobotViewAnalysis : null;
        if (analysis == null || analysis.detections == null || analysis.detections.Count == 0) { HideSimulationDetectionBoxes(); return; }
        RobotViewLiquidDetection detection = SelectGroundTruthDetectionForDashboard(analysis);
        if (detection == null) { HideSimulationDetectionBoxes(); return; }
        if (DrawSimulationDetectionBox(0, ToRect(detection.normalizedRect), sourceUvRect, "DETECTED " + detection.label, detection.debugColor))
            HideSimulationDetectionBoxes(startIndex: 1);
        else
            HideSimulationDetectionBoxes();
    }

    bool TryShowLastRobotStopDetectionBox(Rect sourceUvRect)
    {
        if (simulationManager == null || !simulationManager.HasLastRobotStopDetection) return false;
        YoloDetectionResult detection = simulationManager.LastRobotStopDetection;
        Color color = detection.label != null && detection.label.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0
            ? new Color(0.2f, 0.85f, 1f, 1f) : new Color(1f, 0.78f, 0.1f, 1f);
        if (!DrawSimulationDetectionBox(0, detection.normalizedRect, sourceUvRect, "DETECTED " + detection.label, color)) return false;
        HideSimulationDetectionBoxes(startIndex: 1);
        return true;
    }

    bool TryShowPredictionDetectionBox(Rect sourceUvRect)
    {
        IReadOnlyList<YoloDetectionResult> predictions = simulationManager != null ? simulationManager.LatestPredictionResults : null;
        if (predictions == null || predictions.Count == 0) return false;
        int bestIndex = 0;
        float bestConfidence = predictions[0].confidence;
        for (int i = 1; i < predictions.Count; i++) {
            if (predictions[i].confidence > bestConfidence) { bestIndex = i; bestConfidence = predictions[i].confidence; }
        }
        YoloDetectionResult prediction = predictions[bestIndex];
        string label = "DETECTED " + prediction.label;
        if (prediction.confidence >= 0f) label += " " + Mathf.RoundToInt(prediction.confidence * 100f) + "%";
        if (!DrawSimulationDetectionBox(0, prediction.normalizedRect, sourceUvRect, label, new Color(0.1f, 0.85f, 1f, 1f))) return false;
        HideSimulationDetectionBoxes(startIndex: 1);
        return true;
    }

    bool TryShowRawOnnxDetectionBox(Rect sourceUvRect)
    {
        RobotViewSegmentationResult result = ResolveSegmentationResult();
        if (result == null || !result.HasLiquid) return false;
        Rect normalizedRect = result.normalizedBounds;
        if (normalizedRect.width <= 0f || normalizedRect.height <= 0f) return false;
        string label = "ONNX " + Mathf.RoundToInt(result.confidence * 100f) + "%";
        if (!DrawSimulationDetectionBox(0, normalizedRect, sourceUvRect, label, new Color(0.1f, 0.85f, 1f, 1f))) return false;
        HideSimulationDetectionBoxes(startIndex: 1);
        return true;
    }

    RobotViewLiquidDetection SelectGroundTruthDetectionForDashboard(RobotViewAnalysisResult analysis)
    {
        if (analysis == null || analysis.detections == null || analysis.detections.Count == 0) return null;
        if (robotMovement != null && robotMovement.LastLiquidDetectionInfo.sequence > 0) {
            string targetName = robotMovement.LastLiquidDetectionInfo.liquidObjectName;
            if (!string.IsNullOrEmpty(targetName)) {
                for (int i = 0; i < analysis.detections.Count; i++) {
                    if (analysis.detections[i] != null && NamesReferToSameObject(analysis.detections[i].objectName, targetName)) return analysis.detections[i];
                }
            }
            Vector3 targetPosition = robotMovement.LastLiquidDetectionInfo.worldPosition;
            int nearestIndex = -1;
            float nearestDistanceSq = float.MaxValue;
            for (int i = 0; i < analysis.detections.Count; i++) {
                if (analysis.detections[i] == null) continue;
                Vector3 delta = analysis.detections[i].worldPosition - targetPosition;
                float distanceSq = delta.x * delta.x + delta.z * delta.z;
                if (distanceSq < nearestDistanceSq) { nearestDistanceSq = distanceSq; nearestIndex = i; }
            }
            if (nearestIndex >= 0) return analysis.detections[nearestIndex];
        }
        return analysis.detections[0];
    }

    bool NamesReferToSameObject(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
        string na = a.Replace("(Clone)", "").Trim();
        string nb = b.Replace("(Clone)", "").Trim();
        return na == nb || na.Contains(nb) || nb.Contains(na);
    }

    bool DrawSimulationDetectionBox(int index, Rect normalizedRect, Rect sourceUvRect, string label, Color color)
    {
        if (!TryMapSourceRectToDisplayedRect(normalizedRect, sourceUvRect, out Rect displayedRect)) return false;
        GameObject boxObject = GetOrCreateSimulationDetectionBox(index);
        boxObject.SetActive(true);
        RectTransform rt = boxObject.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(displayedRect.xMin, displayedRect.yMin);
        rt.anchorMax = new Vector2(displayedRect.xMax, displayedRect.yMax);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        Image image = boxObject.GetComponent<Image>();
        if (image != null) image.color = Color.clear;
        SetDetectionBorderColor(boxObject.transform, color);
        Text text = boxObject.GetComponentInChildren<Text>(true);
        if (text != null) text.gameObject.SetActive(false);
        Transform labelBg = boxObject.transform.Find("LabelBg");
        if (labelBg != null) labelBg.gameObject.SetActive(false);
        return true;
    }

    bool TryMapSourceRectToDisplayedRect(Rect sourceRect, Rect sourceUvRect, out Rect displayedRect)
    {
        float uvWidth = Mathf.Max(0.0001f, sourceUvRect.width);
        float uvHeight = Mathf.Max(0.0001f, sourceUvRect.height);
        float xMin = (sourceRect.xMin - sourceUvRect.xMin) / uvWidth;
        float xMax = (sourceRect.xMax - sourceUvRect.xMin) / uvWidth;
        float yMin = (sourceRect.yMin - sourceUvRect.yMin) / uvHeight;
        float yMax = (sourceRect.yMax - sourceUvRect.yMin) / uvHeight;
        if (xMax <= 0f || xMin >= 1f || yMax <= 0f || yMin >= 1f) { displayedRect = Rect.zero; return false; }
        xMin = Mathf.Clamp01(xMin); xMax = Mathf.Clamp01(xMax);
        yMin = Mathf.Clamp01(yMin); yMax = Mathf.Clamp01(yMax);
        if (xMax - xMin < 0.01f || yMax - yMin < 0.01f) { displayedRect = Rect.zero; return false; }
        displayedRect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        return true;
    }

    GameObject GetOrCreateSimulationDetectionBox(int index)
    {
        while (simulationDetectionBoxes.Count <= index) {
            RectTransform box = CreateRect("DetectionBox_" + simulationDetectionBoxes.Count, simulationDetectionOverlay);
            Image image = box.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = false;
            CreateDetectionBorder(box, new Color(1f, 0.78f, 0.1f, 0.95f), 2f);

            RectTransform labelBg = CreateRect("LabelBg", box);
            labelBg.anchorMin = new Vector2(0f, 1f); labelBg.anchorMax = new Vector2(0f, 1f);
            labelBg.pivot = new Vector2(0f, 0f);
            labelBg.anchoredPosition = new Vector2(0f, 3f);
            labelBg.sizeDelta = new Vector2(142f, 20f);
            Image lbImg = labelBg.gameObject.AddComponent<Image>();
            lbImg.color = new Color(0f, 0f, 0f, 0.72f);
            labelBg.gameObject.SetActive(false);

            RectTransform labelRect = CreateRect("Label", labelBg);
            labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(6f, 0f); labelRect.offsetMax = new Vector2(-6f, 0f);
            Text labelText = labelRect.gameObject.AddComponent<Text>();
            labelText.font = _font;
            labelText.fontSize = 11;
            labelText.color = Color.white;
            labelText.alignment = TextAnchor.MiddleLeft;
            labelText.text = "DETECTED";
            labelText.raycastTarget = false;
            labelText.horizontalOverflow = HorizontalWrapMode.Overflow;

            simulationDetectionBoxes.Add(box.gameObject);
        }
        return simulationDetectionBoxes[index];
    }

    RawImage EnsureSimulationMaskOverlayImage()
    {
        if (simulationDetectionOverlay == null) {
            return null;
        }

        if (simulationMaskOverlayImage != null) {
            return simulationMaskOverlayImage;
        }

        Transform existing = simulationDetectionOverlay.Find("MaskOverlay");
        if (existing != null) {
            simulationMaskOverlayImage = existing.GetComponent<RawImage>();
            if (simulationMaskOverlayImage != null) {
                return simulationMaskOverlayImage;
            }
        }

        RectTransform overlayRect = CreateRect("MaskOverlay", simulationDetectionOverlay);
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;
        simulationMaskOverlayImage = overlayRect.gameObject.AddComponent<RawImage>();
        simulationMaskOverlayImage.raycastTarget = false;
        simulationMaskOverlayImage.color = new Color(1f, 1f, 1f, 0.82f);
        simulationMaskOverlayImage.gameObject.SetActive(false);
        return simulationMaskOverlayImage;
    }

    void CreateDetectionBorder(RectTransform parent, Color color, float thickness)
    {
        CreateDetectionBorderLine(parent, "BorderTop", color, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero);
        CreateDetectionBorderLine(parent, "BorderBottom", color, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness));
        CreateDetectionBorderLine(parent, "BorderLeft", color, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f));
        CreateDetectionBorderLine(parent, "BorderRight", color, new Vector2(1f, 0f), Vector2.one, new Vector2(-thickness, 0f), Vector2.zero);
    }

    void CreateDetectionBorderLine(RectTransform parent, string objectName, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform line = CreateRect(objectName, parent);
        line.anchorMin = anchorMin; line.anchorMax = anchorMax;
        line.offsetMin = offsetMin; line.offsetMax = offsetMax;
        Image img = line.gameObject.AddComponent<Image>();
        img.color = color;
    }

    void SetDetectionBorderColor(Transform boxTransform, Color color)
    {
        color.a = 0.95f;
        SetDetectionBorderLineColor(boxTransform, "BorderTop", color);
        SetDetectionBorderLineColor(boxTransform, "BorderBottom", color);
        SetDetectionBorderLineColor(boxTransform, "BorderLeft", color);
        SetDetectionBorderLineColor(boxTransform, "BorderRight", color);
    }

    void SetDetectionBorderLineColor(Transform boxTransform, string lineName, Color color)
    {
        Transform line = boxTransform != null ? boxTransform.Find(lineName) : null;
        Image image = line != null ? line.GetComponent<Image>() : null;
        if (image != null) image.color = color;
    }

    void HideSimulationDetectionBoxes(int startIndex = 0)
    {
        for (int i = startIndex; i < simulationDetectionBoxes.Count; i++) {
            if (simulationDetectionBoxes[i] != null) simulationDetectionBoxes[i].SetActive(false);
        }
    }

    Texture ResolveMaskOverlayTexture()
    {
        RobotViewSegmentationResult segmentation = ResolveSegmentationResult();
        if (segmentation != null && segmentation.maskTexture != null) {
            return segmentation.maskTexture;
        }

        RobotViewAnalysisResult analysis = simulationManager != null ? simulationManager.LatestRobotViewAnalysis : null;
        return analysis != null ? analysis.maskTexture : null;
    }

    // ── UI helpers (refresh, not build) ───────────────────────────────
    void RefreshChips(List<Image> chips, int activeIndex)
    {
        if (chips == null) return;
        for (int i = 0; i < chips.Count; i++) {
            Image chip = chips[i];
            if (chip == null) continue;

            bool active = i == activeIndex;
            chip.color = active ? Active : Surface;
            Text text = chip.GetComponentInChildren<Text>(true);
            if (text != null) text.color = active ? Color.white : TextSecondary;
        }
    }

    void RefreshViewButtons()
    {
        RefreshSmallButton(topViewButton, viewMode == SimulationViewMode.TopView);
        RefreshSmallButton(sceneViewButton, viewMode == SimulationViewMode.Scene3D);
        RefreshSmallButton(robotViewButton, viewMode == SimulationViewMode.RobotCamera);
    }

    void RefreshSmallButton(Button button, bool active)
    {
        if (button == null) return;
        Image image = button.GetComponent<Image>();
        if (image != null) image.color = active ? Chrome : Surface;
        Text text = button.GetComponentInChildren<Text>(true);
        if (text != null) text.color = active ? TextPrimary : TextSecondary;
    }

    void RefreshDisabledChips(List<Image> chips)
    {
        if (chips == null) return;
        for (int i = 0; i < chips.Count; i++) {
            Image chip = chips[i];
            if (chip == null) continue;
            chip.color = Chrome;
            Text text = chip.GetComponentInChildren<Text>(true);
            if (text != null) text.color = TextSecondary;
        }
    }

    void RefreshSimulationActionButton(SimulationStage stage)
    {
        if (simulationActionButtonText != null)
            simulationActionButtonText.text = stage == SimulationStage.Detection ? "계속 탐색" : Mathf.Approximately(Time.timeScale, 0f) ? "재개" : "일시정지";
        if (simulationActionButton != null) {
            Image image = simulationActionButton.GetComponent<Image>();
            if (image != null) image.color = stage == SimulationStage.Detection ? WarnBg : Surface;
        }
    }

    void SetMetricText(Text text, string value)
    {
        if (text != null) text.text = string.IsNullOrEmpty(value) ? "-" : value;
    }

    void SetMetricCardLabel(Text valueText, string label)
    {
        if (valueText == null || valueText.transform == null || valueText.transform.parent == null) return;
        Transform labelTransform = valueText.transform.parent.Find("MetricLabel");
        Text labelText = labelTransform != null ? labelTransform.GetComponent<Text>() : null;
        if (labelText != null) labelText.text = label;
    }

    void SetPanelTitle(Text rowValueText, string title)
    {
        if (rowValueText == null || rowValueText.transform == null || rowValueText.transform.parent == null) return;
        Transform titleTransform = rowValueText.transform.parent.Find("PanelTitle");
        Text titleText = titleTransform != null ? titleTransform.GetComponent<Text>() : null;
        if (titleText != null) titleText.text = title;
    }

    void SetInfoRowLabel(Text rowValueText, string label)
    {
        if (rowValueText == null || rowValueText.transform == null || rowValueText.transform.parent == null) return;
        RectTransform valueRect = rowValueText.rectTransform;
        Text[] siblings = rowValueText.transform.parent.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < siblings.Length; i++) {
            Text candidate = siblings[i];
            if (candidate == null || candidate == rowValueText || candidate.name == "PanelTitle") continue;
            RectTransform candidateRect = candidate.rectTransform;
            if (candidateRect != null && Mathf.Abs(candidateRect.offsetMax.y - valueRect.offsetMax.y) < 0.5f) { candidate.text = label; return; }
        }
    }

    void SetPageTexts(string tag, string title, string windowTitle)
    {
        if (sectionTagText != null) sectionTagText.text = tag;
        if (sectionTitleText != null) sectionTitleText.text = title;
        if (windowTitleText != null) windowTitleText.text = windowTitle;
    }

    // ── Minimal runtime-only helpers (for detection boxes) ────────────
    RectTransform CreateRect(string objectName, Transform parent)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    // ── String helpers ─────────────────────────────────────────────────
    string StageLabel(SimulationStage stage)
    {
        switch (stage) {
            case SimulationStage.Detection: return "탐지됨";
            case SimulationStage.Paused:    return "일시정지 됨";
            case SimulationStage.Complete:  return "순회 완료";
            default:                        return "탐색 중";
        }
    }

    Color StageTextColor(SimulationStage stage) =>
        stage == SimulationStage.Detection ? Warn : stage == SimulationStage.Paused ? TextSecondary : stage == SimulationStage.Complete ? Info : Ok;

    Color StageBgColor(SimulationStage stage) =>
        stage == SimulationStage.Detection ? WarnBg : stage == SimulationStage.Paused ? Chrome : stage == SimulationStage.Complete ? InfoBg : OkBg;

    string ViewModeLabel(SimulationViewMode mode)
    {
        switch (mode) {
            case SimulationViewMode.TopView: return "탑뷰";
            case SimulationViewMode.Scene3D: return "3인칭";
            default:                         return "로봇 카메라";
        }
    }

    string FormatElapsed(float seconds)
    {
        seconds = Mathf.Max(0f, seconds);
        return Mathf.FloorToInt(seconds / 60f) + "m " + Mathf.FloorToInt(seconds % 60f).ToString("00") + "s";
    }

    static string CsvEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) {
            return "\"\"";
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

#if UNITY_EDITOR
    static string ResolveModelPickerDirectory(RobotViewSegmentationSentisConfig activeConfig)
    {
        string assetPath = activeConfig != null && activeConfig.modelAsset != null
            ? UnityEditor.AssetDatabase.GetAssetPath(activeConfig.modelAsset)
            : "Assets";
        if (string.IsNullOrWhiteSpace(assetPath)) {
            assetPath = "Assets";
        }

        if (Directory.Exists(assetPath)) {
            return Path.GetFullPath(assetPath);
        }

        string folder = Path.GetDirectoryName(assetPath);
        return string.IsNullOrWhiteSpace(folder) ? Path.GetFullPath("Assets") : Path.GetFullPath(folder);
    }

    static bool TryConvertAbsolutePathToAssetPath(string absolutePath, out string assetPath)
    {
        assetPath = null;
        if (string.IsNullOrWhiteSpace(absolutePath)) {
            return false;
        }

        string fullPath = Path.GetFullPath(absolutePath).Replace('\\', '/');
        string assetsRoot = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
        if (!fullPath.StartsWith(assetsRoot, System.StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        assetPath = "Assets" + fullPath.Substring(assetsRoot.Length);
        return true;
    }
#endif

    static Rect ToRect(SerializableRect rect) => new Rect(rect.x, rect.y, rect.width, rect.height);
}
