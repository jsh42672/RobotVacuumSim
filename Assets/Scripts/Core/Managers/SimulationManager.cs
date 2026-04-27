using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

public class SimulationManager : MonoBehaviour
{
    [Header("Scene Mode")]
    public bool useFixedIndoorTestbed = true;
    public bool rebuildEnvironmentOnStart = true;
    public bool applyLayoutOnStart = true;
    public bool spawnLiquidsOnStart = true;
    public bool applyLightingOnStart = true;

    [Header("Systems")]
    public RoomBuilder roomBuilder;
    public SceneAutoLayout sceneAutoLayout;
    public EnvironmentRandomizer environmentRandomizer;
    public NavMeshSurface navMeshSurface;
    public LiquidSpawner liquidSpawner;
    public LightingManager lightingManager;
    public RobotController robotController;
    public RobotDownCameraController robotDownCamera;
    public RobotViewYoloSentisDetector robotViewYoloDetector;

    [Header("Future Runtime Toggles")]
    public bool enableEnvironmentRandomization;
    public bool enableRobotAutonomy;
    public bool enableRobotCameraCapture;
    public bool enableBatchSimulation;

    [Header("Navigation")]
    public bool buildNavMeshOnStart = true;
    public LayerMask navMeshBuildLayerMask = ~0;
    public CollectObjects navMeshCollectObjects = CollectObjects.All;
    public NavMeshCollectGeometry navMeshCollectGeometry = NavMeshCollectGeometry.PhysicsColliders;
    public bool ignoreNavMeshAgentsWhileBuilding = true;
    public bool ignoreNavMeshObstaclesWhileBuilding = true;

    [Header("Robot View Debug")]
    public bool enableRobotViewDebugOverlay = true;
    public bool debugOverlayVisibleOnStart = true;
    public RenderTexture robotViewDebugTexture;
    public Vector2 debugOverlaySize = new Vector2(360f, 220f);
    public Vector2 debugOverlayMargin = new Vector2(24f, 24f);
    public float debugOverlayTopSafeOffset = 32f;
    public KeyCode toggleRobotViewDebugOverlayKey = KeyCode.F2;
    public KeyCode refreshRobotViewDebugKey = KeyCode.F6;
    public KeyCode swapRobotViewScreenKey = KeyCode.F1;

    [Header("Robot View Detection Debug")]
    public bool showRobotViewAnalysisOverlay = false;
    public bool enableRobotViewMaskOverlay = true;
    public bool enableGroundTruthBoundingBoxes = true;
    public bool enableModelPredictionBoundingBoxes = true;
    public float robotViewAnalysisInterval = 0.12f;

    [Header("Robot View Dataset Capture")]
    public bool enableRobotViewDatasetCapture = true;
    public bool continuousDatasetCapture = false;
    public float continuousDatasetCaptureInterval = 0.5f;
    public KeyCode captureSingleRobotViewFrameKey = KeyCode.F8;
    public KeyCode toggleContinuousDatasetCaptureKey = KeyCode.F9;
    public string datasetCaptureFolderName = "RobotViewCaptures";

    [Header("Robot Detection Loop")]
    public bool notifyRobotControllerFromPredictions = true;
    public bool notifyRobotControllerFromGroundTruth = true;
    public bool suppressGroundTruthDetectionWhenPredictionsExist = true;
    [Range(0.0005f, 0.25f)] public float groundTruthDetectionMinNormalizedArea = 0.008f;
    public bool autoCaptureOnRobotDetection = true;

    private readonly List<GameObject> groundTruthBoundingBoxPool = new List<GameObject>();
    private readonly List<GameObject> modelPredictionBoundingBoxPool = new List<GameObject>();

    private GameObject robotViewDebugRoot;
    private RawImage swappedFullscreenImage;
    private RawImage robotViewDebugImage;
    private RawImage robotViewMaskImage;
    private RectTransform groundTruthBoundingBoxLayer;
    private RectTransform modelPredictionBoundingBoxLayer;
    private Text robotViewHeaderLabel;
    private Text debugShortcutLabel;
    private Font builtInFont;
    private Camera thirdPersonPreviewCamera;
    private RenderTexture thirdPersonPreviewTexture;
    private bool isRobotViewSwappedToMainScreen;

