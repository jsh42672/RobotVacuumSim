using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>완료 상태와 핵심 지표, 회차별·물체별 결과, 저장 동작을 표시한다.</summary>
[DisallowMultipleComponent]
public sealed class ResultRunsView : MonoBehaviour
{
    SimulationDashboard dash;
    RectTransform root, body, table, content, head;
    Text title, runInfo, footerPath, endValue;
    Image runTab, objectTab;
    ScrollRect scroll;
    bool showObjects;
    readonly Dictionary<string, Text> metricValues = new Dictionary<string, Text>();
    RunSet shown;
    int shownCount = -1, tableRows;
    bool shownFinished;
    float nextCheck;

    static readonly (string key, string label)[] KeyMetrics =
    {
        ("coverage", "순회율"), ("iou", "평균 IoU"), ("detect_rate", "전체 감지율"),
        ("detect_rate_seen", "시야 내 감지율"), ("fp_rate", "오탐률")
    };

    static readonly (string key, string label)[] OtherMetrics =
    {
        ("precision", "정밀도"), ("recall", "재현율"), ("first_detect_s", "첫 감지 · 초"), ("fps", "화면 FPS"),
        ("fps_low1", "FPS 1% low"), ("infer_per_sim_s", "추론/s · 시뮬레이션"), ("latency_ms", "지연 · ms")
    };

    static readonly (string label, float width)[] RunColumns =
    {
        ("회차", 74f), ("시드", 142f), ("방 크기", 99f), ("바닥", 150f), ("종료 상태", 132f), ("순회율", 108f),
        ("IoU", 94f), ("전체 감지", 122f), ("시야 내 감지", 127f), ("오탐률", 114f), ("물 / 콜라", 107f),
        ("정밀도", 106f), ("재현율", 106f), ("첫 감지", 115f), ("FPS / 1% low", 126f), ("추론/s", 86f),
        ("지연", 100f), ("헷갈리는 물체", 290f)
    };

    static readonly (string label, float width)[] ObjectColumns =
    {
        ("분류", 16f), ("종류", 24f), ("C3 학습", 12f), ("노출", 12f),
        ("오탐", 12f), ("오탐/노출", 12f), ("틀린 확정", 12f)
    };

    public void Init(SimulationDashboard dashboard)
    {
        dash = dashboard;
        if (root != null) return;

        var oldFooter = transform.Find("Footer");
        root = DashUi.Page(transform, "RunsLayout");
        var heading = DashUi.PageHeading(root, "실행 결과");
        title = heading.Find("Title").GetComponent<Text>();
        DashUi.Button(heading, "ResultSetup", "설정", 20, Vector2.right, Vector2.one, dash.GoToSetupPage,
            new Vector2(-136f, 16f), new Vector2(0f, -16f));

        body = DashUi.Rect(root, "ResultBody", Vector2.zero, Vector2.one,
            new Vector2(DashUi.PageMargin, 114f), new Vector2(-DashUi.PageMargin, -112f));
        runInfo = DashUi.Label(body, "RunInfo", "", 21, Vector2.up, Vector2.one, TextAnchor.MiddleLeft,
            DashUi.Sub, FontStyle.Normal, new Vector2(0f, -38f), Vector2.zero);
        BuildMetrics(body);

        runTab = DashUi.Button(body, "RunTableTab", "회차별 결과", 20, Vector2.up, Vector2.up,
            () => SelectTable(false), new Vector2(0f, -282f), new Vector2(178f, -244f)).targetGraphic as Image;
        objectTab = DashUi.Button(body, "ObjectTableTab", "물체별 오탐", 20, Vector2.up, Vector2.up,
            () => SelectTable(true), new Vector2(188f, -282f), new Vector2(366f, -244f)).targetGraphic as Image;
        BuildTable(body);
        BuildFooter(oldFooter);
    }

