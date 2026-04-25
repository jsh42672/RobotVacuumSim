using System;
using System.Collections.Generic;
using Unity.InferenceEngine;
using UnityEngine;

public static class YoloDetectionPostProcessor
{
    public static List<YoloDetectionResult> Parse(
        Tensor<float> outputTensor,
        RobotViewYoloSentisConfig config,
        int sourceWidth,
        int sourceHeight)
    {
        List<YoloDetectionResult> parsed = config.modelVariant == YoloModelVariant.YoloV10
            ? ParseYoloV10(outputTensor, config, sourceWidth, sourceHeight)
            : ParseYoloV8(outputTensor, config, sourceWidth, sourceHeight);

        List<YoloDetectionResult> filtered = ApplyNms(parsed, config.iouThreshold);
        if (!config.filterByTargetLabels || config.targetLabels == null || config.targetLabels.Count == 0) {
            return filtered;
        }

        HashSet<string> targetLabels = new HashSet<string>(config.targetLabels, StringComparer.OrdinalIgnoreCase);
        filtered.RemoveAll(detection => !targetLabels.Contains(detection.label));
        return filtered;
    }

    static List<YoloDetectionResult> ParseYoloV8(
        Tensor<float> tensor,
        RobotViewYoloSentisConfig config,
        int sourceWidth,
        int sourceHeight)
    {
        List<YoloDetectionResult> detections = new List<YoloDetectionResult>();
        string[] labels = config.GetLabels();

        int classStartIndex = 4;
        int classCount = Mathf.Max(0, tensor.shape[1] - classStartIndex);

        for (int boxIndex = 0; boxIndex < tensor.shape[2]; boxIndex++) {
            float bestScore = 0f;
            int bestClass = -1;

            for (int classIndex = 0; classIndex < classCount; classIndex++) {
                float classScore = tensor[0, classStartIndex + classIndex, boxIndex];
                if (classScore <= bestScore) {
                    continue;
                }

                bestScore = classScore;
                bestClass = classIndex;
            }

            if (bestScore < config.confidenceThreshold || bestClass < 0) {
                continue;
            }

            float centerX = tensor[0, 0, boxIndex];
            float centerY = tensor[0, 1, boxIndex];
            float width = tensor[0, 2, boxIndex];
            float height = tensor[0, 3, boxIndex];

            Rect normalizedRect = CenterSizeToNormalizedRect(centerX, centerY, width, height, config.inputResolution.x, config.inputResolution.y);
            detections.Add(CreateDetection(labels, bestClass, bestScore, normalizedRect, sourceWidth, sourceHeight));
        }

        return detections;
    }

    static List<YoloDetectionResult> ParseYoloV10(
        Tensor<float> tensor,
        RobotViewYoloSentisConfig config,
        int sourceWidth,
        int sourceHeight)
    {
        List<YoloDetectionResult> detections = new List<YoloDetectionResult>();
        string[] labels = config.GetLabels();

        for (int boxIndex = 0; boxIndex < tensor.shape[1]; boxIndex++) {
            float confidence = tensor[0, boxIndex, 4];
            if (confidence < config.confidenceThreshold) {
                continue;
            }

            int classIndex = Mathf.RoundToInt(tensor[0, boxIndex, 5]);
            float left = tensor[0, boxIndex, 0] / config.inputResolution.x;
            float top = tensor[0, boxIndex, 1] / config.inputResolution.y;
            float right = tensor[0, boxIndex, 2] / config.inputResolution.x;
            float bottom = tensor[0, boxIndex, 3] / config.inputResolution.y;

            Rect normalizedRect = Rect.MinMaxRect(left, top, right, bottom);
            normalizedRect = ClampRect(normalizedRect);
            detections.Add(CreateDetection(labels, classIndex, confidence, normalizedRect, sourceWidth, sourceHeight));
        }

        return detections;
    }

    static Rect CenterSizeToNormalizedRect(float centerX, float centerY, float width, float height, int inputWidth, int inputHeight)
    {
        float normalizedWidth = width / Mathf.Max(1, inputWidth);
        float normalizedHeight = height / Mathf.Max(1, inputHeight);
        float normalizedX = centerX / Mathf.Max(1, inputWidth) - normalizedWidth * 0.5f;
        float normalizedY = centerY / Mathf.Max(1, inputHeight) - normalizedHeight * 0.5f;

        return ClampRect(new Rect(normalizedX, normalizedY, normalizedWidth, normalizedHeight));
    }

    static Rect ClampRect(Rect rect)
    {
        float xMin = Mathf.Clamp01(rect.xMin);
        float yMin = Mathf.Clamp01(rect.yMin);
        float xMax = Mathf.Clamp01(rect.xMax);
        float yMax = Mathf.Clamp01(rect.yMax);
        return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }

    static YoloDetectionResult CreateDetection(string[] labels, int classIndex, float confidence, Rect normalizedRect, int sourceWidth, int sourceHeight)
    {
        string label = classIndex >= 0 && classIndex < labels.Length ? labels[classIndex] : $"Class_{classIndex}";
        Rect pixelRect = new Rect(
            normalizedRect.x * sourceWidth,
            normalizedRect.y * sourceHeight,
            normalizedRect.width * sourceWidth,
            normalizedRect.height * sourceHeight
        );

        return new YoloDetectionResult {
            label = label,
            classIndex = classIndex,
            confidence = confidence,
            normalizedRect = normalizedRect,
            pixelRect = pixelRect
        };
    }

    static List<YoloDetectionResult> ApplyNms(List<YoloDetectionResult> detections, float iouThreshold)
    {
        detections.Sort((a, b) => b.confidence.CompareTo(a.confidence));

        List<YoloDetectionResult> results = new List<YoloDetectionResult>();
        while (detections.Count > 0) {
            YoloDetectionResult current = detections[0];
            detections.RemoveAt(0);
            results.Add(current);

            for (int i = detections.Count - 1; i >= 0; i--) {
                if (detections[i].classIndex != current.classIndex) {
                    continue;
                }

                if (ComputeIou(current.normalizedRect, detections[i].normalizedRect) > iouThreshold) {
                    detections.RemoveAt(i);
                }
            }
        }

        return results;
    }

    static float ComputeIou(Rect a, Rect b)
    {
        float xMin = Mathf.Max(a.xMin, b.xMin);
        float yMin = Mathf.Max(a.yMin, b.yMin);
        float xMax = Mathf.Min(a.xMax, b.xMax);
        float yMax = Mathf.Min(a.yMax, b.yMax);

        float intersection = Mathf.Max(0f, xMax - xMin) * Mathf.Max(0f, yMax - yMin);
        if (intersection <= 0f) {
            return 0f;
        }

        float union = a.width * a.height + b.width * b.height - intersection;
        return union <= 0f ? 0f : intersection / union;
    }
}
