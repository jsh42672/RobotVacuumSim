using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>주행 상태, 로봇 영상과 정답 오버레이, 탑뷰 및 실시간 지표를 표시한다.</summary>
[DisallowMultipleComponent]
public sealed class SimulationLiveView : MonoBehaviour
{
    SimulationDashboard dash;
    SimulationPanelUI panel;
    RectTransform root, leftPanel, rightPanel, infoPanel;

    // 위 막대
    Text runText, covText; RectTransform covFill;
    Button pauseBtn, resultBtn, setupBtn; Text pauseLabel;
    Button footerPause, footerResult, footerSetup;

    // 로봇 카메라
    RawImage robotImg, maskImg, gtImg;
    GameObject detectBorder, stateChip, gtChip, prepLine;
    Text stateText, gtChipText, prepText;
    Image stateChipBg;

    // 탑뷰
    RawImage topImg, trailImg;
    RectTransform topMarkers;
    Text robotMarker;
    readonly List<Image> liquidMarkers = new List<Image>();
    readonly List<Image> negMarkers = new List<Image>();
    Rect topCrop = new Rect(0f, 0f, 1f, 1f);

    // 지표·접기
    GameObject cardsRoot, foldContent; Text foldHeaderText;
    readonly Text[] cardVals = new Text[4], cardSubs = new Text[4];
    Text condText, logText;
    bool foldOpen;

    Material warpMat;
    LiquidManager liquidManager;
    FloorManager floorManager;
    Texture2D trailTex; Color32[] trailPx; const int TrailN = 256; bool trailDirty; Vector2Int lastTrail = new Vector2Int(-1, -1);
    float nextText;
    bool showGt;

    static readonly Color LiquidPending = new Color(0.15f, 0.55f, 1f, 1f), LiquidFound = new Color(0.15f, 0.85f, 0.3f, 1f), NegColor = new Color(0.65f, 0.65f, 0.65f, 1f), RobotColor = new Color(1f, 0.54f, 0.12f, 1f);
    static readonly Color ChipDark = new Color(0f, 0f, 0f, 0.62f);
    const float TopBarH = 56f;
    const float ToolbarTop = 112f;
    const float ViewTop = ToolbarTop + TopBarH + 16f;
    const float BottomMargin = 24f;

    public void Init(SimulationDashboard d)
    {
        dash = d; panel = GetComponent<SimulationPanelUI>();
        if (root != null) return;
        foreach (Transform c in transform) if (c.name == "ScenePanel" || c.name == "Side") c.gameObject.SetActive(false);
        var footer = transform.Find("Footer");
        if (footer != null)
        {
            foreach (var b in footer.GetComponentsInChildren<Button>(true))
            {
                var t = b.GetComponentInChildren<Text>(true); string s = t != null ? t.text.Replace(" ", "") : "";
                if (s.Contains("결과")) footerResult = b;
                else if (s.Contains("설정")) footerSetup = b;
                else if (s.Contains("일시") || s.Contains("재개") || s.Contains("정지") || s.Contains("계속")) footerPause = b;
            }
            footer.gameObject.SetActive(false);   // 순회율 막대 중복 제거(버튼은 위 막대로)
        }
        root = DashUi.Page(transform, "LiveLayout");
        var heading = DashUi.PageHeading(root, "시뮬레이션");
        var fold = DashUi.Button(heading, "FoldHeader", "조건 · 로그", 20, Vector2.right, Vector2.one, ToggleFold,
            new Vector2(-188f, 16f), new Vector2(0f, -16f));
        foldHeaderText = fold.GetComponentInChildren<Text>();
        BuildTopBar();
        BuildLeft();
        BuildTopView();
        BuildInfo();
        ArrangeInfo();
        panel?.ForceTopViewActive();
        var top = panel != null ? panel.TopViewCamera : null;
        if (top != null)
        {
            top.manualRenderHz = 15f; top.SetRenderingActive(true);
            if (dash.robotMovement != null) { top.hideInRender.Clear(); top.hideInRender.AddRange(dash.robotMovement.GetComponentsInChildren<Renderer>(true)); }   // 로봇은 ▲ 기호 하나로만
        }
        if (panel != null)
        {
            panel.DetectedLiquidLabel = DetectedLabel;
            panel.RepeatProgressLabel = () => dash.Runner != null && dash.Runner.Running ? "회차 " + dash.Runner.Current + "/" + dash.Runner.Total : "";
        }
    }

