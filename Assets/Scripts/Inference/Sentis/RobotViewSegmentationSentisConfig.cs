using System;
using Unity.InferenceEngine;
using UnityEngine;

[CreateAssetMenu(fileName = "RobotViewSegmentationSentisConfig", menuName = "RobotVacuumSim/Inference/Robot View Segmentation Sentis Config")]
public class RobotViewSegmentationSentisConfig : ScriptableObject
{
    public enum InputChannelOrder
    {
        RGB,
        BGR
    }

    public enum InputValueMode
    {
        ZeroToOne,
        ZeroTo255,
        ImageNet,
        MinusOneToOne
    }

    public enum InferenceBackend
    {
        GPUCompute,
        CPU
    }

    [Header("Model")]
    public ModelAsset modelAsset;
    public TextAsset labelsAsset;
    public RobotViewSegmentationModelType modelType = RobotViewSegmentationModelType.SegFormer;
    public InferenceBackend backend = InferenceBackend.GPUCompute;

    [Header("Input")]
    public Vector2Int inputResolution = new Vector2Int(512, 512);
    public bool autoDetectInputResolution = true;
    public Vector2Int fallbackInputResolution = new Vector2Int(512, 512);
    public bool useManualScheduling = true;
    public int layersPerFrame = 8;

    [Header("Input Preprocessing")]
    public InputChannelOrder inputChannelOrder = InputChannelOrder.RGB;
    public InputValueMode inputValueMode = InputValueMode.ZeroToOne;
    public Vector3 imageNetMean = new Vector3(0.485f, 0.456f, 0.406f);
    public Vector3 imageNetStd = new Vector3(0.229f, 0.224f, 0.225f);
    [Tooltip("Convert Unity linear RGB samples to sRGB before model normalization.")]
    public bool convertLinearToSrgb;
    [Range(0.1f, 3f)] public float inputGamma = 1f;
    [Range(0.1f, 3f)] public float inputContrast = 1f;

    [Header("Optional Camera Simulation")]
    [Tooltip("Keep off for the team ONNX model unless the training pipeline explicitly used lens distortion.")]
    public bool applyLensDistortion;
    [Range(-0.5f, 0.5f)] public float lensBarrelK1 = -0.18f;
    [Range(0f, 0.05f)] public float chromaticAberration = 0.012f;

    [Header("Pre/Post Processing")]
    public bool useRoiLetterboxPreprocessing;
    [Range(0f, 0.9f)] public float roiTopRemoveRatio;
    public Color letterboxFillColor = Color.black;

    [Header("Performance")]
    [Tooltip("Keep this off during simulation. The detector can compute bounds directly from the 512x512 model output without allocating a source-resolution mask every inference.")]
    public bool generateSourceResolutionMaskTexture;
    [Tooltip("Smoke-test diagnostic only. Saves the best thresholded component before geometric rejection.")]
    public bool generateRawCandidateMaskTexture;
    [Tooltip("Ground-truth metrics are useful for dataset QA, but they add CPU work every inference. Leave off for interactive simulation.")]
    public bool computeGroundTruthMetrics;

    [Header("Output Layout")]
    [Tooltip("Optional ONNX output tensor name. Leave empty to use the first model output.")]
    public string outputName;
    public bool autoDetectOutputLayout = true;
    public bool outputChannelsFirst = true;
    public bool outputIsLogits = true;
    public bool outputIsClassIndexMask;
    public bool flipVerticalOutput;
    [Tooltip("Background=0, liquid=1 is the expected team model convention.")]
    public int liquidClassIndex = 1;

