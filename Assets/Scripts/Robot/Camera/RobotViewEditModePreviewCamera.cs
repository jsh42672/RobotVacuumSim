using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(Camera))]
[AddComponentMenu("RobotVacuumSim/Robot/Robot View Edit Mode Preview Camera")]
public sealed class RobotViewEditModePreviewCamera : MonoBehaviour
{
    [Header("Preview")]
    public bool previewInEditMode = true;
    public RobotDownCameraController robotDownCamera;
    public float previewDepth = 50f;

    [Header("Source Sync")]
    public bool applyRobotCameraSettingsBeforeSync = true;
    public bool copyProjection = true;
    public bool copyClearAndCulling = true;
    public bool copyTargetTextureAspect = true;

    private Camera previewCamera;
    private AudioListener previewAudioListener;

    private void OnEnable()
    {
        RefreshPreview();
    }

    private void Update()
    {
        RefreshPreview();
    }

    private void LateUpdate()
    {
        RefreshPreview();
    }

    private void OnValidate()
    {
        if (previewDepth < -100f) {
            previewDepth = -100f;
        }

        RefreshPreview();
    }

    [ContextMenu("Refresh Preview Now")]
    public void RefreshPreview()
    {
        CacheComponents();

        if (Application.isBatchMode) {
            if (previewCamera != null) {
                previewCamera.enabled = false;
                previewCamera.targetTexture = null;
            }

            if (previewAudioListener != null) {
                previewAudioListener.enabled = false;
            }

            return;
        }

        bool shouldPreview = !Application.isPlaying && previewInEditMode;
        if (previewCamera != null) {
            previewCamera.enabled = shouldPreview;
            previewCamera.targetTexture = null;
        }

        if (previewAudioListener != null) {
            previewAudioListener.enabled = false;
        }

        if (!shouldPreview) {
            return;
        }

        RobotDownCameraController sourceController = ResolveRobotDownCamera();
        if (sourceController == null) {
            return;
        }

        if (applyRobotCameraSettingsBeforeSync) {
            sourceController.ApplySettings();
        }

        Camera sourceCamera = sourceController.CaptureCamera;
        if (sourceCamera == null || previewCamera == null) {
            return;
        }

        transform.SetPositionAndRotation(sourceCamera.transform.position, sourceCamera.transform.rotation);
        transform.localScale = Vector3.one;

        if (copyProjection) {
            previewCamera.orthographic = sourceCamera.orthographic;
            previewCamera.orthographicSize = sourceCamera.orthographicSize;
            previewCamera.fieldOfView = sourceCamera.fieldOfView;
            previewCamera.nearClipPlane = sourceCamera.nearClipPlane;
            previewCamera.farClipPlane = sourceCamera.farClipPlane;
            previewCamera.lensShift = sourceCamera.lensShift;
            previewCamera.sensorSize = sourceCamera.sensorSize;

            if (copyTargetTextureAspect && sourceController.targetTexture != null) {
                previewCamera.aspect = sourceController.targetTexture.width /
                    Mathf.Max(1f, sourceController.targetTexture.height);
            }
        }

        if (copyClearAndCulling) {
            previewCamera.clearFlags = sourceCamera.clearFlags;
            previewCamera.backgroundColor = sourceCamera.backgroundColor;
            previewCamera.cullingMask = sourceCamera.cullingMask;
            previewCamera.allowHDR = sourceCamera.allowHDR;
            previewCamera.allowMSAA = sourceCamera.allowMSAA;
        }

        previewCamera.depth = previewDepth;
        previewCamera.rect = new Rect(0f, 0f, 1f, 1f);
        previewCamera.enabled = true;
    }

    private void CacheComponents()
    {
        if (previewCamera == null) {
            previewCamera = GetComponent<Camera>();
        }

        if (previewAudioListener == null) {
            previewAudioListener = GetComponent<AudioListener>();
        }
    }

    private RobotDownCameraController ResolveRobotDownCamera()
    {
        if (robotDownCamera != null) {
            return robotDownCamera;
        }

        robotDownCamera = FindAnyObjectByType<RobotDownCameraController>();
        return robotDownCamera;
    }
}
