using System.Collections.Generic;
using UnityEngine;

public class LightingManager : MonoBehaviour
{
    public LightingProfile activeProfile;
    public Light primaryLight;
    public List<Light> controlledLights = new List<Light>();
    public bool autoCollectChildLights = true;
    public bool applyOnStart = true;
    public bool randomizeOnApply = true;

    [Header("Runtime Variation")]
    public bool allowRuntimeVariation;
    public Vector2 intensityMultiplierRange = new Vector2(0.9f, 1.1f);
    public Vector2 colorTemperatureOffsetRange = new Vector2(-400f, 400f);
    public Vector3 primaryLightPositionOffsetRange = new Vector3(0.5f, 0.25f, 0.5f);
    public Vector3 primaryLightRotationOffsetRange = new Vector3(6f, 18f, 4f);

    [Header("Liquid Sync")]
    public bool synchronizeLiquidAppearance = true;
    [Range(0.5f, 1.5f)] public float randomLiquidBrightnessJitter = 0.08f;
    [Range(0.5f, 1.5f)] public float randomLiquidOpacityJitter = 0.05f;
    [Range(0.5f, 2f)] public float randomLiquidSpecularJitter = 0.18f;

    private Vector3 appliedPrimaryLightLocalPosition;
    private Vector3 appliedPrimaryLightLocalEulerAngles;
    private float appliedPrimaryLightIntensity = 1f;
    private float appliedColorTemperature = 6500f;
    private Color appliedLiquidTint = Color.white;
    private float appliedLiquidBrightness = 1f;
    private float appliedLiquidOpacityMultiplier = 1f;
    private float appliedLiquidSpecularBoost = 1f;
    private float appliedFrozenProxyOpacityMultiplier = 1f;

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

        if (allowRuntimeVariation && randomizeOnApply) {
            ApplyRandomVariation(activeProfile);
        }

        ApplyCurrentLiquidLighting();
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
            ApplyCurrentLiquidLighting();
            return;
        }

        ApplyRandomVariation(activeProfile);
        ApplyCurrentLiquidLighting();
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

        appliedPrimaryLightLocalPosition = profile.primaryLightLocalPosition;
        appliedPrimaryLightLocalEulerAngles = profile.primaryLightEulerAngles;
        appliedPrimaryLightIntensity = profile.intensity;
        appliedColorTemperature = profile.colorTemperature;
        appliedLiquidTint = profile.liquidTint;
        appliedLiquidBrightness = profile.liquidBrightness;
        appliedLiquidOpacityMultiplier = profile.liquidOpacityMultiplier;
        appliedLiquidSpecularBoost = profile.liquidSpecularBoost;
        appliedFrozenProxyOpacityMultiplier = profile.frozenProxyOpacityMultiplier;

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

    void ApplyRandomVariation(LightingProfile profile)
    {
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

        Vector3 randomRotationOffset = new Vector3(
            Random.Range(-primaryLightRotationOffsetRange.x, primaryLightRotationOffsetRange.x),
            Random.Range(-primaryLightRotationOffsetRange.y, primaryLightRotationOffsetRange.y),
            Random.Range(-primaryLightRotationOffsetRange.z, primaryLightRotationOffsetRange.z)
        );

        appliedPrimaryLightIntensity = profile.intensity * intensityMultiplier;
        appliedColorTemperature = profile.colorTemperature + temperatureOffset;
        appliedPrimaryLightLocalPosition = profile.primaryLightLocalPosition + randomPositionOffset;
        appliedPrimaryLightLocalEulerAngles = profile.primaryLightEulerAngles + randomRotationOffset;

        if (primaryLight != null) {
            primaryLight.transform.localPosition = appliedPrimaryLightLocalPosition;
            primaryLight.transform.localEulerAngles = appliedPrimaryLightLocalEulerAngles;
            primaryLight.intensity = appliedPrimaryLightIntensity;
            if (primaryLight.useColorTemperature) {
                primaryLight.colorTemperature = appliedColorTemperature;
            }
        }

        float normalizedTemperature = Mathf.InverseLerp(2700f, 7500f, appliedColorTemperature);
        Color temperatureTint = Color.Lerp(new Color(1f, 0.84f, 0.72f, 1f), new Color(0.84f, 0.93f, 1f, 1f), normalizedTemperature);
        float randomBrightnessScale = Random.Range(1f - randomLiquidBrightnessJitter, 1f + randomLiquidBrightnessJitter);
        float randomOpacityScale = Random.Range(1f - randomLiquidOpacityJitter, 1f + randomLiquidOpacityJitter);
        float randomSpecularScale = Random.Range(1f - randomLiquidSpecularJitter, 1f + randomLiquidSpecularJitter);

        appliedLiquidTint = MultiplyColors(profile.liquidTint, temperatureTint);
        appliedLiquidBrightness = Mathf.Max(0.1f, profile.liquidBrightness * Mathf.Lerp(0.92f, 1.18f, intensityMultiplier) * randomBrightnessScale);
        appliedLiquidOpacityMultiplier = Mathf.Clamp(profile.liquidOpacityMultiplier * randomOpacityScale, 0.1f, 2f);
        appliedLiquidSpecularBoost = Mathf.Max(0.1f, profile.liquidSpecularBoost * Mathf.Lerp(0.95f, 1.25f, intensityMultiplier) * randomSpecularScale);
        appliedFrozenProxyOpacityMultiplier = Mathf.Clamp(profile.frozenProxyOpacityMultiplier * Mathf.Lerp(0.95f, 1.08f, randomOpacityScale), 0.1f, 2f);
    }

    void ApplyCurrentLiquidLighting()
    {
        if (!synchronizeLiquidAppearance || activeProfile == null) {
            return;
        }

        IReadOnlyList<LiquidInstanceController> activeInstances = LiquidInstanceController.ActiveInstances;
        for (int i = 0; i < activeInstances.Count; i++) {
            LiquidInstanceController instance = activeInstances[i];
            if (instance == null) {
                continue;
            }

            Solver solver = instance.GetComponent<Solver>();
            if (solver == null) {
                continue;
            }

            if (!activeProfile.affectLiquids) {
                solver.ResetLightingResponse();
                continue;
            }

            solver.ApplyLightingResponse(
                appliedLiquidTint,
                appliedLiquidBrightness,
                appliedLiquidOpacityMultiplier,
                appliedLiquidSpecularBoost,
                appliedFrozenProxyOpacityMultiplier
            );
        }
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

    static Color MultiplyColors(Color a, Color b)
    {
        return new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
    }
}