    private RobotViewGroundTruthAnalyzer robotViewAnalyzer;
    private RobotViewDatasetCaptureService datasetCaptureService;
    private RobotViewAnalysisResult latestRobotViewAnalysis;
    private IReadOnlyList<YoloDetectionResult> latestPredictionResults;

    private float nextRobotViewAnalysisTime;
    private float nextRobotViewCaptureTime;

    void Awake()
    {
        // NavMesh는 다른 Start()보다 먼저 빌드해야 RobotController.Start()에서 유효한 NavMesh를 찾을 수 있음
        if (buildNavMeshOnStart && navMeshSurface != null) {
            navMeshSurface.collectObjects = navMeshCollectObjects;
            navMeshSurface.layerMask = navMeshBuildLayerMask;
            navMeshSurface.useGeometry = navMeshCollectGeometry;
            navMeshSurface.ignoreNavMeshAgent = ignoreNavMeshAgentsWhileBuilding;
            navMeshSurface.ignoreNavMeshObstacle = ignoreNavMeshObstaclesWhileBuilding;
            navMeshSurface.BuildNavMesh();
        }
    }

    void Start()
    {
        InitializeScenario();
    }

    void OnEnable()
    {
        BindRobotDetectionEvents();
    }

    void OnDisable()
    {
        UnbindRobotDetectionEvents();
        ReleaseThirdPersonPreviewResources();
    }

    void Update()
    {
        if (enableRobotViewDebugOverlay && Input.GetKeyDown(toggleRobotViewDebugOverlayKey)) {
            ToggleRobotViewDebugOverlay();
        }

        if (enableRobotViewDebugOverlay && Input.GetKeyDown(swapRobotViewScreenKey)) {
            ToggleRobotViewSwap();
        }

        if (Input.GetKeyDown(refreshRobotViewDebugKey)) {
            RefreshRobotViewAnalysis(force: true);
        }

        if (ShouldAnalyzeRobotView() && Time.unscaledTime >= nextRobotViewAnalysisTime) {
            RefreshRobotViewAnalysis(force: false);
        }

        if (!enableRobotViewDatasetCapture) {
            return;
        }

        if (Input.GetKeyDown(captureSingleRobotViewFrameKey)) {
            CaptureRobotViewFrame();
        }

        if (Input.GetKeyDown(toggleContinuousDatasetCaptureKey)) {
            continuousDatasetCapture = !continuousDatasetCapture;
            if (continuousDatasetCapture) {
                nextRobotViewCaptureTime = Time.unscaledTime;
            }

            UpdateRobotViewHeader();
        }

        if (continuousDatasetCapture && Time.unscaledTime >= nextRobotViewCaptureTime) {
            CaptureRobotViewFrame();
            nextRobotViewCaptureTime = Time.unscaledTime + Mathf.Max(0.05f, continuousDatasetCaptureInterval);
        }

        UpdateDebugShortcutPanel();
    }

    void LateUpdate()
    {
        if (isRobotViewSwappedToMainScreen) {
            UpdateThirdPersonPreviewCamera();
        }
    }

    [ContextMenu("Initialize Scenario")]
    public void InitializeScenario()
    {
        if (rebuildEnvironmentOnStart && roomBuilder != null) {
            roomBuilder.BuildRoom();
        }

        if (applyLayoutOnStart && sceneAutoLayout != null) {
            sceneAutoLayout.ApplyLayout();
        }

        if (enableEnvironmentRandomization && environmentRandomizer != null) {
            environmentRandomizer.ApplyRandomization();
        }

        if (applyLightingOnStart && lightingManager != null) {
            lightingManager.ApplyActiveProfile();
        }

        if (spawnLiquidsOnStart && liquidSpawner != null) {
            liquidSpawner.SpawnLiquids();
        }

        if (enableRobotCameraCapture && robotDownCamera != null) {
            robotDownCamera.ApplySettings();
        }

        if (robotViewYoloDetector != null && robotViewYoloDetector.runOnStart) {
            robotViewYoloDetector.Initialize();
        }

        BindRobotDetectionEvents();

        if (enableRobotViewDebugOverlay) {
            SetupRobotViewDebugOverlay();
        }

        RefreshRobotViewAnalysis(force: true);
    }

    public void RefreshRobotViewAnalysisNow() => RefreshRobotViewAnalysis(force: true);

