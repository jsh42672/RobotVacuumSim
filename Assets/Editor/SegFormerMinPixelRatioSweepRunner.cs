using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class SegFormerMinPixelRatioSweepRunner
{
    const string ScenePath = "Assets/Scenes/RobotViewSegFormerUnityScene.unity";
    const string TriggerFilePath = "Library/SegFormerBenchReports/min_ratio.pending";
    const string ReportDirectory = "Library/SegFormerBenchReports";

    static Session session;

    [Serializable]
    sealed class SweepCase
    {
        public string name;
        public int floorIndex;
        public int liquidIndex;
        public int distanceIndex;
        public float threshold;
        public int inputChannelOrder;
        public int inputValueMode;
    }

    [Serializable]
    sealed class SweepResult
    {
        public string caseName;
        public float minLiquidPixelRatio;
        public bool accepted;
        public string status;
        public float confidence;
        public float rawArea;
        public float acceptedArea;
        public float rawIou;
        public string rejection;
    }

    [Serializable]
    sealed class SweepReport
    {
        public string generatedAt;
        public string scene;
        public string model;
        public List<SweepResult> results = new List<SweepResult>();
    }

    sealed class Session
    {
        readonly SweepCase[] cases = {
            new SweepCase {
                name = "default_mid_water_rgb_imagenet",
                floorIndex = 3,
                liquidIndex = 0,
                distanceIndex = 2,
                threshold = 0.55f,
                inputChannelOrder = 0,
                inputValueMode = 2
            },
            new SweepCase {
                name = "default_mid_milk_rgb_imagenet",
                floorIndex = 3,
                liquidIndex = 1,
                distanceIndex = 2,
                threshold = 0.55f,
                inputChannelOrder = 0,
                inputValueMode = 2
            },
            new SweepCase {
                name = "default_mid_honey_rgb_imagenet",
                floorIndex = 3,
                liquidIndex = 2,
                distanceIndex = 2,
                threshold = 0.55f,
                inputChannelOrder = 0,
                inputValueMode = 2
            }
        };

        readonly float[] minRatios = { 0.0025f, 0.0020f, 0.0015f, 0.0010f, 0.0005f };
        readonly SweepReport report = new SweepReport();
        readonly BindingFlags instanceNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;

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

                RunSweep();
                Finish();
            }
            catch (Exception exception) {
                Debug.LogError($"[SegFormerMinRatio] Failed: {exception}");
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
            applyFloorMethod = RequireMethod("ApplyFloor");
            applyWallMethod = RequireMethod("ApplyWall");
            applyLightingMethod = RequireMethod("ApplyLighting");
            spawnCurrentLiquidMethod = RequireMethod("SpawnCurrentLiquid");
            tryGetExpectedLiquidBoundsMethod = RequireMethod("TryGetExpectedLiquidBounds");

            runtimeConfig.useManualScheduling = false;
            detector.runContinuously = false;
            detector.SetInferenceEnabled(true);

            report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            report.scene = ScenePath;
            report.model = runtimeConfig.modelAsset != null ? runtimeConfig.modelAsset.name : "(missing)";
            reportPath = Path.Combine(ReportDirectory, $"segformer_min_ratio_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            Debug.Log($"[SegFormerMinRatio] Initialized. Report path: {reportPath}");
            return true;
        }

        void RunSweep()
        {
            float originalMinRatio = runtimeConfig.minLiquidPixelRatio;
            int originalChannelOrder = (int)runtimeConfig.inputChannelOrder;
            int originalValueMode = (int)runtimeConfig.inputValueMode;

            foreach (SweepCase sweepCase in cases) {
                floorIndexField.SetValue(bench, sweepCase.floorIndex);
                liquidIndexField.SetValue(bench, sweepCase.liquidIndex);
                distanceIndexField.SetValue(bench, sweepCase.distanceIndex);
                runtimeConfig.probabilityThreshold = sweepCase.threshold;
                runtimeConfig.inputChannelOrder = (RobotViewSegmentationSentisConfig.InputChannelOrder)sweepCase.inputChannelOrder;
                runtimeConfig.inputValueMode = (RobotViewSegmentationSentisConfig.InputValueMode)sweepCase.inputValueMode;
                applyFloorMethod.Invoke(bench, null);
                applyWallMethod.Invoke(bench, null);
                applyLightingMethod.Invoke(bench, null);
                spawnCurrentLiquidMethod.Invoke(bench, null);
                if (robotCamera != null) {
                    robotCamera.Render();
                }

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
                    if (result != null && result.hasRawCandidate && TryGetExpectedBounds(out Rect expected)) {
                        ComputeOverlap(result.rawNormalizedBounds, expected, out rawIou);
                    }

                    var entry = new SweepResult {
                        caseName = sweepCase.name,
                        minLiquidPixelRatio = minRatio,
                        accepted = result != null && result.HasLiquid,
                        status = result != null ? result.detectionStatus : "null",
                        confidence = result != null ? result.confidence : 0f,
                        rawArea = result != null ? result.rawLiquidPixelRatio : 0f,
                        acceptedArea = result != null && result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f,
                        rawIou = rawIou,
                        rejection = result != null ? result.rawRejectionReason : "null"
                    };
                    report.results.Add(entry);
                    Debug.Log($"[SegFormerMinRatio] {entry.caseName} | min={entry.minLiquidPixelRatio:0.0000} | accepted={entry.accepted} | raw={entry.rawArea:0.0000} | iou={entry.rawIou:0.000} | rej={entry.rejection}");
                }
            }

            runtimeConfig.minLiquidPixelRatio = originalMinRatio;
            runtimeConfig.inputChannelOrder = (RobotViewSegmentationSentisConfig.InputChannelOrder)originalChannelOrder;
            runtimeConfig.inputValueMode = (RobotViewSegmentationSentisConfig.InputValueMode)originalValueMode;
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
            Debug.Log($"[SegFormerMinRatio] Report written: {reportPath}");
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
    }

    static SegFormerMinPixelRatioSweepRunner()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    [MenuItem("Tools/Robot Vacuum/Run SegFormer Min Pixel Ratio Sweep")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            Debug.LogWarning("[SegFormerMinRatio] Wait until play mode fully stops first.");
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
