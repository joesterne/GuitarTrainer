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
                // Tested as if a little nearer, so that a drawn fretboard, fret or string doesn't cut through.
                float4 nearer = TransformWViewToHClip(view + float3(0, 0, 0.012));
                o.positionCS.z = nearer.z / nearer.w * o.positionCS.w;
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
                    // A bead lit from above, a dark rim that sets it off from pale and dark wood alike, then a glow.
                    float core = 1 - smoothstep(0.46 - soft, 0.46 + soft, d);
                    float rim = 1 - smoothstep(0.54 - soft, 0.54 + soft, d);
                    float glow = saturate((1 - d) * 2);
                    float3 bead = c.rgb * (1.02 - 0.45 * smoothstep(0.1, 0.5, length(p - float2(0, 0.12))));
                    bead = lerp(bead, 1, (1 - smoothstep(0.04, 0.17, length((p - float2(-0.08, 0.2)) * float2(1, 1.4)))) * 0.75);
                    c.rgb = lerp(lerp(c.rgb, c.rgb * 0.10, rim), bead, core);
                    c.a *= max(rim, glow * glow * 0.75);
                }
                else if (shape < 2.5)
                {
                    float from = abs(d - 0.6);
                    c.rgb *= 1 - 0.9 * smoothstep(0.11, 0.11 + soft, from);
                    c.a *= 1 - smoothstep(0.2, 0.2 + soft, from);
                }
                else
                {
                    float arm = min(abs(p.x - p.y), abs(p.x + p.y)) * 0.707;
                    float inside = max(arm - 0.1, d - 0.72);
                    c.rgb *= 1 - 0.9 * smoothstep(0, soft, inside);
                    c.a *= 1 - smoothstep(0.09, 0.09 + soft, inside);
                }
                return c;
            }
            ENDHLSL
        }
    }
}