    [ContextMenu("Refresh Robot View Debug Overlay")]
    public void SetupRobotViewDebugOverlay()
    {
        RenderTexture debugTexture = ResolveRobotViewTexture();
        if (debugTexture == null) {
            return;
        }

        if (robotViewAnalyzer == null) {
            robotViewAnalyzer = new RobotViewGroundTruthAnalyzer();
        }

        if (robotViewDebugRoot == null) {
            CreateRobotViewDebugOverlay();
        }

        RefreshRobotViewDisplayTargets();

        SetRobotViewDebugOverlayVisible(debugOverlayVisibleOnStart);
        UpdateRobotViewHeader();
        UpdateDebugShortcutPanel();
    }

    [ContextMenu("Toggle Robot View Debug Overlay")]
    public void ToggleRobotViewDebugOverlay()
    {
        if (robotViewDebugRoot == null) {
            SetupRobotViewDebugOverlay();
            return;
        }

        SetRobotViewDebugOverlayVisible(!robotViewDebugRoot.activeSelf);
    }

    [ContextMenu("Swap Robot View / Main View")]
    public void ToggleRobotViewSwap()
    {
        isRobotViewSwappedToMainScreen = !isRobotViewSwappedToMainScreen;
        EnsureThirdPersonPreviewCamera();
        RefreshRobotViewDisplayTargets();
        UpdateRobotViewHeader();
        UpdateDebugShortcutPanel();
    }

    [ContextMenu("Capture Robot View Frame")]
    public void CaptureRobotViewFrame()
    {
        Camera captureCamera = ResolveRobotViewCamera();
        RenderTexture debugTexture = ResolveRobotViewTexture();

        if (captureCamera == null || debugTexture == null) {
            return;
        }

        if (latestRobotViewAnalysis == null || latestRobotViewAnalysis.width != debugTexture.width || latestRobotViewAnalysis.height != debugTexture.height) {
            RefreshRobotViewAnalysis(force: true);
        }

        if (latestRobotViewAnalysis == null) {
            return;
        }

        if (datasetCaptureService == null) {
            string rootDirectory = Path.Combine(Application.dataPath, "StreamingAssets", "Logs", datasetCaptureFolderName);
            datasetCaptureService = new RobotViewDatasetCaptureService(rootDirectory);
            Debug.Log($"Robot View dataset session started: {datasetCaptureService.SessionDirectory}");
        }

        datasetCaptureService.Capture(captureCamera, debugTexture, latestRobotViewAnalysis, latestPredictionResults);
        UpdateRobotViewHeader();
    }

