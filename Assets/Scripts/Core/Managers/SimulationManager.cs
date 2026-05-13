using System.Collections.Generic;
using System.IO;
using System.Collections;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class SimulationManager : MonoBehaviour
{
    [Header("Config")]
    public int totalIterations = 100;
    public float waitBetweenIterations = 0.5f;

    [Header("Scene Mode")]
    public bool useFixedIndoorTestbed = true;
    public bool rebuildEnvironmentOnStart = true;
    public bool applyLayoutOnStart = true;
    public bool spawnFurnitureOnStart = true;
    public bool spawnLiquidsOnStart = true;
    public bool applyLightingOnStart = true;

    [Header("Systems")]
    public RoomBuilder roomBuilder;
    public SceneAutoLayout sceneAutoLayout;
    public EnvironmentRandomizer environmentRandomizer;
    public NavMeshSurface navMeshSurface;
    public LightingManager lightingManager;

    [Header("Lighting")]
    public LightingProfile[] lightingProfiles;

    [Header("Floor")]
    public FloorRandomizer floorRandomizer;

    [Header("Furniture")]
    public FurnitureRandomizer furnitureRandomizer;

    [Header("Liquid")]
    public LiquidRandomizer liquidRandomizer;

    [Header("Robot Start")]
    public RobotStartRandomizer robotStartRandomizer;

    [Header("Robot")]
    public BasicRobotNavMovement robotMovement;
    public RobotDownCameraController robotDownCamera;
    public RobotViewYoloSentisDetector robotViewYoloDetector;
    public RobotViewSegmentationSentisDetector robotViewSegmentationDetector;

    [Header("Segmentation")]
    public RobotViewSegmentationDetector segmentationDetector;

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
    public Vector2 debugOverlaySize = new Vector2(512f, 512f);
    public Vector2 debugOverlayMargin = new Vector2(24f, 24f);
    public float debugOverlayTopSafeOffset = 32f;
    public KeyCode toggleRobotViewDebugOverlayKey = KeyCode.F2;
    public KeyCode refreshRobotViewDebugKey = KeyCode.F6;
    public KeyCode swapRobotViewScreenKey = KeyCode.F1;

    [Header("Robot View Detection Debug")]
    public bool showRobotViewAnalysisOverlay = false;
    public bool enableRobotViewMaskOverlay = true;
    public bool preferSegmentationMaskOverlay = true;
    public bool enableGroundTruthBoundingBoxes = true;
    public bool enableModelPredictionBoundingBoxes = true;
    public float robotViewAnalysisInterval = 0.5f;

    [Header("Robot View Dataset Capture")]
    public bool enableRobotViewDatasetCapture = false;
    public bool continuousDatasetCapture = false;
    public float continuousDatasetCaptureInterval = 0.5f;
    public KeyCode captureSingleRobotViewFrameKey = KeyCode.F8;
    public KeyCode toggleContinuousDatasetCaptureKey = KeyCode.F9;
    public string datasetCaptureFolderName = "RobotViewCaptures";
    public Vector2Int datasetExportResolution = new Vector2Int(512, 512);

    [Header("Robot Detection Loop")]
    public bool notifyRobotControllerFromPredictions = true;
    public bool notifyRobotControllerFromGroundTruth = false;
    public bool suppressGroundTruthDetectionWhenPredictionsExist = false;
    public bool driveSegmentationInferenceFromRobotViewAnalysis = true;
    public bool allowRobotViewSegmentationInference = false;
    [Range(0.0005f, 0.25f)] public float groundTruthDetectionMinNormalizedArea = 0.018f;
    [Range(0f, 0.2f)] public float groundTruthDetectionViewMargin = 0.025f;
    public float groundTruthDetectionMaxDistance = 3.0f;
    public bool autoCaptureOnRobotDetection = false;

    [Header("State (Read Only)")]
    [SerializeField] private int currentIteration;
    [SerializeField] private bool isRunning;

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
    private RobotViewSegmentationResult latestSegmentationResult;
    private readonly List<YoloDetectionResult> segmentationDetectionScratch = new List<YoloDetectionResult>();
    private readonly List<YoloDetectionResult> robotStopDetectionScratch = new List<YoloDetectionResult>();

    private float nextRobotViewAnalysisTime;
    private float nextRobotViewCaptureTime;

    public RobotViewAnalysisResult LatestRobotViewAnalysis => latestRobotViewAnalysis;
    public IReadOnlyList<YoloDetectionResult> LatestPredictionResults => latestPredictionResults;
    public RobotViewSegmentationResult LatestSegmentationResult => latestSegmentationResult;
    public bool HasLastRobotStopDetection { get; private set; }
    public YoloDetectionResult LastRobotStopDetection { get; private set; }
    public int OnnxDetectionCount { get; private set; }
    public bool HasLastOnnxDetection { get; private set; }
    public YoloDetectionResult LastOnnxDetection { get; private set; }

    public void SetRobotViewSegmentationInferenceEnabled(bool enabled)
    {
        allowRobotViewSegmentationInference = enabled;
        BindInferenceReferences();
        if (robotViewSegmentationDetector != null) {
            robotViewSegmentationDetector.SetInferenceEnabled(enabled);
        }
    }

    public void ResetRobotViewSegmentationRuntimeStats()
    {
        BindInferenceReferences();
        if (robotViewSegmentationDetector != null) {
            robotViewSegmentationDetector.ResetRuntimeStats();
        }
    }

    public bool CanRunRobotViewSegmentationInference()
    {
        if (!allowRobotViewSegmentationInference) {
            return false;
        }

        if (Mathf.Approximately(Time.timeScale, 0f)) {
            return false;
        }

        if (robotMovement != null && robotMovement.IsLiquidCurrentlyDetected) {
            return false;
        }

        return true;
    }

    void Awake()
    {
        if (buildNavMeshOnStart) {
            BuildRuntimeNavMesh("[SIM] NavMesh built in Awake.");
        }
    }

    void Start()
    {
        if (buildNavMeshOnStart) {
            BuildRuntimeNavMesh("[SIM] NavMesh built on Start.");
        }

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

        if (ShouldAnalyzeRobotView() && Time.time >= nextRobotViewAnalysisTime) {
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

    void OnValidate()
    {
        totalIterations = Mathf.Max(1, totalIterations);
        waitBetweenIterations = Mathf.Max(0.1f, waitBetweenIterations);
    }

    public void StartSimulation()
    {
        if (isRunning) {
            return;
        }

        StartCoroutine(SimulationLoop());
    }

    [ContextMenu("Stop Simulation")]
    public void StopSimulation()
    {
        isRunning = false;
        StopAllCoroutines();
        Debug.Log("[SIM] Simulation stopped by user.");
    }

    private IEnumerator SimulationLoop()
    {
        isRunning = true;
        currentIteration = 0;

        while (currentIteration < totalIterations && isRunning) {
            yield return StartCoroutine(RunIteration(currentIteration));
            currentIteration++;

            Debug.Log($"[SIM] iter={currentIteration:D4}/{totalIterations:D4}");
            yield return new WaitForSeconds(Mathf.Max(0.1f, waitBetweenIterations));
        }

        isRunning = false;
        Debug.Log("[SIM] Simulation complete.");
    }

    private IEnumerator RunIteration(int index)
    {
        RandomizeLighting();
        RandomizeFloor();
        RandomizeFurniture();
        RandomizeLiquid();

        BuildRuntimeNavMesh("[SIM] NavMesh built.");

        yield return new WaitForSeconds(1.0f);

        RandomizeRobotStart();

        yield return new WaitForSeconds(0.2f);

        BasicRobotNavMovement robot = robotMovement != null
            ? robotMovement
            : FindAnyObjectByType<BasicRobotNavMovement>();
        if (robot != null) {
            robot.InitializeRobot();
            Debug.Log("[SIM] Robot initialized.");
        }
        else {
            Debug.LogWarning("[SIM] BasicRobotNavMovement not found!");
        }
    }

    private void BuildRuntimeNavMesh(string successMessage)
    {
        if (navMeshSurface == null) {
            Debug.LogWarning("[SIM] NavMeshSurface not assigned!");
            return;
        }

        navMeshSurface.collectObjects = navMeshCollectObjects;
        navMeshSurface.layerMask = navMeshBuildLayerMask;
        navMeshSurface.useGeometry = navMeshCollectGeometry;
        navMeshSurface.ignoreNavMeshAgent = ignoreNavMeshAgentsWhileBuilding;
        navMeshSurface.ignoreNavMeshObstacle = ignoreNavMeshObstaclesWhileBuilding;
        navMeshSurface.BuildNavMesh();
        Debug.Log(successMessage);
    }

    public void RandomizeLighting()
    {
        if (lightingManager == null) {
            return;
        }

        if (lightingProfiles != null && lightingProfiles.Length > 0) {
            LightingProfile selectedProfile = lightingProfiles[Random.Range(0, lightingProfiles.Length)];
            lightingManager.ApplyProfile(selectedProfile);
            return;
        }

        lightingManager.RandomizeLighting();
    }


    public void RandomizeFloor()
    {
        if (floorRandomizer != null) {
            floorRandomizer.Randomize();
        }
    }

    public void RandomizeFurniture()
    {
        if (furnitureRandomizer != null) {
            furnitureRandomizer.Randomize();
        }
    }

    public void RandomizeLiquid()
    {
        if (liquidRandomizer != null) {
            liquidRandomizer.Randomize();
        }
    }

    public void RandomizeRobotStart()
    {
        if (robotStartRandomizer != null) {
            robotStartRandomizer.Randomize();
        }
    }

    public void RunSegmentation()
    {
        if (segmentationDetector != null) {
            segmentationDetector.RunInference();
        }
    }

    [ContextMenu("Randomize All Scenario Conditions")]
    public void RandomizeAll()
    {
        RandomizeLighting();
        RandomizeFloor();
        RandomizeFurniture();
        RandomizeLiquid();
        RandomizeRobotStart();
    }

    [ContextMenu("Test RandomizeAll")]
    public void TestRandomizeAll() => RandomizeAll();

    [ContextMenu("Start Simulation")]
    public void TestStartSimulation() => StartSimulation();

    [ContextMenu("Initialize Scenario")]
    public void InitializeScenario()
    {
        BindInferenceReferences();
        HasLastRobotStopDetection = false;
        LastRobotStopDetection = default;
        OnnxDetectionCount = 0;
        HasLastOnnxDetection = false;
        LastOnnxDetection = default;

        if (rebuildEnvironmentOnStart && roomBuilder != null) {
            roomBuilder.BuildRoom();
        }

        if (applyLayoutOnStart && sceneAutoLayout != null) {
            sceneAutoLayout.ApplyLayout();
        }

        if (enableEnvironmentRandomization) {
            if (environmentRandomizer != null) {
                environmentRandomizer.ApplyRandomization();
            }

            RandomizeAll();
        }
        else {
            if (applyLightingOnStart) {
                RandomizeLighting();
            }

            RandomizeFloor();

            if (spawnFurnitureOnStart) {
                RandomizeFurniture();
            }

            if (spawnLiquidsOnStart) {
                RandomizeLiquid();
            }

            if (spawnFurnitureOnStart || spawnLiquidsOnStart) {
                RandomizeRobotStart();
            }
        }

        if (enableRobotCameraCapture && robotDownCamera != null) {
            robotDownCamera.ApplySettings();
        }

        if (robotViewYoloDetector != null && robotViewYoloDetector.runOnStart) {
            robotViewYoloDetector.Initialize();
        }

        if (robotViewSegmentationDetector != null && robotViewSegmentationDetector.runOnStart) {
            if (driveSegmentationInferenceFromRobotViewAnalysis) {
                robotViewSegmentationDetector.runContinuously = false;
            }

            robotViewSegmentationDetector.Initialize();
            robotViewSegmentationDetector.SetInferenceEnabled(allowRobotViewSegmentationInference);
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
        if (!enableRobotViewDatasetCapture) {
            Debug.Log("[RobotViewCapture] Dataset capture is disabled. Enable it after liquid visuals and ONNX setup are ready.");
            return;
        }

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
            datasetCaptureService = new RobotViewDatasetCaptureService(rootDirectory, true, ResolveDatasetExportResolution());
            datasetCaptureService.WriteSessionConfig(BuildExperimentConditionRecord(debugTexture));
            Debug.Log($"Robot View dataset session started: {datasetCaptureService.SessionDirectory}");
        }

        datasetCaptureService.Capture(captureCamera, debugTexture, latestRobotViewAnalysis, latestPredictionResults, latestSegmentationResult);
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
        panelRect.sizeDelta = debugOverlaySize + new Vector2(24f, 24f);
        panelRect.anchoredPosition = new Vector2(-debugOverlayMargin.x, -(debugOverlayMargin.y + debugOverlayTopSafeOffset));

        Image panelImage = panelRect.gameObject.AddComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.6f);
        panelImage.raycastTarget = false;

        robotViewHeaderLabel = null;

        RectTransform imageRect = CreateUiElement("Viewport", panelRect).GetComponent<RectTransform>();
        imageRect.anchorMin = new Vector2(0f, 0f);
        imageRect.anchorMax = new Vector2(1f, 1f);
        imageRect.pivot = new Vector2(0.5f, 0.5f);
        imageRect.offsetMin = new Vector2(12f, 12f);
        imageRect.offsetMax = new Vector2(-12f, -12f);

        AspectRatioFitter aspectFitter = imageRect.gameObject.AddComponent<AspectRatioFitter>();
        aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        RenderTexture robotTexture = ResolveRobotViewTexture();
        aspectFitter.aspectRatio = robotTexture != null
            ? robotTexture.width / Mathf.Max(1f, robotTexture.height)
            : 1f;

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
        shortcutRect.sizeDelta = new Vector2(360f, 120f);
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

        if (!force && Time.time < nextRobotViewAnalysisTime) {
            return;
        }

        if (robotViewAnalyzer == null) {
            robotViewAnalyzer = new RobotViewGroundTruthAnalyzer();
        }

        latestRobotViewAnalysis = robotViewAnalyzer.Analyze(captureCamera, debugTexture);
        latestPredictionResults = ResolveLatestPredictionResults();
        latestSegmentationResult = ResolveLatestSegmentationResult();
        if (driveSegmentationInferenceFromRobotViewAnalysis
            && CanRunRobotViewSegmentationInference()
            && robotViewSegmentationDetector != null
            && robotViewSegmentationDetector.HasValidModel) {
            robotViewSegmentationDetector.RunInference(latestRobotViewAnalysis);
        }

        nextRobotViewAnalysisTime = Time.time + Mathf.Max(0.02f, robotViewAnalysisInterval);
        RefreshRobotViewDisplayTargets();

        bool showAnalysisOverlay = showRobotViewAnalysisOverlay;

        if (robotViewMaskImage != null) {
            robotViewMaskImage.enabled = showAnalysisOverlay && enableRobotViewMaskOverlay;
            robotViewMaskImage.texture = ResolveRobotViewMaskOverlayTexture(showAnalysisOverlay);
        }

        DrawGroundTruthBoundingBoxes(showAnalysisOverlay ? latestRobotViewAnalysis : null);
        DrawModelPredictionBoundingBoxes(showAnalysisOverlay ? ResolveModelOverlayDetections() : null);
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
            Text label = boxObject.GetComponentInChildren<Text>(true);

            Color labelColor = detection.debugColor;
            labelColor.a = 0f;
            boxImage.color = labelColor;

            SetBoundingBoxBorderColor(boxObject.transform, detection.debugColor);

            if (label != null) {
                label.gameObject.SetActive(false);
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
            Text label = boxObject.GetComponentInChildren<Text>(true);

            Color baseColor = new Color(0.18f, 0.95f, 1f, 0f);
            boxImage.color = baseColor;
            SetBoundingBoxBorderColor(boxObject.transform, new Color(0.18f, 0.95f, 1f, 0.98f));

            if (label != null) {
                label.gameObject.SetActive(false);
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

        CreateBoundingBoxBorder(rectTransform, Color.white, 2f);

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

    void CreateBoundingBoxBorder(RectTransform parent, Color color, float thickness)
    {
        CreateBoundingBoxBorderLine(parent, "BorderTop", color, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero);
        CreateBoundingBoxBorderLine(parent, "BorderBottom", color, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness));
        CreateBoundingBoxBorderLine(parent, "BorderLeft", color, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f));
        CreateBoundingBoxBorderLine(parent, "BorderRight", color, new Vector2(1f, 0f), Vector2.one, new Vector2(-thickness, 0f), Vector2.zero);
    }

    void CreateBoundingBoxBorderLine(RectTransform parent, string objectName, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform line = CreateUiElement(objectName, parent).GetComponent<RectTransform>();
        line.anchorMin = anchorMin;
        line.anchorMax = anchorMax;
        line.offsetMin = offsetMin;
        line.offsetMax = offsetMax;

        Image image = line.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
    }

    void SetBoundingBoxBorderColor(Transform boxTransform, Color color)
    {
        Color borderColor = color;
        borderColor.a = Mathf.Max(borderColor.a, 0.95f);

        SetBoundingBoxBorderLineColor(boxTransform, "BorderTop", borderColor);
        SetBoundingBoxBorderLineColor(boxTransform, "BorderBottom", borderColor);
        SetBoundingBoxBorderLineColor(boxTransform, "BorderLeft", borderColor);
        SetBoundingBoxBorderLineColor(boxTransform, "BorderRight", borderColor);
    }

    void SetBoundingBoxBorderLineColor(Transform boxTransform, string lineName, Color color)
    {
        Transform line = boxTransform != null ? boxTransform.Find(lineName) : null;
        Image image = line != null ? line.GetComponent<Image>() : null;
        if (image != null) {
            image.color = color;
        }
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

    RobotViewSegmentationResult ResolveLatestSegmentationResult()
    {
        return robotViewSegmentationDetector != null ? robotViewSegmentationDetector.LatestResult : null;
    }

    Texture ResolveRobotViewMaskOverlayTexture(bool showAnalysisOverlay)
    {
        if (!showAnalysisOverlay || !enableRobotViewMaskOverlay) {
            return null;
        }

        if (preferSegmentationMaskOverlay && latestSegmentationResult != null && latestSegmentationResult.maskTexture != null) {
            return latestSegmentationResult.maskTexture;
        }

        return latestRobotViewAnalysis != null ? latestRobotViewAnalysis.maskTexture : null;
    }

    IReadOnlyList<YoloDetectionResult> ResolveModelOverlayDetections()
    {
        if (latestPredictionResults != null && latestPredictionResults.Count > 0) {
            return latestPredictionResults;
        }

        return ConvertSegmentationResultToDetections(latestSegmentationResult);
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
        int segmentationCount = latestSegmentationResult != null && latestSegmentationResult.HasLiquid ? 1 : 0;
        string robotState = robotMovement != null ? robotMovement.CurrentStateLabel : "No Robot";
        string cameraMode = ResolveMainViewCamera() != null && ResolveMainViewCamera().TryGetComponent(out CameraController controller)
            ? controller.CurrentModeLabel
            : "Camera";
        string captureStatus = enableRobotViewDatasetCapture
            ? (continuousDatasetCapture ? "REC ON  (F9 Stop / F8 Snapshot)" : "REC OFF  (F9 Start / F8 Snapshot)")
            : "REC Disabled";
        string overlayStatus = showRobotViewAnalysisOverlay ? "Overlay ON" : "Raw View";
        string swapStatus = isRobotViewSwappedToMainScreen ? "Swapped" : "Inset";

        robotViewHeaderLabel.text = showRobotViewAnalysisOverlay
            ? $"Robot View  (F2 Toggle / F6 Refresh / F1 Swap)\nState: {robotState}   Cam: {cameraMode}   GT: {gtCount}   SEG: {segmentationCount}   BBOX: {predictionCount}\n{overlayStatus}   {swapStatus}   {captureStatus}"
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
            : "Camera";
        string robotMode = robotMovement != null && robotMovement.IsManualControlEnabled ? "Manual" : "Autonomous";
        string speedMode = robotMovement != null && robotMovement.IsDebugSpeedBoostEnabled ? "5x" : "1x";
        string speedKey = "`";

        debugShortcutLabel.text =
            "Debug Shortcuts\n" +
            $"F1  Screen swap ({(isRobotViewSwappedToMainScreen ? "Robot Main" : "Robot Inset")})\n" +
            "F2  Toggle Robot View\n" +
            $"F4  Main camera mode ({cameraMode})\n" +
            $"F5  Manual robot control ({robotMode})\n" +
            $"F11 Robot speed toggle ({speedMode})\n" +
            $"{speedKey}  Time scale toggle";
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
        BindInferenceReferences();

        if (robotViewYoloDetector != null) {
            robotViewYoloDetector.DetectionsUpdated -= HandleRobotDetectionsUpdated;
            robotViewYoloDetector.DetectionsUpdated += HandleRobotDetectionsUpdated;
        }

        if (robotViewSegmentationDetector != null) {
            robotViewSegmentationDetector.SegmentationUpdated -= HandleRobotSegmentationUpdated;
            robotViewSegmentationDetector.SegmentationUpdated += HandleRobotSegmentationUpdated;
        }
    }

    void BindInferenceReferences()
    {
        if (robotMovement == null) {
            robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        }

        if (robotViewYoloDetector == null) {
            robotViewYoloDetector = FindAnyObjectByType<RobotViewYoloSentisDetector>();
        }

        if (robotViewSegmentationDetector == null) {
            robotViewSegmentationDetector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        }

        if (segmentationDetector == null) {
            segmentationDetector = FindAnyObjectByType<RobotViewSegmentationDetector>();
        }
    }

    void UnbindRobotDetectionEvents()
    {
        if (robotViewYoloDetector != null) {
            robotViewYoloDetector.DetectionsUpdated -= HandleRobotDetectionsUpdated;
        }

        if (robotViewSegmentationDetector != null) {
            robotViewSegmentationDetector.SegmentationUpdated -= HandleRobotSegmentationUpdated;
        }
    }

    void HandleRobotDetectionsUpdated(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (!notifyRobotControllerFromPredictions || robotMovement == null) {
            return;
        }

        IReadOnlyList<YoloDetectionResult> readyDetections = FilterDetectionsReadyForRobotStop(detections);
        if (readyDetections.Count == 0) {
            return;
        }

        bool accepted = robotMovement.NotifyDetection(readyDetections);
        if (accepted) {
            RememberRobotStopDetection(readyDetections);
            RememberOnnxDetection(readyDetections);
            SetRobotViewSegmentationInferenceEnabled(false);
        }
        if (!accepted || !autoCaptureOnRobotDetection) {
            return;
        }

        RefreshRobotViewAnalysis(force: true);
        CaptureRobotViewFrame();
    }

    void HandleRobotSegmentationUpdated(RobotViewSegmentationResult result)
    {
        latestSegmentationResult = result;
        if (!notifyRobotControllerFromPredictions || robotMovement == null || result == null || !result.HasLiquid) {
            return;
        }

        IReadOnlyList<YoloDetectionResult> detections = ConvertSegmentationResultToDetections(result);
        IReadOnlyList<YoloDetectionResult> readyDetections = FilterDetectionsReadyForRobotStop(detections);
        if (readyDetections.Count == 0) {
            return;
        }

        bool accepted = robotMovement.NotifyDetection(readyDetections);
        if (accepted) {
            RememberRobotStopDetection(readyDetections);
            RememberOnnxDetection(readyDetections);
            SetRobotViewSegmentationInferenceEnabled(false);
        }
        if (!accepted || !autoCaptureOnRobotDetection) {
            return;
        }

        RefreshRobotViewAnalysis(force: true);
        CaptureRobotViewFrame();
    }

    void TryNotifyRobotControllerFromGroundTruth()
    {
        if (!notifyRobotControllerFromGroundTruth || robotMovement == null || latestRobotViewAnalysis == null) {
            return;
        }

        if (suppressGroundTruthDetectionWhenPredictionsExist && HasReadyModelDetection()) {
            return;
        }

        List<YoloDetectionResult> convertedDetections = ConvertGroundTruthDetections(latestRobotViewAnalysis);
        if (convertedDetections.Count == 0) {
            return;
        }

        bool accepted = robotMovement.NotifyDetection(convertedDetections);
        if (accepted) {
            RememberRobotStopDetection(convertedDetections);
        }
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
            if (!IsGroundTruthDetectionReadyForRobotStop(detection, normalizedRect, normalizedArea)) {
                continue;
            }

            results.Add(new YoloDetectionResult {
                label = detection.label,
                classIndex = i,
                confidence = Mathf.Clamp01(Mathf.Lerp(0.72f, 0.98f, Mathf.InverseLerp(groundTruthDetectionMinNormalizedArea, 0.12f, normalizedArea))),
                normalizedRect = normalizedRect,
                pixelRect = ToRect(detection.pixelRect),
                hasWorldPosition = true,
                worldPosition = detection.worldPosition
            });
        }

        return results;
    }

    void RememberRobotStopDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (detections == null || detections.Count == 0) {
            return;
        }

        int bestIndex = 0;
        float bestScore = DetectionDashboardScore(detections[0]);
        for (int i = 1; i < detections.Count; i++) {
            float score = DetectionDashboardScore(detections[i]);
            if (score > bestScore) {
                bestScore = score;
                bestIndex = i;
            }
        }

        LastRobotStopDetection = detections[bestIndex];
        HasLastRobotStopDetection = true;
    }

    void RememberOnnxDetection(IReadOnlyList<YoloDetectionResult> detections)
    {
        if (detections == null || detections.Count == 0) {
            return;
        }

        int bestIndex = 0;
        float bestScore = DetectionDashboardScore(detections[0]);
        for (int i = 1; i < detections.Count; i++) {
            float score = DetectionDashboardScore(detections[i]);
            if (score > bestScore) {
                bestScore = score;
                bestIndex = i;
            }
        }

        LastOnnxDetection = detections[bestIndex];
        HasLastOnnxDetection = true;
        OnnxDetectionCount++;
    }

    float DetectionDashboardScore(YoloDetectionResult detection)
    {
        float area = Mathf.Max(0f, detection.normalizedRect.width * detection.normalizedRect.height);
        float confidence = detection.confidence >= 0f ? detection.confidence : 0.75f;
        return confidence * 0.65f + area * 4f;
    }

    IReadOnlyList<YoloDetectionResult> FilterDetectionsReadyForRobotStop(IReadOnlyList<YoloDetectionResult> detections)
    {
        robotStopDetectionScratch.Clear();
        if (detections == null) {
            return robotStopDetectionScratch;
        }

        for (int i = 0; i < detections.Count; i++) {
            YoloDetectionResult detection = detections[i];
            if (IsDetectionReadyForRobotStop(detection)) {
                robotStopDetectionScratch.Add(detection);
            }
        }

        return robotStopDetectionScratch;
    }

    bool IsDetectionReadyForRobotStop(YoloDetectionResult detection)
    {
        Rect rect = detection.normalizedRect;
        float normalizedArea = Mathf.Max(0f, rect.width) * Mathf.Max(0f, rect.height);
        if (normalizedArea < groundTruthDetectionMinNormalizedArea) {
            return false;
        }

        float margin = Mathf.Clamp01(groundTruthDetectionViewMargin);
        if (rect.xMin < margin || rect.xMax > 1f - margin || rect.yMin < margin || rect.yMax > 1f - margin) {
            return false;
        }

        if (detection.hasWorldPosition && groundTruthDetectionMaxDistance > 0f) {
            Camera robotCamera = ResolveRobotViewCamera();
            if (robotCamera != null && Vector3.Distance(robotCamera.transform.position, detection.worldPosition) > groundTruthDetectionMaxDistance) {
                return false;
            }
        }

        return true;
    }

    bool IsGroundTruthDetectionReadyForRobotStop(RobotViewLiquidDetection detection, Rect normalizedRect, float normalizedArea)
    {
        if (detection == null) {
            return false;
        }

        if (normalizedArea < groundTruthDetectionMinNormalizedArea) {
            return false;
        }

        float margin = Mathf.Clamp01(groundTruthDetectionViewMargin);
        if (normalizedRect.xMin < margin || normalizedRect.xMax > 1f - margin
            || normalizedRect.yMin < margin || normalizedRect.yMax > 1f - margin) {
            return false;
        }

        Camera robotCamera = ResolveRobotViewCamera();
        if (robotCamera != null && groundTruthDetectionMaxDistance > 0f) {
            float distance = Vector3.Distance(robotCamera.transform.position, detection.worldPosition);
            if (distance > groundTruthDetectionMaxDistance) {
                return false;
            }
        }

        return true;
    }

    bool HasReadyModelDetection()
    {
        if (latestPredictionResults != null) {
            for (int i = 0; i < latestPredictionResults.Count; i++) {
                if (IsDetectionReadyForRobotStop(latestPredictionResults[i])) {
                    return true;
                }
            }
        }

        if (latestSegmentationResult != null && latestSegmentationResult.HasLiquid) {
            IReadOnlyList<YoloDetectionResult> segmentationDetections = ConvertSegmentationResultToDetections(latestSegmentationResult);
            for (int i = 0; i < segmentationDetections.Count; i++) {
                if (IsDetectionReadyForRobotStop(segmentationDetections[i])) {
                    return true;
                }
            }
        }

        return false;
    }

    IReadOnlyList<YoloDetectionResult> ConvertSegmentationResultToDetections(RobotViewSegmentationResult result)
    {
        segmentationDetectionScratch.Clear();
        if (result == null || !result.HasLiquid) {
            return segmentationDetectionScratch;
        }

        Rect normalizedRect = result.normalizedBounds;
        segmentationDetectionScratch.Add(new YoloDetectionResult {
            label = "Liquid",
            classIndex = 0,
            confidence = result.confidence,
            normalizedRect = normalizedRect,
            pixelRect = new Rect(
                normalizedRect.x * result.width,
                normalizedRect.y * result.height,
                normalizedRect.width * result.width,
                normalizedRect.height * result.height
            )
        });

        return segmentationDetectionScratch;
    }

    RobotViewExperimentConditionRecord BuildExperimentConditionRecord(RenderTexture robotViewTexture)
    {
        RobotViewSegmentationSentisConfig segmentationConfig = robotViewSegmentationDetector != null
            ? robotViewSegmentationDetector.config
            : null;

        string outputMode = string.Empty;
        if (segmentationConfig != null) {
            outputMode = segmentationConfig.outputIsClassIndexMask
                ? "ClassIndexMask"
                : segmentationConfig.outputIsLogits ? "Logits" : "Probability";
        }

        return new RobotViewExperimentConditionRecord {
            capturedAtUtc = System.DateTime.UtcNow.ToString("o"),
            sceneName = SceneManager.GetActiveScene().name,
            modelType = segmentationConfig != null ? segmentationConfig.modelType.ToString() : "None",
            modelFileName = segmentationConfig != null && segmentationConfig.modelAsset != null ? segmentationConfig.modelAsset.name : string.Empty,
            backend = segmentationConfig != null ? segmentationConfig.backend.ToString() : string.Empty,
            inputResolution = ResolveSegmentationInputResolutionLabel(segmentationConfig),
            outputName = segmentationConfig != null ? segmentationConfig.outputName : string.Empty,
            outputMode = outputMode,
            lightingProfileName = lightingManager != null && lightingManager.activeProfile != null ? lightingManager.activeProfile.displayName : string.Empty,
            lightingTemperatureMode = lightingManager != null ? lightingManager.ActiveTemperatureLabel : string.Empty,
            lightingColorTemperatureKelvin = lightingManager != null ? lightingManager.AppliedColorTemperature : 0f,
            activeLiquidCount = CountTaggedLiquids(),
            robotViewWidth = robotViewTexture != null ? robotViewTexture.width : 0,
            robotViewHeight = robotViewTexture != null ? robotViewTexture.height : 0,
            datasetExportWidth = ResolveDatasetExportResolution().x,
            datasetExportHeight = ResolveDatasetExportResolution().y,
            segmentationPrimary = robotViewSegmentationDetector != null && robotViewSegmentationDetector.HasValidModel,
            yoloFallbackAvailable = robotViewYoloDetector != null && robotViewYoloDetector.HasValidModel
        };
    }

    int CountTaggedLiquids()
    {
        try {
            return GameObject.FindGameObjectsWithTag("Liquid").Length;
        }
        catch (UnityException) {
            return 0;
        }
    }

    string ResolveSegmentationInputResolutionLabel(RobotViewSegmentationSentisConfig segmentationConfig)
    {
        if (robotViewSegmentationDetector != null && robotViewSegmentationDetector.RuntimeInputResolution.x > 0) {
            return $"{robotViewSegmentationDetector.RuntimeInputResolution.x}x{robotViewSegmentationDetector.RuntimeInputResolution.y}";
        }

        return segmentationConfig != null
            ? $"{segmentationConfig.inputResolution.x}x{segmentationConfig.inputResolution.y}"
            : string.Empty;
    }

    Vector2Int ResolveDatasetExportResolution()
    {
        int width = Mathf.Max(1, datasetExportResolution.x);
        int height = Mathf.Max(1, datasetExportResolution.y);
        return new Vector2Int(width, height);
    }
}