    void BuildMetrics(RectTransform body)
    {
        const int count = 6;
        for (int i = 0; i < count; i++)
        {
            var card = DashUi.Box(body, i == 0 ? "EndStatus" : $"Card_{KeyMetrics[i - 1].key}",
                new Vector2(i / (float)count, 1f), new Vector2((i + 1) / (float)count, 1f), DashUi.Panel,
                new Vector2(i == 0 ? 0f : 6f, -160f), new Vector2(i == count - 1 ? 0f : -6f, -51f), true).rectTransform;
            DashUi.Label(card, "Label", i == 0 ? "종료 상태" : KeyMetrics[i - 1].label, 20,
                new Vector2(0f, 0.6f), Vector2.one, TextAnchor.MiddleLeft, DashUi.Sub, FontStyle.Normal,
                new Vector2(18f, 0f), new Vector2(-12f, -10f));
            var value = DashUi.Label(card, "Value", "–", i == 0 ? 26 : 28, Vector2.zero, new Vector2(1f, 0.64f),
                TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold, new Vector2(18f, 10f), new Vector2(-12f, 0f));
            if (i == 0) endValue = value;
            else metricValues.Add(KeyMetrics[i - 1].key, value);
        }

        var strip = DashUi.Box(body, "OtherMetrics", Vector2.up, Vector2.one, DashUi.Panel,
            new Vector2(0f, -225f), new Vector2(0f, -173f), true).rectTransform;
        for (int i = 0; i < OtherMetrics.Length; i++)
        {
            var metric = OtherMetrics[i];
            float left = i / (float)OtherMetrics.Length, right = (i + 1) / (float)OtherMetrics.Length;
            var cell = DashUi.Rect(strip, metric.key, new Vector2(left, 0f), new Vector2(right, 1f),
                new Vector2(14f, 0f), new Vector2(-14f, 0f));
            if (i > 0) DashUi.Box(cell, "Separator", Vector2.zero, Vector2.up, DashUi.Line,
                new Vector2(-14f, 10f), new Vector2(-13f, -10f));
            DashUi.Label(cell, "Label", metric.label, 17, new Vector2(0f, 0.54f), Vector2.one, TextAnchor.MiddleLeft, DashUi.Sub);
            metricValues.Add(metric.key, DashUi.Label(cell, "Value", "–", 19, Vector2.zero, new Vector2(1f, 0.56f),
                TextAnchor.MiddleLeft, DashUi.Ink, FontStyle.Bold));
        }
    }

    void BuildTable(RectTransform body)
    {
        table = DashUi.Box(body, "Table", Vector2.zero, Vector2.one, DashUi.Panel, Vector2.zero, new Vector2(0f, -296f), true).rectTransform;
        var headerClip = DashUi.Rect(table, "HeaderViewport", Vector2.up, Vector2.one, new Vector2(2f, -46f), new Vector2(-14f, -2f));
        headerClip.gameObject.AddComponent<RectMask2D>();
        head = DashUi.Box(headerClip, "Head", Vector2.zero, Vector2.one, DashUi.Surface).rectTransform;
        head.pivot = new Vector2(0f, 0.5f);
        var viewport = DashUi.Box(table, "Viewport", Vector2.zero, Vector2.one, Color.clear, new Vector2(2f, 14f), new Vector2(-14f, -46f));
        viewport.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();
        content = DashUi.Rect(viewport.transform, "Content", Vector2.up, Vector2.one);
        content.pivot = Vector2.up;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll = table.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport.rectTransform;
        scroll.content = content;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        scroll.verticalScrollbar = TableScrollbar(table, true);
        scroll.horizontalScrollbar = TableScrollbar(table, false);
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        scroll.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        scroll.onValueChanged.AddListener(_ => SyncHeader());
    }

    static Scrollbar TableScrollbar(RectTransform table, bool vertical)
    {
        var bar = vertical
            ? DashUi.Box(table, "VerticalScrollbar", Vector2.right, Vector2.one, DashUi.Surface, new Vector2(-10f, 14f), new Vector2(-3f, -46f))
            : DashUi.Box(table, "HorizontalScrollbar", Vector2.zero, Vector2.right, DashUi.Surface, new Vector2(4f, 3f), new Vector2(-14f, 10f));
        bar.raycastTarget = true;
        var scrollbar = bar.gameObject.AddComponent<Scrollbar>();
        scrollbar.direction = vertical ? Scrollbar.Direction.BottomToTop : Scrollbar.Direction.LeftToRight;
        var handle = DashUi.Box(bar.transform, "Handle", Vector2.zero, Vector2.one, DashUi.ControlLine);
        handle.raycastTarget = true;
        scrollbar.handleRect = handle.rectTransform;
        scrollbar.targetGraphic = handle;
        return scrollbar;
    }