    void CreateRobotViewDebugOverlay()
    {
        robotViewDebugRoot = new GameObject("RobotViewDebugOverlay", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        Canvas canvas = robotViewDebugRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = robotViewDebugRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform panelRect = CreateUiElement("Panel", robotViewDebugRoot.transform).GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(1f, 1f);
        panelRect.anchorMax = new Vector2(1f, 1f);
        panelRect.pivot = new Vector2(1f, 1f);
        panelRect.sizeDelta = debugOverlaySize + new Vector2(24f, 96f);
        panelRect.anchoredPosition = new Vector2(-debugOverlayMargin.x, -(debugOverlayMargin.y + debugOverlayTopSafeOffset));

        Image panelImage = panelRect.gameObject.AddComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.6f);
        panelImage.raycastTarget = false;

        RectTransform labelRect = CreateUiElement("Label", panelRect).GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.pivot = new Vector2(0.5f, 1f);
        labelRect.offsetMin = new Vector2(12f, -58f);
        labelRect.offsetMax = new Vector2(-12f, -8f);

        robotViewHeaderLabel = labelRect.gameObject.AddComponent<Text>();
        robotViewHeaderLabel.alignment = TextAnchor.UpperLeft;
        robotViewHeaderLabel.fontSize = 14;
        robotViewHeaderLabel.color = new Color(0.92f, 0.95f, 1f, 0.95f);
        robotViewHeaderLabel.raycastTarget = false;
        robotViewHeaderLabel.font = GetBuiltInFont();
        robotViewHeaderLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        robotViewHeaderLabel.verticalOverflow = VerticalWrapMode.Overflow;

        RectTransform imageRect = CreateUiElement("Viewport", panelRect).GetComponent<RectTransform>();
        imageRect.anchorMin = new Vector2(0f, 0f);
        imageRect.anchorMax = new Vector2(1f, 1f);
        imageRect.pivot = new Vector2(0.5f, 0.5f);
        imageRect.offsetMin = new Vector2(12f, 12f);
        imageRect.offsetMax = new Vector2(-12f, -64f);

        AspectRatioFitter aspectFitter = imageRect.gameObject.AddComponent<AspectRatioFitter>();
        aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspectFitter.aspectRatio = debugOverlaySize.x / Mathf.Max(1f, debugOverlaySize.y);

        swappedFullscreenImage = CreateUiElement("SwappedFullscreenRobotView", robotViewDebugRoot.transform).AddComponent<RawImage>();
        StretchToParent(swappedFullscreenImage.rectTransform);
        swappedFullscreenImage.color = Color.white;
        swappedFullscreenImage.raycastTarget = false;
        swappedFullscreenImage.enabled = false;
        swappedFullscreenImage.transform.SetAsFirstSibling();

        robotViewDebugImage = CreateUiElement("RobotView", imageRect).AddComponent<RawImage>();
        StretchToParent(robotViewDebugImage.rectTransform);
        robotViewDebugImage.color = Color.white;
        robotViewDebugImage.raycastTarget = false;

        robotViewMaskImage = CreateUiElement("LiquidMask", imageRect).AddComponent<RawImage>();
        StretchToParent(robotViewMaskImage.rectTransform);
        robotViewMaskImage.color = new Color(1f, 1f, 1f, 0.95f);
        robotViewMaskImage.raycastTarget = false;

        groundTruthBoundingBoxLayer = CreateUiElement("GroundTruthBoxes", imageRect).GetComponent<RectTransform>();
        StretchToParent(groundTruthBoundingBoxLayer);

        modelPredictionBoundingBoxLayer = CreateUiElement("ModelPredictionBoxes", imageRect).GetComponent<RectTransform>();
        StretchToParent(modelPredictionBoundingBoxLayer);

        RectTransform shortcutRect = CreateUiElement("ShortcutPanel", robotViewDebugRoot.transform).GetComponent<RectTransform>();
        shortcutRect.anchorMin = new Vector2(0f, 1f);
        shortcutRect.anchorMax = new Vector2(0f, 1f);
        shortcutRect.pivot = new Vector2(0f, 1f);
        shortcutRect.sizeDelta = new Vector2(360f, 180f);
        shortcutRect.anchoredPosition = new Vector2(18f, -18f);

        Image shortcutBg = shortcutRect.gameObject.AddComponent<Image>();
        shortcutBg.color = new Color(0f, 0f, 0f, 0.45f);
        shortcutBg.raycastTarget = false;

        RectTransform shortcutTextRect = CreateUiElement("ShortcutText", shortcutRect).GetComponent<RectTransform>();
        shortcutTextRect.anchorMin = Vector2.zero;
        shortcutTextRect.anchorMax = Vector2.one;
        shortcutTextRect.offsetMin = new Vector2(10f, 10f);
        shortcutTextRect.offsetMax = new Vector2(-10f, -10f);

        debugShortcutLabel = shortcutTextRect.gameObject.AddComponent<Text>();
        debugShortcutLabel.font = GetBuiltInFont();
        debugShortcutLabel.fontSize = 14;
        debugShortcutLabel.alignment = TextAnchor.UpperLeft;
        debugShortcutLabel.color = new Color(0.92f, 0.95f, 1f, 0.95f);
        debugShortcutLabel.raycastTarget = false;
        debugShortcutLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        debugShortcutLabel.verticalOverflow = VerticalWrapMode.Overflow;
    }

    void RefreshRobotViewAnalysis(bool force)
    {
        Camera captureCamera = ResolveRobotViewCamera();
        RenderTexture debugTexture = ResolveRobotViewTexture();
        if (captureCamera == null || debugTexture == null) {
            UpdateRobotViewHeader();
            return;
        }

        if (!force && Time.unscaledTime < nextRobotViewAnalysisTime) {
            return;
        }

        if (robotViewAnalyzer == null) {
            robotViewAnalyzer = new RobotViewGroundTruthAnalyzer();
        }

        latestRobotViewAnalysis = robotViewAnalyzer.Analyze(captureCamera, debugTexture);
        latestPredictionResults = ResolveLatestPredictionResults();
        nextRobotViewAnalysisTime = Time.unscaledTime + Mathf.Max(0.02f, robotViewAnalysisInterval);
        RefreshRobotViewDisplayTargets();

        bool showAnalysisOverlay = showRobotViewAnalysisOverlay;

        if (robotViewMaskImage != null) {
            robotViewMaskImage.enabled = showAnalysisOverlay && enableRobotViewMaskOverlay;
            robotViewMaskImage.texture = showAnalysisOverlay && enableRobotViewMaskOverlay && latestRobotViewAnalysis != null ? latestRobotViewAnalysis.maskTexture : null;
        }

        DrawGroundTruthBoundingBoxes(showAnalysisOverlay ? latestRobotViewAnalysis : null);
        DrawModelPredictionBoundingBoxes(showAnalysisOverlay ? latestPredictionResults : null);
        TryNotifyRobotControllerFromGroundTruth();
        UpdateRobotViewHeader();
    }

