using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class RobotController : MonoBehaviour
{
    public enum RobotState
    {
        Idle,
        StartupForward,
        ExploringRandom,
        FollowWall,
        AvoidObstacle,
        DetectionPause,
        RecordObservation,
        Recovering
    }

    [Header("Activation")]
    public bool activateOnStart = true;
    public bool useFallbackMovementWithoutNavMesh = true;
    public bool useFiniteStateMachine = true;

    [Header("Stability")]
    public bool useStableNavMeshMode = true;
    public bool warnWhenNavMeshUnavailable = true;

    [Header("Patrol Area")]
    public bool useRectPatrolArea = true;
    public Transform patrolAreaCenter;
    public Vector2 patrolHalfExtents = new Vector2(3.5f, 3.5f);
    public float moveRange = 5f;
    public float minMoveDistance = 1.5f;
    public float arrivalDistance = 0.35f;
    public float repathDelay = 0.1f;
    public float navMeshSampleRadius = 2.5f;

    [Header("Fallback Movement")]
    public float fallbackMoveSpeed = 1.1f;
    public float fallbackTurnSpeed = 240f;

    [Header("Drive Style")]
    public bool useForwardOnlyDrive = true;
    public float headingTolerance = 6f;
    public float waypointReachDistance = 0.18f;
    public float navMeshPositionSnapRadius = 0.3f;

    [Header("Drive Recovery")]
    public float driveStuckTimeout = 1.2f;
    public float driveMinProgressDistance = 0.025f;
    public float driveRecoveryInterval = 0.2f;

    [Header("Obstacle Avoidance")]
    public bool enableObstacleAvoidance = true;
    public float obstacleProbeHeight = 0.08f;
    public float obstacleProbeDistance = 0.48f;
    public float obstacleProbeRadius = 0.18f;
    public float obstacleDetectionCooldown = 0.8f;
    public float avoidanceTurnAngleMin = 45f;
    public float avoidanceTurnAngleMax = 80f;
    public float avoidanceTurnDuration = 0.5f;
    public float avoidanceForwardDistance = 0.85f;
    public bool preferRightTurnOnAvoidance = true;
    public LayerMask obstacleLayerMask = ~0;

    [Header("Startup Drive")]
    public bool enableStartupForwardDrive = true;
    public float startupForwardDistance = 0.9f;
    public float startupForwardDuration = 1f;
    public int startupForwardContinuationSegments = 2;
    public float startupForwardContinuationDistance = 1.1f;

    [Header("FSM")]
    public bool startInExploringState = true;
    public float detectionPauseDuration = 0.45f;
    public float observationRecordDuration = 0.55f;
    public float recoverDuration = 0.35f;
    public float detectionConfidenceThreshold = 0.45f;
    public float detectionCooldown = 1.5f;

    [Header("Wall Follow")]
    public bool enableWallFollow = true;
    public bool startWithWallFollow = true;
    public bool followRightWall = true;
    public float wallFollowDuration = 3.5f;
    public float wallProbeHeight = 0.08f;
    public float wallProbeDistance = 0.65f;
    public float wallForwardProbeDistance = 0.55f;
    public float desiredWallDistance = 0.38f;
    public float wallMoveStepDistance = 0.9f;
    public float wallCorrectionStrength = 0.85f;
    public float wallRepathInterval = 0.18f;
    public float lostWallTimeout = 0.6f;
    public LayerMask wallLayerMask = ~0;

    [Header("Visual Sync")]
    public bool autoFindVisualRoot = true;
    public string visualRootName = "robot_vacuum_cleaner";
    public Transform visualRoot;
    public Vector3 visualPositionOffset = Vector3.zero;
    public Vector3 visualEulerOffset = new Vector3(-90f, 0f, 0f);

    [Header("Manual Debug Control")]
    public bool allowManualDebugControl = true;
    public KeyCode toggleManualControlKey = KeyCode.F5;
    public float manualMoveSpeed = 1.15f;
    public float manualTurnSpeed = 150f;
    public float manualNavMeshSnapRadius = 0.35f;
    public bool allowManualReverse = true;

    [Header("Debug Speed Boost")]
    public bool allowDebugSpeedBoost = true;
    public KeyCode toggleDebugSpeedBoostKey = KeyCode.F11;
    public float debugSpeedBoostMultiplier = 5f;

    [Header("Collider Fit")]
    public bool autoFitColliderToVisualRoot = true;
    public float colliderRadiusPadding = 0.03f;
    public float minColliderRadius = 0.2f;
    public float colliderCenterHeight = 0.11f;
    public bool syncAgentSizeWithCollider = true;

    private NavMeshAgent agent;
    private Rigidbody physicsBody;
    private SphereCollider robotCollider;
    private float nextRepathTime;
    private Vector3 fallbackDestination;
    private bool hasFallbackDestination;
    private RobotState currentState = RobotState.Idle;
    private float stateResumeTime;
    private float lastDetectionTime = -999f;
    private string lastDetectionLabel = "";
    private float lastDetectionConfidence;
    private float nextWallRepathTime;
    private float lastWallSeenTime = -999f;
    private bool hasWarnedAboutMissingNavMesh;
    private readonly List<Vector3> drivePathCorners = new List<Vector3>();
    private int drivePathCornerIndex;
    private bool hasDrivePath;
    private bool hasDriveDestination;
    private Vector3 driveDestination;
    private float lastDriveProgressTime;
    private float lastDriveRemainingDistance = float.MaxValue;
    private float nextDriveRecoveryTime;
    private int remainingStartupForwardSegments;
    private float lastObstacleDetectionTime = -999f;
    private Quaternion obstacleAvoidanceTargetRotation;
    private Collider[] selfColliders;
    private bool manualControlEnabled;
    private bool debugSpeedBoostEnabled;

    public RobotState CurrentState => currentState;
    public bool IsExploring => currentState == RobotState.StartupForward || currentState == RobotState.ExploringRandom || currentState == RobotState.FollowWall || currentState == RobotState.AvoidObstacle;
    public string CurrentStateLabel => currentState.ToString();
    public string CurrentDebugSummary => BuildCleanDebugSummary();
    public string LastDetectionLabel => lastDetectionLabel;
    public float LastDetectionConfidence => lastDetectionConfidence;
    public bool IsManualControlEnabled => manualControlEnabled;
    public bool IsDebugSpeedBoostEnabled => debugSpeedBoostEnabled;
    public float CurrentSpeedMultiplier => debugSpeedBoostEnabled ? Mathf.Max(1f, debugSpeedBoostMultiplier) : 1f;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        physicsBody = GetComponent<Rigidbody>();
        robotCollider = GetComponent<SphereCollider>();
    }

    void Start()
    {
        InitializeRobot();
    }

    void LateUpdate()
    {
        SyncVisualRoot();
    }

    [ContextMenu("Initialize Robot")]
    public void InitializeRobot()
    {
        if (agent == null) {
            agent = GetComponent<NavMeshAgent>();
        }

        if (physicsBody == null) {
            physicsBody = GetComponent<Rigidbody>();
        }

        if (robotCollider == null) {
            robotCollider = GetComponent<SphereCollider>();
        }

        AutoBindVisualRoot();
        CacheSelfColliders();
        AlignRobotToVisualRoot();
        FitColliderToVisualRoot();
        EnsurePhysicsBodyReady();
        EnsureAgentReady();
        SyncVisualRoot();

        if (!activateOnStart) {
            SetState(RobotState.Idle);
            StopMovement();
            return;
        }

        if (useStableNavMeshMode && !HasActiveNavMeshAgent()) {
            SetState(RobotState.Idle);
            StopMovement();
            WarnMissingNavMesh();
            return;
        }

        if (useFiniteStateMachine) {
            if (startInExploringState) {
                if (enableStartupForwardDrive && TryBeginStartupForward()) {
                    return;
                }

                if (enableWallFollow && startWithWallFollow && TryBeginWallFollow()) {
                    return;
                }

                BeginExploration();
            }
            else {
                SetState(RobotState.Idle);
                StopMovement();
            }
            return;
        }

        SetState(RobotState.ExploringRandom);
        MoveToRandomPoint();
    }

    public bool MoveToRandomPoint()
    {
        Vector3 center = patrolAreaCenter != null ? patrolAreaCenter.position : transform.position;
        bool canUseNavMesh = HasActiveNavMeshAgent();

        if (useStableNavMeshMode && !canUseNavMesh) {
            WarnMissingNavMesh();
            return false;
        }

        for (int attempt = 0; attempt < 12; attempt++) {
            Vector3 candidate = GetRandomCandidate(center);
            candidate.y = transform.position.y;

            if (canUseNavMesh) {
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas)) {
                    continue;
                }

                hit.position = new Vector3(hit.position.x, transform.position.y, hit.position.z);

                if (Vector3.Distance(transform.position, hit.position) < minMoveDistance) {
                    continue;
                }

                if (useForwardOnlyDrive) {
                    if (TrySetDrivePath(hit.position)) {
                        return true;
                    }

                    continue;
                }

                agent.SetDestination(hit.position);
                return true;
            }

            if (Vector3.Distance(transform.position, candidate) < minMoveDistance) {
                continue;
            }

            fallbackDestination = candidate;
            hasFallbackDestination = true;
            return true;
        }

        return false;
    }

    public bool TryBeginStartupForward()
    {
        Vector3 forwardTarget = transform.position + transform.forward * startupForwardDistance;
        forwardTarget.y = transform.position.y;

        bool applied = false;
        if (HasActiveNavMeshAgent()) {
            if (NavMesh.SamplePosition(forwardTarget, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas)) {
                hit.position = new Vector3(hit.position.x, transform.position.y, hit.position.z);
                applied = useForwardOnlyDrive ? TrySetDrivePath(hit.position) : SetNavMeshDestination(hit.position);
            }
        }
        else if (!useStableNavMeshMode && useFallbackMovementWithoutNavMesh) {
            fallbackDestination = forwardTarget;
            hasFallbackDestination = true;
            applied = true;
        }

        if (!applied) {
            return false;
        }

        remainingStartupForwardSegments = Mathf.Max(0, startupForwardContinuationSegments);
        SetState(RobotState.StartupForward, startupForwardDuration);
        return true;
    }

    public void BeginExploration()
    {
        SetState(RobotState.ExploringRandom);
        stateResumeTime = 0f;
        if (ConsumeStartupForwardContinuation()) {
            return;
        }

        if (!TryAssignExplorationTarget()) {
            nextRepathTime = Time.time + repathDelay;
        }
    }

    public bool TryBeginWallFollow()
    {
        if (!enableWallFollow) {
            return false;
        }

        if (useStableNavMeshMode) {
            return false;
        }

        if (!TryComputeWallFollowTarget(out Vector3 followTarget, out bool sawWall)) {
            return false;
        }

        if (!sawWall) {
            return false;
        }

        SetState(RobotState.FollowWall, wallFollowDuration);
        lastWallSeenTime = Time.time;
        nextWallRepathTime = 0f;
        ApplyMovementTarget(followTarget);
        return true;
    }

    public bool NotifyDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (!activateOnStart || !useFiniteStateMachine) {
            return false;
        }

        if (currentState != RobotState.ExploringRandom && currentState != RobotState.FollowWall) {
            return false;
        }

        if (Time.time < lastDetectionTime + detectionCooldown) {
            return false;
        }

        if (!HasConfidentDetection(detections)) {
            return false;
        }

        lastDetectionTime = Time.time;
        StoreBestDetection(detections);
        StopMovement();
        SetState(RobotState.DetectionPause, detectionPauseDuration);
        return true;
    }

    void CacheSelfColliders()
    {
        List<Collider> cols = new List<Collider>(GetComponentsInChildren<Collider>(true));
        if (visualRoot != null && !visualRoot.IsChildOf(transform))
        {
            cols.AddRange(visualRoot.GetComponentsInChildren<Collider>(true));
        }
        selfColliders = cols.ToArray();
    }

    void AutoBindVisualRoot()
    {
        if (!autoFindVisualRoot || visualRoot != null) {
            return;
        }

        Transform[] children = GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children) {
            if (child != transform && child.name == visualRootName) {
                visualRoot = child;
                return;
            }
        }

        GameObject found = GameObject.Find(visualRootName);
        if (found != null) {
            visualRoot = found.transform;
        }
    }

    void AlignRobotToVisualRoot()
    {
        if (visualRoot == null) {
            return;
        }

        if (visualRoot.IsChildOf(transform)) {
            return;
        }

        transform.position = new Vector3(visualRoot.position.x, transform.position.y, visualRoot.position.z);
        transform.rotation = Quaternion.Euler(0f, visualRoot.eulerAngles.y, 0f);
    }

    void EnsureAgentReady()
    {
        if (agent == null) {
            return;
        }

        if (!agent.enabled) {
            agent.enabled = true;
        }

        if (agent.isOnNavMesh) {
            if (useForwardOnlyDrive) {
                agent.updatePosition = false;
                agent.updateRotation = false;
                agent.isStopped = true;
                agent.nextPosition = transform.position;
            }
            return;
        }

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, navMeshSampleRadius * 2f, NavMesh.AllAreas)) {
            agent.Warp(hit.position);
            if (useForwardOnlyDrive) {
                agent.updatePosition = false;
                agent.updateRotation = false;
                agent.isStopped = true;
                agent.nextPosition = transform.position;
            }
            return;
        }

        agent.enabled = false;
        if (warnWhenNavMeshUnavailable) {
            Debug.LogWarning($"{name}: NavMeshAgent could not find a valid NavMesh near {transform.position}. Check whether the floor collider is included in the NavMeshSurface build.");
        }
    }

    void SyncVisualRoot()
    {
        if (visualRoot == null) {
            return;
        }

        if (visualRoot.IsChildOf(transform)) {
            visualRoot.localPosition = visualPositionOffset;
            visualRoot.localRotation = Quaternion.Euler(visualEulerOffset);
            return;
        }

        visualRoot.position = transform.position + visualPositionOffset;
        visualRoot.rotation = transform.rotation * Quaternion.Euler(visualEulerOffset);
    }

    bool HasActiveNavMeshAgent()
    {
        return agent != null && agent.enabled && agent.isOnNavMesh;
    }

    void HandleNavMeshMovement()
    {
        if (Time.time < nextRepathTime) {
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= Mathf.Max(arrivalDistance, agent.stoppingDistance + 0.05f)) {
            nextRepathTime = Time.time + repathDelay;
            MoveToRandomPoint();
        }
    }

    void HandleFallbackMovement()
    {
        if (!hasFallbackDestination) {
            if (Time.time >= nextRepathTime) {
                nextRepathTime = Time.time + repathDelay;
                MoveToRandomPoint();
            }

            return;
        }

        Vector3 currentPosition = transform.position;
        Vector3 targetPosition = new Vector3(fallbackDestination.x, currentPosition.y, fallbackDestination.z);
        Vector3 toTarget = targetPosition - currentPosition;
        float distanceToTarget = toTarget.magnitude;

        if (distanceToTarget <= arrivalDistance) {
            hasFallbackDestination = false;
            nextRepathTime = Time.time + repathDelay;
            return;
        }

        Vector3 moveDirection = toTarget / Mathf.Max(distanceToTarget, 0.0001f);
        Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
        Quaternion rotated = Quaternion.RotateTowards(transform.rotation, targetRotation, GetEffectiveTurnSpeed() * Time.deltaTime);
        Vector3 moved = Vector3.MoveTowards(currentPosition, targetPosition, GetEffectiveMoveSpeed() * Time.deltaTime);

        if (physicsBody != null && physicsBody.isKinematic) {
            physicsBody.MoveRotation(rotated);
            physicsBody.MovePosition(moved);
            return;
        }

        transform.rotation = rotated;
        transform.position = moved;
    }

    void UpdateStateMachine()
    {
        switch (currentState) {
            case RobotState.Idle:
                StopMovement();
                break;

            case RobotState.StartupForward:
                UpdateStartupForwardMovement();
                break;

            case RobotState.ExploringRandom:
                UpdateExplorationMovement();
                break;

            case RobotState.FollowWall:
                UpdateWallFollowMovement();
                break;

            case RobotState.AvoidObstacle:
                UpdateObstacleAvoidance();
                break;

            case RobotState.DetectionPause:
                StopMovement();
                if (Time.time >= stateResumeTime) {
                    SetState(RobotState.RecordObservation, observationRecordDuration);
                }
                break;

            case RobotState.RecordObservation:
                StopMovement();
                if (Time.time >= stateResumeTime) {
                    SetState(RobotState.Recovering, recoverDuration);
                }
                break;

            case RobotState.Recovering:
                StopMovement();
                if (Time.time >= stateResumeTime) {
                    if (!TryBeginWallFollow()) {
                        BeginExploration();
                    }
                }
                break;
        }
    }

    void UpdateStartupForwardMovement()
    {
        if (useStableNavMeshMode && !HasActiveNavMeshAgent()) {
            SetState(RobotState.Idle);
            StopMovement();
            WarnMissingNavMesh();
            return;
        }

        if (TryBeginObstacleAvoidance()) {
            return;
        }

        if (TryRecoverForwardOnlyDrivePath()) {
            return;
        }

        if (HasArrivedAtCurrentTarget() || Time.time >= stateResumeTime) {
            BeginExploration();
            return;
        }

        if (HasActiveNavMeshAgent()) {
            if (useForwardOnlyDrive) {
                UpdateForwardOnlyDrive();
            }
            return;
        }

        if (useFallbackMovementWithoutNavMesh) {
            HandleFallbackMovement();
        }
    }

    void UpdateExplorationMovement()
    {
        if (useStableNavMeshMode && !HasActiveNavMeshAgent()) {
            SetState(RobotState.Idle);
            StopMovement();
            WarnMissingNavMesh();
            return;
        }

        if (TryBeginObstacleAvoidance()) {
            return;
        }

        if (TryRecoverForwardOnlyDrivePath()) {
            return;
        }

        if (HasArrivedAtCurrentTarget()) {
            nextRepathTime = Time.time + repathDelay;
            if (ConsumeStartupForwardContinuation()) {
                return;
            }

            if (!TryBeginWallFollow()) {
                TryAssignExplorationTarget();
            }
            return;
        }

        if (HasActiveNavMeshAgent()) {
            if (useForwardOnlyDrive && !hasDrivePath && !hasDriveDestination && Time.time >= nextRepathTime) {
                nextRepathTime = Time.time + repathDelay;
                TryAssignExplorationTarget();
                return;
            }

            if (useForwardOnlyDrive) {
                UpdateForwardOnlyDrive();
                return;
            }

            if (Time.time >= nextRepathTime && (!agent.pathPending && !agent.hasPath)) {
                MoveToRandomPoint();
            }
            return;
        }

        if (useFallbackMovementWithoutNavMesh) {
            HandleFallbackMovement();
        }
    }

    void UpdateWallFollowMovement()
    {
        if (useStableNavMeshMode) {
            BeginExploration();
            return;
        }

        if (Time.time >= stateResumeTime) {
            BeginExploration();
            return;
        }

        bool hasTarget = TryComputeWallFollowTarget(out Vector3 followTarget, out bool sawWall);
        if (sawWall) {
            lastWallSeenTime = Time.time;
        }

        if (!hasTarget) {
            if (Time.time - lastWallSeenTime > lostWallTimeout) {
                BeginExploration();
            }
            return;
        }

        if (Time.time >= nextWallRepathTime || HasArrivedAtCurrentTarget()) {
            ApplyMovementTarget(followTarget);
            nextWallRepathTime = Time.time + wallRepathInterval;
        }
    }

    void UpdateObstacleAvoidance()
    {
        Quaternion rotated = Quaternion.RotateTowards(transform.rotation, obstacleAvoidanceTargetRotation, GetEffectiveTurnSpeed() * Time.deltaTime);
        if (physicsBody != null && physicsBody.isKinematic) {
            physicsBody.MoveRotation(rotated);
        }
        else {
            transform.rotation = rotated;
        }

        float angleRemaining = Quaternion.Angle(rotated, obstacleAvoidanceTargetRotation);
        if (angleRemaining > 1.5f && Time.time < stateResumeTime) {
            SyncAgentPositionToTransform();
            return;
        }

        SetState(RobotState.ExploringRandom);
        if (TryMoveForwardFromCurrentHeading(avoidanceForwardDistance)) {
            return;
        }

        if (!TryAssignExplorationTarget()) {
            nextRepathTime = Time.time + repathDelay;
        }
    }

    void StopMovement()
    {
        hasFallbackDestination = false;
        hasDrivePath = false;
        hasDriveDestination = false;
        drivePathCornerIndex = 0;
        drivePathCorners.Clear();
        driveDestination = transform.position;
        lastDriveRemainingDistance = float.MaxValue;
        lastDriveProgressTime = 0f;
        nextDriveRecoveryTime = 0f;

        if (agent != null && agent.enabled) {
            agent.isStopped = true;
            if (agent.isOnNavMesh) {
                agent.ResetPath();
                if (useForwardOnlyDrive) {
                    agent.nextPosition = transform.position;
                }
            }
        }
    }

    void SetState(RobotState nextState, float duration = 0f)
    {
        currentState = nextState;
        stateResumeTime = duration > 0f ? Time.time + duration : 0f;

        if (agent != null && agent.enabled) {
            agent.isStopped = nextState != RobotState.ExploringRandom && nextState != RobotState.FollowWall;
        }
    }

    bool HasConfidentDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (detections == null || detections.Count == 0) {
            return false;
        }

        for (int i = 0; i < detections.Count; i++) {
            if (detections[i].confidence >= detectionConfidenceThreshold) {
                return true;
            }
        }

        return false;
    }

    void StoreBestDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        lastDetectionLabel = "";
        lastDetectionConfidence = 0f;

        if (detections == null || detections.Count == 0) {
            return;
        }

        int bestIndex = -1;
        float bestConfidence = float.MinValue;
        for (int i = 0; i < detections.Count; i++) {
            if (detections[i].confidence > bestConfidence) {
                bestConfidence = detections[i].confidence;
                bestIndex = i;
            }
        }

        if (bestIndex < 0) {
            return;
        }

        lastDetectionLabel = detections[bestIndex].label;
        lastDetectionConfidence = detections[bestIndex].confidence;
    }

    bool TryComputeWallFollowTarget(out Vector3 targetPosition, out bool sawWall)
    {
        targetPosition = transform.position;
        sawWall = false;

        Vector3 origin = transform.position + Vector3.up * wallProbeHeight;
        Vector3 sideDirection = followRightWall ? transform.right : -transform.right;
        Vector3 forwardDirection = transform.forward;

        bool sideHitFound = Physics.Raycast(origin, sideDirection, out RaycastHit sideHit, wallProbeDistance, wallLayerMask, QueryTriggerInteraction.Ignore);
        bool frontHitFound = Physics.Raycast(origin, forwardDirection, out RaycastHit frontHit, wallForwardProbeDistance, wallLayerMask, QueryTriggerInteraction.Ignore);

        if (!sideHitFound && !frontHitFound) {
            return false;
        }

        sawWall = sideHitFound;

        Vector3 tangent = followRightWall ? Vector3.Cross(Vector3.up, sideDirection) : Vector3.Cross(sideDirection, Vector3.up);
        tangent = tangent.normalized;

        Vector3 candidate = transform.position + tangent * wallMoveStepDistance;

        if (sideHitFound) {
            float distanceError = desiredWallDistance - sideHit.distance;
            candidate += sideHit.normal * (distanceError * wallCorrectionStrength);
        }

        if (frontHitFound) {
            Vector3 turnBias = followRightWall ? -transform.right : transform.right;
            candidate += turnBias.normalized * wallMoveStepDistance;
        }

        candidate.y = transform.position.y;
        targetPosition = candidate;
        return true;
    }

    void ApplyMovementTarget(Vector3 candidate)
    {
        candidate.y = transform.position.y;

        if (HasActiveNavMeshAgent()) {
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas)) {
                hit.position = new Vector3(hit.position.x, transform.position.y, hit.position.z);
                if (useForwardOnlyDrive) {
                    TrySetDrivePath(hit.position);
                    return;
                }

                SetNavMeshDestination(hit.position);
                return;
            }
        }

        fallbackDestination = candidate;
        hasFallbackDestination = true;
    }

    bool HasArrivedAtCurrentTarget()
    {
        if (HasActiveNavMeshAgent()) {
            if (useForwardOnlyDrive) {
                if (hasDrivePath) {
                    return false;
                }

                if (!hasDriveDestination) {
                    return true;
                }

                return Vector3.Distance(transform.position, driveDestination) <= Mathf.Max(arrivalDistance, waypointReachDistance);
            }

            if (agent.pathPending) {
                return false;
            }

            return agent.remainingDistance <= Mathf.Max(arrivalDistance, agent.stoppingDistance + 0.05f);
        }

        if (!hasFallbackDestination) {
            return true;
        }

        Vector3 targetPosition = new Vector3(fallbackDestination.x, transform.position.y, fallbackDestination.z);
        return Vector3.Distance(transform.position, targetPosition) <= arrivalDistance;
    }

    bool TrySetDrivePath(Vector3 destination)
    {
        if (!HasActiveNavMeshAgent()) {
            return false;
        }

        NavMeshPath path = new NavMeshPath();
        if (!agent.CalculatePath(destination, path) || path.status != NavMeshPathStatus.PathComplete || path.corners == null || path.corners.Length < 2) {
            return false;
        }

        drivePathCorners.Clear();
        for (int i = 1; i < path.corners.Length; i++) {
            Vector3 corner = path.corners[i];
            corner.y = transform.position.y;
            drivePathCorners.Add(corner);
        }

        if (drivePathCorners.Count == 0) {
            return false;
        }

        drivePathCornerIndex = 0;
        hasDrivePath = true;
        hasDriveDestination = true;
        driveDestination = destination;
        lastDriveProgressTime = Time.time;
        lastDriveRemainingDistance = Vector3.Distance(transform.position, driveDestination);
        nextDriveRecoveryTime = 0f;
        agent.isStopped = true;
        agent.ResetPath();
        agent.nextPosition = transform.position;
        return true;
    }

    bool ConsumeStartupForwardContinuation()
    {
        if (remainingStartupForwardSegments <= 0) {
            return false;
        }

        if (!TryMoveForwardFromCurrentHeading(startupForwardContinuationDistance)) {
            remainingStartupForwardSegments = 0;
            return false;
        }

        remainingStartupForwardSegments--;
        return true;
    }

    bool TryMoveForwardFromCurrentHeading(float distance)
    {
        Vector3 forwardTarget = transform.position + transform.forward * Mathf.Max(0.1f, distance);
        forwardTarget.y = transform.position.y;

        if (HasActiveNavMeshAgent()) {
            if (!NavMesh.SamplePosition(forwardTarget, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas)) {
                return false;
            }

            hit.position = new Vector3(hit.position.x, transform.position.y, hit.position.z);
            return useForwardOnlyDrive ? TrySetDrivePath(hit.position) : SetNavMeshDestination(hit.position);
        }

        if (useStableNavMeshMode || !useFallbackMovementWithoutNavMesh) {
            return false;
        }

        fallbackDestination = forwardTarget;
        hasFallbackDestination = true;
        return true;
    }

    bool TryAssignExplorationTarget()
    {
        if (MoveToRandomPoint()) {
            return true;
        }

        if (TryMoveForwardFromCurrentHeading(Mathf.Max(minMoveDistance, 0.8f))) {
            return true;
        }

        return false;
    }

    void UpdateForwardOnlyDrive()
    {
        if (!hasDrivePath || drivePathCornerIndex >= drivePathCorners.Count) {
            hasDrivePath = false;
            return;
        }

        Vector3 currentPosition = transform.position;
        Vector3 targetPosition = drivePathCorners[drivePathCornerIndex];
        targetPosition.y = currentPosition.y;

        Vector3 toTarget = targetPosition - currentPosition;
        float distanceToTarget = toTarget.magnitude;
        float remainingDistanceToDestination = Vector3.Distance(currentPosition, driveDestination);

        float reachDistance = drivePathCornerIndex == drivePathCorners.Count - 1
            ? Mathf.Max(arrivalDistance, waypointReachDistance)
            : waypointReachDistance;

        if (remainingDistanceToDestination + driveMinProgressDistance < lastDriveRemainingDistance) {
            lastDriveRemainingDistance = remainingDistanceToDestination;
            lastDriveProgressTime = Time.time;
        }
        else if (Time.time - lastDriveProgressTime >= driveStuckTimeout) {
            hasDrivePath = false;
            nextDriveRecoveryTime = 0f;
            SyncAgentPositionToTransform();
            return;
        }

        if (distanceToTarget <= reachDistance) {
            drivePathCornerIndex++;
            if (drivePathCornerIndex >= drivePathCorners.Count) {
                hasDrivePath = false;
                hasDriveDestination = false;
                driveDestination = transform.position;
                lastDriveRemainingDistance = float.MaxValue;
            }
            SyncAgentPositionToTransform();
            return;
        }

        Vector3 desiredDirection = toTarget / Mathf.Max(distanceToTarget, 0.0001f);
        Quaternion targetRotation = Quaternion.LookRotation(desiredDirection, Vector3.up);
        Quaternion rotated = Quaternion.RotateTowards(transform.rotation, targetRotation, GetEffectiveTurnSpeed() * Time.deltaTime);

        if (physicsBody != null && physicsBody.isKinematic) {
            physicsBody.MoveRotation(rotated);
        }
        else {
            transform.rotation = rotated;
        }

        float angleToTarget = Quaternion.Angle(rotated, targetRotation);
        if (angleToTarget > headingTolerance) {
            SyncAgentPositionToTransform();
            return;
        }

        float stepDistance = Mathf.Min(distanceToTarget, GetEffectiveMoveSpeed() * Time.deltaTime);
        Vector3 moved = currentPosition + (rotated * Vector3.forward) * stepDistance;
        Vector3 flattenedMoved = new Vector3(moved.x, currentPosition.y, moved.z);

        if (NavMesh.SamplePosition(flattenedMoved, out NavMeshHit hit, navMeshPositionSnapRadius, NavMesh.AllAreas)) {
            flattenedMoved = new Vector3(hit.position.x, currentPosition.y, hit.position.z);
        }
        else if (useStableNavMeshMode) {
            hasDrivePath = false;
            nextDriveRecoveryTime = 0f;
            return;
        }

        if (physicsBody != null && physicsBody.isKinematic) {
            physicsBody.MovePosition(flattenedMoved);
        }
        else {
            transform.position = flattenedMoved;
        }

        SyncAgentPositionToTransform();
    }

    bool TryRecoverForwardOnlyDrivePath()
    {
        if (!useForwardOnlyDrive || !HasActiveNavMeshAgent() || hasDrivePath || !hasDriveDestination) {
            return false;
        }

        if (Time.time < nextDriveRecoveryTime) {
            return true;
        }

        nextDriveRecoveryTime = Time.time + Mathf.Max(0.05f, driveRecoveryInterval);

        if (NavMesh.SamplePosition(driveDestination, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas) &&
            TrySetDrivePath(new Vector3(hit.position.x, transform.position.y, hit.position.z))) {
            return true;
        }

        hasDriveDestination = false;
        return false;
    }

    bool TryBeginObstacleAvoidance()
    {
        if (!enableObstacleAvoidance || Time.time < lastObstacleDetectionTime + obstacleDetectionCooldown) {
            return false;
        }

        // NavMesh가 활성 상태일 때는 NavMesh 경로 자체가 장애물을 피해가므로 SphereCast 불필요
        // SphereCast가 주변 벽·가구를 오탐지해 불필요한 정지·회전을 유발하는 것을 방지
        if (HasActiveNavMeshAgent()) {
            return false;
        }

        if (!TryGetForwardObstacle(out _)) {
            return false;
        }

        lastObstacleDetectionTime = Time.time;
        StopMovement();

        float turnAngle = Random.Range(
            Mathf.Max(5f, Mathf.Min(avoidanceTurnAngleMin, avoidanceTurnAngleMax)),
            Mathf.Max(avoidanceTurnAngleMin, avoidanceTurnAngleMax)
        );
        int turnDirection = preferRightTurnOnAvoidance ? 1 : -1;
        obstacleAvoidanceTargetRotation = Quaternion.Euler(0f, transform.eulerAngles.y + turnDirection * turnAngle, 0f);
        SetState(RobotState.AvoidObstacle, avoidanceTurnDuration);
        return true;
    }

    bool TryGetForwardObstacle(out RaycastHit closestHit)
    {
        closestHit = default;

        if (!enableObstacleAvoidance) {
            return false;
        }

        float radius = Mathf.Max(0.02f, obstacleProbeRadius);
        // 구체 바닥이 바닥면 아래로 내려가지 않도록 최소 높이 보장
        float effectiveHeight = Mathf.Max(obstacleProbeHeight, radius + 0.03f);
        Vector3 origin = transform.position + Vector3.up * effectiveHeight + transform.forward * Mathf.Max(0.02f, radius * 0.25f);
        float maxDistance = Mathf.Max(0.05f, obstacleProbeDistance);
        RaycastHit[] hits = Physics.SphereCastAll(origin, radius, transform.forward, maxDistance, obstacleLayerMask, QueryTriggerInteraction.Ignore);

        float closestDistance = float.MaxValue;
        bool found = false;
        for (int i = 0; i < hits.Length; i++) {
            Collider hitCollider = hits[i].collider;
            if (hitCollider == null) {
                continue;
            }

            if (IsSelfCollider(hitCollider)) {
                continue;
            }

            if (hits[i].distance < closestDistance) {
                closestDistance = hits[i].distance;
                closestHit = hits[i];
                found = true;
            }
        }

        return found;
    }

    bool IsSelfCollider(Collider col)
    {
        if (selfColliders == null) {
            return col.transform == transform || col.transform.IsChildOf(transform);
        }
        for (int i = 0; i < selfColliders.Length; i++) {
            if (selfColliders[i] == col) return true;
        }
        return false;
    }

    void SyncAgentPositionToTransform()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh || !useForwardOnlyDrive) {
            return;
        }

        agent.nextPosition = transform.position;
    }

    bool SetNavMeshDestination(Vector3 destination)
    {
        if (!HasActiveNavMeshAgent()) {
            return false;
        }

        agent.isStopped = false;
        agent.SetDestination(destination);
        return true;
    }

    void WarnMissingNavMesh()
    {
        if (!warnWhenNavMeshUnavailable || hasWarnedAboutMissingNavMesh) {
            return;
        }

        hasWarnedAboutMissingNavMesh = true;
        Debug.LogWarning($"{name}: stable NavMesh mode is enabled, but the robot is not on a valid NavMesh. Bake or build a NavMeshSurface before enabling autonomous movement.");
    }

    Vector3 GetRandomCandidate(Vector3 center)
    {
        if (useRectPatrolArea) {
            return new Vector3(
                center.x + Random.Range(-patrolHalfExtents.x, patrolHalfExtents.x),
                center.y,
                center.z + Random.Range(-patrolHalfExtents.y, patrolHalfExtents.y)
            );
        }

        Vector2 randomCircle = Random.insideUnitCircle * moveRange;
        return center + new Vector3(randomCircle.x, 0f, randomCircle.y);
    }

    void EnsurePhysicsBodyReady()
    {
        if (physicsBody == null) {
            return;
        }

        physicsBody.useGravity = false;
        physicsBody.isKinematic = true;
        physicsBody.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
    }

    void FitColliderToVisualRoot()
    {
        if (!autoFitColliderToVisualRoot || robotCollider == null || visualRoot == null) {
            return;
        }

        Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) {
            return;
        }

        Bounds combinedBounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) {
            combinedBounds.Encapsulate(renderers[i].bounds);
        }

        float fittedRadius = Mathf.Max(minColliderRadius, Mathf.Max(combinedBounds.extents.x, combinedBounds.extents.z) + colliderRadiusPadding);
        Vector3 worldCenter = new Vector3(
            combinedBounds.center.x,
            transform.position.y + Mathf.Max(colliderCenterHeight, fittedRadius * 0.7f),
            combinedBounds.center.z
        );

        robotCollider.center = transform.InverseTransformPoint(worldCenter);
        robotCollider.radius = fittedRadius;
        robotCollider.isTrigger = false;

        if (!syncAgentSizeWithCollider || agent == null) {
            return;
        }

        agent.radius = Mathf.Max(0.12f, fittedRadius * 0.9f);
        agent.height = Mathf.Max(0.2f, combinedBounds.size.y + 0.06f);
        agent.baseOffset = 0f;
    }

    void Update()
    {
        if (!activateOnStart) {
            return;
        }

        if (allowManualDebugControl && Input.GetKeyDown(toggleManualControlKey)) {
            ToggleManualControl();
        }

        if (allowDebugSpeedBoost && Input.GetKeyDown(toggleDebugSpeedBoostKey)) {
            debugSpeedBoostEnabled = !debugSpeedBoostEnabled;
        }

        if (manualControlEnabled) {
            UpdateManualControl();
            return;
        }

        if (useFiniteStateMachine) {
            UpdateStateMachine();
            return;
        }

        if (HasActiveNavMeshAgent()) {
            HandleNavMeshMovement();
            return;
        }

        if (useFallbackMovementWithoutNavMesh) {
            HandleFallbackMovement();
        }
    }

    void ToggleManualControl()
    {
        manualControlEnabled = !manualControlEnabled;

        if (manualControlEnabled) {
            StopMovement();
            SetState(RobotState.Idle);
            return;
        }

        InitializeRobot();
    }

    void UpdateManualControl()
    {
        float deltaTime = Time.deltaTime;
        float turnInput = Input.GetAxisRaw("Horizontal");
        float moveInput = Input.GetAxisRaw("Vertical");

        if (!allowManualReverse) {
            moveInput = Mathf.Clamp01(moveInput);
        }

        Quaternion rotated = Quaternion.RotateTowards(
            transform.rotation,
            transform.rotation * Quaternion.Euler(0f, turnInput * GetEffectiveManualTurnSpeed() * deltaTime, 0f),
            Mathf.Abs(turnInput) * GetEffectiveManualTurnSpeed() * deltaTime
        );

        if (physicsBody != null && physicsBody.isKinematic) {
            physicsBody.MoveRotation(rotated);
        }
        else {
            transform.rotation = rotated;
        }

        if (Mathf.Abs(moveInput) <= 0.001f) {
            SyncAgentPositionToTransform();
            return;
        }

        Vector3 currentPosition = transform.position;
        Vector3 moved = currentPosition + (transform.forward * moveInput * GetEffectiveManualMoveSpeed() * deltaTime);
        Vector3 flattenedMoved = new Vector3(moved.x, currentPosition.y, moved.z);

        if (HasActiveNavMeshAgent()) {
            if (NavMesh.SamplePosition(flattenedMoved, out NavMeshHit hit, manualNavMeshSnapRadius, NavMesh.AllAreas)) {
                flattenedMoved = new Vector3(hit.position.x, currentPosition.y, hit.position.z);
            }
            else {
                SyncAgentPositionToTransform();
                return;
            }
        }

        if (physicsBody != null && physicsBody.isKinematic) {
            physicsBody.MovePosition(flattenedMoved);
        }
        else {
            transform.position = flattenedMoved;
        }

        SyncAgentPositionToTransform();
    }

    string BuildCleanDebugSummary()
    {
        if (manualControlEnabled) {
            return debugSpeedBoostEnabled ? "수동 디버그 조종 중 (5x)" : "수동 디버그 조종 중";
        }

        if (useFiniteStateMachine) {
            if (currentState == RobotState.AvoidObstacle) {
                return debugSpeedBoostEnabled ? "장애물 회피 회전 중 (5x)" : "장애물 회피 회전 중";
            }

            if (currentState == RobotState.DetectionPause || currentState == RobotState.RecordObservation) {
                if (!string.IsNullOrEmpty(lastDetectionLabel)) {
                    return $"{lastDetectionLabel} 감지 ({lastDetectionConfidence * 100f:F0}%)";
                }

                return debugSpeedBoostEnabled ? "감지 후 정지/기록 중 (5x)" : "감지 후 정지/기록 중";
            }
        }

        if (useForwardOnlyDrive && hasDrivePath) {
            return debugSpeedBoostEnabled
                ? $"경로 추종 중 (5x) ({drivePathCornerIndex + 1}/{Mathf.Max(1, drivePathCorners.Count)})"
                : $"경로 추종 중 ({drivePathCornerIndex + 1}/{Mathf.Max(1, drivePathCorners.Count)})";
        }

        if (useForwardOnlyDrive && hasDriveDestination) {
            return debugSpeedBoostEnabled ? "경로 복구 재시도 중 (5x)" : "경로 복구 재시도 중";
        }

        if (hasFallbackDestination) {
            return debugSpeedBoostEnabled ? "Fallback 이동 중 (5x)" : "Fallback 이동 중";
        }

        if (HasActiveNavMeshAgent()) {
            return debugSpeedBoostEnabled ? "다음 목적지 대기 중 (5x)" : "다음 목적지 대기 중";
        }

        return debugSpeedBoostEnabled ? "대기 중 (5x)" : "대기 중";
    }

    float GetEffectiveMoveSpeed()
    {
        return fallbackMoveSpeed * CurrentSpeedMultiplier;
    }

    float GetEffectiveTurnSpeed()
    {
        return fallbackTurnSpeed * CurrentSpeedMultiplier;
    }

    float GetEffectiveManualMoveSpeed()
    {
        return manualMoveSpeed * CurrentSpeedMultiplier;
    }

    float GetEffectiveManualTurnSpeed()
    {
        return manualTurnSpeed * CurrentSpeedMultiplier;
    }

    string BuildDebugSummary()
    {
        if (manualControlEnabled) {
            return "수동 디버그 조종 중";
        }

        if (useFiniteStateMachine) {
            if (currentState == RobotState.AvoidObstacle) {
                return "장애물 회피 회전 중";
            }

            if (currentState == RobotState.DetectionPause || currentState == RobotState.RecordObservation) {
                if (!string.IsNullOrEmpty(lastDetectionLabel)) {
                    return $"{lastDetectionLabel} 감지 ({lastDetectionConfidence * 100f:F0}%)";
                }

                return "감지 후 정지/기록 중";
            }
        }

        if (useForwardOnlyDrive && hasDrivePath) {
            return $"경로 추종 중 ({drivePathCornerIndex + 1}/{Mathf.Max(1, drivePathCorners.Count)})";
        }

        if (useForwardOnlyDrive && hasDriveDestination) {
            return "경로 회복 재시도 중";
        }

        if (hasFallbackDestination) {
            return "Fallback 이동 중";
        }

        if (HasActiveNavMeshAgent()) {
            return "새 목적지 대기 중";
        }

        return "대기 중";
    }
}
