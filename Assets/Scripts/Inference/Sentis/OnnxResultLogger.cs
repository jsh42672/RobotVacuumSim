using UnityEngine;

[RequireComponent(typeof(RobotViewSegmentationSentisDetector))]
public class OnnxResultLogger : MonoBehaviour
{
    RobotViewSegmentationSentisDetector detector;

    void Awake()
    {
        detector = GetComponent<RobotViewSegmentationSentisDetector>();
        detector.SegmentationUpdated += OnResult;
    }

    void Start()
    {
        if (detector == null || !detector.HasValidModel) return;
        var cfg = detector.config;
        if (cfg == null) return;
        Debug.Log(
            $"[ONNX Init] Model: {(cfg.modelAsset != null ? cfg.modelAsset.name : "null")}\n" +
            $"  Input: {detector.RuntimeInputResolution.x}x{detector.RuntimeInputResolution.y}" +
            $" | ValueMode: {cfg.inputValueMode} | Channel: {cfg.inputChannelOrder} | Gamma: {cfg.inputGamma:0.####}\n" +
            $"  Output: '{cfg.outputName}' | IsLogits: {cfg.outputIsLogits} | LiquidClass: {cfg.liquidClassIndex}\n" +
            $"  Threshold: {cfg.probabilityThreshold:0.##} | ROI: top {cfg.roiTopRemoveRatio * 100:0}% removed\n" +
            $"  Backend: {detector.ActiveBackendLabel}"
        );
    }

    void OnResult(RobotViewSegmentationResult result)
    {
        if (result == null) return;
        Debug.Log(
            $"[ONNX Result] {(result.HasLiquid ? "LIQUID" : "no liquid")} | " +
            $"conf={result.confidence:0.###} | rawRatio={result.rawLiquidPixelRatio:0.00000} | " +
            $"status={result.detectionStatus} | reject={result.rawRejectionReason} | " +
            $"fps={detector.LastInferenceFps:0.#}"
        );
    }

    void OnDestroy()
    {
        if (detector != null)
            detector.SegmentationUpdated -= OnResult;
    }
}
