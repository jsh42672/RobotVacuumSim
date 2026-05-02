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

    [Header("Generated Indoor Lights")]
    public Transform generatedLightsRoot;
    public string generatedLightPrefix = "ScenarioLight_";
    public bool clearGeneratedLightsBeforeApply = true;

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
    private readonly List<Light> generatedLocalLights = new List<Light>();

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

        ApplyRandomLocalLights(activeProfile);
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
            ApplyRandomLocalLights(activeProfile);
            ApplyCurrentLiquidLighting();
            return;
        }

        ApplyRandomVariation(activeProfile);
        ApplyRandomLocalLights(activeProfile);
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

    void ApplyRandomLocalLights(LightingProfile profile)
    {
        if (profile == null || !profile.randomizeLocalLights) {
            ClearGeneratedLightsIfNeeded();
            return;
        }

        if (clearGeneratedLightsBeforeApply) {
            ClearGeneratedLightsIfNeeded();
        }

        Transform root = GetOrCreateGeneratedLightsRoot();
        int minCount = Mathf.Min(profile.localLightCountRange.x, profile.localLightCountRange.y);
        int maxCount = Mathf.Max(profile.localLightCountRange.x, profile.localLightCountRange.y);
        int lightCount = Random.Range(minCount, maxCount + 1);

        for (int i = 0; i < lightCount; i++) {
            GameObject lightObject = new GameObject($"{generatedLightPrefix}{i + 1:00}");
            lightObject.transform.SetParent(root, false);

            Vector3 localPosition = profile.localLightAreaCenter + new Vector3(
                Random.Range(-profile.localLightAreaHalfExtents.x, profile.localLightAreaHalfExtents.x),
                Random.Range(-profile.localLightAreaHalfExtents.y, profile.localLightAreaHalfExtents.y),
                Random.Range(-profile.localLightAreaHalfExtents.z, profile.localLightAreaHalfExtents.z)
            );

            lightObject.transform.localPosition = localPosition;

            Light lightComponent = lightObject.AddComponent<Light>();
            bool useSpotLight = Random.value <= profile.spotLightProbability;
            lightComponent.type = useSpotLight ? LightType.Spot : LightType.Point;
            lightComponent.intensity = Random.Range(
                Mathf.Min(profile.localLightIntensityRange.x, profile.localLightIntensityRange.y),
                Mathf.Max(profile.localLightIntensityRange.x, profile.localLightIntensityRange.y)
            );
            lightComponent.range = Random.Range(
                Mathf.Min(profile.localLightRangeRange.x, profile.localLightRangeRange.y),
                Mathf.Max(profile.localLightRangeRange.x, profile.localLightRangeRange.y)
            );
            lightComponent.shadows = profile.localLightsCastShadows ? LightShadows.Soft : LightShadows.None;
            lightComponent.useColorTemperature = true;
            lightComponent.colorTemperature = Random.Range(
                Mathf.Min(profile.localLightColorTemperatureRange.x, profile.localLightColorTemperatureRange.y),
                Mathf.Max(profile.localLightColorTemperatureRange.x, profile.localLightColorTemperatureRange.y)
            );

            float temperature01 = Mathf.InverseLerp(
                profile.localLightColorTemperatureRange.x,
                profile.localLightColorTemperatureRange.y,
                lightComponent.colorTemperature
            );
            lightComponent.color = Color.Lerp(profile.localLightWarmColor, profile.localLightCoolColor, temperature01);

            if (useSpotLight) {
                lightComponent.spotAngle = Random.Range(
                    Mathf.Min(profile.localLightSpotAngleRange.x, profile.localLightSpotAngleRange.y),
                    Mathf.Max(profile.localLightSpotAngleRange.x, profile.localLightSpotAngleRange.y)
                );

                Vector3 targetLocalPosition = new Vector3(
                    localPosition.x + Random.Range(-1.1f, 1.1f),
                    0f,
                    localPosition.z + Random.Range(-1.1f, 1.1f)
                );
                Vector3 localDirection = targetLocalPosition - localPosition;
                if (localDirection.sqrMagnitude > 0.0001f) {
                    lightObject.transform.localRotation = Quaternion.LookRotation(localDirection.normalized, Vector3.up);
                }
            }

            generatedLocalLights.Add(lightComponent);
            if (!controlledLights.Contains(lightComponent)) {
                controlledLights.Add(lightComponent);
            }
        }
    }

    Transform GetOrCreateGeneratedLightsRoot()
    {
        if (generatedLightsRoot != null) {
            return generatedLightsRoot;
        }

        Transform existing = transform.Find("__GeneratedScenarioLights");
        if (existing != null) {
            generatedLightsRoot = existing;
            return generatedLightsRoot;
        }

        GameObject rootObject = new GameObject("__GeneratedScenarioLights");
        rootObject.transform.SetParent(transform, false);
        generatedLightsRoot = rootObject.transform;
        return generatedLightsRoot;
    }

    void ClearGeneratedLightsIfNeeded()
    {
        if (generatedLightsRoot == null) {
            Transform existing = transform.Find("__GeneratedScenarioLights");
            if (existing != null) {
                generatedLightsRoot = existing;
            }
        }

        for (int i = generatedLocalLights.Count - 1; i >= 0; i--) {
            Light lightComponent = generatedLocalLights[i];
            if (lightComponent == null) {
                generatedLocalLights.RemoveAt(i);
                continue;
            }

            controlledLights.Remove(lightComponent);
            DestroyLightObject(lightComponent.gameObject);
            generatedLocalLights.RemoveAt(i);
        }

        if (generatedLightsRoot == null) {
            return;
        }

        for (int i = generatedLightsRoot.childCount - 1; i >= 0; i--) {
            Transform child = generatedLightsRoot.GetChild(i);
            Light lightComponent = child.GetComponent<Light>();
            if (lightComponent != null && child.name.StartsWith(generatedLightPrefix)) {
                controlledLights.Remove(lightComponent);
                DestroyLightObject(child.gameObject);
            }
        }
    }

    void DestroyLightObject(GameObject lightObject)
    {
        if (lightObject == null) {
            return;
        }

        if (Application.isPlaying) {
            Destroy(lightObject);
        }
        else {
            DestroyImmediate(lightObject);
        }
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
