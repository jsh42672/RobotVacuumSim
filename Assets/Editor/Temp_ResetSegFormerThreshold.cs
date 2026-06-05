using UnityEngine;
using UnityEditor;

public static class Temp_ResetSegFormerThreshold
{
    public static void Execute()
    {
        string[] guids = AssetDatabase.FindAssets("RobotViewSegFormerUnitySceneConfig_RgbRelaxed");
        if (guids.Length == 0) { Debug.LogError("[Reset] SegFormer config not found!"); return; }

        string path = AssetDatabase.GUIDToAssetPath(guids[0]);
        var cfg = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(path);
        if (cfg == null) { Debug.LogError($"[Reset] Could not load config at {path}"); return; }

        float before = cfg.probabilityThreshold;
        cfg.probabilityThreshold = 0.54f;
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();

        Debug.Log($"[Reset] SegFormer threshold: {before:F4} → 0.54 (saved)");

        // 런타임 Detector도 즉시 반영
        var detector = Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (detector != null && detector.config == cfg) {
            Debug.Log("[Reset] Detector config 일치 - 런타임에도 반영됨");
        } else if (detector != null) {
            Debug.Log($"[Reset] Detector config = {(detector.config != null ? detector.config.name : "null")} (다른 config 사용 중)");
        }
    }
}
