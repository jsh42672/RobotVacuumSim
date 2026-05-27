using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class SegFormerThresholdMinRatioMatrixRunner
{
    const string ScenePath = "Assets/Scenes/RobotViewSegFormerUnityScene.unity";
    const string TriggerFilePath = "Library/SegFormerBenchReports/threshold_minratio_matrix.pending";
    const string ReportDirectory = "Library/SegFormerBenchReports";

    static Session session;

    [Serializable]
    sealed class ScenarioCase
    {
        public string name;
        public int floorIndex;
        public int liquidIndex;
        public int distanceIndex;
        public bool spawnLiquid;
    }

    [Serializable]
    sealed class MatrixResult
    {
        public string scenarioName;
        public string floor;
        public string liquid;
        public bool spawnLiquid;
        public float distanceMeters;
        public float probabilityThreshold;
        public float minLiquidPixelRatio;
        public bool accepted;
        public string status;
        public float confidence;
        public float rawArea;
        public float acceptedArea;
        public float rawIou;
        public float rawCoverage;
        public float rawPrecision;
        public string rejection;
    }

    [Serializable]
    sealed class MatrixReport
    {
        public string generatedAt;
        public string scene;
        public string model;
        public List<MatrixResult> results = new List<MatrixResult>();
    }

    sealed class Session
    {
        readonly ScenarioCase[] scenarios = {
            new ScenarioCase { name = "default_near_no_liquid", floorIndex = 3, liquidIndex = 0, distanceIndex = 0, spawnLiquid = false },
            new ScenarioCase { name = "wood_near_no_liquid", floorIndex = 2, liquidIndex = 0, distanceIndex = 0, spawnLiquid = false },
            new ScenarioCase { name = "default_near_water", floorIndex = 3, liquidIndex = 0, distanceIndex = 0, spawnLiquid = true },
            new ScenarioCase { name = "default_mid_water", floorIndex = 3, liquidIndex = 0, distanceIndex = 2, spawnLiquid = true },
            new ScenarioCase { name = "wood_near_water", floorIndex = 2, liquidIndex = 0, distanceIndex = 0, spawnLiquid = true }
        };

        readonly float[] thresholds = { 0.50f, 0.52f, 0.54f, 0.55f, 0.58f };
        readonly float[] minRatios = { 0.0005f, 0.0010f, 0.0020f, 0.0030f, 0.0060f };
        readonly BindingFlags instanceNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly MatrixReport report = new MatrixReport();

        RobotViewOnnxTestBench bench;
        RobotViewSegmentationSentisDetector detector;
        RobotViewSegmentationSentisConfig runtimeConfig;
        Camera robotCamera;
        FieldInfo floorIndexField;
        FieldInfo liquidIndexField;
        FieldInfo distanceIndexField;
        FieldInfo currentLiquidField;
        MethodInfo applyFloorMethod;
        MethodInfo applyWallMethod;
        MethodInfo applyLightingMethod;
        MethodInfo clearCurrentLiquidMethod;
        MethodInfo spawnCurrentLiquidMethod;
        MethodInfo resolveFloorLabelMethod;
        MethodInfo resolveLiquidLabelMethod;
        MethodInfo tryGetExpectedLiquidBoundsMethod;
        string reportPath;
        bool done;

        public void Tick()
        {
            if (done) {
                return;
            }

            try {
                if (!TryInitialize()) {
                    return;
                }

                RunMatrix();
                Finish();
            }
            catch (Exception exception) {
                Debug.LogError($"[SegFormerThresholdMinRatio] Failed: {exception}");
                Finish();
            }
        }

        bool TryInitialize()
        {
            if (bench != null && detector != null && runtimeConfig != null) {
                return true;
            }

            bench = UnityEngine.Object.FindObjectOfType<RobotViewOnnxTestBench>();
            if (bench == null) {
                return false;
            }

            detector = GetPrivateField<RobotViewSegmentationSentisDetector>(bench, "detector");
            runtimeConfig = GetPrivateField<RobotViewSegmentationSentisConfig>(bench, "runtimeConfig");
            robotCamera = GetPrivateField<Camera>(bench, "robotCamera");
            if (detector == null || runtimeConfig == null || !detector.IsInitialized) {
                return false;
            }

            floorIndexField = RequireField("floorIndex");
            liquidIndexField = RequireField("liquidIndex");
            distanceIndexField = RequireField("distanceIndex");
            currentLiquidField = RequireField("currentLiquid");
            applyFloorMethod = RequireMethod("ApplyFloor");
            applyWallMethod = RequireMethod("ApplyWall");
            applyLightingMethod = RequireMethod("ApplyLighting");
            clearCurrentLiquidMethod = RequireMethod("ClearCurrentLiquid");
            spawnCurrentLiquidMethod = RequireMethod("SpawnCurrentLiquid");
            resolveFloorLabelMethod = RequireMethod("ResolveFloorLabel");
            resolveLiquidLabelMethod = RequireMethod("ResolveLiquidLabel");
            tryGetExpectedLiquidBoundsMethod = RequireMethod("TryGetExpectedLiquidBounds");

            runtimeConfig.useManualScheduling = false;
            runtimeConfig.computeGroundTruthMetrics = false;
            detector.runContinuously = false;
            detector.SetInferenceEnabled(true);

            report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            report.scene = ScenePath;
            report.model = runtimeConfig.modelAsset != null ? runtimeConfig.modelAsset.name : "(missing)";
            reportPath = Path.Combine(ReportDirectory, $"segformer_threshold_minratio_matrix_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            Debug.Log($"[SegFormerThresholdMinRatio] Initialized. Report path: {reportPath}");
            return true;
        }

        void RunMatrix()
        {
            float originalThreshold = runtimeConfig.probabilityThreshold;
            float originalMinRatio = runtimeConfig.minLiquidPixelRatio;

            foreach (ScenarioCase scenario in scenarios) {
                PrepareScenario(scenario);

                foreach (float threshold in thresholds) {
                    runtimeConfig.probabilityThreshold = threshold;

                    foreach (float minRatio in minRatios) {
                        runtimeConfig.minLiquidPixelRatio = minRatio;

                        detector.ResetRuntimeStats();
                        detector.SetInferenceEnabled(true);
                        if (robotCamera != null) {
                            robotCamera.Render();
                        }
                        detector.RunInference();

                        RobotViewSegmentationResult result = detector.LatestResult;
                        float rawIou = 0f;
                        float rawCoverage = 0f;
                        float rawPrecision = 0f;
                        if (scenario.spawnLiquid && result != null && result.hasRawCandidate && TryGetExpectedBounds(out Rect expected)) {
                            ComputeOverlap(result.rawNormalizedBounds, expected, out rawIou, out rawCoverage, out rawPrecision);
                        }

                        MatrixResult entry = new MatrixResult {
                            scenarioName = scenario.name,
                            floor = SafeString(resolveFloorLabelMethod.Invoke(bench, null)),
                            liquid = scenario.spawnLiquid ? SafeString(resolveLiquidLabelMethod.Invoke(bench, null)) : "(none)",
                            spawnLiquid = scenario.spawnLiquid,
                            distanceMeters = bench.testDistances != null && scenario.distanceIndex >= 0 && scenario.distanceIndex < bench.testDistances.Length
                                ? bench.testDistances[scenario.distanceIndex]
                                : 0f,
                            probabilityThreshold = threshold,
                            minLiquidPixelRatio = minRatio,
                            accepted = result != null && result.HasLiquid,
                            status = result != null ? result.detectionStatus : "null",
                            confidence = result != null ? result.confidence : 0f,
                            rawArea = result != null ? result.rawLiquidPixelRatio : 0f,
                            acceptedArea = result != null && result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f,
                            rawIou = rawIou,
                            rawCoverage = rawCoverage,
                            rawPrecision = rawPrecision,
                            rejection = result != null ? result.rawRejectionReason : "null"
                        };

                        report.results.Add(entry);
                        Debug.Log(
                            $"[SegFormerThresholdMinRatio] {entry.scenarioName} | thr={entry.probabilityThreshold:0.00} " +
                            $"min={entry.minLiquidPixelRatio:0.0000} | accepted={entry.accepted} " +
                            $"raw={entry.rawArea:0.0000} iou={entry.rawIou:0.000} rej={entry.rejection}");
                    }
                }
            }

            runtimeConfig.probabilityThreshold = originalThreshold;
            runtimeConfig.minLiquidPixelRatio = originalMinRatio;
        }

        void PrepareScenario(ScenarioCase scenario)
        {
            floorIndexField.SetValue(bench, scenario.floorIndex);
            liquidIndexField.SetValue(bench, scenario.liquidIndex);
            distanceIndexField.SetValue(bench, scenario.distanceIndex);
            applyFloorMethod.Invoke(bench, null);
            applyWallMethod.Invoke(bench, null);
            applyLightingMethod.Invoke(bench, null);

            if (scenario.spawnLiquid) {
                spawnCurrentLiquidMethod.Invoke(bench, null);
            }
            else {
                clearCurrentLiquidMethod.Invoke(bench, null);
                if (bench.placedLiquidRoot != null) {
                    bench.placedLiquidRoot.SetActive(false);
                }

                currentLiquidField.SetValue(bench, null);
            }

            if (robotCamera != null) {
                robotCamera.Render();
            }
        }

        bool TryGetExpectedBounds(out Rect rect)
        {
            object[] args = { null };
            bool ok = (bool)tryGetExpectedLiquidBoundsMethod.Invoke(bench, args);
            rect = ok && args[0] is Rect value ? value : default;
            return ok;
        }

        void Finish()
        {
            if (done) {
                return;
            }

            done = true;
            Directory.CreateDirectory(ReportDirectory);
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[SegFormerThresholdMinRatio] Report written: {reportPath}");
            EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
        }

        FieldInfo RequireField(string name)
        {
            FieldInfo info = typeof(RobotViewOnnxTestBench).GetField(name, instanceNonPublic);
            if (info == null) {
                throw new MissingFieldException(typeof(RobotViewOnnxTestBench).Name, name);
            }

            return info;
        }

        MethodInfo RequireMethod(string name)
        {
            MethodInfo info = typeof(RobotViewOnnxTestBench).GetMethod(name, instanceNonPublic);
            if (info == null) {
                throw new MissingMethodException(typeof(RobotViewOnnxTestBench).Name, name);
            }

            return info;
        }

        T GetPrivateField<T>(object instance, string name) where T : class
        {
            return instance.GetType().GetField(name, instanceNonPublic)?.GetValue(instance) as T;
        }

        static string SafeString(object value)
        {
            return value as string ?? string.Empty;
        }

        static void ComputeOverlap(Rect candidate, Rect expected, out float iou, out float coverage, out float precision)
        {
            float xMin = Mathf.Max(candidate.xMin, expected.xMin);
            float yMin = Mathf.Max(candidate.yMin, expected.yMin);
            float xMax = Mathf.Min(candidate.xMax, expected.xMax);
            float yMax = Mathf.Min(candidate.yMax, expected.yMax);
            float intersectionArea = xMax > xMin && yMax > yMin ? (xMax - xMin) * (yMax - yMin) : 0f;
            float candidateArea = Mathf.Max(0f, candidate.width * candidate.height);
            float expectedArea = Mathf.Max(0f, expected.width * expected.height);
            float unionArea = candidateArea + expectedArea - intersectionArea;
            iou = unionArea > 0f ? intersectionArea / unionArea : 0f;
            coverage = expectedArea > 0f ? intersectionArea / expectedArea : 0f;
            precision = candidateArea > 0f ? intersectionArea / candidateArea : 0f;
        }
    }

    static SegFormerThresholdMinRatioMatrixRunner()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    [MenuItem("Tools/Robot Vacuum/Run SegFormer Threshold-MinRatio Matrix")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            Debug.LogWarning("[SegFormerThresholdMinRatio] Wait until play mode fully stops first.");
            return;
        }

        Directory.CreateDirectory(ReportDirectory);
        File.WriteAllText(TriggerFilePath, DateTime.Now.ToString("O"));
        if (EditorSceneManager.GetActiveScene().path != ScenePath) {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        EditorApplication.isPlaying = true;
    }

    static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode) {
            if (File.Exists(TriggerFilePath)) {
                File.Delete(TriggerFilePath);
                session = new Session();
                EditorApplication.update -= OnEditorUpdate;
                EditorApplication.update += OnEditorUpdate;
            }
            return;
        }

        if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode) {
            EditorApplication.update -= OnEditorUpdate;
            if (state == PlayModeStateChange.EnteredEditMode) {
                session = null;
            }
        }
    }

    static void OnEditorUpdate()
    {
        session?.Tick();
    }
}
