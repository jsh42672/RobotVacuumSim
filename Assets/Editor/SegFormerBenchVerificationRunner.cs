using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class SegFormerBenchVerificationRunner
{
    const string ScenePath = "Assets/Scenes/RobotViewSegFormerUnityScene.unity";
    const string MenuPath = "Tools/Robot Vacuum/Run SegFormer Bench Verification";
    const string ReportDirectory = "Library/SegFormerBenchReports";
    const string TriggerFilePath = "Library/SegFormerBenchReports/pending_run.flag";
    const string AutoStartFilePath = "Library/SegFormerBenchReports/start_verification.flag";

    static RunnerSession session;

    static SegFormerBenchVerificationRunner()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.update -= OnEditorHeartbeat;
        EditorApplication.update += OnEditorHeartbeat;
    }

    [Serializable]
    class SerializableRect
    {
        public float x;
        public float y;
        public float width;
        public float height;

        public static SerializableRect FromRect(Rect rect)
        {
            return new SerializableRect {
                x = rect.x,
                y = rect.y,
                width = rect.width,
                height = rect.height
            };
        }
    }

    [Serializable]
    class VerificationCase
    {
        public string group;
        public string name;
        public int floorIndex;
        public int liquidIndex;
        public int distanceIndex;
        public float thickness;
        public float threshold;
    }

    [Serializable]
    class VerificationCaseResult
    {
        public string group;
        public string name;
        public string floor;
        public string liquid;
        public string inputPreprocess;
        public float distanceMeters;
        public float thickness;
        public float threshold;
        public bool accepted;
        public string status;
        public float confidence;
        public float acceptedMaskArea;
        public bool hasRawCandidate;
        public float rawConfidence;
        public float rawMaskArea;
        public string rawRejectionReason;
        public float rawExpectedIoU;
        public float rawExpectedCoverage;
        public float rawCandidatePrecision;
        public SerializableRect expectedBounds;
        public SerializableRect acceptedBounds;
        public SerializableRect rawBounds;
    }

    [Serializable]
    class VerificationReport
    {
        public string generatedAt;
        public string scene;
        public string model;
        public string segmentationConfigName;
        public string inputPreprocess;
        public string outputName;
        public bool outputIsLogits;
        public float minLiquidPixelRatio;
        public float maxDetectionAspectRatio;
        public List<VerificationCaseResult> cases = new List<VerificationCaseResult>();
    }

    sealed class RunnerSession
    {
        readonly List<VerificationCase> cases = BuildCases();
        readonly VerificationReport report = new VerificationReport();

        RobotViewOnnxTestBench bench;
        RobotViewSegmentationSentisDetector detector;
        RobotViewSegmentationSentisConfig runtimeConfig;
        FieldInfo liquidIndexField;
        FieldInfo distanceIndexField;
        FieldInfo floorIndexField;
        FieldInfo wallIndexField;
        FieldInfo lightIndexField;
        MethodInfo spawnCurrentLiquidMethod;
        MethodInfo applyFloorMethod;
        MethodInfo applyWallMethod;
        MethodInfo applyLightingMethod;
        MethodInfo runOnnxOnceMethod;
        MethodInfo resolveFloorLabelMethod;
        MethodInfo resolveLiquidLabelMethod;
        MethodInfo tryGetExpectedLiquidBoundsMethod;

        int caseIndex = -1;
        int waitFrames;
        Phase phase = Phase.WaitForBench;
        string reportPath;

        enum Phase
        {
            WaitForBench,
            ApplyCase,
            WaitForRender,
            RunInference,
            RecordResult,
            Complete,
            Failed
        }

        public void Tick()
        {
            try {
                switch (phase) {
                    case Phase.WaitForBench:
                        TryInitialize();
                        break;
                    case Phase.ApplyCase:
                        AdvanceToNextCase();
                        break;
                    case Phase.WaitForRender:
                        if (waitFrames-- <= 0) {
                            phase = Phase.RunInference;
                        }
                        break;
                    case Phase.RunInference:
                        RunCurrentCase();
                        break;
                    case Phase.RecordResult:
                        RecordCurrentCase();
                        break;
                    case Phase.Complete:
                    case Phase.Failed:
                        break;
                }
            }
            catch (Exception exception) {
                Debug.LogError($"[SegFormerBenchVerification] Failed: {exception}");
                Finish(false);
            }
        }

        void TryInitialize()
        {
            bench = UnityEngine.Object.FindObjectOfType<RobotViewOnnxTestBench>();
            if (bench == null) {
                return;
            }

            detector = GetFieldValue<RobotViewSegmentationSentisDetector>(bench, "detector");
            runtimeConfig = GetFieldValue<RobotViewSegmentationSentisConfig>(bench, "runtimeConfig");
            if (detector == null || runtimeConfig == null || !detector.IsInitialized) {
                return;
            }

            liquidIndexField = GetFieldInfo(nameof(liquidIndexField), "liquidIndex");
            distanceIndexField = GetFieldInfo(nameof(distanceIndexField), "distanceIndex");
            floorIndexField = GetFieldInfo(nameof(floorIndexField), "floorIndex");
            wallIndexField = GetFieldInfo(nameof(wallIndexField), "wallIndex");
            lightIndexField = GetFieldInfo(nameof(lightIndexField), "lightIndex");
            spawnCurrentLiquidMethod = GetMethodInfo(nameof(spawnCurrentLiquidMethod), "SpawnCurrentLiquid");
            applyFloorMethod = GetMethodInfo(nameof(applyFloorMethod), "ApplyFloor");
            applyWallMethod = GetMethodInfo(nameof(applyWallMethod), "ApplyWall");
            applyLightingMethod = GetMethodInfo(nameof(applyLightingMethod), "ApplyLighting");
            runOnnxOnceMethod = GetMethodInfo(nameof(runOnnxOnceMethod), "RunOnnxOnce");
            resolveFloorLabelMethod = GetMethodInfo(nameof(resolveFloorLabelMethod), "ResolveFloorLabel");
            resolveLiquidLabelMethod = GetMethodInfo(nameof(resolveLiquidLabelMethod), "ResolveLiquidLabel");
            tryGetExpectedLiquidBoundsMethod = GetMethodInfo(nameof(tryGetExpectedLiquidBoundsMethod), "TryGetExpectedLiquidBounds");

            runtimeConfig.useManualScheduling = false;
            runtimeConfig.computeGroundTruthMetrics = false;
            detector.runContinuously = false;
            detector.SetInferenceEnabled(true);

            RobotViewSegmentationSentisConfig sourceConfig = GetFieldValue<RobotViewSegmentationSentisConfig>(bench, "segmentationConfig");
            report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            report.scene = ScenePath;
            report.model = runtimeConfig.modelAsset != null ? runtimeConfig.modelAsset.name : "(missing)";
            report.segmentationConfigName = sourceConfig != null ? sourceConfig.name : "(missing)";
            report.inputPreprocess = runtimeConfig.ResolveInputPreprocessLabel();
            report.outputName = runtimeConfig.outputName;
            report.outputIsLogits = runtimeConfig.outputIsLogits;
            report.minLiquidPixelRatio = runtimeConfig.minLiquidPixelRatio;
            report.maxDetectionAspectRatio = runtimeConfig.maxDetectionAspectRatio;
            reportPath = BuildReportPath();

            Debug.Log(
                $"[SegFormerBenchVerification] Initialized. Writing report to {reportPath} | " +
                $"config={report.segmentationConfigName} preprocess={report.inputPreprocess} " +
                $"minRatio={report.minLiquidPixelRatio:0.0000} maxAspect={report.maxDetectionAspectRatio:0.##} " +
                $"output={report.outputName} logits={report.outputIsLogits}");
            phase = Phase.ApplyCase;
        }

        void AdvanceToNextCase()
        {
            caseIndex++;
            if (caseIndex >= cases.Count) {
                Finish(true);
                return;
            }

            VerificationCase testCase = cases[caseIndex];
            liquidIndexField.SetValue(bench, testCase.liquidIndex);
            distanceIndexField.SetValue(bench, testCase.distanceIndex);
            floorIndexField.SetValue(bench, testCase.floorIndex);
            wallIndexField.SetValue(bench, 0);
            lightIndexField.SetValue(bench, 1);

            bench.liquidThicknessMultiplier = testCase.thickness;
            runtimeConfig.probabilityThreshold = testCase.threshold;

            applyFloorMethod.Invoke(bench, null);
            applyWallMethod.Invoke(bench, null);
            applyLightingMethod.Invoke(bench, null);
            spawnCurrentLiquidMethod.Invoke(bench, null);

            waitFrames = 2;
            phase = Phase.WaitForRender;
            Debug.Log($"[SegFormerBenchVerification] Applied {testCase.group} :: {testCase.name}");
        }

        void RunCurrentCase()
        {
            if (detector == null || runtimeConfig == null) {
                throw new InvalidOperationException("Detector/runtime config missing during run.");
            }

            runtimeConfig.useManualScheduling = false;
            detector.SetInferenceEnabled(true);
            runOnnxOnceMethod.Invoke(bench, null);
            phase = Phase.RecordResult;
        }

        void RecordCurrentCase()
        {
            VerificationCase testCase = cases[caseIndex];
            RobotViewSegmentationResult result = detector != null ? detector.LatestResult : null;
            Rect expectedBounds = ResolveExpectedBounds(out bool hasExpectedBounds);

            VerificationCaseResult entry = new VerificationCaseResult {
                group = testCase.group,
                name = testCase.name,
                floor = SafeInvokeString(resolveFloorLabelMethod),
                liquid = SafeInvokeString(resolveLiquidLabelMethod),
                inputPreprocess = runtimeConfig != null ? runtimeConfig.ResolveInputPreprocessLabel() : string.Empty,
                distanceMeters = bench.testDistances != null && testCase.distanceIndex >= 0 && testCase.distanceIndex < bench.testDistances.Length
                    ? bench.testDistances[testCase.distanceIndex]
                    : 0f,
                thickness = testCase.thickness,
                threshold = testCase.threshold
            };

            if (hasExpectedBounds) {
                entry.expectedBounds = SerializableRect.FromRect(expectedBounds);
            }

            if (result != null) {
                entry.accepted = result.HasLiquid;
                entry.status = result.detectionStatus;
                entry.confidence = result.confidence;
                entry.acceptedMaskArea = result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f;
                entry.hasRawCandidate = result.hasRawCandidate;
                entry.rawConfidence = result.rawConfidence;
                entry.rawMaskArea = result.rawLiquidPixelRatio;
                entry.rawRejectionReason = result.rawRejectionReason;
                entry.acceptedBounds = SerializableRect.FromRect(result.normalizedBounds);
                entry.rawBounds = SerializableRect.FromRect(result.rawNormalizedBounds);

                if (hasExpectedBounds && result.hasRawCandidate) {
                    ComputeRectOverlap(
                        result.rawNormalizedBounds,
                        expectedBounds,
                        out float iou,
                        out float expectedCoverage,
                        out float candidatePrecision);
                    entry.rawExpectedIoU = iou;
                    entry.rawExpectedCoverage = expectedCoverage;
                    entry.rawCandidatePrecision = candidatePrecision;
                }
            }

            report.cases.Add(entry);
            Debug.Log($"[SegFormerBenchVerification] Recorded {entry.group} :: {entry.name} | input={entry.inputPreprocess} accepted={entry.accepted} raw={entry.rawMaskArea:0.0000} conf={entry.confidence:0.000}");
            phase = Phase.ApplyCase;
        }

        Rect ResolveExpectedBounds(out bool hasExpectedBounds)
        {
            object[] args = { null };
            hasExpectedBounds = (bool)tryGetExpectedLiquidBoundsMethod.Invoke(bench, args);
            return hasExpectedBounds && args[0] is Rect rect ? rect : default;
        }

        void Finish(bool success)
        {
            string outputPath = string.IsNullOrWhiteSpace(reportPath)
                ? BuildReportPath()
                : reportPath;
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? ReportDirectory);
            File.WriteAllText(outputPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[SegFormerBenchVerification] {(success ? "Completed" : "Stopped")} with {report.cases.Count} cases. Report: {outputPath}");
            phase = success ? Phase.Complete : Phase.Failed;
            EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
        }

        FieldInfo GetFieldInfo(string debugName, string fieldName)
        {
            FieldInfo info = typeof(RobotViewOnnxTestBench).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (info == null) {
                throw new MissingFieldException(typeof(RobotViewOnnxTestBench).Name, fieldName + $" ({debugName})");
            }

            return info;
        }

        MethodInfo GetMethodInfo(string debugName, string methodName)
        {
            MethodInfo info = typeof(RobotViewOnnxTestBench).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (info == null) {
                throw new MissingMethodException(typeof(RobotViewOnnxTestBench).Name, methodName + $" ({debugName})");
            }

            return info;
        }

        static T GetFieldValue<T>(object instance, string fieldName) where T : class
        {
            if (instance == null) {
                return null;
            }

            FieldInfo field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return field?.GetValue(instance) as T;
        }

        string SafeInvokeString(MethodInfo method)
        {
            return method != null ? method.Invoke(bench, null) as string ?? string.Empty : string.Empty;
        }

        static void ComputeRectOverlap(Rect candidate, Rect expected, out float iou, out float expectedCoverage, out float candidatePrecision)
        {
            Rect intersection = Rect.MinMaxRect(
                Mathf.Max(candidate.xMin, expected.xMin),
                Mathf.Max(candidate.yMin, expected.yMin),
                Mathf.Min(candidate.xMax, expected.xMax),
                Mathf.Min(candidate.yMax, expected.yMax));

            float intersectionArea = intersection.width > 0f && intersection.height > 0f
                ? intersection.width * intersection.height
                : 0f;
            float candidateArea = Mathf.Max(0f, candidate.width * candidate.height);
            float expectedArea = Mathf.Max(0f, expected.width * expected.height);
            float unionArea = candidateArea + expectedArea - intersectionArea;

            iou = unionArea > 0f ? intersectionArea / unionArea : 0f;
            expectedCoverage = expectedArea > 0f ? intersectionArea / expectedArea : 0f;
            candidatePrecision = candidateArea > 0f ? intersectionArea / candidateArea : 0f;
        }

        static string BuildReportPath()
        {
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            return Path.Combine(ReportDirectory, $"segformer_verification_{timestamp}.json");
        }
    }

    [MenuItem(MenuPath)]
    public static void RunVerification()
    {
        StartRun();
    }

    static void StartRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            Debug.LogWarning("[SegFormerBenchVerification] Wait until play mode is fully stopped, then run again.");
            return;
        }

        if (!File.Exists(ScenePath)) {
            Debug.LogError($"[SegFormerBenchVerification] Scene not found: {ScenePath}");
            return;
        }

        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.update -= OnEditorUpdate;
        session = null;

        if (EditorSceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(ReportDirectory);
        File.WriteAllText(TriggerFilePath, DateTime.Now.ToString("O"));
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.isPlaying = true;
    }

    static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode) {
            if (File.Exists(TriggerFilePath)) {
                File.Delete(TriggerFilePath);
                session = new RunnerSession();
                EditorApplication.update += OnEditorUpdate;
            }
            return;
        }

        if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode) {
            EditorApplication.update -= OnEditorUpdate;
            if (state == PlayModeStateChange.EnteredEditMode) {
                EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
                session = null;
            }
        }
    }

    static void OnEditorUpdate()
    {
        session?.Tick();
    }

    static void OnEditorHeartbeat()
    {
        if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) {
            return;
        }

        if (!File.Exists(AutoStartFilePath)) {
            return;
        }

        try {
            StartRun();
            if (File.Exists(AutoStartFilePath)) {
                File.Delete(AutoStartFilePath);
            }
        }
        catch (Exception exception) {
            Debug.LogError($"[SegFormerBenchVerification] Auto-start failed: {exception}");
        }
    }

    static List<VerificationCase> BuildCases()
    {
        List<VerificationCase> output = new List<VerificationCase>();

        const int water = 0;
        const int milk = 1;
        const int honey = 2;
        const int interiorTiles = 0;
        const int laminate = 1;
        const int woodPlank = 2;
        const int defaultFloor = 3;
        const int plainLightGray = 4;
        const int plainWarmTan = 5;
        const int plainCoolGray = 6;
        const int nearDistance = 0;
        const int midDistance = 2;
        const float defaultThickness = 0.055f;

        int[] allFloors = {
            interiorTiles,
            laminate,
            woodPlank,
            defaultFloor
        };

        foreach (int floor in allFloors) {
            output.Add(new VerificationCase {
                group = "floor_baseline",
                name = $"water_floor_{floor}_thr050",
                floorIndex = floor,
                liquidIndex = water,
                distanceIndex = midDistance,
                thickness = defaultThickness,
                threshold = 0.50f
            });

            output.Add(new VerificationCase {
                group = "floor_near_thr050",
                name = $"water_floor_{floor}_near_thr050",
                floorIndex = floor,
                liquidIndex = water,
                distanceIndex = nearDistance,
                thickness = defaultThickness,
                threshold = 0.50f
            });

            output.Add(new VerificationCase {
                group = "floor_near_thr055",
                name = $"water_floor_{floor}_near_thr055",
                floorIndex = floor,
                liquidIndex = water,
                distanceIndex = nearDistance,
                thickness = defaultThickness,
                threshold = 0.55f
            });
        }

        foreach (float threshold in new[] { 0.45f, 0.50f, 0.55f, 0.60f }) {
            output.Add(new VerificationCase {
                group = "threshold_default",
                name = $"default_water_thr_{threshold:0.00}",
                floorIndex = defaultFloor,
                liquidIndex = water,
                distanceIndex = midDistance,
                thickness = defaultThickness,
                threshold = threshold
            });

            output.Add(new VerificationCase {
                group = "threshold_wood",
                name = $"wood_water_thr_{threshold:0.00}",
                floorIndex = woodPlank,
                liquidIndex = water,
                distanceIndex = midDistance,
                thickness = defaultThickness,
                threshold = threshold
            });
        }

        foreach (int liquid in new[] { water, milk, honey }) {
            output.Add(new VerificationCase {
                group = "liquid_default_floor",
                name = $"default_liquid_{liquid}",
                floorIndex = defaultFloor,
                liquidIndex = liquid,
                distanceIndex = midDistance,
                thickness = defaultThickness,
                threshold = 0.55f
            });

            output.Add(new VerificationCase {
                group = "liquid_wood_floor",
                name = $"wood_liquid_{liquid}",
                floorIndex = woodPlank,
                liquidIndex = liquid,
                distanceIndex = midDistance,
                thickness = defaultThickness,
                threshold = 0.50f
            });

            output.Add(new VerificationCase {
                group = "liquid_default_floor_near",
                name = $"default_near_liquid_{liquid}",
                floorIndex = defaultFloor,
                liquidIndex = liquid,
                distanceIndex = nearDistance,
                thickness = defaultThickness,
                threshold = 0.55f
            });

            output.Add(new VerificationCase {
                group = "liquid_wood_floor_near",
                name = $"wood_near_liquid_{liquid}",
                floorIndex = woodPlank,
                liquidIndex = liquid,
                distanceIndex = nearDistance,
                thickness = defaultThickness,
                threshold = 0.50f
            });
        }

        for (int distanceIndex = 0; distanceIndex < 5; distanceIndex++) {
            output.Add(new VerificationCase {
                group = "distance_default_water",
                name = $"default_water_distance_{distanceIndex}",
                floorIndex = defaultFloor,
                liquidIndex = water,
                distanceIndex = distanceIndex,
                thickness = defaultThickness,
                threshold = 0.55f
            });
        }

        foreach (float thickness in new[] { 0.025f, 0.040f, 0.055f, 0.085f, 0.115f, 0.145f }) {
            output.Add(new VerificationCase {
                group = "thickness_default_water",
                name = $"default_water_thickness_{thickness:0.000}",
                floorIndex = defaultFloor,
                liquidIndex = water,
                distanceIndex = midDistance,
                thickness = thickness,
                threshold = 0.55f
            });
        }

        return output;
    }
}
