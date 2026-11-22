using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class OnnxLiquidDetectionSmokeRunner : MonoBehaviour
{
    [Serializable]
    public struct SmokePose
    {
        public string label;
        public Vector3 position;
        public Vector3 eulerAngles;
        public Vector3 scale;
        public bool disableLiquid;
    }

    public struct SmokeResultRow
    {
        public string modelSlot;
        public string positionLabel;
        public bool hasRawCandidate;
        public bool acceptedDetection;
        public string detectionStatus;
        public string rawRejectionReason;
        public float confidence;
        public float rawConfidence;
        public float rawLiquidPixelRatio;
        public float precision;
        public float recall;
        public float f1Score;
        public float meanIou;
        public float probabilityThreshold;
        public float minLiquidPixelRatio;
        public string rgbPath;
        public string gtMaskPath;
        public string rawCandidateMaskPath;
        public string predictionMaskPath;
        public Vector3 liquidWorldPosition;
        public OnnxSmokePoseMeasurement poseMeasurement;
        public float liquidYawDegrees;
        public Vector3 liquidScale;

        public string ToCsvLine()
        {
            return string.Join(",",
                Escape(modelSlot),
                Escape(positionLabel),
                hasRawCandidate.ToString(CultureInfo.InvariantCulture),
                acceptedDetection.ToString(CultureInfo.InvariantCulture),
                Escape(detectionStatus),
                Escape(rawRejectionReason),
                Format(confidence),
                Format(rawConfidence),
                Format(rawLiquidPixelRatio),
                Format(precision),
                Format(recall),
                Format(f1Score),
                Format(meanIou),
                Format(probabilityThreshold),
                Format(minLiquidPixelRatio),
                Format(liquidWorldPosition.x),
                Format(liquidWorldPosition.y),
                Format(liquidWorldPosition.z),
                Format(poseMeasurement.cameraDistance),
                Format(poseMeasurement.viewportCenterX),
                Format(poseMeasurement.viewportCenterY),
                Format(poseMeasurement.centerError),
                Escape(FormatViewportBounds(poseMeasurement.viewportBounds)),
                Format(poseMeasurement.projectedArea),
                poseMeasurement.clippedByViewport.ToString(CultureInfo.InvariantCulture),
                Format(liquidYawDegrees),
                Format(liquidScale.x),
                Format(liquidScale.y),
                Format(liquidScale.z),
                Escape(rgbPath),
                Escape(gtMaskPath),
                Escape(rawCandidateMaskPath),
                Escape(predictionMaskPath));
        }
    }

    [Header("Scene References")]
    public RobotViewSegmentationSentisDetector detector;
    public RobotDownCameraController robotCamera;
    public Camera captureCamera;
    public Renderer floorRenderer;
    public GameObject liquidPrefab;

    [Header("Test Inputs")]
    public Material[] floorMaterials = Array.Empty<Material>();
    public SmokePose[] poses = {
        new SmokePose {
            label = "center_near",
            position = new Vector3(0f, 0.012f, -0.85f),
            eulerAngles = Vector3.zero,
            scale = new Vector3(0.6f, 1f, 0.6f)
        },
        new SmokePose {
            label = "center_mid",
            position = new Vector3(0f, 0.012f, -0.72f),
            eulerAngles = Vector3.zero,
            scale = new Vector3(0.6f, 1f, 0.6f)
        },
        new SmokePose {
            label = "left_mid",
            position = new Vector3(-0.1f, 0.012f, -0.72f),
            eulerAngles = new Vector3(0f, 25f, 0f),
            scale = new Vector3(0.6f, 1f, 0.6f)
        },
        new SmokePose {
            label = "right_mid",
            position = new Vector3(0.1f, 0.012f, -0.72f),
            eulerAngles = new Vector3(0f, -25f, 0f),
            scale = new Vector3(0.6f, 1f, 0.6f)
        },
        new SmokePose {
            label = "center_far",
            position = new Vector3(0f, 0.012f, -0.55f),
            eulerAngles = Vector3.zero,
            scale = new Vector3(0.6f, 1f, 0.6f)
        }
    };

    [Header("Run")]
    public bool runOnStart;
    [Min(0)] public int startFloorIndex;
    [Min(0)] public int maxFloorCount;
    [Min(0)] public int startModelSlotIndex;
    [Min(0)] public int maxModelSlotCount;
    [Min(0)] public int startPoseIndex;
    [Min(0)] public int maxPoseCount;
    public bool cloneConfigsForGtMetrics = true;
    public bool saveCaptures = true;
    public int captureResolution = 512;
    public string outputFolderName = "OnnxSmoke";
    public float poseSettleSeconds = 0.05f;
    public float inferenceTimeoutSeconds = 8f;
    public bool overrideMinLiquidPixelRatio;
    [Range(0f, 0.05f)] public float minLiquidPixelRatioOverride = 0.002f;

    private readonly RobotViewGroundTruthAnalyzer groundTruthAnalyzer = new RobotViewGroundTruthAnalyzer();
    private readonly List<SmokeResultRow> rows = new List<SmokeResultRow>();
    private GameObject liquidInstance;
    private Vector3 liquidBaseScale = Vector3.one;
    private Coroutine runRoutine;

    void Start()
    {
        if (runOnStart) {
            RunAllFromContextMenu();
        }
    }

    void OnDestroy()
    {
        groundTruthAnalyzer.Dispose();
    }

    [ContextMenu("Run ONNX Liquid Detection Smoke Test")]
    public void RunAllFromContextMenu()
    {
        if (runRoutine != null) {
            StopCoroutine(runRoutine);
        }

        runRoutine = StartCoroutine(RunAll());
    }

    public IEnumerator RunAll()
    {
        if (!ResolveReferences()) {
            yield break;
        }

        PrepareCamera();
        PrepareDetector();
        EnsureLiquidInstance();

        string root = CreateRunFolder();
        rows.Clear();

        int slotCount = detector.modelSlots != null && detector.modelSlots.Length > 0
            ? detector.modelSlots.Length
            : 1;
        int floorCount = Mathf.Max(1, floorMaterials.Length);
        int[] floorIndices = ResolveSelectionIndices(floorCount, startFloorIndex, maxFloorCount);
        int[] slotIndices = ResolveSelectionIndices(slotCount, startModelSlotIndex, maxModelSlotCount);
        int[] poseIndices = ResolveSelectionIndices(poses.Length, startPoseIndex, maxPoseCount);

        foreach (int floorIndex in floorIndices) {
            ApplyFloorMaterial(floorIndex);

            foreach (int slotIndex in slotIndices) {
                if (detector.modelSlots != null && detector.modelSlots.Length > 0) {
                    if (!detector.SwitchModelSlot(slotIndex)) {
                        Debug.LogWarning($"[ONNX Smoke] Skip slot {slotIndex}: no valid config.");
                        continue;
                    }
                }

                yield return null;

                foreach (int poseIndex in poseIndices) {
                    SmokePose pose = poses[poseIndex];
                    ApplyPose(pose);
                    if (poseSettleSeconds > 0f) {
                        yield return new WaitForSeconds(poseSettleSeconds);
                    }
                    else {
                        yield return null;
                    }

                    yield return RunSingleCase(root, floorIndex, slotIndex, poseIndex, pose);
                }
            }
        }

        WriteCsv(Path.Combine(root, "result.csv"), rows);
        Debug.Log($"[ONNX Smoke] Finished {rows.Count} cases. CSV: {Path.Combine(root, "result.csv")}");
        runRoutine = null;
    }

    public static int[] ResolveSelectionIndices(int totalCount, int startIndex, int maxCount)
    {
        if (totalCount <= 0 || startIndex >= totalCount) {
            return Array.Empty<int>();
        }

        int first = Mathf.Max(0, startIndex);
        int count = maxCount <= 0
            ? totalCount - first
            : Mathf.Min(maxCount, totalCount - first);
        int[] indices = new int[count];
        for (int i = 0; i < count; i++) {
            indices[i] = first + i;
        }

        return indices;
    }

    IEnumerator RunSingleCase(string root, int floorIndex, int slotIndex, int poseIndex, SmokePose pose)
    {
        robotCamera.RenderNow();
        RobotViewAnalysisResult groundTruth = groundTruthAnalyzer.Analyze(captureCamera, robotCamera.targetTexture);

        int previousSuccessCount = detector.SuccessfulInferenceCount;
        detector.RunInference(groundTruth);

        float startTime = Time.realtimeSinceStartup;
        while (detector.IsExecutingInference && Time.realtimeSinceStartup - startTime < inferenceTimeoutSeconds) {
            yield return null;
        }

        while (detector.SuccessfulInferenceCount == previousSuccessCount
            && Time.realtimeSinceStartup - startTime < inferenceTimeoutSeconds) {
            yield return null;
        }

        RobotViewSegmentationResult result = detector.LatestResult;
        string caseName = BuildCaseName(floorIndex, slotIndex, poseIndex, pose.label);
        string rgbPath = string.Empty;
        string gtPath = string.Empty;
        string rawCandidatePath = string.Empty;
        string predPath = string.Empty;

        if (saveCaptures) {
            string captureRoot = Path.Combine(root, "captures");
            Directory.CreateDirectory(captureRoot);
            rgbPath = Path.Combine(captureRoot, caseName + "_rgb.png");
            gtPath = Path.Combine(captureRoot, caseName + "_gt_mask.png");
            rawCandidatePath = Path.Combine(captureRoot, caseName + "_raw_candidate_mask.png");
            predPath = Path.Combine(captureRoot, caseName + "_prediction_mask.png");
            SaveRenderTexturePng(robotCamera.targetTexture, rgbPath);
            SaveTexturePng(groundTruth != null ? groundTruth.maskTexture : null, gtPath);
            SaveTexturePng(result != null ? result.rawCandidateMaskTexture : null, rawCandidatePath);
            SaveTexturePng(detector.LatestResultMaskSnapshot, predPath);
        }

        SmokeResultRow row = BuildRow(result, pose, GetSlotLabel(slotIndex), rgbPath, gtPath, rawCandidatePath, predPath);
        rows.Add(row);

        Debug.Log(
            $"[ONNX Smoke] {row.modelSlot}/{row.positionLabel} raw={row.hasRawCandidate} " +
            $"accepted={row.acceptedDetection} status={row.detectionStatus} " +
            $"recall={row.recall:0.###} f1={row.f1Score:0.###} reject={row.rawRejectionReason}");
    }

    SmokeResultRow BuildRow(
        RobotViewSegmentationResult result,
        SmokePose pose,
        string slotLabel,
        string rgbPath,
        string gtPath,
        string rawCandidatePath,
        string predPath)
    {
        RobotViewSegmentationMetrics metrics = result != null && result.metrics != null
            ? result.metrics
            : new RobotViewSegmentationMetrics();
        RobotViewSegmentationSentisConfig activeConfig = detector != null ? detector.config : null;
        OnnxSmokePoseMeasurement poseMeasurement = default;
        if (liquidInstance != null
            && TryGetCombinedRendererBounds(liquidInstance, out Bounds liquidBounds)) {
            OnnxSmokePoseMeasurement.TryMeasure(captureCamera, liquidBounds, out poseMeasurement);
        }

        return new SmokeResultRow {
            modelSlot = slotLabel,
            positionLabel = pose.label,
            hasRawCandidate = result != null && result.hasRawCandidate,
            acceptedDetection = result != null && result.HasLiquid,
            detectionStatus = result != null ? result.detectionStatus : "NoResult",
            rawRejectionReason = result != null ? result.rawRejectionReason : "no result",
            confidence = result != null ? result.confidence : 0f,
            rawConfidence = result != null ? result.rawConfidence : 0f,
            rawLiquidPixelRatio = result != null ? result.rawLiquidPixelRatio : 0f,
            precision = metrics.precision,
            recall = metrics.recall,
            f1Score = metrics.f1Score,
            meanIou = metrics.meanIou,
            probabilityThreshold = activeConfig != null ? activeConfig.probabilityThreshold : 0f,
            minLiquidPixelRatio = activeConfig != null ? activeConfig.minLiquidPixelRatio : 0f,
            rgbPath = NormalizePath(rgbPath),
            gtMaskPath = NormalizePath(gtPath),
            rawCandidateMaskPath = NormalizePath(rawCandidatePath),
            predictionMaskPath = NormalizePath(predPath),
            liquidWorldPosition = liquidInstance != null ? liquidInstance.transform.position : pose.position,
            poseMeasurement = poseMeasurement,
            liquidYawDegrees = liquidInstance != null ? liquidInstance.transform.eulerAngles.y : pose.eulerAngles.y,
            liquidScale = liquidInstance != null ? liquidInstance.transform.localScale : pose.scale
        };
    }

    bool ResolveReferences()
    {
        if (detector == null) {
            detector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        }

        if (robotCamera == null) {
            robotCamera = detector != null && detector.robotDownCamera != null
                ? detector.robotDownCamera
                : FindAnyObjectByType<RobotDownCameraController>();
        }

        if (captureCamera == null && robotCamera != null) {
            captureCamera = robotCamera.CaptureCamera;
        }

        if (detector == null || robotCamera == null || captureCamera == null) {
            Debug.LogError("[ONNX Smoke] Missing detector or robot camera.");
            return false;
        }

        return true;
    }

    void PrepareCamera()
    {
        robotCamera.ApplyDisplayTextureResolution(captureResolution);
        robotCamera.manualRenderOnlyInPlayMode = true;
        robotCamera.ApplySettings();
    }

    void PrepareDetector()
    {
        detector.robotDownCamera = robotCamera;
        detector.runOnStart = false;
        detector.runContinuously = false;
        detector.SetInferenceEnabled(true);

        if (cloneConfigsForGtMetrics && detector.modelSlots != null) {
            RobotViewSegmentationModelSlot[] clonedSlots = new RobotViewSegmentationModelSlot[detector.modelSlots.Length];
            for (int i = 0; i < detector.modelSlots.Length; i++) {
                clonedSlots[i] = detector.modelSlots[i];
                if (detector.modelSlots[i].config != null) {
                    RobotViewSegmentationSentisConfig clone = Instantiate(detector.modelSlots[i].config);
                    clone.name = detector.modelSlots[i].config.name + "_SmokeRuntime";
                    clone.computeGroundTruthMetrics = true;
                    clone.requireGroundTruthCoverage = false;
                    clone.generateRawCandidateMaskTexture = true;
                    if (overrideMinLiquidPixelRatio) {
                        clone.minLiquidPixelRatio = Mathf.Max(0f, minLiquidPixelRatioOverride);
                    }
                    clonedSlots[i].config = clone;
                }
            }

            detector.modelSlots = clonedSlots;
        }

        if (detector.activeSlotIndex < 0 && detector.modelSlots != null && detector.modelSlots.Length > 0) {
            detector.activeSlotIndex = 0;
        }

        detector.Initialize();
    }

    void EnsureLiquidInstance()
    {
        if (liquidInstance != null) {
            return;
        }

        liquidInstance = FindPreviewLiquid();
        if (liquidInstance != null) {
            liquidBaseScale = liquidPrefab != null
                ? liquidPrefab.transform.localScale
                : liquidInstance.transform.localScale;
        }
        else if (liquidPrefab != null) {
            liquidInstance = Instantiate(liquidPrefab);
            liquidInstance.name = "SmokeTest_Liquid";
            liquidBaseScale = liquidInstance.transform.localScale;
        }
        else {
            liquidInstance = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            liquidInstance.name = "SmokeTest_Liquid_Fallback";
            liquidInstance.transform.localScale = new Vector3(0.28f, 0.004f, 0.18f);
            liquidBaseScale = liquidInstance.transform.localScale;
        }

        TrySetTag(liquidInstance, "Liquid");
    }

    public static GameObject FindPreviewLiquid()
    {
        return GameObject.Find("SmokeTest_Liquid_Preview");
    }

    void ApplyPose(SmokePose pose)
    {
        EnsureLiquidInstance();
        liquidInstance.SetActive(!pose.disableLiquid);
        liquidInstance.transform.position = pose.position;
        liquidInstance.transform.eulerAngles = pose.eulerAngles;
        if (pose.scale != Vector3.zero) {
            liquidInstance.transform.localScale = new Vector3(
                liquidBaseScale.x * pose.scale.x,
                liquidBaseScale.y * pose.scale.y,
                liquidBaseScale.z * pose.scale.z);
        }
        groundTruthAnalyzer.InvalidateLiquidCache();
    }

    void ApplyFloorMaterial(int floorIndex)
    {
        if (floorRenderer == null || floorMaterials == null || floorMaterials.Length == 0) {
            return;
        }

        floorRenderer.sharedMaterial = floorMaterials[Mathf.Clamp(floorIndex, 0, floorMaterials.Length - 1)];
    }

    string GetSlotLabel(int slotIndex)
    {
        if (detector.modelSlots == null || slotIndex < 0 || slotIndex >= detector.modelSlots.Length) {
            return detector.config != null ? detector.config.name : "SingleConfig";
        }

        string label = detector.modelSlots[slotIndex].label;
        if (!string.IsNullOrWhiteSpace(label)) {
            return label;
        }

        return detector.modelSlots[slotIndex].config != null
            ? detector.modelSlots[slotIndex].config.name
            : $"Slot_{slotIndex}";
    }

    string CreateRunFolder()
    {
        string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        string root = Path.Combine(Application.persistentDataPath, outputFolderName, stamp);
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "captures"));
        return root;
    }

    static string BuildCaseName(int floorIndex, int slotIndex, int poseIndex, string poseLabel)
    {
        return $"floor{floorIndex:00}_slot{slotIndex:00}_pose{poseIndex:00}_{SanitizeFileName(poseLabel)}";
    }

    public static string BuildCsvHeader()
    {
        return "model_slot,position_label,has_raw_candidate,accepted_detection,detection_status,raw_rejection_reason," +
               "confidence,raw_confidence,raw_liquid_pixel_ratio,gt_precision,gt_recall,gt_f1_score,gt_miou," +
               "probability_threshold,min_liquid_pixel_ratio," +
               "liquid_world_x,liquid_world_y,liquid_world_z,camera_distance,viewport_center_x,viewport_center_y," +
               "viewport_center_error,viewport_bounds,projected_area,clipped_by_viewport,liquid_yaw_degrees," +
               "liquid_scale_x,liquid_scale_y,liquid_scale_z,capture_rgb_path,capture_gt_mask_path," +
               "capture_raw_candidate_mask_path,capture_prediction_path";
    }

    static bool TryGetCombinedRendererBounds(GameObject root, out Bounds bounds)
    {
        bounds = default;
        if (root == null) {
            return false;
        }

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        for (int i = 0; i < renderers.Length; i++) {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled) {
                continue;
            }

            if (!hasBounds) {
                bounds = renderer.bounds;
                hasBounds = true;
            } else {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds;
    }

    static string FormatViewportBounds(Rect rect)
    {
        return string.Join(";", Format(rect.x), Format(rect.y), Format(rect.width), Format(rect.height));
    }

    static void WriteCsv(string path, List<SmokeResultRow> resultRows)
    {
        var builder = new StringBuilder();
        builder.AppendLine(BuildCsvHeader());
        for (int i = 0; i < resultRows.Count; i++) {
            builder.AppendLine(resultRows[i].ToCsvLine());
        }

        File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
    }

    static void SaveRenderTexturePng(RenderTexture source, string path)
    {
        if (source == null || string.IsNullOrWhiteSpace(path)) {
            return;
        }

        Texture2D texture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = source;
        texture.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
        texture.Apply(false, false);
        RenderTexture.active = previous;
        SaveTexturePng(texture, path);
        Destroy(texture);
    }

    static void SaveTexturePng(Texture2D texture, string path)
    {
        if (texture == null || string.IsNullOrWhiteSpace(path)) {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, texture.EncodeToPNG());
    }

    static void TrySetTag(GameObject go, string tag)
    {
        try {
            go.tag = tag;
        }
        catch (UnityException) {
            Debug.LogWarning($"[ONNX Smoke] Tag '{tag}' is missing. Ground-truth analyzer needs this tag.");
        }
    }

    static string Format(float value)
    {
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    static string Escape(string value)
    {
        value ??= string.Empty;
        if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static string NormalizePath(string path)
    {
        return string.IsNullOrWhiteSpace(path) ? string.Empty : path.Replace('\\', '/');
    }

    static string SanitizeFileName(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) {
            return "case";
        }

        foreach (char c in Path.GetInvalidFileNameChars()) {
            text = text.Replace(c, '_');
        }

        return text.Replace(' ', '_');
    }
}
