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
/// GT 는 깊이 검사가 없어 가구가 액체를 가리면 GT 가 실제보다 크다(가구 수를 함께 기록).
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
        /// <summary>감지율(전체 액체 기준)</summary>
        public double DetectRate => liquids > 0 ? liquidsDetected / (double)liquids : double.NaN;
        /// <summary>감지율(로봇 카메라에 한 번이라도 보인 액체 기준 — 액체 GT 가 화면 0.25% 이상인 추론이 1회 이상)</summary>
        public double DetectRateSeen => liquidsSeen > 0 ? liquidsSeenDetected / (double)liquidsSeen : double.NaN;
    }

    sealed class Rec
    {
        public int id, captureId, w, h; public double tCapture, tDone = -1, tDisplay = -1, sCapture, sDisplay = -1;   // t* = 실제 초, s* = 시뮬레이션 초
        public byte[] gt; public Color32[] pred; public RectInt[] rects;
        public bool hasPred, scored, detected; public int gtPx = -1, predPx = -1, tp; public int[] tpIn, gtIn;
    }

    // ── 프레임·추론 로그(선택) ──
    [Tooltip("켜면 End 때 logDir 에 frame_log.csv(프레임마다)·infer_log.csv(추론마다) 저장")]
    public bool writeLogs;
    public string logDir = "";
    BasicRobotNavMovement logRobot;
    struct FrameRow { public double t; public float dtMs; public bool inferEnabled, busy, robotDetected, robotProxPause; public float ts; public int recs; }
    readonly List<FrameRow> frameRows = new List<FrameRow>(120000);

    RobotViewSegmentationSentisDetector det;
    RobotDownCameraController camCtrl;
    Camera cam;
    Material gtMat, outlineMat;
    RenderTexture gtRT, gtViewRT;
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
        if (gtMat == null) { Debug.LogWarning("[LiveGtScorer] GT 셰이더 없음"); return; }
        int W = camCtrl.targetTexture.width, H = camCtrl.targetTexture.height;
        if (gtRT == null || gtRT.width != W || gtRT.height != H) { Release(); gtRT = NewRT(W, H); gtViewRT = NewRT(W, H); }
        // 예측 마스크를 원본 해상도로(GT 와 같은 크기). 끝나면 되돌림
        cfgTouched = det.config;
        if (cfgTouched != null) { prevSourceMask = cfgTouched.generateSourceResolutionMaskTexture; cfgTouched.generateSourceResolutionMaskTexture = true; }
        recs.Clear(); frameMs.Clear(); doneTimes.Clear(); shown = null;
        liquids.Clear();
        try { foreach (var g in GameObject.FindGameObjectsWithTag("Liquid")) if (g != null && g.activeInHierarchy) liquids.Add(g); } catch (UnityException) { }
        liquids.Sort((a, b) => string.CompareOrdinal(a.name, b.name) != 0 ? string.CompareOrdinal(a.name, b.name) : a.transform.position.x.CompareTo(b.transform.position.x));
        liquidHit = new bool[liquids.Count]; liquidSeen = new bool[liquids.Count];
        LiveIoU = double.NaN; LiveLatencyMs = float.NaN; LiveFps = 0f; LiveInferPerSec = 0f; fpsAcc = 0f; fpsN = 0;
        det.InferenceInputCaptured += OnCaptured;
        det.SegmentationUpdated += OnUpdated;
        t0 = Now; s0 = SimNow; Running = true;
    }

    public Metrics End()
    {
        if (!Running) return Compute();
        Running = false; tEnd = Now; sEnd = SimNow;
        if (det != null) { det.InferenceInputCaptured -= OnCaptured; det.SegmentationUpdated -= OnUpdated; }
        if (cfgTouched != null) { cfgTouched.generateSourceResolutionMaskTexture = prevSourceMask; cfgTouched = null; }
        return Compute();
    }

    /// <summary>점수 계산이 끝나지 않은 비동기 작업을 잠깐 기다린 뒤 End</summary>
    public IEnumerator EndAsync(Action<Metrics> done)
    {
        bool wasRunning = Running;
        if (wasRunning) { Running = false; tEnd = Now; sEnd = SimNow; if (det != null) { det.InferenceInputCaptured -= OnCaptured; det.SegmentationUpdated -= OnUpdated; } }
        float limit = Time.realtimeSinceStartup + 3f;
        while ((pendingAsync > 0 || PendingScores()) && Time.realtimeSinceStartup < limit) yield return null;
        yield return null;
        if (cfgTouched != null) { cfgTouched.generateSourceResolutionMaskTexture = prevSourceMask; cfgTouched = null; }
        if (writeLogs && !string.IsNullOrEmpty(logDir)) WriteLogs();
        done?.Invoke(Compute());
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

    Metrics Compute()
    {
        var m = new Metrics { durationS = (Running ? Now : tEnd) - t0, simDurationS = (Running ? SimNow : sEnd) - s0, liquids = liquids.Count };
        m.timeScale = m.durationS > 0 ? m.simDurationS / m.durationS : 1;
        var ious = new List<double>(); var lat = new List<double>(); var latSim = new List<double>();
        long sTp = 0, sPred = 0, sGt = 0; int doneN = 0;
        double first = double.NaN;
        for (int i = 0; i < recs.Count; i++)
        {
            var r = recs[i];
            if (r.tDisplay >= 0) lat.Add((r.tDisplay - r.tCapture) * 1000.0);
            if (r.sDisplay >= 0) latSim.Add((r.sDisplay - r.sCapture) * 1000.0);
            if (!r.scored) continue;
            doneN++;
            int px = r.w * r.h;
            if (r.gtPx == 0) { m.empty++; if (r.predPx > 0) m.falsePositives++; }
            if (r.gtPx >= VisibleRatio * px)
            {
                m.visible++;
                int u = r.predPx + r.gtPx - r.tp; ious.Add(u > 0 ? r.tp / (double)u : 0.0);
                sTp += r.tp; sPred += r.predPx; sGt += r.gtPx;
            }
            if (double.IsNaN(first) && r.detected && r.tp > 0) first = r.sCapture;   // 시뮬레이션 초(1배속이면 실제와 같음)
        }
        m.inferences = doneN;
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
        var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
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
        Release();
    }

    // LiveVerifyRunner.RenderGt 와 같은 셰이더·행렬
    void RenderGt(RenderTexture rt)
    {
        var cmd = new CommandBuffer { name = "LiveGtScorer" };
        cmd.SetRenderTarget(rt);
        cmd.ClearRenderTarget(false, true, Color.clear);
        cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, GL.GetGPUProjectionMatrix(cam.projectionMatrix, true));
        foreach (var go in liquids)
        {
            if (go == null || !go.activeInHierarchy) continue;
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled) continue;
                Texture mask = r.GetComponentInParent<FlatLiquidController>() != null && r.sharedMaterial != null ? r.sharedMaterial.GetTexture(MaskTexId) : null;
                if (mask != null) { cmd.SetGlobalTexture(GTMaskTexId, mask); cmd.SetGlobalFloat(GTUseMaskId, 1f); }
                else cmd.SetGlobalFloat(GTUseMaskId, 0f);
                for (int sm = 0; sm < r.sharedMaterials.Length; sm++) cmd.DrawRenderer(r, gtMat, sm, 0);
            }
        }
        cmd.SetGlobalFloat(GTUseMaskId, 0f);
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Dispose();
    }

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
        var r = new Rec { id = recs.Count, captureId = det.LastCaptureId, w = gtRT.width, h = gtRT.height, tCapture = Now - t0, sCapture = SimNow - s0, rects = LiquidRects(gtRT.width, gtRT.height) };
        recs.Add(r);
        pendingAsync++;
        AsyncGPUReadback.Request(gtRT, 0, TextureFormat.R8, q =>
        {
            pendingAsync--;
            if (q.hasError) return;
            var src = q.GetData<byte>(); r.gt = new byte[src.Length]; src.CopyTo(r.gt);
            TryScore(r);
        });
        // 오래된 기록의 큰 배열 반납
        if (recs.Count > 10) { var old = recs[recs.Count - 10]; if (old.scored) { old.pred = null; old.gt = null; } }
    }

    void OnUpdated(RobotViewSegmentationResult res)
    {
        if (!Running) return;
        Rec r = null;
        for (int i = recs.Count - 1; i >= 0 && i >= recs.Count - 6; i--) if (recs[i].captureId == det.LatestResultCaptureId) { r = recs[i]; break; }
        if (r == null || r.hasPred) return;
        r.tDone = Now - t0;
        r.detected = res != null && res.isDetected;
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
        if (r.scored || !r.hasPred || r.gt == null) return;
        if (r.pred == null) { r.gt = null; return; }   // 채점 불가(해상도 다름) — 대기 목록에서 뺌
        var pred = r.pred; var gt = r.gt; int w = r.w, h = r.h; var rects = r.rects;
        Task.Run(() =>
        {
            int pp = 0, gg = 0, tp = 0; var tin = new int[rects.Length]; var gin = new int[rects.Length];
            for (int y = 0; y < h; y++)
            {
                int a = y * w, b = (h - 1 - y) * w;   // pred: 아래부터, GT readback: 위아래 반대
                for (int x = 0; x < w; x++)
                {
                    bool p = pred[a + x].a > 0, g = gt[b + x] > 127;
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
            r.predPx = pp; r.gtPx = gg; r.tp = tp; r.tpIn = tin; r.gtIn = gin;
            int seenNeed = Mathf.Max(1, (int)(VisibleRatio * w * h));
            for (int k = 0; k < gin.Length; k++) if (gin[k] >= seenNeed) liquidSeen[k] = true;
            r.scored = true;
            if (gg >= VisibleRatio * w * h) LiveIoU = (pp + gg - tp) > 0 ? tp / (double)(pp + gg - tp) : 0.0;
            else LiveIoU = double.NaN;
            int need = Mathf.Max(1, (int)(LiquidHitRatio * w * h));
            for (int k = 0; k < tin.Length; k++) if (tin[k] >= need) liquidHit[k] = true;
        });
    }

    /// <summary>회차 도중 지표(결과 화면·시뮬레이션 화면 '지금까지')</summary>
    public Metrics Snapshot() => Compute();
}
