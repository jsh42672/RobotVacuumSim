using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class SegFormerCandidateCompareRunner
{
    const string ScenePath = "Assets/Scenes/RobotViewSegFormerUnityScene.unity";
    const string TriggerFilePath = "Library/SegFormerBenchReports/candidate_compare.pending";
    const string ReportDirectory = "Library/SegFormerBenchReports";

    static Session session;

    [Serializable]
    sealed class CompareCase
    {
        public string name;
        public int floorIndex;
        public int liquidIndex;
        public int distanceIndex;
        public float threshold;
    }

    [Serializable]
    sealed class Snapshot
    {
        public string preset;
        public bool accepted;
        public string status;
        public float confidence;
        public float rawArea;
        public float acceptedArea;
        public float rawIou;
        public string rejection;
        public string inputLabel;
        public float minLiquidPixelRatio;
        public float maxDetectionAspectRatio;
    }

    [Serializable]
    sealed class CompareResult
    {
        public string caseName;
        public string floor;
        public string liquid;
        public float distanceMeters;
        public float threshold;
        public Snapshot baseline;
        public Snapshot candidate;
    }

    [Serializable]
    sealed class CompareReport
    {
        public string generatedAt;
        public string scene;
        public string model;
        public List<CompareResult> results = new List<CompareResult>();
    }

    sealed class Session
    {
        readonly CompareCase[] cases = {
            new CompareCase { name = "default_near_water", floorIndex = 3, liquidIndex = 0, distanceIndex = 0, threshold = 0.55f },
            new CompareCase { name = "default_mid_water", floorIndex = 3, liquidIndex = 0, distanceIndex = 2, threshold = 0.55f },
            new CompareCase { name = "default_mid_milk", floorIndex = 3, liquidIndex = 1, distanceIndex = 2, threshold = 0.55f },
            new CompareCase { name = "default_mid_honey", floorIndex = 3, liquidIndex = 2, distanceIndex = 2, threshold = 0.55f },
            new CompareCase { name = "wood_near_water", floorIndex = 2, liquidIndex = 0, distanceIndex = 0, threshold = 0.50f },
            new CompareCase { name = "wood_near_milk", floorIndex = 2, liquidIndex = 1, distanceIndex = 0, threshold = 0.50f },
            new CompareCase { name = "wood_near_honey", floorIndex = 2, liquidIndex = 2, distanceIndex = 0, threshold = 0.50f }
        };

        readonly BindingFlags instanceNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly CompareReport report = new CompareReport();

        RobotViewOnnxTestBench bench;
        RobotViewSegmentationSentisDetector detector;
        RobotViewSegmentationSentisConfig runtimeConfig;
        Camera robotCamera;
        FieldInfo floorIndexField;
        FieldInfo liquidIndexField;
        FieldInfo distanceIndexField;
        MethodInfo applyFloorMethod;
        MethodInfo applyWallMethod;
        MethodInfo applyLightingMethod;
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

                RunComparisons();
                Finish();
            }
            catch (Exception exception) {
                Debug.LogError($"[SegFormerCandidateCompare] Failed: {exception}");
                Finish();
            }
        }

        bool TryInitialize()
        {
            if (bench != null && detector != null && runtimeConfig != null) {
                return true;
            }

            bench = UnityEngine.Object.FindFirstObjectByType<RobotViewOnnxTestBench>();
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
            applyFloorMethod = RequireMethod("ApplyFloor");
            applyWallMethod = RequireMethod("ApplyWall");
            applyLightingMethod = RequireMethod("ApplyLighting");
            spawnCurrentLiquidMethod = RequireMethod("SpawnCurrentLiquid");
            resolveFloorLabelMethod = RequireMethod("ResolveFloorLabel");
            resolveLiquidLabelMethod = RequireMethod("ResolveLiquidLabel");
            tryGetExpectedLiquidBoundsMethod = RequireMethod("TryGetExpectedLiquidBounds");

            runtimeConfig.useManualScheduling = false;
            detector.runContinuously = false;
            detector.SetInferenceEnabled(true);

            report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            report.scene = ScenePath;
            report.model = runtimeConfig.modelAsset != null ? runtimeConfig.modelAsset.name : "(missing)";
            reportPath = Path.Combine(ReportDirectory, $"segformer_candidate_compare_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            Debug.Log($"[SegFormerCandidateCompare] Initialized. Report path: {reportPath}");
            return true;
        }

        void RunComparisons()
        {
            var originalChannelOrder = runtimeConfig.inputChannelOrder;
            var originalValueMode = runtimeConfig.inputValueMode;
            float originalMinLiquidPixelRatio = runtimeConfig.minLiquidPixelRatio;
            float originalMaxDetectionAspectRatio = runtimeConfig.maxDetectionAspectRatio;
            float originalThreshold = runtimeConfig.probabilityThreshold;

            foreach (CompareCase compareCase in cases) {
                PrepareCase(compareCase);

                CompareResult result = new CompareResult {
                    caseName = compareCase.name,
                    floor = SafeString(resolveFloorLabelMethod.Invoke(bench, null)),
                    liquid = SafeString(resolveLiquidLabelMethod.Invoke(bench, null)),
                    distanceMeters = bench.testDistances != null && compareCase.distanceIndex >= 0 && compareCase.distanceIndex < bench.testDistances.Length
                        ? bench.testDistances[compareCase.distanceIndex]
                        : 0f,
                    threshold = compareCase.threshold
                };

                runtimeConfig.inputChannelOrder = originalChannelOrder;
                runtimeConfig.inputValueMode = originalValueMode;
                runtimeConfig.minLiquidPixelRatio = originalMinLiquidPixelRatio;
                runtimeConfig.maxDetectionAspectRatio = originalMaxDetectionAspectRatio;
                runtimeConfig.probabilityThreshold = compareCase.threshold;
                result.baseline = CaptureSnapshot("baseline");

                runtimeConfig.inputChannelOrder = RobotViewSegmentationSentisConfig.InputChannelOrder.BGR;
                runtimeConfig.inputValueMode = RobotViewSegmentationSentisConfig.InputValueMode.ImageNet;
                runtimeConfig.minLiquidPixelRatio = 0.0015f;
                runtimeConfig.maxDetectionAspectRatio = 10f;
                runtimeConfig.probabilityThreshold = compareCase.threshold;
                result.candidate = CaptureSnapshot("candidate");

                report.results.Add(result);
                Debug.Log($"[SegFormerCandidateCompare] {result.caseName} | baseline={Format(result.baseline)} | candidate={Format(result.candidate)}");
            }

            runtimeConfig.inputChannelOrder = originalChannelOrder;
            runtimeConfig.inputValueMode = originalValueMode;
            runtimeConfig.minLiquidPixelRatio = originalMinLiquidPixelRatio;
            runtimeConfig.maxDetectionAspectRatio = originalMaxDetectionAspectRatio;
            runtimeConfig.probabilityThreshold = originalThreshold;
        }

        void PrepareCase(CompareCase compareCase)
        {
            floorIndexField.SetValue(bench, compareCase.floorIndex);
            liquidIndexField.SetValue(bench, compareCase.liquidIndex);
            distanceIndexField.SetValue(bench, compareCase.distanceIndex);
            applyFloorMethod.Invoke(bench, null);
            applyWallMethod.Invoke(bench, null);
            applyLightingMethod.Invoke(bench, null);
            spawnCurrentLiquidMethod.Invoke(bench, null);
            if (robotCamera != null) {
                robotCamera.Render();
            }
        }

        Snapshot CaptureSnapshot(string preset)
        {
            detector.ResetRuntimeStats();
            detector.SetInferenceEnabled(true);
            if (robotCamera != null) {
                robotCamera.Render();
            }
            detector.RunInference();
            RobotViewSegmentationResult inference = detector.LatestResult;
            float rawIou = 0f;
            if (inference != null && inference.hasRawCandidate && TryGetExpectedBounds(out Rect expected)) {
                ComputeOverlap(inference.rawNormalizedBounds, expected, out rawIou);
            }

            return new Snapshot {
                preset = preset,
                accepted = inference != null && inference.HasLiquid,
                status = inference != null ? inference.detectionStatus : "null",
                confidence = inference != null ? inference.confidence : 0f,
                rawArea = inference != null ? inference.rawLiquidPixelRatio : 0f,
                acceptedArea = inference != null && inference.metrics != null ? inference.metrics.predictedLiquidPixelRatio : 0f,
                rawIou = rawIou,
                rejection = inference != null ? inference.rawRejectionReason : "null",
                inputLabel = $"{runtimeConfig.inputChannelOrder}/{runtimeConfig.inputValueMode}",
                minLiquidPixelRatio = runtimeConfig.minLiquidPixelRatio,
                maxDetectionAspectRatio = runtimeConfig.maxDetectionAspectRatio
            };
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
            Debug.Log($"[SegFormerCandidateCompare] Report written: {reportPath}");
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

        static void ComputeOverlap(Rect candidate, Rect expected, out float iou)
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
        }

        static string SafeString(object value)
        {
            return value as string ?? string.Empty;
        }

        static string Format(Snapshot snapshot)
        {
            if (snapshot == null) {
                return "null";
            }

            return $"accepted={snapshot.accepted}, raw={snapshot.rawArea:0.0000}, iou={snapshot.rawIou:0.000}, rej={snapshot.rejection}, input={snapshot.inputLabel}, min={snapshot.minLiquidPixelRatio:0.0000}, aspect={snapshot.maxDetectionAspectRatio:0.0}";
        }
    }

    static SegFormerCandidateCompareRunner()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    [MenuItem("Tools/Robot Vacuum/Run SegFormer Candidate Compare")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            Debug.LogWarning("[SegFormerCandidateCompare] Wait until play mode fully stops first.");
            return;
        }

        Directory.CreateDirectory(ReportDirectory);
        File.WriteAllText(TriggerFilePath, DateTime.Now.ToString("O"));
        if (EditorSceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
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
