Shader "Guitar AR/Fret Mark"
{
    // One mesh holds everything drawn on the neck. uv = corner from -1 to 1, uv2 = (radius in metres, shape).
    // Shapes: 0 plain surface, 1 glowing dot, 2 ring, 3 cross. Shapes with a radius turn to face each eye.
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "FretMark"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 corner : TEXCOORD0;
                float2 mark : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float3 cornerAndShape : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 view = TransformWorldToView(TransformObjectToWorld(v.positionOS.xyz));
                view.xy += v.corner * v.mark.x;
                o.positionCS = TransformWViewToHClip(view);
                o.color = v.color;
                o.cornerAndShape = float3(v.corner, v.mark.y);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 c = i.color;
                float shape = i.cornerAndShape.z;
                if (shape < 0.5) return c;

                float2 p = i.cornerAndShape.xy;
                float d = length(p);
                float soft = fwidth(d) + 0.02;
                if (shape < 1.5)
                {
                    // Solid middle with a pale heart, then a glow that fades out.
                    float core = 1 - smoothstep(0.5 - soft, 0.5 + soft, d);
                    float glow = saturate(1 - d);
                    c.rgb = lerp(c.rgb, 1, (1 - smoothstep(0, 0.35, d)) * 0.55);
                    c.a *= max(core, glow * glow * 1.6);
                }
                else if (shape < 2.5)
                {
                    c.a *= 1 - smoothstep(0.12, 0.12 + soft, abs(d - 0.6));
                }
                else
                {
                    float arm = min(abs(p.x - p.y), abs(p.x + p.y)) * 0.707;
                    c.a *= (1 - smoothstep(0.1, 0.1 + soft, arm)) * step(d, 0.75);
                }
                return c;
            }
            ENDHLSL
        }
    }
}