    void BuildFooter(Transform oldFooter)
    {
        var footer = DashUi.Box(root, "ResultActions", Vector2.zero, Vector2.right, DashUi.Panel,
            new Vector2(DashUi.PageMargin, 24f), new Vector2(-DashUi.PageMargin, 98f), true).rectTransform;
        footerPath = DashUi.Label(footer, "SavedPath", "", 19, Vector2.zero, Vector2.one, TextAnchor.MiddleLeft,
            DashUi.Sub, FontStyle.Normal, new Vector2(24f, 4f), new Vector2(-522f, -4f));
        if (oldFooter == null) return;
        foreach (var button in oldFooter.GetComponentsInChildren<Button>(true))
        {
            var label = button.GetComponentInChildren<Text>(true);
            switch (label?.text.Replace(" ", ""))
            {
                case "CSV저장":
                    SetFooterButton(button, footer, 488f, 342f);
                    button.onClick.AddListener(ShowSavedPath);
                    break;
                case "로그저장":
                    SetFooterButton(button, footer, 330f, 184f);
                    button.onClick.AddListener(dash.SaveExperimentJson);
                    break;
                case "다시실행":
                    SetFooterButton(button, footer, 172f, 14f, true);
                    break;
            }
        }
        oldFooter.gameObject.SetActive(false);
    }

