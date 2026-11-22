using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 시뮬레이션 대시보드 코디네이터.
/// 씬 레퍼런스 바인딩, 페이지 전환, 키보드 단축키, 시뮬레이션 시작/종료만 담당합니다.
/// UI 표시 로직은 SetupPanelUI / SimulationPanelUI / ResultPanelUI 에 위임합니다.
/// </summary>
[DisallowMultipleComponent]
public class SimulationDashboard : MonoBehaviour
{
    public enum DashboardPage { Setup, Simulation, Result }
    public enum DashboardStage { Exploring, Detection, Paused, Complete }

    // ── Startup ────────────────────────────────────────────────────────
    [Header("Startup")]
    public bool autoBindSceneReferences = true;
    public bool visibleOnStart          = true;
    public bool startOnSetupPage        = true;

    // ── Shortcuts ──────────────────────────────────────────────────────
    [Header("Shortcuts")]
    public KeyCode toggleOverlayKey = KeyCode.F10;

    // ── Scene References ───────────────────────────────────────────────
    [Header("Scene References")]
    public SimulationManager                        simulationManager;
    public RoomSizeManager                          roomSizeManager;
    public BasicRobotNavMovement                    robotMovement;
    public ExplorationCoverageTracker               coverageTracker;
    public LightingManager                          lightingManager;
    public LiquidManager                         liquidRandomizer;
    public FurnitureManager                      furnitureRandomizer;
    public FloorManager                          floorRandomizer;
    public RobotDownCameraController                robotDownCamera;
    public RobotViewSegmentationSentisDetector      segmentationDetector;

    // ── Panel References ───────────────────────────────────────────────
    [Header("Panel References")]
    public SetupPanelUI      setupPanel;
    public SimulationPanelUI simulationPanel;
    public ResultPanelUI     resultPanel;

    // ── Result ─────────────────────────────────────────────────────────
    [Header("Result")]
    public bool autoSaveCsvOnComplete  = true;
    public bool autoSaveJsonOnComplete = true;

    // ── Canvas Root ────────────────────────────────────────────────────
    [Header("UI — Canvas / Frame")]
    [SerializeField] GameObject canvasRoot;

    // ── Internal state ─────────────────────────────────────────────────
    DashboardPage page;
    bool  isVisible;
    bool  runStarted;
    float runStartedAt;
    int   currentSeed;
    DashboardStage previousStage = DashboardStage.Exploring;

    BasicRobotNavMovement subscribedRobotMovement;
    RobotViewSegmentationSentisDetector subscribedDetector;
    SimulationManager subscribedSimManager;
    bool lastOnnxHadLiquid;
    int   lastLoggedDetectionCount;
    float lastHeartbeatTime = float.NegativeInfinity;
    float lastRuntimeDebugLogTime = float.NegativeInfinity;

    // ── Lifecycle ──────────────────────────────────────────────────────
    void Awake()
    {
        if (autoBindSceneReferences) BindReferences();
    }

    void Start()
    {
        EnsureEventSystem();
        BindReferences();
        PushReferencesToPanels();
        // Refresh() 이전에 슬라이더 초기화 필요 — 미초기화 슬라이더(value=0)가
        // ApplyGlobalBrightness(0)를 발생시켜 globalBrightnessScale=0이 되는 것을 방지
        setupPanel?.BindSceneReferences();
        WireViewButtons();
        WireSpeedChips();

        page = startOnSetupPage ? DashboardPage.Setup : DashboardPage.Simulation;
        SetVisible(visibleOnStart);
        RefreshAll();
    }

