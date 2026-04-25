Shader "Hidden/FrozenPuddle"
{
    Properties
    {
        _FillColor ("Fill Color", Color) = (0.65, 0.82, 1.0, 0.42)
        _EdgeColor ("Edge Color", Color) = (0.78, 0.9, 1.0, 0.24)
        _Opacity ("Opacity", Range(0, 1)) = 0.42
        _ShapeParams ("Shape Params", Vector) = (1, 1, 0.14, 0.32)
        _NoiseParams ("Noise Params", Vector) = (0.1, 0.3, 0.3, 2.4)
        _DetailParams ("Detail Params", Vector) = (0, 6, 0.2, 11)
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
            float4 _ShapeParams;
            float4 _NoiseParams;
            float4 _DetailParams;

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 345.45));
                p += dot(p, p + 34.345);
                return frac(p.x * p.y);
            }

            float noise2d(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);

                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));

                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbm(float2 p)
            {
                float total = 0;
                float amplitude = 0.5;
                for (int i = 0; i < 4; i++) {
                    total += noise2d(p) * amplitude;
                    p = p * 2.03 + float2(17.13, 9.27);
                    amplitude *= 0.5;
                }
                return total;
            }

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

                float rotation = _DetailParams.x;
                float s = sin(rotation);
                float c = cos(rotation);
                centered = float2(
                    centered.x * c - centered.y * s,
                    centered.x * s + centered.y * c
                );

                centered.x /= max(_ShapeParams.x, 0.001);
                centered.y /= max(_ShapeParams.y, 0.001);

                float radial = length(centered);
                float theta = atan2(centered.y, centered.x);
                float2 dir = float2(cos(theta), sin(theta));

                float coarse = fbm(dir * _NoiseParams.w + _NoiseParams.xy * 3.7) * 2.0 - 1.0;
                float medium = fbm(dir * (_NoiseParams.w * 1.9) + _NoiseParams.xy * 7.4 + 4.7) * 2.0 - 1.0;
                float jagged = fbm(dir * _DetailParams.y + _NoiseParams.xy * 11.3 + 12.1) * 2.0 - 1.0;
                jagged = sign(jagged) * pow(abs(jagged), 0.6);
                float spikes = sin(theta * _DetailParams.w + _NoiseParams.x * 6.28318) * 0.5 + 0.5;
                spikes = pow(spikes, 5.0) - 0.08;

                float irregularity = _NoiseParams.z;
                float boundary =
                    1.0 +
                    coarse * irregularity * 0.22 +
                    medium * irregularity * 0.14 +
                    jagged * irregularity * _DetailParams.z +
                    spikes * irregularity * 0.08;

                float signedDistance = boundary - radial;
                float edgeWidth = max(_ShapeParams.z, 0.001);
                float fillFeather = max(_ShapeParams.w, 0.001);

                float fillMask = smoothstep(-edgeWidth * 0.6, fillFeather, signedDistance);
                float edgeMask = smoothstep(-edgeWidth, edgeWidth * 0.45, signedDistance);
                float edgeBand = saturate(1.0 - smoothstep(0.0, edgeWidth * 1.25, signedDistance));

                half4 col = lerp(_EdgeColor, _FillColor, fillMask);
                col.rgb = lerp(col.rgb, _EdgeColor.rgb, edgeBand * 0.45);
                col.a *= edgeMask * _Opacity;
                return col;
            }
            ENDHLSL
        }
    }
}