    void DrawGroundTruthBoundingBoxes(RobotViewAnalysisResult analysisResult)
    {
        if (groundTruthBoundingBoxLayer == null) {
            return;
        }

        if (!enableGroundTruthBoundingBoxes || analysisResult == null) {
            for (int i = 0; i < groundTruthBoundingBoxPool.Count; i++) {
                groundTruthBoundingBoxPool[i].SetActive(false);
            }
            return;
        }

        for (int i = 0; i < analysisResult.detections.Count; i++) {
            GameObject boxObject = GetOrCreateGroundTruthBoundingBox(i);
            boxObject.SetActive(true);

            RobotViewLiquidDetection detection = analysisResult.detections[i];
            Rect normalizedRect = ToRect(detection.normalizedRect);

            RectTransform boxRect = boxObject.GetComponent<RectTransform>();
            boxRect.anchorMin = new Vector2(normalizedRect.xMin, normalizedRect.yMin);
            boxRect.anchorMax = new Vector2(normalizedRect.xMax, normalizedRect.yMax);
            boxRect.offsetMin = Vector2.zero;
            boxRect.offsetMax = Vector2.zero;

            Image boxImage = boxObject.GetComponent<Image>();
            Outline outline = boxObject.GetComponent<Outline>();
            Text label = boxObject.GetComponentInChildren<Text>(true);

            Color labelColor = detection.debugColor;
            labelColor.a = 0.14f;
            boxImage.color = labelColor;

            Color outlineColor = detection.debugColor;
            outlineColor.a = 0.95f;
            outline.effectColor = outlineColor;

            if (label != null) {
                label.text = $"GT {detection.label}";
                label.color = Color.white;
            }
        }

        for (int i = analysisResult.detections.Count; i < groundTruthBoundingBoxPool.Count; i++) {
            groundTruthBoundingBoxPool[i].SetActive(false);
        }
    }

    void DrawModelPredictionBoundingBoxes(IReadOnlyList<YoloDetectionResult> predictions)
    {
        if (modelPredictionBoundingBoxLayer == null) {
            return;
        }

        if (!enableModelPredictionBoundingBoxes || predictions == null) {
            for (int i = 0; i < modelPredictionBoundingBoxPool.Count; i++) {
                modelPredictionBoundingBoxPool[i].SetActive(false);
            }
            return;
        }

        for (int i = 0; i < predictions.Count; i++) {
            GameObject boxObject = GetOrCreateModelPredictionBoundingBox(i);
            boxObject.SetActive(true);

            YoloDetectionResult prediction = predictions[i];
            Rect normalizedRect = prediction.normalizedRect;

            RectTransform boxRect = boxObject.GetComponent<RectTransform>();
            boxRect.anchorMin = new Vector2(normalizedRect.xMin, normalizedRect.yMin);
            boxRect.anchorMax = new Vector2(normalizedRect.xMax, normalizedRect.yMax);
            boxRect.offsetMin = Vector2.zero;
            boxRect.offsetMax = Vector2.zero;

            Image boxImage = boxObject.GetComponent<Image>();
            Outline outline = boxObject.GetComponent<Outline>();
            Text label = boxObject.GetComponentInChildren<Text>(true);

            Color baseColor = new Color(0.18f, 0.95f, 1f, 0.08f);
            boxImage.color = baseColor;
            outline.effectColor = new Color(0.18f, 0.95f, 1f, 0.98f);

            if (label != null) {
                label.text = $"PRED {prediction.label} {(prediction.confidence * 100f):F1}%";
                label.color = new Color(0.9f, 1f, 1f, 1f);
            }
        }

        for (int i = predictions.Count; i < modelPredictionBoundingBoxPool.Count; i++) {
            modelPredictionBoundingBoxPool[i].SetActive(false);
        }
    }

