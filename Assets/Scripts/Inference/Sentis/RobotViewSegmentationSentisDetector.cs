using System;
using System.Collections;
using Unity.InferenceEngine;
using UnityEngine;

[DisallowMultipleComponent]
public class RobotViewSegmentationSentisDetector : MonoBehaviour
{
    public RobotDownCameraController robotDownCamera;
    public RobotViewSegmentationSentisConfig config;
    public bool runOnStart = true;
    public bool runContinuously = true;
    public float inferenceInterval = 0.35f;
    public bool verboseLogging;

    public RobotViewSegmentationResult LatestResult => latestResult;
    public bool HasValidModel => config != null && config.modelAsset != null;
    public bool IsInitialized => worker != null && inputTensor != null;
    public Vector2Int RuntimeInputResolution => runtimeInputResolution;

    public event Action<RobotViewSegmentationResult> SegmentationUpdated;

    private Worker worker;
    private Tensor<float> inputTensor;
    private RenderTexture resizedInputTexture;
    private TextureTransform textureTransform;
    private IEnumerator scheduleIterator;
    private RobotViewAnalysisResult pendingGroundTruth;
    private RobotViewSegmentationResult latestResult;
    private bool isExecuting;
    private bool warnedMissingModel;
    private bool warnedMissingOutputName;
    private float nextInferenceTime;
    private float inferenceStartTime;
    private Vector2Int runtimeInputResolution;

    void Start()
    {
        if (!runOnStart) {
            return;
        }

        Initialize();
    }

    void Update()
    {
        if (runContinuously && Time.unscaledTime >= nextInferenceTime) {
            RunInference();
        }

        if (isExecuting) {
            ContinueScheduledExecution();
        }
    }

    [ContextMenu("Initialize Segmentation Detector")]
    public void Initialize()
    {
        if (!HasValidModel) {
            WarnMissingModelOnce();
            nextInferenceTime = Time.unscaledTime + Mathf.Max(0.2f, inferenceInterval);
            return;
        }

        DisposeRuntimeObjects();

        Model runtimeModel = ModelLoader.Load(config.modelAsset);
        worker = new Worker(runtimeModel, config.GetBackendType());
        runtimeInputResolution = config.ResolveInputResolution(runtimeModel);

        int width = Mathf.Max(32, runtimeInputResolution.x);
        int height = Mathf.Max(32, runtimeInputResolution.y);
        inputTensor = new Tensor<float>(new TensorShape(1, 3, height, width));
        resizedInputTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        resizedInputTexture.name = $"{name}_SegmentationInput";
        resizedInputTexture.Create();

        textureTransform = new TextureTransform();
        nextInferenceTime = Time.unscaledTime;
        warnedMissingModel = false;
        warnedMissingOutputName = false;
    }

    [ContextMenu("Run Segmentation Now")]
    public void RunInference()
    {
        RunInference(null);
    }

    public void RunInference(RobotViewAnalysisResult groundTruth)
    {
        if (isExecuting) {
            return;
        }

        if (!HasValidModel) {
            WarnMissingModelOnce();
            nextInferenceTime = Time.unscaledTime + Mathf.Max(0.2f, inferenceInterval);
            return;
        }

        if (worker == null || inputTensor == null) {
            Initialize();
        }

        RenderTexture sourceTexture = ResolveSourceTexture();
        if (worker == null || inputTensor == null || sourceTexture == null) {
            nextInferenceTime = Time.unscaledTime + Mathf.Max(0.2f, inferenceInterval);
            return;
        }

        Graphics.Blit(sourceTexture, resizedInputTexture);
        TextureConverter.ToTensor(resizedInputTexture, inputTensor, textureTransform);
        pendingGroundTruth = groundTruth;
        inferenceStartTime = Time.realtimeSinceStartup;

        if (config.useManualScheduling) {
            scheduleIterator = worker.ScheduleIterable(inputTensor);
            isExecuting = true;
        }
        else {
            worker.Schedule(inputTensor);
            FinalizeInference();
        }

        nextInferenceTime = Time.unscaledTime + Mathf.Max(0.02f, inferenceInterval);
    }

