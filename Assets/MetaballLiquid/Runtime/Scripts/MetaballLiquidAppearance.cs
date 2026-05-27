using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshRenderer))]
public sealed class MetaballLiquidAppearance : MonoBehaviour
{
    public enum LiquidVisualPreset
    {
        Custom,
        ClearWater,
        Cola
    }

    [Header("Preset")]
    [SerializeField] private LiquidVisualPreset visualPreset = LiquidVisualPreset.Custom;

    [Header("Transmission")]
    [SerializeField] private Color waterTint = new(0.50f, 0.78f, 1.0f, 1f);
    [SerializeField, Range(0f, 0.1f)] private float surfaceTintStrength = 0.085f;
    [SerializeField, Range(0.5f, 1f)] private float wetDarkening = 0.62f;
    [SerializeField] private Color shallowBodyTint = new(0.26f, 0.55f, 0.86f, 1f);
    [SerializeField, Range(0.01f, 0.4f)] private float absorptionDistance = 0.055f;
    [SerializeField, Range(0f, 1f)] private float absorptionStrength = 0.45f;
    [SerializeField, Range(0f, 0.3f)] private float bodyAlpha = 0.30f;

    [Header("Surface")]
    [SerializeField, Range(0f, 1f)] private float smoothness = 0.995f;
    [SerializeField, Range(0f, 10f)] private float specularStrength = 8.8f;
    [SerializeField, Range(1f, 8f)] private float fresnelPower = 1.25f;
    [SerializeField, Range(0f, 0.45f)] private float fresnelMin = 0.16f;
    [SerializeField, Range(0f, 0.9f)] private float fresnelMax = 0.82f;
    [SerializeField, Range(0f, 0.35f)] private float edgeAlphaBoost = 0.24f;
    [SerializeField, Range(0f, 0.3f)] private float meniscusAlpha = 0.30f;
    [SerializeField, Range(0f, 1f)] private float meniscusHighlight = 0.58f;

    [Header("Distortion")]
    [SerializeField, Range(0f, 1f)] private float normalSmoothing = 0.42f;
    [SerializeField, Range(0f, 0.08f)] private float normalNoiseStrength = 0.065f;
    [SerializeField, Min(0.01f)] private float normalNoiseScale = 6.4f;
    [SerializeField, Range(0f, 0.06f)] private float microRippleStrength = 0.040f;
    [SerializeField, Min(0.01f)] private float microRippleScale = 22f;
    [SerializeField, Range(0f, 0.08f)] private float refractionStrength = 0.080f;

    [Header("Reflection")]
    [SerializeField, Range(0f, 5f)] private float reflectionStrength = 1.15f;
    [SerializeField, Range(0f, 1f)] private float reflectionColorSaturation = 0.70f;
    [SerializeField, Range(0f, 1f)] private float lowLightReflectionFloor = 1.0f;
    [SerializeField, Range(0f, 2f)] private float reflectedHighlightThreshold = 0.28f;
    [SerializeField, Range(0.01f, 1f)] private float reflectedHighlightSoftness = 0.12f;
    [SerializeField, Range(0f, 0.2f)] private float lowLightBodyAlpha = 0.20f;
    [SerializeField, Range(0f, 0.35f)] private float lowLightEdgeVisibility = 0.08f;
    [SerializeField, Range(0f, 1f)] private float lowLightEdgeWhiteFloor = 1.0f;
    [SerializeField, Range(0f, 1f)] private float glintWhiteFloor = 1.0f;
    [SerializeField, Range(0f, 1f)] private float directionalRimStrength = 0.0f;

    [Header("Visibility")]
    [SerializeField, Range(0f, 5f)] private float lightVisibilityThreshold = 0.010f;
    [SerializeField, Range(0.1f, 8f)] private float lightVisibilitySoftness = 0.85f;
    [SerializeField, Range(0f, 1f)] private float darkAlphaScale = 0.78f;
    [SerializeField, Range(0f, 2f)] private float visibilityBoost = 1.45f;
    [SerializeField, Range(0f, 0.5f)] private float alphaCompensation = 0.34f;
    [SerializeField, Range(0f, 0.8f)] private float backgroundContrast = 0.70f;
    [SerializeField, Range(0f, 0.8f)] private float brightSceneDarkening = 0.24f;
    [SerializeField, Range(0f, 0.8f)] private float silhouetteStrength = 0.80f;
    [SerializeField, Range(0.01f, 0.6f)] private float depthFadeDistance = 0.032f;
    [SerializeField, Range(0f, 0.3f)] private float contactAlpha = 0.30f;
    [SerializeField, Range(0f, 0.5f)] private float contactDarkening = 0.38f;

