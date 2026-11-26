using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 로봇 판단을 모델 예측으로만(예측 기반 모드):
///   시간 일관성 필터가 확정한 감지 → 예측 영역 중심의 바닥 투영점 P 로 감속 접근 → P 까지 0.45m 이내이거나 P 가 화면 아래쪽(뷰포트 y 0.25 미만)이면 정지
///   → 다음 추론 3회 중 2회 이상이 P 에서 0.3m 이내로 확정되면 탐지 확정(정지 후 재개), 아니면 취소하고 경로 복귀.
///   확정·취소한 자리 0.5m 이내는 다시 판단하지 않음. 정답(GT)은 쓰지 않음(맞음/틀림 채점은 LiveGtScorer).
/// 정답 기반 모드(이전 방식)에서는 로봇의 실제 액체 근접 정지를 그대로 쓰고, 확정 순간만 같은 방식으로 기록.
/// </summary>
[DisallowMultipleComponent]
public sealed class PredictionDecisionController : MonoBehaviour
{
    public static PredictionDecisionController Instance { get; private set; }

    public float stopDistance = 0.45f, sameSpotRadius = 0.3f, handledRadius = 0.5f, approachTimeoutS = 8f, holdSettleS = 0.05f, holdTimeoutS = 1.5f, bottomViewportY = 0.25f;
    public int observeCount = 3, observeNeed = 2;

    public bool Running { get; private set; }
    public bool PredictionMode { get; private set; }
    public string PhaseLabel => phase == Phase.Approach ? "접근 중" : phase == Phase.Hold ? "재관찰 중" : "";