    /// <summary>배속 칩 버튼을 런타임에 SetSimulationSpeed에 연결합니다.</summary>
    void WireSpeedChips()
    {
        if (setupPanel == null) return;
        var chips = setupPanel.speedChipsArray;
        for (int i = 0; i < chips.Length; i++) {
            if (chips[i] == null) continue;
            var btn = chips[i].GetComponent<UnityEngine.UI.Button>();
            if (btn == null) continue;
            int idx = i;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => SetSimulationSpeed(idx));
        }
    }

    /// <summary>시뮬레이션 페이지 버튼 onClick을 런타임에 연결합니다.</summary>
    void WireViewButtons()
    {
        WireButton("Button_탑뷰",                    SetTopView);
        WireButton("Button_로봇 카메라",              SetRobotView);
        WireButton("Button_설정페이지로 돌아가기 ",   AbortAndGoToSetup);  // 후행 공백 포함
        WireButton("Button_설정페이지로 돌아가기",    AbortAndGoToSetup);  // 후행 공백 없는 버전도 대비
        WireButton("Button_다시 실행",               StartConfiguredSimulation);  // 결과 페이지 재실행 버튼
        WireButton("Button_결과",                    GoToResultPage);             // 결과 페이지 이동 버튼
        WireButton("Button_3인칭",                   SetSceneView);               // 3인칭 뷰 버튼
        // 계속 탐색 / 일시정지 / 재개 버튼 — Inspector SerializeField로 연결되어 있으나
        // 구 컴포넌트(SimulationDashboardUI) 삭제로 onClick이 끊어진 경우 런타임 재연결
        simulationPanel?.WireActionButton(HandleSimulationActionButton);
    }

    static void WireButton(string goName, UnityEngine.Events.UnityAction action)
    {
        // SceneSearchUtils: 비활성 페이지의 버튼도 탐색 (빌드 대응)
        var go = SceneSearchUtils.Find(goName);
        if (go == null) return;
        var btn = go.GetComponent<UnityEngine.UI.Button>();
        if (btn == null) return;
        btn.onClick.RemoveListener(action);
        btn.onClick.AddListener(action);
    }

    void OnDestroy() => UnbindRobotEvents();

    void Update()
    {
        LogRuntimeDebugHeartbeat();

        if (toggleOverlayKey != KeyCode.None && Input.GetKeyDown(toggleOverlayKey)) SetVisible(!isVisible);
        if (!isVisible) return;

        LogSimHeartbeat();
        TrackStageTransition();
        RefreshAll();
    }

    // ── Public Actions ─────────────────────────────────────────────────
    public void StartConfiguredSimulation() => StartConfiguredSimulation(allowAutoStartOverrides: false);

    void StartConfiguredSimulation(bool allowAutoStartOverrides)
    {
        BindReferences();
        PushReferencesToPanels();
        if (setupPanel == null) return;
        setupPanel.BindSceneReferences();

        currentSeed = UnityEngine.Random.Range(0, int.MaxValue);
        UnityEngine.Random.InitState(currentSeed);
        setupPanel.ApplySetupToSystems();
        if (coverageTracker != null) coverageTracker.ResetCoverage();
        PrepareSimulationLogSession();
        Debug.Log($"[Dashboard] StartConfiguredSimulation seed={currentSeed}");
        StartCoroutine(StartSimulationAsync());
    }

    void PrepareSimulationLogSession()
    {
        if (simulationManager == null) {
            return;
        }

        var det = segmentationDetector ?? simulationManager.robotViewSegmentationDetector;
        var config = det != null ? det.config : null;
        string modelType = config != null ? config.modelType.ToString() : "unknown-model";
        string modelFile = config != null && config.modelAsset != null ? config.modelAsset.name : "none";
        string inputResolution = det != null && det.RuntimeInputResolution.x > 0
            ? $"{det.RuntimeInputResolution.x}x{det.RuntimeInputResolution.y}"
            : config != null ? $"{config.inputResolution.x}x{config.inputResolution.y}" : "";
        string liquid = setupPanel != null ? setupPanel.SelectedLiquidSummaryLabel() : "unknown-liquid";
        string floor = setupPanel != null ? setupPanel.ResolveCurrentFloorLabel() : "unknown-floor";
        string lighting = setupPanel != null ? setupPanel.ResolveLightingLabel() : "unknown-lighting";

        simulationManager.BeginDashboardSimulationSession(
            modelType,
            modelFile,
            liquid,
            floor,
            lighting,
            inputResolution);
    }

    IEnumerator StartSimulationAsync()
    {
        yield return null;

        bool batchMode = setupPanel != null && setupPanel.batchModeEnabled;
        bool simHandlesInit = batchMode && simulationManager != null;

        if (simulationManager != null) {
            if (batchMode) {
                simulationManager.totalIterations = Mathf.Max(1, setupPanel.configuredIterations);
                setupPanel.ApplyConfiguredFloor();
                setupPanel.ApplyLightOverride(true);
                simulationManager.ResetRobotViewSegmentationRuntimeStats();
                simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
                simulationManager.StartSimulation();
            } else {
                yield return StartCoroutine(simulationManager.InitializeScenarioAsync());
                setupPanel.ApplyConfiguredFloor();
                setupPanel.ApplyLightOverride(true);
                simulationManager.ResetRobotViewSegmentationRuntimeStats();
                // InitializeScenarioAsync 마지막에 SetInferenceEnabled(false)가 호출되므로 재활성화
                simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
            }
        }

        // 검출기 초기화 및 추론 활성화 (항상 강제)
        if (segmentationDetector != null) {
            segmentationDetector.Initialize();          // 항상 초기화
            segmentationDetector.SetInferenceEnabled(true);
        }
        if (simulationManager != null) {
            simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
            simulationManager.RefreshRobotViewAnalysisNow();
        }
        // 모델명 표시
        var startDet = segmentationDetector ?? simulationManager?.robotViewSegmentationDetector;
        string modelName = startDet?.config?.modelAsset != null
            ? startDet.config.modelAsset.name
            : (startDet?.config != null ? startDet.config.modelType.ToString() : "미연결");
        simulationPanel?.SetDiagnostic("모델: " + modelName);

        if (robotMovement == null) robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        if (robotMovement != null) {
            bool autoResumeAfterDetection = setupPanel != null && setupPanel.autoResumeAfterDetectionInSimulation;
            robotMovement.autoResumeAfterLiquidDetection = autoResumeAfterDetection;
            robotMovement.autoResumeAfterLiquidDetectionDelay =
                setupPanel != null ? Mathf.Max(0f, setupPanel.autoResumeAfterDetectionDelay) : robotMovement.autoResumeAfterLiquidDetectionDelay;
            if (!simHandlesInit) {
                robotMovement.InitializeRobot();
            }
        }

        runStarted    = true;
        runStartedAt  = Time.unscaledTime;
        previousStage = DashboardStage.Exploring;
        resultPanel?.SetRunContext(currentSeed, runStartedAt, runStarted);

        ApplySelectedSimulationSpeed(forceResume: true);
        simulationPanel?.AddLog("시뮬레이션 시작");
        SetPage(DashboardPage.Simulation);
    }

    public void ContinueAfterDetection()
    {
        if (robotMovement == null) robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        if (robotMovement == null) { Debug.LogWarning("[Dashboard] robotMovement 참조 없음"); return; }
        robotMovement.ContinueAfterLiquidDetection();
        SetOnnxInferenceEnabled(true);
        int detCount = robotMovement.DetectionEventCount;
        simulationPanel?.AddLog("탐색 재개 (누적 감지 " + detCount + "회)");
    }

    public void HandleSimulationActionButton()
    {
        bool requireManualContinue = setupPanel == null || !setupPanel.autoResumeAfterDetectionInSimulation;
        if (ResolveStage() == DashboardStage.Detection && requireManualContinue) { ContinueAfterDetection(); return; }
        TogglePause();
    }

    // ── Page Navigation ────────────────────────────────────────────────
    public void GoToSetupPage()      => SetPage(DashboardPage.Setup);
    public void GoToSimulationPage() => SetPage(DashboardPage.Simulation);

    /// <summary>
    /// 진행 중인 시뮬레이션을 즉시 중단하고 설정 페이지로 돌아갑니다.
    /// 현재 실행 결과는 반영하지 않습니다 (스탯 초기화).
    /// </summary>
    public void AbortAndGoToSetup()
    {
        // 시간 스케일 복원
        Time.timeScale = 1f;

        // 로봇 즉시 정지
        if (robotMovement != null)
            robotMovement.ForceStop();

        // 커버리지 초기화
        if (coverageTracker != null) coverageTracker.ResetCoverage();

        // SimulationManager 정지 + 이전 시뮬레이션 탐지/추론 누적 완전 초기화
        if (simulationManager != null) {
            if (simulationManager.IsSimulationRunning)
                simulationManager.StopSimulation();
            simulationManager.ResetForNextSimulation();
        }

        // 탐지 로그 UI 초기화 — 이전 세션 로그가 다음 시뮬레이션에 혼입되지 않도록
        simulationPanel?.ClearLog();

        runStarted = false;
        Debug.Log("[Dashboard] 시뮬레이션 중단 → 설정 페이지");
        SetPage(DashboardPage.Setup);
    }
    public void GoToResultPage()
    {
        if (!CanOpenResultPage()) { simulationPanel?.AddLog("결과는 순회 완료 후 확인 가능"); return; }
        SetPage(DashboardPage.Result);
    }

    public void ToggleVisibility() => SetVisible(!isVisible);

    // ── Setup delegates (Button.onClick 호환) ──────────────────────────
    public void SelectRandomFloor()      => setupPanel?.SelectRandomFloor();
    public void SelectIndoorTileFloor()  => setupPanel?.SelectIndoorTileFloor();
    public void SelectFineGraniteFloor() => setupPanel?.SelectFineGraniteFloor();
    public void SelectLaminateFloor()    => setupPanel?.SelectLaminateFloor();
    public void SelectRoom4x4()         => setupPanel?.SelectRoom4x4();
    public void SelectRoom8x8()         => setupPanel?.SelectRoom8x8();
    public void SelectRoom12x12()       => setupPanel?.SelectRoom12x12();
    public void SelectAllLiquids()      => setupPanel?.SelectAllLiquids();
    public void ToggleLiquidType1()     => setupPanel?.ToggleLiquidType1();
    public void ToggleLiquidType2()     => setupPanel?.ToggleLiquidType2();
    public void SelectSingleRunMode()      => setupPanel?.SelectSingleRunMode();
    public void SelectBatchRunMode()       => setupPanel?.SelectBatchRunMode();
    public void SelectSegFormerModel()     => setupPanel?.SelectSegFormerModel();
    public void SelectDeepLabV3Model()     => setupPanel?.SelectDeepLabV3Model();
    public void SelectBoxOverlay()         => setupPanel?.SelectBoxOverlay();
    public void SelectMaskOverlay()        => setupPanel?.SelectMaskOverlay();
    public void SelectNoOverlay()          => setupPanel?.SelectNoOverlay();
    public void SelectStopOnDetectOn()     => setupPanel?.SelectStopOnDetectOn();
    public void SelectStopOnDetectOff()    => setupPanel?.SelectStopOnDetectOff();
    public void SelectVeryDarkLight()      => setupPanel?.SelectVeryDarkLight();
    public void SelectDarkLight()          => setupPanel?.SelectDarkLight();
    public void SelectBrightLight()        => setupPanel?.SelectBrightLight();
    public void SelectVeryBrightLight()    => setupPanel?.SelectVeryBrightLight();
    public void SelectRandomColorTemperature()  => setupPanel?.SelectRandomColorTemperature();
    public void SelectManualColorTemperature()  => setupPanel?.SelectManualColorTemperature();
    public void SelectWarmColorTemperature()    => setupPanel?.SelectWarmColorTemperature();
    public void SelectNeutralColorTemperature() => setupPanel?.SelectNeutralColorTemperature();
    public void SelectCoolColorTemperature()    => setupPanel?.SelectCoolColorTemperature();
    public void OnLightIntensityChanged(float v)    => setupPanel?.OnLightIntensityChanged(v);
    public void OnLiquidCountChanged(float v)       => setupPanel?.OnLiquidCountChanged(v);
    public void OnFurnitureCountChanged(float v)    => setupPanel?.OnFurnitureCountChanged(v);
    public void OnIterationCountChanged(float v)    => setupPanel?.OnIterationCountChanged(v);
    public void OnBatchLightMinChanged(float v)     => setupPanel?.OnBatchLightMinChanged(v);
    public void OnBatchLightMaxChanged(float v)     => setupPanel?.OnBatchLightMaxChanged(v);
    public void OnBatchFurnitureMinChanged(float v) => setupPanel?.OnBatchFurnitureMinChanged(v);
    public void OnBatchFurnitureMaxChanged(float v) => setupPanel?.OnBatchFurnitureMaxChanged(v);
    public void OnBatchLiquidMinChanged(float v)    => setupPanel?.OnBatchLiquidMinChanged(v);
    public void OnBatchLiquidMaxChanged(float v)    => setupPanel?.OnBatchLiquidMaxChanged(v);
    public void OnColorTempChanged(float v)         => setupPanel?.OnColorTempChanged(v);
    public void OnProbabilityThresholdChanged(float v) => setupPanel?.OnProbabilityThresholdChanged(v);
    public void OnMinPixelRatioChanged(float v)           => setupPanel?.OnMinPixelRatioChanged(v);
    public void OnInferenceIntervalChanged(float v)       => setupPanel?.OnInferenceIntervalChanged(v);

    // Simulation delegates
    public void SetTopView()   => simulationPanel?.SetTopView();
    public void SetSceneView() => simulationPanel?.SetSceneView();
    public void SetRobotView() => simulationPanel?.SetRobotView();
    public void SelectSpeedX1()  => SetSimulationSpeed(0);
    public void SelectSpeedX2()  => SetSimulationSpeed(1);
    public void SelectSpeedX4()  => SetSimulationSpeed(2);
    public void SelectSpeedX8()  => SetSimulationSpeed(3);
    public void SelectSpeedX16() => SetSimulationSpeed(4);

    // Result delegates
    public void SaveFinalSummaryCsv() => resultPanel?.SaveFinalSummaryCsv();
    public void SaveExperimentJson()  => resultPanel?.SaveExperimentJson();

