using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PresentationWireframeUI : MonoBehaviour
{
    public static bool runtimeBootstrapEnabled = false;

    enum PresentationPage { Setup, Simulation, Result }
    enum SimulationViewMode { TopView, Scene3D, RobotCamera }

    [Header("Auto Bootstrap")]
    public bool autoBindSceneReferences = true;
    public bool visibleOnStart = true;
    public bool startOnSetupPage = true;

    [Header("Shortcuts")]
    public KeyCode toggleOverlayKey = KeyCode.F10;
    public KeyCode setupPageKey = KeyCode.Alpha1;
    public KeyCode simulationPageKey = KeyCode.Alpha2;
    public KeyCode resultPageKey = KeyCode.Alpha3;
    public KeyCode cycleSimulationViewKey = KeyCode.F4;

    [Header("Scene References")]
    public SimulationManager simulationManager;
    public BasicRobotNavMovement robotMovement;
    public LightingManager lightingManager;
    public RobotViewSegmentationSentisDetector segmentationDetector;

    [Header("Setup Values")]
    public string modelFileName = "SegFormer.onnx";
    public string inputResolutionLabel = "512 x 512";
    public string environmentLabel = "? A (??)";
    public string floorSurfaceLabel = "??";
    public string[] floorLabels = { "??", "??", "???" };
    public string[] liquidLabels = { "?", "??", "?", "???" };
    public int selectedFloorIndex = 0;
    public int selectedLiquidIndex = 0;
    [Range(1, 5)] public int configuredLiquidCount = 3;
    [Range(0f, 1f)] public float setupLightIntensity01 = 0.42f;
    [Range(0f, 1f)] public float setupLightTemperature01 = 0.58f;
    public bool setupUseFixedLightPosition = true;
    public bool setupNightModeEnabled = false;
    public bool setupUseRandomLiquidPlacement = true;
    public bool setupUseRandomLiquidShape = true;

    [Header("Result Demo Values")]
    public float demoMiou = 0.82f;
    public float demoPrecision = 0.87f;
    public float demoRecall = 0.79f;
    public float demoF1 = 0.83f;
    public float demoFps = 24f;
    [Range(0f, 1f)] public float demoCoverage = 0.38f;
    public int demoSuccessCount = 2;
    public int demoMissedCount = 1;
    public int demoFalsePositiveCount = 0;
    public string demoElapsedTimeLabel = "1m 24s";
    public int demoCapturedFrames = 842;
    public string demoScenarioSeedLabel = "#0042";

    static readonly Color Bg = new Color(0.972f, 0.968f, 0.956f, 1f);
    static readonly Color Surface = Color.white;
    static readonly Color Chrome = new Color(0.942f, 0.936f, 0.910f, 1f);
    static readonly Color Panel = new Color(0.965f, 0.962f, 0.940f, 1f);
    static readonly Color Border = new Color(0f, 0f, 0f, 0.18f);
    static readonly Color StrongBorder = new Color(0.05f, 0.05f, 0.05f, 1f);
    static readonly Color TextPrimary = new Color(0.08f, 0.08f, 0.08f, 1f);
    static readonly Color TextSecondary = new Color(0.36f, 0.36f, 0.36f, 1f);
    static readonly Color TextTertiary = new Color(0.62f, 0.62f, 0.62f, 1f);
    static readonly Color ChipActive = new Color(0.06f, 0.06f, 0.06f, 1f);
    static readonly Color Ok = new Color(0.23f, 0.43f, 0.07f, 1f);
    static readonly Color OkBg = new Color(0.918f, 0.957f, 0.870f, 1f);
    static readonly Color Warn = new Color(0.52f, 0.31f, 0.04f, 1f);
    static readonly Color WarnBg = new Color(0.980f, 0.930f, 0.840f, 1f);
    static readonly Color Info = new Color(0.09f, 0.37f, 0.64f, 1f);
    static readonly Color InfoBg = new Color(0.900f, 0.945f, 0.985f, 1f);

    PresentationPage page = PresentationPage.Setup;
    SimulationViewMode viewMode = SimulationViewMode.TopView;
    bool isVisible;
    Font font;

    GameObject canvasRoot;
    RectTransform appRoot;
    Text sectionTagText;
    Text sectionTitleText;
    Text windowTitleText;
    RectTransform screenBody;

    GameObject setupRoot;
    GameObject simRoot;
    GameObject resultRoot;

    Text setupModelFileText;
    Text setupInputResolutionText;
    Text lightIntensityValueText;
    Text lightTempValueText;
    Text liquidCountValueText;
    Image nightModeTrack;
    readonly List<Image> lightPositionChips = new List<Image>();
    readonly List<Image> floorChips = new List<Image>();
    readonly List<Image> liquidTypeChips = new List<Image>();
    readonly List<Image> placementChips = new List<Image>();
    readonly List<Image> shapeChips = new List<Image>();

    Text simStateText;
    Image simStateBg;
    Text simCenterTitle;
    Text simCenterSub;
    RawImage simRobotView;
    Text simMapValue;
    Text simLightValue;
    Text simLiquidValue;
    Text simFloorValue;
    Text simProgressText;
    Image simProgressFill;
    readonly List<Text> simLogRows = new List<Text>();
    Button topViewButton;
    Button sceneViewButton;
    Button robotViewButton;

    Text resultConditionText;
    Text resultMiouText;
    Text resultPrecisionText;
    Text resultRecallText;
    Text resultF1Text;
    Text resultFpsText;
    Text resultCoverageText;
    Text resultSuccessText;
    Text resultMissedText;
    Text resultFalsePositiveText;
    Text resultElapsedText;
    Text resultCapturesText;
    Text resultSeedText;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!runtimeBootstrapEnabled) {
            return;
        }

        if (!Application.isPlaying) {
            return;
        }

        if (FindAnyObjectByType<PresentationWireframeUI>() != null) {
            return;
        }

        SimulationManager sim = FindAnyObjectByType<SimulationManager>();
        if (sim != null) {
            sim.gameObject.AddComponent<PresentationWireframeUI>();
        }
    }

    void Awake()
    {
        if (autoBindSceneReferences) {
            BindRefs();
        }
    }

    void Start()
    {
        page = startOnSetupPage ? PresentationPage.Setup : PresentationPage.Simulation;
        BuildUi();
        SetVisible(visibleOnStart);
        RefreshAll();
    }

    void Update()
    {
        if (Input.GetKeyDown(toggleOverlayKey)) {
            SetVisible(!isVisible);
        }

        if (!isVisible) {
            return;
        }

        if (Input.GetKeyDown(setupPageKey)) SetPage(PresentationPage.Setup);
        if (Input.GetKeyDown(simulationPageKey)) SetPage(PresentationPage.Simulation);
        if (Input.GetKeyDown(resultPageKey)) SetPage(PresentationPage.Result);

        if (Input.GetKeyDown(cycleSimulationViewKey)) {
            SetViewMode((SimulationViewMode)(((int)viewMode + 1) % 3));
        }

        RefreshAll();
    }

    void BindRefs()
    {
        if (simulationManager == null) simulationManager = FindAnyObjectByType<SimulationManager>();
        if (robotMovement == null) robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        if (lightingManager == null) lightingManager = FindAnyObjectByType<LightingManager>();
        if (segmentationDetector == null) segmentationDetector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
    }

    void BuildUi()
    {
        if (canvasRoot != null) {
            return;
        }

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        canvasRoot = new GameObject("PresentationWireframeUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        DontDestroyOnLoad(canvasRoot);

        Canvas canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1400;

        CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1000f, 700f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform bg = CreateRect("Background", canvasRoot.transform);
        Stretch(bg);
        AddImage(bg.gameObject, Bg);

        appRoot = CreateRect("AppRoot", canvasRoot.transform);
        appRoot.anchorMin = appRoot.anchorMax = appRoot.pivot = new Vector2(0.5f, 0.5f);
        appRoot.sizeDelta = new Vector2(860f, 620f);
        appRoot.anchoredPosition = Vector2.zero;

        sectionTagText = CreateText("SectionTag", appRoot, "W-01", 10, TextTertiary, TextAnchor.UpperLeft, new Vector2(0f, -4f), new Vector2(120f, -22f));
        sectionTitleText = CreateText("SectionTitle", appRoot, "Setup - ?쒕??덉씠???ㅼ젙", 15, TextPrimary, TextAnchor.UpperLeft, new Vector2(0f, -26f), new Vector2(520f, -50f));

        RectTransform screen = CreateRect("Screen", appRoot);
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
        screenBody.anchorMin = new Vector2(0f, 0f);
        screenBody.anchorMax = new Vector2(1f, 1f);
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

        RectTransform modelPanel = CreatePanel(root, "?? ??", new Vector2(0f, 0.18f), new Vector2(0.19f, 1f), new Vector2(0f, 0f), new Vector2(-8f, 0f));
        RectTransform envPanel = CreatePanel(root, "?? ??", new Vector2(0.205f, 0.18f), new Vector2(0.77f, 1f), new Vector2(8f, 0f), new Vector2(-8f, 0f));
        RectTransform liquidPanel = CreatePanel(root, "?? ??", new Vector2(0.785f, 0.18f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);

        float y = 40f;
        Button uploadButton = CreateOutlineButton(modelPanel, "+ ONNX ?? ???", y, 26f);
        uploadButton.interactable = false;
        y += 42f;
        CreateLabel(modelPanel, "???", y);
        y += 18f;
        setupModelFileText = CreateField(modelPanel, modelFileName, y);
        y += 44f;
        CreateLabel(modelPanel, "?? ???", y);
        y += 18f;
        setupInputResolutionText = CreateField(modelPanel, inputResolutionLabel, y);

        y = 40f;
        CreateField(envPanel, environmentLabel, y, 30f);
        y += 48f;
        CreateLabel(envPanel, "?? ??", y);
        y += 20f;
        CreateSlider(envPanel, y, setupLightIntensity01, out lightIntensityValueText, v => setupLightIntensity01 = v);
        y += 34f;
        CreateLabel(envPanel, "???", y);
        y += 20f;
        CreateSlider(envPanel, y, setupLightTemperature01, out lightTempValueText, v => setupLightTemperature01 = v);
        y += 34f;
        CreateLabel(envPanel, "?? ??", y);
        y += 22f;
        CreateChipRow(envPanel, new[] { "??", "??" }, y, lightPositionChips, i => {
            setupUseFixedLightPosition = i == 0;
            RefreshChips(lightPositionChips, i);
        });
        y += 34f;
        CreateLabel(envPanel, "?? ?? (?? ??? ON)", y);
        CreateToggle(envPanel, y, out nightModeTrack, () => {
            setupNightModeEnabled = !setupNightModeEnabled;
            RefreshNightToggle();
        });
        y += 38f;
        CreateLabel(envPanel, "?? ??", y);
        y += 22f;
        CreateChipRow(envPanel, floorLabels, y, floorChips, i => {
            selectedFloorIndex = i;
            floorSurfaceLabel = floorLabels[Mathf.Clamp(i, 0, floorLabels.Length - 1)];
            RefreshChips(floorChips, i);
        });

        y = 40f;
        CreateLabel(liquidPanel, "醫낅쪟", y);
        y += 22f;
        CreateChipRow(liquidPanel, liquidLabels, y, liquidTypeChips, i => {
            selectedLiquidIndex = i;
            RefreshChips(liquidTypeChips, i);
        }, 44f);
        y += 64f;
        CreateLabel(liquidPanel, "媛쒖닔 (1-5)", y);
        y += 20f;
        CreateSlider(liquidPanel, y, Mathf.InverseLerp(1f, 5f, configuredLiquidCount), out liquidCountValueText, v => {
            configuredLiquidCount = Mathf.RoundToInt(Mathf.Lerp(1f, 5f, v));
        });
        y += 36f;
        CreateLabel(liquidPanel, "?? ??", y);
        y += 22f;
        CreateChipRow(liquidPanel, new[] { "??", "??" }, y, placementChips, i => {
            setupUseRandomLiquidPlacement = i == 1;
            RefreshChips(placementChips, i);
        });
        y += 34f;
        CreateLabel(liquidPanel, "?? ??", y);
        y += 22f;
        CreateChipRow(liquidPanel, new[] { "??", "?? A" }, y, shapeChips, i => {
            setupUseRandomLiquidShape = i == 0;
            RefreshChips(shapeChips, i);
        });

        RectTransform footer = CreateFooter(root);
        Button startButton = CreatePrimaryButton(footer, "????? ??", new Vector2(-14f, 0f), 150f);
        startButton.onClick.AddListener(OnStartClicked);
    }

    void BuildSimulationPage()
    {
        simRoot = CreateRect("SimulationPage", screenBody).gameObject;
        Stretch(simRoot.GetComponent<RectTransform>());
        RectTransform root = simRoot.GetComponent<RectTransform>();

        RectTransform scene = CreateRect("ScenePanel", root);
        scene.anchorMin = new Vector2(0f, 0.18f);
        scene.anchorMax = new Vector2(0.76f, 1f);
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

        topViewButton = CreateSmallButton(toolbar, "??", new Vector2(12f, -7f));
        sceneViewButton = CreateSmallButton(toolbar, "3??", new Vector2(72f, -7f));
        robotViewButton = CreateSmallButton(toolbar, "?? ???", new Vector2(132f, -7f), false, 110f);
        topViewButton.onClick.AddListener(() => SetViewMode(SimulationViewMode.TopView));
        sceneViewButton.onClick.AddListener(() => SetViewMode(SimulationViewMode.Scene3D));
        robotViewButton.onClick.AddListener(() => SetViewMode(SimulationViewMode.RobotCamera));

        RectTransform viewport = CreateRect("Viewport", scene);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(14f, 50f);
        viewport.offsetMax = new Vector2(-14f, -14f);
        AddImage(viewport.gameObject, Chrome);
        AddOutline(viewport.gameObject, Border);

        RectTransform robotViewLayer = CreateRect("RobotViewLayer", viewport);
        Stretch(robotViewLayer);
        simRobotView = robotViewLayer.gameObject.AddComponent<RawImage>();
        simRobotView.color = Color.white;
        simRobotView.raycastTarget = false;

        RectTransform statePill = CreateRect("StatePill", viewport);
        statePill.anchorMin = statePill.anchorMax = new Vector2(0.5f, 0.5f);
        statePill.pivot = new Vector2(0.5f, 0.5f);
        statePill.sizeDelta = new Vector2(96f, 24f);
        statePill.anchoredPosition = new Vector2(0f, 16f);
        simStateBg = AddImage(statePill.gameObject, OkBg);
        simStateText = CreateText("StateText", statePill, "?? ?", 11, Ok, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(simStateText.rectTransform);

        simCenterTitle = CreateText("CenterTitle", viewport, "Unity ? ???", 10, TextTertiary, TextAnchor.MiddleCenter, new Vector2(0f, -12f), new Vector2(0f, -36f));
        simCenterSub = CreateText("CenterSub", viewport, "??? NavMesh ? ?? ?...", 9, TextTertiary, TextAnchor.MiddleCenter, new Vector2(0f, -34f), new Vector2(0f, -56f));

        RectTransform side = CreateRect("Side", root);
        side.anchorMin = new Vector2(0.76f, 0.18f);
        side.anchorMax = new Vector2(1f, 1f);
        side.offsetMin = new Vector2(10f, 0f);
        side.offsetMax = Vector2.zero;

        RectTransform condition = CreatePanel(side, "?? ??", new Vector2(0f, 0.50f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        simMapValue = CreateInfoRow(condition, 0, "?", "");
        simLightValue = CreateInfoRow(condition, 1, "??", "");
        simLiquidValue = CreateInfoRow(condition, 2, "??", "");
        simFloorValue = CreateInfoRow(condition, 3, "??", "");

        RectTransform logs = CreatePanel(side, "?? ??", new Vector2(0f, 0f), new Vector2(1f, 0.46f), Vector2.zero, Vector2.zero);
        for (int i = 0; i < 4; i++) {
            simLogRows.Add(CreateText("LogRow" + i, logs, "", 10, TextSecondary, TextAnchor.UpperLeft, new Vector2(12f, -40f - i * 24f), new Vector2(-10f, -60f - i * 24f)));
        }

        RectTransform footer = CreateFooter(root);
        CreateText("ProgressLabel", footer, "???", 10, TextTertiary, TextAnchor.MiddleLeft, new Vector2(14f, -9f), new Vector2(70f, -31f));

        RectTransform progress = CreateRect("Progress", footer);
        progress.anchorMin = new Vector2(0f, 0.5f);
        progress.anchorMax = new Vector2(1f, 0.5f);
        progress.offsetMin = new Vector2(72f, -2f);
        progress.offsetMax = new Vector2(-178f, 2f);
        AddImage(progress.gameObject, Chrome);

        RectTransform fill = CreateRect("ProgressFill", progress);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(demoCoverage, 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        simProgressFill = AddImage(fill.gameObject, ChipActive);

        simProgressText = CreateText("ProgressText", footer, "38%", 10, TextSecondary, TextAnchor.MiddleRight, new Vector2(-168f, -9f), new Vector2(-124f, -31f));
        Button pauseButton = CreateSmallButton(footer, "????", new Vector2(-106f, -9f), true, 62f);
        Button stopButton = CreateSmallButton(footer, "??", new Vector2(-36f, -9f), true, 54f);
        pauseButton.onClick.AddListener(() => Time.timeScale = Mathf.Approximately(Time.timeScale, 0f) ? 1f : 0f);
        stopButton.onClick.AddListener(() => SetPage(PresentationPage.Result));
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
        conditionBar.sizeDelta = new Vector2(0f, 30f);
        conditionBar.anchoredPosition = new Vector2(0f, -4f);
        AddImage(conditionBar.gameObject, Chrome);
        resultConditionText = CreateText("ConditionText", conditionBar, "", 10, TextSecondary, TextAnchor.MiddleLeft, new Vector2(10f, -4f), new Vector2(-10f, -28f));

        RectTransform grid = CreateRect("MetricGrid", root);
        grid.anchorMin = new Vector2(0f, 1f);
        grid.anchorMax = new Vector2(1f, 1f);
        grid.pivot = new Vector2(0.5f, 1f);
        grid.sizeDelta = new Vector2(0f, 134f);
        grid.anchoredPosition = new Vector2(0f, -44f);

        resultMiouText = CreateMetric(grid, 0, 0, "MIOU");
        resultPrecisionText = CreateMetric(grid, 1, 0, "PRECISION");
        resultRecallText = CreateMetric(grid, 2, 0, "RECALL");
        resultF1Text = CreateMetric(grid, 0, 1, "F1-SCORE");
        resultFpsText = CreateMetric(grid, 1, 1, "FPS");
        resultCoverageText = CreateMetric(grid, 2, 1, "COVERAGE");

        RectTransform stats = CreatePanel(root, "?? ??", new Vector2(0f, 0.19f), new Vector2(0.49f, 0.48f), Vector2.zero, new Vector2(-6f, 0f));
        resultSuccessText = CreateInfoRow(stats, 0, "??", "");
        resultMissedText = CreateInfoRow(stats, 1, "???", "");
        resultFalsePositiveText = CreateInfoRow(stats, 2, "???", "");

        RectTransform info = CreatePanel(root, "?? ??", new Vector2(0.51f, 0.19f), new Vector2(1f, 0.48f), new Vector2(6f, 0f), Vector2.zero);
        resultElapsedText = CreateInfoRow(info, 0, "?? ??", "");
        resultCapturesText = CreateInfoRow(info, 1, "? ??", "");
        resultSeedText = CreateInfoRow(info, 2, "?? ??", "");

        RectTransform footer = CreateFooter(root);
        CreateSmallButton(footer, "CSV ??", new Vector2(-188f, -9f), true, 78f);
        CreateSmallButton(footer, "?? ??", new Vector2(-104f, -9f), true, 72f);
        Button rerun = CreatePrimaryButton(footer, "?? ??", new Vector2(-14f, 0f), 88f);
        rerun.onClick.AddListener(() => SetPage(PresentationPage.Setup));
    }

    void RefreshAll()
    {
        if (canvasRoot == null) {
            return;
        }

        SyncInferenceLabels();
        RefreshSetupPage();
        RefreshSimulationPage();
        RefreshResultPage();
        RefreshPageVisibility();
    }

    void RefreshSetupPage()
    {
        if (setupModelFileText != null) setupModelFileText.text = modelFileName;
        if (setupInputResolutionText != null) setupInputResolutionText.text = inputResolutionLabel;
        if (lightIntensityValueText != null) lightIntensityValueText.text = Mathf.RoundToInt(setupLightIntensity01 * 100f).ToString() + "%";
        if (lightTempValueText != null) lightTempValueText.text = Mathf.RoundToInt(Mathf.Lerp(2700f, 7500f, setupLightTemperature01)).ToString() + "K";
        if (liquidCountValueText != null) liquidCountValueText.text = configuredLiquidCount.ToString();

        RefreshChips(lightPositionChips, setupUseFixedLightPosition ? 0 : 1);
        RefreshChips(floorChips, Mathf.Clamp(selectedFloorIndex, 0, Mathf.Max(0, floorChips.Count - 1)));
        RefreshChips(liquidTypeChips, Mathf.Clamp(selectedLiquidIndex, 0, Mathf.Max(0, liquidTypeChips.Count - 1)));
        RefreshChips(placementChips, setupUseRandomLiquidPlacement ? 1 : 0);
        RefreshChips(shapeChips, setupUseRandomLiquidShape ? 0 : 1);
        RefreshNightToggle();
    }

    void RefreshSimulationPage()
    {
        string state = "?? ?";
        string sub = "??? NavMesh ?? ?? ?";
        Color stateTextColor = Ok;
        Color stateBgColor = OkBg;
        float progress = demoCoverage;
        if (robotMovement != null) {
            if (robotMovement.IsLiquidCurrentlyDetected) {
                state = "탐지됨";
                sub = "액체 감지 결과를 오버레이에 표시 중";
                stateTextColor = Warn;
                stateBgColor = WarnBg;
                progress = Mathf.Max(progress, 0.55f);
            }
            else if (robotMovement.IsManualControlEnabled) {
                state = "수동 조종";
                sub = "디버그 모드에서 로봇을 직접 조종 중";
                stateTextColor = Info;
                stateBgColor = InfoBg;
            }
            else {
                state = "탐색 중";
                sub = "로봇이 NavMesh 위를 이동 중";
            }
        }

        if (simStateText != null) {
            simStateText.text = state;
            simStateText.color = stateTextColor;
        }

        if (simStateBg != null) simStateBg.color = stateBgColor;
        if (simCenterTitle != null) simCenterTitle.text = viewMode == SimulationViewMode.RobotCamera ? "?? ???" : viewMode == SimulationViewMode.Scene3D ? "3?? ??" : "??";
        if (simCenterSub != null) simCenterSub.text = sub;

        RenderTexture robotTexture = simulationManager != null ? simulationManager.robotViewDebugTexture : null;
        bool showRobotTexture = viewMode == SimulationViewMode.RobotCamera && robotTexture != null;
        if (simRobotView != null) {
            simRobotView.texture = showRobotTexture ? robotTexture : null;
            simRobotView.enabled = showRobotTexture;
        }

        if (simMapValue != null) simMapValue.text = environmentLabel;
        if (simLightValue != null) simLightValue.text = lightingManager != null && lightingManager.activeProfile != null ? lightingManager.activeProfile.displayName : "??";
        if (simLiquidValue != null) simLiquidValue.text = SelectedLiquidLabel() + " ?? " + ResolveActiveLiquidCount() + "?";
        if (simFloorValue != null) simFloorValue.text = floorSurfaceLabel;

        if (simProgressFill != null) simProgressFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
        if (simProgressText != null) simProgressText.text = Mathf.RoundToInt(progress * 100f).ToString() + "%";

        RefreshViewButtons();
        RefreshLogs(state);
    }

    void RefreshResultPage()
    {
        RobotViewSegmentationResult segmentationResult = ResolveSegmentationResult();
        RobotViewSegmentationMetrics metrics = segmentationResult != null ? segmentationResult.metrics : null;

        if (resultConditionText != null) {
            resultConditionText.text = "?? ??: " + environmentLabel + " | ?? " + (lightingManager != null && lightingManager.activeProfile != null ? lightingManager.activeProfile.displayName : "??") + " | ?? " + SelectedLiquidLabel() + " | ?? " + floorSurfaceLabel + " | " + ResolveModelLabel(segmentationResult);
        }

        SetMetric(resultMiouText, metrics != null ? metrics.meanIou : demoMiou, "0.00");
        SetMetric(resultPrecisionText, metrics != null ? metrics.precision : demoPrecision, "0.00");
        SetMetric(resultRecallText, metrics != null ? metrics.recall : demoRecall, "0.00");
        SetMetric(resultF1Text, metrics != null ? metrics.f1Score : demoF1, "0.00");
        SetMetric(resultFpsText, metrics != null ? metrics.fps : demoFps, "0");
        if (resultCoverageText != null) resultCoverageText.text = Mathf.RoundToInt(demoCoverage * 100f).ToString() + "%";

        int success = demoSuccessCount;
        int missed = demoMissedCount;
        int falsePositive = demoFalsePositiveCount;
        if (segmentationResult != null) {
            success = segmentationResult.detectionStatus == "Success" ? 1 : 0;
            missed = segmentationResult.detectionStatus == "Missed" ? 1 : 0;
            falsePositive = segmentationResult.detectionStatus == "FalsePositive" ? 1 : 0;
        }

        if (resultSuccessText != null) resultSuccessText.text = success.ToString();
        if (resultMissedText != null) resultMissedText.text = missed.ToString();
        if (resultFalsePositiveText != null) resultFalsePositiveText.text = falsePositive.ToString();
        if (resultElapsedText != null) resultElapsedText.text = demoElapsedTimeLabel;
        if (resultCapturesText != null) resultCapturesText.text = demoCapturedFrames.ToString();
        if (resultSeedText != null) resultSeedText.text = demoScenarioSeedLabel;
    }

    void RefreshPageVisibility()
    {
        if (setupRoot != null) setupRoot.SetActive(page == PresentationPage.Setup);
        if (simRoot != null) simRoot.SetActive(page == PresentationPage.Simulation);
        if (resultRoot != null) resultRoot.SetActive(page == PresentationPage.Result);

        if (page == PresentationPage.Setup) {
            SetPageTexts("W-01", "Setup - ????? ??", "Setup");
        }
        else if (page == PresentationPage.Simulation) {
            SetPageTexts("W-02", "Simulation - ?? ? (Exploring)", "Simulation");
        }
        else {
            SetPageTexts("W-05", "Result - ?? ?? ??", "Result");
        }
    }

    void SetPageTexts(string tag, string title, string windowTitle)
    {
        if (sectionTagText != null) sectionTagText.text = tag;
        if (sectionTitleText != null) sectionTitleText.text = title;
        if (windowTitleText != null) windowTitleText.text = windowTitle;
    }

    void RefreshLogs(string state)
    {
        if (simLogRows.Count < 4) {
            return;
        }

        simLogRows[0].text = Badge("??") + " (x:12,y:34)";
        simLogRows[1].text = Badge("??") + " (x:8,y:21)";
        simLogRows[2].text = "?? ?? ?...";
        simLogRows[3].text = "??: " + state;
    }

    string Badge(string label)
    {
        return "[" + label + "]";
    }

    void RefreshChips(List<Image> chips, int activeIndex)
    {
        for (int i = 0; i < chips.Count; i++) {
            bool active = i == activeIndex;
            chips[i].color = active ? ChipActive : Surface;
            Text text = chips[i].GetComponentInChildren<Text>(true);
            if (text != null) text.color = active ? Color.white : TextSecondary;
        }
    }

    void RefreshNightToggle()
    {
        if (nightModeTrack != null) {
            nightModeTrack.color = setupNightModeEnabled ? ChipActive : new Color(0f, 0f, 0f, 0.14f);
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
        if (text != null) text.color = TextSecondary;
    }

    void SetMetric(Text text, float value, string format)
    {
        if (text != null) text.text = value.ToString(format);
    }

    void SyncInferenceLabels()
    {
        if (segmentationDetector == null) {
            segmentationDetector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        }

        RobotViewSegmentationSentisConfig config = segmentationDetector != null ? segmentationDetector.config : null;
        if (config == null) {
            return;
        }

        modelFileName = config.modelAsset != null ? config.modelType + ": " + config.modelAsset.name + ".onnx" : config.modelType + ": ONNX not assigned";
        Vector2Int resolution = segmentationDetector != null && segmentationDetector.RuntimeInputResolution.x > 0 ? segmentationDetector.RuntimeInputResolution : config.inputResolution;
        inputResolutionLabel = resolution.x + " x " + resolution.y;
    }

    RobotViewSegmentationResult ResolveSegmentationResult()
    {
        if (simulationManager != null && simulationManager.LatestSegmentationResult != null) {
            return simulationManager.LatestSegmentationResult;
        }

        return segmentationDetector != null ? segmentationDetector.LatestResult : null;
    }

    string ResolveModelLabel(RobotViewSegmentationResult segmentationResult)
    {
        if (segmentationResult != null && !string.IsNullOrWhiteSpace(segmentationResult.modelFileName)) {
            return segmentationResult.modelType + ": " + segmentationResult.modelFileName;
        }

        return modelFileName;
    }

    string SelectedLiquidLabel()
    {
        if (liquidLabels == null || liquidLabels.Length == 0) {
            return "??";
        }

        return liquidLabels[Mathf.Clamp(selectedLiquidIndex, 0, liquidLabels.Length - 1)];
    }

    int ResolveActiveLiquidCount()
    {
        try {
            int liquidCount = GameObject.FindGameObjectsWithTag("Liquid").Length;
            return liquidCount > 0 ? liquidCount : configuredLiquidCount;
        }
        catch (UnityException) {
            return configuredLiquidCount;
        }
    }

    void OnStartClicked()
    {
        simulationManager?.InitializeScenario();
        SetPage(PresentationPage.Simulation);
    }

    void SetPage(PresentationPage nextPage)
    {
        page = nextPage;
        RefreshPageVisibility();
    }

    void SetViewMode(SimulationViewMode nextViewMode)
    {
        viewMode = nextViewMode;
        RefreshSimulationPage();
    }

    void SetVisible(bool visible)
    {
        isVisible = visible;
        if (canvasRoot != null) {
            canvasRoot.SetActive(visible);
        }
    }

    RectTransform CreatePanel(Transform parent, string title, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform panel = CreateRect(title.Replace(" ", "") + "Panel", parent);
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
        CreateText("Label", rect, label, 11, TextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(rect.GetComponentInChildren<Text>().rectTransform);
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
        sliderRect.offsetMax = new Vector2(-38f, 5f);
        AddImage(sliderRect.gameObject, new Color(0f, 0f, 0f, 0.12f));

        RectTransform fillArea = CreateRect("Fill Area", sliderRect);
        Stretch(fillArea);
        RectTransform fill = CreateRect("Fill", fillArea);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        AddImage(fill.gameObject, ChipActive);

        RectTransform handleArea = CreateRect("Handle Slide Area", sliderRect);
        Stretch(handleArea);
        RectTransform handle = CreateRect("Handle", handleArea);
        handle.anchorMin = handle.anchorMax = new Vector2(0f, 0.5f);
        handle.pivot = new Vector2(0.5f, 0.5f);
        handle.sizeDelta = new Vector2(10f, 10f);
        Image handleImage = AddImage(handle.gameObject, ChipActive, true);

        Slider slider = sliderRect.gameObject.AddComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = value;
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.onValueChanged.AddListener(onChanged);

        valueText = CreateText("SliderValue", row, "", 10, TextSecondary, TextAnchor.MiddleRight, new Vector2(-34f, -2f), new Vector2(0f, -18f));
    }

    void CreateChipRow(RectTransform parent, string[] labels, float y, List<Image> chips, System.Action<int> onClick, float minWidth = 52f)
    {
        chips.Clear();
        if (labels == null) {
            return;
        }

        float x = 12f;
        for (int i = 0; i < labels.Length; i++) {
            float width = Mathf.Max(minWidth, labels[i].Length * 8f + 18f);
            RectTransform chip = CreateRect("Chip_" + i, parent);
            chip.anchorMin = new Vector2(0f, 1f);
            chip.anchorMax = new Vector2(0f, 1f);
            chip.pivot = new Vector2(0f, 1f);
            chip.sizeDelta = new Vector2(width, 24f);
            chip.anchoredPosition = new Vector2(x, -y);
            x += width + 6f;

            Image image = AddImage(chip.gameObject, Surface, true);
            AddOutline(chip.gameObject, Border, new Vector2(0.7f, -0.7f));
            chips.Add(image);

            int captured = i;
            Button button = chip.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => onClick(captured));

            Text text = CreateText("Label", chip, labels[i], 10, TextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            Stretch(text.rectTransform);
        }
    }

    void CreateToggle(RectTransform parent, float y, out Image trackImage, System.Action onClick)
    {
        RectTransform track = CreateRect("Toggle", parent);
        track.anchorMin = track.anchorMax = new Vector2(1f, 1f);
        track.pivot = new Vector2(1f, 1f);
        track.sizeDelta = new Vector2(28f, 14f);
        track.anchoredPosition = new Vector2(-12f, -y + 1f);
        trackImage = AddImage(track.gameObject, new Color(0f, 0f, 0f, 0.14f), true);

        RectTransform knob = CreateRect("Knob", track);
        knob.anchorMin = knob.anchorMax = new Vector2(0f, 0.5f);
        knob.pivot = new Vector2(0f, 0.5f);
        knob.sizeDelta = new Vector2(10f, 10f);
        knob.anchoredPosition = new Vector2(2f, 0f);
        AddImage(knob.gameObject, Color.white);

        Button button = track.gameObject.AddComponent<Button>();
        button.targetGraphic = trackImage;
        button.onClick.AddListener(() => onClick());
    }

    Text CreateInfoRow(RectTransform parent, int row, string label, string value)
    {
        float y = 40f + row * 24f;
        AddHorizontalLine(parent, y + 20f);
        CreateText("Key_" + label, parent, label, 10, TextSecondary, TextAnchor.MiddleLeft, new Vector2(12f, -y), new Vector2(104f, -y - 20f));
        return CreateText("Value_" + label, parent, value, 10, TextPrimary, TextAnchor.MiddleRight, new Vector2(-110f, -y), new Vector2(-12f, -y - 20f));
    }

    Text CreateMetric(RectTransform parent, int col, int row, string label)
    {
        RectTransform card = CreateRect("Metric_" + label, parent);
        card.anchorMin = new Vector2(col / 3f, 1f);
        card.anchorMax = new Vector2((col + 1) / 3f, 1f);
        card.pivot = new Vector2(0.5f, 1f);
        card.offsetMin = new Vector2(4f, -62f - row * 68f);
        card.offsetMax = new Vector2(-4f, -4f - row * 68f);
        AddImage(card.gameObject, Chrome);

        CreateText("MetricLabel", card, label, 9, TextTertiary, TextAnchor.UpperCenter, new Vector2(0f, -10f), new Vector2(0f, -26f));
        return CreateText("MetricValue", card, "-", 18, TextPrimary, TextAnchor.MiddleCenter, new Vector2(0f, -26f), new Vector2(0f, -56f));
    }

    RectTransform CreateFooter(RectTransform parent)
    {
        RectTransform footer = CreateRect("Footer", parent);
        footer.anchorMin = new Vector2(0f, 0f);
        footer.anchorMax = new Vector2(1f, 0f);
        footer.pivot = new Vector2(0.5f, 0f);
        footer.sizeDelta = new Vector2(0f, 48f);
        AddImage(footer.gameObject, Surface);
        AddTopLine(footer, Border);
        return footer;
    }

    Button CreatePrimaryButton(Transform parent, string label, Vector2 anchoredPosition, float width)
    {
        RectTransform rect = CreateRect("Primary_" + label, parent);
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.sizeDelta = new Vector2(width, 34f);
        rect.anchoredPosition = anchoredPosition;
        Image image = AddImage(rect.gameObject, ChipActive, true);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Text text = CreateText("Label", rect, label, 12, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(text.rectTransform);
        return button;
    }

    Button CreateSmallButton(Transform parent, string label, Vector2 anchoredPosition, bool anchorRight = false, float width = 54f)
    {
        RectTransform rect = CreateRect("Small_" + label, parent);
        rect.anchorMin = rect.anchorMax = anchorRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        rect.pivot = anchorRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(width, 24f);
        rect.anchoredPosition = anchoredPosition;
        Image image = AddImage(rect.gameObject, Surface, true);
        AddOutline(rect.gameObject, Border, new Vector2(0.6f, -0.6f));
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Text text = CreateText("Label", rect, label, 10, TextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(text.rectTransform);
        return button;
    }

    RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    Text CreateText(string name, Transform parent, string text, int size, Color color, TextAnchor alignment, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rect = CreateRect(name, parent);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(offsetMin.x, offsetMax.y);
        rect.offsetMax = new Vector2(offsetMax.x, offsetMin.y);

        Text uiText = rect.gameObject.AddComponent<Text>();
        uiText.font = font;
        uiText.fontSize = size;
        uiText.color = color;
        uiText.alignment = alignment;
        uiText.raycastTarget = false;
        uiText.text = text;
        return uiText;
    }

    Image AddImage(GameObject go, Color color, bool raycastTarget = false)
    {
        Image image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycastTarget;
        return image;
    }

    Outline AddOutline(GameObject go, Color color)
    {
        return AddOutline(go, color, new Vector2(1f, -1f));
    }

    Outline AddOutline(GameObject go, Color color, Vector2 distance)
    {
        Outline outline = go.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = distance;
        return outline;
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

    void AddTopLine(RectTransform parent, Color color)
    {
        RectTransform line = CreateRect("TopLine", parent);
        line.anchorMin = new Vector2(0f, 1f);
        line.anchorMax = new Vector2(1f, 1f);
        line.offsetMin = new Vector2(0f, -1f);
        line.offsetMax = Vector2.zero;
        AddImage(line.gameObject, color);
    }

    void AddBottomLine(RectTransform parent, Color color)
    {
        RectTransform line = CreateRect("BottomLine", parent);
        line.anchorMin = Vector2.zero;
        line.anchorMax = new Vector2(1f, 0f);
        line.offsetMin = Vector2.zero;
        line.offsetMax = new Vector2(0f, 1f);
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





