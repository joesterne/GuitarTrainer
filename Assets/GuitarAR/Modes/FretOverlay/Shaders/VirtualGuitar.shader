Shader "Guitar AR/Virtual Guitar"
{
    // Draws VirtualGuitar's single mesh, only in the editor. uv = (surface, gloss).
    // Surfaces: 0 plain, 1 spruce top, 2 rosewood, 3 mahogany, 4 metal, 5 wound string,
    // 6 lacquered burst, 7 maple.
    // Wood grain, rosette and contact shadows are worked out from the position on the guitar, in metres.
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "VirtualGuitar"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Strings;    // spread at nut, spread at bridge, scale length, number of gaps
            float4 _Board;      // half width at nut, half width at end, end, thickness
            float4 _Hole;       // x, z, radius, 1 for a wooden rosette instead of shell
            float4 _Bridge;     // z, half width, half length, height

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 surface : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 normalOS : TEXCOORD3;
                float3 color : TEXCOORD4;
                float2 surface : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionOS = v.positionOS.xyz;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.normalOS = v.normalOS;
                o.color = v.color.rgb;
                o.surface = v.surface;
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

            // Noise that fades to its average before it gets finer than a pixel.
            float Fine(float2 p)
            {
                float2 w = fwidth(p);
                return lerp(Noise(p), 0.5, saturate(max(w.x, w.y) * 1.6 - 0.4));
            }

            float Band(float d, float from, float to)
            {
                float w = max(fwidth(d), 1e-5);
                return saturate((d - from) / w + 0.5) * saturate((to - d) / w + 0.5);
            }

            float3 Spruce(float2 mm)
            {
                // Two halves of one board, opened like a book.
                float across = abs(mm.x);
                float rings = across * 0.62 + (Noise(float2(across * 0.03, mm.y * 0.006)) - 0.5) * 5;
                float w = fwidth(rings);
                float ring = pow(frac(rings), 3) * saturate(1.4 - w * 2);
                float silk = Noise(float2(across * 0.07, mm.y * 0.012 + across * 0.05));
                float fibre = Fine(float2(across * 4, mm.y * 0.08));
                float3 c = lerp(float3(0.74, 0.44, 0.17), float3(0.84, 0.55, 0.25), silk);
                c *= 1 - ring * 0.30;
                return c * (0.93 + 0.14 * fibre);
            }

            float3 DarkWood(float2 mm, float3 dark, float3 light)
            {
                float bend = Noise(float2(mm.x * 0.05, mm.y * 0.008)) * 5;
                float broad = Noise(float2(mm.x * 0.35 + bend, mm.y * 0.010));
                float fine = Fine(float2(mm.x * 1.7 + bend * 2, mm.y * 0.03));
                float pores = smoothstep(0.72, 0.9, Fine(float2(mm.x * 5, mm.y * 0.14)));
                return lerp(dark, light, saturate(broad * 0.65 + fine * 0.45)) * (1 - pores * 0.45);
            }

            float3 Rosette(float3 wood, float2 p)
            {
                float2 from = p - _Hole.xy;
                float r = length(from) / _Hole.z;
                // Purfling lines around a ring of shell.
                float3 black = float3(0.012, 0.010, 0.009), cream = float3(0.70, 0.58, 0.38);
                float angle = atan2(from.y, from.x);
                float chip = Noise(float2(angle * 14 + 60, r * 22)), tint = Noise(float2(angle * 9 + 20, r * 30 + 7));
                float3 shell = lerp(float3(0.10, 0.36, 0.38), float3(0.52, 0.62, 0.50), chip);
                shell = lerp(shell, float3(0.42, 0.22, 0.42), smoothstep(0.55, 0.85, tint) * 0.6);
                // Small wooden tiles, as on classical guitars.
                float tile = Hash(floor(float2(angle * 26, r * 40)));
                float3 mosaic = lerp(float3(0.10, 0.035, 0.018), tile > 0.72 ? float3(0.55, 0.36, 0.16) : float3(0.07, 0.13, 0.06), step(0.45, tile));
                shell = lerp(shell, mosaic, _Hole.w);
                wood = lerp(wood, black, Band(r, 1.07, 1.24));
                wood = lerp(wood, cream, Band(r, 1.085, 1.10));
                wood = lerp(wood, shell, Band(r, 1.115, 1.195));
                wood = lerp(wood, cream, Band(r, 1.21, 1.225));
                return wood;
            }

            float Under(float from, float soft) { return 1 - smoothstep(-soft, soft, from); }

            float BoxDistance(float2 p, float2 size)
            {
                float2 d = abs(p) - size;
                return length(max(d, 0)) + min(max(d.x, d.y), 0);
            }

            // Shadows of the strings, fretboard and bridge, as if lit from above the player.
            float Shadow(float3 p, bool onTop)
            {
                float along = saturate(p.z / _Strings.z);
                float spread = lerp(_Strings.x, _Strings.y, along);
                float height = lerp(0.0019, 0.0070, along) + (onTop ? _Board.w : 0);
                float x = p.x + height * 0.55;
                float place = clamp(round((x / spread + 0.5) * _Strings.w), 0, _Strings.w);
                float from = abs(x - (place / _Strings.w - 0.5) * spread);
                float soft = 0.0004 + height * 0.09;
                float light = 1 - Under(from, soft) * saturate(0.0010 / soft) * step(0, p.z) * step(p.z, _Strings.z) * 0.75;
                if (onTop)
                {
                    float2 q = float2(p.x + 0.0035, p.z);
                    float board = lerp(_Board.x, _Board.y, saturate(p.z / _Board.z));
                    light *= 1 - 0.55 * Under(BoxDistance(q - float2(0, _Board.z * 0.5), float2(board, _Board.z * 0.5)), 0.0045);
                    light *= 1 - 0.60 * Under(BoxDistance(q - float2(0, _Bridge.x), _Bridge.yz), 0.0050);
                }
                return light;
            }

            // A made-up room: dim floor, bright ceiling and one large soft window.
            float3 Room(float3 r, float3 window)
            {
                float3 c = lerp(float3(0.10, 0.09, 0.08), float3(0.62, 0.64, 0.68), smoothstep(-0.5, 0.9, r.y));
                return c + float3(1.5, 1.42, 1.3) * smoothstep(0.80, 0.97, dot(r, window));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                int surface = (int)round(i.surface.x);
                float gloss = i.surface.y;
                float3 p = i.positionOS, n = normalize(i.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
                bool facesOut = i.normalOS.y > 0.9;
                float2 mm = float2(p.x + (facesOut ? 0 : p.y), p.z) * 1000;
                float3 c = i.color;
                float light = 1, open = 0;

                if (surface == 1)
                {
                    c = Rosette(Spruce(mm) * i.color, p.xz);
                    light = Shadow(p, true);
                    // The hole: a thin wooden edge, then darkness that is a little lighter where light falls in.
                    float r = length(p.xz - _Hole.xy) / _Hole.z;
                    open = 1 - saturate((r - 1) / max(fwidth(r), 1e-5) + 0.5);
                    float edge = smoothstep(0.93, 0.99, r);
                    float inside = saturate((_Hole.x - p.x) / _Hole.z * 0.5 + 0.5);
                    float3 dark = lerp(float3(0.010, 0.006, 0.004), float3(0.060, 0.032, 0.016), inside * inside);
                    dark = lerp(dark, float3(0.26, 0.15, 0.07), edge * saturate(0.35 + 0.65 * inside));
                    c = lerp(c, dark, open);
                }
                else if (surface == 2)
                {
                    c = DarkWood(mm, float3(0.018, 0.008, 0.005), float3(0.085, 0.036, 0.020));
                    if (facesOut && p.z > 0 && p.z < _Board.z) light = Shadow(p, false);
                }
                else if (surface == 3) c = DarkWood(mm, float3(0.110, 0.034, 0.014), float3(0.270, 0.095, 0.040));
                else if (surface == 7) c = DarkWood(mm * float2(0.6, 1), float3(0.62, 0.36, 0.15), float3(0.76, 0.49, 0.24));
                else if (surface == 6)
                {
                    // Flamed maple under amber lacquer that darkens to red-brown at the edge.
                    float2 from = (p.xz - float2(0, _Bridge.x - 0.055 * _Strings.z / 0.628)) / (float2(0.170, 0.225) * _Strings.z / 0.628);
                    float edge = length(from);
                    float side = p.x < 0 ? 1 : -1;
                    float flame = Fine(float2(abs(mm.x) * 0.012 + side * 3, mm.y * 0.15 + abs(mm.x) * 0.035 + Noise(mm * 0.02) * 1.5));
                    float3 amber = lerp(float3(0.56, 0.20, 0.025), float3(0.86, 0.42, 0.075), smoothstep(0.2, 0.8, flame));
                    c = lerp(amber, float3(0.24, 0.028, 0.012), smoothstep(0.50, 0.95, edge));
                    if (facesOut) light = Shadow(p, true);
                    else c = float3(0.15, 0.022, 0.012);
                }
                else if (surface == 0 && facesOut && p.z > 0) light = lerp(1, Shadow(p, p.y < -0.003), 0.8);

                float3 window = normalize(float3(-0.35, 1.0, -0.25));
                float facing = saturate(dot(n, view));
                float3 bounced = reflect(-view, n);
                float fresnel = pow(1 - facing, 5);

                if (surface >= 4)
                {
                    if (surface == 5)
                    {
                        // Fine windings, until they are too small to see.
                        float turns = p.z * 2200, w = fwidth(turns);
                        c *= 1 - 0.45 * saturate(1.2 - w * 2) * (0.5 + 0.5 * cos(turns * 6.2832));
                    }
                    // Polished metal is mostly contrast: a dark horizon between bright ceiling and floor.
                    float3 around = Room(bounced, window) * 0.9 + 0.42;
                    around *= 1 - 0.6 * exp(-pow((dot(bounced, window) + 0.25) * 4, 2));
                    around += pow(saturate(dot(n, normalize(window + view))), 24) * 0.9;
                    float3 metal = c * around * lerp(0.7, 1, light);
                    return half4(metal, 1);
                }

                float sun = saturate(dot(n, window) * 0.6 + 0.4);
                float3 sky = lerp(float3(0.26, 0.23, 0.21), float3(0.52, 0.54, 0.58), n.y * 0.5 + 0.5);
                float3 lit = c * (sky * lerp(0.75, 1, light) + float3(0.92, 0.86, 0.78) * sun * sun * light);
                float shine = gloss * (1 - open) * (0.035 + 0.75 * fresnel);
                lit += gloss * (1 - open) * 0.10 * light * pow(saturate(dot(n, normalize(window + view))), 18);
                lit += Room(bounced, window) * shine * lerp(0.5, 1, light);
                return half4(lit, 1);
            }
            ENDHLSL
        }
    }
}