    [Header("Thresholds")]
    [Range(0f, 1f)] public float probabilityThreshold = 0.5f;
    [Range(0f, 0.25f)] public float minLiquidPixelRatio = 0.0025f;
    public bool filterSegmentationComponents = true;
    [Range(0f, 0.5f)] public float maxLiquidPixelRatio = 0.18f;
    [Range(0f, 1f)] public float maxDetectionBoundsArea = 0.32f;
    [Range(1f, 20f)] public float maxDetectionAspectRatio = 6f;
    [Range(0f, 0.2f)] public float detectionEdgeRejectMargin = 0.012f;
    [Range(0f, 0.25f)] public float detectionBottomRejectMargin = 0.06f;
    [Range(0f, 1f)] public float iouSuccessThreshold = 0.9f;
    [Range(0f, 1f)] public float groundTruthAlphaThreshold = 0.02f;

    [Header("Ground Truth Coverage")]
    [Tooltip("ONNX 예측이 Unity 정답 마스크를 minGroundTruthCoverageRatio 이상 커버해야 감지로 인정. Liquid 태그 필요.")]
    public bool requireGroundTruthCoverage;
    [Range(0f, 1f)] public float minGroundTruthCoverageRatio = 0.15f;

    [Header("Visualization")]
    public Color maskOverlayColor = new Color(0.1f, 0.95f, 0.45f, 0.42f);

    public BackendType GetBackendType()
    {
        return backend == InferenceBackend.CPU ? BackendType.CPU : BackendType.GPUCompute;
    }

    public Vector2Int ResolveInputResolution(Model runtimeModel)
    {
        Vector2Int configuredResolution = SanitizeResolution(inputResolution, new Vector2Int(512, 512));

        if (!autoDetectInputResolution || runtimeModel == null || runtimeModel.inputs == null || runtimeModel.inputs.Count == 0) {
            return configuredResolution;
        }

        DynamicTensorShape shape = runtimeModel.inputs[0].shape;
        if (!shape.IsStatic()) {
            return SanitizeResolution(fallbackInputResolution, configuredResolution);
        }

        TensorShape tensorShape = shape.ToTensorShape();
        if (tensorShape.rank >= 4) {
            int d1 = tensorShape[1];
            int d2 = tensorShape[2];
            int d3 = tensorShape[3];

            // Common segmentation layouts: NCHW = 1,3,H,W / NHWC = 1,H,W,3.
            if (d1 <= 4 && d2 > 16 && d3 > 16) {
                return new Vector2Int(d3, d2);
            }

            if (d3 <= 4 && d1 > 16 && d2 > 16) {
                return new Vector2Int(d2, d1);
            }
        }

        if (tensorShape.rank >= 2) {
            int height = tensorShape[tensorShape.rank - 2];
            int width = tensorShape[tensorShape.rank - 1];
            if (width > 16 && height > 16) {
                return new Vector2Int(width, height);
            }
        }

        return SanitizeResolution(fallbackInputResolution, configuredResolution);
    }

    public string[] GetLabels()
    {
        if (labelsAsset == null || string.IsNullOrWhiteSpace(labelsAsset.text)) {
            return Array.Empty<string>();
        }

        string[] lines = labelsAsset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++) {
            lines[i] = lines[i].Trim();
        }

        return lines;
    }

    static Vector2Int SanitizeResolution(Vector2Int preferred, Vector2Int fallback)
    {
        if (preferred.x >= 32 && preferred.y >= 32) {
            return preferred;
        }

        return fallback;
    }

    public string ResolveInputPreprocessLabel()
    {
        string channelLabel = inputChannelOrder == InputChannelOrder.BGR ? "BGR" : "RGB";
        string valueLabel = inputValueMode switch {
            InputValueMode.ZeroTo255 => "0..255",
            InputValueMode.ImageNet => "ImageNet",
            InputValueMode.MinusOneToOne => "-1..1",
            _ => "0..1"
        };
        string toneLabel = Mathf.Approximately(inputGamma, 1f) && Mathf.Approximately(inputContrast, 1f)
            ? string.Empty
            : $" / gamma {inputGamma:0.##}, contrast {inputContrast:0.##}";
        return $"{channelLabel} / {valueLabel}{toneLabel}";
    }
}
