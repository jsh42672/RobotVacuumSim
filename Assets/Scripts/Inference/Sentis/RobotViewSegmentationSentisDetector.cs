using System;
using System.Collections;
using Unity.InferenceEngine;
using UnityEngine;

[Serializable]
public sealed class RobotViewInputChannelStats
{
    public string label;
    public int width;
    public int height;
    public int channels;
    public float min;
    public float max;
    public float mean;
    public float rMean;
    public float gMean;
    public float bMean;
    public float channel0Mean;
    public float channel1Mean;
    public float channel2Mean;
}

[Serializable]
public sealed class RobotViewInputDebugStats
{
    public string capturedAt;
    public string inputPreprocess;
    public string inputChannelOrder;
    public string inputValueMode;
    public RobotViewInputChannelStats sourceRenderTexture;
    public RobotViewInputChannelStats preparedInputTexture;
    public RobotViewInputChannelStats inputTensor;
}

[Serializable]
public struct RobotViewSegmentationModelSlot
{
    public string label;
    public RobotViewSegmentationSentisConfig config;
    [Tooltip("모델 선택 시 초기화할 추론 간격(초). 0이면 현재 값 유지.")]
    public float defaultInferenceInterval;
}

[DisallowMultipleComponent]
public class RobotViewSegmentationSentisDetector : MonoBehaviour
{
    public RobotDownCameraController robotDownCamera;

    // Model Slots 사용 시 Initialize()에서 activeSlot.config로 덮어쓰임 — Inspector 노출 불필요
    [HideInInspector]
    public RobotViewSegmentationSentisConfig config;

    [Header("Model Slots")]
    public RobotViewSegmentationModelSlot[] modelSlots = new RobotViewSegmentationModelSlot[0];
    public int activeSlotIndex = -1;

    [Header("Inference Settings")]
    public bool runOnStart = true;
    public bool runContinuously = true;
    public bool inferenceEnabled;
    public float inferenceInterval = 0.5f;
    public bool fallbackToCpuWhenGpuComputeFails = true;
    [Tooltip("추론 예약을 한 프레임에 이 시간(ms)까지 이어서 실행. 넘으면 다음 프레임에 계속. " +
             "(이전: 프레임당 8층 → 41프레임 = 약 100ms 대기)")]
    [Min(0.5f)] public float scheduleBudgetMs = 8f;
    [Tooltip("후처리를 작업 스레드에서 실행(결과는 같음)")]
    public bool threadedPostprocess = true;
    [Tooltip("동기화 표시용: 추론에 쓴 로봇 카메라 프레임을 보관해 결과와 함께 제공")]
    public bool keepSyncedFrames = false;

    [Header("Debug")]
    public bool verboseLogging;
    public bool collectInputDebugStats;
    public bool logInputDebugStats;
    public bool diagnosticLogging;

    public RobotViewSegmentationResult LatestResult => latestResult;
    public bool HasValidModel => config != null && config.modelAsset != null;
    public bool IsInitialized => worker != null && inputTensor != null;
    public bool IsInferenceEnabled => inferenceEnabled;
    public Vector2Int RuntimeInputResolution => runtimeInputResolution;
    public bool IsExecutingInference => isExecuting;
    /// <summary>새 추론을 시작할 수 없는 상태(예약·리드백 중, 후처리 밀림)</summary>
    public bool IsBusy => isExecuting || isWaitingReadback || (postWorker != null && postWorker.Pending >= 2);
    public string LastRuntimeStatus => lastRuntimeStatus;
    public string LastRuntimeError => lastRuntimeError;
    public string ActiveBackendLabel => activeBackendLabel;
    public RenderTexture DebugInputTexture => resizedInputTexture;
    public RenderTexture DebugPreparedInputTexture => preparedInputTexture;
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
    public RobotViewInputDebugStats LastInputDebugStats => lastInputDebugStats;
    public RobotViewAnalysisResult LatestGroundTruthForLatestResult => latestGroundTruthForLatestResult;
    public Texture2D LatestResultMaskSnapshot => latestResultMaskSnapshot;
    // 가장 최근 GT readback이 완료된 Unity 프레임 번호 (-1 = 아직 없음)
    public int LastGTReadbackFrame => groundTruthAnalyzer.LastGTReadbackFrame;
    public bool HasBestMetrics => hasBestMetrics;
    public RobotViewSegmentationMetrics BestMetrics => bestMetrics;
    public bool HasAccumulatedMetrics => accumulatedMetricsFrameCount > 0;
    public int AccumulatedMetricsFrameCount => accumulatedMetricsFrameCount;
    public RobotViewSegmentationMetrics AccumulatedMetrics => BuildAccumulatedMetrics();
    public int NoLiquidFrames => noLiquidFrames;
    public int FalsePositiveFrames => falsePositiveFrames;
    public float FalsePositiveRate => noLiquidFrames > 0 ? falsePositiveFrames / (float)noLiquidFrames : 0f;
    public int GtDetectionEventCount => gtDetectionEventCount;
    public bool HasFirstGtDetection => hasFirstGtDetection;
    public float FirstGtDetectionElapsedSeconds => hasFirstGtDetection ? firstGtDetectionRealtime - statsResetRealtime : -1f;
    public float GtDetectionTotalDurationSeconds => gtDetectionTotalDuration + (lastFrameWasGtDetection ? Time.realtimeSinceStartup - gtDetectionEventStartTime : 0f);
    public float GtDetectionAvgDurationSeconds => gtDetectionEventCount > 0 ? GtDetectionTotalDurationSeconds / gtDetectionEventCount : 0f;

    public event Action<RobotViewSegmentationResult> SegmentationUpdated;
    /// <summary>추론 입력 프레임이 준비된 직후(같은 프레임, 로봇 카메라 렌더 후). 검증(LiveVerifyRunner)용</summary>
    public event Action InferenceInputCaptured;

    /// <summary>한 추론의 단계별 시간(ms). 캡처·전처리·스케줄·대기·후처리</summary>
    public struct StageTimings
    {
        public double renderMs, prepMs, tensorMs;        // 로봇 카메라 렌더 / 전처리 Blit / 텐서 변환 (메인 스레드, GPU 작업은 비동기)
        public double scheduleWallMs, scheduleCpuMs;     // 스케줄 시작→끝 실제 시간 / 그중 메인 스레드 사용
        public double readbackWaitMs;                    // 결과 리드백 요청→도착 확인
        public double copyMs, postMs, applyMs, eventMs;  // 결과 복사 / 후처리 / 텍스처 반영 / 구독자 처리
        public double totalMs;                           // 요청→결과 반영
        public int scheduleFrames, readbackFrames;
        public double postThreadMs, postWaitMs;          // 작업 스레드 계산 / 큐 대기 포함 결과 도착까지
    }
    public StageTimings LastTimings { get; private set; }
    StageTimings tm;
    double tmStart, tmSchedStart, tmReadbackStart;
    int tmReadbackFrame;