    GameObject GetOrCreateGroundTruthBoundingBox(int index)
    {
        while (groundTruthBoundingBoxPool.Count <= index) {
            GameObject boxObject = CreateBoundingBoxUi($"GroundTruthBox_{groundTruthBoundingBoxPool.Count}", groundTruthBoundingBoxLayer);
            groundTruthBoundingBoxPool.Add(boxObject);
        }

        return groundTruthBoundingBoxPool[index];
    }

    GameObject GetOrCreateModelPredictionBoundingBox(int index)
    {
        while (modelPredictionBoundingBoxPool.Count <= index) {
            GameObject boxObject = CreateBoundingBoxUi($"PredictionBox_{modelPredictionBoundingBoxPool.Count}", modelPredictionBoundingBoxLayer);
            modelPredictionBoundingBoxPool.Add(boxObject);
        }

        return modelPredictionBoundingBoxPool[index];
    }

    GameObject CreateBoundingBoxUi(string objectName, Transform parent)
    {
        GameObject boxObject = CreateUiElement(objectName, parent);
        RectTransform rectTransform = boxObject.GetComponent<RectTransform>();
        rectTransform.pivot = new Vector2(0.5f, 0.5f);

        Image boxImage = boxObject.AddComponent<Image>();
        boxImage.raycastTarget = false;

        Outline outline = boxObject.AddComponent<Outline>();
        outline.effectDistance = new Vector2(2f, -2f);

        RectTransform labelRect = CreateUiElement("Label", boxObject.transform).GetComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(0f, 1f);
        labelRect.pivot = new Vector2(0f, 0f);
        labelRect.anchoredPosition = new Vector2(4f, 2f);
        labelRect.sizeDelta = new Vector2(180f, 22f);

        Text label = labelRect.gameObject.AddComponent<Text>();
        label.font = GetBuiltInFont();
        label.fontSize = 13;
        label.alignment = TextAnchor.LowerLeft;
        label.raycastTarget = false;

        return boxObject;
    }

    GameObject CreateUiElement(string elementName, Transform parent)
    {
        GameObject element = new GameObject(elementName, typeof(RectTransform));
        element.transform.SetParent(parent, false);
        return element;
    }

    void StretchToParent(RectTransform rectTransform)
    {
        if (rectTransform == null) {
            return;
        }

        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
    }

    RenderTexture ResolveRobotViewTexture()
    {
        if (robotViewDebugTexture != null) {
            return robotViewDebugTexture;
        }

        if (robotDownCamera != null && robotDownCamera.targetTexture != null) {
            return robotDownCamera.targetTexture;
        }

        return null;
    }

    Camera ResolveRobotViewCamera()
    {
        return robotDownCamera != null ? robotDownCamera.CaptureCamera : null;
    }

    Camera ResolveMainViewCamera()
    {
        return Camera.main;
    }

    bool ShouldAnalyzeRobotView()
    {
        return enableRobotViewDebugOverlay || enableRobotViewDatasetCapture;
    }

    IReadOnlyList<YoloDetectionResult> ResolveLatestPredictionResults()
    {
        if (robotViewYoloDetector == null) {
            return null;
        }

        return robotViewYoloDetector.LatestDetections;
    }

    void SetRobotViewDebugOverlayVisible(bool isVisible)
    {
        if (robotViewDebugRoot == null) {
            return;
        }

        robotViewDebugRoot.SetActive(isVisible);
    }

    void UpdateRobotViewHeader()
    {
        if (robotViewHeaderLabel == null) {
            return;
        }

        int gtCount = latestRobotViewAnalysis != null ? latestRobotViewAnalysis.detections.Count : 0;
        int predictionCount = latestPredictionResults != null ? latestPredictionResults.Count : 0;
        string robotState = robotController != null ? robotController.CurrentStateLabel : "No Robot";
        string cameraMode = ResolveMainViewCamera() != null && ResolveMainViewCamera().TryGetComponent(out CameraController controller)
            ? controller.CurrentModeLabel
            : "카메라";
        string captureStatus = enableRobotViewDatasetCapture
            ? (continuousDatasetCapture ? "REC ON  (F9 Stop / F8 Snapshot)" : "REC OFF  (F9 Start / F8 Snapshot)")
            : "REC Disabled";
        string overlayStatus = showRobotViewAnalysisOverlay ? "Overlay ON" : "Raw View";
        string swapStatus = isRobotViewSwappedToMainScreen ? "Swapped" : "Inset";

        robotViewHeaderLabel.text = showRobotViewAnalysisOverlay
            ? $"Robot View  (F2 Toggle / F6 Refresh / F1 Swap)\nState: {robotState}   Cam: {cameraMode}   GT: {gtCount}   PRED: {predictionCount}\n{overlayStatus}   {swapStatus}   {captureStatus}"
            : $"Robot View  (F2 Toggle / F6 Refresh / F1 Swap)\nState: {robotState}   Cam: {cameraMode}   {overlayStatus}\n{swapStatus}   {captureStatus}";
    }