    static void SetFooterButton(Button button, RectTransform parent, float left, float right, bool primary = false)
    {
        var rect = (RectTransform)button.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.right;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-left, 14f);
        rect.offsetMax = new Vector2(-right, -14f);
        DashUi.StyleButton(button, primary);
        var label = button.GetComponentInChildren<Text>(true);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(6f, 2f);
        label.rectTransform.offsetMax = new Vector2(-6f, -2f);
        label.alignment = TextAnchor.MiddleCenter;
        label.fontSize = 20;
        label.resizeTextForBestFit = false;
        label.raycastTarget = false;
    }

    void SyncHeader()
    {
        head.anchoredPosition = new Vector2(content.anchoredPosition.x, 0f);
    }

    void SelectTable(bool objects)
    {
        if (showObjects == objects) return;
        showObjects = objects;
        Rebuild();
        Canvas.ForceUpdateCanvases();
        scroll.normalizedPosition = new Vector2(0f, 1f);
        SyncHeader();
    }

    void BuildRow(RectTransform row, string[] cells, bool header, bool lowIoU = false)
    {
        var columns = showObjects ? ObjectColumns : RunColumns;
        float totalWidth = columns.Sum(column => column.width), x = 0f;
        for (int i = 0; i < columns.Length; i++)
        {
            float width = columns[i].width / totalWidth;
            bool numeric = showObjects ? i >= 3 : i >= 5 && i < 17;
            var color = lowIoU && i == 6 ? DashUi.Warn : DashUi.Ink;
            DashUi.Label(row, "C" + i, cells[i], 19, new Vector2(x, 0f), new Vector2(x + width, 1f),
                numeric ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, color, header ? FontStyle.Bold : FontStyle.Normal,
                new Vector2(14f, 0f), new Vector2(-12f, 0f));
            x += width;
        }
    }

    public void Show(RunSet set)
    {
        if (shown != set) {
            showObjects = false;
            footerPath.text = set == null ? "" : "저장 위치  " + set.outDir;
        }
        shown = set;
        Rebuild();
        scroll.normalizedPosition = new Vector2(0f, 1f);
    }

    void Update()
    {
        if (dash == null || Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.5f;
        var set = dash.CurrentRunSet;
        if (set != shown) Show(set);
        else if (set != null && (set.records.Count != shownCount || set.finished != shownFinished)) Rebuild();
    }

    void LateUpdate()
    {
        if (table != null) FitTable();
    }

    void Rebuild()
    {
        shownCount = shown?.records.Count ?? 0;
        shownFinished = shown?.finished == true;
        DashUi.SetChip(runTab, !showObjects);
        DashUi.SetChip(objectTab, showObjects);
        scroll.horizontal = !showObjects;
        float extraWidth = showObjects ? 0f : RunColumns.Sum(column => column.width) - (1920f - DashUi.PageMargin * 2f - 16f);
        content.sizeDelta = new Vector2(extraWidth, content.sizeDelta.y);
        head.sizeDelta = new Vector2(extraWidth, 0f);

        ClearRows(head);
        ClearRows(content);
        BuildRow(head, (showObjects ? ObjectColumns : RunColumns).Select(column => column.label).ToArray(), true);
        title.text = shown == null ? "실행 결과" : shown.repeat ? "반복 실행 결과" : "단일 실행 결과";
        runInfo.text = shown == null ? "" : $"{shown.model}   ·   {shownCount}/{shown.planned}회   ·   {shown.timeScale:0.##}×   ·   {shown.startedAt}";
        endValue.text = FormatEndStatus();

        foreach (var metric in RunSet.Metrics)
        {
            if (!metricValues.TryGetValue(metric.key, out var value)) continue;
            if (shown == null) { value.text = "–"; continue; }
            var stat = shown.StatOf(metric.get);
            string Format(double number)
            {
                if (double.IsNaN(number)) return "–";
                if (metric.pct) return DashUi.Pct(number, metric.key == "fp_rate" ? "F2" : "F1");
                return DashUi.F(number, metric.key == "iou" || metric.key == "precision" || metric.key == "recall"
                    ? "F3" : metric.key == "first_detect_s" ? "F2" : "F0");
            }
            value.text = stat.n > 1 ? $"{Format(stat.mean)} ± {Format(stat.std)}" : Format(stat.mean);
            if (stat.n > 0 && stat.n < shownCount) value.text += $" (n={stat.n})";
        }

        int index = 0;
        if (shown != null && showObjects)
        {
            foreach (var entry in shown.ObjectTotals())
            {
                var row = CreateRow("ObjectType" + index, index++);
                BuildRow(row, new[] { RunSet.ObjectCategoryLabel(entry.category), entry.label, entry.trainingGroup,
                    entry.exposures.ToString("N0"), entry.falsePositives.ToString("N0"), RunSet.ObjectFalsePositiveRate(entry),
                    entry.falseConfirmations.ToString("N0") }, false);
            }
        }
        else if (shown != null)
        {
            foreach (var record in shown.records)
            {
                var row = CreateRow("Row" + record.index, index++);
                var m = record.m;
                BuildRow(row, new[] { record.index.ToString(), record.seed.ToString(), record.room, record.floor, EndLabel(record.endReason),
                    DashUi.Pct(record.coverage / 100.0), DashUi.F(m.iouMean),
                    m.liquids > 0 ? $"{m.liquidsDetected}/{m.liquids}" : "–",
                    m.liquidsSeen > 0 ? $"{m.liquidsSeenDetected}/{m.liquidsSeen}" : "–", DashUi.Pct(m.fpRate, "F2"),
                    $"{record.water} / {record.cola}", DashUi.F(m.precision), DashUi.F(m.recall),
                    double.IsNaN(m.firstDetectS) ? "–" : $"{m.firstDetectS:F1}s",
                    $"{DashUi.F(m.fpsMean, "F0")} / {DashUi.F(m.fpsLow1, "F0")}",
                    DashUi.F(m.inferPerSimSec, "F1") + (record.InferWarn ? " !" : ""), DashUi.F(m.latencyMean, "F0") + " ms",
                    record.negCount > 0 ? record.negKinds : "없음" }, false, m.iouMean < 0.7);
            }
        }

        if (index == 0)
        {
            var empty = DashUi.Label(content, "NoRows", showObjects ? "기록된 물체 없음" : "기록된 회차 없음",
                20, Vector2.zero, Vector2.one, TextAnchor.MiddleCenter, DashUi.Sub);
            empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;
        }
        tableRows = index;
        FitTable();
    }

    void FitTable()
    {
        float available = body.rect.height + table.offsetMax.y;
        float height = Mathf.Max(200f, 64f + tableRows * 50f);
        float bottom = Mathf.Max(0f, available - height);
        if (!Mathf.Approximately(table.offsetMin.y, bottom))
            table.offsetMin = new Vector2(0f, bottom);
    }

    static void ClearRows(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--) {
            var child = parent.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }
    }

    RectTransform CreateRow(string name, int index)
    {
        var row = DashUi.Box(content, name, Vector2.zero, Vector2.one, index % 2 == 0 ? DashUi.Panel : DashUi.Bg).rectTransform;
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 50f;
        DashUi.Box(row, "Rule", Vector2.zero, Vector2.right, DashUi.Line, Vector2.zero, Vector2.up);
        return row;
    }

    string FormatEndStatus()
    {
        if (shown == null) return "–";
        if (!shown.finished) return "진행 중";
        if (shownCount == 1 && !shown.repeat) return EndLabel(shown.records[0].endReason);
        var groups = shown.records.GroupBy(record => EndLabel(record.endReason)).ToArray();
        return groups.Length == 1 ? $"{groups[0].Key} {shownCount}회" : $"{shownCount}회 종료";
    }

    static string EndLabel(string reason) => reason switch
    {
        "coverage" => "순회 완료",
        "time_limit" => "시간 제한",
        "stuck" => "갇힘",
        "stopped" => "중단",
        "setup_fail" => "준비 실패",
        _ => string.IsNullOrEmpty(reason) ? "–" : reason
    };

    void ShowSavedPath()
    {
        var set = dash.CurrentRunSet;
        if (set == null || string.IsNullOrEmpty(set.outDir)) {
            footerPath.text = "저장할 결과 없음";
            return;
        }
        set.WriteSummary();
        footerPath.text = "저장됨  " + set.outDir + "/runs.csv";
    }
}
