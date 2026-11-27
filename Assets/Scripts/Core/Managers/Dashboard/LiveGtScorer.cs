using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 대시보드 실행 중 GT 비교와 실시간 지표(V2 검증 방식).
/// - 디텍터가 입력 프레임을 잡은 그 프레임에만 같은 카메라 행렬로 GT 를 렌더(추론 시점 GT), readback 은 비동기, 픽셀 비교는 작업 스레드
/// - 정의는 .tmp/eval/v1_summary.py 와 같음: 보임 = GT 0.25% 이상, IoU 는 보인 추론 평균, precision/recall 은 보인 추론 픽셀 합산,
///   오탐률 = GT 0 인 추론 중 예측이 있는 비율, 화면 FPS = 1000/평균 프레임 ms, 1% low = 1000/p99 프레임 ms, 지연 = 캡처→표시(프레임 끝)
/// - 감지율 = 액체마다 화면 사각형 안에 예측∩GT 가 0.1% 이상인 추론이 한 번이라도 있으면 감지
/// GT 는 가구·헷갈리는 물체의 깊이를 먼저 그려 가려진 액체 픽셀을 뺀다(occludeGt, 정지 이미지 데이터 생성 GT 와는 별개).
/// </summary>
[DisallowMultipleComponent]
public sealed class LiveGtScorer : MonoBehaviour
{
    public const float VisibleRatio = 0.0025f, LiquidHitRatio = 0.001f;

    public sealed class Metrics
    {
        public int inferences, visible, empty, falsePositives, liquids, liquidsDetected, liquidsSeen, liquidsSeenDetected;
        public double iouMean = double.NaN, iouMedian = double.NaN, precision = double.NaN, recall = double.NaN, fpRate = double.NaN;
        public double firstDetectS = double.NaN, fpsMean = double.NaN, fpsLow1 = double.NaN, inferPerSec = double.NaN, latencyMean = double.NaN, latencyP95 = double.NaN, durationS;
        /// <summary>시뮬레이션 시간 기준(배속 반복용). firstDetectS 도 시뮬레이션 초</summary>
        public double simDurationS, inferPerSimSec = double.NaN, latencySimMean = double.NaN, timeScale = 1;
        /// <summary>시간 일관성 필터 지표(같은 추론에서 확정되지 않은 예측은 없는 것으로 봄). filterOn = 그 회차에 필터가 로봇·화면을 제한했는지</summary>
        public double iouMeanF = double.NaN, fpRateF = double.NaN, firstDetectSF = double.NaN;
        /// <summary>오탐 사건률(A1 기준: 예측 0.25% 이상이고 GT 0 이거나 예측의 50% 이상이 GT 밖) = 사건 수 / 채점된 추론 수</summary>
        public double fpEventRate = double.NaN, fpEventRateF = double.NaN;
        public int fpEvents, fpSaved; public bool filterOn;
        /// <summary>탐지 확정: 맞음(확정에 쓴 추론의 예측이 정답 액체와 겹침, 화면 0.1% 이상) / 틀림, 맞은 확정으로 찾은 액체 수,
        /// 틀린·맞은 확정으로 멈춘 시간(시뮬 s), 접근 후 취소 수·취소까지 쓴 시간(시뮬 s)</summary>
        public int confirmsCorrect, confirmsFalse, confirmedLiquids, approachCancels;
        public double falseStopS, correctStopS, cancelTimeS;
        public ObjectExposureResult[] objects = Array.Empty<ObjectExposureResult>();
        public int objectFrames;
        public double ConfirmedLiquidRate => liquids > 0 ? confirmedLiquids / (double)liquids : double.NaN;
        public double FirstDetectDelayF => double.IsNaN(firstDetectSF) || double.IsNaN(firstDetectS) ? double.NaN : firstDetectSF - firstDetectS;
        /// <summary>감지율(전체 액체 기준)</summary>
        public double DetectRate => liquids > 0 ? liquidsDetected / (double)liquids : double.NaN;
        /// <summary>감지율(로봇 카메라에 한 번이라도 보인 액체 기준 — 액체 GT 가 화면 0.25% 이상인 추론이 1회 이상)</summary>
        public double DetectRateSeen => liquidsSeen > 0 ? liquidsSeenDetected / (double)liquidsSeen : double.NaN;
    }

    sealed class Rec
    {
        public int id, captureId, w, h; public double tCapture, tDone = -1, tDisplay = -1, sCapture, sDisplay = -1;   // t* = 실제 초, s* = 시뮬레이션 초
        public byte[] gt; public Color32[] pred; public RectInt[] rects;
        public bool hasPred, detected; public volatile bool scored;
        public int gtPx = -1, predPx = -1, tp; public int[] tpIn, gtIn;
        public bool confirmed, hasPt, fpEvent, rgbPending; public Vector3 floorPt, camPos; public byte[] rgb; public double lumPred = double.NaN;
        public bool objectPending;
        public byte[] objectMask, exposedObjects;
        public List<(byte id, int pixels)> objectOverlap;
    }

    // ── 오탐 이미지 저장 ──
    [Tooltip("비어 있지 않으면 오탐 추론의 원본·예측·정답 이미지를 이 폴더에 저장(회차당 최대 MaxFpPerRun 장)")]
    public string fpDir = "";
    public string fpTag = "run";
    public string lightingLabel = "";
    public const int MaxFpPerRun = 30;
    public const float FpMinPredRatio = 0.0025f;
    sealed class FpItem { public Rec r; public Color32[] pred; public byte[] gt, rgb; }
    readonly System.Collections.Concurrent.ConcurrentQueue<FpItem> fpQueue = new System.Collections.Concurrent.ConcurrentQueue<FpItem>();
    readonly List<string> fpRows = new List<string>();
    int fpSaved, fpWrites;
    TemporalLiquidFilter filter;

