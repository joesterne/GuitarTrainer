Shader "Guitar AR/Sheet Ink"
{
    // Flat shapes on the page. uv = how far a corner is from the middle of its line, in object units, or 0.
    // Lines that would be thinner than a pixel are drawn a pixel wide but fainter, so staff lines don't
    // flicker or vanish when the page is far away.
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-20" }
        Pass
        {
            Name "SheetInk"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 edge : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                if (dot(v.edge, v.edge) > 0)
                {
                    float4 middle = TransformObjectToHClip(v.positionOS.xyz - float3(v.edge, 0));
                    float2 pixels = (o.positionCS.xy / o.positionCS.w - middle.xy / middle.w) * _ScreenParams.xy * 0.5;
                    float grow = max(1, 0.55 / max(length(pixels), 1e-4));
                    o.positionCS = TransformObjectToHClip(v.positionOS.xyz + float3(v.edge * (grow - 1), 0));
                    o.color.a /= grow;
                }
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                return i.color;
            }
            ENDHLSL
        }
    }
}
