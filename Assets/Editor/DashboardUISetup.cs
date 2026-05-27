using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Tools > Robot Vacuum > Setup Dashboard UI Hierarchy
/// SimulationDashboardUI가 붙은 오브젝트를 찾아 Canvas 계층을 생성하고
/// 모든 [SerializeField] 레퍼런스를 자동으로 Inspector에 채웁니다.
/// </summary>
public static class DashboardUISetup
{
    enum DashboardCapturePage
    {
        Setup,
        Simulation,
        Result
    }

    // ── Colors ────────────────────────────────────────────────────────
    static readonly Color ColBg         = new Color(0.972f, 0.968f, 0.956f, 1f);
    static readonly Color ColSurface    = Color.white;
    static readonly Color ColChrome     = new Color(0.942f, 0.936f, 0.910f, 1f);
    static readonly Color ColPanel      = new Color(0.965f, 0.962f, 0.940f, 1f);
    static readonly Color ColBorder     = new Color(0f, 0f, 0f, 0.18f);
    static readonly Color ColStrongBorder = new Color(0.05f, 0.05f, 0.05f, 1f);
    static readonly Color ColActive     = new Color(0.06f, 0.06f, 0.06f, 1f);
    static readonly Color ColTextPrimary   = new Color(0.08f, 0.08f, 0.08f, 1f);
    static readonly Color ColTextSecondary = new Color(0.36f, 0.36f, 0.36f, 1f);
    static readonly Color ColTextTertiary  = new Color(0.62f, 0.62f, 0.62f, 1f);
    static readonly Color ColOk    = new Color(0.23f, 0.43f, 0.07f, 1f);
    static readonly Color ColOkBg  = new Color(0.918f, 0.957f, 0.870f, 1f);

    static Font _font;
    static SerializedObject _so;
    static SimulationDashboardUI _dashboard;

    struct DashboardCaptureState
    {
        public bool valid;
        public object page;
        public object resultSnapshot;
        public bool hasResultSnapshot;
        public int currentEnvironmentSeed;
        public Vector2 screenFrameOffsetMin;
        public Vector2 screenFrameOffsetMax;
    }

    // ── Entry point ────────────────────────────────────────────────────
    [MenuItem("Tools/Robot Vacuum/Setup Dashboard UI Hierarchy")]
    public static void Setup()
    {
        _dashboard = Object.FindAnyObjectByType<SimulationDashboardUI>();
        if (_dashboard == null) {
            Debug.LogError("[DashboardUISetup] SimulationDashboardUI를 씬에서 찾을 수 없습니다. 먼저 GameObject에 컴포넌트를 추가하세요.");
            return;
        }

        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _so   = new SerializedObject(_dashboard);

        // 기존 Canvas 제거
        var existing = GameObject.Find("SimulationDashboardCanvas");
        if (existing != null) {
            Undo.DestroyObjectImmediate(existing);
            Debug.Log("[DashboardUISetup] 기존 Canvas 제거됨");
        }

        BuildCanvas();

        _so.ApplyModifiedProperties();
        EditorUtility.SetDirty(_dashboard);
        EditorSceneManager.SaveScene(_dashboard.gameObject.scene);
        Debug.Log("[DashboardUISetup] 완료 — Canvas 생성 및 Inspector 레퍼런스 자동 연결됨.");
    }

    [MenuItem("Tools/Robot Vacuum/Capture Dashboard UI Snapshot")]
    public static void CaptureDashboardSnapshot()
    {
        CaptureDashboardSnapshotInternal(DashboardCapturePage.Setup);
    }

    [MenuItem("Tools/Robot Vacuum/Capture Result UI Snapshot")]
    public static void CaptureResultSnapshot()
    {
        CaptureDashboardSnapshotInternal(DashboardCapturePage.Result);
    }

    [MenuItem("Tools/Robot Vacuum/Capture Result UI Snapshot (Detected Preview)")]
    public static void CaptureDetectedResultPreviewSnapshot()
    {
        CaptureDashboardSnapshotInternal(DashboardCapturePage.Result, true);
    }

