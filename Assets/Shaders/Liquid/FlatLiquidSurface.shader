Shader "Custom/FlatLiquidSurface"
{
    Properties
    {
        // 형태 마스크
        _MaskTex        ("Shape Mask",           2D)    = "white"  {}
        // 법선 맵 (표면 요철 → 스펙큘러/프레넬 변조)
        _NormalMap      ("Normal Map",           2D)    = "bump"   {}
        [Toggle] _UseMaskTex ("Use Mask (GT)", Float)   = 1
        // 법선 맵 강도
        _NormalStrength ("Normal Intensity",     Range(0, 1))    = 0.0
        // 액체 색 (a = 전체 불투명도). 물=(0.85,0.90,1), 콜라=갈색
        _LiquidColor    ("Liquid Color",         Color) = (0.85, 0.90, 1.0, 1.0)
        // 바닥 곱셈 어둡기 (1=완전 검정). 물=0.87 → 주변 대비 ~13% 어둡게
        _DarkenAmount   ("Darken (multiply)",    Range(0.0, 1.0)) = 0.87
        // 베이스 불투명도
        _Opacity        ("Interior Opacity",     Range(0, 1))    = 0.92
        // Smoothness
        _Smoothness     ("Smoothness",           Range(0, 1))    = 0.93
        // 스펙큘러 세기
        _SpecularStrength("Specular Strength",   Range(0, 3))    = 1.2
        // 가장자리 페이드 폭
        _EdgeFade       ("Edge Fade Width",      Range(0.01, 0.4)) = 0.12
        // 가장자리 하이라이트
        _EdgeHighlight  ("Edge Highlight",       Range(0, 1)) = 0.20
        _EdgeWidth      ("Edge Highlight Width", Range(0.001, 0.05)) = 0.012
        // 메니스커스 외부 기울기 (0=없음, 1=강하게)
        _MeniscusTilt   ("Meniscus Tilt",        Range(0, 2.0))  = 0.65
        // GT 모드: 1=마스크 범위를 흰색 솔리드로 출력 (세그멘테이션 어노테이션용)
        // 반사: 로봇 카메라 렌더 순간 = 공유 바닥 Planar Reflection, 그 외 카메라 = 반사 프로브(box projection)
        _FresnelF0         ("Fresnel F0 (water 0.02)",    Range(0, 0.2))  = 0.02
        _ReflectionStrength("Reflection Strength",        Range(0, 3))    = 1.0
        _ReflectionDistort ("Reflection Distortion",      Range(0, 0.1))  = 0.015
        _ReflectionTint    ("Reflection Tint",            Color)          = (1, 1, 1, 1)
        _ReflectionMin     ("Reflection Min Weight",      Range(0, 1))    = 0.0
        // 물 사실감(11/24): 기본값 = 기존 동작(콜라 유지). 물 머티리얼에서만 사용
        _ReflectionBlur    ("Reflection Blur (mip)",      Range(0, 6))    = 0
        _ReflectionContrast("Reflection Contrast",        Range(0, 1))    = 1
        _RefractionStrength("Refraction Offset",          Range(0, 0.05)) = 0
        _RimPx             ("Meniscus Rim Width (px)",    Range(0, 6))    = 0
        _RimTilt           ("Meniscus Rim Tilt",          Range(0, 3))    = 1.2
        _RimBrightness     ("Meniscus Rim Brightness",    Range(0, 3))    = 0
        _GlintThreshold    ("Glint Threshold (HDR)",      Range(0, 8))    = 1.5
        _GlintStrength     ("Glint Strength",             Range(0, 4))    = 0
        _SpecLightStrength ("Ceiling Spec-only Lights",   Range(0, 20))   = 0
        _SpecLightSmooth   ("Spec-only Smoothness",       Range(0.5, 1))  = 0.97
        [Toggle] _GTMode        ("GT Mode (white mask)", Float) = 0
        // 디버그: 1=OpaqueTexture 원본만 출력
        [Toggle] _DebugOpaqueOnly ("Debug: Opaque Only", Float) = 0
        [HideInInspector] _ZOffset ("Z Offset", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType"       = "Transparent"
            "Queue"            = "Transparent"
            "RenderPipeline"   = "UniversalPipeline"
            "IgnoreProjector"  = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -1, -1

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_MaskTex);  SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            // 공유 바닥 Planar Reflection (FloorPlanarReflection 이 로봇 카메라 렌더 순간에만 설정)
            TEXTURE2D(_FloorPlanarReflTex); SAMPLER(sampler_FloorPlanarReflTex);
            float _FloorPlanarReflActive;
            // 천장 조명 위치(베이크 조명) — 액체 전용 스펙큘러 (RoomSizeManager.PublishSpecLights)
            float4 _SpecLightPos[16];
            float  _SpecLightCount;

            CBUFFER_START(UnityPerMaterial)
                float4 _MaskTex_ST;
                float4 _NormalMap_ST;
                float4 _LiquidColor;
                float  _NormalStrength;
                float  _DarkenAmount;
                float  _Opacity;
                float  _Smoothness;
                float  _SpecularStrength;
                float  _EdgeFade;
                float  _EdgeHighlight;
                float  _EdgeWidth;
                float  _MeniscusTilt;
                float  _UseMaskTex;
                float  _GTMode;
                float  _DebugOpaqueOnly;
                float  _FresnelF0;
                float  _ReflectionStrength;
                float  _ReflectionDistort;
                float4 _ReflectionTint;
                float  _ReflectionMin;
                float  _ReflectionBlur;
                float  _ReflectionContrast;
                float  _RefractionStrength;
                float  _RimPx;
                float  _RimTilt;
                float  _RimBrightness;
                float  _GlintThreshold;
                float  _GlintStrength;
                float  _SpecLightStrength;
                float  _SpecLightSmooth;
                float4 _MaskTex_TexelSize;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float2 uvNormal    : TEXCOORD1;
                float3 positionWS  : TEXCOORD2;
                float3 normalWS    : TEXCOORD3;
                float3 tangentWS   : TEXCOORD4;
                float3 bitangentWS : TEXCOORD5;
                float3 viewDirWS   : TEXCOORD6;
                float  fogFactor   : TEXCOORD7;
                float4 screenPos   : TEXCOORD8;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs   nmInputs  = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                o.positionCS  = posInputs.positionCS;
                o.positionWS  = posInputs.positionWS;
                o.normalWS    = nmInputs.normalWS;
                o.tangentWS   = nmInputs.tangentWS;
                o.bitangentWS = nmInputs.bitangentWS;
                o.viewDirWS   = GetWorldSpaceViewDir(posInputs.positionWS);
                o.uv          = TRANSFORM_TEX(input.uv, _MaskTex);
                o.uvNormal    = TRANSFORM_TEX(input.uv, _NormalMap);
                o.fogFactor   = ComputeFogFactor(o.positionCS.z);
                o.screenPos   = ComputeScreenPos(o.positionCS);
                return o;
            }

            float3 CalcSpecular(float3 normalWS, float3 viewDir,
                                float3 lightDir, float3 lightColor,
                                float attenuation, float smoothness)
            {
                float3 halfDir = normalize(lightDir + viewDir);
                float  NdotH   = saturate(dot(normalWS, halfDir));
                float  specPow = exp2(smoothness * 10.0 + 1.0);
                return lightColor * (pow(NdotH, specPow) * attenuation);
            }

            half4 frag(Varyings input) : SV_Target
            {
                // ── 마스크 ────────────────────────────────────────────
                float maskAlpha = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).r;
                clip(maskAlpha - 0.02);

                // ── GT 모드: 세그멘테이션 어노테이션 흰색 출력 ───────
                if (_GTMode > 0.5)
                    return half4(1.0, 1.0, 1.0, 1.0);

                // ── 화면 UV ──────────────────────────────────────────
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float3 opaqueColor = SampleSceneColor(screenUV);

                if (_DebugOpaqueOnly > 0.5)
                    return half4(opaqueColor, 1.0);

                // ── 뷰 방향 ──────────────────────────────────────────
                float3 viewDir = normalize(input.viewDirWS);

                // ── 법선 맵 기본 ──────────────────────────────────────
                float3 tangentNormal = lerp(
                    float3(0, 0, 1),
                    UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uvNormal)),
                    _NormalStrength);
                tangentNormal = normalize(tangentNormal);

                // ── 메니스커스 노멀 (가장자리 1~3% 폭) ───────────────
                // UV 중심(0.5,0.5)에서 바깥 방향으로 노멀 기울임
                // → 경계에서 천장/헤드 조명을 받아 약한 반짝임 발생
                {
                    float2 uvCentered = input.uv - float2(0.5, 0.5);
                    float uvLen = length(uvCentered);
                    float2 outwardUV = uvLen > 0.001 ? uvCentered / uvLen : float2(0, 0);

                    // 경계 밴드: maskAlpha 2% ~ 5% 사이가 메니스커스 구간
                    float menW = 0.03;
                    float t = saturate((maskAlpha - 0.02) / menW);
                    float meniscusBand = t * (1.0 - saturate((maskAlpha - 0.02 - menW) / menW));

                    float3 meniscusTN = normalize(float3(
                        outwardUV.x * _MeniscusTilt * meniscusBand,
                        outwardUV.y * _MeniscusTilt * meniscusBand,
                        1.0));
                    if (_RimPx <= 0.0)
                        tangentNormal = normalize(lerp(tangentNormal, meniscusTN, saturate(meniscusBand)));
                }

                // ── 메니스커스 테두리 (마스크 경계 안쪽 1~3px, 마스크 기울기 방향으로 노멀 기울임) ──
                // GT 경계(mask = _EdgeFade*0.5) 에서 안쪽으로 _RimPx 화면 픽셀 폭
                float rimBand = 0.0;
                if (_RimPx > 0.0)
                {
                    float2 du = float2(_MaskTex_TexelSize.x * 2.0, 0);
                    float2 dv = float2(0, _MaskTex_TexelSize.y * 2.0);
                    float2 g = float2(
                        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + du).r - SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - du).r,
                        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + dv).r - SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - dv).r);
                    float gl = length(g);
                    float2 outward = gl > 1e-5 ? -g / gl : float2(0, 0);
                    float edge0 = _EdgeFade * 0.5;
                    float pxw = max(fwidth(maskAlpha), 1e-4) * _RimPx;
                    rimBand = saturate(1.0 - (maskAlpha - edge0) / pxw) * step(edge0 * 0.5, maskAlpha);
                    float3 rimTN = normalize(float3(outward * _RimTilt, 1.0));
                    tangentNormal = normalize(lerp(tangentNormal, rimTN, rimBand));
                }

                // ── TBN 변환 ──────────────────────────────────────────
                float3x3 TBN = float3x3(
                    normalize(input.tangentWS),
                    normalize(input.bitangentWS),
                    normalize(input.normalWS));
                float3 normalWS = normalize(mul(tangentNormal, TBN));

                // 뒷면 노멀 반전 (Cull Off)
                if (dot(normalWS, viewDir) < 0.0)
                    normalWS = -normalWS;

                // ── 프레넬 ────────────────────────────────────────────
                float NdotV   = saturate(dot(normalWS, viewDir));
                float fresnel = pow(1.0 - NdotV, 4.0);

                // ── 베이스: OpaqueTexture × (1-darken) × tint ────────
                // DarkenAmount=0.87 → opaqueColor × 0.13 → 주변 대비 ~87% 어둡게
                // 굴절: 미세 노멀로 바닥 무늬가 살짝 어긋남 (_RefractionStrength=0 이면 기존과 동일)
                float3 refracted = _RefractionStrength > 0.0
                    ? SampleSceneColor(screenUV + tangentNormal.xy * _RefractionStrength)
                    : opaqueColor;
                float3 baseColor = refracted * (1.0 - _DarkenAmount) * _LiquidColor.rgb;

                // ── 그림자 ───────────────────────────────────────────
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                    float4 shadowCoord = float4(0,0,0,0);
                #endif

                // ── 메인 라이트 스펙큘러 ──────────────────────────────
                Light mainLight = GetMainLight(shadowCoord);
                float3 specular = CalcSpecular(normalWS, viewDir,
                    mainLight.direction, mainLight.color,
                    mainLight.distanceAttenuation * mainLight.shadowAttenuation,
                    _Smoothness) * _SpecularStrength;

                // ── 추가 조명 (천장 포인트 + RobotHeadLight) ──────────
                #ifdef _ADDITIONAL_LIGHTS
                    uint lightCount = GetAdditionalLightsCount();
                    for (uint i = 0u; i < lightCount; i++)
                    {
                        Light addLight = GetAdditionalLight(i, input.positionWS);
                        float atten = addLight.distanceAttenuation * addLight.shadowAttenuation;
                        specular += CalcSpecular(normalWS, viewDir,
                            addLight.direction, addLight.color,
                            atten, _Smoothness) * _SpecularStrength;
                    }
                #endif

                // ── 천장 조명 스펙큘러 전용(실시간 조명 아님) → 미세 노멀이 맞는 곳에 점 반짝임 ──
                if (_SpecLightStrength > 0.0)
                {
                    int cnt = (int)_SpecLightCount;
                    // Blinn-Phong 정규화 (p+8)/(8π): 매끈할수록 작고 밝은 점
                    float specNorm = (exp2(_SpecLightSmooth * 10.0 + 1.0) + 8.0) / 25.1327;
                    for (int k = 0; k < cnt; k++)
                    {
                        float3 toL = _SpecLightPos[k].xyz - input.positionWS;
                        float d2 = max(dot(toL, toL), 0.01);
                        specular += CalcSpecular(normalWS, viewDir, toL * rsqrt(d2), float3(1.0, 0.98, 0.94),
                            _SpecLightPos[k].w / d2, _SpecLightSmooth) * (_SpecLightStrength * specNorm);
                    }
                }

                // ── 반사 (프레넬 Schlick, 물 F0=0.02) ─────────────────
                // 로봇 카메라: 공유 바닥 Planar Reflection (벽·조명·천장이 비침)
                // 메인/탑뷰 카메라: 베이크 반사 프로브 (box projection)
                float perceptualRoughness = 1.0 - _Smoothness;
                float3 reflDir = reflect(-viewDir, normalWS);
                float3 reflColor;
                float3 glint = 0;
                if (_FloorPlanarReflActive > 0.5)
                {
                    float2 reflUV = screenUV + tangentNormal.xy * _ReflectionDistort;
                    // 흐린 반사: 밉맵 레벨(_ReflectionBlur) + 대비 축소(평균색 쪽으로)
                    reflColor = SAMPLE_TEXTURE2D_LOD(_FloorPlanarReflTex, sampler_FloorPlanarReflTex, reflUV, _ReflectionBlur).rgb;
                    float3 reflAvg = SAMPLE_TEXTURE2D_LOD(_FloorPlanarReflTex, sampler_FloorPlanarReflTex, reflUV, 7.0).rgb;
                    reflColor = lerp(reflAvg, reflColor, _ReflectionContrast);
                    // 반짝임: 선명한 반사에서 밝은 점(천장 조명 기구)만 추려 더함 — 미세 노멀로 여러 점
                    if (_GlintStrength > 0.0)
                    {
                        float3 sharp = SAMPLE_TEXTURE2D_LOD(_FloorPlanarReflTex, sampler_FloorPlanarReflTex, reflUV, 0).rgb;
                        glint = max(sharp - _GlintThreshold, 0.0) * _GlintStrength;
                    }
                }
                else
                {
                    reflColor = GlossyEnvironmentReflection(reflDir, input.positionWS, perceptualRoughness, 1.0h);
                }
                reflColor *= _ReflectionTint.rgb;
                float schlick = _FresnelF0 + (1.0 - _FresnelF0) * pow(1.0 - NdotV, 5.0);
                float reflW = saturate(max(_ReflectionMin, schlick) * _ReflectionStrength);

                // 투과(굴절된 바닥) 와 반사를 프레넬로 섞음 + 스펙큘러(헤드라이트·Key 스팟)
                float3 finalColor = lerp(baseColor, reflColor, reflW) + specular + glint * reflW;
                // 메니스커스 테두리: 기울어진 노멀이 받은 반사·스펙큘러를 얇은 밝은 선으로
                finalColor += rimBand * _RimBrightness * (reflColor * 0.6 + specular + 0.05);

                // ── 가장자리 페이드 ───────────────────────────────────
                float edgeFade = smoothstep(0.0, _EdgeFade, maskAlpha);

                // ── 가장자리 하이라이트 (프레넬 + 스펙큘러) ──────────
                float edgeBand = smoothstep(0.02, 0.02 + _EdgeWidth, maskAlpha)
                               * (1.0 - smoothstep(0.02 + _EdgeWidth, 0.02 + _EdgeWidth * 5.0, maskAlpha));
                float specBrightness = saturate(dot(specular, float3(0.333, 0.333, 0.333)));
                finalColor += _EdgeHighlight * edgeBand * saturate(fresnel * 1.2 + specBrightness * 0.5);

                // ── 최종 alpha ────────────────────────────────────────
                float finalAlpha = edgeFade * _Opacity * _LiquidColor.a;

                // ── 포그 ──────────────────────────────────────────────
                finalColor = MixFog(finalColor, input.fogFactor);

                return half4(finalColor, finalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
