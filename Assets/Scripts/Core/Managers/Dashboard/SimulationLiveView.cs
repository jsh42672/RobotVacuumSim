using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 시뮬레이션 화면을 코드로 다시 배치(기존 ScenePanel·Side 는 숨기고 Footer 는 그대로 사용).
/// 왼쪽 크게: 로봇 카메라 + 예측 마스크(반투명 초록, 바닥 평면 보정) + GT 외곽선(노랑, 토글).
/// 오른쪽 위: 탑뷰(로봇 위치·경로, 액체 = 파랑 미감지 / 초록 감지, 헷갈리는 물체 = 회색).
/// 오른쪽 아래: 회차·시간, 실시간 지표(화면 FPS·초당 추론·지연·현재 IoU), 반복 중 지금까지 평균, 현재 조건, 탐지 로그.
/// </summary>
[DisallowMultipleComponent]
public sealed class SimulationLiveView : MonoBehaviour
{
    const float FooterH = 145f;
    SimulationDashboard dash;
    SimulationPanelUI panel;
    RectTransform root;

    RawImage robotImg, maskImg, gtImg, topImg, trailImg;
    GameObject detectBorder;
    Text stateText, iouBig, gtToggleLabel, runLine, avgLine, condText, logText;
    readonly Text[] metricVals = new Text[6];
    RectTransform topMarkers;
    Image robotMarker; RectTransform robotHeading;
    readonly List<Image> liquidMarkers = new List<Image>();
    readonly List<Image> negMarkers = new List<Image>();
    Material warpMat;
    LiquidManager liquidManager;
    Texture2D trailTex; Color32[] trailPx; const int TrailN = 256; bool trailDirty; Vector2Int lastTrail = new Vector2Int(-1, -1);
    float nextText;
    bool showGt;

    static readonly Color LiquidPending = new Color(0.15f, 0.55f, 1f, 1f), LiquidFound = new Color(0.15f, 0.85f, 0.3f, 1f), NegColor = new Color(0.65f, 0.65f, 0.65f, 1f);

    public void Init(SimulationDashboard d)
    {
        dash = d; panel = GetComponent<SimulationPanelUI>();
        if (root != null) return;
        // 기존 큰 화면·오른쪽 패널 숨김(Footer 의 버튼·순회율은 그대로)
        foreach (Transform c in transform) if (c.name == "ScenePanel" || c.name == "Side") c.gameObject.SetActive(false);
        root = DashUi.Rect(transform, "LiveLayout", Vector2.zero, Vector2.one, new Vector2(8f, FooterH), new Vector2(-8f, -8f));
        root.SetAsFirstSibling();
        BuildLeft(); BuildTopView(); BuildInfo();
        panel?.ForceTopViewActive();
        var top = panel != null ? panel.TopViewCamera : null;
        if (top != null) { top.manualRenderHz = 15f; top.SetRenderingActive(true); }
        if (panel != null)
        {
            panel.DetectedLiquidLabel = DetectedLabel;
            panel.RepeatProgressLabel = () => dash.Runner != null && dash.Runner.Running ? "회차 " + dash.Runner.Current + "/" + dash.Runner.Total : "";
        }
    }

