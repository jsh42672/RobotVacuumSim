using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public enum LightingTemperatureMode
{
    Random,
    Warm,
    Neutral,
    Cool
}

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

    [Header("Realtime Indoor Lights")]
    public List<Light> realtimeLights = new List<Light>();
    public bool autoBindNamedRealtimeLights = true;
    public string realtimeLightPrefix = "RealtimeSpot_";
    [Tooltip("RealtimeSpot_* lights are visual fill lights. Cap them so area-light lux values do not create hotspots.")]
    [Min(0f)] public float maxRealtimeSpotIntensity = 2f;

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

    [Header("Color Temperature Test Bands")]
    public LightingTemperatureMode temperatureMode = LightingTemperatureMode.Random;
    public Vector2 warmTemperatureRange = new Vector2(2800f, 3600f);
    public Vector2 neutralTemperatureRange = new Vector2(5000f, 5700f);
    public Vector2 coolTemperatureRange = new Vector2(6500f, 7600f);

    [Header("Global Brightness & Color Temperature")]
    [Range(0f, 2f)] public float globalBrightnessScale = 1f;
    // 1000K=촛불(진한주황) / 4500K=주백색(중앙) / 10000K=맑은하늘(강한파랑)
    [Range(1000f, 10000f)] public float globalColorTemperature = 4500f;
    public bool overrideColorTemperature = true;

    [Header("Robot Headlight")]
    public Light robotHeadLight;
    [Range(0f, 5f)] public float robotHeadLightIntensity = 1.8f;

    [Header("Liquid Sync")]
    public bool synchronizeLiquidAppearance = true;
    [Range(0.5f, 1.5f)] public float randomLiquidBrightnessJitter = 0.08f;
    [Range(0.5f, 1.5f)] public float randomLiquidOpacityJitter = 0.05f;
    [Range(0.5f, 2f)] public float randomLiquidSpecularJitter = 0.18f;

    // 런타임 적용 중인 밝기/색온도 스케일. 직렬화 필드(globalBrightnessScale 등)와 분리하여
    // ApplyGlobalBrightness(0f) 등의 호출이 씬 파일을 오염시키지 않도록 함.
    [System.NonSerialized] private float _runtimeBrightnessScale = -1f;   // -1 = 미초기화
    [System.NonSerialized] private float _runtimeColorTemperature = -1f;  // -1 = 미초기화

    private Vector3 appliedPrimaryLightLocalPosition;
    private Vector3 appliedPrimaryLightLocalEulerAngles;
    private float appliedPrimaryLightIntensity = 1f;
    private float appliedColorTemperature = 6500f;
    private LightingTemperatureMode appliedTemperatureMode = LightingTemperatureMode.Neutral;
    private Color appliedLiquidTint = Color.white;
    private float appliedLiquidBrightness = 1f;
    private float appliedLiquidOpacityMultiplier = 1f;
    private float appliedLiquidSpecularBoost = 1f;
    private float appliedLiquidSceneExposure = 1f;
    private float appliedFrozenProxyOpacityMultiplier = 1f;
    private readonly List<Light> generatedLocalLights = new List<Light>();
    private readonly List<float> realtimeLightBaseIntensities = new List<float>();
    private readonly Dictionary<Light, float> capturedBaseIntensities = new Dictionary<Light, float>();
    private float capturedBaseAmbientIntensity = 1f;
    private Color capturedBaseAmbientColor = Color.white;

    void Awake()
    {
        GraphicsSettings.lightsUseLinearIntensity = true;
        SynchronizeProfileAliases();
        EnsurePrimaryLightBinding();
    }

    void Start()
    {
        // 씬에서 0(꺼짐 상태)으로 저장된 경우 기본값 1로 복구
        if (globalBrightnessScale < 0.01f) globalBrightnessScale = 1f;
        // 씬에서 1000K(최솟값/리셋 상태)으로 저장된 경우 기본값 5500K로 복구
        if (globalColorTemperature <= 1000f) globalColorTemperature = 5500f;
        // 런타임 변수를 직렬화 필드로 초기화 (이후 ApplyGlobalBrightness가 직렬화 필드를 건드리지 않음)
        _runtimeBrightnessScale = globalBrightnessScale;
        _runtimeColorTemperature = globalColorTemperature;
        if (applyOnStart) {
            ApplyActiveProfile();
        }
    }

    public LightingTemperatureMode ActiveTemperatureMode => appliedTemperatureMode;
    public float AppliedColorTemperature => appliedColorTemperature;
    public string ActiveTemperatureLabel => TemperatureModeToLabel(appliedTemperatureMode);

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
        Light targetLight = EnsurePrimaryLightBinding();
        if (profile == null || targetLight == null) {
            return;
        }

        targetLight.gameObject.SetActive(true);
        targetLight.enabled = true;
        targetLight.color = profile.lightColor;

        float minIntensity = Mathf.Min(profile.intensityMin, profile.intensityMax);
        float maxIntensity = Mathf.Max(profile.intensityMin, profile.intensityMax);
        float minTemperature = Mathf.Min(profile.colorTempMin, profile.colorTempMax);
        float maxTemperature = Mathf.Max(profile.colorTempMin, profile.colorTempMax);
        float minRotX = Mathf.Min(profile.rotationXMin, profile.rotationXMax);
        float maxRotX = Mathf.Max(profile.rotationXMin, profile.rotationXMax);
        float minRotY = Mathf.Min(profile.rotationYMin, profile.rotationYMax);
        float maxRotY = Mathf.Max(profile.rotationYMin, profile.rotationYMax);

        appliedPrimaryLightIntensity = Random.Range(minIntensity, maxIntensity);
        appliedTemperatureMode = ResolveAppliedTemperatureMode();
        appliedColorTemperature = ResolveColorTemperature(appliedTemperatureMode, minTemperature, maxTemperature);

        if (targetLight.type == LightType.Directional) {
            appliedPrimaryLightLocalEulerAngles = new Vector3(
                Random.Range(minRotX, maxRotX),
                Random.Range(minRotY, maxRotY),
                0f
            );
            appliedPrimaryLightLocalPosition = profile.primaryLightLocalPosition;
            targetLight.transform.rotation = Quaternion.Euler(appliedPrimaryLightLocalEulerAngles);
            targetLight.transform.localPosition = appliedPrimaryLightLocalPosition;
            directionalLight = targetLight;
        }
        else {
            appliedPrimaryLightLocalEulerAngles = targetLight.transform.localEulerAngles;
            appliedPrimaryLightLocalPosition = targetLight.transform.localPosition;
        }

        targetLight.intensity = appliedPrimaryLightIntensity;
        targetLight.useColorTemperature = true;
        targetLight.colorTemperature = appliedColorTemperature;
        targetLight.color = MultiplyColors(profile.lightColor, TemperatureModeTint(appliedTemperatureMode, appliedColorTemperature));
        ApplyIntensityToRealtimeLights(appliedPrimaryLightIntensity);
        ApplyTemperatureToRealtimeLights(appliedColorTemperature, targetLight.color);

        primaryLight = targetLight;
        activeProfile = profile;

        ApplyRenderSettings(profile);
        ApplyTemperatureToEnvironment(profile, TemperatureModeTint(appliedTemperatureMode, appliedColorTemperature));
        ApplyLiquidLightingFromRandomizedValues(profile);
        ApplyRandomLocalLights(profile);
        ApplyTemperatureToGeneratedLights(appliedColorTemperature, TemperatureModeTint(appliedTemperatureMode, appliedColorTemperature));
        ClearLiquidPropertyBlocks();
        CaptureBaseIntensities();
        ApplyGlobalBrightness(globalBrightnessScale);
        // globalColorTemperature override가 활성화된 경우 프로파일 색온도를 즉시 재덮어씀
        if (overrideColorTemperature)
            ApplyGlobalColorTemperature(globalColorTemperature);
    }

    void CaptureBaseIntensities()
    {
        capturedBaseIntensities.Clear();
        Light[] allLights = FindObjectsByType<Light>(FindObjectsInactive.Include);
        for (int i = 0; i < allLights.Length; i++) {
            Light light = allLights[i];
            if (light == null) {
                continue;
            }

            capturedBaseIntensities[light] = light.intensity;
        }
        capturedBaseAmbientIntensity = RenderSettings.ambientIntensity;
        capturedBaseAmbientColor = RenderSettings.ambientLight;
    }

    /// <summary>
    /// 방 크기 변경 등으로 조명이 재생성된 뒤 호출.
    /// 새 조명을 기준값으로 캡처하고 현재 brightness/colorTemperature 재적용.
    /// </summary>
    public void RecaptureAndApply()
    {
        CaptureBaseIntensities();
        ApplyGlobalBrightness(globalBrightnessScale);
        if (overrideColorTemperature)
            ApplyGlobalColorTemperature(globalColorTemperature);
    }

    public void ApplyGlobalBrightness(float scale)
    {
        // 직렬화 필드(globalBrightnessScale)는 Inspector에서 사용자가 설정한 기준값으로 보존.
        // 런타임 적용 스케일은 _runtimeBrightnessScale 에만 기록하여 씬 파일 오염을 방지.
        float clamped = Mathf.Clamp(scale, 0f, 2f);
        _runtimeBrightnessScale = clamped;
        // 정상 범위(0.01 이상) 호출만 직렬화 필드에 반영 (Inspector 값 보존)
        if (clamped >= 0.01f) globalBrightnessScale = clamped;

        // scale이 0에 가까울 때 Light.intensity를 0으로 설정하면 씬 파일이 오염될 수 있으므로
        // 조명 완전 소등은 SetLightsEnabled(false) 를 사용하고, 여기서는 0.01 미만 scale 시
        // intensity 변경을 건너뜀 (ambient/reflection 스케일은 정상 적용).
        if (clamped >= 0.01f) {
            foreach (var pair in capturedBaseIntensities) {
                if (pair.Key != null)
                    pair.Key.intensity = pair.Value * clamped;
            }
        }
        SynchronizeProfileAliases();
        LightingProfile p = activeProfile != null ? activeProfile : profile;

        // overrideColorTemperature 활성 시 ambient에도 온도 틴트를 유지.
        // ApplyGlobalColorTemperature는 개별 라이트 color를 설정하지만, 매 프레임
        // ApplyGlobalBrightness가 ambientLight를 틴트 없이 덮어쓰는 문제를 방지.
        float effectiveTemp = _runtimeColorTemperature > 0f ? _runtimeColorTemperature : globalColorTemperature;
        Color ambientBase = p != null ? p.ambientLightColor : capturedBaseAmbientColor;
        if (overrideColorTemperature) {
            Color tint = ComputeOverrideTemperatureTint(effectiveTemp);
            RenderSettings.ambientLight = MultiplyColors(ambientBase, tint) * clamped;
            // 개별 라이트 색상도 매 brightness 갱신 시 온도 틴트를 재적용
            Light[] allLights = FindObjectsByType<Light>(FindObjectsInactive.Include);
            for (int i = 0; i < allLights.Length; i++) {
                if (allLights[i] != null) {
                    allLights[i].useColorTemperature = false;
                    allLights[i].color = tint;
                }
            }
        } else {
            RenderSettings.ambientLight = ambientBase * clamped;
        }

        float ambientIntensity = p != null ? p.ambientIntensity : capturedBaseAmbientIntensity;
        RenderSettings.ambientIntensity = ambientIntensity * clamped;
        RenderSettings.reflectionIntensity = clamped;
        DynamicGI.UpdateEnvironment();
        ScaleLiquidReflectionStrength(clamped);
        ApplyCurrentLiquidLighting();
    }

    public void ApplyGlobalColorTemperature(float kelvin)
    {
        // 직렬화 필드(globalColorTemperature)는 Inspector 기준값으로 보존.
        // 0 또는 비정상 값으로 호출되면 런타임 변수에만 최솟값을 기록하고 직렬화 필드는 건드리지 않음.
        float clamped = Mathf.Clamp(kelvin, 1000f, 10000f);
        _runtimeColorTemperature = clamped;
        // 정상 범위(1001K 초과) 호출만 직렬화 필드에 반영
        if (kelvin > 1000f) globalColorTemperature = clamped;

        // Unity의 useColorTemperature(blackbody 곡선)는 저색온도에서 luminance를 ~0.63까지 낮춰
        // globalBrightnessScale의 유효 범위가 좁아짐 → light.color 직접 제어로 교체.
        Color temperatureTint = ComputeOverrideTemperatureTint(clamped);
        Light[] allLights = FindObjectsByType<Light>(FindObjectsInactive.Include);
        for (int i = 0; i < allLights.Length; i++) {
            Light light = allLights[i];
            if (light == null) continue;
            light.useColorTemperature = false;
            light.color = temperatureTint;
        }
        // ApplyTemperatureToEnvironment는 globalBrightnessScale을 모르므로 직접 적용.
        // 호출 순서: ApplyGlobalBrightness → 여기(ApplyGlobalColorTemperature) 이므로
        // ambient도 brightness scale을 반영해야 함.
        float effectiveBrightness = _runtimeBrightnessScale >= 0f ? _runtimeBrightnessScale : globalBrightnessScale;
        LightingProfile envProfile = activeProfile != null ? activeProfile : profile;
        Color baseAmbient = envProfile != null ? envProfile.ambientLightColor : capturedBaseAmbientColor;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = MultiplyColors(baseAmbient, temperatureTint) * effectiveBrightness;
        DynamicGI.UpdateEnvironment();
        LightingProfile lp = activeProfile != null ? activeProfile : profile;
        Color dampedTemperatureTint = Color.Lerp(Color.white, temperatureTint, 0.5f);
        appliedLiquidTint = lp != null
            ? MultiplyColors(lp.liquidTint, dampedTemperatureTint)
            : dampedTemperatureTint;
        ApplyCurrentLiquidLighting();
    }

    // overrideColorTemperature 전용 틴트: luminance ≥ 0.88 유지 → 밝기 범위 손실 최소화
    static Color ComputeOverrideTemperatureTint(float kelvin)
    {
        float t = Mathf.InverseLerp(1000f, 10000f, kelvin);
        Color warm    = new Color(1.00f, 0.76f, 0.52f, 1f); // 2700K 이하: 촛불 주황  lum≈0.88
        Color neutral = new Color(1.00f, 0.98f, 0.94f, 1f); // 4500K: 주백  lum≈0.99
        Color cool    = new Color(0.82f, 0.90f, 1.00f, 1f); // 8000K 이상: 맑은 하늘  lum≈0.88
        return t < 0.5f
            ? Color.Lerp(warm, neutral, t * 2f)
            : Color.Lerp(neutral, cool, t * 2f - 1f);
    }

    void OnValidate()
    {
        // 비정상 sentinel 값(플레이 종료 후 남은 0 / 1000) 방지
        if (globalBrightnessScale < 0.01f) globalBrightnessScale = 1f;
        if (globalColorTemperature <= 1000f) globalColorTemperature = 5500f;

        // Inspector에서 직렬화 필드를 바꿀 경우 런타임 변수도 동기화
        _runtimeBrightnessScale = globalBrightnessScale;
        _runtimeColorTemperature = globalColorTemperature;

        // capturedBaseIntensities에 유효한 값이 있을 때만 밝기·색온도 적용.
        float maxCaptured = 0f;
        foreach (var v in capturedBaseIntensities.Values)
            if (v > maxCaptured) maxCaptured = v;

        if (maxCaptured < 0.001f) {
            if (overrideColorTemperature)
                ApplyGlobalColorTemperature(globalColorTemperature);
            return;
        }

        ApplyGlobalBrightness(globalBrightnessScale);
        if (overrideColorTemperature)
            ApplyGlobalColorTemperature(globalColorTemperature);
    }

    public void ApplyTemperatureMode(LightingTemperatureMode mode)
    {
        temperatureMode = mode;
        ApplyCurrentTemperatureMode(true);
    }

    public void ApplyFixedColorTemperature(float kelvin)
    {
        Light targetLight = EnsurePrimaryLightBinding();
        LightingProfile currentProfile = activeProfile != null ? activeProfile : profile;

        appliedColorTemperature = Mathf.Clamp(kelvin, 1000f, 20000f);
        appliedTemperatureMode = appliedColorTemperature < 4200f
            ? LightingTemperatureMode.Warm
            : appliedColorTemperature > 5500f ? LightingTemperatureMode.Cool : LightingTemperatureMode.Neutral;

        Color baseColor = currentProfile != null ? currentProfile.lightColor : Color.white;
        Color temperatureTint = TemperatureModeTint(LightingTemperatureMode.Neutral, appliedColorTemperature);

        if (targetLight != null) {
            targetLight.enabled = true;
            targetLight.useColorTemperature = true;
            targetLight.colorTemperature = appliedColorTemperature;
            targetLight.color = MultiplyColors(baseColor, temperatureTint);
        }

        ApplyTemperatureToRealtimeLights(appliedColorTemperature, MultiplyColors(baseColor, temperatureTint));
        ApplyTemperatureToGeneratedLights(appliedColorTemperature, temperatureTint);
        ApplyTemperatureToEnvironment(currentProfile, temperatureTint);

        ApplyLiquidTemperatureTintOnly(appliedColorTemperature, currentProfile);
    }

    public void ApplyManualPrimaryIntensity(float intensity, bool refreshLiquidAppearance = false)
    {
        Light targetLight = EnsurePrimaryLightBinding();
        if (targetLight == null) {
            return;
        }

        appliedPrimaryLightIntensity = Mathf.Max(0f, intensity);
        targetLight.intensity = appliedPrimaryLightIntensity;
        ApplyIntensityToRealtimeLights(appliedPrimaryLightIntensity);

        if (refreshLiquidAppearance && activeProfile != null) {
            ApplyLiquidLightingFromRandomizedValues(activeProfile);
            ApplyCurrentLiquidLighting();
        }
    }

    public void ApplyManualBrightness(float primaryIntensity, float ambientIntensity, bool refreshLiquidAppearance = false)
    {
        ApplyManualBrightness(primaryIntensity, ambientIntensity, RenderSettings.reflectionIntensity, RenderSettings.ambientLight, refreshLiquidAppearance);
    }

    public void ApplyManualBrightness(float primaryIntensity, float ambientIntensity, float reflectionIntensity, Color ambientLightColor, bool refreshLiquidAppearance = false)
    {
        float resolvedExposure = Mathf.Clamp01(Mathf.Max(primaryIntensity / 3.2f, ambientIntensity / 1.35f, reflectionIntensity / 0.75f));
        ApplyManualBrightness(primaryIntensity, ambientIntensity, reflectionIntensity, ambientLightColor, resolvedExposure, refreshLiquidAppearance);
    }

    public void ApplyManualBrightness(float primaryIntensity, float ambientIntensity, float reflectionIntensity, Color ambientLightColor, float liquidSceneExposure, bool refreshLiquidAppearance = false)
    {
        ApplyManualPrimaryIntensity(primaryIntensity, false);
        appliedLiquidSceneExposure = Mathf.Clamp01(liquidSceneExposure);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = ambientLightColor;
        RenderSettings.ambientIntensity = Mathf.Max(0f, ambientIntensity);
        RenderSettings.reflectionIntensity = Mathf.Max(0f, reflectionIntensity);
        DynamicGI.UpdateEnvironment();

        if (refreshLiquidAppearance && activeProfile != null) {
            ApplyLiquidLightingFromRandomizedValues(activeProfile);
        }

        ApplyCurrentLiquidLighting();
    }

    public void ApplyCurrentTemperatureMode(bool refreshLiquidAppearance)
    {
        Light targetLight = EnsurePrimaryLightBinding();
        LightingProfile currentProfile = activeProfile != null ? activeProfile : profile;

        float minTemperature = currentProfile != null ? Mathf.Min(currentProfile.colorTempMin, currentProfile.colorTempMax) : 2700f;
        float maxTemperature = currentProfile != null ? Mathf.Max(currentProfile.colorTempMin, currentProfile.colorTempMax) : 7600f;
        appliedTemperatureMode = ResolveAppliedTemperatureMode();
        appliedColorTemperature = ResolveColorTemperature(appliedTemperatureMode, minTemperature, maxTemperature);
        Color baseColor = currentProfile != null ? currentProfile.lightColor : Color.white;
        Color temperatureTint = TemperatureModeTint(appliedTemperatureMode, appliedColorTemperature);

        if (targetLight != null) {
            targetLight.enabled = true;
            targetLight.useColorTemperature = true;
            targetLight.colorTemperature = appliedColorTemperature;
            targetLight.color = MultiplyColors(baseColor, temperatureTint);
        }

        ApplyTemperatureToRealtimeLights(appliedColorTemperature, MultiplyColors(baseColor, temperatureTint));
        ApplyTemperatureToGeneratedLights(appliedColorTemperature, temperatureTint);
        ApplyTemperatureToEnvironment(currentProfile, temperatureTint);

        if (refreshLiquidAppearance && currentProfile != null) {
            ApplyLiquidLightingFromRandomizedValues(currentProfile);
            ApplyCurrentLiquidLighting();
        }
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => RandomizeLighting();

    [ContextMenu("Turn Lights Off")]
    public void TurnLightsOff() => SetLightsEnabled(false);

    [ContextMenu("Turn Lights On")]
    public void TurnLightsOn() => SetLightsEnabled(true);

    public void SetLightsEnabled(bool enabled)
    {
        if (enabled) {
            // 끄기 전 scale이 너무 낮으면 1로 복원
            if (globalBrightnessScale < 0.01f)
                globalBrightnessScale = 1f;
            if (capturedBaseIntensities.Count == 0)
                CaptureBaseIntensities();
            ApplyGlobalBrightness(globalBrightnessScale);
        }
        else {
            // ApplyGlobalBrightness(0f)는 직렬화 필드를 보존하므로 안전.
            // 0f 호출 시 _runtimeBrightnessScale = 0 으로만 기록됨.
            ApplyGlobalBrightness(0f);
        }
    }

    public bool IsRobotHeadLightOn => robotHeadLight != null && robotHeadLight.enabled;

    public void SetRobotHeadLight(bool on)
    {
        if (robotHeadLight == null) {
            // 씬에서 자동 탐색
            var robot = UnityEngine.Object.FindAnyObjectByType<BasicRobotNavMovement>();
            if (robot != null) {
                Transform t = robot.transform.Find("RobotHeadLight");
                if (t != null) robotHeadLight = t.GetComponent<Light>();
            }
        }
        if (robotHeadLight == null) return;
        robotHeadLight.enabled = on;
        robotHeadLight.intensity = robotHeadLightIntensity;
    }

    public void ToggleRobotHeadLight() => SetRobotHeadLight(!IsRobotHeadLightOn);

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

    Light EnsurePrimaryLightBinding()
    {
        if (primaryLight != null && !IsGeneratedScenarioLight(primaryLight)) {
            return primaryLight;
        }

        Light namedAreaLight = FindNamedLight("PrimaryAreaLight_Ceiling");
        if (namedAreaLight != null && !IsGeneratedScenarioLight(namedAreaLight)) {
            primaryLight = namedAreaLight;
            return primaryLight;
        }

        Light preferredLight = FindPreferredPrimaryLight();
        if (preferredLight != null) {
            primaryLight = preferredLight;
            if (preferredLight.type == LightType.Directional) {
                directionalLight = preferredLight;
            }
            return primaryLight;
        }

        return null;
    }

    Light FindNamedLight(string lightName)
    {
        var lightObject = SceneSearchUtils.Find(lightName);
        if (lightObject == null) return null;
        return lightObject.GetComponent<Light>();
    }

    void EnsureRealtimeLightBindings()
    {
        RemoveNullRealtimeLights();

        if (autoBindNamedRealtimeLights) {
            Light[] sceneLights = FindObjectsByType<Light>(FindObjectsInactive.Include);
            for (int i = 0; i < sceneLights.Length; i++) {
                Light lightComponent = sceneLights[i];
                if (lightComponent == null
                    || lightComponent.type != LightType.Spot
                    || IsGeneratedScenarioLight(lightComponent)
                    || string.IsNullOrEmpty(realtimeLightPrefix)
                    || !lightComponent.name.StartsWith(realtimeLightPrefix)) {
                    continue;
                }

                if (!realtimeLights.Contains(lightComponent)) {
                    realtimeLights.Add(lightComponent);
                }
            }
        }

        EnsureRealtimeLightBaseIntensityCount();
    }

    void RemoveNullRealtimeLights()
    {
        for (int i = realtimeLights.Count - 1; i >= 0; i--) {
            if (realtimeLights[i] == null) {
                realtimeLights.RemoveAt(i);
                if (i < realtimeLightBaseIntensities.Count) {
                    realtimeLightBaseIntensities.RemoveAt(i);
                }
            }
        }
    }

    void EnsureRealtimeLightBaseIntensityCount()
    {
        while (realtimeLightBaseIntensities.Count < realtimeLights.Count) {
            int index = realtimeLightBaseIntensities.Count;
            Light lightComponent = realtimeLights[index];
            realtimeLightBaseIntensities.Add(lightComponent != null ? Mathf.Max(0.001f, lightComponent.intensity) : 1f);
        }

        while (realtimeLightBaseIntensities.Count > realtimeLights.Count) {
            realtimeLightBaseIntensities.RemoveAt(realtimeLightBaseIntensities.Count - 1);
        }
    }

    public void ScaleAllSecondaryLightsByBrightness(float normalizedBrightness)
    {
        float s = Mathf.Clamp01(normalizedBrightness);
        if (capturedBaseIntensities.Count == 0)
            CaptureBaseIntensities();
        Light primary = primaryLight;
        foreach (var pair in capturedBaseIntensities) {
            if (pair.Key == null || pair.Key == primary) continue;
            pair.Key.intensity = pair.Value * s;
        }
    }

    void ApplyIntensityToRealtimeLights(float primaryIntensity)
    {
        EnsureRealtimeLightBindings();
        if (realtimeLights.Count == 0) {
            return;
        }

        float maxBaseIntensity = 0.001f;
        for (int i = 0; i < realtimeLightBaseIntensities.Count; i++) {
            maxBaseIntensity = Mathf.Max(maxBaseIntensity, realtimeLightBaseIntensities[i]);
        }

        for (int i = 0; i < realtimeLights.Count; i++) {
            Light lightComponent = realtimeLights[i];
            if (lightComponent == null) {
                continue;
            }

            float ratio = i < realtimeLightBaseIntensities.Count ? realtimeLightBaseIntensities[i] / maxBaseIntensity : 1f;
            lightComponent.gameObject.SetActive(true);
            lightComponent.enabled = true;
            float cappedPrimary = Mathf.Min(Mathf.Max(0f, primaryIntensity), maxRealtimeSpotIntensity);
            lightComponent.intensity = cappedPrimary * ratio;
        }
    }

    void ApplyTemperatureToRealtimeLights(float colorTemperature, Color color)
    {
        EnsureRealtimeLightBindings();
        for (int i = 0; i < realtimeLights.Count; i++) {
            Light lightComponent = realtimeLights[i];
            if (lightComponent == null) {
                continue;
            }

            lightComponent.useColorTemperature = true;
            lightComponent.colorTemperature = colorTemperature;
            lightComponent.color = color;
        }
    }

    void ApplyRenderSettings(LightingProfile p)
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = p.ambientLightColor;
        RenderSettings.ambientIntensity = p.ambientIntensity;
        RenderSettings.reflectionIntensity = p.ambientIntensity > 0f ? Mathf.Clamp01(p.ambientIntensity) : 0f;
        RenderSettings.fog = p.enableFog;
        RenderSettings.fogColor = p.fogColor;
    }

    void ApplyTemperatureToEnvironment(LightingProfile p, Color temperatureTint)
    {
        Color baseAmbientColor = p != null ? p.ambientLightColor : RenderSettings.ambientLight;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = MultiplyColors(baseAmbientColor, temperatureTint);
        DynamicGI.UpdateEnvironment();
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
        appliedLiquidBrightness = Mathf.Max(0f, p.liquidBrightness * Mathf.Lerp(0.88f, 1.22f, intensity01) * randomBrightnessScale);
        appliedLiquidOpacityMultiplier = Mathf.Clamp(p.liquidOpacityMultiplier * randomOpacityScale, 0f, 2f);
        appliedLiquidSpecularBoost = Mathf.Max(0f, p.liquidSpecularBoost * Mathf.Lerp(0.92f, 1.28f, intensity01) * randomSpecularScale);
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
        appliedLiquidBrightness = Mathf.Max(0f, profile.liquidBrightness * Mathf.Lerp(0.92f, 1.18f, intensityMultiplier) * randomBrightnessScale);
        appliedLiquidOpacityMultiplier = Mathf.Clamp(profile.liquidOpacityMultiplier * randomOpacityScale, 0f, 2f);
        appliedLiquidSpecularBoost = Mathf.Max(0f, profile.liquidSpecularBoost * Mathf.Lerp(0.95f, 1.25f, intensityMultiplier) * randomSpecularScale);
        appliedFrozenProxyOpacityMultiplier = Mathf.Clamp(profile.frozenProxyOpacityMultiplier * Mathf.Lerp(0.95f, 1.08f, randomOpacityScale), 0.1f, 2f);
    }

    void ScaleLiquidReflectionStrength(float scale)
    {
        GameObject[] liquidObjects;
        try { liquidObjects = GameObject.FindGameObjectsWithTag("Liquid"); }
        catch (UnityException) { return; }
        for (int i = 0; i < liquidObjects.Length; i++) {
            if (liquidObjects[i] == null) continue;
            Renderer[] renderers = liquidObjects[i].GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++) {
                Renderer rend = renderers[r];
                if (rend == null || rend.sharedMaterial == null) continue;
                Material mat = rend.sharedMaterial;
                MaterialPropertyBlock block = new MaterialPropertyBlock();
                rend.GetPropertyBlock(block);
                // 반사 강도: scale^1.5
                if (mat.HasProperty("_ReflectionStr"))
                {
                    // Scene-sampled reflections already capture brightness; amplifying beyond base
                    // value causes white/opaque appearance. Only attenuate in dark scenes.
                    float reflScale = Mathf.Min(1f, Mathf.Pow(scale, 1.5f));
                    block.SetFloat("_ReflectionStr", mat.GetFloat("_ReflectionStr") * reflScale);
                }
                // 엣지 흰색 floor: scale^2 (어두울수록 mainLightColor로)
                if (mat.HasProperty("_LowLightEdgeWhiteFloor"))
                    block.SetFloat("_LowLightEdgeWhiteFloor", mat.GetFloat("_LowLightEdgeWhiteFloor") * scale * scale);
                // 저조도 엣지 가시성: scale^0.7
                if (mat.HasProperty("_LowLightEdgeVisibility"))
                    block.SetFloat("_LowLightEdgeVisibility", mat.GetFloat("_LowLightEdgeVisibility") * Mathf.Pow(scale, 0.7f));
                // FresnelMax 스케일 → lightIndependentAlpha의 baseEdgeAlpha를 줄임
                // FresnelMin보다 낮아지지 않도록 보호
                if (mat.HasProperty("_FresnelMax") && mat.HasProperty("_FresnelMin")) {
                    float baseMax = mat.GetFloat("_FresnelMax");
                    float baseMin = mat.GetFloat("_FresnelMin");
                    float scaledMax = Mathf.Max(baseMin, baseMax * Mathf.Pow(scale, 0.8f));
                    block.SetFloat("_FresnelMax", scaledMax);
                }
                rend.SetPropertyBlock(block);
            }
        }
    }

    void ClearLiquidPropertyBlocks()
    {
        GameObject[] liquidObjects;
        try { liquidObjects = GameObject.FindGameObjectsWithTag("Liquid"); }
        catch (UnityException) { return; }
        for (int i = 0; i < liquidObjects.Length; i++) {
            if (liquidObjects[i] == null) continue;
            Renderer[] renderers = liquidObjects[i].GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++) {
                if (renderers[r] != null)
                    renderers[r].SetPropertyBlock(new MaterialPropertyBlock());
            }
        }
    }

    void ApplyLiquidTemperatureTintOnly(float kelvin, LightingProfile fallbackProfile = null)
    {
        float normalized = Mathf.InverseLerp(2700f, 7500f, kelvin);
        Color temperatureTint = Color.Lerp(new Color(1f, 0.84f, 0.72f, 1f), new Color(0.84f, 0.93f, 1f, 1f), normalized);
        LightingProfile p = activeProfile != null ? activeProfile : (fallbackProfile != null ? fallbackProfile : profile);
        appliedLiquidTint = p != null ? MultiplyColors(p.liquidTint, temperatureTint) : temperatureTint;
        ApplyCurrentLiquidLighting();
    }

    public void RefreshSingleLiquidObject(Renderer renderer)
    {
        if (!synchronizeLiquidAppearance || renderer == null) return;
        LightingProfile effectiveProfile = activeProfile != null ? activeProfile : profile;
        if (effectiveProfile == null) return;
        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);
        block.SetColor("_LiquidLightingTint", effectiveProfile.affectLiquids ? appliedLiquidTint : Color.white);
        float scaledLiquidBrightness = appliedLiquidBrightness * Mathf.Sqrt(Mathf.Max(0f, globalBrightnessScale));
        block.SetFloat("_LiquidLightingBrightness", effectiveProfile.affectLiquids ? scaledLiquidBrightness : 1f);
        block.SetFloat("_LiquidLightingOpacityMultiplier", effectiveProfile.affectLiquids ? appliedLiquidOpacityMultiplier : 1f);
        block.SetFloat("_LiquidLightingSpecularBoost", effectiveProfile.affectLiquids ? appliedLiquidSpecularBoost : 1f);
        block.SetFloat("_LiquidSceneExposure", effectiveProfile.affectLiquids ? appliedLiquidSceneExposure : 1f);
        renderer.SetPropertyBlock(block);
    }

    void ApplyCurrentLiquidLighting()
    {
        if (!synchronizeLiquidAppearance) return;
        LightingProfile effectiveProfile = activeProfile != null ? activeProfile : profile;
        if (effectiveProfile == null) return;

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
                block.SetColor("_LiquidLightingTint", effectiveProfile.affectLiquids ? appliedLiquidTint : Color.white);
                float scaledLiquidBrightness = appliedLiquidBrightness * Mathf.Sqrt(Mathf.Max(0f, globalBrightnessScale));
                block.SetFloat("_LiquidLightingBrightness", effectiveProfile.affectLiquids ? scaledLiquidBrightness : 1f);
                block.SetFloat("_LiquidLightingOpacityMultiplier", effectiveProfile.affectLiquids ? appliedLiquidOpacityMultiplier : 1f);
                block.SetFloat("_LiquidLightingSpecularBoost", effectiveProfile.affectLiquids ? appliedLiquidSpecularBoost : 1f);
                block.SetFloat("_LiquidSceneExposure", effectiveProfile.affectLiquids ? appliedLiquidSceneExposure : 1f);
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
            if (lightComponent != null && lightComponent.type != LightType.Directional && !IsGeneratedScenarioLight(lightComponent)) {
                return lightComponent;
            }
        }

        Light[] sceneLights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        for (int i = 0; i < sceneLights.Length; i++) {
            Light lightComponent = sceneLights[i];
            if (lightComponent != null && lightComponent.name == "PrimaryAreaLight_Ceiling" && !IsGeneratedScenarioLight(lightComponent)) {
                return lightComponent;
            }
        }

        for (int i = 0; i < sceneLights.Length; i++) {
            Light lightComponent = sceneLights[i];
            if (lightComponent != null && lightComponent.type != LightType.Directional && !IsGeneratedScenarioLight(lightComponent)) {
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

    LightingTemperatureMode ResolveAppliedTemperatureMode()
    {
        if (temperatureMode != LightingTemperatureMode.Random) {
            return temperatureMode;
        }

        int index = Random.Range(0, 3);
        return index == 0
            ? LightingTemperatureMode.Warm
            : index == 1 ? LightingTemperatureMode.Neutral : LightingTemperatureMode.Cool;
    }

    float ResolveColorTemperature(LightingTemperatureMode mode, float fallbackMin, float fallbackMax)
    {
        Vector2 range = mode switch {
            LightingTemperatureMode.Warm => warmTemperatureRange,
            LightingTemperatureMode.Cool => coolTemperatureRange,
            LightingTemperatureMode.Neutral => neutralTemperatureRange,
            _ => new Vector2(fallbackMin, fallbackMax)
        };

        float min = Mathf.Min(range.x, range.y);
        float max = Mathf.Max(range.x, range.y);
        if (Mathf.Approximately(min, max)) {
            return min;
        }

        return Random.Range(min, max);
    }

    static Color TemperatureModeTint(LightingTemperatureMode mode, float colorTemperature)
    {
        if (mode == LightingTemperatureMode.Warm) {
            return new Color(1f, 0.86f, 0.68f, 1f);
        }

        if (mode == LightingTemperatureMode.Cool) {
            return new Color(0.78f, 0.88f, 1f, 1f);
        }

        float normalizedTemperature = Mathf.InverseLerp(2700f, 7600f, colorTemperature);
        return Color.Lerp(new Color(1f, 0.96f, 0.90f, 1f), new Color(0.94f, 0.97f, 1f, 1f), normalizedTemperature);
    }

    void ApplyTemperatureToGeneratedLights(float colorTemperature, Color temperatureTint)
    {
        for (int i = 0; i < generatedLocalLights.Count; i++) {
            Light lightComponent = generatedLocalLights[i];
            if (lightComponent == null) {
                continue;
            }

            lightComponent.useColorTemperature = true;
            lightComponent.colorTemperature = colorTemperature;
            lightComponent.color = temperatureTint;
        }
    }

    public static string TemperatureModeToLabel(LightingTemperatureMode mode)
    {
        switch (mode) {
            case LightingTemperatureMode.Warm:
                return "주황";
            case LightingTemperatureMode.Neutral:
                return "흰색";
            case LightingTemperatureMode.Cool:
                return "파랑";
            default:
                return "랜덤";
        }
    }

    static Color MultiplyColors(Color a, Color b)
    {
        return new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
    }
}

