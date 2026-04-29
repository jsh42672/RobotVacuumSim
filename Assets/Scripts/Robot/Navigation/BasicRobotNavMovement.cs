using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

[RequireComponent(typeof(NavMeshAgent))]
public class BasicRobotNavMovement : MonoBehaviour
{
    [Header("Activation")]
    public bool moveOnStart = true;

    [Header("Patrol Area")]
    public Transform patrolCenter;
    public bool useRectPatrolArea = true;
    public Vector2 patrolHalfExtents = new Vector2(3.5f, 3.5f);
    public float patrolRadius = 4f;
    public float minTargetDistance = 1f;
    public float arrivalDistance = 0.25f;
    public float repathDelay = 0.2f;
    public float navMeshSampleRadius = 2f;

    [Header("Coverage Bias")]
    public bool preferLessVisitedTargets = true;
    public int targetCandidateCount = 28;
    public int maxVisitedPoints = 90;
    public float visitedPointRadius = 1.1f;
    public float visitedPenaltyWeight = 4f;
    public float travelDistanceReward = 0.18f;
    public float visitedRecordInterval = 0.6f;
    public float visitedRecordMinDistance = 0.45f;
    public bool drawVisitedGizmos = true;

    [Header("Agent")]
    public bool autoWarpToNearestNavMesh = true;
    public float initialWarpRadius = 3f;
    public bool stopWhenNavMeshMissing = true;
    public bool useHighQualityAgentAvoidance = true;
    public bool tuneAgentForNarrowPassages = true;
    public float narrowPassageAgentRadius = 0.16f;
    public float narrowPassageAgentHeight = 0.22f;
    public float narrowPassageStoppingDistance = 0.03f;

    [Header("Forward Obstacle Avoidance")]
    public bool enableForwardObstacleAvoidance = true;
    public LayerMask obstacleLayerMask = ~0;
    public float obstacleProbeHeight = 0.16f;
    public float obstacleProbeRadius = 0.13f;
    public float obstacleProbeDistance = 0.55f;
    public float obstacleProbeInterval = 0.08f;
    public bool ignoreLiquidTagAsObstacle = true;
    public string liquidTagToIgnore = "Liquid";

    [Header("Avoidance Target")]
    public float avoidanceForwardDistance = 0.45f;
    public float avoidanceSideStepDistance = 0.48f;
    public float avoidanceBackStepDistance = 0.35f;
    public float avoidanceSampleRadius = 0.8f;
    public float avoidanceTargetMinDistance = 0.25f;
    public bool pickRandomTargetIfAvoidanceFails = true;

    [Header("Manual Debug Control")]
    public bool allowManualDebugControl = true;
    public KeyCode toggleManualControlKey = KeyCode.F5;
    public float manualMoveSpeed = 1.2f;
    public float manualTurnSpeed = 160f;
    public float manualNavMeshSnapRadius = 0.45f;
    public bool allowManualReverse = true;
    public bool keepManualControlOnNavMesh = true;
    public bool manualAvoidsForwardObstacles = true;

    [Header("Liquid Contact Detection")]
    public bool enableLiquidContactDetection = true;
    public string liquidTag = "Liquid";
    public LayerMask liquidContactLayerMask = ~0;
    public Vector3 liquidContactCheckOffset = new Vector3(0f, 0.025f, 0f);
    public float liquidContactCheckRadius = 0.12f;
    public float liquidContactCheckInterval = 0.05f;
    public float liquidRendererBoundsPadding = 0.015f;
    public string liquidDetectedMessage = "액체 감지 됨";
    public float liquidMessageDuration = 0.5f;
    public Color liquidMessageColor = new Color(0.15f, 0.85f, 1f, 0.95f);
    public Vector2 liquidMessageAnchoredPosition = new Vector2(0f, -82f);
    public int liquidMessageFontSize = 34;

    [Header("Debug")]
    public bool drawTargetGizmo = true;
    public bool drawObstacleProbeGizmo = true;
    public bool drawLiquidContactGizmo = true;
    public bool logWarnings = true;

