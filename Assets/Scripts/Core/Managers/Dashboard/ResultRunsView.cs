using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 결과 화면을 코드로 다시 배치(A안): 맨 위 실행 정보·저장 경로, 지표 평균±표준편차 카드, 회차별 표(스크롤).
/// 기존 Footer(CSV 저장·로그 저장·다시 실행)는 그대로 두고 'CSV 저장' 은 저장 경로를 보여 줌.
/// 화면 FPS(1000/평균 프레임 ms)와 초당 추론을 따로 표시.
/// </summary>
[DisallowMultipleComponent]
public sealed class ResultRunsView : MonoBehaviour
{
    SimulationDashboard dash;
    RectTransform root, content, head;
    Text title, pathText, footerPath;
    Image runTab, objectTab;
    ScrollRect scroll;
    bool showObjects;
    readonly List<Text> cardVals = new List<Text>();
    RunSet shown; int shownCount = -1; bool shownFinished;
    float nextCheck;

    static readonly string[] CardKeys = { "iou", "precision", "recall", "detect_rate", "detect_rate_seen", "fp_rate", "first_detect_s", "fps", "fps_low1", "infer_per_sim_s", "latency_ms", "coverage" };
    static readonly (string head, float w)[] Cols =
    {
        ("#", 0.03f), ("시드", 0.05f), ("방", 0.045f), ("바닥", 0.085f), ("액체 물/콜라", 0.07f), ("물체", 0.1f), ("IoU", 0.05f), ("prec.", 0.05f), ("recall", 0.05f),
        ("감지(시야)", 0.1f), ("오탐률", 0.06f), ("첫 감지", 0.06f), ("FPS / 1%", 0.07f), ("추론/s(시뮬)", 0.05f), ("지연", 0.05f), ("종료", 0.065f)
    };
    static readonly (string head, float w)[] ObjectCols =
    {
        ("분류", 0.16f), ("종류", 0.24f), ("C3 학습", 0.10f), ("노출", 0.12f),
        ("오탐", 0.12f), ("오탐/노출", 0.13f), ("틀린 확정", 0.13f)
    };