    // ── 탐지 확정 기록(PredictionDecisionController) ──
    sealed class ConfirmRec { public int[] ids; public double stopS = double.NaN; }
    readonly List<ConfirmRec> confirms = new List<ConfirmRec>();
    int approachCancels; double cancelTimeS;

    /// <summary>탐지 확정 1건 기록(확정에 쓴 추론 captureId 들). 반환 = 번호(정지 시간 기록용)</summary>
    public int RecordConfirmation(List<int> captureIds)
    {
        if (!Running) return -1;
        confirms.Add(new ConfirmRec { ids = captureIds.ToArray() });
        return confirms.Count - 1;
    }
    public void SetConfirmStop(int index, double simSeconds) { if (index >= 0 && index < confirms.Count) confirms[index].stopS = simSeconds; }
    public void AddApproachCancel(double simSeconds) { if (!Running) return; approachCancels++; cancelTimeS += simSeconds; }

    // ── 프레임·추론 로그(선택) ──
    [Tooltip("켜면 End 때 logDir 에 frame_log.csv(프레임마다)·infer_log.csv(추론마다) 저장")]
    public bool writeLogs;
    public string logDir = "";
    BasicRobotNavMovement logRobot;
    struct FrameRow { public double t; public float dtMs; public bool inferEnabled, busy, robotDetected, robotProxPause; public float ts; public int recs; }
    readonly List<FrameRow> frameRows = new List<FrameRow>(120000);

    [Tooltip("켜면 가구·헷갈리는 물체에 가려진 액체 픽셀을 GT 에서 뺀다(깊이 비교). 정지 이미지 데이터 생성 GT 와는 무관")]
    public bool occludeGt = true;
    Material gtOccMat;
    readonly List<Renderer> occluders = new List<Renderer>();
    double nextOccScan;

    RobotViewSegmentationSentisDetector det;
    RobotDownCameraController camCtrl;
    Camera cam;
    Material gtMat, outlineMat;
    RenderTexture gtRT, gtViewRT;
    ObjectExposureCounter objectCounter;
    readonly List<Rec> recs = new List<Rec>(4096);
    readonly List<float> frameMs = new List<float>(100000);
    readonly List<GameObject> liquids = new List<GameObject>();
    bool[] liquidHit, liquidSeen;
    Rec shown;
    double t0, tEnd, s0, sEnd;
    static double SimNow => Time.timeAsDouble;
    /// <summary>시뮬레이션 시간 기준 경과(배속이면 실제보다 빠름)</summary>
    public float SimElapsed => Running ? (float)(SimNow - s0) : (float)(sEnd - s0);
    int pendingAsync;
    bool prevSourceMask; RobotViewSegmentationSentisConfig cfgTouched;

    public bool Running { get; private set; }
    public float Elapsed => Running ? (float)(Now - t0) : (float)(tEnd - t0);
    public bool ShowGtOutline { get; set; }
    public RenderTexture GtViewTexture => gtViewRT;
    public Material OutlineMaterial => outlineMat;
    public IReadOnlyList<GameObject> Liquids => liquids;
    public bool LiquidDetected(int i) => liquidHit != null && i >= 0 && i < liquidHit.Length && liquidHit[i];

    // 실시간 표시용
    public double LiveIoU { get; private set; } = double.NaN;
    public float LiveFps { get; private set; }
    public float LiveInferPerSec { get; private set; }
    public float LiveLatencyMs { get; private set; } = float.NaN;
    readonly Queue<double> doneTimes = new Queue<double>();
    float fpsAcc; int fpsN;

    static readonly int GTMaskTexId = Shader.PropertyToID("_GTMaskTex"), GTUseMaskId = Shader.PropertyToID("_GTUseMask"), MaskTexId = Shader.PropertyToID("_MaskTex");
    static double Now => Time.realtimeSinceStartupAsDouble;