    void RefreshRobotViewDisplayTargets()
    {
        if (robotViewDebugImage == null) {
            return;
        }

        RenderTexture robotTexture = ResolveRobotViewTexture();
        EnsureThirdPersonPreviewCamera();

        if (isRobotViewSwappedToMainScreen) {
            if (swappedFullscreenImage != null) {
                swappedFullscreenImage.enabled = robotTexture != null;
                swappedFullscreenImage.texture = robotTexture;
            }

            robotViewDebugImage.texture = thirdPersonPreviewTexture;
        }
        else {
            if (swappedFullscreenImage != null) {
                swappedFullscreenImage.enabled = false;
                swappedFullscreenImage.texture = null;
            }

            robotViewDebugImage.texture = robotTexture;
        }
    }

    void EnsureThirdPersonPreviewCamera()
    {
        Camera mainViewCamera = ResolveMainViewCamera();
        if (mainViewCamera == null) {
            return;
        }

        RenderTexture robotTexture = ResolveRobotViewTexture();
        int width = robotTexture != null ? robotTexture.width : 512;
        int height = robotTexture != null ? robotTexture.height : 512;

        if (thirdPersonPreviewTexture == null || thirdPersonPreviewTexture.width != width || thirdPersonPreviewTexture.height != height) {
            if (thirdPersonPreviewTexture != null) {
                thirdPersonPreviewTexture.Release();
            }

            thirdPersonPreviewTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            thirdPersonPreviewTexture.name = "ThirdPersonPreview";
            thirdPersonPreviewTexture.Create();
        }

        if (thirdPersonPreviewCamera == null) {
            GameObject previewCameraObject = new GameObject("ThirdPersonPreviewCamera");
            previewCameraObject.hideFlags = HideFlags.HideAndDontSave;
            thirdPersonPreviewCamera = previewCameraObject.AddComponent<Camera>();
            thirdPersonPreviewCamera.enabled = false;
        }

        thirdPersonPreviewCamera.CopyFrom(mainViewCamera);
        thirdPersonPreviewCamera.transform.position = mainViewCamera.transform.position;
        thirdPersonPreviewCamera.transform.rotation = mainViewCamera.transform.rotation;
        thirdPersonPreviewCamera.targetTexture = thirdPersonPreviewTexture;
        thirdPersonPreviewCamera.enabled = false;
    }

    void UpdateThirdPersonPreviewCamera()
    {
        Camera mainViewCamera = ResolveMainViewCamera();
        if (mainViewCamera == null) {
            return;
        }

        EnsureThirdPersonPreviewCamera();
        if (thirdPersonPreviewCamera == null) {
            return;
        }

        thirdPersonPreviewCamera.CopyFrom(mainViewCamera);
        thirdPersonPreviewCamera.transform.position = mainViewCamera.transform.position;
        thirdPersonPreviewCamera.transform.rotation = mainViewCamera.transform.rotation;
        thirdPersonPreviewCamera.targetTexture = thirdPersonPreviewTexture;
        thirdPersonPreviewCamera.Render();
    }

