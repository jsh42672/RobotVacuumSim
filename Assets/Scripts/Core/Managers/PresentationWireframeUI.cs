using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PresentationWireframeUI : MonoBehaviour
{
    enum PresentationPage { Setup, Simulation, Result }
    enum SimulationViewMode { TopView, Scene3D, RobotCamera }

    [Header("Auto Bootstrap")]
    public bool autoBindSceneReferences = true;
    public bool visibleOnStart = false;
    public bool startOnSetupPage = true;

    [Header("Shortcuts")]
    public KeyCode toggleOverlayKey = KeyCode.F10;
    public KeyCode setupPageKey = KeyCode.Alpha1;
    public KeyCode simulationPageKey = KeyCode.Alpha2;
    public KeyCode resultPageKey = KeyCode.Alpha3;
    public KeyCode cycleSimulationViewKey = KeyCode.F4;

    [Header("Scene References")]
    public SimulationManager simulationManager;
    public RobotController robotController;
    public LightingManager lightingManager;

    [Header("Setup Values")]
    public string modelFileName = "SegFormer.onnx";
    public string inputResolutionLabel = "512 × 512";
    public string environmentLabel = "맵 A (실내)";
    public string floorSurfaceLabel = "타일";
    public string[] liquidLabels = { "물", "우유", "꿀", "알로에" };
    public int selectedLiquidIndex = 0;
    [Range(1, 5)] public int configuredLiquidCount = 3;
    [Range(0f, 1f)] public float setupLightIntensity01 = 0.4f;
    [Range(0f, 1f)] public float setupLightTemperature01 = 0.6f;
    public bool setupUseFixedLightPosition = true;
    public bool setupSensitiveModeEnabled = false;
    public bool setupUseRandomLiquidPlacement = true;
    public bool setupUseRandomLiquidShape = true;

    [Header("Result Demo Values")]
    public float demoMiou = 0.82f;
    public float demoPrecision = 0.87f;
    public float demoRecall = 0.79f;
    public float demoF1 = 0.83f;
    public float demoFps = 24f;
    [Range(0f, 1f)] public float demoCoverage = 0.55f;
    public int demoSuccessCount = 2;
    public int demoMissedCount = 1;
    public int demoFalsePositiveCount = 0;
    public string demoElapsedTimeLabel = "1m 24s";
    public int demoCapturedFrames = 842;
    public string demoScenarioSeedLabel = "#0042";

    // ── Colors ──────────────────────────────────────────────────────────────
    static readonly Color CBg      = new(0.965f, 0.960f, 0.952f, 0.97f);
    static readonly Color CSurface = new(1f, 1f, 1f, 1f);
    static readonly Color CPanel   = new(0.985f, 0.984f, 0.980f, 1f);
    static readonly Color CAccent  = new(0.16f, 0.44f, 0.90f, 1f);
    static readonly Color CDark    = new(0.08f, 0.08f, 0.08f, 1f);
    static readonly Color CMuted   = new(0.90f, 0.89f, 0.87f, 1f);
    static readonly Color CLine    = new(0f, 0f, 0f, 0.08f);
    static readonly Color CTextPri = new(0.10f, 0.10f, 0.10f, 1f);
    static readonly Color CTextSec = new(0.50f, 0.50f, 0.50f, 1f);
    static readonly Color CTextTri = new(0.65f, 0.65f, 0.65f, 1f);
    static readonly Color CGreen   = new(0.12f, 0.55f, 0.18f, 1f);
    static readonly Color COrange  = new(0.68f, 0.40f, 0.05f, 1f);
    static readonly Color CBlue    = new(0.09f, 0.37f, 0.64f, 1f);

    // ── Runtime state ───────────────────────────────────────────────────────
    PresentationPage _page = PresentationPage.Setup;
    SimulationViewMode _viewMode = SimulationViewMode.TopView;
    bool _isVisible;
    Font _font;

    // Canvas
    GameObject _canvasRoot;
    RectTransform _screenBody;

    // Tabs / page header
    Text _pageTagText, _pageTitleText;
    Button _tabSetup, _tabSim, _tabResult;

    // Page roots
    GameObject _setupRoot, _simRoot, _resultRoot;

    // ── Setup page ──────────────────────────────────────────────────────────
    Text _startBtnLabel;
    Slider _sliderLightIntensity, _sliderLightTemp, _sliderLiquidCount;
    Text _lblLightIntensityVal, _lblLightTempVal, _lblLiquidCountVal;
    readonly List<Image> _chipsLightPos  = new();
    readonly List<Image> _chipsLiquidType = new();
    readonly List<Image> _chipsPlacement = new();
    readonly List<Image> _chipsShape     = new();
    Image _sensitiveTrack;

    // ── Simulation page ─────────────────────────────────────────────────────
    Text _simStatePill, _simPlaceholderTitle, _simPlaceholderSub;
    Text _simProgressText, _simMapVal, _simLightVal, _simLiquidVal;
    Image _simStatePillBg, _simProgressFill;
    RawImage _simRobotCamImage;
    readonly List<Text> _simLogTexts = new();
    Button _btnTopView, _btnScene3D, _btnRobotCam;

    // ── Result page ─────────────────────────────────────────────────────────
    Text _resultCondition;
    Text _resultMiou, _resultPrecision, _resultRecall, _resultF1, _resultFps, _resultCoverage;
    Text _resultDetSummary, _resultElapsed, _resultCaptures, _resultSeed;

    // ════════════════════════════════════════════════════════════════════════
    // Bootstrap
    // ════════════════════════════════════════════════════════════════════════

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!Application.isPlaying) return;
        if (FindAnyObjectByType<PresentationWireframeUI>() != null) return;
        SimulationManager sim = FindAnyObjectByType<SimulationManager>();
        if (sim == null) return;
        sim.gameObject.AddComponent<PresentationWireframeUI>();
    }

    void Awake()
    {
        if (autoBindSceneReferences) BindRefs();
    }

    void Start()
    {
        _page = startOnSetupPage ? PresentationPage.Setup : PresentationPage.Simulation;
        BuildUi();
        SetVisible(visibleOnStart);
        RefreshAll();
    }

    void Update()
    {
        if (Input.GetKeyDown(toggleOverlayKey))  SetVisible(!_isVisible);
        if (!_isVisible) return;

        if (Input.GetKeyDown(setupPageKey))      SetPage(PresentationPage.Setup);
        if (Input.GetKeyDown(simulationPageKey)) SetPage(PresentationPage.Simulation);
        if (Input.GetKeyDown(resultPageKey))     SetPage(PresentationPage.Result);

        if (Input.GetKeyDown(cycleSimulationViewKey)) {
            _viewMode = (SimulationViewMode)(((int)_viewMode + 1) % 3);
            RefreshViewModeButtons();
            RefreshSimPage();
        }

        RefreshAll();
    }

    void BindRefs()
    {
        if (simulationManager == null) simulationManager = FindAnyObjectByType<SimulationManager>();
        if (robotController   == null) robotController   = FindAnyObjectByType<RobotController>();
        if (lightingManager   == null) lightingManager   = FindAnyObjectByType<LightingManager>();
    }

    // ════════════════════════════════════════════════════════════════════════
    // Build UI
    // ════════════════════════════════════════════════════════════════════════

    void BuildUi()
    {
        if (_canvasRoot != null) return;
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        _canvasRoot = new GameObject("PresentationWireframeUI",
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        DontDestroyOnLoad(_canvasRoot);

        Canvas canvas = _canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1200;

        CanvasScaler scaler = _canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Dim backdrop
        RectTransform backdrop = MkRect("Backdrop", _canvasRoot.transform);
        Stretch(backdrop);
        AddImg(backdrop.gameObject, new Color(0f, 0f, 0f, 0.38f));

        // Frame card
        RectTransform frame = MkRect("Frame", _canvasRoot.transform);
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
        frame.sizeDelta = new Vector2(1120f, 760f);
        Image frameImg = AddImg(frame.gameObject, CBg);
        AddOutline(frame.gameObject, new Color(0f, 0f, 0f, 0.18f));

        BuildHeader(frame);
        BuildTabRow(frame);
        BuildPageMeta(frame);
        BuildScreenArea(frame);

        BuildSetupPage();
        BuildSimPage();
        BuildResultPage();
    }

    void BuildHeader(RectTransform frame)
    {
        RectTransform h = MkRect("Header", frame);
        h.anchorMin = new Vector2(0f, 1f);
        h.anchorMax = new Vector2(1f, 1f);
        h.pivot     = new Vector2(0.5f, 1f);
        h.sizeDelta = new Vector2(0f, 96f);
        h.anchoredPosition = Vector2.zero;

        // Left accent bar
        RectTransform accent = MkRect("Accent", h);
        accent.anchorMin = new Vector2(0f, 0f);
        accent.anchorMax = new Vector2(0f, 1f);
        accent.offsetMin = Vector2.zero;
        accent.offsetMax = new Vector2(4f, 0f);
        AddImg(accent.gameObject, CAccent);

        MkText("DocLabel",  h, "ROBOT VACUUM LIQUID DETECTION", 13, CTextTri,  TextAnchor.UpperLeft,  new Vector2(20f, -14f), new Vector2(-20f, -34f));
        MkText("DocTitle",  h, "Unity 시연용 발표 UI",             30, CTextPri,  TextAnchor.UpperLeft,  new Vector2(20f, -38f), new Vector2(-20f, -76f));
        MkText("DocSub",    h, "Setup / Simulation / Result 화면 발표 시연",
                                                                  14, CTextSec, TextAnchor.UpperLeft,  new Vector2(20f, -74f), new Vector2(-20f, -96f));

        // Bottom separator line
        RectTransform line = MkRect("Line", h);
        line.anchorMin = new Vector2(0f, 0f);
        line.anchorMax = new Vector2(1f, 0f);
        line.offsetMin = new Vector2(0f, -1f);
        line.offsetMax = new Vector2(0f, 0f);
        AddImg(line.gameObject, CLine);
    }

    void BuildTabRow(RectTransform frame)
    {
        RectTransform row = MkRect("Tabs", frame);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot     = new Vector2(0.5f, 1f);
        row.sizeDelta = new Vector2(0f, 44f);
        row.anchoredPosition = new Vector2(0f, -96f);
        AddImg(row.gameObject, new Color(0.945f, 0.94f, 0.93f, 1f));

        _tabSetup  = MkTabBtn(row, "Setup",      new Vector2(0f,    0f), 0);
        _tabSim    = MkTabBtn(row, "Simulation", new Vector2(120f,  0f), 1);
        _tabResult = MkTabBtn(row, "Result",     new Vector2(268f,  0f), 2);

        _tabSetup.onClick.AddListener(()  => SetPage(PresentationPage.Setup));
        _tabSim.onClick.AddListener(()    => SetPage(PresentationPage.Simulation));
        _tabResult.onClick.AddListener(() => SetPage(PresentationPage.Result));
    }

    void BuildPageMeta(RectTransform frame)
    {
        RectTransform meta = MkRect("Meta", frame);
        meta.anchorMin = new Vector2(0f, 1f);
        meta.anchorMax = new Vector2(1f, 1f);
        meta.pivot     = new Vector2(0.5f, 1f);
        meta.sizeDelta = new Vector2(0f, 48f);
        meta.anchoredPosition = new Vector2(0f, -140f);

        _pageTagText   = MkText("Tag",   meta, "", 12, CTextTri, TextAnchor.UpperLeft,  new Vector2(20f, -6f),  new Vector2(-20f, -24f));
        _pageTitleText = MkText("Title", meta, "", 22, CTextPri, TextAnchor.UpperLeft,  new Vector2(20f, -22f), new Vector2(-20f, -46f));
    }

    void BuildScreenArea(RectTransform frame)
    {
        RectTransform screen = MkRect("Screen", frame);
        screen.anchorMin = new Vector2(0f, 0f);
        screen.anchorMax = new Vector2(1f, 1f);
        screen.offsetMin = new Vector2(20f, 56f);
        screen.offsetMax = new Vector2(-20f, -190f);
        AddImg(screen.gameObject, CSurface);
        AddOutline(screen.gameObject, CLine);

        // Window chrome bar
        RectTransform bar = MkRect("Bar", screen);
        bar.anchorMin = new Vector2(0f, 1f);
        bar.anchorMax = new Vector2(1f, 1f);
        bar.pivot     = new Vector2(0.5f, 1f);
        bar.sizeDelta = new Vector2(0f, 30f);
        AddImg(bar.gameObject, CMuted);

        for (int i = 0; i < 3; i++) {
            RectTransform dot = MkRect($"D{i}", bar);
            dot.anchorMin = dot.anchorMax = new Vector2(0f, 0.5f);
            dot.pivot     = new Vector2(0f, 0.5f);
            dot.sizeDelta = new Vector2(9f, 9f);
            dot.anchoredPosition = new Vector2(12f + i * 14f, 0f);
            AddImg(dot.gameObject, new Color(0f, 0f, 0f, 0.14f + i * 0.04f));
        }

        MkText("BarTitle", bar, "Presentation Demo", 13, CTextSec, TextAnchor.MiddleLeft, new Vector2(58f, -2f), new Vector2(-16f, -28f));

        _screenBody = MkRect("Body", screen);
        _screenBody.anchorMin = new Vector2(0f, 0f);
        _screenBody.anchorMax = new Vector2(1f, 1f);
        _screenBody.offsetMin = new Vector2(14f, 14f);
        _screenBody.offsetMax = new Vector2(-14f, -42f);
    }

    // ════════════════════════════════════════════════════════════════════════
    // Setup Page
    // ════════════════════════════════════════════════════════════════════════

    void BuildSetupPage()
    {
        _setupRoot = MkRect("SetupPage", _screenBody).gameObject;
        Stretch(_setupRoot.GetComponent<RectTransform>());

        RectTransform root = _setupRoot.GetComponent<RectTransform>();

        // ── Left column: 환경 및 조명 ─────────────────────────────────────
        RectTransform leftPanel = MkSectionPanel(root, "환경 및 조명", new Vector2(0f, 0f), new Vector2(0.49f, 1f));

        float yOff = 42f;

        MkFieldLabel(leftPanel, "환경 맵", yOff);
        yOff += 22f;
        MkDisplayField(leftPanel, environmentLabel, yOff); yOff += 34f;

        MkFieldLabel(leftPanel, "바닥 재질", yOff); yOff += 22f;
        MkDisplayField(leftPanel, floorSurfaceLabel, yOff); yOff += 34f;

        MkDivider(leftPanel, yOff); yOff += 14f;

        MkFieldLabel(leftPanel, "조명 밝기", yOff); yOff += 20f;
        (_sliderLightIntensity, _lblLightIntensityVal) = MkSlider(leftPanel, yOff, setupLightIntensity01,
            v => { setupLightIntensity01 = v; RefreshSliderLabel(_lblLightIntensityVal, v, null); });
        yOff += 30f;

        MkFieldLabel(leftPanel, "색온도", yOff); yOff += 20f;
        (_sliderLightTemp, _lblLightTempVal) = MkSlider(leftPanel, yOff, setupLightTemperature01,
            v => { setupLightTemperature01 = v; RefreshSliderLabel(_lblLightTempVal, v, null); });
        yOff += 30f;

        MkDivider(leftPanel, yOff); yOff += 14f;

        MkFieldLabel(leftPanel, "조명 위치", yOff); yOff += 22f;
        MkChipRow(leftPanel, new[] { "고정", "랜덤" }, yOff, _chipsLightPos,
            i => { setupUseFixedLightPosition = (i == 0); RefreshChips(_chipsLightPos, i); });
        yOff += 30f;

        MkFieldLabel(leftPanel, "민감 모드", yOff);
        MkToggleRow(leftPanel, yOff, setupSensitiveModeEnabled,
            out _sensitiveTrack, () => {
                setupSensitiveModeEnabled = !setupSensitiveModeEnabled;
                RefreshSensitiveToggle();
            });

        // ── Right column: 모델 및 액체 ────────────────────────────────────
        RectTransform rightPanel = MkSectionPanel(root, "모델 및 액체", new Vector2(0.51f, 0f), new Vector2(1f, 1f));

        yOff = 42f;

        MkFieldLabel(rightPanel, "모델 파일", yOff); yOff += 22f;
        MkDisplayField(rightPanel, modelFileName, yOff); yOff += 34f;

        MkFieldLabel(rightPanel, "입력 해상도", yOff); yOff += 22f;
        MkDisplayField(rightPanel, inputResolutionLabel, yOff); yOff += 34f;

        MkDivider(rightPanel, yOff); yOff += 14f;

        MkFieldLabel(rightPanel, "액체 종류", yOff); yOff += 22f;
        MkChipRow(rightPanel, liquidLabels, yOff, _chipsLiquidType,
            i => { selectedLiquidIndex = i; RefreshChips(_chipsLiquidType, i); });
        yOff += 30f;

        MkFieldLabel(rightPanel, "액체 개수", yOff); yOff += 20f;
        (_sliderLiquidCount, _lblLiquidCountVal) = MkSlider(rightPanel, yOff, Mathf.InverseLerp(1f, 5f, configuredLiquidCount),
            v => {
                configuredLiquidCount = Mathf.RoundToInt(Mathf.Lerp(1f, 5f, v));
                RefreshSliderLabel(_lblLiquidCountVal, v, $"{configuredLiquidCount}개");
            });
        yOff += 30f;

        MkDivider(rightPanel, yOff); yOff += 14f;

        MkFieldLabel(rightPanel, "배치 방식", yOff); yOff += 22f;
        MkChipRow(rightPanel, new[] { "고정", "랜덤" }, yOff, _chipsPlacement,
            i => { setupUseRandomLiquidPlacement = (i == 1); RefreshChips(_chipsPlacement, i); });
        yOff += 30f;

        MkFieldLabel(rightPanel, "액체 형상", yOff); yOff += 22f;
        MkChipRow(rightPanel, new[] { "랜덤", "고정 A" }, yOff, _chipsShape,
            i => { setupUseRandomLiquidShape = (i == 0); RefreshChips(_chipsShape, i); });

        // ── Footer ────────────────────────────────────────────────────────
        RectTransform footer = MkFooter(root);
        MkText("HintText", footer, $"F10 숨기기  ·  1/2/3 탭 전환", 12, CTextTri, TextAnchor.MiddleLeft, new Vector2(16f, -4f), new Vector2(300f, -36f));
        Button startBtn = MkPrimaryButton(footer, "시연 시작  →", new Vector2(-20f, 0f));
        _startBtnLabel = startBtn.GetComponentInChildren<Text>();
        startBtn.onClick.AddListener(OnStartClicked);
    }

    // ════════════════════════════════════════════════════════════════════════
    // Simulation Page
    // ════════════════════════════════════════════════════════════════════════

    void BuildSimPage()
    {
        _simRoot = MkRect("SimulationPage", _screenBody).gameObject;
        Stretch(_simRoot.GetComponent<RectTransform>());
        RectTransform root = _simRoot.GetComponent<RectTransform>();

        // Scene area (left 71%)
        RectTransform sceneArea = MkRect("SceneArea", root);
        sceneArea.anchorMin = new Vector2(0f, 0f);
        sceneArea.anchorMax = new Vector2(0.71f, 1f);
        sceneArea.offsetMin = Vector2.zero;
        sceneArea.offsetMax = new Vector2(-8f, 0f);
        AddImg(sceneArea.gameObject, CPanel);
        AddOutline(sceneArea.gameObject, CLine);

        // Toolbar
        RectTransform toolbar = MkRect("Toolbar", sceneArea);
        toolbar.anchorMin = new Vector2(0f, 1f);
        toolbar.anchorMax = new Vector2(1f, 1f);
        toolbar.sizeDelta = new Vector2(0f, 36f);
        toolbar.anchoredPosition = Vector2.zero;
        AddImg(toolbar.gameObject, CMuted);

        _btnTopView  = MkSmallButton(toolbar, "탑뷰",    new Vector2(8f,  -6f));
        _btnScene3D  = MkSmallButton(toolbar, "3D뷰",    new Vector2(76f, -6f));
        _btnRobotCam = MkSmallButton(toolbar, "로봇 카메라", new Vector2(146f,-6f));
        _btnTopView.onClick.AddListener(()  => SetViewMode(SimulationViewMode.TopView));
        _btnScene3D.onClick.AddListener(()  => SetViewMode(SimulationViewMode.Scene3D));
        _btnRobotCam.onClick.AddListener(() => SetViewMode(SimulationViewMode.RobotCamera));

        // Viewport
        RectTransform viewport = MkRect("Viewport", sceneArea);
        viewport.anchorMin = new Vector2(0f, 0f);
        viewport.anchorMax = new Vector2(1f, 1f);
        viewport.offsetMin = new Vector2(12f, 50f);
        viewport.offsetMax = new Vector2(-12f, -50f);
        AddImg(viewport.gameObject, CMuted);

        RectTransform viewportContent = MkRect("ViewportContent", viewport);
        Stretch(viewportContent);
        _simRobotCamImage = viewportContent.gameObject.AddComponent<RawImage>();
        _simRobotCamImage.color = Color.white;
        _simRobotCamImage.raycastTarget = false;

        // Status pill
        RectTransform pill = MkRect("Pill", viewportContent);
        pill.anchorMin = new Vector2(0.5f, 1f);
        pill.anchorMax = new Vector2(0.5f, 1f);
        pill.pivot     = new Vector2(0.5f, 1f);
        pill.sizeDelta = new Vector2(120f, 28f);
        pill.anchoredPosition = new Vector2(0f, -14f);
        _simStatePillBg = AddImg(pill.gameObject, CBlue);
        _simStatePill = MkText("Lbl", pill, "대기", 14, Color.white, TextAnchor.MiddleCenter, new Vector2(0f, -2f), new Vector2(0f, -26f));

        _simPlaceholderTitle    = MkText("PH_T", viewportContent, "Top View",         20, CTextSec, TextAnchor.MiddleCenter, new Vector2(0f, -60f),  new Vector2(0f, -100f));
        _simPlaceholderSub      = MkText("PH_S", viewportContent, "발표용 시연 화면",     14, CTextTri, TextAnchor.MiddleCenter, new Vector2(0f, -110f), new Vector2(0f, -140f));

        // Right panel (29%)
        RectTransform right = MkRect("Right", root);
        right.anchorMin = new Vector2(0.71f, 0f);
        right.anchorMax = new Vector2(1f,    1f);
        right.offsetMin = new Vector2(8f, 0f);
        right.offsetMax = Vector2.zero;

        RectTransform condPanel = MkSectionPanelAnchored(right, "현재 조건", new Vector2(0f, 0.52f), new Vector2(1f, 1f));
        _simMapVal    = MkInfoRow(condPanel, 0, "맵",   "");
        _simLightVal  = MkInfoRow(condPanel, 1, "조명", "");
        _simLiquidVal = MkInfoRow(condPanel, 2, "액체", "");

        RectTransform logPanel = MkSectionPanelAnchored(right, "감지 로그", new Vector2(0f, 0f), new Vector2(1f, 0.48f));
        for (int i = 0; i < 4; i++) {
            Text t = MkText($"Log{i}", logPanel, "", 13, CTextSec, TextAnchor.UpperLeft,
                new Vector2(10f, -38f - i * 28f), new Vector2(-10f, -62f - i * 28f));
            _simLogTexts.Add(t);
        }

        // Footer
        RectTransform footer = MkFooter(root);
        MkText("ProgLbl", footer, "순회율", 12, CTextSec, TextAnchor.MiddleLeft, new Vector2(14f, -6f), new Vector2(60f, -34f));

        RectTransform progWrap = MkRect("ProgWrap", footer);
        progWrap.anchorMin = new Vector2(0f, 0.5f);
        progWrap.anchorMax = new Vector2(1f, 0.5f);
        progWrap.offsetMin = new Vector2(66f, -7f);
        progWrap.offsetMax = new Vector2(-230f, 7f);
        AddImg(progWrap.gameObject, CMuted);

        RectTransform fill = MkRect("Fill", progWrap);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0.38f, 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        _simProgressFill = AddImg(fill.gameObject, CDark);

        _simProgressText = MkText("ProgVal", footer, "38%", 12, CTextSec, TextAnchor.MiddleLeft,
            new Vector2(-174f, -6f), new Vector2(-126f, -34f));

        Button pauseBtn = MkSmallButton(footer, "일시정지", new Vector2(-116f, -6f), anchorRight: true);
        Button stopBtn  = MkSmallButton(footer, "중단",     new Vector2(-36f,  -6f), anchorRight: true);
        pauseBtn.onClick.AddListener(() => Time.timeScale = Mathf.Approximately(Time.timeScale, 0f) ? 1f : 0f);
        stopBtn.onClick.AddListener(()  => SetPage(PresentationPage.Result));
    }

    // ════════════════════════════════════════════════════════════════════════
    // Result Page
    // ════════════════════════════════════════════════════════════════════════

    void BuildResultPage()
    {
        _resultRoot = MkRect("ResultPage", _screenBody).gameObject;
        Stretch(_resultRoot.GetComponent<RectTransform>());
        RectTransform root = _resultRoot.GetComponent<RectTransform>();

        // Condition bar
        RectTransform condBar = MkRect("CondBar", root);
        condBar.anchorMin = new Vector2(0f, 1f);
        condBar.anchorMax = new Vector2(1f, 1f);
        condBar.pivot     = new Vector2(0.5f, 1f);
        condBar.sizeDelta = new Vector2(0f, 32f);
        condBar.anchoredPosition = new Vector2(0f, -4f);
        AddImg(condBar.gameObject, CMuted);
        _resultCondition = MkText("Txt", condBar, "", 12, CTextSec, TextAnchor.MiddleLeft, new Vector2(12f, -2f), new Vector2(-12f, -30f));

        // Metrics grid (2 rows × 3 cols)
        RectTransform grid = MkRect("Grid", root);
        grid.anchorMin = new Vector2(0f, 1f);
        grid.anchorMax = new Vector2(1f, 1f);
        grid.pivot     = new Vector2(0.5f, 1f);
        grid.sizeDelta = new Vector2(0f, 196f);
        grid.anchoredPosition = new Vector2(0f, -44f);

        _resultMiou      = MkMetricCard(grid, 0, 0, "mIoU");
        _resultPrecision = MkMetricCard(grid, 1, 0, "Precision");
        _resultRecall    = MkMetricCard(grid, 2, 0, "Recall");
        _resultF1        = MkMetricCard(grid, 0, 1, "F1-Score");
        _resultFps       = MkMetricCard(grid, 1, 1, "FPS");
        _resultCoverage  = MkMetricCard(grid, 2, 1, "Coverage");

        // Lower panels
        RectTransform lower = MkRect("Lower", root);
        lower.anchorMin = new Vector2(0f, 0f);
        lower.anchorMax = new Vector2(1f, 1f);
        lower.offsetMin = new Vector2(0f, 50f);
        lower.offsetMax = new Vector2(0f, -254f);

        RectTransform leftP = MkSectionPanelAnchored(lower, "감지 통계", new Vector2(0f, 0f), new Vector2(0.48f, 1f));
        _resultDetSummary = MkInfoRow(leftP, 0, "성공", "");
        MkInfoRow(leftP, 1, "미탐지", "");
        MkInfoRow(leftP, 2, "오탐",   "");

        RectTransform rightP = MkSectionPanelAnchored(lower, "시연 정보", new Vector2(0.52f, 0f), new Vector2(1f, 1f));
        _resultElapsed  = MkInfoRow(rightP, 0, "총 시간", "");
        _resultCaptures = MkInfoRow(rightP, 1, "총 캡처", "");
        _resultSeed     = MkInfoRow(rightP, 2, "환경 시드", "");

        RectTransform footer = MkFooter(root);
        MkSmallButton(footer, "다시 실행", new Vector2(-118f, -6f), anchorRight: true)
            .onClick.AddListener(() => SetPage(PresentationPage.Setup));
        MkPrimaryButton(footer, "결과 저장", new Vector2(-20f, 0f))
            .onClick.AddListener(() => SetPage(PresentationPage.Setup));
    }

    // ════════════════════════════════════════════════════════════════════════
    // Refresh
    // ════════════════════════════════════════════════════════════════════════

    void RefreshAll()
    {
        if (_canvasRoot == null) return;
        RefreshSetupPage();
        RefreshSimPage();
        RefreshResultPage();
        RefreshPageVisibility();
        RefreshTabVisuals();
    }

    void RefreshSetupPage()
    {
        if (_startBtnLabel != null)
            _startBtnLabel.text = simulationManager != null ? "시연 시작  →" : "UI 시연 시작  →";

        RefreshChips(_chipsLightPos,    setupUseFixedLightPosition ? 0 : 1);
        RefreshChips(_chipsLiquidType,  selectedLiquidIndex);
        RefreshChips(_chipsPlacement,   setupUseRandomLiquidPlacement ? 1 : 0);
        RefreshChips(_chipsShape,       setupUseRandomLiquidShape     ? 0 : 1);
        RefreshSensitiveToggle();

        RefreshSliderLabel(_lblLightIntensityVal, setupLightIntensity01, null);
        RefreshSliderLabel(_lblLightTempVal,      setupLightTemperature01, null);
        RefreshSliderLabel(_lblLiquidCountVal,    Mathf.InverseLerp(1f, 5f, configuredLiquidCount), $"{configuredLiquidCount}개");
    }

    void RefreshSimPage()
    {
        if (_simRobotCamImage != null) {
            RenderTexture rt = simulationManager != null ? simulationManager.robotViewDebugTexture : null;
            bool showCam = _viewMode == SimulationViewMode.RobotCamera && rt != null;
            _simRobotCamImage.texture = showCam ? rt : null;
            _simRobotCamImage.enabled = showCam;
        }

        string state = "대기", sub = "발표용 시연 화면";
        Color pillColor = CBlue;
        float progress = demoCoverage;

        if (robotController != null) {
            switch (robotController.CurrentState) {
                case RobotController.RobotState.ExploringRandom:
                case RobotController.RobotState.StartupForward:
                case RobotController.RobotState.FollowWall:
                case RobotController.RobotState.AvoidObstacle:
                    state = "탐색 중";   sub = "NavMesh 기반 순찰 및 회피 주행";
                    pillColor = CGreen;  progress = Mathf.Max(progress, 0.38f); break;
                case RobotController.RobotState.DetectionPause:
                case RobotController.RobotState.RecordObservation:
                    state = "액체 감지"; sub = "감지 결과 확인 및 기록 중";
                    pillColor = COrange; progress = Mathf.Max(progress, 0.55f); break;
                case RobotController.RobotState.Recovering:
                    state = "탐색 재개"; sub = "기록 후 다음 경로 복귀";
                    pillColor = CBlue;   progress = Mathf.Max(progress, 0.70f); break;
            }
        }

        if (_simStatePill != null)    _simStatePill.text = state;
        if (_simStatePillBg != null)  _simStatePillBg.color = pillColor;
        if (_simPlaceholderTitle != null) _simPlaceholderTitle.text =
            _viewMode == SimulationViewMode.RobotCamera ? "Robot Camera View" :
            _viewMode == SimulationViewMode.Scene3D     ? "3D Scene View" : "Top View";
        if (_simPlaceholderSub != null) _simPlaceholderSub.text = sub;

        if (_simMapVal    != null) _simMapVal.text = environmentLabel;
        if (_simLightVal  != null) {
            string ln = lightingManager != null && lightingManager.activeProfile != null
                ? lightingManager.activeProfile.displayName : "기본 조명";
            _simLightVal.text = ln;
        }
        if (_simLiquidVal != null) {
            int cnt  = LiquidInstanceController.ActiveInstances?.Count ?? configuredLiquidCount;
            string n = (liquidLabels?.Length > 0) ? liquidLabels[Mathf.Clamp(selectedLiquidIndex, 0, liquidLabels.Length - 1)] : "물";
            _simLiquidVal.text = $"{n} {cnt}개";
        }

        if (_simProgressFill != null) {
            _simProgressFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
        }
        if (_simProgressText != null) _simProgressText.text = $"{Mathf.RoundToInt(progress * 100f)}%";

        RefreshSimLogs(state, robotController != null ? robotController.CurrentDebugSummary : "상태 정보 없음");
        RefreshViewModeButtons();
    }

    void RefreshSimLogs(string state, string detail)
    {
        if (_simLogTexts.Count < 4) return;
        int liquidCount = LiquidInstanceController.ActiveInstances?.Count ?? configuredLiquidCount;
        string lightName = lightingManager?.activeProfile?.displayName ?? "기본 조명";
        _simLogTexts[0].text = $"[상태] {state}";
        _simLogTexts[1].text = $"[주행] {detail}";
        _simLogTexts[2].text = $"[환경] 조명 {lightName} · 액체 {liquidCount}개";
        _simLogTexts[3].text = $"[UI] 1/2/3 탭 · {toggleOverlayKey} 숨기기";
    }

    void RefreshResultPage()
    {
        if (_resultCondition != null) {
            string lName = lightingManager?.activeProfile?.displayName ?? "기본";
            string lqName = (liquidLabels?.Length > 0) ? liquidLabels[Mathf.Clamp(selectedLiquidIndex, 0, liquidLabels.Length - 1)] : "물";
            _resultCondition.text = $"실험 조건: {environmentLabel}  ·  조명 {lName}  ·  {lqName} {configuredLiquidCount}개  ·  바닥 {floorSurfaceLabel}  ·  모델 {modelFileName}";
        }

        if (_resultMiou      != null) _resultMiou.text      = demoMiou.ToString("0.00");
        if (_resultPrecision != null) _resultPrecision.text  = demoPrecision.ToString("0.00");
        if (_resultRecall    != null) _resultRecall.text     = demoRecall.ToString("0.00");
        if (_resultF1        != null) _resultF1.text         = demoF1.ToString("0.00");
        if (_resultFps       != null) _resultFps.text        = demoFps.ToString("0");
        if (_resultCoverage  != null) _resultCoverage.text   = $"{Mathf.RoundToInt(demoCoverage * 100f)}%";

        RefreshInfoRowsInRoot(_resultRoot.transform);
    }

    void RefreshInfoRowsInRoot(Transform root)
    {
        foreach (Text t in root.GetComponentsInChildren<Text>(true)) {
            if (t.name == "Value_성공")    t.text = demoSuccessCount.ToString();
            if (t.name == "Value_미탐지")   t.text = demoMissedCount.ToString();
            if (t.name == "Value_오탐")     t.text = demoFalsePositiveCount.ToString();
            if (t.name == "Value_총 시간")  t.text = demoElapsedTimeLabel;
            if (t.name == "Value_총 캡처")  t.text = $"{demoCapturedFrames}장";
            if (t.name == "Value_환경 시드") t.text = demoScenarioSeedLabel;
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    // Page / View navigation
    // ════════════════════════════════════════════════════════════════════════

    void SetPage(PresentationPage p)
    {
        _page = p;
        RefreshPageVisibility();
        RefreshTabVisuals();
    }

    void SetViewMode(SimulationViewMode m)
    {
        _viewMode = m;
        RefreshViewModeButtons();
        RefreshSimPage();
    }

    void SetVisible(bool v)
    {
        _isVisible = v;
        _canvasRoot?.SetActive(v);
    }

    void RefreshPageVisibility()
    {
        if (_setupRoot  != null) _setupRoot.SetActive(_page == PresentationPage.Setup);
        if (_simRoot    != null) _simRoot.SetActive(  _page == PresentationPage.Simulation);
        if (_resultRoot != null) _resultRoot.SetActive(_page == PresentationPage.Result);

        if (_pageTagText == null) return;
        (_pageTagText.text, _pageTitleText.text) = _page switch {
            PresentationPage.Setup      => ("W-01",       "Setup  시뮬레이션 설정"),
            PresentationPage.Simulation => ("W-02 ~ W-04","Simulation  탐색 / 감지 / 완료"),
            _                           => ("W-05",       "Result  성능 지표 비교"),
        };
    }

    void RefreshTabVisuals()
    {
        RefreshTab(_tabSetup,   _page == PresentationPage.Setup);
        RefreshTab(_tabSim,     _page == PresentationPage.Simulation);
        RefreshTab(_tabResult,  _page == PresentationPage.Result);
    }

    void RefreshViewModeButtons()
    {
        RefreshSmallBtn(_btnTopView,  _viewMode == SimulationViewMode.TopView);
        RefreshSmallBtn(_btnScene3D,  _viewMode == SimulationViewMode.Scene3D);
        RefreshSmallBtn(_btnRobotCam, _viewMode == SimulationViewMode.RobotCamera);
    }

    void RefreshTab(Button b, bool active)
    {
        if (b == null) return;
        b.GetComponent<Image>().color = active ? CDark : new Color(0.945f, 0.94f, 0.93f, 1f);
        Text lbl = b.GetComponentInChildren<Text>(true);
        if (lbl) lbl.color = active ? Color.white : CTextSec;
    }

    void RefreshSmallBtn(Button b, bool active)
    {
        if (b == null) return;
        b.GetComponent<Image>().color = active ? CDark : CMuted;
        Text lbl = b.GetComponentInChildren<Text>(true);
        if (lbl) lbl.color = active ? Color.white : CTextSec;
    }

    void RefreshChips(List<Image> chips, int activeIdx)
    {
        for (int i = 0; i < chips.Count; i++) {
            chips[i].color = (i == activeIdx) ? CAccent : CMuted;
            Text lbl = chips[i].GetComponentInChildren<Text>(true);
            if (lbl) lbl.color = (i == activeIdx) ? Color.white : CTextSec;
        }
    }

    void RefreshSensitiveToggle()
    {
        if (_sensitiveTrack == null) return;
        _sensitiveTrack.color = setupSensitiveModeEnabled
            ? new Color(0.12f, 0.56f, 0.20f, 1f)
            : new Color(0.82f, 0.82f, 0.82f, 1f);
    }

    void RefreshSliderLabel(Text lbl, float v01, string overrideText)
    {
        if (lbl == null) return;
        lbl.text = overrideText ?? $"{Mathf.RoundToInt(v01 * 100f)}%";
    }

    void OnStartClicked()
    {
        simulationManager?.InitializeScenario();
        SetPage(PresentationPage.Simulation);
    }

    // ════════════════════════════════════════════════════════════════════════
    // UI Factories
    // ════════════════════════════════════════════════════════════════════════

    RectTransform MkSectionPanel(Transform parent, string title, Vector2 anchorMin, Vector2 anchorMax)
    {
        RectTransform r = MkRect(title, parent);
        r.anchorMin = anchorMin;
        r.anchorMax = anchorMax;
        r.offsetMin = r.offsetMax = Vector2.zero;
        AddImg(r.gameObject, CPanel);
        AddOutline(r.gameObject, CLine);

        // Title bar
        RectTransform titleBar = MkRect("TitleBar", r);
        titleBar.anchorMin = new Vector2(0f, 1f);
        titleBar.anchorMax = new Vector2(1f, 1f);
        titleBar.pivot     = new Vector2(0.5f, 1f);
        titleBar.sizeDelta = new Vector2(0f, 34f);
        titleBar.anchoredPosition = Vector2.zero;
        AddImg(titleBar.gameObject, CMuted);

        // Accent left border
        RectTransform ab = MkRect("AB", titleBar);
        ab.anchorMin = new Vector2(0f, 0f);
        ab.anchorMax = new Vector2(0f, 1f);
        ab.offsetMin = Vector2.zero;
        ab.offsetMax = new Vector2(3f, 0f);
        AddImg(ab.gameObject, CAccent);

        MkText("T", titleBar, title, 13, CTextPri, TextAnchor.MiddleLeft, new Vector2(14f, -2f), new Vector2(-14f, -30f));
        return r;
    }

    RectTransform MkSectionPanelAnchored(Transform parent, string title, Vector2 anchorMin, Vector2 anchorMax)
    {
        RectTransform r = MkSectionPanel(parent, title, anchorMin, anchorMax);
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
        return r;
    }

    void MkFieldLabel(RectTransform parent, string label, float yFromTop)
    {
        RectTransform r = MkRect($"Lbl_{label}", parent);
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = new Vector2(1f, 1f);
        r.pivot     = new Vector2(0.5f, 1f);
        r.sizeDelta = new Vector2(-20f, 18f);
        r.anchoredPosition = new Vector2(0f, -yFromTop);
        Text t = r.gameObject.AddComponent<Text>();
        t.font = _font; t.fontSize = 11; t.color = CTextTri;
        t.alignment = TextAnchor.MiddleLeft; t.raycastTarget = false; t.text = label;
    }

    void MkDisplayField(RectTransform parent, string value, float yFromTop)
    {
        RectTransform r = MkRect($"Field_{value}", parent);
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = new Vector2(1f, 1f);
        r.pivot     = new Vector2(0.5f, 1f);
        r.sizeDelta = new Vector2(-20f, 26f);
        r.anchoredPosition = new Vector2(0f, -yFromTop);
        AddImg(r.gameObject, CMuted);
        MkText("V", r, value, 13, CTextSec, TextAnchor.MiddleLeft, new Vector2(10f, -2f), new Vector2(-10f, -24f));
    }

    void MkDivider(RectTransform parent, float yFromTop)
    {
        RectTransform r = MkRect("Divider", parent);
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = new Vector2(1f, 1f);
        r.pivot     = new Vector2(0.5f, 1f);
        r.sizeDelta = new Vector2(-20f, 1f);
        r.anchoredPosition = new Vector2(0f, -yFromTop);
        AddImg(r.gameObject, CLine);
    }

    (Slider, Text) MkSlider(RectTransform parent, float yFromTop, float value01, UnityEngine.Events.UnityAction<float> onChange)
    {
        RectTransform row = MkRect("SliderRow", parent);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot     = new Vector2(0.5f, 1f);
        row.sizeDelta = new Vector2(-20f, 20f);
        row.anchoredPosition = new Vector2(0f, -yFromTop);

        // Value label right side
        Text valText = MkText("Val", row, $"{Mathf.RoundToInt(value01 * 100f)}%", 11, CTextSec, TextAnchor.MiddleRight, new Vector2(-40f, -2f), new Vector2(0f, -18f));

        // Slider object
        GameObject sliderGo = new GameObject("Slider", typeof(RectTransform));
        sliderGo.transform.SetParent(row.transform, false);
        RectTransform sliderRect = sliderGo.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0f, 0.5f);
        sliderRect.anchorMax = new Vector2(1f, 0.5f);
        sliderRect.offsetMin = new Vector2(0f, -5f);
        sliderRect.offsetMax = new Vector2(-44f, 5f);

        AddImg(sliderGo, new Color(0.85f, 0.85f, 0.83f, 1f));

        // Fill area
        GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(sliderGo.transform, false);
        RectTransform faRect = fillArea.GetComponent<RectTransform>();
        faRect.anchorMin = Vector2.zero; faRect.anchorMax = Vector2.one;
        faRect.offsetMin = new Vector2(3f, 0f); faRect.offsetMax = new Vector2(-3f, 0f);

        GameObject fill = new GameObject("Fill", typeof(RectTransform));
        fill.transform.SetParent(fillArea.transform, false);
        RectTransform fillRect = fill.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(0f, 1f);
        AddImg(fill, CAccent);

        // Handle slide area
        GameObject handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(sliderGo.transform, false);
        RectTransform haRect = handleArea.GetComponent<RectTransform>();
        haRect.anchorMin = Vector2.zero; haRect.anchorMax = Vector2.one;
        haRect.offsetMin = new Vector2(3f, 0f); haRect.offsetMax = new Vector2(-3f, 0f);

        GameObject handle = new GameObject("Handle", typeof(RectTransform));
        handle.transform.SetParent(handleArea.transform, false);
        RectTransform handleRect = handle.GetComponent<RectTransform>();
        handleRect.anchorMin = handleRect.anchorMax = new Vector2(0f, 0.5f);
        handleRect.sizeDelta = new Vector2(12f, 12f);
        Image handleImg = AddImg(handle, CDark);

        Slider slider = sliderGo.AddComponent<Slider>();
        slider.fillRect   = fillRect;
        slider.handleRect = handleRect;
        slider.targetGraphic = handleImg;
        slider.direction  = Slider.Direction.LeftToRight;
        slider.minValue   = 0f;
        slider.maxValue   = 1f;
        slider.value      = value01;
        slider.onValueChanged.AddListener(onChange);

        return (slider, valText);
    }

    void MkChipRow(RectTransform parent, string[] labels, float yFromTop, List<Image> chipList, System.Action<int> onSelect)
    {
        chipList.Clear();
        float xOffset = 10f;
        for (int i = 0; i < labels.Length; i++) {
            float w = Mathf.Max(48f, 16f + labels[i].Length * 11f);
            RectTransform r = MkRect($"Chip_{i}", parent);
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot     = new Vector2(0f, 1f);
            r.sizeDelta = new Vector2(w, 22f);
            r.anchoredPosition = new Vector2(xOffset, -yFromTop);
            xOffset += w + 6f;

            Image img = AddImg(r.gameObject, CMuted);
            chipList.Add(img);

            int captured = i;
            Button btn = r.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white; cb.highlightedColor = new Color(1.1f, 1.1f, 1.1f, 1f); cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            btn.colors = cb;
            btn.onClick.AddListener(() => onSelect(captured));

            MkText("L", r, labels[i], 12, CTextSec, TextAnchor.MiddleCenter, new Vector2(0f, -2f), new Vector2(0f, -20f));
        }
    }

    void MkToggleRow(RectTransform parent, float yFromTop, bool isOn, out Image trackImg, System.Action onToggle)
    {
        RectTransform track = MkRect("Toggle", parent);
        track.anchorMin = new Vector2(1f, 1f);
        track.anchorMax = new Vector2(1f, 1f);
        track.pivot     = new Vector2(1f, 1f);
        track.sizeDelta = new Vector2(34f, 18f);
        track.anchoredPosition = new Vector2(-10f, -yFromTop);
        Image img = AddImg(track.gameObject, isOn ? new Color(0.12f, 0.56f, 0.20f, 1f) : new Color(0.82f, 0.82f, 0.82f, 1f));
        trackImg = img;

        RectTransform knob = MkRect("Knob", track);
        knob.anchorMin = new Vector2(isOn ? 1f : 0f, 0.5f);
        knob.anchorMax = new Vector2(isOn ? 1f : 0f, 0.5f);
        knob.pivot     = new Vector2(isOn ? 1f : 0f, 0.5f);
        knob.sizeDelta = new Vector2(14f, 14f);
        knob.anchoredPosition = new Vector2(isOn ? -2f : 2f, 0f);
        AddImg(knob.gameObject, Color.white);

        Button btn = track.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onToggle());
    }

    Button MkTabBtn(Transform parent, string label, Vector2 anchoredPos, int idx)
    {
        RectTransform r = MkRect($"{label}Tab", parent);
        r.anchorMin = new Vector2(0f, 0f);
        r.anchorMax = new Vector2(0f, 1f);
        r.pivot     = new Vector2(0f, 0.5f);
        r.sizeDelta = new Vector2(120f + idx * 14f, 0f);
        r.anchoredPosition = anchoredPos;
        Image img = AddImg(r.gameObject, CMuted);
        Button btn = r.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        MkText("L", r, label, 14, CTextSec, TextAnchor.MiddleCenter, new Vector2(0f, -2f), new Vector2(0f, -42f));
        return btn;
    }

    Button MkPrimaryButton(Transform parent, string label, Vector2 anchoredPos)
    {
        RectTransform r = MkRect($"PrimaryBtn_{label}", parent);
        r.anchorMin = new Vector2(1f, 0.5f);
        r.anchorMax = new Vector2(1f, 0.5f);
        r.pivot     = new Vector2(1f, 0.5f);
        r.sizeDelta = new Vector2(148f, 30f);
        r.anchoredPosition = anchoredPos;
        Image img = AddImg(r.gameObject, CDark);
        Button btn = r.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        ColorBlock cb = btn.colors;
        cb.highlightedColor = new Color(0.22f, 0.22f, 0.22f, 1f);
        cb.pressedColor     = new Color(0.04f, 0.04f, 0.04f, 1f);
        btn.colors = cb;
        MkText("L", r, label, 14, Color.white, TextAnchor.MiddleCenter, new Vector2(0f, -3f), new Vector2(0f, -27f));
        return btn;
    }

    Button MkSmallButton(Transform parent, string label, Vector2 anchoredPos, bool anchorRight = false)
    {
        RectTransform r = MkRect($"SmallBtn_{label}", parent);
        if (anchorRight) {
            r.anchorMin = new Vector2(1f, 1f);
            r.anchorMax = new Vector2(1f, 1f);
            r.pivot     = new Vector2(1f, 1f);
        } else {
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot     = new Vector2(0f, 1f);
        }
        r.sizeDelta = new Vector2(78f, 22f);
        r.anchoredPosition = anchoredPos;
        Image img = AddImg(r.gameObject, CMuted);
        AddOutline(r.gameObject, CLine);
        Button btn = r.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        MkText("L", r, label, 12, CTextSec, TextAnchor.MiddleCenter, new Vector2(0f, -2f), new Vector2(0f, -20f));
        return btn;
    }

    Text MkInfoRow(Transform parent, int row, string label, string value)
    {
        MkText($"K_{label}", parent, label, 12, CTextTri,  TextAnchor.MiddleLeft,
            new Vector2(12f,  -38f - row * 28f), new Vector2(120f, -60f - row * 28f));
        return MkText($"Value_{label}", parent, value, 12, CTextPri, TextAnchor.MiddleRight,
            new Vector2(-120f, -38f - row * 28f), new Vector2(-12f, -60f - row * 28f));
    }

    Text MkMetricCard(Transform parent, int col, int row, string label)
    {
        RectTransform r = MkRect($"{label}Card", parent);
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = new Vector2(0f, 1f);
        r.pivot     = new Vector2(0f, 1f);
        r.sizeDelta = new Vector2(298f, 88f);
        r.anchoredPosition = new Vector2(col * 312f, -row * 98f);
        AddImg(r.gameObject, CMuted);
        MkText("Lbl", r, label,  11, CTextTri,  TextAnchor.UpperCenter,  new Vector2(0f, -10f), new Vector2(0f, -26f));
        return MkText("Val", r, "—", 28, CTextPri, TextAnchor.MiddleCenter, new Vector2(0f, -26f), new Vector2(0f, -82f));
    }

    RectTransform MkFooter(Transform parent)
    {
        RectTransform r = MkRect("Footer", parent);
        r.anchorMin = new Vector2(0f, 0f);
        r.anchorMax = new Vector2(1f, 0f);
        r.pivot     = new Vector2(0.5f, 0f);
        r.sizeDelta = new Vector2(0f, 44f);
        r.anchoredPosition = Vector2.zero;
        AddImg(r.gameObject, new Color(0.96f, 0.96f, 0.95f, 1f));

        RectTransform tl = MkRect("TopLine", r);
        tl.anchorMin = new Vector2(0f, 1f);
        tl.anchorMax = new Vector2(1f, 1f);
        tl.offsetMin = new Vector2(0f, -1f);
        tl.offsetMax = Vector2.zero;
        AddImg(tl.gameObject, CLine);

        return r;
    }

    // ── Primitives ──────────────────────────────────────────────────────────

    RectTransform MkRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    Text MkText(string name, Transform parent, string content, int size, Color color,
                TextAnchor anchor, Vector2 offMin, Vector2 offMax)
    {
        RectTransform r = MkRect(name, parent);
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = new Vector2(1f, 1f);
        r.pivot     = new Vector2(0.5f, 1f);
        r.offsetMin = new Vector2(offMin.x, offMax.y);
        r.offsetMax = new Vector2(offMax.x, offMin.y);
        Text t = r.gameObject.AddComponent<Text>();
        t.font = _font; t.fontSize = size; t.color = color;
        t.alignment = anchor; t.raycastTarget = false; t.text = content;
        return t;
    }

    Image AddImg(GameObject go, Color color, bool raycast = false)
    {
        Image img = go.AddComponent<Image>();
        img.color = color; img.raycastTarget = raycast;
        return img;
    }

    Outline AddOutline(GameObject go, Color color)
    {
        Outline o = go.AddComponent<Outline>();
        o.effectColor = color;
        o.effectDistance = new Vector2(1f, -1f);
        return o;
    }

    void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }
}
