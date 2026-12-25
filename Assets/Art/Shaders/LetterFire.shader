// The burning letter's flames, drawn from the fluid (LetterFire.compute) on a sheet facing the eye: fuel left in r, smoke in b.
// Same colours as the vote candle's flame. Light adds up, only the thin smoke hides what is behind.
Shader "Corruption/Letter Fire"
{
    Properties
    {
        [NoScaleOffset] _Fire("Fire", 2D) = "black" {}
        [HDR] _Core("Core", Color) = (3.3, 1.75, 0.42, 1)
        [HDR] _Body("Body", Color) = (1.75, 0.42, 0.028, 1)
        [HDR] _Tip("Tip", Color) = (0.75, 0.095, 0.006, 1)
        [HDR] _Root("Root, at the paper", Color) = (1.7, 0.60, 0.09, 1)
        _Smoke("Smoke", Range(0, 1)) = 0.25
        _Strength("Strength", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Fire"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex FireVertex
            #pragma fragment FireFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Core, _Body, _Tip, _Root;
                half _Smoke, _Strength;
            CBUFFER_END
            TEXTURE2D(_Fire); SAMPLER(sampler_Fire);

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings FireVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 FireFragment(Varyings input) : SV_Target
            {
                float4 fire = SAMPLE_TEXTURE2D(_Fire, sampler_Fire, input.uv);
                float fuel = fire.r;
                float lit = smoothstep(0.03, 0.26, fuel) * lerp(1.0, 0.85, smoothstep(0.93, 1.0, fuel));
                half3 colour = lerp(_Tip.rgb, _Body.rgb, smoothstep(0.08, 0.46, fuel));
                colour = lerp(colour, _Core.rgb, smoothstep(0.60, 0.90, fuel));
                colour = lerp(colour, _Root.rgb, smoothstep(0.93, 1.0, fuel));
                half smoke = saturate(fire.b * _Smoke) * (1.0 - lit);
                half3 veil = half3(0.055, 0.046, 0.040) * smoke;
                return half4((colour * lit * _Strength + veil), smoke * 0.6);
            }
            ENDHLSL
        }
    }
}
