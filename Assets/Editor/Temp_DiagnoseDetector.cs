using UnityEngine;
using UnityEditor;

public static class Temp_DiagnoseDetector
{
    public static void Execute()
    {
        var detector = Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (detector == null) { Debug.LogError("[Diag] RobotViewSegmentationSentisDetector not found!"); return; }

        Debug.Log("=== Detector State ===");
        Debug.Log($"  GameObject: {detector.gameObject.name} (active={detector.gameObject.activeInHierarchy})");
        Debug.Log($"  inferenceEnabled: {detector.inferenceEnabled}");
        Debug.Log($"  runContinuously:  {detector.runContinuously}");
        Debug.Log($"  runOnStart:       {detector.runOnStart}");
        Debug.Log($"  IsInitialized:    {detector.IsInitialized}");
        Debug.Log($"  activeSlotIndex:  {detector.activeSlotIndex}");
        Debug.Log($"  HasValidModel:    {detector.HasValidModel}");
        Debug.Log($"  LastRuntimeStatus: {detector.LastRuntimeStatus}");
        Debug.Log($"  TotalInference:   {detector.TotalInferenceCount}");
        Debug.Log($"  SuccessInference: {detector.SuccessfulInferenceCount}");
        Debug.Log($"  FailedInference:  {detector.FailedInferenceCount}");

        var cfg = detector.config;
        if (cfg == null) {
            Debug.LogWarning("  config: NULL!");
        } else {
            Debug.Log($"  config: {cfg.name}");
            Debug.Log($"    modelAsset: {(cfg.modelAsset != null ? cfg.modelAsset.name : "NULL")}");
            Debug.Log($"    modelType: {cfg.modelType}");
            Debug.Log($"    outputName: {cfg.outputName}");
            Debug.Log($"    outputIsLogits: {cfg.outputIsLogits}");
            Debug.Log($"    threshold: {cfg.probabilityThreshold}");
            Debug.Log($"    inputValueMode: {cfg.inputValueMode}");
            Debug.Log($"    computeGT: {cfg.computeGroundTruthMetrics}");
            Debug.Log($"    requireGT: {cfg.requireGroundTruthCoverage}");
        }

        Debug.Log("=== Model Slots ===");
        if (detector.modelSlots == null || detector.modelSlots.Length == 0) {
            Debug.LogWarning("  modelSlots: empty or null!");
        } else {
            for (int i = 0; i < detector.modelSlots.Length; i++) {
                var slot = detector.modelSlots[i];
                string model = slot.config != null ? slot.config.name : "NULL";
                string asset = (slot.config != null && slot.config.modelAsset != null) ? slot.config.modelAsset.name : "NULL";
                Debug.Log($"  [{i}] label={slot.label} | config={model} | model={asset}");
            }
        }

        Debug.Log("=== Camera Connection ===");
        var cam = detector.robotDownCamera;
        if (cam == null) {
            Debug.LogWarning("  robotDownCamera: NULL!");
        } else {
            Debug.Log($"  robotDownCamera: {cam.gameObject.name}");
            Debug.Log($"    targetTexture: {(cam.targetTexture != null ? cam.targetTexture.name : "NULL")}");
            Debug.Log($"    CaptureCamera: {(cam.CaptureCamera != null ? cam.CaptureCamera.name : "NULL")}");
        }

        Debug.Log("=== Mask Overlay ===");
        var overlays = Object.FindObjectsByType<SegmentationOverlayRenderer>(FindObjectsInactive.Exclude);
        if (overlays == null || overlays.Length == 0) {
            Debug.LogWarning("  SegmentationOverlayRenderer: not found!");
        } else {
            foreach (var o in overlays) {
                Debug.Log($"  Overlay GO: {o.gameObject.name} active={o.gameObject.activeInHierarchy} enabled={o.enabled}");
            }
        }

        Debug.Log("=== SimulationManager ===");
        var sm = Object.FindAnyObjectByType<SimulationManager>();
        if (sm == null) {
            Debug.LogWarning("  SimulationManager: not found!");
        } else {
            Debug.Log($"  SimulationManager: {sm.gameObject.name}");
            Debug.Log($"  robotViewSegmentationDetector: {(sm.robotViewSegmentationDetector != null ? sm.robotViewSegmentationDetector.gameObject.name : "NULL")}");
            Debug.Log($"  allowRobotViewSegmentationInference (via CanRun): {sm.CanRunRobotViewSegmentationInference()}");
        }

        Debug.Log("=== DONE ===");
    }
}