    // ── 배치 ─────────────────────────────────────────────────────────
    void BuildLeft()
    {
        var left = DashUi.Box(root, "RobotPanel", new Vector2(0f, 0f), new Vector2(0.6f, 1f), DashUi.Panel, Vector2.zero, new Vector2(-6f, 0f), true).rectTransform;
        DashUi.Label(left, "Title", "로봇 카메라", 24, new Vector2(0f, 1f), new Vector2(0.4f, 1f), TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold, new Vector2(14f, -48f), new Vector2(0f, -4f));
        stateText = DashUi.Label(left, "State", "", 22, new Vector2(0.3f, 1f), new Vector2(0.72f, 1f), TextAnchor.MiddleCenter, DashUi.Accent, FontStyle.Bold, new Vector2(0f, -48f), new Vector2(0f, -4f));
        var gtBtn = DashUi.Button(left, "Button_GT", "GT 외곽선 끔", 20, new Vector2(0.74f, 1f), new Vector2(1f, 1f), ToggleGt, new Vector2(0f, -46f), new Vector2(-12f, -8f));
        gtToggleLabel = gtBtn.GetComponentInChildren<Text>();
        // 정사각형 영역(로봇 카메라 RT 는 정사각형)
        var area = DashUi.Rect(left, "ViewArea", Vector2.zero, Vector2.one, new Vector2(10f, 10f), new Vector2(-10f, -54f));
        var sq = DashUi.Rect(area, "Square", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var fit = sq.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 1f;
        DashUi.Box(sq, "Bg", Vector2.zero, Vector2.one, Color.black);
        robotImg = DashUi.Raw(sq, "Robot", Vector2.zero, Vector2.one);
        maskImg = DashUi.Raw(sq, "Mask", Vector2.zero, Vector2.one); maskImg.enabled = false;
        gtImg = DashUi.Raw(sq, "GtOutline", Vector2.zero, Vector2.one); gtImg.enabled = false; gtImg.uvRect = new Rect(0f, 1f, 1f, -1f);   // readback 과 같은 상하 반전
        // 감지 테두리: 얇은 막대 4개(Outline 효과는 사각형 전체를 불투명하게 복제해 화면을 덮었음)
        detectBorder = DashUi.Rect(sq, "DetectBorder", Vector2.zero, Vector2.one).gameObject;
        const float bw = 6f;
        DashUi.Box(detectBorder.transform, "Top", new Vector2(0f, 1f), Vector2.one, LiquidFound, new Vector2(0f, -bw), Vector2.zero);
        DashUi.Box(detectBorder.transform, "Bottom", Vector2.zero, new Vector2(1f, 0f), LiquidFound, Vector2.zero, new Vector2(0f, bw));
        DashUi.Box(detectBorder.transform, "Left", Vector2.zero, new Vector2(0f, 1f), LiquidFound, Vector2.zero, new Vector2(bw, 0f));
        DashUi.Box(detectBorder.transform, "Right", new Vector2(1f, 0f), Vector2.one, LiquidFound, new Vector2(-bw, 0f), Vector2.zero);
        detectBorder.SetActive(false);
        var tag = DashUi.Box(sq, "IoUTag", new Vector2(0f, 1f), new Vector2(0f, 1f), new Color(0f, 0f, 0f, 0.6f), new Vector2(10f, -58f), new Vector2(330f, -10f));
        iouBig = DashUi.Label(tag.transform, "Text", "", 26, Vector2.zero, Vector2.one, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold, new Vector2(10f, 0f), new Vector2(-6f, 0f));
    }

    void BuildTopView()
    {
        var p = DashUi.Box(root, "TopPanel", new Vector2(0.6f, 0.47f), new Vector2(1f, 1f), DashUi.Panel, new Vector2(6f, 6f), Vector2.zero, true).rectTransform;
        DashUi.Label(p, "Title", "탑뷰", 24, new Vector2(0f, 1f), new Vector2(0.25f, 1f), TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold, new Vector2(14f, -44f), new Vector2(0f, -4f));
        DashUi.Label(p, "Legend", "<color=#2A8CFF>■</color> 미감지  <color=#26D94D>■</color> 감지  <color=#A6A6A6>◆</color> 헷갈리는 물체  <color=#FF8A1F>●</color> 로봇", 18, new Vector2(0.22f, 1f), new Vector2(1f, 1f), TextAnchor.MiddleRight, DashUi.Sub, FontStyle.Normal, new Vector2(0f, -44f), new Vector2(-12f, -4f)).supportRichText = true;
        var area = DashUi.Rect(p, "ViewArea", Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -48f));
        var sq = DashUi.Rect(area, "Square", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var fit = sq.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 1f;
        DashUi.Box(sq, "Bg", Vector2.zero, Vector2.one, new Color(0.08f, 0.08f, 0.08f, 1f));
        topImg = DashUi.Raw(sq, "Top", Vector2.zero, Vector2.one);
        trailTex = new Texture2D(TrailN, TrailN, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        trailPx = new Color32[TrailN * TrailN]; trailTex.SetPixels32(trailPx); trailTex.Apply(false);
        trailImg = DashUi.Raw(sq, "Trail", Vector2.zero, Vector2.one); trailImg.texture = trailTex;
        topMarkers = DashUi.Rect(sq, "Markers", Vector2.zero, Vector2.one);
        robotMarker = Marker(topMarkers, "Robot", new Color(1f, 0.54f, 0.12f, 1f), 18f, false);
        robotHeading = DashUi.Box(robotMarker.transform, "Heading", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(1f, 0.54f, 0.12f, 1f), new Vector2(-2f, 0f), new Vector2(2f, 20f)).rectTransform;
        robotHeading.pivot = new Vector2(0.5f, 0f);
    }

    Image Marker(Transform parent, string name, Color c, float size, bool diamond)
    {
        var img = DashUi.Box(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), c, new Vector2(-size / 2f, -size / 2f), new Vector2(size / 2f, size / 2f));
        if (diamond) img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var o = img.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.8f); o.effectDistance = new Vector2(1.5f, -1.5f);
        return img;
    }

