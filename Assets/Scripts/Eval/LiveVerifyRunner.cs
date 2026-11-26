using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// V1 실시간 검증: 주행 중 마스크 정확도(추론 시점·표시 시점)와 부드러움.
/// - 추론 시점: 디텍터가 입력 프레임을 잡은 그 프레임에 같은 카메라 행렬로 GT 를 렌더 → 그 추론의 예측과 비교
/// - 표시 시점: 예측이 화면에 올라가는 프레임(LateUpdate, 로봇 이동 반영 후)에 GT 를 다시 렌더 → 같은 예측과 비교
/// - 교체 직전: 다음 추론 프레임이 잡힌 순간의 GT 와 아직 화면에 남아 있는 예측 비교(가장 오래된 마스크)
/// GT 렌더는 위 시점에만, readback 은 비동기, 픽셀 비교는 작업 스레드. 제품 동작(감지 정지 등)은 바꾸지 않는다.
/// GT 는 깊이 검사가 없으므로 가구 0 개(가림 없음)에서 쓴다.
/// </summary>
[DisallowMultipleComponent]
public sealed class LiveVerifyRunner : MonoBehaviour
{
    public RobotViewSegmentationSentisConfig modelConfig;   // 원본 에셋은 건드리지 않고 사본을 씀
    public int seed = 1001;
    public int liquidCount = 3;
    public float durationSeconds = 180f;
    public string outDir = "outputs/verify/run1";
    public string videoPath = "";     // 비우면 녹화 안 함
    [Tooltip("검증 실행 동안만: 시작 자세에서 로봇 카메라 평균(선형)이 캡처(학습 데이터) 기준 0.1933 이 되게 노출 오프셋을 한 번 맞춤. false = 현재 실시간 설정 그대로")]
    public bool matchCaptureExposure = false;
    [Tooltip("녹화 화면의 마스크 표시 방식(측정은 세 방식 모두 기록)")]
    public MaskDisplayMode displayMode = MaskDisplayMode.GroundWarp;
    [Tooltip("감지 정지(근접 정지) 끄기: 액체가 보이는 이동 표본을 늘릴 때")]
    public bool disableProximityStop = false;
    [Tooltip("헷갈리는 물체(Resources/HardNegatives, 평가 변형) 개수. 액체·로봇과 떨어진 바닥에 종류가 겹치지 않게 놓음(조명 얼룩 제외)")]
    public int hardNegativeCount = 0;
    readonly List<HardNegativeObject> negs = new List<HardNegativeObject>();
    LiquidManager liquidManager; Material warpMat, warpOverlayMat; RenderTexture warpRT; float planeY;
    float evOffset, meterMean = -1f;

    public bool IsDone { get; private set; }
    public string Status { get; private set; } = "init";

    sealed class Rec
    {
        public int captureId, id, w, h, captureFrame, displayFrame = -1;
        public double tCapture, tDone = -1, tDisplay = -1;
        public byte[] gtInfer, gtDisp; public Color32[] pred;
        public bool hasPred, predReady, detected; public float confidence;
        public Matrix4x4 vp; public int warpPx = -1, tpWarp, warpNextPx = -1, tpWarpNext; public bool scoredWarp; public int gtNextPx2 = -1; byte[] unusedGtNext;
        public int gtPx = -1, predPx = -1, tp, gtDispPx = -1, tpDisp, gtNextPx = -1, tpNext, tpNoFlip;
        public bool scoredInfer, scoredDisp;
        public float rx, rz, ryaw, viewMean, viewEv; public int negInView;
        public RobotViewSegmentationSentisDetector.StageTimings tm;
    }
    struct FrameRow { public double t; public float dt, x, z, yaw, agentSpeed; public byte state; public bool inferring, viewUpdated; public int inferDone; }

    RobotViewSegmentationSentisDetector det;
    RobotDownCameraController camCtrl;
    BasicRobotNavMovement robot;
    UnityEngine.AI.NavMeshAgent agent;
    Camera cam;
    Material gtMat;
    RenderTexture gtInferRT, gtDispRT, gtViewRT;
    readonly List<Rec> recs = new List<Rec>(2048);
    readonly List<FrameRow> frames = new List<FrameRow>(80000);
    Rec cur, shown, pendingDisplay;
    readonly Stack<byte[]> bytePool = new Stack<byte[]>();
    readonly Stack<Color32[]> colorPool = new Stack<Color32[]>();
    int pendingAsync, lastRenderCount, frameDoneId = -1;
    bool measuring; double t0;
    readonly StringBuilder events = new StringBuilder();

    static readonly int GTMaskTexId = Shader.PropertyToID("_GTMaskTex"), GTUseMaskId = Shader.PropertyToID("_GTUseMask"), MaskTexId = Shader.PropertyToID("_MaskTex");
    static double Now => Time.realtimeSinceStartupAsDouble;

