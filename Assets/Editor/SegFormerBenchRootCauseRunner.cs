using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class SegFormerBenchRootCauseRunner
{
    const string ScenePath = "Assets/Scenes/RobotViewSegFormerUnityScene.unity";
    const string TriggerFilePath = "Library/SegFormerBenchReports/root_cause.pending";
    const string ReportDirectory = "Library/SegFormerBenchReports";

    static Session session;

    enum CaseMode
    {
        Scene,
        Train
    }

    sealed class SceneCase
    {
        public string name;
        public CaseMode mode;
        public int floorIndex;
        public int liquidIndex;
        public int distanceIndex;
        public float threshold;
        public float thickness;
        public string trainLabelContains;
    }

    [Serializable]
    sealed class InferenceSnapshot
    {
        public bool accepted;
        public string status;
        public float confidence;
        public float rawArea;
        public float acceptedArea;
        public float rawIou;
        public float rawCoverage;
        public float rawPrecision;
        public string rejection;
        public string inputMode;
        public string outputMode;
    }

    [Serializable]
    sealed class CaseReport
    {
        public string name;
        public string mode;
        public string floor;
        public string liquid;
        public string trainSample;
        public float threshold;
        public float distanceMeters;
        public float thickness;
        public InferenceSnapshot baseline;
        public InferenceSnapshot bestInput;
        public InferenceSnapshot bestOutput;
    }

    [Serializable]
    sealed class RootCauseReport
    {
        public string generatedAt;
        public string scene;
        public string model;
        public List<CaseReport> cases = new List<CaseReport>();
    }

    sealed class Session
    {
        readonly SceneCase[] cases = {
            new SceneCase { name = "scene_default_near_water", mode = CaseMode.Scene, floorIndex = 3, liquidIndex = 0, distanceIndex = 0, threshold = 0.55f, thickness = 0.055f },
            new SceneCase { name = "scene_default_mid_water", mode = CaseMode.Scene, floorIndex = 3, liquidIndex = 0, distanceIndex = 2, threshold = 0.55f, thickness = 0.055f },
            new SceneCase { name = "scene_wood_near_water", mode = CaseMode.Scene, floorIndex = 2, liquidIndex = 0, distanceIndex = 0, threshold = 0.50f, thickness = 0.055f },
            new SceneCase { name = "train_marble_water", mode = CaseMode.Train, threshold = 0.55f, thickness = 0.055f, trainLabelContains = "marble_water" },
            new SceneCase { name = "train_wood_water", mode = CaseMode.Train, threshold = 0.50f, thickness = 0.055f, trainLabelContains = "wood_water" },
            new SceneCase { name = "train_pvc_water", mode = CaseMode.Train, threshold = 0.55f, thickness = 0.055f, trainLabelContains = "pvc_water" }
        };

        readonly RootCauseReport report = new RootCauseReport();
        readonly BindingFlags instanceNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;

        RobotViewOnnxTestBench bench;
        RobotViewSegmentationSentisDetector detector;
        RobotViewSegmentationSentisConfig runtimeConfig;

        FieldInfo floorIndexField;
        FieldInfo liquidIndexField;
        FieldInfo distanceIndexField;
        FieldInfo trainImageIndexField;
        FieldInfo useTrainImageModeField;
        MethodInfo applyFloorMethod;
        MethodInfo applyWallMethod;
        MethodInfo applyLightingMethod;
        MethodInfo spawnCurrentLiquidMethod;
        MethodInfo applyTrainImageModeStateMethod;
        MethodInfo ensureTrainImageFrameMethod;
        MethodInfo buildCurrentTrainGroundTruthMethod;
        MethodInfo resolveFloorLabelMethod;
        MethodInfo resolveLiquidLabelMethod;
        MethodInfo resolveTrainSampleLabelMethod;
        MethodInfo tryGetExpectedLiquidBoundsMethod;

        string reportPath;
        bool done;

        static readonly (string label, RobotViewSegmentationSentisConfig.InputChannelOrder channelOrder, RobotViewSegmentationSentisConfig.InputValueMode valueMode)[] InputVariants = {
            ("RGB 0..1", RobotViewSegmentationSentisConfig.InputChannelOrder.RGB, RobotViewSegmentationSentisConfig.InputValueMode.ZeroToOne),
            ("BGR 0..1", RobotViewSegmentationSentisConfig.InputChannelOrder.BGR, RobotViewSegmentationSentisConfig.InputValueMode.ZeroToOne),
            ("RGB ImageNet", RobotViewSegmentationSentisConfig.InputChannelOrder.RGB, RobotViewSegmentationSentisConfig.InputValueMode.ImageNet),
            ("BGR ImageNet", RobotViewSegmentationSentisConfig.InputChannelOrder.BGR, RobotViewSegmentationSentisConfig.InputValueMode.ImageNet),
            ("RGB -1..1", RobotViewSegmentationSentisConfig.InputChannelOrder.RGB, RobotViewSegmentationSentisConfig.InputValueMode.MinusOneToOne),
            ("BGR -1..1", RobotViewSegmentationSentisConfig.InputChannelOrder.BGR, RobotViewSegmentationSentisConfig.InputValueMode.MinusOneToOne),
            ("RGB 0..255", RobotViewSegmentationSentisConfig.InputChannelOrder.RGB, RobotViewSegmentationSentisConfig.InputValueMode.ZeroTo255),
            ("BGR 0..255", RobotViewSegmentationSentisConfig.InputChannelOrder.BGR, RobotViewSegmentationSentisConfig.InputValueMode.ZeroTo255)
        };

        static readonly (string label, bool auto, bool cf, bool logits, bool classIndex, bool flipY, int liquidClass)[] OutputVariants = {
            ("auto cls1 logits Y", true, true, true, false, false, 1),
            ("auto cls1 logits flipY", true, true, true, false, true, 1),
            ("auto cls0 logits Y", true, true, true, false, false, 0),
            ("auto cls0 logits flipY", true, true, true, false, true, 0),
            ("CF cls1 prob Y", false, true, false, false, false, 1),
            ("CF cls1 prob flipY", false, true, false, false, true, 1),
            ("CF cls0 prob Y", false, true, false, false, false, 0),
            ("CF cls0 prob flipY", false, true, false, false, true, 0),
            ("CL cls1 logits Y", false, false, true, false, false, 1),
            ("CL cls1 logits flipY", false, false, true, false, true, 1),
            ("CL cls0 logits Y", false, false, true, false, false, 0),
            ("CL cls0 logits flipY", false, false, true, false, true, 0),
            ("CF class-index cls1", false, true, false, true, false, 1),
            ("CF class-index cls0", false, true, false, true, false, 0)
        };

        public void Tick()
        {
            if (done) {
                return;
            }

            try {
                if (!TryInitialize()) {
                    return;
                }

                RunAllCases();
                Finish();
            }
            catch (Exception exception) {
                Debug.LogError($"[SegFormerRootCause] Failed: {exception}");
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
            if (detector == null || runtimeConfig == null || !detector.IsInitialized) {
                return false;
            }

            floorIndexField = RequireField("floorIndex");
            liquidIndexField = RequireField("liquidIndex");
            distanceIndexField = RequireField("distanceIndex");
            trainImageIndexField = RequireField("trainImageIndex");
            useTrainImageModeField = RequireField("useTrainImageMode");
            applyFloorMethod = RequireMethod("ApplyFloor");
            applyWallMethod = RequireMethod("ApplyWall");
            applyLightingMethod = RequireMethod("ApplyLighting");
            spawnCurrentLiquidMethod = RequireMethod("SpawnCurrentLiquid");
            applyTrainImageModeStateMethod = RequireMethod("ApplyTrainImageModeState");
            ensureTrainImageFrameMethod = RequireMethod("EnsureTrainImageFrame");
            buildCurrentTrainGroundTruthMethod = RequireMethod("BuildCurrentTrainGroundTruth");
            resolveFloorLabelMethod = RequireMethod("ResolveFloorLabel");
            resolveLiquidLabelMethod = RequireMethod("ResolveLiquidLabel");
            resolveTrainSampleLabelMethod = RequireMethod("ResolveTrainSampleLabel");
            tryGetExpectedLiquidBoundsMethod = RequireMethod("TryGetExpectedLiquidBounds");

            runtimeConfig.useManualScheduling = false;
            detector.runContinuously = false;
            detector.SetInferenceEnabled(true);

            report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            report.scene = ScenePath;
            report.model = runtimeConfig.modelAsset != null ? runtimeConfig.modelAsset.name : "(missing)";
            reportPath = Path.Combine(ReportDirectory, $"segformer_root_cause_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            Debug.Log($"[SegFormerRootCause] Initialized. Report path: {reportPath}");
            return true;
        }

        void RunAllCases()
        {
            var originalInputOrder = runtimeConfig.inputChannelOrder;
            var originalInputValueMode = runtimeConfig.inputValueMode;
            float originalGamma = runtimeConfig.inputGamma;
            float originalContrast = runtimeConfig.inputContrast;
            bool originalAuto = runtimeConfig.autoDetectOutputLayout;
            bool originalCf = runtimeConfig.outputChannelsFirst;
            bool originalLogits = runtimeConfig.outputIsLogits;
            bool originalClassIndex = runtimeConfig.outputIsClassIndexMask;
            bool originalFlipY = runtimeConfig.flipVerticalOutput;
            int originalLiquidClass = runtimeConfig.liquidClassIndex;

            foreach (SceneCase testCase in cases) {
                PrepareCase(testCase);
                CaseReport caseReport = new CaseReport {
                    name = testCase.name,
                    mode = testCase.mode.ToString(),
                    floor = testCase.mode == CaseMode.Scene ? SafeString(resolveFloorLabelMethod.Invoke(bench, null)) : "train",
                    liquid = ResolveLiquidName(testCase),
                    trainSample = testCase.mode == CaseMode.Train ? SafeString(resolveTrainSampleLabelMethod.Invoke(bench, null)) : string.Empty,
                    threshold = runtimeConfig.probabilityThreshold,
                    distanceMeters = testCase.mode == CaseMode.Scene && bench.testDistances != null && testCase.distanceIndex >= 0 && testCase.distanceIndex < bench.testDistances.Length
                        ? bench.testDistances[testCase.distanceIndex]
                        : 0f,
                    thickness = bench.liquidThicknessMultiplier
                };

                caseReport.baseline = CaptureSnapshot("baseline", "baseline");

                InferenceSnapshot bestInput = caseReport.baseline;
                foreach (var variant in InputVariants) {
                    runtimeConfig.inputChannelOrder = variant.channelOrder;
                    runtimeConfig.inputValueMode = variant.valueMode;
                    runtimeConfig.inputGamma = 1f;
                    runtimeConfig.inputContrast = 1f;
                    InferenceSnapshot snapshot = CaptureSnapshot(variant.label, "baseline");
                    if (IsBetter(snapshot, bestInput)) {
                        bestInput = snapshot;
                    }
                }
                caseReport.bestInput = bestInput;

                runtimeConfig.inputChannelOrder = originalInputOrder;
                runtimeConfig.inputValueMode = originalInputValueMode;
                runtimeConfig.inputGamma = originalGamma;
                runtimeConfig.inputContrast = originalContrast;

                InferenceSnapshot bestOutput = caseReport.baseline;
                foreach (var variant in OutputVariants) {
                    runtimeConfig.autoDetectOutputLayout = variant.auto;
                    runtimeConfig.outputChannelsFirst = variant.cf;
                    runtimeConfig.outputIsLogits = variant.logits;
                    runtimeConfig.outputIsClassIndexMask = variant.classIndex;
                    runtimeConfig.flipVerticalOutput = variant.flipY;
                    runtimeConfig.liquidClassIndex = variant.liquidClass;
                    InferenceSnapshot snapshot = CaptureSnapshot("baseline", variant.label);
                    if (IsBetter(snapshot, bestOutput)) {
                        bestOutput = snapshot;
                    }
                }
                caseReport.bestOutput = bestOutput;

                runtimeConfig.autoDetectOutputLayout = originalAuto;
                runtimeConfig.outputChannelsFirst = originalCf;
                runtimeConfig.outputIsLogits = originalLogits;
                runtimeConfig.outputIsClassIndexMask = originalClassIndex;
                runtimeConfig.flipVerticalOutput = originalFlipY;
                runtimeConfig.liquidClassIndex = originalLiquidClass;

                report.cases.Add(caseReport);
                Debug.Log($"[SegFormerRootCause] {caseReport.name} | baseline={FormatSnapshot(caseReport.baseline)} | bestInput={FormatSnapshot(caseReport.bestInput)} | bestOutput={FormatSnapshot(caseReport.bestOutput)}");
            }
        }

        void PrepareCase(SceneCase testCase)
        {
            runtimeConfig.probabilityThreshold = testCase.threshold;
            bench.liquidThicknessMultiplier = testCase.thickness;

            if (testCase.mode == CaseMode.Scene) {
                useTrainImageModeField.SetValue(bench, false);
                floorIndexField.SetValue(bench, testCase.floorIndex);
                liquidIndexField.SetValue(bench, testCase.liquidIndex);
                distanceIndexField.SetValue(bench, testCase.distanceIndex);
                applyFloorMethod.Invoke(bench, null);
                applyWallMethod.Invoke(bench, null);
                applyLightingMethod.Invoke(bench, null);
                spawnCurrentLiquidMethod.Invoke(bench, null);
                applyTrainImageModeStateMethod.Invoke(bench, null);
                return;
            }

            int sampleIndex = ResolveTrainSampleIndex(testCase.trainLabelContains);
            trainImageIndexField.SetValue(bench, sampleIndex);
            useTrainImageModeField.SetValue(bench, true);
            applyTrainImageModeStateMethod.Invoke(bench, null);
            ensureTrainImageFrameMethod.Invoke(bench, null);
        }

        int ResolveTrainSampleIndex(string contains)
        {
            string[] labels = bench.trainSampleLabels;
            if (labels == null || labels.Length == 0) {
                return 0;
            }

            for (int i = 0; i < labels.Length; i++) {
                if (!string.IsNullOrEmpty(labels[i]) && labels[i].IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0) {
                    return i;
                }
            }

            return 0;
        }

        string ResolveLiquidName(SceneCase testCase)
        {
            if (testCase.mode == CaseMode.Train) {
                return "Water";
            }

            return SafeString(resolveLiquidLabelMethod.Invoke(bench, null));
        }

        InferenceSnapshot CaptureSnapshot(string inputLabel, string outputLabel)
        {
            detector.ResetRuntimeStats();
            detector.SetInferenceEnabled(true);
            object groundTruth = useTrainImageModeField.GetValue(bench) is bool trainMode && trainMode
                ? buildCurrentTrainGroundTruthMethod.Invoke(bench, null)
                : null;
            detector.RunInference(groundTruth as RobotViewAnalysisResult);
            RobotViewSegmentationResult result = detector.LatestResult;

            Rect expectedBounds = default;
            bool hasExpectedBounds = TryGetExpectedBounds(out expectedBounds);
            float rawIou = 0f;
            float rawCoverage = 0f;
            float rawPrecision = 0f;
            if (result != null && result.hasRawCandidate && hasExpectedBounds) {
                ComputeOverlap(result.rawNormalizedBounds, expectedBounds, out rawIou, out rawCoverage, out rawPrecision);
            }

            return new InferenceSnapshot {
                accepted = result != null && result.HasLiquid,
                status = result != null ? result.detectionStatus : "null",
                confidence = result != null ? result.confidence : 0f,
                rawArea = result != null ? result.rawLiquidPixelRatio : 0f,
                acceptedArea = result != null && result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f,
                rawIou = rawIou,
                rawCoverage = rawCoverage,
                rawPrecision = rawPrecision,
                rejection = result != null ? result.rawRejectionReason : "null",
                inputMode = inputLabel,
                outputMode = outputLabel
            };
        }

        bool TryGetExpectedBounds(out Rect rect)
        {
            object[] args = { null };
            bool ok = (bool)tryGetExpectedLiquidBoundsMethod.Invoke(bench, args);
            rect = ok && args[0] is Rect value ? value : default;
            return ok;
        }

        static bool IsBetter(InferenceSnapshot candidate, InferenceSnapshot currentBest)
        {
            if (candidate == null) {
                return false;
            }

            if (currentBest == null) {
                return true;
            }

            if (candidate.accepted != currentBest.accepted) {
                return candidate.accepted;
            }

            if (!Mathf.Approximately(candidate.rawIou, currentBest.rawIou)) {
                return candidate.rawIou > currentBest.rawIou;
            }

            if (!Mathf.Approximately(candidate.rawCoverage, currentBest.rawCoverage)) {
                return candidate.rawCoverage > currentBest.rawCoverage;
            }

            if (!Mathf.Approximately(candidate.rawArea, currentBest.rawArea)) {
                return candidate.rawArea > currentBest.rawArea;
            }

            return candidate.confidence > currentBest.confidence;
        }

        static string FormatSnapshot(InferenceSnapshot snapshot)
        {
            if (snapshot == null) {
                return "null";
            }

            return $"accepted={snapshot.accepted}, iou={snapshot.rawIou:0.000}, raw={snapshot.rawArea:0.0000}, rej={snapshot.rejection}, input={snapshot.inputMode}, output={snapshot.outputMode}";
        }

        void Finish()
        {
            if (done) {
                return;
            }

            done = true;
            Directory.CreateDirectory(ReportDirectory);
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[SegFormerRootCause] Report written: {reportPath}");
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

    static SegFormerBenchRootCauseRunner()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    [MenuItem("Tools/Robot Vacuum/Run SegFormer Root Cause")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            Debug.LogWarning("[SegFormerRootCause] Wait until play mode fully stops first.");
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