    void BuildInfo()
    {
        var p = DashUi.Box(root, "InfoPanel", new Vector2(0.6f, 0f), new Vector2(1f, 0.47f), DashUi.Panel, new Vector2(6f, 0f), new Vector2(0f, -6f), true).rectTransform;
        runLine = DashUi.Label(p, "RunLine", "", 22, new Vector2(0f, 0.86f), new Vector2(1f, 1f), TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold, new Vector2(14f, 0f), new Vector2(-12f, -4f));
        string[] names = { "화면 FPS", "초당 추론", "지연", "현재 IoU", "감지 액체", "오탐(지금까지)" };
        for (int i = 0; i < 6; i++)
        {
            int col = i % 3, row = i / 3;
            float x0 = col / 3f, x1 = (col + 1) / 3f, y1 = 0.86f - row * 0.2f, y0 = y1 - 0.2f;
            var cell = DashUi.Box(p, "M" + i, new Vector2(x0, y0), new Vector2(x1, y1), DashUi.Bg, new Vector2(8f, 3f), new Vector2(-4f, -3f)).rectTransform;
            DashUi.Label(cell, "K", names[i], 17, new Vector2(0f, 0.55f), Vector2.one, TextAnchor.LowerLeft, DashUi.Sub, FontStyle.Normal, new Vector2(10f, 0f), new Vector2(-6f, -2f));
            metricVals[i] = DashUi.Label(cell, "V", "-", 26, Vector2.zero, new Vector2(1f, 0.58f), TextAnchor.UpperLeft, DashUi.Ink, FontStyle.Bold, new Vector2(10f, 2f), new Vector2(-6f, 0f));
        }
        avgLine = DashUi.Label(p, "Avg", "", 19, new Vector2(0f, 0.37f), new Vector2(1f, 0.46f), TextAnchor.MiddleLeft, DashUi.Accent, FontStyle.Bold, new Vector2(14f, 0f), new Vector2(-12f, 0f));
        condText = DashUi.Label(p, "Cond", "", 18, new Vector2(0f, 0.22f), new Vector2(1f, 0.37f), TextAnchor.UpperLeft, DashUi.Sub, FontStyle.Normal, new Vector2(14f, 0f), new Vector2(-12f, 0f));
        DashUi.Box(p, "LogLine", new Vector2(0f, 0.22f), new Vector2(1f, 0.22f), DashUi.Line, new Vector2(12f, 0f), new Vector2(-12f, 1f));
        logText = DashUi.Label(p, "Log", "", 17, new Vector2(0f, 0f), new Vector2(1f, 0.22f), TextAnchor.UpperLeft, DashUi.Ink, FontStyle.Normal, new Vector2(14f, 6f), new Vector2(-12f, -4f));
        logText.resizeTextForBestFit = false; logText.verticalOverflow = VerticalWrapMode.Truncate;
    }