    private static readonly int WaterColorId = Shader.PropertyToID("_WaterColor");
    private static readonly int TintStrengthId = Shader.PropertyToID("_TintStrength");
    private static readonly int WaterDarkeningId = Shader.PropertyToID("_WaterDarkening");
    private static readonly int ShallowBodyTintId = Shader.PropertyToID("_ShallowBodyTint");
    private static readonly int AbsorptionDistanceId = Shader.PropertyToID("_AbsorptionDistance");
    private static readonly int AbsorptionStrengthId = Shader.PropertyToID("_AbsorptionStrength");
    private static readonly int BodyAlphaId = Shader.PropertyToID("_BodyAlpha");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    private static readonly int SpecularStrengthId = Shader.PropertyToID("_SpecularStrength");
    private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");
    private static readonly int FresnelMinId = Shader.PropertyToID("_FresnelMin");
    private static readonly int FresnelMaxId = Shader.PropertyToID("_FresnelMax");
    private static readonly int EdgeAlphaBoostId = Shader.PropertyToID("_EdgeAlphaBoost");
    private static readonly int MeniscusAlphaId = Shader.PropertyToID("_MeniscusAlpha");
    private static readonly int MeniscusHighlightId = Shader.PropertyToID("_MeniscusHighlight");
    private static readonly int NormalSmoothingId = Shader.PropertyToID("_NormalSmoothing");
    private static readonly int NormalNoiseStrengthId = Shader.PropertyToID("_NormalNoiseStr");
    private static readonly int NormalNoiseScaleId = Shader.PropertyToID("_NormalNoiseScale");
    private static readonly int MicroRippleStrengthId = Shader.PropertyToID("_MicroRippleStr");
    private static readonly int MicroRippleScaleId = Shader.PropertyToID("_MicroRippleScale");
    private static readonly int RefractionStrengthId = Shader.PropertyToID("_RefractionStr");
    private static readonly int ReflectionStrengthId = Shader.PropertyToID("_ReflectionStr");
    private static readonly int ReflectionColorSaturationId = Shader.PropertyToID("_ReflectionColorSaturation");
    private static readonly int LowLightReflectionFloorId = Shader.PropertyToID("_LowLightReflectionFloor");
    private static readonly int ReflectedHighlightThresholdId = Shader.PropertyToID("_ReflectedHighlightThreshold");
    private static readonly int ReflectedHighlightSoftnessId = Shader.PropertyToID("_ReflectedHighlightSoftness");
    private static readonly int LowLightBodyAlphaId = Shader.PropertyToID("_LowLightBodyAlpha");
    private static readonly int LowLightEdgeVisibilityId = Shader.PropertyToID("_LowLightEdgeVisibility");
    private static readonly int LowLightEdgeWhiteFloorId = Shader.PropertyToID("_LowLightEdgeWhiteFloor");
    private static readonly int GlintWhiteFloorId = Shader.PropertyToID("_GlintWhiteFloor");
    private static readonly int DirectionalRimStrengthId = Shader.PropertyToID("_DirectionalRimStrength");
    private static readonly int LightVisibilityThresholdId = Shader.PropertyToID("_LightVisibilityThreshold");
    private static readonly int LightVisibilitySoftnessId = Shader.PropertyToID("_LightVisibilitySoftness");
    private static readonly int DarkAlphaScaleId = Shader.PropertyToID("_DarkAlphaScale");
    private static readonly int VisibilityBoostId = Shader.PropertyToID("_VisibilityBoost");
    private static readonly int AlphaCompensationId = Shader.PropertyToID("_AlphaCompensation");
    private static readonly int BackgroundContrastId = Shader.PropertyToID("_BackgroundContrast");
    private static readonly int BrightSceneDarkeningId = Shader.PropertyToID("_BrightSceneDarkening");
    private static readonly int SilhouetteStrengthId = Shader.PropertyToID("_SilhouetteStrength");
    private static readonly int DepthFadeDistanceId = Shader.PropertyToID("_DepthFadeDistance");
    private static readonly int ContactAlphaId = Shader.PropertyToID("_ContactAlpha");
    private static readonly int ContactDarkeningId = Shader.PropertyToID("_ContactDarkening");

    private MeshRenderer targetRenderer;
    private MaterialPropertyBlock propertyBlock;

    private void OnEnable()
    {
        ApplyNow();
    }

