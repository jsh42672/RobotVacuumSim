using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways]
[DisallowMultipleComponent]
public class MetaballReflectionLightRig : MonoBehaviour
{
    public enum BrightnessPreset
    {
        Low,
        Medium,
        High,
        Custom,
        VeryLow,
        VeryHigh,
        NearBlack,
        Dark,
        Blackout
    }

    public enum TemperaturePreset
    {
        Blue,
        Orange,
        White,
        WarmWhite,
        CoolWhite,
        DeepBlue
    }

    public enum LightDirection
    {
        East,
        West,
        South,
        North
    }

    public enum ElevationPreset
    {
        Degrees30,
        Degrees60
    }

    [Header("Target")]
    [SerializeField] private Light keyLight;
    [SerializeField] private Vector3 targetPoint = Vector3.zero;
    [SerializeField, Min(0.5f)] private float visualLightDistance = 5f;

    [Header("Preset")]
    [SerializeField] private BrightnessPreset brightness = BrightnessPreset.Medium;
    [SerializeField] private TemperaturePreset temperature = TemperaturePreset.White;
    [SerializeField] private LightDirection direction = LightDirection.East;
    [SerializeField] private ElevationPreset elevation = ElevationPreset.Degrees30;
    [SerializeField, Min(0f)] private float customIntensity = 2.4f;

    [Header("Environment")]
    [SerializeField] private bool controlAmbientLight = true;
    [SerializeField, Range(0f, 1f)] private float ambientStrength = 0.03f;
    [SerializeField] private Color ambientTint = new(0.68f, 0.74f, 0.78f, 1f);
    [SerializeField] private bool ensureReflectionProbe = true;
    [SerializeField] private bool ensureReflectionReferencePanels = true;
    [SerializeField] private bool ensureReflectionFillLights = true;
    [SerializeField] private ReflectionProbe reflectionProbe;
    [SerializeField] private Vector3 reflectionProbeSize = new(14f, 4f, 10f);
    [SerializeField, Min(0f)] private float reflectionProbeIntensity = 1.25f;
    [SerializeField] private bool preserveBakedProbeInEditMode = true;
    [SerializeField] private bool controlPostExposure = true;
    [SerializeField] private Volume exposureVolume;

    [Header("Auxiliary Reflection Lights")]
    [SerializeField] private Light northRimLight;
    [SerializeField] private Light southFillLight;
    [SerializeField] private Light eastSkimLight;
    [SerializeField] private Light westSkimLight;
    [SerializeField] private Light lowForwardGlintLight;
    [SerializeField] private Light robotRoomFillLight;

    [Header("Reflection Debug")]
    [SerializeField] private MeshRenderer targetLiquidRenderer;
    [SerializeField] private bool reflectionOnlyPreview = false;
    [SerializeField] private bool forceCentralOvalLiquidShape = false;
    [SerializeField, Range(0.5f, 0.8f)] private float targetLiquidDomainHalfExtent = 0.72f;
    [SerializeField] private bool showDiagnosticReflectionCards = false;

    [Header("Water Visibility Compensation")]
    [SerializeField, Range(0.25f, 2f)] private float waterVisibilityScale = 1f;
    [SerializeField, Range(0.25f, 2f)] private float waterContrastScale = 1f;
    [SerializeField, Range(0.01f, 0.45f)] private float lowLightAlphaFloor = 0.20f;

    [Header("Runtime Sweep")]
    [SerializeField] private bool autoCycleInPlayMode = false;
    [SerializeField, Min(0.25f)] private float cycleInterval = 1.5f;
    [SerializeField] private bool showRuntimeControls = true;

    [SerializeField, HideInInspector] private string currentPresetLabel;

    private float cycleTimer;
    private int cycleIndex;
    private int forceShapeFramesRemaining;
    private MaterialPropertyBlock debugPropertyBlock;
    private const int ForceShapeFrameCount = 4;
    private static readonly BrightnessPreset[] SweepBrightnessPresets =
    {
        BrightnessPreset.Blackout,
        BrightnessPreset.NearBlack,
        BrightnessPreset.Dark,
        BrightnessPreset.VeryLow,
        BrightnessPreset.Low,
        BrightnessPreset.Medium,
        BrightnessPreset.High
    };
    private static readonly TemperaturePreset[] SweepTemperaturePresets =
    {
        TemperaturePreset.Orange,
        TemperaturePreset.WarmWhite,
        TemperaturePreset.White,
        TemperaturePreset.CoolWhite,
        TemperaturePreset.Blue,
        TemperaturePreset.DeepBlue
    };
    private static readonly int DepthFadeDistanceId = Shader.PropertyToID("_DepthFadeDistance");
    private static readonly int ContactAlphaId = Shader.PropertyToID("_ContactAlpha");
    private static readonly int ContactDarkeningId = Shader.PropertyToID("_ContactDarkening");

    public string CurrentPresetLabel => currentPresetLabel;

    private void Reset()
    {
        keyLight = GetComponentInChildren<Light>();
    }

    private void OnEnable()
    {
        forceShapeFramesRemaining = ForceShapeFrameCount;
        ApplyCurrentPreset();
    }

    private void OnValidate()
    {
        visualLightDistance = Mathf.Max(0.5f, visualLightDistance);
        customIntensity = Mathf.Max(0f, customIntensity);
        ambientStrength = Mathf.Clamp01(ambientStrength);
        cycleInterval = Mathf.Max(0.25f, cycleInterval);
        reflectionProbeIntensity = Mathf.Max(0f, reflectionProbeIntensity);
        targetLiquidDomainHalfExtent = Mathf.Clamp(targetLiquidDomainHalfExtent, 0.5f, 0.8f);
        ApplyCurrentPreset(false);
        ApplyReflectionDebugMode();
    }