#if UNITY_EDITOR
    public void PickOnnxModelAsset()
    {
        var det    = segmentationDetector ?? simulationManager?.robotViewSegmentationDetector;
        var config = det != null ? det.config : null;
        if (config == null) { Debug.LogWarning("[Dashboard] PickOnnxModelAsset: no active config"); return; }

        string initialDir = UnityEditor.AssetDatabase.GetAssetPath(config.modelAsset);
        initialDir = string.IsNullOrWhiteSpace(initialDir) ? "Assets" : System.IO.Path.GetDirectoryName(initialDir);
        string picked = UnityEditor.EditorUtility.OpenFilePanel("Select ONNX model", initialDir, "onnx");
        if (string.IsNullOrWhiteSpace(picked)) return;

        string fullPath   = System.IO.Path.GetFullPath(picked).Replace('\\', '/');
        string assetsRoot = System.IO.Path.GetFullPath(Application.dataPath).Replace('\\', '/');
        if (!fullPath.StartsWith(assetsRoot, System.StringComparison.OrdinalIgnoreCase)) {
            Debug.LogWarning("[Dashboard] ONNX must be inside Assets/"); return;
        }
        string assetPath = "Assets" + fullPath.Substring(assetsRoot.Length);
        UnityEditor.AssetDatabase.ImportAsset(assetPath, UnityEditor.ImportAssetOptions.ForceUpdate);
        var model = UnityEditor.AssetDatabase.LoadAssetAtPath<Unity.InferenceEngine.ModelAsset>(assetPath);
        if (model == null) { Debug.LogWarning("[Dashboard] Could not load ModelAsset: " + assetPath); return; }
        UnityEditor.Undo.RecordObject(config, "Assign ONNX model");
        config.modelAsset = model;
        UnityEditor.EditorUtility.SetDirty(config);
        det.Initialize();
        det.SetInferenceEnabled(true);
        simulationPanel?.AddLog("ONNX selected: " + model.name);
        setupPanel?.Refresh();
    }
