using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class RobotViewOnnxSceneLiquidSmokeRunner
{
    const string ScenePath = "Assets/Scenes/RobotViewOnnxTestScene.unity";
    const string TriggerFilePath = "Library/RobotViewOnnxTestReports/liquid_smoke.pending";
    const string ReportDirectory = "Library/RobotViewOnnxTestReports";
    const string CaptureDirectory = "RobotViewOnnxTestCaptures";

    static readonly SegFormerConfigChoice[] ConfigChoices = {
        new SegFormerConfigChoice("RgbRelaxed", "Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset"),
        new SegFormerConfigChoice("RgbImageNet", "Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig.asset"),
        new SegFormerConfigChoice("BgrImageNet", "Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_BgrImageNet.asset"),
        new SegFormerConfigChoice("Candidate", "Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_Candidate.asset")
    };

    static readonly float[] Thresholds = { 0.50f, 0.54f, 0.56f, 0.58f, 0.60f };
    static Session session;

    readonly struct SegFormerConfigChoice
    {
        public readonly string label;
        public readonly string path;

        public SegFormerConfigChoice(string label, string path)
        {
            this.label = label;
            this.path = path;
        }
    }

    [Serializable]
    sealed class SmokeCase
    {
        public string name;
        public int liquidIndex;
        public int distanceIndex;
        public bool spawnLiquid;
    }

    [Serializable]
    sealed class SmokeResult
    {
        public string caseName;
        public string configName;
        public string configPath;
        public string model;
        public string liquid;
        public bool spawnLiquid;
        public float distanceMeters;
        public float probabilityThreshold;
        public bool accepted;
        public string status;
        public float confidence;
        public float rawArea;
        public float acceptedArea;
        public float rawIou;
        public float rawCoverage;
        public float rawPrecision;
        public string rejection;
        public SerializableRect acceptedBounds;
        public SerializableRect rawBounds;
        public SerializableRect expectedBounds;
        public string debugFolder;
        public string runtimeStatus;
        public string runtimeError;
    }

    [Serializable]
    sealed class SmokeReport
    {
        public string generatedAt;
        public string scene;
        public string runner;
        public List<SmokeResult> results = new List<SmokeResult>();
    }

    sealed class Session
    {
        readonly SmokeCase[] cases = {
            new SmokeCase { name = "no_liquid_near", liquidIndex = 0, distanceIndex = 0, spawnLiquid = false },
            new SmokeCase { name = "liquid0_near", liquidIndex = 0, distanceIndex = 0, spawnLiquid = true },
            new SmokeCase { name = "liquid0_mid", liquidIndex = 0, distanceIndex = 1, spawnLiquid = true },
            new SmokeCase { name = "liquid0_far", liquidIndex = 0, distanceIndex = 2, spawnLiquid = true },
            new SmokeCase { name = "liquid1_mid", liquidIndex = 1, distanceIndex = 1, spawnLiquid = true }
        };

        readonly BindingFlags instanceNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly SmokeReport report = new SmokeReport();

        RobotViewOnnxTestBench bench;
        RobotViewSegmentationSentisDetector detector;
        RobotViewSegmentationSentisConfig originalDetectorConfig;
        RobotViewSegmentationSentisConfig originalRuntimeConfig;
        RobotViewSegmentationSentisConfig runtimeConfig;
        Camera robotCamera;
        FieldInfo runtimeConfigField;
        FieldInfo liquidIndexField;
        FieldInfo distanceIndexField;
        FieldInfo currentLiquidField;
        MethodInfo clearCurrentLiquidMethod;
        MethodInfo spawnCurrentLiquidMethod;
        MethodInfo resolveLiquidLabelMethod;
        MethodInfo tryGetExpectedLiquidBoundsMethod;
        MethodInfo saveOnnxDebugBundleMethod;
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

                RunSmoke();
                Finish();
            }
            catch (Exception exception) {
                Debug.LogError($"[RobotViewOnnxSmoke] Failed: {exception}");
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
            runtimeConfigField = RequireField("runtimeConfig");
            runtimeConfig = runtimeConfigField.GetValue(bench) as RobotViewSegmentationSentisConfig;
            robotCamera = GetPrivateField<Camera>(bench, "robotCamera");
            if (detector == null || runtimeConfig == null || !detector.IsInitialized) {
                return false;
            }

            originalDetectorConfig = detector.config;
            originalRuntimeConfig = runtimeConfig;
            liquidIndexField = RequireField("liquidIndex");
            distanceIndexField = RequireField("distanceIndex");
            currentLiquidField = RequireField("currentLiquid");
            clearCurrentLiquidMethod = RequireMethod("ClearCurrentLiquid");
            spawnCurrentLiquidMethod = RequireMethod("SpawnCurrentLiquid");
            resolveLiquidLabelMethod = RequireMethod("ResolveLiquidLabel");
            tryGetExpectedLiquidBoundsMethod = RequireMethod("TryGetExpectedLiquidBounds");
            saveOnnxDebugBundleMethod = RequireMethod("SaveOnnxDebugBundle");

            report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            report.scene = ScenePath;
            report.runner = "SegFormer config/threshold visual smoke";
            reportPath = Path.Combine(ReportDirectory, $"robotview_segformer_liquid_smoke_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            Debug.Log($"[RobotViewOnnxSmoke] Initialized SegFormer comparison. Report path: {reportPath}");
            return true;
        }

        void RunSmoke()
        {
            foreach (SegFormerConfigChoice choice in ConfigChoices) {
                RobotViewSegmentationSentisConfig sourceConfig = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(choice.path);
                if (sourceConfig == null) {
                    Debug.LogWarning($"[RobotViewOnnxSmoke] Missing SegFormer config: {choice.path}");
                    continue;
                }

                ApplyConfig(choice, sourceConfig);
                foreach (float threshold in Thresholds) {
                    runtimeConfig.probabilityThreshold = threshold;
                    foreach (SmokeCase smokeCase in cases) {
                        PrepareCase(smokeCase);
                        Capture(smokeCase, choice, threshold);
                    }
                }
            }
        }

        void ApplyConfig(SegFormerConfigChoice choice, RobotViewSegmentationSentisConfig sourceConfig)
        {
            if (runtimeConfig != null && runtimeConfig != originalRuntimeConfig) {
                UnityEngine.Object.DestroyImmediate(runtimeConfig);
            }

            runtimeConfig = UnityEngine.Object.Instantiate(sourceConfig);
            runtimeConfig.name = $"{sourceConfig.name}_RuntimeSmoke";
            runtimeConfig.generateSourceResolutionMaskTexture = true;
            runtimeConfig.computeGroundTruthMetrics = true;
            runtimeConfig.useManualScheduling = false;
            runtimeConfigField.SetValue(bench, runtimeConfig);

            detector.runContinuously = false;
            detector.SetInferenceEnabled(false);
            detector.config = runtimeConfig;
            detector.Initialize();
            detector.ResetRuntimeStats();
            detector.SetInferenceEnabled(true);
            Debug.Log($"[RobotViewOnnxSmoke] Applied {choice.label}: {choice.path}");
        }

        void Capture(SmokeCase smokeCase, SegFormerConfigChoice choice, float threshold)
        {
            detector.ResetRuntimeStats();
            detector.SetInferenceEnabled(true);
            if (robotCamera != null) {
                robotCamera.Render();
            }

            detector.RunInference();

            RobotViewSegmentationResult result = detector.LatestResult;
            Rect expected = Rect.zero;
            bool hasExpected = smokeCase.spawnLiquid && TryGetExpectedBounds(out expected);
            float rawIou = 0f;
            float rawCoverage = 0f;
            float rawPrecision = 0f;
            if (hasExpected && result != null && result.hasRawCandidate) {
                ComputeOverlap(result.rawNormalizedBounds, expected, out rawIou, out rawCoverage, out rawPrecision);
            }

            string debugFolder = SaveDebugBundle(choice, smokeCase, threshold);
            SmokeResult entry = new SmokeResult {
                caseName = smokeCase.name,
                configName = choice.label,
                configPath = choice.path,
                model = runtimeConfig != null && runtimeConfig.modelAsset != null ? runtimeConfig.modelAsset.name : "(missing)",
                liquid = smokeCase.spawnLiquid ? SafeString(resolveLiquidLabelMethod.Invoke(bench, null)) : "(none)",
                spawnLiquid = smokeCase.spawnLiquid,
                distanceMeters = ResolveDistance(smokeCase.distanceIndex),
                probabilityThreshold = threshold,
                accepted = result != null && result.HasLiquid,
                status = result != null ? result.detectionStatus : "null",
                confidence = result != null ? result.confidence : 0f,
                rawArea = result != null ? result.rawLiquidPixelRatio : 0f,
                acceptedArea = result != null && result.metrics != null ? result.metrics.predictedLiquidPixelRatio : 0f,
                rawIou = rawIou,
                rawCoverage = rawCoverage,
                rawPrecision = rawPrecision,
                rejection = result != null ? result.rawRejectionReason : "null",
                acceptedBounds = new SerializableRect(result != null ? result.normalizedBounds : Rect.zero),
                rawBounds = new SerializableRect(result != null ? result.rawNormalizedBounds : Rect.zero),
                expectedBounds = new SerializableRect(hasExpected ? expected : Rect.zero),
                debugFolder = debugFolder,
                runtimeStatus = detector.LastRuntimeStatus,
                runtimeError = detector.LastRuntimeError
            };

            report.results.Add(entry);
            Debug.Log(
                $"[RobotViewOnnxSmoke] {entry.configName}/{entry.caseName}/thr={threshold:0.00} | accepted={entry.accepted} " +
                $"conf={entry.confidence:0.000} raw={entry.rawArea:0.0000} area={entry.acceptedArea:0.0000} " +
                $"iou={entry.rawIou:0.000} cov={entry.rawCoverage:0.000} prec={entry.rawPrecision:0.000} " +
                $"rej={entry.rejection} status={entry.status}");
        }

        string SaveDebugBundle(SegFormerConfigChoice choice, SmokeCase smokeCase, float threshold)
        {
            DateTime before = DateTime.Now.AddSeconds(-1);
            saveOnnxDebugBundleMethod.Invoke(bench, null);
            string folder = FindNewestDebugFolder(before);
            if (!string.IsNullOrEmpty(folder)) {
                WriteSmokeContext(folder, choice, smokeCase, threshold);
            }

            return folder;
        }

        static string FindNewestDebugFolder(DateTime after)
        {
            string root = Path.Combine(Application.dataPath, "..", CaptureDirectory);
            if (!Directory.Exists(root)) {
                return string.Empty;
            }

            DirectoryInfo newest = null;
            foreach (string directory in Directory.GetDirectories(root, "debug_*")) {
                DirectoryInfo info = new DirectoryInfo(directory);
                if (info.LastWriteTime < after) {
                    continue;
                }

                if (newest == null || info.LastWriteTime > newest.LastWriteTime) {
                    newest = info;
                }
            }

            return newest != null ? newest.FullName : string.Empty;
        }

        static void WriteSmokeContext(string folder, SegFormerConfigChoice choice, SmokeCase smokeCase, float threshold)
        {
            string safeFolder = folder.Replace("\\", "\\\\");
            string safeConfigPath = choice.path.Replace("\\", "\\\\");
            string json =
                "{\n" +
                $"  \"configName\": \"{choice.label}\",\n" +
                $"  \"configPath\": \"{safeConfigPath}\",\n" +
                $"  \"caseName\": \"{smokeCase.name}\",\n" +
                $"  \"spawnLiquid\": {(smokeCase.spawnLiquid ? "true" : "false")},\n" +
                $"  \"liquidIndex\": {smokeCase.liquidIndex},\n" +
                $"  \"distanceIndex\": {smokeCase.distanceIndex},\n" +
                $"  \"probabilityThreshold\": {threshold.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)},\n" +
                $"  \"debugFolder\": \"{safeFolder}\"\n" +
                "}\n";
            File.WriteAllText(Path.Combine(folder, "smoke_context.json"), json);
        }

        void PrepareCase(SmokeCase smokeCase)
        {
            liquidIndexField.SetValue(bench, Mathf.Max(0, smokeCase.liquidIndex));
            distanceIndexField.SetValue(bench, Mathf.Max(0, smokeCase.distanceIndex));

            if (smokeCase.spawnLiquid) {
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

        float ResolveDistance(int index)
        {
            return bench.testDistances != null && index >= 0 && index < bench.testDistances.Length
                ? bench.testDistances[index]
                : 0f;
        }

        void Finish()
        {
            if (done) {
                return;
            }

            RestoreOriginalConfig();
            done = true;
            Directory.CreateDirectory(ReportDirectory);
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[RobotViewOnnxSmoke] SegFormer comparison report written: {reportPath}");
            EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
        }

        void RestoreOriginalConfig()
        {
            if (detector == null || runtimeConfigField == null) {
                return;
            }

            if (runtimeConfig != null && runtimeConfig != originalRuntimeConfig) {
                UnityEngine.Object.DestroyImmediate(runtimeConfig);
            }

            runtimeConfig = originalRuntimeConfig;
            runtimeConfigField.SetValue(bench, originalRuntimeConfig);
            detector.config = originalDetectorConfig != null ? originalDetectorConfig : originalRuntimeConfig;
            detector.SetInferenceEnabled(false);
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

        static string SafeString(object value)
        {
            return value as string ?? string.Empty;
        }
    }

    static RobotViewOnnxSceneLiquidSmokeRunner()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    [MenuItem("Tools/Robot Vacuum/Run RobotView SegFormer Liquid Smoke")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) {
            Debug.LogWarning("[RobotViewOnnxSmoke] Wait until play mode fully stops first.");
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