    IEnumerator Start()
    {
        Directory.CreateDirectory(outDir);
        det = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        camCtrl = FindAnyObjectByType<RobotDownCameraController>();
        robot = FindAnyObjectByType<BasicRobotNavMovement>();
        agent = robot.GetComponent<UnityEngine.AI.NavMeshAgent>();
        var room = FindAnyObjectByType<RoomSizeManager>();
        var dash = FindAnyObjectByType<SimulationDashboard>();
        var setup = FindAnyObjectByType<SetupPanelUI>(FindObjectsInactive.Include);
        gtMat = new Material(Shader.Find("Hidden/LiquidGroundTruthMask"));
        while (!room.IsBakedRoomActive) yield return null;

        det.collectInputDebugStats = false; det.logInputDebugStats = false; det.verboseLogging = false; det.diagnosticLogging = false;
        var cfg = Instantiate(modelConfig); cfg.name = modelConfig.name + "_Runtime";
        cfg.generateSourceResolutionMaskTexture = true;
        det.modelSlots = new[] { new RobotViewSegmentationModelSlot { label = modelConfig.name, config = cfg } };
        if (!det.SwitchModelSlot(0)) { Fail("모델 슬롯 전환 실패"); yield break; }

        Status = "room8";
        dash.SelectRoom8x8();
        float limit = Time.realtimeSinceStartup + 30f;
        while (room.LoadedRoomScene != "Room8" && Time.realtimeSinceStartup < limit) yield return null;
        if (room.LoadedRoomScene != "Room8") { Fail("Room8 로드 실패"); yield break; }
        yield return new WaitForSeconds(1f);
        setup.configuredLiquidCount = liquidCount;
        setup.configuredFurnitureCount = 0;
        setup.selectedSimulationSpeedIndex = 0;
        dash.SelectAllLiquids();
        yield return null;

        UnityEngine.Random.InitState(seed);
        dash.StartConfiguredSimulation();
        dash.SetTopView();
        Status = "start";
        limit = Time.realtimeSinceStartup + 30f;
        while (robot.CurrentStateLabel != "Exploring" && Time.realtimeSinceStartup < limit) yield return null;
        if (robot.CurrentStateLabel != "Exploring") { Fail("주행 시작 실패 state=" + robot.CurrentStateLabel); yield break; }
        if (hardNegativeCount > 0) PlaceHardNegatives(room.CurrentSizeValue);
        yield return new WaitForSeconds(1f);

        cam = camCtrl.CaptureCamera;
        int W = camCtrl.targetTexture.width, H = camCtrl.targetTexture.height;
        gtInferRT = NewRT(W, H); gtDispRT = NewRT(W, H); warpRT = NewRT(W, H); gtViewRT = NewRT(W, H);
        liquidManager = FindAnyObjectByType<LiquidManager>();
        warpMat = MaskGroundWarp.CreateMaterial(true); warpOverlayMat = MaskGroundWarp.CreateMaterial();
        det.keepSyncedFrames = displayMode == MaskDisplayMode.Synced;
        if (disableProximityStop) robot.enableProximityLiquidStop = false;
        if (matchCaptureExposure) CalibrateExposure();
        camCtrl.RenderNow(); meterMean = Meter(); SaveRobotView();
        BuildOverlay();
        WriteMeta(cfg, W, H);
        det.InferenceInputCaptured += OnCaptured;
        det.SegmentationUpdated += OnUpdated;
        lastRenderCount = RobotDownCameraController.RenderCount;
        if (!string.IsNullOrEmpty(videoPath)) StartVideo();
        t0 = Now; measuring = true; Status = "measuring";
        while (Now - t0 < durationSeconds) yield return null;
        measuring = false; Status = "finishing";
        det.InferenceInputCaptured -= OnCaptured;
        det.SegmentationUpdated -= OnUpdated;
        limit = Time.realtimeSinceStartup + 5f;
        while (pendingAsync > 0 && Time.realtimeSinceStartup < limit) yield return null;
        StopVideo();
        WriteLogs();
        Status = "done"; IsDone = true;
    }

    // EvalSetCaptureRunner.EnsureBaseExposure 와 같은 목표(화면 평균 0.1933). 에셋·씬은 바꾸지 않음(Play 종료 때 해제)
    void CalibrateExposure()
    {
        for (int i = 0; i < 8; i++)
        {
            CaptureExposure.Set(0f);
            camCtrl.RenderNow();
            float m = Meter();
            CaptureExposure.AcesEvOffset += m < 0.004f ? 2f : Mathf.Log(0.1933f / m, 2f);
        }
        CaptureExposure.Set(0f);
        evOffset = CaptureExposure.AcesEvOffset;
    }