    public void Begin(RobotViewSegmentationSentisDetector detector, RobotDownCameraController cameraController, BasicRobotNavMovement robot = null)
    {
        if (Running) End();
        det = detector; camCtrl = cameraController; logRobot = robot; frameRows.Clear();
        if (det == null || camCtrl == null || camCtrl.CaptureCamera == null || camCtrl.targetTexture == null) { Debug.LogWarning("[LiveGtScorer] 디텍터/카메라 없음"); return; }
        cam = camCtrl.CaptureCamera;
        if (gtMat == null) { var s = Shader.Find("Hidden/LiquidGroundTruthMask"); if (s != null) gtMat = new Material(s); }
        if (outlineMat == null) { var s = Shader.Find("Hidden/VerifyGtOutline"); if (s != null) outlineMat = new Material(s); }
        if (gtOccMat == null) { var s = Shader.Find("Hidden/LiquidGroundTruthMaskOccluded"); if (s != null) gtOccMat = new Material(s); else Debug.LogWarning("[LiveGtScorer] 가림 GT 셰이더 없음 → 깊이 비교 없이 채점"); }
        nextOccScan = 0;
        if (gtMat == null) { Debug.LogWarning("[LiveGtScorer] GT 셰이더 없음"); return; }
        int W = camCtrl.targetTexture.width, H = camCtrl.targetTexture.height;
        if (gtRT == null || gtRT.width != W || gtRT.height != H || gtRT.depth == 0) { Release(); gtRT = NewRT(W, H); gtViewRT = NewRT(W, H); }
        if (objectCounter == null) objectCounter = new ObjectExposureCounter();
        objectCounter.Begin(W, H);
        // 예측 마스크를 원본 해상도로(GT 와 같은 크기). 끝나면 되돌림
        cfgTouched = det.config;
        if (cfgTouched != null) { prevSourceMask = cfgTouched.generateSourceResolutionMaskTexture; cfgTouched.generateSourceResolutionMaskTexture = true; }
        recs.Clear(); frameMs.Clear(); doneTimes.Clear(); shown = null;
        liquids.Clear();
        try { foreach (var g in GameObject.FindGameObjectsWithTag("Liquid")) if (g != null && g.activeInHierarchy) liquids.Add(g); } catch (UnityException) { }
        liquids.Sort((a, b) => string.CompareOrdinal(a.name, b.name) != 0 ? string.CompareOrdinal(a.name, b.name) : a.transform.position.x.CompareTo(b.transform.position.x));
        liquidHit = new bool[liquids.Count]; liquidSeen = new bool[liquids.Count];
        LiveIoU = double.NaN; LiveLatencyMs = float.NaN; LiveFps = 0f; LiveInferPerSec = 0f; fpsAcc = 0f; fpsN = 0;
        filter = TemporalLiquidFilter.Instance;
        if (filter != null) { filter.Bind(det, cam); filter.ResetHistory(); }
        fpSaved = 0; fpRows.Clear(); while (fpQueue.TryDequeue(out _)) { }
        confirms.Clear(); approachCancels = 0; cancelTimeS = 0;
        det.InferenceInputCaptured += OnCaptured;
        det.SegmentationUpdated += OnUpdated;
        t0 = Now; s0 = SimNow; Running = true;
    }

    public Metrics End()
    {
        if (!Running) return Compute(true);
        Running = false; tEnd = Now; sEnd = SimNow;
        if (det != null) { det.InferenceInputCaptured -= OnCaptured; det.SegmentationUpdated -= OnUpdated; }
        if (cfgTouched != null) { cfgTouched.generateSourceResolutionMaskTexture = prevSourceMask; cfgTouched = null; }
        return Compute(true);
    }

    /// <summary>점수 계산이 끝나지 않은 비동기 작업을 잠깐 기다린 뒤 End</summary>
    public IEnumerator EndAsync(Action<Metrics> done)
    {
        bool wasRunning = Running;
        if (wasRunning) { Running = false; tEnd = Now; sEnd = SimNow; if (det != null) { det.InferenceInputCaptured -= OnCaptured; det.SegmentationUpdated -= OnUpdated; } }
        float limit = Time.realtimeSinceStartup + 3f;
        while ((pendingAsync > 0 || PendingScores()) && Time.realtimeSinceStartup < limit) yield return null;
        yield return null;
        while ((!fpQueue.IsEmpty || fpWrites > 0) && Time.realtimeSinceStartup < limit + 5f) { ProcessFpQueue(8); yield return null; }
        if (cfgTouched != null) { cfgTouched.generateSourceResolutionMaskTexture = prevSourceMask; cfgTouched = null; }
        if (writeLogs && !string.IsNullOrEmpty(logDir)) WriteLogs();
        WriteFpLog();
        done?.Invoke(Compute(true));
    }

    static readonly System.Globalization.CultureInfo CI = System.Globalization.CultureInfo.InvariantCulture;
    static string D(double v, string f = "F4") => double.IsNaN(v) ? "" : v.ToString(f, CI);

    void WriteLogs()
    {
        try
        {
            System.IO.Directory.CreateDirectory(logDir);
            var enc = new System.Text.UTF8Encoding(false);
            using (var w = new System.IO.StreamWriter(System.IO.Path.Combine(logDir, "frame_log.csv"), false, enc))
            {
                w.WriteLine("time,frame_ms,infer_enabled,det_busy,robot_detected,robot_prox_pause,time_scale,captures");
                foreach (var f in frameRows) w.WriteLine(D(f.t) + "," + D(f.dtMs, "F3") + "," + (f.inferEnabled ? 1 : 0) + "," + (f.busy ? 1 : 0) + "," + (f.robotDetected ? 1 : 0) + "," + (f.robotProxPause ? 1 : 0) + "," + D(f.ts, "F2") + "," + f.recs);
            }
            using (var w = new System.IO.StreamWriter(System.IO.Path.Combine(logDir, "infer_log.csv"), false, enc))
            {
                w.WriteLine("id,capture_id,t_capture,t_done,t_display,latency_ms,done_ms,gt_px,pred_px,tp,detected,scored,sim_capture,latency_sim_ms");
                foreach (var r in recs)
                    w.WriteLine(r.id + "," + r.captureId + "," + D(r.tCapture) + "," + (r.tDone >= 0 ? D(r.tDone) : "") + "," + (r.tDisplay >= 0 ? D(r.tDisplay) : "") + "," + (r.tDisplay >= 0 ? D((r.tDisplay - r.tCapture) * 1000, "F1") : "") + "," + (r.tDone >= 0 ? D((r.tDone - r.tCapture) * 1000, "F1") : "") + "," + r.gtPx + "," + r.predPx + "," + r.tp + "," + (r.detected ? 1 : 0) + "," + (r.scored ? 1 : 0) + "," + D(r.sCapture) + "," + (r.sDisplay >= 0 ? D((r.sDisplay - r.sCapture) * 1000, "F1") : ""));
            }
        }
        catch (Exception e) { Debug.LogWarning("[LiveGtScorer] 로그 저장 실패: " + e.Message); }
    }

