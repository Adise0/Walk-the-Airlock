// The sky of the raid: stars, the Milky Way, a planet and the sun. Everything is worked out in the
// shader, so it is sharp at any resolution and there is no large image in the project. Every look
// setting is on the material M_Space. The sun and the lit side of the planet follow the scene's
// Directional Light.
Shader "Walk the Airlock/Space"
{
    Properties
    {
        [Header(Stars)]
        _StarBrightness ("Brightness", Range(0, 10)) = 2
        _StarDensity ("Density", Range(0, 1)) = 0.35
        _StarSize ("Size", Range(0.0003, 0.003)) = 0.0008

        [Header(Milky Way)]
        _BandAxis ("Axis it runs around", Vector) = (0.5, 0.75, -0.3, 0)
        _BandWidth ("Width", Range(0.05, 1)) = 0.3
        [HDR] _BandColor ("Color", Color) = (0.06, 0.075, 0.11, 1)
        [HDR] _BandCoreColor ("Core color", Color) = (0.13, 0.09, 0.07, 1)
        [HDR] _SpaceColor ("Empty space", Color) = (0.0015, 0.002, 0.0035, 1)

        [Header(Sun)]
        [HDR] _SunColor ("Color", Color) = (1, 0.93, 0.82, 1)
        _SunSize ("Size", Range(0.001, 0.05)) = 0.012
        _SunBrightness ("Brightness", Range(0, 200)) = 60
        _SunGlow ("Glow", Range(0, 2)) = 0.5

        [Header(Planet)]
        _PlanetDirection ("Direction", Vector) = (0.5, -0.2, 0.85, 0)
        _PlanetSize ("Size", Range(0, 0.9)) = 0.34
        _PlanetColorA ("Color A", Color) = (0.62, 0.42, 0.28, 1)
        _PlanetColorB ("Color B", Color) = (0.28, 0.17, 0.14, 1)
        _PlanetBrightness ("Brightness", Range(0, 4)) = 1
        [HDR] _AirColor ("Air color", Color) = (0.25, 0.55, 0.8, 1)
        _AirWidth ("Air width", Range(0.001, 0.2)) = 0.03
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BandAxis;
                float4 _PlanetDirection;
                half4 _BandColor;
                half4 _BandCoreColor;
                half4 _SpaceColor;
                half4 _SunColor;
                half4 _PlanetColorA;
                half4 _PlanetColorB;
                half4 _AirColor;
                float _StarBrightness;
                float _StarDensity;
                float _StarSize;
                float _BandWidth;
                float _SunSize;
                float _SunBrightness;
                float _SunGlow;
                float _PlanetSize;
                float _PlanetBrightness;
                float _AirWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = TransformObjectToHClip(input.position.xyz);
                output.direction = input.position.xyz;
                return output;
            }

            // Three random numbers from 0 to 1 for a cell.
            float3 Random(int3 cell)
            {
                uint3 v = uint3(cell) * 1664525u + 1013904223u;
                v.x += v.y * v.z;
                v.y += v.z * v.x;
                v.z += v.x * v.y;
                v ^= v >> 16u;
                v.x += v.y * v.z;
                v.y += v.z * v.x;
                v.z += v.x * v.y;
                return float3(v >> 8u) * (1.0 / 16777216.0);
            }

            // Smooth noise from 0 to 1.
            float Noise(float3 p)
            {
                int3 cell = int3(floor(p));
                float3 f = p - floor(p);
                f = f * f * (3.0 - 2.0 * f);
                float4 near = float4(Random(cell).x, Random(cell + int3(1, 0, 0)).x, Random(cell + int3(0, 1, 0)).x, Random(cell + int3(1, 1, 0)).x);
                float4 far = float4(Random(cell + int3(0, 0, 1)).x, Random(cell + int3(1, 0, 1)).x, Random(cell + int3(0, 1, 1)).x, Random(cell + int3(1, 1, 1)).x);
                float4 z = lerp(near, far, f.z);
                float2 y = lerp(z.xy, z.zw, f.y);
                return lerp(y.x, y.y, f.x);
            }

            // Several sizes of noise on top of each other.
            float Clouds(float3 p, int octaves)
            {
                float sum = 0.0;
                float weight = 0.5;
                float total = 0.0;
                for (int i = 0; i < octaves; i++)
                {
                    sum += Noise(p) * weight;
                    total += weight;
                    weight *= 0.5;
                    p = p.yzx * 2.03 + 17.3;
                }
                return sum / total;
            }

            // At most one star per cell of a grid on the six sides of a cube. A star never gets
            // smaller than a pixel; it gets dimmer instead, so it doesn't flicker when looking round.
            float3 Stars(float3 direction, float pixel, int cells, float share, float size, int seed)
            {
                float3 a = abs(direction);
                int axis = a.x > a.y && a.x > a.z ? 0 : a.y > a.z ? 1 : 2;
                float along = axis == 0 ? direction.x : axis == 1 ? direction.y : direction.z;
                float2 side = (axis == 0 ? direction.yz : axis == 1 ? direction.zx : direction.xy) / abs(along);
                int face = axis * 2 + (along > 0.0 ? 1 : 0);
                float2 grid = (side * 0.5 + 0.5) * cells;
                int2 cell = int2(floor(grid));
                float3 pick = Random(int3(cell, face + seed * 8));
                if (pick.z > share)
                    return 0.0;
                float3 look = Random(int3(cell.yx, face + seed * 8 + 500));
                float2 spot = ((cell + 0.2 + 0.6 * pick.xy) / cells - 0.5) * 2.0;
                float3 star = axis == 0 ? float3(sign(along), spot) : axis == 1 ? float3(spot.y, sign(along), spot.x) : float3(spot, sign(along));
                float distance = length(direction - normalize(star));
                float own = size * (0.6 + 0.8 * look.x);
                float drawn = max(own, pixel * 0.75);
                float shape = exp(-distance * distance / (drawn * drawn)) * (own * own) / (drawn * drawn);
                float3 tint = lerp(float3(1.0, 0.72, 0.5), float3(0.62, 0.78, 1.0), look.y);
                tint = lerp(tint, 1.0, 0.45);
                return tint * shape * (0.12 + 3.0 * pow(look.z, 7.0));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float pixel = max(length(ddx(direction)), length(ddy(direction)));
                float3 sun = normalize(_MainLightPosition.xyz + float3(0.0, 1e-5, 0.0));

                float height = dot(direction, normalize(_BandAxis.xyz)) / _BandWidth;
                float clouds = Clouds(direction * 3.1 + 5.0, 5);
                float band = exp(-height * height * 1.6) * smoothstep(0.2, 0.8, clouds);
                float dust = exp(-height * height * 14.0) * smoothstep(0.42, 0.66, Clouds(direction * 5.3 + 31.0, 5));
                float core = exp(-height * height * 5.0) * clouds * clouds;
                float3 color = _SpaceColor.rgb * (0.5 + clouds);
                color += (_BandColor.rgb * band + _BandCoreColor.rgb * core) * (1.0 - 0.85 * dust);

                float share = _StarDensity * (0.55 + 1.6 * band) * (1.0 - 0.6 * dust);
                float3 stars = Stars(direction, pixel, 12, share * 0.6, _StarSize * 2.2, 1) * 2.0;
                stars += Stars(direction, pixel, 34, share, _StarSize * 1.3, 2);
                stars += Stars(direction, pixel, 80, share, _StarSize, 3) * 0.7;
                stars += Stars(direction, pixel, 130, share * (0.4 + band), _StarSize * 0.8, 4) * 0.5;
                color += stars * _StarBrightness;

                float toSun = acos(clamp(dot(direction, sun), -1.0, 1.0));
                float disc = 1.0 - smoothstep(_SunSize - pixel, _SunSize + pixel, toSun);
                float glow = exp(-toSun * 28.0) * 1.2 + exp(-toSun * 5.0) * 0.06;
                color += _SunColor.rgb * (disc * _SunBrightness + glow * _SunGlow);

                float3 middle = normalize(_PlanetDirection.xyz);
                float facing = dot(direction, middle);
                float away = facing > 0.0 ? length(direction / max(facing, 1e-4) - middle) : 10.0;
                float size = max(_PlanetSize, 1e-4);
                float inPlanet = (1.0 - smoothstep(size - pixel, size + pixel, away)) * step(0.001, _PlanetSize);
                float3 outward = normalize(direction / max(facing, 1e-4) - middle + 1e-6);
                if (away < size + pixel)
                {
                    float edge = saturate(away / size);
                    float3 normal = normalize(outward * edge - middle * sqrt(1.0 - edge * edge + 1e-4));
                    float3 surface = normalize(normal + float3(0.0, normal.x * 0.35, 0.0));
                    float swirl = Clouds(surface * float3(3.0, 9.0, 3.0) + 3.0, 5);
                    float stripes = 0.5 + 0.5 * sin(surface.y * 17.0 + swirl * 5.0);
                    float detail = Clouds(surface * float3(7.0, 34.0, 7.0) + swirl * 2.0, 4);
                    float3 ground = lerp(_PlanetColorB.rgb, _PlanetColorA.rgb, saturate(stripes * 0.65 + detail * 0.6 - 0.1));
                    float lit = smoothstep(-0.08, 0.9, dot(normal, sun));
                    float rim = pow(edge, 7.0);
                    float3 planet = ground * lit + _AirColor.rgb * rim * smoothstep(-0.2, 0.6, dot(normal, sun)) * 0.4;
                    color = lerp(color, planet * _PlanetBrightness + _SpaceColor.rgb, inPlanet);
                }
                float above = max(away - size, 0.0) / _AirWidth;
                float airLit = smoothstep(-0.25, 0.6, dot(outward, sun));
                color += _AirColor.rgb * exp(-above * 3.0) * airLit * (1.0 - inPlanet) * step(0.001, _PlanetSize) * 0.6 * _PlanetBrightness;

                return half4(min(color, 500.0), 1.0);
            }
            ENDHLSL
        }
    }
}
