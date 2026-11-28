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
        EnsureRunComponents();
        SetupLayoutForResolutions();
        if (simulationPanel != null) liveView = simulationPanel.GetComponent<SimulationLiveView>() ?? simulationPanel.gameObject.AddComponent<SimulationLiveView>();
        liveView?.Init(this);
        if (resultPanel != null) resultRunsView = resultPanel.GetComponent<ResultRunsView>() ?? resultPanel.gameObject.AddComponent<ResultRunsView>();
        resultRunsView?.Init(this);

        page = startOnSetupPage ? DashboardPage.Setup : DashboardPage.Simulation;
        SetVisible(visibleOnStart);
        RefreshAll();
    }

    /// <summary>
    /// 해상도 대응: 1920×1080 기준 화면을 가로 기준(Match 0)으로 맞춰 4:3 에서도 가로가 줄지 않게(세로 여유가 생김).
    /// 글씨: 작은 글씨(18 미만)를 1.3배로 키우되 칸에 안 들어가면 원래 크기까지 줄어들게(best fit).
    /// </summary>
    void SetupLayoutForResolutions()
    {
        var canvas = setupPanel != null ? setupPanel.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null && canvasRoot != null) canvas = canvasRoot.GetComponent<Canvas>();
        if (canvas == null) return;
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null) {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
        }
        // 시작 화면은 위/아래/전체 늘림 앵커가 섞여 있어 4:3 에서 세로가 늘면 줄끼리 겹침 → 16:9 비율을 유지(4:3 에서는 위아래 여백)
        var setupRoot = setupPanel != null ? GetCanvasDirectChild(setupPanel.transform) : null;
        if (setupRoot != null && setupRoot.GetComponent<AspectRatioFitter>() == null) {
            var fit = setupRoot.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            var srt = (RectTransform)setupRoot.transform;
            srt.pivot = new Vector2(0.5f, 0.5f);
            // 안쪽 Screen 은 바깥 오프셋(왼쪽 +32)을 상쇄하는 음수 오프셋을 갖고 있었음 → 비율 상자에 꼭 맞게
            var screen = setupRoot.transform.Find("Screen") as RectTransform;
            if (screen != null) { screen.anchorMin = Vector2.zero; screen.anchorMax = Vector2.one; screen.offsetMin = new Vector2(8f, 8f); screen.offsetMax = new Vector2(-8f, -8f); }
        }
        // 시작 화면은 라벨 바로 뒤에 값이 붙어 있는 줄이 많아(라벨 칸이 넓음) 15 이상은 그대로 두고 아주 작은 글씨만 키움
        foreach (var t in canvas.GetComponentsInChildren<Text>(true)) {
            if (t == null || t.fontSize >= 18) continue;
            if (setupRoot != null && t.transform.IsChildOf(setupRoot.transform) && t.fontSize >= 15) continue;
            int orig = t.fontSize;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.Max(8, orig);
            t.resizeTextMaxSize = Mathf.RoundToInt(orig * 1.3f);
            t.fontSize = t.resizeTextMaxSize;
        }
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

    // ── 실행 기록·반복 테스트 ──────────────────────────────────────────
    public LiveGtScorer Scorer { get; private set; }
    public RepeatTestRunner Runner { get; private set; }
    public RunSet CurrentRunSet { get; private set; }
    public bool IsRepeatRunning => Runner != null && Runner.Running;
    Coroutine repeatCo;
    RunRecord singleRecord;
    bool singleFinishing;
    SimulationLiveView liveView;
    ResultRunsView resultRunsView;

    void EnsureRunComponents()
    {
        if (Scorer == null) Scorer = GetComponent<LiveGtScorer>() ?? gameObject.AddComponent<LiveGtScorer>();
        if (Runner == null) Runner = GetComponent<RepeatTestRunner>() ?? gameObject.AddComponent<RepeatTestRunner>();
        if (TemporalLiquidFilter.Instance == null) { if (GetComponent<TemporalLiquidFilter>() == null) gameObject.AddComponent<TemporalLiquidFilter>(); }
        if (PredictionDecisionController.Instance == null) { if (GetComponent<PredictionDecisionController>() == null) gameObject.AddComponent<PredictionDecisionController>(); }
    }

    public string CurrentModelName()
    {
        var det = segmentationDetector ?? simulationManager?.robotViewSegmentationDetector;
        return det?.config?.modelAsset != null ? det.config.modelAsset.name : "미연결";
    }

    public bool IsExplorationComplete() =>
        ResolveCoverage01() >= 0.98f || (robotMovement != null && robotMovement.HasCompletedExploration);

    public float CoveragePercent() => ResolveCoverage01() * 100f;

    void StartConfiguredSimulation(bool allowAutoStartOverrides)
    {
        BindReferences();
        PushReferencesToPanels();
        if (setupPanel == null) return;
        setupPanel.BindSceneReferences();
        EnsureRunComponents();
        if (IsRepeatRunning) return;
        Time.timeScale = 1f;   // 결과 화면에서 0 으로 멈춘 상태에서 다시 실행할 때
        resultPanel?.UnfreezeSnapshot();
        if (TemporalLiquidFilter.Instance != null) TemporalLiquidFilter.Instance.active = setupPanel.temporalFilterEnabled;

        if (setupPanel.batchModeEnabled) {
            simulationPanel?.ClearLog();
            var s = new RepeatTestRunner.Settings {
                count = setupPanel.configuredIterations, baseSeed = setupPanel.repeatBaseSeed, randomRoom = setupPanel.repeatRandomRoom,
                randomNegatives = setupPanel.repeatRandomNegatives, maxNegatives = setupPanel.repeatMaxNegatives, timeLimit = setupPanel.repeatTimeLimitSeconds, timeLimitByRoom = setupPanel.repeatTimeLimitByRoom, fastMode = setupPanel.repeatFastMode, maxClutter = setupPanel.repeatMaxClutter, clutterFixed = setupPanel.repeatClutterFixed, backgroundLoad = setupPanel.repeatBackgroundLoad,
                randomFurniture = setupPanel.repeatRandomFurniture, maxFurniture = setupPanel.repeatMaxFurniture, writeFrameLogs = setupPanel.repeatWriteFrameLogs, timeScale = setupPanel.repeatTimeScale,
                density = setupPanel.repeatUseRoomDensity ? Mathf.Clamp(setupPanel.repeatDensity, 0.5f, 2f) : 0f };
            CurrentRunSet = null;
            Debug.Log($"[Dashboard] 반복 테스트 시작 N={s.count} seed={s.baseSeed} roomRandom={s.randomRoom} neg={s.randomNegatives}");
            repeatCo = StartCoroutine(RepeatMain(s));
            return;
        }

        int seed = UnityEngine.Random.Range(0, int.MaxValue);
        CurrentRunSet = new RunSet { repeat = false, planned = 1, baseSeed = seed, model = CurrentModelName() };
        CurrentRunSet.Begin();
        singleRecord = new RunRecord { index = 1, seed = seed, model = CurrentRunSet.model, room = setupPanel.ResolveMapLabel(), furniture = setupPanel.configuredFurnitureCount };
        singleFinishing = false;
        Scorer.fpDir = CurrentRunSet.outDir + "/fp"; Scorer.fpTag = "run";
        StartCoroutine(StartIterationAsync(seed, () => RepeatTestRunner.FillConditions(singleRecord, this, new List<HardNegativeObject>())));
    }

    IEnumerator RepeatMain(RepeatTestRunner.Settings s)
    {
        SetPage(DashboardPage.Simulation);
        CurrentRunSet = null;
        int passes = setupPanel.repeatFilterBoth ? 2 : 1;
        for (int pass = 0; pass < passes; pass++) {
            if (setupPanel.repeatFilterBoth && TemporalLiquidFilter.Instance != null) TemporalLiquidFilter.Instance.active = pass == 1;   // 끔 → 켬
            CurrentRunSet = null;
            var co = Runner.Run(this, setupPanel, s);
            // Run 이 시작하자마자 Set 을 만들므로 한 프레임 뒤 결과 묶음 연결
            while (co.MoveNext()) {
                if (CurrentRunSet == null && Runner.Set != null) CurrentRunSet = Runner.Set;
                yield return co.Current;
            }
            if (Runner.Set != null) Debug.Log("[Dashboard] 반복 세트 끝(필터 " + (TemporalLiquidFilter.Active ? "켬" : "끔") + "): " + Runner.Set.outDir);
            if (pass + 1 < passes) { SetPage(DashboardPage.Simulation); yield return new WaitForSecondsRealtime(2f); }
        }
        if (setupPanel.repeatFilterBoth && TemporalLiquidFilter.Instance != null) TemporalLiquidFilter.Instance.active = setupPanel.temporalFilterEnabled;
        repeatCo = null;
    }

    /// <summary>
    /// 한 회차 시작: 시드 고정 → 설정 적용 → 시나리오(로봇 시작·액체, scenarioSeed) → scenarioReady(물체 배치·조건 기록) → 로봇 출발 → GT 비교 시작
    /// </summary>
    public IEnumerator StartIterationAsync(int seed, System.Action scenarioReady, System.Func<bool> acceptLayout = null, int? placementSeed = null)
    {
        BindReferences();
        PushReferencesToPanels();
        EnsureRunComponents();
        currentSeed = seed;
        UnityEngine.Random.InitState(seed);
        setupPanel.ApplySetupToSystems();
        if (coverageTracker != null) coverageTracker.ResetCoverage();
        if (simulationManager != null) simulationManager.scenarioSeed = placementSeed ?? seed;
        PrepareSimulationLogSession();
        Debug.Log($"[Dashboard] 회차 시작 seed={seed}");
        // 액체를 지그재그 경로 전체에 고르게(예전: 로봇 시작 기준 앞쪽 35% 우선)
        var lm = FindAnyObjectByType<LiquidManager>();
        if (lm != null) lm.preferEarlyNavPathCandidates = !setupPanel.liquidOnEarlyPathOnly;
        bool accepted = true;
        yield return StartCoroutine(StartSimulationAsync(scenarioReady, () => accepted = acceptLayout?.Invoke() ?? true));
        if (!accepted) yield break;
        StartCoroutine(RecomputeReachableLater());
        Scorer.lightingLabel = setupPanel.ResolveLightingLabel();
        if (segmentationDetector != null && robotDownCamera != null) Scorer.Begin(segmentationDetector, robotDownCamera, robotMovement);
        if (PredictionDecisionController.Instance != null) PredictionDecisionController.Instance.Begin(this, setupPanel.decisionByPrediction);
        simulationPanel?.AddLog(IsRepeatRunning ? $"회차 {Runner.Current}/{Runner.Total} 시작 (시드 {seed})" : $"시뮬레이션 시작 (시드 {seed})");
    }

    // 가구 NavMeshObstacle 구멍(정지 후 0.5초)이 반영된 뒤 도달 가능 칸 다시 계산
    IEnumerator RecomputeReachableLater()
    {
        yield return new WaitForSecondsRealtime(1.0f);
        if (coverageTracker != null && robotMovement != null) coverageTracker.RecomputeReachable(robotMovement.transform.position);
    }

    /// <summary>회차 끝: 로봇 정지·추론 끔·누적 초기화(페이지·로그는 그대로)</summary>
    public void EndIteration()
    {
        if (PredictionDecisionController.Instance != null) PredictionDecisionController.Instance.End();
        Time.timeScale = 1f;
        if (robotMovement != null) robotMovement.ForceStop();
        if (coverageTracker != null) coverageTracker.ResetCoverage();
        if (simulationManager != null) {
            if (simulationManager.IsSimulationRunning) simulationManager.StopSimulation();
            simulationManager.ResetForNextSimulation();
        }
        runStarted = false;
    }

    public void OnRunSetFinished(RunSet set)
    {
        CurrentRunSet = set;
        simulationPanel?.AddLog($"반복 끝: {set.records.Count}회 · 저장 {set.outDir}");
        SetPage(DashboardPage.Result);
    }

    IEnumerator FinishSingleRun()
    {
        singleFinishing = true;
        LiveGtScorer.Metrics got = null;
        yield return Scorer.EndAsync(m => got = m);
        if (singleRecord != null && CurrentRunSet != null && !CurrentRunSet.repeat) {
            singleRecord.m = got ?? new LiveGtScorer.Metrics();
            singleRecord.coverage = CoveragePercent();
            singleRecord.endReason = "coverage";
            CurrentRunSet.Append(singleRecord);
            CurrentRunSet.finished = true;
            CurrentRunSet.WriteSummary();
            simulationPanel?.AddLog("결과 저장: " + CurrentRunSet.outDir);
        }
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

    IEnumerator StartSimulationAsync(System.Action scenarioReady = null, System.Func<bool> acceptLayout = null)
    {
        yield return null;

        // 예전 SimulationManager.SimulationLoop 반복 경로는 쓰지 않음(방 크기 변경 불가) — 반복은 RepeatTestRunner 가 회차마다 이 경로를 부름
        const bool simHandlesInit = false;

        if (simulationManager != null) {
            yield return StartCoroutine(simulationManager.InitializeScenarioAsync());
            // 바닥 광택(FloorManager 가 Random 으로 정함)도 시드로 고정
            if (simulationManager.scenarioSeed >= 0) UnityEngine.Random.InitState(unchecked(simulationManager.scenarioSeed * 131 + 99));
            setupPanel.ApplyConfiguredFloor();
            setupPanel.ApplyLightOverride(true);
            simulationManager.ResetRobotViewSegmentationRuntimeStats();
            // InitializeScenarioAsync 마지막에 SetInferenceEnabled(false)가 호출되므로 재활성화
            simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
        }
        scenarioReady?.Invoke();   // 로봇 출발 전: 시작 위치·액체가 정해진 상태
        if (acceptLayout != null && !acceptLayout()) yield break;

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

        // 반복 테스트 중단(그때까지 회차는 runs.csv 에 남음) + GT 비교 종료
        if (repeatCo != null) { StopCoroutine(repeatCo); repeatCo = null; }
        if (Runner != null) { Runner.ForceEnd(); Runner.ClearNegatives(); }   // 코루틴을 멈췄으므로 실행 상태·설정을 여기서 정리(바로 다시 시작 가능)
        if (Scorer != null && Scorer.Running) Scorer.End();
        if (CurrentRunSet != null && CurrentRunSet.repeat && !CurrentRunSet.finished && CurrentRunSet.records.Count > 0) { CurrentRunSet.finished = true; CurrentRunSet.WriteSummary(); }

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
    // 3인칭(장면) 뷰는 텍스처가 없어 빈 화면이 되던 경로 — 새 시뮬레이션 화면은 로봇 카메라·탑뷰를 함께 보여 주므로 로봇 카메라로 돌림
    public void SetSceneView() => simulationPanel?.SetRobotView();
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
        if (nextPage == DashboardPage.Result) resultRunsView?.Show(CurrentRunSet);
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
        bool done = (runStarted && ResolveCoverage01() >= 0.98f)
                 || (runStarted && robotMovement != null && robotMovement.HasCompletedExploration);
        if (done) return DashboardStage.Complete;
        if (runStarted && Mathf.Approximately(Time.timeScale, 0f)) return DashboardStage.Paused;
        return DashboardStage.Exploring;
    }

    bool CanOpenResultPage()
    {
        if (CurrentRunSet != null && CurrentRunSet.finished) return true;
        if (IsRepeatRunning) return false;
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
            if (IsRepeatRunning) Time.timeScale = Runner.TimeScale;
            else ApplySelectedSimulationSpeed(forceResume: true);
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
            if (IsRepeatRunning) return;   // 반복 중에는 RepeatTestRunner 가 회차를 마무리
            if (Scorer != null && Scorer.Running && !singleFinishing) StartCoroutine(FinishSingleRun());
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

    public void ToggleGtOutline() => liveView?.ToggleGt();

    public string CurrentStageLabel() => IsRepeatRunning && Runner.Pending == null ? "회차 준비 중" : StageLabel(ResolveStage());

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
