using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ConfigureDetectorModelSlots
{
    const string SegFormerConfigPath = "Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset";
    const string DeepLabConfigPath   = "Assets/ScriptableObjects/Inference/RobotViewDeepLabV3Roi40TransferConfig.asset";

    [MenuItem("Tools/Robot Vacuum/Configure Detector Model Slots")]
    public static void Configure()
    {
        var segFormerConfig = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(SegFormerConfigPath);
        var deepLabConfig   = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(DeepLabConfigPath);

        if (segFormerConfig == null) { Debug.LogError($"[CMP-01] SegFormer config not found at {SegFormerConfigPath}"); return; }
        if (deepLabConfig == null)   { Debug.LogError($"[CMP-01] DeepLabV3+ config not found at {DeepLabConfigPath}"); return; }

        var detectors = Object.FindObjectsByType<RobotViewSegmentationSentisDetector>(
            FindObjectsInactive.Include);

        if (detectors == null || detectors.Length == 0) {
            Debug.LogWarning("[CMP-01] No RobotViewSegmentationSentisDetector found in scene.");
            return;
        }

        foreach (var detector in detectors) {
            Undo.RecordObject(detector, "Configure Detector Model Slots");
            detector.modelSlots = new[] {
                new RobotViewSegmentationModelSlot { label = "SegFormer",    config = segFormerConfig },
                new RobotViewSegmentationModelSlot { label = "DeepLabV3+",   config = deepLabConfig   }
            };
            detector.activeSlotIndex = 0;
            // Keep config pointing at the active slot's config for clarity
            detector.config = segFormerConfig;
            EditorUtility.SetDirty(detector);
            Debug.Log($"[CMP-01] Configured model slots on '{detector.name}' — slot0=SegFormer, slot1=DeepLabV3+");
        }

        // Save the scene so the slots persist
        var scene = SceneManager.GetActiveScene();
        if (!string.IsNullOrEmpty(scene.path)) {
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log($"[CMP-01] Scene saved: {scene.path}");
        }
    }
}