    enum Phase { Idle, Approach, Hold }
    Phase phase;
    SimulationDashboard dash;
    RobotViewSegmentationSentisDetector det;
    BasicRobotNavMovement robot;
    LiveGtScorer scorer;
    Vector3 P; float approachStart, holdStart; int obsSeen, obsHit; float lastConf;
    readonly List<int> obsIds = new List<int>();
    readonly Queue<int> recentIds = new Queue<int>();
    readonly List<Vector3> handled = new List<Vector3>();
    int openConfirm = -1; float openConfirmAt;
    bool prevDetected, prevProximityStop = true;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; Unsub(); }

    public void Begin(SimulationDashboard d, bool predictionMode)
    {
        End();
        dash = d; det = d.segmentationDetector; robot = d.robotMovement; scorer = d.Scorer;
        if (det == null || robot == null) return;
        PredictionMode = predictionMode;
        phase = Phase.Idle; handled.Clear(); recentIds.Clear(); obsIds.Clear(); openConfirm = -1; prevDetected = false;
        // 예측 기반이면 정답 위치 기반 근접 감속·정지를 끔(끝나면 되돌림)
        prevProximityStop = robot.enableProximityLiquidStop;
        robot.enableProximityLiquidStop = !predictionMode;
        det.SegmentationUpdated += OnResult;
        Running = true;
    }

    public void End()
    {
        if (!Running) return;
        Running = false;
        Unsub();
        if (phase != Phase.Idle && robot != null) { CloseCancel(); robot.CancelPredictionApproach(); }
        CloseConfirm();
        if (robot != null) robot.enableProximityLiquidStop = prevProximityStop;
        phase = Phase.Idle;
    }

    void Unsub() { if (det != null) det.SegmentationUpdated -= OnResult; }

    bool NearHandled(Vector3 p)
    {
        foreach (var h in handled) if (XZ(h, p) <= handledRadius) return true;
        return false;
    }

    static float XZ(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    void OnResult(RobotViewSegmentationResult res)
    {
        if (!Running || det == null) return;
        int id = det.LatestResultCaptureId;
        recentIds.Enqueue(id); while (recentIds.Count > 6) recentIds.Dequeue();
        var f = TemporalLiquidFilter.Instance;
        bool conf; Vector3 p; bool hasPt;
        if (f != null)
        {
            bool c = f.Evaluate(res);
            hasPt = f.LastHasPoint; p = f.LastPoint;
            conf = TemporalLiquidFilter.Active ? c : (res != null && res.HasLiquid && hasPt);
        }
        else { conf = false; p = default; hasPt = false; }
        if (!PredictionMode || robot == null || robot.IsLiquidCurrentlyDetected) return;
        if (res != null) lastConf = res.confidence;

        switch (phase)
        {
            case Phase.Idle:
                if (conf && hasPt && !NearHandled(p) && robot.BeginPredictionApproach(p))
                { phase = Phase.Approach; P = p; approachStart = Time.time; }
                break;
            case Phase.Approach:
                if (conf && hasPt && XZ(p, P) <= handledRadius) { P = p; robot.UpdatePredictionTarget(P); }
                break;
            case Phase.Hold:
                if (Time.time - holdStart < holdSettleS) break;
                obsSeen++; obsIds.Add(id);
                if (conf && hasPt && XZ(p, P) <= sameSpotRadius) obsHit++;
                if (obsHit >= observeNeed) Confirm();
                else if (obsSeen >= observeCount) Cancel();
                break;
        }
    }

    void Update()
    {
        if (!Running || robot == null) return;
        bool detectedNow = robot.IsLiquidCurrentlyDetected;
        // 정답 기반 모드: 로봇이 감지로 멈추는 순간을 확정으로 기록(최근 추론 3개로 맞음/틀림 채점)
        if (!PredictionMode && detectedNow && !prevDetected && scorer != null)
        {
            var ids = new List<int>(recentIds); if (ids.Count > 3) ids = ids.GetRange(ids.Count - 3, 3);
            openConfirm = scorer.RecordConfirmation(ids); openConfirmAt = Time.time;
        }
        if (!detectedNow && prevDetected) CloseConfirm();
        prevDetected = detectedNow;
        if (!PredictionMode) return;

        if (phase == Phase.Approach)
        {
            if (!robot.IsPredictionApproachActive) { CloseCancel(); phase = Phase.Idle; handled.Add(P); return; }   // 갇힘 복구 등으로 중단
            var cam = dash != null && dash.robotDownCamera != null ? dash.robotDownCamera.CaptureCamera : null;
            float vy = cam != null ? cam.WorldToViewportPoint(P).y : 1f;
            if (XZ(robot.transform.position, P) <= stopDistance || vy < bottomViewportY)
            {
                robot.HoldForObservation();
                phase = Phase.Hold; holdStart = Time.time; obsSeen = 0; obsHit = 0; obsIds.Clear();
                if (dash.simulationManager != null) dash.simulationManager.RefreshRobotViewAnalysisNow();
            }
            else if (Time.time - approachStart > approachTimeoutS) Cancel();
        }
        else if (phase == Phase.Hold && Time.time - holdStart > holdTimeoutS) Cancel();
    }

    void Confirm()
    {
        robot.ConfirmPredictedDetection(P, lastConf);
        if (scorer != null) { openConfirm = scorer.RecordConfirmation(new List<int>(obsIds)); openConfirmAt = holdStart; }
        handled.Add(P);
        phase = Phase.Idle;
        prevDetected = true;
        dash?.simulationPanel?.AddLog("예측 탐지 확정 @ (" + P.x.ToString("F1") + ", " + P.z.ToString("F1") + ")");
    }

    void Cancel()
    {
        CloseCancel();
        robot.CancelPredictionApproach();
        handled.Add(P);
        phase = Phase.Idle;
    }

    void CloseCancel() { if (scorer != null) scorer.AddApproachCancel(Time.time - approachStart); }

    void CloseConfirm()
    {
        if (openConfirm >= 0 && scorer != null) scorer.SetConfirmStop(openConfirm, Time.time - openConfirmAt);
        openConfirm = -1;
    }
}