    // ── 배치 ─────────────────────────────────────────────────────────
    void BuildTopBar()
    {
        var bar = DashUi.Box(root, "TopBar", Vector2.up, Vector2.one, DashUi.Panel,
            new Vector2(DashUi.PageMargin, -ToolbarTop - TopBarH), new Vector2(-DashUi.PageMargin, -ToolbarTop), true).rectTransform;
        runText = DashUi.Label(bar, "Run", "", 22, Vector2.zero, new Vector2(0.48f, 1f), TextAnchor.MiddleLeft,
            DashUi.Ink, FontStyle.Bold, new Vector2(22f, 0f), new Vector2(-6f, 0f));
        var covBg = DashUi.Box(bar, "CovBg", new Vector2(0.48f, 0.5f), new Vector2(0.62f, 0.5f), DashUi.Surface,
            new Vector2(0f, -4f), new Vector2(0f, 4f)).rectTransform;
        covFill = DashUi.Box(covBg, "Fill", Vector2.zero, Vector2.up, DashUi.Accent).rectTransform;
        covText = DashUi.Label(bar, "CovText", "순회 0%", 20, new Vector2(0.62f, 0f), new Vector2(0.72f, 1f),
            TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold, new Vector2(14f, 0f), Vector2.zero);
        pauseBtn = DashUi.Button(bar, "Btn_Pause", "일시정지", 20, new Vector2(0.72f, 0f), new Vector2(0.82f, 1f),
            () => footerPause?.onClick.Invoke(), new Vector2(0f, 9f), new Vector2(-10f, -9f));
        pauseLabel = pauseBtn.GetComponentInChildren<Text>();
        resultBtn = DashUi.Button(bar, "Btn_Result", "결과 보기", 20, new Vector2(0.82f, 0f), new Vector2(0.92f, 1f),
            () => footerResult?.onClick.Invoke(), new Vector2(0f, 9f), new Vector2(-10f, -9f));
        setupBtn = DashUi.Button(bar, "Btn_Setup", "설정", 20, new Vector2(0.92f, 0f), Vector2.one,
            () => footerSetup?.onClick.Invoke(), new Vector2(0f, 9f), new Vector2(-12f, -9f));
    }

