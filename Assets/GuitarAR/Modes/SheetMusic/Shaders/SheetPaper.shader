Shader "Guitar AR/Sheet Paper"
{
    // The solid parts of the box, softly shaded by the direction they face. Opaque, so the room doesn't
    // shine through the music.
    Properties
    {
        _Color ("Colour", Color) = (0.9, 0.88, 0.82, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "SheetPaper"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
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
                half shade : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                float3 n = normalize(v.normalOS);
                o.shade = n.z < -0.5 ? 1 : 0.72 + 0.2 * n.y;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                return half4(_Color.rgb * i.shade, 1);
            }
            ENDHLSL
        }
    }
}
