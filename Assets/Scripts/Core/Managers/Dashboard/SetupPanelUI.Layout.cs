using UnityEngine;
using UnityEngine.UI;

public partial class SetupPanelUI
{
    const float RepeatDetailHeight = 470f;
    const float InferenceDetailHeight = 388f;
    const float ChoiceHeight = 36f;
    const float ColumnInset = 28f;
    const float EnvironmentHeight = 678f;
    RectTransform setupView, setupContent, setupRight, setupInferenceSection, setupInferenceDetail;
    RectTransform setupRepeatBasic, setupCounts, setupDensityNote;
    ScrollRect setupScroll;
    Button setupRepeatToggle, setupInferenceToggle;
    Text setupSummary, setupInferenceSummary, setupDensityText;
    string[] setupModelLabels;
    bool setupViewInitialized, setupRepeatExpanded, setupInferenceExpanded, setupRepeatVisible, setupDensityVisible;

    void BuildSetupView()
    {
        var buttons = GetComponentsInChildren<Button>(true);
        Button start = System.Array.Find(buttons, b => HasPersistentClick(b, nameof(SimulationDashboard.StartConfiguredSimulation)));
        var canvas = GetComponentInParent<Canvas>(true);
        if (start == null || canvas == null) return;

        var oldSections = new GameObject[transform.childCount];
        for (int i = 0; i < oldSections.Length; i++) oldSections[i] = transform.GetChild(i).gameObject;
        for (var ancestor = (RectTransform)transform; ancestor != canvas.transform; ancestor = (RectTransform)ancestor.parent)
            Stretch(ancestor, 0f, 0f, 0f, 0f);

        setupView = DashUi.Page(transform, "SetupLayout");
        DashUi.PageHeading(setupView, "실행 설정");

        BuildSetupScroll();
        BuildSetupEnvironment();
        BuildSetupRunControls();

        var footer = SetupCard(setupView, "SetupActions");
        footer.anchorMin = Vector2.zero;
        footer.anchorMax = Vector2.right;
        footer.offsetMin = new Vector2(DashUi.PageMargin, 24f);
        footer.offsetMax = new Vector2(-DashUi.PageMargin, 98f);
        setupSummary = SetupText(footer, "RunSummary", "", 24, DashUi.Ink, true);
        Stretch(setupSummary.rectTransform, 26f, 290f, 10f, 10f);
        var startRect = (RectTransform)start.transform;
        startRect.SetParent(footer, false);
        startRect.anchorMin = new Vector2(1f, 0f);
        startRect.anchorMax = Vector2.one;
        startRect.offsetMin = new Vector2(-268f, 14f);
        startRect.offsetMax = new Vector2(-14f, -14f);
        StyleSetupButton((Image)start.targetGraphic, 22, true);

        foreach (var section in oldSections) section.SetActive(false);
        ArrangeSetupContent();
    }