    void ContinueScheduledExecution()
    {
        if (scheduleIterator == null) {
            isExecuting = false;
            return;
        }

        bool hasMoreWork = false;
        int iterations = Mathf.Max(1, config.layersPerFrame);
        for (int i = 0; i < iterations; i++) {
            hasMoreWork = scheduleIterator.MoveNext();
            if (!hasMoreWork) {
                break;
            }
        }

        if (hasMoreWork) {
            return;
        }

        FinalizeInference();
        scheduleIterator = null;
        isExecuting = false;
    }

    void FinalizeInference()
    {
        Tensor<float> outputTensor = PeekSegmentationOutput();
        if (outputTensor == null) {
            return;
        }

        RenderTexture sourceTexture = ResolveSourceTexture();
        int sourceWidth = sourceTexture != null ? sourceTexture.width : runtimeInputResolution.x;
        int sourceHeight = sourceTexture != null ? sourceTexture.height : runtimeInputResolution.y;

        Tensor<float> readableTensor = outputTensor.ReadbackAndClone() as Tensor<float>;
        if (readableTensor == null) {
            return;
        }

        RobotViewSegmentationResult parsed = RobotViewSegmentationPostProcessor.Parse(
            readableTensor,
            config,
            sourceWidth,
            sourceHeight,
            pendingGroundTruth
        );
        readableTensor.Dispose();

        if (parsed.metrics != null) {
            float elapsed = Mathf.Max(0.0001f, Time.realtimeSinceStartup - inferenceStartTime);
            parsed.metrics.fps = 1f / elapsed;
        }

        ReplaceLatestResult(parsed);
        pendingGroundTruth = null;

        if (verboseLogging) {
            Debug.Log($"{name}: segmentation updated ({parsed.modelType}, mask={parsed.width}x{parsed.height}, mIoU={parsed.metrics.meanIou:0.###}).");
        }

        SegmentationUpdated?.Invoke(latestResult);
    }

    RenderTexture ResolveSourceTexture()
    {
        if (robotDownCamera == null) {
            robotDownCamera = GetComponent<RobotDownCameraController>();
        }

        return robotDownCamera != null ? robotDownCamera.targetTexture : null;
    }

    Tensor<float> PeekSegmentationOutput()
    {
        if (worker == null) {
            return null;
        }

        if (config == null || string.IsNullOrWhiteSpace(config.outputName)) {
            return worker.PeekOutput() as Tensor<float>;
        }

        try {
            return worker.PeekOutput(config.outputName) as Tensor<float>;
        }
        catch (Exception exception) {
            if (!warnedMissingOutputName) {
                Debug.LogWarning($"{name}: output tensor '{config.outputName}' was not found, using the first ONNX output instead. {exception.Message}");
                warnedMissingOutputName = true;
            }

            return worker.PeekOutput() as Tensor<float>;
        }
    }

    void ReplaceLatestResult(RobotViewSegmentationResult result)
    {
        if (latestResult != null && latestResult.maskTexture != null) {
            Destroy(latestResult.maskTexture);
        }

        latestResult = result;
    }

    void WarnMissingModelOnce()
    {
        if (warnedMissingModel) {
            return;
        }

        Debug.LogWarning($"{name}: assign SegFormer or DeepLabV3+ ONNX ModelAsset in RobotViewSegmentationSentisConfig before running segmentation inference.");
        warnedMissingModel = true;
    }

    void OnDisable()
    {
        DisposeRuntimeObjects();
    }

    void OnDestroy()
    {
        DisposeRuntimeObjects();
        ReplaceLatestResult(null);
    }

    void DisposeRuntimeObjects()
    {
        isExecuting = false;
        scheduleIterator = null;
        pendingGroundTruth = null;

        if (worker != null) {
            worker.Dispose();
            worker = null;
        }

        if (inputTensor != null) {
            inputTensor.Dispose();
            inputTensor = null;
        }

        if (resizedInputTexture != null) {
            resizedInputTexture.Release();
            Destroy(resizedInputTexture);
            resizedInputTexture = null;
        }
    }
}
