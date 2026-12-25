// Sparks and scraps of the burnt letter: small quads built by LetterAshes. A scrap has a torn outline, an edge that still glows
// then goes out; a spark is a hot dot. uv: the quad; plan.x: heat (1 = just torn off), y: opacity, z: seed, w: 1 spark, 0 scrap.
Shader "Corruption/Letter Ash"
{
    Properties
    {
        [HDR] _Hot("Hot", Color) = (3.4, 1.25, 0.24, 1)
        [HDR] _Cool("Cooling", Color) = (1.6, 0.28, 0.03, 1)
        _Ash("Burnt paper", Color) = (0.035, 0.030, 0.028, 1)
        _FireLight("The fire's light on the scraps", Color) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+21" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Ash"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex AshVertex
            #pragma fragment AshFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "LetterBurn.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Hot, _Cool, _Ash, _FireLight;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 plan : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 plan : TEXCOORD1; };

            Varyings AshVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(input.positionOS.xyz); // built in the world
                output.uv = input.uv;
                output.plan = input.plan;
                return output;
            }

            half4 AshFragment(Varyings input) : SV_Target
            {
                float2 q = input.uv * 2.0 - 1.0;
                float heat = input.plan.x, seen = input.plan.y, seed = input.plan.z * 91.7;
                half3 ember = lerp(_Cool.rgb, _Hot.rgb, smoothstep(0.35, 0.95, heat));
                if (input.plan.w > 0.5)
                {
                    float r = length(q);
                    float dot_ = smoothstep(1.0, 0.0, r);
                    dot_ = dot_ * dot_ * 0.35 + smoothstep(0.55, 0.25, r);
                    return half4(ember * dot_ * heat * seen, 0);
                }
                float edge = length(q) + (LbNoise(q * 1.6 + seed) - 0.5) * 1.3 + (LbNoise(q * 4.3 + seed) - 0.5) * 0.28;
                float inside = 0.72 - edge;
                float a = saturate(inside / max(fwidth(inside), 1e-3));
                float glow = smoothstep(0.20, 0.0, inside) * smoothstep(0.30, 0.60, LbNoise(q * 2.6 - seed)) * heat;
                half3 colour = _Ash.rgb * (0.10 + _FireLight.rgb) + ember * glow * 0.8;
                return half4(colour * a * seen, a * seen);
            }
            ENDHLSL
        }
    }
}
