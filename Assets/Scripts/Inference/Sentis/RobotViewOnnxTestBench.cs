using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public class RobotViewOnnxTestBench : MonoBehaviour
{
    struct InputPreprocessVariant
    {
        public string label;
        public RobotViewSegmentationSentisConfig.InputChannelOrder channelOrder;
        public RobotViewSegmentationSentisConfig.InputValueMode valueMode;
        public float gamma;
        public float contrast;

        public InputPreprocessVariant(
            string label,
            RobotViewSegmentationSentisConfig.InputChannelOrder channelOrder,
            RobotViewSegmentationSentisConfig.InputValueMode valueMode,
            float gamma = 1f,
            float contrast = 1f)
        {
            this.label = label;
            this.channelOrder = channelOrder;
            this.valueMode = valueMode;
            this.gamma = gamma;
            this.contrast = contrast;
        }
    }

    struct OutputInterpretationVariant
    {
        public string label;
        public bool autoDetectLayout;
        public bool channelsFirst;
        public bool isLogits;
        public bool isClassIndexMask;
        public bool flipVertical;
        public int liquidClassIndex;

        public OutputInterpretationVariant(
            string label,
            bool autoDetectLayout,
            bool channelsFirst,
            bool isLogits,
            bool isClassIndexMask,
            bool flipVertical,
            int liquidClassIndex)
        {
            this.label = label;
            this.autoDetectLayout = autoDetectLayout;
            this.channelsFirst = channelsFirst;
            this.isLogits = isLogits;
            this.isClassIndexMask = isClassIndexMask;
            this.flipVertical = flipVertical;
            this.liquidClassIndex = liquidClassIndex;
        }

        public static OutputInterpretationVariant FromConfig(string label, RobotViewSegmentationSentisConfig config)
        {
            return new OutputInterpretationVariant(
                label,
                config.autoDetectOutputLayout,
                config.outputChannelsFirst,
                config.outputIsLogits,
                config.outputIsClassIndexMask,
                config.flipVerticalOutput,
                config.liquidClassIndex);
        }
    }

    struct RectMatchStats
    {
        public float expectedCoverage;
        public float candidatePrecision;
        public float iou;

        public float Score => iou;
    }

    [Header("Assets")]
    public RobotViewSegmentationSentisConfig segmentationConfig;
    public GameObject[] liquidPrefabs;
    public string[] liquidLabels = { "Water", "Milk", "Honey" };
    public Material[] liquidMaterials;
    public Material[] floorMaterials;
    public string[] floorLabels = { "Interior Tiles", "Laminate", "Wood Plank", "Default" };
    public bool includePlainFloorMaterials = true;
    [Tooltip("머티리얼 대신 오브젝트 자체를 바닥으로 사용. floorMaterials 뒤에 이어지는 인덱스.")]
    public GameObject[] floorGameObjects;
    public string[] floorGameObjectLabels;
    public Material[] wallMaterials;
    public string[] wallLabels = { "Wall", "Wall Alt", "Plain Blue" };
    public string sceneTitle = "Robot View ONNX Test Scene";
    public bool simpleUnitySceneMode;
    public bool lockToConfiguredModel;
    public bool showAdvancedOnnxControls = true;
    public bool usePlacedSceneLiquid = true;
    public GameObject placedLiquidRoot;
    public bool movePlacedLiquidWithDistance = true;
    public bool rebuildPlacedMetaballOnSpawn;
    public bool useRuntimeMetaballLiquid;
    public Material metaballLiquidMaterial;

    [Header("Train Dataset")]
    public string trainAssetFolder = "Assets/train";
    public string[] modelAssetFolders = { "Assets/MLModels/ONNX", "Assets/train" };
    public string[] trainMaskFolders = { "masks2", "masks" };
    public bool autoLoadTrainAssets = true;
    public ModelAsset[] trainModelAssets;
    public string[] trainModelLabels;
    public Texture2D[] trainImages;
    public Texture2D[] trainMasks;
    public string[] trainSampleLabels;

    [Header("Scene References")]
    public GameObject placedFloorObject;
    public GameObject placedBackWallObject;
    public Light placedDirectionalLight;
    public Camera placedMainCamera;
    public Camera placedRobotCamera;

    [Header("Robot View")]
    public bool cameraOnlyView = true;
    public Vector2Int robotViewResolution = new Vector2Int(512, 512);
    public Vector2Int savedPngResolution = new Vector2Int(512, 512);
    [Range(1, 8)] public int robotViewAntiAliasing = 4;
    public Vector3 cameraPosition = new Vector3(0f, 0.12f, -1.15f);
    public Vector3 cameraEulerAngles = new Vector3(3f, 0f, 0f);
    public float fieldOfView = 68f;
    public float nearClipPlane = 0.01f;
    public float farClipPlane = 6f;
    public Color robotCameraBackgroundColor = new Color(0.78f, 0.78f, 0.76f, 1f);
    public bool generateMaskOverlay;

    [Header("Robot View Environment")]
    public bool fitBackWallToRobotView = true;
    public Vector3 backWallPosition = new Vector3(0f, 2f, 3.2f);
    public Vector3 backWallScale = new Vector3(7f, 4f, 0.08f);

    [Header("Test Values")]
    public float[] testDistances = { 0.35f, 0.55f, 0.85f, 1.15f, 1.55f, 2.1f };
    public float liquidYOffset = 0.004f;
    public float liquidXOffset = 0f;
    public float liquidScaleMultiplier = 0.35f;
    [Range(0.01f, 0.25f)] public float liquidThicknessMultiplier = 0.055f;
    public Vector2 liquidThicknessRange = new Vector2(0.025f, 0.16f);
    public float liquidThicknessStep = 0.015f;
    public int metaballSourceCount = 14;
    public float metaballSourceRadius = 0.048f;
    public Vector2 metaballFootprint = new Vector2(0.68f, 0.36f);
    public int metaballGridResolutionXZ = 96;
    public int metaballGridResolutionY = 40;
    public int metaballSurfaceSubdivision = 2;
    public int defaultLiquidIndex;
    public int defaultDistanceIndex = 2;
    public int defaultFloorIndex = 1;
    public int defaultWallIndex;
    public int defaultLightIndex = 1;

    [Header("Lighting")]
    public float[] lightIntensities = { 0.35f, 1.3f, 2.6f };
    public float[] ambientIntensities = { 0.08f, 0.42f, 0.95f };
    public string[] lightLabels = { "Dark", "Normal", "Bright" };

    [Header("ONNX Input Debug")]
    public bool runAfterInputVariantChange = true;
    public bool collectInputStatsOnInference = true;
    public bool logInputStatsOnInference = true;
    [Range(0.01f, 0.25f)] public float probabilityThresholdStep = 0.05f;

    RenderTexture robotViewTexture;
    Camera robotCamera;
    RobotDownCameraController robotDownCamera;
    RobotViewSegmentationSentisDetector detector;
    RobotViewSegmentationSentisConfig runtimeConfig;
    GameObject floorObject;
    GameObject backWallObject;
    GameObject currentLiquid;
    Light directionalLight;

    RawImage robotViewImage;
    RawImage maskOverlayImage;
    RawImage groundTruthMaskOverlayImage;
    RectTransform viewDebugOverlay;
    RectTransform expectedLiquidBox;
    RectTransform acceptedBox;
    RectTransform roiBoundaryLine;
    Text roiBoundaryLabel;
    Text statusText;
    Text resultText;
    Text sweepText;
    Text hintText;

    int liquidIndex;
    int distanceIndex;
    int floorIndex;
    int wallIndex;
    int lightIndex;
    float nextUiRefreshTime;
    bool showRawMaskOverlay = true;
    bool showGroundTruthMaskOverlay;
    bool showExpectedLiquidBox = true;
    readonly LiquidMeshGroundTruthRenderer groundTruthMaskRenderer = new LiquidMeshGroundTruthRenderer();
    bool useTrainImageMode;
    bool trainImageFrameDirty;
    int inputPreprocessVariantIndex;
    int trainImageIndex;
    int trainModelIndex;
    Texture2D trainGroundTruthMaskTexture;
    readonly Dictionary<Texture2D, Rect> trainMaskBoundsCache = new Dictionary<Texture2D, Rect>();
    Material[] runtimeLiquidMaterials;
    Material[] runtimePlainFloorMaterials;
    Material[] runtimeWallMaterials;
    Coroutine preprocessSweepRoutine;
    Coroutine outputSweepRoutine;
    string preprocessSweepSummary = "Input sweep: not run";
    string outputSweepSummary = "Output sweep: not run";
    string trainAssetLoadSummary = "Train assets: not scanned";
    bool hasOutputSweepOriginal;
    bool previousOutputSweepContinuous;
    bool previousOutputSweepInferenceEnabled;
    OutputInterpretationVariant outputSweepOriginal;

    void Start()
    {
        if (simpleUnitySceneMode) {
            autoLoadTrainAssets = false;
            useTrainImageMode = false;
            trainImageFrameDirty = false;
        }

        AutoPopulateMaterialDefaults();
        AutoLoadTrainAssets();
        liquidIndex = Mathf.Clamp(defaultLiquidIndex, 0, Mathf.Max(0, ResolveLiquidVariantCount() - 1));
        distanceIndex = Mathf.Clamp(defaultDistanceIndex, 0, Mathf.Max(0, (testDistances != null ? testDistances.Length : 0) - 1));
        floorIndex = Mathf.Clamp(defaultFloorIndex, 0, Mathf.Max(0, ResolveFloorVariantCount() - 1));
        wallIndex = Mathf.Clamp(defaultWallIndex, 0, Mathf.Max(0, ResolveWallVariantCount() - 1));
        lightIndex = Mathf.Clamp(defaultLightIndex, 0, Mathf.Max(0, (lightIntensities != null ? lightIntensities.Length : 0) - 1));

        BuildWorld();
        BuildRobotCameraAndDetector();
        BuildUi();
        ApplyFloor();
        ApplyWall();
        ApplyLighting();
        SpawnCurrentLiquid();
        InitializeDetector();
        RefreshUi(true);
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.R)) {
            RunOnnxOnce();
        }

        if (Input.GetKeyDown(KeyCode.C)) {
            ToggleContinuousOnnx();
        }

        if (Input.GetKeyDown(KeyCode.S)) {
            SaveRobotViewPng();
        }

        if (!simpleUnitySceneMode && Input.GetKeyDown(KeyCode.I)) {
            SaveOnnxInputPng();
        }

        if (Input.GetKeyDown(KeyCode.D)) {
            SaveOnnxDebugBundle();
        }

        if (Input.GetKeyDown(KeyCode.M)) {
            ToggleRawMaskOverlay();
        }

        if (Input.GetKeyDown(KeyCode.G)) {
            ToggleExpectedLiquidBox();
        }

        if (Input.GetKeyDown(KeyCode.H)) {
            ToggleGroundTruthMaskOverlay();
        }

        if (!simpleUnitySceneMode && Input.GetKeyDown(KeyCode.T)) {
            ToggleRoiPreprocessing();
        }

        if (!simpleUnitySceneMode && Input.GetKeyDown(KeyCode.V)) {
            ToggleOutputFlipY();
        }

        if (!simpleUnitySceneMode && Input.GetKeyDown(KeyCode.N)) {
            StepInputPreprocessVariant();
        }

        if (!simpleUnitySceneMode && Input.GetKeyDown(KeyCode.Y)) {
            ToggleTrainImageMode();
        }

        if (!simpleUnitySceneMode && Input.GetKeyDown(KeyCode.U)) {
            StepTrainImage();
        }

        if (!simpleUnitySceneMode && !lockToConfiguredModel && Input.GetKeyDown(KeyCode.B)) {
            StepTrainModel();
        }

        if (!simpleUnitySceneMode && Input.GetKeyDown(KeyCode.P)) {
            RunInputPreprocessSweep();
        }

        if (!simpleUnitySceneMode && Input.GetKeyDown(KeyCode.O)) {
            RunOutputInterpretationSweep();
        }

        if (Input.GetKeyDown(KeyCode.Alpha1)) SetLiquid(0);
        if (Input.GetKeyDown(KeyCode.Alpha2)) SetLiquid(1);
        if (Input.GetKeyDown(KeyCode.Alpha3)) SetLiquid(2);
        if (Input.GetKeyDown(KeyCode.Q)) StepDistance(-1);
        if (Input.GetKeyDown(KeyCode.E)) StepDistance(1);
        if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) StepLiquidThickness(-1);
        if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) StepLiquidThickness(1);
        if (Input.GetKeyDown(KeyCode.LeftBracket)) StepProbabilityThreshold(-1);
        if (Input.GetKeyDown(KeyCode.RightBracket)) StepProbabilityThreshold(1);
        if (Input.GetKeyDown(KeyCode.F)) StepFloor();
        if (Input.GetKeyDown(KeyCode.W)) StepWall();
        if (Input.GetKeyDown(KeyCode.L)) StepLight();

        if (Time.unscaledTime >= nextUiRefreshTime) {
            RefreshUi(false);
            nextUiRefreshTime = Time.unscaledTime + 0.1f;
        }
    }

    void OnDestroy()
    {
        if (preprocessSweepRoutine != null) {
            StopCoroutine(preprocessSweepRoutine);
            preprocessSweepRoutine = null;
        }

        CancelOutputInterpretationSweep(true);

        if (robotViewTexture != null) {
            robotViewTexture.Release();
            Destroy(robotViewTexture);
        }

        if (runtimeConfig != null) {
            Destroy(runtimeConfig);
        }

        if (trainGroundTruthMaskTexture != null) {
            Destroy(trainGroundTruthMaskTexture);
        }

        DestroyRuntimeMaterials(runtimeLiquidMaterials);
        DestroyRuntimeMaterials(runtimePlainFloorMaterials);
        DestroyRuntimeMaterials(runtimeWallMaterials);
        groundTruthMaskRenderer.Dispose();
    }

    void BuildWorld()
    {
        floorObject = placedFloorObject != null ? placedFloorObject : GameObject.CreatePrimitive(PrimitiveType.Plane);
        floorObject.name = "ONNX_Test_Floor";
        floorObject.SetActive(true);
        if (placedFloorObject == null) {
            floorObject.transform.position = Vector3.zero;
            floorObject.transform.localScale = new Vector3(0.7f, 1f, 0.7f);
        }

        backWallObject = placedBackWallObject != null ? placedBackWallObject : GameObject.CreatePrimitive(PrimitiveType.Cube);
        backWallObject.name = "ONNX_Test_BackWall";
        backWallObject.SetActive(true);
        if (fitBackWallToRobotView) {
            backWallObject.transform.position = backWallPosition;
            backWallObject.transform.localScale = backWallScale;
        }
        if (placedBackWallObject == null) {
            Renderer wallRenderer = backWallObject.GetComponent<Renderer>();
            if (wallRenderer != null) {
                wallRenderer.material = new Material(Shader.Find("Universal Render Pipeline/Lit")) {
                    color = new Color(0.28f, 0.25f, 0.22f, 1f)
                };
            }
        }

        if (placedDirectionalLight != null) {
            directionalLight = placedDirectionalLight;
            directionalLight.gameObject.SetActive(true);
        } else {
            GameObject lightObject = new GameObject("ONNX_Test_DirectionalLight");
            directionalLight = lightObject.AddComponent<Light>();
            directionalLight.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        }
        directionalLight.type = LightType.Directional;

        Camera mainCamera = placedMainCamera;
        if (mainCamera == null) {
            GameObject mainCameraObject = new GameObject("ONNX_Test_MainCamera");
            mainCamera = mainCameraObject.AddComponent<Camera>();
            mainCamera.transform.position = new Vector3(0f, 4.6f, -4.6f);
            mainCamera.transform.rotation = Quaternion.Euler(56f, 0f, 0f);
        }
        mainCamera.gameObject.SetActive(true);
        mainCamera.clearFlags = CameraClearFlags.SolidColor;
        mainCamera.backgroundColor = new Color(0.85f, 0.86f, 0.86f, 1f);
    }

    void BuildRobotCameraAndDetector()
    {
        int viewWidth = Mathf.Max(32, robotViewResolution.x);
        int viewHeight = Mathf.Max(32, robotViewResolution.y);
        robotViewTexture = new RenderTexture(
            viewWidth,
            viewHeight,
            24,
            ResolveRobotViewRenderTextureFormat());
        robotViewTexture.name = $"RobotView_ONNX_Test_{viewWidth}x{viewHeight}";
        robotViewTexture.antiAliasing = ResolveRenderTextureAntiAliasing(robotViewAntiAliasing);
        robotViewTexture.filterMode = FilterMode.Bilinear;
        robotViewTexture.wrapMode = TextureWrapMode.Clamp;
        robotViewTexture.useMipMap = false;
        robotViewTexture.autoGenerateMips = false;
        robotViewTexture.Create();

        GameObject cameraObject;
        if (placedRobotCamera != null) {
            robotCamera = placedRobotCamera;
            cameraObject = robotCamera.gameObject;
            cameraObject.SetActive(true);
            cameraPosition = cameraObject.transform.position;
            cameraEulerAngles = cameraObject.transform.eulerAngles;
        } else {
            cameraObject = new GameObject("ONNX_Test_RobotCamera");
            cameraObject.transform.position = cameraPosition;
            cameraObject.transform.eulerAngles = cameraEulerAngles;
            robotCamera = cameraObject.AddComponent<Camera>();
        }

        robotCamera.targetTexture = robotViewTexture;
        robotCamera.fieldOfView = fieldOfView;
        robotCamera.nearClipPlane = nearClipPlane;
        robotCamera.farClipPlane = farClipPlane;
        robotCamera.clearFlags = CameraClearFlags.SolidColor;
        robotCamera.backgroundColor = robotCameraBackgroundColor;
        robotCamera.allowHDR = true;
        robotCamera.allowMSAA = robotViewTexture.antiAliasing > 1;
        robotCamera.forceIntoRenderTexture = true;

        var urpCamData = cameraObject.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        if (urpCamData == null)
            urpCamData = cameraObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urpCamData.renderPostProcessing = true;
        urpCamData.volumeLayerMask = -1;

        robotDownCamera = cameraObject.GetComponent<RobotDownCameraController>();
        if (robotDownCamera == null) {
            robotDownCamera = cameraObject.AddComponent<RobotDownCameraController>();
        }
        robotDownCamera.targetTexture = robotViewTexture;
        robotDownCamera.alignEveryFrame = false;
        robotDownCamera.driveTransformFromPoseFields = false;
        robotDownCamera.useCenteredDebugPose = false;
        robotDownCamera.fieldOfView = fieldOfView;
        robotDownCamera.nearClipPlane = nearClipPlane;
        robotDownCamera.farClipPlane = farClipPlane;
        robotDownCamera.backgroundColor = robotCameraBackgroundColor;
        robotDownCamera.ApplySettings();

        detector = cameraObject.GetComponent<RobotViewSegmentationSentisDetector>();
        if (detector == null) {
            detector = cameraObject.AddComponent<RobotViewSegmentationSentisDetector>();
        }
        detector.robotDownCamera = robotDownCamera;
        detector.runOnStart = false;
        detector.runContinuously = false;
        detector.inferenceInterval = 0.5f;
        detector.fallbackToCpuWhenGpuComputeFails = true;
        detector.collectInputDebugStats = collectInputStatsOnInference;
        detector.logInputDebugStats = logInputStatsOnInference;
    }

    static int ResolveRenderTextureAntiAliasing(int requested)
    {
        if (requested >= 8) {
            return 8;
        }

        if (requested >= 4) {
            return 4;
        }

        if (requested >= 2) {
            return 2;
        }

        return 1;
    }

    static RenderTextureFormat ResolveRobotViewRenderTextureFormat()
    {
        // Keep detector input in SDR RGB so saved PNGs and model input stay visually aligned.
        return RenderTextureFormat.ARGB32;
    }


    void InitializeDetector()
    {
        if (segmentationConfig == null || detector == null) {
            return;
        }

        runtimeConfig = Instantiate(segmentationConfig);
        runtimeConfig.generateSourceResolutionMaskTexture = generateMaskOverlay;
        runtimeConfig.computeGroundTruthMetrics = false;
        ModelAsset selectedModel = lockToConfiguredModel ? null : ResolveSelectedTrainModelAsset();
        if (selectedModel != null) {
            runtimeConfig.modelAsset = selectedModel;
        }
        detector.config = runtimeConfig;
        detector.SegmentationUpdated += _ => RefreshUi(true);
        detector.Initialize();
        detector.SetInferenceEnabled(true);
        RefreshRoiOverlay();
    }

    void BuildUi()
    {
        EnsureEventSystem();

        if (cameraOnlyView) {
            BuildCameraOnlyUi();
            return;
        }

        GameObject canvasObject = new GameObject("ONNX_Test_Canvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasObject.AddComponent<GraphicRaycaster>();
        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1400f, 900f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform root = canvasObject.GetComponent<RectTransform>();

        Image bg = CreatePanel(root, "Background", new Color(0.965f, 0.962f, 0.945f, 1f));
        Stretch(bg.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        Text title = CreateText(root, "Title", string.IsNullOrWhiteSpace(sceneTitle) ? "Robot View ONNX Test Scene" : sceneTitle, 22, FontStyle.Bold, TextAnchor.MiddleLeft);
        Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(26f, -64f), new Vector2(-26f, -18f));

        RectTransform viewPanel = CreatePanel(root, "RobotViewPanel", Color.white).rectTransform;
        Anchor(viewPanel, new Vector2(0f, 0f), new Vector2(0.72f, 1f), new Vector2(26f, 92f), new Vector2(-14f, -86f));

        robotViewImage = CreateRawImage(viewPanel, "RobotViewImage", robotViewTexture, Color.white);
        Stretch(robotViewImage.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));

        maskOverlayImage = CreateRawImage(viewPanel, "RawMaskOverlay", null, Color.white);
        Stretch(maskOverlayImage.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));
        maskOverlayImage.raycastTarget = false;
        maskOverlayImage.enabled = false;

        groundTruthMaskOverlayImage = CreateRawImage(viewPanel, "GroundTruthMaskOverlay", null, new Color(0.62f, 0.08f, 0.98f, 0.55f));
        Stretch(groundTruthMaskOverlayImage.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));
        groundTruthMaskOverlayImage.raycastTarget = false;
        groundTruthMaskOverlayImage.enabled = false;

        viewDebugOverlay = new GameObject("RobotViewDebugOverlay").AddComponent<RectTransform>();
        viewDebugOverlay.SetParent(viewPanel, false);
        Stretch(viewDebugOverlay, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));

        roiBoundaryLine = CreatePanel(viewDebugOverlay, "RoiBoundaryLine", new Color(1f, 0.78f, 0.05f, 0.95f)).rectTransform;
        roiBoundaryLine.gameObject.SetActive(false);

        roiBoundaryLabel = CreateText(viewDebugOverlay, "RoiBoundaryLabel", string.Empty, 12, FontStyle.Bold, TextAnchor.MiddleLeft);
        roiBoundaryLabel.color = new Color(1f, 0.74f, 0.02f, 1f);
        roiBoundaryLabel.raycastTarget = false;
        roiBoundaryLabel.gameObject.SetActive(false);

        expectedLiquidBox = new GameObject("ExpectedLiquidBBox").AddComponent<RectTransform>();
        expectedLiquidBox.SetParent(viewDebugOverlay, false);
        expectedLiquidBox.gameObject.SetActive(false);
        CreateBorder(expectedLiquidBox, new Color(1f, 0.12f, 0.78f, 1f), 2f);

        acceptedBox = new GameObject("AcceptedBBox").AddComponent<RectTransform>();
        acceptedBox.SetParent(viewDebugOverlay, false);
        acceptedBox.gameObject.SetActive(false);
        CreateBorder(acceptedBox, new Color(0.05f, 0.95f, 1f, 1f), 3f);

        RectTransform side = CreatePanel(root, "ControlPanel", Color.white).rectTransform;
        Anchor(side, new Vector2(0.72f, 0f), Vector2.one, new Vector2(12f, 92f), new Vector2(-26f, -86f));

        statusText = CreateText(side, "Status", string.Empty, 14, FontStyle.Bold, TextAnchor.UpperLeft);
        Anchor(statusText.rectTransform, new Vector2(0f, 0.66f), Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));

        resultText = CreateText(side, "Result", string.Empty, 14, FontStyle.Normal, TextAnchor.UpperLeft);
        Anchor(resultText.rectTransform, new Vector2(0f, 0.48f), new Vector2(1f, 0.66f), new Vector2(18f, 8f), new Vector2(-18f, -8f));

        sweepText = CreateText(side, "SweepSummary", string.Empty, 13, FontStyle.Normal, TextAnchor.UpperLeft);
        sweepText.color = new Color(0.08f, 0.08f, 0.08f, 1f);
        if (simpleUnitySceneMode || !showAdvancedOnnxControls) {
            sweepText.gameObject.SetActive(false);
        } else {
            Anchor(sweepText.rectTransform, new Vector2(0f, 0.32f), new Vector2(1f, 0.48f), new Vector2(18f, 8f), new Vector2(-18f, -8f));
        }

        RectTransform controls = new GameObject("Controls").AddComponent<RectTransform>();
        controls.SetParent(side, false);
        Anchor(controls, Vector2.zero, simpleUnitySceneMode || !showAdvancedOnnxControls ? new Vector2(1f, 0.48f) : new Vector2(1f, 0.32f), new Vector2(18f, 18f), new Vector2(-18f, -8f));

        if (simpleUnitySceneMode || !showAdvancedOnnxControls) {
            BuildSimpleControls(controls);
        } else {
            BuildAdvancedControls(controls);
        }

        string hint = simpleUnitySceneMode || !showAdvancedOnnxControls
            ? "Keys: R run, C continuous, D save debug bundle, M mask overlay, H ground truth mask, G expected box, 1/2/3 locked, arrows move liquid, </> size, / reset, Q/E distance, -/= thickness, [/] threshold, F floor, W wall, L light, S save robot view PNG"
            : "Keys: Y train image mode, U next train image, B model, R run once, C continuous, P input sweep, O output sweep, N next preprocess, D save debug bundle, M raw mask on/off, H ground truth mask, G expected box, T ROI on/off, V flip output Y, I save ONNX input 512 PNG, 1/2/3 locked, arrows move liquid, </> size, / reset, Q/E distance, -/= thickness, [/] threshold, F floor, W wall, L light, S save robot view PNG";
        hintText = CreateText(root, "Hints", hint, 14, FontStyle.Normal, TextAnchor.MiddleLeft);
        Anchor(hintText.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(26f, 18f), new Vector2(-26f, 64f));
        RefreshRoiOverlay();
    }

    void BuildAdvancedControls(RectTransform controls)
    {
        CreateButton(controls, "Input Sweep (P)", new Vector2(0f, 185f), new Vector2(106f, 30f), RunInputPreprocessSweep);
        CreateButton(controls, "Output Sweep (O)", new Vector2(114f, 185f), new Vector2(118f, 30f), RunOutputInterpretationSweep);
        CreateButton(controls, "Prep (N)", new Vector2(240f, 185f), new Vector2(76f, 30f), StepInputPreprocessVariant);
        CreateButton(controls, "Mode (Y)", new Vector2(0f, 148f), new Vector2(106f, 30f), ToggleTrainImageMode);
        CreateButton(controls, "Next Img (U)", new Vector2(114f, 148f), new Vector2(106f, 30f), StepTrainImage);
        CreateButton(controls, "Model (B)", new Vector2(228f, 148f), new Vector2(106f, 30f), StepTrainModel);
        CreateButton(controls, "Run ONNX (R)", new Vector2(0f, 111f), new Vector2(106f, 30f), RunOnnxOnce);
        CreateButton(controls, "Continuous (C)", new Vector2(114f, 111f), new Vector2(118f, 30f), ToggleContinuousOnnx);
        CreateButton(controls, "Save PNG (S)", new Vector2(240f, 111f), new Vector2(92f, 30f), SaveRobotViewPng);
        CreateButton(controls, "Water (1)", new Vector2(0f, 74f), new Vector2(106f, 30f), () => SetLiquid(0));
        CreateButton(controls, "Milk (2)", new Vector2(114f, 74f), new Vector2(106f, 30f), () => SetLiquid(1));
        CreateButton(controls, "Honey (3)", new Vector2(228f, 74f), new Vector2(106f, 30f), () => SetLiquid(2));
        CreateButton(controls, "Near (Q)", new Vector2(0f, 37f), new Vector2(106f, 30f), () => StepDistance(-1));
        CreateButton(controls, "Far (E)", new Vector2(114f, 37f), new Vector2(106f, 30f), () => StepDistance(1));
        CreateButton(controls, "Floor (F)", new Vector2(228f, 37f), new Vector2(106f, 30f), StepFloor);
        CreateButton(controls, "Light (L)", new Vector2(0f, 0f), new Vector2(106f, 30f), StepLight);
        CreateButton(controls, "Wall (W)", new Vector2(114f, 0f), new Vector2(106f, 30f), StepWall);
        CreateButton(controls, "ROI (T)", new Vector2(228f, 0f), new Vector2(106f, 30f), ToggleRoiPreprocessing);
    }

    void BuildSimpleControls(RectTransform controls)
    {
        CreateButton(controls, "Run ONNX (R)", new Vector2(0f, 222f), new Vector2(106f, 30f), RunOnnxOnce);
        CreateButton(controls, "Continuous (C)", new Vector2(114f, 222f), new Vector2(118f, 30f), ToggleContinuousOnnx);
        CreateButton(controls, "Debug (D)", new Vector2(240f, 222f), new Vector2(92f, 30f), SaveOnnxDebugBundle);
        CreateButton(controls, "Water (1)", new Vector2(0f, 178f), new Vector2(106f, 30f), () => SetLiquid(0));
        CreateButton(controls, "Milk (2)", new Vector2(114f, 178f), new Vector2(106f, 30f), () => SetLiquid(1));
        CreateButton(controls, "Honey (3)", new Vector2(228f, 178f), new Vector2(106f, 30f), () => SetLiquid(2));
        CreateButton(controls, "Near (Q)", new Vector2(0f, 134f), new Vector2(106f, 30f), () => StepDistance(-1));
        CreateButton(controls, "Far (E)", new Vector2(114f, 134f), new Vector2(106f, 30f), () => StepDistance(1));
        CreateButton(controls, "Thin (-)", new Vector2(228f, 134f), new Vector2(106f, 30f), () => StepLiquidThickness(-1));
        CreateButton(controls, "Thick (=)", new Vector2(0f, 90f), new Vector2(106f, 30f), () => StepLiquidThickness(1));
        CreateButton(controls, "Floor (F)", new Vector2(114f, 90f), new Vector2(106f, 30f), StepFloor);
        CreateButton(controls, "Wall (W)", new Vector2(228f, 90f), new Vector2(106f, 30f), StepWall);
        CreateButton(controls, "Light (L)", new Vector2(0f, 46f), new Vector2(106f, 30f), StepLight);
        CreateButton(controls, "Mask (M)", new Vector2(114f, 46f), new Vector2(106f, 30f), ToggleRawMaskOverlay);
        CreateButton(controls, "Box (G)", new Vector2(228f, 46f), new Vector2(106f, 30f), ToggleExpectedLiquidBox);
        CreateButton(controls, "Save PNG (S)", new Vector2(0f, 2f), new Vector2(106f, 30f), SaveRobotViewPng);
        CreateButton(controls, "Thr - ([)", new Vector2(114f, 2f), new Vector2(106f, 30f), () => StepProbabilityThreshold(-1));
        CreateButton(controls, "Thr + (])", new Vector2(228f, 2f), new Vector2(106f, 30f), () => StepProbabilityThreshold(1));
    }

    void BuildCameraOnlyUi()
    {
        GameObject canvasObject = new GameObject("ONNX_Test_CameraOnly_Canvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(512f, 512f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform root = canvasObject.GetComponent<RectTransform>();

        Image bg = CreatePanel(root, "Background", Color.black);
        Stretch(bg.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        bg.raycastTarget = false;

        RectTransform viewFrame = new GameObject("RobotViewFrame").AddComponent<RectTransform>();
        viewFrame.SetParent(root, false);
        Stretch(viewFrame, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        AspectRatioFitter aspectFitter = viewFrame.gameObject.AddComponent<AspectRatioFitter>();
        aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspectFitter.aspectRatio = robotViewTexture != null
            ? robotViewTexture.width / Mathf.Max(1f, robotViewTexture.height)
            : 1f;

        robotViewImage = CreateRawImage(viewFrame, "RobotViewImage", robotViewTexture, Color.white);
        Stretch(robotViewImage.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        robotViewImage.raycastTarget = false;
    }

    void SetLiquid(int index)
    {
        if (usePlacedSceneLiquid && placedLiquidRoot != null) {
            int placedVariantCount = ResolveLiquidVariantCount();
            if (placedVariantCount > 0) {
                liquidIndex = Mathf.Clamp(index, 0, placedVariantCount - 1);
                ApplySelectedLiquidMaterial(placedLiquidRoot);
            }
            RefreshUi(true);
            return;
        }

        int variantCount = ResolveLiquidVariantCount();
        if (variantCount == 0) {
            return;
        }

        CancelActiveSweepsForSceneChange();
        liquidIndex = Mathf.Clamp(index, 0, variantCount - 1);
        SpawnCurrentLiquid();
        RefreshUi(true);
    }

    void StepDistance(int direction)
    {
        if (testDistances == null || testDistances.Length == 0) {
            return;
        }

        CancelActiveSweepsForSceneChange();
        distanceIndex = Mathf.Clamp(distanceIndex + direction, 0, testDistances.Length - 1);
        SpawnCurrentLiquid();
        RefreshUi(true);
    }

    void StepLiquidThickness(int direction)
    {
        CancelActiveSweepsForSceneChange();
        float min = Mathf.Min(liquidThicknessRange.x, liquidThicknessRange.y);
        float max = Mathf.Max(liquidThicknessRange.x, liquidThicknessRange.y);
        if (max <= 0f) {
            min = 0.01f;
            max = 0.25f;
        }

        liquidThicknessMultiplier = Mathf.Clamp(
            liquidThicknessMultiplier + direction * Mathf.Max(0.001f, liquidThicknessStep),
            Mathf.Max(0.001f, min),
            Mathf.Max(0.001f, max));
        ApplyCurrentLiquidTransform();
        RefreshUi(true);
    }

    void StepProbabilityThreshold(int direction)
    {
        RobotViewSegmentationSentisConfig targetConfig = runtimeConfig != null ? runtimeConfig : segmentationConfig;
        if (targetConfig == null) {
            return;
        }

        targetConfig.probabilityThreshold = Mathf.Clamp01(
            targetConfig.probabilityThreshold + direction * Mathf.Max(0.001f, probabilityThresholdStep));
        RefreshUi(true);
        if (detector != null && detector.IsInferenceEnabled && !detector.IsExecutingInference) {
            detector.RunInference();
        }
    }

    void StepFloor()
    {
        int variantCount = ResolveFloorVariantCount();
        if (variantCount == 0) {
            return;
        }

        CancelActiveSweepsForSceneChange();
        floorIndex = (floorIndex + 1) % variantCount;
        ApplyFloor();
        RefreshUi(true);
    }

    void StepWall()
    {
        int variantCount = ResolveWallVariantCount();
        if (variantCount == 0) {
            return;
        }

        CancelActiveSweepsForSceneChange();
        wallIndex = (wallIndex + 1) % variantCount;
        ApplyWall();
        RefreshUi(true);
    }

    void StepLight()
    {
        if (lightIntensities == null || lightIntensities.Length == 0) {
            return;
        }

        CancelActiveSweepsForSceneChange();
        lightIndex = (lightIndex + 1) % lightIntensities.Length;
        ApplyLighting();
        RefreshUi(true);
    }

    void CancelActiveSweepsForSceneChange()
    {
        if (preprocessSweepRoutine != null) {
            StopCoroutine(preprocessSweepRoutine);
            preprocessSweepRoutine = null;
            preprocessSweepSummary = "Input sweep: canceled by scene change";
        }

        CancelOutputInterpretationSweep(true);
    }

    void SpawnCurrentLiquid()
    {
        ClearCurrentLiquid();

        Vector3 position = ResolveLiquidPosition();

        if (usePlacedSceneLiquid && placedLiquidRoot != null) {
            currentLiquid = placedLiquidRoot;
            currentLiquid.SetActive(true);
            ApplyCurrentLiquidTransform();
            currentLiquid.tag = "Liquid";
            PreparePlacedLiquid(currentLiquid);
            ApplyLiquidLightingProperties();
            return;
        }

        if (useRuntimeMetaballLiquid) {
            currentLiquid = CreateRuntimeMetaballLiquid(position);
            currentLiquid.name = $"ONNX_Test_{ResolveLiquidLabel()}_Metaball";
            currentLiquid.tag = "Liquid";
            ApplyLiquidLightingProperties();
            return;
        }

        if (liquidPrefabs == null || liquidPrefabs.Length == 0 || liquidPrefabs[liquidIndex] == null) {
            return;
        }

        currentLiquid = Instantiate(liquidPrefabs[liquidIndex], position, Quaternion.identity);
        currentLiquid.name = $"ONNX_Test_{ResolveLiquidLabel()}";
        currentLiquid.tag = "Liquid";
        Vector3 baseScale = currentLiquid.transform.localScale;
        currentLiquid.transform.localScale = new Vector3(
            baseScale.x * Mathf.Max(0.01f, liquidScaleMultiplier),
            baseScale.y * Mathf.Max(0.001f, liquidThicknessMultiplier),
            baseScale.z * Mathf.Max(0.01f, liquidScaleMultiplier));
        ApplyLiquidLightingProperties();
    }

    Vector3 ResolveLiquidPosition()
    {
        float d = batchDistanceOverride > 0f ? batchDistanceOverride
            : (testDistances != null && testDistances.Length > 0 ? testDistances[distanceIndex] : 1.15f);
        return new Vector3(liquidXOffset, liquidYOffset, cameraPosition.z + d);
    }

    // ── Batch Capture API ──────────────────────────────────────────────────
    float batchDistanceOverride = -1f;

    public RenderTexture GetCaptureTexture() => robotViewTexture;

    public void BatchSetFloor(int index)
    {
        floorIndex = Mathf.Clamp(index, 0, ResolveFloorVariantCount() - 1);
        ApplyFloor();
    }

    /// <summary>배치 캡처 시 조명 밝기 인덱스 동기화 (0=Dark, 1=Normal, 2=Bright)</summary>
    public void BatchSetLightIndex(int brightnessIndex)
    {
        lightIndex = Mathf.Clamp(brightnessIndex, 0, (lightIntensities != null ? lightIntensities.Length : 1) - 1);
    }

    public void BatchSpawnLiquid(int matIndex, float scale, float thickness, float distance, float xOff)
    {
        liquidIndex             = Mathf.Clamp(matIndex, 0, ResolveLiquidVariantCount() - 1);
        liquidScaleMultiplier   = Mathf.Max(0.01f, scale);
        liquidThicknessMultiplier = Mathf.Max(0.005f, thickness);
        liquidXOffset           = xOff;
        batchDistanceOverride   = Mathf.Max(0.1f, distance);
        SpawnCurrentLiquid();
        ApplyLiquidLightingProperties();
    }

    public void BatchResetDistance() => batchDistanceOverride = -1f;

    Vector3 ResolvePlacedLiquidScale()
    {
        return new Vector3(
            Mathf.Max(0.01f, liquidScaleMultiplier),
            Mathf.Max(0.001f, liquidThicknessMultiplier),
            Mathf.Max(0.01f, liquidScaleMultiplier));
    }

    void ApplyCurrentLiquidTransform()
    {
        if (currentLiquid == null) {
            return;
        }

        if (movePlacedLiquidWithDistance || currentLiquid != placedLiquidRoot) {
            currentLiquid.transform.position = ResolveLiquidPosition();
        }

        if (currentLiquid != placedLiquidRoot || useRuntimeMetaballLiquid || movePlacedLiquidWithDistance) {
            currentLiquid.transform.localScale = ResolvePlacedLiquidScale();
        }
    }

    void ClearCurrentLiquid()
    {
        if (currentLiquid == null) {
            return;
        }

        if (currentLiquid == placedLiquidRoot) {
            currentLiquid = null;
            return;
        } else {
            Destroy(currentLiquid);
        }

        currentLiquid = null;
    }

    void PreparePlacedLiquid(GameObject liquid)
    {
        if (liquid == null) {
            return;
        }

        Material selectedMaterial = ResolveSelectedLiquidMaterial();
        MeshRenderer[] renderers = liquid.GetComponentsInChildren<MeshRenderer>(true);
        foreach (MeshRenderer meshRenderer in renderers) {
            if (selectedMaterial != null) {
                meshRenderer.sharedMaterial = selectedMaterial;
            }

            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        MCBlob[] blobs = liquid.GetComponentsInChildren<MCBlob>(true);
        foreach (MCBlob blob in blobs) {
            if (rebuildPlacedMetaballOnSpawn || NeedsMetaballMesh(blob)) {
                blob.RefreshBlobSources();
            }

            blob.FreezeMesh();
        }
    }

    static bool NeedsMetaballMesh(MCBlob blob)
    {
        if (blob == null) {
            return false;
        }

        MeshFilter meshFilter = blob.GetComponent<MeshFilter>();
        Mesh mesh = meshFilter != null ? meshFilter.sharedMesh : null;
        return mesh == null || mesh.vertexCount == 0;
    }

    GameObject CreateRuntimeMetaballLiquid(Vector3 position)
    {
        GameObject liquid = new GameObject("ONNX_Test_MetaballLiquid");
        liquid.transform.position = position;
        liquid.transform.rotation = Quaternion.identity;
        liquid.transform.localScale = ResolvePlacedLiquidScale();

        liquid.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = liquid.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = ResolveSelectedLiquidMaterial();
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        MCBlob blob = liquid.AddComponent<MCBlob>();
        int gridXZ = Mathf.Clamp(metaballGridResolutionXZ, 48, 128);
        int gridY = Mathf.Clamp(metaballGridResolutionY, 32, 96);
        blob.dimX = gridXZ;
        blob.dimY = gridY;
        blob.dimZ = gridXZ;
        blob.isoLevel = 3.69f;
        blob.SetDomainHalfExtent(0.5f);
        blob.SetMeshSmoothing(2, 0.18f);
        blob.SetSurfaceSubdivision(Mathf.Clamp(metaballSurfaceSubdivision, 0, 2), 3);
        blob.SetAutoUpdateMesh(false);

        CreateMetaballSources(liquid.transform);
        blob.RefreshBlobSources();
        blob.FreezeMesh();

        return liquid;
    }

    Material ResolveSelectedLiquidMaterial()
    {
        int variantCount = ResolveLiquidVariantCount();
        if (variantCount == 0) {
            return metaballLiquidMaterial;
        }

        int index = Mathf.Clamp(liquidIndex, 0, variantCount - 1);
        Material material = ResolveMaterialAt(liquidMaterials, index);
        if (material != null) {
            return material;
        }

        if (index == 0 && metaballLiquidMaterial != null) {
            return metaballLiquidMaterial;
        }

        return ResolveRuntimeLiquidMaterial(index);
    }

    Material ResolveRuntimeLiquidMaterial(int index)
    {
        int count = Mathf.Max(ResolveLiquidVariantCount(), 3);
        if (runtimeLiquidMaterials == null || runtimeLiquidMaterials.Length != count) {
            DestroyRuntimeMaterials(runtimeLiquidMaterials);
            runtimeLiquidMaterials = new Material[count];
        }

        index = Mathf.Clamp(index, 0, count - 1);
        if (runtimeLiquidMaterials[index] != null) {
            return runtimeLiquidMaterials[index];
        }

        Material baseMaterial = ResolveMaterialAt(liquidMaterials, 0);
        if (baseMaterial == null) {
            baseMaterial = metaballLiquidMaterial;
        }

        Material material = baseMaterial != null
            ? new Material(baseMaterial)
            : CreateFallbackMetaballMaterial();
        material.name = $"Runtime_{ResolveLiquidLabel()}_MetaballMaterial";
        material.hideFlags = HideFlags.DontSave;
        ConfigureLiquidVariantMaterial(material, index);
        runtimeLiquidMaterials[index] = material;
        return material;
    }

    Material CreateFallbackMetaballMaterial()
    {
        Shader shader = Shader.Find("MetaballLiquid/Cheap Water URP");
        if (shader == null) {
            shader = Shader.Find("Universal Render Pipeline/Lit");
        }

        Material fallback = new Material(shader) {
            name = "Runtime_Metaball_CheapWater_Fallback"
        };
        fallback.hideFlags = HideFlags.DontSave;
        fallback.SetColor("_WaterColor", new Color(0.18f, 0.34f, 0.38f, 1f));
        fallback.SetFloat("_TintStrength", 0.006f);
        fallback.SetFloat("_WaterDarkening", 0.58f);
        fallback.SetFloat("_FresnelMin", 0.022f);
        fallback.SetFloat("_FresnelMax", 0.24f);
        fallback.SetFloat("_ReflectionStr", 3.2f);
        fallback.SetFloat("_SpecularStrength", 7.2f);
        fallback.SetFloat("_GrazingHighlight", 2.2f);
        fallback.SetFloat("_CenterFade", 0.7f);
        fallback.SetFloat("_RimDarkStrength", 0.28f);
        return fallback;
    }

    void ConfigureLiquidVariantMaterial(Material material, int index)
    {
        if (material == null) {
            return;
        }

        switch (index) {
            case 1:
                SetMaterialColorIfPresent(material, "_WaterColor", new Color(1f, 0.985f, 0.9f, 1f));
                SetMaterialColorIfPresent(material, "_BaseColor", new Color(1f, 0.985f, 0.9f, 1f));
                SetMaterialFloatIfPresent(material, "_TintStrength", 0.8f);
                SetMaterialFloatIfPresent(material, "_WaterDarkening", 1f);
                SetMaterialFloatIfPresent(material, "_Smoothness", 0.72f);
                SetMaterialFloatIfPresent(material, "_SpecularStrength", 0.65f);
                SetMaterialFloatIfPresent(material, "_GrazingHighlight", 0.12f);
                SetMaterialFloatIfPresent(material, "_FresnelMin", 0.42f);
                SetMaterialFloatIfPresent(material, "_FresnelMax", 0.9f);
                SetMaterialFloatIfPresent(material, "_NormalNoiseStr", 0.004f);
                SetMaterialFloatIfPresent(material, "_MicroRippleStr", 0.002f);
                SetMaterialFloatIfPresent(material, "_RefractionStr", 0.002f);
                SetMaterialFloatIfPresent(material, "_ReflectionStr", 0.12f);
                SetMaterialFloatIfPresent(material, "_EdgeAlphaBoost", 0.32f);
                SetMaterialFloatIfPresent(material, "_DarkAlphaScale", 0.72f);
                SetMaterialFloatIfPresent(material, "_VisibilityBoost", 2f);
                SetMaterialFloatIfPresent(material, "_AlphaCompensation", 0.5f);
                SetMaterialFloatIfPresent(material, "_BackgroundContrast", 0.02f);
                SetMaterialFloatIfPresent(material, "_BrightSceneDarkening", 0f);
                SetMaterialFloatIfPresent(material, "_SilhouetteStrength", 0.04f);
                SetMaterialFloatIfPresent(material, "_CenterFade", 0.02f);
                SetMaterialFloatIfPresent(material, "_RimDarkStrength", 0.04f);
                break;
            case 2:
                SetMaterialColorIfPresent(material, "_WaterColor", new Color(1f, 0.66f, 0.18f, 1f));
                SetMaterialColorIfPresent(material, "_BaseColor", new Color(1f, 0.66f, 0.18f, 1f));
                SetMaterialFloatIfPresent(material, "_TintStrength", 0.62f);
                SetMaterialFloatIfPresent(material, "_WaterDarkening", 0.72f);
                SetMaterialFloatIfPresent(material, "_Smoothness", 0.82f);
                SetMaterialFloatIfPresent(material, "_SpecularStrength", 1.8f);
                SetMaterialFloatIfPresent(material, "_FresnelMin", 0.24f);
                SetMaterialFloatIfPresent(material, "_FresnelMax", 0.72f);
                SetMaterialFloatIfPresent(material, "_RefractionStr", 0.006f);
                SetMaterialFloatIfPresent(material, "_ReflectionStr", 0.35f);
                SetMaterialFloatIfPresent(material, "_EdgeAlphaBoost", 0.24f);
                SetMaterialFloatIfPresent(material, "_DarkAlphaScale", 0.45f);
                SetMaterialFloatIfPresent(material, "_VisibilityBoost", 1.55f);
                SetMaterialFloatIfPresent(material, "_AlphaCompensation", 0.25f);
                SetMaterialFloatIfPresent(material, "_CenterFade", 0.18f);
                SetMaterialFloatIfPresent(material, "_RimDarkStrength", 0.12f);
                break;
            default:
                break;
        }
    }

    void ApplySelectedLiquidMaterial(GameObject liquid)
    {
        if (liquid == null) {
            return;
        }

        Material selectedMaterial = ResolveSelectedLiquidMaterial();
        if (selectedMaterial == null) {
            return;
        }

        Renderer[] renderers = liquid.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers) {
            renderer.sharedMaterial = selectedMaterial;
        }
    }

    void CreateMetaballSources(Transform parent)
    {
        int count = Mathf.Clamp(metaballSourceCount, 3, 18);
        float radius = Mathf.Clamp(metaballSourceRadius, 0.025f, 0.13f);
        Vector2 footprint = new Vector2(
            Mathf.Max(0.1f, metaballFootprint.x),
            Mathf.Max(0.1f, metaballFootprint.y));

        for (int i = 0; i < count; i++) {
            GameObject sourceObject = new GameObject($"Metaball Source {i + 1:00}");
            sourceObject.transform.SetParent(parent, false);
            sourceObject.transform.localPosition = ResolveMetaballSourcePosition(i, count, footprint);
            sourceObject.transform.localRotation = Quaternion.identity;
            sourceObject.transform.localScale = Vector3.one;

            SphereCollider sphere = sourceObject.AddComponent<SphereCollider>();
            sphere.radius = radius * ResolveMetaballSourceRadiusMultiplier(i, count);
            sphere.enabled = false;
        }
    }

    Vector3 ResolveMetaballSourcePosition(int index, int count, Vector2 footprint)
    {
        float t = count <= 1 ? 0f : index / (count - 1f);
        float centered = t - 0.5f;
        float wave = Mathf.Sin(t * Mathf.PI * 1.65f + liquidIndex * 0.71f);
        float sideWave = Mathf.Sin(t * Mathf.PI * 4.1f + liquidIndex * 1.37f);

        float x = centered * footprint.x;
        float z = (wave * 0.16f + sideWave * 0.045f) * footprint.y;

        if (liquidIndex == 1) {
            x *= 0.72f;
            z += Mathf.Cos(t * Mathf.PI * 2f) * footprint.y * 0.08f;
        } else if (liquidIndex == 2) {
            x *= 0.92f;
            z += Mathf.Sin(t * Mathf.PI * 5.2f) * footprint.y * 0.10f;
        }

        return new Vector3(x, 0.036f, z);
    }

    float ResolveMetaballSourceRadiusMultiplier(int index, int count)
    {
        float t = count <= 1 ? 0f : index / (count - 1f);
        float endTaper = Mathf.SmoothStep(0.74f, 1f, Mathf.Sin(t * Mathf.PI));
        float wobble = Mathf.Sin((index + 1) * 2.31f + liquidIndex * 1.17f) * 0.11f;
        return Mathf.Clamp(0.84f + endTaper * 0.32f + wobble, 0.68f, 1.22f);
    }

    void ApplyFloor()
    {
        if (floorObject == null) return;

        int matCount = floorMaterials != null ? floorMaterials.Length : 0;
        int plainCount = includePlainFloorMaterials ? 3 : 0;
        bool isGameObjectFloor = floorGameObjects != null
            && floorIndex >= matCount + plainCount
            && (floorIndex - matCount - plainCount) < floorGameObjects.Length;

        // 모든 floorGameObjects 비활성화 후 해당 것만 활성화
        if (floorGameObjects != null)
            foreach (var go in floorGameObjects)
                if (go != null) go.SetActive(false);

        if (isGameObjectFloor) {
            int goIdx = floorIndex - matCount - plainCount;
            floorGameObjects[goIdx].SetActive(true);
            floorObject.SetActive(false); // 기본 평면 바닥 숨기기
            return;
        }

        floorObject.SetActive(true); // 기본 평면 바닥 보이기
        Material material = ResolveFloorMaterial();
        if (material == null) return;

        Renderer floorRenderer = floorObject.GetComponent<Renderer>();
        if (floorRenderer != null) {
            floorRenderer.sharedMaterial = material;
        }
    }

    Material ResolveFloorMaterial()
    {
        int variantCount = ResolveFloorVariantCount();
        if (variantCount == 0) {
            return null;
        }

        int index = Mathf.Clamp(floorIndex, 0, variantCount - 1);
        int texturedCount = floorMaterials != null ? floorMaterials.Length : 0;
        if (index < texturedCount) {
            return floorMaterials[index];
        }

        if (!includePlainFloorMaterials) {
            return null;
        }

        Material[] plainMaterials = ResolveRuntimePlainFloorMaterials();
        return ResolveMaterialAt(plainMaterials, index - texturedCount);
    }

    Material[] ResolveRuntimePlainFloorMaterials()
    {
        if (runtimePlainFloorMaterials != null && runtimePlainFloorMaterials.Length > 0) {
            return runtimePlainFloorMaterials;
        }

        runtimePlainFloorMaterials = new[] {
            CreatePlainLitMaterial("Runtime_Floor_Plain_LightGray", new Color(0.68f, 0.68f, 0.65f, 1f)),
            CreatePlainLitMaterial("Runtime_Floor_Plain_WarmTan", new Color(0.66f, 0.60f, 0.50f, 1f)),
            CreatePlainLitMaterial("Runtime_Floor_Plain_CoolGray", new Color(0.58f, 0.62f, 0.64f, 1f))
        };
        return runtimePlainFloorMaterials;
    }

    void ApplyWall()
    {
        if (backWallObject == null) {
            return;
        }

        Material material = ResolveWallMaterial();
        if (material == null) {
            return;
        }

        Renderer wallRenderer = backWallObject.GetComponent<Renderer>();
        if (wallRenderer != null) {
            wallRenderer.sharedMaterial = material;
        }
    }

    Material ResolveWallMaterial()
    {
        int variantCount = ResolveWallVariantCount();
        if (variantCount == 0) {
            return null;
        }

        int index = Mathf.Clamp(wallIndex, 0, variantCount - 1);
        Material material = ResolveMaterialAt(wallMaterials, index);
        if (material != null) {
            return material;
        }

        Material[] fallbackMaterials = ResolveRuntimeWallMaterials();
        return ResolveMaterialAt(fallbackMaterials, index);
    }

    Material[] ResolveRuntimeWallMaterials()
    {
        if (runtimeWallMaterials != null && runtimeWallMaterials.Length > 0) {
            return runtimeWallMaterials;
        }

        runtimeWallMaterials = new[] {
            CreatePlainLitMaterial("Runtime_Wall_Light", new Color(0.86f, 0.86f, 0.82f, 1f)),
            CreatePlainLitMaterial("Runtime_Wall_White", new Color(0.96f, 0.96f, 0.93f, 1f)),
            CreatePlainLitMaterial("Runtime_Wall_Blue", new Color(0.58f, 0.64f, 0.74f, 1f))
        };
        return runtimeWallMaterials;
    }

    static Material CreatePlainLitMaterial(string materialName, Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) {
            shader = Shader.Find("Standard");
        }

        Material material = new Material(shader) {
            name = materialName,
            hideFlags = HideFlags.DontSave
        };
        SetMaterialColorIfPresent(material, "_BaseColor", color);
        SetMaterialColorIfPresent(material, "_Color", color);
        SetMaterialFloatIfPresent(material, "_Smoothness", 0.28f);
        SetMaterialFloatIfPresent(material, "_Metallic", 0f);
        return material;
    }

    int ResolveLiquidVariantCount()
    {
        int count = 0;
        count = Mathf.Max(count, liquidLabels != null ? liquidLabels.Length : 0);
        count = Mathf.Max(count, liquidMaterials != null ? liquidMaterials.Length : 0);
        count = Mathf.Max(count, liquidPrefabs != null ? liquidPrefabs.Length : 0);
        return count;
    }

    int ResolveFloorVariantCount()
    {
        int count = floorMaterials != null ? floorMaterials.Length : 0;
        if (includePlainFloorMaterials) count += 3;
        if (floorGameObjects != null) count += floorGameObjects.Length;
        return count;
    }

    int ResolveWallVariantCount()
    {
        int count = 0;
        count = Mathf.Max(count, wallLabels != null ? wallLabels.Length : 0);
        count = Mathf.Max(count, wallMaterials != null ? wallMaterials.Length : 0);
        return Mathf.Max(count, 3);
    }

    static Material ResolveMaterialAt(Material[] materials, int index)
    {
        if (materials == null || materials.Length == 0) {
            return null;
        }

        if (index < 0 || index >= materials.Length) {
            return null;
        }

        return materials[index];
    }

    static void SetMaterialColorIfPresent(Material material, string propertyName, Color color)
    {
        if (material != null && material.HasProperty(propertyName)) {
            material.SetColor(propertyName, color);
        }
    }

    static void SetMaterialFloatIfPresent(Material material, string propertyName, float value)
    {
        if (material != null && material.HasProperty(propertyName)) {
            material.SetFloat(propertyName, value);
        }
    }

    static void DestroyRuntimeMaterials(Material[] materials)
    {
        if (materials == null) {
            return;
        }

        foreach (Material material in materials) {
            if (material == null) {
                continue;
            }

            UnityEngine.Object.Destroy(material);
        }
    }

    void ApplyLighting()
    {
        int index = Mathf.Clamp(lightIndex, 0, Mathf.Max(0, lightIntensities.Length - 1));
        float intensity = lightIntensities != null && lightIntensities.Length > 0 ? lightIntensities[index] : 1.3f;
        float ambient = ambientIntensities != null && ambientIntensities.Length > 0
            ? ambientIntensities[Mathf.Clamp(index, 0, ambientIntensities.Length - 1)]
            : 0.42f;

        if (directionalLight != null) {
            directionalLight.intensity = intensity;
            directionalLight.color = Color.white;
        }

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white;
        RenderSettings.ambientIntensity = ambient;
        RenderSettings.reflectionIntensity = Mathf.Lerp(0.05f, 0.65f, Mathf.InverseLerp(0.35f, 2.6f, intensity));
        DynamicGI.UpdateEnvironment();
        ApplyLiquidLightingProperties();
    }

    void ApplyLiquidLightingProperties()
    {
        if (currentLiquid == null) {
            return;
        }

        int index = Mathf.Clamp(lightIndex, 0, Mathf.Max(0, lightIntensities.Length - 1));
        // 범위 확장: 어두울때 0.08 ~ 밝을때 1.0 → 조명 차이 극대화
        float exposure = Mathf.Lerp(0.08f, 1f, Mathf.InverseLerp(0.35f, 2.6f, lightIntensities[index]));
        Renderer[] renderers = currentLiquid.GetComponentsInChildren<Renderer>(true);
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        for (int i = 0; i < renderers.Length; i++) {
            Renderer renderer = renderers[i];
            renderer.GetPropertyBlock(block);
            block.SetColor("_LiquidLightingTint", Color.white);
            block.SetFloat("_LiquidLightingBrightness", exposure);
            block.SetFloat("_LiquidLightingOpacityMultiplier", 1f);
            block.SetFloat("_LiquidLightingSpecularBoost", 1f);
            block.SetFloat("_LiquidSceneExposure", exposure);
            renderer.SetPropertyBlock(block);
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }
    }

    void AutoPopulateMaterialDefaults()
    {
#if UNITY_EDITOR
        if (IsNullOrEmpty(liquidMaterials)) {
            liquidMaterials = LoadEditorMaterials(
                "Assets/MetaballLiquid/Runtime/Materials/Metaball_CheapWater_Visible.mat",
                null,
                null);
        }

        if (IsNullOrEmpty(wallMaterials)) {
            wallMaterials = LoadEditorMaterials(
                "Assets/Materials/Environment/Wall_Mat.mat",
                "Assets/Materials/Environment/Wall2_Mat.mat",
                "Assets/Materials/Environment/New Material 1.mat");
        }

        if (IsNullOrEmpty(floorMaterials)) {
            floorMaterials = LoadEditorMaterials(
                "Assets/Materials/Floor/MAT_Floor_InteriorTiles.mat",
                "Assets/Materials/Floor/MAT_Floor_Laminate03.mat",
                "Assets/Materials/Floor/MAT_Floor_Plank04.mat",
                "Assets/Materials/Environment/Floor_Mat.mat");
        }
#endif
    }

#if UNITY_EDITOR
    static Material[] LoadEditorMaterials(params string[] paths)
    {
        if (paths == null || paths.Length == 0) {
            return Array.Empty<Material>();
        }

        Material[] materials = new Material[paths.Length];
        for (int i = 0; i < paths.Length; i++) {
            if (string.IsNullOrWhiteSpace(paths[i])) {
                continue;
            }

            materials[i] = AssetDatabase.LoadAssetAtPath<Material>(paths[i]);
        }

        return materials;
    }
#endif

    static bool IsNullOrEmpty(Material[] materials)
    {
        if (materials == null || materials.Length == 0) {
            return true;
        }

        foreach (Material material in materials) {
            if (material != null) {
                return false;
            }
        }

        return true;
    }

    void AutoLoadTrainAssets()
    {
        trainAssetLoadSummary = "Train assets: serialized only";
        if (!autoLoadTrainAssets) {
            ClampTrainIndices();
            return;
        }

#if UNITY_EDITOR
        string folder = NormalizeAssetFolder(trainAssetFolder, "Assets/train");
        ImportAssetFolderIfExists(folder);

        List<ModelAsset> loadedModels = new List<ModelAsset>();
        List<string> loadedModelLabels = new List<string>();
        AddModelAssetIfMissing(loadedModels, loadedModelLabels, segmentationConfig != null ? segmentationConfig.modelAsset : null, null);
        LoadModelAssetsFromFolders(ResolveModelSearchFolders(folder), loadedModels, loadedModelLabels);

        if (loadedModels.Count > 0) {
            trainModelAssets = loadedModels.ToArray();
            trainModelLabels = loadedModelLabels.ToArray();
        }

        if (!AssetDatabase.IsValidFolder(folder)) {
            trainAssetLoadSummary = $"Train assets: folder not found ({folder}); {GetTrainModelCount()} model assets";
            ClampTrainIndices();
            return;
        }

        string imagesFolder = $"{folder}/images";
        ImportAssetFolderIfExists(imagesFolder);
        bool hasImageFolder = AssetDatabase.IsValidFolder(imagesFolder);
        List<string> maskFolders = ResolveTrainMaskFolders(folder);

        Dictionary<string, string> maskPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        LoadTrainMaskPaths(maskFolders, folder, maskPaths);

        List<string> imagePaths = new List<string>();
        string[] imageGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { hasImageFolder ? imagesFolder : folder });
        for (int i = 0; i < imageGuids.Length; i++) {
            string path = AssetDatabase.GUIDToAssetPath(imageGuids[i]);
            if (hasImageFolder && !path.Replace('\\', '/').StartsWith(imagesFolder + "/", StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            imagePaths.Add(path);
        }
        imagePaths.Sort(StringComparer.OrdinalIgnoreCase);

        List<Texture2D> pairedImages = new List<Texture2D>();
        List<Texture2D> pairedMasks = new List<Texture2D>();
        List<string> pairedLabels = new List<string>();
        for (int i = 0; i < imagePaths.Count; i++) {
            string imagePath = imagePaths[i];
            string key = Path.GetFileNameWithoutExtension(imagePath);
            if (!maskPaths.TryGetValue(key, out string maskPath)) {
                continue;
            }

            Texture2D image = AssetDatabase.LoadAssetAtPath<Texture2D>(imagePath);
            Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
            if (image == null || mask == null) {
                continue;
            }

            pairedImages.Add(image);
            pairedMasks.Add(mask);
            pairedLabels.Add(key);
        }

        if (pairedImages.Count > 0) {
            trainImages = pairedImages.ToArray();
            trainMasks = pairedMasks.ToArray();
            trainSampleLabels = pairedLabels.ToArray();
            trainMaskBoundsCache.Clear();
        }

        trainAssetLoadSummary = $"Train assets: {GetTrainSampleCount()} image/mask pairs, {GetTrainModelCount()} model assets";
#else
        trainAssetLoadSummary = $"Train assets: {GetTrainSampleCount()} serialized image/mask pairs, {GetTrainModelCount()} serialized model assets";
#endif

        ClampTrainIndices();
    }

#if UNITY_EDITOR
    static string NormalizeAssetFolder(string folder, string fallback)
    {
        string normalized = string.IsNullOrWhiteSpace(folder) ? fallback ?? string.Empty : folder.Replace('\\', '/').Trim();
        while (normalized.EndsWith("/", StringComparison.Ordinal)) {
            normalized = normalized.Substring(0, normalized.Length - 1);
        }
        return string.IsNullOrWhiteSpace(normalized) ? fallback : normalized;
    }

    IEnumerable<string> ResolveModelSearchFolders(string primaryTrainFolder)
    {
        HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (modelAssetFolders != null) {
            for (int i = 0; i < modelAssetFolders.Length; i++) {
                AddModelSearchFolder(folders, modelAssetFolders[i]);
            }
        }

        AddModelSearchFolder(folders, primaryTrainFolder);

        if (segmentationConfig != null && segmentationConfig.modelAsset != null) {
            string configuredPath = AssetDatabase.GetAssetPath(segmentationConfig.modelAsset);
            if (!string.IsNullOrWhiteSpace(configuredPath)) {
                AddModelSearchFolder(folders, Path.GetDirectoryName(configuredPath));
            }
        }

        return folders;
    }

    static void AddModelSearchFolder(HashSet<string> folders, string folder)
    {
        if (folders == null || string.IsNullOrWhiteSpace(folder)) {
            return;
        }

        string normalized = NormalizeAssetFolder(folder, null);
        if (!string.IsNullOrWhiteSpace(normalized)) {
            folders.Add(normalized);
        }
    }

    static void LoadModelAssetsFromFolders(IEnumerable<string> folders, List<ModelAsset> loadedModels, List<string> loadedModelLabels)
    {
        if (folders == null) {
            return;
        }

        foreach (string folder in folders) {
            if (string.IsNullOrWhiteSpace(folder)) {
                continue;
            }

            ImportAssetFolderIfExists(folder);
            if (!AssetDatabase.IsValidFolder(folder)) {
                continue;
            }

            ImportOnnxAssetsInFolder(folder);
            string[] modelGuids = AssetDatabase.FindAssets("t:ModelAsset", new[] { folder });
            Array.Sort(modelGuids, StringComparer.Ordinal);
            for (int i = 0; i < modelGuids.Length; i++) {
                string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
                ModelAsset model = AssetDatabase.LoadAssetAtPath<ModelAsset>(path);
                AddModelAssetIfMissing(loadedModels, loadedModelLabels, model, Path.GetFileNameWithoutExtension(path));
            }
        }
    }

    static void AddModelAssetIfMissing(List<ModelAsset> loadedModels, List<string> loadedModelLabels, ModelAsset model, string label)
    {
        if (model == null || loadedModels == null || loadedModelLabels == null) {
            return;
        }

        for (int i = 0; i < loadedModels.Count; i++) {
            if (loadedModels[i] == model) {
                return;
            }
        }

        loadedModels.Add(model);
        loadedModelLabels.Add(string.IsNullOrWhiteSpace(label) ? model.name : label);
    }

    static void ImportAssetFolderIfExists(string assetFolder)
    {
        if (string.IsNullOrWhiteSpace(assetFolder) || !assetFolder.StartsWith("Assets", StringComparison.OrdinalIgnoreCase)) {
            return;
        }

        string relativeFolder = assetFolder.Length > "Assets".Length
            ? assetFolder.Substring("Assets".Length).TrimStart('/', '\\')
            : string.Empty;
        string absoluteFolder = Path.Combine(Application.dataPath, relativeFolder);
        if (Directory.Exists(absoluteFolder)) {
            AssetDatabase.ImportAsset(assetFolder, ImportAssetOptions.ImportRecursive);
        }
    }

    static void ImportOnnxAssetsInFolder(string assetFolder)
    {
        if (string.IsNullOrWhiteSpace(assetFolder) || !assetFolder.StartsWith("Assets", StringComparison.OrdinalIgnoreCase)) {
            return;
        }

        string relativeFolder = assetFolder.Length > "Assets".Length
            ? assetFolder.Substring("Assets".Length).TrimStart('/', '\\')
            : string.Empty;
        string absoluteFolder = Path.Combine(Application.dataPath, relativeFolder);
        if (!Directory.Exists(absoluteFolder)) {
            return;
        }

        string[] onnxFiles = Directory.GetFiles(absoluteFolder, "*.onnx", SearchOption.AllDirectories);
        for (int i = 0; i < onnxFiles.Length; i++) {
            string relativePath = onnxFiles[i].Replace('\\', '/');
            string dataPath = Application.dataPath.Replace('\\', '/');
            if (!relativePath.StartsWith(dataPath, StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            string assetPath = "Assets" + relativePath.Substring(dataPath.Length);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.Default);
        }
    }

    List<string> ResolveTrainMaskFolders(string trainFolder)
    {
        List<string> folders = new List<string>();
        if (trainMaskFolders != null) {
            for (int i = 0; i < trainMaskFolders.Length; i++) {
                string maskFolder = ResolveMaskFolderPath(trainFolder, trainMaskFolders[i]);
                ImportAssetFolderIfExists(maskFolder);
                if (!string.IsNullOrWhiteSpace(maskFolder)
                    && AssetDatabase.IsValidFolder(maskFolder)
                    && !folders.Contains(maskFolder)) {
                    folders.Add(maskFolder);
                }
            }
        }

        string legacyFolder = $"{trainFolder}/masks";
        if (AssetDatabase.IsValidFolder(legacyFolder) && !folders.Contains(legacyFolder)) {
            folders.Add(legacyFolder);
        }

        return folders;
    }

    static string ResolveMaskFolderPath(string trainFolder, string maskFolder)
    {
        if (string.IsNullOrWhiteSpace(maskFolder)) {
            return null;
        }

        string normalized = maskFolder.Replace('\\', '/').Trim();
        if (normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || string.Equals(normalized, "Assets", StringComparison.OrdinalIgnoreCase)) {
            return NormalizeAssetFolder(normalized, null);
        }

        return $"{NormalizeAssetFolder(trainFolder, "Assets/train")}/{normalized.TrimStart('/')}";
    }

    static void LoadTrainMaskPaths(IReadOnlyList<string> maskFolders, string trainFolder, Dictionary<string, string> maskPaths)
    {
        if (maskPaths == null) {
            return;
        }

        if (maskFolders != null && maskFolders.Count > 0) {
            for (int i = 0; i < maskFolders.Count; i++) {
                LoadTrainMaskPathsFromFolder(maskFolders[i], maskPaths);
            }
            return;
        }

        string[] maskGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { trainFolder });
        for (int i = 0; i < maskGuids.Length; i++) {
            string path = AssetDatabase.GUIDToAssetPath(maskGuids[i]);
            AddTrainMaskPath(maskPaths, path);
        }
    }

    static void LoadTrainMaskPathsFromFolder(string maskFolder, Dictionary<string, string> maskPaths)
    {
        if (string.IsNullOrWhiteSpace(maskFolder) || !AssetDatabase.IsValidFolder(maskFolder)) {
            return;
        }

        string[] maskGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { maskFolder });
        for (int i = 0; i < maskGuids.Length; i++) {
            string path = AssetDatabase.GUIDToAssetPath(maskGuids[i]);
            string normalized = path.Replace('\\', '/');
            if (!normalized.StartsWith(maskFolder + "/", StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            AddTrainMaskPath(maskPaths, path);
        }
    }

    static void AddTrainMaskPath(Dictionary<string, string> maskPaths, string path)
    {
        if (maskPaths == null || string.IsNullOrWhiteSpace(path)) {
            return;
        }

        string key = Path.GetFileNameWithoutExtension(path);
        if (!maskPaths.ContainsKey(key)) {
            maskPaths[key] = path;
        }
    }
#endif

    void ClampTrainIndices()
    {
        trainImageIndex = Mathf.Clamp(trainImageIndex, 0, Mathf.Max(0, GetTrainSampleCount() - 1));
        trainModelIndex = Mathf.Clamp(trainModelIndex, 0, Mathf.Max(0, GetTrainModelCount() - 1));
    }

    int GetTrainSampleCount()
    {
        return Mathf.Min(
            trainImages != null ? trainImages.Length : 0,
            trainMasks != null ? trainMasks.Length : 0);
    }

    int GetTrainModelCount()
    {
        return trainModelAssets != null ? trainModelAssets.Length : 0;
    }

    bool HasTrainSamples()
    {
        return GetTrainSampleCount() > 0;
    }

    bool TryGetCurrentTrainSample(out Texture2D image, out Texture2D mask, out string label)
    {
        image = null;
        mask = null;
        label = "-";
        int count = GetTrainSampleCount();
        if (count <= 0) {
            return false;
        }

        trainImageIndex = Mathf.Clamp(trainImageIndex, 0, count - 1);
        image = trainImages[trainImageIndex];
        mask = trainMasks[trainImageIndex];
        label = ResolveTrainSampleLabel();
        return image != null && mask != null;
    }

    string ResolveTrainSampleLabel()
    {
        int count = GetTrainSampleCount();
        if (count <= 0) {
            return "-";
        }

        trainImageIndex = Mathf.Clamp(trainImageIndex, 0, count - 1);
        string label = trainSampleLabels != null && trainImageIndex < trainSampleLabels.Length
            ? trainSampleLabels[trainImageIndex]
            : trainImages != null && trainImages[trainImageIndex] != null ? trainImages[trainImageIndex].name : "-";
        return $"{label} ({trainImageIndex + 1}/{count})";
    }

    string ResolveActiveModelLabel()
    {
        if (lockToConfiguredModel) {
            return runtimeConfig != null && runtimeConfig.modelAsset != null
                ? runtimeConfig.modelAsset.name
                : segmentationConfig != null && segmentationConfig.modelAsset != null ? segmentationConfig.modelAsset.name : "-";
        }

        ModelAsset selected = ResolveSelectedTrainModelAsset();
        if (selected == null) {
            return runtimeConfig != null && runtimeConfig.modelAsset != null
                ? runtimeConfig.modelAsset.name
                : segmentationConfig != null && segmentationConfig.modelAsset != null ? segmentationConfig.modelAsset.name : "-";
        }

        if (trainModelLabels != null && trainModelIndex >= 0 && trainModelIndex < trainModelLabels.Length && !string.IsNullOrWhiteSpace(trainModelLabels[trainModelIndex])) {
            return $"{trainModelLabels[trainModelIndex]} ({trainModelIndex + 1}/{GetTrainModelCount()})";
        }

        return $"{selected.name} ({trainModelIndex + 1}/{GetTrainModelCount()})";
    }

    ModelAsset ResolveSelectedTrainModelAsset()
    {
        int count = GetTrainModelCount();
        if (count <= 0) {
            return null;
        }

        trainModelIndex = Mathf.Clamp(trainModelIndex, 0, count - 1);
        return trainModelAssets[trainModelIndex];
    }

    void ApplySelectedTrainModel(bool resetStats)
    {
        if (runtimeConfig == null || detector == null) {
            return;
        }

        ModelAsset selected = ResolveSelectedTrainModelAsset();
        if (selected == null) {
            return;
        }

        bool wasContinuous = detector.runContinuously;
        bool wasEnabled = detector.IsInferenceEnabled;
        detector.runContinuously = false;
        detector.SetInferenceEnabled(false);
        runtimeConfig.modelAsset = selected;
        detector.config = runtimeConfig;
        detector.Initialize();
        if (resetStats) {
            detector.ResetRuntimeStats();
        }
        detector.runContinuously = wasContinuous;
        detector.SetInferenceEnabled(wasContinuous || wasEnabled);
    }

    void ToggleTrainImageMode()
    {
        if (!useTrainImageMode && !HasTrainSamples()) {
            Debug.LogWarning($"[ONNX Test] No image/mask pairs found. {trainAssetLoadSummary}");
            RefreshUi(true);
            return;
        }

        useTrainImageMode = !useTrainImageMode;
        ApplyTrainImageModeState();
        if (detector != null) {
            detector.ResetRuntimeStats();
        }
        RefreshUi(true);
    }

    void StepTrainImage()
    {
        int count = GetTrainSampleCount();
        if (count <= 0) {
            Debug.LogWarning($"[ONNX Test] No train images found. {trainAssetLoadSummary}");
            RefreshUi(true);
            return;
        }

        trainImageIndex = (trainImageIndex + 1) % count;
        trainImageFrameDirty = true;
        if (!useTrainImageMode) {
            useTrainImageMode = true;
            ApplyTrainImageModeState();
        } else {
            EnsureTrainImageFrame();
        }

        if (detector != null) {
            detector.ResetRuntimeStats();
        }
        RefreshUi(true);
    }

    void StepTrainModel()
    {
        int count = GetTrainModelCount();
        if (count <= 0) {
            Debug.LogWarning($"[ONNX Test] No ModelAsset found. Add an .onnx/.sentis model under {DescribeModelSearchFolders()}, or assign Train Model Assets in the inspector.");
            RefreshUi(true);
            return;
        }

        if (count == 1) {
            Debug.LogWarning($"[ONNX Test] Only one ModelAsset is loaded ({ResolveActiveModelLabel()}). Add another .onnx/.sentis model under {DescribeModelSearchFolders()} to switch with B.");
            RefreshUi(true);
            return;
        }

        trainModelIndex = (trainModelIndex + 1) % count;
        ApplySelectedTrainModel(true);
        RefreshUi(true);
    }

    string DescribeModelSearchFolders()
    {
        List<string> folders = new List<string>();
        if (modelAssetFolders != null) {
            for (int i = 0; i < modelAssetFolders.Length; i++) {
                if (!string.IsNullOrWhiteSpace(modelAssetFolders[i])) {
                    folders.Add(modelAssetFolders[i].Replace('\\', '/'));
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(trainAssetFolder) && !folders.Contains(trainAssetFolder)) {
            folders.Add(trainAssetFolder.Replace('\\', '/'));
        }

        return folders.Count > 0 ? string.Join(", ", folders) : "Assets/MLModels/ONNX";
    }

    void ApplyTrainImageModeState()
    {
        if (robotCamera != null) {
            robotCamera.enabled = !useTrainImageMode;
        }

        if (currentLiquid != null) {
            currentLiquid.SetActive(!useTrainImageMode);
        }

        trainImageFrameDirty = true;
        if (useTrainImageMode) {
            EnsureTrainImageFrame();
            // Detector에 외부 소스 등록 (ResolveSourceTexture가 이 RT를 우선 사용)
            if (detector != null && robotViewTexture != null)
                detector.SetExternalSourceTexture(robotViewTexture);
        } else {
            if (detector != null)
                detector.ClearExternalSourceTexture();
            if (robotCamera != null)
                robotCamera.Render();
        }
    }

    void EnsureTrainImageFrame()
    {
        if (!useTrainImageMode || !trainImageFrameDirty) {
            return;
        }

        if (!TryGetCurrentTrainSample(out Texture2D image, out _, out _)) {
            return;
        }

        if (robotViewTexture != null) {
            Graphics.Blit(image, robotViewTexture);
        }

        trainImageFrameDirty = false;
    }

    RobotViewAnalysisResult BuildCurrentTrainGroundTruth()
    {
        if (!useTrainImageMode || robotViewTexture == null || !TryGetCurrentTrainSample(out _, out Texture2D mask, out string label)) {
            return null;
        }

        int width = Mathf.Max(1, robotViewTexture.width);
        int height = Mathf.Max(1, robotViewTexture.height);
        EnsureTrainGroundTruthMaskTexture(width, height);

        RenderTexture temp = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
        RenderTexture previous = RenderTexture.active;
        Graphics.Blit(mask, temp);
        RenderTexture.active = temp;
        trainGroundTruthMaskTexture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
        trainGroundTruthMaskTexture.Apply(false, false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(temp);

        RobotViewAnalysisResult result = new RobotViewAnalysisResult {
            width = width,
            height = height,
            maskTexture = trainGroundTruthMaskTexture
        };

        if (TryGetTrainMaskBounds(out Rect normalizedBounds)) {
            Rect pixelRect = new Rect(
                normalizedBounds.x * width,
                normalizedBounds.y * height,
                normalizedBounds.width * width,
                normalizedBounds.height * height);
            result.detections.Add(new RobotViewLiquidDetection {
                label = label,
                objectName = label,
                worldPosition = Vector3.zero,
                debugColor = Color.cyan,
                pixelRect = new SerializableRect(pixelRect),
                normalizedRect = new SerializableRect(normalizedBounds),
                normalizedPolygon = Array.Empty<SerializableVector2>()
            });
        }

        return result;
    }

    void EnsureTrainGroundTruthMaskTexture(int width, int height)
    {
        if (trainGroundTruthMaskTexture != null && trainGroundTruthMaskTexture.width == width && trainGroundTruthMaskTexture.height == height) {
            return;
        }

        if (trainGroundTruthMaskTexture != null) {
            Destroy(trainGroundTruthMaskTexture);
        }

        trainGroundTruthMaskTexture = new Texture2D(width, height, TextureFormat.RGBA32, false, false) {
            name = "TrainGroundTruthMaskRuntime",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Point
        };
    }

    bool TryGetTrainMaskBounds(out Rect normalizedBounds)
    {
        normalizedBounds = Rect.zero;
        if (!useTrainImageMode || !TryGetCurrentTrainSample(out _, out Texture2D mask, out _)) {
            return false;
        }

        Texture2D readableMask = EnsureReadableTexture(mask);
        if (readableMask == null) {
            return false;
        }

        if (trainMaskBoundsCache.TryGetValue(readableMask, out normalizedBounds)) {
            return normalizedBounds.width > 0f && normalizedBounds.height > 0f;
        }

        if (!TryCalculateMaskBounds(readableMask, out normalizedBounds)) {
            trainMaskBoundsCache[readableMask] = Rect.zero;
            return false;
        }

        trainMaskBoundsCache[readableMask] = normalizedBounds;
        return true;
    }

    bool TryCalculateMaskBounds(Texture2D mask, out Rect normalizedBounds)
    {
        normalizedBounds = Rect.zero;
        if (mask == null) {
            return false;
        }

        Color32[] pixels;
        try {
            pixels = mask.GetPixels32();
        }
        catch (UnityException exception) {
            Debug.LogWarning($"[ONNX Test] Train mask is not readable: {mask.name}. {exception.Message}");
            return false;
        }

        int width = Mathf.Max(1, mask.width);
        int height = Mathf.Max(1, mask.height);
        bool hasPartialAlpha = false;
        for (int i = 0; i < pixels.Length; i++) {
            byte a = pixels[i].a;
            if (a > 8 && a < 250) {
                hasPartialAlpha = true;
                break;
            }
        }

        int minX = width;
        int minY = height;
        int maxX = -1;
        int maxY = -1;
        for (int y = 0; y < height; y++) {
            int row = y * width;
            for (int x = 0; x < width; x++) {
                Color32 pixel = pixels[row + x];
                bool isLiquid = hasPartialAlpha
                    ? pixel.a > 8
                    : pixel.r + pixel.g + pixel.b > 24;
                if (!isLiquid) {
                    continue;
                }

                minX = Mathf.Min(minX, x);
                minY = Mathf.Min(minY, y);
                maxX = Mathf.Max(maxX, x);
                maxY = Mathf.Max(maxY, y);
            }
        }

        if (maxX < minX || maxY < minY) {
            return false;
        }

        normalizedBounds = Rect.MinMaxRect(
            minX / (float)width,
            minY / (float)height,
            (maxX + 1) / (float)width,
            (maxY + 1) / (float)height);
        return true;
    }

    static Texture2D EnsureReadableTexture(Texture2D texture)
    {
        if (texture == null) {
            return null;
        }

        try {
            texture.GetPixel(0, 0);
            return texture;
        }
        catch (UnityException) {
#if UNITY_EDITOR
            string path = AssetDatabase.GetAssetPath(texture);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && !importer.isReadable) {
                importer.isReadable = true;
                importer.SaveAndReimport();
                Texture2D reloaded = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                return reloaded != null ? reloaded : texture;
            }
#endif
            return texture;
        }
    }

    void RunOnnxOnce()
    {
        if (detector == null) {
            return;
        }

        if (!detector.IsInitialized) {
            detector.Initialize();
        }

        detector.runContinuously = false;
        detector.SetInferenceEnabled(true);
        EnsureTrainImageFrame();
        if (runtimeConfig != null) {
            runtimeConfig.computeGroundTruthMetrics = useTrainImageMode;
        }
        detector.RunInference(BuildCurrentTrainGroundTruth());
        RefreshUi(true);
    }

    void ToggleContinuousOnnx()
    {
        if (detector == null) {
            return;
        }

        if (!detector.IsInitialized) {
            detector.Initialize();
        }

        detector.runContinuously = !detector.runContinuously;
        EnsureTrainImageFrame();
        if (runtimeConfig != null) {
            runtimeConfig.computeGroundTruthMetrics = useTrainImageMode;
        }
        detector.SetInferenceEnabled(detector.runContinuously || detector.IsExecutingInference);
        RefreshUi(true);
    }

    void ToggleRoiPreprocessing()
    {
        if (runtimeConfig == null) {
            return;
        }

        runtimeConfig.useRoiLetterboxPreprocessing = !runtimeConfig.useRoiLetterboxPreprocessing;
        if (detector != null) {
            detector.ResetRuntimeStats();
        }

        RefreshRoiOverlay();
        RefreshUi(true);
    }

    void ToggleOutputFlipY()
    {
        if (runtimeConfig == null) {
            return;
        }

        runtimeConfig.flipVerticalOutput = !runtimeConfig.flipVerticalOutput;
        if (detector != null) {
            detector.ResetRuntimeStats();
        }

        RunOnnxOnce();
        RefreshUi(true);
    }

    void StepInputPreprocessVariant()
    {
        InputPreprocessVariant[] variants = BuildInputPreprocessVariants();
        if (variants.Length == 0 || runtimeConfig == null) {
            return;
        }

        inputPreprocessVariantIndex = (inputPreprocessVariantIndex + 1) % variants.Length;
        ApplyInputPreprocessVariant(variants[inputPreprocessVariantIndex], true);
        preprocessSweepSummary = "Input sweep: not run";
        if (runAfterInputVariantChange) {
            RunOnnxOnce();
        } else {
            RefreshUi(true);
        }
    }

    void RunInputPreprocessSweep()
    {
        if (runtimeConfig == null || detector == null) {
            return;
        }

        if (preprocessSweepRoutine != null) {
            StopCoroutine(preprocessSweepRoutine);
            preprocessSweepRoutine = null;
            RestoreDetectorRunState(detector.runContinuously, detector.IsInferenceEnabled);
            preprocessSweepSummary = "Input sweep: canceled";
            RefreshUi(true);
            return;
        }

        CancelOutputInterpretationSweep(true);

        preprocessSweepRoutine = StartCoroutine(RunInputPreprocessSweepRoutine());
    }

    IEnumerator RunInputPreprocessSweepRoutine()
    {
        InputPreprocessVariant[] variants = BuildInputPreprocessVariants();
        if (variants.Length == 0 || detector == null || runtimeConfig == null) {
            yield break;
        }

        bool previousContinuous = detector.runContinuously;
        bool previousInferenceEnabled = detector.IsInferenceEnabled;
        detector.runContinuously = false;
        detector.SetInferenceEnabled(true);
        detector.ResetRuntimeStats();

        List<string> lines = new List<string>();
        float bestOverlap = -1f;
        string bestLabel = "-";
        preprocessSweepSummary = "Input sweep: running...";
        RefreshUi(true);

        for (int i = 0; i < variants.Length; i++) {
            InputPreprocessVariant variant = variants[i];
            inputPreprocessVariantIndex = i;
            ApplyInputPreprocessVariant(variant, false);

            int successBefore = detector.SuccessfulInferenceCount;
            int failureBefore = detector.FailedInferenceCount;
            detector.RunInference();

            float timeoutAt = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < timeoutAt) {
                bool completed = detector.SuccessfulInferenceCount > successBefore || detector.FailedInferenceCount > failureBefore;
                if (completed && !detector.IsExecutingInference) {
                    break;
                }

                yield return null;
            }

            RobotViewSegmentationResult result = detector.LatestResult;
            Rect expectedBounds;
            bool hasExpected = TryGetExpectedLiquidBounds(out expectedBounds);
            RectMatchStats match = result != null && result.hasRawCandidate && hasExpected
                ? CalculateRectMatchStats(result.rawNormalizedBounds, expectedBounds)
                : default;
            float rawMatch = match.Score;
            float maskArea = result != null && result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f;
            float rawArea = result != null ? result.rawLiquidPixelRatio : 0f;
            string accepted = result != null && result.HasLiquid ? "Y" : "N";
            string reject = result != null ? ResolveRawRejectionReason(result) : "timeout";

            if (rawMatch > bestOverlap) {
                bestOverlap = rawMatch;
                bestLabel = variant.label;
            }

            lines.Add($"{variant.label}: A {accepted}, IoU {rawMatch:P0}, cov {match.expectedCoverage:P0}, prec {match.candidatePrecision:P0}, raw {rawArea:P2}, {reject}");
            preprocessSweepSummary = BuildSweepSummary(bestLabel, bestOverlap, lines);
            RefreshUi(true);
            yield return null;
        }

        RestoreDetectorRunState(previousContinuous, previousInferenceEnabled);
        preprocessSweepSummary = BuildSweepSummary(bestLabel, bestOverlap, lines);
        preprocessSweepRoutine = null;
        RefreshUi(true);
    }

    void RunOutputInterpretationSweep()
    {
        if (runtimeConfig == null || detector == null) {
            return;
        }

        if (outputSweepRoutine != null) {
            CancelOutputInterpretationSweep(true);
            RefreshUi(true);
            return;
        }

        if (preprocessSweepRoutine != null) {
            StopCoroutine(preprocessSweepRoutine);
            preprocessSweepRoutine = null;
            preprocessSweepSummary = "Input sweep: canceled by output sweep";
        }

        CancelOutputInterpretationSweep(true);

        outputSweepRoutine = StartCoroutine(RunOutputInterpretationSweepRoutine());
    }

    void CancelOutputInterpretationSweep(bool restoreOriginal)
    {
        if (outputSweepRoutine != null) {
            StopCoroutine(outputSweepRoutine);
            outputSweepRoutine = null;
        }

        if (restoreOriginal && hasOutputSweepOriginal && runtimeConfig != null) {
            ApplyOutputInterpretationVariant(outputSweepOriginal, true);
            if (detector != null) {
                RestoreDetectorRunState(previousOutputSweepContinuous, previousOutputSweepInferenceEnabled);
            }

            outputSweepSummary = "Output sweep: canceled; restored original";
        }

        hasOutputSweepOriginal = false;
    }

    IEnumerator RunOutputInterpretationSweepRoutine()
    {
        OutputInterpretationVariant[] variants = BuildOutputInterpretationVariants();
        if (variants.Length == 0 || detector == null || runtimeConfig == null) {
            yield break;
        }

        OutputInterpretationVariant original = OutputInterpretationVariant.FromConfig("original", runtimeConfig);
        bool previousContinuous = detector.runContinuously;
        bool previousInferenceEnabled = detector.IsInferenceEnabled;
        outputSweepOriginal = original;
        previousOutputSweepContinuous = previousContinuous;
        previousOutputSweepInferenceEnabled = previousInferenceEnabled;
        hasOutputSweepOriginal = true;
        detector.runContinuously = false;
        detector.SetInferenceEnabled(true);
        detector.ResetRuntimeStats();

        List<string> lines = new List<string>();
        const float minUsefulOutputSweepIou = 0.08f;
        const float minUsefulOutputSweepPrecision = 0.20f;
        float bestOverlap = -1f;
        float bestMaskArea = 0f;
        string bestLabel = "-";
        OutputInterpretationVariant bestVariant = original;
        RectMatchStats bestMatch = default;
        outputSweepSummary = "Output sweep: running...";
        RefreshUi(true);

        for (int i = 0; i < variants.Length; i++) {
            OutputInterpretationVariant variant = variants[i];
            ApplyOutputInterpretationVariant(variant, false);

            int successBefore = detector.SuccessfulInferenceCount;
            int failureBefore = detector.FailedInferenceCount;
            detector.RunInference();

            float timeoutAt = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < timeoutAt) {
                bool completed = detector.SuccessfulInferenceCount > successBefore || detector.FailedInferenceCount > failureBefore;
                if (completed && !detector.IsExecutingInference) {
                    break;
                }

                yield return null;
            }

            RobotViewSegmentationResult result = detector.LatestResult;
            Rect expectedBounds;
            bool hasExpected = TryGetExpectedLiquidBounds(out expectedBounds);
            RectMatchStats match = result != null && result.hasRawCandidate && hasExpected
                ? CalculateRectMatchStats(result.rawNormalizedBounds, expectedBounds)
                : default;
            float rawMatch = match.Score;
            float maskArea = result != null && result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f;
            float rawArea = result != null ? result.rawLiquidPixelRatio : 0f;
            string accepted = result != null && result.HasLiquid ? "Y" : "N";
            string reject = result != null ? ResolveRawRejectionReason(result) : "timeout";

            if (rawMatch > bestOverlap || (Mathf.Approximately(rawMatch, bestOverlap) && maskArea > bestMaskArea)) {
                bestOverlap = rawMatch;
                bestMaskArea = maskArea;
                bestLabel = variant.label;
                bestVariant = variant;
                bestMatch = match;
            }

            lines.Add($"{variant.label}: A {accepted}, IoU {rawMatch:P0}, cov {match.expectedCoverage:P0}, prec {match.candidatePrecision:P0}, raw {rawArea:P2}, {reject}");
            bool hasValidBest = bestOverlap >= minUsefulOutputSweepIou
                && bestMatch.candidatePrecision >= minUsefulOutputSweepPrecision;
            outputSweepSummary = hasValidBest
                ? BuildSweepSummary($"Output sweep running {i + 1}/{variants.Length}, valid best", bestLabel, bestOverlap, lines)
                : BuildSweepSummary($"Output sweep running {i + 1}/{variants.Length}, no valid yet; top rejected", bestLabel, bestOverlap, lines);
            RefreshUi(true);
            yield return null;
        }

        bool foundUsefulVariant = bestOverlap >= minUsefulOutputSweepIou
            && bestMatch.candidatePrecision >= minUsefulOutputSweepPrecision;
        ApplyOutputInterpretationVariant(foundUsefulVariant ? bestVariant : original, true);
        RestoreDetectorRunState(previousContinuous, previousInferenceEnabled);
        outputSweepSummary = foundUsefulVariant
            ? BuildSweepSummary("Output sweep best", bestLabel, bestOverlap, lines)
            : BuildSweepSummary("Output sweep: no valid result; restored original; best", bestLabel, bestOverlap, lines);
        outputSweepRoutine = null;
        hasOutputSweepOriginal = false;
        RefreshUi(true);
    }

    void RestoreDetectorRunState(bool runContinuously, bool inferenceEnabled)
    {
        if (detector == null) {
            return;
        }

        detector.runContinuously = runContinuously;
        detector.SetInferenceEnabled(inferenceEnabled || runContinuously);
    }

    InputPreprocessVariant[] BuildInputPreprocessVariants()
    {
        return new[] {
            new InputPreprocessVariant("RGB 0..1", RobotViewSegmentationSentisConfig.InputChannelOrder.RGB, RobotViewSegmentationSentisConfig.InputValueMode.ZeroToOne),
            new InputPreprocessVariant("BGR 0..1", RobotViewSegmentationSentisConfig.InputChannelOrder.BGR, RobotViewSegmentationSentisConfig.InputValueMode.ZeroToOne),
            new InputPreprocessVariant("RGB ImageNet", RobotViewSegmentationSentisConfig.InputChannelOrder.RGB, RobotViewSegmentationSentisConfig.InputValueMode.ImageNet),
            new InputPreprocessVariant("BGR ImageNet", RobotViewSegmentationSentisConfig.InputChannelOrder.BGR, RobotViewSegmentationSentisConfig.InputValueMode.ImageNet),
            new InputPreprocessVariant("RGB -1..1", RobotViewSegmentationSentisConfig.InputChannelOrder.RGB, RobotViewSegmentationSentisConfig.InputValueMode.MinusOneToOne),
            new InputPreprocessVariant("BGR -1..1", RobotViewSegmentationSentisConfig.InputChannelOrder.BGR, RobotViewSegmentationSentisConfig.InputValueMode.MinusOneToOne),
            new InputPreprocessVariant("RGB 0..255", RobotViewSegmentationSentisConfig.InputChannelOrder.RGB, RobotViewSegmentationSentisConfig.InputValueMode.ZeroTo255),
            new InputPreprocessVariant("BGR 0..255", RobotViewSegmentationSentisConfig.InputChannelOrder.BGR, RobotViewSegmentationSentisConfig.InputValueMode.ZeroTo255),
        };
    }

    void ApplyInputPreprocessVariant(InputPreprocessVariant variant, bool resetStats)
    {
        if (runtimeConfig == null) {
            return;
        }

        runtimeConfig.inputChannelOrder = variant.channelOrder;
        runtimeConfig.inputValueMode = variant.valueMode;
        runtimeConfig.inputGamma = variant.gamma;
        runtimeConfig.inputContrast = variant.contrast;
        if (resetStats && detector != null) {
            detector.ResetRuntimeStats();
        }
    }

    OutputInterpretationVariant[] BuildOutputInterpretationVariants()
    {
        return new[] {
            new OutputInterpretationVariant("auto cls1 logits Y", true, true, true, false, false, 1),
            new OutputInterpretationVariant("auto cls1 logits flipY", true, true, true, false, true, 1),
            new OutputInterpretationVariant("auto cls0 logits Y", true, true, true, false, false, 0),
            new OutputInterpretationVariant("auto cls0 logits flipY", true, true, true, false, true, 0),
            new OutputInterpretationVariant("CF cls1 prob Y", false, true, false, false, false, 1),
            new OutputInterpretationVariant("CF cls1 prob flipY", false, true, false, false, true, 1),
            new OutputInterpretationVariant("CF cls0 prob Y", false, true, false, false, false, 0),
            new OutputInterpretationVariant("CF cls0 prob flipY", false, true, false, false, true, 0),
            new OutputInterpretationVariant("CL cls1 logits Y", false, false, true, false, false, 1),
            new OutputInterpretationVariant("CL cls1 logits flipY", false, false, true, false, true, 1),
            new OutputInterpretationVariant("CL cls0 logits Y", false, false, true, false, false, 0),
            new OutputInterpretationVariant("CL cls0 logits flipY", false, false, true, false, true, 0),
            new OutputInterpretationVariant("CF class-index cls1", false, true, false, true, false, 1),
            new OutputInterpretationVariant("CF class-index cls0", false, true, false, true, false, 0),
        };
    }

    void ApplyOutputInterpretationVariant(OutputInterpretationVariant variant, bool resetStats)
    {
        if (runtimeConfig == null) {
            return;
        }

        runtimeConfig.autoDetectOutputLayout = variant.autoDetectLayout;
        runtimeConfig.outputChannelsFirst = variant.channelsFirst;
        runtimeConfig.outputIsLogits = variant.isLogits;
        runtimeConfig.outputIsClassIndexMask = variant.isClassIndexMask;
        runtimeConfig.flipVerticalOutput = variant.flipVertical;
        runtimeConfig.liquidClassIndex = variant.liquidClassIndex;
        if (resetStats && detector != null) {
            detector.ResetRuntimeStats();
        }

        RefreshRoiOverlay();
    }

    static string BuildSweepSummary(string bestLabel, float bestOverlap, List<string> lines)
    {
        return BuildSweepSummary("Input sweep best", bestLabel, bestOverlap, lines);
    }

    static string BuildSweepSummary(string title, string bestLabel, float bestOverlap, List<string> lines)
    {
        var builder = new System.Text.StringBuilder(512);
        builder.Append(title);
        builder.Append(": ");
        builder.Append(bestLabel);
        builder.Append(" IoU ");
        builder.Append(bestOverlap < 0f ? "-" : bestOverlap.ToString("P0"));

        int start = Mathf.Max(0, lines.Count - 3);
        for (int i = start; i < lines.Count; i++) {
            builder.Append('\n');
            builder.Append(lines[i]);
        }

        return builder.ToString();
    }

    void ToggleRawMaskOverlay()
    {
        showRawMaskOverlay = !showRawMaskOverlay;
        RefreshUi(true);
    }

    void ToggleGroundTruthMaskOverlay()
    {
        showGroundTruthMaskOverlay = !showGroundTruthMaskOverlay;
        RefreshUi(true);
    }

    void SetGroundTruthMaskOverlay(Texture texture)
    {
        if (groundTruthMaskOverlayImage == null) {
            return;
        }

        groundTruthMaskOverlayImage.texture = texture;
        groundTruthMaskOverlayImage.enabled = showGroundTruthMaskOverlay && texture != null;
    }

    void ToggleExpectedLiquidBox()
    {
        showExpectedLiquidBox = !showExpectedLiquidBox;
        RefreshUi(true);
    }

    void SaveRobotViewPng()
    {
        if (robotViewTexture == null) {
            return;
        }

        string folder = Path.Combine(Application.dataPath, "..", "RobotViewOnnxTestCaptures");
        Directory.CreateDirectory(folder);
        Vector2Int resolution = ResolveSavedPngResolution();
        string file = Path.Combine(folder, $"liquid_camera_{resolution.x}x{resolution.y}_{System.DateTime.Now:yyyyMMdd_HHmmss}.png");
        SaveRenderTexturePng(robotViewTexture, file, resolution);
        Debug.Log($"[ONNX Test] Saved robot view PNG: {file}");
    }

    void SaveOnnxInputPng()
    {
        RenderTexture inputTexture = detector != null ? detector.DebugInputTexture : null;
        if (inputTexture == null) {
            Debug.LogWarning("[ONNX Test] ONNX input texture is not ready. Run ONNX once first.");
            return;
        }

        string folder = Path.Combine(Application.dataPath, "..", "RobotViewOnnxTestCaptures");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, $"onnx_input_{ResolveRoiFileLabel()}_{ResolveOutputYFileLabel()}_{ResolveInputPreprocessFileLabel()}_{System.DateTime.Now:yyyyMMdd_HHmmss}.png");
        SaveRenderTexturePng(inputTexture, file);
        Debug.Log($"[ONNX Test] Saved ONNX input PNG: {file}");
    }

    void SaveOnnxDebugBundle()
    {
        if (detector == null || detector.LatestResult == null) {
            Debug.LogWarning("[ONNX Test] Debug bundle needs a completed inference. Press R first, then press D.");
            return;
        }

        string stamp = System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        string folder = Path.Combine(Application.dataPath, "..", "RobotViewOnnxTestCaptures", $"debug_{stamp}");
        Directory.CreateDirectory(folder);

        string robotViewPath = Path.Combine(folder, "robot_view.png");
        string preparedInputPath = Path.Combine(folder, $"onnx_prepared_rgb_{ResolveRoiFileLabel()}_{ResolveOutputYFileLabel()}.png");
        string inputPath = Path.Combine(folder, $"onnx_input_{ResolveRoiFileLabel()}_{ResolveOutputYFileLabel()}_{ResolveInputPreprocessFileLabel()}.png");
        string maskPath = Path.Combine(folder, "raw_mask_overlay.png");
        string inputStatsPath = Path.Combine(folder, "input_stats.json");
        string metadataPath = Path.Combine(folder, "metadata.json");

        if (robotViewTexture != null) {
            SaveRenderTexturePng(robotViewTexture, robotViewPath, ResolveSavedPngResolution());
        }

        RenderTexture preparedInputTexture = detector.DebugPreparedInputTexture;
        if (preparedInputTexture != null) {
            SaveRenderTexturePng(preparedInputTexture, preparedInputPath);
        }

        RenderTexture inputTexture = detector.DebugInputTexture;
        if (inputTexture != null) {
            SaveRenderTexturePng(inputTexture, inputPath);
        }

        Texture2D mask = detector.LatestResult.maskTexture;
        if (mask != null) {
            SaveTexturePng(mask, maskPath);
        }

        RobotViewInputDebugStats inputStats = detector.LastInputDebugStats;
        if (inputStats != null) {
            File.WriteAllText(inputStatsPath, JsonUtility.ToJson(inputStats, true));
        }

        File.WriteAllText(metadataPath, BuildDebugMetadata(robotViewPath, preparedInputPath, inputPath, maskPath, inputStatsPath));
        Debug.Log($"[ONNX Test] Saved debug bundle: {folder}");
    }

    static void SaveRenderTexturePng(RenderTexture texture, string file)
    {
        if (texture == null) {
            return;
        }

        SaveRenderTexturePng(texture, file, new Vector2Int(texture.width, texture.height));
    }

    static void SaveRenderTexturePng(RenderTexture texture, string file, Vector2Int outputResolution)
    {
        if (texture == null || string.IsNullOrEmpty(file)) {
            return;
        }

        int width = Mathf.Max(1, outputResolution.x);
        int height = Mathf.Max(1, outputResolution.y);
        RenderTexture readTexture = texture;
        bool releaseReadTexture = false;

        if (texture.width != width || texture.height != height) {
            readTexture = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            readTexture.filterMode = FilterMode.Bilinear;
            readTexture.wrapMode = TextureWrapMode.Clamp;
            Graphics.Blit(texture, readTexture);
            releaseReadTexture = true;
        }

        RenderTexture previous = RenderTexture.active;
        Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
        try {
            RenderTexture.active = readTexture;
            image.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            image.Apply();

            File.WriteAllBytes(file, image.EncodeToPNG());
        }
        finally {
            RenderTexture.active = previous;
            if (releaseReadTexture) {
                RenderTexture.ReleaseTemporary(readTexture);
            }

            Destroy(image);
        }
    }

    Vector2Int ResolveSavedPngResolution()
    {
        int fallbackWidth = robotViewTexture != null ? robotViewTexture.width : 512;
        int fallbackHeight = robotViewTexture != null ? robotViewTexture.height : 512;
        int width = savedPngResolution.x > 0 ? savedPngResolution.x : fallbackWidth;
        int height = savedPngResolution.y > 0 ? savedPngResolution.y : fallbackHeight;
        return new Vector2Int(width, height);
    }

    static void SaveTexturePng(Texture2D texture, string file)
    {
        if (texture == null || string.IsNullOrEmpty(file)) {
            return;
        }

        File.WriteAllBytes(file, texture.EncodeToPNG());
    }

    string BuildDebugMetadata(string robotViewPath, string preparedInputPath, string inputPath, string maskPath, string inputStatsPath)
    {
        RobotViewSegmentationResult result = detector != null ? detector.LatestResult : null;
        TryGetExpectedLiquidBounds(out Rect expectedBounds);

        var builder = new System.Text.StringBuilder(1024);
        builder.AppendLine("{");
        AppendJsonString(builder, "source", useTrainImageMode ? "Train image" : "Unity scene", true);
        AppendJsonString(builder, "model", ResolveActiveModelLabel(), true);
        AppendJsonString(builder, "modelType", runtimeConfig != null ? runtimeConfig.modelType.ToString() : segmentationConfig != null ? segmentationConfig.modelType.ToString() : "-", true);
        AppendJsonString(builder, "backend", detector != null ? detector.ActiveBackendLabel : "-", true);
        AppendJsonString(builder, "runtimeStatus", detector != null ? detector.LastRuntimeStatus : "-", true);
        AppendJsonString(builder, "runtimeError", detector != null ? detector.LastRuntimeError : string.Empty, true);
        AppendJsonString(builder, "liquid", ResolveLiquidLabel(), true);
        AppendJsonString(builder, "floor", ResolveFloorLabel(), true);
        AppendJsonString(builder, "wall", ResolveWallLabel(), true);
        AppendJsonString(builder, "light", ResolveLightLabel(), true);
        AppendJsonString(builder, "roi", ResolveRoiStatus(), true);
        AppendJsonString(builder, "outputY", ResolveOutputYStatus(), true);
        AppendJsonString(builder, "outputInterpretation", ResolveOutputInterpretationStatus(), true);
        AppendJsonString(builder, "inputPreprocess", ResolveInputPreprocessStatus(), true);
        AppendJsonNumber(builder, "probabilityThreshold", ResolveProbabilityThreshold(), true);
        AppendJsonNumber(builder, "distanceMeters", testDistances != null && testDistances.Length > 0 ? testDistances[distanceIndex] : 0f, true);
        AppendJsonNumber(builder, "liquidThicknessScale", liquidThicknessMultiplier, true);
        AppendJsonNumber(builder, "expectedArea", expectedBounds.width * expectedBounds.height, true);
        AppendJsonRect(builder, "expectedBBox", expectedBounds, true);

        if (result != null) {
            float area = result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f;
            AppendJsonString(builder, "accepted", result.HasLiquid ? "YES" : "NO", true);
            AppendJsonString(builder, "status", result.detectionStatus, true);
            AppendJsonNumber(builder, "confidence", result.confidence, true);
            AppendJsonNumber(builder, "maskArea", area, true);
            AppendJsonRect(builder, "acceptedBBox", result.normalizedBounds, true);
            AppendJsonBool(builder, "hasRawCandidate", result.hasRawCandidate, true);
            AppendJsonNumber(builder, "rawConfidence", result.rawConfidence, true);
            AppendJsonNumber(builder, "rawMaskArea", result.rawLiquidPixelRatio, true);
            AppendJsonRect(builder, "rawBBox", result.rawNormalizedBounds, true);
            RectMatchStats match = result.hasRawCandidate
                ? CalculateRectMatchStats(result.rawNormalizedBounds, expectedBounds)
                : default;
            AppendJsonNumber(builder, "rawExpectedCoverage", match.expectedCoverage, true);
            AppendJsonNumber(builder, "rawCandidatePrecision", match.candidatePrecision, true);
            AppendJsonNumber(builder, "rawExpectedIoU", match.iou, true);
            AppendJsonString(builder, "rawRejectionReason", ResolveRawRejectionReason(result), true);
        }

        AppendJsonString(builder, "robotViewPng", robotViewPath, true);
        AppendJsonString(builder, "onnxPreparedRgbPng", preparedInputPath, true);
        AppendJsonString(builder, "onnxInputPng", inputPath, true);
        AppendJsonString(builder, "rawMaskPng", maskPath, true);
        AppendJsonString(builder, "inputStatsJson", inputStatsPath, false);
        builder.AppendLine("}");
        return builder.ToString();
    }

    void RefreshUi(bool force)
    {
        if (statusText == null || resultText == null || sweepText == null) {
            return;
        }

        string liquid = ResolveLiquidLabel();
        string floor = ResolveFloorLabel();
        string wall = ResolveWallLabel();
        string light = ResolveLightLabel();
        float distance = testDistances != null && testDistances.Length > 0 ? testDistances[distanceIndex] : 0f;
        string detectorStatus = detector != null ? detector.LastRuntimeStatus : "No detector";
        string backend = detector != null ? detector.ActiveBackendLabel : "-";
        string runtimeError = ResolveRuntimeErrorForUi();
        string roiStatus = ResolveRoiStatus();
        string source = useTrainImageMode ? "Train image" : "Unity scene";
        string model = ResolveActiveModelLabel();
        string sample = useTrainImageMode ? ResolveTrainSampleLabel() : "-";
        float threshold = ResolveProbabilityThreshold();
        Rect expectedBounds;
        bool hasExpectedBounds = TryGetExpectedLiquidBounds(out expectedBounds);
        string expectedStatus = hasExpectedBounds
            ? $"{expectedBounds.width * expectedBounds.height:P2}, ROI {CalculateRoiOverlap(expectedBounds):P0}"
            : "-";

        if (simpleUnitySceneMode || !showAdvancedOnnxControls) {
            statusText.text =
                $"Scene State\n" +
                $"Source: {source}\n" +
                $"Model: {model}\n" +
                $"Liquid: {liquid}\n" +
                $"Distance: {distance:0.00} m\n" +
                $"Thickness: {liquidThicknessMultiplier:0.000}\n" +
                $"Threshold: {threshold:0.00}\n" +
                $"Floor: {floor}\n" +
                $"Wall: {wall}\n" +
                $"Light: {light}\n" +
                $"Expected: {expectedStatus}\n" +
                $"ONNX: {detectorStatus}\n" +
                runtimeError +
                $"Backend: {backend}";
        } else {
            statusText.text =
                $"Scene State\n" +
                $"Source: {source}\n" +
                $"Model: {model}\n" +
                $"Sample: {sample}\n" +
                $"Liquid: {liquid}\n" +
                $"Distance: {distance:0.00} m\n" +
                $"Thickness: {liquidThicknessMultiplier:0.000}\n" +
                $"Threshold: {threshold:0.00}\n" +
                $"Floor: {floor}\n" +
                $"Wall: {wall}\n" +
                $"Light: {light}\n" +
                $"ROI: {roiStatus}\n" +
                $"Output Y: {ResolveOutputYStatus()}\n" +
                $"Output: {ResolveOutputInterpretationStatus()}\n" +
                $"Input: {ResolveInputPreprocessStatus()}\n" +
                $"Expected: {expectedStatus}\n" +
                $"ONNX: {detectorStatus}\n" +
                runtimeError +
                $"Backend: {backend}";
        }
        if (sweepText.gameObject.activeSelf) {
            sweepText.text = ResolveSweepSummaryForUi();
        }

        SetExpectedLiquidBox(hasExpectedBounds ? expectedBounds : null);

        RobotViewSegmentationResult result = detector != null ? detector.LatestResult : null;
        if (result == null) {
            resultText.text =
                "ONNX Result\n" +
                "Press R to run one inference.\n" +
                "Accepted: -\n" +
                "Confidence: -\n" +
                $"Error: {ResolveRuntimeErrorValueForUi()}\n" +
                "Mask area: -\n" +
                "BBox: -";
            SetAcceptedBox(null);
            SetMaskOverlay(null);
            return;
        }

        float area = result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f;
        Rect rect = result.normalizedBounds;
        Rect rawRect = result.rawNormalizedBounds;
        string rawBounds = result.hasRawCandidate
            ? $"x {rawRect.x:0.00}, y {rawRect.y:0.00}, w {rawRect.width:0.00}, h {rawRect.height:0.00}"
            : "-";
        RectMatchStats rawMatch = result.hasRawCandidate && hasExpectedBounds
            ? CalculateRectMatchStats(rawRect, expectedBounds)
            : default;
        string rawMatchText = result.hasRawCandidate && hasExpectedBounds
            ? $"IoU {rawMatch.iou:P0}, cov {rawMatch.expectedCoverage:P0}, prec {rawMatch.candidatePrecision:P0}"
            : "-";
        string rawNoiseNote = !result.HasLiquid && area > 0f
            ? "Raw noise rejected"
            : "-";
        resultText.text =
            $"ONNX Result\n" +
            $"Accepted: {(result.HasLiquid ? "YES" : "NO")}\n" +
            $"Status: {result.detectionStatus}\n" +
            $"Confidence: {result.confidence:P0}\n" +
            $"Mask area: {area:P2}\n" +
            $"Min accepted area: {ResolveMinAcceptedArea():P2}\n" +
            $"BBox: x {rect.x:0.00}, y {rect.y:0.00}, w {rect.width:0.00}, h {rect.height:0.00}\n" +
            $"Raw BBox: {rawBounds}\n" +
            $"Raw match: {rawMatchText}\n" +
            $"Reject: {ResolveRawRejectionReason(result)}\n" +
            $"Error: {ResolveRuntimeErrorValueForUi()}\n" +
            $"Raw overlay: {(showRawMaskOverlay ? "ON" : "OFF")}, GT mask: {(showGroundTruthMaskOverlay ? "ON" : "OFF")}, {rawNoiseNote}\n" +
            $"Runs: {detector.SuccessfulInferenceCount}/{detector.TotalInferenceCount}, FPS {detector.LastInferenceFps:0.0}";

        SetAcceptedBox(result.HasLiquid ? result.normalizedBounds : null);
        SetMaskOverlay(result.maskTexture);

        if (showGroundTruthMaskOverlay && robotCamera != null && robotViewTexture != null) {
            Texture2D gtMask = groundTruthMaskRenderer.Render(robotCamera, robotViewTexture.width, robotViewTexture.height);
            SetGroundTruthMaskOverlay(gtMask);
        } else {
            SetGroundTruthMaskOverlay(null);
        }
    }

    void RefreshRoiOverlay()
    {
        if (roiBoundaryLine == null || roiBoundaryLabel == null) {
            return;
        }

        bool showRoi = runtimeConfig != null
            && runtimeConfig.useRoiLetterboxPreprocessing
            && runtimeConfig.roiTopRemoveRatio > 0f;
        roiBoundaryLine.gameObject.SetActive(showRoi);
        roiBoundaryLabel.gameObject.SetActive(showRoi);
        if (!showRoi) {
            return;
        }

        float visibleHeight = 1f - Mathf.Clamp01(runtimeConfig.roiTopRemoveRatio);
        roiBoundaryLine.anchorMin = new Vector2(0f, visibleHeight);
        roiBoundaryLine.anchorMax = new Vector2(1f, visibleHeight);
        roiBoundaryLine.offsetMin = new Vector2(0f, -1f);
        roiBoundaryLine.offsetMax = new Vector2(0f, 1f);

        roiBoundaryLabel.text = $"ONNX ROI: bottom {visibleHeight:P0}";
        roiBoundaryLabel.rectTransform.anchorMin = new Vector2(0f, visibleHeight);
        roiBoundaryLabel.rectTransform.anchorMax = new Vector2(1f, visibleHeight);
        roiBoundaryLabel.rectTransform.offsetMin = new Vector2(8f, 4f);
        roiBoundaryLabel.rectTransform.offsetMax = new Vector2(-8f, 24f);
    }

    void SetAcceptedBox(Rect? normalizedBounds)
    {
        if (acceptedBox == null) {
            return;
        }

        if (!normalizedBounds.HasValue) {
            acceptedBox.gameObject.SetActive(false);
            return;
        }

        ApplyNormalizedRect(acceptedBox, normalizedBounds.Value);
        acceptedBox.gameObject.SetActive(true);
    }

    void SetExpectedLiquidBox(Rect? normalizedBounds)
    {
        if (expectedLiquidBox == null) {
            return;
        }

        if (!showExpectedLiquidBox || !normalizedBounds.HasValue) {
            expectedLiquidBox.gameObject.SetActive(false);
            return;
        }

        ApplyNormalizedRect(expectedLiquidBox, normalizedBounds.Value);
        expectedLiquidBox.gameObject.SetActive(true);
    }

    void SetMaskOverlay(Texture texture)
    {
        if (maskOverlayImage == null) {
            return;
        }

        maskOverlayImage.texture = texture;
        maskOverlayImage.enabled = showRawMaskOverlay && texture != null;
    }

    string ResolveLiquidLabel()
    {
        if (liquidLabels != null && liquidIndex >= 0 && liquidIndex < liquidLabels.Length) {
            return liquidLabels[liquidIndex];
        }

        return liquidPrefabs != null && liquidIndex >= 0 && liquidIndex < liquidPrefabs.Length && liquidPrefabs[liquidIndex] != null
            ? liquidPrefabs[liquidIndex].name
            : "-";
    }

    string ResolveFloorLabel()
    {
        if (floorLabels != null && floorIndex >= 0 && floorIndex < floorLabels.Length) {
            return floorLabels[floorIndex];
        }

        int texturedCount = floorMaterials != null ? floorMaterials.Length : 0;
        if (floorIndex >= texturedCount && includePlainFloorMaterials) {
            int plainIndex = floorIndex - texturedCount;
            return plainIndex switch {
                0 => "Plain Light Gray",
                1 => "Plain Warm Tan",
                2 => "Plain Cool Gray",
                _ => $"Plain {plainIndex + 1}"
            };
        }

        Material material = ResolveMaterialAt(floorMaterials, floorIndex);
        return material != null ? material.name : "-";
    }

    string ResolveWallLabel()
    {
        if (wallLabels != null && wallIndex >= 0 && wallIndex < wallLabels.Length) {
            return wallLabels[wallIndex];
        }

        Material material = ResolveMaterialAt(wallMaterials, wallIndex);
        if (material != null) {
            return material.name;
        }

        return wallIndex.ToString();
    }

    string ResolveLightLabel()
    {
        if (lightLabels != null && lightIndex >= 0 && lightIndex < lightLabels.Length) {
            return lightLabels[lightIndex];
        }

        return lightIndex.ToString();
    }

    string ResolveRoiStatus()
    {
        if (runtimeConfig == null || !runtimeConfig.useRoiLetterboxPreprocessing || runtimeConfig.roiTopRemoveRatio <= 0f) {
            return "OFF / full frame";
        }

        float visibleHeight = 1f - Mathf.Clamp01(runtimeConfig.roiTopRemoveRatio);
        return $"ON / bottom {visibleHeight:P0}";
    }

    string ResolveOutputYStatus()
    {
        return runtimeConfig != null && runtimeConfig.flipVerticalOutput ? "flipped" : "normal";
    }

    string ResolveOutputInterpretationStatus()
    {
        if (runtimeConfig == null) {
            return "-";
        }

        string layout = runtimeConfig.autoDetectOutputLayout
            ? "auto"
            : runtimeConfig.outputChannelsFirst ? "NCHW" : "NHWC";
        string score = runtimeConfig.outputIsClassIndexMask
            ? "class-index"
            : runtimeConfig.outputIsLogits ? "logits" : "prob";
        string y = runtimeConfig.flipVerticalOutput ? "flipY" : "Y";
        return $"{layout} / cls {runtimeConfig.liquidClassIndex} / {score} / {y}";
    }

    string ResolveInputPreprocessStatus()
    {
        return runtimeConfig != null ? runtimeConfig.ResolveInputPreprocessLabel() : "-";
    }

    float ResolveProbabilityThreshold()
    {
        if (runtimeConfig != null) {
            return runtimeConfig.probabilityThreshold;
        }

        return segmentationConfig != null ? segmentationConfig.probabilityThreshold : 0f;
    }

    string ResolveRuntimeErrorForUi()
    {
        string error = ResolveRuntimeErrorValueForUi();
        return error == "-" ? string.Empty : $"Error: {error}\n";
    }

    string ResolveRuntimeErrorValueForUi()
    {
        if (detector == null || string.IsNullOrWhiteSpace(detector.LastRuntimeError)) {
            return "-";
        }

        string error = detector.LastRuntimeError.Trim();
        const int maxLength = 96;
        return error.Length <= maxLength ? error : error.Substring(0, maxLength - 3) + "...";
    }

    static string ResolveRawRejectionReason(RobotViewSegmentationResult result)
    {
        if (result == null || string.IsNullOrWhiteSpace(result.rawRejectionReason)) {
            return "-";
        }

        return result.rawRejectionReason;
    }

    string ResolveRoiFileLabel()
    {
        if (runtimeConfig == null || !runtimeConfig.useRoiLetterboxPreprocessing || runtimeConfig.roiTopRemoveRatio <= 0f) {
            return "full_frame";
        }

        return $"bottom_{Mathf.RoundToInt((1f - Mathf.Clamp01(runtimeConfig.roiTopRemoveRatio)) * 100f)}";
    }

    string ResolveOutputYFileLabel()
    {
        return runtimeConfig != null && runtimeConfig.flipVerticalOutput ? "flip_y" : "normal_y";
    }

    string ResolveInputPreprocessFileLabel()
    {
        if (runtimeConfig == null) {
            return "input_unknown";
        }

        string channel = runtimeConfig.inputChannelOrder == RobotViewSegmentationSentisConfig.InputChannelOrder.BGR ? "bgr" : "rgb";
        string value = runtimeConfig.inputValueMode switch {
            RobotViewSegmentationSentisConfig.InputValueMode.ZeroTo255 => "0_255",
            RobotViewSegmentationSentisConfig.InputValueMode.ImageNet => "imagenet",
            RobotViewSegmentationSentisConfig.InputValueMode.MinusOneToOne => "minus1_1",
            _ => "0_1"
        };
        return $"{channel}_{value}";
    }

    string ResolveSweepSummaryForUi()
    {
        string input = FirstLineOrDefault(preprocessSweepSummary, "Input sweep: not run");
        string output = FirstLineOrDefault(outputSweepSummary, "Output sweep: not run");
        return $"Sweep Summary\n{input}\n{output}";
    }

    static string FirstLineOrDefault(string text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) {
            return fallback;
        }

        int lineBreak = text.IndexOf('\n');
        return lineBreak >= 0 ? text.Substring(0, lineBreak) : text;
    }

    float ResolveMinAcceptedArea()
    {
        return runtimeConfig != null ? runtimeConfig.minLiquidPixelRatio : 0f;
    }

    bool TryGetExpectedLiquidBounds(out Rect normalizedBounds)
    {
        normalizedBounds = Rect.zero;
        if (useTrainImageMode) {
            return TryGetTrainMaskBounds(out normalizedBounds);
        }

        if (robotCamera == null || currentLiquid == null) {
            return false;
        }

        Renderer[] renderers = currentLiquid.GetComponentsInChildren<Renderer>(true);
        bool hasPoint = false;
        float minX = 1f;
        float minY = 1f;
        float maxX = 0f;
        float maxY = 0f;

        for (int i = 0; i < renderers.Length; i++) {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) {
                continue;
            }

            Bounds bounds = renderer.bounds;
            Vector3 center = bounds.center;
            Vector3 extents = bounds.extents;
            for (int x = -1; x <= 1; x += 2) {
                for (int y = -1; y <= 1; y += 2) {
                    for (int z = -1; z <= 1; z += 2) {
                        Vector3 world = center + Vector3.Scale(extents, new Vector3(x, y, z));
                        Vector3 viewport = robotCamera.WorldToViewportPoint(world);
                        if (viewport.z <= robotCamera.nearClipPlane) {
                            continue;
                        }

                        hasPoint = true;
                        minX = Mathf.Min(minX, viewport.x);
                        minY = Mathf.Min(minY, viewport.y);
                        maxX = Mathf.Max(maxX, viewport.x);
                        maxY = Mathf.Max(maxY, viewport.y);
                    }
                }
            }
        }

        if (!hasPoint) {
            return false;
        }

        minX = Mathf.Clamp01(minX);
        minY = Mathf.Clamp01(minY);
        maxX = Mathf.Clamp01(maxX);
        maxY = Mathf.Clamp01(maxY);
        if (maxX <= minX || maxY <= minY) {
            return false;
        }

        normalizedBounds = Rect.MinMaxRect(minX, minY, maxX, maxY);
        return true;
    }

    float CalculateRoiOverlap(Rect bounds)
    {
        float area = Mathf.Max(0f, bounds.width) * Mathf.Max(0f, bounds.height);
        if (area <= 0f) {
            return 0f;
        }

        float roiMaxY = runtimeConfig != null && runtimeConfig.useRoiLetterboxPreprocessing
            ? 1f - Mathf.Clamp01(runtimeConfig.roiTopRemoveRatio)
            : 1f;
        Rect roi = Rect.MinMaxRect(0f, 0f, 1f, Mathf.Clamp01(roiMaxY));
        float overlapMinX = Mathf.Max(bounds.xMin, roi.xMin);
        float overlapMinY = Mathf.Max(bounds.yMin, roi.yMin);
        float overlapMaxX = Mathf.Min(bounds.xMax, roi.xMax);
        float overlapMaxY = Mathf.Min(bounds.yMax, roi.yMax);
        float overlapArea = Mathf.Max(0f, overlapMaxX - overlapMinX) * Mathf.Max(0f, overlapMaxY - overlapMinY);
        return Mathf.Clamp01(overlapArea / area);
    }

    static RectMatchStats CalculateRectMatchStats(Rect candidate, Rect expected)
    {
        float candidateArea = Mathf.Max(0f, candidate.width) * Mathf.Max(0f, candidate.height);
        float expectedArea = Mathf.Max(0f, expected.width) * Mathf.Max(0f, expected.height);
        if (candidateArea <= 0f || expectedArea <= 0f) {
            return default;
        }

        float overlapMinX = Mathf.Max(candidate.xMin, expected.xMin);
        float overlapMinY = Mathf.Max(candidate.yMin, expected.yMin);
        float overlapMaxX = Mathf.Min(candidate.xMax, expected.xMax);
        float overlapMaxY = Mathf.Min(candidate.yMax, expected.yMax);
        float overlapArea = Mathf.Max(0f, overlapMaxX - overlapMinX) * Mathf.Max(0f, overlapMaxY - overlapMinY);
        float unionArea = Mathf.Max(0.0001f, candidateArea + expectedArea - overlapArea);

        return new RectMatchStats {
            expectedCoverage = Mathf.Clamp01(overlapArea / expectedArea),
            candidatePrecision = Mathf.Clamp01(overlapArea / candidateArea),
            iou = Mathf.Clamp01(overlapArea / unionArea)
        };
    }

    static void ApplyNormalizedRect(RectTransform target, Rect rect)
    {
        target.anchorMin = new Vector2(rect.xMin, rect.yMin);
        target.anchorMax = new Vector2(rect.xMax, rect.yMax);
        target.offsetMin = Vector2.zero;
        target.offsetMax = Vector2.zero;
    }

    static void AppendJsonString(System.Text.StringBuilder builder, string name, string value, bool appendComma)
    {
        builder.Append("  \"");
        builder.Append(EscapeJson(name));
        builder.Append("\": \"");
        builder.Append(EscapeJson(value));
        builder.Append('"');
        AppendJsonLineEnd(builder, appendComma);
    }

    static void AppendJsonNumber(System.Text.StringBuilder builder, string name, float value, bool appendComma)
    {
        builder.Append("  \"");
        builder.Append(EscapeJson(name));
        builder.Append("\": ");
        builder.Append(value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture));
        AppendJsonLineEnd(builder, appendComma);
    }

    static void AppendJsonBool(System.Text.StringBuilder builder, string name, bool value, bool appendComma)
    {
        builder.Append("  \"");
        builder.Append(EscapeJson(name));
        builder.Append("\": ");
        builder.Append(value ? "true" : "false");
        AppendJsonLineEnd(builder, appendComma);
    }

    static void AppendJsonRect(System.Text.StringBuilder builder, string name, Rect rect, bool appendComma)
    {
        builder.Append("  \"");
        builder.Append(EscapeJson(name));
        builder.Append("\": { ");
        AppendJsonRectValue(builder, "x", rect.x);
        builder.Append(", ");
        AppendJsonRectValue(builder, "y", rect.y);
        builder.Append(", ");
        AppendJsonRectValue(builder, "w", rect.width);
        builder.Append(", ");
        AppendJsonRectValue(builder, "h", rect.height);
        builder.Append(" }");
        AppendJsonLineEnd(builder, appendComma);
    }

    static void AppendJsonRectValue(System.Text.StringBuilder builder, string name, float value)
    {
        builder.Append('"');
        builder.Append(name);
        builder.Append("\": ");
        builder.Append(value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture));
    }

    static void AppendJsonLineEnd(System.Text.StringBuilder builder, bool appendComma)
    {
        if (appendComma) {
            builder.Append(',');
        }

        builder.AppendLine();
    }

    static string EscapeJson(string value)
    {
        return string.IsNullOrEmpty(value)
            ? string.Empty
            : value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) {
            return;
        }

        GameObject eventSystemObject = new GameObject("EventSystem");
        eventSystemObject.AddComponent<EventSystem>();
        eventSystemObject.AddComponent<StandaloneInputModule>();
    }

    static Image CreatePanel(Transform parent, string name, Color color)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        Image image = obj.AddComponent<Image>();
        image.color = color;
        return image;
    }

    static RawImage CreateRawImage(Transform parent, string name, Texture texture, Color color)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RawImage image = obj.AddComponent<RawImage>();
        image.texture = texture;
        image.color = color;
        return image;
    }

    static Text CreateText(Transform parent, string name, string text, int size, FontStyle style, TextAnchor alignment)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        Text label = obj.AddComponent<Text>();
        label.text = text;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = size;
        label.fontStyle = style;
        label.alignment = alignment;
        label.color = new Color(0.10f, 0.10f, 0.10f, 1f);
        return label;
    }

    static Button CreateButton(Transform parent, string label, Vector2 anchoredPosition, Vector2 size, UnityEngine.Events.UnityAction action)
    {
        GameObject obj = new GameObject(label);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 0f);
        rect.pivot = new Vector2(0f, 0f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        Image image = obj.AddComponent<Image>();
        image.color = new Color(0.94f, 0.94f, 0.92f, 1f);

        Button button = obj.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);

        Text text = CreateText(obj.transform, "Label", label, 14, FontStyle.Normal, TextAnchor.MiddleCenter);
        Stretch(text.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        return button;
    }

    static void CreateBorder(RectTransform parent, Color color, float thickness)
    {
        CreateBorderLine(parent, "Top", color, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero);
        CreateBorderLine(parent, "Bottom", color, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness));
        CreateBorderLine(parent, "Left", color, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f));
        CreateBorderLine(parent, "Right", color, new Vector2(1f, 0f), Vector2.one, new Vector2(-thickness, 0f), Vector2.zero);
    }

    static void CreateBorderLine(RectTransform parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        Image line = CreatePanel(parent, name, color);
        line.raycastTarget = false;
        Stretch(line.rectTransform, anchorMin, anchorMax, offsetMin, offsetMax);
    }

    static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    static void Anchor(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        Stretch(rect, anchorMin, anchorMax, offsetMin, offsetMax);
    }
}