    private void Update()
    {
        if (!Application.isPlaying || !autoCycleInPlayMode)
        {
            return;
        }

        cycleTimer += Time.deltaTime;
        if (cycleTimer < cycleInterval)
        {
            return;
        }

        cycleTimer = 0f;
        ApplyCombinationIndex(++cycleIndex);
    }

    private void LateUpdate()
    {
        if (forceShapeFramesRemaining <= 0)
        {
            return;
        }

        EnsureCentralOvalLiquidShape();
        ApplyReflectionDebugMode();
        forceShapeFramesRemaining--;
    }

    private void OnGUI()
    {
        if (!Application.isPlaying || !showRuntimeControls)
        {
            return;
        }

        GUILayout.BeginArea(new Rect(12f, 12f, 260f, 280f), GUI.skin.box);
        GUILayout.Label("Reflection Light Rig");
        GUILayout.Label(currentPresetLabel);
        autoCycleInPlayMode = GUILayout.Toggle(autoCycleInPlayMode, "Auto Cycle");

        bool nextReflectionOnlyPreview = GUILayout.Toggle(reflectionOnlyPreview, "Reflection Only Preview");
        if (nextReflectionOnlyPreview != reflectionOnlyPreview)
        {
            reflectionOnlyPreview = nextReflectionOnlyPreview;
            ApplyReflectionDebugMode();
        }

        if (GUILayout.Button("Refresh Reflection Probe"))
        {
            RefreshReflectionProbeNow();
        }

        if (GUILayout.Button("Next Brightness"))
        {
            NextBrightness();
        }

        if (GUILayout.Button("Next Temperature"))
        {
            NextTemperature();
        }

        if (GUILayout.Button("Next Direction"))
        {
            NextDirection();
        }

        if (GUILayout.Button("Toggle 30 / 60 Degrees"))
        {
            ToggleElevation();
        }

        if (GUILayout.Button("Next Sweep Combination"))
        {
            NextSweepCombination();
        }

        GUILayout.EndArea();
    }

    public void Configure(
        BrightnessPreset newBrightness,
        TemperaturePreset newTemperature,
        LightDirection newDirection,
        ElevationPreset newElevation)
    {
        brightness = newBrightness;
        temperature = newTemperature;
        direction = newDirection;
        elevation = newElevation;
        ApplyCurrentPreset();
    }

    [ContextMenu("Apply Current Preset")]
    public void ApplyCurrentPreset()
    {
        ApplyCurrentPreset(true);
    }

    private void ApplyCurrentPreset(bool ensureEnvironment)
    {
        EnsureKeyLight();
        if (keyLight == null)
        {
            return;
        }

        keyLight.type = LightType.Directional;
        keyLight.intensity = GetIntensity();
        keyLight.color = Color.white;
        keyLight.useColorTemperature = true;
        keyLight.colorTemperature = GetColorTemperature();
        keyLight.transform.position = GetVisualLightPosition();
        keyLight.transform.rotation = Quaternion.LookRotation(GetLightRayDirection(), Vector3.up);

        if (ensureEnvironment)
        {
            EnsureCentralOvalLiquidShape();
        }

        if (ensureReflectionFillLights)
        {
            EnsureAuxiliaryLights();
            ConfigureValidationRoomFillLight();
        }

        if (controlAmbientLight)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            Color tintedAmbient = Color.Lerp(ambientTint, GetLightTint(), 0.35f);
            RenderSettings.ambientLight = tintedAmbient * ambientStrength * GetAmbientMultiplier();
            RenderSettings.reflectionIntensity = GetEnvironmentReflectionIntensity();
        }

        if (controlPostExposure)
        {
            EnsureExposureVolume();
            ConfigurePostExposure();
            ConfigureCameraPostProcessing();
        }

        if (ensureEnvironment)
        {
            EnsureReflectionLabEnvironment();
        }

