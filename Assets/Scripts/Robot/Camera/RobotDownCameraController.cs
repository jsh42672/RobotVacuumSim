using UnityEngine;

[RequireComponent(typeof(Camera))]
public class RobotDownCameraController : MonoBehaviour
{
    public Camera CaptureCamera => captureCamera != null ? captureCamera : GetComponent<Camera>();
    public RenderTexture targetTexture;
    public bool alignEveryFrame = true;
    public bool driveTransformFromPoseFields = false;
    public bool useCenteredDebugPose = false;

    [Header("Pose")]
    public Vector3 localOffset = new Vector3(0f, 0.11f, 0.17f);
    public Vector3 localEulerAngles = new Vector3(28f, 0f, 0f);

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

    void Awake()
    {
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
    }

    void NormalizePoseIfNeeded()
    {
        if (!useCenteredDebugPose) {
            return;
        }

        localOffset = new Vector3(0f, 0.11f, 0.17f);
        localEulerAngles = new Vector3(28f, 0f, 0f);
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