    void UpdateDebugShortcutPanel()
    {
        if (debugShortcutLabel == null) {
            return;
        }

        string cameraMode = ResolveMainViewCamera() != null && ResolveMainViewCamera().TryGetComponent(out CameraController controller)
            ? controller.CurrentModeLabel
            : "카메라";
        string robotMode = robotController != null && robotController.IsManualControlEnabled ? "수동 조종" : "자율 주행";
        string speedMode = robotController != null && robotController.IsDebugSpeedBoostEnabled ? "5x" : "1x";
        string speedKey = "`";

        debugShortcutLabel.text =
            "Debug Shortcuts\n" +
            $"F1  화면 스왑 ({(isRobotViewSwappedToMainScreen ? "Robot Main" : "Robot Inset")})\n" +
            "F2  Robot View 표시/숨김\n" +
            "F3  탐색률 HUD 표시/숨김\n" +
            $"F4  메인카메라 모드 전환 ({cameraMode})\n" +
            $"F5  로봇 수동 조종 전환 ({robotMode})\n" +
            "F6  Robot View 새로고침\n" +
            "F8  현재 프레임 저장\n" +
            "F9  연속 저장 토글\n" +
            "F10 발표 UI 토글\n" +
            $"F11 로봇 속도 토글 ({speedMode})\n" +
            "F12 액체 프록시 진단 토글\n" +
            $"{speedKey}  배속 전환";
    }

    void ReleaseThirdPersonPreviewResources()
    {
        if (thirdPersonPreviewTexture != null) {
            thirdPersonPreviewTexture.Release();
            Destroy(thirdPersonPreviewTexture);
            thirdPersonPreviewTexture = null;
        }

        if (thirdPersonPreviewCamera != null) {
            Destroy(thirdPersonPreviewCamera.gameObject);
            thirdPersonPreviewCamera = null;
        }
    }

    Font GetBuiltInFont()
    {
        if (builtInFont == null) {
            builtInFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        return builtInFont;
    }

    Rect ToRect(SerializableRect serializableRect)
    {
        return new Rect(serializableRect.x, serializableRect.y, serializableRect.width, serializableRect.height);
    }

    void BindRobotDetectionEvents()
    {
        if (robotViewYoloDetector == null) {
            return;
        }

        robotViewYoloDetector.DetectionsUpdated -= HandleRobotDetectionsUpdated;
        robotViewYoloDetector.DetectionsUpdated += HandleRobotDetectionsUpdated;
    }

    void UnbindRobotDetectionEvents()
    {
        if (robotViewYoloDetector == null) {
            return;
        }

        robotViewYoloDetector.DetectionsUpdated -= HandleRobotDetectionsUpdated;
    }

    void HandleRobotDetectionsUpdated(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (!notifyRobotControllerFromPredictions || robotController == null) {
            return;
        }

        bool accepted = robotController.NotifyDetection(detections);
        if (!accepted || !autoCaptureOnRobotDetection) {
            return;
        }

        RefreshRobotViewAnalysis(force: true);
        CaptureRobotViewFrame();
    }

    void TryNotifyRobotControllerFromGroundTruth()
    {
        if (!notifyRobotControllerFromGroundTruth || robotController == null || latestRobotViewAnalysis == null) {
            return;
        }

        if (suppressGroundTruthDetectionWhenPredictionsExist && latestPredictionResults != null && latestPredictionResults.Count > 0) {
            return;
        }

        List<YoloDetectionResult> convertedDetections = ConvertGroundTruthDetections(latestRobotViewAnalysis);
        if (convertedDetections.Count == 0) {
            return;
        }

        bool accepted = robotController.NotifyDetection(convertedDetections);
        if (!accepted || !autoCaptureOnRobotDetection) {
            return;
        }

        CaptureRobotViewFrame();
    }

    List<YoloDetectionResult> ConvertGroundTruthDetections(RobotViewAnalysisResult analysisResult)
    {
        List<YoloDetectionResult> results = new List<YoloDetectionResult>();
        if (analysisResult == null || analysisResult.detections == null) {
            return results;
        }

        for (int i = 0; i < analysisResult.detections.Count; i++) {
            RobotViewLiquidDetection detection = analysisResult.detections[i];
            Rect normalizedRect = ToRect(detection.normalizedRect);
            float normalizedArea = normalizedRect.width * normalizedRect.height;
            if (normalizedArea < groundTruthDetectionMinNormalizedArea) {
                continue;
            }

            results.Add(new YoloDetectionResult {
                label = detection.label,
                classIndex = i,
                confidence = Mathf.Clamp01(Mathf.Lerp(0.72f, 0.98f, Mathf.InverseLerp(groundTruthDetectionMinNormalizedArea, 0.12f, normalizedArea))),
                normalizedRect = normalizedRect,
                pixelRect = ToRect(detection.pixelRect)
            });
        }

        return results;
    }
}
