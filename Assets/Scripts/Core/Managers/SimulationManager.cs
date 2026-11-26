using System.Collections.Generic;
using System.IO;
using System.Collections;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class SimulationManager : MonoBehaviour
{
    [Header("Config")]
    public int totalIterations = 100;
    public float waitBetweenIterations = 0.5f;

    [Header("Batch Completion")]
    [Range(1f, 100f)] public float targetCoveragePercent = 95f;
    [Min(1f)] public float maxIterationDurationSeconds = 90f;
    [Min(0f)] public float postIterationCooldownSeconds = 0.5f;

    [Header("Batch Randomization")]
    public bool useBatchLightIntensityOverride = false;
    [Min(0f)] public float batchLightPrimaryIntensityMin = 0f;
    [Min(0f)] public float batchLightPrimaryIntensityMax = 3.2f;

    [Header("Scene Mode")]
    public bool useFixedIndoorTestbed = true;
    public bool rebuildEnvironmentOnStart = true;
    public bool applyLayoutOnStart = true;
    public bool spawnFurnitureOnStart = false;  // 씬 시작 시 가구 미배치 (RunIteration에서만 배치)
    public bool spawnLiquidsOnStart = true;
    public bool applyLightingOnStart = false;

    [Header("Systems")]
    public RoomBuilder roomBuilder;
    public SceneAutoLayout sceneAutoLayout;
    public EnvironmentRandomizer environmentRandomizer;
    public NavMeshSurface navMeshSurface;
    public LightingManager lightingManager;

    [Header("Lighting")]
    public LightingProfile[] lightingProfiles;

    [Header("Floor")]
    public FloorManager floorRandomizer;
    public bool randomizeFloorOnIterationStart = true;

    [Header("Furniture")]
    public FurnitureManager furnitureRandomizer;

    [Header("Liquid")]
    public LiquidManager liquidRandomizer;

    [Header("Robot Start")]
    public RobotStartRandomizer robotStartRandomizer;

    [Header("Robot")]
    public BasicRobotNavMovement robotMovement;
    public RobotDownCameraController robotDownCamera;
    public RobotViewSegmentationSentisDetector robotViewSegmentationDetector;

    [Header("Segmentation")]
    public RobotViewSegmentationDetector segmentationDetector;

    [Header("Future Runtime Toggles")]
    public bool enableEnvironmentRandomization;
    public bool enableRobotAutonomy;
    public bool enableRobotCameraCapture;
    public bool enableBatchSimulation;

    [Header("Navigation")]
    public bool buildNavMeshOnStart = true;
    public LayerMask navMeshBuildLayerMask = ~0;
    public CollectObjects navMeshCollectObjects = CollectObjects.All;
    public NavMeshCollectGeometry navMeshCollectGeometry = NavMeshCollectGeometry.PhysicsColliders;
    public bool ignoreNavMeshAgentsWhileBuilding = true;
    public bool ignoreNavMeshObstaclesWhileBuilding = true;

    [Header("Robot View Debug")]
    public bool enableRobotViewDebugOverlay = false;
    public bool debugOverlayVisibleOnStart = false;
    public RenderTexture robotViewDebugTexture;
    public Vector2 debugOverlaySize = new Vector2(512f, 512f);
    public Vector2 debugOverlayMargin = new Vector2(24f, 24f);
    public float debugOverlayTopSafeOffset = 32f;
    public KeyCode toggleRobotViewDebugOverlayKey = KeyCode.F2;
    public KeyCode refreshRobotViewDebugKey = KeyCode.F6;
    public KeyCode swapRobotViewScreenKey = KeyCode.F1;

    [Header("Robot View Detection Debug")]
    public bool showRobotViewAnalysisOverlay = false;
    public bool enableRobotViewMaskOverlay = true;
    public bool preferSegmentationMaskOverlay = true;
    public bool enableGroundTruthBoundingBoxes = true;
    public bool enableModelPredictionBoundingBoxes = true;
    public float robotViewAnalysisInterval = 0.5f;
    [Tooltip("추론 목표 횟수(초당). 로봇 시점 분석 주기(robotViewAnalysisInterval)보다 짧으면 이 값을 쓴다. 0 = 끔")]
    [Min(0f)] public float segmentationTargetHz = 30f;

    [Header("Detection Event Log")]
    public bool enableDetectionEventLog = true;
    public bool enableProximityPauseEventLog = true;
    public string detectionEventLogFolderName = "DetectionEventLogs";
    public SimulationVideoRecorder videoRecorder;

    [Header("Robot View Dataset Capture")]
    public bool enableRobotViewDatasetCapture = false;
    public bool continuousDatasetCapture = false;
    public float continuousDatasetCaptureInterval = 0.5f;
    public KeyCode captureSingleRobotViewFrameKey = KeyCode.F8;
    public KeyCode toggleContinuousDatasetCaptureKey = KeyCode.F9;
    public string datasetCaptureFolderName = "RobotViewCaptures";
    public Vector2Int datasetExportResolution = new Vector2Int(512, 512);
    public bool autoCaptureDebugDetectFrames = true;
    public bool debugDetectCaptureRequireGroundTruth = false;
    public string debugDetectCaptureFolderName = "RobotViewDebugDetectCaptures";
    [Min(0f)] public float debugDetectCaptureCooldown = 1.0f;
    public bool autoCaptureGtAlignedFrames = false;
    public string gtAlignedCaptureFolderName = "RobotViewGtAlignedCaptures";
    [Min(0f)] public float gtAlignedCaptureCooldown = 2.0f;
    public bool autoCaptureFailureFrames = true;
    [Min(0f)] public float failureCaptureCooldown = 2.0f;

    [Header("Robot Detection Loop")]
    public bool notifyRobotControllerFromPredictions = false;
    public bool notifyRobotControllerFromGroundTruth = false;
    public bool suppressGroundTruthDetectionWhenPredictionsExist = false;
    public bool driveSegmentationInferenceFromRobotViewAnalysis = true;
    public bool allowRobotViewSegmentationInference = false;
    public bool debugLogSegmentationDetectionsWithoutStoppingRobot = false;
    public bool enableProximityPauseDiagnostics = true;
    [Range(0f, 0.05f)] public float proximityVisibleGtPixelRatioThreshold = 0.001f;

    [Header("Proximity GT Validation")]
    [Tooltip("Proximity pause 중 ONNX 결과를 GT 마스크로 검증 후 감지 등록")]
    public bool requireProximityGtValidation = true;
    [Range(0f, 1f)] public float proximityGtRecallThreshold = 0.05f;
    [Range(0f, 0.05f)] public float proximityGtMinPredictedRatio = 0.002f;
    [Min(1), Tooltip("같은 proximity pause 내 GT 검증 연속 실패 횟수. 이 횟수 이상 실패하면 GT 무시하고 ONNX raw 신호만으로 탐지 등록.")]
    public int proximityGtMaxRetries = 3;
    [Range(0.0005f, 0.25f)] public float groundTruthDetectionMinNormalizedArea = 0.018f;
    [Range(0f, 0.2f)] public float groundTruthDetectionViewMargin = 0.025f;
    public float groundTruthDetectionMaxDistance = 3.0f;
    public bool enableSegmentationTemporalConsensus = true;
    [Min(1)] public int segmentationConsensusRequiredHits = 2;
    [Min(0.05f)] public float segmentationConsensusTimeout = 0.6f;
    [Range(0f, 1f)] public float segmentationConsensusMinBoxIou = 0.2f;
    [Range(0f, 1f)] public float segmentationConsensusMaxCenterDistance = 0.18f;
    public bool enableSegmentationAcceptanceRegion = false;
    public Rect segmentationAcceptanceRegionNormalized = new Rect(0f, 0.34f, 1f, 0.66f);
    public bool enableSegmentationExclusionRegion = false;
    public Rect segmentationExclusionRegionNormalized = new Rect(0.58f, 0.20f, 0.24f, 0.22f);
    public bool enableSegmentationSecondaryExclusionRegion = false;
    public Rect segmentationSecondaryExclusionRegionNormalized = new Rect(0.8f, 0.48f, 0.2f, 0.16f);
    public bool enableSegmentationTertiaryExclusionRegion = false;
    public Rect segmentationTertiaryExclusionRegionNormalized = new Rect(0f, 0.34f, 0.22f, 0.12f);
    public bool autoCaptureOnRobotDetection = false;

    [Header("State (Read Only)")]
    public int currentIteration;
    [SerializeField] private bool isRunning;
    [SerializeField] private int completedIterations;

    private readonly List<GameObject> groundTruthBoundingBoxPool = new List<GameObject>();
    private readonly List<GameObject> modelPredictionBoundingBoxPool = new List<GameObject>();

    private GameObject robotViewDebugRoot;
    private RawImage swappedFullscreenImage;
    private RawImage robotViewDebugImage;
    private RawImage robotViewMaskImage;
    private RectTransform groundTruthBoundingBoxLayer;
    private RectTransform modelPredictionBoundingBoxLayer;
    private Text robotViewHeaderLabel;
    private Text debugShortcutLabel;
    private Font builtInFont;
    private Camera thirdPersonPreviewCamera;
    private RenderTexture thirdPersonPreviewTexture;
    private bool isRobotViewSwappedToMainScreen;

    private RobotViewGroundTruthAnalyzer robotViewAnalyzer;
    private RobotViewDatasetCaptureService datasetCaptureService;
    private RobotViewDatasetCaptureService debugDetectCaptureService;
    private RobotViewDatasetCaptureService gtAlignedCaptureService; // gt_aligned + failure 통합
    private RobotViewAnalysisResult latestRobotViewAnalysis;
    private IReadOnlyList<YoloDetectionResult> latestPredictionResults;
    private RobotViewSegmentationResult latestSegmentationResult;
    private readonly List<YoloDetectionResult> segmentationDetectionScratch = new List<YoloDetectionResult>();
    private readonly List<YoloDetectionResult> robotStopDetectionScratch = new List<YoloDetectionResult>();
    private readonly ProximityPauseDiagnostics proximityPauseDiagnostics = new ProximityPauseDiagnostics();
    /// <summary>현재 proximity pause 중 ONNX 확인을 이미 등록했으면 true (중복 카운트 방지).</summary>
    private bool _proximityOnnxAcceptedThisPause;
    /// <summary>현재 proximity pause 내 GT 검증 연속 실패 횟수. proximityGtMaxRetries 초과 시 fallback 허용.</summary>
    private int _proximityGtFailCountThisPause;

    private System.IO.StreamWriter _eventLogWriter;
    private System.IO.StreamWriter _proximityPauseEventLogWriter;
    private int _eventLogFrameIndex;
    private int _proximityPauseEventLogIndex;
    private float _eventLogSessionStartTime;
    private string _sessionStartUtc = "";
    private string _sessionModelTypeOverride = "";
    private string _sessionModelFileOverride = "";
    private string _sessionLiquidTypeOverride = "";
    private string _sessionFloorLabelOverride = "";
    private string _sessionLightingLabelOverride = "";
    private string _sessionInputResolutionOverride = "";
    public event System.Action<int> FailureCaptured; // 인수: 누적 캡처 수

    /// <summary>현재 시뮬레이션 세션의 루트 폴더 (Logs/{yyyyMMdd_HHmmss}/). 모든 출력 파일이 여기에 저장됨.</summary>
    public string SimSessionDir { get; private set; } = "";

    private float nextRobotViewAnalysisTime;
    private float nextRobotViewCaptureTime;
    private float lastSegmentationDebugLogTime = float.NegativeInfinity;
    private Vector3 lastSegmentationDebugLogPosition;
    private bool hasLastSegmentationDebugLogPosition;
    private float lastRawSegmentationDebugLogTime = float.NegativeInfinity;
    private float lastSegmentationHandlerDebugLogTime = float.NegativeInfinity;
    private float lastSegmentationFilterDebugLogTime = float.NegativeInfinity;
    private float lastSegmentationQualityDebugLogTime = float.NegativeInfinity;
    private float lastSegmentationGateDebugLogTime = float.NegativeInfinity;
    private float lastSegmentationLoopDebugLogTime = float.NegativeInfinity;
    private float lastSegmentationUpdateHeartbeatLogTime = float.NegativeInfinity;
    private float lastDebugDetectCaptureTime = float.NegativeInfinity;
    private int debugDetectAutoCaptureCount;
    private float lastGtAlignedCaptureTime = float.NegativeInfinity;
    private int gtAlignedAutoCaptureCount;
    private float lastFailureCaptureTime = float.NegativeInfinity;
    private int failureAutoCaptureCount;
    private string _lastEventCaptureFrame = "";
    private Rect lastSegmentationConsensusRect;
    private float lastSegmentationConsensusObservationTime = float.NegativeInfinity;
    private int segmentationConsensusHitCount;
    private bool hasSegmentationConsensusRect;
    private bool iterationCompletionRequested;
    private float lastIterationCoveragePercent;
    private BasicRobotNavMovement subscribedRobotMovement;
    [SerializeField] private int proximityDiagnosticPauseCount;
    [SerializeField] private int proximityDiagnosticVisibleGtCount;
    [SerializeField] private int proximityDiagnosticRawCandidateCount;
    [SerializeField] private int proximityDiagnosticRejectedCount;
    [SerializeField] private int proximityDiagnosticRejectedMinAreaCount;
    [SerializeField] private int proximityDiagnosticRejectedMaxAreaCount;
    [SerializeField] private int proximityDiagnosticRejectedGeometryCount;
    [SerializeField] private int proximityDiagnosticRejectedEdgeCount;
    [SerializeField] private int proximityDiagnosticRejectedNoPixelsCount;
    [SerializeField] private int proximityDiagnosticRejectedUnknownCount;
    [SerializeField] private int proximityDiagnosticGtPassCount;
    [SerializeField] private int proximityDiagnosticRegisteredCount;

    public RobotViewAnalysisResult LatestRobotViewAnalysis => latestRobotViewAnalysis;
    public IReadOnlyList<YoloDetectionResult> LatestPredictionResults => latestPredictionResults;
    public RobotViewSegmentationResult LatestSegmentationResult => latestSegmentationResult;
    public bool HasLastRobotStopDetection { get; private set; }
    public YoloDetectionResult LastRobotStopDetection { get; private set; }
    public int OnnxDetectionCount { get; private set; }
    public bool HasLastOnnxDetection { get; private set; }
    public YoloDetectionResult LastOnnxDetection { get; private set; }
    public bool IsSimulationRunning => isRunning;
    public int CompletedIterations => completedIterations;
    public float LastIterationCoveragePercent => lastIterationCoveragePercent;

    public void SetRobotViewSegmentationInferenceEnabled(bool enabled)
    {
        allowRobotViewSegmentationInference = enabled;
        if (!enabled) {
            ResetSegmentationPromotionGate();
        }
        BindInferenceReferences();
        if (robotViewSegmentationDetector != null) {
            // GT 검증이 필요하면 config의 computeGroundTruthMetrics를 활성화
            if (enabled && requireProximityGtValidation && robotViewSegmentationDetector.config != null) {
                robotViewSegmentationDetector.config.computeGroundTruthMetrics = true;
            }
            robotViewSegmentationDetector.SetInferenceEnabled(enabled);
        }
        bool detectorEnabled = robotViewSegmentationDetector != null && robotViewSegmentationDetector.IsInferenceEnabled;
        var activeConfig = robotViewSegmentationDetector?.config;
        Debug.Log($"[ONNX] 추론 {(enabled ? "활성화" : "비활성화")} | allow={enabled} | inferenceEnabled={detectorEnabled} | initialized={robotViewSegmentationDetector?.IsInitialized} | slot={robotViewSegmentationDetector?.activeSlotIndex} | config={activeConfig?.name ?? "NULL"} thresh={activeConfig?.probabilityThreshold:F3} minPx={activeConfig?.minLiquidPixelRatio:F5}");
    }

    public void ResetRobotViewSegmentationRuntimeStats()
    {
        BindInferenceReferences();
        if (robotViewSegmentationDetector != null) {
            robotViewSegmentationDetector.ResetRuntimeStats();
        }
    }

    /// <summary>
    /// 시뮬레이션 중단(설정으로 돌아가기) 시 호출.
    /// 이전 시뮬레이션의 탐지/추론 누적이 다음 시뮬레이션에 영향주지 않도록 완전 초기화.
    /// </summary>
    public void ResetForNextSimulation()
    {
        // ONNX 누적 통계 초기화
        ResetRobotViewSegmentationRuntimeStats();
        // 탐지 프로모션 게이트 (temporal consensus) 초기화
        ResetSegmentationPromotionGate();
        // 마지막 감지 결과 초기화
        HasLastRobotStopDetection = false;
        LastRobotStopDetection    = default;
        OnnxDetectionCount        = 0;
        HasLastOnnxDetection      = false;
        LastOnnxDetection         = default;
        proximityPauseDiagnostics.Reset();
        SyncProximityDiagnosticCounters();
        // 추론 비활성화 (다음 시작 시 재활성화)
        SetRobotViewSegmentationInferenceEnabled(false);
        if (robotDownCamera != null) robotDownCamera.EndLiveDrive();
    }

    public bool CanRunRobotViewSegmentationInference()
    {
        if (!allowRobotViewSegmentationInference) {
            return false;
        }

        if (Mathf.Approximately(Time.timeScale, 0f)) {
            return false;
        }

        // IsLiquidCurrentlyDetected 체크 제거:
        // ONNX 감지 성공 시 SetRobotViewSegmentationInferenceEnabled(false)로 명시적 중단하므로 중복.
        // Proximity 정지 중에도 추론이 계속 실행되어야 하므로 해당 체크를 제거함.

        return true;
    }

    void BindRobotMovementLifecycle()
    {
        BasicRobotNavMovement candidate = robotMovement != null ? robotMovement : FindAnyObjectByType<BasicRobotNavMovement>();
        if (candidate == subscribedRobotMovement) {
            return;
        }

        if (subscribedRobotMovement != null) {
            subscribedRobotMovement.ExplorationCompleted -= HandleRobotExplorationCompleted;
            subscribedRobotMovement.ProximityFullStopStarted -= HandleProximityFullStopStarted;
            subscribedRobotMovement.ProximityFullStopEnded -= HandleProximityFullStopEnded;
        }

        subscribedRobotMovement = candidate;
        robotMovement = candidate;

        if (subscribedRobotMovement != null) {
            subscribedRobotMovement.ExplorationCompleted += HandleRobotExplorationCompleted;
            subscribedRobotMovement.ProximityFullStopStarted += HandleProximityFullStopStarted;
            subscribedRobotMovement.ProximityFullStopEnded += HandleProximityFullStopEnded;
        }
    }

    void UnbindRobotMovementLifecycle()
    {
        if (subscribedRobotMovement == null) {
            return;
        }

        subscribedRobotMovement.ExplorationCompleted -= HandleRobotExplorationCompleted;
        subscribedRobotMovement.ProximityFullStopStarted -= HandleProximityFullStopStarted;
        subscribedRobotMovement.ProximityFullStopEnded -= HandleProximityFullStopEnded;
        subscribedRobotMovement = null;
    }

    void HandleRobotExplorationCompleted(float coveragePercent)
    {
        iterationCompletionRequested = true;
        lastIterationCoveragePercent = coveragePercent;
        Debug.Log($"[SIM] Iteration completion signaled by robot. coverage={coveragePercent:F1}%");
    }

    void HandleProximityFullStopStarted(GameObject liquid)
    {
        if (!enableProximityPauseDiagnostics) {
            return;
        }

        string liquidName = liquid != null ? liquid.name : "unknown";
        proximityPauseDiagnostics.BeginPause(liquidName);
        Debug.Log($"[ONNX][ProximityPause] begin liquid={liquidName}");
    }

    void HandleProximityFullStopEnded(GameObject liquid)
    {
        if (!enableProximityPauseDiagnostics || !proximityPauseDiagnostics.IsInPause) {
            return;
        }

        ProximityPauseSummary summary = proximityPauseDiagnostics.EndPause();
        SyncProximityDiagnosticCounters();
        WriteProximityPauseEventLog(summary);
        Debug.Log("[ONNX][ProximityPause] summary " + summary.ToLogString());
    }

    void ObserveProximityPauseResult(
        RobotViewSegmentationResult result,
        bool gtValidationPass,
        bool registeredDetection)
    {
        if (!enableProximityPauseDiagnostics || !proximityPauseDiagnostics.IsInPause) {
            return;
        }

        proximityPauseDiagnostics.ObserveResult(
            result,
            proximityVisibleGtPixelRatioThreshold,
            gtValidationPass,
            registeredDetection);
    }

    void SyncProximityDiagnosticCounters()
    {
        proximityDiagnosticPauseCount = proximityPauseDiagnostics.TotalPauseCount;
        proximityDiagnosticVisibleGtCount = proximityPauseDiagnostics.PausesWithVisibleGroundTruth;
        proximityDiagnosticRawCandidateCount = proximityPauseDiagnostics.PausesWithRawCandidate;
        proximityDiagnosticRejectedCount = proximityPauseDiagnostics.PausesWithPostProcessingRejection;
        proximityDiagnosticRejectedMinAreaCount = proximityPauseDiagnostics.PausesRejectedByMinArea;
        proximityDiagnosticRejectedMaxAreaCount = proximityPauseDiagnostics.PausesRejectedByMaxArea;
        proximityDiagnosticRejectedGeometryCount = proximityPauseDiagnostics.PausesRejectedByGeometry;
        proximityDiagnosticRejectedEdgeCount = proximityPauseDiagnostics.PausesRejectedByEdge;
        proximityDiagnosticRejectedNoPixelsCount = proximityPauseDiagnostics.PausesRejectedByNoPixels;
        proximityDiagnosticRejectedUnknownCount = proximityPauseDiagnostics.PausesRejectedByUnknownReason;
        proximityDiagnosticGtPassCount = proximityPauseDiagnostics.PausesWithGtValidationPass;
        proximityDiagnosticRegisteredCount = proximityPauseDiagnostics.PausesWithRegisteredDetection;
    }

    void Awake()
    {
        Application.targetFrameRate = -1;
        QualitySettings.vSyncCount  = 0;
        NormalizeProximityGtSettings();

        // 시작 직후에는 반복 실행 여부가 아직 확정되지 않았으므로
        // 씬 저장값과 무관하게 랜덤 조명을 끈 상태로 시작한다.
        // 이후 SetupPanelUI가 반복 모드일 때만 다시 true로 올린다.
        applyLightingOnStart = false;

        BindRobotMovementLifecycle();

        // 씬 시작 시 가구 자동 배치 비활성화.
        // 가구는 시뮬레이션 실행(RunIteration) 시에만 배치됨.
        spawnFurnitureOnStart = false;
    }

    void Start()
    {
        BindRobotMovementLifecycle();
        if (buildNavMeshOnStart) {
            BuildRuntimeNavMesh("[SIM] NavMesh built on Start.");
        }

        // Start() 시점에는 액체·가구를 생성하지 않음.
        // Inspector 원래 값을 보존하고 InitializeScenario 이후 복원.
        bool savedSpawnLiquids   = spawnLiquidsOnStart;
        bool savedSpawnFurniture = spawnFurnitureOnStart;
        spawnLiquidsOnStart   = false;
        spawnFurnitureOnStart = false;
        InitializeScenario();
        spawnLiquidsOnStart   = savedSpawnLiquids;
        spawnFurnitureOnStart = savedSpawnFurniture;
    }

    void OnEnable()
    {
        BindRobotMovementLifecycle();
        BindRobotDetectionEvents();
        if (debugLogSegmentationDetectionsWithoutStoppingRobot) {
            Debug.Log(
                $"[SegFormer][Lifecycle] OnEnable active={gameObject.activeInHierarchy} enabled={enabled} " +
                $"time={Time.time:F2} unscaled={Time.unscaledTime:F2}");
        }
    }

    void OnDisable()
    {
        CloseDetectionEventLog();
        if (debugLogSegmentationDetectionsWithoutStoppingRobot) {
            Debug.Log(
                $"[SegFormer][Lifecycle] OnDisable active={gameObject.activeInHierarchy} enabled={enabled} " +
                $"time={Time.time:F2} unscaled={Time.unscaledTime:F2}");
        }
        UnbindRobotMovementLifecycle();
        UnbindRobotDetectionEvents();
        ReleaseThirdPersonPreviewResources();
    }

    void Update()
    {
        if (debugLogSegmentationDetectionsWithoutStoppingRobot
            && Time.unscaledTime - lastSegmentationUpdateHeartbeatLogTime >= 1.0f) {
            lastSegmentationUpdateHeartbeatLogTime = Time.unscaledTime;
            Debug.Log(
                $"[SegFormer][Update] shouldAnalyze={ShouldAnalyzeRobotView()} time={Time.time:F2} " +
                $"unscaled={Time.unscaledTime:F2} next={nextRobotViewAnalysisTime:F2} " +
                $"overlay={enableRobotViewDebugOverlay} capture={enableRobotViewDatasetCapture} " +
                $"timeScale={Time.timeScale:F2} frame={Time.frameCount} active={gameObject.activeInHierarchy} enabled={enabled}");
        }

        if (enableRobotViewDebugOverlay && Input.GetKeyDown(toggleRobotViewDebugOverlayKey)) {
            ToggleRobotViewDebugOverlay();
        }

        if (enableRobotViewDebugOverlay && Input.GetKeyDown(swapRobotViewScreenKey)) {
            ToggleRobotViewSwap();
        }

        if (Input.GetKeyDown(refreshRobotViewDebugKey)) {
            RefreshRobotViewAnalysis(force: true);
        }

        if (ShouldAnalyzeRobotView() && Time.time >= nextRobotViewAnalysisTime) {
            RefreshRobotViewAnalysis(force: false);
        }

        if (!enableRobotViewDatasetCapture) {
            return;
        }

        if (Input.GetKeyDown(captureSingleRobotViewFrameKey)) {
            CaptureRobotViewFrame();
        }

        if (Input.GetKeyDown(toggleContinuousDatasetCaptureKey)) {
            continuousDatasetCapture = !continuousDatasetCapture;
            if (continuousDatasetCapture) {
                nextRobotViewCaptureTime = Time.unscaledTime;
            }

            UpdateRobotViewHeader();
        }

        if (continuousDatasetCapture && Time.unscaledTime >= nextRobotViewCaptureTime) {
            CaptureRobotViewFrame();
            nextRobotViewCaptureTime = Time.unscaledTime + Mathf.Max(0.05f, continuousDatasetCaptureInterval);
        }

        UpdateDebugShortcutPanel();
    }

    void LateUpdate()
    {
        if (isRobotViewSwappedToMainScreen) {
            UpdateThirdPersonPreviewCamera();
        }
    }

    void OnValidate()
    {
        totalIterations = Mathf.Max(1, totalIterations);
        waitBetweenIterations = Mathf.Max(0.1f, waitBetweenIterations);
        targetCoveragePercent = Mathf.Clamp(targetCoveragePercent, 1f, 100f);
        maxIterationDurationSeconds = Mathf.Max(1f, maxIterationDurationSeconds);
        postIterationCooldownSeconds = Mathf.Max(0f, postIterationCooldownSeconds);
        batchLightPrimaryIntensityMin = Mathf.Max(0f, batchLightPrimaryIntensityMin);
        batchLightPrimaryIntensityMax = Mathf.Max(batchLightPrimaryIntensityMin, batchLightPrimaryIntensityMax);
        NormalizeProximityGtSettings();
    }

    void NormalizeProximityGtSettings()
    {
        proximityGtRecallThreshold = Mathf.Min(proximityGtRecallThreshold, 0.05f);
        proximityGtMinPredictedRatio = Mathf.Min(proximityGtMinPredictedRatio, 0.002f);
        proximityGtMaxRetries = Mathf.Clamp(proximityGtMaxRetries, 1, 3);
    }

    public void StartSimulation()
    {
        if (isRunning) {
            return;
        }

        if (string.IsNullOrEmpty(SimSessionDir)) {
            PrepareNewSimulationSession();
        } else {
            CloseDetectionEventLog();
            datasetCaptureService = null;
            debugDetectCaptureService = null;
            gtAlignedCaptureService = null;
            _lastEventCaptureFrame = "";
        }
        EnsureSimulationSessionDirectory();
        Debug.Log($"[SIM] 세션 폴더 생성: {SimSessionDir}");

        BindRobotMovementLifecycle();
        // 영상 녹화 시작
        if (videoRecorder != null && videoRecorder.autoRecordOnSimulationStart)
            videoRecorder.StartRecording(System.DateTime.UtcNow.ToString("yyyyMMdd_HHmmss"));
        StartCoroutine(SimulationLoop());
    }

    void PrepareNewSimulationSession()
    {
        CloseDetectionEventLog();
        SimSessionDir = "";
        _sessionStartUtc = "";
        _proximityPauseEventLogIndex = 0;
        datasetCaptureService = null;
        debugDetectCaptureService = null;
        gtAlignedCaptureService = null;
        _lastEventCaptureFrame = "";
    }

    public void BeginDashboardSimulationSession(
        string modelType,
        string modelFile,
        string liquidType,
        string floorLabel,
        string lightingLabel,
        string inputResolution)
    {
        _sessionModelTypeOverride = modelType ?? "";
        _sessionModelFileOverride = modelFile ?? "";
        _sessionLiquidTypeOverride = liquidType ?? "";
        _sessionFloorLabelOverride = floorLabel ?? "";
        _sessionLightingLabelOverride = lightingLabel ?? "";
        _sessionInputResolutionOverride = inputResolution ?? "";
        PrepareNewSimulationSession();
        EnsureSimulationSessionDirectory();
    }

    [ContextMenu("Stop Simulation")]
    public void StopSimulation()
    {
        isRunning = false;
        StopAllCoroutines();
        iterationCompletionRequested = false;
        CloseDetectionEventLog();
        if (videoRecorder != null && videoRecorder.IsRecording) videoRecorder.StopRecording();
        Debug.Log("[SIM] Simulation stopped by user.");
    }

    private IEnumerator SimulationLoop()
    {
        isRunning = true;
        completedIterations = 0;
        currentIteration = 0;

        for (int iterationIndex = 0; iterationIndex < totalIterations && isRunning; iterationIndex++) {
            currentIteration = iterationIndex + 1;
            yield return StartCoroutine(RunIteration(iterationIndex));
            if (!isRunning) {
                yield break;
            }

            completedIterations = iterationIndex + 1;
            Debug.Log($"[SIM] iter={completedIterations:D4}/{totalIterations:D4} complete (coverage={lastIterationCoveragePercent:F1}%)");

            if (completedIterations < totalIterations) {
                yield return new WaitForSeconds(Mathf.Max(0.1f, waitBetweenIterations));
            }
        }

        isRunning = false;
        CloseDetectionEventLog();
        if (videoRecorder != null && videoRecorder.IsRecording) videoRecorder.StopRecording();
        Debug.Log("[SIM] Simulation complete.");
    }

    private IEnumerator RunIteration(int index)
    {
        iterationCompletionRequested = false;
        lastIterationCoveragePercent = 0f;

        // 이터레이션 시작마다 세그멘테이션 추론 재활성화
        // (이전 이터레이션에서 탐지 성공 후 false로 설정됐을 수 있음)
        SetRobotViewSegmentationInferenceEnabled(true);

        if (applyLightingOnStart) RandomizeLighting();
        RandomizeFloorIfAllowed();

        // NavMesh를 가구 스폰 전에 베이크 → 가구 콜라이더가 NavMesh를 블로킹하지 않음
        // (가구 회피는 LIDAR 시스템에 위임)
        yield return StartCoroutine(BuildRuntimeNavMeshAsync("[SIM] NavMesh built (before furniture)."));

        RandomizeFurniture();
        RandomizeRobotStart();

        yield return new WaitForSeconds(0.2f);

        RandomizeLiquid();

        yield return new WaitForSeconds(0.8f);

        BasicRobotNavMovement robot = robotMovement != null
            ? robotMovement
            : FindAnyObjectByType<BasicRobotNavMovement>();
        if (robot != null) {
            BindRobotMovementLifecycle();
            if (robot.coverageTracker != null) {
                robot.coverageTracker.ResetCoverage();
            }

            if (robotDownCamera != null) robotDownCamera.BeginLiveDrive();
            robot.InitializeRobot();
            Debug.Log($"[SIM] Robot initialized for iteration {index + 1}/{totalIterations}.");
        }
        else {
            Debug.LogWarning("[SIM] BasicRobotNavMovement not found!");
            isRunning = false;
            yield break;
        }

        float iterationStartTime = Time.time;
        while (isRunning) {
            float coveragePercent = robot.coverageTracker != null ? robot.coverageTracker.GetCoveragePercent() : 0f;
            if (coveragePercent > lastIterationCoveragePercent) {
                lastIterationCoveragePercent = coveragePercent;
            }

            if (iterationCompletionRequested || coveragePercent >= targetCoveragePercent) {
                iterationCompletionRequested = false;
                break;
            }

            if (Time.time - iterationStartTime >= maxIterationDurationSeconds) {
                Debug.LogWarning(
                    $"[SIM] Iteration {index + 1}/{totalIterations} timed out after {maxIterationDurationSeconds:F1}s " +
                    $"at coverage {coveragePercent:F1}%.");
                break;
            }

            yield return null;
        }

        if (!isRunning) {
            yield break;
        }

        if (postIterationCooldownSeconds > 0f) {
            yield return new WaitForSeconds(postIterationCooldownSeconds);
        }
    }

    private void BuildRuntimeNavMesh(string successMessage)
    {
        if (navMeshSurface == null) {
            Debug.LogWarning("[SIM] NavMeshSurface not assigned!");
            return;
        }

        navMeshSurface.collectObjects = navMeshCollectObjects;
        navMeshSurface.layerMask = navMeshBuildLayerMask;
        navMeshSurface.useGeometry = navMeshCollectGeometry;
        navMeshSurface.ignoreNavMeshAgent = ignoreNavMeshAgentsWhileBuilding;
        navMeshSurface.ignoreNavMeshObstacle = ignoreNavMeshObstaclesWhileBuilding;
        navMeshSurface.BuildNavMesh();
        Debug.Log(successMessage);
    }

    private IEnumerator BuildRuntimeNavMeshAsync(string successMessage)
    {
        if (navMeshSurface == null) {
            Debug.LogWarning("[SIM] NavMeshSurface not assigned!");
            yield break;
        }

        navMeshSurface.collectObjects = navMeshCollectObjects;
        navMeshSurface.layerMask = navMeshBuildLayerMask;
        navMeshSurface.useGeometry = navMeshCollectGeometry;
        navMeshSurface.ignoreNavMeshAgent = ignoreNavMeshAgentsWhileBuilding;
        navMeshSurface.ignoreNavMeshObstacle = ignoreNavMeshObstaclesWhileBuilding;

        if (navMeshSurface.navMeshData != null) {
            yield return navMeshSurface.UpdateNavMesh(navMeshSurface.navMeshData);
        } else {
            navMeshSurface.BuildNavMesh();
        }

        Debug.Log(successMessage);
    }

    public void RandomizeLighting()
    {
        if (lightingManager == null) {
            return;
        }

        if (lightingProfiles != null && lightingProfiles.Length > 0) {
            LightingProfile selectedProfile = lightingProfiles[Random.Range(0, lightingProfiles.Length)];
            lightingManager.ApplyProfile(selectedProfile);
            ApplyBatchLightIntensityOverride();
            return;
        }

        lightingManager.RandomizeLighting();
        ApplyBatchLightIntensityOverride();
    }

    void ApplyBatchLightIntensityOverride()
    {
        if (!useBatchLightIntensityOverride || lightingManager == null) {
            return;
        }

        float minIntensity = Mathf.Max(0f, batchLightPrimaryIntensityMin);
        float maxIntensity = Mathf.Max(minIntensity, batchLightPrimaryIntensityMax);
        lightingManager.ApplyManualPrimaryIntensity(Random.Range(minIntensity, maxIntensity), true);
    }


    public void RandomizeFloor()
    {
        if (floorRandomizer != null) {
            floorRandomizer.Randomize();
        }
    }

    void RandomizeFloorIfAllowed()
    {
        if (randomizeFloorOnIterationStart) {
            RandomizeFloor();
        }
    }

    public void RandomizeFurniture()
    {
        if (furnitureRandomizer != null) {
            furnitureRandomizer.Randomize();
        }
    }

    public void RandomizeLiquid()
    {
        if (liquidRandomizer != null) {
            liquidRandomizer.Randomize();
        }
    }

    public void RandomizeRobotStart()
    {
        if (robotStartRandomizer != null) {
            robotStartRandomizer.Randomize();
        }
    }

    public void RunSegmentation()
    {
        if (robotViewSegmentationDetector != null) {
            robotViewSegmentationDetector.RunInference(latestRobotViewAnalysis);
            return;
        }

        if (segmentationDetector != null) {
            segmentationDetector.RunInference();
        }
    }

    [ContextMenu("Randomize All Scenario Conditions")]
    public void RandomizeAll()
    {
        RandomizeLighting();
        RandomizeFloor();
        RandomizeFurniture();
        RandomizeRobotStart();
        RandomizeLiquid();
    }

    [ContextMenu("Test RandomizeAll")]
    public void TestRandomizeAll() => RandomizeAll();

    [ContextMenu("Start Simulation")]
    public void TestStartSimulation() => StartSimulation();

    [ContextMenu("Initialize Scenario")]
    public void InitializeScenario()
    {
        BindInferenceReferences();
        HasLastRobotStopDetection = false;
        LastRobotStopDetection = default;
        OnnxDetectionCount = 0;
        HasLastOnnxDetection = false;
        LastOnnxDetection = default;

        if (rebuildEnvironmentOnStart && roomBuilder != null) {
            roomBuilder.BuildRoom();
        }

        if (applyLayoutOnStart && sceneAutoLayout != null) {
            sceneAutoLayout.ApplyLayout();
        }

        if (enableEnvironmentRandomization) {
            if (environmentRandomizer != null) {
                environmentRandomizer.ApplyRandomization();
            }

            RandomizeLighting();
            RandomizeFloor();
            RandomizeFurniture();
            RandomizeRobotStart();
            RandomizeLiquid();
        }
        else {
            if (applyLightingOnStart) {
                RandomizeLighting();
            }

            RandomizeFloorIfAllowed();

            if (spawnFurnitureOnStart) {
                RandomizeFurniture();
            }

            if (spawnLiquidsOnStart) {
                RandomizeRobotStart();
                RandomizeLiquid();
            }

            if (spawnFurnitureOnStart && !spawnLiquidsOnStart) {
                RandomizeRobotStart();
            }
        }

        if (enableRobotCameraCapture && robotDownCamera != null) {
            robotDownCamera.ApplySettings();
        }

        if (robotViewSegmentationDetector != null && robotViewSegmentationDetector.runOnStart) {
            if (driveSegmentationInferenceFromRobotViewAnalysis) {
                robotViewSegmentationDetector.runContinuously = false;
            }

            if (!robotViewSegmentationDetector.IsInitialized) {
                robotViewSegmentationDetector.Initialize();
            }
            robotViewSegmentationDetector.SetInferenceEnabled(allowRobotViewSegmentationInference);
        }

        BindRobotDetectionEvents();

        if (enableRobotViewDebugOverlay) {
            SetupRobotViewDebugOverlay();
        }

        RefreshRobotViewAnalysis(force: true);
    }

    public IEnumerator InitializeScenarioAsync()
    {
        yield return InitializeScenarioCore();
        // 주행 시작: 로봇 카메라 노출을 캡처 기준에 맞추고 로봇 시점을 매 프레임 표시
        if (robotDownCamera != null) robotDownCamera.BeginLiveDrive();
    }

    [Tooltip("0 이상이면 시나리오 랜덤(조명·바닥·가구·로봇 시작·액체) 각 단계 직전에 이 시드로 Random 을 다시 맞춤 — 같은 시드 = 같은 배치(사이 프레임의 다른 Random 사용과 무관)")]
    public int scenarioSeed = -1;
    void SeedStep(int step) { if (scenarioSeed >= 0) Random.InitState(unchecked(scenarioSeed * 131 + step * 7919)); }

    IEnumerator InitializeScenarioCore()
    {
        BindInferenceReferences();
        HasLastRobotStopDetection = false;
        LastRobotStopDetection = default;
        OnnxDetectionCount = 0;
        HasLastOnnxDetection = false;
        LastOnnxDetection = default;

        if (rebuildEnvironmentOnStart && roomBuilder != null) {
            roomBuilder.BuildRoom();
            yield return null;
        }

        if (applyLayoutOnStart && sceneAutoLayout != null) {
            sceneAutoLayout.ApplyLayout();
            yield return null;
        }

        if (enableEnvironmentRandomization) {
            if (environmentRandomizer != null) {
                SeedStep(0);
                environmentRandomizer.ApplyRandomization();
            }
            SeedStep(1);
            RandomizeLighting();
            yield return null;
            SeedStep(2);
            RandomizeFloorIfAllowed();
            yield return null;
            SeedStep(3);
            RandomizeFurniture();
            yield return null;
            SeedStep(4);
            RandomizeRobotStart();
            yield return null;
            SeedStep(5);
            RandomizeLiquid();
            yield return null;
        }
        else {
            if (applyLightingOnStart) {
                SeedStep(1);
                RandomizeLighting();
            }
            SeedStep(2);
            RandomizeFloorIfAllowed();
            yield return null;

            if (spawnFurnitureOnStart) {
                SeedStep(3);
                RandomizeFurniture();
                yield return null;
            }

            if (spawnLiquidsOnStart) {
                SeedStep(4);
                RandomizeRobotStart();
                yield return null;
                SeedStep(5);
                RandomizeLiquid();
                yield return null;
            }

            if (spawnFurnitureOnStart && !spawnLiquidsOnStart) {
                SeedStep(4);
                RandomizeRobotStart();
            }
        }

        if (enableRobotCameraCapture && robotDownCamera != null) {
            robotDownCamera.ApplySettings();
        }

        if (robotViewSegmentationDetector != null && robotViewSegmentationDetector.runOnStart) {
            if (driveSegmentationInferenceFromRobotViewAnalysis) {
                robotViewSegmentationDetector.runContinuously = false;
            }
            if (!robotViewSegmentationDetector.IsInitialized) {
                robotViewSegmentationDetector.Initialize();
            }
            robotViewSegmentationDetector.SetInferenceEnabled(allowRobotViewSegmentationInference);
        }

        BindRobotDetectionEvents();

        if (enableRobotViewDebugOverlay) {
            SetupRobotViewDebugOverlay();
        }

        RefreshRobotViewAnalysis(force: true);
    }

    public void RefreshRobotViewAnalysisNow() => RefreshRobotViewAnalysis(force: true);

    [ContextMenu("Refresh Robot View Debug Overlay")]
    public void SetupRobotViewDebugOverlay()
    {
        RenderTexture debugTexture = ResolveRobotViewTexture();
        if (debugTexture == null) {
            return;
        }

        if (robotViewAnalyzer == null) {
            robotViewAnalyzer = new RobotViewGroundTruthAnalyzer();
        }

        if (robotViewDebugRoot == null) {
            CreateRobotViewDebugOverlay();
        }

        RefreshRobotViewDisplayTargets();

        SetRobotViewDebugOverlayVisible(debugOverlayVisibleOnStart);
        UpdateRobotViewHeader();
        UpdateDebugShortcutPanel();
    }

    [ContextMenu("Toggle Robot View Debug Overlay")]
    public void ToggleRobotViewDebugOverlay()
    {
        if (robotViewDebugRoot == null) {
            SetupRobotViewDebugOverlay();
            return;
        }

        SetRobotViewDebugOverlayVisible(!robotViewDebugRoot.activeSelf);
    }

    [ContextMenu("Swap Robot View / Main View")]
    public void ToggleRobotViewSwap()
    {
        isRobotViewSwappedToMainScreen = !isRobotViewSwappedToMainScreen;
        EnsureThirdPersonPreviewCamera();
        RefreshRobotViewDisplayTargets();
        UpdateRobotViewHeader();
        UpdateDebugShortcutPanel();
    }

    [ContextMenu("Capture Robot View Frame")]
    public void CaptureRobotViewFrame()
    {
        if (!enableRobotViewDatasetCapture) {
            Debug.Log("[RobotViewCapture] Dataset capture is disabled. Enable it after liquid visuals and ONNX setup are ready.");
            return;
        }

        CaptureRobotViewFrameInternal(
            ref datasetCaptureService,
            datasetCaptureFolderName,
            "[RobotViewCapture] Dataset session started:",
            latestRobotViewAnalysis,
            latestPredictionResults,
            latestSegmentationResult,
            "manual");
    }

    void CaptureRobotViewFrameInternal(
        ref RobotViewDatasetCaptureService captureService,
        string folderName,
        string sessionLogPrefix,
        RobotViewAnalysisResult analysisResult,
        IReadOnlyList<YoloDetectionResult> predictionResults,
        RobotViewSegmentationResult segmentationResult,
        string captureReason = "")
    {
        Camera captureCamera = ResolveRobotViewCamera();
        RenderTexture debugTexture = ResolveRobotViewTexture();

        if (captureCamera == null || debugTexture == null) {
            return;
        }

        if (analysisResult == null || analysisResult.width != debugTexture.width || analysisResult.height != debugTexture.height) {
            RefreshRobotViewAnalysis(force: true);
            analysisResult = latestRobotViewAnalysis;
            predictionResults = latestPredictionResults;
            segmentationResult = latestSegmentationResult;
        }

        if (analysisResult == null) {
            return;
        }

        segmentationResult = ResolveSegmentationResultForCapture(segmentationResult);

        if (captureService == null) {
            string captureDir = !string.IsNullOrEmpty(SimSessionDir)
                ? SimSessionDir
                : Path.Combine(Application.persistentDataPath, "Logs", folderName);
            captureService = new RobotViewDatasetCaptureService(captureDir, true, ResolveDatasetExportResolution(), useRootAsSessionDirectory: !string.IsNullOrEmpty(SimSessionDir));
            captureService.WriteSessionConfig(BuildExperimentConditionRecord(debugTexture));
            Debug.Log($"{sessionLogPrefix} {captureService.SessionDirectory}");
        }

        captureService.Capture(captureCamera, debugTexture, analysisResult, predictionResults, segmentationResult, captureReason);
        UpdateRobotViewHeader();
    }

    void CaptureDebugDetectFrame(RobotViewSegmentationResult segmentationResult, IReadOnlyList<YoloDetectionResult> detections)
    {
        if (!autoCaptureDebugDetectFrames) {
            return;
        }

        if (Time.unscaledTime - lastDebugDetectCaptureTime < Mathf.Max(0f, debugDetectCaptureCooldown)) {
            return;
        }

        RobotViewAnalysisResult analysisResult = robotViewSegmentationDetector != null
            ? robotViewSegmentationDetector.LatestGroundTruthForLatestResult
            : latestRobotViewAnalysis;

        if (debugDetectCaptureRequireGroundTruth) {
            int gtCount = analysisResult != null && analysisResult.detections != null ? analysisResult.detections.Count : 0;
            if (gtCount == 0) {
                return;
            }
        }
        IReadOnlyList<YoloDetectionResult> predictionResults = detections ?? latestPredictionResults;
        CaptureRobotViewFrameInternal(
            ref debugDetectCaptureService,
            debugDetectCaptureFolderName,
            "[SegFormer][Capture] Debug-detect session started:",
            analysisResult,
            predictionResults,
            segmentationResult,
            "debug_detect");
        if (debugDetectCaptureService == null) {
            return;
        }

        lastDebugDetectCaptureTime = Time.unscaledTime;
        debugDetectAutoCaptureCount++;
        bool hasSegmentationMask = segmentationResult != null && segmentationResult.maskTexture != null;
        int groundTruthCount = analysisResult != null && analysisResult.detections != null ? analysisResult.detections.Count : 0;
        Debug.Log(
            $"[SegFormer][Capture] Saved debug-detect bundle #{debugDetectAutoCaptureCount} to {debugDetectCaptureService.SessionDirectory} " +
            $"(gtCount={groundTruthCount}, segmentationMask={hasSegmentationMask})");
    }

    void TryCaptureFailureFrame(RobotViewSegmentationResult result)
    {
        if (!autoCaptureFailureFrames) return;
        if (Time.unscaledTime - lastFailureCaptureTime < Mathf.Max(0f, failureCaptureCooldown)) return;

        // GT: 카메라에 실제로 보이는 액체 목록
        RobotViewAnalysisResult gtResult = robotViewSegmentationDetector != null
            ? robotViewSegmentationDetector.LatestGroundTruthForLatestResult
            : null;
        int gtCount = gtResult != null && gtResult.detections != null ? gtResult.detections.Count : 0;
        if (gtCount == 0) return; // 카메라에 액체 없음 → 실패 상황 아님

        // ONNX가 감지했으면 실패 아님
        if (result != null && result.HasLiquid) return;

        CaptureRobotViewFrameInternal(
            ref gtAlignedCaptureService,
            gtAlignedCaptureFolderName,
            "[Failure][Capture] Capture session started:",
            gtResult,
            null,
            result,
            "failure");

        if (gtAlignedCaptureService == null) return;

        lastFailureCaptureTime = Time.unscaledTime;
        failureAutoCaptureCount++;
        _lastEventCaptureFrame = gtAlignedCaptureService.LastCapturedFrameBasename;
        Debug.Log($"[Failure][Capture] 실패 캡처 #{failureAutoCaptureCount} 저장 (GT 액체={gtCount}개, ONNX 감지=없음)");
        FailureCaptured?.Invoke(failureAutoCaptureCount);
    }

    void TryCaptureGtAlignedFrame()
    {
        if (latestRobotViewAnalysis == null || latestRobotViewAnalysis.detections == null) {
            return;
        }

        int gtCount = 0;
        foreach (RobotViewLiquidDetection det in latestRobotViewAnalysis.detections) {
            float area = det.normalizedRect.width * det.normalizedRect.height;
            if (area >= groundTruthDetectionMinNormalizedArea) {
                gtCount++;
            }
        }

        if (gtCount == 0) {
            return;
        }

        if (Time.unscaledTime - lastGtAlignedCaptureTime < Mathf.Max(0f, gtAlignedCaptureCooldown)) {
            return;
        }

        RobotViewSegmentationResult segResult = latestSegmentationResult;
        CaptureRobotViewFrameInternal(
            ref gtAlignedCaptureService,
            gtAlignedCaptureFolderName,
            "[GTCapture] GT-aligned session started:",
            latestRobotViewAnalysis,
            latestPredictionResults,
            segResult,
            "gt_aligned");
        if (gtAlignedCaptureService == null) {
            return;
        }

        lastGtAlignedCaptureTime = Time.unscaledTime;
        gtAlignedAutoCaptureCount++;
        _lastEventCaptureFrame = gtAlignedCaptureService.LastCapturedFrameBasename;
        bool hasMask = segResult != null && segResult.maskTexture != null;
        Debug.Log(
            $"[GTCapture] Saved GT-aligned frame #{gtAlignedAutoCaptureCount} to {gtAlignedCaptureService.SessionDirectory} " +
            $"(gtCount={gtCount}, hasMask={hasMask})");
    }

    RobotViewSegmentationResult ResolveSegmentationResultForCapture(RobotViewSegmentationResult segmentationResult)
    {
        if (segmentationResult == null || segmentationResult.maskTexture != null) {
            return segmentationResult;
        }

        Texture2D snapshot = robotViewSegmentationDetector != null
            ? robotViewSegmentationDetector.LatestResultMaskSnapshot
            : null;
        if (snapshot == null) {
            return segmentationResult;
        }

        return new RobotViewSegmentationResult {
            width = segmentationResult.width,
            height = segmentationResult.height,
            modelType = segmentationResult.modelType,
            modelFileName = segmentationResult.modelFileName,
            maskTexture = snapshot,
            normalizedBounds = segmentationResult.normalizedBounds,
            confidence = segmentationResult.confidence,
            isDetected = segmentationResult.isDetected,
            detectionStatus = segmentationResult.detectionStatus,
            hasRawCandidate = segmentationResult.hasRawCandidate,
            rawNormalizedBounds = segmentationResult.rawNormalizedBounds,
            rawConfidence = segmentationResult.rawConfidence,
            rawLiquidPixelRatio = segmentationResult.rawLiquidPixelRatio,
            rawRejectionReason = segmentationResult.rawRejectionReason,
            hasGroundTruthMetrics = segmentationResult.hasGroundTruthMetrics,
            metrics = segmentationResult.metrics
        };
    }

    void CreateRobotViewDebugOverlay()
    {
        robotViewDebugRoot = new GameObject("RobotViewDebugOverlay", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        Canvas canvas = robotViewDebugRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = robotViewDebugRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform panelRect = CreateUiElement("Panel", robotViewDebugRoot.transform).GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(1f, 1f);
        panelRect.anchorMax = new Vector2(1f, 1f);
        panelRect.pivot = new Vector2(1f, 1f);
        panelRect.sizeDelta = debugOverlaySize + new Vector2(24f, 24f);
        panelRect.anchoredPosition = new Vector2(-debugOverlayMargin.x, -(debugOverlayMargin.y + debugOverlayTopSafeOffset));

        Image panelImage = panelRect.gameObject.AddComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.6f);
        panelImage.raycastTarget = false;

        robotViewHeaderLabel = null;

        RectTransform imageRect = CreateUiElement("Viewport", panelRect).GetComponent<RectTransform>();
        imageRect.anchorMin = new Vector2(0f, 0f);
        imageRect.anchorMax = new Vector2(1f, 1f);
        imageRect.pivot = new Vector2(0.5f, 0.5f);
        imageRect.offsetMin = new Vector2(12f, 12f);
        imageRect.offsetMax = new Vector2(-12f, -12f);

        AspectRatioFitter aspectFitter = imageRect.gameObject.AddComponent<AspectRatioFitter>();
        aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        RenderTexture robotTexture = ResolveRobotViewTexture();
        aspectFitter.aspectRatio = robotTexture != null
            ? robotTexture.width / Mathf.Max(1f, robotTexture.height)
            : 1f;

        swappedFullscreenImage = CreateUiElement("SwappedFullscreenRobotView", robotViewDebugRoot.transform).AddComponent<RawImage>();
        StretchToParent(swappedFullscreenImage.rectTransform);
        swappedFullscreenImage.color = Color.white;
        swappedFullscreenImage.raycastTarget = false;
        swappedFullscreenImage.enabled = false;
        swappedFullscreenImage.transform.SetAsFirstSibling();

        robotViewDebugImage = CreateUiElement("RobotView", imageRect).AddComponent<RawImage>();
        StretchToParent(robotViewDebugImage.rectTransform);
        robotViewDebugImage.color = Color.white;
        robotViewDebugImage.raycastTarget = false;

        robotViewMaskImage = CreateUiElement("LiquidMask", imageRect).AddComponent<RawImage>();
        StretchToParent(robotViewMaskImage.rectTransform);
        robotViewMaskImage.color = new Color(1f, 1f, 1f, 0.95f);
        robotViewMaskImage.raycastTarget = false;

        groundTruthBoundingBoxLayer = CreateUiElement("GroundTruthBoxes", imageRect).GetComponent<RectTransform>();
        StretchToParent(groundTruthBoundingBoxLayer);

        modelPredictionBoundingBoxLayer = CreateUiElement("ModelPredictionBoxes", imageRect).GetComponent<RectTransform>();
        StretchToParent(modelPredictionBoundingBoxLayer);

        RectTransform shortcutRect = CreateUiElement("ShortcutPanel", robotViewDebugRoot.transform).GetComponent<RectTransform>();
        shortcutRect.anchorMin = new Vector2(0f, 1f);
        shortcutRect.anchorMax = new Vector2(0f, 1f);
        shortcutRect.pivot = new Vector2(0f, 1f);
        shortcutRect.sizeDelta = new Vector2(360f, 120f);
        shortcutRect.anchoredPosition = new Vector2(18f, -18f);

        Image shortcutBg = shortcutRect.gameObject.AddComponent<Image>();
        shortcutBg.color = new Color(0f, 0f, 0f, 0.45f);
        shortcutBg.raycastTarget = false;

        RectTransform shortcutTextRect = CreateUiElement("ShortcutText", shortcutRect).GetComponent<RectTransform>();
        shortcutTextRect.anchorMin = Vector2.zero;
        shortcutTextRect.anchorMax = Vector2.one;
        shortcutTextRect.offsetMin = new Vector2(10f, 10f);
        shortcutTextRect.offsetMax = new Vector2(-10f, -10f);

        debugShortcutLabel = shortcutTextRect.gameObject.AddComponent<Text>();
        debugShortcutLabel.font = GetBuiltInFont();
        debugShortcutLabel.fontSize = 14;
        debugShortcutLabel.alignment = TextAnchor.UpperLeft;
        debugShortcutLabel.color = new Color(0.92f, 0.95f, 1f, 0.95f);
        debugShortcutLabel.raycastTarget = false;
        debugShortcutLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        debugShortcutLabel.verticalOverflow = VerticalWrapMode.Overflow;
    }

    void RefreshRobotViewAnalysis(bool force)
    {
        using var scope = RuntimeHotspotProfiler.Measure("Simulation.RefreshRobotViewAnalysis");

        Camera captureCamera = ResolveRobotViewCamera();
        RenderTexture debugTexture = ResolveRobotViewTexture();
        if (captureCamera == null || debugTexture == null) {
            UpdateRobotViewHeader();
            return;
        }

        if (!force && Time.time < nextRobotViewAnalysisTime) {
            return;
        }

        // 추론이 아직 진행 중이면 GT 분석만 반복하지 않고 끝날 때까지 기다린다
        if (!force && driveSegmentationInferenceFromRobotViewAnalysis && segmentationTargetHz > 0f
            && robotViewSegmentationDetector != null && robotViewSegmentationDetector.IsInferenceEnabled
            && robotViewSegmentationDetector.IsBusy) {
            return;
        }

        if (robotViewAnalyzer == null) {
            robotViewAnalyzer = new RobotViewGroundTruthAnalyzer();
        }

        latestRobotViewAnalysis = robotViewAnalyzer.Analyze(captureCamera, debugTexture);
        latestPredictionResults = ResolveLatestPredictionResults();
        latestSegmentationResult = ResolveLatestSegmentationResult();

        if (autoCaptureGtAlignedFrames) {
            TryCaptureGtAlignedFrame();
        }
        bool canRunSegmentation = CanRunRobotViewSegmentationInference();
        bool hasSegmentationDetector = robotViewSegmentationDetector != null;
        bool hasValidSegmentationModel = hasSegmentationDetector && robotViewSegmentationDetector.HasValidModel;
        if (debugLogSegmentationDetectionsWithoutStoppingRobot) {
            LogSegmentationLoopDebug(canRunSegmentation, hasSegmentationDetector, hasValidSegmentationModel);
        }

        if (driveSegmentationInferenceFromRobotViewAnalysis
            && canRunSegmentation
            && hasSegmentationDetector
            && hasValidSegmentationModel) {
            robotViewSegmentationDetector.RunInference(latestRobotViewAnalysis);
        }
        else if (!canRunSegmentation || !hasSegmentationDetector || !hasValidSegmentationModel) {
            // 추론 차단 원인 주기적 로그 (매 5초)
            if (Mathf.FloorToInt(Time.time) % 5 == 0 && Time.time - Mathf.Floor(Time.time) < 0.05f) {
                Debug.LogWarning($"[ONNX] 추론 차단: drive={driveSegmentationInferenceFromRobotViewAnalysis} canRun={canRunSegmentation} hasDetector={hasSegmentationDetector} validModel={hasValidSegmentationModel} allow={allowRobotViewSegmentationInference}");
            }
        }

        float interval = Mathf.Max(0.02f, robotViewAnalysisInterval);
        if (driveSegmentationInferenceFromRobotViewAnalysis && segmentationTargetHz > 0f) interval = Mathf.Min(interval, 1f / segmentationTargetHz);
        // 주기를 지킴(늦은 만큼 다음을 당김). 크게 밀렸으면 지금부터
        nextRobotViewAnalysisTime = Mathf.Max(nextRobotViewAnalysisTime + interval, Time.time + 0.25f * interval);
        RefreshRobotViewDisplayTargets();

        bool showAnalysisOverlay = showRobotViewAnalysisOverlay;

        if (robotViewMaskImage != null) {
            robotViewMaskImage.enabled = showAnalysisOverlay && enableRobotViewMaskOverlay;
            robotViewMaskImage.texture = ResolveRobotViewMaskOverlayTexture(showAnalysisOverlay);
        }

        DrawGroundTruthBoundingBoxes(showAnalysisOverlay ? latestRobotViewAnalysis : null);
        DrawModelPredictionBoundingBoxes(showAnalysisOverlay ? ResolveModelOverlayDetections() : null);
        TryNotifyRobotControllerFromGroundTruth();
        UpdateRobotViewHeader();
    }

    void DrawGroundTruthBoundingBoxes(RobotViewAnalysisResult analysisResult)
    {
        if (groundTruthBoundingBoxLayer == null) {
            return;
        }

        if (!enableGroundTruthBoundingBoxes || analysisResult == null) {
            for (int i = 0; i < groundTruthBoundingBoxPool.Count; i++) {
                groundTruthBoundingBoxPool[i].SetActive(false);
            }
            return;
        }

        for (int i = 0; i < analysisResult.detections.Count; i++) {
            GameObject boxObject = GetOrCreateGroundTruthBoundingBox(i);
            boxObject.SetActive(true);

            RobotViewLiquidDetection detection = analysisResult.detections[i];
            Rect normalizedRect = ToRect(detection.normalizedRect);

            RectTransform boxRect = boxObject.GetComponent<RectTransform>();
            boxRect.anchorMin = new Vector2(normalizedRect.xMin, normalizedRect.yMin);
            boxRect.anchorMax = new Vector2(normalizedRect.xMax, normalizedRect.yMax);
            boxRect.offsetMin = Vector2.zero;
            boxRect.offsetMax = Vector2.zero;

            Image boxImage = boxObject.GetComponent<Image>();
            Text label = boxObject.GetComponentInChildren<Text>(true);

            Color labelColor = detection.debugColor;
            labelColor.a = 0f;
            boxImage.color = labelColor;

            SetBoundingBoxBorderColor(boxObject.transform, detection.debugColor);

            if (label != null) {
                label.gameObject.SetActive(false);
            }
        }

        for (int i = analysisResult.detections.Count; i < groundTruthBoundingBoxPool.Count; i++) {
            groundTruthBoundingBoxPool[i].SetActive(false);
        }
    }

    void DrawModelPredictionBoundingBoxes(IReadOnlyList<YoloDetectionResult> predictions)
    {
        if (modelPredictionBoundingBoxLayer == null) {
            return;
        }

        if (!enableModelPredictionBoundingBoxes || predictions == null) {
            for (int i = 0; i < modelPredictionBoundingBoxPool.Count; i++) {
                modelPredictionBoundingBoxPool[i].SetActive(false);
            }
            return;
        }

        for (int i = 0; i < predictions.Count; i++) {
            GameObject boxObject = GetOrCreateModelPredictionBoundingBox(i);
            boxObject.SetActive(true);

            YoloDetectionResult prediction = predictions[i];
            Rect normalizedRect = prediction.normalizedRect;

            RectTransform boxRect = boxObject.GetComponent<RectTransform>();
            boxRect.anchorMin = new Vector2(normalizedRect.xMin, normalizedRect.yMin);
            boxRect.anchorMax = new Vector2(normalizedRect.xMax, normalizedRect.yMax);
            boxRect.offsetMin = Vector2.zero;
            boxRect.offsetMax = Vector2.zero;

            Image boxImage = boxObject.GetComponent<Image>();
            Text label = boxObject.GetComponentInChildren<Text>(true);

            Color baseColor = new Color(0.18f, 0.95f, 1f, 0f);
            boxImage.color = baseColor;
            SetBoundingBoxBorderColor(boxObject.transform, new Color(0.18f, 0.95f, 1f, 0.98f));

            if (label != null) {
                label.gameObject.SetActive(false);
            }
        }

        for (int i = predictions.Count; i < modelPredictionBoundingBoxPool.Count; i++) {
            modelPredictionBoundingBoxPool[i].SetActive(false);
        }
    }

    GameObject GetOrCreateGroundTruthBoundingBox(int index)
    {
        while (groundTruthBoundingBoxPool.Count <= index) {
            GameObject boxObject = CreateBoundingBoxUi($"GroundTruthBox_{groundTruthBoundingBoxPool.Count}", groundTruthBoundingBoxLayer);
            groundTruthBoundingBoxPool.Add(boxObject);
        }

        return groundTruthBoundingBoxPool[index];
    }

    GameObject GetOrCreateModelPredictionBoundingBox(int index)
    {
        while (modelPredictionBoundingBoxPool.Count <= index) {
            GameObject boxObject = CreateBoundingBoxUi($"PredictionBox_{modelPredictionBoundingBoxPool.Count}", modelPredictionBoundingBoxLayer);
            modelPredictionBoundingBoxPool.Add(boxObject);
        }

        return modelPredictionBoundingBoxPool[index];
    }

    GameObject CreateBoundingBoxUi(string objectName, Transform parent)
    {
        GameObject boxObject = CreateUiElement(objectName, parent);
        RectTransform rectTransform = boxObject.GetComponent<RectTransform>();
        rectTransform.pivot = new Vector2(0.5f, 0.5f);

        Image boxImage = boxObject.AddComponent<Image>();
        boxImage.raycastTarget = false;

        CreateBoundingBoxBorder(rectTransform, Color.white, 2f);

        RectTransform labelRect = CreateUiElement("Label", boxObject.transform).GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(0f, 1f);
        labelRect.pivot = new Vector2(0f, 0f);
        labelRect.anchoredPosition = new Vector2(4f, 2f);
        labelRect.sizeDelta = new Vector2(180f, 22f);

        Text label = labelRect.gameObject.AddComponent<Text>();
        label.font = GetBuiltInFont();
        label.fontSize = 13;
        label.alignment = TextAnchor.LowerLeft;
        label.raycastTarget = false;

        return boxObject;
    }

    void CreateBoundingBoxBorder(RectTransform parent, Color color, float thickness)
    {
        CreateBoundingBoxBorderLine(parent, "BorderTop", color, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero);
        CreateBoundingBoxBorderLine(parent, "BorderBottom", color, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness));
        CreateBoundingBoxBorderLine(parent, "BorderLeft", color, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f));
        CreateBoundingBoxBorderLine(parent, "BorderRight", color, new Vector2(1f, 0f), Vector2.one, new Vector2(-thickness, 0f), Vector2.zero);
    }

    void CreateBoundingBoxBorderLine(RectTransform parent, string objectName, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform line = CreateUiElement(objectName, parent).GetComponent<RectTransform>();
        line.anchorMin = anchorMin;
        line.anchorMax = anchorMax;
        line.offsetMin = offsetMin;
        line.offsetMax = offsetMax;

        Image image = line.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
    }

    void SetBoundingBoxBorderColor(Transform boxTransform, Color color)
    {
        Color borderColor = color;
        borderColor.a = Mathf.Max(borderColor.a, 0.95f);

        SetBoundingBoxBorderLineColor(boxTransform, "BorderTop", borderColor);
        SetBoundingBoxBorderLineColor(boxTransform, "BorderBottom", borderColor);
        SetBoundingBoxBorderLineColor(boxTransform, "BorderLeft", borderColor);
        SetBoundingBoxBorderLineColor(boxTransform, "BorderRight", borderColor);
    }

    void SetBoundingBoxBorderLineColor(Transform boxTransform, string lineName, Color color)
    {
        Transform line = boxTransform != null ? boxTransform.Find(lineName) : null;
        Image image = line != null ? line.GetComponent<Image>() : null;
        if (image != null) {
            image.color = color;
        }
    }

    GameObject CreateUiElement(string elementName, Transform parent)
    {
        GameObject element = new GameObject(elementName, typeof(RectTransform));
        element.transform.SetParent(parent, false);
        return element;
    }

    void StretchToParent(RectTransform rectTransform)
    {
        if (rectTransform == null) {
            return;
        }

        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
    }

    RenderTexture ResolveRobotViewTexture()
    {
        if (robotViewDebugTexture != null) {
            return robotViewDebugTexture;
        }

        if (robotDownCamera != null && robotDownCamera.targetTexture != null) {
            return robotDownCamera.targetTexture;
        }

        return null;
    }

    Camera ResolveRobotViewCamera()
    {
        return robotDownCamera != null ? robotDownCamera.CaptureCamera : null;
    }

    Camera ResolveMainViewCamera()
    {
        return Camera.main;
    }

    bool ShouldAnalyzeRobotView()
    {
        return allowRobotViewSegmentationInference || enableRobotViewDatasetCapture;
    }

    IReadOnlyList<YoloDetectionResult> ResolveLatestPredictionResults()
    {
        return null; // YOLO 제거됨 - 세그멘테이션 결과만 사용
    }

    RobotViewSegmentationResult ResolveLatestSegmentationResult()
    {
        return robotViewSegmentationDetector != null ? robotViewSegmentationDetector.LatestResult : null;
    }

    Texture ResolveRobotViewMaskOverlayTexture(bool showAnalysisOverlay)
    {
        if (!showAnalysisOverlay || !enableRobotViewMaskOverlay) {
            return null;
        }

        if (preferSegmentationMaskOverlay && latestSegmentationResult != null && latestSegmentationResult.maskTexture != null) {
            return latestSegmentationResult.maskTexture;
        }

        return latestRobotViewAnalysis != null ? latestRobotViewAnalysis.maskTexture : null;
    }

    IReadOnlyList<YoloDetectionResult> ResolveModelOverlayDetections()
    {
        if (latestPredictionResults != null && latestPredictionResults.Count > 0) {
            return latestPredictionResults;
        }

        return ConvertSegmentationResultToDetections(latestSegmentationResult);
    }

    void SetRobotViewDebugOverlayVisible(bool isVisible)
    {
        if (robotViewDebugRoot == null) {
            return;
        }

        robotViewDebugRoot.SetActive(isVisible);
    }

    void UpdateRobotViewHeader()
    {
        if (robotViewHeaderLabel == null) {
            return;
        }

        int gtCount = latestRobotViewAnalysis != null ? latestRobotViewAnalysis.detections.Count : 0;
        int predictionCount = latestPredictionResults != null ? latestPredictionResults.Count : 0;
        int segmentationCount = latestSegmentationResult != null && latestSegmentationResult.HasLiquid ? 1 : 0;
        string robotState = robotMovement != null ? robotMovement.CurrentStateLabel : "No Robot";
        string cameraMode = ResolveMainViewCamera() != null && ResolveMainViewCamera().TryGetComponent(out CameraController controller)
            ? controller.CurrentModeLabel
            : "Camera";
        string captureStatus = enableRobotViewDatasetCapture
            ? (continuousDatasetCapture ? "REC ON  (F9 Stop / F8 Snapshot)" : "REC OFF  (F9 Start / F8 Snapshot)")
            : "REC Disabled";
        string overlayStatus = showRobotViewAnalysisOverlay ? "Overlay ON" : "Raw View";
        string swapStatus = isRobotViewSwappedToMainScreen ? "Swapped" : "Inset";

        robotViewHeaderLabel.text = showRobotViewAnalysisOverlay
            ? $"Robot View  (F2 Toggle / F6 Refresh / F1 Swap)\nState: {robotState}   Cam: {cameraMode}   GT: {gtCount}   SEG: {segmentationCount}   BBOX: {predictionCount}\n{overlayStatus}   {swapStatus}   {captureStatus}"
            : $"Robot View  (F2 Toggle / F6 Refresh / F1 Swap)\nState: {robotState}   Cam: {cameraMode}   {overlayStatus}\n{swapStatus}   {captureStatus}";
    }

    void RefreshRobotViewDisplayTargets()
    {
        if (robotViewDebugImage == null) {
            return;
        }

        RenderTexture robotTexture = ResolveRobotViewTexture();
        EnsureThirdPersonPreviewCamera();

        if (isRobotViewSwappedToMainScreen) {
            if (swappedFullscreenImage != null) {
                swappedFullscreenImage.enabled = robotTexture != null;
                swappedFullscreenImage.texture = robotTexture;
            }

            robotViewDebugImage.texture = thirdPersonPreviewTexture;
        }
        else {
            if (swappedFullscreenImage != null) {
                swappedFullscreenImage.enabled = false;
                swappedFullscreenImage.texture = null;
            }

            robotViewDebugImage.texture = robotTexture;
        }
    }

    void EnsureThirdPersonPreviewCamera()
    {
        Camera mainViewCamera = ResolveMainViewCamera();
        if (mainViewCamera == null) {
            return;
        }

        RenderTexture robotTexture = ResolveRobotViewTexture();
        int width = robotTexture != null ? robotTexture.width : 512;
        int height = robotTexture != null ? robotTexture.height : 512;

        if (thirdPersonPreviewTexture == null || thirdPersonPreviewTexture.width != width || thirdPersonPreviewTexture.height != height) {
            if (thirdPersonPreviewTexture != null) {
                thirdPersonPreviewTexture.Release();
            }

            thirdPersonPreviewTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            thirdPersonPreviewTexture.name = "ThirdPersonPreview";
            thirdPersonPreviewTexture.Create();
        }

        if (thirdPersonPreviewCamera == null) {
            GameObject previewCameraObject = new GameObject("ThirdPersonPreviewCamera");
            previewCameraObject.hideFlags = HideFlags.HideAndDontSave;
            thirdPersonPreviewCamera = previewCameraObject.AddComponent<Camera>();
            thirdPersonPreviewCamera.enabled = false;
        }

        thirdPersonPreviewCamera.CopyFrom(mainViewCamera);
        thirdPersonPreviewCamera.transform.position = mainViewCamera.transform.position;
        thirdPersonPreviewCamera.transform.rotation = mainViewCamera.transform.rotation;
        thirdPersonPreviewCamera.targetTexture = thirdPersonPreviewTexture;
        thirdPersonPreviewCamera.enabled = false;
    }

    void UpdateThirdPersonPreviewCamera()
    {
        Camera mainViewCamera = ResolveMainViewCamera();
        if (mainViewCamera == null) {
            return;
        }

        EnsureThirdPersonPreviewCamera();
        if (thirdPersonPreviewCamera == null) {
            return;
        }

        thirdPersonPreviewCamera.CopyFrom(mainViewCamera);
        thirdPersonPreviewCamera.transform.position = mainViewCamera.transform.position;
        thirdPersonPreviewCamera.transform.rotation = mainViewCamera.transform.rotation;
        thirdPersonPreviewCamera.targetTexture = thirdPersonPreviewTexture;
        thirdPersonPreviewCamera.Render();
    }

    void UpdateDebugShortcutPanel()
    {
        if (debugShortcutLabel == null) {
            return;
        }

        string cameraMode = ResolveMainViewCamera() != null && ResolveMainViewCamera().TryGetComponent(out CameraController controller)
            ? controller.CurrentModeLabel
            : "Camera";
        string robotMode = robotMovement != null && robotMovement.IsManualControlEnabled ? "Manual" : "Autonomous";
        string speedMode = robotMovement != null && robotMovement.IsDebugSpeedBoostEnabled ? "5x" : "1x";
        string speedKey = "`";

        debugShortcutLabel.text =
            "Debug Shortcuts\n" +
            $"F1  Screen swap ({(isRobotViewSwappedToMainScreen ? "Robot Main" : "Robot Inset")})\n" +
            "F2  Toggle Robot View\n" +
            $"F4  Main camera mode ({cameraMode})\n" +
            $"F5  Manual robot control ({robotMode})\n" +
            $"F11 Robot speed toggle ({speedMode})\n" +
            $"{speedKey}  Time scale toggle";
    }

    void ReleaseThirdPersonPreviewResources()
    {
        if (thirdPersonPreviewTexture != null) {
            thirdPersonPreviewTexture.Release();
            Destroy(thirdPersonPreviewTexture);
            thirdPersonPreviewTexture = null;
        }

        if (thirdPersonPreviewCamera != null) {
            Destroy(thirdPersonPreviewCamera.gameObject);
            thirdPersonPreviewCamera = null;
        }
    }

    Font GetBuiltInFont()
    {
        if (builtInFont == null) {
            builtInFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        return builtInFont;
    }

    Rect ToRect(SerializableRect serializableRect)
    {
        return new Rect(serializableRect.x, serializableRect.y, serializableRect.width, serializableRect.height);
    }

    void BindRobotDetectionEvents()
    {
        BindInferenceReferences();

        if (robotViewSegmentationDetector != null) {
            robotViewSegmentationDetector.SegmentationUpdated -= HandleRobotSegmentationUpdated;
            robotViewSegmentationDetector.SegmentationUpdated += HandleRobotSegmentationUpdated;
        }
    }

    void BindInferenceReferences()
    {
        if (robotMovement == null) {
            robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        }

        if (robotViewSegmentationDetector == null) {
            robotViewSegmentationDetector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        }
    }

    void UnbindRobotDetectionEvents()
    {
        if (robotViewSegmentationDetector != null) {
            robotViewSegmentationDetector.SegmentationUpdated -= HandleRobotSegmentationUpdated;
        }
    }

    void HandleRobotSegmentationUpdated(RobotViewSegmentationResult result)
    {
        DecaySegmentationPromotionGate();
        BindInferenceReferences();
        latestSegmentationResult = result;
        if (debugLogSegmentationDetectionsWithoutStoppingRobot && result != null) {
            LogSegmentationResultDebug(result);
            LogSegmentationHandlerState(result);
            LogSegmentationQualityDebug(result);
        }

        if (debugLogSegmentationDetectionsWithoutStoppingRobot && notifyRobotControllerFromPredictions && robotMovement == null && result != null && result.HasLiquid) {
            Debug.LogWarning("[SegFormer][Filter] robotMovement reference is null during segmentation handling.");
        }

        TryCaptureFailureFrame(result);
        WriteDetectionEventLog(result);

        // 시간 일관성 필터(켜져 있으면): 최근 3회 중 2회 이상 같은 바닥 위치(15cm)에서 감지될 때만 감지로 확정
        bool filterActive = TemporalLiquidFilter.Active;
        bool liquidNow = result != null && result.HasLiquid && (!filterActive || TemporalLiquidFilter.Instance.Evaluate(result));

        if (!notifyRobotControllerFromPredictions || robotMovement == null || result == null || !liquidNow) {
            // Proximity pause 중 ONNX가 isDetected를 확인하면 accepted 로 등록 (UI 변경 없음)
            bool inProximityPause = robotMovement != null && robotMovement.IsInProximityFullStop;
            bool proximityGtPassForDiagnostics = false;
            bool proximityRegisteredForDiagnostics = false;
            if (inProximityPause) {
                float rawRatio = result != null ? result.rawLiquidPixelRatio : 0f;
                bool proximitySignalPresent = liquidNow;

                if (!_proximityOnnxAcceptedThisPause && proximitySignalPresent) {
                    IReadOnlyList<YoloDetectionResult> proximityDetections = ConvertSegmentationResultToDetections(result);
                    IReadOnlyList<YoloDetectionResult> proxyDetections = FilterDetectionsReadyForRobotStop(proximityDetections);

                    if (proxyDetections != null && proxyDetections.Count > 0) {
                        RememberOnnxDetection(proxyDetections);
                        // _proximityOnnxAcceptedThisPause는 GT 검증 통과 후에만 set한다.
                        // 이전에는 이 시점에서 무조건 set해 GT 실패 시 같은 pause 내 재시도가
                        // 차단되는 버그가 있었다. (카메라 회전 → 첫 앵글 불량 → 50% 탐지 실패)

                        bool normalGtPass = !requireProximityGtValidation
                            || (result.hasGroundTruthMetrics
                                && result.metrics.recall >= proximityGtRecallThreshold
                                && rawRatio >= proximityGtMinPredictedRatio);
                        int failedAttemptsIncludingCurrent = _proximityGtFailCountThisPause + 1;
                        bool gtPass = normalGtPass;
                        proximityGtPassForDiagnostics = gtPass;

                        if (gtPass && robotMovement != null) {
                            bool gtAccepted = robotMovement.NotifyDetection(proxyDetections);
                            if (gtAccepted) {
                                proximityRegisteredForDiagnostics = true;
                                _proximityOnnxAcceptedThisPause = true;   // 탐지 확정 후에만 set
                                _proximityGtFailCountThisPause = 0;
                                RememberRobotStopDetection(proxyDetections);
                                Debug.Log($"[ONNX] Proximity GT 검증 통과 → 액체 감지 등록 (recall={result.metrics.recall:F3}, rawRatio={rawRatio:F4})");
                            }
                        } else {
                            _proximityGtFailCountThisPause++;
                            Debug.Log($"[ONNX] Proximity ONNX 감지 확인 → GT 미달 ({_proximityGtFailCountThisPause}/{proximityGtMaxRetries}), 다음 인퍼런스에서 재시도 " +
                                      $"(recall={result.metrics.recall:F3}/{proximityGtRecallThreshold:F2}, rawRatio={rawRatio:F4}/{proximityGtMinPredictedRatio:F4}, hasGT={result.hasGroundTruthMetrics})");
                        }
                    } else {
                        string boundsText = result != null
                            ? $"{result.normalizedBounds.x:F3},{result.normalizedBounds.y:F3},{result.normalizedBounds.width:F3},{result.normalizedBounds.height:F3}"
                            : "null";
                        Debug.LogWarning(
                            $"[ONNX][ProximityGT] Raw signal present but no robot-stop-ready detections. " +
                            $"rawCount={(proximityDetections != null ? proximityDetections.Count : 0)} readyCount={(proxyDetections != null ? proxyDetections.Count : 0)} " +
                            $"bounds={boundsText} hasGT={(result != null && result.hasGroundTruthMetrics)}");
                    }
                }
                ObserveProximityPauseResult(result, proximityGtPassForDiagnostics, proximityRegisteredForDiagnostics);
            } else {
                // proximity pause가 끝나면 다음 pause를 위해 플래그 리셋
                _proximityOnnxAcceptedThisPause = false;
                _proximityGtFailCountThisPause = 0;
            }
            return;
        }

        IReadOnlyList<YoloDetectionResult> detections = ConvertSegmentationResultToDetections(result);
        IReadOnlyList<YoloDetectionResult> readyDetections = FilterDetectionsReadyForRobotStop(detections);
        if (debugLogSegmentationDetectionsWithoutStoppingRobot) {
            LogSegmentationFilterDebug(detections, readyDetections);
        }

        if (readyDetections.Count == 0) {
            return;
        }

        if (!TryPassSegmentationPromotionGate(readyDetections, out string gateReason)) {
            if (debugLogSegmentationDetectionsWithoutStoppingRobot) {
                LogSegmentationGateDebug(readyDetections, gateReason);
            }
            return;
        }

        if (debugLogSegmentationDetectionsWithoutStoppingRobot) {
            RememberOnnxDetection(readyDetections);
            if (LogSegmentationDetectionDebug(readyDetections)) {
                CaptureDebugDetectFrame(result, readyDetections);
            }
            return;
        }

        bool accepted = robotMovement.NotifyDetection(readyDetections);
        if (accepted) {
            RememberRobotStopDetection(readyDetections);
            RememberOnnxDetection(readyDetections);
            SetRobotViewSegmentationInferenceEnabled(false);
        }
        if (!accepted || !autoCaptureOnRobotDetection) {
            return;
        }

        RefreshRobotViewAnalysis(force: true);
        CaptureRobotViewFrame();
    }

    bool LogSegmentationDetectionDebug(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (detections == null || detections.Count == 0) {
            return false;
        }

        YoloDetectionResult bestDetection = detections[0];
        float bestScore = DetectionDashboardScore(bestDetection);
        for (int i = 1; i < detections.Count; i++) {
            float score = DetectionDashboardScore(detections[i]);
            if (score > bestScore) {
                bestDetection = detections[i];
                bestScore = score;
            }
        }

        bool shouldLog = Time.unscaledTime - lastSegmentationDebugLogTime >= 0.75f;
        if (!shouldLog && bestDetection.hasWorldPosition && hasLastSegmentationDebugLogPosition) {
            shouldLog = Vector3.Distance(bestDetection.worldPosition, lastSegmentationDebugLogPosition) >= 0.6f;
        }

        if (!shouldLog) {
            return false;
        }

        string worldPositionLabel = bestDetection.hasWorldPosition
            ? $"world=({bestDetection.worldPosition.x:F2}, {bestDetection.worldPosition.y:F2}, {bestDetection.worldPosition.z:F2})"
            : "world=(unavailable)";
        Debug.Log(
            $"[SegFormer][DebugDetect] hasLiquid={latestSegmentationResult != null && latestSegmentationResult.HasLiquid} " +
            $"confidence={bestDetection.confidence:F2} area={bestDetection.normalizedRect.width * bestDetection.normalizedRect.height:F4} " +
            $"center=({bestDetection.NormalizedCenter.x:F2}, {bestDetection.NormalizedCenter.y:F2}) {worldPositionLabel}");

        lastSegmentationDebugLogTime = Time.unscaledTime;
        if (bestDetection.hasWorldPosition) {
            lastSegmentationDebugLogPosition = bestDetection.worldPosition;
            hasLastSegmentationDebugLogPosition = true;
        }

        return true;
    }

    void LogSegmentationResultDebug(RobotViewSegmentationResult result)
    {
        if (result == null) {
            return;
        }

        if (Time.unscaledTime - lastRawSegmentationDebugLogTime < 0.5f) {
            return;
        }

        if (!result.HasLiquid) {
            Debug.Log("[SegFormer][NoLiquid] inference completed with no liquid mask.");
            lastRawSegmentationDebugLogTime = Time.unscaledTime;
            return;
        }

        Rect bounds = result.normalizedBounds;
        float area = bounds.width * bounds.height;
        Debug.Log(
            $"[SegFormer][RawHit] confidence={result.confidence:F2} area={area:F4} " +
            $"bounds=({bounds.xMin:F2}, {bounds.yMin:F2}, {bounds.width:F2}, {bounds.height:F2})");
        lastRawSegmentationDebugLogTime = Time.unscaledTime;
    }

    void LogSegmentationFilterDebug(IReadOnlyList<YoloDetectionResult> detections, IReadOnlyList<YoloDetectionResult> readyDetections)
    {
        if (Time.unscaledTime - lastSegmentationFilterDebugLogTime < 0.5f) {
            return;
        }

        lastSegmentationFilterDebugLogTime = Time.unscaledTime;
        int totalCount = detections != null ? detections.Count : 0;
        int readyCount = readyDetections != null ? readyDetections.Count : 0;
        if (totalCount == 0) {
            Debug.Log("[SegFormer][Filter] no converted detections.");
            return;
        }

        YoloDetectionResult sample = detections[0];
        Debug.Log($"[SegFormer][Filter] total={totalCount} ready={readyCount} sample={DescribeDetectionReadiness(sample)}");
    }

    void LogSegmentationGateDebug(IReadOnlyList<YoloDetectionResult> detections, string gateReason)
    {
        if (string.IsNullOrEmpty(gateReason) || detections == null || detections.Count == 0) {
            return;
        }

        if (Time.unscaledTime - lastSegmentationGateDebugLogTime < 0.35f) {
            return;
        }

        lastSegmentationGateDebugLogTime = Time.unscaledTime;
        YoloDetectionResult sample = detections[0];
        Rect rect = sample.normalizedRect;
        Vector2 center = rect.center;
        Debug.Log(
            $"[SegFormer][Gate] {gateReason} rect=({rect.xMin:F2},{rect.yMin:F2},{rect.width:F2},{rect.height:F2}) " +
            $"center=({center.x:F2},{center.y:F2})");
    }

    void LogSegmentationLoopDebug(bool canRunSegmentation, bool hasSegmentationDetector, bool hasValidSegmentationModel)
    {
        if (Time.unscaledTime - lastSegmentationLoopDebugLogTime < 1.0f) {
            return;
        }

        lastSegmentationLoopDebugLogTime = Time.unscaledTime;
        bool robotLiquidDetected = robotMovement != null && robotMovement.IsLiquidCurrentlyDetected;
        bool detectorEnabled = hasSegmentationDetector && robotViewSegmentationDetector.IsInferenceEnabled;
        Debug.Log(
            $"[SegFormer][Loop] drive={driveSegmentationInferenceFromRobotViewAnalysis} allow={allowRobotViewSegmentationInference} " +
            $"canRun={canRunSegmentation} detector={hasSegmentationDetector} validModel={hasValidSegmentationModel} " +
            $"enabled={detectorEnabled} robotLiquidDetected={robotLiquidDetected} timeScale={Time.timeScale:F2}");
    }

    void LogSegmentationHandlerState(RobotViewSegmentationResult result)
    {
        if (Time.unscaledTime - lastSegmentationHandlerDebugLogTime < 0.5f) {
            return;
        }

        lastSegmentationHandlerDebugLogTime = Time.unscaledTime;
        Debug.Log(
            $"[SegFormer][Handle] notify={notifyRobotControllerFromPredictions} " +
            $"robotMovementNull={robotMovement == null} hasLiquid={result != null && result.HasLiquid}");
    }

    string DescribeDetectionReadiness(YoloDetectionResult detection)
    {
        Rect rect = detection.normalizedRect;
        float normalizedArea = Mathf.Max(0f, rect.width) * Mathf.Max(0f, rect.height);
        float margin = Mathf.Clamp01(groundTruthDetectionViewMargin);
        bool areaPass = normalizedArea >= groundTruthDetectionMinNormalizedArea;
        bool marginPass = !(rect.xMin < margin || rect.xMax > 1f - margin || rect.yMin < margin || rect.yMax > 1f - margin);

        string distancePart = "distance=n/a";
        bool distancePass = true;
        if (detection.hasWorldPosition && groundTruthDetectionMaxDistance > 0f) {
            Camera robotCamera = ResolveRobotViewCamera();
            if (robotCamera != null) {
                float distance = Vector3.Distance(robotCamera.transform.position, detection.worldPosition);
                distancePass = distance <= groundTruthDetectionMaxDistance;
                distancePart = $"distance={distance:F2}/{groundTruthDetectionMaxDistance:F2}";
            }
        }

        return
            $"area={normalizedArea:F4}>={groundTruthDetectionMinNormalizedArea:F4}:{areaPass} " +
            $"margin={margin:F3}:{marginPass} rect=({rect.xMin:F2},{rect.yMin:F2},{rect.width:F2},{rect.height:F2}) " +
            $"{distancePart}:{distancePass}";
    }

    void LogSegmentationQualityDebug(RobotViewSegmentationResult result)
    {
        if (result == null || Time.unscaledTime - lastSegmentationQualityDebugLogTime < 0.5f) {
            return;
        }

        lastSegmentationQualityDebugLogTime = Time.unscaledTime;
        int groundTruthCount = latestRobotViewAnalysis != null && latestRobotViewAnalysis.detections != null
            ? latestRobotViewAnalysis.detections.Count
            : 0;
        float bestBoxIou = ComputeBestSegmentationGroundTruthIou(result);
        RobotViewSegmentationMetrics metrics = result.metrics ?? new RobotViewSegmentationMetrics();

        Debug.Log(
            $"[SegFormer][Quality] status={result.detectionStatus} gtCount={groundTruthCount} " +
            $"maskIoU={metrics.meanIou:F3} precision={metrics.precision:F3} recall={metrics.recall:F3} " +
            $"predRatio={metrics.predictedLiquidPixelRatio:F4} gtRatio={metrics.groundTruthLiquidPixelRatio:F4} " +
            $"boxIoU={bestBoxIou:F3}");
    }

    void DecaySegmentationPromotionGate()
    {
        float timeout = Mathf.Max(0.05f, segmentationConsensusTimeout);
        if (Time.unscaledTime - lastSegmentationConsensusObservationTime > timeout) {
            ResetSegmentationPromotionGate();
        }
    }

    void ResetSegmentationPromotionGate()
    {
        hasSegmentationConsensusRect = false;
        lastSegmentationConsensusRect = Rect.zero;
        lastSegmentationConsensusObservationTime = float.NegativeInfinity;
        segmentationConsensusHitCount = 0;
    }

    bool TryPassSegmentationPromotionGate(IReadOnlyList<YoloDetectionResult> detections, out string gateReason)
    {
        gateReason = string.Empty;
        if (detections == null || detections.Count == 0) {
            ResetSegmentationPromotionGate();
            gateReason = "no ready detections";
            return false;
        }

        YoloDetectionResult candidate = detections[0];
        Rect rect = candidate.normalizedRect;
        Vector2 center = rect.center;

        if (enableSegmentationAcceptanceRegion && !segmentationAcceptanceRegionNormalized.Contains(center)) {
            ResetSegmentationPromotionGate();
            gateReason = $"outside acceptance region ({segmentationAcceptanceRegionNormalized.xMin:F2},{segmentationAcceptanceRegionNormalized.yMin:F2},{segmentationAcceptanceRegionNormalized.width:F2},{segmentationAcceptanceRegionNormalized.height:F2})";
            return false;
        }

        if (enableSegmentationExclusionRegion && DoesRectOverlap(rect, segmentationExclusionRegionNormalized)) {
            ResetSegmentationPromotionGate();
            gateReason = $"overlaps exclusion region ({segmentationExclusionRegionNormalized.xMin:F2},{segmentationExclusionRegionNormalized.yMin:F2},{segmentationExclusionRegionNormalized.width:F2},{segmentationExclusionRegionNormalized.height:F2})";
            return false;
        }

        if (enableSegmentationSecondaryExclusionRegion && DoesRectOverlap(rect, segmentationSecondaryExclusionRegionNormalized)) {
            ResetSegmentationPromotionGate();
            gateReason = $"overlaps secondary exclusion region ({segmentationSecondaryExclusionRegionNormalized.xMin:F2},{segmentationSecondaryExclusionRegionNormalized.yMin:F2},{segmentationSecondaryExclusionRegionNormalized.width:F2},{segmentationSecondaryExclusionRegionNormalized.height:F2})";
            return false;
        }

        if (enableSegmentationTertiaryExclusionRegion && DoesRectOverlap(rect, segmentationTertiaryExclusionRegionNormalized)) {
            ResetSegmentationPromotionGate();
            gateReason = $"overlaps tertiary exclusion region ({segmentationTertiaryExclusionRegionNormalized.xMin:F2},{segmentationTertiaryExclusionRegionNormalized.yMin:F2},{segmentationTertiaryExclusionRegionNormalized.width:F2},{segmentationTertiaryExclusionRegionNormalized.height:F2})";
            return false;
        }

        // 시간 일관성 필터가 켜져 있으면 확정 판정을 이미 거쳤으므로 화면 좌표 연속 판정은 건너뜀
        if (!enableSegmentationTemporalConsensus || segmentationConsensusRequiredHits <= 1 || TemporalLiquidFilter.Active) {
            lastSegmentationConsensusRect = rect;
            lastSegmentationConsensusObservationTime = Time.unscaledTime;
            segmentationConsensusHitCount = 1;
            hasSegmentationConsensusRect = true;
            return true;
        }

        float iou = hasSegmentationConsensusRect ? ComputeRectIoU(lastSegmentationConsensusRect, rect) : 0f;
        float centerDistance = hasSegmentationConsensusRect
            ? Vector2.Distance(lastSegmentationConsensusRect.center, center)
            : float.PositiveInfinity;
        bool consistentWithPrevious = hasSegmentationConsensusRect
            && (iou >= segmentationConsensusMinBoxIou || centerDistance <= segmentationConsensusMaxCenterDistance);

        segmentationConsensusHitCount = consistentWithPrevious ? segmentationConsensusHitCount + 1 : 1;
        lastSegmentationConsensusRect = rect;
        lastSegmentationConsensusObservationTime = Time.unscaledTime;
        hasSegmentationConsensusRect = true;

        if (segmentationConsensusHitCount < Mathf.Max(1, segmentationConsensusRequiredHits)) {
            gateReason =
                $"temporal pending {segmentationConsensusHitCount}/{Mathf.Max(1, segmentationConsensusRequiredHits)} " +
                $"(iou={iou:F2}, centerDist={centerDistance:F2})";
            return false;
        }

        return true;
    }

    float ComputeRectIoU(Rect a, Rect b)
    {
        float xMin = Mathf.Max(a.xMin, b.xMin);
        float yMin = Mathf.Max(a.yMin, b.yMin);
        float xMax = Mathf.Min(a.xMax, b.xMax);
        float yMax = Mathf.Min(a.yMax, b.yMax);
        float intersectionArea = xMax > xMin && yMax > yMin ? (xMax - xMin) * (yMax - yMin) : 0f;
        float aArea = Mathf.Max(0f, a.width) * Mathf.Max(0f, a.height);
        float bArea = Mathf.Max(0f, b.width) * Mathf.Max(0f, b.height);
        float unionArea = aArea + bArea - intersectionArea;
        return unionArea > 0f ? intersectionArea / unionArea : 0f;
    }

    bool DoesRectOverlap(Rect a, Rect b)
    {
        return a.xMin < b.xMax && a.xMax > b.xMin && a.yMin < b.yMax && a.yMax > b.yMin;
    }

    float ComputeBestSegmentationGroundTruthIou(RobotViewSegmentationResult result)
    {
        if (result == null || latestRobotViewAnalysis == null || latestRobotViewAnalysis.detections == null) {
            return 0f;
        }

        Rect predictedRect = result.normalizedBounds;
        if (predictedRect.width <= 0f || predictedRect.height <= 0f) {
            return 0f;
        }

        float bestIou = 0f;
        for (int i = 0; i < latestRobotViewAnalysis.detections.Count; i++) {
            Rect gtRect = ToRect(latestRobotViewAnalysis.detections[i].normalizedRect);
            float iou = DetectionUtils.ComputeIou(predictedRect, gtRect);
            if (iou > bestIou) {
                bestIou = iou;
            }
        }

        return bestIou;
    }

    void TryNotifyRobotControllerFromGroundTruth()
    {
        if (!notifyRobotControllerFromGroundTruth || robotMovement == null || latestRobotViewAnalysis == null) {
            return;
        }

        if (suppressGroundTruthDetectionWhenPredictionsExist && HasReadyModelDetection()) {
            return;
        }

        List<YoloDetectionResult> convertedDetections = ConvertGroundTruthDetections(latestRobotViewAnalysis);
        if (convertedDetections.Count == 0) {
            return;
        }

        bool accepted = robotMovement.NotifyDetection(convertedDetections);
        if (accepted) {
            RememberRobotStopDetection(convertedDetections);
        }
        if (!accepted || !autoCaptureOnRobotDetection) {
            return;
        }

        CaptureRobotViewFrame();
    }

    List<YoloDetectionResult> ConvertGroundTruthDetections(RobotViewAnalysisResult analysisResult)
    {
        List<YoloDetectionResult> results = new List<YoloDetectionResult>();
        if (analysisResult == null || analysisResult.detections == null) {
            return results;
        }

        for (int i = 0; i < analysisResult.detections.Count; i++) {
            RobotViewLiquidDetection detection = analysisResult.detections[i];
            Rect normalizedRect = ToRect(detection.normalizedRect);
            float normalizedArea = normalizedRect.width * normalizedRect.height;
            if (!IsGroundTruthDetectionReadyForRobotStop(detection, normalizedRect, normalizedArea)) {
                continue;
            }

            results.Add(new YoloDetectionResult {
                label = detection.label,
                classIndex = i,
                confidence = Mathf.Clamp01(Mathf.Lerp(0.72f, 0.98f, Mathf.InverseLerp(groundTruthDetectionMinNormalizedArea, 0.12f, normalizedArea))),
                normalizedRect = normalizedRect,
                pixelRect = ToRect(detection.pixelRect),
                hasWorldPosition = true,
                worldPosition = detection.worldPosition
            });
        }

        return results;
    }

    void RememberRobotStopDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (detections == null || detections.Count == 0) {
            return;
        }

        int bestIndex = 0;
        float bestScore = DetectionDashboardScore(detections[0]);
        for (int i = 1; i < detections.Count; i++) {
            float score = DetectionDashboardScore(detections[i]);
            if (score > bestScore) {
                bestScore = score;
                bestIndex = i;
            }
        }

        LastRobotStopDetection = detections[bestIndex];
        HasLastRobotStopDetection = true;
    }

    void RememberOnnxDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (detections == null || detections.Count == 0) {
            return;
        }

        int bestIndex = 0;
        float bestScore = DetectionDashboardScore(detections[0]);
        for (int i = 1; i < detections.Count; i++) {
            float score = DetectionDashboardScore(detections[i]);
            if (score > bestScore) {
                bestScore = score;
                bestIndex = i;
            }
        }

        LastOnnxDetection = detections[bestIndex];
        HasLastOnnxDetection = true;
        OnnxDetectionCount++;
    }

    float DetectionDashboardScore(YoloDetectionResult detection)
    {
        float area = Mathf.Max(0f, detection.normalizedRect.width * detection.normalizedRect.height);
        float confidence = detection.confidence >= 0f ? detection.confidence : 0.75f;
        return confidence * 0.65f + area * 4f;
    }

    IReadOnlyList<YoloDetectionResult> FilterDetectionsReadyForRobotStop(IReadOnlyList<YoloDetectionResult> detections)
    {
        robotStopDetectionScratch.Clear();
        if (detections == null) {
            return robotStopDetectionScratch;
        }

        for (int i = 0; i < detections.Count; i++) {
            YoloDetectionResult detection = detections[i];
            if (IsDetectionReadyForRobotStop(detection)) {
                robotStopDetectionScratch.Add(detection);
            }
        }

        return robotStopDetectionScratch;
    }

    bool IsDetectionReadyForRobotStop(YoloDetectionResult detection)
    {
        Rect rect = detection.normalizedRect;
        float normalizedArea = Mathf.Max(0f, rect.width) * Mathf.Max(0f, rect.height);
        if (normalizedArea < groundTruthDetectionMinNormalizedArea) {
            return false;
        }

        float margin = Mathf.Clamp01(groundTruthDetectionViewMargin);
        if (rect.xMin < margin || rect.xMax > 1f - margin || rect.yMin < margin || rect.yMax > 1f - margin) {
            return false;
        }

        if (detection.hasWorldPosition && groundTruthDetectionMaxDistance > 0f) {
            Camera robotCamera = ResolveRobotViewCamera();
            if (robotCamera != null && Vector3.Distance(robotCamera.transform.position, detection.worldPosition) > groundTruthDetectionMaxDistance) {
                return false;
            }
        }

        return true;
    }

    bool IsGroundTruthDetectionReadyForRobotStop(RobotViewLiquidDetection detection, Rect normalizedRect, float normalizedArea)
    {
        if (detection == null) {
            return false;
        }

        if (normalizedArea < groundTruthDetectionMinNormalizedArea) {
            return false;
        }

        float margin = Mathf.Clamp01(groundTruthDetectionViewMargin);
        if (normalizedRect.xMin < margin || normalizedRect.xMax > 1f - margin
            || normalizedRect.yMin < margin || normalizedRect.yMax > 1f - margin) {
            return false;
        }

        Camera robotCamera = ResolveRobotViewCamera();
        if (robotCamera != null && groundTruthDetectionMaxDistance > 0f) {
            float distance = Vector3.Distance(robotCamera.transform.position, detection.worldPosition);
            if (distance > groundTruthDetectionMaxDistance) {
                return false;
            }
        }

        return true;
    }

    bool HasReadyModelDetection()
    {
        if (latestPredictionResults != null) {
            for (int i = 0; i < latestPredictionResults.Count; i++) {
                if (IsDetectionReadyForRobotStop(latestPredictionResults[i])) {
                    return true;
                }
            }
        }

        if (latestSegmentationResult != null && latestSegmentationResult.HasLiquid) {
            IReadOnlyList<YoloDetectionResult> segmentationDetections = ConvertSegmentationResultToDetections(latestSegmentationResult);
            for (int i = 0; i < segmentationDetections.Count; i++) {
                if (IsDetectionReadyForRobotStop(segmentationDetections[i])) {
                    return true;
                }
            }
        }

        return false;
    }

    IReadOnlyList<YoloDetectionResult> ConvertSegmentationResultToDetections(RobotViewSegmentationResult result)
    {
        segmentationDetectionScratch.Clear();
        if (result == null || !result.HasLiquid) {
            return segmentationDetectionScratch;
        }

        Rect normalizedRect = result.normalizedBounds;
        segmentationDetectionScratch.Add(new YoloDetectionResult {
            label = "Liquid",
            classIndex = 0,
            confidence = result.confidence,
            normalizedRect = normalizedRect,
            pixelRect = new Rect(
                normalizedRect.x * result.width,
                normalizedRect.y * result.height,
                normalizedRect.width * result.width,
                normalizedRect.height * result.height
            )
        });

        return segmentationDetectionScratch;
    }

    RobotViewExperimentConditionRecord BuildExperimentConditionRecord(RenderTexture robotViewTexture)
    {
        RobotViewSegmentationSentisConfig segmentationConfig = robotViewSegmentationDetector != null
            ? robotViewSegmentationDetector.config
            : null;

        string outputMode = string.Empty;
        if (segmentationConfig != null) {
            outputMode = segmentationConfig.outputIsClassIndexMask
                ? "ClassIndexMask"
                : segmentationConfig.outputIsLogits ? "Logits" : "Probability";
        }

        return new RobotViewExperimentConditionRecord {
            capturedAtUtc = System.DateTime.UtcNow.ToString("o"),
            sceneName = SceneManager.GetActiveScene().name,
            modelType = segmentationConfig != null ? segmentationConfig.modelType.ToString() : "None",
            modelFileName = segmentationConfig != null && segmentationConfig.modelAsset != null ? segmentationConfig.modelAsset.name : string.Empty,
            backend = segmentationConfig != null ? segmentationConfig.backend.ToString() : string.Empty,
            inputResolution = ResolveSegmentationInputResolutionLabel(segmentationConfig),
            outputName = segmentationConfig != null ? segmentationConfig.outputName : string.Empty,
            outputMode = outputMode,
            lightingProfileName = lightingManager != null && lightingManager.activeProfile != null ? lightingManager.activeProfile.displayName : string.Empty,
            lightingTemperatureMode = lightingManager != null ? lightingManager.ActiveTemperatureLabel : string.Empty,
            lightingColorTemperatureKelvin = lightingManager != null ? lightingManager.AppliedColorTemperature : 0f,
            activeLiquidCount = CountTaggedLiquids(),
            robotViewWidth = robotViewTexture != null ? robotViewTexture.width : 0,
            robotViewHeight = robotViewTexture != null ? robotViewTexture.height : 0,
            datasetExportWidth = ResolveDatasetExportResolution().x,
            datasetExportHeight = ResolveDatasetExportResolution().y,
            segmentationPrimary = robotViewSegmentationDetector != null && robotViewSegmentationDetector.HasValidModel,
            yoloFallbackAvailable = false
        };
    }

    int CountTaggedLiquids()
    {
        try {
            return GameObject.FindGameObjectsWithTag("Liquid").Length;
        }
        catch (UnityException) {
            return 0;
        }
    }

    string ResolveSegmentationInputResolutionLabel(RobotViewSegmentationSentisConfig segmentationConfig)
    {
        if (robotViewSegmentationDetector != null && robotViewSegmentationDetector.RuntimeInputResolution.x > 0) {
            return $"{robotViewSegmentationDetector.RuntimeInputResolution.x}x{robotViewSegmentationDetector.RuntimeInputResolution.y}";
        }

        return segmentationConfig != null
            ? $"{segmentationConfig.inputResolution.x}x{segmentationConfig.inputResolution.y}"
            : string.Empty;
    }

    Vector2Int ResolveDatasetExportResolution()
    {
        int width = Mathf.Max(1, datasetExportResolution.x);
        int height = Mathf.Max(1, datasetExportResolution.y);
        return new Vector2Int(width, height);
    }

    public void EnsureResultArtifactsGenerated()
    {
        EnsureSimulationSessionDirectory();
        EnsureDetectionEventLogInitialized();
        FlushDetectionEventLog();
        EnsureCaptureSummaryArtifacts();
    }

    void EnsureSimulationSessionDirectory()
    {
        if (!string.IsNullOrEmpty(SimSessionDir)) {
            System.IO.Directory.CreateDirectory(SimSessionDir);
            EnsureSessionSubdirectories();
            return;
        }

        System.DateTime startLocal = System.DateTime.Now;
        _sessionStartUtc = System.DateTime.UtcNow.ToString("o");
        string dateFolder = startLocal.ToString("yyyy-MM-dd");
        string sessionFolder = BuildSessionFolderName(startLocal);

        SimSessionDir = System.IO.Path.Combine(Application.persistentDataPath, "Logs", dateFolder, sessionFolder);
        System.IO.Directory.CreateDirectory(SimSessionDir);
        EnsureSessionSubdirectories();
        WriteSessionMetadata();
        Debug.Log($"[SIM] 결과 아티팩트용 세션 폴더 생성: {SimSessionDir}");
    }

    void EnsureSessionSubdirectories()
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(SimSessionDir, "result"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(SimSessionDir, "events"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(SimSessionDir, "captures"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(SimSessionDir, "predictions"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(SimSessionDir, "metadata"));
    }

    string BuildSessionFolderName(System.DateTime startLocal)
    {
        return string.Join("_",
            startLocal.ToString("HH-mm-ss"),
            SanitizePathToken(ResolveSessionModelType()),
            SanitizePathToken(ResolveSessionLiquidType()),
            SanitizePathToken(ResolveSessionFloorLabel()),
            SanitizePathToken(ResolveSessionLightingLabel()));
    }

    string ResolveSessionModelType()
    {
        if (!string.IsNullOrWhiteSpace(_sessionModelTypeOverride)) {
            return _sessionModelTypeOverride;
        }

        var config = robotViewSegmentationDetector != null ? robotViewSegmentationDetector.config : null;
        return config != null ? config.modelType.ToString() : "unknown-model";
    }

    string ResolveSessionModelFile()
    {
        if (!string.IsNullOrWhiteSpace(_sessionModelFileOverride)) {
            return _sessionModelFileOverride;
        }

        var config = robotViewSegmentationDetector != null ? robotViewSegmentationDetector.config : null;
        return config != null && config.modelAsset != null ? config.modelAsset.name : "none";
    }

    SetupPanelUI ResolveSetupPanel()
    {
        return FindAnyObjectByType<SetupPanelUI>();
    }

    string ResolveSessionLiquidType()
    {
        if (!string.IsNullOrWhiteSpace(_sessionLiquidTypeOverride)) {
            return _sessionLiquidTypeOverride;
        }

        SetupPanelUI setup = ResolveSetupPanel();
        return setup != null ? setup.SelectedLiquidSummaryLabel() : "unknown-liquid";
    }

    string ResolveSessionFloorLabel()
    {
        if (!string.IsNullOrWhiteSpace(_sessionFloorLabelOverride)) {
            return _sessionFloorLabelOverride;
        }

        SetupPanelUI setup = ResolveSetupPanel();
        if (setup != null) {
            return setup.ResolveCurrentFloorLabel();
        }

        return floorRandomizer != null ? floorRandomizer.CurrentFloorLabel : "unknown-floor";
    }

    string ResolveSessionLightingLabel()
    {
        if (!string.IsNullOrWhiteSpace(_sessionLightingLabelOverride)) {
            return _sessionLightingLabelOverride;
        }

        SetupPanelUI setup = ResolveSetupPanel();
        if (setup != null) {
            return setup.ResolveLightingLabel();
        }

        if (lightingManager != null && lightingManager.activeProfile != null) {
            return lightingManager.activeProfile.displayName;
        }

        return "unknown-lighting";
    }

    static string SanitizePathToken(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) {
            return "unknown";
        }

        char[] invalidChars = System.IO.Path.GetInvalidFileNameChars();
        var chars = value.Trim().ToLowerInvariant().ToCharArray();
        for (int i = 0; i < chars.Length; i++) {
            char c = chars[i];
            if (System.Array.IndexOf(invalidChars, c) >= 0 || char.IsWhiteSpace(c) || c == '/' || c == '\\') {
                chars[i] = '-';
            }
        }

        string token = new string(chars).Trim('-');
        while (token.Contains("--")) {
            token = token.Replace("--", "-");
        }
        return string.IsNullOrEmpty(token) ? "unknown" : token;
    }

    void WriteSessionMetadata(string sessionEndUtc = "")
    {
        if (string.IsNullOrEmpty(SimSessionDir)) {
            return;
        }

        string metadataDir = System.IO.Path.Combine(SimSessionDir, "metadata");
        System.IO.Directory.CreateDirectory(metadataDir);
        string path = System.IO.Path.Combine(metadataDir, "session.json");
        var config = robotViewSegmentationDetector != null ? robotViewSegmentationDetector.config : null;

        using (var writer = new System.IO.StreamWriter(path, false, System.Text.Encoding.UTF8)) {
            writer.WriteLine("{");
            writer.WriteLine($"  \"sessionStartUtc\": \"{JsonEscape(_sessionStartUtc)}\",");
            writer.WriteLine($"  \"sessionEndUtc\": \"{JsonEscape(sessionEndUtc)}\",");
            writer.WriteLine($"  \"sceneName\": \"{JsonEscape(SceneManager.GetActiveScene().name)}\",");
            writer.WriteLine($"  \"modelType\": \"{JsonEscape(ResolveSessionModelType())}\",");
            writer.WriteLine($"  \"modelFile\": \"{JsonEscape(ResolveSessionModelFile())}\",");
            writer.WriteLine($"  \"liquidType\": \"{JsonEscape(ResolveSessionLiquidType())}\",");
            writer.WriteLine($"  \"floor\": \"{JsonEscape(ResolveSessionFloorLabel())}\",");
            writer.WriteLine($"  \"lighting\": \"{JsonEscape(ResolveSessionLightingLabel())}\",");
            string inputResolution = !string.IsNullOrWhiteSpace(_sessionInputResolutionOverride)
                ? _sessionInputResolutionOverride
                : ResolveSegmentationInputResolutionLabel(config);
            writer.WriteLine($"  \"inputResolution\": \"{JsonEscape(inputResolution)}\"");
            writer.WriteLine("}");
        }
    }

    void EnsureCaptureSummaryArtifacts()
    {
        string captureDir = SimSessionDir;
        if (gtAlignedCaptureService == null) {
            gtAlignedCaptureService = new RobotViewDatasetCaptureService(
                captureDir,
                true,
                ResolveDatasetExportResolution(),
                useRootAsSessionDirectory: true);
        }

        gtAlignedCaptureService.EnsureSessionArtifacts(BuildExperimentConditionRecord(ResolveRobotViewTexture()));
    }

    // ── Detection Event Log ────────────────────────────────────────────

    void WriteDetectionEventLog(RobotViewSegmentationResult result)
    {
        if (!enableDetectionEventLog) return;

        EnsureDetectionEventLogInitialized();

        // GT 정보
        RobotViewAnalysisResult gt = robotViewSegmentationDetector != null
            ? robotViewSegmentationDetector.LatestGroundTruthForLatestResult : null;
        int gtCount = gt != null && gt.detections != null ? gt.detections.Count : 0;
        float gtPixelRatio = result != null && result.hasGroundTruthMetrics
            ? result.metrics.groundTruthLiquidPixelRatio : 0f;

        // GT 액체 무게중심 (xz 평면)
        float gtCx = 0f, gtCz = 0f;
        if (gtCount > 0) {
            foreach (var det in gt.detections) { gtCx += det.worldPosition.x; gtCz += det.worldPosition.z; }
            gtCx /= gtCount; gtCz /= gtCount;
        }

        bool onnxDetected = result != null && result.HasLiquid;
        float confidence = result != null ? result.confidence : 0f;
        float onnxPixelRatio = result != null && result.hasGroundTruthMetrics
            ? result.metrics.predictedLiquidPixelRatio : 0f;
        float miou      = result != null && result.hasGroundTruthMetrics ? result.metrics.meanIou   : 0f;
        float precision = result != null && result.hasGroundTruthMetrics ? result.metrics.precision : 0f;
        float recall    = result != null && result.hasGroundTruthMetrics ? result.metrics.recall    : 0f;
        float f1        = (precision + recall) > 0f ? 2f * precision * recall / (precision + recall) : 0f;

        bool success = gtCount > 0 && onnxDetected;
        bool failure = gtCount > 0 && !onnxDetected;

        Vector3 pos = robotMovement != null ? robotMovement.transform.position : Vector3.zero;
        float elapsed = Time.unscaledTime - _eventLogSessionStartTime;
        string captureFrame   = _lastEventCaptureFrame;
        _lastEventCaptureFrame = "";
        string modelBounds = onnxDetected ? FormatNormalizedRect(result.normalizedBounds) : "";
        string gtRegionSource = gtCount > 0 ? "unity_gt_mask" : "";
        string captureRgbPath = BuildCaptureRelativePath(captureFrame, "rgb.png");
        string captureMaskPath = BuildCaptureRelativePath(captureFrame, "mask.png");
        string capturePredictionPath = BuildPredictionRelativePath(captureFrame, "prediction.json");

        _eventLogWriter.WriteLine(
            $"{CsvEscape(_sessionStartUtc)},{_eventLogFrameIndex},{elapsed:F2},{Time.time:F2}," +
            $"{pos.x:F2},{pos.z:F2}," +
            $"{CsvEscape(ResolveSessionLiquidType())}," +
            $"{gtCount},{gtCx:F2},{gtCz:F2},{gtPixelRatio:F4}," +
            $"{CsvEscape(gtRegionSource)}," +
            $"{(onnxDetected ? 1 : 0)},{confidence:F3},{onnxPixelRatio:F4}," +
            $"{CsvEscape(modelBounds)}," +
            $"{miou:F3},{precision:F3},{recall:F3},{f1:F3}," +
            $"{(success ? 1 : 0)},{(failure ? 1 : 0)}," +
            $"{CsvEscape(captureRgbPath)},{CsvEscape(captureMaskPath)},{CsvEscape(capturePredictionPath)}");
        _eventLogWriter.Flush();
        _eventLogFrameIndex++;
    }

    void WriteProximityPauseEventLog(ProximityPauseSummary summary)
    {
        if (!enableProximityPauseEventLog) {
            return;
        }

        EnsureProximityPauseEventLogInitialized();
        if (_proximityPauseEventLogWriter == null) {
            return;
        }

        Vector3 pos = robotMovement != null ? robotMovement.transform.position : Vector3.zero;
        float elapsed = Time.unscaledTime - _eventLogSessionStartTime;

        _proximityPauseEventLogWriter.WriteLine(ProximityPauseEventCsv.ToCsvLine(
            _sessionStartUtc,
            _proximityPauseEventLogIndex,
            elapsed,
            Time.time,
            pos.x,
            pos.z,
            ResolveSessionModelType(),
            ResolveSessionModelFile(),
            ResolveSessionLiquidType(),
            ResolveSessionFloorLabel(),
            ResolveSessionLightingLabel(),
            summary));
        _proximityPauseEventLogWriter.Flush();
        _proximityPauseEventLogIndex++;
    }

    void EnsureDetectionEventLogInitialized()
    {
        if (!enableDetectionEventLog || _eventLogWriter != null) {
            return;
        }

        EnsureSimulationSessionDirectory();
        if (string.IsNullOrEmpty(_sessionStartUtc)) {
            _sessionStartUtc = System.DateTime.UtcNow.ToString("o");
        }

        string dir = !string.IsNullOrEmpty(SimSessionDir)
            ? System.IO.Path.Combine(SimSessionDir, "events")
            : System.IO.Path.Combine(Application.persistentDataPath, "Logs",
                detectionEventLogFolderName, System.DateTime.UtcNow.ToString("yyyyMMdd_HHmmss"));
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, "detection_events.csv");
        _eventLogWriter = new System.IO.StreamWriter(path, false, System.Text.Encoding.UTF8);
        _eventLogWriter.WriteLine(
            "session_start_utc,frame_index,elapsed_sec,sim_time_sec," +
            "robot_pos_x,robot_pos_z," +
            "liquid_type," +
            "gt_count,gt_centroid_x,gt_centroid_z,gt_pixel_ratio," +
            "gt_region_source," +
            "onnx_detected,onnx_confidence,onnx_pixel_ratio," +
            "model_detected_bounds," +
            "miou,precision,recall,f1_score," +
            "detection_success,is_failure," +
            "capture_rgb_path,capture_mask_path,capture_prediction_path");
        _eventLogWriter.Flush();
        _eventLogSessionStartTime = Time.unscaledTime;
        _eventLogFrameIndex = 0;
        Debug.Log($"[EventLog] 감지 이벤트 로그 시작: {path}");
    }

    void EnsureProximityPauseEventLogInitialized()
    {
        if (!enableProximityPauseEventLog || _proximityPauseEventLogWriter != null) {
            return;
        }

        EnsureSimulationSessionDirectory();
        if (string.IsNullOrEmpty(_sessionStartUtc)) {
            _sessionStartUtc = System.DateTime.UtcNow.ToString("o");
        }

        string dir = !string.IsNullOrEmpty(SimSessionDir)
            ? System.IO.Path.Combine(SimSessionDir, "events")
            : System.IO.Path.Combine(Application.persistentDataPath, "Logs",
                detectionEventLogFolderName, System.DateTime.UtcNow.ToString("yyyyMMdd_HHmmss"));
        System.IO.Directory.CreateDirectory(dir);

        string path = System.IO.Path.Combine(dir, "proximity_pause_events.csv");
        _proximityPauseEventLogWriter = new System.IO.StreamWriter(path, false, System.Text.Encoding.UTF8);
        _proximityPauseEventLogWriter.WriteLine(ProximityPauseEventCsv.Header);
        _proximityPauseEventLogWriter.Flush();

        if (_eventLogSessionStartTime <= 0f) {
            _eventLogSessionStartTime = Time.unscaledTime;
        }
        _proximityPauseEventLogIndex = 0;
        Debug.Log($"[EventLog] proximity pause 이벤트 로그 시작: {path}");
    }

    void FlushDetectionEventLog()
    {
        _eventLogWriter?.Flush();
        _proximityPauseEventLogWriter?.Flush();
    }

    void CloseDetectionEventLog()
    {
        bool closedAny = false;
        if (_eventLogWriter != null) {
            _eventLogWriter.Flush();
            _eventLogWriter.Close();
            _eventLogWriter = null;
            closedAny = true;
            Debug.Log($"[EventLog] 감지 이벤트 로그 저장 완료 ({_eventLogFrameIndex}건)");
        }

        if (_proximityPauseEventLogWriter != null) {
            _proximityPauseEventLogWriter.Flush();
            _proximityPauseEventLogWriter.Close();
            _proximityPauseEventLogWriter = null;
            closedAny = true;
            Debug.Log($"[EventLog] proximity pause 이벤트 로그 저장 완료 ({_proximityPauseEventLogIndex}건)");
        }

        if (closedAny) {
            WriteSessionMetadata(System.DateTime.UtcNow.ToString("o"));
        }
    }

    static string FormatNormalizedRect(Rect rect)
    {
        if (rect.width <= 0f || rect.height <= 0f) {
            return "";
        }

        return $"x={rect.x:F3};y={rect.y:F3};w={rect.width:F3};h={rect.height:F3}";
    }

    static string BuildCaptureRelativePath(string frameName, string suffix)
    {
        return string.IsNullOrEmpty(frameName) ? "" : $"captures/{frameName}_{suffix}";
    }

    static string BuildPredictionRelativePath(string frameName, string suffix)
    {
        return string.IsNullOrEmpty(frameName) ? "" : $"predictions/{frameName}_{suffix}";
    }

    static string CsvEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static string JsonEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