    static void CaptureDashboardSnapshotInternal(DashboardCapturePage page, bool useDetectedPreview = false)
    {
        const int captureWidth = 1440;
        const int captureHeight = 1024;

        var canvas = Object.FindAnyObjectByType<Canvas>(FindObjectsInactive.Include);
        var dashboard = Object.FindAnyObjectByType<SimulationDashboardUI>(FindObjectsInactive.Include);
        if (canvas == null || canvas.name != "SimulationDashboardCanvas")
        {
            var canvasObject = GameObject.Find("SimulationDashboardCanvas");
            if (canvasObject != null)
                canvas = canvasObject.GetComponent<Canvas>();
        }

        if (canvas == null)
        {
            Debug.LogError("[DashboardUISetup] SimulationDashboardCanvas not found for capture.");
            return;
        }

        DashboardCaptureState captureState = SaveCaptureState(dashboard);
        PrepareDashboardCapture(dashboard, canvas.gameObject, page, useDetectedPreview);

        string directory = Path.Combine(Application.dataPath, "Screenshots");
        Directory.CreateDirectory(directory);
        string absolutePath = Path.Combine(directory, $"dashboard-ui-{DateTime.Now:yyyyMMdd-HHmmss}.png");

        Camera tempCamera = null;
        RenderTexture renderTexture = null;
        var originalRenderMode = canvas.renderMode;
        var originalWorldCamera = canvas.worldCamera;
        float originalPlaneDistance = canvas.planeDistance;

        try
        {
            var cameraObject = new GameObject("DashboardUICaptureCamera");
            cameraObject.hideFlags = HideFlags.HideAndDontSave;
            tempCamera = cameraObject.AddComponent<Camera>();
            tempCamera.clearFlags = CameraClearFlags.SolidColor;
            tempCamera.backgroundColor = ColBg;
            tempCamera.orthographic = true;
            tempCamera.orthographicSize = captureHeight * 0.5f;
            tempCamera.nearClipPlane = 0.1f;
            tempCamera.farClipPlane = 5000f;
            tempCamera.cullingMask = ~0;
            tempCamera.allowHDR = false;
            tempCamera.allowMSAA = false;
            tempCamera.transform.position = new Vector3(0f, 0f, -500f);
            tempCamera.transform.rotation = Quaternion.identity;

            renderTexture = new RenderTexture(captureWidth, captureHeight, 24, RenderTextureFormat.ARGB32);
            renderTexture.Create();
            tempCamera.targetTexture = renderTexture;

            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = tempCamera;
            canvas.planeDistance = 100f;

            Canvas.ForceUpdateCanvases();
            tempCamera.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = renderTexture;
            var texture = new Texture2D(captureWidth, captureHeight, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0f, 0f, captureWidth, captureHeight), 0, 0);
            texture.Apply();
            File.WriteAllBytes(absolutePath, texture.EncodeToPNG());
            RenderTexture.active = previous;
            Object.DestroyImmediate(texture);

            Debug.Log($"[DashboardUISetup] Saved dashboard capture to: {absolutePath}");
        }
        finally
        {
            canvas.renderMode = originalRenderMode;
            canvas.worldCamera = originalWorldCamera;
            canvas.planeDistance = originalPlaneDistance;
            RestoreCaptureState(dashboard, captureState);

            if (renderTexture != null)
            {
                renderTexture.Release();
                Object.DestroyImmediate(renderTexture);
            }

            if (tempCamera != null)
                Object.DestroyImmediate(tempCamera.gameObject);

            AssetDatabase.Refresh();
        }
    }

    static DashboardCaptureState SaveCaptureState(SimulationDashboardUI dashboard)
    {
        DashboardCaptureState state = new DashboardCaptureState();
        if (dashboard == null)
            return state;

        state.valid = true;
        state.page = GetInstanceField(dashboard, "page");
        state.resultSnapshot = GetInstanceField(dashboard, "resultSnapshot");
        object hasSnapshot = GetInstanceField(dashboard, "hasResultSnapshot");
        state.hasResultSnapshot = hasSnapshot is bool value && value;
        object seed = GetInstanceField(dashboard, "currentEnvironmentSeed");
        state.currentEnvironmentSeed = seed is int seedValue ? seedValue : 0;

        RectTransform screenFrame = GetInstanceField(dashboard, "screenFrame") as RectTransform;
        if (screenFrame != null) {
            state.screenFrameOffsetMin = screenFrame.offsetMin;
            state.screenFrameOffsetMax = screenFrame.offsetMax;
        }

        return state;
    }

    static void RestoreCaptureState(SimulationDashboardUI dashboard, DashboardCaptureState state)
    {
        if (dashboard == null || !state.valid)
            return;

        SetInstanceField(dashboard, "page", state.page);
        SetInstanceField(dashboard, "resultSnapshot", state.resultSnapshot);
        SetInstanceField(dashboard, "hasResultSnapshot", state.hasResultSnapshot);
        SetInstanceField(dashboard, "currentEnvironmentSeed", state.currentEnvironmentSeed);

        RectTransform screenFrame = GetInstanceField(dashboard, "screenFrame") as RectTransform;
        if (screenFrame != null) {
            screenFrame.offsetMin = state.screenFrameOffsetMin;
            screenFrame.offsetMax = state.screenFrameOffsetMax;
        }

        InvokePrivateNoArg(dashboard, "RefreshAll");
    }

    static void PrepareDashboardCapture(SimulationDashboardUI dashboard, GameObject canvasRoot, DashboardCapturePage page, bool useDetectedPreview)
    {
        if (canvasRoot != null)
            canvasRoot.SetActive(true);

        if (dashboard == null)
            return;

        switch (page)
        {
            case DashboardCapturePage.Setup:
                dashboard.GoToSetupPage();
                break;
            case DashboardCapturePage.Simulation:
                dashboard.GoToSimulationPage();
                break;
            case DashboardCapturePage.Result:
                dashboard.GoToSetupPage();
                dashboard.GoToResultPage();
                break;
        }

        if (page == DashboardCapturePage.Result && useDetectedPreview)
            ApplyDetectedResultPreviewSnapshot(dashboard);

        var serializedObject = new SerializedObject(dashboard);
        SetCaptureTargetActive(serializedObject, "setupRoot", page == DashboardCapturePage.Setup);
        SetCaptureTargetActive(serializedObject, "simulationRoot", page == DashboardCapturePage.Simulation);
        SetCaptureTargetActive(serializedObject, "resultRoot", page == DashboardCapturePage.Result);
        SetCaptureTargetActive(serializedObject, "sectionTagText", true);
        SetCaptureTargetActive(serializedObject, "sectionTitleText", true);

        var screenFrameRef = serializedObject.FindProperty("screenFrame");
        if (screenFrameRef != null && screenFrameRef.objectReferenceValue is RectTransform screenFrame)
        {
            screenFrame.offsetMin = new Vector2(0f, 52f);
            screenFrame.offsetMax = new Vector2(0f, -60f);
        }

        InvokePrivateNoArg(dashboard, "RefreshAll");
    }

    static void ApplyDetectedResultPreviewSnapshot(SimulationDashboardUI dashboard)
    {
        Type dashboardType = dashboard.GetType();
        Type snapshotType = dashboardType.GetNestedType("DashboardResultSnapshot", BindingFlags.NonPublic);
        if (snapshotType == null)
            return;

        object snapshot = Activator.CreateInstance(snapshotType);
        SetSnapshotField(snapshotType, snapshot, "onnxRuns", 18);
        SetSnapshotField(snapshotType, snapshot, "onnxAttempts", 18);
        SetSnapshotField(snapshotType, snapshot, "rawLiquidFrames", 4);
        SetSnapshotField(snapshotType, snapshot, "acceptedDetections", 2);
        SetSnapshotField(snapshotType, snapshot, "confidence", 0.94f);
        SetSnapshotField(snapshotType, snapshot, "hasWorldPosition", true);
        SetSnapshotField(snapshotType, snapshot, "worldPosition", new Vector3(1.6f, 0f, -0.8f));
        SetSnapshotField(snapshotType, snapshot, "liquidType", "우유");
        SetSnapshotField(snapshotType, snapshot, "fps", 17f);
        SetSnapshotField(snapshotType, snapshot, "hasEvalMetrics", true);
        SetSnapshotField(snapshotType, snapshot, "meanIou", 0.71f);
        SetSnapshotField(snapshotType, snapshot, "precision", 0.92f);
        SetSnapshotField(snapshotType, snapshot, "recall", 0.88f);
        SetSnapshotField(snapshotType, snapshot, "f1Score", 0.90f);
        SetSnapshotField(snapshotType, snapshot, "groundTruthCount", 2);
        SetSnapshotField(snapshotType, snapshot, "elapsedSeconds", 84f);
        SetSnapshotField(snapshotType, snapshot, "hasAnyOnnxDetection", true);
        SetSnapshotField(snapshotType, snapshot, "hasAcceptedDetection", true);
        SetSnapshotField(snapshotType, snapshot, "onnxStatus", "OK 18/18 17FPS");
        SetSnapshotField(snapshotType, snapshot, "mapLabel", "맵 A (거실형)");
        SetSnapshotField(snapshotType, snapshot, "floorLabel", "목재 플랭크");
        SetSnapshotField(snapshotType, snapshot, "lightingLabel", "Normal / 6500K");
        SetSnapshotField(snapshotType, snapshot, "coveragePercent", 93f);

        SetInstanceField(dashboard, "resultSnapshot", snapshot);
        SetInstanceField(dashboard, "hasResultSnapshot", true);
        SetInstanceField(dashboard, "currentEnvironmentSeed", 987654);
    }

    static void SetSnapshotField(Type snapshotType, object snapshot, string fieldName, object value)
    {
        FieldInfo field = snapshotType.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null)
            field.SetValue(snapshot, value);
    }

    static void SetInstanceField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null)
            field.SetValue(target, value);
    }

    static object GetInstanceField(object target, string fieldName)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field != null ? field.GetValue(target) : null;
    }

    static void SetCaptureTargetActive(SerializedObject serializedObject, string propertyName, bool active)
    {
        var property = serializedObject.FindProperty(propertyName);
        if (property == null)
            return;

        if (property.objectReferenceValue is GameObject go)
            go.SetActive(active);
        else if (property.objectReferenceValue is Component component)
            component.gameObject.SetActive(active);
    }

    static void InvokePrivateNoArg(object target, string methodName)
    {
        if (target == null)
            return;

        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        method?.Invoke(target, null);
    }

    // ── Canvas 최상위 ─────────────────────────────────────────────────
    static void BuildCanvas()
    {
        var canvasGO = new GameObject("SimulationDashboardCanvas");
        Undo.RegisterCreatedObjectUndo(canvasGO, "Create Dashboard Canvas");

        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1450;

        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1360f, 980f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();
        Assign("canvasRoot", canvasGO);

        // Background
        var bg = NewRect("Background", canvasGO.transform);
        Stretch(bg); AddImage(bg.gameObject, ColBg);

        // AppRoot (860×620 중앙 고정)
        var appRoot = NewRect("AppRoot", canvasGO.transform);
        appRoot.anchorMin = appRoot.anchorMax = appRoot.pivot = Vector2.one * 0.5f;
        appRoot.sizeDelta = new Vector2(1100f, 900f);

        // 섹션 태그 / 제목
        Assign("sectionTagText",   CreateText("SectionTag",   appRoot, "W-01", 10, ColTextTertiary,  TextAnchor.UpperLeft, new Vector2(0f, -4f),  new Vector2(160f, -24f)));
        Assign("sectionTitleText", CreateText("SectionTitle", appRoot, "Setup - 시뮬레이션 설정", 15, ColTextPrimary, TextAnchor.UpperLeft, new Vector2(0f, -28f), new Vector2(560f, -52f)));

        // Screen frame
        var screen = NewRect("Screen", appRoot);
        screen.anchorMin = Vector2.zero; screen.anchorMax = Vector2.one;
        screen.offsetMin = new Vector2(0f, 52f); screen.offsetMax = new Vector2(0f, -60f);
        AddImage(screen.gameObject, ColSurface);
        AddOutline(screen.gameObject, ColStrongBorder, new Vector2(1.4f, -1.4f));
        Assign("screenFrame", screen);

        // Window bar
        var chrome = NewRect("WindowBar", screen);
        chrome.anchorMin = new Vector2(0f, 1f); chrome.anchorMax = Vector2.one;
        chrome.pivot = new Vector2(0.5f, 1f); chrome.sizeDelta = new Vector2(0f, 32f);
        AddImage(chrome.gameObject, ColChrome);
        var chromeLine = NewRect("BottomLine", chrome);
        chromeLine.anchorMin = Vector2.zero; chromeLine.anchorMax = new Vector2(1f, 0f);
        chromeLine.pivot = new Vector2(0.5f, 0f); chromeLine.sizeDelta = new Vector2(0f, 1f);
        AddImage(chromeLine.gameObject, ColBorder);
        for (int i = 0; i < 3; i++) {
            var dot = NewRect("Dot" + i, chrome);
            dot.anchorMin = dot.anchorMax = new Vector2(0f, 0.5f);
            dot.pivot = new Vector2(0.5f, 0.5f); dot.sizeDelta = new Vector2(8f, 8f);
            dot.anchoredPosition = new Vector2(18f + i * 14f, 0f);
            AddImage(dot.gameObject, new Color(0f, 0f, 0f, 0.22f));
        }
        Assign("windowTitleText", CreateText("WindowTitle", chrome, "Setup", 11, ColTextSecondary, TextAnchor.MiddleLeft, new Vector2(62f, -4f), new Vector2(-12f, -28f)));

        // ScreenBody
        var body = NewRect("ScreenBody", screen);
        body.anchorMin = Vector2.zero; body.anchorMax = Vector2.one;
        body.offsetMin = new Vector2(14f, 12f); body.offsetMax = new Vector2(-14f, -42f);

        BuildSetupPage(body);
        BuildSimulationPage(body);
        BuildResultPage(body);
    }

    // ── Setup Page ────────────────────────────────────────────────────
    static void BuildSetupPage(RectTransform body)
    {
        var root = NewRect("SetupPage", body); Stretch(root);
        Assign("setupRoot", root.gameObject);

        var modelPanel = MakePanel(root, "모델 설정",  new Vector2(0f, 0.08f),    new Vector2(0.21f, 1f),  Vector2.zero,        new Vector2(-8f, 0f));
        var envPanel   = MakePanel(root, "환경 조건",  new Vector2(0.225f, 0.08f), new Vector2(0.71f, 1f),  new Vector2(8f, 0f), new Vector2(-8f, 0f));
        var liqPanel   = MakePanel(root, "액체 조건",  new Vector2(0.725f, 0.08f), new Vector2(1f, 1f),     new Vector2(8f, 0f), Vector2.zero);

        // ── Model panel ───
        float y = 54f;
        MakeLabel(modelPanel, "추론 모델", y); y += 28f;

        string[] slotNames = { "SegFormer", "DeepLabV3+" };
        var modelChips = new Image[slotNames.Length];
        for (int i = 0; i < slotNames.Length; i++) {
            var chip = NewRect("ModelSlot_" + i, modelPanel);
            chip.anchorMin = new Vector2(0f, 1f); chip.anchorMax = new Vector2(1f, 1f);
            chip.pivot = new Vector2(0.5f, 1f);
            chip.offsetMin = new Vector2(12f, -y - 22f); chip.offsetMax = new Vector2(-12f, -y);
            modelChips[i] = AddImage(chip.gameObject, ColSurface, true);
            AddOutline(chip.gameObject, ColBorder, new Vector2(0.5f, -0.5f));
            var btn = chip.gameObject.AddComponent<Button>(); btn.targetGraphic = modelChips[i];
            // Inspector에서 onClick → SwitchModelSlot(i) 연결
            var slotLabel = CreateText("Label", chip, slotNames[i], 10, ColTextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            Stretch(slotLabel.rectTransform);
            y += 26f;
        }
        AssignArray("modelSlotChipsArray", modelChips);
        WireChipRow(modelChips, _dashboard.SwitchModelSlot);

        y += 10f;
        MakeLabel(modelPanel, "파일명", y); y += 20f;
        Assign("modelFileText", MakeField(modelPanel, "-", y, 22f)); y += 30f;
        MakeLabel(modelPanel, "입력 해상도", y); y += 20f;
        Assign("inputResolutionText", MakeField(modelPanel, "512 x 512", y, 22f)); y += 30f;
        MakeLabel(modelPanel, "ONNX Status", y); y += 20f;
        Assign("onnxSetupStatusText", MakeField(modelPanel, "-", y, 22f)); y += 30f;
        var uploadBtn = MakeSmallButton(modelPanel, "ONNX Select", new Vector2(12f, -y - 6f), true, 110f);
        UnityEventTools.AddVoidPersistentListener(uploadBtn.onClick, _dashboard.PickOnnxModelAsset);
        y += 30f;

        MakeLabel(modelPanel, "신뢰도 임계값", y); y += 20f;
        var probSlider = MakeSlider(modelPanel, y, 0.5f, out Text probValTxt);
        Assign("probabilityThresholdText", probValTxt);
        if (probValTxt != null) probValTxt.text = "0.50";
        WireSlider(probSlider, _dashboard.OnProbabilityThresholdChanged);
        y += 30f;

        MakeLabel(modelPanel, "탐지 민감도", y); y += 20f;
        var ratioSlider = MakeSlider(modelPanel, y, 0.01f, out Text ratioValTxt);
        Assign("minPixelRatioText", ratioValTxt);
        if (ratioValTxt != null) ratioValTxt.text = "0.0025";
        WireSlider(ratioSlider, _dashboard.OnMinPixelRatioChanged);
        y += 30f;

        MakeLabel(modelPanel, "Overlay", y); y += 22f;
        var overlayChipImgs = MakeChipRow(modelPanel, new[] { "Box", "Mask", "None" }, y, out float overlayChipHeight, 46f, 4f, 188f);
        AssignArray("overlayModeChipsArray", overlayChipImgs);
        WireChipRow(overlayChipImgs, _dashboard.SelectOverlayMode);
        y += overlayChipHeight + 10f;

        // ── Environment panel ───
        y = 54f;
        MakeLabel(envPanel, "맵", y); y += 20f;
        MakeField(envPanel, "맵 A (거실형)", y, 26f); y += 36f;

        MakeLabel(envPanel, "Map Layout", y); y += 24f;
        var mapChipImgs = MakeChipRow(envPanel, new[] { "Map A", "Map B", "Random" }, y, out float mapChipHeight, 52f, 4f, 360f);
        AssignArray("mapChipsArray", mapChipImgs);
        WireChipRow(mapChipImgs, _dashboard.SelectMap);
        y += mapChipHeight + 14f;

        MakeLabel(envPanel, "조명 밝기", y); y += 22f;
        var lightSlider = MakeSlider(envPanel, y, 0.5f, out Text lightValTxt);
        Assign("lightIntensityText", lightValTxt);
        WireSlider(lightSlider, _dashboard.OnLightIntensityChanged);
        y += 30f;

        MakeLabel(envPanel, "색온도", y); y += 22f;
        var tempChipImgs = MakeChipRow(envPanel, new[] { "랜덤", "수동" }, y, out float tempChipHeight, 64f, 6f, 220f);
        AssignArray("temperatureChipsArray", tempChipImgs);
        WireChipRow(tempChipImgs, _dashboard.SelectTemperatureMode);
        y += tempChipHeight + 6f;

        // 색온도 슬라이더 (숨김 기본)
        var ctRow = NewRect("ColorTempSliderRow", envPanel).gameObject;
        var ctRT = ctRow.GetComponent<RectTransform>();
        ctRT.anchorMin = ctRT.anchorMax = Vector2.up;
        ctRT.offsetMin = new Vector2(12f, -(y + 36f)); ctRT.offsetMax = new Vector2(-12f, -y);
        Assign("colorTempSliderRow", ctRow);
        MakeLabel(envPanel, "색온도 (K)", y + 2f);
        var ctSlider = MakeSlider(envPanel, y + 18f, 0.604f, out Text ctValTxt);
        Assign("colorTempKelvinText", ctValTxt);
        if (ctValTxt != null) ctValTxt.text = "5000K";
        WireSlider(ctSlider, _dashboard.OnColorTempChanged);
        ctRow.SetActive(false);
        y += 38f;

        MakeLabel(envPanel, "야간 모드", y);
        var nightBtn = MakeSmallButton(envPanel, "OFF", new Vector2(12f, -y - 24f), true, 62f);
        Assign("nightModeButtonText", nightBtn.GetComponentInChildren<Text>(true));
        UnityEventTools.AddVoidPersistentListener(nightBtn.onClick, _dashboard.ToggleNightMode);
        y += 52f;

        MakeLabel(envPanel, "바닥 재질", y); y += 22f;
        var floorChipImgs = MakeChipRow(envPanel, new[] { "랜덤", "실내 타일", "라미네이트", "목재 플랭크", "기본 바닥" }, y, out float floorChipHeight, 56f, 4f, 500f);
        AssignArray("floorChipsArray", floorChipImgs);
        WireChipRow(floorChipImgs, _dashboard.SelectFloor);
        y += floorChipHeight + 10f;

        MakeLabel(envPanel, "가구 수 (0-20)", y); y += 22f;
        var furSlider = MakeSlider(envPanel, y, 0.2f, out Text furValTxt);
        Assign("furnitureCountText", furValTxt);
        WireSlider(furSlider, _dashboard.OnFurnitureCountChanged);

        // ── Liquid panel ───
        y = 54f;
        MakeLabel(liqPanel, "종류", y); y += 26f;
        var liqChipImgs = MakeChipRow(liqPanel, new[] { "전체", "우유", "꿀", "물" }, y, out float liquidTypeChipHeight, 44f, 4f, 220f);
        AssignArray("liquidChipsArray", liqChipImgs);
        WireChipRow(liqChipImgs, _dashboard.SelectLiquid);
        y += liquidTypeChipHeight + 18f;

        MakeLabel(liqPanel, "개수 (1-5)", y); y += 28f;
        var liqSlider = MakeSlider(liqPanel, y, 0.5f, out Text liqValTxt);
        Assign("liquidCountText", liqValTxt);
        if (liqValTxt != null) liqValTxt.text = "3";
        WireSlider(liqSlider, _dashboard.OnLiquidCountChanged);
        y += 42f;

        MakeLabel(liqPanel, "배치 방식", y); y += 26f;
        var placeChipImgs = MakeChipRow(liqPanel, new[] { "고정", "랜덤" }, y, out float placementChipHeight, 56f, 6f, 220f);
        AssignArray("placementChipsArray", placeChipImgs);
        WireChipRow(placeChipImgs, _dashboard.SelectPlacement);
        y += placementChipHeight + 12f;

        MakeLabel(liqPanel, "액체 형상", y); y += 26f;
        var shapeChipImgs = MakeChipRow(liqPanel, new[] { "랜덤", "고정 A" }, y, out float shapeChipHeight, 56f, 6f, 220f);
        AssignArray("shapeChipsArray", shapeChipImgs);
        WireChipRow(shapeChipImgs, _dashboard.SelectShape);
        y += shapeChipHeight + 12f;

        MakeLabel(liqPanel, "실행 방식", y); y += 26f;
        var batchChipImgs = MakeChipRow(liqPanel, new[] { "단일", "반복" }, y, out float batchChipHeight, 52f, 6f, 220f);
        AssignArray("batchModeChipsArray", batchChipImgs);
        WireChipRow(batchChipImgs, _dashboard.SelectBatchMode);
        y += batchChipHeight + 12f;

        // 반복 횟수 행
        var batchRow = NewRect("BatchIterRow", liqPanel);
        batchRow.anchorMin = new Vector2(0f, 1f);
        batchRow.anchorMax = new Vector2(1f, 1f);
        batchRow.pivot = new Vector2(0.5f, 1f);
        batchRow.offsetMin = new Vector2(12f, -(y + 56f));
        batchRow.offsetMax = new Vector2(-12f, -y);
        Assign("batchIterationRow", batchRow.gameObject);
        MakeLabel(batchRow, "반복 횟수 (1-200)", 6f);
        var iterSlider = MakeSlider(batchRow, 24f, 0.045f, out Text iterValTxt);
        Assign("batchIterationText", iterValTxt);
        if (iterValTxt != null) iterValTxt.text = "10";
        WireSlider(iterSlider, _dashboard.OnIterationCountChanged);
        batchRow.gameObject.SetActive(false);
        y += 62f;

        var batchSettings = NewRect("BatchSettingsRoot", liqPanel).gameObject;
        var batchSettingsRT = batchSettings.GetComponent<RectTransform>();
        batchSettingsRT.anchorMin = new Vector2(0f, 1f);
        batchSettingsRT.anchorMax = new Vector2(1f, 1f);
        batchSettingsRT.pivot = new Vector2(0.5f, 1f);
        batchSettingsRT.offsetMin = new Vector2(12f, -(y + 150f));
        batchSettingsRT.offsetMax = new Vector2(-12f, -y);
        AddImage(batchSettings, ColSurface);
        AddOutline(batchSettings, ColBorder, new Vector2(0.5f, -0.5f));
        Assign("batchSettingsRoot", batchSettings);

        CreateText("BatchSettingsTitle", batchSettingsRT, "반복 범위", 10, ColTextSecondary, TextAnchor.UpperLeft, new Vector2(10f, -8f), new Vector2(-10f, -24f));
        var batchDivider = NewRect("BatchDivider", batchSettingsRT);
        batchDivider.anchorMin = new Vector2(0f, 1f);
        batchDivider.anchorMax = new Vector2(1f, 1f);
        batchDivider.pivot = new Vector2(0.5f, 1f);
        batchDivider.offsetMin = new Vector2(10f, -30f);
        batchDivider.offsetMax = new Vector2(-10f, -29f);
        AddImage(batchDivider.gameObject, ColBorder);

        var leftBatchCol = NewRect("LeftBatchColumn", batchSettingsRT);
        leftBatchCol.anchorMin = new Vector2(0f, 0f);
        leftBatchCol.anchorMax = new Vector2(0.5f, 1f);
        leftBatchCol.offsetMin = new Vector2(0f, 0f);
        leftBatchCol.offsetMax = new Vector2(-4f, 0f);

        var rightBatchCol = NewRect("RightBatchColumn", batchSettingsRT);
        rightBatchCol.anchorMin = new Vector2(0.5f, 0f);
        rightBatchCol.anchorMax = new Vector2(1f, 1f);
        rightBatchCol.offsetMin = new Vector2(4f, 0f);
        rightBatchCol.offsetMax = new Vector2(0f, 0f);

        var colDivider = NewRect("BatchColumnDivider", batchSettingsRT);
        colDivider.anchorMin = new Vector2(0.5f, 0f);
        colDivider.anchorMax = new Vector2(0.5f, 1f);
        colDivider.pivot = new Vector2(0.5f, 0.5f);
        colDivider.offsetMin = new Vector2(0f, 10f);
        colDivider.offsetMax = new Vector2(1f, -10f);
        AddImage(colDivider.gameObject, ColBorder);

        float leftY = 36f;
        MakeLabel(leftBatchCol, "조명 최소", leftY); leftY += 16f;
        var lightMinSlider = MakeSlider(leftBatchCol, leftY, 0.35f, out Text lightMinTxt);
        Assign("batchLightMinText", lightMinTxt);
        WireSlider(lightMinSlider, _dashboard.OnBatchLightMinChanged);
        leftY += 34f;

        MakeLabel(leftBatchCol, "가구 최소", leftY); leftY += 16f;
        var furnitureMinSlider = MakeSlider(leftBatchCol, leftY, 0.1f, out Text furnitureMinTxt);
        Assign("batchFurnitureMinText", furnitureMinTxt);
        WireSlider(furnitureMinSlider, _dashboard.OnBatchFurnitureMinChanged);
        leftY += 34f;

        MakeLabel(leftBatchCol, "액체 최소", leftY); leftY += 16f;
        var liquidMinSlider = MakeSlider(leftBatchCol, leftY, 0f, out Text liquidMinTxt);
        Assign("batchLiquidMinText", liquidMinTxt);
        WireSlider(liquidMinSlider, _dashboard.OnBatchLiquidMinChanged);

        float rightY = 36f;
        MakeLabel(rightBatchCol, "조명 최대", rightY); rightY += 16f;
        var lightMaxSlider = MakeSlider(rightBatchCol, rightY, 0.75f, out Text lightMaxTxt);
        Assign("batchLightMaxText", lightMaxTxt);
        WireSlider(lightMaxSlider, _dashboard.OnBatchLightMaxChanged);
        rightY += 34f;

        MakeLabel(rightBatchCol, "가구 최대", rightY); rightY += 16f;
        var furnitureMaxSlider = MakeSlider(rightBatchCol, rightY, 0.3f, out Text furnitureMaxTxt);
        Assign("batchFurnitureMaxText", furnitureMaxTxt);
        WireSlider(furnitureMaxSlider, _dashboard.OnBatchFurnitureMaxChanged);
        rightY += 34f;

        MakeLabel(rightBatchCol, "액체 최대", rightY); rightY += 16f;
        var liquidMaxSlider = MakeSlider(rightBatchCol, rightY, 0.5f, out Text liquidMaxTxt);
        Assign("batchLiquidMaxText", liquidMaxTxt);
        WireSlider(liquidMaxSlider, _dashboard.OnBatchLiquidMaxChanged);
        batchSettings.SetActive(false);

        // Footer
        var footer = MakeFooter(root);
        var startBtn = MakePrimaryButton(footer, "시뮬레이션 시작", new Vector2(-14f, 0f), 150f);
        UnityEventTools.AddVoidPersistentListener(startBtn.onClick, _dashboard.StartConfiguredSimulation);
    }

    // ── Simulation Page ───────────────────────────────────────────────
    static void BuildSimulationPage(RectTransform body)
    {
        var root = NewRect("SimulationPage", body); Stretch(root);
        Assign("simulationRoot", root.gameObject);
        root.gameObject.SetActive(false);

        // 씬 패널
        var scene = NewRect("ScenePanel", root);
        scene.anchorMin = new Vector2(0f, 0.18f); scene.anchorMax = new Vector2(0.74f, 1f);
        scene.offsetMin = Vector2.zero; scene.offsetMax = new Vector2(-10f, 0f);
        AddImage(scene.gameObject, ColPanel); AddOutline(scene.gameObject, ColBorder);

        // 툴바
        var toolbar = NewRect("Toolbar", scene);
        toolbar.anchorMin = new Vector2(0f, 1f); toolbar.anchorMax = Vector2.one;
        toolbar.pivot = new Vector2(0.5f, 1f); toolbar.sizeDelta = new Vector2(0f, 36f);
        AddImage(toolbar.gameObject, ColSurface);
        var tbLine = NewRect("BottomLine", toolbar);
        tbLine.anchorMin = Vector2.zero; tbLine.anchorMax = new Vector2(1f, 0f);
        tbLine.pivot = new Vector2(0.5f, 0f); tbLine.sizeDelta = new Vector2(0f, 1f);
        AddImage(tbLine.gameObject, ColBorder);

        var tvBtn = MakeSmallButton(toolbar, "탑뷰",       new Vector2(12f,  -7f), true, 58f);
        var svBtn = MakeSmallButton(toolbar, "3인칭",       new Vector2(78f,  -7f), true, 64f);
        var rvBtn = MakeSmallButton(toolbar, "로봇 카메라", new Vector2(150f, -7f), true, 102f);
        Assign("topViewButton",   tvBtn);
        Assign("sceneViewButton", svBtn);
        Assign("robotViewButton", rvBtn);
        UnityEventTools.AddVoidPersistentListener(tvBtn.onClick, _dashboard.SetTopView);
        UnityEventTools.AddVoidPersistentListener(svBtn.onClick, _dashboard.SetSceneView);
        UnityEventTools.AddVoidPersistentListener(rvBtn.onClick, _dashboard.SetRobotView);

        // 뷰포트
        var viewport = NewRect("Viewport", scene);
        viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(14f, 58f); viewport.offsetMax = new Vector2(-14f, -14f);
        AddImage(viewport.gameObject, ColChrome); AddOutline(viewport.gameObject, ColBorder);

        var rawGO  = new GameObject("RobotCameraTexture", typeof(RectTransform));
        rawGO.transform.SetParent(viewport, false);
        var rawRT  = rawGO.GetComponent<RectTransform>();
        rawRT.anchorMin = Vector2.zero; rawRT.anchorMax = Vector2.one;
        rawRT.offsetMin = rawRT.offsetMax = Vector2.zero;
        var rawImg = rawGO.AddComponent<RawImage>();
        rawImg.raycastTarget = false; rawImg.color = Color.white;
        Assign("simulationViewportImage", rawImg);

        var overlay = NewRect("DetectionOverlay", viewport);
        overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one;
        overlay.offsetMin = overlay.offsetMax = Vector2.zero;
        overlay.gameObject.SetActive(false);
        Assign("simulationDetectionOverlay", overlay);
        var maskOverlay = new GameObject("MaskOverlay", typeof(RectTransform), typeof(RawImage));
        maskOverlay.transform.SetParent(overlay, false);
        var maskRT = maskOverlay.GetComponent<RectTransform>();
        Stretch(maskRT);
        var maskImg = maskOverlay.GetComponent<RawImage>();
        maskImg.color = new Color(1f, 1f, 1f, 0.82f);
        maskImg.raycastTarget = false;
        maskOverlay.SetActive(false);
        Assign("simulationMaskOverlayImage", maskImg);

        var ct = CreateText("CenterTitle", viewport, "로봇 카메라", 12, ColTextTertiary, TextAnchor.MiddleCenter, new Vector2(0f,-16f), new Vector2(0f,-42f)); ct.gameObject.SetActive(false);
        var cs = CreateText("CenterSub",   viewport, "RenderTexture 연결 대기", 10, ColTextTertiary, TextAnchor.MiddleCenter, new Vector2(0f,-42f), new Vector2(0f,-66f)); cs.gameObject.SetActive(false);
        Assign("simulationCenterTitle", ct);
        Assign("simulationCenterSub",   cs);

        // 상태 필
        var pill = NewRect("StatePill", scene);
        pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 0f);
        pill.pivot = new Vector2(0.5f, 0.5f);
        pill.sizeDelta = new Vector2(132f, 26f);
        pill.anchoredPosition = new Vector2(0f, 28f);
        Assign("simulationStateBg",   AddImage(pill.gameObject, ColOkBg));
        var stateText = CreateText("StateText", pill, "탐색 중", 12, ColOk, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(stateText.rectTransform);
        Assign("simulationStateText", stateText);

        // 사이드 패널
        var side = NewRect("Side", root);
        side.anchorMin = new Vector2(0.74f, 0.18f); side.anchorMax = new Vector2(1f, 1f);
        side.offsetMin = new Vector2(10f, 0f); side.offsetMax = Vector2.zero;

        var condPanel = MakePanel(side, "현재 조건", new Vector2(0f, 0.52f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        Assign("mapValueText",       MakeInfoRow(condPanel, 0, "맵",   ""));
        Assign("lightValueText",     MakeInfoRow(condPanel, 1, "조명", ""));
        Assign("furnitureValueText", MakeInfoRow(condPanel, 2, "가구", ""));
        Assign("liquidValueText",    MakeInfoRow(condPanel, 3, "액체", ""));
        Assign("floorValueText",     MakeInfoRow(condPanel, 4, "바닥", ""));
        Assign("onnxValueText",      MakeInfoRow(condPanel, 5, "ONNX", ""));

        var logPanel = MakePanel(side, "탐지 로그", new Vector2(0f, 0f), new Vector2(1f, 0.48f), Vector2.zero, Vector2.zero);
        var logTxts = new Text[5];
        for (int i = 0; i < 5; i++)
            logTxts[i] = CreateText("LogRow" + i, logPanel, "", 10, ColTextSecondary, TextAnchor.UpperLeft, new Vector2(12f, -40f - i * 24f), new Vector2(-10f, -60f - i * 24f));
        AssignArray("logRowTexts", logTxts);

        // 푸터
        var footer = MakeFooter(root);
        CreateText("SpeedLabel", footer, "배속", 10, ColTextTertiary, TextAnchor.MiddleLeft, new Vector2(14f,-9f), new Vector2(48f,-31f));
        string[] speedLbls = { "x1","x2","x4","x8","x16" };
        var speedImgs = new Image[speedLbls.Length];
        float sx = 50f;
        for (int i = 0; i < speedLbls.Length; i++) {
            var sb = MakeSmallButton(footer, speedLbls[i], new Vector2(sx, -9f), true, 36f);
            speedImgs[i] = sb.GetComponent<Image>();
            sx += 42f;
        }
        AssignArray("speedChipsArray", speedImgs);
        WireChipRow(speedImgs, _dashboard.SelectSimulationSpeed);
        CreateText("ProgressLabel", footer, "순회율", 10, ColTextTertiary, TextAnchor.MiddleLeft, new Vector2(264f,-9f), new Vector2(318f,-31f));

        var prog = NewRect("Progress", footer);
        prog.anchorMin = new Vector2(0f,0.5f); prog.anchorMax = new Vector2(1f,0.5f);
        prog.offsetMin = new Vector2(320f,-2f); prog.offsetMax = new Vector2(-202f,2f);
        AddImage(prog.gameObject, ColChrome);
        var pfRect = NewRect("ProgressFill", prog);
        pfRect.anchorMin = Vector2.zero; pfRect.anchorMax = new Vector2(0f,1f);
        pfRect.offsetMin = pfRect.offsetMax = Vector2.zero;
        Assign("progressFill", AddImage(pfRect.gameObject, ColActive));

        Assign("progressText",     CreateText("ProgressText",  footer, "0%", 10, ColTextSecondary, TextAnchor.MiddleRight, new Vector2(-194f,-9f), new Vector2(-150f,-31f)));
        Assign("batchProgressText",CreateText("BatchProgress", footer, "",   10, ColTextSecondary, TextAnchor.MiddleRight, new Vector2(-290f,-9f), new Vector2(-200f,-31f)));

        var pauseBtn = MakeSmallButton(footer, "일시정지", new Vector2(-142f,-9f), false, 76f);
        var stopBtn  = MakeSmallButton(footer, "결과",     new Vector2(-58f, -9f), false, 58f);
        Assign("simulationActionButton",     pauseBtn);
        Assign("simulationActionButtonText", pauseBtn.GetComponentInChildren<Text>(true));
        UnityEventTools.AddVoidPersistentListener(pauseBtn.onClick, _dashboard.HandleSimulationActionButton);
        UnityEventTools.AddVoidPersistentListener(stopBtn.onClick,  _dashboard.GoToResultPage);
    }

    // ── Result Page ───────────────────────────────────────────────────
    static void BuildResultPage(RectTransform body)
    {
        var root = NewRect("ResultPage", body); Stretch(root);
        Assign("resultRoot", root.gameObject);
        root.gameObject.SetActive(false);

        var condBar = NewRect("ConditionBar", root);
        condBar.anchorMin = new Vector2(0f,1f); condBar.anchorMax = Vector2.one;
        condBar.pivot = new Vector2(0.5f,1f); condBar.sizeDelta = new Vector2(0f,32f);
        condBar.anchoredPosition = new Vector2(0f,-4f);
        AddImage(condBar.gameObject, ColChrome);
        Assign("conditionText", CreateText("ConditionText", condBar, "", 10, ColTextSecondary, TextAnchor.MiddleLeft, new Vector2(12f,0f), new Vector2(-12f,0f)));

        var grid = NewRect("MetricGrid", root);
        grid.anchorMin = new Vector2(0f,1f); grid.anchorMax = Vector2.one;
        grid.pivot = new Vector2(0.5f,1f); grid.sizeDelta = new Vector2(0f,134f);
        grid.anchoredPosition = new Vector2(0f,-46f);

        Assign("miouText",          MakeMetric(grid, 0, 0, "mIoU"));
        Assign("precisionText",     MakeMetric(grid, 1, 0, "Precision"));
        Assign("recallText",        MakeMetric(grid, 2, 0, "Recall"));
        Assign("f1Text",            MakeMetric(grid, 0, 1, "F1 Score"));
        Assign("fpsText",           MakeMetric(grid, 1, 1, "FPS"));
        Assign("resultCoverageText",MakeMetric(grid, 2, 1, "Coverage"));

        var stats = MakePanel(root, "탐지 통계", new Vector2(0f,0.24f), new Vector2(0.49f,0.50f), Vector2.zero, new Vector2(-6f,0f));
        Assign("successText",      MakeInfoRow(stats, 0, "Raw State",  ""));
        Assign("missedText",       MakeInfoRow(stats, 1, "Robot Stop", ""));
        Assign("falsePositiveText",MakeInfoRow(stats, 2, "GT Count",   ""));

        var info = MakePanel(root, "실험 정보", new Vector2(0.51f,0.24f), new Vector2(1f,0.50f), new Vector2(6f,0f), Vector2.zero);
        Assign("elapsedText", MakeInfoRow(info, 0, "Elapsed",""));
        Assign("captureText", MakeInfoRow(info, 1, "Eval",   ""));
        Assign("seedText",    MakeInfoRow(info, 2, "Eval/F1",""));

        var footer = MakeFooter(root);
        var summaryBtnResult = MakeSmallButton(footer, "Summary CSV", new Vector2(-280f, -9f), false, 78f);
        var csvBtn  = MakeSmallButton(footer, "CSV 저장",  new Vector2(-194f,-9f), false, 78f);
        var logBtn  = MakeSmallButton(footer, "로그 저장", new Vector2(-108f,-9f), false, 78f);
        UnityEventTools.AddVoidPersistentListener(summaryBtnResult.onClick, _dashboard.SaveFinalSummaryCsv);
        UnityEventTools.AddVoidPersistentListener(csvBtn.onClick,  _dashboard.SaveDetectionCsv);
        UnityEventTools.AddVoidPersistentListener(logBtn.onClick,  _dashboard.SaveExperimentJson);
        var rerunBtn = MakePrimaryButton(footer, "다시 실행", new Vector2(-14f,-9f), 88f);
        UnityEventTools.AddVoidPersistentListener(rerunBtn.onClick, _dashboard.GoToSetupPage);
    }

    // ── Slider dynamic-float wiring ───────────────────────────────────
    // AddFloatPersistentListener creates a static (Fixed) binding.
    // We override m_Mode to EventDefined so the slider's runtime value is forwarded.
    static void WireSlider(Slider slider, UnityAction<float> action)
    {
        UnityEventTools.AddFloatPersistentListener(slider.onValueChanged, action, 0f);
        var so = new SerializedObject(slider);
        var calls = so.FindProperty("m_OnValueChanged.m_PersistentCalls.m_Calls");
        if (calls != null && calls.arraySize > 0)
        {
            var last = calls.GetArrayElementAtIndex(calls.arraySize - 1);
            last.FindPropertyRelative("m_Mode").enumValueIndex = 0; // PersistentListenerMode.EventDefined
            so.ApplyModifiedProperties();
        }
        EditorUtility.SetDirty(slider);
    }

    // ── Int-param chip button wiring ─────────────────────────────────
    // AddIntPersistentListener creates a static (Fixed) int binding — correct for chip buttons.
    static void WireIntButton(Button btn, UnityAction<int> action, int arg)
    {
        UnityEventTools.AddIntPersistentListener(btn.onClick, action, arg);
        EditorUtility.SetDirty(btn);
    }

    static void WireChipRow(Image[] chips, UnityAction<int> action)
    {
        for (int i = 0; i < chips.Length; i++)
        {
            var btn = chips[i].GetComponent<Button>();
            if (btn != null) WireIntButton(btn, action, i);
        }
    }

    // ── SerializedObject assign helpers ───────────────────────────────
    static void Assign(string field, UnityEngine.Object value)
    {
        var p = _so.FindProperty(field);
        if (p != null) p.objectReferenceValue = value;
        else Debug.LogWarning($"[DashboardUISetup] 필드 없음: {field}");
    }

    static void AssignArray<T>(string field, T[] values) where T : UnityEngine.Object
    {
        var p = _so.FindProperty(field);
        if (p == null) { Debug.LogWarning($"[DashboardUISetup] 배열 필드 없음: {field}"); return; }
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    // ── Layout helpers ────────────────────────────────────────────────
    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static Image AddImage(GameObject go, Color color, bool raycast = false)
    {
        var img = go.AddComponent<Image>(); img.color = color; img.raycastTarget = raycast; return img;
    }

    static void AddOutline(GameObject go, Color color, Vector2 distance = default)
    {
        var o = go.AddComponent<Outline>(); o.effectColor = color;
        o.effectDistance = distance == default ? new Vector2(0.7f, -0.7f) : distance;
        o.useGraphicAlpha = false;
    }

    static Text CreateText(string name, Transform parent, string text, int size, Color color, TextAnchor anchor, Vector2 offsetMin, Vector2 offsetMax)
    {
        var rt = NewRect(name, parent);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        var t = rt.gameObject.AddComponent<Text>();
        t.font = _font; t.fontSize = size; t.color = color; t.alignment = anchor; t.text = text;
        t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
        return t;
    }

    static RectTransform MakePanel(Transform parent, string title, Vector2 ancMin, Vector2 ancMax, Vector2 offMin, Vector2 offMax)
    {
        var panel = NewRect(title + "Panel", parent);
        panel.anchorMin = ancMin; panel.anchorMax = ancMax;
        panel.offsetMin = offMin; panel.offsetMax = offMax;
        AddImage(panel.gameObject, ColSurface);
        AddOutline(panel.gameObject, ColBorder);
        CreateText("PanelTitle", panel, title, 10, ColTextSecondary, TextAnchor.UpperLeft, new Vector2(12f,-10f), new Vector2(-12f,-28f));
        var line = NewRect("Line", panel);
        line.anchorMin = new Vector2(0f,1f); line.anchorMax = Vector2.one;
        line.pivot = new Vector2(0.5f,1f); line.offsetMin = new Vector2(12f,-35f); line.offsetMax = new Vector2(-12f,-34f);
        AddImage(line.gameObject, ColBorder);
        return panel;
    }

    static void MakeLabel(RectTransform parent, string text, float y)
    {
        CreateText("Label_" + text, parent, text, 10, ColTextTertiary, TextAnchor.UpperLeft, new Vector2(12f,-y), new Vector2(-12f,-y-16f));
    }

    static Text MakeField(RectTransform parent, string text, float y, float h = 28f)
    {
        var field = NewRect("Field_" + text, parent);
        field.anchorMin = new Vector2(0f,1f); field.anchorMax = new Vector2(1f,1f);
        field.pivot = new Vector2(0.5f,1f);
        field.offsetMin = new Vector2(12f,-y-h); field.offsetMax = new Vector2(-12f,-y);
        AddImage(field.gameObject, ColChrome);
        AddOutline(field.gameObject, ColBorder, new Vector2(0.5f,-0.5f));
        return CreateText("Value", field, text, 11, ColTextSecondary, TextAnchor.MiddleLeft, new Vector2(8f,0f), new Vector2(-8f,0f));
    }

    static Slider MakeSlider(RectTransform parent, float y, float value, out Text valueText)
    {
        var row = NewRect("SliderRow", parent);
        row.anchorMin = new Vector2(0f,1f); row.anchorMax = new Vector2(1f,1f);
        row.pivot = new Vector2(0.5f,1f);
        row.offsetMin = new Vector2(12f,-y-18f); row.offsetMax = new Vector2(-12f,-y);

        var sliderRT = NewRect("Slider", row);
        sliderRT.anchorMin = new Vector2(0f,0.5f); sliderRT.anchorMax = new Vector2(1f,0.5f);
        sliderRT.offsetMin = new Vector2(0f,-5f); sliderRT.offsetMax = new Vector2(-42f,5f);
        AddImage(sliderRT.gameObject, new Color(0f,0f,0f,0.12f));

        var fillArea = NewRect("Fill Area", sliderRT); Stretch(fillArea);
        var fill = NewRect("Fill", fillArea);
        fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0f,1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        AddImage(fill.gameObject, ColActive);

        var handleArea = NewRect("Handle Slide Area", sliderRT); Stretch(handleArea);
        var handle = NewRect("Handle", handleArea);
        handle.anchorMin = handle.anchorMax = new Vector2(0f,0.5f);
        handle.pivot = new Vector2(0.5f,0.5f); handle.sizeDelta = new Vector2(10f,10f);
        var handleImg = handle.gameObject.AddComponent<Image>(); handleImg.color = ColActive; handleImg.useSpriteMesh = true;

        var slider = sliderRT.gameObject.AddComponent<Slider>();
        slider.minValue = 0f; slider.maxValue = 1f; slider.value = value;
        slider.fillRect = fill; slider.handleRect = handle; slider.targetGraphic = handleImg;

        valueText = CreateText("SliderValue", row, "", 10, ColTextSecondary, TextAnchor.MiddleRight, new Vector2(-38f,-2f), new Vector2(0f,-18f));
        return slider;
    }

    static float MeasureChipWidth(string label, int fontSize, float padding)
    {
        var settings = new TextGenerationSettings
        {
            font = _font,
            fontSize = fontSize,
            fontStyle = FontStyle.Normal,
            scaleFactor = 1f,
            lineSpacing = 1f,
            richText = false,
            textAnchor = TextAnchor.MiddleCenter,
            alignByGeometry = false,
            resizeTextForBestFit = false,
            updateBounds = false,
            horizontalOverflow = HorizontalWrapMode.Overflow,
            verticalOverflow = VerticalWrapMode.Overflow,
            generateOutOfBounds = true,
            pivot = Vector2.zero,
            color = Color.white,
            generationExtents = new Vector2(4096f, 256f)
        };

        var generator = new TextGenerator();
        return Mathf.Ceil(generator.GetPreferredWidth(label, settings)) + padding;
    }

    static Image[] MakeChipRow(RectTransform parent, string[] labels, float y, out float consumedHeight, float minWidth = 56f, float gap = 6f, float maxRowWidth = -1f)
    {
        var chips = new Image[labels.Length];
        float x = 12f;
        float rowTop = y;
        const float rowHeight = 24f;
        const float rowGap = 8f;
        float availableWidth = maxRowWidth > 0f ? maxRowWidth : (parent.rect.width > 1f ? parent.rect.width - 24f : 180f);
        for (int i = 0; i < labels.Length; i++) {
            float w = Mathf.Max(minWidth, MeasureChipWidth(labels[i], 10, 20f));
            if (x > 12f && x + w - 12f > availableWidth) {
                x = 12f;
                rowTop += rowHeight + rowGap;
            }
            var chip = NewRect("Chip_" + labels[i], parent);
            chip.anchorMin = chip.anchorMax = new Vector2(0f,1f);
            chip.pivot = new Vector2(0f,1f);
            chip.sizeDelta = new Vector2(w, 24f);
            chip.anchoredPosition = new Vector2(x, -rowTop);
            chips[i] = AddImage(chip.gameObject, ColSurface, true);
            AddOutline(chip.gameObject, ColBorder, new Vector2(0.5f,-0.5f));
            chip.gameObject.AddComponent<Button>().targetGraphic = chips[i];
            // Inspector에서 onClick → SelectXxx(i) 연결
            var lbl = CreateText("Label", chip, labels[i], 10, ColTextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            Stretch(lbl.rectTransform);
            x += w + gap;
        }
        consumedHeight = (rowTop - y) + rowHeight;
        return chips;
    }

    static Button MakeSmallButton(RectTransform parent, string label, Vector2 pos, bool fromLeft = true, float width = 58f)
    {
        var rt = NewRect("Button_" + label, parent);
        rt.anchorMin = rt.anchorMax = fromLeft ? new Vector2(0f,1f) : new Vector2(1f,1f);
        rt.pivot = fromLeft ? new Vector2(0f,1f) : new Vector2(1f,1f);
        rt.sizeDelta = new Vector2(width, 24f); rt.anchoredPosition = pos;
        var img = AddImage(rt.gameObject, ColSurface, true);
        AddOutline(rt.gameObject, ColBorder, new Vector2(0.5f,-0.5f));
        var btn = rt.gameObject.AddComponent<Button>(); btn.targetGraphic = img;
        var lbl = CreateText("Label", rt, label, 10, ColTextSecondary, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        Stretch(lbl.rectTransform);
        return btn;
    }

    static Button MakePrimaryButton(RectTransform parent, string label, Vector2 pos, float width)
    {
        var btn = MakeSmallButton(parent, label, pos, false, width);
        btn.GetComponent<Image>().color = ColActive;
        btn.GetComponentInChildren<Text>().color = Color.white;
        return btn;
    }

    static Text MakeInfoRow(RectTransform parent, int row, string key, string value)
    {
        float y = 40f + row * 24f;
        var line = NewRect("Line_" + key, parent);
        line.anchorMin = new Vector2(0f,1f); line.anchorMax = new Vector2(1f,1f);
        line.pivot = new Vector2(0.5f,1f);
        line.offsetMin = new Vector2(12f, -(y+20f)); line.offsetMax = new Vector2(-12f, -(y+19f));
        AddImage(line.gameObject, ColBorder);
        CreateText("Key_" + key, parent, key, 10, ColTextSecondary, TextAnchor.UpperLeft, new Vector2(12f,-y), new Vector2(104f,-y-20f));
        return CreateText("Value_" + key, parent, value, 10, ColTextPrimary, TextAnchor.UpperRight, new Vector2(-118f,-y), new Vector2(-12f,-y-20f));
    }

    static Text MakeMetric(RectTransform parent, int col, int row, string label)
    {
        var card = NewRect("Metric_" + label, parent);
        card.anchorMin = new Vector2(col / 3f, 1f); card.anchorMax = new Vector2((col+1) / 3f, 1f);
        card.pivot = new Vector2(0.5f,1f);
        card.offsetMin = new Vector2(4f, -72f - row*78f); card.offsetMax = new Vector2(-4f, -4f - row*78f);
        AddImage(card.gameObject, ColChrome);

        var lblRT = NewRect("MetricLabel", card);
        lblRT.anchorMin = new Vector2(0f,1f); lblRT.anchorMax = Vector2.one;
        lblRT.pivot = new Vector2(0.5f,1f);
        lblRT.offsetMin = new Vector2(8f,-28f); lblRT.offsetMax = new Vector2(-8f,-10f);
        var lblTxt = lblRT.gameObject.AddComponent<Text>();
        lblTxt.font = _font; lblTxt.fontSize = 9; lblTxt.color = ColTextTertiary;
        lblTxt.alignment = TextAnchor.MiddleCenter; lblTxt.text = label;
        lblTxt.raycastTarget = false; lblTxt.horizontalOverflow = HorizontalWrapMode.Wrap;

        var valRT = NewRect("MetricValue", card);
        valRT.anchorMin = Vector2.zero; valRT.anchorMax = new Vector2(1f,0f);
        valRT.pivot = new Vector2(0.5f,0f);
        valRT.offsetMin = new Vector2(8f,10f); valRT.offsetMax = new Vector2(-8f,44f);
        var valTxt = valRT.gameObject.AddComponent<Text>();
        valTxt.font = _font; valTxt.fontSize = 18; valTxt.color = ColTextPrimary;
        valTxt.alignment = TextAnchor.MiddleCenter; valTxt.text = "-";
        valTxt.raycastTarget = false;
        return valTxt;
    }

    static RectTransform MakeFooter(RectTransform parent)
    {
        var footer = NewRect("Footer", parent);
        footer.anchorMin = new Vector2(0f,0f); footer.anchorMax = new Vector2(1f,0f);
        footer.pivot = new Vector2(0.5f,0f); footer.sizeDelta = new Vector2(0f,42f);
        var topLine = NewRect("TopLine", footer);
        topLine.anchorMin = new Vector2(0f,1f); topLine.anchorMax = Vector2.one;
        topLine.pivot = new Vector2(0.5f,1f); topLine.sizeDelta = new Vector2(0f,1f);
        AddImage(topLine.gameObject, ColBorder);
        return footer;
    }
}