    bool PendingScores() { for (int i = Mathf.Max(0, recs.Count - 8); i < recs.Count; i++) if (recs[i].hasPred && recs[i].gt != null && !recs[i].scored) return true; return false; }

    Metrics Compute(bool includeObjects = false)
    {
        var m = new Metrics { durationS = (Running ? Now : tEnd) - t0, simDurationS = (Running ? SimNow : sEnd) - s0, liquids = liquids.Count };
        if (includeObjects && objectCounter != null) m.objects = objectCounter.NewResults();
        m.timeScale = m.durationS > 0 ? m.simDurationS / m.durationS : 1;
        var ious = new List<double>(); var lat = new List<double>(); var latSim = new List<double>();
        long sTp = 0, sPred = 0, sGt = 0; int doneN = 0;
        double first = double.NaN, firstF = double.NaN;
        var iousF = new List<double>(); int fpF = 0, evF = 0;
        for (int i = 0; i < recs.Count; i++)
        {
            var r = recs[i];
            if (r.tDisplay >= 0) lat.Add((r.tDisplay - r.tCapture) * 1000.0);
            if (r.sDisplay >= 0) latSim.Add((r.sDisplay - r.sCapture) * 1000.0);
            if (!r.scored) continue;
            doneN++;
            int px = r.w * r.h;
            if (r.gtPx == 0) { m.empty++; if (r.predPx > 0) m.falsePositives++; if (r.predPx > 0 && r.confirmed) fpF++; }
            if (r.fpEvent) { m.fpEvents++; if (r.confirmed) evF++; }
            if (includeObjects && r.exposedObjects != null)
            {
                m.objectFrames++;
                foreach (byte id in r.exposedObjects) m.objects[id - 1].exposures++;
                if (r.fpEvent && r.objectOverlap != null)
                {
                    int winner = 0, max = 0;
                    foreach (var (id, pixels) in r.objectOverlap)
                        if (pixels > max) { winner = id; max = pixels; }
                    if (winner != 0) m.objects[winner - 1].falsePositives++;
                }
            }
            if (r.gtPx >= VisibleRatio * px)
            {
                m.visible++;
                int u = r.predPx + r.gtPx - r.tp; double iou = u > 0 ? r.tp / (double)u : 0.0; ious.Add(iou);
                iousF.Add(r.confirmed ? iou : 0.0);   // 확정 안 된 예측은 없는 것 → IoU 0
                sTp += r.tp; sPred += r.predPx; sGt += r.gtPx;
            }
            if (double.IsNaN(first) && r.detected && r.tp > 0) first = r.sCapture;   // 시뮬레이션 초(1배속이면 실제와 같음)
            if (double.IsNaN(firstF) && r.detected && r.confirmed && r.tp > 0) firstF = r.sCapture;
        }
        m.inferences = doneN;
        if (iousF.Count > 0) m.iouMeanF = Mean(iousF);
        if (m.empty > 0) m.fpRateF = fpF / (double)m.empty;
        m.firstDetectSF = firstF;
        if (doneN > 0) { m.fpEventRate = m.fpEvents / (double)doneN; m.fpEventRateF = evF / (double)doneN; }
        m.fpSaved = fpSaved; m.filterOn = TemporalLiquidFilter.Active;
        // 탐지 확정 채점: 확정에 쓴 추론 중 하나라도 예측∩정답이 화면 0.1% 이상이면 맞음, 그 액체를 '확정으로 찾음'
        var byId = new Dictionary<int, Rec>();
        foreach (var r in recs) byId[r.captureId] = r;
        var found = new HashSet<int>();
        var confirmationPixels = includeObjects ? new int[m.objects.Length + 1] : null;
        foreach (var c in confirms)
        {
            bool ok = false;
            foreach (var id in c.ids)
            {
                if (!byId.TryGetValue(id, out var r) || !r.scored) continue;
                int need = Mathf.Max(1, (int)(LiquidHitRatio * r.w * r.h));
                if (r.tp >= need) ok = true;
                if (r.tpIn != null) for (int k = 0; k < r.tpIn.Length; k++) if (r.tpIn[k] >= need) found.Add(k);
            }
            double st = double.IsNaN(c.stopS) ? 0 : c.stopS;
            if (ok) { m.confirmsCorrect++; m.correctStopS += st; }
            else
            {
                m.confirmsFalse++; m.falseStopS += st;
                if (confirmationPixels == null || m.objects.Length == 0) continue;
                Array.Clear(confirmationPixels, 0, confirmationPixels.Length);
                foreach (var id in c.ids)
                    if (byId.TryGetValue(id, out var r) && r.scored && r.objectOverlap != null)
                        foreach (var (objectId, pixels) in r.objectOverlap) confirmationPixels[objectId] += pixels;
                int winner = 0;
                for (int i = 1; i < confirmationPixels.Length; i++)
                    if (confirmationPixels[i] > confirmationPixels[winner]) winner = i;
                if (winner != 0) m.objects[winner - 1].falseConfirmations++;
            }
        }
        m.confirmedLiquids = found.Count;
        m.approachCancels = approachCancels; m.cancelTimeS = cancelTimeS;
        if (ious.Count > 0) { m.iouMean = Mean(ious); m.iouMedian = Pct(ious, 50); }
        if (sPred > 0) m.precision = sTp / (double)sPred;
        if (sGt > 0) m.recall = sTp / (double)sGt;
        if (m.empty > 0) m.fpRate = m.falsePositives / (double)m.empty;
        m.firstDetectS = first;
        for (int i = 0; i < (liquidHit?.Length ?? 0); i++)
        {
            if (liquidHit[i]) m.liquidsDetected++;
            if (liquidSeen[i]) { m.liquidsSeen++; if (liquidHit[i]) m.liquidsSeenDetected++; }
        }
        if (frameMs.Count > 0)
        {
            double s = 0; foreach (var f in frameMs) s += f;
            m.fpsMean = 1000.0 / (s / frameMs.Count);
            var fl = new List<double>(frameMs.Count); foreach (var f in frameMs) fl.Add(f);
            m.fpsLow1 = 1000.0 / Pct(fl, 99);
        }
        if (m.durationS > 0) m.inferPerSec = doneN / m.durationS;
        if (m.simDurationS > 0) m.inferPerSimSec = doneN / m.simDurationS;
        if (lat.Count > 0) { m.latencyMean = Mean(lat); m.latencyP95 = Pct(lat, 95); }
        if (latSim.Count > 0) m.latencySimMean = Mean(latSim);
        return m;
    }

