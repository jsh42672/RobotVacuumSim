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
        string type = string.IsNullOrEmpty(liquidType) ? "액체" : liquidType;
        string confidenceText = confidence >= 0f ? $", 신뢰도: {confidence * 100f:F0}%" : "";
        return $"탐지됨 (X: {worldPosition.x:F2}, Z: {worldPosition.z:F2}, 액체: {type}{confidenceText})";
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
    public bool enableProximityLiquidStop = false;
    [SerializeField, Tooltip("로봇 다운카메라 레퍼런스. 비어있으면 자동 탐색.")]
    private RobotDownCameraController _proximityCameraController;
    [Tooltip("수평(X축) 허용 편차. |viewportX - 0.5| < 이 값. 0.30 = 화면 중앙 60% 영역.")]
    public float proximityViewportThreshold = 0.30f;
    [Tooltip("뷰포트 Y 상한 (0=하단, 1=상단). ROI 상단 크롭 영역 제외. 0.60 = 하위 60% 영역만 감지.")]
    public float proximityMaxViewportY = 0.60f;
    [Tooltip("뷰포트 Y 하한. 너무 가까운(화면 맨 아래) 오브젝트 무시.")]
    public float proximityMinViewportY = 0.05f;
    [Tooltip("카메라 기준 최소 감지 거리 (m). 바로 아래 오브젝트 무시.")]
    public float proximityMinCameraDistance = 0.2f;
    [Tooltip("카메라 기준 최대 감지 거리 (m).")]
    public float proximityMaxCameraDistance = 1.5f;
    [Tooltip("카메라 없을 때 fallback 수평 감지 거리 (m)")]
    public float proximityStopDistance = 1.5f;
    [Tooltip("카메라 없을 때 fallback 전방 각도 (±도)")]
    public float proximityStopAngle = 60f;

    [Header("Action Pause")]
    public float actionPauseDuration = 4.0f;
    public bool autoResumeAfterLiquidDetection = true;

    [Header("State (Read Only)")]
    [SerializeField] private RobotState state = RobotState.Idle;

    private NavMeshAgent agent;
    private float stuckTimer;
    private float _stateTimer;
    private float _proximityPauseTimer;
    private float detectionCooldown;
    private float lastObstacleLogTime;
    private float sameDestinationTimer;
    private Vector3 lastDestination = Vector3.zero;
    private Vector3 lastPosition;
    private bool liquidCurrentlyDetected;
    private GameObject[] _liquidObjects = new GameObject[0];
    private readonly HashSet<GameObject> _handledLiquids = new HashSet<GameObject>();
    private GameObject _currentDetectedLiquid;
    private bool _isBackingUp;
    private float _backupTimer;
    private Coroutine _resumeAfterLiquidDetectionRoutine;
    private bool _isResumePending;
    private float _watchdogStuckTimer;
    private int _skipCount;
    private bool _boustrophedonInitialized;
    private bool _boustrophedonCompleteReported;
    private bool _isObstacleCooldown;
    private float _obstacleCooldownTimer;
    private bool _shouldSkipRowAfterBackup;
    private bool _resumeCurrentRowAfterEscape;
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

    public bool IsManualControlEnabled => false;
    public bool IsLiquidCurrentlyDetected => liquidCurrentlyDetected;
    public bool IsDebugSpeedBoostEnabled => false;
    public bool HasCompletedExploration => _boustrophedonCompleteReported && state == RobotState.Idle && !liquidCurrentlyDetected;
    public string CurrentStateLabel => state.ToString();
    public bool IsWaitingForDetectionContinue => liquidCurrentlyDetected && (state == RobotState.Detection || state == RobotState.Action);
    public RobotLiquidDetectionInfo LastLiquidDetectionInfo { get; private set; }
    public string LastLiquidDetectionSummary { get; private set; }
    public int DetectionEventCount { get; private set; }
    public event System.Action<RobotLiquidDetectionInfo> LiquidDetected;
    public event System.Action<float> ExplorationCompleted;

    public void InitializeRobot()
    {
        Debug.Log("[Robot] InitializeRobot() called.");
        DetectRoomBounds();
        InitializeBoustrophedonNavigation(resetPlan: true);
        ResetLiquidDetectionHistory();
        StartExploring();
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
            floor = GameObject.Find(floorName);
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

        if (!resetPlan && _boustrophedonInitialized) {
            return;
        }

        _boustrophedonNav.Initialize(roomCenter, roomSize);
        _boustrophedonInitialized = true;
        _boustrophedonCompleteReported = false;
    }

    void Update()
    {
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
        if (_isBackingUp || _isObstacleCooldown || _proximityPauseTimer > 0f) {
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

        if (!TryEnsureAgentOnNavMesh()) {
            return;
        }

        // Proximity 조용한 일시정지 타이머
        if (_proximityPauseTimer > 0f) {
            _proximityPauseTimer -= Time.deltaTime;
            if (_proximityPauseTimer <= 0f) {
                _proximityPauseTimer = 0f;
                ResumeAfterProximityPause();
            }
            return;
        }

        if (detectionCooldown > 0f) {
            detectionCooldown -= Time.deltaTime;
        }
        else if (!debugDisableAllStops && enablePhysicalLiquidContactDetection && TryFindLiquidInRange(out GameObject detectedLiquid)) {
            detectionCooldown = DetectionCooldownDuration;
            EnterDetection(detectedLiquid, null, -1f, false, Vector3.zero);
            return;
        }
        else if (!debugDisableAllStops && enableProximityLiquidStop && detectionCooldown <= 0f && TryFindLiquidInFront(out GameObject proximityLiquid)) {
            detectionCooldown = DetectionCooldownDuration;
            EnterProximityPause();
            return;
        }

        if (!_isBackingUp && !_isObstacleCooldown && DetectWall()) {
            BeginObstacleBackup();
            return;
        }

        if (TryEscapeNearbyObstacle()) {
            return;
        }

        if (!agent.pathPending && agent.remainingDistance < waypointReachedDistance) {
            if (_resumeCurrentRowAfterEscape) {
                _resumeCurrentRowAfterEscape = false;
                Debug.Log("[Robot] Watchdog escape, resuming current row");
                if (!TrySetCurrentBoustrophedonWaypoint()) {
                    SetRandomDestination();
                }

                return;
            }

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
                    coverageTracker.ForceMarkVisited(destination);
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
                    coverageTracker.ForceMarkVisited(destination);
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

                    coverageTracker.ForceMarkVisited(destination);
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
                    if (hit.collider == null || IsSelfCollider(hit.collider) || IsLiquidCollider(hit.collider)) {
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

        if (_backupTimer < BACKUP_DURATION) {
            return;
        }

        _isBackingUp = false;
        _backupTimer = 0f;

        if (!TryEnsureAgentOnNavMesh()) {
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
            yield return new WaitForSeconds(2.5f);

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

    void EnterProximityPause()
    {
        _proximityPauseTimer = actionPauseDuration;
        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.isStopped = true;
            agent.ResetPath();
        }
        Debug.Log("[Robot] Proximity pause: " + actionPauseDuration + "s (UI 변경 없음)");
    }

    void ResumeAfterProximityPause()
    {
        if (state != RobotState.Exploring) return;
        detectionCooldown = DetectionCooldownDuration;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
            agent.isStopped = false;
        if (!TrySetCurrentBoustrophedonWaypoint())
            SetRandomDestination();
        Debug.Log("[Robot] Proximity pause ended, resuming.");
    }

    bool TryFindLiquidInFront(out GameObject liquid)
    {
        liquid = null;
        if (_liquidObjects == null || _liquidObjects.Length == 0) CacheLiquidObjects();
        if (_liquidObjects == null || _liquidObjects.Length == 0) return false;

        // 카메라가 있으면 뷰포트 기반 감지 (화면 중앙에 보이는 액체 감지)
        Camera cam = _proximityCameraController != null ? _proximityCameraController.CaptureCamera : null;
        if (cam != null) {
            return TryFindLiquidInCameraView(cam, out liquid);
        }

        // 카메라 없을 때 fallback: 수평 거리 + 전방 각도
        return TryFindLiquidInFrontFallback(out liquid);
    }

    bool TryFindLiquidInCameraView(Camera cam, out GameObject liquid)
    {
        liquid = null;
        float closestCamDist = float.MaxValue;
        Vector3 camPos = cam.transform.position;

        foreach (GameObject obj in _liquidObjects) {
            if (obj == null) continue;
            Vector3 liquidPos   = ResolveLiquidWorldPosition(obj);
            Vector3 viewportPos = cam.WorldToViewportPoint(liquidPos);

            // 카메라 뒤, 너무 가깝거나 너무 먼 오브젝트 제외
            if (viewportPos.z <= proximityMinCameraDistance) continue;
            if (viewportPos.z >  proximityMaxCameraDistance) continue;

            // 28° 하향 카메라에서 바닥 오브젝트는 항상 뷰포트 하단(Y<0.5)에 나타나므로
            // 2D 거리 대신 X축 중앙 정렬만 체크 + Y 범위 체크
            float xDeviation = Mathf.Abs(viewportPos.x - 0.5f);
            if (xDeviation > proximityViewportThreshold) continue;
            if (viewportPos.y > proximityMaxViewportY) continue;  // ROI 크롭 영역 제외
            if (viewportPos.y < proximityMinViewportY) continue;  // 바로 아래 너무 가까운 오브젝트 제외

            // 오클루전 체크: 카메라 → 액체 경로에 장애물(벽/가구)이 있으면 제외
            // (WorldToViewportPoint는 가림 여부를 판단하지 않으므로 필수)
            if (IsOccludedFromCamera(camPos, liquidPos, obj)) continue;

            if (viewportPos.z < closestCamDist) {
                closestCamDist = viewportPos.z;
                liquid         = obj;
            }
        }
        return liquid != null;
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

        if (detection.hasWorldPosition) {
            return TryFindNearestUnhandledLiquid(detection.worldPosition, worldDetectionAssociationRadius, out liquid);
        }

        return TryFindNearestUnhandledLiquid(transform.position, predictionLiquidAssociationRadius, out liquid);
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

        return !IsLikelyFloorCollider(col);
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
