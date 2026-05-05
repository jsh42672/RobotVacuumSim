using System;
using Unity.InferenceEngine;
using UnityEngine;

public static class RobotViewSegmentationPostProcessor
{
    enum SegmentationOutputLayout
    {
        Binary2D,
        Binary3D,
        ChannelsFirst,
        ChannelsLast
    }

    public static RobotViewSegmentationResult Parse(
        Tensor<float> outputTensor,
        RobotViewSegmentationSentisConfig config,
        int sourceWidth,
        int sourceHeight,
        RobotViewAnalysisResult groundTruth)
    {
        RobotViewSegmentationResult result = new RobotViewSegmentationResult {
            width = Mathf.Max(1, sourceWidth),
            height = Mathf.Max(1, sourceHeight),
            modelType = config != null ? config.modelType.ToString() : RobotViewSegmentationModelType.Custom.ToString(),
            modelFileName = config != null && config.modelAsset != null ? config.modelAsset.name : string.Empty
        };

        if (outputTensor == null || config == null) {
            result.maskTexture = CreateEmptyMask(result.width, result.height);
            return result;
        }

        SegmentationOutputLayout layout = ResolveLayout(outputTensor, config);
        int maskWidth = ResolveMaskWidth(outputTensor, layout);
        int maskHeight = ResolveMaskHeight(outputTensor, layout);
        int classCount = ResolveClassCount(outputTensor, layout);
        int liquidClassIndex = Mathf.Max(0, config.liquidClassIndex);

        Color32 liquidColor = config.maskOverlayColor;
        Color32[] pixels = new Color32[result.width * result.height];

        int minX = result.width;
        int minY = result.height;
        int maxX = -1;
        int maxY = -1;
        int liquidPixelCount = 0;
        double confidenceSum = 0.0;

        for (int y = 0; y < result.height; y++) {
            int outputY = Mathf.Clamp(Mathf.FloorToInt((y + 0.5f) / result.height * maskHeight), 0, maskHeight - 1);
            if (config.flipVerticalOutput) {
                outputY = maskHeight - 1 - outputY;
            }

            for (int x = 0; x < result.width; x++) {
                int outputX = Mathf.Clamp(Mathf.FloorToInt((x + 0.5f) / result.width * maskWidth), 0, maskWidth - 1);
                float liquidScore = GetLiquidScore(outputTensor, layout, outputX, outputY, liquidClassIndex, classCount, config.outputIsLogits, config.outputIsClassIndexMask);
                bool isLiquid = liquidScore >= config.probabilityThreshold;

                if (!isLiquid) {
                    continue;
                }

                int pixelIndex = y * result.width + x;
                pixels[pixelIndex] = liquidColor;
                liquidPixelCount++;
                confidenceSum += liquidScore;

                minX = Mathf.Min(minX, x);
                minY = Mathf.Min(minY, y);
                maxX = Mathf.Max(maxX, x);
                maxY = Mathf.Max(maxY, y);
            }
        }

        result.maskTexture = new Texture2D(result.width, result.height, TextureFormat.RGBA32, false, false);
        result.maskTexture.name = "RobotViewSegmentationMaskRuntime";
        result.maskTexture.wrapMode = TextureWrapMode.Clamp;
        result.maskTexture.filterMode = FilterMode.Point;
        result.maskTexture.SetPixels32(pixels);
        result.maskTexture.Apply(false, false);

        if (liquidPixelCount > 0) {
            result.normalizedBounds = Rect.MinMaxRect(
                minX / (float)result.width,
                minY / (float)result.height,
                (maxX + 1) / (float)result.width,
                (maxY + 1) / (float)result.height
            );
            result.confidence = Mathf.Clamp01((float)(confidenceSum / liquidPixelCount));
        }
        else {
            result.normalizedBounds = Rect.zero;
            result.confidence = 0f;
        }

        result.metrics = ComputeMetrics(pixels, groundTruth, config.groundTruthAlphaThreshold);
        result.metrics.predictedLiquidPixelRatio = liquidPixelCount / (float)Mathf.Max(1, result.width * result.height);
        result.isDetected = result.metrics.predictedLiquidPixelRatio >= config.minLiquidPixelRatio;
        result.detectionStatus = ResolveDetectionStatus(result, config.iouSuccessThreshold);
        return result;
    }

