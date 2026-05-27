using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class SegFormerNoLiquidFalsePositiveRunner
{
    const string ScenePath = "Assets/Scenes/RobotViewSegFormerUnityScene.unity";
    const string TriggerFilePath = "Library/SegFormerBenchReports/no_liquid_false_positive.pending";
    const string ReportDirectory = "Library/SegFormerBenchReports";

    static Session session;

    [Serializable]
    sealed class FloorCase
    {
        public string name;
        public int floorIndex;
        public int distanceIndex;
        public float threshold;
    }

    [Serializable]
    sealed class SerializableRect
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
    sealed class FalsePositiveCaseResult
    {
        public string name;
        public string floor;
        public string inputPreprocess;
        public float distanceMeters;
        public float threshold;
        public bool accepted;
        public string status;
        public float confidence;
        public bool hasRawCandidate;
        public float rawMaskArea;
        public string rawRejectionReason;
        public SerializableRect acceptedBounds;
        public SerializableRect rawBounds;
    }

    [Serializable]
    sealed class FalsePositiveReport
    {
        public string generatedAt;
        public string scene;
        public string model;
        public string segmentationConfigName;
        public string outputName;
        public bool outputIsLogits;
        public List<FalsePositiveCaseResult> cases = new List<FalsePositiveCaseResult>();
    }

    sealed class Session
    {
        readonly FloorCase[] cases = {
            new FloorCase { name = "interior_tiles_mid_thr050", floorIndex = 0, distanceIndex = 2, threshold = 0.50f },
            new FloorCase { name = "interior_tiles_near_thr050", floorIndex = 0, distanceIndex = 0, threshold = 0.50f },
            new FloorCase { name = "interior_tiles_near_thr055", floorIndex = 0, distanceIndex = 0, threshold = 0.55f },
            new FloorCase { name = "laminate_mid_thr050", floorIndex = 1, distanceIndex = 2, threshold = 0.50f },
            new FloorCase { name = "laminate_near_thr050", floorIndex = 1, distanceIndex = 0, threshold = 0.50f },
            new FloorCase { name = "laminate_near_thr055", floorIndex = 1, distanceIndex = 0, threshold = 0.55f },
            new FloorCase { name = "wood_plank_mid_thr050", floorIndex = 2, distanceIndex = 2, threshold = 0.50f },
            new FloorCase { name = "wood_plank_near_thr050", floorIndex = 2, distanceIndex = 0, threshold = 0.50f },
            new FloorCase { name = "wood_plank_near_thr055", floorIndex = 2, distanceIndex = 0, threshold = 0.55f },
            new FloorCase { name = "default_mid_thr050", floorIndex = 3, distanceIndex = 2, threshold = 0.50f },
            new FloorCase { name = "default_near_thr050", floorIndex = 3, distanceIndex = 0, threshold = 0.50f },
            new FloorCase { name = "default_near_thr055", floorIndex = 3, distanceIndex = 0, threshold = 0.55f },
            new FloorCase { name = "plain_light_gray_mid_thr050", floorIndex = 4, distanceIndex = 2, threshold = 0.50f },
            new FloorCase { name = "plain_light_gray_near_thr050", floorIndex = 4, distanceIndex = 0, threshold = 0.50f },
            new FloorCase { name = "plain_light_gray_near_thr055", floorIndex = 4, distanceIndex = 0, threshold = 0.55f },
            new FloorCase { name = "plain_warm_tan_mid_thr050", floorIndex = 5, distanceIndex = 2, threshold = 0.50f },
            new FloorCase { name = "plain_warm_tan_near_thr050", floorIndex = 5, distanceIndex = 0, threshold = 0.50f },
            new FloorCase { name = "plain_warm_tan_near_thr055", floorIndex = 5, distanceIndex = 0, threshold = 0.55f },
            new FloorCase { name = "plain_cool_gray_mid_thr050", floorIndex = 6, distanceIndex = 2, threshold = 0.50f },
            new FloorCase { name = "plain_cool_gray_near_thr050", floorIndex = 6, distanceIndex = 0, threshold = 0.50f },
            new FloorCase { name = "plain_cool_gray_near_thr055", floorIndex = 6, distanceIndex = 0, threshold = 0.55f }
        };

        readonly BindingFlags instanceNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly FalsePositiveReport report = new FalsePositiveReport();

        RobotViewOnnxTestBench bench;
        RobotViewSegmentationSentisDetector detector;
        RobotViewSegmentationSentisConfig runtimeConfig;
        Camera robotCamera;
        FieldInfo floorIndexField;
        FieldInfo distanceIndexField;
        FieldInfo currentLiquidField;
        MethodInfo applyFloorMethod;
        MethodInfo applyWallMethod;
        MethodInfo applyLightingMethod;
        MethodInfo clearCurrentLiquidMethod;
        MethodInfo resolveFloorLabelMethod;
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

                RunAllCases();
                Finish();
            }
            catch (Exception exception) {
                Debug.LogError($"[SegFormerNoLiquidFP] Failed: {exception}");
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
            distanceIndexField = RequireField("distanceIndex");
            currentLiquidField = RequireField("currentLiquid");
            applyFloorMethod = RequireMethod("ApplyFloor");
            applyWallMethod = RequireMethod("ApplyWall");
            applyLightingMethod = RequireMethod("ApplyLighting");
            clearCurrentLiquidMethod = RequireMethod("ClearCurrentLiquid");
            resolveFloorLabelMethod = RequireMethod("ResolveFloorLabel");

            runtimeConfig.useManualScheduling = false;
            runtimeConfig.computeGroundTruthMetrics = false;
            detector.runContinuously = false;
            detector.SetInferenceEnabled(true);

            RobotViewSegmentationSentisConfig sourceConfig = GetPrivateField<RobotViewSegmentationSentisConfig>(bench, "segmentationConfig");
            report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            report.scene = ScenePath;
            report.model = runtimeConfig.modelAsset != null ? runtimeConfig.modelAsset.name : "(missing)";
            report.segmentationConfigName = sourceConfig != null ? sourceConfig.name : "(missing)";
            report.outputName = runtimeConfig.outputName;
            report.outputIsLogits = runtimeConfig.outputIsLogits;
            reportPath = Path.Combine(ReportDirectory, $"segformer_no_liquid_false_positive_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            Debug.Log($"[SegFormerNoLiquidFP] Initialized. Report path: {reportPath}");
            return true;
        }

        void RunAllCases()
        {
            foreach (FloorCase floorCase in cases) {
                PrepareCase(floorCase);
                detector.ResetRuntimeStats();
                detector.SetInferenceEnabled(true);
                if (robotCamera != null) {
                    robotCamera.Render();
                }
                detector.RunInference();

                RobotViewSegmentationResult result = detector.LatestResult;
                FalsePositiveCaseResult entry = new FalsePositiveCaseResult {
                    name = floorCase.name,
                    floor = SafeString(resolveFloorLabelMethod.Invoke(bench, null)),
                    inputPreprocess = runtimeConfig.ResolveInputPreprocessLabel(),
                    distanceMeters = bench.testDistances != null && floorCase.distanceIndex >= 0 && floorCase.distanceIndex < bench.testDistances.Length
                        ? bench.testDistances[floorCase.distanceIndex]
                        : 0f,
                    threshold = floorCase.threshold,
                    accepted = result != null && result.HasLiquid,
                    status = result != null ? result.detectionStatus : "null",
                    confidence = result != null ? result.confidence : 0f,
                    hasRawCandidate = result != null && result.hasRawCandidate,
                    rawMaskArea = result != null ? result.rawLiquidPixelRatio : 0f,
                    rawRejectionReason = result != null ? result.rawRejectionReason : "null",
                    acceptedBounds = SerializableRect.FromRect(result != null ? result.normalizedBounds : Rect.zero),
                    rawBounds = SerializableRect.FromRect(result != null ? result.rawNormalizedBounds : Rect.zero)
                };

                report.cases.Add(entry);
                Debug.Log(
                    $"[SegFormerNoLiquidFP] {entry.name} | floor={entry.floor} | input={entry.inputPreprocess} " +
                    $"accepted={entry.accepted} raw={entry.rawMaskArea:0.0000} rej={entry.rawRejectionReason}");
            }
        }

        void PrepareCase(FloorCase floorCase)
        {
            floorIndexField.SetValue(bench, floorCase.floorIndex);
            distanceIndexField.SetValue(bench, floorCase.distanceIndex);
            runtimeConfig.probabilityThreshold = floorCase.threshold;
            applyFloorMethod.Invoke(bench, null);
            applyWallMethod.Invoke(bench, null);
            applyLightingMethod.Invoke(bench, null);
            clearCurrentLiquidMethod.Invoke(bench, null);

            if (bench.placedLiquidRoot != null) {
                bench.placedLiquidRoot.SetActive(false);
            }

            currentLiquidField.SetValue(bench, null);
        }

        void Finish()
        {
            if (done) {
                return;
            }

            done = true;
            Directory.CreateDirectory(ReportDirectory);
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[SegFormerNoLiquidFP] Report written: {reportPath}");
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
    }

    static SegFormerNoLiquidFalsePositiveRunner()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    [MenuItem("Tools/Robot Vacuum/Run SegFormer No-Liquid False Positive Sweep")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            Debug.LogWarning("[SegFormerNoLiquidFP] Wait until play mode fully stops first.");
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