    public void ToggleGt()
    {
        showGt = !showGt;
        if (gtToggleLabel != null) gtToggleLabel.text = showGt ? "GT 외곽선 켬" : "GT 외곽선 끔";
    }

    string DetectedLabel()
    {
        var sc = dash != null ? dash.Scorer : null;
        if (sc == null || sc.Liquids.Count == 0) return "-";
        int n = 0; for (int i = 0; i < sc.Liquids.Count; i++) if (sc.LiquidDetected(i)) n++;
        return n + " / " + sc.Liquids.Count;
    }

    // ── 갱신 ─────────────────────────────────────────────────────────
    void LateUpdate()
    {
        if (dash == null || root == null || !isActiveAndEnabled) return;
        var det = dash.segmentationDetector;
        var cam = dash.robotDownCamera;
        var sc = dash.Scorer;

        // 로봇 카메라 + 마스크(바닥 평면 보정)
        robotImg.texture = cam != null ? cam.targetTexture : null;
        var res = det != null ? det.LatestResult : null;
        // 감지로 멈춘 동안은 추론이 꺼지지만 로봇이 서 있으므로 마지막 마스크를 계속 보여 줌(감지 순간 강조)
        bool stoppedOnDetect = dash.robotMovement != null && dash.robotMovement.IsLiquidCurrentlyDetected;
        bool inferOn = det != null && (det.IsInferenceEnabled || stoppedOnDetect);
        Texture mask = det != null ? det.LatestResultMaskSnapshot : null;
        bool hasMask = mask != null && res != null && res.HasLiquid && inferOn;
        maskImg.enabled = hasMask;
        if (hasMask)
        {
            if (warpMat == null) warpMat = MaskGroundWarp.CreateMaterial();
            if (liquidManager == null) liquidManager = FindAnyObjectByType<LiquidManager>();
            maskImg.texture = mask; maskImg.material = warpMat;
            MaskGroundWarp.Apply(warpMat, cam != null ? cam.CaptureCamera : null, det.LatestResultViewProj, liquidManager != null ? liquidManager.SurfaceHeight : 0f, true);
        }
        bool showBorder = res != null && res.isDetected && inferOn;
        if (detectBorder.activeSelf != showBorder) detectBorder.SetActive(showBorder);

        if (sc != null) sc.ShowGtOutline = showGt;
        bool gtOn = showGt && sc != null && sc.Running && sc.GtViewTexture != null && sc.OutlineMaterial != null;
        gtImg.enabled = gtOn;
        if (gtOn) { gtImg.texture = sc.GtViewTexture; gtImg.material = sc.OutlineMaterial; }

        UpdateTopView(sc);

        if (Time.unscaledTime < nextText) return;
        nextText = Time.unscaledTime + 0.25f;
        UpdateTexts(sc, res);
    }

    void UpdateTopView(LiveGtScorer sc)
    {
        var top = panel != null ? panel.TopViewCamera : null;
        if (top == null || top.Cam == null) return;
        top.SetRenderingActive(true);
        topImg.texture = top.TargetTexture;
        var tc = top.Cam;
        var robot = dash.robotMovement;
        // 새 실행이 시작되면 경로를 지움
        if (sc != null && sc.Running && sc.Elapsed < 0.5f && trailDirtyRun) ClearTrail();
        if (sc != null && sc.Running && sc.Elapsed >= 0.5f) trailDirtyRun = true;
        if (robot != null)
        {
            var v = tc.WorldToViewportPoint(robot.transform.position);
            Place(robotMarker.rectTransform, v);
            robotMarker.enabled = true;
            float yaw = robot.transform.eulerAngles.y;
            robotHeading.localRotation = Quaternion.Euler(0f, 0f, -yaw);
            if (sc != null && sc.Running) PaintTrail(v);
        }
        // 액체
        int n = sc != null ? sc.Liquids.Count : 0;
        while (liquidMarkers.Count < n) liquidMarkers.Add(Marker(topMarkers, "Liquid" + liquidMarkers.Count, LiquidPending, 16f, false));
        for (int i = 0; i < liquidMarkers.Count; i++)
        {
            var go = i < n ? sc.Liquids[i] : null;
            bool on = go != null && go.activeInHierarchy;
            liquidMarkers[i].gameObject.SetActive(on);
            if (!on) continue;
            Place(liquidMarkers[i].rectTransform, tc.WorldToViewportPoint(go.transform.position));
            liquidMarkers[i].color = sc.LiquidDetected(i) ? LiquidFound : LiquidPending;
        }
        // 헷갈리는 물체
        var negs = dash.Runner != null ? dash.Runner.Negatives : null;
        int m = negs != null ? negs.Count : 0;
        while (negMarkers.Count < m) negMarkers.Add(Marker(topMarkers, "Neg" + negMarkers.Count, NegColor, 14f, true));
        for (int i = 0; i < negMarkers.Count; i++)
        {
            var o = i < m ? negs[i] : null;
            negMarkers[i].gameObject.SetActive(o != null);
            if (o != null) Place(negMarkers[i].rectTransform, tc.WorldToViewportPoint(o.transform.position));
        }
        if (trailDirty) { trailTex.SetPixels32(trailPx); trailTex.Apply(false); trailDirty = false; }
    }
    bool trailDirtyRun;

