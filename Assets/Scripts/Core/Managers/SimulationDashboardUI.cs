using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class SimulationDashboardUI : MonoBehaviour
{
    enum DashboardPage { Setup, Simulation, Result }
    enum SimulationViewMode { TopView, Scene3D, RobotCamera }
    enum SimulationStage { Exploring, Detection, Paused, Complete }

    [Header("Bootstrap")]
    public bool autoBindSceneReferences = true;
    public bool visibleOnStart = true;
    public bool startOnSetupPage = true;
    public bool disableLegacyPresentationWireframeUi = true;

    [Header("Shortcuts")]
    public KeyCode toggleOverlayKey = KeyCode.F10;
    public KeyCode setupPageKey = KeyCode.Alpha1;
    public KeyCode simulationPageKey = KeyCode.Alpha2;
    public KeyCode resultPageKey = KeyCode.Alpha3;
    public KeyCode cycleViewKey = KeyCode.F4;
    public KeyCode startSimulationKey = KeyCode.Return;
    public KeyCode continueAfterDetectionKey = KeyCode.Space;

    [Header("Scene References")]
    public SimulationManager simulationManager;
    public BasicRobotNavMovement robotMovement;
    public ExplorationCoverageTracker coverageTracker;
    public LightingManager lightingManager;
    public LiquidRandomizer liquidRandomizer;
    public FurnitureRandomizer furnitureRandomizer;
    public FloorRandomizer floorRandomizer;
    public RobotDownCameraController robotDownCamera;
    public RobotViewSegmentationSentisDetector segmentationDetector;

    [Header("Setup Defaults")]
    public string environmentLabel = "맵 A (거실형)";
    public string floorSurfaceLabel = "타일";
    public string[] floorLabels = { "랜덤", "실내 타일", "라미네이트", "목재 플랭크", "기본 바닥" };
    public string[] liquidLabels = { "랜덤", "우유", "꿀", "물" };
    [Range(0, 4)] public int selectedFloorIndex;
    [Range(0, 3)] public int selectedLiquidIndex;
    [Range(1, 20)] public int configuredLiquidCount = 3;
    [Range(0, 20)] public int configuredFurnitureCount = 8;
    [Range(0f, 1f)] public float lightIntensity01 = 0.42f;
    public Vector2 lightIntensityRange = new Vector2(0f, 3.2f);
    public Vector2 ambientIntensityRange = new Vector2(0f, 1.35f);
    public Vector2 reflectionIntensityRange = new Vector2(0f, 0.75f);
    public Color darkAmbientColor = new Color(0.003f, 0.004f, 0.006f, 1f);
    public Color brightAmbientColor = Color.white;
    [Range(0f, 1f)] public float nightModeLightMultiplier = 0.18f;
    [Range(0f, 1f)] public float nightModeAmbientMultiplier = 0.06f;
    [Range(0f, 1f)] public float nightModeReflectionMultiplier = 0.05f;
    public Vector2 liquidExposureRange = new Vector2(0.32f, 1f);
    [Range(0f, 1f)] public float nightModeLiquidExposureMultiplier = 0.18f;
    public LightingTemperatureMode lightingTemperatureMode = LightingTemperatureMode.Random;
    [Range(0, 4)] public int selectedSimulationSpeedIndex;
    public bool randomLiquidPlacement = true;
    public bool randomLiquidShape = true;
    public bool nightModeEnabled;
    public bool requireManualContinueAfterDetection = true;
    public bool stopRobotWhenOnnxDetectsLiquid = false;
    public bool pauseSimulationWhenOpeningResult = true;

    [Header("Preview Layout")]
    [Range(0f, 0.2f)] public float robotCameraPreviewBottomCrop = 0f;

    [Header("Result Fallback Values")]
    public float fallbackMiou = 0.82f;
    public float fallbackPrecision = 0.87f;
    public float fallbackRecall = 0.79f;
    public float fallbackF1 = 0.83f;
    public float fallbackFps = 24f;

    static readonly Color Bg = new Color(0.972f, 0.968f, 0.956f, 1f);
    static readonly Color Surface = Color.white;
    static readonly Color Chrome = new Color(0.942f, 0.936f, 0.910f, 1f);
    static readonly Color Panel = new Color(0.965f, 0.962f, 0.940f, 1f);
    static readonly Color Border = new Color(0f, 0f, 0f, 0.18f);
    static readonly Color StrongBorder = new Color(0.05f, 0.05f, 0.05f, 1f);
    static readonly Color TextPrimary = new Color(0.08f, 0.08f, 0.08f, 1f);
    static readonly Color TextSecondary = new Color(0.36f, 0.36f, 0.36f, 1f);
    static readonly Color TextTertiary = new Color(0.62f, 0.62f, 0.62f, 1f);
    static readonly Color Active = new Color(0.06f, 0.06f, 0.06f, 1f);
    static readonly Color Ok = new Color(0.23f, 0.43f, 0.07f, 1f);
    static readonly Color OkBg = new Color(0.918f, 0.957f, 0.870f, 1f);
    static readonly Color Warn = new Color(0.52f, 0.31f, 0.04f, 1f);
    static readonly Color WarnBg = new Color(0.980f, 0.930f, 0.840f, 1f);
    static readonly Color Info = new Color(0.09f, 0.37f, 0.64f, 1f);
    static readonly Color InfoBg = new Color(0.900f, 0.945f, 0.985f, 1f);

    DashboardPage page;
    SimulationViewMode viewMode = SimulationViewMode.RobotCamera;
    SimulationStage previousStage = SimulationStage.Exploring;
    bool isVisible;
    bool runStarted;
    float runStartedAt;
    bool hasResultSnapshot;
    DashboardResultSnapshot resultSnapshot;
    BasicRobotNavMovement subscribedRobotMovement;
    int lastLoggedDetectionEventCount;

    Font font;
    GameObject canvasRoot;
    RectTransform appRoot;
    RectTransform screenFrame;
    RectTransform screenBody;
    Text sectionTagText;
    Text sectionTitleText;
    Text windowTitleText;

    GameObject setupRoot;
    GameObject simulationRoot;
    GameObject resultRoot;

    Text modelFileText;
    Text inputResolutionText;
    Text onnxSetupStatusText;
    Text lightIntensityText;
    Text liquidCountText;
    Text furnitureCountText;
    Text nightModeButtonText;
    readonly List<Image> temperatureChips = new List<Image>();
    readonly List<Image> floorChips = new List<Image>();
    readonly List<Image> liquidChips = new List<Image>();
    readonly List<Image> placementChips = new List<Image>();
    readonly List<Image> shapeChips = new List<Image>();
    readonly List<Image> speedChips = new List<Image>();
    readonly float[] simulationSpeedOptions = { 1f, 2f, 4f, 8f, 16f };

    RawImage simulationViewportImage;
    RectTransform simulationDetectionOverlay;
    Text simulationCenterTitle;
    Text simulationCenterSub;
    Text simulationStateText;
    Image simulationStateBg;
    Text mapValueText;
    Text lightValueText;
    Text furnitureValueText;
    Text liquidValueText;
    Text floorValueText;
    Text onnxValueText;
    Text progressText;
    Image progressFill;
    Button topViewButton;
    Button sceneViewButton;
    Button robotViewButton;
    Button simulationActionButton;
    Text simulationActionButtonText;
    readonly List<Text> logRows = new List<Text>();
    readonly List<string> eventLog = new List<string>();
    readonly List<GameObject> simulationDetectionBoxes = new List<GameObject>();

    Text conditionText;
    Text miouText;
    Text precisionText;
    Text recallText;
    Text f1Text;
    Text fpsText;
    Text resultCoverageText;
    Text successText;
    Text missedText;
    Text falsePositiveText;
    Text elapsedText;
    Text captureText;
    Text seedText;

    GameObject[] cachedLiquidPrefabs;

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
        public string onnxStatus;
        public string floorLabel;
        public string lightingLabel;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!Application.isPlaying) {
            return;
        }

        if (FindAnyObjectByType<SimulationDashboardUI>() != null) {
            return;
        }

        SimulationManager manager = FindAnyObjectByType<SimulationManager>();
        if (manager != null) {
            manager.gameObject.AddComponent<SimulationDashboardUI>();
        }
    }

    void Awake()
    {
        if (autoBindSceneReferences) {
            BindReferences();
        }

        if (disableLegacyPresentationWireframeUi) {
            DisableLegacyWireframeUi();
        }
    }

    void Start()
    {
        EnsureEventSystem();
        page = startOnSetupPage ? DashboardPage.Setup : DashboardPage.Simulation;
        BuildUi();
        SetVisible(visibleOnStart);
        AddLog("대시보드 준비 완료");
        RefreshAll();
    }

    void OnDestroy()
    {
        UnbindRobotMovementEvents();
    }

    void Update()
    {
        if (Input.GetKeyDown(toggleOverlayKey)) {
            SetVisible(!isVisible);
        }

        if (!isVisible) {
            return;
        }

        if (Input.GetKeyDown(setupPageKey)) SetPage(DashboardPage.Setup);
        if (Input.GetKeyDown(simulationPageKey)) SetPage(DashboardPage.Simulation);
        if (Input.GetKeyDown(resultPageKey)) SetPage(DashboardPage.Result);
        if (Input.GetKeyDown(cycleViewKey)) CycleViewMode();
        if (Input.GetKeyDown(startSimulationKey) && page == DashboardPage.Setup) StartConfiguredSimulation();
        if (Input.GetKeyDown(continueAfterDetectionKey) && page == DashboardPage.Simulation && ResolveStage() == SimulationStage.Detection) ContinueAfterDetection();

        TrackStageLog();
        RefreshAll();
    }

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
        }

        if (coverageTracker == null && robotMovement != null) {
            coverageTracker = robotMovement.coverageTracker != null
                ? robotMovement.coverageTracker
                : robotMovement.GetComponent<ExplorationCoverageTracker>();
        }

        if (cachedLiquidPrefabs == null && liquidRandomizer != null) {
            cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;
        }

        BindRobotMovementEvents();
    }

    void BindRobotMovementEvents()
    {
        if (subscribedRobotMovement == robotMovement) {
            return;
        }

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
        if (simulationManager != null) {
            simulationManager.RefreshRobotViewAnalysisNow();
        }

        AddLog(info.ToLogString());
    }

    void DisableLegacyWireframeUi()
    {
        PresentationWireframeUI.runtimeBootstrapEnabled = false;
        PresentationWireframeUI[] legacyComponents = FindObjectsByType<PresentationWireframeUI>(FindObjectsInactive.Include);
        for (int i = 0; i < legacyComponents.Length; i++) {
            if (legacyComponents[i] != null) {
                legacyComponents[i].enabled = false;
            }
        }

        GameObject legacyCanvas = GameObject.Find("PresentationWireframeUI");
        if (legacyCanvas != null) {
            legacyCanvas.SetActive(false);
        }
    }

    void BuildUi()
    {
        if (canvasRoot != null) {
            return;
        }

        EnsureEventSystem();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        canvasRoot = new GameObject("SimulationDashboardUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        DontDestroyOnLoad(canvasRoot);

        Canvas canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1450;

        CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1000f, 700f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform bg = CreateRect("Background", canvasRoot.transform);
        Stretch(bg);
        AddImage(bg.gameObject, Bg);

        appRoot = CreateRect("AppRoot", canvasRoot.transform);
        appRoot.anchorMin = appRoot.anchorMax = appRoot.pivot = new Vector2(0.5f, 0.5f);
        appRoot.sizeDelta = new Vector2(860f, 620f);
        appRoot.anchoredPosition = Vector2.zero;

        sectionTagText = CreateText("SectionTag", appRoot, "W-01", 10, TextTertiary, TextAnchor.UpperLeft, new Vector2(0f, -4f), new Vector2(160f, -24f));
        sectionTitleText = CreateText("SectionTitle", appRoot, "Setup - 시뮬레이션 설정", 15, TextPrimary, TextAnchor.UpperLeft, new Vector2(0f, -28f), new Vector2(560f, -52f));

        RectTransform screen = CreateRect("Screen", appRoot);
        screenFrame = screen;
        screen.anchorMin = new Vector2(0f, 0f);
        screen.anchorMax = new Vector2(1f, 1f);
        screen.offsetMin = new Vector2(0f, 56f);
        screen.offsetMax = new Vector2(0f, -64f);
        AddImage(screen.gameObject, Surface);
        AddOutline(screen.gameObject, StrongBorder, new Vector2(1.4f, -1.4f));

        RectTransform chrome = CreateRect("WindowBar", screen);
        chrome.anchorMin = new Vector2(0f, 1f);
        chrome.anchorMax = new Vector2(1f, 1f);
        chrome.pivot = new Vector2(0.5f, 1f);
        chrome.sizeDelta = new Vector2(0f, 32f);
        AddImage(chrome.gameObject, Chrome);
        AddBottomLine(chrome, Border);

        for (int i = 0; i < 3; i++) {
            RectTransform dot = CreateRect("Dot" + i, chrome);
            dot.anchorMin = dot.anchorMax = new Vector2(0f, 0.5f);
            dot.pivot = new Vector2(0.5f, 0.5f);
            dot.sizeDelta = new Vector2(8f, 8f);
            dot.anchoredPosition = new Vector2(18f + i * 14f, 0f);
            AddImage(dot.gameObject, new Color(0f, 0f, 0f, 0.22f));
        }

        windowTitleText = CreateText("WindowTitle", chrome, "Setup", 11, TextSecondary, TextAnchor.MiddleLeft, new Vector2(62f, -4f), new Vector2(-12f, -28f));

        screenBody = CreateRect("ScreenBody", screen);
        screenBody.anchorMin = Vector2.zero;
        screenBody.anchorMax = Vector2.one;
        screenBody.offsetMin = new Vector2(14f, 14f);
        screenBody.offsetMax = new Vector2(-14f, -46f);

        BuildSetupPage();
        BuildSimulationPage();
        BuildResultPage();
    }

    void BuildSetupPage()
    {
        setupRoot = CreateRect("SetupPage", screenBody).gameObject;
        Stretch(setupRoot.GetComponent<RectTransform>());
        RectTransform root = setupRoot.GetComponent<RectTransform>();

        RectTransform modelPanel = CreatePanel(root, "모델 설정", new Vector2(0f, 0.18f), new Vector2(0.2f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform environmentPanel = CreatePanel(root, "환경 조건", new Vector2(0.215f, 0.18f), new Vector2(0.735f, 1f), new Vector2(8f, 0f), new Vector2(-8f, 0f));
        RectTransform liquidPanel = CreatePanel(root, "액체 조건", new Vector2(0.75f, 0.18f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);

        float y = 42f;
        Button uploadButton = CreateOutlineButton(modelPanel, "+ ONNX 파일", y, 28f);
        uploadButton.interactable = false;
        y += 48f;
        CreateLabel(modelPanel, "파일명", y);
        y += 18f;
        modelFileText = CreateField(modelPanel, "-", y);
        y += 46f;
        CreateLabel(modelPanel, "입력 해상도", y);
        y += 18f;
        inputResolutionText = CreateField(modelPanel, "512 x 512", y);
        y += 46f;
        CreateLabel(modelPanel, "ONNX Status", y);
        y += 18f;
        onnxSetupStatusText = CreateField(modelPanel, "-", y);

        y = 42f;
        CreateLabel(environmentPanel, "맵", y);
        y += 18f;
        CreateField(environmentPanel, environmentLabel, y, 30f);
        y += 48f;
        CreateLabel(environmentPanel, "조명 밝기", y);
        y += 20f;
        CreateSlider(environmentPanel, y, lightIntensity01, out lightIntensityText, HandleLightIntensityChanged);
        y += 40f;
        CreateLabel(environmentPanel, "색온도", y);
        y += 22f;
        CreateChipRow(environmentPanel, new[] { "랜덤", "주황", "흰색", "파랑" }, y, temperatureChips, i => {
            lightingTemperatureMode = (LightingTemperatureMode)i;
            ApplyLightOverride(true);
        }, 54f);
        y += 38f;
        CreateLabel(environmentPanel, "야간 모드", y);
        Button nightButton = CreateSmallButton(environmentPanel, "OFF", new Vector2(12f, -y - 24f), true, 62f);
        nightModeButtonText = nightButton.GetComponentInChildren<Text>(true);
        nightButton.onClick.AddListener(() => {
            nightModeEnabled = !nightModeEnabled;
            ApplyLightOverride(false);
        });
        y += 54f;
        CreateLabel(environmentPanel, "바닥 재질", y);
        y += 22f;
        CreateChipRow(environmentPanel, floorLabels, y, floorChips, i => {
            selectedFloorIndex = i;
            floorSurfaceLabel = ResolveSelectedFloorLabel();
            ApplyConfiguredFloor();
        }, 82f);
        y += 46f;
        CreateLabel(environmentPanel, "가구 수 (0-20)", y);
        y += 20f;
        CreateSlider(environmentPanel, y, Mathf.InverseLerp(0f, 20f, configuredFurnitureCount), out furnitureCountText, v => {
            configuredFurnitureCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(0f, 20f, v)), 0, 20);
        });

        y = 42f;
        CreateLabel(liquidPanel, "종류", y);
        y += 22f;
        CreateChipRow(liquidPanel, liquidLabels, y, liquidChips, i => selectedLiquidIndex = i, 52f);
        y += 66f;
        CreateLabel(liquidPanel, "개수 (1-20)", y);
        y += 20f;
        CreateSlider(liquidPanel, y, Mathf.InverseLerp(1f, 20f, configuredLiquidCount), out liquidCountText, v => {
            configuredLiquidCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 20f, v)), 1, 20);
        });
        y += 42f;
        CreateLabel(liquidPanel, "배치 방식", y);
        y += 22f;
        CreateChipRow(liquidPanel, new[] { "고정", "랜덤" }, y, placementChips, i => randomLiquidPlacement = i == 1);
        y += 36f;
        CreateLabel(liquidPanel, "액체 형상", y);
        y += 22f;
        CreateChipRow(liquidPanel, new[] { "랜덤", "고정 A" }, y, shapeChips, i => randomLiquidShape = i == 0);

        RectTransform footer = CreateFooter(root);
        Button startButton = CreatePrimaryButton(footer, "시뮬레이션 시작", new Vector2(-14f, 0f), 150f);
        startButton.onClick.AddListener(StartConfiguredSimulation);
    }

    void BuildSimulationPage()
    {
        simulationRoot = CreateRect("SimulationPage", screenBody).gameObject;
        Stretch(simulationRoot.GetComponent<RectTransform>());
        RectTransform root = simulationRoot.GetComponent<RectTransform>();

        RectTransform scene = CreateRect("ScenePanel", root);
        scene.anchorMin = new Vector2(0f, 0.18f);
        scene.anchorMax = new Vector2(0.74f, 1f);
        scene.offsetMin = Vector2.zero;
        scene.offsetMax = new Vector2(-10f, 0f);
        AddImage(scene.gameObject, Panel);
        AddOutline(scene.gameObject, Border);

        RectTransform toolbar = CreateRect("Toolbar", scene);
        toolbar.anchorMin = new Vector2(0f, 1f);
        toolbar.anchorMax = new Vector2(1f, 1f);
        toolbar.pivot = new Vector2(0.5f, 1f);
        toolbar.sizeDelta = new Vector2(0f, 36f);
        AddImage(toolbar.gameObject, Surface);
        AddBottomLine(toolbar, Border);

        topViewButton = CreateSmallButton(toolbar, "탑뷰", new Vector2(12f, -7f), true, 58f);
        sceneViewButton = CreateSmallButton(toolbar, "3인칭", new Vector2(78f, -7f), true, 64f);
        robotViewButton = CreateSmallButton(toolbar, "로봇 카메라", new Vector2(150f, -7f), true, 102f);
        topViewButton.onClick.AddListener(() => SetViewMode(SimulationViewMode.TopView));
        sceneViewButton.onClick.AddListener(() => SetViewMode(SimulationViewMode.Scene3D));
        robotViewButton.onClick.AddListener(() => SetViewMode(SimulationViewMode.RobotCamera));

        RectTransform viewport = CreateRect("Viewport", scene);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(14f, 58f);
        viewport.offsetMax = new Vector2(-14f, -14f);
        AddImage(viewport.gameObject, Chrome);
        AddOutline(viewport.gameObject, Border);

        simulationViewportImage = CreateRect("RobotCameraTexture", viewport).gameObject.AddComponent<RawImage>();
        Stretch(simulationViewportImage.rectTransform);
        simulationViewportImage.raycastTarget = false;
        simulationViewportImage.color = Color.white;

        simulationDetectionOverlay = CreateRect("DetectionOverlay", viewport);
        Stretch(simulationDetectionOverlay);
        simulationDetectionOverlay.gameObject.SetActive(false);

        RectTransform statePill = CreateRect("StatePill", scene);
        statePill.anchorMin = statePill.anchorMax = new Vector2(0.5f, 0f);
        statePill.pivot = new Vector2(0.5f, 0.5f);
        statePill.sizeDelta = new Vector2(132f, 26f);
        statePill.anchoredPosition = new Vector2(0f, 28f);
        simulationStateBg = AddImage(statePill.gameObject, OkBg);
        simulationStateText = CreateText("StateText", statePill, "탐색 중", 12, Ok, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(simulationStateText.rectTransform);

        simulationCenterTitle = CreateText("CenterTitle", viewport, "로봇 카메라", 12, TextTertiary, TextAnchor.MiddleCenter, new Vector2(0f, -16f), new Vector2(0f, -42f));
        simulationCenterSub = CreateText("CenterSub", viewport, "RenderTexture 연결 대기", 10, TextTertiary, TextAnchor.MiddleCenter, new Vector2(0f, -42f), new Vector2(0f, -66f));
        simulationCenterTitle.gameObject.SetActive(false);
        simulationCenterSub.gameObject.SetActive(false);

        RectTransform side = CreateRect("Side", root);
        side.anchorMin = new Vector2(0.74f, 0.18f);
        side.anchorMax = new Vector2(1f, 1f);
        side.offsetMin = new Vector2(10f, 0f);
        side.offsetMax = Vector2.zero;

        RectTransform condition = CreatePanel(side, "현재 조건", new Vector2(0f, 0.52f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        mapValueText = CreateInfoRow(condition, 0, "맵", "");
        lightValueText = CreateInfoRow(condition, 1, "조명", "");
        furnitureValueText = CreateInfoRow(condition, 2, "가구", "");
        liquidValueText = CreateInfoRow(condition, 3, "액체", "");
        floorValueText = CreateInfoRow(condition, 4, "바닥", "");
        onnxValueText = CreateInfoRow(condition, 5, "ONNX", "");

        RectTransform logs = CreatePanel(side, "탐지 로그", new Vector2(0f, 0f), new Vector2(1f, 0.48f), Vector2.zero, Vector2.zero);
        for (int i = 0; i < 5; i++) {
            logRows.Add(CreateText("LogRow" + i, logs, "", 10, TextSecondary, TextAnchor.UpperLeft, new Vector2(12f, -40f - i * 24f), new Vector2(-10f, -60f - i * 24f)));
        }

        RectTransform footer = CreateFooter(root);
        CreateText("SpeedLabel", footer, "배속", 10, TextTertiary, TextAnchor.MiddleLeft, new Vector2(14f, -9f), new Vector2(48f, -31f));
        CreateSpeedControls(footer);
        CreateText("ProgressLabel", footer, "순회율", 10, TextTertiary, TextAnchor.MiddleLeft, new Vector2(264f, -9f), new Vector2(318f, -31f));

        RectTransform progress = CreateRect("Progress", footer);
        progress.anchorMin = new Vector2(0f, 0.5f);
        progress.anchorMax = new Vector2(1f, 0.5f);
        progress.offsetMin = new Vector2(320f, -2f);
        progress.offsetMax = new Vector2(-202f, 2f);
        AddImage(progress.gameObject, Chrome);

        progressFill = AddImage(CreateRect("ProgressFill", progress).gameObject, Active);
        progressFill.rectTransform.anchorMin = Vector2.zero;
        progressFill.rectTransform.anchorMax = new Vector2(0f, 1f);
        progressFill.rectTransform.offsetMin = Vector2.zero;
        progressFill.rectTransform.offsetMax = Vector2.zero;

        progressText = CreateText("ProgressText", footer, "0%", 10, TextSecondary, TextAnchor.MiddleRight, new Vector2(-194f, -9f), new Vector2(-150f, -31f));
        Button pauseButton = CreateSmallButton(footer, "일시정지", new Vector2(-142f, -9f), false, 76f);
        Button stopButton = CreateSmallButton(footer, "결과", new Vector2(-58f, -9f), false, 58f);
        simulationActionButton = pauseButton;
        simulationActionButtonText = pauseButton.GetComponentInChildren<Text>(true);
        pauseButton.onClick.AddListener(HandleSimulationAction);
        stopButton.onClick.AddListener(() => SetPage(DashboardPage.Result));
    }

    void BuildResultPage()
    {
        resultRoot = CreateRect("ResultPage", screenBody).gameObject;
        Stretch(resultRoot.GetComponent<RectTransform>());
        RectTransform root = resultRoot.GetComponent<RectTransform>();

        RectTransform conditionBar = CreateRect("ConditionBar", root);
        conditionBar.anchorMin = new Vector2(0f, 1f);
        conditionBar.anchorMax = new Vector2(1f, 1f);
        conditionBar.pivot = new Vector2(0.5f, 1f);
        conditionBar.sizeDelta = new Vector2(0f, 32f);
        conditionBar.anchoredPosition = new Vector2(0f, -4f);
        AddImage(conditionBar.gameObject, Chrome);
        conditionText = CreateText("ConditionText", conditionBar, "", 10, TextSecondary, TextAnchor.MiddleLeft, new Vector2(10f, -4f), new Vector2(-10f, -28f));

        RectTransform grid = CreateRect("MetricGrid", root);
        grid.anchorMin = new Vector2(0f, 1f);
        grid.anchorMax = new Vector2(1f, 1f);
        grid.pivot = new Vector2(0.5f, 1f);
        grid.sizeDelta = new Vector2(0f, 134f);
        grid.anchoredPosition = new Vector2(0f, -46f);

        miouText = CreateMetric(grid, 0, 0, "mIoU");
        precisionText = CreateMetric(grid, 1, 0, "Precision");
        recallText = CreateMetric(grid, 2, 0, "Recall");
        f1Text = CreateMetric(grid, 0, 1, "F1-Score");
        fpsText = CreateMetric(grid, 1, 1, "FPS");
        resultCoverageText = CreateMetric(grid, 2, 1, "순회율");

        RectTransform stats = CreatePanel(root, "탐지 통계", new Vector2(0f, 0.24f), new Vector2(0.49f, 0.50f), Vector2.zero, new Vector2(-6f, 0f));
        successText = CreateInfoRow(stats, 0, "성공", "");
        missedText = CreateInfoRow(stats, 1, "미탐지", "");
        falsePositiveText = CreateInfoRow(stats, 2, "오탐지", "");

        RectTransform info = CreatePanel(root, "실험 정보", new Vector2(0.51f, 0.24f), new Vector2(1f, 0.50f), new Vector2(6f, 0f), Vector2.zero);
        elapsedText = CreateInfoRow(info, 0, "소요 시간", "");
        captureText = CreateInfoRow(info, 1, "총 캡처", "");
        seedText = CreateInfoRow(info, 2, "환경 시드", "");

        RectTransform footer = CreateFooter(root);
        CreateSmallButton(footer, "CSV 저장", new Vector2(-194f, -9f), false, 78f);
        CreateSmallButton(footer, "로그 저장", new Vector2(-108f, -9f), false, 78f);
        Button rerun = CreatePrimaryButton(footer, "다시 실행", new Vector2(-14f, -9f), 88f);
        rerun.onClick.AddListener(() => SetPage(DashboardPage.Setup));
    }

    void RefreshAll()
    {
        if (canvasRoot == null) {
            return;
        }

        BindReferences();
        RefreshSetup();
        RefreshSimulation();
        RefreshResult();
        RefreshPageVisibility();
    }

    void RefreshSetup()
    {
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
        if (lightIntensityText != null) lightIntensityText.text = Mathf.RoundToInt(lightIntensity01 * 100f).ToString() + "%";
        if (liquidCountText != null) liquidCountText.text = configuredLiquidCount.ToString();
        if (furnitureCountText != null) furnitureCountText.text = configuredFurnitureCount.ToString();
        if (nightModeButtonText != null) nightModeButtonText.text = nightModeEnabled ? "ON" : "OFF";

        RefreshChips(temperatureChips, (int)lightingTemperatureMode);
        RefreshChips(floorChips, selectedFloorIndex);
        RefreshChips(liquidChips, selectedLiquidIndex);
        RefreshChips(placementChips, randomLiquidPlacement ? 1 : 0);
        RefreshChips(shapeChips, randomLiquidShape ? 0 : 1);
        RefreshChips(speedChips, selectedSimulationSpeedIndex);
    }

    void RefreshSimulation()
    {
        SimulationStage stage = ResolveStage();
        bool rawOnnxDetected = HasRawOnnxDetection();
        float coverage01 = ResolveCoverage01();

        if (simulationStateText != null) {
            bool showRawOnnxState = stage == SimulationStage.Exploring && rawOnnxDetected;
            simulationStateText.text = showRawOnnxState ? "ONNX 감지" : StageLabel(stage);
            simulationStateText.color = showRawOnnxState ? Info : StageTextColor(stage);
        }

        if (simulationStateBg != null) {
            simulationStateBg.color = stage == SimulationStage.Exploring && rawOnnxDetected ? InfoBg : StageBgColor(stage);
        }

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

        if (mapValueText != null) mapValueText.text = environmentLabel;
        if (lightValueText != null) lightValueText.text = ResolveLightingLabel();
        if (furnitureValueText != null) furnitureValueText.text = configuredFurnitureCount + "개";
        if (liquidValueText != null) liquidValueText.text = SelectedLiquidLabel() + " " + ResolveActiveLiquidCount() + "개";
        if (floorValueText != null) floorValueText.text = ResolveCurrentFloorLabel();
        if (onnxValueText != null) onnxValueText.text = ResolveOnnxShortStatus();

        if (progressFill != null) progressFill.rectTransform.anchorMax = new Vector2(coverage01, 1f);
        if (progressText != null) progressText.text = Mathf.RoundToInt(coverage01 * 100f).ToString() + "%";

        RefreshViewButtons();
        RefreshChips(speedChips, selectedSimulationSpeedIndex);
        RefreshSimulationActionButton(stage);
        RefreshLogs();
    }

    void RefreshResult()
    {
        DashboardResultSnapshot snapshot = hasResultSnapshot ? resultSnapshot : BuildResultSnapshot();

        SetMetricCardLabel(miouText, "ONNX Runs");
        SetMetricCardLabel(precisionText, "Raw Confidence");
        SetMetricCardLabel(recallText, "Raw Detects");
        SetMetricCardLabel(f1Text, "Stop Hits");
        SetMetricCardLabel(fpsText, "FPS");
        SetMetricCardLabel(resultCoverageText, "Liquid");

        if (conditionText != null) {
            conditionText.text = "ONNX " + snapshot.onnxStatus + " | GT comparison-only | " + snapshot.floorLabel + " | " + snapshot.lightingLabel;
        }

        SetPanelTitle(successText, "Detection Summary");
        SetInfoRowLabel(successText, "Raw State");
        SetInfoRowLabel(missedText, "Robot Stop");
        SetInfoRowLabel(falsePositiveText, "GT Count");
        SetPanelTitle(elapsedText, "Run Info");
        SetInfoRowLabel(elapsedText, "Elapsed");
        SetInfoRowLabel(captureText, "Eval");
        SetInfoRowLabel(seedText, "Eval/F1");

        SetMetricText(miouText, snapshot.onnxAttempts > 0 ? snapshot.onnxRuns + "/" + snapshot.onnxAttempts : "0");
        SetMetricText(precisionText, snapshot.confidence >= 0f ? (snapshot.confidence * 100f).ToString("0") + "%" : "-");
        SetMetricText(recallText, snapshot.rawLiquidFrames.ToString());
        SetMetricText(f1Text, snapshot.acceptedDetections.ToString());
        SetMetricText(fpsText, snapshot.fps > 0f ? snapshot.fps.ToString("0") : "-");
        SetMetricText(resultCoverageText, string.IsNullOrEmpty(snapshot.liquidType) ? "-" : snapshot.liquidType);

        if (successText != null) successText.text = snapshot.hasAnyOnnxDetection ? "Detected" : "No liquid";
        if (missedText != null) missedText.text = snapshot.acceptedDetections > 0 ? "Accepted" : "Not required";
        if (falsePositiveText != null) falsePositiveText.text = snapshot.groundTruthCount.ToString();
        if (elapsedText != null) elapsedText.text = FormatElapsed(snapshot.elapsedSeconds);
        if (captureText != null) captureText.text = snapshot.hasEvalMetrics ? "ON" : "OFF";
        if (seedText != null) seedText.text = snapshot.hasEvalMetrics ? "ON / F1 " + snapshot.f1Score.ToString("0.00") : "Eval OFF";

        if (!snapshot.hasAnyOnnxDetection && seedText != null) {
            seedText.text = snapshot.hasEvalMetrics ? seedText.text : "No ONNX hit";
        }
    }

    void RefreshLegacyResult()
    {
        RobotViewSegmentationResult result = ResolveSegmentationResult();
        RobotViewSegmentationMetrics metrics = result != null ? result.metrics : null;
        float coverage01 = ResolveCoverage01();

        if (conditionText != null) {
            conditionText.text = "실험 조건: " + environmentLabel + " | 조명 " + ResolveLightingLabel() + " | 가구 " + configuredFurnitureCount + "개 | 액체 " + SelectedLiquidLabel() + " " + configuredLiquidCount + "개 | 바닥 " + ResolveCurrentFloorLabel();
        }

        SetMetric(miouText, metrics != null ? metrics.meanIou : fallbackMiou, "0.00");
        SetMetric(precisionText, metrics != null ? metrics.precision : fallbackPrecision, "0.00");
        SetMetric(recallText, metrics != null ? metrics.recall : fallbackRecall, "0.00");
        SetMetric(f1Text, metrics != null ? metrics.f1Score : fallbackF1, "0.00");
        SetMetric(fpsText, metrics != null ? metrics.fps : fallbackFps, "0");
        if (resultCoverageText != null) resultCoverageText.text = Mathf.RoundToInt(coverage01 * 100f).ToString() + "%";

        int success = result != null && result.detectionStatus == "Success" ? 1 : 0;
        int missed = result != null && result.detectionStatus == "Missed" ? 1 : 0;
        int falsePositive = result != null && result.detectionStatus == "FalsePositive" ? 1 : 0;

        if (successText != null) successText.text = success.ToString();
        if (missedText != null) missedText.text = missed.ToString();
        if (falsePositiveText != null) falsePositiveText.text = falsePositive.ToString();
        if (elapsedText != null) elapsedText.text = runStarted ? FormatElapsed(Time.unscaledTime - runStartedAt) : "-";
        if (captureText != null) captureText.text = simulationManager != null && simulationManager.LatestRobotViewAnalysis != null ? "1+" : "0";
        if (seedText != null) seedText.text = "#runtime";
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
        snapshot.confidence = detector != null && detector.BestRawLiquidConfidence >= 0f
            ? detector.BestRawLiquidConfidence
            : result != null ? result.confidence : hasOnnxStopDetection && onnxDetection.confidence >= 0f ? onnxDetection.confidence : -1f;
        if (!snapshot.hasAnyOnnxDetection) {
            snapshot.confidence = -1f;
        }
        snapshot.worldPosition = hasRobotDetectionInfo
            ? detectionInfo.worldPosition
            : hasOnnxStopDetection && onnxDetection.hasWorldPosition ? onnxDetection.worldPosition : Vector3.zero;
        snapshot.hasWorldPosition = hasRobotDetectionInfo || (hasOnnxStopDetection && onnxDetection.hasWorldPosition);
        snapshot.liquidType = snapshot.hasAnyOnnxDetection
            ? "Liquid"
            : hasRobotDetectionInfo && !string.IsNullOrEmpty(detectionInfo.liquidType)
                ? detectionInfo.liquidType
                : hasOnnxStopDetection && !string.IsNullOrEmpty(onnxDetection.label) ? onnxDetection.label : "None";
        snapshot.fps = metrics != null && metrics.fps > 0f ? metrics.fps : 0f;
        snapshot.hasEvalMetrics = result != null && result.hasGroundTruthMetrics && metrics != null;
        snapshot.meanIou = metrics != null ? metrics.meanIou : 0f;
        snapshot.precision = metrics != null ? metrics.precision : 0f;
        snapshot.recall = metrics != null ? metrics.recall : 0f;
        snapshot.f1Score = metrics != null ? metrics.f1Score : 0f;
        snapshot.groundTruthCount = ResolveGroundTruthDetectionCount();
        snapshot.elapsedSeconds = runStarted ? Time.unscaledTime - runStartedAt : 0f;
        snapshot.onnxStatus = ResolveOnnxShortStatus();
        snapshot.floorLabel = ResolveCurrentFloorLabel();
        snapshot.lightingLabel = ResolveLightingLabel();
        return snapshot;
    }

    void RefreshPageVisibility()
    {
        if (setupRoot != null) setupRoot.SetActive(page == DashboardPage.Setup);
        if (simulationRoot != null) simulationRoot.SetActive(page == DashboardPage.Simulation);
        if (resultRoot != null) resultRoot.SetActive(page == DashboardPage.Result);

        if (page == DashboardPage.Setup) {
            SetPageTexts("W-01", "Setup - 시뮬레이션 설정", "Setup");
        }
        else if (page == DashboardPage.Simulation) {
            SimulationStage stage = ResolveStage();
            SetPageTexts(stage == SimulationStage.Detection ? "W-03" : stage == SimulationStage.Complete ? "W-04" : "W-02",
                stage == SimulationStage.Detection ? "Simulation - 액체 탐지 순간" : stage == SimulationStage.Complete ? "Simulation - 순회 완료" : "Simulation - 탐색 중",
                "Simulation");
        }
        else {
            SetPageTexts("W-05", "Result - 성능 지표 비교", "Result");
        }

        ApplyPageLayout();
    }

    void ApplyPageLayout()
    {
        bool embeddedPage = page == DashboardPage.Simulation || page == DashboardPage.Result;
        if (sectionTagText != null) sectionTagText.gameObject.SetActive(!embeddedPage);
        if (sectionTitleText != null) sectionTitleText.gameObject.SetActive(!embeddedPage);

        if (screenFrame == null) {
            return;
        }

        if (embeddedPage) {
            screenFrame.offsetMin = new Vector2(0f, 18f);
            screenFrame.offsetMax = new Vector2(0f, -8f);
        }
        else {
            screenFrame.offsetMin = new Vector2(0f, 56f);
            screenFrame.offsetMax = new Vector2(0f, -64f);
        }
    }

    void StartConfiguredSimulation()
    {
        BindReferences();
        ApplySetupToSystems();
        hasResultSnapshot = false;

        if (coverageTracker != null) {
            coverageTracker.ResetCoverage();
        }

        if (simulationManager != null) {
            simulationManager.InitializeScenario();
            ApplyConfiguredFloor();
            ApplyLightOverride(true);
            simulationManager.ResetRobotViewSegmentationRuntimeStats();
            simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
            simulationManager.RefreshRobotViewAnalysisNow();
        }

        if (segmentationDetector != null) {
            if (!segmentationDetector.IsInitialized) {
                segmentationDetector.Initialize();
            }
            segmentationDetector.SetInferenceEnabled(true);
            AddLog("ONNX " + ResolveOnnxShortStatus());
        }

        if (robotMovement == null) {
            robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        }

        if (robotMovement != null) {
            robotMovement.autoResumeAfterLiquidDetection = !requireManualContinueAfterDetection;
            robotMovement.InitializeRobot();
        }

        runStarted = true;
        runStartedAt = Time.unscaledTime;
        previousStage = SimulationStage.Exploring;
        ApplySelectedSimulationSpeed(true);
        AddLog("시뮬레이션 시작");
        SetPage(DashboardPage.Simulation);
    }

    void ApplySetupToSystems()
    {
        configuredLiquidCount = Mathf.Clamp(configuredLiquidCount, 1, 20);
        configuredFurnitureCount = Mathf.Clamp(configuredFurnitureCount, 0, 20);

        if (liquidRandomizer != null) {
            if (cachedLiquidPrefabs == null || cachedLiquidPrefabs.Length == 0) {
                cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;
            }

            liquidRandomizer.liquidCountMin = configuredLiquidCount;
            liquidRandomizer.liquidCountMax = configuredLiquidCount;

            GameObject[] selectedPrefabs = ResolveSelectedLiquidPrefabs();
            liquidRandomizer.liquidPrefabs = selectedPrefabs;
        }

        if (simulationManager != null && simulationManager.liquidRandomizer != null && simulationManager.liquidRandomizer != liquidRandomizer) {
            simulationManager.liquidRandomizer.liquidCountMin = configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidCountMax = configuredLiquidCount;
        }

        if (furnitureRandomizer != null) {
            furnitureRandomizer.furnitureCount = configuredFurnitureCount;
        }

        if (simulationManager != null && simulationManager.furnitureRandomizer != null) {
            simulationManager.furnitureRandomizer.furnitureCount = configuredFurnitureCount;
        }

        ApplyConfiguredFloor();
        ApplyLightOverride(true);

        if (simulationManager != null) {
            simulationManager.notifyRobotControllerFromPredictions = stopRobotWhenOnnxDetectsLiquid;
            simulationManager.notifyRobotControllerFromGroundTruth = false;
        }
    }

    void ApplyConfiguredFloor()
    {
        if (floorRandomizer == null) {
            floorSurfaceLabel = ResolveSelectedFloorLabel();
            return;
        }

        if (selectedFloorIndex <= 0) {
            floorRandomizer.Randomize();
        }
        else {
            floorRandomizer.ApplyMaterialIndex(selectedFloorIndex - 1);
        }

        floorSurfaceLabel = ResolveCurrentFloorLabel();
    }

    GameObject[] ResolveSelectedLiquidPrefabs()
    {
        if (cachedLiquidPrefabs == null || cachedLiquidPrefabs.Length == 0) {
            return new GameObject[0];
        }

        if (selectedLiquidIndex == 0) {
            return cachedLiquidPrefabs;
        }

        string keyword = selectedLiquidIndex == 1
            ? "Milk"
            : selectedLiquidIndex == 2
                ? "Honey"
                : selectedLiquidIndex == 3
                    ? "Water"
                    : string.Empty;
        if (string.IsNullOrEmpty(keyword)) {
            return cachedLiquidPrefabs;
        }

        List<GameObject> filtered = new List<GameObject>();
        for (int i = 0; i < cachedLiquidPrefabs.Length; i++) {
            GameObject prefab = cachedLiquidPrefabs[i];
            if (prefab != null && prefab.name.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0) {
                filtered.Add(prefab);
            }
        }

        return filtered.Count > 0 ? filtered.ToArray() : new GameObject[0];
    }

    void HandleLightIntensityChanged(float value)
    {
        lightIntensity01 = Mathf.Clamp01(value);
        if (lightIntensityText != null) {
            lightIntensityText.text = Mathf.RoundToInt(lightIntensity01 * 100f).ToString() + "%";
        }

        ApplyLightOverride(false);
    }

    void ApplyLightOverride(bool refreshTemperature)
    {
        if (lightingManager == null) {
            BindReferences();
        }

        if (lightingManager == null) {
            return;
        }

        float brightness01 = Mathf.Clamp01(lightIntensity01);
        float intensity = Mathf.Lerp(
            Mathf.Min(lightIntensityRange.x, lightIntensityRange.y),
            Mathf.Max(lightIntensityRange.x, lightIntensityRange.y),
            brightness01
        );
        float ambientIntensity = Mathf.Lerp(
            Mathf.Min(ambientIntensityRange.x, ambientIntensityRange.y),
            Mathf.Max(ambientIntensityRange.x, ambientIntensityRange.y),
            brightness01
        );
        float reflectionIntensity = Mathf.Lerp(
            Mathf.Min(reflectionIntensityRange.x, reflectionIntensityRange.y),
            Mathf.Max(reflectionIntensityRange.x, reflectionIntensityRange.y),
            brightness01
        );
        Color ambientColor = Color.Lerp(darkAmbientColor, brightAmbientColor, brightness01);
        float liquidSceneExposure = Mathf.Lerp(
            Mathf.Min(liquidExposureRange.x, liquidExposureRange.y),
            Mathf.Max(liquidExposureRange.x, liquidExposureRange.y),
            brightness01
        );
        if (nightModeEnabled) {
            intensity *= nightModeLightMultiplier;
            ambientIntensity *= nightModeAmbientMultiplier;
            reflectionIntensity *= nightModeReflectionMultiplier;
            liquidSceneExposure *= nightModeLiquidExposureMultiplier;
            ambientColor = Color.Lerp(darkAmbientColor, ambientColor, 0.18f);
        }

        lightingManager.ApplyManualBrightness(intensity, ambientIntensity, reflectionIntensity, ambientColor, liquidSceneExposure, false);
        if (refreshTemperature) {
            lightingManager.ApplyTemperatureMode(lightingTemperatureMode);
        }
    }

    void CreateSpeedControls(RectTransform footer)
    {
        speedChips.Clear();
        float x = 50f;
        for (int i = 0; i < simulationSpeedOptions.Length; i++) {
            int capturedIndex = i;
            string label = "x" + Mathf.RoundToInt(simulationSpeedOptions[i]).ToString();
            Button button = CreateSmallButton(footer, label, new Vector2(x, -9f), true, 36f);
            Image image = button.GetComponent<Image>();
            if (image != null) {
                speedChips.Add(image);
            }

            button.onClick.AddListener(() => SetSimulationSpeed(capturedIndex));
            x += 42f;
        }
    }

    void SetSimulationSpeed(int index)
    {
        selectedSimulationSpeedIndex = Mathf.Clamp(index, 0, simulationSpeedOptions.Length - 1);
        if (!Mathf.Approximately(Time.timeScale, 0f)) {
            ApplySelectedSimulationSpeed(false);
        }

        AddLog("배속 x" + Mathf.RoundToInt(ResolveSelectedSimulationSpeed()).ToString());
        RefreshChips(speedChips, selectedSimulationSpeedIndex);
    }

    void ApplySelectedSimulationSpeed(bool forceResume)
    {
        if (!forceResume && Mathf.Approximately(Time.timeScale, 0f)) {
            return;
        }

        Time.timeScale = ResolveSelectedSimulationSpeed();
    }

    float ResolveSelectedSimulationSpeed()
    {
        if (simulationSpeedOptions == null || simulationSpeedOptions.Length == 0) {
            return 1f;
        }

        int index = Mathf.Clamp(selectedSimulationSpeedIndex, 0, simulationSpeedOptions.Length - 1);
        return Mathf.Max(0.01f, simulationSpeedOptions[index]);
    }

    void SetOnnxInferenceEnabled(bool enabled)
    {
        if (simulationManager != null) {
            simulationManager.SetRobotViewSegmentationInferenceEnabled(enabled);
            return;
        }

        if (segmentationDetector != null) {
            segmentationDetector.SetInferenceEnabled(enabled);
        }
    }

    void ResetOnnxRuntimeStats()
    {
        if (simulationManager != null) {
            simulationManager.ResetRobotViewSegmentationRuntimeStats();
            return;
        }

        if (segmentationDetector != null) {
            segmentationDetector.ResetRuntimeStats();
        }
    }

    void TogglePause()
    {
        if (Mathf.Approximately(Time.timeScale, 0f)) {
            ApplySelectedSimulationSpeed(true);
            SetOnnxInferenceEnabled(true);
            AddLog("재개 x" + Mathf.RoundToInt(ResolveSelectedSimulationSpeed()).ToString());
            return;
        }

        SetOnnxInferenceEnabled(false);
        Time.timeScale = 0f;
        AddLog("일시정지");
    }

    void HandleSimulationAction()
    {
        if (ResolveStage() == SimulationStage.Detection) {
            ContinueAfterDetection();
            return;
        }

        TogglePause();
    }

    void ContinueAfterDetection()
    {
        if (robotMovement == null) {
            robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        }

        if (robotMovement == null) {
            AddLog("로봇 참조 없음");
            return;
        }

        robotMovement.ContinueAfterLiquidDetection();
        SetOnnxInferenceEnabled(true);
        AddLog("계속 탐색");
    }

    void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) {
            return;
        }

        GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(eventSystemObject);
        AddLog("EventSystem 생성");
    }

    void CycleViewMode()
    {
        SetViewMode((SimulationViewMode)(((int)viewMode + 1) % 3));
    }

    void SetViewMode(SimulationViewMode nextViewMode)
    {
        viewMode = nextViewMode;
        RefreshSimulation();
    }

    void SetPage(DashboardPage nextPage)
    {
        if (nextPage == DashboardPage.Result && page != DashboardPage.Result) {
            resultSnapshot = BuildResultSnapshot();
            hasResultSnapshot = true;
            SetOnnxInferenceEnabled(false);
            if (pauseSimulationWhenOpeningResult) {
                Time.timeScale = 0f;
            }
        }
        else if (nextPage == DashboardPage.Setup) {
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
        if (canvasRoot != null) {
            canvasRoot.SetActive(visible);
        }
    }

    void TrackStageLog()
    {
        SimulationStage stage = ResolveStage();
        if (stage == previousStage) {
            return;
        }

        previousStage = stage;
        if (stage == SimulationStage.Detection && robotMovement != null) {
            if (robotMovement.DetectionEventCount != lastLoggedDetectionEventCount
                && !string.IsNullOrEmpty(robotMovement.LastLiquidDetectionSummary)) {
                lastLoggedDetectionEventCount = robotMovement.DetectionEventCount;
                AddLog(robotMovement.LastLiquidDetectionSummary);
            }

            return;
        }

        AddLog(StageLabel(stage));
    }

    void AddLog(string message)
    {
        string timestamp = System.DateTime.Now.ToString("HH:mm:ss");
        eventLog.Insert(0, "[" + timestamp + "] " + message);
        while (eventLog.Count > 8) {
            eventLog.RemoveAt(eventLog.Count - 1);
        }
    }

    void RefreshLogs()
    {
        for (int i = 0; i < logRows.Count; i++) {
            logRows[i].text = i < eventLog.Count ? eventLog[i] : "";
        }
    }

    SimulationStage ResolveStage()
    {
        if (robotMovement != null && robotMovement.IsLiquidCurrentlyDetected) {
            return SimulationStage.Detection;
        }

        if (runStarted && Mathf.Approximately(Time.timeScale, 0f)) {
            return SimulationStage.Paused;
        }

        if (runStarted && ResolveCoverage01() >= 0.97f) {
            return SimulationStage.Complete;
        }

        return SimulationStage.Exploring;
    }

    float ResolveCoverage01()
    {
        if (coverageTracker == null) {
            return 0f;
        }

        return Mathf.Clamp01(coverageTracker.GetCoveragePercent() / 100f);
    }

    int ResolveActiveLiquidCount()
    {
        try {
            int count = GameObject.FindGameObjectsWithTag("Liquid").Length;
            return count > 0 ? count : configuredLiquidCount;
        }
        catch (UnityException) {
            return configuredLiquidCount;
        }
    }

    void RefreshSimulationDetectionOverlay(SimulationStage stage, bool showRobotTexture, Rect sourceUvRect)
    {
        if (simulationDetectionOverlay == null) {
            return;
        }

        bool rawOnnxDetected = HasRawOnnxDetection();
        bool shouldShow = showRobotTexture && (stage == SimulationStage.Detection || rawOnnxDetected);
        simulationDetectionOverlay.gameObject.SetActive(shouldShow);
        if (!shouldShow) {
            HideSimulationDetectionBoxes();
            return;
        }

        if (stage == SimulationStage.Detection && TryShowLastRobotStopDetectionBox(sourceUvRect)) {
            return;
        }

        if (TryShowRawOnnxDetectionBox(sourceUvRect)) {
            return;
        }

        if (stage == SimulationStage.Detection && TryShowPredictionDetectionBox(sourceUvRect)) {
            return;
        }

        if (stage != SimulationStage.Detection) {
            HideSimulationDetectionBoxes();
            return;
        }

        RobotViewAnalysisResult analysis = simulationManager != null ? simulationManager.LatestRobotViewAnalysis : null;
        if (analysis == null || analysis.detections == null || analysis.detections.Count == 0) {
            HideSimulationDetectionBoxes();
            return;
        }

        RobotViewLiquidDetection detection = SelectGroundTruthDetectionForDashboard(analysis);
        if (detection == null) {
            HideSimulationDetectionBoxes();
            return;
        }

        if (DrawSimulationDetectionBox(0, ToRect(detection.normalizedRect), sourceUvRect, "DETECTED " + detection.label, detection.debugColor)) {
            HideSimulationDetectionBoxes(startIndex: 1);
        }
        else {
            HideSimulationDetectionBoxes();
        }
    }

    bool TryShowLastRobotStopDetectionBox(Rect sourceUvRect)
    {
        if (simulationManager == null || !simulationManager.HasLastRobotStopDetection) {
            return false;
        }

        YoloDetectionResult detection = simulationManager.LastRobotStopDetection;
        Color color = detection.label != null && detection.label.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0
            ? new Color(0.2f, 0.85f, 1f, 1f)
            : new Color(1f, 0.78f, 0.1f, 1f);
        if (!DrawSimulationDetectionBox(0, detection.normalizedRect, sourceUvRect, "DETECTED " + detection.label, color)) {
            return false;
        }

        HideSimulationDetectionBoxes(startIndex: 1);
        return true;
    }

    bool TryShowPredictionDetectionBox(Rect sourceUvRect)
    {
        IReadOnlyList<YoloDetectionResult> predictions = simulationManager != null ? simulationManager.LatestPredictionResults : null;
        if (predictions == null || predictions.Count == 0) {
            return false;
        }

        int bestIndex = 0;
        float bestConfidence = predictions[0].confidence;
        for (int i = 1; i < predictions.Count; i++) {
            if (predictions[i].confidence > bestConfidence) {
                bestIndex = i;
                bestConfidence = predictions[i].confidence;
            }
        }

        YoloDetectionResult prediction = predictions[bestIndex];
        string label = "DETECTED " + prediction.label;
        if (prediction.confidence >= 0f) {
            label += " " + Mathf.RoundToInt(prediction.confidence * 100f).ToString() + "%";
        }

        if (!DrawSimulationDetectionBox(0, prediction.normalizedRect, sourceUvRect, label, new Color(0.1f, 0.85f, 1f, 1f))) {
            return false;
        }

        HideSimulationDetectionBoxes(startIndex: 1);
        return true;
    }

    bool TryShowRawOnnxDetectionBox(Rect sourceUvRect)
    {
        RobotViewSegmentationResult result = ResolveSegmentationResult();
        if (result == null || !result.HasLiquid) {
            return false;
        }

        Rect normalizedRect = result.normalizedBounds;
        if (normalizedRect.width <= 0f || normalizedRect.height <= 0f) {
            return false;
        }

        string label = "ONNX " + Mathf.RoundToInt(result.confidence * 100f).ToString() + "%";
        if (!DrawSimulationDetectionBox(0, normalizedRect, sourceUvRect, label, new Color(0.1f, 0.85f, 1f, 1f))) {
            return false;
        }

        HideSimulationDetectionBoxes(startIndex: 1);
        return true;
    }

    RobotViewLiquidDetection SelectGroundTruthDetectionForDashboard(RobotViewAnalysisResult analysis)
    {
        if (analysis == null || analysis.detections == null || analysis.detections.Count == 0) {
            return null;
        }

        if (robotMovement != null && robotMovement.LastLiquidDetectionInfo.sequence > 0) {
            string targetName = robotMovement.LastLiquidDetectionInfo.liquidObjectName;
            if (!string.IsNullOrEmpty(targetName)) {
                for (int i = 0; i < analysis.detections.Count; i++) {
                    RobotViewLiquidDetection detection = analysis.detections[i];
                    if (detection != null && NamesReferToSameObject(detection.objectName, targetName)) {
                        return detection;
                    }
                }
            }

            Vector3 targetPosition = robotMovement.LastLiquidDetectionInfo.worldPosition;
            int nearestIndex = -1;
            float nearestDistanceSq = float.MaxValue;
            for (int i = 0; i < analysis.detections.Count; i++) {
                RobotViewLiquidDetection detection = analysis.detections[i];
                if (detection == null) {
                    continue;
                }

                Vector3 delta = detection.worldPosition - targetPosition;
                float distanceSq = delta.x * delta.x + delta.z * delta.z;
                if (distanceSq < nearestDistanceSq) {
                    nearestDistanceSq = distanceSq;
                    nearestIndex = i;
                }
            }

            if (nearestIndex >= 0) {
                return analysis.detections[nearestIndex];
            }
        }

        return analysis.detections[0];
    }

    bool NamesReferToSameObject(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) {
            return false;
        }

        string normalizedA = a.Replace("(Clone)", "").Trim();
        string normalizedB = b.Replace("(Clone)", "").Trim();
        return normalizedA == normalizedB || normalizedA.Contains(normalizedB) || normalizedB.Contains(normalizedA);
    }

    bool DrawSimulationDetectionBox(int index, Rect normalizedRect, Rect sourceUvRect, string label, Color color)
    {
        if (!TryMapSourceRectToDisplayedRect(normalizedRect, sourceUvRect, out Rect displayedRect)) {
            return false;
        }

        GameObject boxObject = GetOrCreateSimulationDetectionBox(index);
        boxObject.SetActive(true);

        RectTransform rectTransform = boxObject.GetComponent<RectTransform>();
        rectTransform.anchorMin = new Vector2(displayedRect.xMin, displayedRect.yMin);
        rectTransform.anchorMax = new Vector2(displayedRect.xMax, displayedRect.yMax);
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;

        Image image = boxObject.GetComponent<Image>();
        if (image != null) {
            image.color = Color.clear;
        }

        SetDetectionBorderColor(boxObject.transform, color);

        Text text = boxObject.GetComponentInChildren<Text>(true);
        if (text != null) {
            text.gameObject.SetActive(false);
        }

        Transform labelBg = boxObject.transform.Find("LabelBg");
        if (labelBg != null) {
            labelBg.gameObject.SetActive(false);
        }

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

        if (xMax <= 0f || xMin >= 1f || yMax <= 0f || yMin >= 1f) {
            displayedRect = Rect.zero;
            return false;
        }

        xMin = Mathf.Clamp01(xMin);
        xMax = Mathf.Clamp01(xMax);
        yMin = Mathf.Clamp01(yMin);
        yMax = Mathf.Clamp01(yMax);

        if (xMax - xMin < 0.01f || yMax - yMin < 0.01f) {
            displayedRect = Rect.zero;
            return false;
        }

        displayedRect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        return true;
    }

    GameObject GetOrCreateSimulationDetectionBox(int index)
    {
        while (simulationDetectionBoxes.Count <= index) {
            RectTransform box = CreateRect("DetectionBox_" + simulationDetectionBoxes.Count, simulationDetectionOverlay);
            Image image = AddImage(box.gameObject, Color.clear);
            image.raycastTarget = false;
            CreateDetectionBorder(box, new Color(1f, 0.78f, 0.1f, 0.95f), 2f);

            RectTransform labelBg = CreateRect("LabelBg", box);
            labelBg.anchorMin = new Vector2(0f, 1f);
            labelBg.anchorMax = new Vector2(0f, 1f);
            labelBg.pivot = new Vector2(0f, 0f);
            labelBg.anchoredPosition = new Vector2(0f, 3f);
            labelBg.sizeDelta = new Vector2(142f, 20f);
            AddImage(labelBg.gameObject, new Color(0f, 0f, 0f, 0.72f));
            labelBg.gameObject.SetActive(false);

            Text label = CreateText("Label", labelBg, "DETECTED", 11, Color.white, TextAnchor.MiddleLeft, new Vector2(6f, 0f), new Vector2(-6f, 0f));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            simulationDetectionBoxes.Add(box.gameObject);
        }

        return simulationDetectionBoxes[index];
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
        line.anchorMin = anchorMin;
        line.anchorMax = anchorMax;
        line.offsetMin = offsetMin;
        line.offsetMax = offsetMax;
        AddImage(line.gameObject, color);
    }

    void SetDetectionBorderColor(Transform boxTransform, Color color)
    {
        Color borderColor = color;
        borderColor.a = 0.95f;

        SetDetectionBorderLineColor(boxTransform, "BorderTop", borderColor);
        SetDetectionBorderLineColor(boxTransform, "BorderBottom", borderColor);
        SetDetectionBorderLineColor(boxTransform, "BorderLeft", borderColor);
        SetDetectionBorderLineColor(boxTransform, "BorderRight", borderColor);
    }

    void SetDetectionBorderLineColor(Transform boxTransform, string lineName, Color color)
    {
        Transform line = boxTransform != null ? boxTransform.Find(lineName) : null;
        Image image = line != null ? line.GetComponent<Image>() : null;
        if (image != null) {
            image.color = color;
        }
    }

    void HideSimulationDetectionBoxes(int startIndex = 0)
    {
        for (int i = startIndex; i < simulationDetectionBoxes.Count; i++) {
            if (simulationDetectionBoxes[i] != null) {
                simulationDetectionBoxes[i].SetActive(false);
            }
        }
    }

    static Rect ToRect(SerializableRect rect)
    {
        return new Rect(rect.x, rect.y, rect.width, rect.height);
    }

    Texture ResolveRobotTexture()
    {
        if (simulationManager != null && simulationManager.robotViewDebugTexture != null) {
            return simulationManager.robotViewDebugTexture;
        }

        if (robotDownCamera != null && robotDownCamera.targetTexture != null) {
            return robotDownCamera.targetTexture;
        }

        return null;
    }

    RobotViewSegmentationResult ResolveSegmentationResult()
    {
        if (simulationManager != null && simulationManager.LatestSegmentationResult != null) {
            return simulationManager.LatestSegmentationResult;
        }

        return segmentationDetector != null ? segmentationDetector.LatestResult : null;
    }

    RobotViewSegmentationSentisDetector ResolveSegmentationDetector()
    {
        return segmentationDetector != null
            ? segmentationDetector
            : simulationManager != null ? simulationManager.robotViewSegmentationDetector : null;
    }

    bool HasRawOnnxDetection()
    {
        RobotViewSegmentationResult result = ResolveSegmentationResult();
        return result != null
            && result.HasLiquid
            && result.normalizedBounds.width > 0f
            && result.normalizedBounds.height > 0f;
    }

    string ResolveOnnxCompactStatus()
    {
        RobotViewSegmentationSentisDetector detector = ResolveSegmentationDetector();

        if (detector == null) {
            return "No detector";
        }

        RobotViewSegmentationSentisConfig config = detector.config;
        if (config == null) {
            return "No config";
        }

        if (config.modelAsset == null) {
            return "No model";
        }

        string state = detector.IsExecutingInference ? "Running" : detector.LastRuntimeStatus;
        if (string.IsNullOrWhiteSpace(state)) {
            state = detector.IsInitialized ? "Model loaded" : "Not initialized";
        }

        string count = detector.TotalInferenceCount > 0
            ? "OK " + detector.SuccessfulInferenceCount + "/" + detector.TotalInferenceCount
            : "No run yet";
        string backend = string.IsNullOrWhiteSpace(detector.ActiveBackendLabel) || detector.ActiveBackendLabel == "-"
            ? config.backend.ToString()
            : detector.ActiveBackendLabel;
        string fps = detector.LastInferenceFps > 0f ? " " + detector.LastInferenceFps.ToString("0") + "FPS" : string.Empty;
        string fail = detector.FailedInferenceCount > 0 ? " Fail " + detector.FailedInferenceCount : string.Empty;

        return state + " | " + count + fail + " | " + backend + fps;
    }

    string ResolveOnnxShortStatus()
    {
        RobotViewSegmentationSentisDetector detector = ResolveSegmentationDetector();

        if (detector == null) {
            return "No detector";
        }

        RobotViewSegmentationSentisConfig config = detector.config;
        if (config == null) {
            return "No config";
        }

        if (config.modelAsset == null) {
            return "No model";
        }

        if (!detector.IsInferenceEnabled) {
            if (detector.TotalInferenceCount <= 0) {
                return detector.IsInitialized ? "Ready" : "Loaded";
            }

            string pausedFps = detector.LastInferenceFps > 0f ? " " + detector.LastInferenceFps.ToString("0") + "FPS" : string.Empty;
            return "Paused OK " + detector.SuccessfulInferenceCount + "/" + detector.TotalInferenceCount + pausedFps;
        }

        if (detector.TotalInferenceCount <= 0) {
            return detector.IsInitialized ? "Loaded" : "Ready";
        }

        string fps = detector.LastInferenceFps > 0f ? " " + detector.LastInferenceFps.ToString("0") + "FPS" : string.Empty;
        string fail = detector.FailedInferenceCount > 0 ? " F" + detector.FailedInferenceCount : string.Empty;
        return "OK " + detector.SuccessfulInferenceCount + "/" + detector.TotalInferenceCount + fail + fps;
    }

    string SelectedLiquidLabel()
    {
        if (liquidLabels == null || liquidLabels.Length == 0) {
            return "랜덤";
        }

        return liquidLabels[Mathf.Clamp(selectedLiquidIndex, 0, liquidLabels.Length - 1)];
    }

    string ResolveSelectedFloorLabel()
    {
        if (floorLabels == null || floorLabels.Length == 0) {
            return "랜덤";
        }

        return floorLabels[Mathf.Clamp(selectedFloorIndex, 0, floorLabels.Length - 1)];
    }

    string ResolveCurrentFloorLabel()
    {
        if (floorRandomizer != null && floorRandomizer.LastAppliedIndex >= 0) {
            return floorRandomizer.CurrentFloorLabel;
        }

        return string.IsNullOrEmpty(floorSurfaceLabel) ? ResolveSelectedFloorLabel() : floorSurfaceLabel;
    }

    string ResolveLightingLabel()
    {
        string profileLabel = lightingManager != null && lightingManager.activeProfile != null
            ? lightingManager.activeProfile.displayName
            : "현재 조명";

        string temperatureLabel = LightingManager.TemperatureModeToLabel(lightingTemperatureMode);
        if (lightingManager != null && runStarted) {
            temperatureLabel = lightingManager.ActiveTemperatureLabel + " " + Mathf.RoundToInt(lightingManager.AppliedColorTemperature) + "K";
        }

        return profileLabel + " / " + temperatureLabel;
    }

    string StageLabel(SimulationStage stage)
    {
        switch (stage) {
            case SimulationStage.Detection:
                return "탐지됨";
            case SimulationStage.Paused:
                return "일시정지 됨";
            case SimulationStage.Complete:
                return "순회 완료";
            default:
                return "탐색 중";
        }
    }

    Color StageTextColor(SimulationStage stage)
    {
        return stage == SimulationStage.Detection ? Warn : stage == SimulationStage.Paused ? TextSecondary : stage == SimulationStage.Complete ? Info : Ok;
    }

    Color StageBgColor(SimulationStage stage)
    {
        return stage == SimulationStage.Detection ? WarnBg : stage == SimulationStage.Paused ? Chrome : stage == SimulationStage.Complete ? InfoBg : OkBg;
    }

    string ViewModeLabel(SimulationViewMode mode)
    {
        switch (mode) {
            case SimulationViewMode.TopView:
                return "탑뷰";
            case SimulationViewMode.Scene3D:
                return "3인칭";
            default:
                return "로봇 카메라";
        }
    }

    string FormatElapsed(float seconds)
    {
        seconds = Mathf.Max(0f, seconds);
        int minutes = Mathf.FloorToInt(seconds / 60f);
        int sec = Mathf.FloorToInt(seconds % 60f);
        return minutes + "m " + sec.ToString("00") + "s";
    }

    void SetPageTexts(string tag, string title, string windowTitle)
    {
        if (sectionTagText != null) sectionTagText.text = tag;
        if (sectionTitleText != null) sectionTitleText.text = title;
        if (windowTitleText != null) windowTitleText.text = windowTitle;
    }

    void RefreshViewButtons()
    {
        RefreshSmallButton(topViewButton, viewMode == SimulationViewMode.TopView);
        RefreshSmallButton(sceneViewButton, viewMode == SimulationViewMode.Scene3D);
        RefreshSmallButton(robotViewButton, viewMode == SimulationViewMode.RobotCamera);
    }

    void RefreshSmallButton(Button button, bool active)
    {
        if (button == null) {
            return;
        }

        Image image = button.GetComponent<Image>();
        if (image != null) image.color = active ? Chrome : Surface;
        Text text = button.GetComponentInChildren<Text>(true);
        if (text != null) text.color = active ? TextPrimary : TextSecondary;
    }

    void RefreshSimulationActionButton(SimulationStage stage)
    {
        if (simulationActionButtonText != null) {
            simulationActionButtonText.text = stage == SimulationStage.Detection ? "계속 탐색" : Mathf.Approximately(Time.timeScale, 0f) ? "재개" : "일시정지";
        }

        if (simulationActionButton != null) {
            Image image = simulationActionButton.GetComponent<Image>();
            if (image != null) {
                image.color = stage == SimulationStage.Detection ? WarnBg : Surface;
            }
        }
    }

    void RefreshChips(List<Image> chips, int activeIndex)
    {
        if (chips == null) {
            return;
        }

        for (int i = 0; i < chips.Count; i++) {
            bool active = i == activeIndex;
            chips[i].color = active ? Active : Surface;
            Text text = chips[i].GetComponentInChildren<Text>(true);
            if (text != null) text.color = active ? Color.white : TextSecondary;
        }
    }

    void SetMetric(Text text, float value, string format)
    {
        if (text != null) text.text = value.ToString(format);
    }

    void SetMetricText(Text text, string value)
    {
        if (text != null) text.text = string.IsNullOrEmpty(value) ? "-" : value;
    }

    void SetMetricCardLabel(Text valueText, string label)
    {
        if (valueText == null || valueText.transform == null || valueText.transform.parent == null) {
            return;
        }

        Transform labelTransform = valueText.transform.parent.Find("MetricLabel");
        Text labelText = labelTransform != null ? labelTransform.GetComponent<Text>() : null;
        if (labelText != null) {
            labelText.text = label;
        }
    }

    void SetPanelTitle(Text rowValueText, string title)
    {
        if (rowValueText == null || rowValueText.transform == null || rowValueText.transform.parent == null) {
            return;
        }

        Transform titleTransform = rowValueText.transform.parent.Find("PanelTitle");
        Text titleText = titleTransform != null ? titleTransform.GetComponent<Text>() : null;
        if (titleText != null) {
            titleText.text = title;
        }
    }

    void SetInfoRowLabel(Text rowValueText, string label)
    {
        if (rowValueText == null || rowValueText.transform == null || rowValueText.transform.parent == null) {
            return;
        }

        RectTransform valueRect = rowValueText.rectTransform;
        Text[] siblings = rowValueText.transform.parent.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < siblings.Length; i++) {
            Text candidate = siblings[i];
            if (candidate == null || candidate == rowValueText || candidate.name == "PanelTitle") {
                continue;
            }

            RectTransform candidateRect = candidate.rectTransform;
            if (candidateRect != null && Mathf.Abs(candidateRect.offsetMax.y - valueRect.offsetMax.y) < 0.5f) {
                candidate.text = label;
                return;
            }
        }
    }

    int ResolveGroundTruthDetectionCount()
    {
        RobotViewAnalysisResult analysis = simulationManager != null ? simulationManager.LatestRobotViewAnalysis : null;
        return analysis != null && analysis.detections != null ? analysis.detections.Count : 0;
    }

    RectTransform CreatePanel(Transform parent, string title, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform panel = CreateRect(title + "Panel", parent);
        panel.anchorMin = anchorMin;
        panel.anchorMax = anchorMax;
        panel.offsetMin = offsetMin;
        panel.offsetMax = offsetMax;
        AddImage(panel.gameObject, Surface);
        AddOutline(panel.gameObject, Border);
        CreateText("PanelTitle", panel, title, 10, TextSecondary, TextAnchor.UpperLeft, new Vector2(12f, -10f), new Vector2(-12f, -28f));
        AddHorizontalLine(panel, 34f);
        return panel;
    }

    void CreateLabel(RectTransform parent, string text, float y)
    {
        CreateText("Label_" + text, parent, text, 10, TextTertiary, TextAnchor.UpperLeft, new Vector2(12f, -y), new Vector2(-12f, -y - 16f));
    }

    Text CreateField(RectTransform parent, string text, float y, float height = 28f)
    {
        RectTransform field = CreateRect("Field", parent);
        field.anchorMin = new Vector2(0f, 1f);
        field.anchorMax = new Vector2(1f, 1f);
        field.pivot = new Vector2(0.5f, 1f);
        field.offsetMin = new Vector2(12f, -y - height);
        field.offsetMax = new Vector2(-12f, -y);
        AddImage(field.gameObject, Chrome);
        AddOutline(field.gameObject, Border, new Vector2(0.5f, -0.5f));
        return CreateText("Value", field, text, 11, TextSecondary, TextAnchor.MiddleLeft, new Vector2(8f, 0f), new Vector2(-8f, 0f));
    }

    Text CreateInfoRow(RectTransform parent, int row, string label, string value)
    {
        float y = 40f + row * 24f;
        AddHorizontalLine(parent, y + 20f);
        CreateText("Key_" + label, parent, label, 10, TextSecondary, TextAnchor.UpperLeft, new Vector2(12f, -y), new Vector2(104f, -y - 20f));
        return CreateText("Value_" + label, parent, value, 10, TextPrimary, TextAnchor.UpperRight, new Vector2(-118f, -y), new Vector2(-12f, -y - 20f));
    }

    Text CreateMetric(RectTransform parent, int col, int row, string label)
    {
        RectTransform card = CreateRect("Metric_" + label, parent);
        card.anchorMin = new Vector2(col / 3f, 1f);
        card.anchorMax = new Vector2((col + 1) / 3f, 1f);
        card.pivot = new Vector2(0.5f, 1f);
        card.offsetMin = new Vector2(4f, -72f - row * 78f);
        card.offsetMax = new Vector2(-4f, -4f - row * 78f);
        AddImage(card.gameObject, Chrome);

        RectTransform labelRect = CreateRect("MetricLabel", card);
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.pivot = new Vector2(0.5f, 1f);
        labelRect.offsetMin = new Vector2(8f, -28f);
        labelRect.offsetMax = new Vector2(-8f, -10f);
        Text labelText = labelRect.gameObject.AddComponent<Text>();
        labelText.font = font;
        labelText.fontSize = 9;
        labelText.color = TextTertiary;
        labelText.alignment = TextAnchor.MiddleCenter;
        labelText.text = label;
        labelText.raycastTarget = false;
        labelText.horizontalOverflow = HorizontalWrapMode.Wrap;
        labelText.verticalOverflow = VerticalWrapMode.Truncate;

        RectTransform valueRect = CreateRect("MetricValue", card);
        valueRect.anchorMin = new Vector2(0f, 0f);
        valueRect.anchorMax = new Vector2(1f, 0f);
        valueRect.pivot = new Vector2(0.5f, 0f);
        valueRect.offsetMin = new Vector2(8f, 10f);
        valueRect.offsetMax = new Vector2(-8f, 44f);
        Text valueText = valueRect.gameObject.AddComponent<Text>();
        valueText.font = font;
        valueText.fontSize = 18;
        valueText.color = TextPrimary;
        valueText.alignment = TextAnchor.MiddleCenter;
        valueText.text = "-";
        valueText.raycastTarget = false;
        valueText.horizontalOverflow = HorizontalWrapMode.Wrap;
        valueText.verticalOverflow = VerticalWrapMode.Truncate;
        return valueText;
    }

    Button CreateOutlineButton(RectTransform parent, string label, float y, float height)
    {
        RectTransform rect = CreateRect("OutlineButton", parent);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(12f, -y - height);
        rect.offsetMax = new Vector2(-12f, -y);
        Image image = AddImage(rect.gameObject, Surface, true);
        AddOutline(rect.gameObject, StrongBorder, new Vector2(0.7f, -0.7f));
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Text text = CreateText("Label", rect, label, 11, TextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(text.rectTransform);
        return button;
    }

    Button CreatePrimaryButton(RectTransform parent, string label, Vector2 anchoredPosition, float width)
    {
        Button button = CreateSmallButton(parent, label, anchoredPosition, false, width);
        Image image = button.GetComponent<Image>();
        if (image != null) image.color = Active;
        Text text = button.GetComponentInChildren<Text>(true);
        if (text != null) text.color = Color.white;
        return button;
    }

    Button CreateSmallButton(RectTransform parent, string label, Vector2 anchoredPosition, bool fromLeft = true, float width = 58f)
    {
        RectTransform rect = CreateRect("Button_" + label, parent);
        rect.anchorMin = rect.anchorMax = fromLeft ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
        rect.pivot = fromLeft ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
        rect.sizeDelta = new Vector2(width, 24f);
        rect.anchoredPosition = anchoredPosition;
        Image image = AddImage(rect.gameObject, Surface, true);
        AddOutline(rect.gameObject, Border, new Vector2(0.5f, -0.5f));
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Text text = CreateText("Label", rect, label, 10, TextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(text.rectTransform);
        return button;
    }

    void CreateSlider(RectTransform parent, float y, float value, out Text valueText, UnityEngine.Events.UnityAction<float> onChanged)
    {
        RectTransform row = CreateRect("SliderRow", parent);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.offsetMin = new Vector2(12f, -y - 18f);
        row.offsetMax = new Vector2(-12f, -y);

        RectTransform sliderRect = CreateRect("Slider", row);
        sliderRect.anchorMin = new Vector2(0f, 0.5f);
        sliderRect.anchorMax = new Vector2(1f, 0.5f);
        sliderRect.offsetMin = new Vector2(0f, -5f);
        sliderRect.offsetMax = new Vector2(-42f, 5f);
        AddImage(sliderRect.gameObject, new Color(0f, 0f, 0f, 0.12f));

        RectTransform fillArea = CreateRect("Fill Area", sliderRect);
        Stretch(fillArea);
        RectTransform fill = CreateRect("Fill", fillArea);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        AddImage(fill.gameObject, Active);

        RectTransform handleArea = CreateRect("Handle Slide Area", sliderRect);
        Stretch(handleArea);
        RectTransform handle = CreateRect("Handle", handleArea);
        handle.anchorMin = handle.anchorMax = new Vector2(0f, 0.5f);
        handle.pivot = new Vector2(0.5f, 0.5f);
        handle.sizeDelta = new Vector2(10f, 10f);
        Image handleImage = AddImage(handle.gameObject, Active, true);

        Slider slider = sliderRect.gameObject.AddComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = value;
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.onValueChanged.AddListener(onChanged);

        valueText = CreateText("SliderValue", row, "", 10, TextSecondary, TextAnchor.MiddleRight, new Vector2(-38f, -2f), new Vector2(0f, -18f));
    }

    void CreateChipRow(RectTransform parent, string[] labels, float y, List<Image> chips, System.Action<int> onClick, float minWidth = 56f)
    {
        if (chips != null) {
            chips.Clear();
        }

        if (labels == null) {
            return;
        }

        float x = 12f;
        for (int i = 0; i < labels.Length; i++) {
            float width = Mathf.Max(minWidth, labels[i].Length * 12f + 18f);
            RectTransform chip = CreateRect("Chip_" + labels[i], parent);
            chip.anchorMin = chip.anchorMax = new Vector2(0f, 1f);
            chip.pivot = new Vector2(0f, 1f);
            chip.sizeDelta = new Vector2(width, 24f);
            chip.anchoredPosition = new Vector2(x, -y);
            x += width + 6f;

            Image image = AddImage(chip.gameObject, Surface, true);
            AddOutline(chip.gameObject, Border, new Vector2(0.5f, -0.5f));
            if (chips != null) {
                chips.Add(image);
            }

            int captured = i;
            Button button = chip.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => onClick?.Invoke(captured));

            Text text = CreateText("Label", chip, labels[i], 10, TextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            Stretch(text.rectTransform);
        }
    }

    RectTransform CreateFooter(RectTransform parent)
    {
        RectTransform footer = CreateRect("Footer", parent);
        footer.anchorMin = new Vector2(0f, 0f);
        footer.anchorMax = new Vector2(1f, 0f);
        footer.pivot = new Vector2(0.5f, 0f);
        footer.sizeDelta = new Vector2(0f, 42f);
        footer.anchoredPosition = Vector2.zero;
        AddTopLine(footer, Border);
        return footer;
    }

    RectTransform CreateRect(string objectName, Transform parent)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    Text CreateText(string objectName, Transform parent, string text, int size, Color color, TextAnchor anchor, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rect = CreateRect(objectName, parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
        Text label = rect.gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.color = color;
        label.alignment = anchor;
        label.text = text;
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        return label;
    }

    Image AddImage(GameObject target, Color color, bool raycastTarget = false)
    {
        Image image = target.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycastTarget;
        return image;
    }

    void AddOutline(GameObject target, Color color, Vector2 distance = default)
    {
        Outline outline = target.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = distance == default ? new Vector2(0.7f, -0.7f) : distance;
        outline.useGraphicAlpha = false;
    }

    void AddHorizontalLine(RectTransform parent, float y)
    {
        RectTransform line = CreateRect("Line", parent);
        line.anchorMin = new Vector2(0f, 1f);
        line.anchorMax = new Vector2(1f, 1f);
        line.pivot = new Vector2(0.5f, 1f);
        line.offsetMin = new Vector2(12f, -y - 1f);
        line.offsetMax = new Vector2(-12f, -y);
        AddImage(line.gameObject, Border);
    }

    void AddBottomLine(RectTransform parent, Color color)
    {
        RectTransform line = CreateRect("BottomLine", parent);
        line.anchorMin = Vector2.zero;
        line.anchorMax = new Vector2(1f, 0f);
        line.pivot = new Vector2(0.5f, 0f);
        line.sizeDelta = new Vector2(0f, 1f);
        AddImage(line.gameObject, color);
    }

    void AddTopLine(RectTransform parent, Color color)
    {
        RectTransform line = CreateRect("TopLine", parent);
        line.anchorMin = new Vector2(0f, 1f);
        line.anchorMax = Vector2.one;
        line.pivot = new Vector2(0.5f, 1f);
        line.sizeDelta = new Vector2(0f, 1f);
        AddImage(line.gameObject, color);
    }

    void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
