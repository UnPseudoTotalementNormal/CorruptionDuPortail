// The Robot's totem (asset tracker: « MissingNo-like, texture glitch »; maquettes objets-animes v1, J1): the artist's
// texture, whole most of the time, that breaks for a third of a second now and then. Blocks of texture jump elsewhere, slices
// slip sideways, a few blocks show the pattern of a missing texture. TotemGlitch drives the four numbers.
Shader "Corruption/Totem Glitch"
{
    Properties
    {
        [MainTexture] _BaseMap("Colour", 2D) = "white" {}
        [NoScaleOffset] _EmissionMap("Emission", 2D) = "black" {}
        [HDR] _EmissionColor("Emission strength", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0, 1)) = 0.4
        _Slip("Slices slipping sideways", Range(0, 1)) = 0
        _Jump("Share of the blocks reading another part of the texture", Range(0, 1)) = 0
        _Missing("Share of the blocks showing a missing texture", Range(0, 1)) = 0
        _Seed("Which blocks", Float) = 0
        _Light("Glow multiplier", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _EmissionColor;
            half _Smoothness;
            float _Slip, _Jump, _Missing, _Seed, _Light;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; float3 local : TEXCOORD3; };

        float Rand(float n) { return frac(sin(n * 91.7 + 3.1) * 4758.5453); }
        float Rand2(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7)) + _Seed * 17.3) * 43758.5453); }

        Varyings Vertex(Attributes input)
        {
            Varyings output;
            float3 p = input.positionOS.xyz;
            output.local = p;
            float slice = floor(p.y * 1.1), h = Rand(slice + _Seed * 7.0);
            p.x += h > 0.45 ? (Rand(slice * 3.0 + _Seed) - 0.5) * 5.5 * _Slip : 0.0;
            p.z += h > 0.70 ? (Rand(slice * 5.0 + _Seed) - 0.5) * 4.0 * _Slip : 0.0;
            output.positionWS = TransformObjectToWorld(p);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            return output;
        }

        void Cut(Varyings input) { }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "ActLit.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap);

            half4 Fragment(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float2 uv = input.uv, dx = ddx(uv), dy = ddy(uv);
                float2 block = floor(input.local.xy * 1.25 + input.local.z * 0.6);
                bool jumps = Rand2(block) < _Jump;
                if (jumps) uv = frac(uv + float2(Rand2(block + 3.1), Rand2(block + 7.7)));
                half3 colour = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv, dx, dy).rgb;
                if (jumps)
                {
                    colour.r = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv + 0.03 * _Slip, dx, dy).r;
                    colour.b = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv - 0.03 * _Slip, dx, dy).b;
                }
                half3 glow = SAMPLE_TEXTURE2D_GRAD(_EmissionMap, sampler_BaseMap, uv, dx, dy).rgb * _EmissionColor.rgb * _Light;

                float hole = Rand2(block + 21.0);
                if (hole < _Missing)
                {
                    float2 cell = floor(input.local.xy * 5.0 + input.local.z * 5.0);
                    float check = fmod(abs(cell.x + cell.y), 2.0);
                    half3 pattern = hole < _Missing * 0.4 ? lerp(half3(0.02, 0.02, 0.02), half3(0.95, 0.0, 0.75), check)
                        : hole < _Missing * 0.7 ? lerp(half3(0.55, 0.42, 0.85), half3(0.95, 0.93, 1.0), step(0.5, Rand2(cell)))
                        : lerp(half3(0.02, 0.02, 0.02), half3(1.0, 0.42, 0.02), step(0.55, Rand2(cell + 2.0)));
                    colour = pattern * 0.5;
                    glow = pattern * 0.75;
                }
                half3 normalWS = normalize(input.normalWS) * (front ? 1.0h : -1.0h);
                return ActLit(input.positionCS, input.positionWS, normalWS, colour, _Smoothness, glow, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            Varyings ShadowVertex(Attributes input)
            {
                Varyings output = Vertex(input);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 towards = normalize(_LightPosition - output.positionWS);
            #else
                float3 towards = _LightDirection;
            #endif
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, towards)));
                return output;
            }
            half4 ShadowFragment(Varyings input) : SV_Target { Cut(input); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment DepthFragment
            half DepthFragment(Varyings input) : SV_Target { Cut(input); return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment NormalsFragment
            half4 NormalsFragment(Varyings input) : SV_Target { Cut(input); return half4(normalize(input.normalWS), 0); }
            ENDHLSL
        }
    }
}
