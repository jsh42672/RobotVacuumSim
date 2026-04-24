Shader "Hidden/FrozenPuddle"
{
    Properties
    {
        _FillColor ("Fill Color", Color) = (0.65, 0.82, 1.0, 0.42)
        _EdgeColor ("Edge Color", Color) = (0.8, 0.9, 1.0, 0.22)
        _Opacity ("Opacity", Range(0, 1)) = 0.42
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off
        Offset -1, -1

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            float4 _FillColor;
            float4 _EdgeColor;
            float _Opacity;

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 centered = input.uv * 2.0 - 1.0;
                float radial = saturate(length(centered));
                float edgeMask = smoothstep(1.0, 0.82, 1.0 - radial);
                float innerMask = smoothstep(1.0, 0.08, 1.0 - radial);

                half4 col = lerp(_EdgeColor, _FillColor, innerMask);
                col.a *= edgeMask * _Opacity;
                return col;
            }
            ENDHLSL
        }
    }
}