    public void Init(SimulationDashboard d)
    {
        dash = d;
        if (root != null) return;
        foreach (Transform c in transform)
            if (c.name == "ConditionBar" || c.name == "MetricGrid" || c.name.StartsWith("탐지 통계") || c.name.StartsWith("실험 정보")) c.gameObject.SetActive(false);
        root = DashUi.Rect(transform, "RunsLayout", Vector2.zero, Vector2.one, new Vector2(16f, 92f), new Vector2(-16f, -12f));
        title = DashUi.Label(root, "Title", "결과", 30, new Vector2(0f, 0.92f), new Vector2(1f, 1f), TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold);
        pathText = DashUi.Label(root, "Path", "", 18, new Vector2(0f, 0.87f), new Vector2(1f, 0.92f), TextAnchor.MiddleLeft, DashUi.Sub);
        title.rectTransform.anchorMax = new Vector2(0.71f, 1f);
        runTab = DashUi.Button(root, "RunTableTab", "회차별 결과", 18, new Vector2(0.73f, 0.93f), new Vector2(0.86f, 0.99f),
            () => SelectTable(false)).targetGraphic as Image;
        objectTab = DashUi.Button(root, "ObjectTableTab", "종류별 오탐", 18, new Vector2(0.87f, 0.93f), new Vector2(1f, 0.99f),
            () => SelectTable(true)).targetGraphic as Image;
        // 카드 2줄 × 6
        for (int i = 0; i < CardKeys.Length; i++)
        {
            int col = i % 6, row = i / 6;
            float x0 = col / 6f, x1 = (col + 1) / 6f, y1 = 0.86f - row * 0.11f, y0 = y1 - 0.11f;
            var card = DashUi.Box(root, "Card_" + CardKeys[i], new Vector2(x0, y0), new Vector2(x1, y1), DashUi.Panel, new Vector2(4f, 4f), new Vector2(-4f, -4f), true).rectTransform;
            string label = CardKeys[i]; foreach (var m in RunSet.Metrics) if (m.key == CardKeys[i]) label = m.label;
            DashUi.Label(card, "K", label, 18, new Vector2(0f, 0.56f), Vector2.one, TextAnchor.MiddleLeft, DashUi.Sub, FontStyle.Normal, new Vector2(14f, 0f), new Vector2(-8f, -4f));
            cardVals.Add(DashUi.Label(card, "V", "-", 26, Vector2.zero, new Vector2(1f, 0.6f), TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold, new Vector2(14f, 4f), new Vector2(-8f, 0f)));
        }
        // 표
        var table = DashUi.Box(root, "Table", new Vector2(0f, 0f), new Vector2(1f, 0.63f), DashUi.Panel, new Vector2(4f, 0f), new Vector2(-4f, -6f), true).rectTransform;
        head = DashUi.Box(table, "Head", new Vector2(0f, 1f), new Vector2(1f, 1f), DashUi.Bg, new Vector2(0f, -40f), Vector2.zero).rectTransform;
        var viewport = DashUi.Rect(table, "Viewport", Vector2.zero, Vector2.one, new Vector2(0f, 0f), new Vector2(-14f, -40f));
        viewport.gameObject.AddComponent<RectMask2D>();
        var vpImg = viewport.gameObject.AddComponent<Image>(); vpImg.color = new Color(1f, 1f, 1f, 0.001f);   // 스크롤 입력 받기
        content = DashUi.Rect(viewport, "Content", new Vector2(0f, 1f), new Vector2(1f, 1f));
        content.pivot = new Vector2(0.5f, 1f); content.sizeDelta = new Vector2(0f, 0f);
        var vl = content.gameObject.AddComponent<VerticalLayoutGroup>(); vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false; vl.spacing = 0f;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = table.gameObject.AddComponent<ScrollRect>(); sr.viewport = viewport; sr.content = content; sr.horizontal = false; sr.scrollSensitivity = 30f; sr.movementType = ScrollRect.MovementType.Clamped;
        scroll = sr;
        var bar = DashUi.Box(table, "Scrollbar", new Vector2(1f, 0f), new Vector2(1f, 1f), DashUi.Bg, new Vector2(-12f, 0f), new Vector2(0f, -40f));
        bar.raycastTarget = true;
        var sb = bar.gameObject.AddComponent<Scrollbar>(); sb.direction = Scrollbar.Direction.BottomToTop;
        var handle = DashUi.Box(bar.transform, "Handle", Vector2.zero, Vector2.one, DashUi.Line); handle.raycastTarget = true;
        sb.handleRect = handle.rectTransform; sb.targetGraphic = handle;
        sr.verticalScrollbar = sb; sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        // Footer: 'CSV 저장' 은 저장 경로 표시
        foreach (var b in GetComponentsInChildren<Button>(true))
        {
            var t = b.GetComponentInChildren<Text>(true);
            if (t != null && t.text.Replace(" ", "") == "CSV저장") b.onClick.AddListener(ShowSavedPath);
        }
        var footer = transform.Find("Footer");
        footerPath = DashUi.Label(footer != null ? footer : transform, "SavedPath", "", 18, new Vector2(0f, 0f), new Vector2(0.62f, 1f), TextAnchor.MiddleLeft, DashUi.Accent, FontStyle.Normal, new Vector2(20f, 0f), new Vector2(0f, 0f));
        if (footer != null) { var frt = (RectTransform)footer; if (frt.sizeDelta.y < 80f) footerPath.rectTransform.offsetMax = new Vector2(0f, 80f - frt.sizeDelta.y); }
    }

    void SelectTable(bool objects)
    {
        showObjects = objects;
        Rebuild();
        scroll.verticalNormalizedPosition = 1f;
    }

    void BuildRow(RectTransform row, string[] cells, int fs, bool bold, Color? color = null)
    {
        float x = 0f;
        var columns = showObjects ? ObjectCols : Cols;
        for (int i = 0; i < columns.Length; i++)
        {
            float w = columns[i].w;
            var t = DashUi.Label(row, "C" + i, i < cells.Length ? cells[i] : "", fs, new Vector2(x, 0f), new Vector2(x + w, 1f), i >= (showObjects ? 3 : 6) ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, color ?? DashUi.Ink, bold ? FontStyle.Bold : FontStyle.Normal, new Vector2(6f, 0f), new Vector2(-6f, 0f));
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            x += w;
        }
    }

    public void Show(RunSet set)
    {
        shown = set; shownCount = -1;
        Rebuild();
    }

