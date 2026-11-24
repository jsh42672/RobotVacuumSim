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

    void Awake()
    {
        if (autoCreateDisplayTexture && targetTexture == null)
        {
            int res = Mathf.Max(64, displayTextureResolution);
            targetTexture = new RenderTexture(res, res, 24, RenderTextureFormat.ARGB32);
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

        bool needsNewTexture = targetTexture == null
            || targetTexture.width != res
            || targetTexture.height != res;
        if (needsNewTexture) {
            RenderTexture previous = targetTexture;
            bool releasePrevious = ownsTargetTexture;
            targetTexture = new RenderTexture(res, res, 24, RenderTextureFormat.ARGB32) {
                name = name + "_DisplayRT_" + res,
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
        captureCamera.Render();
        ApplyRenderScheduling();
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