    static SegmentationOutputLayout ResolveLayout(Tensor<float> tensor, RobotViewSegmentationSentisConfig config)
    {
        if (tensor.shape.rank >= 4) {
            int d1 = tensor.shape[1];
            int d2 = tensor.shape[2];
            int d3 = tensor.shape[3];

            if (config.autoDetectOutputLayout) {
                if (d1 <= 16 && d2 > 8 && d3 > 8) {
                    return SegmentationOutputLayout.ChannelsFirst;
                }

                if (d3 <= 16 && d1 > 8 && d2 > 8) {
                    return SegmentationOutputLayout.ChannelsLast;
                }
            }

            return config.outputChannelsFirst ? SegmentationOutputLayout.ChannelsFirst : SegmentationOutputLayout.ChannelsLast;
        }

        if (tensor.shape.rank == 3) {
            int d0 = tensor.shape[0];
            int d2 = tensor.shape[2];
            if (config.autoDetectOutputLayout) {
                if (d0 <= 16) {
                    return SegmentationOutputLayout.ChannelsFirst;
                }

                if (d2 <= 16) {
                    return SegmentationOutputLayout.ChannelsLast;
                }
            }

            return config.outputChannelsFirst ? SegmentationOutputLayout.ChannelsFirst : SegmentationOutputLayout.ChannelsLast;
        }

        return SegmentationOutputLayout.Binary2D;
    }

    static int ResolveMaskWidth(Tensor<float> tensor, SegmentationOutputLayout layout)
    {
        return layout switch {
            SegmentationOutputLayout.ChannelsFirst => tensor.shape.rank >= 4 ? tensor.shape[3] : tensor.shape[2],
            SegmentationOutputLayout.ChannelsLast => tensor.shape.rank >= 4 ? tensor.shape[2] : tensor.shape[1],
            SegmentationOutputLayout.Binary3D => tensor.shape.rank >= 3 ? tensor.shape[2] : tensor.shape[tensor.shape.rank - 1],
            _ => tensor.shape.rank >= 2 ? tensor.shape[tensor.shape.rank - 1] : 1,
        };
    }

    static int ResolveMaskHeight(Tensor<float> tensor, SegmentationOutputLayout layout)
    {
        return layout switch {
            SegmentationOutputLayout.ChannelsFirst => tensor.shape.rank >= 4 ? tensor.shape[2] : tensor.shape[1],
            SegmentationOutputLayout.ChannelsLast => tensor.shape.rank >= 4 ? tensor.shape[1] : tensor.shape[0],
            SegmentationOutputLayout.Binary3D => tensor.shape.rank >= 3 ? tensor.shape[1] : tensor.shape[0],
            _ => tensor.shape.rank >= 2 ? tensor.shape[tensor.shape.rank - 2] : 1,
        };
    }

    static int ResolveClassCount(Tensor<float> tensor, SegmentationOutputLayout layout)
    {
        return layout switch {
            SegmentationOutputLayout.ChannelsFirst => tensor.shape.rank >= 4 ? tensor.shape[1] : tensor.shape[0],
            SegmentationOutputLayout.ChannelsLast => tensor.shape.rank >= 4 ? tensor.shape[3] : tensor.shape[2],
            _ => 1,
        };
    }

    static float GetLiquidScore(
        Tensor<float> tensor,
        SegmentationOutputLayout layout,
        int x,
        int y,
        int liquidClassIndex,
        int classCount,
        bool outputIsLogits,
        bool outputIsClassIndexMask)
    {
        if (outputIsClassIndexMask) {
            float value = GetValue(tensor, layout, x, y, 0);
            return Mathf.RoundToInt(value) == liquidClassIndex ? 1f : 0f;
        }

        if (classCount <= 1 || layout == SegmentationOutputLayout.Binary2D || layout == SegmentationOutputLayout.Binary3D) {
            float value = GetValue(tensor, layout, x, y, 0);
            return outputIsLogits ? Sigmoid(value) : Mathf.Clamp01(value);
        }

        liquidClassIndex = Mathf.Clamp(liquidClassIndex, 0, classCount - 1);
        if (!outputIsLogits) {
            return Mathf.Clamp01(GetValue(tensor, layout, x, y, liquidClassIndex));
        }

        float maxLogit = float.NegativeInfinity;
        for (int c = 0; c < classCount; c++) {
            maxLogit = Mathf.Max(maxLogit, GetValue(tensor, layout, x, y, c));
        }

        double denominator = 0.0;
        double liquidNumerator = 0.0;
        for (int c = 0; c < classCount; c++) {
            double exp = Math.Exp(GetValue(tensor, layout, x, y, c) - maxLogit);
            denominator += exp;
            if (c == liquidClassIndex) {
                liquidNumerator = exp;
            }
        }

        return denominator <= 0.0 ? 0f : Mathf.Clamp01((float)(liquidNumerator / denominator));
    }

