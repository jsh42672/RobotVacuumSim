using System.IO;
using Unity.InferenceEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class RobotViewWaterOnnxInstaller
{
    const string ModelPath = "Assets/MLModels/ONNX/water_deeplabv3_roi40_epoch50.onnx";
    const string LabelsPath = "Assets/MLModels/ONNX/water_deeplabv3_roi40_epoch50.labels.txt";
    const string ConfigPath = "Assets/ScriptableObjects/Inference/RobotViewWaterDeepLabV3Roi40Config.asset";
    const string MainScenePath = "Assets/Scenes/MainScene.unity";

    static RobotViewWaterOnnxInstaller()
    {
        EditorApplication.delayCall += TryAutoInstallDefaultWaterModel;
    }

    [MenuItem("RobotVacuumSim/Inference/Install Water DeepLabV3 ROI40 ONNX")]
    public static void TryInstallDefaultWaterModel()
    {
        if (!CanModifyAssetsAndScenes()) {
            Debug.Log("Water ONNX installer skipped: installation is only allowed in Edit Mode.");
            return;
        }

        if (!File.Exists(ModelPath)) {
            return;
        }

        AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(LabelsPath, ImportAssetOptions.ForceUpdate);

        ModelAsset modelAsset = AssetDatabase.LoadAssetAtPath<ModelAsset>(ModelPath);
        TextAsset labelsAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(LabelsPath);
        if (modelAsset == null) {
            Debug.LogWarning($"Water ONNX installer: Unity has not imported '{ModelPath}' as a ModelAsset yet. Wait for import, then run RobotVacuumSim > Inference > Install Water DeepLabV3 ROI40 ONNX.");
            return;
        }

        RobotViewSegmentationSentisConfig config = LoadOrCreateConfig();
        bool configChanged = ConfigureModel(config, modelAsset, labelsAsset);
        OpenMainSceneIfNeeded();
        RobotViewSegmentationSentisDetector detector = EnsureDetector(config, out bool sceneChanged);

        sceneChanged |= LinkSceneReferences(detector);

        if (configChanged) {
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
        }

        if (sceneChanged) {
            Scene activeScene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
        }
    }

    [MenuItem("RobotVacuumSim/Inference/Install Water DeepLabV3 ROI40 ONNX", true)]
    static bool CanInstallDefaultWaterModelFromMenu()
    {
        return CanModifyAssetsAndScenes();
    }

    static void TryAutoInstallDefaultWaterModel()
    {
        if (!CanModifyAssetsAndScenes()) {
            return;
        }

        TryInstallDefaultWaterModel();
    }

    static bool CanModifyAssetsAndScenes()
    {
        return !Application.isPlaying
            && !EditorApplication.isPlaying
            && !EditorApplication.isPlayingOrWillChangePlaymode
            && !EditorApplication.isCompiling;
    }

    static RobotViewSegmentationSentisConfig LoadOrCreateConfig()
    {
        RobotViewSegmentationSentisConfig config = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(ConfigPath);
        if (config != null) {
            return config;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
        config = ScriptableObject.CreateInstance<RobotViewSegmentationSentisConfig>();
        AssetDatabase.CreateAsset(config, ConfigPath);
        return config;
    }

    static bool ConfigureModel(RobotViewSegmentationSentisConfig config, ModelAsset modelAsset, TextAsset labelsAsset)
    {
        bool changed = false;
        changed |= SetObject(ref config.modelAsset, modelAsset);
        changed |= SetObject(ref config.labelsAsset, labelsAsset);
        changed |= SetValue(ref config.modelType, RobotViewSegmentationModelType.DeepLabV3Plus);
        changed |= SetValue(ref config.backend, RobotViewSegmentationSentisConfig.InferenceBackend.GPUCompute);
        changed |= SetValue(ref config.inputResolution, new Vector2Int(512, 512));
        changed |= SetValue(ref config.autoDetectInputResolution, true);
        changed |= SetValue(ref config.fallbackInputResolution, new Vector2Int(512, 512));
        changed |= SetValue(ref config.useManualScheduling, true);
        changed |= SetValue(ref config.layersPerFrame, 8);
        changed |= SetValue(ref config.useRoiLetterboxPreprocessing, true);
        changed |= SetValue(ref config.roiTopRemoveRatio, 0.4f);
        changed |= SetValue(ref config.letterboxFillColor, Color.black);
        changed |= SetValue(ref config.generateSourceResolutionMaskTexture, false);
        changed |= SetValue(ref config.computeGroundTruthMetrics, false);
        changed |= SetValue(ref config.outputName, "logits");
        changed |= SetValue(ref config.autoDetectOutputLayout, true);
        changed |= SetValue(ref config.outputChannelsFirst, true);
        changed |= SetValue(ref config.outputIsLogits, true);
        changed |= SetValue(ref config.outputIsClassIndexMask, false);
        changed |= SetValue(ref config.flipVerticalOutput, false);
        changed |= SetValue(ref config.liquidClassIndex, 1);
        changed |= SetValue(ref config.probabilityThreshold, 0.5f);
        changed |= SetValue(ref config.minLiquidPixelRatio, 0.0025f);
        changed |= SetValue(ref config.iouSuccessThreshold, 0.9f);
        changed |= SetValue(ref config.groundTruthAlphaThreshold, 0.02f);
        changed |= SetValue(ref config.maskOverlayColor, new Color(0.1f, 0.95f, 0.45f, 0.42f));
        return changed;
    }

    static RobotViewSegmentationSentisDetector EnsureDetector(RobotViewSegmentationSentisConfig config, out bool changed)
    {
        changed = false;
        RobotViewSegmentationSentisDetector detector = FindSceneObject<RobotViewSegmentationSentisDetector>();
        RobotDownCameraController robotCamera = FindSceneObject<RobotDownCameraController>();

        if (detector == null && robotCamera != null) {
            detector = Undo.AddComponent<RobotViewSegmentationSentisDetector>(robotCamera.gameObject);
            changed = true;
        }

        if (detector == null) {
            return null;
        }

        changed |= SetObject(ref detector.robotDownCamera, robotCamera);
        if (detector.config == null) {
            changed |= SetObject(ref detector.config, config);
        }
        changed |= SetValue(ref detector.runOnStart, true);
        changed |= SetValue(ref detector.runContinuously, true);
        changed |= SetValue(ref detector.inferenceInterval, 0.5f);
        changed |= SetValue(ref detector.verboseLogging, false);

        if (changed) {
            EditorUtility.SetDirty(detector);
        }

        return detector;
    }

    static bool LinkSceneReferences(RobotViewSegmentationSentisDetector detector)
    {
        if (detector == null) {
            return false;
        }

        bool changed = false;
        SimulationManager simulationManager = FindSceneObject<SimulationManager>();
        if (simulationManager != null) {
            changed |= SetObject(ref simulationManager.robotViewSegmentationDetector, detector);
            changed |= SetValue(ref simulationManager.notifyRobotControllerFromPredictions, true);
            changed |= SetValue(ref simulationManager.notifyRobotControllerFromGroundTruth, false);
            changed |= SetValue(ref simulationManager.driveSegmentationInferenceFromRobotViewAnalysis, true);
            if (changed) {
                EditorUtility.SetDirty(simulationManager);
            }
        }

        SimulationDashboardUI dashboard = FindSceneObject<SimulationDashboardUI>();
        if (dashboard != null) {
            bool dashboardChanged = SetObject(ref dashboard.segmentationDetector, detector);
            if (dashboardChanged) {
                EditorUtility.SetDirty(dashboard);
                changed = true;
            }
        }

        PresentationWireframeUI wireframe = FindSceneObject<PresentationWireframeUI>();
        if (wireframe != null) {
            bool wireframeChanged = SetObject(ref wireframe.segmentationDetector, detector);
            if (wireframeChanged) {
                EditorUtility.SetDirty(wireframe);
                changed = true;
            }
        }

        return changed;
    }

    static void OpenMainSceneIfNeeded()
    {
        if (!File.Exists(MainScenePath)) {
            return;
        }

        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.IsValid() && activeScene.path == MainScenePath) {
            return;
        }

        // Don't switch away from an intentionally-opened scene (e.g. the SegFormer test bench).
        // Only auto-open MainScene when no valid scene is loaded yet.
        if (activeScene.IsValid() && !string.IsNullOrEmpty(activeScene.path)) {
            return;
        }

        EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
    }

    static T FindSceneObject<T>() where T : Object
    {
        T[] objects = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        return objects != null && objects.Length > 0 ? objects[0] : null;
    }

    static bool SetObject<T>(ref T current, T value) where T : Object
    {
        if (current == value) {
            return false;
        }

        current = value;
        return true;
    }

    static bool SetValue<T>(ref T current, T value)
    {
        if (Equals(current, value)) {
            return false;
        }

        current = value;
        return true;
    }
}
