using System.Collections.Generic;
using UnityEngine;

public class LightingManager : MonoBehaviour
{
    public LightingProfile activeProfile;
    public Light primaryLight;
    public List<Light> controlledLights = new List<Light>();
    public bool autoCollectChildLights = true;
    public bool applyOnStart = true;

    [Header("Runtime Variation")]
    public bool allowRuntimeVariation;
    public Vector2 intensityMultiplierRange = new Vector2(0.9f, 1.1f);
    public Vector2 colorTemperatureOffsetRange = new Vector2(-400f, 400f);
    public Vector3 primaryLightPositionOffsetRange = new Vector3(0.5f, 0.25f, 0.5f);

    void Start()
    {
        if (applyOnStart) {
            ApplyActiveProfile();
        }
    }

    [ContextMenu("Apply Active Profile")]
    public void ApplyActiveProfile()
    {
        if (activeProfile == null) {
            return;
        }

        CollectLightsIfNeeded();
        ApplyProfile(activeProfile);
    }

    [ContextMenu("Randomize Lighting")]
    public void RandomizeLighting()
    {
        if (activeProfile == null) {
            return;
        }

        CollectLightsIfNeeded();
        ApplyProfile(activeProfile);

        if (!allowRuntimeVariation) {
            return;
        }

        float intensityMultiplier = Random.Range(
            Mathf.Min(intensityMultiplierRange.x, intensityMultiplierRange.y),
            Mathf.Max(intensityMultiplierRange.x, intensityMultiplierRange.y)
        );

        float temperatureOffset = Random.Range(
            Mathf.Min(colorTemperatureOffsetRange.x, colorTemperatureOffsetRange.y),
            Mathf.Max(colorTemperatureOffsetRange.x, colorTemperatureOffsetRange.y)
        );

        Vector3 randomPositionOffset = new Vector3(
            Random.Range(-primaryLightPositionOffsetRange.x, primaryLightPositionOffsetRange.x),
            Random.Range(-primaryLightPositionOffsetRange.y, primaryLightPositionOffsetRange.y),
            Random.Range(-primaryLightPositionOffsetRange.z, primaryLightPositionOffsetRange.z)
        );

        if (primaryLight != null) {
            primaryLight.intensity *= intensityMultiplier;
            if (primaryLight.useColorTemperature) {
                primaryLight.colorTemperature += temperatureOffset;
            }

            primaryLight.transform.localPosition += randomPositionOffset;
        }
    }

    public void ApplyProfile(LightingProfile profile)
    {
        if (profile == null) {
            return;
        }

        if (primaryLight != null) {
            primaryLight.transform.localPosition = profile.primaryLightLocalPosition;
            primaryLight.transform.localEulerAngles = profile.primaryLightEulerAngles;
            primaryLight.color = profile.lightColor;
            primaryLight.useColorTemperature = profile.useColorTemperature;
            primaryLight.colorTemperature = profile.colorTemperature;
            primaryLight.intensity = profile.intensity;
        }

        for (int i = 0; i < controlledLights.Count; i++) {
            Light lightComponent = controlledLights[i];
            if (lightComponent == null || lightComponent == primaryLight) {
                continue;
            }

            lightComponent.color = profile.lightColor;
            lightComponent.useColorTemperature = profile.useColorTemperature;
            lightComponent.colorTemperature = profile.colorTemperature;
        }

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = profile.ambientLightColor;
        RenderSettings.ambientIntensity = profile.ambientIntensity;
        RenderSettings.fog = profile.enableFog;
        RenderSettings.fogColor = profile.fogColor;
    }

    void CollectLightsIfNeeded()
    {
        if (!autoCollectChildLights) {
            return;
        }

        Light[] lights = GetComponentsInChildren<Light>(true);
        controlledLights.Clear();

        for (int i = 0; i < lights.Length; i++) {
            controlledLights.Add(lights[i]);
        }

        if (primaryLight == null && controlledLights.Count > 0) {
            primaryLight = controlledLights[0];
        }
    }
}
