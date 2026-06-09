using System;
using Unity.InferenceEngine;
using UnityEngine;

[DisallowMultipleComponent]
public class RobotViewSegmentationDetector : MonoBehaviour
{
    [Header("Model")]
    public ModelAsset modelAsset;
    public BackendType backendType = BackendType.GPUCompute;

    [Header("Input")]
    public RenderTexture inputRenderTexture;
    public int inputWidth = 512;
    public int inputHeight = 512;

    [Header("Output")]
    public RenderTexture outputMaskTexture;
    public event Action<Texture2D> OnMaskGenerated;

    private Worker worker;
    private Model runtimeModel;
    private Tensor<float> inputTensor;
    private TextureTransform textureTransform;
    private bool isModelLoaded;
    private bool warnedMissingModel;

    void Start()
    {
        EnsureOutputTexture();

        if (modelAsset != null) {
            LoadModel();
        }
        else {
            WarnMissingModelOnce();
        }
    }

    public void LoadModel()
    {
        if (modelAsset == null) {
            WarnMissingModelOnce();
            return;
        }

        DisposeRuntimeObjects();

        inputWidth = Mathf.Max(32, inputWidth);
        inputHeight = Mathf.Max(32, inputHeight);
        EnsureOutputTexture();

        runtimeModel = ModelLoader.Load(modelAsset);
        worker = new Worker(runtimeModel, backendType);
        inputTensor = new Tensor<float>(new TensorShape(1, 3, inputHeight, inputWidth));
        textureTransform = new TextureTransform();
        isModelLoaded = true;
        warnedMissingModel = false;

        Debug.Log($"[Sentis] Model loaded: {modelAsset.name}");
    }

    public void RunInference()
    {
        if (!isModelLoaded || worker == null) {
            WarnMissingModelOnce();
            return;
        }

        if (inputRenderTexture == null) {
            Debug.LogWarning("[Sentis] Input RenderTexture is not assigned. Skipping inference.");
            return;
        }

        if (inputTensor == null) {
            LoadModel();
        }

        if (inputTensor == null) {
            return;
        }

        EnsureOutputTexture();

        TextureConverter.ToTensor(inputRenderTexture, inputTensor, textureTransform);
        worker.Schedule(inputTensor);

        Tensor<float> outputTensor = worker.PeekOutput() as Tensor<float>;
        if (outputTensor == null) {
            Debug.LogWarning("[Sentis] Model output is not a float tensor. Skipping mask render.");
            return;
        }

        TextureConverter.RenderToTexture(outputTensor, outputMaskTexture, new TextureTransform().SetBroadcastChannels(true));
        RaiseMaskGeneratedIfNeeded();
    }

    [ContextMenu("Test Inference")]
    public void TestInference() => RunInference();

    void EnsureOutputTexture()
    {
        if (outputMaskTexture != null) {
            return;
        }

        outputMaskTexture = new RenderTexture(Mathf.Max(32, inputWidth), Mathf.Max(32, inputHeight), 0, RenderTextureFormat.ARGB32);
        outputMaskTexture.name = $"{name}_SegmentationMask";
        outputMaskTexture.Create();
    }

    void RaiseMaskGeneratedIfNeeded()
    {
        if (OnMaskGenerated == null || outputMaskTexture == null) {
            return;
        }

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = outputMaskTexture;
        Texture2D snapshot = new Texture2D(outputMaskTexture.width, outputMaskTexture.height, TextureFormat.RGBA32, false, false);
        snapshot.ReadPixels(new Rect(0, 0, outputMaskTexture.width, outputMaskTexture.height), 0, 0);
        snapshot.Apply(false, false);
        RenderTexture.active = previous;

        OnMaskGenerated.Invoke(snapshot);
    }

    void WarnMissingModelOnce()
    {
        if (warnedMissingModel) {
            return;
        }

        Debug.LogWarning("[Sentis] No model asset assigned. Assign the SegFormer or DeepLabV3+ ONNX ModelAsset when available.");
        warnedMissingModel = true;
    }

    void OnDestroy()
    {
        DisposeRuntimeObjects();
    }

    void DisposeRuntimeObjects()
    {
        isModelLoaded = false;
        runtimeModel = null;

        if (worker != null) {
            worker.Dispose();
            worker = null;
        }

        if (inputTensor != null) {
            inputTensor.Dispose();
            inputTensor = null;
        }
    }
}
