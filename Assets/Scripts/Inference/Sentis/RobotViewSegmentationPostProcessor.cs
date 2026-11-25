using System;
using Unity.InferenceEngine;
using UnityEngine;

public static class RobotViewSegmentationPostProcessor
{
    // ── 정적 스크래치 버퍼 ─────────────────────────────────────────────────
    // 매 추론마다 new 배열 대신 재사용 → GC 압박 제거
    // ThreadStatic: 메인 스레드(Parse)와 후처리 작업 스레드(ComputeThreaded)가 버퍼를 나눠 쓰지 않게 한다
    [ThreadStatic] static Color32[] s_pixelBuf;
    [ThreadStatic] static bool[]    s_liquidBuf;
    [ThreadStatic] static float[]   s_scoreBuf;
    [ThreadStatic] static int[]     s_srcXBuf;
    [ThreadStatic] static int[]     s_srcYBuf;
    [ThreadStatic] static bool[]    s_visitedBuf;
    [ThreadStatic] static int[]     s_stackBuf;
    [ThreadStatic] static int[]     s_componentBuf;
    [ThreadStatic] static int[]     s_rawComponentBuf;
    [ThreadStatic] static int[]     s_xMapBuf;

    static void EnsureBuf<T>(ref T[] buf, int n) where T : struct
    {
        if (buf == null || buf.Length < n) buf = new T[n];
    }
    // ─────────────────────────────────────────────────────────────────────

    enum SegmentationOutputLayout
    {
        Binary2D,
        Binary3D,
        ChannelsFirst,
        ChannelsLast
    }

    struct RoiLetterboxInfo
    {
        public int sourceWidth;
        public int sourceHeight;
        public int cropTop;
        public int roiWidth;
        public int roiHeight;
        public int contentLeft;
        public int contentTop;
        public int contentWidth;
        public int contentHeight;
    }

    struct ComponentCandidate
    {
        public bool hasCandidate;
        public bool isValid;
        public int componentId;
        public Rect normalizedBounds;
        public int pixelCount;
        public float confidence;
        public float sourcePixelRatio;
        public float score;
        public string rejectionReason;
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
            if (config != null && config.generateSourceResolutionMaskTexture) {
                result.maskTexture = CreateEmptyMask(result.width, result.height);
            }
            return result;
        }

        SegmentationOutputLayout layout = ResolveLayout(outputTensor, config);
        int maskWidth = ResolveMaskWidth(outputTensor, layout);
        int maskHeight = ResolveMaskHeight(outputTensor, layout);
        int classCount = ResolveClassCount(outputTensor, layout);

        if (config.generateSourceResolutionMaskTexture || config.computeGroundTruthMetrics || config.requireGroundTruthCoverage) {
            return ParseSourceResolution(outputTensor, config, result, groundTruth, layout, maskWidth, maskHeight, classCount);
        }

