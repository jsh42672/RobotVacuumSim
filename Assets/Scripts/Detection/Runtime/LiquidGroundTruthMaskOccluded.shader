// 실시간 채점(LiveGtScorer) 전용 GT: 가구·헷갈리는 물체의 깊이를 먼저 쓰고(Pass 0), 액체는 깊이 비교로 그린다(Pass 1).
// 정지 이미지 데이터 생성은 Hidden/LiquidGroundTruthMask(깊이 비교 없음)를 그대로 쓴다.
Shader "Hidden/LiquidGroundTruthMaskOccluded"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_GTMaskTex); SAMPLER(sampler_GTMaskTex);
        float _GTUseMask;

        struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

        Varyings vert(Attributes input)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            o.uv = input.uv;
            return o;
        }
        ENDHLSL

        // Pass 0: 가리는 물체 깊이만
        Pass
        {
            ZTest LEqual
            ZWrite On
            Cull Off
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            half4 fragDepth(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        // Pass 1: 액체(Hidden/LiquidGroundTruthMask 와 같은 판정 + 깊이 비교)
        Pass
        {
            ZTest LEqual
            ZWrite Off
            Cull Off
            Offset -1, -1
            ColorMask RGBA
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(Varyings input) : SV_Target
            {
                if (_GTUseMask > 0.5)
                {
                    float maskAlpha = SAMPLE_TEXTURE2D(_GTMaskTex, sampler_GTMaskTex, input.uv).r;
                    clip(maskAlpha - 0.06);
                }
                return half4(1.0h, 1.0h, 1.0h, 1.0h);
            }
            ENDHLSL
        }
    }
}