    static float GetValue(Tensor<float> tensor, SegmentationOutputLayout layout, int x, int y, int channel)
    {
        if (tensor.shape.rank >= 4) {
            return layout == SegmentationOutputLayout.ChannelsLast
                ? tensor[0, y, x, channel]
                : tensor[0, channel, y, x];
        }

        if (tensor.shape.rank == 3) {
            if (layout == SegmentationOutputLayout.ChannelsLast) {
                return tensor[y, x, channel];
            }

            if (layout == SegmentationOutputLayout.Binary3D) {
                return tensor[0, y, x];
            }

            return tensor[channel, y, x];
        }

        if (tensor.shape.rank == 2) {
            return tensor[y, x];
        }

        return tensor[0];
    }

    static float Sigmoid(float value)
    {
        return 1f / (1f + Mathf.Exp(-value));
    }

    static RobotViewSegmentationMetrics ComputeMetrics(
        Color32[] predictionPixels,
        RobotViewAnalysisResult groundTruth,
        float groundTruthAlphaThreshold)
    {
        RobotViewSegmentationMetrics metrics = new RobotViewSegmentationMetrics();
        if (predictionPixels == null || groundTruth == null || groundTruth.maskTexture == null) {
            return metrics;
        }

        Color32[] groundTruthPixels = groundTruth.maskTexture.GetPixels32();
        int count = Mathf.Min(predictionPixels.Length, groundTruthPixels.Length);
        byte gtThreshold = (byte)Mathf.Clamp(Mathf.RoundToInt(groundTruthAlphaThreshold * 255f), 1, 255);

        for (int i = 0; i < count; i++) {
            bool predicted = predictionPixels[i].a > 0;
            bool actual = groundTruthPixels[i].a >= gtThreshold;

            if (predicted && actual) {
                metrics.truePositivePixels++;
            }
            else if (predicted) {
                metrics.falsePositivePixels++;
            }
            else if (actual) {
                metrics.falseNegativePixels++;
            }
            else {
                metrics.trueNegativePixels++;
            }
        }

        int union = metrics.truePositivePixels + metrics.falsePositivePixels + metrics.falseNegativePixels;
        metrics.meanIou = union > 0 ? metrics.truePositivePixels / (float)union : 0f;
        int precisionDenominator = metrics.truePositivePixels + metrics.falsePositivePixels;
        int recallDenominator = metrics.truePositivePixels + metrics.falseNegativePixels;
        metrics.precision = precisionDenominator > 0 ? metrics.truePositivePixels / (float)precisionDenominator : 0f;
        metrics.recall = recallDenominator > 0 ? metrics.truePositivePixels / (float)recallDenominator : 0f;
        float f1Denominator = metrics.precision + metrics.recall;
        metrics.f1Score = f1Denominator > 0f ? 2f * metrics.precision * metrics.recall / f1Denominator : 0f;
        int groundTruthLiquidPixels = metrics.truePositivePixels + metrics.falseNegativePixels;
        metrics.groundTruthLiquidPixelRatio = count > 0 ? groundTruthLiquidPixels / (float)count : 0f;
        return metrics;
    }

    static string ResolveDetectionStatus(RobotViewSegmentationResult result, float successIouThreshold)
    {
        RobotViewSegmentationMetrics metrics = result.metrics ?? new RobotViewSegmentationMetrics();
        bool hasPrediction = result.isDetected;
        bool hasGroundTruth = (metrics.truePositivePixels + metrics.falseNegativePixels) > 0;

        if (hasPrediction && hasGroundTruth && metrics.meanIou >= successIouThreshold) {
            return "Success";
        }

        if (hasPrediction && hasGroundTruth) {
            return "LowIoU";
        }

        if (hasPrediction) {
            return "FalsePositive";
        }

        if (hasGroundTruth) {
            return "Missed";
        }

        return "TrueNegative";
    }

    static Texture2D CreateEmptyMask(int width, int height)
    {
        Texture2D texture = new Texture2D(Mathf.Max(1, width), Mathf.Max(1, height), TextureFormat.RGBA32, false, false);
        texture.name = "RobotViewSegmentationMaskRuntimeEmpty";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Point;
        texture.Apply(false, false);
        return texture;
    }
}
