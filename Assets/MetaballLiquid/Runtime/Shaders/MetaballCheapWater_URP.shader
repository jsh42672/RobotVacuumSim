// REQUIRES: URP Asset -> Opaque Texture: ON, Depth Texture: ON, HDR: ON
Shader "MetaballLiquid/Cheap Water URP"
{
    Properties
    {
        _WaterColor       ("Water Tint",           Color) = (0.88, 0.90, 0.90, 1)
        _TintStrength     ("Tint Strength",        Range(0,1)) = 0.045
        _BodyColorOverlay ("Body Color Overlay",   Range(0,1)) = 0
        _WaterDarkening   ("Wet Darkening",        Range(0,1)) = 0.72
        _Smoothness       ("Smoothness",           Range(0,1)) = 0.99
        _SpecularStrength ("Specular Strength",    Range(0,10)) = 5.0
        _FresnelPower     ("Fresnel Power",        Range(0,16)) = 1.15
        _FresnelMin       ("Alpha Min (center)",   Range(0,1)) = 0.08
        _FresnelMax       ("Alpha Max (edge)",     Range(0,1)) = 0.42
        _NormalSmoothing  ("Normal Vertical Bias", Range(0,1)) = 0.62
        _NormalNoiseStr   ("Surface Ripple Str",   Range(0,1)) = 0.028
        _NormalNoiseScale ("Surface Ripple Scale", Float) = 5.8
        _MicroRippleStr   ("Micro Ripple Str",     Range(0,1)) = 0.024
        _MicroRippleScale ("Micro Ripple Scale",   Float) = 22.0
        _RefractionStr    ("Refraction Strength",  Range(0,1)) = 0.034
        _RefractionLensStrength ("Refraction Lens Strength", Range(0,1)) = 0
        _ReflectionStr    ("Reflection Strength",  Range(0,5)) = 2.7
        _ReflectionColorSaturation ("Reflection Color Saturation", Range(0,1)) = 0.38
        _ReflectionBodySuppression ("Reflection Body Suppression", Range(0,1)) = 0
        _ReflectionHighlightIsolation ("Reflection Highlight Isolation", Range(0,1)) = 0
        _LowLightReflectionFloor   ("Low Light Reflection Floor",   Range(0,1)) = 0.72
        _ReflectedHighlightThreshold ("Reflected Highlight Threshold", Range(0,2)) = 0.62
        _ReflectedHighlightSoftness ("Reflected Highlight Softness", Range(0,1)) = 0.18
        _LowLightBodyAlpha         ("Low Light Body Alpha",         Range(0,1)) = 0.05
        _LowLightEdgeVisibility    ("Low Light Edge Visibility",    Range(0,1)) = 0.08
        _LowLightEdgeWhiteFloor    ("Low Light Edge White Floor",   Range(0,1)) = 1
        _GlintWhiteFloor           ("Small Glint White Floor",      Range(0,1)) = 1
        _DirectionalRimStrength    ("Directional Rim Strength",     Range(0,1)) = 0
        _DirectionalAlphaVariation ("Directional Alpha Variation",  Range(0,1)) = 0
        _EdgeShadowStrength        ("Edge Shadow Strength",         Range(0,1)) = 0
        _EdgeAlphaBoost   ("Edge Alpha Boost",     Range(0,1)) = 0.12
        _LightVisibilityThreshold ("Light Visibility Threshold", Range(0,5)) = 0.55
        _LightVisibilitySoftness  ("Light Visibility Softness",  Range(0,8)) = 1.2
        _DarkAlphaScale           ("Dark Alpha Scale",           Range(0,1)) = 0.08
        _VisibilityBoost          ("Visibility Boost",           Range(0,5)) = 0.9
        _AlphaCompensation        ("Alpha Compensation",         Range(0,1)) = 0.025
        _BackgroundContrast       ("Background Contrast",        Range(0,1)) = 0.12
        _BrightSceneDarkening     ("Bright Scene Darkening",     Range(0,1)) = 0.06
        _SilhouetteStrength       ("Silhouette Strength",        Range(0,1)) = 0.1
        _DepthFadeDistance        ("Depth Fade Distance",        Range(0,1)) = 0.16
        _ContactAlpha             ("Contact Alpha",              Range(0,1)) = 0.10
        _ContactDarkening         ("Contact Darkening",          Range(0,1)) = 0.18
        _ShallowBodyTint          ("Shallow Body Tint",          Color) = (0.74,0.90,0.90,1)
        _BodyTintStrength         ("Body Tint Strength",         Range(0,1)) = 0
        _AbsorptionDistance       ("Absorption Distance",        Range(0,1)) = 0.10
        _AbsorptionStrength       ("Absorption Strength",        Range(0,1)) = 0.10
        _BodyAlpha                ("Body Alpha",                 Range(0,1)) = 0.045
        _ShallowBodyPresence      ("Shallow Body Presence",      Range(0,1)) = 0
        _ShallowWetDarkening      ("Shallow Wet Darkening",      Range(0,1)) = 0
        _MeniscusAlpha            ("Meniscus Alpha",             Range(0,1)) = 0.10
        _MeniscusHighlight        ("Meniscus Highlight",         Range(0,1)) = 0.11
        _GlintStrength            ("Small Glint Strength",       Range(0,5)) = 0
        _GlintScale               ("Small Glint Scale",          Float) = 36
        _GlintSharpness           ("Small Glint Sharpness",      Range(0,80)) = 34
        _GlintCoverage            ("Small Glint Coverage",       Range(0,1)) = 0.035
        _GlintEdgeBias            ("Small Glint Edge Bias",      Range(0,1)) = 0.82
        [NoScaleOffset] _PlanarReflectionTexture ("Planar Reflection Texture", 2D) = "black" {}
        _PlanarReflectionEnabled  ("Planar Reflection Enabled",  Range(0,1)) = 0
        _PlanarReflectionStrength ("Planar Reflection Strength", Range(0,5)) = 0.82
        _PlanarReflectionDistortion ("Planar Reflection Distortion", Range(0,1)) = 0.012
        _MeniscusLineStrength ("Meniscus Line Strength",   Range(0,3)) = 0.7
        [HideInInspector] _LiquidLightingTint ("Lighting Tint (runtime)", Color) = (1,1,1,1)
        [HideInInspector] _LiquidLightingBrightness ("Lighting Brightness (runtime)", Float) = 1
        [HideInInspector] _LiquidLightingOpacityMultiplier ("Lighting Opacity (runtime)", Float) = 1
        [HideInInspector] _LiquidLightingSpecularBoost ("Lighting Specular Boost (runtime)", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "RenderType"="Transparent"
            "RenderPipeline"="UniversalPipeline"
        }

        Pass
        {
            Name "ForwardCheapWater"
            Tags { "LightMode"="UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ENVIRONMENTREFLECTIONS_OFF
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_PlanarReflectionTexture);
            SAMPLER(sampler_PlanarReflectionTexture);

            CBUFFER_START(UnityPerMaterial)
                float4 _WaterColor;
                float _TintStrength;
                float _BodyColorOverlay;
                float _WaterDarkening;
                float _Smoothness;
                float _SpecularStrength;
                float _FresnelPower;
                float _FresnelMin;
                float _FresnelMax;
                float _NormalSmoothing;
                float _NormalNoiseStr;
                float _NormalNoiseScale;
                float _MicroRippleStr;
                float _MicroRippleScale;
                float _RefractionStr;
                float _RefractionLensStrength;
                float _ReflectionStr;
                float _ReflectionColorSaturation;
                float _ReflectionBodySuppression;
                float _ReflectionHighlightIsolation;
                float _LowLightReflectionFloor;
                float _ReflectedHighlightThreshold;
                float _ReflectedHighlightSoftness;
                float _LowLightBodyAlpha;
                float _LowLightEdgeVisibility;
                float _LowLightEdgeWhiteFloor;
                float _GlintWhiteFloor;
                float _DirectionalRimStrength;
                float _DirectionalAlphaVariation;
                float _EdgeShadowStrength;
                float _EdgeAlphaBoost;
                float _LightVisibilityThreshold;
                float _LightVisibilitySoftness;
                float _DarkAlphaScale;
                float _VisibilityBoost;
                float _AlphaCompensation;
                float _BackgroundContrast;
                float _BrightSceneDarkening;
                float _SilhouetteStrength;
                float _DepthFadeDistance;
                float _ContactAlpha;
                float _ContactDarkening;
                float4 _ShallowBodyTint;
                float _BodyTintStrength;
                float _AbsorptionDistance;
                float _AbsorptionStrength;
                float _BodyAlpha;
                float _ShallowBodyPresence;
                float _ShallowWetDarkening;
                float _MeniscusAlpha;
                float _MeniscusHighlight;
                float _GlintStrength;
                float _GlintScale;
                float _GlintSharpness;
                float _GlintCoverage;
                float _GlintEdgeBias;
                float _PlanarReflectionEnabled;
                float _PlanarReflectionStrength;
                float _PlanarReflectionDistortion;
                float _MeniscusLineStrength;
                float4 _LiquidLightingTint;
                float _LiquidLightingBrightness;
                float _LiquidLightingOpacityMultiplier;
                float _LiquidLightingSpecularBoost;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS    : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                float3 viewDirWS   : TEXCOORD2;
                float4 positionNDC : TEXCOORD3;
                float4 liquidMasks : TEXCOORD4;
                float2 localXZ     : TEXCOORD5;
            };

            float3 CheapWaterSafeNormalize(float3 value, float3 fallback)
            {
                float lenSq = dot(value, value);
                return lenSq > 1e-8 ? value * rsqrt(lenSq) : fallback;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionHCS = positionInputs.positionCS;
                output.normalWS = normalInputs.normalWS;
                output.positionWS = positionInputs.positionWS;
                output.viewDirWS = GetWorldSpaceViewDir(positionInputs.positionWS);
                output.positionNDC = ComputeScreenPos(positionInputs.positionCS);
                output.liquidMasks = saturate(input.color);
                output.localXZ = input.positionOS.xz;
                return output;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. Normal bias toward vertical (Marching Cubes edge fix).
                float3 rawNormal = CheapWaterSafeNormalize(i.normalWS, float3(0, 1, 0));
                float horizontalness = saturate(dot(rawNormal, float3(0, 1, 0)));
                float biasFactor = _NormalSmoothing * (0.5 + 0.5 * horizontalness);
                float3 N = CheapWaterSafeNormalize(lerp(float3(0, 1, 0), rawNormal, biasFactor), float3(0, 1, 0));

                float noiseU = sin(i.positionWS.x * _NormalNoiseScale + i.positionWS.z * 0.7);
                float noiseV = cos(i.positionWS.z * _NormalNoiseScale + i.positionWS.x * 0.5);
                N = CheapWaterSafeNormalize(N + float3(noiseU, 0, noiseV) * _NormalNoiseStr, float3(0, 1, 0));

                float microU = sin(i.positionWS.x * _MicroRippleScale + i.positionWS.z * 1.73);
                float microV = cos(i.positionWS.z * _MicroRippleScale * 0.83 - i.positionWS.x * 1.19);
                N = CheapWaterSafeNormalize(N + float3(microU, 0, microV) * _MicroRippleStr, float3(0, 1, 0));

                // 2. View direction and Fresnel alpha.
                float3 V = CheapWaterSafeNormalize(i.viewDirWS, float3(0, 0, 1));
                float NdotV = saturate(dot(N, V));
                float fresnel = pow(1.0 - NdotV, _FresnelPower);
                float alpha = lerp(_FresnelMin, _FresnelMax, fresnel);
                alpha += (1.0 - horizontalness) * _EdgeAlphaBoost;
                alpha = saturate(alpha);

                // 3. Light gate: every visible water effect must depend on direct scene lights.
                Light mainLight = GetMainLight();
                float3 mainLightColor = mainLight.color.rgb * mainLight.shadowAttenuation;
                float directLum = dot(
                    mainLightColor,
                    float3(0.299, 0.587, 0.114));

                float specPow = pow(2.0, _Smoothness * 10.0 + 1.0);
                float3 H = CheapWaterSafeNormalize(mainLight.direction + V, N);
                float NdotH = saturate(dot(N, H));
                float broadSpecPow = max(8.0, specPow * 0.055);
                float spec = (pow(NdotH, specPow) + pow(NdotH, broadSpecPow) * 0.22) * _SpecularStrength;
                float3 specularColor = spec * mainLightColor * _LiquidLightingSpecularBoost;

                #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightCount = GetAdditionalLightsCount();
                for (uint lightIndex = 0u; lightIndex < additionalLightCount; lightIndex++)
                {
                    Light additionalLight = GetAdditionalLight(lightIndex, i.positionWS);
                    float3 additionalLightColor = additionalLight.color.rgb
                        * additionalLight.distanceAttenuation
                        * additionalLight.shadowAttenuation;
                    directLum += dot(
                        additionalLightColor,
                        float3(0.299, 0.587, 0.114));

                    float3 additionalH = CheapWaterSafeNormalize(additionalLight.direction + V, N);
                    float additionalNdotH = saturate(dot(N, additionalH));
                    float additionalSpec = (pow(additionalNdotH, specPow) + pow(additionalNdotH, broadSpecPow) * 0.22) * _SpecularStrength;
                    specularColor += additionalSpec * additionalLightColor;
                }
                #endif

                // 앰비언트/간접광을 포함한 최소 조명 보장
                // spot/fill 조명만 있는 씬에서도 액체가 보이도록 floor 추가
                float ambientLum = dot(unity_AmbientSky.rgb, float3(0.299, 0.587, 0.114));
                float effectiveLum = max(directLum, ambientLum * 0.5);
                float visibilityGate = max(0.15,
                    smoothstep(
                        _LightVisibilityThreshold,
                        _LightVisibilityThreshold + _LightVisibilitySoftness,
                        effectiveLum));
                float visibleAlpha = alpha * lerp(_DarkAlphaScale, 1.0, visibilityGate);

                float3 reflDir = reflect(-V, N);
                float3 envRefl = GlossyEnvironmentReflection(
                    reflDir, i.positionWS, 1.0 - _Smoothness, 1.0);
                float envReflLum = dot(envRefl, float3(0.299, 0.587, 0.114));
                float envHighlight = smoothstep(
                    _ReflectedHighlightThreshold,
                    _ReflectedHighlightThreshold + _ReflectedHighlightSoftness,
                    envReflLum);
                float envReflectionVisibility = max(
                    visibilityGate,
                    _LowLightReflectionFloor * envHighlight);
                envRefl = lerp(envReflLum.xxx, envRefl, _ReflectionColorSaturation);

                // 4. Scene color refraction. Clear shallow water still bends the floor
                // even when alpha is low, so depth controls refraction visibility.
                float2 screenUV = i.positionNDC.xy / i.positionNDC.w;
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float rawOwnDepth = i.positionNDC.z / max(0.0001, i.positionNDC.w);
                float sceneEyeDepth = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                float ownEyeDepth = LinearEyeDepth(rawOwnDepth, _ZBufferParams);
                float depthDiff = max(0.0, sceneEyeDepth - ownEyeDepth);
                float depthContact = 1.0 - saturate(depthDiff / max(0.001, _DepthFadeDistance));
                float rimMask = saturate(i.liquidMasks.r);
                float radialMask = saturate(i.liquidMasks.g);
                float contactMask = saturate(i.liquidMasks.b);
                float bodyMask = saturate(i.liquidMasks.a);
                float proceduralEdge = smoothstep(0.11, 0.30, length(i.localXZ));
                float depthThickness = saturate(depthDiff / max(0.001, _AbsorptionDistance));
                float geometryThickness = saturate(bodyMask * 0.22 + rimMask * 0.20);
                float shallowThickness = saturate(max(depthThickness, geometryThickness));
                float contact = saturate(max(depthContact * (0.45 + rimMask * 0.55), contactMask * 0.52));
                float refractionVisibility = lerp(0.35, 1.0, shallowThickness);
                // Screen-space refraction should bend the floor immediately below the
                // puddle, not distant opaque furniture that happens to sit behind the
                // transparent water in camera space.
                float floorRefractionMask = 1.0 - smoothstep(
                    _DepthFadeDistance * 1.25,
                    _DepthFadeDistance * 7.0,
                    depthDiff);
                float2 proceduralLens = float2(
                    sin(i.positionWS.z * 9.7 + i.positionWS.x * 2.1),
                    cos(i.positionWS.x * 8.3 - i.positionWS.z * 1.7));
                proceduralLens *= shallowThickness * (0.12 + rimMask * 0.46 + contactMask * 0.18);
                // 얕은 카메라 각도에서 N.xz가 커져 UV가 화면 밖을 샘플링하는 현상 방지.
                // 기하 법선(세계 위쪽)과 시선 벡터 내적으로 앙각 페이드를 적용한다.
                float geomNdotV = saturate(dot(float3(0, 1, 0), V));
                float refractionAngleFade = smoothstep(0.0, 0.35, geomNdotV);
                float2 refractOffset = (N.xz + proceduralLens * _RefractionLensStrength)
                    * _RefractionStr
                    * refractionVisibility
                    * floorRefractionMask
                    * refractionAngleFade;
                float2 refractedUV = clamp(screenUV + refractOffset, 0.001, 0.999);
                float3 sceneCenter = SampleSceneColor(refractedUV).rgb;
                // A shallow water film slightly softens high-frequency stone/wood detail
                // below it. This keeps transparent water legible without adding gray opacity.
                float filmBlurAmount = saturate(shallowThickness * _RefractionStr * 20.0 * floorRefractionMask);
                float2 filmTexel = rcp(_ScreenParams.xy) * filmBlurAmount;
                float3 blurredScene = (
                    sceneCenter * 2.0
                    + SampleSceneColor(refractedUV + float2(filmTexel.x * 2.2, 0.0)).rgb
                    + SampleSceneColor(refractedUV - float2(filmTexel.x * 2.2, 0.0)).rgb
                    + SampleSceneColor(refractedUV + float2(0.0, filmTexel.y * 1.4)).rgb
                    + SampleSceneColor(refractedUV - float2(0.0, filmTexel.y * 1.4)).rgb) / 6.0;
                float3 sceneColor = lerp(sceneCenter, blurredScene, filmBlurAmount * 0.72);
                float3 undisturbedScene = SampleSceneColor(screenUV).rgb;
                float sceneLum = dot(sceneColor, float3(0.299, 0.587, 0.114));
                float sceneBrightness = saturate(sceneLum / max(0.001, sceneLum + 0.65));
                float floorContrast = saturate(length(sceneColor - undisturbedScene) * 1.85);
                float silhouette = saturate(fresnel * 0.75 + (1.0 - horizontalness) * 0.55);
                float meniscus = saturate(max(
                    rimMask * (0.58 + contact * 0.28 + silhouette * 0.34),
                    proceduralEdge * (0.36 + silhouette * 0.32)));
                float2 objectCenterXZ = float2(unity_ObjectToWorld._m03, unity_ObjectToWorld._m23);
                float2 radialDir = i.positionWS.xz - objectCenterXZ;
                float radialLenSq = max(dot(radialDir, radialDir), 1e-6);
                radialDir *= rsqrt(radialLenSq);
                float2 lightDirXZ = mainLight.direction.xz;
                float lightLenSq = max(dot(lightDirXZ, lightDirXZ), 1e-6);
                lightDirXZ *= rsqrt(lightLenSq);
                float litSide = saturate(dot(radialDir, lightDirXZ) * 0.5 + 0.5);
                float rimOpacityField = saturate(
                    rimMask * 0.86
                    + contactMask * 0.32
                    + proceduralEdge * 0.58
                    + (1.0 - horizontalness) * 0.48
                    + silhouette * 0.24);
                float directionalAlphaLift = rimOpacityField
                    * _DirectionalAlphaVariation
                    * lerp(1.0, 0.42, litSide);
                float directionalRimShade = rimOpacityField
                    * _EdgeShadowStrength
                    * lerp(1.0, 0.16, litSide);
                float directionalRimLight = rimOpacityField
                    * _DirectionalAlphaVariation
                    * litSide;

                float adaptiveAlpha = _AlphaCompensation
                    * lerp(0.50, 1.18, sceneBrightness)
                    * (0.35 + silhouette)
                    * visibilityGate;
                float contactAlpha = contact * contactMask * _ContactAlpha * (0.24 + silhouette) * lerp(0.42, 1.0, visibilityGate);
                float bodyAlpha = shallowThickness * _BodyAlpha * (0.35 + bodyMask * 0.65) * visibilityGate;
                float shallowBodyPresence = shallowThickness
                    * _ShallowBodyPresence
                    * (0.50 + bodyMask * 0.50)
                    * visibilityGate;
                float lowLightCoverage = max(
                    shallowThickness,
                    saturate(fresnel * 0.34 + (1.0 - horizontalness) * 0.50));
                float lowLightBodyAlpha = lowLightCoverage
                    * _LowLightBodyAlpha
                    * (0.30 + silhouette * 0.70)
                    * (1.0 - visibilityGate);
                float meniscusAlpha = meniscus * _MeniscusAlpha * visibilityGate;
                // Preserve a restrained contact cue in low light without lifting the full body.
                float geometricEdge = (1.0 - horizontalness)
                    * (0.28 + fresnel * 0.72);
                float lowLightEdge = max(
                    meniscus * (0.35 + silhouette * 0.65),
                    max(geometricEdge, fresnel * 0.50))
                    * (1.0 - visibilityGate);
                float lowLightEdgeAlpha = lowLightEdge * _LowLightEdgeVisibility;
                float mediumRimAlpha = geometricEdge
                    * _MeniscusAlpha
                    * 0.42
                    * lerp(0.55, 1.0, visibilityGate);
                visibleAlpha = saturate(
                    visibleAlpha * _VisibilityBoost
                    + adaptiveAlpha
                    + contactAlpha
                    + bodyAlpha
                    + shallowBodyPresence
                    + lowLightBodyAlpha
                    + meniscusAlpha
                    + directionalAlphaLift
                    + mediumRimAlpha
                    + lowLightEdgeAlpha);
                float structuralPresence = saturate(
                    rimMask * 0.86
                    + contactMask * 0.30
                    + floorContrast * 0.12
                    + fresnel * 0.15);
                visibleAlpha *= lerp(0.50, 1.0, structuralPresence);

                // 5. Specular already carries light intensity and color; gating again
                // erased the small tinted glints that identify water in dim rooms.
                specularColor *= lerp(0.35, 1.0, visibilityGate);

                // 6. Reflection: gated by light and Fresnel. No brightness lift.
                float reflectionWeight = saturate(fresnel * 1.1 + visibleAlpha * 0.18 + (1.0 - horizontalness) * 0.35);
                // Optional study control: preserve reflection at the curved wet rim,
                // while removing the pale broad patch from the flat puddle body.
                float reflectedEdgePresence = saturate(
                    silhouette * 1.45
                    + meniscus * 0.80
                    + contactMask * contact * 0.24);
                float broadReflectionBody = 1.0 - reflectedEdgePresence;
                reflectionWeight *= 1.0 - broadReflectionBody * _ReflectionBodySuppression;
                envRefl = saturate(envRefl * 1.35);
                float environmentHighlightMask = lerp(
                    1.0,
                    envHighlight,
                    _ReflectionHighlightIsolation);
                envRefl *= reflectionWeight
                    * _ReflectionStr
                    * envReflectionVisibility
                    * environmentHighlightMask;
                // Keep reflected room objects stable. Refraction is applied only to the
                // transmitted floor scene; bending the reflection makes furniture look
                // like it is being refracted instead of mirrored by the puddle.
                float2 planarOffset = 0.0;
                float3 planarRefl = SAMPLE_TEXTURE2D(
                    _PlanarReflectionTexture,
                    sampler_PlanarReflectionTexture,
                    saturate(screenUV + planarOffset)).rgb;
                float planarLum = dot(planarRefl, float3(0.299, 0.587, 0.114));
                float planarHighlight = smoothstep(
                    _ReflectedHighlightThreshold,
                    _ReflectedHighlightThreshold + _ReflectedHighlightSoftness,
                    planarLum);
                float planarReflectionVisibility = max(
                    visibilityGate,
                    _LowLightReflectionFloor * planarHighlight);
                // Let bright reflected objects cross the shallow body, while keeping
                // dull room reflection concentrated at the curved wet edge.
                float bodyReflectionMask = shallowThickness * bodyMask * lerp(0.16, 0.72, planarHighlight);
                float brightBodyReflection = lerp(0.10, 0.68, planarHighlight)
                    * saturate(fresnel * 0.65 + shallowThickness * 0.54);
                float planarContactMask = saturate(
                    brightBodyReflection
                    + bodyReflectionMask
                    + fresnel * rimMask * 0.34
                    + (1.0 - horizontalness) * 0.56
                    + contact * contactMask * 0.32
                    + meniscus * 0.20);
                planarContactMask *= 1.0 - broadReflectionBody * _ReflectionBodySuppression;
                float planarWeight = _PlanarReflectionEnabled
                    * _PlanarReflectionStrength
                    * planarContactMask
                    * planarReflectionVisibility;

                // 7. Final color: scene color is the base.
                float brightSceneDarkening = _BrightSceneDarkening * sceneBrightness * saturate(visibleAlpha * 2.2);
                float edgeContrast = _BackgroundContrast * silhouette * saturate(visibleAlpha * 1.8);
                float wetContact = saturate(contact * contactMask * (0.58 + floorContrast * 0.42));
                float contactDarkening = _ContactDarkening * wetContact * saturate(visibleAlpha * 1.75 + 0.10);
                float waterDarkening = saturate(_WaterDarkening - brightSceneDarkening - edgeContrast - contactDarkening);
                float absorptionAmount = saturate(max(
                    shallowThickness * _AbsorptionStrength,
                    bodyMask * _BodyTintStrength));
                float3 absorptionTint = lerp(float3(1.0, 1.0, 1.0), _ShallowBodyTint.rgb, absorptionAmount);
                float3 transmittedScene = sceneColor * absorptionTint;
                float wetFilmDarken = wetContact * _ContactDarkening * lerp(0.32, 0.78, sceneBrightness);
                float shallowWetFilm = shallowThickness
                    * _ShallowWetDarkening
                    * lerp(0.35, 0.75, sceneBrightness);
                float3 darkenedScene = transmittedScene
                    * lerp(1.0, waterDarkening, saturate(visibleAlpha * 2.0))
                    * (1.0 - wetFilmDarken)
                    * (1.0 - shallowWetFilm);
                darkenedScene *= 1.0 - directionalRimShade * lerp(0.35, 0.82, sceneBrightness);
                float3 tint = _WaterColor.rgb * _TintStrength * visibleAlpha * visibilityGate;
                float surfaceTensionRim = max(
                    meniscus,
                    geometricEdge * (0.38 + fresnel * 0.62));
                float mainNdotL = saturate(dot(N, mainLight.direction));
                float rimViewSupport = saturate(0.35 + fresnel * 0.65);
                float directionalRim = saturate(0.20 + mainNdotL * 0.62 + rimViewSupport * 0.32);
                directionalRim = lerp(1.0, directionalRim, _DirectionalRimStrength);
                float3 lowLightEdgeBase = lerp(
                    mainLightColor,
                    float3(0.96, 0.98, 1.00),
                    _LowLightEdgeWhiteFloor);
                float3 glintBase = lerp(
                    mainLightColor,
                    float3(0.95, 0.97, 1.00),
                    _GlintWhiteFloor);
                float3 meniscusLight = mainLightColor
                    * surfaceTensionRim
                    * (_MeniscusHighlight + directionalRimLight * 0.55)
                    * visibilityGate;
                // Sharp surface tension ridge: ring at the outer boundary using proceduralEdge.
                // proceduralEdge max is ~0.83 at mesh boundary (smoothstep 0.11→0.30, mesh r≤0.27).
                // smoothstep(0.40, 0.95) isolates the outer ~35% of radius; thinEdge boosts where
                // liquid is shallow. fresnel weight floored at 0.6 so effect is visible top-down.
                float outerRing = smoothstep(0.40, 0.95, proceduralEdge);
                float thinEdge = saturate(1.0 - shallowThickness * 1.5);
                float sharpRim = outerRing * (0.5 + thinEdge * 0.5);
                float3 meniscusLineLighting = mainLightColor * sharpRim
                    * _MeniscusLineStrength
                    * (0.6 + fresnel * 0.4)
                    * lerp(0.5, 1.0, visibilityGate);
                float3 lowLightEdgeLight = lowLightEdgeBase
                    * lowLightEdge
                    * _LowLightEdgeVisibility
                    * _MeniscusHighlight
                    * directionalRim;
                float glintBand = saturate(lerp(shallowThickness, surfaceTensionRim, _GlintEdgeBias));
                float glintA = saturate(sin(i.positionWS.x * _GlintScale + i.positionWS.z * (_GlintScale * 1.37)) * 0.5 + 0.5);
                float glintB = saturate(cos(i.positionWS.x * (_GlintScale * 0.43) - i.positionWS.z * (_GlintScale * 0.91)) * 0.5 + 0.5);
                float glintSeed = glintA * glintB;
                float glintPattern = smoothstep(1.0 - max(0.001, _GlintCoverage), 1.0, glintSeed);
                glintPattern = pow(glintPattern, max(1.0, _GlintSharpness * 0.0625));
                float rimSpark = smoothstep(1.0 - max(0.001, _GlintCoverage * 1.45), 1.0, glintA)
                    * saturate(surfaceTensionRim * 1.35 + geometricEdge * 0.55);
                float glintMask = max(glintPattern, rimSpark * 0.70)
                    * glintBand
                    * saturate(0.20 + fresnel * 0.80);
                float3 smallGlints = glintBase
                    * glintMask
                    * _GlintStrength
                    * lerp(0.45, 1.0, visibilityGate)
                    * directionalRim;
                float planarBlend = saturate(planarWeight);
                // Reflection should identify the puddle without turning the whole top
                // surface into a gray glass plate.
                float reflectionAlpha = planarBlend * lerp(0.16, 0.46, planarHighlight);
                visibleAlpha = max(visibleAlpha, reflectionAlpha);
                float3 reflectedScene = lerp(darkenedScene, planarRefl, planarBlend);
                float bodyColorOverlay = _BodyColorOverlay * saturate(shallowThickness + visibleAlpha);
                float3 bodyOverlayColor = _WaterColor.rgb * lerp(0.24, 0.55, sceneBrightness);
                reflectedScene = lerp(reflectedScene, bodyOverlayColor, bodyColorOverlay);
                // Separate light-driven additive contributions so brightness can be applied
                // only to them, not to scene-sampled reflections (which already capture brightness).
                float3 lightAdditive = tint + meniscusLight + meniscusLineLighting + lowLightEdgeLight + smallGlints + specularColor;
                float3 finalColor = reflectedScene
                    + lightAdditive
                    + envRefl * (1.0 - planarBlend * 0.70);
                visibleAlpha = max(visibleAlpha, glintMask * _GlintStrength * 0.12);

                // 조명 종류에 무관한 최소 가시성 보장
                // spot/fill/area 조명만 있는 씬에서도 ONNX가 감지할 수 있도록
                // 가장자리(fresnel) + 수직면 + 접촉부를 기반으로 한 베이스 알파
                float baseEdgeAlpha  = fresnel * 0.28 * _FresnelMax;
                float baseSideAlpha  = (1.0 - horizontalness) * 0.20;
                float baseContactAlpha = contact * contactMask * 0.18;
                float baseWetDarken  = saturate(shallowThickness * 0.35 + radialMask * contactMask * 0.12);
                float lightIndependentAlpha = saturate(baseEdgeAlpha + baseSideAlpha + baseContactAlpha + baseWetDarken);
                visibleAlpha = max(visibleAlpha, lightIndependentAlpha);

                // 베이스 wet darkening: 조명 없어도 바닥이 젖은 효과 최소 표현
                float baseDarken = baseWetDarken * _WaterDarkening * 0.4;
                darkenedScene = lerp(darkenedScene, darkenedScene * (1.0 - baseDarken), 1.0 - visibilityGate);

                // Low alpha should not erase the small floor distortion/darkening that
                // makes a clear shallow puddle readable. Compensate only transmission,
                // leaving reflection and tint alpha-controlled.
                float transmissionReveal = shallowThickness
                    * visibilityGate
                    * floorRefractionMask
                    * saturate(_RefractionStr * 12.0);
                float transmissionCompensation = transmissionReveal
                    * min(2.25, max(0.0, rcp(max(0.12, visibleAlpha)) - 1.0));
                finalColor += (darkenedScene - undisturbedScene) * transmissionCompensation;
                finalColor = lerp(finalColor, finalColor * (1.0 - _SilhouetteStrength * sceneBrightness * silhouette), visibleAlpha);

                // _LiquidLightingTint: color temperature cast — applies to full output.
                // _LiquidLightingBrightness: scales only light-driven contributions (specular,
                // highlights, tint). Scene reflections already capture scene brightness and must
                // not be amplified again, or the liquid turns white/opaque at high brightness.
                finalColor = (finalColor - lightAdditive) * _LiquidLightingTint.rgb
                           + lightAdditive * _LiquidLightingTint.rgb * _LiquidLightingBrightness;
                visibleAlpha = visibleAlpha * _LiquidLightingOpacityMultiplier;
                return float4(finalColor, visibleAlpha);
            }
            ENDHLSL
    }
    }
    FallBack Off
    CustomEditor "MetaballCheapWaterShaderGUI"
}
