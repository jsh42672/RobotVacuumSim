using System;
using System.Collections.Generic;
using Unity.InferenceEngine;
using UnityEngine;

[CreateAssetMenu(fileName = "RobotViewYoloSentisConfig", menuName = "RobotVacuumSim/Inference/Robot View YOLO Sentis Config")]
public class RobotViewYoloSentisConfig : ScriptableObject
{
    public enum InferenceBackend
    {
        GPUCompute,
        CPU
    }

    [Header("Model")]
    public ModelAsset modelAsset;
    public TextAsset labelsAsset;
    public YoloModelVariant modelVariant = YoloModelVariant.YoloV8;
    public InferenceBackend backend = InferenceBackend.GPUCompute;

    [Header("Input")]
    public Vector2Int inputResolution = new Vector2Int(640, 640);
    public bool useManualScheduling = true;
    public int layersPerFrame = 9999;

    [Header("Thresholds")]
    [Range(0f, 1f)] public float confidenceThreshold = 0.35f;
    [Range(0f, 1f)] public float iouThreshold = 0.45f;

    [Header("Filtering")]
    public bool filterByTargetLabels;
    public List<string> targetLabels = new List<string> { "Water", "Milk", "Honey", "Aloe" };

    public BackendType GetBackendType()
    {
        return backend == InferenceBackend.CPU ? BackendType.CPU : BackendType.GPUCompute;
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
}
