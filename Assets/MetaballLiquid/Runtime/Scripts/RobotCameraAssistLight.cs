using UnityEngine;
using UnityEngine.Rendering.Universal;

[ExecuteAlways]
[DisallowMultipleComponent]
public class RobotCameraAssistLight : MonoBehaviour
{
    private const string DefaultLightName = "Robot Camera Assist Light";

    [Header("Target")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Light assistLight;

    [Header("State")]
    [SerializeField] private bool lightEnabled = true;
    [SerializeField] private bool ensureCameraPostProcessing = true;

    [Header("Placement")]
    [SerializeField] private Vector3 localOffset = new(0.10f, -0.06f, 0.14f);
    [SerializeField] private Vector3 localEulerAngles = new(3f, -5f, 0f);

    [Header("Light Shape")]
    [SerializeField] private LightType lightType = LightType.Spot;
    [SerializeField, Min(0f)] private float intensity = 10.5f;
    [SerializeField, Min(0.05f)] private float range = 5.2f;
    [SerializeField, Range(1f, 179f)] private float spotAngle = 86f;
    [SerializeField, Range(0f, 179f)] private float innerSpotAngle = 42f;
    [SerializeField] private LightShadows shadows = LightShadows.None;

    [Header("Color")]
    [SerializeField] private Color lightColor = new(0.86f, 0.93f, 1f, 1f);
    [SerializeField] private bool useColorTemperature = true;
    [SerializeField, Min(1000f)] private float colorTemperature = 7600f;

    private void Reset()
    {
        targetCamera = GetComponent<Camera>();
        ApplyConfiguration();
    }

    private void OnEnable()
    {
        ApplyConfiguration();
    }

    private void OnValidate()
    {
        intensity = Mathf.Max(0f, intensity);
        range = Mathf.Max(0.05f, range);
        spotAngle = Mathf.Clamp(spotAngle, 1f, 179f);
        innerSpotAngle = Mathf.Clamp(innerSpotAngle, 0f, spotAngle);
        colorTemperature = Mathf.Max(1000f, colorTemperature);
        ApplyConfiguration();
    }

    [ContextMenu("Apply Assist Light")]
    public void ApplyConfiguration()
    {
        EnsureTargetCamera();
        EnsureAssistLight();

        if (assistLight == null)
        {
            return;
        }

        Transform anchor = targetCamera != null ? targetCamera.transform : transform;
        if (assistLight.transform.parent != anchor)
        {
            assistLight.transform.SetParent(anchor, false);
        }

        assistLight.gameObject.name = DefaultLightName;
        assistLight.transform.localPosition = localOffset;
        assistLight.transform.localRotation = Quaternion.Euler(localEulerAngles);
        assistLight.enabled = lightEnabled;
        assistLight.type = lightType;
        assistLight.intensity = intensity;
        assistLight.range = range;
        assistLight.color = lightColor;
        assistLight.useColorTemperature = useColorTemperature;
        assistLight.colorTemperature = colorTemperature;
        assistLight.shadows = shadows;
        assistLight.renderMode = LightRenderMode.ForcePixel;
        assistLight.bounceIntensity = 0f;

        if (lightType == LightType.Spot)
        {
            assistLight.spotAngle = spotAngle;
            assistLight.innerSpotAngle = innerSpotAngle;
        }

        if (!ensureCameraPostProcessing || targetCamera == null)
        {
            return;
        }

        UniversalAdditionalCameraData cameraData = targetCamera.GetComponent<UniversalAdditionalCameraData>();
        if (cameraData != null)
        {
            cameraData.renderPostProcessing = true;
        }
    }

    [ContextMenu("Toggle Assist Light")]
    public void ToggleAssistLight()
    {
        lightEnabled = !lightEnabled;
        ApplyConfiguration();
    }

    private void EnsureTargetCamera()
    {
        if (targetCamera != null)
        {
            return;
        }

        targetCamera = GetComponent<Camera>();
        if (targetCamera == null)
        {
            targetCamera = GetComponentInParent<Camera>();
        }
    }

    private void EnsureAssistLight()
    {
        if (assistLight != null)
        {
            return;
        }

        Transform anchor = targetCamera != null ? targetCamera.transform : transform;
        Transform child = anchor.Find(DefaultLightName);
        if (child != null)
        {
            assistLight = child.GetComponent<Light>();
        }

        if (assistLight != null)
        {
            return;
        }

        GameObject lightObject = new(DefaultLightName);
        lightObject.transform.SetParent(anchor, false);
        assistLight = lightObject.AddComponent<Light>();
    }
}