    /// <summary>가장 최근에 잡은 추론 프레임 번호(1부터)</summary>
    public int LastCaptureId { get; private set; }
    /// <summary>LatestResult 를 만든 추론 프레임 번호</summary>
    public int LatestResultCaptureId { get; private set; }
    /// <summary>LatestResult 를 만든 추론 프레임의 카메라 행렬(projection*view, GL 규약)</summary>
    public Matrix4x4 LatestResultViewProj { get; private set; } = Matrix4x4.identity;
    /// <summary>LatestResult 를 만든 로봇 카메라 프레임(keepSyncedFrames 일 때)</summary>
    public RenderTexture LatestSyncedFrame { get; private set; }

    // 진행 중인 추론 1건의 정보(후처리 스레드까지 따라감)
    sealed class InferCtx
    {
        public int id, generation, srcW, srcH;
        public StageTimings tm; public double tStart, tPostStart; public float startTime;
        public RobotViewAnalysisResult gt; public Matrix4x4 viewProj; public RenderTexture synced;
    }
    InferCtx ctx;
    int generation;
    SegmentationPostWorker postWorker;
    readonly System.Collections.Generic.Stack<float[]> floatPool = new System.Collections.Generic.Stack<float[]>();
    readonly System.Collections.Generic.Stack<Color32[]> colorPool = new System.Collections.Generic.Stack<Color32[]>();
    readonly System.Collections.Generic.Stack<RenderTexture> syncedPool = new System.Collections.Generic.Stack<RenderTexture>();

    T[] Rent<T>(System.Collections.Generic.Stack<T[]> pool, int n)
    {
        while (pool.Count > 0) { T[] a = pool.Pop(); if (a.Length == n) return a; }
        return new T[n];
    }
    static void Return<T>(System.Collections.Generic.Stack<T[]> pool, T[] a) { if (a != null && pool.Count < 6) pool.Push(a); }
    static double NowMs => Time.realtimeSinceStartupAsDouble * 1000.0;

    public void SetExternalSourceTexture(RenderTexture rt)
    {
        externalSourceTexture = rt;
        useExternalSourceTexture = rt != null;
    }

    public void ClearExternalSourceTexture()
    {
        externalSourceTexture = null;
        useExternalSourceTexture = false;
    }

    public bool IsUsingExternalSourceTexture => useExternalSourceTexture;

    private RenderTexture externalSourceTexture;
    private bool useExternalSourceTexture;

    private RobotViewGroundTruthAnalyzer groundTruthAnalyzer = new RobotViewGroundTruthAnalyzer();
    private Worker worker;
    private Tensor<float> inputTensor;
    private RenderTexture resizedInputTexture;
    private RenderTexture preparedInputTexture;
    private TextureTransform textureTransform;
    private Material preprocessMaterial;
    [Tooltip("추론 입력에 데이터 생성과 같은 센서 노이즈·3×3 블러 적용(학습 데이터 v4 와 같은 카메라 모델)")]
    public bool applyCaptureCameraModel = true;
    private IEnumerator scheduleIterator;
    private RobotViewAnalysisResult pendingGroundTruth;
    private RobotViewAnalysisResult latestGroundTruthForLatestResult;
    private RobotViewSegmentationResult latestResult;
    private Texture2D latestResultMaskSnapshot;
    private bool isExecuting;
    // 비동기 출력 텐서 readback 상태
    private bool isWaitingReadback;
    private Tensor<float> pendingOutputTensor;
    private RobotViewAnalysisResult pendingGtForReadback;
    private float pendingInferenceStartForReadback;
    private int pendingSourceWidthForReadback;
    private int pendingSourceHeightForReadback;
    private bool warnedMissingModel;
    private bool warnedMissingOutputName;
    private float nextInferenceTime;
    private float inferenceStartTime;
    private Vector2Int runtimeInputResolution;
    private string lastRuntimeStatus = "Not initialized";
    private string lastRuntimeError = string.Empty;
    private string activeBackendLabel = "-";
    private Texture2D inputStatsReadTexture;
    private Texture2D tensorInputReadTexture;
    private float[] inputTensorBuffer;
    private RobotViewInputDebugStats lastInputDebugStats;
    private int totalInferenceCount;
    private int successfulInferenceCount;
    private int failedInferenceCount;
    private int rawLiquidDetectionCount;
    private int rawNoLiquidDetectionCount;
    private float bestRawLiquidConfidence = -1f;
    private bool hasBestMetrics;
    private RobotViewSegmentationMetrics bestMetrics;
    // 누적 메트릭 (전체 GT 포함 프레임 합산)
    private long accumulatedTp;
    private long accumulatedFp;
    private long accumulatedFn;
    private int accumulatedMetricsFrameCount;
    private int noLiquidFrames;
    private int falsePositiveFrames;
    private int gtDetectionEventCount;
    private bool lastFrameWasGtDetection;
    private float gtDetectionEventStartTime;
    private float gtDetectionTotalDuration;
    private bool hasFirstGtDetection;
    private float firstGtDetectionRealtime;
    private float statsResetRealtime;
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
        using var scope = RuntimeHotspotProfiler.Measure("ONNX.Detector.Update");

        if (!inferenceEnabled) {
            return;
        }

        DrainPostResults();

        // 출력 텐서 비동기 readback 완료 폴링
        if (isWaitingReadback && pendingOutputTensor != null) {
            if (pendingOutputTensor.IsReadbackRequestDone()) {
                isWaitingReadback = false;
                try {
                    CompleteInferenceReadback();
                }
                catch (Exception ex) {
                    RegisterRuntimeFailure("ONNX readback 처리 실패", ex, true);
                }
                finally {
                    pendingOutputTensor = null;
                    pendingGtForReadback = null;
                }
            }
            // readback 대기 중에는 다음 추론을 시작하지 않음
            if (isWaitingReadback) return;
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
        if (activeSlotIndex >= 0 && modelSlots != null && activeSlotIndex < modelSlots.Length) {
            var slotConfig = modelSlots[activeSlotIndex].config;
            if (slotConfig != null) {
                config = slotConfig;
            }
        }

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
            preparedInputTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            preparedInputTexture.name = $"{name}_SegmentationPreparedInput";
            preparedInputTexture.filterMode = FilterMode.Bilinear;
            preparedInputTexture.wrapMode = TextureWrapMode.Clamp;
            preparedInputTexture.Create();

            resizedInputTexture = new RenderTexture(width, height, 0, ResolveModelInputTextureFormat());
            resizedInputTexture.name = $"{name}_SegmentationInput";
            resizedInputTexture.filterMode = FilterMode.Bilinear;
            resizedInputTexture.wrapMode = TextureWrapMode.Clamp;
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
        using var scope = RuntimeHotspotProfiler.Measure("ONNX.RunInference.Request");

        bool needsGroundTruth = config != null && (config.computeGroundTruthMetrics || config.requireGroundTruthCoverage);
        if (!needsGroundTruth) {
            RunInference(null);
            return;
        }

        Camera cam = robotDownCamera != null ? robotDownCamera.CaptureCamera : null;
        RenderTexture sourceTex = ResolveSourceTexture();
        RobotViewAnalysisResult groundTruth = (cam != null && sourceTex != null)
            ? groundTruthAnalyzer.Analyze(cam, sourceTex, diagnosticLogging)
            : null;
        RunInference(groundTruth);
    }