    void Update()
    {
        if (dash == null || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.5f;
        var set = dash.CurrentRunSet;
        if (set != shown || (set != null && (set.records.Count != shownCount || set.finished != shownFinished))) { shown = set; Rebuild(); }
    }

    void Rebuild()
    {
        if (root == null) return;
        var set = shown;
        shownCount = set != null ? set.records.Count : 0; shownFinished = set != null && set.finished;
        DashUi.SetChip(runTab, !showObjects);
        DashUi.SetChip(objectTab, showObjects);
        for (int i = head.childCount - 1; i >= 0; i--) Destroy(head.GetChild(i).gameObject);
        var columns = showObjects ? ObjectCols : Cols;
        var headers = new string[columns.Length];
        for (int i = 0; i < columns.Length; i++) headers[i] = columns[i].head;
        BuildRow(head, headers, 18, true);
        for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);
        if (set == null) { title.text = "결과 없음"; pathText.text = ""; foreach (var v in cardVals) v.text = "-"; return; }
        title.text = (set.repeat ? "반복 테스트 결과 · " + set.timeScale + "x · " + set.records.Count + "/" + set.planned + "회" + (set.StuckCount > 0 ? " · 갇힘 " + set.StuckCount + "회" : "") : "단일 실행 결과") + " · " + set.model + " · " + set.startedAt + (set.finished ? "" : " (진행 중)");
        pathText.text = "저장: " + set.outDir + "/  (runs.csv · summary.md · summary.csv · conditions.csv" + (set.repeat ? " · config.json" : "") + ")";
        for (int i = 0; i < CardKeys.Length; i++)
        {
            foreach (var m in RunSet.Metrics)
            {
                if (m.key != CardKeys[i]) continue;
                var s = set.StatOf(m.get);
                string f(double v) => double.IsNaN(v) ? "-" : m.pct ? (v * 100).ToString(m.key == "fp_rate" ? "F2" : "F1") + "%" : v.ToString(m.key == "iou" || m.key == "precision" || m.key == "recall" ? "F3" : m.key == "first_detect_s" ? "F2" : "F0");
                cardVals[i].text = (set.records.Count > 1 ? f(s.mean) + " ± " + f(s.std) : f(s.mean)) + (s.n < set.records.Count ? "  (n=" + s.n + ")" : "");
            }
        }
        int idx = 0;
        if (showObjects)
        {
            pathText.text = "저장 " + set.outDir + "/  (objects.csv · object_fp_summary.md)";
            foreach (var o in set.ObjectTotals())
            {
                var row = DashUi.Box(content, "ObjectType" + idx, Vector2.zero, Vector2.one, idx % 2 == 0 ? DashUi.Panel : DashUi.Bg).rectTransform;
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
                BuildRow(row, new[] { RunSet.ObjectCategoryLabel(o.category), o.label, o.trainingGroup,
                    o.exposures.ToString("N0"), o.falsePositives.ToString("N0"), RunSet.ObjectFalsePositiveRate(o), o.falseConfirmations.ToString("N0") }, 18, false);
                idx++;
            }
            if (idx == 0)
            {
                var empty = DashUi.Label(content, "NoObjectData", "기록된 물체 없음", 18, Vector2.zero, Vector2.one, TextAnchor.MiddleCenter, DashUi.Sub);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 42f;
            }
            return;
        }
        foreach (var r in set.records)
        {
            var row = DashUi.Box(content, "Row" + r.index, Vector2.zero, Vector2.one, idx % 2 == 0 ? DashUi.Panel : DashUi.Bg).rectTransform;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
            var m = r.m;
            bool low = !double.IsNaN(m.iouMean) && m.iouMean < 0.7;
            BuildRow(row, new[]
            {
                r.index.ToString(), r.seed.ToString(), r.room, r.floor, r.water + " / " + r.cola, r.negCount > 0 ? r.negKinds : "없음",
                DashUi.F(m.iouMean), DashUi.F(m.precision), DashUi.F(m.recall), double.IsNaN(m.DetectRate) ? "-" : m.liquidsDetected + "/" + m.liquids + " (시야 " + m.liquidsSeenDetected + "/" + m.liquidsSeen + ")",
                DashUi.Pct(m.fpRate, "F2"), double.IsNaN(m.firstDetectS) ? "-" : m.firstDetectS.ToString("F1") + "s",
                DashUi.F(m.fpsMean, "F0") + " / " + DashUi.F(m.fpsLow1, "F0"), DashUi.F(m.inferPerSimSec, "F1") + (r.InferWarn ? " ⚠" : ""), DashUi.F(m.latencyMean, "F0") + "ms", EndLabel(r.endReason)
            }, 18, false, low ? new Color(0.7f, 0.1f, 0.1f, 1f) : (Color?)null);
            idx++;
        }
    }

    static string EndLabel(string e) => e == "coverage" ? "순회 완료" : e == "time_limit" ? "시간 제한" : e == "stuck" ? "갇힘" : e == "stopped" ? "중단" : e;

    void ShowSavedPath()
    {
        var set = dash != null ? dash.CurrentRunSet : null;
        if (set == null || string.IsNullOrEmpty(set.outDir)) { footerPath.text = "저장할 결과 없음"; return; }
        set.WriteSummary();
        footerPath.text = "저장됨: " + set.outDir + "/runs.csv";
    }
}