    static void Place(RectTransform rt, Vector3 viewport)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(Mathf.Clamp01(viewport.x), Mathf.Clamp01(viewport.y));
        rt.anchoredPosition = Vector2.zero;
    }

    void ClearTrail()
    {
        System.Array.Clear(trailPx, 0, trailPx.Length); trailDirty = true; trailDirtyRun = false; lastTrail = new Vector2Int(-1, -1);
    }

    void PaintTrail(Vector3 v)
    {
        int x = Mathf.Clamp(Mathf.RoundToInt(v.x * (TrailN - 1)), 0, TrailN - 1), y = Mathf.Clamp(Mathf.RoundToInt(v.y * (TrailN - 1)), 0, TrailN - 1);
        if (lastTrail.x == x && lastTrail.y == y) return;
        // 이전 점과 선으로 이음
        int x0 = lastTrail.x < 0 ? x : lastTrail.x, y0 = lastTrail.y < 0 ? y : lastTrail.y;
        int steps = Mathf.Max(Mathf.Abs(x - x0), Mathf.Abs(y - y0), 1);
        var c = new Color32(255, 160, 60, 200);
        for (int s = 0; s <= steps; s++)
        {
            int px = Mathf.RoundToInt(Mathf.Lerp(x0, x, s / (float)steps)), py = Mathf.RoundToInt(Mathf.Lerp(y0, y, s / (float)steps));
            for (int dy = 0; dy <= 1; dy++) for (int dx = 0; dx <= 1; dx++)
            {
                int qx = Mathf.Min(TrailN - 1, px + dx), qy = Mathf.Min(TrailN - 1, py + dy);
                trailPx[qy * TrailN + qx] = c;
            }
        }
        lastTrail = new Vector2Int(x, y); trailDirty = true;
    }

    void UpdateTexts(LiveGtScorer sc, RobotViewSegmentationResult res)
    {
        var runner = dash.Runner;
        bool repeat = runner != null && runner.Running;
        var setup = dash.setupPanel;
        float elapsed = sc != null ? sc.SimElapsed : 0f;   // 시뮬레이션 시간(배속이면 실제보다 빠름)
        string t = Mmss(elapsed);
        float ts = Mathf.Max(0.01f, Time.timeScale);
        if (repeat)
            runLine.text = "반복 회차 " + runner.Current + "/" + runner.Total + " · 시드 " + (runner.Pending != null ? runner.Pending.seed.ToString() : "-") + " · " + runner.TimeScale + "x · " + t + " / " + Mmss(runner.Config.timeLimit) + " · 순회 " + dash.CoveragePercent().ToString("F0") + "%";
        else
            runLine.text = (dash.CurrentRunSet != null ? "단일 실행 · 시드 " + dash.CurrentRunSet.baseSeed : "실행 대기") + " · 경과 " + t + " · 순회 " + dash.CoveragePercent().ToString("F0") + "%";

        bool live = sc != null && sc.Running;
        metricVals[0].text = live ? sc.LiveFps.ToString("F0") : "-";
        // 초당 추론: 시뮬레이션 시간 기준(배속이면 괄호에 실제)
        metricVals[1].text = live ? (sc.LiveInferPerSec / ts).ToString("F1") + "/s" + (ts > 1.01f ? " (실제 " + sc.LiveInferPerSec.ToString("F0") + ")" : "") : "-";
        metricVals[2].text = live && !float.IsNaN(sc.LiveLatencyMs) ? sc.LiveLatencyMs.ToString("F0") + " ms" : "-";
        metricVals[3].text = live && !double.IsNaN(sc.LiveIoU) ? sc.LiveIoU.ToString("F2") : "-";
        metricVals[4].text = DetectedLabel();
        var snap = live ? sc.Snapshot() : null;
        metricVals[5].text = snap != null && snap.empty > 0 ? DashUi.Pct(snap.fpRate, "F2") : "-";
        iouBig.text = live ? (!double.IsNaN(sc.LiveIoU) ? "IoU " + sc.LiveIoU.ToString("F2") : res != null && res.HasLiquid ? "감지 (GT 없음)" : "액체 안 보임") : "";

        // 반복 중 지금까지의 평균
        var set = dash.CurrentRunSet;
        if (repeat && set != null && set.records.Count > 0)
        {
            var iou = set.StatOf(r => r.m.iouMean); var dr = set.StatOf(r => r.m.DetectRate); var fp = set.StatOf(r => r.m.fpRate); var fps = set.StatOf(r => r.m.fpsMean);
            avgLine.text = "지금까지 " + set.records.Count + "회 평균: IoU " + DashUi.F(iou.mean, "F3") + "±" + DashUi.F(iou.std, "F3") + " · 감지율 " + DashUi.Pct(dr.mean, "F0") + " · 오탐 " + DashUi.Pct(fp.mean, "F2") + " · FPS " + DashUi.F(fps.mean, "F0");
        }
        else avgLine.text = repeat ? "지금까지 평균: 첫 회차 진행 중" : "";

        // 상태
        var stage = dash.CurrentStageLabel();
        stateText.text = stage;
        stateText.color = stage == "탐지됨" ? DashUi.Warn : DashUi.Accent;

        // 조건
        if (setup != null)
        {
            var rec = repeat ? runner.Pending : null;
            string negs = rec != null ? (rec.negCount > 0 ? rec.negCount + "개(" + rec.negKinds + ")" : "없음") : (runner != null && runner.Negatives.Count > 0 ? runner.Negatives.Count + "개" : "없음");
            condText.text = "모델 " + dash.CurrentModelName() + " · 방 " + (rec != null ? rec.room : setup.ResolveMapLabel()) + " · 바닥 " + setup.ResolveCurrentFloorLabel() + " · 조명 " + setup.ResolveLightingLabel() +
                            "\n액체 " + setup.SelectedLiquidSummaryLabel() + " " + setup.ResolveActiveLiquidCount() + "개 · 헷갈리는 물체 " + negs + " · 가구 " + setup.configuredFurnitureCount + "개 · " + setup.BuildOnnxConditionLine();
        }

        // 로그(최근 5개)
        var logs = panel != null ? panel.RecentLogs : null;
        var sb = new StringBuilder();
        if (panel != null && !string.IsNullOrEmpty(panel.StatusLine)) sb.AppendLine(panel.StatusLine);
        if (logs != null) for (int i = 0; i < logs.Count && i < 5; i++) sb.AppendLine(logs[i]);
        logText.text = sb.ToString();
    }

    static string Mmss(float s) { int v = Mathf.Max(0, Mathf.FloorToInt(s)); return (v / 60).ToString("00") + ":" + (v % 60).ToString("00"); }

    void OnDestroy()
    {
        if (warpMat != null) Destroy(warpMat);
        if (trailTex != null) Destroy(trailTex);
    }
}