    Texture2D ReadView()
    {
        var rt = camCtrl.targetTexture;
        var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false, true);
        var a = RenderTexture.active; RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(false, false); RenderTexture.active = a;
        return t;
    }

    float Meter()
    {
        var t = ReadView(); var d = t.GetRawTextureData<byte>(); double s = 0; int n = d.Length / 3;
        for (int i = 0; i < n * 3; i += 3) s += (0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]) / 255.0;
        Destroy(t); return (float)(s / Mathf.Max(1, n));
    }

    void SaveRobotView()
    {
        var t = ReadView(); var px = t.GetPixels();
        for (int i = 0; i < px.Length; i++) px[i] = new Color(Mathf.LinearToGammaSpace(px[i].r), Mathf.LinearToGammaSpace(px[i].g), Mathf.LinearToGammaSpace(px[i].b));
        t.SetPixels(px); t.Apply(); File.WriteAllBytes(Path.Combine(outDir, "robot_view_start.png"), t.EncodeToPNG()); Destroy(t);
    }

    // 헷갈리는 물체: 시드로 종류(서로 다름)·위치·형상을 정함. 액체 0.8m, 로봇 1.0m, 서로 0.8m 이상 떨어뜨림
    void PlaceHardNegatives(float roomSize)
    {
        var prefabs = Resources.LoadAll<HardNegativeObject>("HardNegatives");
        var pool = new List<HardNegativeObject>();
        foreach (var p in prefabs) if (p.kind != HardNegativeKind.LightPatch) pool.Add(p);
        pool.Sort((a, b) => ((int)a.kind).CompareTo((int)b.kind));
        var rng = new System.Random(unchecked(seed * 7919 + 17));
        var liquids = new List<Vector3>();
        foreach (var g in GameObject.FindGameObjectsWithTag("Liquid")) liquids.Add(g.transform.position);
        var fm = FindAnyObjectByType<FloorManager>();
        float floorY = fm != null && fm.floorRenderer != null ? fm.floorRenderer.bounds.max.y : 0f, half = roomSize * 0.5f;
        Vector3 rp = robot.transform.position;
        for (int i = 0; i < hardNegativeCount && pool.Count > 0; i++)
        {
            var prefab = pool[rng.Next(pool.Count)]; pool.Remove(prefab);
            for (int t = 0; t < 200; t++)
            {
                var p = new Vector3((float)(rng.NextDouble() * 2 - 1) * (half - 0.5f), floorY, (float)(rng.NextDouble() * 2 - 1) * (half - 0.5f));
                bool ok = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(rp.x, rp.z)) > 1.0f;
                foreach (var l in liquids) ok &= Vector2.Distance(new Vector2(p.x, p.z), new Vector2(l.x, l.z)) > 0.8f;
                foreach (var n in negs) ok &= Vector2.Distance(new Vector2(p.x, p.z), new Vector2(n.transform.position.x, n.transform.position.z)) > 0.8f;
                if (!ok) continue;
                var obj = Instantiate(prefab, p, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
                obj.Build(rng.Next(1, 1000000), true);
                if (Mathf.Abs(p.x) > half - obj.Radius - 0.05f || Mathf.Abs(p.z) > half - obj.Radius - 0.05f) { obj.gameObject.SetActive(false); Destroy(obj.gameObject); continue; }
                negs.Add(obj); break;
            }
        }
    }

    // 로봇 카메라 시야(2.5m 안, 화면 안)에 있는 헷갈리는 물체 수
    int NegInView()
    {
        int n = 0;
        foreach (var o in negs)
        {
            if (o == null) continue;
            var v = cam.WorldToViewportPoint(o.transform.position);
            if (v.z > 0.05f && v.z < 2.5f && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f) n++;
        }
        return n;
    }

    void Fail(string m) { Status = "error: " + m; Debug.LogError("[LiveVerify] " + m); IsDone = true; }

    static RenderTexture NewRT(int w, int h)
    {
        var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
        rt.Create(); return rt;
    }

    byte[] GetBytes(int n) { lock (bytePool) { if (bytePool.Count > 0) { var b = bytePool.Pop(); if (b.Length == n) return b; } } return new byte[n]; }
    void Put(byte[] b) { if (b != null) lock (bytePool) bytePool.Push(b); }
    Color32[] GetColors(int n) { lock (colorPool) { if (colorPool.Count > 0) { var b = colorPool.Pop(); if (b.Length == n) return b; } } return new Color32[n]; }

    // ── GT 렌더 (LiquidMeshGroundTruthRenderer 와 같은 셰이더·행렬) ──
    void RenderGt(RenderTexture rt)
    {
        var cmd = new CommandBuffer { name = "LiveVerifyGT" };
        cmd.SetRenderTarget(rt);
        cmd.ClearRenderTarget(false, true, Color.clear);
        cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, GL.GetGPUProjectionMatrix(cam.projectionMatrix, true));
        foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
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

    void Readback(RenderTexture rt, Action<byte[]> done)
    {
        pendingAsync++;
        AsyncGPUReadback.Request(rt, 0, TextureFormat.R8, q =>
        {
            pendingAsync--;
            if (q.hasError) return;
            var src = q.GetData<byte>();
            var b = GetBytes(src.Length);
            src.CopyTo(b);
            done(b);
        });
    }

    // ── 디텍터 이벤트 ──
    void OnCaptured()
    {
        if (!measuring) return;
        RenderGt(gtInferRT);
        var prevShown = shown;
        var t = robot.transform;
        var r = new Rec { id = recs.Count, captureId = det.LastCaptureId, w = gtInferRT.width, h = gtInferRT.height, vp = MaskGroundWarp.ViewProj(cam), captureFrame = Time.frameCount, tCapture = Now - t0, rx = t.position.x, rz = t.position.z, ryaw = t.eulerAngles.y };
        r.viewMean = LiveExposureCalibrator.LiveMean; r.viewEv = CaptureExposure.CurrentEv; r.negInView = negs.Count > 0 ? NegInView() : 0;
        recs.Add(r); cur = r;
        if (prevShown != null && prevShown.pred != null && det.LatestResultMaskSnapshot != null && det.LatestResultCaptureId == prevShown.captureId)
        {
            WarpTo(prevShown);
            Readback(warpRT, wb => { if (r.gtInfer != null) ScoreWarpNext(prevShown, wb, r); else pendingWarpNext[r.id] = (prevShown, wb); });
        }
        Readback(gtInferRT, b =>
        {
            r.gtInfer = b;
            if (pendingWarpNext.TryGetValue(r.id, out var pw)) { pendingWarpNext.Remove(r.id); ScoreWarpNext(pw.rec, pw.wb, r); }
            TryScoreInfer(r);
            // 아직 화면에 남아 있던 이전 예측 vs 지금 GT
            if (prevShown != null && prevShown.pred != null)
            {
                var p = prevShown.pred; int w = r.w, h = r.h;
                Task.Run(() => { Score(p, b, w, h, out int pp, out int gg, out int tp, out _); prevShown.tpNext = tp; prevShown.gtNextPx = gg; });
            }
        });
    }

    void OnUpdated(RobotViewSegmentationResult res)
    {
        if (!measuring) return;
        Rec r = null;
        for (int i = recs.Count - 1; i >= 0 && i >= recs.Count - 6; i--) if (recs[i].captureId == det.LatestResultCaptureId) { r = recs[i]; break; }
        if (r == null || r.predReady) return;
        r.tDone = Now - t0; r.predReady = true;
        r.detected = res != null && res.isDetected; r.confidence = res != null ? res.confidence : 0f;
        var tex = res != null ? res.maskTexture : null;
        if (tex != null && tex.width == r.w && tex.height == r.h)
        {
            var raw = tex.GetRawTextureData<Color32>();
            r.pred = GetColors(raw.Length); raw.CopyTo(r.pred); r.hasPred = true;
        }
        if (predImage != null) { predImage.texture = det.LatestResultMaskSnapshot; predImage.enabled = predImage.texture != null; }
        r.tm = det.LastTimings;
        shown = r; pendingDisplay = r; frameDoneId = r.id;
        TryScoreInfer(r);
    }

    readonly Dictionary<int, (Rec rec, byte[] wb)> pendingWarpNext = new Dictionary<int, (Rec, byte[])>();

    // 예측 마스크를 현재 카메라로 옮긴 결과를 warpRT 에 (아래 원점 행 순서)
    void WarpTo(Rec src)
    {
        planeY = liquidManager != null ? liquidManager.SurfaceHeight : 0f;
        MaskGroundWarp.Apply(warpMat, cam, src.vp, planeY, true);
        Graphics.Blit(det.LatestResultMaskSnapshot, warpRT, warpMat);
    }

    void ScoreWarpNext(Rec p, byte[] wb, Rec now)
    {
        int w = now.w, h = now.h; var gt = now.gtInfer;
        Task.Run(() => { ScoreBytes(wb, gt, w, h, out int pp, out int gg, out int tp); p.tpWarpNext = tp; p.warpNextPx = pp; p.gtNextPx2 = gg; });
    }

    static void ScoreBytes(byte[] pred, byte[] gt, int w, int h, out int predPx, out int gtPx, out int tp)
    {
        predPx = gtPx = tp = 0;
        for (int y = 0; y < h; y++)
        {
            int a = y * w, b = (h - 1 - y) * w;
            for (int x = 0; x < w; x++) { bool p = pred[a + x] > 127, g = gt[b + x] > 127; if (p) predPx++; if (g) { gtPx++; if (p) tp++; } }
        }
    }

    void TryScoreInfer(Rec r)
    {
        if (r.scoredInfer || !r.hasPred || r.gtInfer == null) return;
        r.scoredInfer = true;
        Task.Run(() => { Score(r.pred, r.gtInfer, r.w, r.h, out r.predPx, out r.gtPx, out r.tp, out r.tpNoFlip); hud = r; });
    }

    // pred: 텍스처 행(아래부터), GT: readback 행(위아래 반대) → GT 를 뒤집어 비교(기존 FlipTextureY 와 같음)
    static void Score(Color32[] pred, byte[] gt, int w, int h, out int predPx, out int gtPx, out int tp, out int tpNoFlip)
    {
        predPx = gtPx = tp = tpNoFlip = 0;
        for (int y = 0; y < h; y++)
        {
            int a = y * w, b = (h - 1 - y) * w;
            for (int x = 0; x < w; x++)
            {
                bool p = pred[a + x].a > 0, g = gt[b + x] > 127;
                if (p) predPx++;
                if (g) { gtPx++; if (p) tp++; }
                if (p && gt[a + x] > 127) tpNoFlip++;
            }
        }
    }

    void LateUpdate()
    {
        if (!measuring) return;
        // 추론 없이 로봇 화면만 다시 그린 경우(idle 4Hz) 외곽선도 그 화면 기준으로
        bool viewUpdated = RobotDownCameraController.RenderCount != lastRenderCount;
        lastRenderCount = RobotDownCameraController.RenderCount;
        if (viewUpdated && (cur == null || cur.captureFrame != Time.frameCount) && (!string.IsNullOrEmpty(videoPath) || !camCtrl.LiveDisplayActive) && displayMode != MaskDisplayMode.Synced) RenderGt(gtViewRT);
        else if (cur != null && cur.captureFrame == Time.frameCount) Graphics.CopyTexture(gtInferRT, gtViewRT);
        if (shown != null && predImage != null) { MaskGroundWarp.Apply(warpOverlayMat, cam, shown.vp, liquidManager != null ? liquidManager.SurfaceHeight : 0f, displayMode == MaskDisplayMode.GroundWarp); }

        if (pendingDisplay != null)
        {
            var r = pendingDisplay; pendingDisplay = null;
            r.displayFrame = Time.frameCount;
            RenderGt(gtDispRT);
            byte[] warpBytes = null;
            if (det.LatestResultMaskSnapshot != null && det.LatestResultCaptureId == r.captureId)
            {
                WarpTo(r);
                Readback(warpRT, wb => warpBytes = wb);   // GT 리드백보다 먼저 요청 → 먼저 도착
            }
            Readback(gtDispRT, b =>
            {
                r.gtDisp = b;
                if (!r.hasPred) return;
                r.scoredDisp = true;
                var p = r.pred; var wb = warpBytes; int w = r.w, h = r.h;
                Task.Run(() =>
                {
                    Score(p, b, w, h, out _, out r.gtDispPx, out r.tpDisp, out _);
                    if (wb != null) { ScoreBytes(wb, b, w, h, out r.warpPx, out _, out r.tpWarp); r.scoredWarp = true; Put(wb); }
                    Put(b); r.gtDisp = null;
                });
            });
            StartCoroutine(MarkDisplayed(r));
        }

        var t = robot.transform;
        frames.Add(new FrameRow
        {
            t = Now - t0, dt = Time.unscaledDeltaTime, x = t.position.x, z = t.position.z, yaw = t.eulerAngles.y,
            agentSpeed = agent != null ? agent.velocity.magnitude : -1f, state = StateCode(),
            inferring = cur != null && !cur.predReady, viewUpdated = viewUpdated, inferDone = frameDoneId
        });
        frameDoneId = -1;
        // 오래된 기록의 큰 배열 반납
        if (recs.Count > 8)
        {
            var old = recs[recs.Count - 8];
            if (old.pred != null && old != shown) { lock (colorPool) colorPool.Push(old.pred); old.pred = null; }
            if (old.gtInfer != null) { Put(old.gtInfer); old.gtInfer = null; }
        }
        UpdateHud();
    }

    readonly WaitForEndOfFrame eof = new WaitForEndOfFrame();
    IEnumerator MarkDisplayed(Rec r) { yield return eof; r.tDisplay = Now - t0; }

    byte StateCode()
    {
        if (robot.IsInProximityFullStop) return 3;
        if (robot.IsInProximityPause) return 2;
        switch (robot.CurrentStateLabel) { case "Exploring": return 1; case "Detection": case "Action": return 4; default: return 0; }
    }

    // ── 화면 오버레이 ──
    RawImage viewImage, predImage; Text hudText; volatile Rec hud;
    float hudNext; int hudFrames; float hudTime; readonly Queue<double> doneTimes = new Queue<double>();

    RawImage Img(Transform parent, string n, Vector2 amin, Vector2 amax)
    {
        var go = new GameObject(n, typeof(RectTransform)); go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform; rt.anchorMin = amin; rt.anchorMax = amax; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var i = go.AddComponent<RawImage>(); i.raycastTarget = false; return i;
    }

    void BuildOverlay()
    {
        var c = new GameObject("LiveVerifyCanvas").AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 5000;
        Img(c.transform, "bg", Vector2.zero, Vector2.one).color = Color.black;
        float split = (float)Screen.height / Screen.width;   // 왼쪽 정사각형 = 로봇 카메라
        viewImage = Img(c.transform, "robotView", Vector2.zero, new Vector2(split, 1f)); viewImage.texture = camCtrl.targetTexture;
        predImage = Img(c.transform, "pred", Vector2.zero, new Vector2(split, 1f)); predImage.enabled = false;
        var gt = Img(c.transform, "gtOutline", Vector2.zero, new Vector2(split, 1f)); gt.texture = gtViewRT; predImage.material = warpOverlayMat;
        gt.uvRect = new Rect(0f, 1f, 1f, -1f);   // readback 과 같은 이유로 상하 반전
        gt.material = new Material(Shader.Find("Hidden/VerifyGtOutline"));
        var top = FindAnyObjectByType<TopViewCameraController>(FindObjectsInactive.Include);
        if (top != null && top.TargetTexture != null)
        {
            float w = 1f - split, hh = w * Screen.width / Screen.height;   // 정사각형 유지
            var ti = Img(c.transform, "topView", new Vector2(split, 1f - Mathf.Min(1f, hh)), Vector2.one); ti.texture = top.TargetTexture;
        }
        var tgo = new GameObject("hud", typeof(RectTransform)); tgo.transform.SetParent(c.transform, false);
        var trt = (RectTransform)tgo.transform; trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0f, 1f); trt.sizeDelta = new Vector2(520f, 150f); trt.anchoredPosition = new Vector2(10f, -8f);
        hudText = tgo.AddComponent<Text>(); hudText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); hudText.fontSize = 22; hudText.color = Color.white; hudText.raycastTarget = false;
        var sh = tgo.AddComponent<Shadow>(); sh.effectColor = Color.black; sh.effectDistance = new Vector2(2f, -2f);
        Canvas.ForceUpdateCanvases();
    }

    void UpdateHud()
    {
        Texture viewTex = displayMode == MaskDisplayMode.Synced && det.LatestSyncedFrame != null ? det.LatestSyncedFrame : camCtrl.targetTexture;
        if (viewImage.texture != viewTex) viewImage.texture = viewTex;
        hudFrames++; hudTime += Time.unscaledDeltaTime;
        double now = Now - t0;
        if (shown != null && (doneTimes.Count == 0 || shown.tDone > lastDone)) { doneTimes.Enqueue(shown.tDone); lastDone = shown.tDone; }
        while (doneTimes.Count > 0 && now - doneTimes.Peek() > 2.0) doneTimes.Dequeue();
        if (Time.unscaledTime < hudNext) return;
        hudNext = Time.unscaledTime + 0.25f;
        var h = hud;
        string iou = h == null ? "-" : h.gtPx > 0 ? IoU(h.tp, h.predPx, h.gtPx).ToString("F2") + " (표시 " + (h.gtDispPx > 0 ? IoU(h.tpDisp, h.predPx, h.gtDispPx).ToString("F2") : "-") + ")" : h.predPx > 0 ? "오탐" : "액체 없음";
        hudText.text = "FPS " + (hudFrames / Mathf.Max(hudTime, 1e-4f)).ToString("F0") + "\n추론 " + (doneTimes.Count / 2f).ToString("F1") + "/s" +
                       "\n지연 " + (shown != null && shown.tDisplay > 0 ? ((shown.tDisplay - shown.tCapture) * 1000).ToString("F0") : "-") + " ms\nIoU " + iou;
        hudFrames = 0; hudTime = 0f;
    }
    double lastDone = -1;

    static double IoU(int tp, int p, int g) { int u = p + g - tp; return u > 0 ? tp / (double)u : double.NaN; }

    // ── 녹화 (에디터 H.264, 실제 시각으로 타임스탬프) ──
