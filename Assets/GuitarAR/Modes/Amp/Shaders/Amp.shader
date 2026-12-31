Shader "Guitar AR/Amp"
{
    // Solid parts of the amp, lit softly from above. Patterns: 0 plain, 1 leathery covering, 2 woven cloth.
    Properties
    {
        _Color ("Colour", Color) = (0.1, 0.1, 0.11, 1)
        _Pattern ("Pattern", Float) = 0
        _Glow ("Glow", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "Amp"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Pattern;
                float _Glow;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 metres : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // Patterns are measured on the object itself, so they don't swim when the amp is moved.
                float3 size = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
                o.metres = v.positionOS.xyz * size;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS), view = normalize(GetWorldSpaceViewDir(i.positionWS));
                float3 c = _Color.rgb;
                float2 p = i.metres.xy + i.metres.zz * float2(0.7, 0.3);
                // Each pattern fades out before it gets finer than a pixel, or it would shimmer.
                if (_Pattern > 1.5)
                {
                    float2 t = p * 260, w = fwidth(t);
                    float shown = saturate(1.3 - max(w.x, w.y) * 1.6);
                    c *= 1 + shown * 0.35 * sin(t.x * 6.283) * sin(t.y * 6.283);
                    c *= 0.94 + 0.12 * Noise(p * float2(400, 12)) * shown;
                }
                else if (_Pattern > 0.5)
                {
                    float2 t = p * 420, w = fwidth(t);
                    c *= 1 + saturate(1.3 - max(w.x, w.y)) * 0.5 * (Noise(t) - 0.5);
                }
                float3 light = normalize(float3(-0.3, 1, -0.45));
                float lit = 0.55 + 0.45 * saturate(dot(n, light)) + 0.12 * n.y;
                float shine = pow(saturate(dot(n, normalize(light + view))), 24) * (_Pattern > 1.5 ? 0 : 0.10);
                float edge = pow(1 - saturate(dot(n, view)), 4) * 0.05;
                return half4(lerp(c * lit * 1.15 + shine + edge, c, _Glow), 1);
            }
            ENDHLSL
        }
    }
}