    static double Mean(List<double> x) { double s = 0; foreach (var v in x) s += v; return s / x.Count; }
    static double Pct(List<double> x, double p)
    {
        var a = x.ToArray(); Array.Sort(a);
        double k = (a.Length - 1) * p / 100.0; int f = (int)Math.Floor(k), c = Math.Min(a.Length - 1, f + 1);
        return a[f] + (a[c] - a[f]) * (k - f);
    }

    void Update()
    {
        if (!fpQueue.IsEmpty) ProcessFpQueue(2);
        if (!Running) return;
        float dt = Time.unscaledDeltaTime;
        frameMs.Add(dt * 1000f);
        if (writeLogs)
            frameRows.Add(new FrameRow
            {
                t = Now - t0, dtMs = dt * 1000f, inferEnabled = det != null && det.IsInferenceEnabled, busy = det != null && det.IsBusy,
                robotDetected = logRobot != null && logRobot.IsLiquidCurrentlyDetected, robotProxPause = logRobot != null && logRobot.IsInProximityPause, ts = Time.timeScale, recs = recs.Count
            });
        fpsAcc += dt; fpsN++;
        if (fpsAcc >= 0.5f) { LiveFps = fpsN / fpsAcc; fpsAcc = 0f; fpsN = 0; }
        double now = Now;
        while (doneTimes.Count > 0 && now - doneTimes.Peek() > 2.0) doneTimes.Dequeue();
        LiveInferPerSec = doneTimes.Count / 2f;
    }

    void LateUpdate()
    {
        if (!Running || !ShowGtOutline || gtViewRT == null) return;
        RenderGt(gtViewRT);   // 표시 중인 화면 기준 GT(외곽선 표시용, 측정과 무관)
    }

