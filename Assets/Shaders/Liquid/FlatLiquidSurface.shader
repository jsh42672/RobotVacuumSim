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
        _RimMaxAdd         ("Meniscus Rim Max Add",       Range(0, 3))    = 0.3
        _RimNoiseFreq      ("Rim Normal Noise Freq (UV)", Range(0, 64))   = 0
        _RimNoiseAngle     ("Rim Normal Noise Angle",     Range(0, 1.5))  = 0
        _RimSmooth         ("Rim/Drop Spec Smoothness (0=Smoothness)", Range(0, 1)) = 0
        _DomeHeight        ("Drop Dome Height (mask G x texels)", Range(0, 64)) = 0
        _AddLightSpec      ("Additional Light Specular",  Range(0, 1))    = 1
        // w1: 경계 안티에일리어싱 폭(화면 px). 0 = 기존 smoothstep(_EdgeFade). 50% 지점 = GT clip(0.06)
        _EdgePx            ("Edge AA Width (px, 0=legacy)", Range(0, 4))  = 0
        // w2: 두께감 — 마스크 B = 안쪽 거리(텍셀/16). 경계에서 _ThickPx 텍셀까지 볼록면
        _ThickPx           ("Thickness Band (texels, 0=off)", Range(0, 16)) = 0
        _ThickTilt         ("Thickness Normal Tilt",      Range(0, 3))    = 0
        _ThickRefract      ("Thickness Refraction (screen UV)", Range(0, 0.03)) = 0
        _ThickBright       ("Thickness Light-side Max Add", Range(0, 1))  = 0
        _ThickDark         ("Thickness Far-side Darken",  Range(0, 1))    = 0
        [Toggle] _DebugAlpha ("Debug: Alpha Only", Float) = 0
        [Toggle] _DebugCaustic ("Debug: Caustic (R band, G sd/bw, B camSide)", Float) = 0
        // l2: 실시간(URP 추가) 조명 스펙큘러를 전용 배열과 같은 Blinn-Phong 정규화로 (0 = 기존)
        _AddLightNorm      ("Additional Light Spec Normalize", Range(0, 1)) = 0
        // l2: 조명별 가장자리 효과 — 메니스커스가 빛을 꺾어 경계에 얇은 어두운 고리, 바로 안쪽에 밝은 코스틱 띠
        //     세기 = 그 조명이 바닥에 주는 빛의 비율(조명 E / (모든 조명 E + 환경광)) → 약하거나 먼 조명은 거의 안 보임
        _RingPx            ("Edge Dark Ring Width (texels, 0=off)", Range(0, 6)) = 0
        _RingDark          ("Edge Dark Ring Strength",    Range(0, 1.5))  = 0
        _CausticPx         ("Caustic Band Width (texels)", Range(0, 16))  = 0
        _Caustic           ("Caustic Band Strength",      Range(0, 4))    = 0
        _SparkleFreq       ("Caustic Sparkle Freq (UV)",  Range(0, 400))  = 160
        // l3: 카메라와 거의 같은 방향의 조명(헤드라이트·휴대폰 라이트) 전용
        _CrescentPx        ("Coaxial Crescent Width (texels, 0=off)", Range(0, 16)) = 0
        _Crescent          ("Coaxial Crescent Strength",  Range(0, 6))    = 0
        _CrescentDark      ("Coaxial Far-edge Darken",    Range(0, 1.5))  = 0
        _CoaxNoDarken      ("Coaxial Light: skip DarkenAmount", Range(0, 1)) = 0
        // l4: 초승달 띠 폭을 물리 단위로 — 메니스커스 폭(mm, 물 모세관 길이 약 2.7mm) × _RimLightWidth(1~2배). 0 이면 _CrescentPx(텍셀) 사용
        _MeniscusMM        ("Meniscus Width (mm, 0=use texels)", Range(0, 10)) = 0
        _RimLightWidth     ("Rim Light Width (x physical)", Range(1, 2)) = 1
        // l5: 가까운 쪽(카메라 쪽) 안쪽 코스틱 띠 — 폭 = 웅덩이 화면 높이의 10%, 안쪽으로 서서히 사라짐, 밝기 = 바닥 × (1 + 이 값 × 헤드라이트 비율)
        _CausticBand       ("Near-edge Caustic Band (x floor)", Range(0, 1.5)) = 0
        _PuddleScreenH     ("Puddle Screen Height (px, set per capture)", Float) = 0
        _FarDarkWidth      ("Far-edge Dark Line Width (x)", Range(1, 4)) = 1
        _BDistMax          ("Mask B Distance Max (texels)", Float) = 16
        // D0: 물리 가장자리 (마스크 G = 요소 반지름/64 텍셀). 1 이면 돔·두께감 노멀 대신 접촉각 기반 곡면
        _PhysEdge          ("Physical Edge Profile (G = radius)", Range(0, 1)) = 0
        // l6: 코스틱 영역 폭 = 웅덩이 화면 높이 × 이 값 (학습 시 0.15~0.35 랜덤 예정). 0 이면 l5 의 10% 띠
        _CausticWidth      ("Near Caustic Area Width (x puddle height)", Range(0, 0.5)) = 0
        // l6: 먼 쪽 어두운 메니스커스 선의 최소 세기(조명 종류와 무관, 헤드라이트 없어도 보임)
        _FarDarkBase       ("Far-edge Dark Line Base (any light)", Range(0, 1)) = 0
        _GlintThreshold    ("Glint Threshold (HDR)",      Range(0, 8))    = 1.5
        _GlintStrength     ("Glint Strength",             Range(0, 4))    = 0
        _SpecLightStrength ("Ceiling Spec-only Lights",   Range(0, 20))   = 0
        _SpecLightSmooth   ("Spec-only Smoothness",       Range(0.5, 1))  = 0.97
        // T5: 천장 조명 전용 스펙큘러를 점광원 Blinn-Phong(넓은 꼬리가 포화 → 흰 페인트) 대신 조명 원판의 거울상으로. 0 = 기존
        _SpecDisc          ("Ceiling Light as Reflected Disc", Range(0, 1)) = 0
        _SpecDiscRadius    ("Reflected Disc Radius (m)",  Range(0.02, 0.4)) = 0.16
        // 하이라이트 밝기 상한: 노출 적용 뒤 선형 값(로봇 카메라, CaptureExposure). 다른 카메라는 바닥 밝기의 6배
        _SpecDiscMax       ("Highlight Max (exposed linear)", Range(0.1, 4)) = 0.9
        // 원판 반사에 쓰는 노멀의 잔물결 비율(1 = 전부)
        _SpecDiscNormal    ("Disc Normal Ripple",         Range(0, 1)) = 0.35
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
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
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
            // 반짝임 전용 조명 색(장면 색온도). 설정 안 되면(0) 기존 색 (1, 0.98, 0.94)
            float4 _SpecLightTint;
            // l1: 조명별 색 (실시간 조명 모드). rgb 합이 0 이면 _SpecLightTint
            float4 _SpecLightCol[16];
            // 로봇 카메라 후처리 노출 배율 2^EV (CaptureExposure 가 설정, 없으면 0)
            float _CaptureExposureMul;
            float3 SpecTint() { return dot(_SpecLightTint.rgb, 1.0.xxx) > 0.0 ? _SpecLightTint.rgb : float3(1.0, 0.98, 0.94); }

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
                float  _RimMaxAdd;
                float  _RimNoiseFreq;
                float  _RimNoiseAngle;
                float  _RimSmooth;
                float  _DomeHeight;
                float  _AddLightSpec;
                float  _EdgePx;
                float  _ThickPx;
                float  _ThickTilt;
                float  _ThickRefract;
                float  _ThickBright;
                float  _ThickDark;
                float  _DebugAlpha;
                float  _DebugCaustic;
                float  _AddLightNorm;
                float  _RingPx;
                float  _RingDark;
                float  _CausticPx;
                float  _Caustic;
                float  _SparkleFreq;
                float  _CrescentPx;
                float  _Crescent;
                float  _CrescentDark;
                float  _CoaxNoDarken;
                float  _MeniscusMM;
                float  _RimLightWidth;
                float  _CausticBand;
                float  _PuddleScreenH;
                float  _FarDarkWidth;
                float  _BDistMax;
                float  _PhysEdge;
                float  _CausticWidth;
                float  _FarDarkBase;
                float  _GlintThreshold;
                float  _GlintStrength;
                float  _SpecLightStrength;
                float  _SpecLightSmooth;
                float  _SpecDisc;
                float  _SpecDiscRadius;
                float  _SpecDiscMax;
                float  _SpecDiscNormal;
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

            // 값 노이즈 (저주파 메니스커스 노멀 흔들기용)
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }
            float ValueNoise(float2 p)
            {
                float2 i = floor(p); float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // 반사 광선이 천장 높이와 만나는 점이 조명 원판 안이면 빛남 → 조명 모양(원)의 작은 거울상. 밝기 = 원판 휘도 × 프레넬
            float3 DiscSpecular(float3 normalWS, float3 geomNormalWS, float3 viewDir, float3 positionWS)
            {
                float3 n = normalize(lerp(geomNormalWS, normalWS, _SpecDiscNormal));
                float3 R = reflect(-viewDir, n);
                int cnt = (int)_SpecLightCount;
                if (cnt <= 0 || _SpecLightStrength <= 0.0) return 0;
                float2 slope = R.xz / max(R.y, 0.02);
                // 화면 한 픽셀이 천장에서 차지하는 크기(m) → 가장자리 안티에일리어싱, 원판보다 크면 덮는 비율만큼 약하게
                float px = length(fwidth(positionWS.xz + slope * 2.5));
                float r = _SpecDiscRadius, w = clamp(px, 0.08 * r, r);
                float cover = saturate(r * r / max(px * px, 1e-6));
                float nv = saturate(dot(n, viewDir));
                float f = saturate((_FresnelF0 + (1.0 - _FresnelF0) * pow(1.0 - nv, 5.0)) * _ReflectionStrength);
                float3 s = 0;
                for (int k = 0; k < cnt; k++)
                {
                    float h = _SpecLightPos[k].y - positionWS.y;
                    float d = length(positionWS.xz + slope * h - _SpecLightPos[k].xz);
                    float disc = (1.0 - smoothstep(r - w, r + w, d)) * cover * step(0.02, R.y);
                    float3 lc = dot(_SpecLightCol[k].rgb, 1.0.xxx) > 0.0 ? _SpecLightCol[k].rgb : SpecTint();
                    s += lc * (_SpecLightPos[k].w / (r * r) * disc * f);
                }
                return s;
            }

            // 메인·추가·전용 스펙큘러 합 (smooth 만 다르게 두 번 호출: 보통 / 테두리·방울용 날카로운)
            float3 SumSpecular(float3 normalWS, float3 viewDir, float3 positionWS, float4 shadowCoord, float smooth, float specOnlySmooth, float2 screenUV, bool includeAdd = true)
            {
                Light mainLight = GetMainLight(shadowCoord);
                float3 spec = CalcSpecular(normalWS, viewDir, mainLight.direction, mainLight.color,
                    mainLight.distanceAttenuation * mainLight.shadowAttenuation, smooth) * _SpecularStrength;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                if (includeAdd)
                {
                    InputData inputData = (InputData)0; inputData.positionWS = positionWS; inputData.normalizedScreenSpaceUV = screenUV;
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light addLight = GetAdditionalLight(lightIndex, positionWS);
                        float atten = addLight.distanceAttenuation * addLight.shadowAttenuation;
                        float addNorm = lerp(1.0, (exp2(smooth * 10.0 + 1.0) + 8.0) / 25.1327, _AddLightNorm);
                        spec += CalcSpecular(normalWS, viewDir, addLight.direction, addLight.color, atten, smooth) * (_SpecularStrength * _AddLightSpec * addNorm);
                    LIGHT_LOOP_END
                }
                #endif
                if (_SpecLightStrength > 0.0 && _SpecDisc < 0.5)
                {
                    int cnt = (int)_SpecLightCount;
                    // Blinn-Phong 정규화 (p+8)/(8π): 매끈할수록 작고 밝은 점
                    float specNorm = (exp2(specOnlySmooth * 10.0 + 1.0) + 8.0) / 25.1327;
                    for (int k = 0; k < cnt; k++)
                    {
                        float3 toL = _SpecLightPos[k].xyz - positionWS;
                        float d2 = max(dot(toL, toL), 0.01);
                        float3 lc = dot(_SpecLightCol[k].rgb, 1.0.xxx) > 0.0 ? _SpecLightCol[k].rgb : SpecTint();
                        spec += CalcSpecular(normalWS, viewDir, toL * rsqrt(d2), lc,
                            _SpecLightPos[k].w / d2, specOnlySmooth) * (_SpecLightStrength * specNorm);
                    }
                }
                return spec;
            }

            // 메니스커스 폭(mm)을 마스크 텍셀 수로 (쿼드 1m × 오브젝트 스케일 / 마스크 해상도). 0 이면 -1
            float MeniscusTexels()
            {
                if (_MeniscusMM <= 0.0) return -1.0;
                float texelW = max(length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20)) * _MaskTex_TexelSize.x, 1e-5);
                return _MeniscusMM * 0.001 / texelW;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float menTex = MeniscusTexels();
                // ── 마스크 ────────────────────────────────────────────
                float maskAlpha = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).r;
                clip(maskAlpha - (_EdgePx > 0.0 ? 0.001 : 0.02));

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
                // ── 위성 물방울 돔 노멀 (마스크 G = 반구 높이 / 텍셀) ──
                float domeW = 0.0;
                if (_DomeHeight > 0.0)
                {
                    float2 tu = float2(_MaskTex_TexelSize.x, 0), tv = float2(0, _MaskTex_TexelSize.y);
                    float hR = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + tu).g;
                    float hL = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - tu).g;
                    float hU = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + tv).g;
                    float hD = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - tv).g;
                    float hC = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).g;
                    domeW = saturate(max(max(max(hR, hL), max(hU, hD)), hC) * 255.0);
                    float2 dh = float2(hR - hL, hU - hD) * 0.5 * _DomeHeight;
                    float3 domeTN = normalize(float3(-dh, 1.0));
                    tangentNormal = normalize(lerp(tangentNormal, domeTN, domeW));
                }

                // ── D0 물리 가장자리: 방울 반지름·접촉각 기반 곡면 노멀, 높이 ──
                float physR = 1e5, physD = 0.0, physH = 0.0, physHMax = 0.00135;
                float2 physOut = float2(0, 0);
                if (_PhysEdge > 0.5)
                {
                    float2 tu = float2(_MaskTex_TexelSize.x, 0), tv = float2(0, _MaskTex_TexelSize.y);
                    float gR = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).g;
                    physR = max(gR * 64.0, 0.5);                                   // 요소 반지름(텍셀)
                    physD = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).b * _BDistMax;
                    float2 gB = float2(
                        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + tu).b - SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - tu).b,
                        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + tv).b - SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - tv).b);
                    float gl = length(gB);
                    physOut = gl > 1e-5 ? -gB / gl : float2(0, 0);
                    float texelW = max(length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20)) * _MaskTex_TexelSize.x, 1e-5);
                    float w = max(min(physR, 0.0027 / texelW), 0.5);              // 곡면 폭 = min(r, 2.7mm) (텍셀)
                    float theta = radians(lerp(20.0, 45.0, Hash21(float2(floor(gR * 255.0 + 0.5), 7.31))));
                    float t2 = tan(theta * 0.5);
                    float x = saturate(physD / w);
                    float slope = 2.0 * t2 * (1.0 - x) * step(0.06, maskAlpha);   // dh/dd (같은 단위)
                    physH = w * texelW * t2 * (1.0 - (1.0 - x) * (1.0 - x));      // 높이(m), 최대 = min(r,2.7mm)·tan(θ/2)
                    physHMax = 0.0027 * tan(radians(22.5));
                    tangentNormal = normalize(float3(tangentNormal.xy + physOut * slope, tangentNormal.z));
                }

                // ── w2 두께감: 경계에서 안쪽 _ThickPx 텍셀까지 볼록면 (마스크 B = 안쪽 거리/16 텍셀) ──
                float thickBand = 0.0;
                float2 thickOut = float2(0, 0);
                if (_ThickPx > 0.0)
                {
                    float2 tu = float2(_MaskTex_TexelSize.x, 0), tv = float2(0, _MaskTex_TexelSize.y);
                    float dC = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).b * _BDistMax;
                    float2 g = float2(
                        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + tu).b - SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - tu).b,
                        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + tv).b - SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - tv).b);
                    float gl = length(g);
                    thickOut = gl > 1e-5 ? -g / gl : float2(0, 0);       // 바깥 방향 (거리장은 안쪽으로 증가)
                    float thickPx = menTex > 0.0 ? menTex : _ThickPx;     // l4: 물리 폭(메니스커스)
                    if (_PhysEdge > 0.5) thickPx = min(thickPx, 0.15 * physR);   // D0: 반지름의 15% 이하
                    float x = saturate(dC / thickPx);                     // 0 = 경계, 1 = 평평한 안쪽
                    thickBand = (1.0 - x) * (1.0 - x) * step(0.06, maskAlpha);
                    tangentNormal = normalize(float3(tangentNormal.xy + thickOut * (_ThickTilt * thickBand), tangentNormal.z));
                }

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
                    if (_PhysEdge > 0.5) rimBand *= 1.0 - smoothstep(0.10 * physR, 0.15 * physR, physD);   // D0: 반지름의 15% 이하
                    // 저주파 노이즈로 기울기 방향·크기를 흔들어 반짝임이 선이 아니라 점으로 끊기게
                    float tiltScale = 1.0;
                    if (_RimNoiseFreq > 0.0)
                    {
                        float n1 = ValueNoise(input.uv * _RimNoiseFreq);
                        float n2 = ValueNoise(input.uv * _RimNoiseFreq * 1.7 + 17.3);
                        float ang = (n1 - 0.5) * 2.0 * _RimNoiseAngle;
                        float ca = cos(ang), sa = sin(ang);
                        outward = float2(outward.x * ca - outward.y * sa, outward.x * sa + outward.y * ca);
                        tiltScale = lerp(0.25, 1.5, n2);
                    }
                    float3 rimTN = normalize(float3(outward * _RimTilt * tiltScale, 1.0));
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
                float3 refracted = (_RefractionStrength > 0.0 || _ThickRefract > 0.0)
                    ? SampleSceneColor(screenUV + tangentNormal.xy * _RefractionStrength + thickOut * (thickBand * _ThickRefract)
                                       + physOut * (_ThickRefract * saturate(physH / physHMax)))   // D0: 굴절 왜곡 ∝ 높이
                    : opaqueColor;
                float3 baseColor = refracted * (1.0 - _DarkenAmount) * _LiquidColor.rgb;

                // ── 그림자 ───────────────────────────────────────────
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                    float4 shadowCoord = float4(0,0,0,0);
                #endif

                // ── 스펙큘러: 보통 + 테두리·물방울용 날카로운 것 ─────────
                float3 specular = SumSpecular(normalWS, viewDir, input.positionWS, shadowCoord, _Smoothness, _SpecLightSmooth, screenUV);
                // M1: 가장자리(메니스커스·두께감 띠)에서는 실시간 조명(헤드라이트) 정반사 제외 — 카메라 쪽으로 기운 노멀이 헤드라이트를 바로 반사해
                //     가까운 쪽 경계에 얇은 하얀 선이 생기고 코스틱 영역을 덮음. 가장자리 빛은 코스틱 영역(_CausticBand)이 담당
                float edgeSpecW = saturate(max(rimBand, thickBand) * 4.0);
                if (edgeSpecW > 0.0 && _CausticBand > 0.0)
                    specular = lerp(specular, SumSpecular(normalWS, viewDir, input.positionWS, shadowCoord, _Smoothness, _SpecLightSmooth, screenUV, false), edgeSpecW);
                // T5: 천장 조명 = 원판 거울상, 모든 스펙큘러에 밝기 상한
                float specCap = 1e6; float3 discSpec = 0;
                if (_SpecDisc > 0.5)
                {
                    specCap = _FloorPlanarReflActive > 0.5 && _CaptureExposureMul > 0.0 ? _SpecDiscMax / _CaptureExposureMul : max(Luminance(opaqueColor), 1e-3) * 6.0;
                    float3 gn = normalize(input.normalWS); if (dot(gn, viewDir) < 0.0) gn = -gn;
                    discSpec = DiscSpecular(normalWS, gn, viewDir, input.positionWS);
                    specular += discSpec;
                    float sl = max(specular.r, max(specular.g, specular.b));
                    specular *= min(1.0, specCap / max(sl, 1e-6));   // 색을 유지하며 상한
                }
                float sharpW = max(rimBand, domeW);
                float3 specSharp = specular;
                if (sharpW > 0.0 && _RimSmooth > 0.0)
                {
                    float3 sharpAll = SumSpecular(normalWS, viewDir, input.positionWS, shadowCoord, _RimSmooth, max(_RimSmooth, _SpecLightSmooth), screenUV, true);
                    float3 sharpArr = SumSpecular(normalWS, viewDir, input.positionWS, shadowCoord, _RimSmooth, max(_RimSmooth, _SpecLightSmooth), screenUV, false);
                    specSharp = min((rimBand >= domeW ? sharpArr : sharpAll) + discSpec, specCap);   // 테두리 = 천장(전용 배열) 반짝임만, 물방울 = 모든 조명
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
                    reflColor = GlossyEnvironmentReflection(reflDir, input.positionWS, perceptualRoughness, 1.0h, screenUV);   // Forward+ 는 화면 UV 필요
                }
                reflColor *= _ReflectionTint.rgb;
                float schlick = _FresnelF0 + (1.0 - _FresnelF0) * pow(1.0 - NdotV, 5.0);
                float reflW = saturate(max(_ReflectionMin, schlick) * _ReflectionStrength);

                // 투과(굴절된 바닥) 와 반사를 프레넬로 섞음 + 스펙큘러(헤드라이트·Key 스팟)
                // 메니스커스 테두리: 상수 흰 선 없음. 기울어진 노멀의 스펙큘러만 키움(조명을 향한 부분만 반짝임), 상한 _RimMaxAdd
                // 테두리·물방울: 날카로운 스펙큘러만(상한 _RimMaxAdd) → 조명을 향한 작은 점
                float3 specOut = specular;
                if (sharpW > 0.0)
                    specOut = lerp(specular, min(specSharp * (1.0 + _RimBrightness), _RimMaxAdd), sharpW);
                if (_PhysEdge > 0.5) glint *= saturate(physH / physHMax);   // D0: 글린트 ∝ 높이
                // 원판과 글린트(평면 반사의 밝은 점)가 겹쳐 커지지 않게 합에 같은 상한
                float3 addSpec = specOut + glint * reflW;
                addSpec *= min(1.0, specCap / max(max(addSpec.r, max(addSpec.g, addSpec.b)), 1e-6));
                float3 finalColor = lerp(baseColor, reflColor, reflW) + addSpec;
                // 반사(천장 조명 기구·밝은 무늬)까지 더한 값도 상한의 1.25배를 넘지 않게
                if (_SpecDisc > 0.5)
                {
                    float fl = max(finalColor.r, max(finalColor.g, finalColor.b)), fcap = max(specCap * 1.25, max(opaqueColor.r, max(opaqueColor.g, opaqueColor.b)));
                    finalColor *= min(1.0, fcap / max(fl, 1e-6));
                }
                if (_ThickPx > 0.0 && thickBand > 0.0 && (_ThickBright > 0.0 || _ThickDark > 0.0))
                {
                    // 천장 조명 방향(세기 가중 합)을 표면 접평면으로
                    float3 Lsum = float3(0, 0, 0);
                    int cntL = (int)_SpecLightCount;
                    for (int q = 0; q < cntL; q++)
                    {
                        float3 toL = _SpecLightPos[q].xyz - input.positionWS;
                        float d2 = max(dot(toL, toL), 0.01);
                        Lsum += toL * rsqrt(d2) * (_SpecLightPos[q].w / d2);
                    }
                    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    {
                        InputData inputData = (InputData)0; inputData.positionWS = input.positionWS; inputData.normalizedScreenSpaceUV = screenUV;
                        uint nAddT = GetAdditionalLightsCount();
                        LIGHT_LOOP_BEGIN(nAddT)
                            Light al = GetAdditionalLight(lightIndex, input.positionWS);
                            // l5: 동축 조명(헤드라이트)은 두께감 밝은 테두리에서 제외 (둘레 하얀 선 방지, 동축 전용 효과가 따로 있음)
                            Lsum += al.direction * (Luminance(al.color) * al.distanceAttenuation * _AddLightSpec * (1.0 - smoothstep(0.95, 0.995, dot(al.direction, viewDir))));
                        LIGHT_LOOP_END
                    }
                    #endif
                    float2 Lt = float2(dot(Lsum, normalize(input.tangentWS)), dot(Lsum, normalize(input.bitangentWS)));
                    float LtLen = length(Lt);
                    float facing = LtLen > 1e-5 ? dot(thickOut, Lt / LtLen) : 0.0;
                    float brightW = saturate(facing) * thickBand;
                    float darkW = saturate(-facing) * thickBand;
                    float3 avgCol = float3(0, 0, 0); float wsum = 0.0;
                    for (int q2 = 0; q2 < cntL; q2++) { float3 lc2 = dot(_SpecLightCol[q2].rgb, 1.0.xxx) > 0.0 ? _SpecLightCol[q2].rgb : SpecTint(); avgCol += lc2 * _SpecLightPos[q2].w; wsum += _SpecLightPos[q2].w; }
                    avgCol = wsum > 0.0 ? avgCol / wsum : SpecTint();
                    // M2: 밝은 테두리는 고정 광량(avgCol × _ThickBright)이 아니라 주변 바닥 밝기(refracted)에 비례 — 고정값은 캡처 노출 보정(+5.27 EV, 자동 노출 +3)으로
                    //     증폭돼 하얀 선이 됐음. _ThickBright 0.12 × 2.5 = 최대 바닥의 +30% (가장자리 ≤ 1.3배 기준)
                    finalColor = finalColor * (1.0 - _ThickDark * darkW) + refracted * avgCol * (_ThickBright * 2.5 * brightW);
                }

                // ── l2 조명별 가장자리 효과: 어두운 고리 + 코스틱 띠(바닥 무늬가 반짝이는 점) ──
                if (_RingPx > 0.0 || _CausticPx > 0.0)
                {
                    float2 tu = float2(_MaskTex_TexelSize.x, 0), tv = float2(0, _MaskTex_TexelSize.y);
                    float dC = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).b * _BDistMax;   // 경계에서 안쪽 거리(텍셀)
                    float2 g = float2(
                        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + tu).b - SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - tu).b,
                        SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv + tv).b - SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv - tv).b);
                    float gl = length(g);
                    float2 eOut = gl > 1e-5 ? -g / gl : float2(0, 0);
                    // l4: 물리 폭 — 어두운 고리 = 메니스커스의 바깥 절반, 코스틱 띠 = 메니스커스 × _RimLightWidth
                    float ringPx = menTex > 0.0 ? menTex * 0.5 : _RingPx;
                    if (_PhysEdge > 0.5) ringPx = min(ringPx, 0.15 * physR);
                    float causPx = menTex > 0.0 ? menTex * _RimLightWidth : _CausticPx;
                    float ringW = (1.0 - smoothstep(ringPx * 0.5, ringPx, dC)) * step(0.06, maskAlpha);
                    float causW = smoothstep(ringPx * 0.7, ringPx * 1.2, dC) * (1.0 - smoothstep(ringPx + causPx * 0.5, ringPx + causPx, dC));

                    float3 upWS = float3(0, 1, 0);
                    float3 Tw = normalize(input.tangentWS), Bw = normalize(input.bitangentWS);
                    // 바닥이 받는 전체 빛 = 환경광(SH) + 모든 조명
                    float Etot = Luminance(SampleSH(upWS));
                    int cntE = (int)_SpecLightCount;
                    for (int e1 = 0; e1 < cntE; e1++)
                    {
                        float3 toL = _SpecLightPos[e1].xyz - input.positionWS; float d2 = max(dot(toL, toL), 0.01);
                        float3 lc = dot(_SpecLightCol[e1].rgb, 1.0.xxx) > 0.0 ? _SpecLightCol[e1].rgb : SpecTint();
                        Etot += Luminance(lc) * (_SpecLightPos[e1].w / d2) * saturate(dot(upWS, toL * rsqrt(d2)));
                    }
                    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    {
                        InputData inputData = (InputData)0; inputData.positionWS = input.positionWS; inputData.normalizedScreenSpaceUV = screenUV;
                        uint nAddE = GetAdditionalLightsCount();
                        LIGHT_LOOP_BEGIN(nAddE)
                            Light al = GetAdditionalLight(lightIndex, input.positionWS);
                            Etot += Luminance(al.color) * al.distanceAttenuation * saturate(dot(upWS, al.direction)) * _AddLightSpec;
                        LIGHT_LOOP_END
                    }
                    #endif
                    Etot = max(Etot, 1e-4);

                    // 조명별 비율 × 방향 가중 (빛이 들어오는 쪽 가장자리 = 코스틱 강, 반대쪽 = 어두운 고리 강)
                    float ringAmt = 0.0, causAmt = 0.0;
                    // 동축 조명: 조명 방향이 시선과 거의 같음(카메라 바로 옆). 시선을 접평면에 투영 → 카메라 쪽 가장자리 판정
                    float2 Vt = float2(dot(viewDir, Tw), dot(viewDir, Bw)); float vtl = length(Vt); Vt = vtl > 1e-4 ? Vt / vtl : float2(0, 0);
                    float camSide = dot(eOut, Vt);   // +1 = 카메라 쪽 가장자리, -1 = 반대쪽
                    float coaxAmt = 0.0;
                    for (int e2 = 0; e2 < cntE; e2++)
                    {
                        float3 toL = _SpecLightPos[e2].xyz - input.positionWS; float d2 = max(dot(toL, toL), 0.01);
                        float3 Ld = toL * rsqrt(d2);
                        float3 lc = dot(_SpecLightCol[e2].rgb, 1.0.xxx) > 0.0 ? _SpecLightCol[e2].rgb : SpecTint();
                        float f = Luminance(lc) * (_SpecLightPos[e2].w / d2) * saturate(dot(upWS, Ld)) / Etot;
                        float2 Lt = float2(dot(Ld, Tw), dot(Ld, Bw)); float lt = length(Lt);
                        float facing = lt > 0.1 ? dot(eOut, Lt / lt) : 0.0;
                        float cx = smoothstep(0.95, 0.995, dot(Ld, viewDir));
                        ringAmt += f * (1.0 - cx) * (0.6 - 0.4 * facing);
                        causAmt += f * (1.0 - cx) * (0.6 + 0.4 * facing);
                        coaxAmt += f * cx;
                    }
                    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    {
                        InputData inputData = (InputData)0; inputData.positionWS = input.positionWS; inputData.normalizedScreenSpaceUV = screenUV;
                        uint nAddE2 = GetAdditionalLightsCount();
                        LIGHT_LOOP_BEGIN(nAddE2)
                            Light al = GetAdditionalLight(lightIndex, input.positionWS);
                            float f = Luminance(al.color) * al.distanceAttenuation * saturate(dot(upWS, al.direction)) * _AddLightSpec / Etot;
                            float2 Lt = float2(dot(al.direction, Tw), dot(al.direction, Bw)); float lt = length(Lt);
                            float facing = lt > 0.1 ? dot(eOut, Lt / lt) : 0.0;
                            float cx = smoothstep(0.95, 0.995, dot(al.direction, viewDir));
                            ringAmt += f * (1.0 - cx) * (0.6 - 0.4 * facing);
                            causAmt += f * (1.0 - cx) * (0.6 + 0.4 * facing);
                            coaxAmt += f * cx;
                        LIGHT_LOOP_END
                    }
                    #endif
                    // 반짝이는 점: 두 옥타브 값 노이즈를 높은 임계로 → 띠 안의 바닥 무늬가 점처럼 빛남
                    float sp = smoothstep(0.70, 0.95, ValueNoise(input.uv * _SparkleFreq)) * 0.7
                             + smoothstep(0.75, 0.97, ValueNoise(input.uv * _SparkleFreq * 2.3 + 7.1)) * 0.6;
                    finalColor *= 1.0 - saturate(_RingDark * ringAmt) * ringW;
                    finalColor += refracted * (_Caustic * causAmt * causW) * (0.35 + 2.5 * sp);
                    // l3 동축 조명: 헤드라이트가 비춘 바닥은 물 아래로 그대로 비쳐 보임(DarkenAmount 미적용분을 되돌림, 투과 비율만큼)
                    finalColor += refracted * (_DarkenAmount * _CoaxNoDarken * saturate(coaxAmt)) * (1.0 - reflW);
                    if (_CrescentPx > 0.0)
                    {
                        // 카메라 쪽 가장자리: 메니스커스가 꺾은 빛이 모인 밝은 초승달 띠(바닥 무늬가 반짝이는 점처럼)
                        // 띠 폭(텍셀): 물리 폭(mm) ÷ 마스크 텍셀의 월드 크기 (쿼드 1m × 오브젝트 스케일 / 마스크 해상도)
                        float crescPx = menTex > 0.0 ? menTex * _RimLightWidth : _CrescentPx;
                        float crescW = (1.0 - smoothstep(crescPx * 0.5, crescPx, dC)) * step(0.06, maskAlpha) * saturate(camSide);
                        finalColor += refracted * (_Crescent * coaxAmt * crescW) * (0.5 + 2.0 * sp);
                        // 반대쪽 가장자리: 어두운 선 (l5: 폭 × _FarDarkWidth)
                        float fdPx = ringPx * _FarDarkWidth;
                        if (_PhysEdge > 0.5) fdPx = min(fdPx, 0.15 * physR);   // D0: 먼 쪽 어두운 선도 반지름의 15% 이하
                        float farW = (1.0 - smoothstep(fdPx * 0.5, fdPx, dC)) * step(0.06, maskAlpha) * saturate(-camSide);
                        finalColor *= 1.0 - saturate(_CrescentDark * max(coaxAmt, _FarDarkBase)) * farW;
                    }
                    // l5 가까운 쪽 안쪽 코스틱 띠: 경계에서 화면 px 거리 sd, 폭 = 웅덩이 화면 높이 × 10%, 안쪽으로 제곱 감쇠
                    if (_CausticBand > 0.0 && _PuddleScreenH > 0.0)
                    {
                        float sd = dC / max(fwidth(dC), 1e-4);
                        float bw = (_CausticWidth > 0.0 ? _CausticWidth : 0.10) * _PuddleScreenH;
                        // l6: 선이 아닌 영역 — 가까운 쪽 35% 는 거의 같은 밝기, 그 뒤 폭 끝까지 부드럽게 사라짐
                        float band = _CausticWidth > 0.0 ? 1.0 - smoothstep(0.35 * bw, bw, sd) : saturate(1.0 - sd / bw);
                        if (_CausticWidth <= 0.0) band *= band;
                        band *= saturate(camSide * 1.5) * step(0.06, maskAlpha);
                        finalColor += refracted * (_CausticBand * saturate(coaxAmt) * band) * (0.85 + 0.3 * sp);
                        if (_DebugCaustic > 0.5) return half4(band, saturate(sd / bw), camSide * 0.5 + 0.5, 1.0);
                    }
                }

                // ── 가장자리 페이드 ───────────────────────────────────
                float edgeFade = _EdgePx > 0.0
                    ? saturate(0.5 + (maskAlpha - 0.06) / max(fwidth(maskAlpha) * _EdgePx, 1e-4))
                    : smoothstep(0.0, _EdgeFade, maskAlpha);

                // ── 가장자리 하이라이트 (프레넬 + 스펙큘러) ──────────
                float edgeBand = smoothstep(0.02, 0.02 + _EdgeWidth, maskAlpha)
                               * (1.0 - smoothstep(0.02 + _EdgeWidth, 0.02 + _EdgeWidth * 5.0, maskAlpha));
                float specBrightness = saturate(dot(specular, float3(0.333, 0.333, 0.333)));
                finalColor += _EdgeHighlight * edgeBand * saturate(fresnel * 1.2 + specBrightness * 0.5);

                // ── 최종 alpha ────────────────────────────────────────
                float finalAlpha = edgeFade * _Opacity * _LiquidColor.a;

                // ── 포그 ──────────────────────────────────────────────
                finalColor = MixFog(finalColor, input.fogFactor);

                if (_DebugAlpha > 0.5) return half4(1.0, 1.0, 1.0, finalAlpha);
                return half4(finalColor, finalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
