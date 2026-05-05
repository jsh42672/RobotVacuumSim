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

[RequireComponent(typeof(NavMeshAgent))]
public class BasicRobotNavMovement : MonoBehaviour
{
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

    [Header("Action Pause")]
    public float actionPauseDuration = 2.0f;

    [Header("State (Read Only)")]
    [SerializeField] private RobotState state = RobotState.Idle;

    private NavMeshAgent agent;
    private float stuckTimer;
    private float _stateTimer;
    private float detectionCooldown;
    private float lastObstacleLogTime;
    private float sameDestinationTimer;
    private Vector3 lastDestination = Vector3.zero;
    private Vector3 lastPosition;
    private bool liquidCurrentlyDetected;
    private GameObject[] _liquidObjects = new GameObject[0];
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
    public string CurrentStateLabel => state.ToString();

    public void InitializeRobot()
    {
        Debug.Log("[Robot] InitializeRobot() called.");
        DetectRoomBounds();
        InitializeBoustrophedonNavigation(resetPlan: true);
        StartExploring();
    }

    [ContextMenu("Start Moving")]
    public void StartMoving() => InitializeRobot();

    public void NotifyDetection(GameObject liquid) => EnterDetection();

    public bool NotifyDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (detections == null || detections.Count == 0) {
            return false;
        }

        EnterDetection();
        return true;
    }

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (coverageTracker == null) {
            coverageTracker = GetComponent<ExplorationCoverageTracker>();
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
        CacheLiquidObjects();

        if (agent != null) {
            agent.isStopped = true;
        }

        Debug.Log("[Robot] Start() called. Waiting for InitializeRobot().");
        Invoke(nameof(AutoStart), 2.0f);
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
        if (_isBackingUp || _isObstacleCooldown) {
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

        if (detectionCooldown > 0f) {
            detectionCooldown -= Time.deltaTime;
        }
        else if (FindLiquidInRange()) {
            detectionCooldown = DetectionCooldownDuration;
            EnterDetection();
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
        Debug.Log($"[Robot] Boustrophedon {mode} waypoint set: {destination}");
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
        SimulationManager simulationManager = FindAnyObjectByType<SimulationManager>();
        if (simulationManager != null) {
            simulationManager.StopSimulation();
        }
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

    void EnterDetection()
    {
        if (state == RobotState.Detection || state == RobotState.Action) {
            return;
        }

        state = RobotState.Detection;
        liquidCurrentlyDetected = true;
        _stateTimer = 0.5f;

        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.isStopped = true;
            agent.ResetPath();
        }

        Debug.Log("[Robot] Liquid detected! Stopping.");
        StartResumeAfterLiquidDetectionTimer();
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
        Debug.Log("[Robot] Obstacle detected. Backing up before choosing a new destination.");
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

    bool FindLiquidInRange()
    {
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

            if (!IsHitInsidePuddleVisualRadius(hit)) {
                continue;
            }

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
        if (col == null || string.IsNullOrEmpty(liquidTag)) {
            return false;
        }

        Transform current = col.transform;
        while (current != null) {
            if (current.CompareTag(liquidTag)) {
                return true;
            }

            current = current.parent;
        }

        return false;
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
        Debug.Log($"[Robot] Obstacle detected: {col.name}");
    }

    void LogWallHit(Collider col, float distance)
    {
        if (Time.time - lastObstacleLogTime < 0.5f) {
            return;
        }

        lastObstacleLogTime = Time.time;
        Debug.Log($"[Robot] Wall detected: {col.name} at {distance:F2}m");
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
    }
}
