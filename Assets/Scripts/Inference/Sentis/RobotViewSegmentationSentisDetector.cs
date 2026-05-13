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
    public bool inferenceEnabled;
    public float inferenceInterval = 0.5f;
    public bool fallbackToCpuWhenGpuComputeFails = true;
    public bool verboseLogging;

    public RobotViewSegmentationResult LatestResult => latestResult;
    public bool HasValidModel => config != null && config.modelAsset != null;
    public bool IsInitialized => worker != null && inputTensor != null;
    public bool IsInferenceEnabled => inferenceEnabled;
    public Vector2Int RuntimeInputResolution => runtimeInputResolution;
    public bool IsExecutingInference => isExecuting;
    public string LastRuntimeStatus => lastRuntimeStatus;
    public string LastRuntimeError => lastRuntimeError;
    public string ActiveBackendLabel => activeBackendLabel;
    public RenderTexture DebugInputTexture => resizedInputTexture;
    public int TotalInferenceCount => totalInferenceCount;
    public int SuccessfulInferenceCount => successfulInferenceCount;
    public int FailedInferenceCount => failedInferenceCount;
    public int RawLiquidDetectionCount => rawLiquidDetectionCount;
    public int RawNoLiquidDetectionCount => rawNoLiquidDetectionCount;
    public float BestRawLiquidConfidence => bestRawLiquidConfidence;
    public float LastInferenceDurationMs => lastInferenceDurationMs;
    public float LastInferenceFps => lastInferenceFps;
    public float LastCompletedRealtime => lastCompletedRealtime;
    public bool HasCompletedInference => successfulInferenceCount > 0;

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
    private string lastRuntimeStatus = "Not initialized";
    private string lastRuntimeError = string.Empty;
    private string activeBackendLabel = "-";
    private int totalInferenceCount;
    private int successfulInferenceCount;
    private int failedInferenceCount;
    private int rawLiquidDetectionCount;
    private int rawNoLiquidDetectionCount;
    private float bestRawLiquidConfidence = -1f;
    private float lastInferenceDurationMs;
    private float lastInferenceFps;
    private float lastCompletedRealtime;

    void Start()
    {
        if (!runOnStart) {
            return;
        }

        Initialize();
    }

    void Update()
    {
        if (!inferenceEnabled) {
            return;
        }

        if (runContinuously && Time.time >= nextInferenceTime) {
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
            SetRuntimeStatus("Missing ONNX model");
            nextInferenceTime = Time.time + Mathf.Max(0.2f, inferenceInterval);
            return;
        }

        DisposeRuntimeObjects();

        try {
            Model runtimeModel = ModelLoader.Load(config.modelAsset);
            BackendType requestedBackend = config.GetBackendType();
            try {
                worker = new Worker(runtimeModel, requestedBackend);
                activeBackendLabel = requestedBackend.ToString();
            }
            catch (Exception backendException) when (fallbackToCpuWhenGpuComputeFails && requestedBackend != BackendType.CPU) {
                Debug.LogWarning($"{name}: GPU ONNX backend failed, falling back to CPU. {backendException.Message}");
                worker = new Worker(runtimeModel, BackendType.CPU);
                activeBackendLabel = "CPU (GPU fallback)";
            }

            runtimeInputResolution = config.ResolveInputResolution(runtimeModel);

            int width = Mathf.Max(32, runtimeInputResolution.x);
            int height = Mathf.Max(32, runtimeInputResolution.y);
            inputTensor = new Tensor<float>(new TensorShape(1, 3, height, width));
            resizedInputTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            resizedInputTexture.name = $"{name}_SegmentationInput";
            resizedInputTexture.Create();

            textureTransform = new TextureTransform()
                .SetTensorLayout(TensorLayout.NCHW)
                .SetCoordOrigin(CoordOrigin.TopLeft);
            nextInferenceTime = Time.time;
            warnedMissingModel = false;
            warnedMissingOutputName = false;
            SetRuntimeStatus("Model loaded");
        }
        catch (Exception exception) {
            RegisterRuntimeFailure("ONNX initialization failed", exception, false);
            DisposeRuntimeObjects();
            nextInferenceTime = Time.time + Mathf.Max(0.2f, inferenceInterval);
        }
    }

    [ContextMenu("Run Segmentation Now")]
    public void RunInference()
    {
        RunInference(null);
    }

    public void RunInference(RobotViewAnalysisResult groundTruth)
    {
        if (!inferenceEnabled) {
            SetRuntimeStatus("Paused");
            return;
        }

        if (isExecuting) {
            return;
        }

        if (!HasValidModel) {
            WarnMissingModelOnce();
            SetRuntimeStatus("Missing ONNX model");
            nextInferenceTime = Time.time + Mathf.Max(0.2f, inferenceInterval);
            return;
        }

        if (worker == null || inputTensor == null) {
            Initialize();
        }

        RenderTexture sourceTexture = ResolveSourceTexture();
        if (worker == null || inputTensor == null || sourceTexture == null) {
            SetRuntimeStatus(sourceTexture == null ? "Waiting for robot camera texture" : "Runtime not ready");
            nextInferenceTime = Time.time + Mathf.Max(0.2f, inferenceInterval);
            return;
        }

        try {
            totalInferenceCount++;
            PrepareInputTexture(sourceTexture);
            TextureConverter.ToTensor(resizedInputTexture, inputTensor, textureTransform);
            pendingGroundTruth = groundTruth;
            inferenceStartTime = Time.realtimeSinceStartup;
            SetRuntimeStatus("Running inference");

            if (config.useManualScheduling) {
                scheduleIterator = worker.ScheduleIterable(inputTensor);
                isExecuting = true;
            }
            else {
                worker.Schedule(inputTensor);
                FinalizeInference();
            }
        }
        catch (Exception exception) {
            isExecuting = false;
            scheduleIterator = null;
            pendingGroundTruth = null;
            RegisterRuntimeFailure("ONNX inference start failed", exception, true);
        }

        nextInferenceTime = Time.time + Mathf.Max(0.02f, inferenceInterval);
    }

    public void SetInferenceEnabled(bool enabled)
    {
        if (inferenceEnabled == enabled) {
            return;
        }

        inferenceEnabled = enabled;
        if (enabled) {
            nextInferenceTime = Time.time;
            SetRuntimeStatus(IsInitialized ? "Ready" : "Not initialized");
            return;
        }

        scheduleIterator = null;
        isExecuting = false;
        pendingGroundTruth = null;
        nextInferenceTime = float.PositiveInfinity;
        SetRuntimeStatus("Paused");
    }

    public void ResetRuntimeStats()
    {
        totalInferenceCount = 0;
        successfulInferenceCount = 0;
        failedInferenceCount = 0;
        rawLiquidDetectionCount = 0;
        rawNoLiquidDetectionCount = 0;
        bestRawLiquidConfidence = -1f;
        lastInferenceDurationMs = 0f;
        lastInferenceFps = 0f;
        lastCompletedRealtime = 0f;
        lastRuntimeError = string.Empty;
        SetRuntimeStatus(IsInitialized ? "Ready" : "Not initialized");
    }

    void PrepareInputTexture(RenderTexture sourceTexture)
    {
        if (sourceTexture == null || resizedInputTexture == null) {
            return;
        }

        if (config != null && config.useRoiLetterboxPreprocessing) {
            RenderRoiLetterboxedInput(sourceTexture, resizedInputTexture);
            return;
        }

        Graphics.Blit(sourceTexture, resizedInputTexture);
    }

    void RenderRoiLetterboxedInput(RenderTexture sourceTexture, RenderTexture destination)
    {
        int destinationWidth = Mathf.Max(1, destination.width);
        int destinationHeight = Mathf.Max(1, destination.height);
        float topRemoveRatio = Mathf.Clamp01(config != null ? config.roiTopRemoveRatio : 0f);
        float roiHeight01 = Mathf.Max(0.0001f, 1f - topRemoveRatio);

        float roiWidth = Mathf.Max(1, sourceTexture.width);
        float roiHeight = Mathf.Max(1f, sourceTexture.height * roiHeight01);
        float scale = Mathf.Min(destinationWidth / roiWidth, destinationHeight / roiHeight);
        float contentWidth = Mathf.Max(1f, Mathf.Round(roiWidth * scale));
        float contentHeight = Mathf.Max(1f, Mathf.Round(roiHeight * scale));

        Rect destinationRect = new Rect(
            (destinationWidth - contentWidth) * 0.5f,
            (destinationHeight - contentHeight) * 0.5f,
            contentWidth,
            contentHeight
        );
        Rect sourceRect = new Rect(0f, 0f, 1f, roiHeight01);

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = destination;
        GL.Clear(true, true, config != null ? config.letterboxFillColor : Color.black);
        GL.PushMatrix();
        GL.LoadPixelMatrix(0f, destinationWidth, 0f, destinationHeight);
        Graphics.DrawTexture(destinationRect, sourceTexture, sourceRect, 0, 0, 0, 0);
        GL.PopMatrix();
        RenderTexture.active = previous;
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

        try {
            FinalizeInference();
        }
        catch (Exception exception) {
            RegisterRuntimeFailure("ONNX scheduled inference failed", exception, true);
        }
        finally {
            scheduleIterator = null;
            isExecuting = false;
        }
    }

    void FinalizeInference()
    {
        Tensor<float> outputTensor = PeekSegmentationOutput();
        if (outputTensor == null) {
            RegisterRuntimeFailure("ONNX output tensor unavailable", null, true);
            return;
        }

        RenderTexture sourceTexture = ResolveSourceTexture();
        int sourceWidth = sourceTexture != null ? sourceTexture.width : runtimeInputResolution.x;
        int sourceHeight = sourceTexture != null ? sourceTexture.height : runtimeInputResolution.y;

        Tensor<float> readableTensor = outputTensor.ReadbackAndClone() as Tensor<float>;
        if (readableTensor == null) {
            RegisterRuntimeFailure("ONNX output readback failed", null, true);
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
            lastInferenceDurationMs = elapsed * 1000f;
            lastInferenceFps = parsed.metrics.fps;
        }

        ReplaceLatestResult(parsed);
        pendingGroundTruth = null;
        successfulInferenceCount++;
        if (parsed.HasLiquid) {
            rawLiquidDetectionCount++;
            bestRawLiquidConfidence = Mathf.Max(bestRawLiquidConfidence, parsed.confidence);
        }
        else {
            rawNoLiquidDetectionCount++;
        }

        lastCompletedRealtime = Time.realtimeSinceStartup;
        SetRuntimeStatus(parsed.HasLiquid ? "Inference OK: liquid" : "Inference OK: no liquid");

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

    void SetRuntimeStatus(string status)
    {
        lastRuntimeStatus = string.IsNullOrWhiteSpace(status) ? "Unknown" : status;
        lastRuntimeError = string.Empty;
    }

    void RegisterRuntimeFailure(string message, Exception exception, bool countAsInferenceFailure)
    {
        if (countAsInferenceFailure) {
            failedInferenceCount++;
        }

        lastRuntimeStatus = string.IsNullOrWhiteSpace(message) ? "ONNX runtime failed" : message;
        lastRuntimeError = exception != null ? exception.Message : string.Empty;
        string detail = string.IsNullOrEmpty(lastRuntimeError) ? string.Empty : " " + lastRuntimeError;
        Debug.LogWarning($"{name}: {lastRuntimeStatus}.{detail}");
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
