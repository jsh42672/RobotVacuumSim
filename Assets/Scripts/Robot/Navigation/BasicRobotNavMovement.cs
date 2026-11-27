using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum RobotState
{
    Idle,
    Exploring,
    Detection,
    Action
}

public struct RobotLiquidDetectionInfo
{
    public int sequence;
    public string liquidType;
    public string liquidObjectName;
    public string sourceLabel;
    public float confidence;
    public Vector3 worldPosition;
    public bool hasObject;

    public string ToLogString()
    {
        string confText = confidence >= 0f ? $" (신뢰도 {confidence * 100f:F0}%)" : "";
        return $"탐지 확정{confText} @ ({worldPosition.x:F1}, {worldPosition.z:F1})";
    }
}

[RequireComponent(typeof(NavMeshAgent))]
public class BasicRobotNavMovement : MonoBehaviour
{
    [Header("Debug")]
    public bool verboseLog = false;
    [Tooltip("true: 모든 액체 감지(proximity/물리/ONNX)에 의한 정지를 비활성화. 디버깅용.")]
    public bool debugDisableAllStops = false;

    [Header("Movement")]
    public float moveSpeed = 0.5f;
    public float waypointReachedDistance = 0.3f;

    [Header("Boustrophedon Navigation")]
    [SerializeField] private BoustrophedonNavigator _boustrophedonNav;
    [SerializeField] private bool _useBoustrophedon = true;
    [SerializeField] private RobotCoveragePattern _coveragePattern = RobotCoveragePattern.Spiral;

    [Header("Wall Detection")]
    public float frontRayLength = 0.7f;
    public float whiskerAngle = 30f;
    public LayerMask obstacleLayerMask = ~0;

    [Header("Exploration Area")]
    public Vector3 roomCenter = Vector3.zero;
    public Vector2 roomSize = new Vector2(7f, 7f);
    public ExplorationCoverageTracker coverageTracker;

    [Header("Floor Detection")]
    public string floorTag = "Floor";
    public string floorName = "Plane";

    [Header("Manual Override (0 = auto)")]
    public Vector2 roomSizeOverride = Vector2.zero;

    [Header("Detection")]
    public float detectionRadius = 0.4f;
    public LayerMask liquidLayer = ~0;
    public string liquidTag = "Liquid";
    public bool enablePhysicalLiquidContactDetection = false;
    public float predictionLiquidAssociationRadius = 4.0f;
    public float worldDetectionAssociationRadius = 1.25f;

    [Header("Proximity Stop")]
    [Tooltip("true: 카메라 화면 중앙에 Liquid 태그 오브젝트가 잡히면 정지. Setup UI '감지 시 정지' 버튼으로 제어.")]
    public bool enableProximityLiquidStop = true;  // 기본값 ON — UI '감지 시 정지' 버튼과 동기화
    [SerializeField, Tooltip("로봇 다운카메라 레퍼런스. 비어있으면 자동 탐색.")]
    private RobotDownCameraController _proximityCameraController;
    [Tooltip("수평(X축) 허용 편차. |viewportX - 0.5| < 이 값. 0.30 = 화면 중앙 60% 영역.")]
    public float proximityViewportThreshold = 0.32f;
    [Tooltip("뷰포트 Y 상한 (0=하단, 1=상단). ROI 상단 크롭 영역 제외. 0.60 = 하위 60% 영역만 감지.")]
    public float proximityMaxViewportY = 0.60f;
    [Tooltip("뷰포트 Y 하한. 너무 가까운(화면 맨 아래) 오브젝트 무시.")]
    public float proximityMinViewportY = 0.05f;
    [Tooltip("카메라 기준 최소 감지 거리 (m). 바로 아래 오브젝트 무시.")]
    public float proximityMinCameraDistance = 0.2f;
    [Tooltip("카메라 기준 최대 감지 거리 (m).")]
    public float proximityMaxCameraDistance = 2.2f;
    [Tooltip("카메라 없을 때 fallback 수평 감지 거리 (m)")]
    public float proximityStopDistance = 0.6f;
    [Tooltip("카메라 없을 때 fallback 전방 각도 (±도)")]
    public float proximityStopAngle = 60f;
    [Tooltip("true: Liquid center plus projected renderer bounds must be visible enough before proximity pause.")]
    public bool proximityRequireProjectedBounds = true;
    [Tooltip("Minimum normalized screen area for the projected liquid bounds.")]
    [Range(0f, 0.01f)] public float proximityMinProjectedArea = 0.0003f;
    [Tooltip("Require the same camera-view liquid candidate to stay valid briefly before pausing. Prevents edge flickers during rotation.")]
    [Range(0f, 0.5f)] public float proximityRequiredStableTime = 0.05f;
    [Tooltip("Force robot-view analysis after proximity full stop starts so slow ONNX FPS still sees the frame.")]
    public bool forceRobotViewAnalysisOnProximityPause = true;
    [Tooltip("Delay after full stop before forcing robot-view analysis, allowing camera/RT to settle.")]
    [Range(0f, 0.5f)] public float proximityAnalysisDelay = 0.05f;
    [Tooltip("완전 정지 후 반복해서 재분석할 횟수. 주행 blur 대신 안정된 프레임을 여러 번 확보한다.")]
    [Range(1, 6)] public int proximityAnalysisPasses = 3;
    [Tooltip("완전 정지 후 재분석 간격(초). 0이면 연속 프레임으로만 재분석한다.")]
    [Range(0f, 0.5f)] public float proximityAnalysisInterval = 0.08f;
    [Tooltip("액체 근접 시 moveSpeed 에 곱할 감속 배율 (0=정지, 1=변화없음).")]
    [Range(0f, 1f)] public float proximitySlowdownFactor = 0.25f;
    [Tooltip("감속 후 이 시간(초) 동안 계속 감지되면 완전 정지로 전환.")]
    [Range(0f, 5f)] public float proximitySlowdownBeforePause = 0.45f;
    [Tooltip("Brief grace period that keeps slowdown active when proximity visibility flickers for a frame or two.")]
    [Range(0f, 1f)] public float proximityLostGraceTime = 0.2f;

    [Header("Adaptive Proximity Stop")]
    [Tooltip("Slow down in a broad approach window and stop early only when a fresh ONNX mask aligns with the projected liquid.")]
    public bool enableAdaptiveProximityStop = true;
    [Range(0.6f, 2.2f)] public float adaptiveApproachDistance = 1.0f;
    [Range(0.05f, 0.49f)] public float adaptiveApproachViewportThreshold = 0.45f;
    [Range(0.001f, 0.05f)] public float adaptiveTargetMinProjectedArea = 0.008f;
    [Range(0.1f, 2f)] public float adaptiveResultMaxAge = 0.75f;
    [Range(0f, 1f)] public float adaptiveMinBoundsIou = 0.05f;
    [Range(0f, 0.5f)] public float adaptiveMaxCenterDistance = 0.18f;
    [Range(1, 3)] public int adaptiveRequiredAlignedHits = 1;

    [Header("Action Pause")]
    public float actionPauseDuration = 4.0f;
    public bool autoResumeAfterLiquidDetection = true;
    [Min(0f)] public float autoResumeAfterLiquidDetectionDelay = 1f;

    [Header("Detection Marker")]
    [Tooltip("감지된 액체 위에 표시할 마커 프리팹. 비어있으면 기본 화살표를 자동 생성.")]
    public GameObject detectionMarkerPrefab;
    [Tooltip("마커 높이 오프셋 (m)")]
    public float detectionMarkerHeight = 0.5f;
    [Tooltip("마커 크기")]
    public float detectionMarkerScale = 0.15f;

    [Header("State (Read Only)")]
    [SerializeField] private RobotState state = RobotState.Idle;

    private NavMeshAgent agent;
    private float stuckTimer;
    private float _stateTimer;
    private float _proximityPauseTimer;    // 2단계: 완전 정지 타이머
    private bool  _isProximitySlowdown;   // 1단계: 감속 중
    private float _proximitySlowdownElapsed;

    private float detectionCooldown;
    private float lastObstacleLogTime;
    private float sameDestinationTimer;
    private Vector3 lastDestination = Vector3.zero;
    private Vector3 lastPosition;
    private bool liquidCurrentlyDetected;
    private GameObject[] _liquidObjects = new GameObject[0];
    private readonly HashSet<GameObject> _handledLiquids = new HashSet<GameObject>();
    private readonly HashSet<GameObject> _proximityStoppedLiquids = new HashSet<GameObject>();
    private readonly Dictionary<GameObject, GameObject> _liquidMarkers = new Dictionary<GameObject, GameObject>();
    private GameObject _currentDetectedLiquid;
    private bool _isBackingUp;
    private float _backupTimer;
    private Coroutine _resumeAfterLiquidDetectionRoutine;
    private Coroutine _proximityAnalysisRoutine;
    private GameObject _proximityStableCandidate;
    private GameObject _activeProximityLiquid;
    private float _proximityStableTimer;
    private float _proximityLostTimer;
    private float _proximityDebugLogTimer;   // 진단 로그 throttle (1초 간격)
    private bool _isResumePending;
    private float _watchdogStuckTimer;
    private int _skipCount;
    private bool _boustrophedonInitialized;
    private bool _boustrophedonCompleteReported;
    private bool _isObstacleCooldown;
    private float _obstacleCooldownTimer;
    private bool _shouldSkipRowAfterBackup;
    private bool _resumeCurrentRowAfterEscape;
    private float _lastProximityResumeTime = -999f;
    private SimulationManager _adaptiveSimulationManager;
    private float _lastAdaptiveResultRealtime = -999f;
    private int _adaptiveAlignedHitCount;
    private const float backupSpeed = 0.25f;
    private const float BACKUP_DURATION = 0.4f;
    private const float OBSTACLE_COOLDOWN = 1.5f;
    private const float WATCHDOG_ESCAPE_SAMPLE_RADIUS = 1.5f;
    private const float DetectionCooldownDuration = 3.0f;
    private const float SameDestinationTimeout = 5.0f;
    private const float MIN_DESTINATION_DISTANCE = 0.6f;
    private const int MAX_SKIPS = 3;
    private const float RANDOM_FAR_DESTINATION_DISTANCE = 2.0f;
    private const float RANDOM_FAR_SAMPLE_RADIUS = 4.0f;
    private const float WATCHDOG_STUCK_DURATION = 4.0f;
    private const float WATCHDOG_MIN_VELOCITY = 0.05f;
    private const float WALL_ZIGZAG_REACHED_DISTANCE = 0.05f;

    public bool IsManualControlEnabled => false;
    public bool IsLiquidCurrentlyDetected => liquidCurrentlyDetected;
    public bool IsDebugSpeedBoostEnabled => false;
    /// <summary>카메라 뷰포트 기반 Proximity 정지 중(조용한 일시정지)인지 여부.</summary>
    public bool IsInProximityPause => _isProximitySlowdown || _proximityPauseTimer > 0f;
    public bool IsInProximityFullStop => _proximityPauseTimer > 0f;
    public GameObject CurrentProximityLiquid => _activeProximityLiquid;
    /// <summary>지그재그 경로 계획이 끝났는지(마무리 단계 판단용)</summary>
    public bool IsSweepPlanComplete => _boustrophedonCompleteReported || (_boustrophedonNav != null && _boustrophedonNav.IsPlanComplete);
    /// <summary>마무리 단계 목적지(안 간 칸)로 가는 중</summary>
    public bool IsFinishTargetActive => _finishTargetActive;