    private void OnValidate()
    {
        absorptionDistance = Mathf.Max(0.01f, absorptionDistance);
        normalNoiseScale = Mathf.Max(0.01f, normalNoiseScale);
        microRippleScale = Mathf.Max(0.01f, microRippleScale);
        depthFadeDistance = Mathf.Max(0.01f, depthFadeDistance);
        reflectedHighlightSoftness = Mathf.Max(0.01f, reflectedHighlightSoftness);

        if (visualPreset != LiquidVisualPreset.Custom)
        {
            ApplyPresetValues(visualPreset);
        }

        ApplyNow();
    }

    [ContextMenu("Apply Clear Water Preset")]
    public void ApplyClearWaterPreset()
    {
        ConfigureVisualPreset(LiquidVisualPreset.ClearWater);
    }

    [ContextMenu("Apply Cola Preset")]
    public void ApplyColaPreset()
    {
        ConfigureVisualPreset(LiquidVisualPreset.Cola);
    }

    public void ConfigureVisualPreset(LiquidVisualPreset preset)
    {
        visualPreset = preset;
        if (visualPreset != LiquidVisualPreset.Custom)
        {
            ApplyPresetValues(visualPreset);
        }

        ApplyNow();
    }

    [ContextMenu("Apply Appearance")]
    public void ApplyNow()
    {
        targetRenderer ??= GetComponent<MeshRenderer>();
        if (targetRenderer == null)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor(WaterColorId, waterTint);
        propertyBlock.SetFloat(TintStrengthId, surfaceTintStrength);
        propertyBlock.SetFloat(WaterDarkeningId, wetDarkening);
        propertyBlock.SetColor(ShallowBodyTintId, shallowBodyTint);
        propertyBlock.SetFloat(AbsorptionDistanceId, absorptionDistance);
        propertyBlock.SetFloat(AbsorptionStrengthId, absorptionStrength);
        propertyBlock.SetFloat(BodyAlphaId, bodyAlpha);
        propertyBlock.SetFloat(SmoothnessId, smoothness);
        propertyBlock.SetFloat(SpecularStrengthId, specularStrength);
        propertyBlock.SetFloat(FresnelPowerId, fresnelPower);
        propertyBlock.SetFloat(FresnelMinId, fresnelMin);
        propertyBlock.SetFloat(FresnelMaxId, fresnelMax);
        propertyBlock.SetFloat(EdgeAlphaBoostId, edgeAlphaBoost);
        propertyBlock.SetFloat(MeniscusAlphaId, meniscusAlpha);
        propertyBlock.SetFloat(MeniscusHighlightId, meniscusHighlight);
        propertyBlock.SetFloat(NormalSmoothingId, normalSmoothing);
        propertyBlock.SetFloat(NormalNoiseStrengthId, normalNoiseStrength);
        propertyBlock.SetFloat(NormalNoiseScaleId, normalNoiseScale);
        propertyBlock.SetFloat(MicroRippleStrengthId, microRippleStrength);
        propertyBlock.SetFloat(MicroRippleScaleId, microRippleScale);
        propertyBlock.SetFloat(RefractionStrengthId, refractionStrength);
        propertyBlock.SetFloat(ReflectionStrengthId, reflectionStrength);
        propertyBlock.SetFloat(ReflectionColorSaturationId, reflectionColorSaturation);
        propertyBlock.SetFloat(LowLightReflectionFloorId, lowLightReflectionFloor);
        propertyBlock.SetFloat(ReflectedHighlightThresholdId, reflectedHighlightThreshold);
        propertyBlock.SetFloat(ReflectedHighlightSoftnessId, reflectedHighlightSoftness);
        propertyBlock.SetFloat(LowLightBodyAlphaId, lowLightBodyAlpha);
        propertyBlock.SetFloat(LowLightEdgeVisibilityId, lowLightEdgeVisibility);
        propertyBlock.SetFloat(LowLightEdgeWhiteFloorId, lowLightEdgeWhiteFloor);
        propertyBlock.SetFloat(GlintWhiteFloorId, glintWhiteFloor);
        propertyBlock.SetFloat(DirectionalRimStrengthId, directionalRimStrength);
        propertyBlock.SetFloat(LightVisibilityThresholdId, lightVisibilityThreshold);
        propertyBlock.SetFloat(LightVisibilitySoftnessId, lightVisibilitySoftness);
        propertyBlock.SetFloat(DarkAlphaScaleId, darkAlphaScale);
        propertyBlock.SetFloat(VisibilityBoostId, visibilityBoost);
        propertyBlock.SetFloat(AlphaCompensationId, alphaCompensation);
        propertyBlock.SetFloat(BackgroundContrastId, backgroundContrast);
        propertyBlock.SetFloat(BrightSceneDarkeningId, brightSceneDarkening);
        propertyBlock.SetFloat(SilhouetteStrengthId, silhouetteStrength);
        propertyBlock.SetFloat(DepthFadeDistanceId, depthFadeDistance);
        propertyBlock.SetFloat(ContactAlphaId, contactAlpha);
        propertyBlock.SetFloat(ContactDarkeningId, contactDarkening);
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    private void ApplyPresetValues(LiquidVisualPreset preset)
    {
        switch (preset)
        {
            case LiquidVisualPreset.ClearWater:
                waterTint = new Color(0.78f, 0.90f, 0.96f, 1f);
                shallowBodyTint = new Color(0.70f, 0.83f, 0.88f, 1f);
                surfaceTintStrength = 0.010f;
                wetDarkening = 0.90f;
                absorptionDistance = 0.085f;
                absorptionStrength = 0.10f;
                bodyAlpha = 0.045f;
                smoothness = 0.995f;
                specularStrength = 7.2f;
                fresnelPower = 1.22f;
                fresnelMin = 0.030f;
                fresnelMax = 0.52f;
                edgeAlphaBoost = 0.25f;
                meniscusAlpha = 0.28f;
                meniscusHighlight = 0.92f;
                normalSmoothing = 0.35f;
                normalNoiseStrength = 0.020f;
                normalNoiseScale = 7.6f;
                microRippleStrength = 0.012f;
                microRippleScale = 28f;
                refractionStrength = 0.042f;
                reflectionStrength = 0.82f;
                reflectionColorSaturation = 0.44f;
                lowLightReflectionFloor = 0.62f;
                lowLightBodyAlpha = 0.040f;
                lowLightEdgeVisibility = 0.14f;
                lowLightEdgeWhiteFloor = 1.0f;
                glintWhiteFloor = 1.0f;
                directionalRimStrength = 0.0f;
                lightVisibilityThreshold = 0.040f;
                lightVisibilitySoftness = 1.75f;
                darkAlphaScale = 0.20f;
                visibilityBoost = 1.05f;
                alphaCompensation = 0.030f;
                backgroundContrast = 0.10f;
                brightSceneDarkening = 0.04f;
                silhouetteStrength = 0.12f;
                depthFadeDistance = 0.060f;
                contactAlpha = 0.16f;
                contactDarkening = 0.13f;
                break;
            case LiquidVisualPreset.Cola:
                waterTint = new Color(0.34f, 0.13f, 0.035f, 1f);
                shallowBodyTint = new Color(0.48f, 0.20f, 0.055f, 1f);
                surfaceTintStrength = 0.105f;
                wetDarkening = 0.50f;
                absorptionDistance = 0.055f;
                absorptionStrength = 0.76f;
                bodyAlpha = 0.20f;
                smoothness = 0.985f;
                specularStrength = 6.2f;
                fresnelPower = 1.35f;
                fresnelMin = 0.08f;
                fresnelMax = 0.68f;
                edgeAlphaBoost = 0.30f;
                meniscusAlpha = 0.30f;
                meniscusHighlight = 0.72f;
                normalSmoothing = 0.38f;
                normalNoiseStrength = 0.032f;
                normalNoiseScale = 8.4f;
                microRippleStrength = 0.026f;
                microRippleScale = 34f;
                refractionStrength = 0.042f;
                reflectionStrength = 0.82f;
                reflectionColorSaturation = 0.36f;
                lowLightReflectionFloor = 0.50f;
                lowLightBodyAlpha = 0.10f;
                lowLightEdgeVisibility = 0.16f;
                lowLightEdgeWhiteFloor = 1.0f;
                glintWhiteFloor = 1.0f;
                directionalRimStrength = 0.0f;
                lightVisibilityThreshold = 0.055f;
                lightVisibilitySoftness = 1.60f;
                darkAlphaScale = 0.28f;
                visibilityBoost = 1.08f;
                alphaCompensation = 0.045f;
                backgroundContrast = 0.26f;
                brightSceneDarkening = 0.10f;
                silhouetteStrength = 0.30f;
                depthFadeDistance = 0.052f;
                contactAlpha = 0.22f;
                contactDarkening = 0.32f;
                break;
        }
    }
}