    void BuildLeft()
    {
        leftPanel = DashUi.Box(root, "RobotPanel", Vector2.zero, new Vector2(0.5f, 1f), DashUi.Panel,
            new Vector2(DashUi.PageMargin, 0f), new Vector2(-9f, -ViewTop), true).rectTransform;
        ViewHeading(leftPanel, "로봇 카메라");
        var area = DashUi.Rect(leftPanel, "ViewArea", Vector2.zero, Vector2.one, new Vector2(22f, 42f), new Vector2(-22f, -62f));
        var sq = DashUi.Rect(area, "Square", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var fit = sq.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 1f;
        DashUi.Box(sq, "Bg", Vector2.zero, Vector2.one, Color.black);
        robotImg = DashUi.Raw(sq, "Robot", Vector2.zero, Vector2.one);
        maskImg = DashUi.Raw(sq, "Mask", Vector2.zero, Vector2.one); maskImg.enabled = false;
        gtImg = DashUi.Raw(sq, "GtOutline", Vector2.zero, Vector2.one); gtImg.enabled = false; gtImg.uvRect = new Rect(0f, 1f, 1f, -1f);   // readback 과 같은 상하 반전
        detectBorder = DashUi.Rect(sq, "DetectBorder", Vector2.zero, Vector2.one).gameObject;
        const float bw = 6f;
        DashUi.Box(detectBorder.transform, "Top", new Vector2(0f, 1f), Vector2.one, LiquidFound, new Vector2(0f, -bw), Vector2.zero);
        DashUi.Box(detectBorder.transform, "Bottom", Vector2.zero, new Vector2(1f, 0f), LiquidFound, Vector2.zero, new Vector2(0f, bw));
        DashUi.Box(detectBorder.transform, "Left", Vector2.zero, new Vector2(0f, 1f), LiquidFound, Vector2.zero, new Vector2(bw, 0f));
        DashUi.Box(detectBorder.transform, "Right", new Vector2(1f, 0f), Vector2.one, LiquidFound, new Vector2(-bw, 0f), Vector2.zero);
        detectBorder.SetActive(false);
        stateChipBg = DashUi.Box(leftPanel, "StateChip", new Vector2(0.56f, 1f), new Vector2(0.75f, 1f), DashUi.Surface,
            new Vector2(0f, -48f), new Vector2(-12f, -16f));
        stateChip = stateChipBg.gameObject;
        stateText = DashUi.Label(stateChip.transform, "Text", "", 18, Vector2.zero, Vector2.one, TextAnchor.MiddleCenter,
            DashUi.Ink, FontStyle.Bold, new Vector2(5f, 0f), new Vector2(-5f, 0f));
        var button = DashUi.Button(leftPanel, "GtChip", "정답 외곽선 끔", 18, new Vector2(0.75f, 1f), Vector2.one,
            ToggleGt, new Vector2(0f, -50f), new Vector2(-20f, -14f));
        gtChip = button.gameObject;
        gtChipText = button.GetComponentInChildren<Text>();
        // 회차 준비 중 한 줄
        var pl = DashUi.Box(sq, "PrepLine", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), ChipDark, new Vector2(0f, -34f), new Vector2(0f, 34f));
        prepLine = pl.gameObject;
        prepText = DashUi.Label(prepLine.transform, "Text", "다음 회차 준비 중", 26, Vector2.zero, Vector2.one, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
        prepLine.SetActive(false);
    }

    void BuildTopView()
    {
        rightPanel = DashUi.Box(root, "TopPanel", new Vector2(0.5f, 0f), Vector2.one, DashUi.Panel,
            new Vector2(9f, 0f), new Vector2(-DashUi.PageMargin, -ViewTop), true).rectTransform;
        ViewHeading(rightPanel, "탑뷰");
        var area = DashUi.Rect(rightPanel, "ViewArea", Vector2.zero, Vector2.one, new Vector2(22f, 42f), new Vector2(-22f, -62f));
        var sq = DashUi.Rect(area, "Room", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        var fit = sq.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = 1f;
        DashUi.Box(sq, "Bg", Vector2.zero, Vector2.one, DashUi.Surface);
        topImg = DashUi.Raw(sq, "Top", Vector2.zero, Vector2.one);
        trailTex = new Texture2D(TrailN, TrailN, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        trailPx = new Color32[TrailN * TrailN]; trailTex.SetPixels32(trailPx); trailTex.Apply(false);
        trailImg = DashUi.Raw(sq, "Trail", Vector2.zero, Vector2.one); trailImg.texture = trailTex;
        topMarkers = DashUi.Rect(sq, "Markers", Vector2.zero, Vector2.one);
        robotMarker = DashUi.Label(topMarkers, "Robot", "▲", 26, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), TextAnchor.MiddleCenter, RobotColor, FontStyle.Bold, new Vector2(-16f, -16f), new Vector2(16f, 16f));
        var o = robotMarker.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.85f); o.effectDistance = new Vector2(1.5f, -1.5f);
        DashUi.Label(rightPanel, "Legend", "<color=#2A8CFF>■</color> 미감지 액체   <color=#21934E>■</color> 감지 액체   <color=#71716C>◆</color> 헷갈리는 물체   <color=#AC5313>▲</color> 로봇   <color=#AC5313>━</color> 경로", 17,
            new Vector2(0f, 0f), new Vector2(1f, 0f), TextAnchor.MiddleCenter, DashUi.Sub, FontStyle.Normal, new Vector2(8f, 6f), new Vector2(-8f, 36f)).supportRichText = true;
    }

    Image Marker(Transform parent, string name, Color c, float size, bool diamond)
    {
        var img = DashUi.Box(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), c, new Vector2(-size / 2f, -size / 2f), new Vector2(size / 2f, size / 2f));
        if (diamond) img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var o = img.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.8f); o.effectDistance = new Vector2(1.5f, -1.5f);
        return img;
    }

    static void ViewHeading(RectTransform panel, string title)
    {
        DashUi.Label(panel, "Heading", title, DashUi.SectionTitleSize, Vector2.up, new Vector2(0.54f, 1f),
            TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold, new Vector2(22f, -52f), new Vector2(-8f, -12f));
        DashUi.Box(panel, "Rule", Vector2.up, Vector2.one, DashUi.Line, new Vector2(22f, -58f), new Vector2(-22f, -57f));
    }

    void BuildInfo()
    {
        infoPanel = DashUi.Box(root, "InfoPanel", Vector2.zero, Vector2.right, DashUi.Panel,
            new Vector2(DashUi.PageMargin, BottomMargin), new Vector2(-DashUi.PageMargin, BottomMargin + 114f), true).rectTransform;
        cardsRoot = DashUi.Rect(infoPanel, "Cards", Vector2.up, Vector2.one, new Vector2(14f, -105f), new Vector2(-14f, -8f)).gameObject;
        string[] names = { "평균 IoU", "오탐률", "초당 추론", "지연" };
        for (int i = 0; i < names.Length; i++)
        {
            var cell = DashUi.Rect(cardsRoot.transform, "Card" + i, new Vector2(i / 4f, 0f),
                new Vector2((i + 1) / 4f, 1f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
            if (i > 0) DashUi.Box(cell, "Separator", Vector2.zero, Vector2.up, DashUi.Line, new Vector2(-12f, 8f), new Vector2(-11f, -8f));
            DashUi.Label(cell, "K", names[i], 18, new Vector2(0f, 0.67f), Vector2.one, TextAnchor.MiddleLeft, DashUi.Sub);
            cardVals[i] = DashUi.Label(cell, "V", "–", 28, new Vector2(0f, 0.25f), new Vector2(1f, 0.67f), TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold);
            cardSubs[i] = DashUi.Label(cell, "S", "", 17, Vector2.zero, new Vector2(1f, 0.25f), TextAnchor.MiddleLeft, DashUi.Sub);
        }
        foldContent = DashUi.Rect(infoPanel, "FoldContent", Vector2.zero, Vector2.one, new Vector2(24f, 12f), new Vector2(-24f, -112f)).gameObject;
        condText = DashUi.Label(foldContent.transform, "Cond", "", 19, Vector2.zero, new Vector2(0.48f, 1f),
            TextAnchor.UpperLeft, DashUi.Sub, FontStyle.Normal, Vector2.zero, new Vector2(-14f, -8f));
        DashUi.Box(foldContent.transform, "Line", Vector2.up, Vector2.one, DashUi.Line, Vector2.down, Vector2.zero);
        logText = DashUi.Label(foldContent.transform, "Log", "", 17, new Vector2(0.49f, 0f), Vector2.one,
            TextAnchor.UpperLeft, DashUi.Ink, FontStyle.Normal, Vector2.zero, new Vector2(0f, -8f));
        foldContent.SetActive(false);
    }

    void ArrangeInfo()
    {
        float height = foldOpen ? 305f : 114f;
        infoPanel.offsetMax = new Vector2(infoPanel.offsetMax.x, BottomMargin + height);
        float viewBottom = BottomMargin + height + 16f;
        leftPanel.offsetMin = new Vector2(leftPanel.offsetMin.x, viewBottom);
        rightPanel.offsetMin = new Vector2(rightPanel.offsetMin.x, viewBottom);
    }

    void ToggleFold()
    {
        foldOpen = !foldOpen;
        foldContent.SetActive(foldOpen);
        foldHeaderText.text = foldOpen ? "조건 · 로그 접기" : "조건 · 로그";
        ArrangeInfo();
        nextText = 0f;
    }

    public void ToggleGt()
    {
        showGt = !showGt;
        gtChipText.text = showGt ? "정답 외곽선 켬" : "정답 외곽선 끔";
        DashUi.SetChip(gtChip.GetComponent<Image>(), showGt);
    }

    string DetectedLabel()
    {
        var sc = dash != null ? dash.Scorer : null;
        if (sc == null || sc.Liquids.Count == 0) return "-";
        int n = 0; for (int i = 0; i < sc.Liquids.Count; i++) if (sc.LiquidDetected(i)) n++;
        return n + " / " + sc.Liquids.Count;
    }

    // ── 갱신 ─────────────────────────────────────────────────────────
    bool Preparing(LiveGtScorer sc)
    {
        var runner = dash.Runner;
        bool repeat = runner != null && runner.Running;
        return repeat && (sc == null || !sc.Running);
    }

    void LateUpdate()
    {
        if (dash == null || root == null || !isActiveAndEnabled) return;
        var det = dash.segmentationDetector;
        var cam = dash.robotDownCamera;
        var sc = dash.Scorer;
        bool prep = Preparing(sc);

        robotImg.texture = cam != null ? cam.targetTexture : null;
        var res = det != null ? det.LatestResult : null;
        // 감지로 멈춘 동안은 추론이 꺼지지만 로봇이 서 있으므로 마지막 마스크를 계속 보여 줌
        bool stoppedOnDetect = dash.robotMovement != null && dash.robotMovement.IsLiquidCurrentlyDetected;
        bool inferOn = det != null && (det.IsInferenceEnabled || stoppedOnDetect);
        Texture mask = det != null ? det.LatestResultMaskSnapshot : null;
        bool confirmed = !TemporalLiquidFilter.Active || stoppedOnDetect || TemporalLiquidFilter.Instance.LastConfirmed;
        bool hasMask = !prep && mask != null && res != null && res.HasLiquid && inferOn && confirmed;
        maskImg.enabled = hasMask;
        if (hasMask)
        {
            if (warpMat == null) warpMat = MaskGroundWarp.CreateMaterial();
            if (liquidManager == null) liquidManager = FindAnyObjectByType<LiquidManager>();
            maskImg.texture = mask; maskImg.material = warpMat;
            MaskGroundWarp.Apply(warpMat, cam != null ? cam.CaptureCamera : null, det.LatestResultViewProj, liquidManager != null ? liquidManager.SurfaceHeight : 0f, true);
        }
        bool showBorder = !prep && res != null && res.isDetected && inferOn && confirmed;
        if (detectBorder.activeSelf != showBorder) detectBorder.SetActive(showBorder);

        if (sc != null) sc.ShowGtOutline = showGt;
        bool gtOn = !prep && showGt && sc != null && sc.Running && sc.GtViewTexture != null && sc.OutlineMaterial != null;
        gtImg.enabled = gtOn;
        if (gtOn) { gtImg.texture = sc.GtViewTexture; gtImg.material = sc.OutlineMaterial; }

        if (prepLine.activeSelf != prep) prepLine.SetActive(prep);
        if (stateChip.activeSelf == prep) stateChip.SetActive(!prep);
        if (gtChip.activeSelf == prep) gtChip.SetActive(!prep);
        if (cardsRoot.activeSelf == prep) cardsRoot.SetActive(!prep);
        if (topMarkers.gameObject.activeSelf == prep) topMarkers.gameObject.SetActive(!prep);   // 방이 바뀌는 동안 이전 기호·경로 숨김
        trailImg.enabled = !prep;

        // 빠른 모드(반복 테스트): 탑뷰 렌더 끔, 글자 1초 간격
        bool fast = RepeatTestRunner.FastModeActive;
        var topCam = panel != null ? panel.TopViewCamera : null;
        if (fast) { if (topCam != null) topCam.SetRenderingActive(false); }
        else UpdateTopView(sc);

        if (Time.unscaledTime < nextText) return;
        nextText = Time.unscaledTime + (fast ? 1f : 0.25f);
        UpdateTexts(sc, res, prep, stoppedOnDetect || showBorder);
    }

    void UpdateTopView(LiveGtScorer sc)
    {
        var top = panel != null ? panel.TopViewCamera : null;
        if (top == null || top.Cam == null) return;
        top.SetRenderingActive(true);
        topImg.texture = top.TargetTexture;
        var tc = top.Cam;
        // 바닥 영역만 잘라 채움(검은 여백 없음)
        if (floorManager == null) floorManager = FindAnyObjectByType<FloorManager>();
        if (floorManager != null && floorManager.floorRenderer != null)
        {
            var b = floorManager.floorRenderer.bounds;
            var v0 = tc.WorldToViewportPoint(new Vector3(b.min.x, b.max.y, b.min.z));
            var v1 = tc.WorldToViewportPoint(new Vector3(b.max.x, b.max.y, b.max.z));
            float x0 = Mathf.Clamp01(Mathf.Min(v0.x, v1.x)), x1 = Mathf.Clamp01(Mathf.Max(v0.x, v1.x)), y0 = Mathf.Clamp01(Mathf.Min(v0.y, v1.y)), y1 = Mathf.Clamp01(Mathf.Max(v0.y, v1.y));
            float side = Mathf.Max(x1 - x0, y1 - y0);
            if (x1 - x0 > 0.05f && y1 - y0 > 0.05f)
                topCrop = new Rect(Mathf.Clamp((x0 + x1 - side) * 0.5f, 0f, 1f - side),
                    Mathf.Clamp((y0 + y1 - side) * 0.5f, 0f, 1f - side), side, side);
        }
        topImg.uvRect = topCrop; trailImg.uvRect = topCrop;

        var robot = dash.robotMovement;
        if (robot != null && top.hideInRender.Count == 0) top.hideInRender.AddRange(robot.GetComponentsInChildren<Renderer>(true));
        if (sc != null && sc.Running && sc.Elapsed < 0.5f && trailDirtyRun) ClearTrail();
        if (sc != null && sc.Running && sc.Elapsed >= 0.5f) trailDirtyRun = true;
        if (robot != null)
        {
            var v = tc.WorldToViewportPoint(robot.transform.position);
            Place(robotMarker.rectTransform, v);
            robotMarker.enabled = true;
            robotMarker.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -robot.transform.eulerAngles.y);
            if (sc != null && sc.Running) PaintTrail(v);
        }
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
        var negs = dash.Runner != null ? dash.Runner.Negatives : null;
        int m = negs != null ? negs.Count : 0;
        while (negMarkers.Count < m) negMarkers.Add(Marker(topMarkers, "Neg" + negMarkers.Count, NegColor, 14f, true));
        for (int i = 0; i < negMarkers.Count; i++)
        {
            var o = i < m ? negs[i] : null;
            negMarkers[i].gameObject.SetActive(o != null);
            if (o != null) Place(negMarkers[i].rectTransform, tc.WorldToViewportPoint(o.transform.position));
        }
        robotMarker.transform.SetAsLastSibling();
        if (trailDirty) { trailTex.SetPixels32(trailPx); trailTex.Apply(false); trailDirty = false; }
    }
    bool trailDirtyRun;

    void Place(RectTransform rt, Vector3 viewport)
    {
        // 탑뷰 카메라 화면 좌표 → 잘라 낸 바닥 영역 좌표
        float x = topCrop.width > 0f ? (viewport.x - topCrop.x) / topCrop.width : viewport.x;
        float y = topCrop.height > 0f ? (viewport.y - topCrop.y) / topCrop.height : viewport.y;
        rt.anchorMin = rt.anchorMax = new Vector2(Mathf.Clamp01(x), Mathf.Clamp01(y));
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

    void UpdateTexts(LiveGtScorer sc, RobotViewSegmentationResult res, bool prep, bool detectedNow)
    {
        var runner = dash.Runner;
        bool repeat = runner != null && runner.Running;
        var setup = dash.setupPanel;
        float elapsed = sc != null ? sc.SimElapsed : 0f;
        float ts = Mathf.Max(0.01f, Time.timeScale);
        bool live = sc != null && sc.Running;

        // 위 막대
        float cov = dash.CoveragePercent();
        if (repeat)
            runText.text = "회차 " + runner.Current + "/" + runner.Total + " · 시드 " + (runner.Pending != null ? runner.Pending.seed.ToString() : (runner.Config.baseSeed + runner.Current - 1).ToString()) + " · " + runner.TimeScale + "x · " + (prep ? "--:--" : Mmss(elapsed)) + " / " + Mmss(runner.Config.timeLimit);
        else
            runText.text = (dash.CurrentRunSet != null ? "단일 실행 1/1 · 시드 " + dash.CurrentRunSet.baseSeed : "실행 대기") + " · 1× · " + Mmss(elapsed);
        float c01 = prep ? 0f : Mathf.Clamp01(cov / 100f);
        covFill.anchorMax = new Vector2(c01, 1f);
        covText.text = "순회 " + (prep ? "-" : cov.ToString("F0") + "%");
        if (footerPause != null) { var ft = footerPause.GetComponentInChildren<Text>(true); if (ft != null && pauseLabel != null) pauseLabel.text = ft.text; }
        pauseBtn.interactable = footerPause != null && !prep; resultBtn.interactable = footerResult != null; setupBtn.interactable = footerSetup != null;

        if (prep) prepText.text = repeat ? "다음 회차 준비 중" : "준비 중";

        // 상태 칩
        if (detectedNow)
        {
            stateText.text = "감지됨 · IoU " + (live && !double.IsNaN(sc.LiveIoU) ? sc.LiveIoU.ToString("F2") : "-");
            stateChipBg.color = DashUi.Selected;
            stateText.color = DashUi.AccentInk;
        }
        else
        {
            stateText.text = dash.CurrentRunSet?.finished == true ? "순회 완료" : Time.timeScale <= 0f ? "일시정지" : "탐색 중";
            stateChipBg.color = DashUi.Surface;
            stateText.color = DashUi.Ink;
        }

        // 카드 4개
        var snap = live ? sc.Snapshot() : null;
        cardVals[0].text = snap != null ? DashUi.F(snap.iouMean, "F3") : "-";
        cardSubs[0].text = live ? "현재 " + (!double.IsNaN(sc.LiveIoU) ? sc.LiveIoU.ToString("F2") : "-") + " · 감지 액체 " + DetectedLabel() : "";
        cardVals[1].text = snap != null && snap.empty > 0 ? DashUi.Pct(snap.fpRate, "F2") : "-";
        cardSubs[1].text = snap != null && snap.empty > 0 ? "필터 적용 " + DashUi.Pct(snap.fpRateF, "F2") + (TemporalLiquidFilter.Active ? " (켬)" : " (끔)") : "";
        cardVals[2].text = live ? (sc.LiveInferPerSec / ts).ToString("F1") + "/s" : "-";
        cardSubs[2].text = live ? (ts > 1.01f ? "시뮬레이션 기준 · 실제 " + sc.LiveInferPerSec.ToString("F0") + "/s" : "화면 FPS " + sc.LiveFps.ToString("F0")) : "";
        cardVals[3].text = live && !float.IsNaN(sc.LiveLatencyMs) ? sc.LiveLatencyMs.ToString("F0") + " ms" : "-";
        cardSubs[3].text = live ? "캡처 → 표시(실제)" : "";

        if (!foldOpen) return;
        if (setup != null)
        {
            var rec = repeat ? runner.Pending : null;
            string negs = rec != null ? (rec.negCount > 0 ? rec.negCount + "개(" + rec.negKinds + ")" : "없음") : (runner != null && runner.Negatives.Count > 0 ? runner.Negatives.Count + "개" : "없음");
            condText.text = "모델 " + dash.CurrentModelName() + " · 방 " + (rec != null ? rec.room : setup.ResolveMapLabel()) + " · 바닥 " + setup.ResolveCurrentFloorLabel() + " · 조명 " + setup.ResolveLightingLabel() +
                            "\n액체 " + setup.SelectedLiquidSummaryLabel() + " " + setup.ResolveActiveLiquidCount() + "개 · 헷갈리는 물체 " + negs + " · 가구 " + setup.configuredFurnitureCount + "개 · 시간 필터 " + (TemporalLiquidFilter.Active ? "켬" : "끔") +
                            "\n" + setup.BuildOnnxConditionLine();
        }
        var logs = panel != null ? panel.RecentLogs : null;
        var sb = new StringBuilder();
        if (panel != null && !string.IsNullOrEmpty(panel.StatusLine)) sb.AppendLine(panel.StatusLine);
        if (logs != null) for (int i = 0; i < logs.Count && i < 8; i++) sb.AppendLine(logs[i]);
        logText.text = sb.ToString();
    }

    static string Mmss(float s) { int v = Mathf.Max(0, Mathf.FloorToInt(s)); return (v / 60).ToString("00") + ":" + (v % 60).ToString("00"); }

    void OnDestroy()
    {
        if (warpMat != null) Destroy(warpMat);
        if (trailTex != null) Destroy(trailTex);
    }
}