    /// <summary>순회 계획 또는 복구 목표에 실제로 연결된 경로의 남은 거리.</summary>
    public bool TryGetRemainingCoveragePath(out Vector3 destination, out float remaining)
    {
        destination = default;
        remaining = 0f;
        if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isStopped ||
            agent.pathPending || !agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete ||
            _isBackingUp || _predApproach)
            return false;

        Vector3? goal;
        if (_finishTargetActive) goal = _finishTarget;
        else if (_resumeCurrentRowAfterEscape) goal = _recoveryTarget;
        else if (_useBoustrophedon && _boustrophedonNav != null && !_boustrophedonNav.IsPlanComplete)
            goal = _boustrophedonNav.GetCurrentWaypoint();
        else goal = null;
        if (!goal.HasValue || (agent.destination - goal.Value).sqrMagnitude > 0.0625f)
            return false;

        destination = goal.Value;
        remaining = agent.remainingDistance;
        return !float.IsInfinity(remaining) && !float.IsNaN(remaining);
    }
    bool _finishTargetActive;
    Vector3 _finishTarget;

    /// <summary>마무리 단계: 안 간 도달 가능 칸으로 이동. 경로가 완전하지 않으면 false</summary>
    public bool GoToFinishTarget(Vector3 target)
    {
        if (liquidCurrentlyDetected || _isBackingUp || !TryEnsureAgentOnNavMesh()) return false;
        var path = new NavMeshPath();
        if (!agent.CalculatePath(target, path) || path.status != NavMeshPathStatus.PathComplete) return false;
        state = RobotState.Exploring;
        _resumeCurrentRowAfterEscape = false;
        agent.speed = moveSpeed;
        agent.isStopped = false;
        agent.stoppingDistance = 0.1f;
        agent.SetPath(path);
        lastDestination = target; sameDestinationTimer = 0f;
        _finishTarget = target; _finishTargetActive = true;
        stuckTimer = 0f; _watchdogStuckTimer = 0f;
        return true;
    }

    public void CancelFinishTarget() { _finishTargetActive = false; }

    // ── 예측 기반 판단(PredictionDecisionController 가 호출): 예측 바닥점으로 감속 접근 → 정지 재관찰 → 확정/취소 ──
    bool _predApproach, _predHold;
    public bool IsPredictionApproachActive => _predApproach;

    /// <summary>예측 바닥점 p 로 감속 접근 시작</summary>
    public bool BeginPredictionApproach(Vector3 p)
    {
        if (liquidCurrentlyDetected || _isBackingUp || state == RobotState.Detection || state == RobotState.Action || !TryEnsureAgentOnNavMesh()) return false;
        _predApproach = true; _predHold = false;
        _finishTargetActive = false; _resumeCurrentRowAfterEscape = false;
        state = RobotState.Exploring;
        agent.speed = Mathf.Max(0.01f, moveSpeed * proximitySlowdownFactor);
        agent.stoppingDistance = 0.3f;
        agent.isStopped = false;
        UpdatePredictionTarget(p);
        stuckTimer = 0f; _watchdogStuckTimer = 0f;
        return true;
    }

    public void UpdatePredictionTarget(Vector3 p)
    {
        if (!_predApproach || _predHold || agent == null || !agent.isOnNavMesh) return;
        if (NavMesh.SamplePosition(p, out NavMeshHit hit, 0.6f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
    }

    /// <summary>재관찰 정지</summary>
    public void HoldForObservation()
    {
        if (!_predApproach || agent == null || !agent.isOnNavMesh) return;
        _predHold = true;
        agent.isStopped = true; agent.ResetPath(); agent.velocity = Vector3.zero;
    }

    /// <summary>예측 확정: 감지 정지(실제 액체 오브젝트와 무관). 이후 흐름은 정답 기반 확정과 같음(0.5s 감지 + 정지 후 자동 재개)</summary>
    public void ConfirmPredictedDetection(Vector3 p, float confidence)
    {
        _predApproach = false; _predHold = false;
        _currentDetectedLiquid = null;
        state = RobotState.Detection;
        liquidCurrentlyDetected = true;
        _stateTimer = 0.5f;
        DetectionEventCount++;
        if (agent != null && agent.enabled && agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); agent.speed = moveSpeed; }
        Debug.Log($"[Robot] 예측 탐지 확정 @ ({p.x:F2}, {p.z:F2}) 신뢰도 {confidence:F2}");
        if (autoResumeAfterLiquidDetection) StartResumeAfterLiquidDetectionTimer();
    }

    /// <summary>접근 취소: 정상 속도로 경로 복귀</summary>
    public void CancelPredictionApproach()
    {
        if (!_predApproach) return;
        _predApproach = false; _predHold = false;
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;
        agent.speed = moveSpeed;
        agent.isStopped = false;
        agent.stoppingDistance = GetBoustrophedonReachedDistance();
        if (!TrySetCurrentBoustrophedonWaypoint()) SetRandomDestination();
    }

    public bool HasCompletedExploration => _boustrophedonCompleteReported && state == RobotState.Idle && !liquidCurrentlyDetected;
    public string CurrentStateLabel => state.ToString();
    public bool IsWaitingForDetectionContinue => liquidCurrentlyDetected && (state == RobotState.Detection || state == RobotState.Action);
    public RobotLiquidDetectionInfo LastLiquidDetectionInfo { get; private set; }
    public string LastLiquidDetectionSummary { get; private set; }
    public int DetectionEventCount { get; private set; }
    public event System.Action<RobotLiquidDetectionInfo> LiquidDetected;
    public event System.Action<float> ExplorationCompleted;
    public event System.Action<GameObject> ProximityFullStopStarted;
    public event System.Action<GameObject> ProximityFullStopEnded;

    public void SetCoveragePattern(RobotCoveragePattern pattern)
    {
        _coveragePattern = pattern;
        EnsureBoustrophedonNavigator();
        if (_boustrophedonNav == null) return;

        _boustrophedonNav.CoveragePattern = _coveragePattern;
        _boustrophedonInitialized = false;
        _boustrophedonCompleteReported = false;

        if (state == RobotState.Exploring) {
            InitializeBoustrophedonNavigation(resetPlan: true);
            if (!TrySetCurrentBoustrophedonWaypoint()) {
                SetRandomDestination();
            }
        }
    }

    void OnValidate()
    {
        NormalizeProximitySettings();

        if (_boustrophedonNav == null) {
            _boustrophedonNav = GetComponent<BoustrophedonNavigator>();
        }

        if (_boustrophedonNav != null) {
            _boustrophedonNav.CoveragePattern = _coveragePattern;
        }
    }

    public void InitializeRobot()
    {
        Debug.Log("[Robot] InitializeRobot() called.");
        DetectRoomBounds();
        InitializeBoustrophedonNavigation(resetPlan: true);
        ResetLiquidDetectionHistory();
        StartExploring();
    }

    /// <summary>로봇을 즉시 정지시킵니다 (시뮬레이션 중단 시 호출).</summary>
    public void ForceStop()
    {
        state = RobotState.Idle;
        liquidCurrentlyDetected = false;
        _proximityPauseTimer = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.speed = moveSpeed;
            agent.isStopped = true;
            agent.ResetPath();
        }
        Debug.Log("[Robot] ForceStop() called.");
    }

    [ContextMenu("Start Moving")]
    public void StartMoving() => InitializeRobot();

    public void NotifyDetection(GameObject liquid)
    {
        EnterDetection(liquid, null, -1f, false, Vector3.zero);
    }

    public bool NotifyDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (debugDisableAllStops) return false;

        if (detections == null || detections.Count == 0) {
            return false;
        }

        if (state == RobotState.Detection || state == RobotState.Action) {
            return false;
        }

        YoloDetectionResult detection = SelectBestDetection(detections);
        if (!TryResolveLiquidFromDetection(detection, out GameObject liquid)) {
            return false;
        }

        return EnterDetection(liquid, detection.label, detection.confidence, detection.hasWorldPosition, detection.worldPosition);
    }

    void Awake()
    {
        NormalizeProximitySettings();

        agent = GetComponent<NavMeshAgent>();
        if (coverageTracker == null) {
            coverageTracker = GetComponent<ExplorationCoverageTracker>();
        }

        if (_proximityCameraController == null) {
            _proximityCameraController = GetComponentInChildren<RobotDownCameraController>();
        }

        EnsureBoustrophedonNavigator();
        ConfigureAgent();
    }

    void NormalizeProximitySettings()
    {
        proximityViewportThreshold   = Mathf.Clamp(proximityViewportThreshold, 0.05f, 0.45f);
        proximityMaxCameraDistance   = Mathf.Clamp(proximityMaxCameraDistance, 0.2f, 3f);
        proximityStopDistance        = Mathf.Clamp(proximityStopDistance, 0.2f, 3f);
        proximityStopAngle           = Mathf.Clamp(proximityStopAngle, 1f, 180f);
        proximityMinProjectedArea    = Mathf.Clamp(proximityMinProjectedArea, 0f, 0.05f);
        proximityRequiredStableTime  = Mathf.Clamp(proximityRequiredStableTime, 0f, 0.5f);
        proximitySlowdownBeforePause = Mathf.Clamp(proximitySlowdownBeforePause, 0f, 5f);
        adaptiveApproachDistance      = Mathf.Clamp(adaptiveApproachDistance, proximityStopDistance, 2.2f);
        adaptiveApproachViewportThreshold = Mathf.Clamp(adaptiveApproachViewportThreshold, proximityViewportThreshold, 0.49f);
        adaptiveTargetMinProjectedArea = Mathf.Clamp(adaptiveTargetMinProjectedArea, 0.001f, 0.05f);
        adaptiveResultMaxAge          = Mathf.Clamp(adaptiveResultMaxAge, 0.1f, 2f);
        adaptiveMinBoundsIou          = Mathf.Clamp01(adaptiveMinBoundsIou);
        adaptiveMaxCenterDistance     = Mathf.Clamp(adaptiveMaxCenterDistance, 0f, 0.5f);
        adaptiveRequiredAlignedHits   = Mathf.Clamp(adaptiveRequiredAlignedHits, 1, 3);
    }

    void Start()
    {
        DetectRoomBounds();
        ConfigureAgent();
        InitializeBoustrophedonNavigation(resetPlan: true);
        state = RobotState.Idle;
        liquidCurrentlyDetected = false;
        ResetLiquidDetectionHistory();

        if (agent != null) {
            agent.isStopped = true;
        }

        Debug.Log("[Robot] Start() called. Waiting for InitializeRobot().");
        Invoke(nameof(AutoStart), 2.0f);
    }

    public void ResetLiquidDetectionHistory()
    {
        _handledLiquids.Clear();
        _proximityStoppedLiquids.Clear();
        foreach (var marker in _liquidMarkers.Values) {
            if (marker != null) Destroy(marker);
        }
        _liquidMarkers.Clear();
        _currentDetectedLiquid = null;
        DetectionEventCount = 0;
        LastLiquidDetectionInfo = default;
        LastLiquidDetectionSummary = string.Empty;
        CacheLiquidObjects();
    }

    void DetectRoomBounds()
    {
        if (roomSizeOverride.x > 0f && roomSizeOverride.y > 0f) {
            roomSize = roomSizeOverride;
            return;
        }

        GameObject floor = FindFloorObject();
        if (floor == null) {
            return;
        }

        Renderer renderer = floor.GetComponent<Renderer>();
        if (renderer == null) {
            return;
        }

        roomCenter = new Vector3(renderer.bounds.center.x, 0f, renderer.bounds.center.z);
        roomSize = new Vector2(renderer.bounds.size.x, renderer.bounds.size.z);
        Debug.Log($"[Robot] Auto-detected floor: center={roomCenter}, size={roomSize}");
    }

    GameObject FindFloorObject()
    {
        GameObject floor = null;
        if (!string.IsNullOrEmpty(floorTag)) {
            try {
                floor = GameObject.FindGameObjectWithTag(floorTag);
            }
            catch (UnityException) {
                floor = null;
            }
        }

        if (floor == null && !string.IsNullOrEmpty(floorName)) {
            floor = SceneSearchUtils.Find(floorName);
        }

        return floor;
    }

    void AutoStart()
    {
        if (state != RobotState.Idle) {
            return;
        }

        // SimulationManager가 있는 씬에서는 시뮬레이션 시작 시 InitializeRobot()을 호출하므로
        // AutoStart를 막아 Setup UI 화면에서 로봇이 미리 움직이지 않도록 함
        if (UnityEngine.Object.FindAnyObjectByType<SimulationManager>() != null) {
            return;
        }

        Debug.Log("[Robot] AutoStart: InitializeRobot was not called, starting automatically.");
        InitializeRobot();
    }

    void CacheLiquidObjects()
    {
        if (string.IsNullOrEmpty(liquidTag)) {
            _liquidObjects = new GameObject[0];
            return;
        }

        try {
            _liquidObjects = GameObject.FindGameObjectsWithTag(liquidTag);
        }
        catch (UnityException) {
            _liquidObjects = new GameObject[0];
        }
    }

    void EnsureBoustrophedonNavigator()
    {
        if (_boustrophedonNav == null) {
            _boustrophedonNav = GetComponent<BoustrophedonNavigator>();
        }

        if (_useBoustrophedon && _boustrophedonNav == null) {
            _boustrophedonNav = gameObject.AddComponent<BoustrophedonNavigator>();
        }

        if (_boustrophedonNav != null) {
            _boustrophedonNav.CoveragePattern = _coveragePattern;
        }
    }

    void InitializeBoustrophedonNavigation(bool resetPlan)
    {
        if (!_useBoustrophedon) {
            return;
        }

        EnsureBoustrophedonNavigator();
        if (_boustrophedonNav == null) {
            return;
        }

        _boustrophedonNav.CoveragePattern = _coveragePattern;

        if (!resetPlan && _boustrophedonInitialized) {
            return;
        }

        _boustrophedonNav.Initialize(roomCenter, roomSize);
        _boustrophedonInitialized = true;
        _boustrophedonCompleteReported = false;
    }

    void Update()
    {
        using var scope = RuntimeHotspotProfiler.Measure("RobotNav.Update");

        if (_isObstacleCooldown) {
            _obstacleCooldownTimer += Time.deltaTime;
            if (_obstacleCooldownTimer >= OBSTACLE_COOLDOWN) {
                _isObstacleCooldown = false;
                _obstacleCooldownTimer = 0f;
            }
        }

        if (_isBackingUp) {
            UpdateBackup();
            return;
        }

        switch (state) {
            case RobotState.Idle:
                UpdateIdle();
                break;
            case RobotState.Exploring:
                UpdateExploring();
                break;
            case RobotState.Detection:
                UpdateDetection();
                break;
            case RobotState.Action:
                UpdateAction();
                break;
        }

        UpdateExploringWatchdog();
    }

    void UpdateIdle() { }

    void UpdateExploringWatchdog()
    {
        if (_isBackingUp || _isObstacleCooldown || _isProximitySlowdown || _proximityPauseTimer > 0f || _predApproach) {
            _watchdogStuckTimer = 0f;
            stuckTimer = 0f;
            return;
        }

        if (state != RobotState.Exploring || agent == null || !agent.enabled || !agent.isOnNavMesh) {
            _watchdogStuckTimer = 0f;
            return;
        }

        if (agent.velocity.magnitude >= WATCHDOG_MIN_VELOCITY) {
            _watchdogStuckTimer = 0f;
            return;
        }

        _watchdogStuckTimer += Time.deltaTime;
        if (_watchdogStuckTimer < WATCHDOG_STUCK_DURATION) {
            return;
        }

        Debug.Log("[Robot] Watchdog: stuck detected, forcing new destination");
        RequestNewDestination();
        _watchdogStuckTimer = 0f;
    }

    void EnterIdle()
    {
        state = RobotState.Idle;
        liquidCurrentlyDetected = false;

        if (agent != null) {
            agent.isStopped = true;
        }
    }

    void StartExploring()
    {
        ConfigureAgent();
        Debug.Log($"[Robot] StartExploring() called. NavMesh agent on navmesh before ensure: {agent != null && agent.isOnNavMesh}");

        if (!TryEnsureAgentOnNavMesh()) {
            Debug.LogWarning("[Robot] NavMeshAgent is not on NavMesh.");
            return;
        }

        state = RobotState.Exploring;
        liquidCurrentlyDetected = false;
        _predApproach = false; _predHold = false;
        _proximityPauseTimer = 0f;
        _isProximitySlowdown = false;
        _proximitySlowdownElapsed = 0f;
        _proximityLostTimer = 0f;
        _activeProximityLiquid = null;
        agent.speed = moveSpeed;
        agent.isStopped = false;
        detectionCooldown = DetectionCooldownDuration;
        stuckTimer = 0f;
        _watchdogStuckTimer = 0f;
        lastPosition = transform.position;
        Debug.Log($"[Robot] Exploring started. isStopped={agent.isStopped}, position={transform.position}");
        if (!TrySetCurrentBoustrophedonWaypoint()) {
            SetRandomDestination();
        }
    }

    void UpdateExploring()
    {
        if (state != RobotState.Exploring) {
            return;
        }

        if (_predApproach) {
            return;   // 예측 기반 접근·재관찰 중: 이동은 PredictionDecisionController 가 정함
        }

        if (!TryEnsureAgentOnNavMesh()) {
            return;
        }

        // Proximity 2단계: 1단계=감속, 2단계=완전 정지
        // 2단계(완전 정지) 진행 중
        if (_proximityPauseTimer > 0f) {
            _proximityPauseTimer -= Time.deltaTime;
            if (_proximityPauseTimer <= 0f) {
                _proximityPauseTimer = 0f;
                ExitProximityFullStop();
            }
            return;
        }

        // 1단계(감속) 및 2단계 전환 체크
        if (!debugDisableAllStops && enableProximityLiquidStop) {
            bool liquidNearby = TryFindLiquidInFront(out GameObject proximityLiquid);
            if (liquidNearby) {
                _proximityLostTimer = 0f;
                if (!_isProximitySlowdown) {
                    EnterProximitySlowdown(proximityLiquid);
                } else {
                    // 감속 중 — 전환 타이머 카운트다운
                    _activeProximityLiquid = proximityLiquid != null ? proximityLiquid : _activeProximityLiquid;
                    _proximitySlowdownElapsed += Time.deltaTime;
                    if (ShouldEnterAdaptiveFullStop(_activeProximityLiquid, out string adaptiveStopReason)) {
                        Debug.Log($"[Robot][AdaptiveStop] reason={adaptiveStopReason}");
                        EnterProximityFullStop(_activeProximityLiquid != null ? _activeProximityLiquid : proximityLiquid);
                        return;
                    }
                }
            } else if (_isProximitySlowdown) {
                _proximityLostTimer += Time.deltaTime;
                if (!ShouldMaintainProximitySlowdown(_proximityLostTimer, proximityLostGraceTime)) {
                    ExitProximitySlowdown();
                }
            }
        }

        if (detectionCooldown > 0f) {
            detectionCooldown -= Time.deltaTime;
        }
        else if (!debugDisableAllStops && enablePhysicalLiquidContactDetection && TryFindLiquidInRange(out GameObject detectedLiquid)) {
            detectionCooldown = DetectionCooldownDuration;
            EnterDetection(detectedLiquid, null, -1f, false, Vector3.zero);
            return;
        }

        if (!_isBackingUp && !_isObstacleCooldown && DetectWall()) {
            BeginObstacleBackup();
            return;
        }

        if (TryEscapeNearbyObstacle()) {
            return;
        }

        if (ShouldAdvanceBoustrophedonWaypointNow()) {
            if (_finishTargetActive) {
                _finishTargetActive = false;
                return;
            }
            if (_resumeCurrentRowAfterEscape) {
                _resumeCurrentRowAfterEscape = false;
                Debug.Log("[Robot] Watchdog escape, resuming current row");
                if (!TrySetCurrentBoustrophedonWaypoint()) {
                    SetRandomDestination();
                }

                return;
            }

            LogBoustrophedonAdvanceReason("remaining_distance");
            if (!TryAdvanceBoustrophedonWaypoint()) {
                SetRandomDestination();
            }

            return;
        }

        stuckTimer += Time.deltaTime;
        if (stuckTimer >= 2f) {
            float moved = Vector3.Distance(transform.position, lastPosition);
            if (moved < 0.05f) {
                RequestNewDestination();
            }

            lastPosition = transform.position;
            stuckTimer = 0f;
        }
    }

    void SetRandomDestination()
    {
        if (coverageTracker != null) {
            Vector3? unvisited = coverageTracker.GetNearestUnvisitedCell(transform.position);
            if (unvisited.HasValue) {
                Vector3 destination = unvisited.Value;
                float distance = Vector3.Distance(transform.position, destination);

                if (distance < MIN_DESTINATION_DISTANCE && _skipCount < MAX_SKIPS) {
                    _skipCount++;
                    Debug.Log($"[Robot] Coverage destination too close, skipping: {destination}");
                    coverageTracker.MarkUnreachable(destination);
                    SetRandomDestination();
                    return;
                }

                if (Vector3.Distance(destination, lastDestination) < 0.5f) {
                    sameDestinationTimer += Time.deltaTime;
                    if (sameDestinationTimer < SameDestinationTimeout) {
                        if (NavMesh.SamplePosition(destination, out NavMeshHit repeatedHit, 2f, NavMesh.AllAreas)) {
                            agent.SetDestination(repeatedHit.position);
                            _skipCount = 0;
                            return;
                        }
                    }

                    Debug.LogWarning($"[Robot] Unreachable cell, skipping: {destination}");
                    coverageTracker.MarkUnreachable(destination);
                    sameDestinationTimer = 0f;
                }
                else {
                    lastDestination = destination;
                    sameDestinationTimer = 0f;
                    if (NavMesh.SamplePosition(destination, out NavMeshHit coverageHit, 2f, NavMesh.AllAreas)) {
                        agent.SetDestination(coverageHit.position);
                        _skipCount = 0;
                        Debug.Log($"[Robot] Coverage destination set: {coverageHit.position}");
                        return;
                    }

                    coverageTracker.MarkUnreachable(destination);
                }
            }
        }

        if (_skipCount >= MAX_SKIPS && TrySetRandomFarDestination()) {
            _skipCount = 0;
            return;
        }

        _skipCount = 0;

        if (TrySetRandomRoomDestination()) {
            return;
        }

        SetFallbackDestination();
    }

    bool TrySetCurrentBoustrophedonWaypoint()
    {
        return TrySetBoustrophedonWaypoint(advanceRow: false);
    }

    bool TryAdvanceBoustrophedonWaypoint()
    {
        return TrySetBoustrophedonWaypoint(advanceRow: true);
    }

    bool ShouldAdvanceBoustrophedonWaypointNow()
    {
        float reachedDistance = GetBoustrophedonReachedDistance();
        if (agent == null || agent.pathPending || agent.remainingDistance >= reachedDistance) {
            return false;
        }

        // 탈출·갇힘 복구 목적지에 도착: 행 웨이포인트와 거리가 멀어도 원래 행 계획으로 돌아가야 함
        // (예전에는 여기서 false 가 되어 도착한 자리에 계속 서 있었음 → 12x12 등에서 갇힘의 주원인)
        if (_resumeCurrentRowAfterEscape) {
            return true;
        }

        if (!_useBoustrophedon || _boustrophedonNav == null || _boustrophedonNav.IsPlanComplete) {
            return true;
        }

        Vector3 currentWaypoint = _boustrophedonNav.GetCurrentWaypoint();
        float worldDistanceToWaypoint = Vector3.Distance(transform.position, currentWaypoint);
        if (worldDistanceToWaypoint > reachedDistance) {
            if (verboseLog) {
                float resumeElapsed = Time.time - _lastProximityResumeTime;
                bool justResumedFromProximity = resumeElapsed >= 0f && resumeElapsed < 1f;
                Debug.Log(
                    $"[BoustroDebug] blocked false advance pos={transform.position} " +
                    $"remaining={agent.remainingDistance:F3} threshold={reachedDistance:F3} " +
                    $"distToCurrentWp={worldDistanceToWaypoint:F3} currentWp={currentWaypoint} " +
                    $"afterProximityResume={justResumedFromProximity} resumeElapsed={resumeElapsed:F3}s");
            }

            return false;
        }

        return true;
    }

    float GetBoustrophedonReachedDistance()
    {
        return _coveragePattern == RobotCoveragePattern.WallZigzag
            ? WALL_ZIGZAG_REACHED_DISTANCE
            : waypointReachedDistance;
    }

    void LogBoustrophedonAdvanceReason(string reason)
    {
        if (!verboseLog || agent == null || _boustrophedonNav == null) {
            return;
        }

        Vector3 currentWaypoint = _boustrophedonNav.GetCurrentWaypoint();
        float worldDistanceToWaypoint = Vector3.Distance(transform.position, currentWaypoint);
        float resumeElapsed = Time.time - _lastProximityResumeTime;
        bool justResumedFromProximity = resumeElapsed >= 0f && resumeElapsed < 1f;
        Debug.Log(
            $"[BoustroDebug] advance reason={reason} pos={transform.position} " +
            $"remaining={agent.remainingDistance:F3} threshold={waypointReachedDistance:F3} " +
            $"distToCurrentWp={worldDistanceToWaypoint:F3} currentWp={currentWaypoint} " +
            $"afterProximityResume={justResumedFromProximity} resumeElapsed={resumeElapsed:F3}s");
    }

    void LogProximityResumeWaypointState()
    {
        if (!verboseLog || agent == null || _boustrophedonNav == null) {
            return;
        }

        Vector3 currentWaypoint = _boustrophedonNav.GetCurrentWaypoint();
        float worldDistanceToWaypoint = Vector3.Distance(transform.position, currentWaypoint);
        Debug.Log(
            $"[BoustroDebug] proximity resume pos={transform.position} currentWp={currentWaypoint} " +
            $"distToCurrentWp={worldDistanceToWaypoint:F3} remaining={agent.remainingDistance:F3} " +
            $"threshold={waypointReachedDistance:F3}");
    }

    bool TrySetBoustrophedonWaypoint(bool advanceRow)
    {
        if (!_useBoustrophedon) {
            return false;
        }

        InitializeBoustrophedonNavigation(resetPlan: false);
        if (_boustrophedonNav == null) {
            return false;
        }

        if (_boustrophedonNav.IsPlanComplete) {
            HandleBoustrophedonComplete();
            return true;
        }

        Vector3 destination = advanceRow
            ? _boustrophedonNav.AdvanceAndGetWaypoint()
            : _boustrophedonNav.GetCurrentWaypoint();
        if (_boustrophedonNav.IsPlanComplete) {
            HandleBoustrophedonComplete();
            return true;
        }

        agent.stoppingDistance = GetBoustrophedonReachedDistance();
        agent.SetDestination(destination);
        lastDestination = destination;
        sameDestinationTimer = 0f;
        _skipCount = 0;
        string mode = advanceRow ? "advanced" : "current";
        if (verboseLog) Debug.Log($"[Robot] Boustrophedon {mode} waypoint set: {destination}");
        return true;
    }

    void SkipBoustrophedonCurrentRow()
    {
        if (!_useBoustrophedon || _boustrophedonNav == null || _boustrophedonNav.IsPlanComplete) {
            return;
        }

        _boustrophedonNav.SkipCurrentRow();
    }

    void HandleBoustrophedonComplete()
    {
        if (_boustrophedonCompleteReported) {
            return;
        }

        _boustrophedonCompleteReported = true;
        Debug.Log("[Robot] Boustrophedon complete. Coverage done.");

        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.isStopped = true;
            agent.ResetPath();
        }

        state = RobotState.Idle;
        float coveragePercent = coverageTracker != null ? coverageTracker.GetCoveragePercent() : 100f;
        ExplorationCompleted?.Invoke(coveragePercent);
    }

    bool TrySetRandomFarDestination()
    {
        float halfX = roomSize.x * 0.5f;
        float halfZ = roomSize.y * 0.5f;

        for (int i = 0; i < 50; i++) {
            Vector3 candidate = new Vector3(
                roomCenter.x + Random.Range(-halfX, halfX),
                transform.position.y,
                roomCenter.z + Random.Range(-halfZ, halfZ));

            if (Vector3.Distance(transform.position, candidate) < RANDOM_FAR_DESTINATION_DISTANCE) {
                continue;
            }

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, RANDOM_FAR_SAMPLE_RADIUS, NavMesh.AllAreas)) {
                continue;
            }

            if (Vector3.Distance(transform.position, hit.position) < RANDOM_FAR_DESTINATION_DISTANCE) {
                continue;
            }

            agent.SetDestination(hit.position);
            lastDestination = hit.position;
            sameDestinationTimer = 0f;
            Debug.Log($"[Robot] Random far destination set: {hit.position}");
            return true;
        }

        return false;
    }

    bool TrySetRandomRoomDestination()
    {
        float halfX = roomSize.x * 0.5f;
        float halfZ = roomSize.y * 0.5f;

        for (int i = 0; i < 50; i++) {
            Vector3 candidate = new Vector3(
                roomCenter.x + Random.Range(-halfX, halfX),
                transform.position.y,
                roomCenter.z + Random.Range(-halfZ, halfZ));

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 3f, NavMesh.AllAreas)) {
                continue;
            }

            agent.SetDestination(hit.position);
            lastDestination = hit.position;
            sameDestinationTimer = 0f;
            Debug.Log($"[Robot] Random destination set: {hit.position}");
            return true;
        }

        return false;
    }

    void SetFallbackDestination()
    {
        Vector3 nearby = transform.position + new Vector3(
            Random.Range(-2f, 2f),
            0f,
            Random.Range(-2f, 2f));
        agent.SetDestination(nearby);
        lastDestination = nearby;
        sameDestinationTimer = 0f;
        Debug.LogWarning("[Robot] SetRandomDestination failed. Using fallback destination.");
    }

    bool DetectWall()
    {
        float[] heights = { 0.03f, 0.06f };
        Vector3[] directions = {
            transform.forward,
            Quaternion.Euler(0f, 30f, 0f) * transform.forward,
            Quaternion.Euler(0f, -30f, 0f) * transform.forward,
            Quaternion.Euler(0f, 60f, 0f) * transform.forward,
            Quaternion.Euler(0f, -60f, 0f) * transform.forward
        };
        float[] rayDistances = {
            frontRayLength,
            frontRayLength,
            frontRayLength,
            0.35f,
            0.35f
        };

        foreach (float height in heights) {
            Vector3 origin = transform.position + Vector3.up * height;
            for (int i = 0; i < directions.Length; i++) {
                Vector3 direction = directions[i];
                float rayDistance = rayDistances[i];
                Debug.DrawRay(origin, direction * rayDistance, Color.red, 0.05f);
                if (Physics.Raycast(origin, direction, out RaycastHit hit, rayDistance)) {
                    if (!IsBlockingObstacleCollider(hit.collider)) {
                        continue;
                    }

                    LogWallHit(hit.collider, hit.distance);
                    return true;
                }
            }
        }

        return false;
    }

    bool TryEscapeNearbyObstacle()
    {
        if (!Physics.CheckSphere(transform.position, 0.3f)) {
            return false;
        }

        Collider[] nearbyObjects = Physics.OverlapSphere(transform.position, 0.3f);

        foreach (Collider col in nearbyObjects) {
            if (!IsBlockingObstacleCollider(col)) {
                continue;
            }

            LogObstacleHit(col);
            if (_useBoustrophedon && _boustrophedonNav != null) {
                BeginObstacleBackup();
                return true;
            }

            Vector3 escapeDirection = transform.position - col.transform.position;
            escapeDirection.y = 0f;
            if (escapeDirection.sqrMagnitude < 0.0001f) {
                escapeDirection = -transform.forward;
            }

            Vector3 escapePosition = transform.position + escapeDirection.normalized * 2f;
            if (NavMesh.SamplePosition(escapePosition, out NavMeshHit navHit, 3f, NavMesh.AllAreas)) {
                agent.SetDestination(navHit.position);
            }
            else {
                SetRandomDestination();
            }

            return true;
        }

        return false;
    }

    public void ContinueAfterLiquidDetection()
    {
        if (!IsWaitingForDetectionContinue) {
            return;
        }

        if (_resumeAfterLiquidDetectionRoutine != null) {
            StopCoroutine(_resumeAfterLiquidDetectionRoutine);
            _resumeAfterLiquidDetectionRoutine = null;
        }

        _isResumePending = false;
        liquidCurrentlyDetected = false;
        _currentDetectedLiquid = null;
        detectionCooldown = DetectionCooldownDuration;
        Debug.Log("[Robot] Continuing exploration after UI confirmation.");
        StartExploring();
    }

    bool EnterDetection(GameObject liquid, string sourceLabel, float confidence, bool hasWorldPosition, Vector3 detectionWorldPosition, bool markAsHandled = true)
    {
        if (state == RobotState.Detection || state == RobotState.Action) {
            return false;
        }

        if (liquid == null) {
            return false;
        }

        // proximity 감지는 영구 등록 안 함 (지나칠 때마다 재감지 가능)
        if (markAsHandled && IsLiquidAlreadyHandled(liquid)) {
            return false;
        }

        if (markAsHandled) {
            MarkLiquidHandled(liquid);
        }
        _currentDetectedLiquid = liquid;
        state = RobotState.Detection;
        liquidCurrentlyDetected = true;
        _stateTimer = 0.5f;
        PublishLiquidDetection(liquid, sourceLabel, confidence, hasWorldPosition, detectionWorldPosition);

        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.isStopped = true;
            agent.ResetPath();
        }

        Debug.Log("[Robot] " + LastLiquidDetectionSummary + " Stopping.");
        if (autoResumeAfterLiquidDetection) {
            StartResumeAfterLiquidDetectionTimer();
        }

        return true;
    }

    void UpdateDetection()
    {
        if (state != RobotState.Detection) {
            return;
        }

        _stateTimer -= Time.deltaTime;
        if (_stateTimer <= 0f) {
            EnterAction();
        }
    }

    void EnterAction()
    {
        state = RobotState.Action;
        _stateTimer = actionPauseDuration;

        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.isStopped = true;
        }

        Debug.Log("[Robot] Action state: pausing.");
    }

    void UpdateAction()
    {
        if (state != RobotState.Action) {
            return;
        }

        _stateTimer -= Time.deltaTime;
        if (_stateTimer <= 0f) {
            if (!autoResumeAfterLiquidDetection) {
                return;
            }

            if (_isResumePending) {
                return;
            }

            Debug.Log("[Robot] Resuming exploration.");
            StartExploring();
        }
    }

    void RequestNewDestination()
    {
        if (TrySetWatchdogEscapeDestination()) {
            return;
        }

        SetRandomDestination();
    }

    bool TrySetWatchdogEscapeDestination()
    {
        if (!TryEnsureAgentOnNavMesh()) {
            return false;
        }

        for (int i = 0; i < 16; i++) {
            float angle = i * 22.5f + Random.Range(-8f, 8f);
            float distance = Random.Range(0.6f, WATCHDOG_ESCAPE_SAMPLE_RADIUS);
            Vector3 offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
            Vector3 candidate = transform.position + offset;

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, WATCHDOG_ESCAPE_SAMPLE_RADIUS, NavMesh.AllAreas)) {
                continue;
            }

            if (Vector3.Distance(transform.position, hit.position) < 0.25f) {
                continue;
            }

            agent.isStopped = false;
            agent.SetDestination(hit.position);
            lastDestination = hit.position;
            sameDestinationTimer = 0f;
            _resumeCurrentRowAfterEscape = true;
            Debug.Log($"[Robot] Watchdog escape destination set: {hit.position}");
            return true;
        }

        return false;
    }

    // ── 반복 테스트 갇힘 복구: 0.3m 후진 → 지정 위치(아직 안 간 가장 가까운 칸)로 경로 재계획 ──
    float _backupDurationOverride;
    bool _recoveryPending;
    Vector3? _recoveryTarget;

    /// <summary>갇힘 복구 시작. 감지 정지 중이면 false</summary>
    public bool BeginStuckRecovery(Vector3? target, float backupDistance = 0.3f)
    {
        if (liquidCurrentlyDetected || !TryEnsureAgentOnNavMesh()) return false;
        _proximityPauseTimer = 0f; _isProximitySlowdown = false;
        agent.isStopped = true;
        agent.ResetPath();
        state = RobotState.Exploring;
        _isBackingUp = true;
        _shouldSkipRowAfterBackup = false;
        _isObstacleCooldown = false;
        _backupTimer = 0f;
        _backupDurationOverride = backupDistance / Mathf.Max(0.05f, backupSpeed) + 0.15f;
        _recoveryPending = true; _recoveryTarget = target; _finishTargetActive = false;
        stuckTimer = 0f; _watchdogStuckTimer = 0f;
        Debug.Log($"[Robot] 갇힘 복구: {backupDistance:F1}m 후진 → {(target.HasValue ? target.Value.ToString("F2") : "임의 탈출")}");
        return true;
    }

    void BeginObstacleBackup()
    {
        if (_isBackingUp) {
            return;
        }

        if (_isObstacleCooldown) {
            return;
        }

        if (!TryEnsureAgentOnNavMesh()) {
            return;
        }

        agent.isStopped = true;
        agent.ResetPath();
        _isBackingUp = true;
        _shouldSkipRowAfterBackup = true;
        _backupTimer = 0f;
        stuckTimer = 0f;
        if (verboseLog) Debug.Log("[Robot] Obstacle detected. Backing up before choosing a new destination.");
    }

    void UpdateBackup()
    {
        _backupTimer += Time.deltaTime;

        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.isStopped = false;
            Vector3 targetVel = -transform.forward * backupSpeed;
            agent.velocity = Vector3.MoveTowards(
                agent.velocity,
                targetVel,
                2.0f * Time.deltaTime);
        }

        if (_backupTimer < (_backupDurationOverride > 0f ? _backupDurationOverride : BACKUP_DURATION)) {
            return;
        }

        _isBackingUp = false;
        _backupTimer = 0f;
        _backupDurationOverride = 0f;

        if (!TryEnsureAgentOnNavMesh()) {
            return;
        }

        if (_recoveryPending) {
            _recoveryPending = false;
            agent.velocity = Vector3.zero;
            agent.isStopped = false;
            state = RobotState.Exploring;
            lastPosition = transform.position;
            bool ok = false;
            if (_recoveryTarget.HasValue) {
                var path = new NavMeshPath();
                if (agent.CalculatePath(_recoveryTarget.Value, path) && path.status == NavMeshPathStatus.PathComplete) {
                    agent.SetPath(path); lastDestination = _recoveryTarget.Value; sameDestinationTimer = 0f; ok = true;
                }
            }
            if (!ok && !TrySetWatchdogEscapeDestination()) SetRandomDestination();
            _resumeCurrentRowAfterEscape = true;   // 도착하면 원래 행 계획으로 복귀(계획이 끝났으면 임의 목적지)
            return;
        }

        agent.velocity = Vector3.zero;
        agent.isStopped = false;
        state = RobotState.Exploring;
        lastPosition = transform.position;

        if (_shouldSkipRowAfterBackup) {
            if (_boustrophedonNav != null) {
                _boustrophedonNav.SkipCurrentRow();
            }

            _shouldSkipRowAfterBackup = false;
        }

        _isObstacleCooldown = true;
        _obstacleCooldownTimer = 0f;
        if (_finishTargetActive && NavMesh.SamplePosition(_finishTarget, out NavMeshHit fh, 0.5f, NavMesh.AllAreas)) {
            agent.SetDestination(fh.position);
            return;
        }
        bool set = TrySetCurrentBoustrophedonWaypoint();
        if (!set) {
            SetRandomDestination();
        }
    }

    void StartResumeAfterLiquidDetectionTimer()
    {
        if (_isResumePending) {
            return;
        }

        if (_resumeAfterLiquidDetectionRoutine != null) {
            StopCoroutine(_resumeAfterLiquidDetectionRoutine);
        }

        _isResumePending = true;
        _resumeAfterLiquidDetectionRoutine = StartCoroutine(ResumeAfterLiquidDetection());
    }

    IEnumerator ResumeAfterLiquidDetection()
    {
        try {
            yield return new WaitForSeconds(Mathf.Max(0f, autoResumeAfterLiquidDetectionDelay));

            bool agentStillPaused = agent != null && agent.enabled && agent.isOnNavMesh && agent.isStopped;
            if (state == RobotState.Detection || state == RobotState.Action || agentStillPaused) {
                Debug.Log("[Robot] Forcing resume after liquid detection.");
                StartExploring();
            }
        }
        finally {
            _isResumePending = false;
            _resumeAfterLiquidDetectionRoutine = null;
        }
    }

    void EnterProximitySlowdown(GameObject proximityLiquid)
    {
        if (!enableAdaptiveProximityStop) {
            EnterProximityFullStop(proximityLiquid);
            return;
        }

        _isProximitySlowdown = true;
        _proximitySlowdownElapsed = 0f;
        _proximityLostTimer = 0f;
        _activeProximityLiquid = proximityLiquid;
        _adaptiveAlignedHitCount = 0;
        _lastAdaptiveResultRealtime = ResolveAdaptiveDetector()?.LastCompletedRealtime ?? -999f;
        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.speed = Mathf.Max(0.01f, moveSpeed * proximitySlowdownFactor);
            agent.isStopped = false;
        }

        SimulationManager simulationManager = ResolveAdaptiveSimulationManager();
        if (simulationManager != null) {
            simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
        }

        Debug.Log($"[Robot][AdaptiveStop] approach started liquid={(proximityLiquid != null ? proximityLiquid.name : "unknown")} " +
                  $"speed={(agent != null ? agent.speed : 0f):F2} fallback={proximityStopDistance:F2}m");
        Debug.Log($"[Robot] Proximity 1단계(감속): {moveSpeed:F2} → {moveSpeed * proximitySlowdownFactor:F2}, {proximitySlowdownBeforePause:F1}초 후 정지");
        LogProximitySnapshot("slowdown_enter", proximityLiquid);
    }

    void EnterProximityFullStop(GameObject proximityLiquid)
    {
        _isProximitySlowdown = false;
        _proximitySlowdownElapsed = 0f;
        _proximityLostTimer = 0f;
        _adaptiveAlignedHitCount = 0;
        _proximityPauseTimer = actionPauseDuration;
        _activeProximityLiquid = proximityLiquid;
        MarkLiquidProximityStopped(proximityLiquid);
        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.speed = moveSpeed;
            agent.isStopped = true;
            agent.ResetPath();
        }

        // 정지 후 ONNX 재분석 (카메라가 안정된 상태에서 재촬영)
        if (_proximityAnalysisRoutine != null) StopCoroutine(_proximityAnalysisRoutine);
        if (forceRobotViewAnalysisOnProximityPause) {
            _proximityAnalysisRoutine = StartCoroutine(ForceRobotViewAnalysisAfterProximityPause(proximityLiquid));
        }

        Debug.Log($"[Robot] Proximity 2단계(완전 정지): {actionPauseDuration:F1}s");
        LogProximitySnapshot("fullstop_enter", proximityLiquid);
        ProximityFullStopStarted?.Invoke(proximityLiquid);
    }

    void ExitProximityFullStop()
    {
        GameObject endedLiquid = _activeProximityLiquid;
        ResetProximityStableCandidate();
        _activeProximityLiquid = null;
        _proximityLostTimer = 0f;
        ProximityFullStopEnded?.Invoke(endedLiquid);
        if (state != RobotState.Exploring) return;
        detectionCooldown = DetectionCooldownDuration;
        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.isStopped = false;
            agent.speed = moveSpeed;
        }
        _lastProximityResumeTime = Time.time;
        LogProximityResumeWaypointState();
        if (!TrySetCurrentBoustrophedonWaypoint()) SetRandomDestination();
        Debug.Log("[Robot] Proximity 2단계 종료: 정상 주행 복귀");
    }

    void ExitProximitySlowdown()
    {
        _isProximitySlowdown = false;
        _proximitySlowdownElapsed = 0f;
        _proximityLostTimer = 0f;
        _activeProximityLiquid = null;
        _adaptiveAlignedHitCount = 0;
        _lastAdaptiveResultRealtime = -999f;
        ResetProximityStableCandidate();
        if (state != RobotState.Exploring) return;
        detectionCooldown = DetectionCooldownDuration;
        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.speed = moveSpeed;
        }
        Debug.Log("[Robot] Proximity 1단계 취소: 액체 범위 이탈, 속도 복귀");
    }

    // 하위호환용 — 외부에서 직접 호출될 경우 대비
    void EnterProximityPause(GameObject proximityLiquid) => EnterProximityFullStop(proximityLiquid);

    IEnumerator ForceRobotViewAnalysisAfterProximityPause(GameObject proximityLiquid)
    {
        if (proximityAnalysisDelay > 0f) {
            yield return new WaitForSeconds(proximityAnalysisDelay);
        }

        SimulationManager simulationManager = FindAnyObjectByType<SimulationManager>();
        string liquidName = proximityLiquid != null ? proximityLiquid.name : "unknown";
        int passes = Mathf.Max(1, proximityAnalysisPasses);

        try {
            for (int pass = 0; pass < passes; pass++) {
                yield return new WaitForEndOfFrame();

                if (_proximityPauseTimer <= 0f || state != RobotState.Exploring) {
                    yield break;
                }

                if (simulationManager != null) {
                    simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
                    simulationManager.RefreshRobotViewAnalysisNow();
                    Debug.Log($"[Robot] Proximity full-stop analysis {pass + 1}/{passes} for {liquidName}.");
                }

                if (pass < passes - 1 && proximityAnalysisInterval > 0f) {
                    yield return new WaitForSeconds(proximityAnalysisInterval);
                }
            }
        }
        finally {
            _proximityAnalysisRoutine = null;
        }
    }

    // 하위호환용 — ExitProximityFullStop 으로 위임
    void ResumeAfterProximityPause() => ExitProximityFullStop();

    static bool ShouldMaintainProximitySlowdown(float lostTimer, float lostGraceTime)
    {
        return lostTimer < Mathf.Max(0f, lostGraceTime);
    }

    bool ShouldEnterAdaptiveFullStop(GameObject liquid, out string reason)
    {
        reason = string.Empty;
        if (liquid == null) {
            return false;
        }

        Vector3 toLiquid = ResolveLiquidWorldPosition(liquid) - transform.position;
        float horizontalDistance = new Vector2(toLiquid.x, toLiquid.z).magnitude;
        if (!enableAdaptiveProximityStop) {
            reason = "adaptive_disabled";
            return true;
        }

        Camera cam = _proximityCameraController != null ? _proximityCameraController.CaptureCamera : null;
        Rect projectedBounds = Rect.zero;
        bool hasProjectedBounds = cam != null
            && TryGetLiquidRendererBounds(liquid, out Bounds liquidBounds)
            && TryProjectBoundsToViewportRect(cam, liquidBounds, out projectedBounds);

        RobotViewSegmentationSentisDetector detector = ResolveAdaptiveDetector();
        RobotViewSegmentationResult result = detector != null ? detector.LatestResult : null;
        float completedRealtime = detector != null ? detector.LastCompletedRealtime : -999f;
        bool isNewResult = completedRealtime > _lastAdaptiveResultRealtime + 0.0001f;
        bool isRecentResult = completedRealtime >= 0f
            && Time.realtimeSinceStartup - completedRealtime <= adaptiveResultMaxAge;
        bool hasFreshResult = isNewResult && isRecentResult && hasProjectedBounds;
        bool framingReady = hasProjectedBounds
            && projectedBounds.width * projectedBounds.height >= adaptiveTargetMinProjectedArea
            && Mathf.Abs(projectedBounds.center.x - 0.5f) <= proximityViewportThreshold
            && projectedBounds.center.y >= proximityMinViewportY
            && projectedBounds.center.y <= proximityMaxViewportY
            && projectedBounds.xMin >= 0.02f
            && projectedBounds.xMax <= 0.98f;

        var observation = new AdaptiveProximityStopObservation(
            horizontalDistance,
            proximityStopDistance,
            hasFreshResult,
            result != null && result.isDetected,
            result != null ? result.normalizedBounds : Rect.zero,
            projectedBounds,
            adaptiveMinBoundsIou,
            adaptiveMaxCenterDistance,
            framingReady);
        AdaptiveProximityStopDecision decision = AdaptiveProximityStopPolicy.Evaluate(observation);

        if (isNewResult) {
            _lastAdaptiveResultRealtime = completedRealtime;
            _adaptiveAlignedHitCount = decision == AdaptiveProximityStopDecision.StopOnAlignedOnnx
                ? _adaptiveAlignedHitCount + 1
                : 0;
        }

        if (decision == AdaptiveProximityStopDecision.StopOnFallbackDistance) {
            reason = $"fallback_{proximityStopDistance:F2}m distance={horizontalDistance:F2}";
            return true;
        }

        if (decision == AdaptiveProximityStopDecision.StopOnFramingOpportunity) {
            reason = $"framing_ready_hold area={projectedBounds.width * projectedBounds.height:F4} " +
                     $"view=({projectedBounds.center.x:F3},{projectedBounds.center.y:F3}) distance={horizontalDistance:F2}";
            return false;
        }

        if (decision == AdaptiveProximityStopDecision.StopOnAlignedOnnx
            && _adaptiveAlignedHitCount >= adaptiveRequiredAlignedHits) {
            if (_proximitySlowdownElapsed < proximitySlowdownBeforePause) {
                reason = $"aligned_wait_slowdown elapsed={_proximitySlowdownElapsed:F2}/{proximitySlowdownBeforePause:F2}s " +
                         $"distance={horizontalDistance:F2}";
                return false;
            }

            float centerError = Vector2.Distance(result.normalizedBounds.center, projectedBounds.center);
            reason = $"onnx_aligned hits={_adaptiveAlignedHitCount} centerError={centerError:F3} " +
                     $"confidence={result.confidence:F3} distance={horizontalDistance:F2}";
            return true;
        }

        return false;
    }

    SimulationManager ResolveAdaptiveSimulationManager()
    {
        if (_adaptiveSimulationManager == null) {
            _adaptiveSimulationManager = FindAnyObjectByType<SimulationManager>();
        }

        return _adaptiveSimulationManager;
    }

    RobotViewSegmentationSentisDetector ResolveAdaptiveDetector()
    {
        SimulationManager simulationManager = ResolveAdaptiveSimulationManager();
        return simulationManager != null ? simulationManager.robotViewSegmentationDetector : null;
    }

    bool TryFindLiquidInFront(out GameObject liquid)
    {
        liquid = null;
        if (_liquidObjects == null || _liquidObjects.Length == 0) CacheLiquidObjects();

        bool doLog = (_proximityDebugLogTimer <= 0f);
        if (doLog) _proximityDebugLogTimer = 1f;
        else        _proximityDebugLogTimer -= Time.deltaTime;

        if (_liquidObjects == null || _liquidObjects.Length == 0) {
            if (doLog) Debug.Log("[ProxDebug] _liquidObjects 없음 — CacheLiquidObjects 미탐색");
            return false;
        }

        Camera cam = _proximityCameraController != null ? _proximityCameraController.CaptureCamera : null;
        if (doLog)
            Debug.Log($"[ProxDebug] enableProximityLiquidStop={enableProximityLiquidStop} | 액체 총={_liquidObjects.Length} handled={_handledLiquids.Count} | cam={(cam != null ? cam.name : "NULL(fallback)")} | state={state} | cooldown={detectionCooldown:F2}");

        if (cam != null) {
            return TryFindLiquidInCameraView(cam, out liquid, doLog);
        }
        if (doLog) Debug.Log("[ProxDebug] cam 없음 → fallback 사용");
        return TryFindLiquidInFrontFallback(out liquid);
    }

    bool TryFindLiquidInCameraView(Camera cam, out GameObject liquid, bool doLog = false)
    {
        liquid = null;
        float bestScore = float.NegativeInfinity;
        Vector3 camPos = cam.transform.position;
        int candidateCount = 0;

        foreach (GameObject obj in _liquidObjects) {
            if (obj == null) continue;
            string objName = obj.name;

            if (_handledLiquids.Contains(obj) || _proximityStoppedLiquids.Contains(obj)) {
                // 이미 처리된 액체 — 과도한 로그 방지를 위해 생략
                continue;
            }
            float projectedArea = 1f;
            Vector3 liquidPos   = ResolveLiquidWorldPosition(obj);
            Vector2 projectedCenter = Vector2.zero;
            bool hasProjectedCenter = false;
            if (proximityRequireProjectedBounds) {
                if (!TryGetLiquidRendererBounds(obj, out Bounds bounds)) {
                    if (doLog) Debug.Log($"[ProxDebug] {objName}: Renderer bounds 없음 → skip");
                    continue;
                }
                liquidPos = bounds.center;
                if (!TryProjectBoundsToViewportRect(cam, bounds, out Rect viewportRect)) {
                    if (doLog) Debug.Log($"[ProxDebug] {objName}: ProjectBoundsToViewport 실패(카메라 뒤?) → skip");
                    continue;
                }
                projectedArea = Mathf.Max(0f, viewportRect.width) * Mathf.Max(0f, viewportRect.height);
                if (projectedArea < proximityMinProjectedArea) {
                    if (doLog) Debug.Log($"[ProxDebug] {objName}: projectedArea={projectedArea:F4} < min={proximityMinProjectedArea:F4} → skip");
                    continue;
                }
                projectedCenter = viewportRect.center;
                hasProjectedCenter = true;
            }
            Vector3 viewportPos = cam.WorldToViewportPoint(liquidPos);

            // 카메라 뒤, 너무 가깝거나 너무 먼 오브젝트 제외
            if (viewportPos.z <= proximityMinCameraDistance) {
                if (doLog) Debug.Log($"[ProxDebug] {objName}: z={viewportPos.z:F2} <= minDist={proximityMinCameraDistance:F2} → skip");
                continue;
            }
            if (viewportPos.z > proximityMaxCameraDistance) {
                if (doLog) Debug.Log($"[ProxDebug] {objName}: z={viewportPos.z:F2} > maxDist={proximityMaxCameraDistance:F2} → skip");
                continue;
            }

            // 28° 하향 카메라에서 바닥 오브젝트는 항상 뷰포트 하단(Y<0.5)에 나타나므로
            // 2D 거리 대신 X축 중앙 정렬만 체크 + Y 범위 체크
            float viewportX = hasProjectedCenter ? projectedCenter.x : viewportPos.x;
            float viewportY = hasProjectedCenter ? projectedCenter.y : viewportPos.y;
            float xDeviation = Mathf.Abs(viewportX - 0.5f);
            Vector3 toLiquid = liquidPos - transform.position;
            Vector3 toLiquidHoriz = new Vector3(toLiquid.x, 0f, toLiquid.z);
            float horizontalDistance = toLiquidHoriz.magnitude;
            float candidateDistance = enableAdaptiveProximityStop
                ? Mathf.Max(proximityStopDistance, adaptiveApproachDistance)
                : proximityStopDistance;
            if (horizontalDistance > candidateDistance) {
                if (doLog) Debug.Log($"[ProxDebug] {objName}: worldDist={horizontalDistance:F2} > candidateDist={candidateDistance:F2} -> skip");
                continue;
            }

            if (toLiquidHoriz.sqrMagnitude > 0.0001f) {
                float forwardAngle = Vector3.Angle(
                    new Vector3(transform.forward.x, 0f, transform.forward.z),
                    toLiquidHoriz.normalized);
                if (forwardAngle > proximityStopAngle) {
                    if (doLog) Debug.Log($"[ProxDebug] {objName}: forwardAngle={forwardAngle:F1} > stopAngle={proximityStopAngle:F1} -> skip");
                    continue;
                }
            }
            float candidateViewportThreshold = enableAdaptiveProximityStop
                ? Mathf.Max(proximityViewportThreshold, adaptiveApproachViewportThreshold)
                : proximityViewportThreshold;
            if (xDeviation > candidateViewportThreshold) {
                if (doLog) Debug.Log($"[ProxDebug] {objName}: xDeviation={xDeviation:F3} > threshold={proximityViewportThreshold:F3} (viewportX={viewportX:F3}) → skip");
                continue;
            }
            if (viewportY > proximityMaxViewportY) {
                if (doLog) Debug.Log($"[ProxDebug] {objName}: viewportY={viewportY:F3} > max={proximityMaxViewportY:F3} → skip(ROI 크롭 초과)");
                continue;
            }
            if (viewportY < proximityMinViewportY) {
                if (doLog) Debug.Log($"[ProxDebug] {objName}: viewportY={viewportY:F3} < min={proximityMinViewportY:F3} → skip(너무 가까움)");
                continue;
            }

            // 오클루전 체크: 카메라 → 액체 경로에 장애물(벽/가구)이 있으면 제외
            // (WorldToViewportPoint는 가림 여부를 판단하지 않으므로 필수)
            if (IsOccludedFromCamera(camPos, liquidPos, obj)) {
                if (doLog) Debug.Log($"[ProxDebug] {objName}: 오클루전 → skip");
                continue;
            }

            float distance01 = Mathf.InverseLerp(proximityMinCameraDistance, proximityMaxCameraDistance, viewportPos.z);
            float score = projectedArea * 4f - xDeviation - distance01 * 0.25f;
            if (doLog) Debug.Log($"[ProxDebug] {objName}: PASS ✓ area={projectedArea:F4} xDev={xDeviation:F3} z={viewportPos.z:F2} viewY={viewportY:F3} score={score:F3}");
            candidateCount++;
            if (score > bestScore) {
                bestScore = score;
                liquid    = obj;
            }
        }

        if (doLog && candidateCount == 0 && liquid == null)
            Debug.Log("[ProxDebug] 카메라 뷰에서 통과한 액체 없음");

        return ConfirmStableProximityCandidate(ref liquid, doLog);
    }

    void LogProximitySnapshot(string stage, GameObject liquid)
    {
        if (liquid == null) {
            Debug.Log($"[ProxSnapshot] stage={stage} liquid=null");
            return;
        }

        Camera cam = _proximityCameraController != null ? _proximityCameraController.CaptureCamera : null;
        Vector3 resolvedLiquidPosition = ResolveLiquidWorldPosition(liquid);
        Vector3 samplePosition = resolvedLiquidPosition;
        float cameraDistance = -1f;
        float viewportX = -1f;
        float viewportY = -1f;
        float xDeviation = -1f;
        float projectedArea = -1f;

        if (cam != null) {
            if (TryGetLiquidRendererBounds(liquid, out Bounds bounds)) {
                samplePosition = bounds.center;
                if (TryProjectBoundsToViewportRect(cam, bounds, out Rect viewportRect)) {
                    projectedArea = Mathf.Max(0f, viewportRect.width) * Mathf.Max(0f, viewportRect.height);
                    viewportX = viewportRect.center.x;
                    viewportY = viewportRect.center.y;
                    xDeviation = Mathf.Abs(viewportX - 0.5f);
                }
            }

            Vector3 viewportPos = cam.WorldToViewportPoint(samplePosition);
            cameraDistance = viewportPos.z;
            if (viewportX < 0f || viewportY < 0f) {
                viewportX = viewportPos.x;
                viewportY = viewportPos.y;
                xDeviation = Mathf.Abs(viewportX - 0.5f);
            }
        }

        float worldDistance = Vector3.Distance(transform.position, resolvedLiquidPosition);
        Debug.Log(
            $"[ProxSnapshot] stage={stage} liquid={liquid.name} worldDist={worldDistance:F2} camDist={cameraDistance:F2} " +
            $"view=({viewportX:F3},{viewportY:F3}) xDev={xDeviation:F3} area={projectedArea:F4} " +
            $"thresholds[maxCam={proximityMaxCameraDistance:F2}, xDev={proximityViewportThreshold:F2}, " +
            $"minArea={proximityMinProjectedArea:F4}, yRange={proximityMinViewportY:F2}-{proximityMaxViewportY:F2}]");
    }

    bool ConfirmStableProximityCandidate(ref GameObject liquid, bool doLog = false)
    {
        if (liquid == null) {
            if (doLog && _proximityStableCandidate != null)
                Debug.Log($"[ProxDebug] StableCandidate: 후보 없음 → 안정 후보 초기화 (was={_proximityStableCandidate.name})");
            ResetProximityStableCandidate();
            return false;
        }

        if (proximityRequiredStableTime <= 0f) {
            if (doLog) Debug.Log($"[ProxDebug] StableCandidate: {liquid.name} — stableTime=0 → 즉시 확정");
            return true;
        }

        if (_proximityStableCandidate != liquid) {
            if (doLog) Debug.Log($"[ProxDebug] StableCandidate: 후보 변경 {(_proximityStableCandidate != null ? _proximityStableCandidate.name : "null")} → {liquid.name} — 타이머 리셋");
            _proximityStableCandidate = liquid;
            _proximityStableTimer = 0f;
            liquid = null;
            return false;
        }

        _proximityStableTimer += Time.deltaTime;
        if (doLog) Debug.Log($"[ProxDebug] StableCandidate: {liquid.name} — 안정={_proximityStableTimer:F2}s / {proximityRequiredStableTime:F2}s");
        if (_proximityStableTimer < proximityRequiredStableTime) {
            liquid = null;
            return false;
        }

        if (doLog) Debug.Log($"[ProxDebug] StableCandidate: {liquid.name} — 안정 시간 충족 → 감지 확정!");
        LogProximitySnapshot("stable_confirmed", liquid);
        return true;
    }

    void ResetProximityStableCandidate()
    {
        _proximityStableCandidate = null;
        _proximityStableTimer = 0f;
    }

    bool TryGetLiquidRendererBounds(GameObject root, out Bounds bounds)
    {
        bounds = default;
        if (root == null) return false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        bool hasBounds = false;
        for (int i = 0; i < renderers.Length; i++) {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled) continue;

            if (!hasBounds) {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds;
    }

    bool TryProjectBoundsToViewportRect(Camera cam, Bounds bounds, out Rect viewportRect)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        Vector3[] corners = {
            new Vector3(min.x, min.y, min.z), new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z)
        };

        float minX = 1f;
        float minY = 1f;
        float maxX = 0f;
        float maxY = 0f;
        bool hasVisiblePoint = false;

        for (int i = 0; i < corners.Length; i++) {
            Vector3 viewport = cam.WorldToViewportPoint(corners[i]);
            if (viewport.z <= 0f) continue;

            hasVisiblePoint = true;
            minX = Mathf.Min(minX, Mathf.Clamp01(viewport.x));
            minY = Mathf.Min(minY, Mathf.Clamp01(viewport.y));
            maxX = Mathf.Max(maxX, Mathf.Clamp01(viewport.x));
            maxY = Mathf.Max(maxY, Mathf.Clamp01(viewport.y));
        }

        viewportRect = hasVisiblePoint ? Rect.MinMaxRect(minX, minY, maxX, maxY) : Rect.zero;
        return hasVisiblePoint && viewportRect.width > 0f && viewportRect.height > 0f;
    }

    bool IsOccludedFromCamera(Vector3 camPos, Vector3 targetPos, GameObject targetObj)
    {
        Vector3 direction = targetPos - camPos;
        float   distance  = direction.magnitude - 0.05f; // 약간 짧게 해서 오브젝트 자체 충돌 방지
        if (distance <= 0f) return false;

        RaycastHit[] hits = Physics.RaycastAll(camPos, direction.normalized, distance);
        foreach (RaycastHit hit in hits) {
            if (hit.collider == null) continue;
            if (IsSelfCollider(hit.collider)) continue;
            if (IsLiquidCollider(hit.collider)) continue; // 액체 오브젝트 자체는 통과
            if (hit.collider.isTrigger) continue;
            // 얇은 바닥 콜라이더 무시
            if (IsLikelyFloorCollider(hit.collider)) continue;
            // 나머지 = 벽/가구 → 가려진 것으로 판정
            return true;
        }
        return false;
    }

    bool TryFindLiquidInFrontFallback(out GameObject liquid)
    {
        liquid = null;
        Vector3 robotPos     = transform.position;
        Vector3 robotForward = transform.forward;
        float   closestDist  = float.MaxValue;

        foreach (GameObject obj in _liquidObjects) {
            if (obj == null) continue;
            if (_handledLiquids.Contains(obj) || _proximityStoppedLiquids.Contains(obj)) continue;
            Vector3 liquidPos = ResolveLiquidWorldPosition(obj);
            Vector3 toObj     = liquidPos - robotPos;
            float   horizDist = new Vector3(toObj.x, 0f, toObj.z).magnitude;
            if (horizDist > proximityStopDistance) continue;

            Vector3 toObjHoriz = new Vector3(toObj.x, 0f, toObj.z).normalized;
            float   angle      = Vector3.Angle(new Vector3(robotForward.x, 0f, robotForward.z), toObjHoriz);
            if (angle > proximityStopAngle) continue;

            if (horizDist < closestDist) {
                closestDist = horizDist;
                liquid      = obj;
            }
        }
        return liquid != null;
    }

    bool TryFindLiquidInRange(out GameObject liquid)
    {
        liquid = null;

        if (_liquidObjects == null || _liquidObjects.Length == 0) {
            CacheLiquidObjects();
        }

        if (_liquidObjects == null || _liquidObjects.Length == 0) {
            return false;
        }

        Vector3 origin = transform.position + Vector3.up * 0.5f;
        float rayLength = Mathf.Max(1.0f, detectionRadius + 0.75f);
        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            Vector3.down,
            rayLength,
            liquidLayer,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < hits.Length; i++) {
            RaycastHit hit = hits[i];
            if (hit.collider == null || IsSelfCollider(hit.collider)) {
                continue;
            }

            if (!IsLiquidCollider(hit.collider)) {
                continue;
            }

            GameObject liquidRoot = ResolveLiquidRoot(hit.collider);
            if (liquidRoot == null || IsLiquidAlreadyHandled(liquidRoot)) {
                continue;
            }

            if (!IsHitInsidePuddleVisualRadius(hit)) {
                continue;
            }

            liquid = liquidRoot;
            return true;
        }

        return false;
    }

    bool IsHitInsidePuddleVisualRadius(RaycastHit hit)
    {
        float puddleRadius = hit.collider.bounds.extents.magnitude * 0.6f;
        float distToCenter = Vector3.Distance(hit.point, hit.collider.transform.position);
        return distToCenter <= puddleRadius;
    }

    bool IsLiquidCollider(Collider col)
    {
        return ResolveLiquidRoot(col) != null;
    }

    GameObject ResolveLiquidRoot(Collider col)
    {
        if (col == null || string.IsNullOrEmpty(liquidTag)) {
            return null;
        }

        Transform current = col.transform;
        while (current != null) {
            if (current.CompareTag(liquidTag)) {
                return current.gameObject;
            }

            current = current.parent;
        }

        return null;
    }

    bool TryResolveLiquidFromDetection(YoloDetectionResult detection, out GameObject liquid)
    {
        liquid = null;

        if (IsInProximityFullStop
            && _activeProximityLiquid != null
            && !IsLiquidAlreadyHandled(_activeProximityLiquid)
            && IsDetectionAlignedWithActiveProximityLiquid(detection, _activeProximityLiquid)) {
            liquid = _activeProximityLiquid;
            return true;
        }

        if (detection.hasWorldPosition) {
            return TryFindNearestUnhandledLiquid(detection.worldPosition, worldDetectionAssociationRadius, out liquid);
        }

        return TryFindNearestUnhandledLiquid(transform.position, predictionLiquidAssociationRadius, out liquid);
    }

    bool IsDetectionAlignedWithActiveProximityLiquid(YoloDetectionResult detection, GameObject liquid)
    {
        if (liquid == null) {
            return false;
        }

        Camera cam = _proximityCameraController != null ? _proximityCameraController.CaptureCamera : null;
        if (cam == null) {
            return true;
        }

        Vector3 liquidPos = ResolveLiquidWorldPosition(liquid);
        Vector3 viewportPos = cam.WorldToViewportPoint(liquidPos);
        if (viewportPos.z <= proximityMinCameraDistance) {
            return false;
        }

        float maxDistance = Mathf.Min(proximityMaxCameraDistance, 1.2f);
        if (viewportPos.z > maxDistance) {
            return false;
        }

        float maxXDeviation = Mathf.Min(proximityViewportThreshold, 0.2f);
        if (Mathf.Abs(viewportPos.x - 0.5f) > maxXDeviation) {
            return false;
        }

        float maxViewportY = Mathf.Min(proximityMaxViewportY, 0.68f);
        if (viewportPos.y < proximityMinViewportY || viewportPos.y > maxViewportY) {
            return false;
        }

        Rect rect = detection.normalizedRect;
        return rect.xMin >= 0.08f
            && rect.xMax <= 0.92f
            && rect.yMin >= 0.08f
            && rect.yMax <= 0.82f;
    }

    bool TryFindNearestUnhandledLiquid(Vector3 origin, float maxDistance, out GameObject liquid)
    {
        liquid = null;
        if (_liquidObjects == null || _liquidObjects.Length == 0) {
            CacheLiquidObjects();
        }

        float bestDistance = float.MaxValue;
        bool foundNull = false;

        for (int i = 0; i < _liquidObjects.Length; i++) {
            GameObject candidate = _liquidObjects[i];
            if (candidate == null) {
                foundNull = true;
                continue;
            }

            if (!candidate.activeInHierarchy || IsLiquidAlreadyHandled(candidate)) {
                continue;
            }

            Vector3 candidatePosition = ResolveLiquidWorldPosition(candidate);
            float distance = XZDistance(origin, candidatePosition);
            if (distance >= bestDistance) {
                continue;
            }

            bestDistance = distance;
            liquid = candidate;
        }

        if (foundNull) {
            CacheLiquidObjects();
        }

        return liquid != null && (maxDistance <= 0f || bestDistance <= maxDistance);
    }

    YoloDetectionResult SelectBestDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        YoloDetectionResult best = detections[0];
        float bestScore = DetectionSortScore(best);

        for (int i = 1; i < detections.Count; i++) {
            YoloDetectionResult candidate = detections[i];
            float score = DetectionSortScore(candidate);
            if (score > bestScore) {
                best = candidate;
                bestScore = score;
            }
        }

        return best;
    }

    float DetectionSortScore(YoloDetectionResult detection)
    {
        float area = Mathf.Max(0f, detection.normalizedRect.width) * Mathf.Max(0f, detection.normalizedRect.height);
        return detection.confidence + area;
    }

    bool IsLiquidAlreadyHandled(GameObject liquid)
    {
        return liquid != null && _handledLiquids.Contains(liquid);
    }

    void MarkLiquidHandled(GameObject liquid)
    {
        if (liquid != null) {
            _handledLiquids.Add(liquid);
        }
    }

    public List<GameObject> GetHandledLiquidSnapshot()
    {
        var snapshot = new List<GameObject>(_handledLiquids.Count);
        foreach (var liquid in _handledLiquids) {
            if (liquid != null) {
                snapshot.Add(liquid);
            }
        }
        return snapshot;
    }

    void MarkLiquidProximityStopped(GameObject liquid)
    {
        if (liquid != null) {
            _proximityStoppedLiquids.Add(liquid);
        }
    }

    void PublishLiquidDetection(GameObject liquid, string sourceLabel, float confidence, bool hasWorldPosition, Vector3 detectionWorldPosition)
    {
        DetectionEventCount++;
        Vector3 worldPosition = hasWorldPosition ? detectionWorldPosition : ResolveLiquidWorldPosition(liquid);
        RobotLiquidDetectionInfo info = new RobotLiquidDetectionInfo {
            sequence = DetectionEventCount,
            liquidType = ResolveLiquidType(liquid, sourceLabel),
            liquidObjectName = liquid != null ? liquid.name : string.Empty,
            sourceLabel = sourceLabel,
            confidence = confidence,
            worldPosition = worldPosition,
            hasObject = liquid != null
        };

        LastLiquidDetectionInfo = info;
        LastLiquidDetectionSummary = info.ToLogString();
        LiquidDetected?.Invoke(info);

        SpawnDetectionMarker(liquid, worldPosition);
    }

    void SpawnDetectionMarker(GameObject liquid, Vector3 worldPosition)
    {
        if (liquid == null) return;
        if (_liquidMarkers.ContainsKey(liquid)) return;

        Vector3 markerPos = worldPosition + Vector3.up * detectionMarkerHeight;
        GameObject marker;

        if (detectionMarkerPrefab != null) {
            marker = Instantiate(detectionMarkerPrefab, markerPos, Quaternion.identity);
        } else {
            marker = CreateDefaultMarker(markerPos);
        }

        if (marker != null) {
            _liquidMarkers[liquid] = marker;
        }
    }

    GameObject CreateDefaultMarker(Vector3 position)
    {
        GameObject root = new GameObject("DetectionMarker");
        root.transform.position = position;

        // 아래를 가리키는 화살표: 원기둥(shaft) + 구(head)
        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shaft.transform.SetParent(root.transform, false);
        shaft.transform.localPosition = new Vector3(0f, 0f, 0f);
        shaft.transform.localScale = new Vector3(detectionMarkerScale * 0.3f, detectionMarkerScale * 0.7f, detectionMarkerScale * 0.3f);
        Destroy(shaft.GetComponent<Collider>());

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, -(detectionMarkerScale * 0.7f + detectionMarkerScale * 0.4f), 0f);
        head.transform.localScale = Vector3.one * detectionMarkerScale * 0.8f;
        Destroy(head.GetComponent<Collider>());

        Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        mat.color = new Color(1f, 0.4f, 0f); // 주황색
        shaft.GetComponent<Renderer>().material = mat;
        head.GetComponent<Renderer>().material = mat;

        return root;
    }

    Vector3 ResolveLiquidWorldPosition(GameObject liquid)
    {
        if (liquid == null) {
            return transform.position;
        }

        Renderer[] renderers = liquid.GetComponentsInChildren<Renderer>(false);
        bool hasBounds = false;
        Bounds bounds = default;
        for (int i = 0; i < renderers.Length; i++) {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled) {
                continue;
            }

            if (!hasBounds) {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (hasBounds) {
            return bounds.center;
        }

        return liquid.transform.position;
    }

    string ResolveLiquidType(GameObject liquid, string sourceLabel)
    {
        string source = (liquid != null ? liquid.name : string.Empty) + " " + (sourceLabel ?? string.Empty);
        if (liquid != null) {
            Renderer[] renderers = liquid.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < renderers.Length; i++) {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.sharedMaterials == null) {
                    continue;
                }

                for (int j = 0; j < renderer.sharedMaterials.Length; j++) {
                    Material material = renderer.sharedMaterials[j];
                    if (material != null) {
                        source += " " + material.name;
                    }
                }
            }
        }

        string lower = source.ToLowerInvariant();
        if (lower.Contains("milk") || source.Contains("우유")) return "우유";
        if (lower.Contains("honey") || source.Contains("꿀")) return "꿀";
        if (lower.Contains("water") || source.Contains("물")) return "물";
        if (lower.Contains("aloe")) return "알로에";
        if (!string.IsNullOrEmpty(sourceLabel) && sourceLabel != liquidTag) return sourceLabel;
        return "액체";
    }

    float XZDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    bool IsSelfCollider(Collider col)
    {
        return col != null && (col.transform == transform || col.transform.IsChildOf(transform));
    }

    bool IsBlockingObstacleCollider(Collider col)
    {
        if (col == null || col.isTrigger || IsSelfCollider(col) || IsLiquidCollider(col)) {
            return false;
        }

        Transform current = col.transform;
        while (current != null) {
            if (current.CompareTag("Obstacle")) {
                return true;
            }

            current = current.parent;
        }

        return false;
    }

    bool IsLikelyFloorCollider(Collider col)
    {
        Bounds bounds = col.bounds;
        bool broadAndFlat = bounds.size.x >= roomSize.x * 0.75f
            && bounds.size.z >= roomSize.y * 0.75f
            && bounds.size.y <= 0.2f;
        bool belowRobot = bounds.max.y <= transform.position.y + 0.05f;

        return broadAndFlat && belowRobot;
    }

    void LogObstacleHit(Collider col)
    {
        if (Time.time - lastObstacleLogTime < 1f) {
            return;
        }

        lastObstacleLogTime = Time.time;
        if (verboseLog) Debug.Log($"[Robot] Obstacle detected: {col.name}");
    }

    void LogWallHit(Collider col, float distance)
    {
        if (Time.time - lastObstacleLogTime < 0.5f) {
            return;
        }

        lastObstacleLogTime = Time.time;
        if (verboseLog) Debug.Log($"[Robot] Wall detected: {col.name} at {distance:F2}m");
    }

    bool TryEnsureAgentOnNavMesh()
    {
        if (agent == null || !agent.enabled) {
            return false;
        }

        if (agent.isOnNavMesh) {
            return true;
        }

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas)) {
            agent.Warp(hit.position);
            return true;
        }

        return false;
    }

    void ConfigureAgent()
    {
        if (agent == null) {
            return;
        }

        agent.speed = moveSpeed;
        agent.acceleration = 2.0f;
        agent.angularSpeed = 80f;
        agent.stoppingDistance = waypointReachedDistance;
        agent.updateRotation = true;
        agent.updatePosition = true;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        Vector3 origin = transform.position + Vector3.up * 0.05f;
        Gizmos.color = Color.red;
        Gizmos.DrawRay(origin, transform.forward * frontRayLength);
        Gizmos.color = Color.magenta;
        Gizmos.DrawRay(origin, Quaternion.Euler(0f, whiskerAngle, 0f) * transform.forward * frontRayLength);
        Gizmos.DrawRay(origin, Quaternion.Euler(0f, -whiskerAngle, 0f) * transform.forward * frontRayLength);

        if (enableProximityLiquidStop) {
            Gizmos.color = new Color(0f, 1f, 0.5f, 0.25f);
            Gizmos.DrawWireSphere(transform.position, proximityStopDistance);
            Gizmos.color = new Color(0f, 1f, 0.5f, 0.8f);
            Vector3 left  = Quaternion.Euler(0f, -proximityStopAngle, 0f) * transform.forward;
            Vector3 right = Quaternion.Euler(0f,  proximityStopAngle, 0f) * transform.forward;
            Gizmos.DrawRay(origin, left  * proximityStopDistance);
            Gizmos.DrawRay(origin, right * proximityStopDistance);
        }
    }
}