    static RenderTexture NewRT(int w, int h)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
        rt.Create(); return rt;
    }

    void Release()
    {
        if (gtRT != null) { gtRT.Release(); Destroy(gtRT); gtRT = null; }
        if (gtViewRT != null) { gtViewRT.Release(); Destroy(gtViewRT); gtViewRT = null; }
    }

    void OnDestroy()
    {
        if (det != null) { det.InferenceInputCaptured -= OnCaptured; det.SegmentationUpdated -= OnUpdated; }
        if (cfgTouched != null) cfgTouched.generateSourceResolutionMaskTexture = prevSourceMask;
        objectCounter?.Dispose();
        Release();
    }

    // LiveVerifyRunner.RenderGt 와 같은 셰이더·행렬
    void RenderGt(RenderTexture rt) => RenderGt(rt, occludeGt);

    /// <summary>GT 를 rt 에 렌더. occlude=true 면 가구·헷갈리는 물체 깊이를 먼저 그려 가려진 액체 픽셀을 뺀다</summary>
    public void RenderGt(RenderTexture rt, bool occlude)
    {
        if (cam == null || gtMat == null || rt == null) return;
        occlude &= gtOccMat != null;
        var mat = occlude ? gtOccMat : gtMat;
        int pass = occlude ? 1 : 0;
        var cmd = new CommandBuffer { name = "LiveGtScorer" };
        cmd.SetRenderTarget(rt);
        cmd.ClearRenderTarget(true, true, Color.clear);
        cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, GL.GetGPUProjectionMatrix(cam.projectionMatrix, true));
        if (occlude)
        {
            ScanOccluders();
            foreach (var r in occluders)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || (cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                for (int sm = 0; sm < r.sharedMaterials.Length; sm++) cmd.DrawRenderer(r, gtOccMat, sm, 0);
            }
        }
        foreach (var go in liquids)
        {
            if (go == null || !go.activeInHierarchy) continue;
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled) continue;
                Texture mask = r.GetComponentInParent<FlatLiquidController>() != null && r.sharedMaterial != null ? r.sharedMaterial.GetTexture(MaskTexId) : null;
                if (mask != null) { cmd.SetGlobalTexture(GTMaskTexId, mask); cmd.SetGlobalFloat(GTUseMaskId, 1f); }
                else cmd.SetGlobalFloat(GTUseMaskId, 0f);
                for (int sm = 0; sm < r.sharedMaterials.Length; sm++) cmd.DrawRenderer(r, mat, sm, pass);
            }
        }
        cmd.SetGlobalFloat(GTUseMaskId, 0f);
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Dispose();
    }

    /// <summary>가리는 물체 = 가구(FurnitureManager.Spawned) + 헷갈리는 물체(HardNegativeObject). 1초마다 다시 모음</summary>
    void ScanOccluders()
    {
        double now = Now;
        if (now < nextOccScan) return;
        nextOccScan = now + 1.0;
        occluders.Clear();
        foreach (var fm in FindObjectsByType<FurnitureManager>(FindObjectsSortMode.None))
            foreach (var go in fm.Spawned)
                if (go != null) AddOccluders(go);
        foreach (var n in FindObjectsByType<HardNegativeObject>(FindObjectsSortMode.None))
            if (n != null) AddOccluders(n.gameObject);
        foreach (var c in FindObjectsByType<ClutterObject>(FindObjectsSortMode.None))
            if (c != null) AddOccluders(c.gameObject);
    }

    void AddOccluders(GameObject root)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            if ((r is MeshRenderer || r is SkinnedMeshRenderer) && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly && !r.CompareTag("Liquid")) occluders.Add(r);
    }

    public int OccluderCount => occluders.Count;

    // 액체마다 화면 사각형(텍스처 행 = 아래부터)
    RectInt[] LiquidRects(int w, int h)
    {
        var a = new RectInt[liquids.Count];
        for (int i = 0; i < liquids.Count; i++)
        {
            var go = liquids[i]; a[i] = new RectInt(0, 0, 0, 0);
            if (go == null) continue;
            bool any = false; Bounds b = default;
            foreach (var r in go.GetComponentsInChildren<Renderer>(false)) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            if (!any) continue;
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f; bool front = false;
            for (int c = 0; c < 8; c++)
            {
                var p = new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                var v = cam.WorldToViewportPoint(p);
                if (v.z <= 0.01f) continue;
                front = true;
                x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
            }
            if (!front) continue;
            int ix0 = Mathf.Clamp(Mathf.FloorToInt(x0 * w) - 2, 0, w), ix1 = Mathf.Clamp(Mathf.CeilToInt(x1 * w) + 2, 0, w);
            int iy0 = Mathf.Clamp(Mathf.FloorToInt(y0 * h) - 2, 0, h), iy1 = Mathf.Clamp(Mathf.CeilToInt(y1 * h) + 2, 0, h);
            if (ix1 > ix0 && iy1 > iy0) a[i] = new RectInt(ix0, iy0, ix1 - ix0, iy1 - iy0);
        }
        return a;
    }

    void OnCaptured()
    {
        if (!Running || gtRT == null) return;
        RenderGt(gtRT);
        var r = new Rec { id = recs.Count, captureId = det.LastCaptureId, w = gtRT.width, h = gtRT.height, tCapture = Now - t0, sCapture = SimNow - s0, rects = LiquidRects(gtRT.width, gtRT.height), camPos = cam.transform.position };
        recs.Add(r);
        var objectTarget = objectCounter?.Render(cam);
        if (objectTarget != null)
        {
            pendingAsync++; r.objectPending = true;
            AsyncGPUReadback.Request(objectTarget, 0, TextureFormat.R8, q =>
            {
                pendingAsync--;
                if (!q.hasError)
                {
                    var src = q.GetData<byte>();
                    r.objectMask = new byte[src.Length];
                    src.CopyTo(r.objectMask);
                }
                r.objectPending = false;
                TryScore(r);
            });
        }
        // 오탐 이미지용 원본(저장 한도 전까지만, 채점 뒤 반납)
        if (!string.IsNullOrEmpty(fpDir) && fpSaved < MaxFpPerRun && camCtrl.targetTexture != null)
        {
            pendingAsync++; r.rgbPending = true;
            AsyncGPUReadback.Request(camCtrl.targetTexture, 0, TextureFormat.RGBA32, q =>
            {
                pendingAsync--;
                if (!q.hasError) { var src = q.GetData<byte>(); var a = new byte[src.Length]; src.CopyTo(a); r.rgb = a; }
                r.rgbPending = false;
                TryScore(r);
            });
        }
        pendingAsync++;
        AsyncGPUReadback.Request(gtRT, 0, TextureFormat.R8, q =>
        {
            pendingAsync--;
            if (q.hasError) return;
            var src = q.GetData<byte>(); r.gt = new byte[src.Length]; src.CopyTo(r.gt);
            TryScore(r);
        });
        // 오래된 기록의 큰 배열 반납
        if (recs.Count > 10)
        {
            var old = recs[recs.Count - 10];
            old.objectMask = null;
            if (old.scored || !old.hasPred) { old.pred = null; old.gt = null; old.rgb = null; }
        }
    }

    void OnUpdated(RobotViewSegmentationResult res)
    {
        if (!Running) return;
        Rec r = null;
        for (int i = recs.Count - 1; i >= 0 && i >= recs.Count - 6; i--) if (recs[i].captureId == det.LatestResultCaptureId) { r = recs[i]; break; }
        if (r == null || r.hasPred) return;
        r.tDone = Now - t0;
        r.detected = res != null && res.isDetected;
        if (filter != null) { r.confirmed = filter.Evaluate(res); r.hasPt = filter.LastHasPoint; r.floorPt = filter.LastPoint; }
        else r.confirmed = res != null && res.HasLiquid;
        var tex = res != null ? res.maskTexture : null;
        if (tex != null && tex.width == r.w && tex.height == r.h)
        {
            var raw = tex.GetRawTextureData<Color32>();
            r.pred = new Color32[raw.Length]; raw.CopyTo(r.pred);
        }
        else r.pred = null;   // 해상도가 다르면(설정 변경 직후) 채점하지 않음
        r.hasPred = true;
        shown = r;
        doneTimes.Enqueue(Now);
        StartCoroutine(MarkDisplayed(r));
        TryScore(r);
    }

    readonly WaitForEndOfFrame eof = new WaitForEndOfFrame();
    IEnumerator MarkDisplayed(Rec r) { yield return eof; r.tDisplay = Now - t0; r.sDisplay = SimNow - s0; LiveLatencyMs = (float)((r.tDisplay - r.tCapture) * 1000.0); }

    void TryScore(Rec r)
    {
        if (r.scored || !r.hasPred || r.gt == null || r.rgbPending || r.objectPending) return;
        if (r.pred == null) { r.gt = null; r.objectMask = null; return; }   // 채점 불가(해상도 다름) — 대기 목록에서 뺌
        var pred = r.pred; var gt = r.gt; var rgb = r.rgb; int w = r.w, h = r.h; var rects = r.rects;
        var objectMask = r.objectMask;
        r.objectMask = null;
        int objectSlots = (objectCounter?.Count ?? 0) + 1;
        Task.Run(() =>
        {
            int pp = 0, gg = 0, tp = 0; var tin = new int[rects.Length]; var gin = new int[rects.Length];
            var exposed = objectMask != null ? new bool[objectSlots] : null;
            var overlap = objectMask != null ? new int[objectSlots] : null;
            for (int y = 0; y < h; y++)
            {
                int a = y * w, b = (h - 1 - y) * w;   // pred: 아래부터, GT readback: 위아래 반대
                for (int x = 0; x < w; x++)
                {
                    bool p = pred[a + x].a > 0, g = gt[b + x] > 127;
                    if (objectMask != null)
                    {
                        byte id = objectMask[b + x];
                        if (id != 0 && id < objectSlots)
                        {
                            exposed[id] = true;
                            if (p && !g) overlap[id]++;
                        }
                    }
                    if (p) pp++;
                    if (!g) continue;
                    gg++; if (p) tp++;
                    for (int k = 0; k < rects.Length; k++)
                    {
                        var rc = rects[k];
                        if (x >= rc.xMin && x < rc.xMax && y >= rc.yMin && y < rc.yMax) { gin[k]++; if (p) tin[k]++; }
                    }
                }
            }
            if (exposed != null)
            {
                var ids = new List<byte>();
                for (int i = 1; i < exposed.Length; i++)
                {
                    if (exposed[i]) ids.Add((byte)i);
                    if (overlap[i] == 0) continue;
                    if (r.objectOverlap == null) r.objectOverlap = new List<(byte, int)>();
                    r.objectOverlap.Add(((byte)i, overlap[i]));
                }
                r.exposedObjects = ids.Count == 0 ? Array.Empty<byte>() : ids.ToArray();
            }
            r.predPx = pp; r.gtPx = gg; r.tp = tp; r.tpIn = tin; r.gtIn = gin;
            // 오탐 사건(A1): 예측 면적 0.25% 이상이면서 GT 0 이거나 예측의 50% 이상이 GT 밖
            r.fpEvent = pp >= FpMinPredRatio * w * h && (gg == 0 || (pp - tp) * 2 >= pp);
            if (rgb != null && rgb.Length >= w * h * 4 && pp > 0)
            {
                double ls = 0; int ln = 0;
                for (int i = 0; i < w * h; i += 2) if (pred[i].a > 0) { int o = i * 4; ls += 0.2126 * rgb[o] + 0.7152 * rgb[o + 1] + 0.0722 * rgb[o + 2]; ln++; }
                if (ln > 0) r.lumPred = ls / ln / 255.0;
            }
            if (r.fpEvent && rgb != null) fpQueue.Enqueue(new FpItem { r = r, pred = pred, gt = gt, rgb = rgb });
            int seenNeed = Mathf.Max(1, (int)(VisibleRatio * w * h));
            for (int k = 0; k < gin.Length; k++) if (gin[k] >= seenNeed) liquidSeen[k] = true;
            if (gg >= VisibleRatio * w * h) LiveIoU = (pp + gg - tp) > 0 ? tp / (double)(pp + gg - tp) : 0.0;
            else LiveIoU = double.NaN;
            int need = Mathf.Max(1, (int)(LiquidHitRatio * w * h));
            for (int k = 0; k < tin.Length; k++) if (tin[k] >= need) liquidHit[k] = true;
            r.scored = true;
        });
    }

    // ── 오탐 이미지·기록 ─────────────────────────────────────────────
    const string FpHeader = "run,file,infer_id,sim_s,reason,confirmed,pred_px,gt_px,tp,outside_ratio,object_kind,object_name,object_dist_m,robot_dist_m,floor_x,floor_z,lighting,pred_luminance";

    void ProcessFpQueue(int max)
    {
        for (int k = 0; k < max && fpQueue.TryDequeue(out var it); k++)
        {
            if (fpSaved >= MaxFpPerRun || string.IsNullOrEmpty(fpDir)) continue;
            var r = it.r; int w = r.w, h = r.h;
            fpSaved++;
            string file = fpTag + "_" + fpSaved.ToString("000") + ".png";
            var near = NearestObject(r);
            float robotDist = r.hasPt ? new Vector2(r.floorPt.x - r.camPos.x, r.floorPt.z - r.camPos.z).magnitude : float.NaN;
            string reason = r.gtPx == 0 ? "gt0" : "outside50";
            double outside = r.predPx > 0 ? (r.predPx - r.tp) / (double)r.predPx : double.NaN;
            fpRows.Add(fpTag + "," + file + "," + r.id + "," + D(r.sCapture, "F2") + "," + reason + "," + (r.confirmed ? 1 : 0) + "," + r.predPx + "," + r.gtPx + "," + r.tp + "," + D(outside, "F3") + "," +
                       near.kind + "," + near.name + "," + (float.IsNaN(near.dist) ? "" : near.dist.ToString("F2", CI)) + "," + (float.IsNaN(robotDist) ? "" : robotDist.ToString("F2", CI)) + "," +
                       (r.hasPt ? r.floorPt.x.ToString("F2", CI) + "," + r.floorPt.z.ToString("F2", CI) : ",") + ",\"" + lightingLabel.Replace("\"", "'") + "\"," + D(r.lumPred, "F3"));
            string path = System.IO.Path.Combine(fpDir, file);
            var pred = it.pred; var gt = it.gt; var rgb = it.rgb;
            System.Threading.Interlocked.Increment(ref fpWrites);
            Task.Run(() =>
            {
                try
                {
                    // [원본 | 예측(빨강) | 정답(초록)], 행 = 아래부터(pred·rgb), GT readback 은 위아래 반대
                    int W3 = w * 3; var o = new byte[W3 * h * 4];
                    for (int y = 0; y < h; y++)
                    {
                        int gy = (h - 1 - y) * w;
                        for (int x = 0; x < w; x++)
                        {
                            int i = y * w + x, s = i * 4;
                            byte cr = rgb[s], cg = rgb[s + 1], cb = rgb[s + 2];
                            int d0 = (y * W3 + x) * 4, d1 = d0 + w * 4, d2 = d1 + w * 4;
                            o[d0] = cr; o[d0 + 1] = cg; o[d0 + 2] = cb; o[d0 + 3] = 255;
                            bool p = pred[i].a > 0, g = gt[gy + x] > 127;
                            o[d1] = p ? (byte)(cr / 3 + 170) : cr; o[d1 + 1] = p ? (byte)(cg / 3) : cg; o[d1 + 2] = p ? (byte)(cb / 3) : cb; o[d1 + 3] = 255;
                            o[d2] = g ? (byte)(cr / 3) : cr; o[d2 + 1] = g ? (byte)(cg / 3 + 170) : cg; o[d2 + 2] = g ? (byte)(cb / 3) : cb; o[d2 + 3] = 255;
                        }
                    }
                    var png = ImageConversion.EncodeArrayToPNG(o, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, (uint)W3, (uint)h);
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    System.IO.File.WriteAllBytes(path, png);
                }
                catch (Exception e) { Debug.LogWarning("[LiveGtScorer] 오탐 이미지 저장 실패: " + e.Message); }
                finally { System.Threading.Interlocked.Decrement(ref fpWrites); }
            });
        }
    }

    /// <summary>예측 중심의 바닥 위치에서 가장 가까운 헷갈리는 물체·가구(0.5m 이내), 없으면 벽 근처(0.3m)/바닥·기타</summary>
    (string kind, string name, float dist) NearestObject(Rec r)
    {
        if (!r.hasPt) return ("투영 실패", "", float.NaN);
        var p = new Vector2(r.floorPt.x, r.floorPt.z);
        string bk = "", bn = ""; float bd = float.MaxValue;
        void Try(string kind, string name, GameObject go)
        {
            foreach (var rd in go.GetComponentsInChildren<Renderer>(false))
            {
                var b = rd.bounds;
                float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x), dz = Mathf.Max(b.min.z - p.y, 0f, p.y - b.max.z);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < bd) { bd = d; bk = kind; bn = name; }
            }
        }
        foreach (var n in FindObjectsByType<HardNegativeObject>(FindObjectsSortMode.None)) if (n != null && n.gameObject.activeInHierarchy) Try(n.kind.ToString(), n.name.Replace("(Clone)", ""), n.gameObject);
        foreach (var fm in FindObjectsByType<FurnitureManager>(FindObjectsSortMode.None)) foreach (var g in fm.Spawned) if (g != null && g.activeInHierarchy) Try("가구", g.name.Replace("(Clone)", ""), g);
        foreach (var c in FindObjectsByType<ClutterObject>(FindObjectsSortMode.None)) if (c != null && c.gameObject.activeInHierarchy) Try("잡동사니:" + c.Kind, c.label, c.gameObject);
        if (bd <= 0.5f) return (bk, bn, bd);
        var fl = FindAnyObjectByType<FloorManager>();
        if (fl != null && fl.floorRenderer != null)
        {
            var b = fl.floorRenderer.bounds;
            float edge = Mathf.Min(Mathf.Min(p.x - b.min.x, b.max.x - p.x), Mathf.Min(p.y - b.min.z, b.max.z - p.y));
            if (edge < 0.3f) return ("벽 근처", "", Mathf.Max(0f, edge));
        }
        return ("바닥·기타", bn, bd < float.MaxValue ? bd : float.NaN);
    }

    void WriteFpLog()
    {
        if (string.IsNullOrEmpty(fpDir) || fpRows.Count == 0) return;
        try
        {
            System.IO.Directory.CreateDirectory(fpDir);
            string f = System.IO.Path.Combine(fpDir, "fp_log.csv");
            var enc = new System.Text.UTF8Encoding(false);
            if (!System.IO.File.Exists(f)) System.IO.File.WriteAllText(f, FpHeader + "\n", enc);
            System.IO.File.AppendAllText(f, string.Join("\n", fpRows) + "\n", enc);
        }
        catch (Exception e) { Debug.LogWarning("[LiveGtScorer] fp_log 저장 실패: " + e.Message); }
    }

    /// <summary>회차 도중 지표(결과 화면·시뮬레이션 화면 '지금까지')</summary>
    public Metrics Snapshot() => Compute();
}