    void BuildSetupScroll()
    {
        var scroll = DashUi.Rect(setupView, "SetupScroll", Vector2.zero, Vector2.one,
            new Vector2(DashUi.PageMargin, 114f), new Vector2(-DashUi.PageMargin + 12f, -116f));
        var viewport = DashUi.Box(scroll, "Viewport", Vector2.zero, Vector2.one, Color.clear,
            Vector2.zero, new Vector2(-12f, 0f));
        viewport.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();
        setupContent = DashUi.Rect(viewport.transform, "Content", Vector2.up, Vector2.one);
        setupContent.pivot = Vector2.up;

        var track = DashUi.Box(scroll, "Scrollbar", Vector2.right, Vector2.one, DashUi.Surface,
            new Vector2(-7f, 0f), Vector2.zero);
        track.raycastTarget = true;
        var scrollbar = track.gameObject.AddComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        var slidingArea = DashUi.Rect(track.transform, "SlidingArea", Vector2.zero, Vector2.one);
        var handle = DashUi.Box(slidingArea, "Handle", Vector2.zero, Vector2.one, DashUi.ControlLine);
        handle.raycastTarget = true;
        scrollbar.handleRect = handle.rectTransform;
        scrollbar.targetGraphic = handle;

        setupScroll = scroll.gameObject.AddComponent<ScrollRect>();
        setupScroll.viewport = viewport.rectTransform;
        setupScroll.content = setupContent;
        setupScroll.horizontal = false;
        setupScroll.movementType = ScrollRect.MovementType.Clamped;
        setupScroll.scrollSensitivity = 58f;
        setupScroll.verticalScrollbar = scrollbar;
        setupScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    void BuildSetupEnvironment()
    {
        const float split = 0.57f;
        var environment = SetupCard(setupContent, "Environment");
        Top(environment, setupContent, 0f, 368f, 0f, 10f, 0f, split);
        SetupHeading(environment, "환경과 배치");
        AddSetupChoice(environment, "RoomSize", "방 크기", 72f, roomSizeChipsArray, "4 × 4", "8 × 8", "12 × 12");
        AddSetupChoice(environment, "Floor", "바닥 재질", 129f, floorChipsArray, "나무 판재", "타일", "화강암", "라미네이트");
        AddSetupChoice(environment, "Liquid", "액체 종류", 186f, liquidChipsArray);

        setupCounts = DashUi.Rect(environment, "Counts", Vector2.zero, Vector2.one);
        Top(setupCounts, environment, 253f, 85f, ColumnInset, ColumnInset);
        var furniture = DashUi.Rect(setupCounts, "Furniture", Vector2.zero, Vector2.one);
        Top(furniture, setupCounts, 0f, 94f, 0f, 14f, 0f, 0.5f);
        var liquid = DashUi.Rect(setupCounts, "LiquidCount", Vector2.zero, Vector2.one);
        Top(liquid, setupCounts, 0f, 94f, 14f, 0f, 0.5f, 1f);
        AddSetupSlider(furniture, "FurnitureCount", "가구 수", 0f, furnitureCountSlider, furnitureCountText);
        AddSetupSlider(liquid, "LiquidCount", "액체 수", 0f, liquidCountSlider, liquidCountText);

        setupDensityNote = DashUi.Rect(environment, "DensitySummary", Vector2.zero, Vector2.one);
        Top(setupDensityNote, environment, 253f, 70f, ColumnInset, ColumnInset);
        var densityTitle = SetupText(setupDensityNote, "Label", "가구 · 액체 · 잡동사니", 21, DashUi.Sub);
        Top(densityTitle.rectTransform, setupDensityNote, 0f, 38f, 0f, 0f, 0f, 0.40f);
        setupDensityText = SetupText(setupDensityNote, "Value", "", 21, DashUi.Ink, true);
        Top(setupDensityText.rectTransform, setupDensityNote, 0f, 38f, 6f, 0f, 0.40f, 1f);

        var lighting = SetupCard(setupContent, "Lighting");
        Top(lighting, setupContent, 388f, 290f, 0f, 10f, 0f, split);
        SetupHeading(lighting, "조명");
        AddSetupSlider(lighting, "Brightness", "밝기", 68f, lightIntensitySlider, lightIntensityText, ColumnInset);
        AddSetupSlider(lighting, "Temperature", "색온도", 141f, colorTempSlider, colorTempKelvinText, ColumnInset);
        AddSetupChoice(lighting, "RobotLight", "로봇 라이트", 221f, robotLightChipsArray, "켬", "끔");
    }

    void BuildSetupRunControls()
    {
        setupRight = SetupCard(setupContent, "RunAndInference");
        SetupHeading(setupRight, "실행 방식");
        var modes = DashUi.Rect(setupRight, "Modes", Vector2.zero, Vector2.one);
        Top(modes, setupRight, 72f, ChoiceHeight, ColumnInset, ColumnInset);
        ArrangeSetupChips(modes, batchModeChipsArray, 2, ChoiceHeight, "단일", "반복");

        setupRepeatBasic = DashUi.Rect(setupRight, "RepeatBasic", Vector2.zero, Vector2.one);
        Top(setupRepeatBasic, setupRight, 128f, 72f, ColumnInset, ColumnInset);
        EnsureRepeatOptions();

        setupInferenceSection = DashUi.Rect(setupRight, "InferenceSection", Vector2.zero, Vector2.one);
        var divider = DashUi.Box(setupInferenceSection, "Divider", Vector2.zero, Vector2.one, DashUi.Line);
        Top(divider.rectTransform, setupInferenceSection, 0f, 1f, 0f, 0f);
        var title = SetupText(setupInferenceSection, "Title", "추론 모델", DashUi.SectionTitleSize, DashUi.Ink, true);
        Top(title.rectTransform, setupInferenceSection, 14f, 48f, 0f, 0f);
        var models = DashUi.Rect(setupInferenceSection, "ModelChoices", Vector2.zero, Vector2.one);
        Top(models, setupInferenceSection, 68f, 82f, 0f, 0f);
        ArrangeSetupChips(models, modelSlotChipsArray, 3, ChoiceHeight);
        setupInferenceSummary = SetupText(setupInferenceSection, "InferenceTarget", "", 21, DashUi.Sub);
        Top(setupInferenceSummary.rectTransform, setupInferenceSection, 158f, 38f, 0f, 0f);
        setupInferenceToggle = SetupDisclosure(setupInferenceSection, "InferenceDetailsToggle", "추론 상세", () => {
            setupInferenceExpanded = !setupInferenceExpanded;
            ArrangeSetupContent();
        });
        setupRepeatToggle = SetupDisclosure(setupInferenceSection, "RepeatDetailsToggle", "반복 상세", () => {
            setupRepeatExpanded = !setupRepeatExpanded;
            ArrangeSetupContent();
        });
        Top((RectTransform)setupInferenceToggle.transform, setupInferenceSection, 209f, ChoiceHeight, 0f, 6f, 0f, 0.42f);
        Top((RectTransform)setupRepeatToggle.transform, setupInferenceSection, 209f, ChoiceHeight, 6f, 0f, 0.42f, 0.84f);

        setupInferenceDetail = DashUi.Rect(setupRight, "InferenceDetails", Vector2.zero, Vector2.one);
        if (modelFileText != null) {
            Top(modelFileText.rectTransform, setupInferenceDetail, 0f, 38f, 0f, 0f);
            StyleSetupText(modelFileText, 20, DashUi.Sub, TextAnchor.MiddleLeft);
        }
        if (resolutionDropdown != null) {
            var display = SetupText(setupInferenceDetail, "DisplayResolution", "카메라 표시 해상도", 21, DashUi.Sub);
            Top(display.rectTransform, setupInferenceDetail, 46f, ChoiceHeight, 0f, 0f, 0f, 0.48f);
            Top((RectTransform)resolutionDropdown.transform, setupInferenceDetail, 46f, ChoiceHeight, 0f, 0f, 0.48f, 1f);
            StyleSetupResolutionDropdown(resolutionDropdown);
        }
        AddSetupSlider(setupInferenceDetail, "Threshold", "신뢰도 임계값", 90f, probabilityThresholdSlider, probabilityThresholdText);
        AddSetupSlider(setupInferenceDetail, "PixelRatio", "최소 예측 면적 비율", 168f, minPixelRatioSlider, minPixelRatioText);
        AddSetupSlider(setupInferenceDetail, "Rate", "초당 추론 목표", 246f, inferenceIntervalSlider, inferenceIntervalText);
        AddSetupChoice(setupInferenceDetail, "StopOnDetect", "액체 근처에서 정지", 332f, stopOnDetectChipsArray, "켬", "끔", margin: 0f, labelEnd: 0.48f);
    }

    void ArrangeSetupContent()
    {
        if (setupRight == null) return;
        setupRepeatVisible = batchModeEnabled;
        setupDensityVisible = batchModeEnabled && repeatUseRoomDensity;
        setupRepeatBasic.gameObject.SetActive(setupRepeatVisible);
        setupRepeatToggle.gameObject.SetActive(setupRepeatVisible);
        setupCounts.gameObject.SetActive(!setupDensityVisible);
        setupDensityNote.gameObject.SetActive(setupDensityVisible);
        bool repeatsOpen = setupRepeatVisible && setupRepeatExpanded;
        float modelTop = setupRepeatVisible ? 222f : 130f;
        Top(setupInferenceSection, setupRight, modelTop, 246f, ColumnInset, ColumnInset);
        float detailTop = modelTop + 262f;
        if (repeatRoot != null) {
            repeatRoot.gameObject.SetActive(repeatsOpen);
            if (repeatsOpen) {
                Top(repeatRoot, setupRight, detailTop, RepeatDetailHeight, ColumnInset, ColumnInset);
                detailTop += RepeatDetailHeight + 12f;
            }
        }
        Top(setupInferenceDetail, setupRight, detailTop, InferenceDetailHeight, ColumnInset, ColumnInset);
        setupInferenceDetail.gameObject.SetActive(setupInferenceExpanded);
        SetSetupButtonLabel((Image)setupRepeatToggle.targetGraphic, setupRepeatExpanded ? "반복 상세 접기  ▲" : "반복 상세 펼치기  ▼");
        SetSetupButtonLabel((Image)setupInferenceToggle.targetGraphic, setupInferenceExpanded ? "추론 상세 접기  ▲" : "추론 상세 펼치기  ▼");
        float runHeight = detailTop + (setupInferenceExpanded ? InferenceDetailHeight : 0f) + 12f;
        Top(setupRight, setupContent, 0f, runHeight, 10f, 0f, 0.57f, 1f);
        setupContent.sizeDelta = new Vector2(0f, Mathf.Max(EnvironmentHeight, runHeight) + 2f);
        setupScroll.StopMovement();
    }

    void RefreshSetupView()
    {
        if (setupView == null || !isActiveAndEnabled) return;
        if (setupRepeatVisible != batchModeEnabled || setupDensityVisible != (batchModeEnabled && repeatUseRoomDensity))
            ArrangeSetupContent();

        int slot = segmentationDetector != null ? segmentationDetector.activeSlotIndex : -1;
        var config = segmentationDetector != null ? segmentationDetector.config : null;
        string model = setupModelLabels != null && slot >= 0 && slot < setupModelLabels.Length ? setupModelLabels[slot] : config?.modelAsset?.name ?? "모델 없음";
        string room = batchModeEnabled && repeatRandomRoom ? "방 크기 랜덤" : ResolveMapLabel().Replace("x", " × ") + " m";
        string mode = batchModeEnabled ? $"반복 {configuredIterations}회" : "단일 실행";
        string speed = batchModeEnabled ? $" · {repeatTimeScale}×" : "";
        setupSummary.text = $"{room} · {mode} · {model}{speed}";
        int rate = Mathf.RoundToInt(Mathf.Clamp(configuredInferenceRate, 1f, 30f));
        string input = config != null ? $"{config.inputResolution.x} × {config.inputResolution.y}" : "–";
        string threshold = config != null ? config.probabilityThreshold.ToString("F2") : "–";
        setupInferenceSummary.text = $"{input} · 임계값 {threshold} · 추론 목표 {rate} Hz";
        setupDensityText.text = $"방 크기에 맞춰 배치  ·  {repeatDensity:0.##}×";
    }

    InputField SetupRepeatInput(string name, string label, int value, float x0, float x1, UnityEngine.Events.UnityAction<string> onEnd)
    {
        float left = x0 == 0f ? 0f : 6f;
        float right = x1 == 1f ? 0f : 6f;
        var heading = SetupText(setupRepeatBasic, name + "Label", label, 20, DashUi.Sub);
        Top(heading.rectTransform, setupRepeatBasic, 0f, 31f, left, right, x0, x1);
        var input = DashUi.Input(setupRepeatBasic, name, value.ToString(), 20, Vector2.zero, Vector2.one, onEnd);
        Top((RectTransform)input.transform, setupRepeatBasic, 34f, ChoiceHeight, left, right, x0, x1);
        StyleSetupInput(input);
        return input;
    }

    void StyleSetupRepeatDetails()
    {
        foreach (var button in repeatRoot.GetComponentsInChildren<Button>(true))
            StyleSetupButton((Image)button.targetGraphic, 20);
        foreach (var input in repeatRoot.GetComponentsInChildren<InputField>(true))
            StyleSetupInput(input);
        foreach (var child in repeatRoot.GetComponentsInChildren<Text>(true)) {
            if (child.transform.parent != repeatRoot || child == repeatEstimateText) continue;
            StyleSetupText(child, 20, DashUi.Sub, TextAnchor.MiddleLeft);
        }
        StyleSetupText(repeatEstimateText, 18, DashUi.Sub, TextAnchor.MiddleLeft);
    }

    static void StyleSetupInput(InputField input)
    {
        input.textComponent.fontSize = 20;
    }

    static void StyleSetupResolutionDropdown(TMPro.TMP_Dropdown dropdown)
    {
        if (dropdown.targetGraphic is Image control) DashUi.Frame(control, DashUi.Panel, DashUi.ControlLine);
        DashUi.SetInteractionTint(dropdown);
        if (dropdown.captionText != null) {
            dropdown.captionText.font = DashUi.DropdownFont;
            dropdown.captionText.fontSize = 21f;
            dropdown.captionText.color = DashUi.Ink;
        }
        var arrow = dropdown.transform.Find("Arrow")?.GetComponent<Image>();
        if (arrow != null) arrow.color = DashUi.Sub;
        if (dropdown.template != null && dropdown.template.TryGetComponent<Image>(out var panel))
            DashUi.Frame(panel, DashUi.Panel, DashUi.Line);
        if (dropdown.itemText == null) return;
        dropdown.itemText.font = DashUi.DropdownFont;
        dropdown.itemText.color = DashUi.Ink;
        dropdown.itemText.fontSize = 20f;
        var item = dropdown.itemText.GetComponentInParent<Toggle>(true);
        if (item == null) return;
        if (item.targetGraphic != null) item.targetGraphic.color = DashUi.Panel;
        if (item.graphic != null) item.graphic.color = DashUi.Accent;
        DashUi.SetInteractionTint(item);
    }

    static void AddSetupChoice(RectTransform parent, string name, string label, float top, Image[] chips,
        string a = null, string b = null, string c = null, string d = null, float margin = ColumnInset, float labelEnd = 0.27f)
    {
        var row = DashUi.Rect(parent, name, Vector2.zero, Vector2.one);
        Top(row, parent, top, ChoiceHeight, margin, margin);
        var heading = SetupText(row, "Label", label, 21, DashUi.Sub);
        Top(heading.rectTransform, row, 0f, ChoiceHeight, 0f, 10f, 0f, labelEnd);
        var choices = DashUi.Rect(row, "Choices", Vector2.zero, Vector2.one);
        float end = chips.Length == 2 ? Mathf.Min(1f, labelEnd + 0.45f) : 1f;
        Top(choices, row, 0f, ChoiceHeight, 0f, 0f, labelEnd, end);
        ArrangeSetupChips(choices, chips, chips.Length, ChoiceHeight, a, b, c, d);
    }

    static void ArrangeSetupChips(RectTransform row, Image[] chips, int columns, float height, params string[] labels)
    {
        for (int i = 0; i < chips.Length; i++) {
            var chip = chips[i];
            if (chip == null) continue;
            int column = i % columns;
            Top(chip.rectTransform, row, i / columns * (height + 9f), height,
                column == 0 ? 0f : 5f, column == columns - 1 ? 0f : 5f, (float)column / columns, (float)(column + 1) / columns);
            StyleSetupButton(chip, 20);
            if (i < labels.Length && labels[i] != null) SetSetupButtonLabel(chip, labels[i]);
        }
    }

    static void AddSetupSlider(RectTransform parent, string name, string label, float top, Slider slider, Text value, float margin = 0f)
    {
        if (slider == null) return;
        var row = DashUi.Rect(parent, name, Vector2.zero, Vector2.one);
        Top(row, parent, top, 66f, margin, margin);
        var heading = SetupText(row, "Label", label, 21, DashUi.Sub);
        Top(heading.rectTransform, row, 0f, 33f, 0f, 0f, 0f, 0.55f);
        if (value != null) {
            Top(value.rectTransform, row, 0f, 33f, 0f, 0f, 0.55f, 1f);
            StyleSetupText(value, 21, DashUi.Ink, TextAnchor.MiddleRight, true);
        }
        var sliderRect = (RectTransform)slider.transform;
        Top(sliderRect, row, 35f, 28f, 7f, 7f);
        if (slider.TryGetComponent<Image>(out var sliderHitArea)) sliderHitArea.color = Color.clear;
        var background = slider.transform.Find("Background")?.GetComponent<Image>();
        if (background != null) background.color = Color.clear;
        var track = DashUi.Box(sliderRect, "Track", Vector2.zero, Vector2.one, DashUi.Line);
        CenterSetupSliderPart(track.rectTransform, 6f);
        track.transform.SetAsFirstSibling();
        if (slider.fillRect != null && slider.fillRect.TryGetComponent<Image>(out var fill)) {
            CenterSetupSliderPart((RectTransform)slider.fillRect.parent, 6f);
            fill.color = DashUi.Accent;
        }
        if (slider.handleRect != null && slider.handleRect.TryGetComponent<Image>(out var handle)) {
            CenterSetupSliderPart((RectTransform)slider.handleRect.parent, 14f);
            slider.handleRect.sizeDelta = new Vector2(14f, 0f);
            handle.color = DashUi.Accent;
        }
    }

    static void CenterSetupSliderPart(RectTransform part, float height)
    {
        part.anchorMin = new Vector2(0f, 0.5f);
        part.anchorMax = new Vector2(1f, 0.5f);
        part.offsetMin = new Vector2(0f, -height / 2f);
        part.offsetMax = new Vector2(0f, height / 2f);
    }

    static Button SetupDisclosure(RectTransform parent, string name, string label, UnityEngine.Events.UnityAction click)
    {
        return DashUi.Button(parent, name, label, 20, Vector2.zero, Vector2.one, click);
    }

    static RectTransform SetupCard(Transform parent, string name)
    {
        return DashUi.Box(parent, name, Vector2.zero, Vector2.one, DashUi.Panel, outline: true).rectTransform;
    }

    static void SetupHeading(RectTransform parent, string label)
    {
        var heading = SetupText(parent, "Heading", label, DashUi.SectionTitleSize, DashUi.Ink, true);
        Top(heading.rectTransform, parent, 16f, 45f, ColumnInset, ColumnInset);
    }

    static Text SetupText(Transform parent, string name, string text, int size, Color color, bool bold = false)
    {
        var value = DashUi.Label(parent, name, text, size, Vector2.zero, Vector2.one);
        StyleSetupText(value, size, color, TextAnchor.MiddleLeft, bold);
        return value;
    }

    static void StyleSetupText(Text text, int size, Color color, TextAnchor alignment, bool bold = false)
    {
        text.fontSize = size;
        text.resizeTextForBestFit = false;
        DashUi.SetFont(text, bold);
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
    }

    static void StyleSetupButton(Image chip, int fontSize, bool primary = false)
    {
        var text = chip.GetComponentInChildren<Text>(true);
        var tmp = chip.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (text == null && tmp != null) {
            text = SetupText(chip.transform, "Label", tmp.text, fontSize, DashUi.Ink);
            tmp.enabled = false;
        }
        var button = chip.GetComponent<Button>();
        if (button != null) DashUi.StyleButton(button, primary);
        if (text != null) {
            Stretch(text.rectTransform, 5f, 5f, 1f, 1f);
            StyleSetupText(text, fontSize, primary ? Color.white : DashUi.Ink, TextAnchor.MiddleCenter, true);
        }
    }

    static void SetSetupButtonLabel(Image chip, string label)
    {
        var text = chip.GetComponentInChildren<Text>(true);
        if (text != null) text.text = label;
        var tmp = chip.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (tmp != null) tmp.text = label;
    }

    static bool HasPersistentClick(Button button, string name = null)
    {
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            if (button.onClick.GetPersistentTarget(i) != null && button.onClick.GetPersistentListenerState(i) != UnityEngine.Events.UnityEventCallState.Off
                && (name == null || button.onClick.GetPersistentMethodName(i) == name)) return true;
        return false;
    }

    static void Top(RectTransform rect, RectTransform parent, float top, float height, float left, float right, float x0 = 0f, float x1 = 1f)
    {
        if (rect.parent != parent) rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(x0, 1f);
        rect.anchorMax = new Vector2(x1, 1f);
        rect.offsetMin = new Vector2(left, -top - height);
        rect.offsetMax = new Vector2(-right, -top);
    }

    static void Stretch(RectTransform rect, float left, float right, float bottom, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }
}
