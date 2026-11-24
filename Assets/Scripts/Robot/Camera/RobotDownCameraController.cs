using UnityEngine;

[RequireComponent(typeof(Camera))]
public class RobotDownCameraController : MonoBehaviour
{
    public Camera CaptureCamera => captureCamera != null ? captureCamera : GetComponent<Camera>();
    public RenderTexture targetTexture;

    [Header("Display Texture")]
    public int displayTextureResolution = 1024;
    public bool autoCreateDisplayTexture = true;

    [Header("Render Scheduling")]
    [Tooltip("Disable Unity's automatic per-frame render in play mode. Inference and capture code can still render this camera explicitly.")]
    public bool manualRenderOnlyInPlayMode = true;
    [Tooltip("로봇 카메라 렌더 주기(Hz). 같은 오브젝트의 디텍터 추론 간격을 1/renderHz 로 맞추고, " +
             "추론이 꺼져 있어도 화면 표시용으로 이 주기로만 렌더한다.")]
    public float renderHz = 4f;
    public bool syncInferenceInterval = true;
    public bool idleRenderWhenNoInference = true;

    [Header("Quality Preset")]
    [Tooltip("Realtime: 시연(60fps 목표) / Offline: 데이터 생성(AA 최대, 반사 RT 1024, 속도 무관)")]
    public RenderQualityPreset qualityPreset = RenderQualityPreset.Realtime;
    [Tooltip("표시 RT MSAA 샘플 수 (품질 프리셋이 설정)")]
    public int msaaSamples = 1;

    [Header("Planar Reflection")]
    [Tooltip("로봇 카메라 렌더 직전에만 공유 바닥 Planar Reflection 렌더 (액체 셰이더가 사용)")]
    public bool usePlanarReflection = true;
    public FloorPlanarReflection planarReflection;

    public bool alignEveryFrame = true;
    public bool driveTransformFromPoseFields = false;
    public bool useCenteredDebugPose = false;

    [Header("Pose")]
    public Vector3 localOffset = new Vector3(0f, 0.11f, 0.17f);
    public Vector3 localEulerAngles = new Vector3(45f, 0f, 0f);

    [Header("Projection")]
    public bool useOrthographic = false;
    public float orthographicSize = 0.45f;
    public float fieldOfView = 68f;
    public float nearClipPlane = 0.01f;
    public float farClipPlane = 20f;
    public LayerMask cullingMask = ~0;
    public CameraClearFlags clearFlags = CameraClearFlags.SolidColor;
    public Color backgroundColor = Color.black;

    private Camera captureCamera;
    private AudioListener audioListener;
    private bool ownsTargetTexture;

    void Start()
    {
        if (!Application.isPlaying) return;
        CaptureExposure.Set(0f);   // 기준 노출 보정(BaseEv) — 시뮬레이션·캡처 공통
        if (usePlanarReflection && planarReflection == null)
        {
            planarReflection = GetComponent<FloorPlanarReflection>();
            if (planarReflection == null) planarReflection = gameObject.AddComponent<FloorPlanarReflection>();
        }
        if (syncInferenceInterval && renderHz > 0f && TryGetComponent(out RobotViewSegmentationSentisDetector det))
            det.inferenceInterval = 1f / renderHz;
    }

    void Update()
    {
        // 추론이 렌더하지 않는 동안(추론 꺼짐 등)에도 화면 표시용으로 renderHz 주기만 렌더
        if (!Application.isPlaying || !idleRenderWhenNoInference || renderHz <= 0f) return;
        if (Time.unscaledTime - lastRenderTime >= 1f / renderHz * 1.5f) RenderNow();
    }

    float lastRenderTime = -999f;

    void Awake()
    {
        if (autoCreateDisplayTexture && targetTexture == null)
        {
            int res = Mathf.Max(64, displayTextureResolution);
            targetTexture = new RenderTexture(res, res, 24, RenderTextureFormat.ARGB32);
            targetTexture.antiAliasing = Mathf.Max(1, msaaSamples);
            targetTexture.name = name + "_DisplayRT";
            targetTexture.Create();
            ownsTargetTexture = true;
        }
        ApplySettings();
    }