        ApplyReflectionDebugMode();
        currentPresetLabel = $"{brightness} / {temperature} / {direction} / {GetElevationDegrees():0} deg";
    }

    [ContextMenu("Toggle Reflection Only Preview")]
    public void ToggleReflectionOnlyPreview()
    {
        reflectionOnlyPreview = !reflectionOnlyPreview;
        ApplyReflectionDebugMode();
    }

    [ContextMenu("Refresh Reflection Probe Now")]
    public void RefreshReflectionProbeNow()
    {
        EnsureReflectionProbe();
        if (ensureReflectionFillLights)
        {
            EnsureAuxiliaryLights();
        }

        EnsureReflectionReferencePanels();
        RenderReflectionProbeIfReady();
    }

    [ContextMenu("Next Temperature")]
    public void NextTemperature()
    {
        int index = System.Array.IndexOf(SweepTemperaturePresets, temperature);
        temperature = SweepTemperaturePresets[(Mathf.Max(0, index) + 1) % SweepTemperaturePresets.Length];
        ApplyCurrentPreset();
    }

    [ContextMenu("Next Direction")]
    public void NextDirection()
    {
        direction = (LightDirection)(((int)direction + 1) % 4);
        ApplyCurrentPreset();
    }

    [ContextMenu("Toggle Elevation")]
    public void ToggleElevation()
    {
        elevation = elevation == ElevationPreset.Degrees30 ? ElevationPreset.Degrees60 : ElevationPreset.Degrees30;
        ApplyCurrentPreset();
    }

    [ContextMenu("Next Brightness")]
    public void NextBrightness()
    {
        int index = System.Array.IndexOf(SweepBrightnessPresets, brightness);
        brightness = SweepBrightnessPresets[(Mathf.Max(0, index) + 1) % SweepBrightnessPresets.Length];
        ApplyCurrentPreset();
    }

    [ContextMenu("Next Sweep Combination")]
    public void NextSweepCombination()
    {
        ApplyCombinationIndex(++cycleIndex);
    }

    private void ApplyCombinationIndex(int index)
    {
        int brightnessCount = SweepBrightnessPresets.Length;
        int temperatureCount = SweepTemperaturePresets.Length;
        int directionCount = 4;
        int elevationCount = 2;
        int wrapped = Mathf.Abs(index) % (brightnessCount * temperatureCount * directionCount * elevationCount);

        brightness = SweepBrightnessPresets[wrapped % brightnessCount];
        wrapped /= brightnessCount;
        temperature = SweepTemperaturePresets[wrapped % temperatureCount];
        wrapped /= temperatureCount;
        direction = (LightDirection)(wrapped % directionCount);
        wrapped /= directionCount;
        elevation = (ElevationPreset)(wrapped % elevationCount);

        ApplyCurrentPreset();
    }

    private void EnsureKeyLight()
    {
        if (keyLight != null)
        {
            return;
        }

        Transform keyLightTransform = transform.Find("Key Directional Light");
        if (keyLightTransform != null)
        {
            keyLight = keyLightTransform.GetComponent<Light>();
        }

        if (keyLight != null)
        {
            return;
        }

        Light[] childLights = GetComponentsInChildren<Light>();
        foreach (Light childLight in childLights)
        {
            if (childLight != null && childLight.type == LightType.Directional)
            {
                keyLight = childLight;
                return;
            }
        }

        keyLight = GetComponentInChildren<Light>();
    }

    private void EnsureAuxiliaryLights()
    {
        float keyIntensity = GetIntensity();
        Color presetTint = GetLightTint();
        Color mostlyWhiteTint = Color.Lerp(presetTint, Color.white, 0.72f);

        ConfigureAuxiliaryLight(
            ref northRimLight,
            "North Rim Glint Light",
            LightType.Point,
            targetPoint + new Vector3(0f, 1.55f, 3.45f),
            targetPoint,
            Color.Lerp(mostlyWhiteTint, Color.white, 0.65f),
            keyIntensity * 0.18f,
            5.2f,
            80f);

        ConfigureAuxiliaryLight(
            ref southFillLight,
            "South Soft Fill Light",
            LightType.Point,
            targetPoint + new Vector3(0f, 1.2f, -3.15f),
            targetPoint,
            Color.Lerp(mostlyWhiteTint, new Color(0.88f, 0.92f, 0.96f, 1f), 0.35f),
            keyIntensity * 0.10f,
            5.4f,
            80f);

        ConfigureAuxiliaryLight(
            ref eastSkimLight,
            "East Warm Skim Light",
            LightType.Spot,
            targetPoint + new Vector3(3.35f, 0.65f, 0.45f),
            targetPoint + new Vector3(0f, 0.12f, 0f),
            Color.Lerp(mostlyWhiteTint, new Color(1f, 0.82f, 0.62f, 1f), 0.28f),
            keyIntensity * 0.16f,
            4.8f,
            54f);

        ConfigureAuxiliaryLight(
            ref westSkimLight,
            "West Cool Skim Light",
            LightType.Spot,
            targetPoint + new Vector3(-3.35f, 0.65f, -0.45f),
            targetPoint + new Vector3(0f, 0.12f, 0f),
            Color.Lerp(mostlyWhiteTint, new Color(0.68f, 0.82f, 1f, 1f), 0.28f),
            keyIntensity * 0.16f,
            4.8f,
            54f);

        ConfigureAuxiliaryLight(
            ref lowForwardGlintLight,
            "Low Forward White Glint Light",
            LightType.Spot,
            targetPoint + new Vector3(0f, 0.48f, -2.65f),
            targetPoint + new Vector3(0f, 0.06f, 0.1f),
            Color.Lerp(mostlyWhiteTint, Color.white, 0.82f),
            keyIntensity * 0.24f,
            4.2f,
            46f);
    }

    private void ConfigureValidationRoomFillLight()
    {
        if (robotRoomFillLight == null)
        {
            GameObject fillObject = GameObject.Find("Robot Room Wall Fill Light");
            if (fillObject != null)
            {
                robotRoomFillLight = fillObject.GetComponent<Light>();
            }
        }

        if (robotRoomFillLight == null)
        {
            return;
        }

        robotRoomFillLight.type = LightType.Point;
        robotRoomFillLight.shadows = LightShadows.None;
        robotRoomFillLight.intensity = GetRoomFillIntensity();
        robotRoomFillLight.color = Color.Lerp(GetLightTint(), new Color(1f, 0.92f, 0.80f, 1f), 0.35f);
        robotRoomFillLight.range = Mathf.Lerp(2.0f, 5.2f, Mathf.Clamp01(GetRoomFillIntensity() / 1.15f));
    }

    private float GetRoomFillIntensity()
    {
        return brightness switch
        {
            BrightnessPreset.Blackout => 0.0f,
            BrightnessPreset.NearBlack => 0.0f,
            BrightnessPreset.Dark => 0.012f,
            BrightnessPreset.VeryLow => 0.055f,
            BrightnessPreset.Low => 0.18f,
            BrightnessPreset.Medium => 0.65f,
            BrightnessPreset.High => 1.15f,
            BrightnessPreset.VeryHigh => 1.55f,
            BrightnessPreset.Custom => Mathf.Lerp(0.0f, 1.55f, Mathf.Clamp01(Mathf.InverseLerp(0.0f, 7.2f, customIntensity))),
            _ => 0.65f
        };
    }

    private float GetEnvironmentReflectionIntensity()
    {
        return brightness switch
        {
            BrightnessPreset.Blackout => 0.0f,
            BrightnessPreset.NearBlack => 0.0f,
            BrightnessPreset.Dark => 0.006f,
            BrightnessPreset.VeryLow => 0.018f,
            BrightnessPreset.Low => 0.08f,
            BrightnessPreset.Medium => 0.55f,
            BrightnessPreset.High => 1.0f,
            BrightnessPreset.VeryHigh => 1.15f,
            BrightnessPreset.Custom => Mathf.Lerp(0.02f, 1.15f, Mathf.Clamp01(Mathf.InverseLerp(0.02f, 7.2f, customIntensity))),
            _ => 0.55f
        };
    }

    private void EnsureExposureVolume()
    {
        if (exposureVolume == null)
        {
            GameObject existing = GameObject.Find("Lighting Spectrum Exposure Volume");
            if (existing != null)
            {
                exposureVolume = existing.GetComponent<Volume>();
            }
        }

        if (exposureVolume == null)
        {
            GameObject volumeObject = new("Lighting Spectrum Exposure Volume");
            volumeObject.transform.SetParent(transform, false);
            exposureVolume = volumeObject.AddComponent<Volume>();
        }

        exposureVolume.isGlobal = true;
        exposureVolume.priority = 80f;
        exposureVolume.weight = 1f;

        if (exposureVolume.sharedProfile == null)
        {
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "LightingSpectrumExposureProfile_Runtime";
            exposureVolume.sharedProfile = profile;
        }
    }

    private void ConfigurePostExposure()
    {
        if (exposureVolume == null || exposureVolume.sharedProfile == null)
        {
            return;
        }

        VolumeProfile profile = exposureVolume.sharedProfile;
        if (!profile.TryGet(out ColorAdjustments colorAdjustments))
        {
            colorAdjustments = profile.Add<ColorAdjustments>(true);
        }

        colorAdjustments.active = true;
        colorAdjustments.postExposure.overrideState = true;
        colorAdjustments.postExposure.value = GetPostExposureCompensation();
    }

    private void ConfigureCameraPostProcessing()
    {
        Camera[] cameras = FindObjectsByType<Camera>();
        foreach (Camera camera in cameras)
        {
            UniversalAdditionalCameraData cameraData = camera.GetComponent<UniversalAdditionalCameraData>();
            if (cameraData == null)
            {
                continue;
            }

            cameraData.renderPostProcessing = true;
        }
    }

    private float GetPostExposureCompensation()
    {
        return brightness switch
        {
            BrightnessPreset.Blackout => -7.0f,
            BrightnessPreset.NearBlack => -6.0f,
            BrightnessPreset.Dark => -4.75f,
            BrightnessPreset.VeryLow => -3.15f,
            BrightnessPreset.Low => -1.35f,
            BrightnessPreset.Medium => 0.0f,
            BrightnessPreset.High => 0.35f,
            BrightnessPreset.VeryHigh => 0.55f,
            BrightnessPreset.Custom => Mathf.Lerp(-5.5f, 0.55f, Mathf.Clamp01(Mathf.InverseLerp(0.0004f, 7.2f, customIntensity))),
            _ => 0.0f
        };
    }

    private void ConfigureAuxiliaryLight(
        ref Light light,
        string lightName,
        LightType lightType,
        Vector3 position,
        Vector3 lookAt,
        Color color,
        float intensity,
        float range,
        float spotAngle)
    {
        light = EnsureAuxiliaryLight(ref light, lightName);
        light.type = lightType;
        light.shadows = LightShadows.None;
        light.renderMode = LightRenderMode.ForcePixel;
        light.useColorTemperature = false;
        light.color = color;
        light.intensity = Mathf.Max(0f, intensity);
        light.range = Mathf.Max(0.1f, range);
        light.spotAngle = spotAngle;
        light.innerSpotAngle = Mathf.Max(1f, spotAngle * 0.42f);
        light.transform.position = position;

        Vector3 lookDirection = lookAt - position;
        if (lookDirection.sqrMagnitude > 0.0001f)
        {
            light.transform.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
        }
    }

    private Light EnsureAuxiliaryLight(ref Light light, string lightName)
    {
        if (light != null)
        {
            return light;
        }

        Transform existingLight = transform.Find(lightName);
        if (existingLight != null)
        {
            light = existingLight.GetComponent<Light>();
        }

        if (light != null)
        {
            return light;
        }

        GameObject lightObject = new(lightName, typeof(Light));
        lightObject.transform.SetParent(transform, false);
        light = lightObject.GetComponent<Light>();
        return light;
    }

    private void EnsureCentralOvalLiquidShape()
    {
        if (!forceCentralOvalLiquidShape)
        {
            return;
        }

        MetaballLiquidVariant liquid = FindTargetLiquidVariant();
        if (liquid == null)
        {
            return;
        }

        liquid.ConfigureShapeOnly(
            MetaballLiquidVariant.ShapePreset.RandomImpactSplat,
            18427,
            28,
            new Vector2(0.90f, 0.74f),
            0.032f,
            new Vector2(3.6f, 3.35f),
            0.42f,
            resetDropTransform: false);

        if (liquid.TryGetComponent(out MCBlob blob))
        {
            blob.SetDomainHalfExtent(targetLiquidDomainHalfExtent);
            blob.RefreshBlobSources();
        }

        if (liquid.TryGetComponent(out MetaballDropController dropController))
        {
            dropController.ApplySettledState();
        }

        if (liquid.TryGetComponent(out MeshRenderer renderer))
        {
            targetLiquidRenderer = renderer;
            ApplyReflectionOverdriveBlock(renderer);
        }
    }

    private MetaballLiquidVariant FindTargetLiquidVariant()
    {
        if (targetLiquidRenderer != null
            && targetLiquidRenderer.TryGetComponent(out MetaballLiquidVariant targetLiquid))
        {
            return targetLiquid;
        }

        MetaballLiquidVariant[] liquids = FindObjectsByType<MetaballLiquidVariant>(FindObjectsInactive.Exclude);
        float bestDistance = float.MaxValue;
        MetaballLiquidVariant bestLiquid = null;
        foreach (MetaballLiquidVariant liquid in liquids)
        {
            if (liquid == null)
            {
                continue;
            }

            float distance = Vector3.SqrMagnitude(liquid.transform.position - targetPoint);
            if (distance >= bestDistance)
            {
                continue;
            }

            bestLiquid = liquid;
            bestDistance = distance;
        }

        return bestLiquid;
    }

    private void ApplyReflectionOverdriveBlock(MeshRenderer renderer)
    {
        if (renderer == null)
        {
            return;
        }

        if (renderer.TryGetComponent(out MetaballLiquidAppearance appearance))
        {
            appearance.ApplyNow();
            return;
        }

        float brightness01 = GetBrightness01();
        float fresnelMin = Mathf.Lerp(0.025f, 0.04f, brightness01);
        float fresnelMax = Mathf.Lerp(0.24f, 0.36f, brightness01);
        float edgeBoost = Mathf.Lerp(0.045f, 0.10f, brightness01);
        float tintStrength = Mathf.Lerp(0.002f, 0.004f, brightness01);
        float waterDarkening = Mathf.Lerp(0.97f, 0.91f, brightness01);
        float specularStrength = Mathf.Lerp(1.5f, 4.0f, brightness01);
        float reflectionStrength = Mathf.Lerp(0.22f, 0.78f, brightness01);
        float reflectionColorSaturation = Mathf.Lerp(0.12f, 0.30f, brightness01);
        float threshold = Mathf.Lerp(0.12f, 0.08f, brightness01);
        float softness = Mathf.Lerp(1.2f, 2.4f, brightness01);
        float darkAlphaScale = Mathf.Lerp(lowLightAlphaFloor * 0.30f, 0.08f, brightness01);
        float visibilityBoost = Mathf.Lerp(0.62f, 0.82f, brightness01) * waterVisibilityScale;
        float alphaCompensation = Mathf.Lerp(0.003f, 0.01f, brightness01) * waterVisibilityScale;
        float backgroundContrast = Mathf.Lerp(0.05f, 0.13f, brightness01) * waterContrastScale;
        float brightSceneDarkening = Mathf.Lerp(0.01f, 0.04f, brightness01) * waterContrastScale;
        float silhouetteStrength = Mathf.Lerp(0.04f, 0.10f, brightness01) * waterContrastScale;
        if (renderer.TryGetComponent(out MetaballPlanarReflection _))
        {
            specularStrength *= 0.55f;
            reflectionStrength *= 0.28f;
        }

        debugPropertyBlock ??= new MaterialPropertyBlock();
        renderer.GetPropertyBlock(debugPropertyBlock);
        debugPropertyBlock.SetColor("_WaterColor", new Color(0.96f, 0.98f, 1.0f, 1f));
        debugPropertyBlock.SetFloat("_TintStrength", tintStrength);
        debugPropertyBlock.SetFloat("_WaterDarkening", waterDarkening);
        debugPropertyBlock.SetFloat("_Smoothness", 0.995f);
        debugPropertyBlock.SetFloat("_SpecularStrength", specularStrength);
        debugPropertyBlock.SetFloat("_FresnelPower", 2.0f);
        debugPropertyBlock.SetFloat("_FresnelMin", fresnelMin);
        debugPropertyBlock.SetFloat("_FresnelMax", fresnelMax);
        debugPropertyBlock.SetFloat("_NormalSmoothing", 0.52f);
        debugPropertyBlock.SetFloat("_NormalNoiseStr", 0.042f);
        debugPropertyBlock.SetFloat("_NormalNoiseScale", 6.4f);
        debugPropertyBlock.SetFloat("_MicroRippleStr", 0.020f);
        debugPropertyBlock.SetFloat("_MicroRippleScale", 22.0f);
        debugPropertyBlock.SetFloat("_RefractionStr", 0.050f);
        debugPropertyBlock.SetFloat("_ReflectionStr", reflectionStrength);
        debugPropertyBlock.SetFloat("_ReflectionColorSaturation", reflectionColorSaturation);
        debugPropertyBlock.SetFloat("_EdgeAlphaBoost", edgeBoost);
        debugPropertyBlock.SetFloat("_LightVisibilityThreshold", threshold);
        debugPropertyBlock.SetFloat("_LightVisibilitySoftness", softness);
        debugPropertyBlock.SetFloat("_DarkAlphaScale", darkAlphaScale);
        debugPropertyBlock.SetFloat("_VisibilityBoost", visibilityBoost);
        debugPropertyBlock.SetFloat("_AlphaCompensation", alphaCompensation);
        debugPropertyBlock.SetFloat("_BackgroundContrast", backgroundContrast);
        debugPropertyBlock.SetFloat("_BrightSceneDarkening", brightSceneDarkening);
        debugPropertyBlock.SetFloat("_SilhouetteStrength", silhouetteStrength);
        debugPropertyBlock.SetFloat(DepthFadeDistanceId, 0.07f);
        debugPropertyBlock.SetFloat(ContactAlphaId, Mathf.Lerp(0.03f, 0.065f, brightness01));
        debugPropertyBlock.SetFloat(ContactDarkeningId, Mathf.Lerp(0.06f, 0.14f, brightness01));
        renderer.SetPropertyBlock(debugPropertyBlock);
    }

    private void EnsureReflectionLabEnvironment()
    {
        if (ensureReflectionFillLights)
        {
            EnsureAuxiliaryLights();
        }

        if (ensureReflectionProbe)
        {
            EnsureReflectionProbe();
        }

        if (ensureReflectionReferencePanels)
        {
            EnsureReflectionReferencePanels();
        }

        RenderReflectionProbeIfReady();
    }

    private void EnsureReflectionProbe()
    {
        if (reflectionProbe == null)
        {
            Transform existingProbe = transform.Find("Liquid Reflection Probe");
            if (existingProbe != null)
            {
                reflectionProbe = existingProbe.GetComponent<ReflectionProbe>();
            }
        }

        if (reflectionProbe == null)
        {
            GameObject probeObject = new("Liquid Reflection Probe", typeof(ReflectionProbe));
            probeObject.transform.SetParent(transform, false);
            reflectionProbe = probeObject.GetComponent<ReflectionProbe>();
        }

        reflectionProbe.transform.position = targetPoint + Vector3.up * 1.2f;
        reflectionProbe.transform.rotation = Quaternion.identity;
        bool useBakedEditorPreview = !Application.isPlaying
            && preserveBakedProbeInEditMode
            && reflectionProbe.bakedTexture != null;
        reflectionProbe.mode = useBakedEditorPreview
            ? ReflectionProbeMode.Baked
            : ReflectionProbeMode.Realtime;
        if (!useBakedEditorPreview)
        {
            reflectionProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            reflectionProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        }
        reflectionProbe.clearFlags = ReflectionProbeClearFlags.Skybox;
        reflectionProbe.boxProjection = true;
        reflectionProbe.hdr = true;
        reflectionProbe.renderDynamicObjects = true;
        reflectionProbe.importance = 100;
        reflectionProbe.blendDistance = 0f;
        reflectionProbe.intensity = reflectionProbeIntensity;
        reflectionProbe.resolution = 512;
        reflectionProbe.size = reflectionProbeSize;
        reflectionProbe.center = Vector3.zero;
        reflectionProbe.cullingMask = ~0;
    }

    private void RenderReflectionProbeIfReady()
    {
        if (reflectionProbe == null
            || !reflectionProbe.gameObject.activeInHierarchy
            || reflectionProbe.mode != ReflectionProbeMode.Realtime)
        {
            return;
        }

        reflectionProbe.RenderProbe();
    }

    private void ApplyReflectionDebugMode()
    {
        EnsureTargetLiquidRenderer();
        if (targetLiquidRenderer == null)
        {
            return;
        }

        targetLiquidRenderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
        if (reflectionProbe != null)
        {
            targetLiquidRenderer.probeAnchor = reflectionProbe.transform;
        }

        ApplyReflectionOverdriveBlock(targetLiquidRenderer);

        debugPropertyBlock ??= new MaterialPropertyBlock();
        targetLiquidRenderer.GetPropertyBlock(debugPropertyBlock);
        debugPropertyBlock.SetFloat("_ReflectionDebugMode", reflectionOnlyPreview ? 1f : 0f);
        targetLiquidRenderer.SetPropertyBlock(debugPropertyBlock);
    }

    private void EnsureTargetLiquidRenderer()
    {
        if (targetLiquidRenderer != null)
        {
            return;
        }

        MetaballLiquidVariant[] liquids = FindObjectsByType<MetaballLiquidVariant>(FindObjectsInactive.Exclude);
        float bestDistance = float.MaxValue;
        foreach (MetaballLiquidVariant liquid in liquids)
        {
            if (liquid == null || !liquid.TryGetComponent(out MeshRenderer renderer))
            {
                continue;
            }

            float distance = Vector3.SqrMagnitude(liquid.transform.position - targetPoint);
            if (distance >= bestDistance)
            {
                continue;
            }

            targetLiquidRenderer = renderer;
            bestDistance = distance;
        }
    }

    private void EnsureReflectionReferencePanels()
    {
        float practicalEmission = GetPracticalEmission();
        Color practicalTint = Color.Lerp(GetLightTint(), Color.white, 0.08f);
        EnsureReferencePanel(
            "Practical Wall Downlight Left",
            targetPoint + new Vector3(-1.35f, 1.62f, 4.70f),
            new Vector3(0.13f, 0.055f, 0.025f),
            practicalTint,
            practicalEmission);
        EnsureReferencePanel(
            "Practical Wall Downlight Center",
            targetPoint + new Vector3(0.10f, 1.58f, 4.70f),
            new Vector3(0.11f, 0.05f, 0.025f),
            practicalTint,
            practicalEmission * 0.82f);
        EnsureReferencePanel(
            "Practical Wall Downlight Right",
            targetPoint + new Vector3(1.62f, 1.66f, 4.70f),
            new Vector3(0.12f, 0.052f, 0.025f),
            practicalTint,
            practicalEmission * 0.92f);
        EnsureReferencePanel(
            "Overhead White Reflection Strip",
            targetPoint + new Vector3(0f, 3.2f, 0.45f),
            new Vector3(12f, 0.05f, 0.75f),
            Color.white,
            2.2f,
            showDiagnosticReflectionCards);
        EnsureReferencePanel(
            "Overhead Front White Reflection Strip",
            targetPoint + new Vector3(0f, 3.18f, -2.25f),
            new Vector3(12f, 0.05f, 0.9f),
            Color.white,
            2.8f,
            showDiagnosticReflectionCards);
        EnsureReferencePanel(
            "Overhead Rear White Reflection Strip",
            targetPoint + new Vector3(0f, 3.16f, 2.2f),
            new Vector3(12f, 0.05f, 0.9f),
            Color.white,
            1.8f,
            showDiagnosticReflectionCards);
        EnsureReferencePanel(
            "Overhead Dark Reflection Strip",
            targetPoint + new Vector3(0f, 3.26f, -0.65f),
            new Vector3(12f, 0.05f, 0.28f),
            new Color(0.02f, 0.025f, 0.03f, 1f),
            0f);
        EnsureReferencePanel(
            "Warm Side Reflection Strip",
            targetPoint + new Vector3(5.1f, 1.45f, 0f),
            new Vector3(0.06f, 2.6f, 8.5f),
            new Color(1f, 0.78f, 0.56f, 1f),
            0.9f);
        EnsureReferencePanel(
            "Cool Side Reflection Strip",
            targetPoint + new Vector3(-5.1f, 1.45f, 0f),
            new Vector3(0.06f, 2.6f, 8.5f),
            new Color(0.62f, 0.78f, 1f, 1f),
            0.9f);
        EnsureReferencePanel(
            "North White Reflection Band",
            targetPoint + new Vector3(0f, 1.65f, 4.75f),
            new Vector3(9.5f, 0.45f, 0.06f),
            Color.white,
            1.8f,
            showDiagnosticReflectionCards);
        EnsureReferencePanel(
            "Overhead Thin White Reflection Line A",
            targetPoint + new Vector3(0f, 3.31f, -1.35f),
            new Vector3(12f, 0.035f, 0.08f),
            Color.white,
            3.0f);
        EnsureReferencePanel(
            "Overhead Thin White Reflection Line B",
            targetPoint + new Vector3(0f, 3.33f, 1.45f),
            new Vector3(10f, 0.035f, 0.07f),
            Color.white,
            2.4f);
        EnsureReferencePanel(
            "Overhead Cool Reflection Needle",
            targetPoint + new Vector3(-2.25f, 3.34f, 0.05f),
            new Vector3(0.12f, 0.035f, 5.2f),
            new Color(0.62f, 0.78f, 1f, 1f),
            1.0f);
        EnsureReferencePanel(
            "Overhead Warm Reflection Needle",
            targetPoint + new Vector3(2.25f, 3.34f, -0.05f),
            new Vector3(0.12f, 0.035f, 5.2f),
            new Color(1f, 0.78f, 0.56f, 1f),
            1.0f);
        EnsureReferencePanel(
            "Low Front White Glint Card",
            targetPoint + new Vector3(0f, 0.48f, -4.25f),
            new Vector3(5.0f, 0.28f, 0.06f),
            Color.white,
            2.2f,
            showDiagnosticReflectionCards);
        EnsureReferencePanel(
            "Low Rear Cool Glint Card",
            targetPoint + new Vector3(-2.75f, 0.82f, 4.35f),
            new Vector3(3.4f, 0.35f, 0.06f),
            new Color(0.62f, 0.78f, 1f, 1f),
            0.9f,
            showDiagnosticReflectionCards);
        EnsureReferencePanel(
            "Low Rear Warm Glint Card",
            targetPoint + new Vector3(2.75f, 0.82f, 4.35f),
            new Vector3(3.4f, 0.35f, 0.06f),
            new Color(1f, 0.78f, 0.56f, 1f),
            0.9f,
            showDiagnosticReflectionCards);
    }

    private void EnsureReferencePanel(
        string panelName,
        Vector3 position,
        Vector3 scale,
        Color color,
        float emissionStrength,
        bool active = true)
    {
        Transform panelTransform = transform.Find(panelName);
        GameObject panel;
        if (panelTransform == null)
        {
            panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = panelName;
            panel.transform.SetParent(transform, true);
        }
        else
        {
            panel = panelTransform.gameObject;
        }

        panel.transform.position = position;
        panel.transform.rotation = Quaternion.identity;
        panel.transform.localScale = scale;
        panel.SetActive(active);

        if (panel.TryGetComponent(out Collider collider))
        {
            collider.enabled = false;
        }

        MeshRenderer renderer = panel.GetComponent<MeshRenderer>();
        if (renderer == null)
        {
            renderer = panel.AddComponent<MeshRenderer>();
        }

        Material material = renderer.sharedMaterial;
        if (material == null || material.name != panelName + " Material")
        {
            material = CreateReferenceMaterial(panelName, color, emissionStrength);
            renderer.sharedMaterial = material;
        }
        else
        {
            UpdateReferenceMaterial(material, color, emissionStrength);
        }
    }

    private Material CreateReferenceMaterial(string panelName, Color color, float emissionStrength)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        Material material = new(shader)
        {
            name = panelName + " Material"
        };
        UpdateReferenceMaterial(material, color, emissionStrength);
        return material;
    }

    private void UpdateReferenceMaterial(Material material, Color color, float emissionStrength)
    {
        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", color);
        }

        if (material.HasProperty("_Color"))
        {
            material.SetColor("_Color", color);
        }

        if (material.HasProperty("_Smoothness"))
        {
            material.SetFloat("_Smoothness", 0.65f);
        }

        if (!material.HasProperty("_EmissionColor"))
        {
            return;
        }

        Color emissionColor = color * Mathf.Max(0f, emissionStrength);
        emissionColor.a = 1f;
        material.SetColor("_EmissionColor", emissionColor);
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;

        if (emissionStrength > 0f)
        {
            material.EnableKeyword("_EMISSION");
        }
        else
        {
            material.DisableKeyword("_EMISSION");
        }
    }

    private float GetBrightness01()
    {
        return brightness switch
        {
            BrightnessPreset.VeryLow => 0f,
            BrightnessPreset.NearBlack => 0f,
            BrightnessPreset.Dark => 0f,
            BrightnessPreset.Blackout => 0f,
            BrightnessPreset.Low => 0f,
            BrightnessPreset.Medium => 0.5f,
            BrightnessPreset.High => 1f,
            BrightnessPreset.VeryHigh => 1f,
            BrightnessPreset.Custom => Mathf.InverseLerp(0.8f, 10f, customIntensity),
            _ => 0.5f
        };
    }

    private float GetIntensity()
    {
        return brightness switch
        {
            BrightnessPreset.Blackout => 0.0f,
            BrightnessPreset.NearBlack => 0.0004f,
            BrightnessPreset.Dark => 0.003f,
            BrightnessPreset.VeryLow => 0.018f,
            BrightnessPreset.Low => 0.12f,
            BrightnessPreset.Medium => 1.6f,
            BrightnessPreset.High => 3.8f,
            BrightnessPreset.VeryHigh => 7.2f,
            BrightnessPreset.Custom => customIntensity,
            _ => 1.6f
        };
    }

    private float GetAmbientMultiplier()
    {
        return brightness switch
        {
            BrightnessPreset.Blackout => 0.0f,
            BrightnessPreset.NearBlack => 0.0f,
            BrightnessPreset.Dark => 0.018f,
            BrightnessPreset.VeryLow => 0.055f,
            BrightnessPreset.Low => 0.22f,
            BrightnessPreset.Medium => 0.78f,
            BrightnessPreset.High => 1.0f,
            BrightnessPreset.VeryHigh => 1.2f,
            BrightnessPreset.Custom => Mathf.Clamp01(Mathf.InverseLerp(0.05f, 3.8f, customIntensity)),
            _ => 0.78f
        };
    }

    private float GetPracticalEmission()
    {
        return brightness switch
        {
            BrightnessPreset.Blackout => 0.0f,
            BrightnessPreset.NearBlack => 0.0f,
            BrightnessPreset.Dark => 0.006f,
            BrightnessPreset.VeryLow => 0.028f,
            BrightnessPreset.Low => 0.18f,
            BrightnessPreset.Medium => 1.15f,
            BrightnessPreset.High => 2.3f,
            BrightnessPreset.VeryHigh => 3.2f,
            BrightnessPreset.Custom => Mathf.Lerp(0.05f, 3.2f, Mathf.Clamp01(Mathf.InverseLerp(0.05f, 7.2f, customIntensity))),
            _ => 1.15f
        };
    }

    private Color GetLightTint()
    {
        return temperature switch
        {
            TemperaturePreset.Blue => new Color(0.72f, 0.84f, 1f, 1f),
            TemperaturePreset.Orange => new Color(1f, 0.78f, 0.56f, 1f),
            TemperaturePreset.White => Color.white,
            TemperaturePreset.WarmWhite => new Color(1f, 0.88f, 0.72f, 1f),
            TemperaturePreset.CoolWhite => new Color(0.82f, 0.90f, 1f, 1f),
            TemperaturePreset.DeepBlue => new Color(0.48f, 0.68f, 1f, 1f),
            _ => Color.white
        };
    }

    private float GetColorTemperature()
    {
        return temperature switch
        {
            TemperaturePreset.Blue => 9500f,
            TemperaturePreset.Orange => 2800f,
            TemperaturePreset.White => 5600f,
            TemperaturePreset.WarmWhite => 3800f,
            TemperaturePreset.CoolWhite => 7500f,
            TemperaturePreset.DeepBlue => 12500f,
            _ => 5600f
        };
    }

    private float GetElevationDegrees()
    {
        return elevation == ElevationPreset.Degrees30 ? 30f : 60f;
    }

    private Vector3 GetHorizontalSourceDirection()
    {
        return direction switch
        {
            LightDirection.East => Vector3.right,
            LightDirection.West => Vector3.left,
            LightDirection.South => Vector3.back,
            LightDirection.North => Vector3.forward,
            _ => Vector3.right
        };
    }

    private Vector3 GetLightRayDirection()
    {
        float radians = GetElevationDegrees() * Mathf.Deg2Rad;
        Vector3 horizontalRay = -GetHorizontalSourceDirection() * Mathf.Cos(radians);
        Vector3 verticalRay = Vector3.down * Mathf.Sin(radians);
        return (horizontalRay + verticalRay).normalized;
    }

    private Vector3 GetVisualLightPosition()
    {
        float radians = GetElevationDegrees() * Mathf.Deg2Rad;
        float horizontalDistance = visualLightDistance * Mathf.Cos(radians);
        float height = visualLightDistance * Mathf.Sin(radians);
        return targetPoint + GetHorizontalSourceDirection() * horizontalDistance + Vector3.up * height;
    }
}