#if UNITY_EDITOR
    UnityEditor.Media.MediaEncoder encoder; RenderTexture vidFull, vidRT; long lastTicks = -1; public int VideoFrames { get; private set; }
    const int VW = 1280, VH = 720;
    void StartVideo()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(videoPath));
        var attrs = new UnityEditor.Media.VideoTrackEncoderAttributes(new UnityEditor.Media.H264EncoderAttributes { gopSize = 30, numConsecutiveBFrames = 0, profile = UnityEditor.VideoEncodingProfile.H264High })
        { frameRate = new UnityEditor.Media.MediaRational(30), width = VW, height = VH, targetBitRate = 8000000 };
        encoder = new UnityEditor.Media.MediaEncoder(videoPath, attrs);
        vidFull = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32); vidFull.Create();
        vidRT = new RenderTexture(VW, VH, 0, RenderTextureFormat.ARGB32); vidRT.Create();
        StartCoroutine(VideoLoop());
    }
    IEnumerator VideoLoop()
    {
        double next = 0;
        while (encoder != null)
        {
            yield return eof;
            if (encoder == null || !measuring) continue;
            double now = Now - t0;
            if (now < next) continue;
            next = Math.Max(next + 1.0 / 30.0, now - 1.0 / 30.0);
            ScreenCapture.CaptureScreenshotIntoRenderTexture(vidFull);
            Graphics.Blit(vidFull, vidRT, new Vector2(1f, -1f), new Vector2(0f, 1f));
            long ticks = (long)(now * 1000.0);
            pendingAsync++;
            AsyncGPUReadback.Request(vidRT, 0, TextureFormat.RGBA32, q =>
            {
                pendingAsync--;
                if (q.hasError || encoder == null || ticks <= lastTicks) return;
                lastTicks = ticks;
                encoder.AddFrame(VW, VH, 0, TextureFormat.RGBA32, q.GetData<byte>(), new UnityEditor.Media.MediaTime(ticks, 1000));
                VideoFrames++;
            });
        }
    }
    void StopVideo() { if (encoder != null) { encoder.Dispose(); encoder = null; } }
    void OnDestroy() { StopVideo(); if (det != null) { det.InferenceInputCaptured -= OnCaptured; det.SegmentationUpdated -= OnUpdated; } }