#endif

    // ── Internal: page switching ───────────────────────────────────────
    void SetPage(DashboardPage nextPage)
    {
        bool lockResult = setupPanel != null && setupPanel.lockResultPageUntilSimulationComplete;
        if (nextPage == DashboardPage.Result && page != DashboardPage.Result && lockResult && !CanOpenResultPage()) {
            simulationPanel?.AddLog("결과는 순회 완료 후 확인 가능");
            return;
        }

        if (nextPage == DashboardPage.Result && page != DashboardPage.Result) {
            resultPanel?.SetRunContext(currentSeed, runStartedAt, runStarted);
            if (simulationManager != null) {
                simulationManager.EnsureResultArtifactsGenerated();
                if (!string.IsNullOrEmpty(simulationManager.SimSessionDir))
                    resultPanel?.SetSessionDirectory(simulationManager.SimSessionDir);
            }
            resultPanel?.SaveFinalSummaryCsv();
            resultPanel?.SaveExperimentJson();
            SetOnnxInferenceEnabled(false);
            bool pause = setupPanel == null || setupPanel.pauseSimulationWhenOpeningResult;
            if (pause) Time.timeScale = 0f;
        } else if (nextPage == DashboardPage.Setup) {
            resultPanel?.UnfreezeSnapshot();
            SetOnnxInferenceEnabled(false);
            ResetOnnxStats();
            runStarted = false;
        }

        page = nextPage;
        RefreshPageVisibility();
    }

    void RefreshPageVisibility()
    {
        // setupPanel은 SettingUI 안에 중첩되어 있으므로 Canvas 직계 자식(SettingUI)을 찾아 토글
        var setupRoot = setupPanel != null ? GetCanvasDirectChild(setupPanel.transform) : null;
        if (setupRoot != null) setupRoot.SetActive(page == DashboardPage.Setup);
        simulationPanel?.gameObject.SetActive(page == DashboardPage.Simulation);
        resultPanel?.gameObject.SetActive(page     == DashboardPage.Result);
    }

    // ── Internal: Refresh ──────────────────────────────────────────────
    void RefreshAll()
    {
        var stage = ResolveStage();
        bool disableSpeed = setupPanel != null && setupPanel.disableSimulationSpeedControl;
        int  speedIndex   = setupPanel != null ? setupPanel.selectedSimulationSpeedIndex : 0;

        setupPanel?.Refresh();
        RefreshSimulationPanelDiagnostic();
        simulationPanel?.Refresh(stage, disableSpeed, speedIndex);
        if (page == DashboardPage.Result) resultPanel?.Refresh();
        RefreshPageVisibility();
    }

    // ── Internal: Simulation state ─────────────────────────────────────
    DashboardStage ResolveStage()
    {
        if (robotMovement != null && robotMovement.IsLiquidCurrentlyDetected) return DashboardStage.Detection;
        bool done = (runStarted && ResolveCoverage01() >= 0.97f)
                 || (runStarted && robotMovement != null && robotMovement.HasCompletedExploration);
        if (done) return DashboardStage.Complete;
        if (runStarted && Mathf.Approximately(Time.timeScale, 0f)) return DashboardStage.Paused;
        return DashboardStage.Exploring;
    }

    bool CanOpenResultPage()
    {
        bool lockResult = setupPanel == null || setupPanel.lockResultPageUntilSimulationComplete;
        return !lockResult || ResolveStage() == DashboardStage.Complete;
    }

    float ResolveCoverage01()
    {
        if (coverageTracker == null) return 0f;
        return Mathf.Clamp01(coverageTracker.GetCoveragePercent() / 100f);
    }

    void TogglePause()
    {
        if (Mathf.Approximately(Time.timeScale, 0f)) {
            ApplySelectedSimulationSpeed(forceResume: true);
            SetOnnxInferenceEnabled(true);
            return;
        }
        SetOnnxInferenceEnabled(false);
        Time.timeScale = 0f;
    }

    void SetSimulationSpeed(int index)
    {
        if (setupPanel == null) return;
        if (setupPanel.disableSimulationSpeedControl) {
            setupPanel.selectedSimulationSpeedIndex = 0;
            return;
        }
        float[] opts = { 1f, 2f, 4f, 8f, 16f };
        setupPanel.selectedSimulationSpeedIndex = Mathf.Clamp(index, 0, opts.Length - 1);
        if (!Mathf.Approximately(Time.timeScale, 0f)) ApplySelectedSimulationSpeed(false);
    }

    void ApplySelectedSimulationSpeed(bool forceResume)
    {
        if (!forceResume && Mathf.Approximately(Time.timeScale, 0f)) return;
        if (setupPanel != null && setupPanel.disableSimulationSpeedControl) { Time.timeScale = 1f; return; }
        float[] opts = { 1f, 2f, 4f, 8f, 16f };
        int idx = setupPanel != null ? setupPanel.selectedSimulationSpeedIndex : 0;
        Time.timeScale = Mathf.Max(0.01f, opts[Mathf.Clamp(idx, 0, opts.Length - 1)]);
    }

    void SetOnnxInferenceEnabled(bool enabled)
    {
        if (simulationManager != null) { simulationManager.SetRobotViewSegmentationInferenceEnabled(enabled); return; }
        if (segmentationDetector != null) segmentationDetector.SetInferenceEnabled(enabled);
    }

    void ResetOnnxStats()
    {
        if (simulationManager != null) { simulationManager.ResetRobotViewSegmentationRuntimeStats(); return; }
        if (segmentationDetector != null) segmentationDetector.ResetRuntimeStats();
    }

    // ── Internal: reference binding ────────────────────────────────────
    void BindReferences()
    {
        if (simulationManager    == null) simulationManager    = FindAnyObjectByType<SimulationManager>();
        if (robotMovement        == null) robotMovement        = FindAnyObjectByType<BasicRobotNavMovement>();
        if (coverageTracker      == null) coverageTracker      = FindAnyObjectByType<ExplorationCoverageTracker>();
        if (lightingManager      == null) lightingManager      = FindAnyObjectByType<LightingManager>();
        if (liquidRandomizer     == null) liquidRandomizer     = FindAnyObjectByType<LiquidManager>();
        if (furnitureRandomizer  == null) furnitureRandomizer  = FindAnyObjectByType<FurnitureManager>();
        if (floorRandomizer      == null) floorRandomizer      = FindAnyObjectByType<FloorManager>();
        if (robotDownCamera      == null) robotDownCamera      = FindAnyObjectByType<RobotDownCameraController>();
        if (segmentationDetector == null) segmentationDetector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (roomSizeManager      == null) roomSizeManager      = FindAnyObjectByType<RoomSizeManager>();

        if (simulationManager != null) {
            robotMovement        ??= simulationManager.robotMovement;
            lightingManager      ??= simulationManager.lightingManager;
            liquidRandomizer     ??= simulationManager.liquidRandomizer;
            furnitureRandomizer  ??= simulationManager.furnitureRandomizer;
            floorRandomizer      ??= simulationManager.floorRandomizer;
            robotDownCamera      ??= simulationManager.robotDownCamera;
            segmentationDetector ??= simulationManager.robotViewSegmentationDetector;
        }

        if (coverageTracker == null && robotMovement != null)
            coverageTracker = robotMovement.coverageTracker ?? robotMovement.GetComponent<ExplorationCoverageTracker>();

        BindRobotEvents();
    }

    void PushReferencesToPanels()
    {
        if (setupPanel != null) {
            setupPanel.simulationManager    = simulationManager;
            setupPanel.lightingManager      = lightingManager;
            setupPanel.liquidRandomizer     = liquidRandomizer;
            setupPanel.furnitureRandomizer  = furnitureRandomizer;
            setupPanel.floorRandomizer      = floorRandomizer;
            setupPanel.roomSizeManager      = roomSizeManager;
            setupPanel.segmentationDetector = segmentationDetector;
        }
        simulationPanel?.SetReferences(simulationManager, robotMovement, coverageTracker, segmentationDetector, robotDownCamera, setupPanel);
        resultPanel?.SetReferences(simulationManager, robotMovement, coverageTracker, segmentationDetector, setupPanel);
        resultPanel?.SetRunContext(currentSeed, runStartedAt, runStarted);
    }

    void BindRobotEvents()
    {
        if (subscribedRobotMovement != robotMovement) {
            UnbindRobotEvents();
            subscribedRobotMovement = robotMovement;
            if (subscribedRobotMovement != null) {
                subscribedRobotMovement.LiquidDetected += HandleRobotLiquidDetected;
                lastLoggedDetectionCount = subscribedRobotMovement.DetectionEventCount;
            }
        }
        if (subscribedDetector != segmentationDetector) {
            if (subscribedDetector != null)
                subscribedDetector.SegmentationUpdated -= HandleSegmentationUpdated;
            subscribedDetector = segmentationDetector;
            if (subscribedDetector != null) {
                subscribedDetector.SegmentationUpdated += HandleSegmentationUpdated;
                lastOnnxHadLiquid = false;
            }
        }
        if (subscribedSimManager != simulationManager) {
            if (subscribedSimManager != null)
                subscribedSimManager.FailureCaptured -= HandleFailureCaptured;
            subscribedSimManager = simulationManager;
            if (subscribedSimManager != null)
                subscribedSimManager.FailureCaptured += HandleFailureCaptured;
        }
    }

    void UnbindRobotEvents()
    {
        if (subscribedRobotMovement != null) {
            subscribedRobotMovement.LiquidDetected -= HandleRobotLiquidDetected;
            subscribedRobotMovement = null;
        }
        if (subscribedDetector != null) {
            subscribedDetector.SegmentationUpdated -= HandleSegmentationUpdated;
            subscribedDetector = null;
        }
        if (subscribedSimManager != null) {
            subscribedSimManager.FailureCaptured -= HandleFailureCaptured;
            subscribedSimManager = null;
        }
    }

    void HandleRobotLiquidDetected(RobotLiquidDetectionInfo info)
    {
        lastLoggedDetectionCount = info.sequence;
        simulationManager?.RefreshRobotViewAnalysisNow();
        simulationPanel?.AddLog(info.ToLogString());
    }

    void HandleSegmentationUpdated(RobotViewSegmentationResult result)
    {
        if (result == null) return;
        bool detected = result.HasLiquid;
        if (detected == lastOnnxHadLiquid) return;
        lastOnnxHadLiquid = detected;

        if (detected) {
            float conf = result.confidence;
            string confStr = conf > 0f ? " (신뢰도 " + (conf * 100f).ToString("F0") + "%)" : "";
            simulationPanel?.SetStatus("액체 후보 감지" + confStr);
        } else {
            simulationPanel?.SetStatus("미감지");
        }
    }

    void HandleFailureCaptured(int count)
    {
        simulationPanel?.SetDiagnostic("미감지 캡처 #" + count + " 저장");
    }

    // ── Internal: visibility ───────────────────────────────────────────
    void SetVisible(bool visible)
    {
        isVisible = visible;
        if (canvasRoot != null) canvasRoot.SetActive(visible);
    }

    // ── Internal: Diagnostic line ──────────────────────────────────────
    void RefreshSimulationPanelDiagnostic()
    {
        if (simulationPanel == null || !runStarted) return;
        var det = segmentationDetector ?? simulationManager?.robotViewSegmentationDetector;
        int  onnxRuns  = det != null ? det.SuccessfulInferenceCount : 0;
        int  gtEvents  = ResolveConfirmedGtMatchCount(det);
        float fps      = det != null ? det.LastInferenceFps          : 0f;
        simulationPanel.SetDiagnostic($"ONNX 추론 {onnxRuns}회  GT 일치 {gtEvents}건  {fps:F1} fps");
    }

    // ── Internal: Stage tracking ────────────────────────────────────────
    int ResolveConfirmedGtMatchCount(RobotViewSegmentationSentisDetector det)
    {
        int confirmed = robotMovement != null ? robotMovement.DetectionEventCount : 0;
        if (confirmed <= 0 && simulationManager != null) {
            confirmed = simulationManager.OnnxDetectionCount;
        }

        int rawGtEvents = det != null ? det.GtDetectionEventCount : 0;
        return Mathf.Min(rawGtEvents, Mathf.Max(0, confirmed));
    }

    void TrackStageTransition()
    {
        var stage = ResolveStage();
        if (stage == previousStage) return;
        var prev = previousStage;
        previousStage = stage;

        if (stage == DashboardStage.Detection && robotMovement != null) {
            if (robotMovement.DetectionEventCount != lastLoggedDetectionCount
                && !string.IsNullOrEmpty(robotMovement.LastLiquidDetectionSummary)) {
                lastLoggedDetectionCount = robotMovement.DetectionEventCount;
                simulationPanel?.AddLog(robotMovement.LastLiquidDetectionSummary);
            }
            return;
        }

        if (stage == DashboardStage.Complete && prev != DashboardStage.Complete) {
            AddMissedLiquidSummaryLog();
            simulationPanel?.AddLog("순회 완료");
            Debug.Log("[Dashboard] 순회 완료 - 결과창 자동 전환 비활성화");

            // 완료 시점에 elapsed·fps 고정 후 스냅샷 동결 (결과창에서 live 재계산 방지)
            float completedElapsed = runStarted ? Time.unscaledTime - runStartedAt : 0f;
            var   det = segmentationDetector ?? simulationManager?.robotViewSegmentationDetector;
            float completedFps = 0f;
            if (det != null && det.SuccessfulInferenceCount > 0 && completedElapsed > 0f)
                completedFps = det.SuccessfulInferenceCount / completedElapsed;
            else if (det != null && det.LastInferenceFps > 0f)
                completedFps = det.LastInferenceFps;
            // mapLabel: 방 크기 선택 인덱스 기반 (고정 프리셋 폐기 후 대체)
            string mapLabel = setupPanel != null ? setupPanel.ResolveMapLabel() : "-";
            resultPanel?.FreezeSnapshot(mapLabel, completedElapsed, completedFps);

            // 세션 폴더를 ResultPanel에 전달 (저장 경로 통일)
            if (simulationManager != null && !string.IsNullOrEmpty(simulationManager.SimSessionDir))
                resultPanel?.SetSessionDirectory(simulationManager.SimSessionDir);

            if (autoSaveCsvOnComplete)  resultPanel?.SaveFinalSummaryCsv();
            if (autoSaveJsonOnComplete) resultPanel?.SaveExperimentJson();

        }
    }

    // ── Internal: misc ─────────────────────────────────────────────────
    void AddMissedLiquidSummaryLog()
    {
        if (simulationPanel == null) return;

        GameObject[] liquids;
        try { liquids = GameObject.FindGameObjectsWithTag("Liquid"); }
        catch (UnityException) { return; }

        int total = liquids != null ? liquids.Length : 0;
        if (total <= 0) {
            simulationPanel.AddLog("미탐 액체 0개 / 전체 0개");
            return;
        }

        var handled = robotMovement != null ? robotMovement.GetHandledLiquidSnapshot() : new List<GameObject>();
        const float matchDistance = 0.75f;
        var missedPositions = new List<Vector3>();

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
                missedPositions.Add(liquid.transform.position);
            }
        }

        if (missedPositions.Count > 0) {
            int shown = Mathf.Min(4, missedPositions.Count);
            var parts = new List<string>(shown);
            for (int i = 0; i < shown; i++) {
                Vector3 p = missedPositions[i];
                parts.Add($"({p.x:F1}, {p.z:F1})");
            }

            string suffix = missedPositions.Count > shown ? ", ..." : "";
            simulationPanel.AddLog("미탐 위치: " + string.Join(", ", parts) + suffix);
        }

        simulationPanel.AddLog($"미탐 액체 {missedPositions.Count}개 / 전체 {total}개");
    }

    void PlaceDebugLiquidAheadOfRobot()
    {
        if (robotMovement == null) return;
        GameObject[] liquids;
        try { liquids = GameObject.FindGameObjectsWithTag("Liquid"); }
        catch (UnityException) { return; }
        if (liquids == null || liquids.Length == 0) return;

        GameObject best = null; float bestDist = float.MaxValue;
        var robotPos = robotMovement.transform.position;
        foreach (var l in liquids) {
            if (l == null || !l.activeInHierarchy) continue;
            float d = Vector3.Distance(robotPos, l.transform.position);
            if (d < bestDist) { bestDist = d; best = l; }
        }
        if (best == null) return;

        float fwd = 1.5f; // default distance
        Vector3 forward = robotMovement.transform.forward; forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 target = robotPos + forward * fwd;
        target.y = best.transform.position.y;
        best.transform.position = target;

        var scale = best.transform.localScale;
        best.transform.localScale = new Vector3(Mathf.Max(scale.x, 1.2f), scale.y, Mathf.Max(scale.z, 1.2f));
        simulationPanel?.AddLog("Debug liquid placed ahead of robot");
    }

    void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(es);
    }

    void LogRuntimeDebugHeartbeat()
    {
        if (simulationManager == null || !simulationManager.debugLogSegmentationDetectionsWithoutStoppingRobot) return;
        if (Time.unscaledTime - lastRuntimeDebugLogTime < 1f) return;
        lastRuntimeDebugLogTime = Time.unscaledTime;
        Debug.Log($"[Dashboard][Runtime] page={page} visible={isVisible} runStarted={runStarted} stage={ResolveStage()} timeScale={Time.timeScale:F2}");
    }

    void LogSimHeartbeat()
    {
        if (!runStarted || Time.unscaledTime - lastHeartbeatTime < 10f) return;
        lastHeartbeatTime = Time.unscaledTime;
        var det = segmentationDetector ?? simulationManager?.robotViewSegmentationDetector;
        Debug.Log($"[SIM] t={Time.unscaledTime:F0}s stage={ResolveStage()} coverage={ResolveCoverage01() * 100f:F1}% | " +
                  (det != null ? $"infer={det.SuccessfulInferenceCount}/{det.TotalInferenceCount} fps={det.LastInferenceFps:F1}" : "det=null"));
    }

    static GameObject GetCanvasDirectChild(Transform t)
    {
        while (t != null && t.parent != null && t.parent.GetComponent<Canvas>() == null)
            t = t.parent;
        return t != null ? t.gameObject : null;
    }

    static string StageLabel(DashboardStage s)
    {
        switch (s) {
            case DashboardStage.Detection: return "탐지됨";
            case DashboardStage.Paused:    return "일시정지 됨";
            case DashboardStage.Complete:  return "순회 완료";
            default:                        return "탐색 중";
        }
    }
}