        return ParseModelResolution(outputTensor, config, result, layout, maskWidth, maskHeight, classCount);
    }

    // ── 작업 스레드 후처리 ────────────────────────────────────────────────
    /// <summary>작업 스레드 입력·출력. data·gt·pixels 는 호출 쪽이 관리하는 재사용 배열</summary>
    public sealed class ThreadedInput
    {
        public float[] data; public int channels, height, width;   // 모델 출력 [1,C,H,W]
        public RobotViewSegmentationSentisConfig config;
        public RobotViewSegmentationResult result;                 // 메인 스레드에서 크기·모델 이름을 채워 둔 결과
        public Color32[] gt; public bool hasGt;                    // 메인 스레드에서 복사한 GT 마스크
        public Color32[] pixels;                                   // 출력 마스크 (result.width*height)
    }

    /// <summary>작업 스레드 경로를 쓸 수 있는 구성인지. 아니면 기존 Parse 를 쓴다(결과는 같음)</summary>
    public static bool CanUseThreaded(Tensor<float> t, RobotViewSegmentationSentisConfig c)
    {
        return t != null && c != null && t.shape.rank == 4 && t.shape[0] == 1
            && ResolveLayout(t, c) == SegmentationOutputLayout.ChannelsFirst
            && !(c.useRoiLetterboxPreprocessing && c.roiTopRemoveRatio > 0f)
            && !c.outputIsClassIndexMask && !c.generateRawCandidateMaskTexture
            && (c.generateSourceResolutionMaskTexture || c.computeGroundTruthMetrics || c.requireGroundTruthCoverage);
    }

    /// <summary>ParseSourceResolution 과 같은 계산(텍스처 생성 제외). Unity API 를 쓰지 않는다</summary>
    public static void ComputeThreaded(ThreadedInput t)
    {
        RobotViewSegmentationSentisConfig config = t.config;
        RobotViewSegmentationResult result = t.result;
        int w = result.width, h = result.height, n = w * h;
        if (s_liquidBuf == null || s_liquidBuf.Length != n) {
            s_liquidBuf = new bool[n]; s_scoreBuf = new float[n]; s_srcXBuf = new int[n]; s_srcYBuf = new int[n];
            s_visitedBuf = null; s_stackBuf = null; s_componentBuf = null;
        }
        Array.Clear(s_liquidBuf, 0, n);
        Array.Clear(t.pixels, 0, n);
        bool[] liquid = s_liquidBuf; float[] score = s_scoreBuf; int[] srcX = s_srcXBuf, srcY = s_srcYBuf;
        if (s_xMapBuf == null || s_xMapBuf.Length != w) s_xMapBuf = new int[w];
        for (int x = 0; x < w; x++) s_xMapBuf[x] = Mathf.Clamp(Mathf.FloorToInt((x + 0.5f) / Mathf.Max(1, w) * t.width), 0, t.width - 1);
        int[] xMap = s_xMapBuf;
        float thr = config.probabilityThreshold;
        int cls = Mathf.Clamp(Mathf.Max(0, config.liquidClassIndex), 0, Mathf.Max(0, t.channels - 1));
        bool logits = config.outputIsLogits, single = t.channels <= 1;
        int plane = t.width * t.height;
        float[] data = t.data;

        for (int y = 0; y < h; y++) {
            int topDown = Mathf.Max(1, h) - 1 - y;
            int oy = Mathf.Clamp(Mathf.FloorToInt((topDown + 0.5f) / Mathf.Max(1, h) * t.height), 0, t.height - 1);
            if (config.flipVerticalOutput) oy = t.height - 1 - oy;
            int row = oy * t.width, dst = y * w;
            for (int x = 0; x < w; x++) {
                int o = row + xMap[x];
                float s;
                if (single) s = logits ? Sigmoid(data[o]) : Mathf.Clamp01(data[o]);
                else if (!logits) s = Mathf.Clamp01(data[cls * plane + o]);
                else {
                    float max = float.NegativeInfinity;
                    for (int c = 0; c < t.channels; c++) max = Mathf.Max(max, data[c * plane + o]);
                    double den = 0.0, num = 0.0;
                    for (int c = 0; c < t.channels; c++) { double e = Math.Exp(data[c * plane + o] - max); den += e; if (c == cls) num = e; }
                    s = den <= 0.0 ? 0f : Mathf.Clamp01((float)(num / den));
                }
                if (!(s >= thr)) continue;
                int i = dst + x;
                liquid[i] = true; score[i] = s; srcX[i] = x; srcY[i] = y;
            }
        }

        var info = new RoiLetterboxInfo { sourceWidth = w, sourceHeight = h, roiWidth = w, roiHeight = h, contentLeft = 0, contentTop = 0, contentWidth = w, contentHeight = h };
        int[] componentIds = null;
        if (config.filterSegmentationComponents) {
            if (s_componentBuf == null || s_componentBuf.Length != n) s_componentBuf = new int[n]; else Array.Clear(s_componentBuf, 0, n);
            componentIds = s_componentBuf;
        }
        ComponentCandidate raw, best;
        if (config.filterSegmentationComponents) {
            raw = FindBestComponent(liquid, score, srcX, srcY, w, h, info, false, config, false, null);
            best = FindBestComponent(liquid, score, srcX, srcY, w, h, info, false, config, true, componentIds);
        } else {
            raw = BuildWholeMaskCandidate(liquid, score, srcX, srcY, w, h, info, false, config);
            best = raw;
        }
        ApplyRawCandidate(result, raw);
        if (best.isValid) {
            result.normalizedBounds = best.normalizedBounds;
            result.confidence = best.confidence;
            PaintAcceptedMask(t.pixels, liquid, componentIds, best.componentId, config.maskOverlayColor);
        } else {
            result.normalizedBounds = Rect.zero;
            result.confidence = 0f;
        }

        bool wantMetrics = (config.computeGroundTruthMetrics || config.requireGroundTruthCoverage) && t.hasGt;
        result.hasGroundTruthMetrics = wantMetrics;
        result.metrics = wantMetrics ? ComputeMetrics(t.pixels, n, t.gt, config.groundTruthAlphaThreshold) : new RobotViewSegmentationMetrics();
        result.metrics.predictedLiquidPixelRatio = best.isValid ? best.sourcePixelRatio : 0f;
        result.isDetected = best.isValid && result.metrics.predictedLiquidPixelRatio >= config.minLiquidPixelRatio;
        if (config.requireGroundTruthCoverage && result.hasGroundTruthMetrics) {
            result.isDetected = result.isDetected && result.metrics.recall >= config.minGroundTruthCoverageRatio;
        }
        result.detectionStatus = ResolveDetectionStatus(result, config.iouSuccessThreshold);
    }

    /// <summary>메인 스레드: 작업 스레드 결과의 마스크 텍스처 생성</summary>
    public static void FinalizeThreaded(ThreadedInput t)
    {
        RobotViewSegmentationResult r = t.result;
        r.maskTexture = new Texture2D(r.width, r.height, TextureFormat.RGBA32, false, false) {
            name = "RobotViewSegmentationMaskRuntime", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point
        };
        r.maskTexture.SetPixelData(t.pixels, 0);
        r.maskTexture.Apply(false, false);
    }

    static RobotViewSegmentationMetrics ComputeMetrics(Color32[] prediction, int predictionCount, Color32[] gt, float groundTruthAlphaThreshold)
    {
        var metrics = new RobotViewSegmentationMetrics();
        int count = Mathf.Min(predictionCount, gt.Length);
        byte gtThreshold = (byte)Mathf.Clamp(Mathf.RoundToInt(groundTruthAlphaThreshold * 255f), 1, 255);
        int tp = 0, fp = 0, fn = 0, tn = 0;
        for (int i = 0; i < count; i++) {
            bool predicted = prediction[i].a > 0, actual = gt[i].a >= gtThreshold;
            if (predicted) { if (actual) tp++; else fp++; }
            else if (actual) fn++; else tn++;
        }
        metrics.truePositivePixels = tp; metrics.falsePositivePixels = fp; metrics.falseNegativePixels = fn; metrics.trueNegativePixels = tn;
        int union = tp + fp + fn;
        metrics.meanIou = union > 0 ? tp / (float)union : 0f;
        metrics.precision = tp + fp > 0 ? tp / (float)(tp + fp) : 0f;
        metrics.recall = tp + fn > 0 ? tp / (float)(tp + fn) : 0f;
        float f1 = metrics.precision + metrics.recall;
        metrics.f1Score = f1 > 0f ? 2f * metrics.precision * metrics.recall / f1 : 0f;
        metrics.groundTruthLiquidPixelRatio = count > 0 ? (tp + fn) / (float)count : 0f;
        return metrics;
    }

    static RobotViewSegmentationResult ParseModelResolution(
        Tensor<float> outputTensor,
        RobotViewSegmentationSentisConfig config,
        RobotViewSegmentationResult result,
        SegmentationOutputLayout layout,
        int maskWidth,
        int maskHeight,
        int classCount)
    {
        int liquidClassIndex = Mathf.Max(0, config.liquidClassIndex);
        bool useRoiLetterbox = config.useRoiLetterboxPreprocessing && config.roiTopRemoveRatio > 0f;
        RoiLetterboxInfo roiInfo = useRoiLetterbox
            ? BuildRoiLetterboxInfo(result.width, result.height, maskWidth, maskHeight, config.roiTopRemoveRatio)
            : new RoiLetterboxInfo {
                sourceWidth = result.width,
                sourceHeight = result.height,
                roiWidth = result.width,
                roiHeight = result.height,
                contentLeft = 0,
                contentTop = 0,
                contentWidth = Mathf.Max(1, maskWidth),
                contentHeight = Mathf.Max(1, maskHeight)
            };

        int outputPixelCount = Mathf.Max(1, maskWidth * maskHeight);
        EnsureBuf(ref s_liquidBuf, outputPixelCount); System.Array.Clear(s_liquidBuf, 0, outputPixelCount);
        EnsureBuf(ref s_scoreBuf,  outputPixelCount); System.Array.Clear(s_scoreBuf,  0, outputPixelCount);
        EnsureBuf(ref s_srcXBuf,   outputPixelCount);
        EnsureBuf(ref s_srcYBuf,   outputPixelCount);
        bool[]  liquidPixels = s_liquidBuf;
        float[] scorePixels  = s_scoreBuf;
        int[]   sourceXs     = s_srcXBuf;
        int[]   sourceYs     = s_srcYBuf;
        int liquidPixelCount = 0;

        for (int outputY = 0; outputY < maskHeight; outputY++) {
            for (int outputX = 0; outputX < maskWidth; outputX++) {
                if (!TryMapOutputPixelToSource(outputX, outputY, maskWidth, maskHeight, useRoiLetterbox, roiInfo, config.flipVerticalOutput, out int sourceX, out int sourceY)) {
                    continue;
                }

                float liquidScore = GetLiquidScore(outputTensor, layout, outputX, outputY, liquidClassIndex, classCount, config.outputIsLogits, config.outputIsClassIndexMask);
                if (liquidScore < config.probabilityThreshold) {
                    continue;
                }

                int pixelIndex = outputY * maskWidth + outputX;
                liquidPixels[pixelIndex] = true;
                scorePixels[pixelIndex] = liquidScore;
                sourceXs[pixelIndex] = sourceX;
                sourceYs[pixelIndex] = sourceY;
                liquidPixelCount++;
            }
        }

        ComponentCandidate rawComponent = config.filterSegmentationComponents
            ? FindBestComponent(liquidPixels, scorePixels, sourceXs, sourceYs, maskWidth, maskHeight, roiInfo, useRoiLetterbox, config, false)
            : BuildWholeMaskCandidate(liquidPixels, scorePixels, sourceXs, sourceYs, maskWidth, maskHeight, roiInfo, useRoiLetterbox, config);
        ComponentCandidate bestComponent = config.filterSegmentationComponents
            ? FindBestComponent(liquidPixels, scorePixels, sourceXs, sourceYs, maskWidth, maskHeight, roiInfo, useRoiLetterbox, config, true)
            : BuildWholeMaskCandidate(liquidPixels, scorePixels, sourceXs, sourceYs, maskWidth, maskHeight, roiInfo, useRoiLetterbox, config);
        ApplyRawCandidate(result, rawComponent);

        if (bestComponent.isValid) {
            result.normalizedBounds = bestComponent.normalizedBounds;
            result.confidence = bestComponent.confidence;
        }
        else {
            result.normalizedBounds = Rect.zero;
            result.confidence = 0f;
        }

        result.metrics = new RobotViewSegmentationMetrics();
        result.metrics.predictedLiquidPixelRatio = bestComponent.isValid
            ? bestComponent.sourcePixelRatio
            : EstimateSourcePixelRatio(liquidPixelCount, maskWidth, maskHeight, useRoiLetterbox, roiInfo, result.width, result.height);
        result.isDetected = bestComponent.isValid && result.metrics.predictedLiquidPixelRatio >= config.minLiquidPixelRatio;
        result.detectionStatus = result.isDetected ? "Detected" : "NoLiquid";
        return result;
    }

    static ComponentCandidate FindBestComponent(
        bool[] liquidPixels,
        float[] scorePixels,
        int[] sourceXs,
        int[] sourceYs,
        int width,
        int height,
        RoiLetterboxInfo roiInfo,
        bool useRoiLetterbox,
        RobotViewSegmentationSentisConfig config,
        bool requirePlausible,
        int[] componentIds = null)
    {
        EnsureBuf(ref s_visitedBuf, liquidPixels.Length); System.Array.Clear(s_visitedBuf, 0, liquidPixels.Length);
        EnsureBuf(ref s_stackBuf,   liquidPixels.Length);
        bool[] visited = s_visitedBuf;
        int[]  stack   = s_stackBuf;
        ComponentCandidate best = default;
        int nextComponentId = 1;

        for (int startIndex = 0; startIndex < liquidPixels.Length; startIndex++) {
            if (!liquidPixels[startIndex] || visited[startIndex]) {
                continue;
            }

            int componentId = nextComponentId++;
            ComponentCandidate candidate = FloodFillComponent(
                startIndex,
                liquidPixels,
                scorePixels,
                sourceXs,
                sourceYs,
                visited,
                stack,
                width,
                height,
                roiInfo,
                useRoiLetterbox,
                config,
                componentIds,
                componentId);

            if (requirePlausible && !candidate.isValid) {
                continue;
            }

            if (!best.hasCandidate || candidate.score > best.score) {
                best = candidate;
            }
        }

        return best;
    }

    static ComponentCandidate FloodFillComponent(
        int startIndex,
        bool[] liquidPixels,
        float[] scorePixels,
        int[] sourceXs,
        int[] sourceYs,
        bool[] visited,
        int[] stack,
        int width,
        int height,
        RoiLetterboxInfo roiInfo,
        bool useRoiLetterbox,
        RobotViewSegmentationSentisConfig config,
        int[] componentIds,
        int componentId)
    {
        int stackCount = 0;
        stack[stackCount++] = startIndex;
        visited[startIndex] = true;
        if (componentIds != null && startIndex >= 0 && startIndex < componentIds.Length) {
            componentIds[startIndex] = componentId;
        }

        int minX = roiInfo.sourceWidth;
        int minY = roiInfo.sourceHeight;
        int maxX = -1;
        int maxY = -1;
        int pixelCount = 0;
        double confidenceSum = 0.0;

        while (stackCount > 0) {
            int pixelIndex = stack[--stackCount];
            int x = pixelIndex % width;
            int y = pixelIndex / width;

            pixelCount++;
            confidenceSum += scorePixels[pixelIndex];
            minX = Mathf.Min(minX, sourceXs[pixelIndex]);
            minY = Mathf.Min(minY, sourceYs[pixelIndex]);
            maxX = Mathf.Max(maxX, sourceXs[pixelIndex]);
            maxY = Mathf.Max(maxY, sourceYs[pixelIndex]);

            PushNeighbor(x - 1, y, width, height, liquidPixels, visited, stack, ref stackCount, componentIds, componentId);
            PushNeighbor(x + 1, y, width, height, liquidPixels, visited, stack, ref stackCount, componentIds, componentId);
            PushNeighbor(x, y - 1, width, height, liquidPixels, visited, stack, ref stackCount, componentIds, componentId);
            PushNeighbor(x, y + 1, width, height, liquidPixels, visited, stack, ref stackCount, componentIds, componentId);
        }

        if (pixelCount <= 0) {
            return default;
        }

        Rect normalizedBounds = Rect.MinMaxRect(
            minX / (float)Mathf.Max(1, roiInfo.sourceWidth),
            minY / (float)Mathf.Max(1, roiInfo.sourceHeight),
            (maxX + 1) / (float)Mathf.Max(1, roiInfo.sourceWidth),
            (maxY + 1) / (float)Mathf.Max(1, roiInfo.sourceHeight)
        );
        float sourceRatio = EstimateSourcePixelRatio(pixelCount, width, height, useRoiLetterbox, roiInfo, roiInfo.sourceWidth, roiInfo.sourceHeight);
        float confidence = Mathf.Clamp01((float)(confidenceSum / pixelCount));
        float sizeScore = Mathf.Clamp01(sourceRatio / Mathf.Max(0.0001f, config.minLiquidPixelRatio * 6f));
        string rejectionReason = ResolveDetectionRejectionReason(normalizedBounds, sourceRatio, config);

        return new ComponentCandidate {
            hasCandidate = true,
            isValid = string.IsNullOrEmpty(rejectionReason),
            componentId = componentId,
            normalizedBounds = normalizedBounds,
            pixelCount = pixelCount,
            confidence = confidence,
            sourcePixelRatio = sourceRatio,
            score = confidence * 0.72f + sizeScore * 0.28f,
            rejectionReason = rejectionReason
        };
    }

    static ComponentCandidate BuildWholeMaskCandidate(
        bool[] liquidPixels,
        float[] scorePixels,
        int[] sourceXs,
        int[] sourceYs,
        int width,
        int height,
        RoiLetterboxInfo roiInfo,
        bool useRoiLetterbox,
        RobotViewSegmentationSentisConfig config)
    {
        int minX = roiInfo.sourceWidth;
        int minY = roiInfo.sourceHeight;
        int maxX = -1;
        int maxY = -1;
        int pixelCount = 0;
        double confidenceSum = 0.0;

        for (int i = 0; i < liquidPixels.Length; i++) {
            if (!liquidPixels[i]) {
                continue;
            }

            pixelCount++;
            confidenceSum += scorePixels[i];
            minX = Mathf.Min(minX, sourceXs[i]);
            minY = Mathf.Min(minY, sourceYs[i]);
            maxX = Mathf.Max(maxX, sourceXs[i]);
            maxY = Mathf.Max(maxY, sourceYs[i]);
        }

        if (pixelCount <= 0) {
            return default;
        }

        Rect normalizedBounds = Rect.MinMaxRect(
            minX / (float)Mathf.Max(1, roiInfo.sourceWidth),
            minY / (float)Mathf.Max(1, roiInfo.sourceHeight),
            (maxX + 1) / (float)Mathf.Max(1, roiInfo.sourceWidth),
            (maxY + 1) / (float)Mathf.Max(1, roiInfo.sourceHeight)
        );
        float sourceRatio = EstimateSourcePixelRatio(pixelCount, width, height, useRoiLetterbox, roiInfo, roiInfo.sourceWidth, roiInfo.sourceHeight);
        float confidence = Mathf.Clamp01((float)(confidenceSum / pixelCount));
        string rejectionReason = ResolveDetectionRejectionReason(normalizedBounds, sourceRatio, config);

        return new ComponentCandidate {
            hasCandidate = true,
            isValid = string.IsNullOrEmpty(rejectionReason),
            componentId = 1,
            normalizedBounds = normalizedBounds,
            pixelCount = pixelCount,
            confidence = confidence,
            sourcePixelRatio = sourceRatio,
            score = confidence,
            rejectionReason = rejectionReason
        };
    }

    static void PushNeighbor(
        int x,
        int y,
        int width,
        int height,
        bool[] liquidPixels,
        bool[] visited,
        int[] stack,
        ref int stackCount,
        int[] componentIds = null,
        int componentId = 0)
    {
        if (x < 0 || x >= width || y < 0 || y >= height) {
            return;
        }

        int index = y * width + x;
        if (!liquidPixels[index] || visited[index]) {
            return;
        }

        visited[index] = true;
        if (componentIds != null && index >= 0 && index < componentIds.Length) {
            componentIds[index] = componentId;
        }
        stack[stackCount++] = index;
    }

    static bool IsPlausibleDetectionBounds(Rect bounds, float sourceRatio, RobotViewSegmentationSentisConfig config)
    {
        return string.IsNullOrEmpty(ResolveDetectionRejectionReason(bounds, sourceRatio, config));
    }

    static string ResolveDetectionRejectionReason(Rect bounds, float sourceRatio, RobotViewSegmentationSentisConfig config)
    {
        if (sourceRatio < config.minLiquidPixelRatio) {
            return "area below minimum";
        }

        if (config.maxLiquidPixelRatio > 0f && sourceRatio > config.maxLiquidPixelRatio) {
            return "area above maximum";
        }

        float boundsArea = Mathf.Max(0f, bounds.width) * Mathf.Max(0f, bounds.height);
        if (config.maxDetectionBoundsArea > 0f && boundsArea > config.maxDetectionBoundsArea) {
            return "bbox too large";
        }

        float minSide = Mathf.Max(0.0001f, Mathf.Min(bounds.width, bounds.height));
        float maxSide = Mathf.Max(bounds.width, bounds.height);
        if (maxSide / minSide > config.maxDetectionAspectRatio) {
            return "bbox aspect rejected";
        }

        float edgeMargin = Mathf.Clamp01(config.detectionEdgeRejectMargin);
        if (edgeMargin > 0f && (bounds.xMin < edgeMargin || bounds.xMax > 1f - edgeMargin || bounds.yMax > 1f - edgeMargin)) {
            return "touches side/top edge";
        }

        float bottomMargin = Mathf.Clamp01(config.detectionBottomRejectMargin);
        if (bottomMargin > 0f && bounds.yMin < bottomMargin) {
            return "touches bottom edge";
        }

        return string.Empty;
    }

    static void ApplyRawCandidate(RobotViewSegmentationResult result, ComponentCandidate rawComponent)
    {
        if (!rawComponent.hasCandidate) {
            result.hasRawCandidate = false;
            result.rawNormalizedBounds = Rect.zero;
            result.rawConfidence = 0f;
            result.rawLiquidPixelRatio = 0f;
            result.rawRejectionReason = "no pixels over threshold";
            return;
        }

        result.hasRawCandidate = true;
        result.rawNormalizedBounds = rawComponent.normalizedBounds;
        result.rawConfidence = rawComponent.confidence;
        result.rawLiquidPixelRatio = rawComponent.sourcePixelRatio;
        result.rawRejectionReason = rawComponent.isValid ? "accepted" : rawComponent.rejectionReason;
    }

    static RobotViewSegmentationResult ParseSourceResolution(
        Tensor<float> outputTensor,
        RobotViewSegmentationSentisConfig config,
        RobotViewSegmentationResult result,
        RobotViewAnalysisResult groundTruth,
        SegmentationOutputLayout layout,
        int maskWidth,
        int maskHeight,
        int classCount)
    {
        int liquidClassIndex = Mathf.Max(0, config.liquidClassIndex);
        bool useRoiLetterbox = config.useRoiLetterboxPreprocessing && config.roiTopRemoveRatio > 0f;
        RoiLetterboxInfo roiInfo = useRoiLetterbox
            ? BuildRoiLetterboxInfo(result.width, result.height, maskWidth, maskHeight, config.roiTopRemoveRatio)
            : default;

        int pixelCount = result.width * result.height;
        EnsureBuf(ref s_pixelBuf,  pixelCount); System.Array.Clear(s_pixelBuf,  0, pixelCount);
        EnsureBuf(ref s_liquidBuf, pixelCount); System.Array.Clear(s_liquidBuf, 0, pixelCount);
        EnsureBuf(ref s_scoreBuf,  pixelCount); System.Array.Clear(s_scoreBuf,  0, pixelCount);
        EnsureBuf(ref s_srcXBuf,   pixelCount);
        EnsureBuf(ref s_srcYBuf,   pixelCount);
        Color32[] pixels     = s_pixelBuf;
        bool[]    liquidPixels = s_liquidBuf;
        float[]   scorePixels  = s_scoreBuf;
        int[]     sourceXs     = s_srcXBuf;
        int[]     sourceYs     = s_srcYBuf;

        for (int y = 0; y < result.height; y++) {
            for (int x = 0; x < result.width; x++) {
                if (!TryMapSourcePixelToOutput(x, y, result.width, result.height, maskWidth, maskHeight, useRoiLetterbox, roiInfo, config.flipVerticalOutput, out int outputX, out int outputY)) {
                    continue;
                }

                float liquidScore = GetLiquidScore(outputTensor, layout, outputX, outputY, liquidClassIndex, classCount, config.outputIsLogits, config.outputIsClassIndexMask);
                bool isLiquid = liquidScore >= config.probabilityThreshold;

                if (!isLiquid) {
                    continue;
                }

                int pixelIndex = y * result.width + x;
                liquidPixels[pixelIndex] = true;
                scorePixels[pixelIndex] = liquidScore;
                sourceXs[pixelIndex] = x;
                sourceYs[pixelIndex] = y;
            }
        }

        RoiLetterboxInfo sourceInfo = new RoiLetterboxInfo {
            sourceWidth = result.width,
            sourceHeight = result.height,
            roiWidth = result.width,
            roiHeight = result.height,
            contentLeft = 0,
            contentTop = 0,
            contentWidth = result.width,
            contentHeight = result.height
        };
        int[] componentIds = null;
        if (config.filterSegmentationComponents) {
            EnsureBuf(ref s_componentBuf, pixelCount);
            System.Array.Clear(s_componentBuf, 0, pixelCount);
            componentIds = s_componentBuf;
        }
        int[] rawComponentIds = null;
        if (config.filterSegmentationComponents && config.generateRawCandidateMaskTexture) {
            EnsureBuf(ref s_rawComponentBuf, pixelCount);
            System.Array.Clear(s_rawComponentBuf, 0, pixelCount);
            rawComponentIds = s_rawComponentBuf;
        }
        ComponentCandidate rawComponent = config.filterSegmentationComponents
            ? FindBestComponent(liquidPixels, scorePixels, sourceXs, sourceYs, result.width, result.height, sourceInfo, false, config, false, rawComponentIds)
            : BuildWholeMaskCandidate(liquidPixels, scorePixels, sourceXs, sourceYs, result.width, result.height, sourceInfo, false, config);
        ComponentCandidate bestComponent = config.filterSegmentationComponents
            ? FindBestComponent(liquidPixels, scorePixels, sourceXs, sourceYs, result.width, result.height, sourceInfo, false, config, true, componentIds)
            : BuildWholeMaskCandidate(liquidPixels, scorePixels, sourceXs, sourceYs, result.width, result.height, sourceInfo, false, config);
        ApplyRawCandidate(result, rawComponent);
        if (config.generateRawCandidateMaskTexture) {
            result.rawCandidateMaskTexture = CreateComponentMask(
                result.width,
                result.height,
                liquidPixels,
                rawComponentIds,
                rawComponent.componentId,
                config.maskOverlayColor);
        }

        if (bestComponent.isValid) {
            result.normalizedBounds = bestComponent.normalizedBounds;
            result.confidence = bestComponent.confidence;
            PaintAcceptedMask(pixels, liquidPixels, componentIds, bestComponent.componentId, config.maskOverlayColor);
        }
        else {
            result.normalizedBounds = Rect.zero;
            result.confidence = 0f;
        }

        result.maskTexture = new Texture2D(result.width, result.height, TextureFormat.RGBA32, false, false);
        result.maskTexture.name = "RobotViewSegmentationMaskRuntime";
        result.maskTexture.wrapMode = TextureWrapMode.Clamp;
        result.maskTexture.filterMode = FilterMode.Point;
        result.maskTexture.SetPixels32(pixels);
        result.maskTexture.Apply(false, false);

        bool shouldComputeMetrics = (config.computeGroundTruthMetrics || config.requireGroundTruthCoverage)
            && groundTruth != null && groundTruth.maskTexture != null;
        result.hasGroundTruthMetrics = shouldComputeMetrics;
        result.metrics = shouldComputeMetrics
            ? ComputeMetrics(pixels, pixelCount, groundTruth, config.groundTruthAlphaThreshold)
            : new RobotViewSegmentationMetrics();
        result.metrics.predictedLiquidPixelRatio = bestComponent.isValid
            ? bestComponent.sourcePixelRatio
            : 0f;
        result.isDetected = bestComponent.isValid && result.metrics.predictedLiquidPixelRatio >= config.minLiquidPixelRatio;
        if (config.requireGroundTruthCoverage && result.hasGroundTruthMetrics) {
            result.isDetected = result.isDetected && result.metrics.recall >= config.minGroundTruthCoverageRatio;
        }
        result.detectionStatus = ResolveDetectionStatus(result, config.iouSuccessThreshold);
        return result;
    }

    static void PaintAcceptedMask(Color32[] pixels, bool[] liquidPixels, int[] componentIds, int acceptedComponentId, Color32 color)
    {
        if (pixels == null || liquidPixels == null) {
            return;
        }

        if (componentIds == null) {
            for (int i = 0; i < pixels.Length && i < liquidPixels.Length; i++) {
                if (liquidPixels[i]) {
                    pixels[i] = color;
                }
            }
            return;
        }

        for (int i = 0; i < pixels.Length && i < liquidPixels.Length && i < componentIds.Length; i++) {
            if (liquidPixels[i] && componentIds[i] == acceptedComponentId) {
                pixels[i] = color;
            }
        }
    }

    static Texture2D CreateComponentMask(
        int width,
        int height,
        bool[] liquidPixels,
        int[] componentIds,
        int componentId,
        Color32 color)
    {
        int pixelCount = Mathf.Max(1, width * height);
        var pixels = new Color32[pixelCount];
        PaintAcceptedMask(pixels, liquidPixels, componentIds, componentId, color);

        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
        texture.name = "RobotViewSegmentationRawCandidateMaskRuntime";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Point;
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        return texture;
    }

    static bool TryMapOutputPixelToSource(
        int outputX,
        int outputY,
        int outputWidth,
        int outputHeight,
        bool useRoiLetterbox,
        RoiLetterboxInfo roiInfo,
        bool flipVerticalOutput,
        out int sourceX,
        out int sourceY)
    {
        sourceX = 0;
        sourceY = 0;

        outputWidth = Mathf.Max(1, outputWidth);
        outputHeight = Mathf.Max(1, outputHeight);
        int sampleY = flipVerticalOutput ? outputHeight - 1 - outputY : outputY;

        if (!useRoiLetterbox) {
            sourceX = Mathf.Clamp(Mathf.FloorToInt((outputX + 0.5f) / outputWidth * roiInfo.sourceWidth), 0, Mathf.Max(0, roiInfo.sourceWidth - 1));
            int fullFrameSourceYTopDown = Mathf.Clamp(
                Mathf.FloorToInt((sampleY + 0.5f) / outputHeight * roiInfo.sourceHeight),
                0,
                Mathf.Max(0, roiInfo.sourceHeight - 1));
            sourceY = Mathf.Max(0, roiInfo.sourceHeight - 1 - fullFrameSourceYTopDown);
            return roiInfo.sourceWidth > 0 && roiInfo.sourceHeight > 0;
        }

        if (outputX < roiInfo.contentLeft || outputX >= roiInfo.contentLeft + roiInfo.contentWidth
            || sampleY < roiInfo.contentTop || sampleY >= roiInfo.contentTop + roiInfo.contentHeight) {
            return false;
        }

        float u = (outputX + 0.5f - roiInfo.contentLeft) / Mathf.Max(1, roiInfo.contentWidth);
        float vTopDown = (sampleY + 0.5f - roiInfo.contentTop) / Mathf.Max(1, roiInfo.contentHeight);
        if (u < 0f || u >= 1f || vTopDown < 0f || vTopDown >= 1f) {
            return false;
        }

        sourceX = Mathf.Clamp(Mathf.FloorToInt(u * roiInfo.roiWidth), 0, roiInfo.sourceWidth - 1);
        int roiYTopDown = Mathf.Clamp(Mathf.FloorToInt(vTopDown * roiInfo.roiHeight), 0, roiInfo.roiHeight - 1);
        int sourceYTopDown = roiInfo.cropTop + roiYTopDown;
        sourceY = Mathf.Clamp(roiInfo.sourceHeight - 1 - sourceYTopDown, 0, roiInfo.sourceHeight - 1);
        return true;
    }

    static float EstimateSourcePixelRatio(
        int liquidPixelCount,
        int outputWidth,
        int outputHeight,
        bool useRoiLetterbox,
        RoiLetterboxInfo roiInfo,
        int sourceWidth,
        int sourceHeight)
    {
        if (liquidPixelCount <= 0) {
            return 0f;
        }

        if (!useRoiLetterbox) {
            return liquidPixelCount / (float)Mathf.Max(1, outputWidth * outputHeight);
        }

        int validOutputPixels = Mathf.Max(1, roiInfo.contentWidth * roiInfo.contentHeight);
        float roiSourceRatio = (roiInfo.roiWidth * roiInfo.roiHeight) / (float)Mathf.Max(1, sourceWidth * sourceHeight);
        return liquidPixelCount / (float)validOutputPixels * roiSourceRatio;
    }

    static RoiLetterboxInfo BuildRoiLetterboxInfo(int sourceWidth, int sourceHeight, int outputWidth, int outputHeight, float topRemoveRatio)
    {
        sourceWidth = Mathf.Max(1, sourceWidth);
        sourceHeight = Mathf.Max(1, sourceHeight);
        outputWidth = Mathf.Max(1, outputWidth);
        outputHeight = Mathf.Max(1, outputHeight);

        int cropTop = Mathf.Clamp(Mathf.RoundToInt(sourceHeight * Mathf.Clamp01(topRemoveRatio)), 0, sourceHeight - 1);
        int roiWidth = sourceWidth;
        int roiHeight = Mathf.Max(1, sourceHeight - cropTop);
        return new RoiLetterboxInfo {
            sourceWidth = sourceWidth,
            sourceHeight = sourceHeight,
            cropTop = cropTop,
            roiWidth = roiWidth,
            roiHeight = roiHeight,
            contentLeft = 0,
            contentTop = 0,
            contentWidth = outputWidth,
            contentHeight = outputHeight
        };
    }

    static bool TryMapSourcePixelToOutput(
        int sourceX,
        int sourceY,
        int sourceWidth,
        int sourceHeight,
        int outputWidth,
        int outputHeight,
        bool useRoiLetterbox,
        RoiLetterboxInfo roiInfo,
        bool flipVerticalOutput,
        out int outputX,
        out int outputY)
    {
        outputX = 0;
        outputY = 0;

        if (!useRoiLetterbox) {
            outputX = Mathf.Clamp(Mathf.FloorToInt((sourceX + 0.5f) / Mathf.Max(1, sourceWidth) * outputWidth), 0, outputWidth - 1);
            int fullFrameSourceYTopDown = Mathf.Max(1, sourceHeight) - 1 - sourceY;
            outputY = Mathf.Clamp(
                Mathf.FloorToInt((fullFrameSourceYTopDown + 0.5f) / Mathf.Max(1, sourceHeight) * outputHeight),
                0,
                outputHeight - 1);
            if (flipVerticalOutput) {
                outputY = outputHeight - 1 - outputY;
            }

            return true;
        }

        int sourceYTopDown = roiInfo.sourceHeight - 1 - sourceY;
        if (sourceYTopDown < roiInfo.cropTop) {
            return false;
        }

        int roiYTopDown = sourceYTopDown - roiInfo.cropTop;
        outputX = roiInfo.contentLeft + Mathf.Clamp(
            Mathf.FloorToInt((sourceX + 0.5f) / Mathf.Max(1, roiInfo.roiWidth) * roiInfo.contentWidth),
            0,
            roiInfo.contentWidth - 1
        );
        outputY = roiInfo.contentTop + Mathf.Clamp(
            Mathf.FloorToInt((roiYTopDown + 0.5f) / Mathf.Max(1, roiInfo.roiHeight) * roiInfo.contentHeight),
            0,
            roiInfo.contentHeight - 1
        );

        outputX = Mathf.Clamp(outputX, 0, outputWidth - 1);
        outputY = Mathf.Clamp(outputY, 0, outputHeight - 1);
        if (flipVerticalOutput) {
            outputY = outputHeight - 1 - outputY;
        }

        return true;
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
        int predictionPixelCount,
        RobotViewAnalysisResult groundTruth,
        float groundTruthAlphaThreshold)
    {
        RobotViewSegmentationMetrics metrics = new RobotViewSegmentationMetrics();
        if (predictionPixels == null || groundTruth == null || groundTruth.maskTexture == null) {
            return metrics;
        }

        // GetRawTextureData: NativeArray 뷰 반환 (힙 할당 없음)
        var groundTruthPixels = groundTruth.maskTexture.GetRawTextureData<Color32>();
        int count = Mathf.Min(predictionPixelCount, groundTruthPixels.Length);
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

        if (hasPrediction && !hasGroundTruth) {
            return "Detected";
        }

        if (hasPrediction) {
            return "FalsePositive";
        }

        if (hasGroundTruth) {
            return "Missed";
        }

        return "NoLiquid";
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