    private NavMeshAgent agent;
    private Collider[] selfColliders;
    private Vector3 currentTarget;
    private bool hasTarget;
    private float nextRepathTime;
    private float nextObstacleProbeTime;
    private RaycastHit lastObstacleHit;
    private bool hasLastObstacleHit;
    private bool warnedMissingNavMesh;
    private bool manualControlEnabled;
    private readonly Collider[] liquidContactBuffer = new Collider[32];
    private Text liquidDetectedText;
    private float nextLiquidContactCheckTime;
    private float liquidMessageHideTime;
    private bool liquidCurrentlyDetected;
    private readonly List<Vector3> visitedPoints = new List<Vector3>();
    private float nextVisitedRecordTime;
    private Vector3 lastVisitedRecordPosition;
    private bool hasVisitedRecordPosition;

    public bool IsManualControlEnabled => manualControlEnabled;
    public bool IsLiquidCurrentlyDetected => liquidCurrentlyDetected;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    void Start()
    {
        CacheSelfColliders();
        PrepareAgent();
        RecordVisitedPoint(transform.position, force: true);

        if (moveOnStart) {
            TryPickNextTarget();
        }
    }

    void Update()
    {
        if (enableLiquidContactDetection) {
            UpdateLiquidContactDetection();
        }

        if (allowManualDebugControl && Input.GetKeyDown(toggleManualControlKey)) {
            ToggleManualControl();
        }

        if (manualControlEnabled) {
            UpdateManualControl();
            return;
        }

        if (!moveOnStart) {
            return;
        }

        if (!HasUsableAgent()) {
            HandleMissingNavMesh();
            return;
        }

        TrackVisitedPosition();

        if (Time.time < nextRepathTime) {
            return;
        }

        if (TryAvoidForwardObstacle()) {
            return;
        }

        if (!hasTarget || HasArrived()) {
            RecordVisitedPoint(transform.position, force: true);
            nextRepathTime = Time.time + repathDelay;
            TryPickNextTarget();
        }
    }

    void OnTriggerEnter(Collider other)
    {
        HandleLiquidColliderContact(other);
    }

    void OnTriggerStay(Collider other)
    {
        HandleLiquidColliderContact(other);
    }

    void OnCollisionEnter(Collision collision)
    {
        HandleLiquidColliderContact(collision.collider);
    }

    void OnCollisionStay(Collision collision)
    {
        HandleLiquidColliderContact(collision.collider);
    }

    [ContextMenu("Pick Next Target")]
    public void PickNextTargetFromInspector()
    {
        PrepareAgent();
        TryPickNextTarget();
    }

    [ContextMenu("Stop Movement")]
    public void StopMovement()
    {
        hasTarget = false;

        if (agent != null && agent.enabled && agent.isOnNavMesh) {
            agent.ResetPath();
            agent.isStopped = true;
        }
    }

    public void ToggleManualControl()
    {
        manualControlEnabled = !manualControlEnabled;

        if (manualControlEnabled) {
            StopMovement();
            return;
        }

        PrepareAgent();
        TryPickNextTarget();
    }