    public void RunInference(RobotViewAnalysisResult groundTruth)
    {
        using var scope = RuntimeHotspotProfiler.Measure("ONNX.RunInference");

        if (!inferenceEnabled) {
            SetRuntimeStatus("Paused");
            return;
        }

        if (isExecuting || isWaitingReadback || (postWorker != null && postWorker.Pending >= 2)) {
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
            tm = default; tmStart = NowMs;
            Camera sourceCamera = robotDownCamera != null ? robotDownCamera.CaptureCamera : null;
            if (sourceCamera != null && (sourceCamera.targetTexture == sourceTexture || (robotDownCamera != null && robotDownCamera.targetTexture == sourceTexture))) {
                if (robotDownCamera != null) {
                    robotDownCamera.RenderNow();
                } else {
                    sourceCamera.Render();
                }
            }
            tm.renderMs = NowMs - tmStart;
            ctx = new InferCtx { id = ++LastCaptureId, generation = generation, tStart = tmStart };
            if (sourceCamera != null) ctx.viewProj = sourceCamera.projectionMatrix * sourceCamera.worldToCameraMatrix;
            if (keepSyncedFrames) {
                ctx.synced = RentSynced(sourceTexture);
                Graphics.Blit(sourceTexture, ctx.synced);
            }
            double tp = NowMs;
            PrepareInputTexture(sourceTexture);
            tm.prepMs = NowMs - tp;
            InferenceInputCaptured?.Invoke();
            tp = NowMs;
            bool needsCpuLensPath = config != null && config.applyLensDistortion;
            if (needsCpuLensPath) {
                if (!TryFillInputTensorFromPreparedTexture()) {
                    TextureConverter.ToTensor(resizedInputTexture, inputTensor, textureTransform);
                }
            } else {
                TextureConverter.ToTensor(resizedInputTexture, inputTensor, textureTransform);
            }
            tm.tensorMs = NowMs - tp;
            CaptureInputDebugStats(sourceTexture);
            tmSchedStart = NowMs;
            pendingGroundTruth = groundTruth;
            inferenceStartTime = Time.realtimeSinceStartup;
            SetRuntimeStatus("Running inference");

            if (config.useManualScheduling) {
                scheduleIterator = worker.ScheduleIterable(inputTensor);
                isExecuting = true;
                ContinueScheduledExecution();   // 다음 Update 를 기다리지 않고 바로 예약 시작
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
        generation++;   // 켜고 끌 때 진행 중이던 추론 결과는 버린다
        if (enabled) {
            nextInferenceTime = Time.time;
            SetRuntimeStatus(IsInitialized ? "Ready" : "Not initialized");
            return;
        }

        scheduleIterator = null;
        isExecuting = false;
        isWaitingReadback = false;
        pendingOutputTensor = null;
        pendingGtForReadback = null;
        pendingGroundTruth = null;
        nextInferenceTime = float.PositiveInfinity;
        SetRuntimeStatus("Paused");
    }

    public bool SwitchModelSlot(int index)
    {
        if (modelSlots == null || index < 0 || index >= modelSlots.Length) {
            return false;
        }

        RobotViewSegmentationSentisConfig slotConfig = modelSlots[index].config;
        if (slotConfig == null) {
            Debug.LogWarning($"{name}: model slot [{index}] '{modelSlots[index].label}' has no config assigned.");
            return false;
        }

        activeSlotIndex = index;
        config = slotConfig;
        // 슬롯에 defaultInferenceInterval이 지정된 경우 추론 간격 초기화 (0이면 현재 값 유지)
        if (modelSlots[index].defaultInferenceInterval > 0f)
            inferenceInterval = modelSlots[index].defaultInferenceInterval;
        DisposeRuntimeObjects();
        Initialize();
        string modelName = slotConfig.modelAsset == null ? "NULL" : slotConfig.modelAsset.name;
        Debug.Log($"[Detector] 모델 슬롯 변경 → [{index}] {modelSlots[index].label} | model={modelName} | threshold={slotConfig.probabilityThreshold:F2} | interval={inferenceInterval:F2}s");
        return true;
    }

    public string[] GetModelSlotLabels()
    {
        if (modelSlots == null || modelSlots.Length == 0) {
            return new string[0];
        }

        string[] labels = new string[modelSlots.Length];
        for (int i = 0; i < modelSlots.Length; i++) {
            labels[i] = string.IsNullOrWhiteSpace(modelSlots[i].label)
                ? (modelSlots[i].config != null ? modelSlots[i].config.name : $"Slot {i}")
                : modelSlots[i].label;
        }

        return labels;
    }

    /// <summary>
    /// GT 포함 전체 프레임의 누적 TP/FP/FN으로 계산한 정확한 평균 메트릭.
    /// BestMetrics(최고 단일 프레임)와 달리 오감지·미감지를 모두 반영합니다.
    /// </summary>
    RobotViewSegmentationMetrics BuildAccumulatedMetrics()
    {
        var m = new RobotViewSegmentationMetrics();
        if (accumulatedMetricsFrameCount == 0) return m;

        m.truePositivePixels  = (int)Mathf.Min(accumulatedTp, int.MaxValue);
        m.falsePositivePixels = (int)Mathf.Min(accumulatedFp, int.MaxValue);
        m.falseNegativePixels = (int)Mathf.Min(accumulatedFn, int.MaxValue);

        long union = accumulatedTp + accumulatedFp + accumulatedFn;
        m.meanIou   = union > 0 ? accumulatedTp / (float)union : 0f;

        long precDenom = accumulatedTp + accumulatedFp;
        m.precision = precDenom > 0 ? accumulatedTp / (float)precDenom : 0f;

        long recallDenom = accumulatedTp + accumulatedFn;
        m.recall    = recallDenom > 0 ? accumulatedTp / (float)recallDenom : 0f;

        float f1Denom = m.precision + m.recall;
        m.f1Score   = f1Denom > 0f ? 2f * m.precision * m.recall / f1Denom : 0f;
        return m;
    }

    public void ResetRuntimeStats()
    {
        totalInferenceCount = 0;
        successfulInferenceCount = 0;
        failedInferenceCount = 0;
        rawLiquidDetectionCount = 0;
        rawNoLiquidDetectionCount = 0;
        bestRawLiquidConfidence = -1f;
        hasBestMetrics = false;
        bestMetrics = null;
        accumulatedTp = 0;
        accumulatedFp = 0;
        accumulatedFn = 0;
        accumulatedMetricsFrameCount = 0;
        noLiquidFrames = 0;
        falsePositiveFrames = 0;
        gtDetectionEventCount = 0;
        lastFrameWasGtDetection = false;
        gtDetectionEventStartTime = 0f;
        gtDetectionTotalDuration = 0f;
        hasFirstGtDetection = false;
        firstGtDetectionRealtime = 0f;
        statsResetRealtime = Time.realtimeSinceStartup;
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

        RenderTexture stagingTexture = preparedInputTexture != null ? preparedInputTexture : resizedInputTexture;
        if (config != null && config.useRoiLetterboxPreprocessing) {
            RenderRoiLetterboxedInput(sourceTexture, stagingTexture);
        } else {
            Graphics.Blit(sourceTexture, stagingTexture);
        }

        RenderPreprocessedInput(stagingTexture, resizedInputTexture);
    }

    bool TryFillInputTensorFromPreparedTexture()
    {
        if (preparedInputTexture == null || inputTensor == null) {
            return false;
        }

        TensorShape shape = inputTensor.shape;
        if (shape.rank < 4 || shape[0] < 1 || shape[1] < 3) {
            return false;
        }

        int width = Mathf.Max(1, shape[3]);
        int height = Mathf.Max(1, shape[2]);
        if (preparedInputTexture.width != width || preparedInputTexture.height != height) {
            return false;
        }

        if (tensorInputReadTexture == null || tensorInputReadTexture.width != width || tensorInputReadTexture.height != height) {
            if (tensorInputReadTexture != null) {
                SafeDestroyObject(tensorInputReadTexture);
            }

            tensorInputReadTexture = new Texture2D(width, height, TextureFormat.RGB24, false, false) {
                name = "RobotViewTensorInputReadback",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };
        }

        RenderTexture previous = RenderTexture.active;
        try {
            RenderTexture.active = preparedInputTexture;
            tensorInputReadTexture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            tensorInputReadTexture.Apply(false, false);
        }
        finally {
            RenderTexture.active = previous;
        }

        Color32[] pixels = tensorInputReadTexture.GetPixels32();
        bool useBgr = config != null && config.inputChannelOrder == RobotViewSegmentationSentisConfig.InputChannelOrder.BGR;
        int channelStride = width * height;
        int expectedLength = 3 * channelStride;
        if (inputTensorBuffer == null || inputTensorBuffer.Length != expectedLength) {
            inputTensorBuffer = new float[expectedLength];
        }

        // The team ONNX model expects a clean RGB crop. Keep simulated lens artifacts opt-in only.
        float barrelK1 = config != null && config.applyLensDistortion ? config.lensBarrelK1 : 0f;
        float caAmount = config != null && config.applyLensDistortion ? config.chromaticAberration : 0f;

        for (int y = 0; y < height; y++) {
            for (int x = 0; x < width; x++) {
                // 정규화 좌표 (-1..1)
                float nx = (x / (float)(width - 1)) * 2f - 1f;
                float ny = (y / (float)(height - 1)) * 2f - 1f;
                float r2 = nx * nx + ny * ny;
                float distort = 1f + barrelK1 * r2;

                // 배럴 왜곡 소스 좌표 (R 바깥, G 중심, B 안쪽)
                float rSrcX = (nx * distort + caAmount * nx) * 0.5f + 0.5f;
                float rSrcY = ny * distort * 0.5f + 0.5f;
                float gSrcX = nx * distort * 0.5f + 0.5f;
                float gSrcY = ny * distort * 0.5f + 0.5f;
                float bSrcX = (nx * distort - caAmount * nx) * 0.5f + 0.5f;
                float bSrcY = ny * distort * 0.5f + 0.5f;

                byte rVal = SampleChannel(pixels, rSrcX, rSrcY, width, height, 0);
                byte gVal = SampleChannel(pixels, gSrcX, gSrcY, width, height, 1);
                byte bVal = SampleChannel(pixels, bSrcX, bSrcY, width, height, 2);

                float r = PreprocessInputValue(rVal / 255f, 0);
                float g = PreprocessInputValue(gVal / 255f, 1);
                float b = PreprocessInputValue(bVal / 255f, 2);
                int offset = y * width + x;
                inputTensorBuffer[offset] = useBgr ? b : r;
                inputTensorBuffer[channelStride + offset] = g;
                inputTensorBuffer[channelStride * 2 + offset] = useBgr ? r : b;
            }
        }

        inputTensor.Upload(inputTensorBuffer);
        return true;
    }

    static byte SampleChannel(Color32[] pixels, float u, float v, int width, int height, int channel)
    {
        // UV를 Unity 텍스처 좌표로 변환 (Y축 반전 포함)
        int px = Mathf.Clamp(Mathf.RoundToInt(u * (width - 1)), 0, width - 1);
        int py = Mathf.Clamp(Mathf.RoundToInt(v * (height - 1)), 0, height - 1);
        int texY = height - 1 - py; // Unity 텍스처 Y 반전
        Color32 c = pixels[texY * width + px];
        return channel == 0 ? c.r : channel == 1 ? c.g : c.b;
    }


    float PreprocessInputValue(float value, int rgbChannel)
    {
        float adjusted = Mathf.Pow(Mathf.Clamp01(value), Mathf.Max(0.0001f, config != null ? config.inputGamma : 1f));
        adjusted = (adjusted - 0.5f) * Mathf.Max(0.0001f, config != null ? config.inputContrast : 1f) + 0.5f;
        if (config == null) {
            return adjusted;
        }

        switch (config.inputValueMode) {
            case RobotViewSegmentationSentisConfig.InputValueMode.ZeroTo255:
                return adjusted * 255f;
            case RobotViewSegmentationSentisConfig.InputValueMode.ImageNet:
                Vector3 mean = config.imageNetMean;
                Vector3 std = config.imageNetStd;
                float channelMean = rgbChannel == 0 ? mean.x : rgbChannel == 1 ? mean.y : mean.z;
                float channelStd = rgbChannel == 0 ? std.x : rgbChannel == 1 ? std.y : std.z;
                return (adjusted - channelMean) / Mathf.Max(0.0001f, channelStd);
            case RobotViewSegmentationSentisConfig.InputValueMode.MinusOneToOne:
                return adjusted * 2f - 1f;
            default:
                return adjusted;
        }
    }

    void CaptureInputDebugStats(RenderTexture sourceTexture)
    {
        if (!collectInputDebugStats || sourceTexture == null || inputTensor == null) {
            return;
        }

        RobotViewInputDebugStats stats = new RobotViewInputDebugStats {
            capturedAt = DateTime.UtcNow.ToString("o"),
            inputPreprocess = config != null ? config.ResolveInputPreprocessLabel() : "-",
            inputChannelOrder = config != null ? config.inputChannelOrder.ToString() : "-",
            inputValueMode = config != null ? config.inputValueMode.ToString() : "-",
            sourceRenderTexture = CalculateRenderTextureStats(sourceTexture, ref inputStatsReadTexture, "sourceRenderTexture"),
            preparedInputTexture = CalculateRenderTextureStats(this.preparedInputTexture, ref inputStatsReadTexture, "preparedInputTexture"),
            inputTensor = CalculateTensorStats(inputTensor, config, "inputTensor")
        };

        lastInputDebugStats = stats;
        if (logInputDebugStats) {
            Debug.Log(FormatInputDebugStats(stats));
        }
    }

    static RobotViewInputChannelStats CalculateRenderTextureStats(RenderTexture source, ref Texture2D readTexture, string label)
    {
        if (source == null) {
            return null;
        }

        int width = Mathf.Max(1, source.width);
        int height = Mathf.Max(1, source.height);
        if (readTexture == null || readTexture.width != width || readTexture.height != height) {
            if (readTexture != null) {
                SafeDestroyObject(readTexture);
            }

            readTexture = new Texture2D(width, height, TextureFormat.RGB24, false, false) {
                name = "RobotViewInputStatsReadback",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };
        }

        RenderTexture previous = RenderTexture.active;
        try {
            RenderTexture.active = source;
            readTexture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            readTexture.Apply(false, false);
        }
        finally {
            RenderTexture.active = previous;
        }

        Color32[] pixels = readTexture.GetPixels32();
        double rSum = 0.0;
        double gSum = 0.0;
        double bSum = 0.0;
        float min = float.PositiveInfinity;
        float max = float.NegativeInfinity;

        for (int i = 0; i < pixels.Length; i++) {
            Color32 pixel = pixels[i];
            float r = pixel.r / 255f;
            float g = pixel.g / 255f;
            float b = pixel.b / 255f;
            rSum += r;
            gSum += g;
            bSum += b;
            min = Mathf.Min(min, r, g, b);
            max = Mathf.Max(max, r, g, b);
        }

        double count = Math.Max(1, pixels.Length);
        float rMean = (float)(rSum / count);
        float gMean = (float)(gSum / count);
        float bMean = (float)(bSum / count);
        return new RobotViewInputChannelStats {
            label = label,
            width = width,
            height = height,
            channels = 3,
            min = min,
            max = max,
            mean = (float)((rSum + gSum + bSum) / (count * 3.0)),
            rMean = rMean,
            gMean = gMean,
            bMean = bMean,
            channel0Mean = rMean,
            channel1Mean = gMean,
            channel2Mean = bMean
        };
    }

    static RobotViewInputChannelStats CalculateTensorStats(Tensor<float> tensor, RobotViewSegmentationSentisConfig config, string label)
    {
        if (tensor == null) {
            return null;
        }

        Tensor<float> readableTensor = tensor.ReadbackAndClone() as Tensor<float>;
        if (readableTensor == null) {
            return null;
        }

        try {
            TensorShape shape = readableTensor.shape;
            int width = shape.rank >= 4 ? Mathf.Max(1, shape[3]) : 1;
            int height = shape.rank >= 4 ? Mathf.Max(1, shape[2]) : 1;
            int channels = shape.rank >= 4 ? Mathf.Max(1, shape[1]) : Mathf.Max(1, Math.Min(3, readableTensor.count));
            int sampledChannels = Mathf.Min(3, channels);
            double[] channelSums = new double[3];
            double totalSum = 0.0;
            int valueCount = 0;
            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;

            if (shape.rank >= 4) {
                for (int c = 0; c < sampledChannels; c++) {
                    for (int y = 0; y < height; y++) {
                        for (int x = 0; x < width; x++) {
                            float value = readableTensor[0, c, y, x];
                            channelSums[c] += value;
                            totalSum += value;
                            valueCount++;
                            min = Mathf.Min(min, value);
                            max = Mathf.Max(max, value);
                        }
                    }
                }
            } else {
                int count = Mathf.Min(readableTensor.count, 3);
                width = count;
                height = 1;
                channels = count;
                sampledChannels = count;
                for (int i = 0; i < count; i++) {
                    float value = readableTensor[i];
                    channelSums[i] += value;
                    totalSum += value;
                    valueCount++;
                    min = Mathf.Min(min, value);
                    max = Mathf.Max(max, value);
                }
            }

            double pixelsPerChannel = Math.Max(1, width * height);
            float c0 = (float)(channelSums[0] / pixelsPerChannel);
            float c1 = (float)(channelSums[1] / pixelsPerChannel);
            float c2 = (float)(channelSums[2] / pixelsPerChannel);
            bool isBgr = config != null && config.inputChannelOrder == RobotViewSegmentationSentisConfig.InputChannelOrder.BGR;

            return new RobotViewInputChannelStats {
                label = label,
                width = width,
                height = height,
                channels = channels,
                min = min,
                max = max,
                mean = valueCount > 0 ? (float)(totalSum / valueCount) : 0f,
                rMean = isBgr ? c2 : c0,
                gMean = c1,
                bMean = isBgr ? c0 : c2,
                channel0Mean = c0,
                channel1Mean = c1,
                channel2Mean = c2
            };
        }
        finally {
            readableTensor.Dispose();
        }
    }

    static string FormatInputDebugStats(RobotViewInputDebugStats stats)
    {
        if (stats == null) {
            return "[ONNX Input Stats] unavailable";
        }

        return
            "[ONNX Input Stats]\n" +
            FormatChannelStats("RenderTexture source", stats.sourceRenderTexture) + "\n" +
            FormatChannelStats("Prepared input texture", stats.preparedInputTexture) + "\n" +
            FormatChannelStats("Input tensor", stats.inputTensor);
    }

    static string FormatChannelStats(string title, RobotViewInputChannelStats stats)
    {
        if (stats == null) {
            return $"{title}: unavailable";
        }

        return $"{title} {stats.width}x{stats.height} " +
            $"min {stats.min:0.######}, max {stats.max:0.######}, mean {stats.mean:0.######}, " +
            $"R {stats.rMean:0.######}, G {stats.gMean:0.######}, B {stats.bMean:0.######}";
    }

    void RenderPreprocessedInput(RenderTexture sourceTexture, RenderTexture destination)
    {
        if (sourceTexture == null || destination == null) {
            return;
        }

        Material material = ResolvePreprocessMaterial();
        if (material == null || config == null) {
            if (sourceTexture != destination) {
                Graphics.Blit(sourceTexture, destination);
            }
            return;
        }

        ApplyPreprocessMaterialProperties(material);
        Graphics.Blit(sourceTexture, destination, material);
    }

    Material ResolvePreprocessMaterial()
    {
        if (preprocessMaterial != null) {
            return preprocessMaterial;
        }

        Shader shader = Shader.Find("Hidden/RobotViewOnnxInputPreprocess");
        if (shader == null) {
            return null;
        }

        preprocessMaterial = new Material(shader) {
            hideFlags = HideFlags.HideAndDontSave
        };
        return preprocessMaterial;
    }

    void ApplyPreprocessMaterialProperties(Material material)
    {
        Vector3 scale = Vector3.one;
        Vector3 bias = Vector3.zero;
        switch (config.inputValueMode) {
            case RobotViewSegmentationSentisConfig.InputValueMode.ZeroTo255:
                scale = Vector3.one * 255f;
                break;
            case RobotViewSegmentationSentisConfig.InputValueMode.ImageNet:
                Vector3 mean = config.imageNetMean;
                Vector3 std = new Vector3(
                    Mathf.Max(0.0001f, config.imageNetStd.x),
                    Mathf.Max(0.0001f, config.imageNetStd.y),
                    Mathf.Max(0.0001f, config.imageNetStd.z));
                scale = new Vector3(1f / std.x, 1f / std.y, 1f / std.z);
                bias = new Vector3(-mean.x / std.x, -mean.y / std.y, -mean.z / std.z);
                break;
            case RobotViewSegmentationSentisConfig.InputValueMode.MinusOneToOne:
                scale = Vector3.one * 2f;
                bias = Vector3.one * -1f;
                break;
        }

        material.SetVector("_InputScale", new Vector4(scale.x, scale.y, scale.z, 1f));
        material.SetVector("_InputBias", new Vector4(bias.x, bias.y, bias.z, 0f));
        material.SetFloat("_ConvertLinearToSrgb", config.convertLinearToSrgb ? 1f : 0f);
        material.SetFloat("_InputGamma", Mathf.Max(0.0001f, config.inputGamma));
        material.SetFloat("_InputContrast", Mathf.Max(0.0001f, config.inputContrast));
        material.SetFloat("_UseBgr", config.inputChannelOrder == RobotViewSegmentationSentisConfig.InputChannelOrder.BGR ? 1f : 0f);
        // 데이터 생성 카메라 모델(센서 노이즈 + 3×3 블러). σ 는 EvalSetCaptureRunner 와 같은 식(+3 EV 에서 2.5/255). V5 는 렌더에서 이미 적용
        float sigma = applyCaptureCameraModel && !CameraModelSettings.IsV5 ? 0.9f / 255f * Mathf.Pow(2f, Mathf.Max(CaptureExposure.CurrentEv, 0f) * 0.5f) : 0f;
        material.SetFloat("_SensorSigma", sigma);
        material.SetFloat("_NoiseSeed", (totalInferenceCount * 7919) % 10007);
    }

    void RenderRoiLetterboxedInput(RenderTexture sourceTexture, RenderTexture destination)
    {
        int destinationWidth = Mathf.Max(1, destination.width);
        int destinationHeight = Mathf.Max(1, destination.height);
        float topRemoveRatio = Mathf.Clamp01(config != null ? config.roiTopRemoveRatio : 0f);
        float roiHeight01 = Mathf.Max(0.0001f, 1f - topRemoveRatio);

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = destination;
        GL.Clear(true, true, Color.clear);
        RenderTexture.active = previous;
        Graphics.Blit(sourceTexture, destination, new Vector2(1f, roiHeight01), Vector2.zero);
    }

    void ContinueScheduledExecution()
    {
        using var scope = RuntimeHotspotProfiler.Measure("ONNX.ContinueScheduledExecution");

        if (scheduleIterator == null) {
            isExecuting = false;
            return;
        }

        bool hasMoreWork = false;
        double cpu0 = NowMs;
        tm.scheduleFrames++;
        try {
            do {
                hasMoreWork = scheduleIterator.MoveNext();
            } while (hasMoreWork && NowMs - cpu0 < scheduleBudgetMs);
        }
        catch (Exception exception) {
            RegisterRuntimeFailure("ONNX scheduled inference failed", exception, true);
            DisposeRuntimeObjects();
            nextInferenceTime = Time.time + Mathf.Max(0.2f, inferenceInterval);
            return;
        }

        tm.scheduleCpuMs += NowMs - cpu0;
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
        if (ctx == null) ctx = new InferCtx { id = ++LastCaptureId, generation = generation, tStart = tmStart };
        ctx.startTime = inferenceStartTime; ctx.gt = pendingGroundTruth;
        pendingSourceWidthForReadback  = sourceTexture != null ? sourceTexture.width  : runtimeInputResolution.x;
        pendingSourceHeightForReadback = sourceTexture != null ? sourceTexture.height : runtimeInputResolution.y;
        pendingGtForReadback           = pendingGroundTruth;
        pendingGroundTruth             = null;
        pendingInferenceStartForReadback = inferenceStartTime;
        ctx.srcW = pendingSourceWidthForReadback; ctx.srcH = pendingSourceHeightForReadback;

        // 비동기 readback 시작 — GPU 스톨 없음 (IsReadbackRequestDone() 폴링으로 완료 감지)
        tm.scheduleWallMs = NowMs - tmSchedStart;
        tmReadbackStart = NowMs; tmReadbackFrame = Time.frameCount;
        outputTensor.ReadbackRequest();
        pendingOutputTensor = outputTensor;
        isWaitingReadback   = true;
    }

    void CompleteInferenceReadback()
    {
        Tensor<float> outputTensor = pendingOutputTensor;
        tm.readbackWaitMs = NowMs - tmReadbackStart; tm.readbackFrames = Time.frameCount - tmReadbackFrame;
        double ts = NowMs;

        // ReadbackRequest() 완료 후 ReadbackAndClone() — AsyncGPUReadback이 이미 done이므로 GPU 스톨 없음
        Tensor<float> cpuTensor = outputTensor.ReadbackAndClone() as Tensor<float>;
        if (cpuTensor == null) {
            RegisterRuntimeFailure("ONNX readback clone 실패", null, true);
            return;
        }

        InferCtx c = ctx; ctx = null;
        // outputTensor(GPU)은 worker 소유 — Dispose 불필요
        if (threadedPostprocess && RobotViewSegmentationPostProcessor.CanUseThreaded(cpuTensor, config)) {
            var input = new RobotViewSegmentationPostProcessor.ThreadedInput {
                channels = cpuTensor.shape[1], height = cpuTensor.shape[2], width = cpuTensor.shape[3], config = config,
                result = new RobotViewSegmentationResult {
                    width = Mathf.Max(1, c.srcW), height = Mathf.Max(1, c.srcH),
                    modelType = config.modelType.ToString(), modelFileName = config.modelAsset != null ? config.modelAsset.name : string.Empty
                }
            };
            input.data = Rent(floatPool, cpuTensor.count);
            cpuTensor.AsReadOnlyNativeArray().CopyTo(input.data);
            cpuTensor.Dispose();
            int n = input.result.width * input.result.height;
            input.pixels = Rent(colorPool, n);
            Texture2D gtTex = c.gt != null ? c.gt.maskTexture : null;
            if (gtTex != null && gtTex.format == TextureFormat.RGBA32 && gtTex.width * gtTex.height == n) {
                input.gt = Rent(colorPool, n);
                gtTex.GetRawTextureData<Color32>().CopyTo(input.gt);
                input.hasGt = true;
            }
            tm.copyMs = NowMs - ts;
            c.tm = tm; c.tPostStart = NowMs;
            if (postWorker == null) postWorker = new SegmentationPostWorker();
            postWorker.Enqueue(new SegmentationPostWorker.Job { input = input, context = c });
            return;
        }

        tm.copyMs = NowMs - ts; ts = NowMs;
        RobotViewSegmentationResult parsed = RobotViewSegmentationPostProcessor.Parse(cpuTensor, config, c.srcW, c.srcH, c.gt);
        tm.postMs = NowMs - ts;
        cpuTensor.Dispose();
        c.tm = tm;
        ApplyParsedResult(parsed, c);
    }

    RenderTexture RentSynced(RenderTexture like)
    {
        while (syncedPool.Count > 0) {
            RenderTexture r = syncedPool.Pop();
            if (r != null && r.width == like.width && r.height == like.height) return r;
            if (r != null) { r.Release(); SafeDestroyObject(r); }
        }
        RenderTextureDescriptor d = like.descriptor; d.depthBufferBits = 0; d.msaaSamples = 1; d.useMipMap = false; d.mipCount = 1;
        var rt = new RenderTexture(d) { name = "RobotViewSyncedFrame", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        rt.Create();
        return rt;
    }

    // 작업 스레드가 끝낸 후처리 결과를 메인 스레드에서 반영
    void DrainPostResults()
    {
        if (postWorker == null) return;
        while (postWorker.TryDequeueDone(out SegmentationPostWorker.Job job)) {
            var c = (InferCtx)job.context;
            var input = job.input;
            Return(floatPool, input.data); Return(colorPool, input.gt);
            if (c.generation != generation || !inferenceEnabled) {   // 꺼졌다 켜진 동안의 결과는 버림
                Return(colorPool, input.pixels);
                if (c.synced != null) syncedPool.Push(c.synced);
                continue;
            }
            if (job.error != null) { Return(colorPool, input.pixels); RegisterRuntimeFailure("ONNX 후처리 실패", job.error, true); continue; }
            double ts = NowMs;
            RobotViewSegmentationPostProcessor.FinalizeThreaded(input);
            Return(colorPool, input.pixels);
            c.tm.postThreadMs = job.computeMs;
            c.tm.postWaitMs = ts - c.tPostStart;
            c.tm.postMs = NowMs - ts;   // 메인 스레드 몫(텍스처 생성)
            ApplyParsedResult(input.result, c);
        }
    }

    void ApplyParsedResult(RobotViewSegmentationResult parsed, InferCtx c)
    {
        double ts = NowMs;
        StageTimings rt = c.tm;   // 다음 추론이 이미 진행 중일 수 있어 공용 tm 을 쓰지 않는다
        latestGroundTruthForLatestResult = c.gt;
        LatestResultCaptureId = c.id;
        LatestResultViewProj = c.viewProj;
        if (c.synced != null) {
            if (LatestSyncedFrame != null) syncedPool.Push(LatestSyncedFrame);
            LatestSyncedFrame = c.synced;
        }

        if (parsed.metrics != null) {
            float elapsed = Mathf.Max(0.0001f, Time.realtimeSinceStartup - c.startTime);
            parsed.metrics.fps = 1f / elapsed;
            lastInferenceDurationMs = elapsed * 1000f;
            lastInferenceFps = parsed.metrics.fps;
        }

        UpdateLatestMaskSnapshot(parsed.maskTexture);
        ReplaceLatestResult(parsed);
        successfulInferenceCount++;
        if (parsed.HasLiquid) {
            rawLiquidDetectionCount++;
            bestRawLiquidConfidence = Mathf.Max(bestRawLiquidConfidence, parsed.confidence);
        }
        else {
            rawNoLiquidDetectionCount++;
        }
        // 최고 메트릭 스냅샷 갱신 (GT 메트릭이 있고 mIoU가 기존보다 높을 때)
        if (parsed.hasGroundTruthMetrics && parsed.metrics != null) {
            if (!hasBestMetrics || parsed.metrics.meanIou > bestMetrics.meanIou) {
                bestMetrics = parsed.metrics;
                hasBestMetrics = true;
            }
            // 누적 메트릭: GT에 액체가 있는 프레임만 합산
            // (액체 없는 탐색 프레임은 제외 → 공정한 발표용 수치)
            bool gtHasLiquid = parsed.metrics.groundTruthLiquidPixelRatio > 0f;
            if (gtHasLiquid) {
                accumulatedTp += parsed.metrics.truePositivePixels;
                accumulatedFp += parsed.metrics.falsePositivePixels;
                accumulatedFn += parsed.metrics.falseNegativePixels;
                accumulatedMetricsFrameCount++;
            }
            // 오탐률 계산: GT가 있는 프레임 중 실제 액체 없는 프레임에서의 탐지 여부
            // groundTruthLiquidPixelRatio == 0 이면 카메라 시야에 액체가 없는 프레임
            if (!gtHasLiquid) {
                noLiquidFrames++;
                if (parsed.HasLiquid) falsePositiveFrames++;
            }

            // GT 기반 탐지 이벤트 카운팅
            // 조건: GT 있고, 실제 액체 있고, ONNX 탐지하고, recall 기준 이상
            float recallThreshold = config != null ? config.minGroundTruthCoverageRatio : 0.15f;
            bool isGtDetectionSuccess = gtHasLiquid
                && parsed.HasLiquid
                && parsed.metrics.recall >= recallThreshold;

            if (isGtDetectionSuccess) {
                if (!hasFirstGtDetection) {
                    hasFirstGtDetection = true;
                    firstGtDetectionRealtime = Time.realtimeSinceStartup;
                }
                if (!lastFrameWasGtDetection) {
                    // Rising edge: 새 탐지 이벤트 시작
                    gtDetectionEventCount++;
                    gtDetectionEventStartTime = Time.realtimeSinceStartup;
                }
                lastFrameWasGtDetection = true;
            } else {
                if (lastFrameWasGtDetection) {
                    // Falling edge: 이벤트 종료, 지속 시간 누적
                    gtDetectionTotalDuration += Time.realtimeSinceStartup - gtDetectionEventStartTime;
                }
                lastFrameWasGtDetection = false;
            }
        }

        lastCompletedRealtime = Time.realtimeSinceStartup;
        SetRuntimeStatus(parsed.HasLiquid ? "Inference OK: liquid" : "Inference OK: no liquid");

        if (diagnosticLogging) {
            float thresh = config != null ? config.probabilityThreshold : -1f;
            float minPx  = config != null ? config.minLiquidPixelRatio  : -1f;
            Debug.Log($"[ONNX] 추론#{totalInferenceCount} conf={parsed.confidence:F3}(thresh={thresh:F3}) rawRatio={parsed.rawLiquidPixelRatio:F5}(minPx={minPx:F5}) liquid={parsed.HasLiquid} reject={parsed.rawRejectionReason} | 누적: 액체={rawLiquidDetectionCount} 없음={rawNoLiquidDetectionCount}");
        }

        if (diagnosticLogging && config != null && (config.computeGroundTruthMetrics || config.requireGroundTruthCoverage)) {
            float recall = parsed.metrics != null ? parsed.metrics.recall : -1f;
            float gtRatio = parsed.metrics != null ? parsed.metrics.groundTruthLiquidPixelRatio : -1f;
            float predRatio = parsed.metrics != null ? parsed.metrics.predictedLiquidPixelRatio : -1f;
            bool hasGtTexture = latestGroundTruthForLatestResult != null && latestGroundTruthForLatestResult.maskTexture != null;
            int gtMaskPixels = hasGtTexture ? CountVisiblePixels(latestGroundTruthForLatestResult.maskTexture) : 0;
            Debug.Log(
                $"[ONNX][GT] hasGT={parsed.hasGroundTruthMetrics} requireGT={config.requireGroundTruthCoverage} " +
                $"detected={parsed.isDetected} status={parsed.detectionStatus} recall={recall:F3}/{config.minGroundTruthCoverageRatio:F3} " +
                $"gtRatio={gtRatio:F5} predRatio={predRatio:F5} gtMaskPixels={gtMaskPixels} gtTexture={hasGtTexture}");
        }

        if (verboseLogging) {
            Debug.Log($"{name}: segmentation updated ({parsed.modelType}, mask={parsed.width}x{parsed.height}, mIoU={parsed.metrics.meanIou:0.###}).");
        }

        rt.applyMs = NowMs - ts; ts = NowMs;
        rt.totalMs = NowMs - c.tStart;
        LastTimings = rt;
        SegmentationUpdated?.Invoke(latestResult);
        rt.eventMs = NowMs - ts;
        LastTimings = rt;
    }

    RenderTexture ResolveSourceTexture()
    {
        if (useExternalSourceTexture && externalSourceTexture != null)
            return externalSourceTexture;

        if (robotDownCamera == null) {
            robotDownCamera = GetComponent<RobotDownCameraController>();
        }

        return robotDownCamera != null ? robotDownCamera.targetTexture : null;
    }

    static int CountVisiblePixels(Texture2D texture)
    {
        if (texture == null)
            return 0;

        if (texture.format == TextureFormat.RGBA32) {
            var pixels = texture.GetRawTextureData<Color32>();
            int count = 0;
            for (int i = 0; i < pixels.Length; i++) {
                if (pixels[i].a > 0)
                    count++;
            }
            return count;
        }

        var pixelsFallback = texture.GetPixels32();
        int countFallback = 0;
        for (int i = 0; i < pixelsFallback.Length; i++) {
            if (pixelsFallback[i].a > 0)
                countFallback++;
        }
        return countFallback;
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
            SafeDestroyObject(latestResult.maskTexture);
        }
        if (latestResult != null && latestResult.rawCandidateMaskTexture != null) {
            SafeDestroyObject(latestResult.rawCandidateMaskTexture);
        }

        latestResult = result;
    }

    void UpdateLatestMaskSnapshot(Texture2D source)
    {
        if (source == null) {
            if (latestResultMaskSnapshot != null) {
                SafeDestroyObject(latestResultMaskSnapshot);
                latestResultMaskSnapshot = null;
            }
            return;
        }

        // 크기/포맷이 다를 때만 재생성 (매번 new 방지)
        if (latestResultMaskSnapshot == null
            || latestResultMaskSnapshot.width  != source.width
            || latestResultMaskSnapshot.height != source.height
            || latestResultMaskSnapshot.format != source.format) {
            if (latestResultMaskSnapshot != null) {
                SafeDestroyObject(latestResultMaskSnapshot);
            }
            latestResultMaskSnapshot = new Texture2D(source.width, source.height, source.format, false, false);
            latestResultMaskSnapshot.name = "RobotViewSegmentationMaskSnapshot";
            latestResultMaskSnapshot.wrapMode = TextureWrapMode.Clamp;
            latestResultMaskSnapshot.filterMode = FilterMode.Point;
        }

        // GetRawTextureData: NativeArray 뷰 반환 (힙 할당 없음)
        latestResultMaskSnapshot.LoadRawTextureData(source.GetRawTextureData<byte>());
        latestResultMaskSnapshot.Apply(false, false);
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
        groundTruthAnalyzer?.Dispose();
        groundTruthAnalyzer = null;
        ReplaceLatestResult(null);
    }

    void DisposeRuntimeObjects()
    {
        isExecuting = false;
        scheduleIterator = null;
        isWaitingReadback = false;
        pendingOutputTensor = null;
        pendingGtForReadback = null;
        pendingGroundTruth = null;
        generation++;
        ctx = null;
        if (postWorker != null) { postWorker.Dispose(); postWorker = null; }
        if (LatestSyncedFrame != null) { syncedPool.Push(LatestSyncedFrame); LatestSyncedFrame = null; }
        while (syncedPool.Count > 0) { RenderTexture r = syncedPool.Pop(); if (r != null) { r.Release(); SafeDestroyObject(r); } }
        groundTruthAnalyzer?.Dispose();
        groundTruthAnalyzer = new RobotViewGroundTruthAnalyzer();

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
            SafeDestroyObject(resizedInputTexture);
            resizedInputTexture = null;
        }

        if (preparedInputTexture != null) {
            preparedInputTexture.Release();
            SafeDestroyObject(preparedInputTexture);
            preparedInputTexture = null;
        }

        if (inputStatsReadTexture != null) {
            SafeDestroyObject(inputStatsReadTexture);
            inputStatsReadTexture = null;
        }

        if (tensorInputReadTexture != null) {
            SafeDestroyObject(tensorInputReadTexture);
            tensorInputReadTexture = null;
        }

        inputTensorBuffer = null;

        if (preprocessMaterial != null) {
            SafeDestroyObject(preprocessMaterial);
            preprocessMaterial = null;
        }

        latestGroundTruthForLatestResult = null;
        if (latestResultMaskSnapshot != null) {
            SafeDestroyObject(latestResultMaskSnapshot);
            latestResultMaskSnapshot = null;
        }

        ReplaceLatestResult(null);
    }

    static void SafeDestroyObject(UnityEngine.Object target)
    {
        if (target == null) {
            return;
        }

        if (Application.isPlaying) {
            UnityEngine.Object.Destroy(target);
        }
        else {
            UnityEngine.Object.DestroyImmediate(target);
        }
    }

    static RenderTextureFormat ResolveModelInputTextureFormat()
    {
        if (SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat)) {
            return RenderTextureFormat.ARGBFloat;
        }

        if (SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)) {
            return RenderTextureFormat.ARGBHalf;
        }

        return RenderTextureFormat.ARGB32;
    }
}
