Shader "Guitar AR/Giant Hand"
{
    Properties
    {
        _ThumbColor ("Thumb", Color) = (0.96, 0.77, 0.36, 1)
        _IndexColor ("Index", Color) = (0.98, 0.47, 0.38, 1)
        _MiddleColor ("Middle", Color) = (0.42, 0.80, 0.52, 1)
        _RingColor ("Ring", Color) = (0.36, 0.66, 0.98, 1)
        _LittleColor ("Little", Color) = (0.76, 0.54, 0.97, 1)
        _PalmColor ("Palm", Color) = (0.88, 0.88, 0.92, 1)
        _UnsureColor ("Finger the headset is unsure of", Color) = (0.42, 0.44, 0.50, 1)
        _RimColor ("Rim", Color) = (1, 1, 1, 1)
        [HideInInspector] _Visibility ("Visibility", Float) = 1
        [HideInInspector] _ThumbConfidence ("Thumb Confidence", Float) = 1
        [HideInInspector] _FingerConfidence ("Finger Confidence", Vector) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "GiantHand"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ThumbColor, _IndexColor, _MiddleColor, _RingColor, _LittleColor, _PalmColor;
                half4 _UnsureColor, _RimColor;
                half4 _FingerConfidence;
                half _ThumbConfidence;
                half _Visibility;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                nointerpolation half4 color : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            half4 PartColor(half part)
            {
                half4 c = _PalmColor;
                half sure = 1;
                if (part < 0.5) { c = _ThumbColor; sure = _ThumbConfidence; }
                else if (part < 1.5) { c = _IndexColor; sure = _FingerConfidence.x; }
                else if (part < 2.5) { c = _MiddleColor; sure = _FingerConfidence.y; }
                else if (part < 3.5) { c = _RingColor; sure = _FingerConfidence.z; }
                else if (part < 4.5) { c = _LittleColor; sure = _FingerConfidence.w; }
                return lerp(_UnsureColor, c, sure);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = PartColor(v.uv.x);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Fades with a screen-door pattern, because see-through layers show the far side of the hand.
                static const half dither[16] =
                {
                    0.03, 0.53, 0.16, 0.66, 0.78, 0.28, 0.91, 0.41,
                    0.22, 0.72, 0.09, 0.59, 0.97, 0.47, 0.84, 0.34
                };
                uint2 pixel = (uint2)i.positionCS.xy % 4;
                clip(_Visibility - dither[pixel.y * 4 + pixel.x]);

                // Fixed light, so the hands look the same in every room.
                half3 n = normalize(i.normalWS);
                half3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 light = normalize(half3(0.3, 1.0, 0.0) + view * 0.6);
                half diffuse = saturate(dot(n, light) * 0.5 + 0.5);
                half rim = pow(1 - saturate(dot(n, view)), 4);
                half3 color = i.color.rgb * (0.25 + 0.85 * diffuse * diffuse) + _RimColor.rgb * rim * 0.25;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
