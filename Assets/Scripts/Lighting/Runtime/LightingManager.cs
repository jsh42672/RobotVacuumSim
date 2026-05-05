using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class LightingManager : MonoBehaviour
{
    public LightingProfile activeProfile;
    public LightingProfile profile;
    public Light primaryLight;
    public Light directionalLight;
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

    void Awake()
    {
        GraphicsSettings.lightsUseLinearIntensity = true;
        SynchronizeProfileAliases();
        EnsureDirectionalLightBinding();
    }

    void Start()
    {
        if (applyOnStart) {
            ApplyActiveProfile();
        }
    }

    [ContextMenu("Apply Active Profile")]
    public void ApplyActiveProfile()
    {
        SynchronizeProfileAliases();
        if (profile == null) {
            return;
        }

        ApplyProfile(profile);
    }

    [ContextMenu("Randomize Lighting")]
    public void RandomizeLighting()
    {
        SynchronizeProfileAliases();
        EnsureDirectionalLightBinding();
        if (profile == null || directionalLight == null) {
            return;
        }

        directionalLight.gameObject.SetActive(true);
        directionalLight.enabled = true;
        directionalLight.type = LightType.Directional;
        directionalLight.color = profile.lightColor;

        float minIntensity = Mathf.Min(profile.intensityMin, profile.intensityMax);
        float maxIntensity = Mathf.Max(profile.intensityMin, profile.intensityMax);
        float minTemperature = Mathf.Min(profile.colorTempMin, profile.colorTempMax);
        float maxTemperature = Mathf.Max(profile.colorTempMin, profile.colorTempMax);
        float minRotX = Mathf.Min(profile.rotationXMin, profile.rotationXMax);
        float maxRotX = Mathf.Max(profile.rotationXMin, profile.rotationXMax);
        float minRotY = Mathf.Min(profile.rotationYMin, profile.rotationYMax);
        float maxRotY = Mathf.Max(profile.rotationYMin, profile.rotationYMax);

        appliedPrimaryLightIntensity = Random.Range(minIntensity, maxIntensity);
        appliedColorTemperature = Random.Range(minTemperature, maxTemperature);
        appliedPrimaryLightLocalEulerAngles = new Vector3(
            Random.Range(minRotX, maxRotX),
            Random.Range(minRotY, maxRotY),
            0f
        );
        appliedPrimaryLightLocalPosition = profile.primaryLightLocalPosition;

        directionalLight.intensity = appliedPrimaryLightIntensity;
        directionalLight.useColorTemperature = true;
        directionalLight.colorTemperature = appliedColorTemperature;
        directionalLight.transform.rotation = Quaternion.Euler(appliedPrimaryLightLocalEulerAngles);
        directionalLight.transform.localPosition = appliedPrimaryLightLocalPosition;

        primaryLight = directionalLight;
        activeProfile = profile;

        ApplyRenderSettings(profile);
        ApplyLiquidLightingFromRandomizedValues(profile);
        ApplyRandomLocalLights(profile);
        ApplyCurrentLiquidLighting();
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => RandomizeLighting();

    public void ApplyProfile(LightingProfile p)
    {
        if (p == null) {
            return;
        }

        profile = p;
        activeProfile = p;
        RandomizeLighting();
    }

    void SynchronizeProfileAliases()
    {
        if (profile == null) {
            profile = activeProfile;
        }
        else if (activeProfile == null || activeProfile != profile) {
            activeProfile = profile;
        }
    }

    void EnsureDirectionalLightBinding()
    {
        if (directionalLight != null && directionalLight.type == LightType.Directional) {
            primaryLight = directionalLight;
            return;
        }

        Light namedDirectionalLight = FindNamedDirectionalLight("Directional Light");
        if (namedDirectionalLight != null) {
            directionalLight = namedDirectionalLight;
            primaryLight = namedDirectionalLight;
            return;
        }

        if (primaryLight != null && primaryLight.type == LightType.Directional) {
            directionalLight = primaryLight;
            return;
        }

        Light[] sceneLights = FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sceneLights.Length; i++) {
            if (sceneLights[i] != null && sceneLights[i].type == LightType.Directional && !IsGeneratedScenarioLight(sceneLights[i])) {
                directionalLight = sceneLights[i];
                primaryLight = sceneLights[i];
                return;
            }
        }
    }

    Light FindNamedDirectionalLight(string lightName)
    {
        GameObject lightObject = GameObject.Find(lightName);
        if (lightObject == null) {
            return null;
        }

        Light lightComponent = lightObject.GetComponent<Light>();
        return lightComponent != null && lightComponent.type == LightType.Directional ? lightComponent : null;
    }

    void ApplyRenderSettings(LightingProfile p)
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = p.ambientLightColor;
        RenderSettings.ambientIntensity = p.ambientIntensity;
        RenderSettings.fog = p.enableFog;
        RenderSettings.fogColor = p.fogColor;
    }

    void ApplyLiquidLightingFromRandomizedValues(LightingProfile p)
    {
        float normalizedTemperature = Mathf.InverseLerp(2700f, 7500f, appliedColorTemperature);
        Color temperatureTint = Color.Lerp(new Color(1f, 0.84f, 0.72f, 1f), new Color(0.84f, 0.93f, 1f, 1f), normalizedTemperature);
        float intensity01 = Mathf.InverseLerp(Mathf.Max(0.01f, p.intensityMin), Mathf.Max(0.01f, p.intensityMax), appliedPrimaryLightIntensity);
        float randomBrightnessScale = Random.Range(1f - randomLiquidBrightnessJitter, 1f + randomLiquidBrightnessJitter);
        float randomOpacityScale = Random.Range(1f - randomLiquidOpacityJitter, 1f + randomLiquidOpacityJitter);
        float randomSpecularScale = Random.Range(1f - randomLiquidSpecularJitter, 1f + randomLiquidSpecularJitter);

        appliedLiquidTint = MultiplyColors(p.liquidTint, temperatureTint);
        appliedLiquidBrightness = Mathf.Max(0.1f, p.liquidBrightness * Mathf.Lerp(0.88f, 1.22f, intensity01) * randomBrightnessScale);
        appliedLiquidOpacityMultiplier = Mathf.Clamp(p.liquidOpacityMultiplier * randomOpacityScale, 0.1f, 2f);
        appliedLiquidSpecularBoost = Mathf.Max(0.1f, p.liquidSpecularBoost * Mathf.Lerp(0.92f, 1.28f, intensity01) * randomSpecularScale);
        appliedFrozenProxyOpacityMultiplier = Mathf.Clamp(p.frozenProxyOpacityMultiplier * Mathf.Lerp(0.95f, 1.08f, randomOpacityScale), 0.1f, 2f);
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

        GameObject[] liquidObjects;
        try {
            liquidObjects = GameObject.FindGameObjectsWithTag("Liquid");
        }
        catch (UnityException) {
            return;
        }

        for (int i = 0; i < liquidObjects.Length; i++) {
            GameObject liquidObject = liquidObjects[i];
            if (liquidObject == null) {
                continue;
            }

            Renderer[] renderers = liquidObject.GetComponentsInChildren<Renderer>(false);
            for (int r = 0; r < renderers.Length; r++) {
                Renderer renderer = renderers[r];
                if (renderer == null) {
                    continue;
                }

                MaterialPropertyBlock block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetColor("_LiquidLightingTint", activeProfile.affectLiquids ? appliedLiquidTint : Color.white);
                block.SetFloat("_LiquidLightingBrightness", activeProfile.affectLiquids ? appliedLiquidBrightness : 1f);
                block.SetFloat("_LiquidLightingOpacityMultiplier", activeProfile.affectLiquids ? appliedLiquidOpacityMultiplier : 1f);
                block.SetFloat("_LiquidLightingSpecularBoost", activeProfile.affectLiquids ? appliedLiquidSpecularBoost : 1f);
                renderer.SetPropertyBlock(block);
            }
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

        if (primaryLight == null || IsGeneratedScenarioLight(primaryLight)) {
            primaryLight = FindPreferredPrimaryLight();
        }
    }

    Light FindPreferredPrimaryLight()
    {
        for (int i = 0; i < controlledLights.Count; i++) {
            Light lightComponent = controlledLights[i];
            if (lightComponent != null && lightComponent.type == LightType.Directional && !IsGeneratedScenarioLight(lightComponent)) {
                return lightComponent;
            }
        }

        Light[] sceneLights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        for (int i = 0; i < sceneLights.Length; i++) {
            Light lightComponent = sceneLights[i];
            if (lightComponent != null && lightComponent.type == LightType.Directional && !IsGeneratedScenarioLight(lightComponent)) {
                return lightComponent;
            }
        }

        for (int i = 0; i < controlledLights.Count; i++) {
            Light lightComponent = controlledLights[i];
            if (lightComponent != null && !IsGeneratedScenarioLight(lightComponent)) {
                return lightComponent;
            }
        }

        return controlledLights.Count > 0 ? controlledLights[0] : null;
    }

    bool IsGeneratedScenarioLight(Light lightComponent)
    {
        if (lightComponent == null) {
            return false;
        }

        Transform lightTransform = lightComponent.transform;
        return lightTransform.name.StartsWith(generatedLightPrefix)
            || lightTransform.parent != null && lightTransform.parent.name == "__GeneratedScenarioLights";
    }

    static Color MultiplyColors(Color a, Color b)
    {
        return new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
    }
}

