using UnityEngine;
#if UNITY_RENDER_PIPELINE_UNIVERSAL
using UnityEngine.Rendering.Universal;
#endif

/// <summary>
/// Display 0에 렌더하는 카메라가 하나도 없으면 빌드 플레이어가
/// "Display 1 / No cameras rendering" 오버레이를 띄운다.
/// 메인 카메라는 완전히 비활성화하고, 필요할 때만 초경량 더미 카메라를 생성해 오버레이만 막는다.
/// </summary>
[DisallowMultipleComponent]
public class DisableMainCameraAtRuntime : MonoBehaviour
{
    Camera selfCamera;
    Camera dummyDisplayCamera;
    GameObject dummyDisplayCameraObject;

    void Awake()
    {
        if (!Application.isPlaying) return;

        selfCamera = GetComponent<Camera>();
        RefreshRuntimeCameraState();
    }

    void OnEnable()
    {
        if (!Application.isPlaying) return;

        selfCamera ??= GetComponent<Camera>();
        RefreshRuntimeCameraState();
    }

    void LateUpdate()
    {
        if (!Application.isPlaying) return;
        RefreshRuntimeCameraState();
    }

    void OnDisable()
    {
        if (!Application.isPlaying) return;
        DestroyDummyDisplayCamera();
    }

    void OnDestroy()
    {
        if (!Application.isPlaying) return;
        DestroyDummyDisplayCamera();
    }

    void RefreshRuntimeCameraState()
    {
        bool needsFallbackDisplayCamera = !HasOtherDisplayCamera();

        if (selfCamera != null && selfCamera.enabled) {
            selfCamera.enabled = false;
        }

        if (needsFallbackDisplayCamera) {
            EnsureDummyDisplayCamera();
        }
        else {
            DestroyDummyDisplayCamera();
        }
    }

    bool HasOtherDisplayCamera()
    {
        Camera[] cameras = Camera.allCameras;
        for (int i = 0; i < cameras.Length; i++) {
            Camera cam = cameras[i];
            if (cam == null || cam == selfCamera || cam == dummyDisplayCamera) continue;
            if (!cam.enabled || !cam.gameObject.activeInHierarchy) continue;
            if (cam.targetTexture != null) continue;
            if (cam.targetDisplay != 0) continue;
            return true;
        }

        return false;
    }

    void EnsureDummyDisplayCamera()
    {
        if (dummyDisplayCameraObject == null) {
            dummyDisplayCameraObject = new GameObject("RuntimeDummyDisplayCamera");
            dummyDisplayCameraObject.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(dummyDisplayCameraObject);
            dummyDisplayCamera = dummyDisplayCameraObject.AddComponent<Camera>();
#if UNITY_RENDER_PIPELINE_UNIVERSAL
            var urpData = dummyDisplayCameraObject.AddComponent<UniversalAdditionalCameraData>();
            urpData.renderPostProcessing = false;
            urpData.requiresColorOption = CameraOverrideOption.Off;
            urpData.requiresDepthOption = CameraOverrideOption.Off;
            urpData.renderShadows = false;
#endif
        }

        if (dummyDisplayCamera == null) {
            dummyDisplayCamera = dummyDisplayCameraObject.GetComponent<Camera>();
            if (dummyDisplayCamera == null) {
                dummyDisplayCamera = dummyDisplayCameraObject.AddComponent<Camera>();
            }
        }

        dummyDisplayCameraObject.transform.SetPositionAndRotation(
            new Vector3(0f, -10000f, 0f),
            Quaternion.identity);

        dummyDisplayCamera.enabled = true;
        dummyDisplayCamera.targetDisplay = 0;
        dummyDisplayCamera.targetTexture = null;
        dummyDisplayCamera.clearFlags = CameraClearFlags.SolidColor;
        dummyDisplayCamera.backgroundColor = Color.black;
        dummyDisplayCamera.cullingMask = 0;
        dummyDisplayCamera.orthographic = true;
        dummyDisplayCamera.orthographicSize = 0.5f;
        dummyDisplayCamera.nearClipPlane = 0.3f;
        dummyDisplayCamera.farClipPlane = 0.31f;
        dummyDisplayCamera.depth = -100f;
        dummyDisplayCamera.allowHDR = false;
        dummyDisplayCamera.allowMSAA = false;
        dummyDisplayCamera.useOcclusionCulling = false;
        dummyDisplayCamera.forceIntoRenderTexture = false;
    }

    void DestroyDummyDisplayCamera()
    {
        if (dummyDisplayCameraObject == null) return;

        if (Application.isPlaying) {
            Destroy(dummyDisplayCameraObject);
        }
        else {
            DestroyImmediate(dummyDisplayCameraObject);
        }

        dummyDisplayCamera = null;
        dummyDisplayCameraObject = null;
    }

    void OnValidate()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) {
            var cam = GetComponent<Camera>();
            if (cam != null && !cam.enabled) {
                cam.enabled = true;
            }
        }
#endif
    }
}