    public void ApplyDisplayTextureResolution(int resolution)
    {
        int res = Mathf.Clamp(resolution, 64, 4096);
        displayTextureResolution = res;

        int aa = Mathf.Max(1, msaaSamples);
        bool needsNewTexture = targetTexture == null
            || targetTexture.width != res
            || targetTexture.height != res
            || targetTexture.antiAliasing != aa;
        if (needsNewTexture) {
            RenderTexture previous = targetTexture;
            bool releasePrevious = ownsTargetTexture;
            targetTexture = new RenderTexture(res, res, 24, RenderTextureFormat.ARGB32) {
                name = name + "_DisplayRT_" + res,
                antiAliasing = aa,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            targetTexture.Create();
            ownsTargetTexture = true;

            if (previous != null && releasePrevious) {
                if (captureCamera != null && captureCamera.targetTexture == previous) {
                    captureCamera.targetTexture = null;
                }
                previous.Release();
                Destroy(previous);
            }
        }

        ApplySettings();
    }

    /// <summary>
    /// 품질 프리셋 적용. Offline = MSAA 8x + SMAA High + 반사 RT 1024 (EvalSetCaptureRunner 사용).
    /// Realtime = MSAA 없음, AA 없음, 반사 RT 512.
    /// </summary>
    public void ApplyQualityPreset(RenderQualityPreset preset)
    {
        qualityPreset = preset;
        bool offline = preset == RenderQualityPreset.Offline;
        msaaSamples = offline ? 8 : 1;
        if (captureCamera == null) captureCamera = GetComponent<Camera>();
        var data = captureCamera != null ? captureCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() : null;
        if (data != null)
        {
            data.antialiasing = offline ? UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing
                                        : UnityEngine.Rendering.Universal.AntialiasingMode.None;
            data.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
        }
        if (planarReflection == null) planarReflection = GetComponent<FloorPlanarReflection>();
        if (planarReflection != null) planarReflection.resolution = offline ? 1024 : 512;
        ApplyDisplayTextureResolution(targetTexture != null ? targetTexture.width : displayTextureResolution);
    }

    void LateUpdate()
    {
        if (!alignEveryFrame) {
            return;
        }

        if (driveTransformFromPoseFields) {
            ApplyPoseFieldsToTransform();
        }
        else {
            CaptureCurrentTransformPose();
        }
    }

    void OnValidate()
    {
        if (Application.isPlaying || Application.isBatchMode) {
            return;
        }

        ApplySettings();
    }

    [ContextMenu("Apply Camera Settings")]
    public void ApplySettings()
    {
        if (captureCamera == null) {
            captureCamera = GetComponent<Camera>();
        }

        if (audioListener == null) {
            audioListener = GetComponent<AudioListener>();
        }

        if (driveTransformFromPoseFields) {
            NormalizePoseIfNeeded();
            ApplyPoseFieldsToTransform();
        }
        else {
            CaptureCurrentTransformPose();
        }

        if (targetTexture == null && captureCamera != null) {
            targetTexture = captureCamera.targetTexture;
        }

        if (captureCamera == null) {
            return;
        }

        captureCamera.targetTexture = targetTexture;
        captureCamera.clearFlags = clearFlags;
        captureCamera.backgroundColor = backgroundColor;
        captureCamera.cullingMask = cullingMask;
        captureCamera.nearClipPlane = nearClipPlane;
        captureCamera.farClipPlane = farClipPlane;
        captureCamera.orthographic = useOrthographic;
        captureCamera.orthographicSize = orthographicSize;
        captureCamera.fieldOfView = fieldOfView;
        captureCamera.depth = 0f;
        captureCamera.aspect = targetTexture != null
            ? targetTexture.width / Mathf.Max(1f, targetTexture.height)
            : 1f;

        if (audioListener != null) {
            audioListener.enabled = false;
        }

        ApplyRenderScheduling();
    }

    // ── 렌더 비용 통계 (벤치마크용) ─────────────────────────────────────
    public static int   RenderCount   { get; private set; }
    public static double TotalRenderCpuMs { get; private set; }
    public static int   LastRenderFrame { get; private set; } = -1;
    public static void ResetRenderStats() { RenderCount = 0; TotalRenderCpuMs = 0; }

    public bool RenderNow()
    {
        if (captureCamera == null) {
            captureCamera = GetComponent<Camera>();
        }

        if (captureCamera == null || targetTexture == null) {
            return false;
        }

        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        captureCamera.targetTexture = targetTexture;
        var refl = usePlanarReflection ? planarReflection : null;
        if (refl != null) refl.Begin(captureCamera);
        try { captureCamera.Render(); }
        finally { if (refl != null) refl.End(); }
        ApplyRenderScheduling();
        lastRenderTime = Time.unscaledTime;
        TotalRenderCpuMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        RenderCount++;
        LastRenderFrame = Time.frameCount;
        return true;
    }

    void ApplyRenderScheduling()
    {
        if (captureCamera == null || targetTexture == null) {
            return;
        }

        if (Application.isPlaying && manualRenderOnlyInPlayMode) {
            captureCamera.enabled = false;
        }
    }

    void NormalizePoseIfNeeded()
    {
        if (!useCenteredDebugPose) {
            return;
        }

        localOffset = new Vector3(0f, 0.11f, 0.17f);
        localEulerAngles = new Vector3(45f, 0f, 0f);
    }

    [ContextMenu("Capture Current Transform Pose")]
    void CaptureCurrentTransformPose()
    {
        localOffset = transform.localPosition;
        localEulerAngles = transform.localEulerAngles;
    }

    [ContextMenu("Apply Pose Fields To Transform")]
    void ApplyPoseFieldsToTransform()
    {
        transform.localPosition = localOffset;
        transform.localEulerAngles = localEulerAngles;
    }
}

public enum RenderQualityPreset { Realtime, Offline }
