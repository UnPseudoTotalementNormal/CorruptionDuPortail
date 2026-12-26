// The air under the day's lamp (LampAirFeature): what shows of its light on its way through the dust, cut by the cats' ears
// (URP's own shadow map of the lamp), and the motes adrift in it. Everything is set by DayLamp as globals (_LampAir…).
Shader "Hidden/CdP/Lamp Air"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        HLSLINCLUDE
            // Always read the shadow map of the additional lights, one hardware-filtered tap: the march blurs it anyway.
            #define _ADDITIONAL_LIGHTS 1
            #define _ADDITIONAL_LIGHT_SHADOWS 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _DayLamp;            // xyz the bulb, w its power
            float4 _LampAirDirection;   // xyz the way it shines, w how much it glows when faced (Henyey-Greenstein g)
            float4 _LampAirCone;        // x scale, y offset of the cone's edge (cosine), z metres (squared) where half is lost, w range
            float4 _LampAirColour;      // rgb what the dust sends back, w motes
            float _LampAirShadow;       // its index in URP's list of lights (-1: no shadow map)
            float4 _LampAirVolume;      // xyz centre of the lit volume, w radius (the march stays inside)
            float4 _LampAirDensity;     // x density, y strength of the lumps, z their scale, w their drift
            float4 _LampAirSteps;       // x steps
            TEXTURE3D(_LampAirNoise); SAMPLER(sampler_LampAirNoise);

            // What the lamp brings at p: falloff, cone and shadow.
            float LampAt(float3 p, out float3 toLamp)
            {
                float3 away = p - _DayLamp.xyz;
                float d2 = max(dot(away, away), 1e-3);
                toLamp = -away * rsqrt(d2);
                float cone = saturate(dot(-toLamp, _LampAirDirection.xyz) * _LampAirCone.x + _LampAirCone.y);
                float fade = _LampAirCone.z / (d2 + _LampAirCone.z) * saturate(1.0 - d2 / (_LampAirCone.w * _LampAirCone.w));
                float lit = cone * cone * fade;
                int index = (int)_LampAirShadow;
                return lit > 1e-4 && index >= 0 ? lit * AdditionalLightRealtimeShadow(index, p, toLamp) : lit;
            }

            float Phase(float cosine, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / pow(max(1e-3, 1.0 + g2 - 2.0 * g * cosine), 1.5);
            }
        ENDHLSL

        // 0: the march, at a fraction of the screen's size: x the light met on the way, y how far the picture is there.
        Pass
        {
            Name "Air"
            Blend One Zero

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            float2 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float depth = SampleSceneDepth(uv);
                float far = min(LinearEyeDepth(depth, _ZBufferParams), 60000.0); // a half float holds no more
                float3 behind = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 eye = GetCameraPositionWS();
                float3 ray = behind - eye;
                float reach = length(ray);
                ray /= max(reach, 1e-4);

                // Where the ray crosses the lit volume.
                float3 o = eye - _LampAirVolume.xyz;
                float b = dot(o, ray), h = b * b - dot(o, o) + _LampAirVolume.w * _LampAirVolume.w;
                if (h <= 0.0) return float2(0.0, far);
                h = sqrt(h);
                float from = max(0.0, -b - h), to = min(max(0.0, -b + h), reach);
                if (to <= from) return float2(0.0, far);

                int steps = max(4, (int)_LampAirSteps.x);
                float stride = (to - from) / steps;
                float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);
                float3 drift = float3(0.31, -0.17, 0.23) * (_Time.y * _LampAirDensity.w);
                float light = 0.0;
                [loop] for (int s = 0; s < steps; s++)
                {
                    float3 p = eye + ray * (from + (s + jitter) * stride);
                    float3 toLamp;
                    float lit = LampAt(p, toLamp);
                    if (lit <= 1e-4) continue;
                    float3 q = p * _LampAirDensity.z;
                    float n = SAMPLE_TEXTURE3D_LOD(_LampAirNoise, sampler_LampAirNoise, q + drift, 0).r * 0.65
                            + SAMPLE_TEXTURE3D_LOD(_LampAirNoise, sampler_LampAirNoise, q * 2.7 - drift * 1.6, 0).r * 0.35;
                    float density = _LampAirDensity.x * lerp(1.0, smoothstep(0.25, 0.75, n) * 2.0, _LampAirDensity.y);
                    light += lit * density * stride * Phase(dot(ray, toLamp), _LampAirDirection.w);
                }
                return float2(light, far);
            }
            ENDHLSL
        }

        // 1: laid over the picture at full size, following the outlines (depth-aware), so no halo crosses an ear.
        Pass
        {
            Name "Over"
            Blend One One

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            float4 _LampAirSize; // xy texel, zw size of the small picture

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float here = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float2 spot = uv * _LampAirSize.zw;
                float2 cell = floor(spot - 0.5);
                float sum = 0.0;
                float total = 0.0;
                // The 4 x 4 small texels around, read four at a time (a gather starts at the lower left and turns).
                [unroll] for (int y = 0; y < 2; y++)
                {
                    [unroll] for (int x = 0; x < 2; x++)
                    {
                        float2 corner = cell + 2.0 * float2(x, y);
                        float4 light = GATHER_RED_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, corner * _LampAirSize.xy);
                        float4 there = GATHER_GREEN_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, corner * _LampAirSize.xy);
                        float4 dx = corner.x - spot.x + float4(-0.5, 0.5, 0.5, -0.5);
                        float4 dy = corner.y - spot.y + float4(0.5, 0.5, -0.5, -0.5);
                        float4 w = exp(-0.55 * (dx * dx + dy * dy) - 0.4 * abs(there - here)) + 1e-5;
                        sum += dot(light, w);
                        total += dot(w, 1.0);
                    }
                }
                return half4(_LampAirColour.rgb * (sum / total), 0.0);
            }
            ENDHLSL
        }

        // 2: motes adrift, each lit by the lamp where it floats.
        Pass
        {
            Name "Dust"
            Blend One One

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DustVertex
            #pragma fragment DustFragment

            float4 _LampDustBox;    // xyz half size of the cloud, w how far a mote wanders
            float4 _LampDustCentre; // xyz centre, w seconds of drift
            float4 _LampDustLook;   // x size, y brightness, z fades in over this distance from the eye, w share of big soft ones

            struct Mote
            {
                float4 cs : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float3 light : TEXCOORD1;
                nointerpolation float2 soft : TEXCOORD2; // x a big soft one, y distance to the eye
            };

            float3 Rand3(float n)
            {
                return frac(sin(float3(n * 12.9898, n * 78.233 + 3.1, n * 37.719 + 7.7)) * 43758.5453);
            }

            Mote DustVertex(uint id : SV_VertexID)
            {
                Mote o = (Mote)0;
                uint mote = id / 6u, corner = id % 6u;
                float3 seed = Rand3(mote + 1.0), seed2 = Rand3(mote + 517.0);
                float t = _LampDustCentre.w;
                // Each turns on itself at its own pace (at speed 1, that of the voted loop V0: one turn in 4 seconds) and falls slowly.
                float3 pace = 1.55 * (0.65 + 0.35 * seed2);
                float3 wander = float3(sin(t * pace.x + seed2.y * 6.28), sin(t * pace.y + seed2.z * 6.28) * 0.7, cos(t * pace.z + seed2.x * 6.28))
                              + 0.3 * float3(cos(2.0 * t * pace.z + seed.z * 6.28), sin(2.0 * t * pace.x + seed.x * 6.28), sin(2.0 * t * pace.y + seed.y * 6.28));
                float3 place = seed;
                place.y = frac(place.y - t * 0.006 * pace.y);
                float3 p = _LampDustCentre.xyz + (place * 2.0 - 1.0) * _LampDustBox.xyz + wander * _LampDustBox.w * (0.4 + seed2.x);

                float away = length(p - GetCameraPositionWS());
                float3 toLamp;
                bool big = seed2.y < _LampDustLook.w;
                float sparkle = 0.6 + 0.4 * sin(t * (0.5 + seed.x) + seed.y * 6.28);
                float edge = saturate(4.0 * min(place.y, 1.0 - place.y)); // no mote pops where the fall wraps round
                float3 light = _LampAirColour.rgb * (LampAt(p, toLamp) * _LampDustLook.y * sparkle * edge * saturate((away - 2.0) / _LampDustLook.z) * (big ? 0.12 : 1.0));
                light *= min(1.0, 1.4 / max(1e-4, max(light.r, max(light.g, light.b)))); // a speck, never a lamp
                if (dot(light, 1.0) < 2e-3)
                {
                    o.cs = float4(2.0, 2.0, 2.0, 1.0);
                    return o;
                }
                float size = _LampDustLook.x * (big ? 2.6 : 0.55 + seed2.z * 0.9);
                size = max(size, away * 0.0011); // at least a pixel: far motes dim instead of flickering
                float2 quad = float2(corner == 1u || corner == 2u || corner == 4u ? 1.0 : -1.0, corner == 2u || corner == 4u || corner == 5u ? 1.0 : -1.0);
                o.cs = TransformWorldToHClip(p + (UNITY_MATRIX_V[0].xyz * quad.x + UNITY_MATRIX_V[1].xyz * quad.y) * size);
                o.uv = quad;
                o.light = light;
                o.soft = float2(big ? 1.0 : 0.0, away);
                return o;
            }

            half4 DustFragment(Mote i) : SV_Target
            {
                float r = length(i.uv);
                float disc = i.soft.x > 0.5 ? smoothstep(1.0, 0.7, r) : pow(saturate(1.0 - r), 2.4);
                float2 uv = i.cs.xy / _ScaledScreenParams.xy;
                float3 behind = ComputeWorldSpacePosition(uv, SampleSceneDepth(uv), UNITY_MATRIX_I_VP);
                float room = saturate((length(behind - GetCameraPositionWS()) - i.soft.y) * 2.0);
                return half4(i.light * disc * room, 0.0);
            }
            ENDHLSL
        }
    }
}
