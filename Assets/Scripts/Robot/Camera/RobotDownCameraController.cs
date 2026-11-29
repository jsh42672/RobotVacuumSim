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

    [Header("Live Drive (주행 중)")]
    [Tooltip("주행 시작 때 노출을 캡처(학습 데이터) 기준에 1회 맞춤")]
    public bool calibrateExposureOnDriveStart = true;
    [Tooltip("주행 중 로봇 시점을 매 프레임 렌더(추론 주기와 별개)")]
    public bool liveDisplayDuringDrive = true;
    [Tooltip("주행 중 자동 노출(캡처의 자세별 자동 노출과 같은 목표·범위)")]
    public bool autoExposureDuringDrive = true;
    /// <summary>주행 중 매 프레임 렌더가 켜져 있는지</summary>
    public bool LiveDisplayActive { get; private set; }

    /// <summary>주행 시작(SimulationManager 가 호출). 데이터 캡처 경로에서는 호출되지 않는다</summary>
    public void BeginLiveDrive()
    {
        if (!Application.isPlaying) return;
        // 노출 보정은 데이터 생성처럼 밝은 기준 조명에서 잰 뒤 시작 화면 조명(어두움·로봇 라이트)으로 되돌림
        if (calibrateExposureOnDriveStart) LiveLightingModel.CalibrateUnderReference(() => LiveExposureCalibrator.Calibrate(this));
        else LiveLightingModel.Reapply();
        LiveExposureCalibrator.ResetAuto();
        LiveDisplayActive = liveDisplayDuringDrive;
        driveActive = true;
    }

    bool driveActive;
    float nextSensorTime;
    public void EndLiveDrive()
    {
        LiveDisplayActive = false;
        driveActive = false;
        LiveExposureCalibrator.ResetAuto();
    }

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
        if (!Application.isPlaying || !idleRenderWhenNoInference || renderHz <= 0f || LiveDisplayActive) return;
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
        if (alignEveryFrame) {
            if (driveTransformFromPoseFields) {
                ApplyPoseFieldsToTransform();
            }
            else {
                CaptureCurrentTransformPose();
            }
        }

        // 이 프레임에 추론이 이미 렌더했으면 그대로 쓴다
        if (LiveDisplayActive && Application.isPlaying && LastRenderFrame != Time.frameCount) RenderNow();
        if (driveActive && autoExposureDuringDrive && Application.isPlaying) LiveExposureCalibrator.AutoStep(targetTexture);
        if (driveActive && Application.isPlaying && Time.unscaledTime >= nextSensorTime)
        {
            nextSensorTime = Time.unscaledTime + 1f;   // 로봇 조도 센서(라이트 자동 켜기) 1초 주기
            LiveLightingModel.UpdateSensor();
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

    // 씬(방)이 로드·해제된 프레임에는 수동 렌더를 건너뛴다.
    // 그 프레임의 Camera.Render 컬링 결과에는 방금 사라진 방의 반사 프로브가 남아 있어
    // URP ReflectionProbeManager 가 NullReference 를 내고, 다음 프레임 조명 작업까지 깨진다
    static int sceneChangeFrame = -1;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void WatchSceneChanges()
    {
        sceneChangeFrame = -1;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= OnSceneUnloaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneUnloaded += OnSceneUnloaded;
    }
    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => sceneChangeFrame = Time.frameCount;
    static void OnSceneUnloaded(UnityEngine.SceneManagement.Scene s) => sceneChangeFrame = Time.frameCount;

    public bool RenderNow()
    {
        if (Application.isPlaying && sceneChangeFrame == Time.frameCount) return false;
        if (captureCamera == null) {
            captureCamera = GetComponent<Camera>();
        }

        if (captureCamera == null || targetTexture == null) {
            return false;
        }

        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        bool v5 = CameraModelSettings.IsV5 && EnsureV5Targets();
        if (!v5) RestoreV4Target();
        captureCamera.targetTexture = v5 ? v5Hdr : targetTexture;
        var refl = usePlanarReflection ? planarReflection : null;
        if (refl != null) refl.Begin(captureCamera);
        try { captureCamera.Render(); }
        finally { if (refl != null) refl.End(); }
        if (v5)
        {
            // V5: HDR(노출·ACES 적용) → 노이즈·블러 → sRGB 8bit (화면 표시·추론·GT 가 모두 이 결과를 씀)
            v5Material.SetFloat("_SensorSigma", CameraModelSettings.SuppressNoise ? 0f : 0.9f / 255f * Mathf.Pow(2f, Mathf.Max(CaptureExposure.CurrentEv, 0f) * 0.5f));
            v5Material.SetFloat("_NoiseSeed", (RenderCount * 7919) % 10007);
            var noisy = RenderTexture.GetTemporary(v5Hdr.width, v5Hdr.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            noisy.filterMode = FilterMode.Point;
            Graphics.Blit(v5Hdr, noisy, v5Material, 0);       // 노이즈(픽셀당 1회)
            Graphics.Blit(noisy, targetTexture, v5Material, 1); // 3×3 블러 → sRGB 8bit
            RenderTexture.ReleaseTemporary(noisy);
        }
        ApplyRenderScheduling();
        lastRenderTime = Time.unscaledTime;
        TotalRenderCpuMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        RenderCount++;
        LastRenderFrame = Time.frameCount;
        return true;
    }

    // ── 카메라 모델 V5 (CameraModelSettings) ──
    RenderTexture v4Target, v5Hdr, v5Out;
    Material v5Material;

    bool EnsureV5Targets()
    {
        if (targetTexture == null) return false;
        if (v5Material == null)
        {
            var sh = Shader.Find("Hidden/RobotCameraModelV5");
            if (sh == null) { Debug.LogWarning("[RobotCamera] V5 셰이더 없음 → V4"); return false; }
            v5Material = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        }
        if (targetTexture == v5Out && v5Hdr != null && v5Hdr.width == v5Out.width) return true;
        if (targetTexture != v5Out) v4Target = targetTexture;
        int w = v4Target.width, h = v4Target.height, aa = Mathf.Max(1, v4Target.antiAliasing);
        if (v5Hdr == null || v5Hdr.width != w || v5Hdr.antiAliasing != aa)
        {
            if (v5Hdr != null) { v5Hdr.Release(); Destroy(v5Hdr); }
            v5Hdr = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = name + "_V5Hdr", antiAliasing = aa };
            v5Hdr.Create();
        }
        if (v5Out == null || v5Out.width != w)
        {
            if (v5Out != null) { v5Out.Release(); Destroy(v5Out); }
            v5Out = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                { name = name + "_V5Out", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            v5Out.Create();
        }
        targetTexture = v5Out;
        return true;
    }

    void RestoreV4Target()
    {
        if (v4Target != null && targetTexture == v5Out) targetTexture = v4Target;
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