#else
    public int VideoFrames => 0;
    void StartVideo() { }
    void StopVideo() { }
    void OnDestroy() { if (det != null) { det.InferenceInputCaptured -= OnCaptured; det.SegmentationUpdated -= OnUpdated; } }
#endif

    // ── 기록 ──
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    static string D(double v, string f = "F4") => double.IsNaN(v) ? "" : v.ToString(f, CI);

    void WriteMeta(RobotViewSegmentationSentisConfig c, int w, int h)
    {
        var sb = new StringBuilder();
        sb.AppendLine("seed=" + seed + " duration=" + durationSeconds + " video=" + videoPath + " screen=" + Screen.width + "x" + Screen.height + " robotView=" + w + "x" + h + " timeScale=" + Time.timeScale + " matchCaptureExposure=" + matchCaptureExposure + " displayMode=" + displayMode + " proximityStopOff=" + disableProximityStop + " evOffset=" + CaptureExposure.AcesEvOffset.ToString("F2", CI) + " meanAfterCalib=" + LiveExposureCalibrator.LastMean.ToString("F4", CI) + " liveDisplay=" + camCtrl.LiveDisplayActive + " surfaceY=" + (liquidManager != null ? liquidManager.SurfaceHeight.ToString("F4", CI) : "-") + " viewMeanLinear=" + meterMean.ToString("F4", CI));
        sb.AppendLine("model=" + c.modelAsset.name + " cfg=" + modelConfig.name + " thr=" + c.probabilityThreshold + " min=" + c.minLiquidPixelRatio + " max=" + c.maxLiquidPixelRatio + " filter=" + c.filterSegmentationComponents + " bbox=" + c.maxDetectionBoundsArea + " aspect=" + c.maxDetectionAspectRatio + " edge=" + c.detectionEdgeRejectMargin + " bottom=" + c.detectionBottomRejectMargin + " interval=" + det.inferenceInterval + " layersPerFrame=" + c.layersPerFrame);
        sb.AppendLine("robotStart=" + robot.transform.position.ToString("F3") + " yaw=" + robot.transform.eulerAngles.y.ToString("F1") + " proximityStop=" + robot.enableProximityLiquidStop + " moveSpeed=" + robot.moveSpeed);
        foreach (var o in negs) sb.AppendLine("neg " + o.kind + " " + o.transform.position.ToString("F3") + " r=" + o.Radius.ToString("F2", CI) + " " + o.Detail);
        foreach (var g in GameObject.FindGameObjectsWithTag("Liquid")) sb.AppendLine("liquid " + g.name + " " + g.transform.position.ToString("F3") + " scale=" + g.transform.lossyScale.ToString("F3") + " boundsY=" + g.GetComponentInChildren<Renderer>().bounds.center.y.ToString("F4", CI));
        File.WriteAllText(Path.Combine(outDir, "meta.txt"), sb.ToString());
    }

    void WriteLogs()
    {
        // 프레임 기록: 추론이 화면에 올라간 프레임에만 추론 열이 채워짐
        var byFrame = new Dictionary<int, Rec>(); foreach (var r in recs) byFrame[r.id] = r;
        using (var w = new StreamWriter(Path.Combine(outDir, "frame_log.csv"), false, new UTF8Encoding(false)))
        {
            w.WriteLine("time,fps,frame_ms,robot_speed,agent_speed,robot_x,robot_z,robot_yaw,state,inferring,robot_view_updated,infer_id,infer_start,infer_end,display_time,latency_ms,gt_px,pred_px,gt_disp_px,iou_infer,iou_display,iou_before_next,precision,recall,false_positive,detected,confidence");
            int j = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                while (j < i && f.t - frames[j].t > 0.1) j++;   // 0.1초 창 이동 속도
                double span = f.t - frames[j].t, dx = f.x - frames[j].x, dz = f.z - frames[j].z;
                double sp = span > 0.02 ? Math.Sqrt(dx * dx + dz * dz) / span : double.NaN;
                w.Write(D(f.t) + "," + D(1.0 / Math.Max(f.dt, 1e-6f), "F1") + "," + D(f.dt * 1000, "F3") + "," + D(sp) + "," + D(f.agentSpeed) + "," + D(f.x) + "," + D(f.z) + "," + D(f.yaw, "F2") + "," + f.state + "," + (f.inferring ? 1 : 0) + "," + (f.viewUpdated ? 1 : 0) + ",");
                if (f.inferDone >= 0 && byFrame.TryGetValue(f.inferDone, out var r)) w.WriteLine(RecCols(r)); else w.WriteLine(",,,,,,,,,,,,,,,");
            }
        }
        using (var w = new StreamWriter(Path.Combine(outDir, "infer_log.csv"), false, new UTF8Encoding(false)))
        {
            w.WriteLine("infer_id,infer_start,infer_end,display_time,latency_ms,gt_px,pred_px,gt_disp_px,iou_infer,iou_display,iou_before_next,precision,recall,false_positive,detected,confidence,width,height,iou_noflip,robot_x,robot_z,robot_yaw,t_render,t_prep,t_tensor,t_sched_wall,t_sched_cpu,n_sched_frames,t_readback,n_readback_frames,t_copy,t_post,t_apply,t_total,t_post_thread,t_post_wait,iou_display_warp,iou_before_next_warp,gt_next_px,view_mean,view_ev,neg_in_view");
            foreach (var r in recs) w.WriteLine(RecCols(r) + "," + r.w + "," + r.h + "," + D(r.gtPx > 0 && r.predPx >= 0 ? IoU(r.tpNoFlip, r.predPx, r.gtPx) : double.NaN) + "," + D(r.rx) + "," + D(r.rz) + "," + D(r.ryaw, "F2") + "," + D(r.tm.renderMs) + "," + D(r.tm.prepMs) + "," + D(r.tm.tensorMs) + "," + D(r.tm.scheduleWallMs) + "," + D(r.tm.scheduleCpuMs) + "," + r.tm.scheduleFrames + "," + D(r.tm.readbackWaitMs) + "," + r.tm.readbackFrames + "," + D(r.tm.copyMs) + "," + D(r.tm.postMs) + "," + D(r.tm.applyMs) + "," + D(r.tm.totalMs) + "," + D(r.tm.postThreadMs) + "," + D(r.tm.postWaitMs) + "," + WarpCols(r) + "," + D(r.viewMean) + "," + D(r.viewEv, "F2") + "," + r.negInView);
        }
        File.AppendAllText(Path.Combine(outDir, "meta.txt"), "frames=" + frames.Count + " infers=" + recs.Count + " videoFrames=" + VideoFrames + " explorationDone=" + robot.HasCompletedExploration + " liquidsEnd=" + GameObject.FindGameObjectsWithTag("Liquid").Length + "\n");
    }

    // 워프 IoU. GT 가 0 인데 마스크가 남아 있으면 0
    static string WarpCols(Rec r)
    {
        double d = r.scoredWarp && r.gtDispPx >= 0 ? (r.gtDispPx > 0 ? IoU(r.tpWarp, r.warpPx, r.gtDispPx) : r.warpPx > 0 ? 0.0 : double.NaN) : double.NaN;
        double n = r.warpNextPx >= 0 && r.gtNextPx2 >= 0 ? (r.gtNextPx2 > 0 ? IoU(r.tpWarpNext, r.warpNextPx, r.gtNextPx2) : r.warpNextPx > 0 ? 0.0 : double.NaN) : double.NaN;
        return D(d) + "," + D(n) + "," + (r.gtNextPx2 >= 0 ? r.gtNextPx2.ToString(CI) : "");
    }

    string RecCols(Rec r)
    {
        bool ok = r.scoredInfer && r.predPx >= 0;
        double iouI = ok && r.gtPx > 0 ? IoU(r.tp, r.predPx, r.gtPx) : double.NaN;
        double iouD = ok && r.scoredDisp && r.gtDispPx > 0 ? IoU(r.tpDisp, r.predPx, r.gtDispPx) : double.NaN;
        double iouN = ok && r.gtNextPx > 0 ? IoU(r.tpNext, r.predPx, r.gtNextPx) : double.NaN;
        double prec = ok && r.predPx > 0 ? r.tp / (double)r.predPx : double.NaN, rec = ok && r.gtPx > 0 ? r.tp / (double)r.gtPx : double.NaN;
        return r.id + "," + D(r.tCapture) + "," + (r.tDone >= 0 ? D(r.tDone) : "") + "," + (r.tDisplay >= 0 ? D(r.tDisplay) : "") + "," + (r.tDisplay >= 0 ? D((r.tDisplay - r.tCapture) * 1000, "F1") : "") + "," +
               (r.gtPx >= 0 ? r.gtPx.ToString(CI) : "") + "," + (r.predPx >= 0 ? r.predPx.ToString(CI) : "") + "," + (r.gtDispPx >= 0 ? r.gtDispPx.ToString(CI) : "") + "," +
               D(iouI) + "," + D(iouD) + "," + D(iouN) + "," + D(prec) + "," + D(rec) + "," + (ok && r.gtPx == 0 ? (r.predPx > 0 ? "1" : "0") : "") + "," + (r.predReady ? (r.detected ? "1" : "0") : "") + "," + D(r.confidence, "F3");
    }
}
