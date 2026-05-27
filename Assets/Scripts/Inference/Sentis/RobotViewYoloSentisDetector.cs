using System;
using System.Collections;
using System.Collections.Generic;
using Unity.InferenceEngine;
using UnityEngine;

[DisallowMultipleComponent]
public class RobotViewYoloSentisDetector : MonoBehaviour
{
    public RobotDownCameraController robotDownCamera;
    public RobotViewYoloSentisConfig config;
    public bool runOnStart = true;
    public bool runContinuously = true;
    public float inferenceInterval = 0.35f;
    public bool verboseLogging;

    public IReadOnlyList<YoloDetectionResult> LatestDetections => latestDetections;
    public bool HasValidModel => config != null && config.modelAsset != null;
    public bool IsInitialized => worker != null && inputTensor != null;
    public Vector2Int RuntimeInputResolution => runtimeInputResolution;

    public event Action<IReadOnlyList<YoloDetectionResult>> DetectionsUpdated;

    private readonly List<YoloDetectionResult> latestDetections = new List<YoloDetectionResult>();

    private Worker worker;
    private Tensor<float> inputTensor;
    private RenderTexture resizedInputTexture;
    private TextureTransform textureTransform;
    private IEnumerator scheduleIterator;
    private bool isExecuting;
    private float nextInferenceTime;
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

    [ContextMenu("Initialize YOLO Detector")]
    public void Initialize()
    {
        if (!HasValidModel) {
            Debug.LogWarning($"{name}: assign a Sentis config with a valid ModelAsset before initializing the YOLO detector.");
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
        resizedInputTexture.name = $"{name}_YoloInput";
        resizedInputTexture.Create();

        textureTransform = new TextureTransform();
        nextInferenceTime = Time.unscaledTime;
    }

    [ContextMenu("Run Inference Now")]
    public void RunInference()
    {
        if (isExecuting) {
            return;
        }

        if (!HasValidModel) {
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
        Tensor<float> outputTensor = worker.PeekOutput() as Tensor<float>;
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

        try {
            latestDetections.Clear();
            latestDetections.AddRange(YoloDetectionPostProcessor.Parse(readableTensor, config, runtimeInputResolution, sourceWidth, sourceHeight));
        }
        finally {
            readableTensor.Dispose();
        }

        if (verboseLogging) {
            Debug.Log($"{name}: YOLO detections updated ({latestDetections.Count}).");
        }

        DetectionsUpdated?.Invoke(latestDetections);
    }

    RenderTexture ResolveSourceTexture()
    {
        if (robotDownCamera == null) {
            robotDownCamera = GetComponent<RobotDownCameraController>();
        }

        return robotDownCamera != null ? robotDownCamera.targetTexture : null;
    }

    void OnDisable()
    {
        DisposeRuntimeObjects();
    }

    void OnDestroy()
    {
        DisposeRuntimeObjects();
    }

    void DisposeRuntimeObjects()
    {
        isExecuting = false;
        scheduleIterator = null;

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
