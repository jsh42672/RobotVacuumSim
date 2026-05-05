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
        return Parse(outputTensor, config, config.inputResolution, sourceWidth, sourceHeight);
    }

    public static List<YoloDetectionResult> Parse(
        Tensor<float> outputTensor,
        RobotViewYoloSentisConfig config,
        Vector2Int inputResolution,
        int sourceWidth,
        int sourceHeight)
    {
        List<YoloDetectionResult> parsed = config.modelVariant == YoloModelVariant.YoloV10
            ? ParseYoloV10(outputTensor, config, inputResolution, sourceWidth, sourceHeight)
            : ParseYoloV8(outputTensor, config, inputResolution, sourceWidth, sourceHeight);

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
        Vector2Int inputResolution,
        int sourceWidth,
        int sourceHeight)
    {
        List<YoloDetectionResult> detections = new List<YoloDetectionResult>();
        string[] labels = config.GetLabels();

        bool channelsFirst = IsYoloV8ChannelsFirst(tensor);
        int attributeCount = channelsFirst ? tensor.shape[1] : tensor.shape[2];
        int candidateCount = channelsFirst ? tensor.shape[2] : tensor.shape[1];
        int classStartIndex = 4;
        int classCount = Mathf.Max(0, attributeCount - classStartIndex);

        for (int boxIndex = 0; boxIndex < candidateCount; boxIndex++) {
            float bestScore = 0f;
            int bestClass = -1;

            for (int classIndex = 0; classIndex < classCount; classIndex++) {
                float classScore = GetYoloValue(tensor, channelsFirst, boxIndex, classStartIndex + classIndex);
                if (classScore <= bestScore) {
                    continue;
                }

                bestScore = classScore;
                bestClass = classIndex;
            }

            if (bestScore < config.confidenceThreshold || bestClass < 0) {
                continue;
            }

            float centerX = GetYoloValue(tensor, channelsFirst, boxIndex, 0);
            float centerY = GetYoloValue(tensor, channelsFirst, boxIndex, 1);
            float width = GetYoloValue(tensor, channelsFirst, boxIndex, 2);
            float height = GetYoloValue(tensor, channelsFirst, boxIndex, 3);

            Rect normalizedRect = CenterSizeToNormalizedRect(centerX, centerY, width, height, inputResolution.x, inputResolution.y);
            detections.Add(CreateDetection(labels, bestClass, bestScore, normalizedRect, sourceWidth, sourceHeight));
        }

        return detections;
    }

    static List<YoloDetectionResult> ParseYoloV10(
        Tensor<float> tensor,
        RobotViewYoloSentisConfig config,
        Vector2Int inputResolution,
        int sourceWidth,
        int sourceHeight)
    {
        List<YoloDetectionResult> detections = new List<YoloDetectionResult>();
        string[] labels = config.GetLabels();
        bool channelsFirst = IsYoloV10ChannelsFirst(tensor);
        int candidateCount = channelsFirst ? tensor.shape[2] : tensor.shape[1];

        for (int boxIndex = 0; boxIndex < candidateCount; boxIndex++) {
            float confidence = GetYoloValue(tensor, channelsFirst, boxIndex, 4);
            if (confidence < config.confidenceThreshold) {
                continue;
            }

            int classIndex = Mathf.RoundToInt(GetYoloValue(tensor, channelsFirst, boxIndex, 5));
            float rawLeft = GetYoloValue(tensor, channelsFirst, boxIndex, 0);
            float rawTop = GetYoloValue(tensor, channelsFirst, boxIndex, 1);
            float rawRight = GetYoloValue(tensor, channelsFirst, boxIndex, 2);
            float rawBottom = GetYoloValue(tensor, channelsFirst, boxIndex, 3);
            bool alreadyNormalized = AreCoordinatesNormalized(rawLeft, rawTop, rawRight, rawBottom);

            float left = alreadyNormalized ? rawLeft : rawLeft / Mathf.Max(1, inputResolution.x);
            float top = alreadyNormalized ? rawTop : rawTop / Mathf.Max(1, inputResolution.y);
            float right = alreadyNormalized ? rawRight : rawRight / Mathf.Max(1, inputResolution.x);
            float bottom = alreadyNormalized ? rawBottom : rawBottom / Mathf.Max(1, inputResolution.y);

            Rect normalizedRect = Rect.MinMaxRect(left, top, right, bottom);
            normalizedRect = ClampRect(normalizedRect);
            detections.Add(CreateDetection(labels, classIndex, confidence, normalizedRect, sourceWidth, sourceHeight));
        }

        return detections;
    }

    static bool IsYoloV8ChannelsFirst(Tensor<float> tensor)
    {
        if (tensor.shape.rank < 3) {
            return true;
        }

        int dim1 = tensor.shape[1];
        int dim2 = tensor.shape[2];
        return dim1 <= dim2;
    }

    static bool IsYoloV10ChannelsFirst(Tensor<float> tensor)
    {
        if (tensor.shape.rank < 3) {
            return false;
        }

        int dim1 = tensor.shape[1];
        int dim2 = tensor.shape[2];
        return dim1 <= 16 && dim2 > dim1;
    }

    static float GetYoloValue(Tensor<float> tensor, bool channelsFirst, int boxIndex, int attributeIndex)
    {
        return channelsFirst
            ? tensor[0, attributeIndex, boxIndex]
            : tensor[0, boxIndex, attributeIndex];
    }

    static Rect CenterSizeToNormalizedRect(float centerX, float centerY, float width, float height, int inputWidth, int inputHeight)
    {
        bool alreadyNormalized = AreCoordinatesNormalized(centerX, centerY, width, height);
        float normalizedWidth = alreadyNormalized ? width : width / Mathf.Max(1, inputWidth);
        float normalizedHeight = alreadyNormalized ? height : height / Mathf.Max(1, inputHeight);
        float normalizedX = (alreadyNormalized ? centerX : centerX / Mathf.Max(1, inputWidth)) - normalizedWidth * 0.5f;
        float normalizedY = (alreadyNormalized ? centerY : centerY / Mathf.Max(1, inputHeight)) - normalizedHeight * 0.5f;

        return ClampRect(new Rect(normalizedX, normalizedY, normalizedWidth, normalizedHeight));
    }

    static bool AreCoordinatesNormalized(float a, float b, float c, float d)
    {
        const float normalizedTolerance = 1.5f;
        return Mathf.Abs(a) <= normalizedTolerance
            && Mathf.Abs(b) <= normalizedTolerance
            && Mathf.Abs(c) <= normalizedTolerance
            && Mathf.Abs(d) <= normalizedTolerance;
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

    public static float ComputeIou(Rect a, Rect b)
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