    void PrepareAgent()
    {
        if (agent == null) {
            agent = GetComponent<NavMeshAgent>();
        }

        if (agent == null) {
            return;
        }

        if (!agent.enabled) {
            agent.enabled = true;
        }

        if (agent.isOnNavMesh) {
            agent.isStopped = false;
            ConfigureAgentAvoidance();
            return;
        }

        if (!autoWarpToNearestNavMesh) {
            return;
        }

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, initialWarpRadius, NavMesh.AllAreas)) {
            agent.Warp(hit.position);
            agent.isStopped = false;
            ConfigureAgentAvoidance();
        }
    }

    void ConfigureAgentAvoidance()
    {
        if (agent == null) {
            return;
        }

        if (useHighQualityAgentAvoidance) {
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        }

        if (!tuneAgentForNarrowPassages) {
            return;
        }

        agent.radius = Mathf.Max(0.05f, narrowPassageAgentRadius);
        agent.height = Mathf.Max(agent.radius * 2f, narrowPassageAgentHeight);
        agent.stoppingDistance = Mathf.Max(0f, narrowPassageStoppingDistance);
    }

    bool TryPickNextTarget()
    {
        if (!HasUsableAgent()) {
            return false;
        }

        Vector3 center = patrolCenter != null ? patrolCenter.position : transform.position;
        int attempts = preferLessVisitedTargets ? Mathf.Max(4, targetCandidateCount) : 16;
        Vector3 bestTarget = Vector3.zero;
        float bestScore = float.NegativeInfinity;
        bool hasBestTarget = false;

        for (int attempt = 0; attempt < attempts; attempt++) {
            Vector3 candidate = CreateRandomCandidate(center);

            if (!TrySampleReachableTarget(candidate, out Vector3 sampledTarget)) {
                continue;
            }

            float distance = Vector3.Distance(transform.position, sampledTarget);
            if (distance < minTargetDistance) {
                continue;
            }

            if (!preferLessVisitedTargets) {
                return SetMovementTarget(sampledTarget);
            }

            float score = ScoreTarget(sampledTarget, distance);
            if (score > bestScore) {
                bestScore = score;
                bestTarget = sampledTarget;
                hasBestTarget = true;
            }
        }

        if (hasBestTarget) {
            return SetMovementTarget(bestTarget);
        }

        hasTarget = false;
        return false;
    }

    bool TrySampleReachableTarget(Vector3 candidate, out Vector3 sampledTarget)
    {
        sampledTarget = Vector3.zero;

        if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas)) {
            return false;
        }

        NavMeshPath path = new NavMeshPath();
        if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) {
            return false;
        }

        sampledTarget = hit.position;
        return true;
    }

    float ScoreTarget(Vector3 target, float distanceFromRobot)
    {
        float visitPenalty = CalculateVisitedPenalty(target);
        float distanceReward = distanceFromRobot * travelDistanceReward;
        float smallRandomTieBreaker = Random.value * 0.15f;
        return distanceReward + smallRandomTieBreaker - visitPenalty * visitedPenaltyWeight;
    }

    float CalculateVisitedPenalty(Vector3 target)
    {
        if (visitedPoints.Count == 0) {
            return 0f;
        }

        float radius = Mathf.Max(0.05f, visitedPointRadius);
        float penalty = 0f;

        for (int i = 0; i < visitedPoints.Count; i++) {
            float distance = Vector3.Distance(target, visitedPoints[i]);
            if (distance > radius) {
                continue;
            }

            float closeness = 1f - distance / radius;
            penalty += closeness * closeness;
        }

        return penalty;
    }

    void UpdateManualControl()
    {
        if (!HasUsableAgent()) {
            PrepareAgent();
            if (!HasUsableAgent()) {
                HandleMissingNavMesh();
                return;
            }
        }

        float turnInput = Input.GetAxisRaw("Horizontal");
        float moveInput = Input.GetAxisRaw("Vertical");

        if (!allowManualReverse) {
            moveInput = Mathf.Clamp01(moveInput);
        }

        if (Mathf.Abs(turnInput) > 0.001f) {
            transform.Rotate(0f, turnInput * manualTurnSpeed * Time.deltaTime, 0f, Space.World);
        }

        if (Mathf.Abs(moveInput) <= 0.001f) {
            SyncAgentToTransform();
            return;
        }

        if (manualAvoidsForwardObstacles && moveInput > 0f && TryGetForwardObstacle(out RaycastHit hit)) {
            lastObstacleHit = hit;
            hasLastObstacleHit = true;
            SyncAgentToTransform();
            return;
        }

        Vector3 candidate = transform.position + transform.forward * (moveInput * manualMoveSpeed * Time.deltaTime);

        if (keepManualControlOnNavMesh) {
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit navHit, manualNavMeshSnapRadius, NavMesh.AllAreas)) {
                SyncAgentToTransform();
                return;
            }

            candidate = navHit.position;
        }

        agent.Warp(candidate);
        transform.position = candidate;
        SyncAgentToTransform();
    }

    void UpdateLiquidContactDetection()
    {
        if (Time.time >= nextLiquidContactCheckTime) {
            nextLiquidContactCheckTime = Time.time + Mathf.Max(0.01f, liquidContactCheckInterval);
            liquidCurrentlyDetected = CheckLiquidContactByOverlap() || CheckLiquidContactByRendererBounds();

            if (liquidCurrentlyDetected) {
                ShowLiquidDetectedMessage();
            }
        }

        UpdateLiquidDetectedMessageVisibility();
    }

    void TrackVisitedPosition()
    {
        if (!preferLessVisitedTargets || Time.time < nextVisitedRecordTime) {
            return;
        }

        nextVisitedRecordTime = Time.time + Mathf.Max(0.05f, visitedRecordInterval);
        RecordVisitedPoint(transform.position, force: false);
    }

    void RecordVisitedPoint(Vector3 position, bool force)
    {
        if (!force && hasVisitedRecordPosition &&
            Vector3.Distance(position, lastVisitedRecordPosition) < Mathf.Max(0.05f, visitedRecordMinDistance)) {
            return;
        }

        lastVisitedRecordPosition = position;
        hasVisitedRecordPosition = true;
        visitedPoints.Add(position);

        int limit = Mathf.Max(1, maxVisitedPoints);
        while (visitedPoints.Count > limit) {
            visitedPoints.RemoveAt(0);
        }
    }

    bool CheckLiquidContactByOverlap()
    {
        Vector3 origin = GetLiquidContactCheckOrigin();
        int count = Physics.OverlapSphereNonAlloc(
            origin,
            Mathf.Max(0.02f, liquidContactCheckRadius),
            liquidContactBuffer,
            liquidContactLayerMask,
            QueryTriggerInteraction.Collide
        );

        for (int i = 0; i < count; i++) {
            Collider col = liquidContactBuffer[i];
            if (col == null || IsSelfCollider(col)) {
                continue;
            }

            if (HasTagInHierarchy(col.transform, liquidTag)) {
                return true;
            }
        }

        return false;
    }

    bool CheckLiquidContactByRendererBounds()
    {
        if (string.IsNullOrEmpty(liquidTag)) {
            return false;
        }

        GameObject[] liquids;
        try {
            liquids = GameObject.FindGameObjectsWithTag(liquidTag);
        }
        catch (UnityException) {
            return false;
        }

        Vector3 origin = GetLiquidContactCheckOrigin();
        float radius = Mathf.Max(0.01f, liquidContactCheckRadius);
        float boundsPadding = Mathf.Max(0f, liquidRendererBoundsPadding);

        for (int i = 0; i < liquids.Length; i++) {
            GameObject liquid = liquids[i];
            if (liquid == null || liquid.transform == transform || liquid.transform.IsChildOf(transform)) {
                continue;
            }

            Renderer[] renderers = liquid.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++) {
                Bounds bounds = renderers[r].bounds;
                bounds.Expand(boundsPadding * 2f);
                if (bounds.Contains(origin) || bounds.SqrDistance(origin) <= radius * radius) {
                    return true;
                }
            }
        }

        return false;
    }

    void HandleLiquidColliderContact(Collider other)
    {
        if (!enableLiquidContactDetection || other == null || IsSelfCollider(other)) {
            return;
        }

        if (!HasTagInHierarchy(other.transform, liquidTag)) {
            return;
        }

        liquidCurrentlyDetected = true;
        ShowLiquidDetectedMessage();
    }

    void ShowLiquidDetectedMessage()
    {
        EnsureLiquidDetectedUi();
        liquidMessageHideTime = Time.time + Mathf.Max(0.1f, liquidMessageDuration);

        if (liquidDetectedText != null) {
            liquidDetectedText.text = liquidDetectedMessage;
            liquidDetectedText.color = liquidMessageColor;
            liquidDetectedText.gameObject.SetActive(true);
        }
    }

    void UpdateLiquidDetectedMessageVisibility()
    {
        if (liquidDetectedText == null) {
            return;
        }

        if (Time.time > liquidMessageHideTime) {
            liquidDetectedText.gameObject.SetActive(false);
            liquidCurrentlyDetected = false;
        }
    }

    void EnsureLiquidDetectedUi()
    {
        if (liquidDetectedText != null) {
            return;
        }

        GameObject canvasObject = new GameObject("LiquidDetectedCanvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1200;
        canvasObject.AddComponent<CanvasScaler>();
        canvasObject.AddComponent<GraphicRaycaster>();

        GameObject textObject = new GameObject("LiquidDetectedText");
        textObject.transform.SetParent(canvasObject.transform, false);
        liquidDetectedText = textObject.AddComponent<Text>();
        liquidDetectedText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        liquidDetectedText.fontSize = liquidMessageFontSize;
        liquidDetectedText.fontStyle = FontStyle.Bold;
        liquidDetectedText.alignment = TextAnchor.MiddleCenter;
        liquidDetectedText.color = liquidMessageColor;
        liquidDetectedText.raycastTarget = false;

        RectTransform rect = liquidDetectedText.rectTransform;
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = liquidMessageAnchoredPosition;
        rect.sizeDelta = new Vector2(520f, 70f);
        liquidDetectedText.gameObject.SetActive(false);
    }

    bool TryAvoidForwardObstacle()
    {
        if (!enableForwardObstacleAvoidance || Time.time < nextObstacleProbeTime) {
            return false;
        }

        nextObstacleProbeTime = Time.time + Mathf.Max(0.02f, obstacleProbeInterval);

        if (!TryGetForwardObstacle(out RaycastHit hit)) {
            hasLastObstacleHit = false;
            return false;
        }

        lastObstacleHit = hit;
        hasLastObstacleHit = true;

        if (TryPickAvoidanceTarget()) {
            return true;
        }

        if (pickRandomTargetIfAvoidanceFails) {
            hasTarget = false;
            return TryPickNextTarget();
        }

        StopMovement();
        return true;
    }

    bool TryGetForwardObstacle(out RaycastHit closestHit)
    {
        closestHit = default;

        Vector3 origin = GetObstacleProbeOrigin();
        float radius = Mathf.Max(0.02f, obstacleProbeRadius);
        float distance = Mathf.Max(0.05f, obstacleProbeDistance);
        RaycastHit[] hits = Physics.SphereCastAll(
            origin,
            radius,
            transform.forward,
            distance,
            obstacleLayerMask,
            QueryTriggerInteraction.Ignore
        );

        float closestDistance = float.MaxValue;
        bool found = false;

        for (int i = 0; i < hits.Length; i++) {
            Collider hitCollider = hits[i].collider;
            if (hitCollider == null || IsSelfCollider(hitCollider) || IsIgnoredObstacle(hitCollider)) {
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

    bool TryPickAvoidanceTarget()
    {
        Vector3 origin = transform.position;
        Vector3 forward = FlattenDirection(transform.forward);
        Vector3 right = FlattenDirection(transform.right);

        Vector3[] offsets = {
            right * avoidanceSideStepDistance + forward * avoidanceForwardDistance,
            -right * avoidanceSideStepDistance + forward * avoidanceForwardDistance,
            right * avoidanceSideStepDistance,
            -right * avoidanceSideStepDistance,
            right * avoidanceSideStepDistance - forward * avoidanceBackStepDistance,
            -right * avoidanceSideStepDistance - forward * avoidanceBackStepDistance,
            -forward * Mathf.Max(avoidanceBackStepDistance, 0.35f)
        };

        for (int i = 0; i < offsets.Length; i++) {
            Vector3 candidate = origin + offsets[i];
            if (TrySetAvoidanceCandidate(candidate)) {
                return true;
            }
        }

        return false;
    }

    bool TrySetAvoidanceCandidate(Vector3 candidate)
    {
        if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, avoidanceSampleRadius, NavMesh.AllAreas)) {
            return false;
        }

        Vector3 sampled = hit.position;
        if (Vector3.Distance(transform.position, sampled) < avoidanceTargetMinDistance) {
            return false;
        }

        if (Physics.SphereCast(
            GetObstacleProbeOrigin(),
            Mathf.Max(0.02f, obstacleProbeRadius),
            (sampled - transform.position).normalized,
            out RaycastHit obstacleHit,
            Mathf.Min(Vector3.Distance(transform.position, sampled), obstacleProbeDistance),
            obstacleLayerMask,
            QueryTriggerInteraction.Ignore
        )) {
            if (!IsSelfCollider(obstacleHit.collider) && !IsIgnoredObstacle(obstacleHit.collider)) {
                return false;
            }
        }

        return SetMovementTarget(sampled);
    }

    bool SetMovementTarget(Vector3 target)
    {
        if (!HasUsableAgent()) {
            return false;
        }

        currentTarget = target;
        hasTarget = true;
        agent.isStopped = false;
        agent.SetDestination(currentTarget);
        return true;
    }

    void SyncAgentToTransform()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) {
            return;
        }

        agent.nextPosition = transform.position;
    }

    Vector3 CreateRandomCandidate(Vector3 center)
    {
        if (useRectPatrolArea) {
            return new Vector3(
                center.x + Random.Range(-patrolHalfExtents.x, patrolHalfExtents.x),
                center.y,
                center.z + Random.Range(-patrolHalfExtents.y, patrolHalfExtents.y)
            );
        }

        Vector2 offset = Random.insideUnitCircle * patrolRadius;
        return center + new Vector3(offset.x, 0f, offset.y);
    }

    bool HasArrived()
    {
        if (!HasUsableAgent()) {
            return false;
        }

        if (agent.pathPending) {
            return false;
        }

        float threshold = Mathf.Max(arrivalDistance, agent.stoppingDistance + 0.05f);
        return agent.remainingDistance <= threshold;
    }

    bool HasUsableAgent()
    {
        return agent != null && agent.enabled && agent.isOnNavMesh;
    }

    void CacheSelfColliders()
    {
        selfColliders = GetComponentsInChildren<Collider>(true);
    }

    bool IsSelfCollider(Collider col)
    {
        if (col == null) {
            return false;
        }

        if (selfColliders == null) {
            return col.transform == transform || col.transform.IsChildOf(transform);
        }

        for (int i = 0; i < selfColliders.Length; i++) {
            if (selfColliders[i] == col) {
                return true;
            }
        }

        return false;
    }

    bool IsIgnoredObstacle(Collider col)
    {
        if (!ignoreLiquidTagAsObstacle || col == null || string.IsNullOrWhiteSpace(liquidTagToIgnore)) {
            return false;
        }

        return col.CompareTag(liquidTagToIgnore);
    }

    bool HasTagInHierarchy(Transform start, string tagToFind)
    {
        if (start == null || string.IsNullOrEmpty(tagToFind)) {
            return false;
        }

        Transform current = start;
        while (current != null) {
            if (current.CompareTag(tagToFind)) {
                return true;
            }

            current = current.parent;
        }

        return false;
    }

    Vector3 GetObstacleProbeOrigin()
    {
        float height = Mathf.Max(obstacleProbeHeight, obstacleProbeRadius + 0.03f);
        return transform.position + Vector3.up * height;
    }

    Vector3 GetLiquidContactCheckOrigin()
    {
        return transform.position + liquidContactCheckOffset;
    }

    Vector3 FlattenDirection(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) {
            return transform.forward;
        }

        return direction.normalized;
    }

    void HandleMissingNavMesh()
    {
        if (stopWhenNavMeshMissing) {
            StopMovement();
        }

        if (!logWarnings || warnedMissingNavMesh) {
            return;
        }

        warnedMissingNavMesh = true;
        Debug.LogWarning($"{name}: BasicRobotNavMovement could not find a valid NavMesh. Rebuild the NavMeshSurface and check the floor Plane layer/static settings.");
    }

    void OnDrawGizmosSelected()
    {
        if (!drawTargetGizmo) {
            return;
        }

        Vector3 center = patrolCenter != null ? patrolCenter.position : transform.position;
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.35f);

        if (useRectPatrolArea) {
            Gizmos.DrawCube(center, new Vector3(patrolHalfExtents.x * 2f, 0.02f, patrolHalfExtents.y * 2f));
        }
        else {
            Gizmos.DrawWireSphere(center, patrolRadius);
        }

        if (!hasTarget) {
            return;
        }

        Gizmos.color = Color.cyan;
        Gizmos.DrawSphere(currentTarget, 0.12f);
        Gizmos.DrawLine(transform.position, currentTarget);

        if (!drawObstacleProbeGizmo) {
            return;
        }

        Gizmos.color = hasLastObstacleHit ? Color.red : Color.yellow;
        Vector3 probeOrigin = GetObstacleProbeOrigin();
        Gizmos.DrawWireSphere(probeOrigin, obstacleProbeRadius);
        Gizmos.DrawLine(probeOrigin, probeOrigin + transform.forward * obstacleProbeDistance);

        if (hasLastObstacleHit) {
            Gizmos.DrawSphere(lastObstacleHit.point, 0.08f);
        }

        if (!drawLiquidContactGizmo) {
            return;
        }

        Gizmos.color = liquidCurrentlyDetected ? Color.green : new Color(0f, 1f, 0.4f, 0.45f);
        Gizmos.DrawWireSphere(GetLiquidContactCheckOrigin(), Mathf.Max(0.02f, liquidContactCheckRadius));

        if (!drawVisitedGizmos || visitedPoints.Count == 0) {
            return;
        }

        Gizmos.color = new Color(1f, 0.65f, 0.1f, 0.35f);
        for (int i = 0; i < visitedPoints.Count; i++) {
            Gizmos.DrawWireSphere(visitedPoints[i], 0.12f);
        }
    }
}
