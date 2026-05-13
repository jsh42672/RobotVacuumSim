using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class RobotViewOnnxTestBench : MonoBehaviour
{
    [Header("Assets")]
    public RobotViewSegmentationSentisConfig segmentationConfig;
    public GameObject[] liquidPrefabs;
    public string[] liquidLabels = { "Water", "Milk", "Honey" };
    public Material[] floorMaterials;
    public string[] floorLabels = { "Interior Tiles", "Laminate", "Wood Plank", "Default" };

    [Header("Robot View")]
    public Vector2Int robotViewResolution = new Vector2Int(512, 512);
    public Vector3 cameraPosition = new Vector3(0f, 0.12f, -1.15f);
    public Vector3 cameraEulerAngles = new Vector3(18f, 0f, 0f);
    public float fieldOfView = 68f;
    public float nearClipPlane = 0.01f;
    public float farClipPlane = 6f;
    public bool generateMaskOverlay = true;

    [Header("Test Values")]
    public float[] testDistances = { 0.55f, 0.85f, 1.15f, 1.55f, 2.1f };
    public float liquidYOffset = 0.004f;
    public float liquidScaleMultiplier = 1.15f;
    public int defaultLiquidIndex;
    public int defaultDistanceIndex = 2;
    public int defaultFloorIndex = 1;
    public int defaultLightIndex = 1;

    [Header("Lighting")]
    public float[] lightIntensities = { 0.35f, 1.3f, 2.6f };
    public float[] ambientIntensities = { 0.08f, 0.42f, 0.95f };
    public string[] lightLabels = { "Dark", "Normal", "Bright" };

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
    RectTransform viewDebugOverlay;
    RectTransform expectedLiquidBox;
    RectTransform acceptedBox;
    RectTransform roiBoundaryLine;
    Text roiBoundaryLabel;
    Text statusText;
    Text resultText;
    Text hintText;

    int liquidIndex;
    int distanceIndex;
    int floorIndex;
    int lightIndex;
    float nextUiRefreshTime;
    bool showRawMaskOverlay = true;
    bool showExpectedLiquidBox = true;

    void Start()
    {
        liquidIndex = Mathf.Clamp(defaultLiquidIndex, 0, Mathf.Max(0, liquidPrefabs.Length - 1));
        distanceIndex = Mathf.Clamp(defaultDistanceIndex, 0, Mathf.Max(0, testDistances.Length - 1));
        floorIndex = Mathf.Clamp(defaultFloorIndex, 0, Mathf.Max(0, floorMaterials.Length - 1));
        lightIndex = Mathf.Clamp(defaultLightIndex, 0, Mathf.Max(0, lightIntensities.Length - 1));

        BuildWorld();
        BuildRobotCameraAndDetector();
        BuildUi();
        ApplyFloor();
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

        if (Input.GetKeyDown(KeyCode.I)) {
            SaveOnnxInputPng();
        }

        if (Input.GetKeyDown(KeyCode.M)) {
            ToggleRawMaskOverlay();
        }

        if (Input.GetKeyDown(KeyCode.G)) {
            ToggleExpectedLiquidBox();
        }

        if (Input.GetKeyDown(KeyCode.T)) {
            ToggleRoiPreprocessing();
        }

        if (Input.GetKeyDown(KeyCode.Alpha1)) SetLiquid(0);
        if (Input.GetKeyDown(KeyCode.Alpha2)) SetLiquid(1);
        if (Input.GetKeyDown(KeyCode.Alpha3)) SetLiquid(2);
        if (Input.GetKeyDown(KeyCode.Q)) StepDistance(-1);
        if (Input.GetKeyDown(KeyCode.E)) StepDistance(1);
        if (Input.GetKeyDown(KeyCode.F)) StepFloor();
        if (Input.GetKeyDown(KeyCode.L)) StepLight();

        if (Time.unscaledTime >= nextUiRefreshTime) {
            RefreshUi(false);
            nextUiRefreshTime = Time.unscaledTime + 0.1f;
        }
    }

    void OnDestroy()
    {
        if (robotViewTexture != null) {
            robotViewTexture.Release();
            Destroy(robotViewTexture);
        }

        if (runtimeConfig != null) {
            Destroy(runtimeConfig);
        }
    }

    void BuildWorld()
    {
        floorObject = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floorObject.name = "ONNX_Test_Floor";
        floorObject.transform.position = Vector3.zero;
        floorObject.transform.localScale = new Vector3(0.7f, 1f, 0.7f);

        backWallObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        backWallObject.name = "ONNX_Test_BackWall";
        backWallObject.transform.position = new Vector3(0f, 0.75f, 3.2f);
        backWallObject.transform.localScale = new Vector3(7f, 1.5f, 0.08f);
        Renderer wallRenderer = backWallObject.GetComponent<Renderer>();
        if (wallRenderer != null) {
            wallRenderer.material = new Material(Shader.Find("Universal Render Pipeline/Lit")) {
                color = new Color(0.28f, 0.25f, 0.22f, 1f)
            };
        }

        GameObject lightObject = new GameObject("ONNX_Test_DirectionalLight");
        directionalLight = lightObject.AddComponent<Light>();
        directionalLight.type = LightType.Directional;
        directionalLight.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

        GameObject mainCameraObject = new GameObject("ONNX_Test_MainCamera");
        Camera mainCamera = mainCameraObject.AddComponent<Camera>();
        mainCamera.transform.position = new Vector3(0f, 4.6f, -4.6f);
        mainCamera.transform.rotation = Quaternion.Euler(56f, 0f, 0f);
        mainCamera.clearFlags = CameraClearFlags.SolidColor;
        mainCamera.backgroundColor = new Color(0.85f, 0.86f, 0.86f, 1f);
    }

    void BuildRobotCameraAndDetector()
    {
        robotViewTexture = new RenderTexture(
            Mathf.Max(32, robotViewResolution.x),
            Mathf.Max(32, robotViewResolution.y),
            24,
            RenderTextureFormat.ARGB32);
        robotViewTexture.name = "RobotView_ONNX_Test_512";
        robotViewTexture.antiAliasing = 1;
        robotViewTexture.Create();

        GameObject cameraObject = new GameObject("ONNX_Test_RobotCamera");
        cameraObject.transform.position = cameraPosition;
        cameraObject.transform.eulerAngles = cameraEulerAngles;

        robotCamera = cameraObject.AddComponent<Camera>();
        robotCamera.targetTexture = robotViewTexture;
        robotCamera.fieldOfView = fieldOfView;
        robotCamera.nearClipPlane = nearClipPlane;
        robotCamera.farClipPlane = farClipPlane;
        robotCamera.clearFlags = CameraClearFlags.SolidColor;
        robotCamera.backgroundColor = Color.black;

        robotDownCamera = cameraObject.AddComponent<RobotDownCameraController>();
        robotDownCamera.targetTexture = robotViewTexture;
        robotDownCamera.alignEveryFrame = false;
        robotDownCamera.driveTransformFromPoseFields = false;
        robotDownCamera.useCenteredDebugPose = false;
        robotDownCamera.fieldOfView = fieldOfView;
        robotDownCamera.nearClipPlane = nearClipPlane;
        robotDownCamera.farClipPlane = farClipPlane;
        robotDownCamera.ApplySettings();

        detector = cameraObject.AddComponent<RobotViewSegmentationSentisDetector>();
        detector.robotDownCamera = robotDownCamera;
        detector.runOnStart = false;
        detector.runContinuously = false;
        detector.inferenceInterval = 0.5f;
        detector.fallbackToCpuWhenGpuComputeFails = true;
    }

    void InitializeDetector()
    {
        if (segmentationConfig == null || detector == null) {
            return;
        }

        runtimeConfig = Instantiate(segmentationConfig);
        runtimeConfig.generateSourceResolutionMaskTexture = generateMaskOverlay;
        runtimeConfig.computeGroundTruthMetrics = false;
        detector.config = runtimeConfig;
        detector.SegmentationUpdated += _ => RefreshUi(true);
        detector.Initialize();
        detector.SetInferenceEnabled(true);
        RefreshRoiOverlay();
    }

    void BuildUi()
    {
        EnsureEventSystem();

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

        Text title = CreateText(root, "Title", "Robot View ONNX Test Scene", 22, FontStyle.Bold, TextAnchor.MiddleLeft);
        Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(26f, -64f), new Vector2(-26f, -18f));

        RectTransform viewPanel = CreatePanel(root, "RobotViewPanel", Color.white).rectTransform;
        Anchor(viewPanel, new Vector2(0f, 0f), new Vector2(0.72f, 1f), new Vector2(26f, 92f), new Vector2(-14f, -86f));

        robotViewImage = CreateRawImage(viewPanel, "RobotViewImage", robotViewTexture, Color.white);
        Stretch(robotViewImage.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));

        maskOverlayImage = CreateRawImage(viewPanel, "RawMaskOverlay", null, Color.white);
        Stretch(maskOverlayImage.rectTransform, Vector2.zero, Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));
        maskOverlayImage.raycastTarget = false;
        maskOverlayImage.enabled = false;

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

        statusText = CreateText(side, "Status", string.Empty, 16, FontStyle.Bold, TextAnchor.UpperLeft);
        Anchor(statusText.rectTransform, new Vector2(0f, 0.62f), Vector2.one, new Vector2(18f, 18f), new Vector2(-18f, -18f));

        resultText = CreateText(side, "Result", string.Empty, 15, FontStyle.Normal, TextAnchor.UpperLeft);
        Anchor(resultText.rectTransform, new Vector2(0f, 0.30f), new Vector2(1f, 0.62f), new Vector2(18f, 8f), new Vector2(-18f, -8f));

        RectTransform controls = new GameObject("Controls").AddComponent<RectTransform>();
        controls.SetParent(side, false);
        Anchor(controls, Vector2.zero, new Vector2(1f, 0.30f), new Vector2(18f, 18f), new Vector2(-18f, -8f));

        CreateButton(controls, "Run ONNX (R)", new Vector2(0f, 132f), new Vector2(132f, 34f), RunOnnxOnce);
        CreateButton(controls, "Continuous (C)", new Vector2(142f, 132f), new Vector2(132f, 34f), ToggleContinuousOnnx);
        CreateButton(controls, "Save PNG (S)", new Vector2(284f, 132f), new Vector2(118f, 34f), SaveRobotViewPng);
        CreateButton(controls, "Water (1)", new Vector2(0f, 88f), new Vector2(118f, 34f), () => SetLiquid(0));
        CreateButton(controls, "Milk (2)", new Vector2(128f, 88f), new Vector2(118f, 34f), () => SetLiquid(1));
        CreateButton(controls, "Honey (3)", new Vector2(256f, 88f), new Vector2(118f, 34f), () => SetLiquid(2));
        CreateButton(controls, "Near (Q)", new Vector2(0f, 44f), new Vector2(118f, 34f), () => StepDistance(-1));
        CreateButton(controls, "Far (E)", new Vector2(128f, 44f), new Vector2(118f, 34f), () => StepDistance(1));
        CreateButton(controls, "Floor (F)", new Vector2(256f, 44f), new Vector2(118f, 34f), StepFloor);
        CreateButton(controls, "Light (L)", new Vector2(0f, 0f), new Vector2(118f, 34f), StepLight);
        CreateButton(controls, "ROI (T)", new Vector2(128f, 0f), new Vector2(118f, 34f), ToggleRoiPreprocessing);
        CreateButton(controls, "Input PNG (I)", new Vector2(256f, 0f), new Vector2(132f, 34f), SaveOnnxInputPng);

        hintText = CreateText(root, "Hints", "Keys: R run once, C continuous, M raw mask on/off, G expected box, T ROI on/off, I save ONNX input, 1/2/3 liquid, Q/E distance, F floor, L light, S save 512 PNG", 14, FontStyle.Normal, TextAnchor.MiddleLeft);
        Anchor(hintText.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(26f, 18f), new Vector2(-26f, 64f));
        RefreshRoiOverlay();
    }

    void SetLiquid(int index)
    {
        if (liquidPrefabs == null || liquidPrefabs.Length == 0) {
            return;
        }

        liquidIndex = Mathf.Clamp(index, 0, liquidPrefabs.Length - 1);
        SpawnCurrentLiquid();
        RefreshUi(true);
    }

    void StepDistance(int direction)
    {
        if (testDistances == null || testDistances.Length == 0) {
            return;
        }

        distanceIndex = Mathf.Clamp(distanceIndex + direction, 0, testDistances.Length - 1);
        SpawnCurrentLiquid();
        RefreshUi(true);
    }

    void StepFloor()
    {
        if (floorMaterials == null || floorMaterials.Length == 0) {
            return;
        }

        floorIndex = (floorIndex + 1) % floorMaterials.Length;
        ApplyFloor();
        RefreshUi(true);
    }

    void StepLight()
    {
        if (lightIntensities == null || lightIntensities.Length == 0) {
            return;
        }

        lightIndex = (lightIndex + 1) % lightIntensities.Length;
        ApplyLighting();
        RefreshUi(true);
    }

    void SpawnCurrentLiquid()
    {
        if (currentLiquid != null) {
            Destroy(currentLiquid);
            currentLiquid = null;
        }

        if (liquidPrefabs == null || liquidPrefabs.Length == 0 || liquidPrefabs[liquidIndex] == null) {
            return;
        }

        float distance = testDistances != null && testDistances.Length > 0 ? testDistances[distanceIndex] : 1.15f;
        Vector3 position = new Vector3(0f, liquidYOffset, cameraPosition.z + distance);
        currentLiquid = Instantiate(liquidPrefabs[liquidIndex], position, Quaternion.identity);
        currentLiquid.name = $"ONNX_Test_{ResolveLiquidLabel()}";
        currentLiquid.tag = "Liquid";
        currentLiquid.transform.localScale *= liquidScaleMultiplier;
        ApplyLiquidLightingProperties();
    }

    void ApplyFloor()
    {
        if (floorObject == null || floorMaterials == null || floorMaterials.Length == 0) {
            return;
        }

        Renderer floorRenderer = floorObject.GetComponent<Renderer>();
        if (floorRenderer != null) {
            floorRenderer.sharedMaterial = floorMaterials[Mathf.Clamp(floorIndex, 0, floorMaterials.Length - 1)];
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
        float exposure = Mathf.Lerp(0.36f, 1f, Mathf.InverseLerp(0.35f, 2.6f, lightIntensities[index]));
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
        detector.RunInference();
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

    void ToggleRawMaskOverlay()
    {
        showRawMaskOverlay = !showRawMaskOverlay;
        RefreshUi(true);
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
        string file = Path.Combine(folder, $"robot_view_onnx_test_{System.DateTime.Now:yyyyMMdd_HHmmss}.png");
        SaveRenderTexturePng(robotViewTexture, file);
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
        string file = Path.Combine(folder, $"onnx_input_{ResolveRoiFileLabel()}_{System.DateTime.Now:yyyyMMdd_HHmmss}.png");
        SaveRenderTexturePng(inputTexture, file);
        Debug.Log($"[ONNX Test] Saved ONNX input PNG: {file}");
    }

    static void SaveRenderTexturePng(RenderTexture texture, string file)
    {
        if (texture == null || string.IsNullOrEmpty(file)) {
            return;
        }

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = texture;
        Texture2D image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0f, 0f, texture.width, texture.height), 0, 0);
        image.Apply();
        RenderTexture.active = previous;

        File.WriteAllBytes(file, image.EncodeToPNG());
        Destroy(image);
    }

    void RefreshUi(bool force)
    {
        if (statusText == null || resultText == null) {
            return;
        }

        string liquid = ResolveLiquidLabel();
        string floor = ResolveFloorLabel();
        string light = ResolveLightLabel();
        float distance = testDistances != null && testDistances.Length > 0 ? testDistances[distanceIndex] : 0f;
        string detectorStatus = detector != null ? detector.LastRuntimeStatus : "No detector";
        string backend = detector != null ? detector.ActiveBackendLabel : "-";
        string roiStatus = ResolveRoiStatus();
        Rect expectedBounds;
        bool hasExpectedBounds = TryGetExpectedLiquidBounds(out expectedBounds);
        string expectedStatus = hasExpectedBounds
            ? $"{expectedBounds.width * expectedBounds.height:P2}, ROI {CalculateRoiOverlap(expectedBounds):P0}"
            : "-";

        statusText.text =
            $"Scene State\n" +
            $"Liquid: {liquid}\n" +
            $"Distance: {distance:0.00} m\n" +
            $"Floor: {floor}\n" +
            $"Light: {light}\n" +
            $"ROI: {roiStatus}\n" +
            $"Expected: {expectedStatus}\n" +
            $"ONNX: {detectorStatus}\n" +
            $"Backend: {backend}";

        SetExpectedLiquidBox(hasExpectedBounds ? expectedBounds : null);

        RobotViewSegmentationResult result = detector != null ? detector.LatestResult : null;
        if (result == null) {
            resultText.text =
                "ONNX Result\n" +
                "Press R to run one inference.\n" +
                "Accepted: -\n" +
                "Confidence: -\n" +
                "Mask area: -\n" +
                "BBox: -";
            SetAcceptedBox(null);
            SetMaskOverlay(null);
            return;
        }

        float area = result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f;
        Rect rect = result.normalizedBounds;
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
            $"Raw overlay: {(showRawMaskOverlay ? "ON" : "OFF")}, {rawNoiseNote}\n" +
            $"Runs: {detector.SuccessfulInferenceCount}/{detector.TotalInferenceCount}, FPS {detector.LastInferenceFps:0.0}";

        SetAcceptedBox(result.HasLiquid ? result.normalizedBounds : null);
        SetMaskOverlay(result.maskTexture);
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

        return floorMaterials != null && floorIndex >= 0 && floorIndex < floorMaterials.Length && floorMaterials[floorIndex] != null
            ? floorMaterials[floorIndex].name
            : "-";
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

    string ResolveRoiFileLabel()
    {
        if (runtimeConfig == null || !runtimeConfig.useRoiLetterboxPreprocessing || runtimeConfig.roiTopRemoveRatio <= 0f) {
            return "full_frame";
        }

        return $"bottom_{Mathf.RoundToInt((1f - Mathf.Clamp01(runtimeConfig.roiTopRemoveRatio)) * 100f)}";
    }

    float ResolveMinAcceptedArea()
    {
        return runtimeConfig != null ? runtimeConfig.minLiquidPixelRatio : 0f;
    }

    bool TryGetExpectedLiquidBounds(out Rect normalizedBounds)
    {
        normalizedBounds = Rect.zero;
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

    static void ApplyNormalizedRect(RectTransform target, Rect rect)
    {
        target.anchorMin = new Vector2(rect.xMin, rect.yMin);
        target.anchorMax = new Vector2(rect.xMax, rect.yMax);
        target.offsetMin = Vector2.zero;
        target.offsetMax = Vector2.zero;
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
