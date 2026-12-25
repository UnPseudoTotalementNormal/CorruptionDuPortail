// What a corrupting power does to a card (CardRot): black veins that spread from its middle with embers inside, a hole that
// opens for the creature or the ghost, a red heat. A sheet laid just over the card's face, premultiplied: it darkens and glows.
// uv: the card, 0 to 1. _Ratio: its height over its width.
Shader "Corruption/Card Rot"
{
    Properties
    {
        _Ratio("Height over width", Float) = 1.397
        _Corner("Corner radius (share of the width)", Float) = 0.045
        _Veins("Veins, how far they reach", Range(0, 1.2)) = 0
        _Fade("What is left of them", Range(0, 1)) = 1
        _Hole("Hole radius (share of the width)", Range(0, 0.6)) = 0
        _Heat("Red heat", Range(0, 1)) = 0
        _Clock("Seconds", Float) = 0
        _Glow("Glow boost", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+2" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Rot"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ActNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Ratio, _Corner, _Veins, _Fade, _Hole, _Heat, _Clock, _Glow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 p = (input.uv - 0.5) * float2(1.0, _Ratio);
                float2 q = abs(p) - (float2(0.5, 0.5 * _Ratio) - _Corner);
                float edge = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - _Corner;
                float card = saturate(0.5 - edge / max(fwidth(edge), 1e-5));

                float d = length(p), n = ActFbm(p * 7.0 + 3.0);
                float r = 1.0 - abs(2.0 * ActFbm(p * 4.6 + float2(n * 1.5, n)) - 1.0);
                float r2 = 1.0 - abs(2.0 * ActFbm(p * 10.0 + float2(n, 5.0)) - 1.0);
                r = pow(saturate(r), 26.0) + 0.35 * pow(saturate(r2), 20.0);
                float reach = smoothstep(_Veins * 1.15 + 0.02, _Veins * 1.15 - 0.22, d + 0.22 * (n - 0.5)) * step(0.001, _Veins);

                // dark flesh, then what glows in it
                float dark = reach * 0.80 * _Fade;
                float3 colour = lerp(float3(0.030, 0.0, 0.004), float3(0.085, 0.004, 0.006), n) * dark;
                float alpha = dark;
                float3 glow = float3(0.95, 0.045, 0.02) * r * 0.95 * reach * _Fade * (0.72 + 0.28 * sin(_Clock * 8.0 - d * 16.0));
                float front = smoothstep(0.10, 0.0, abs(d - (_Veins * 1.15 - 0.08))) * step(0.02, _Veins) * step(_Veins, 0.98);
                glow += float3(1.0, 0.10, 0.03) * front * 0.30 * _Fade;
                glow += float3(1.0, 0.08, 0.03) * _Heat * 0.45;

                if (_Hole > 0.002)
                {
                    float a = atan2(p.y, p.x);
                    float rim = _Hole * (1.0 + 0.10 * sin(a * 5.0 + _Clock * 7.0) + 0.06 * sin(a * 9.0 - _Clock * 11.0));
                    float inside = smoothstep(rim, rim - 0.03, d);
                    // the swirl turns without the seam atan2 leaves behind: noise read on a circle
                    float2 turn = float2(cos(a - _Clock * 2.0 + d * 9.0), sin(a - _Clock * 2.0 + d * 9.0));
                    float swirl = ActFbm(turn * 1.6 + d * 7.0);
                    float3 depth = lerp(float3(0.02, 0.0, 0.0), float3(0.45, 0.02, 0.01), swirl * smoothstep(0.0, rim, d));
                    colour = lerp(colour, depth, inside);
                    alpha = lerp(alpha, 1.0, inside);
                    glow = glow * (1.0 - inside) + float3(1.0, 0.2, 0.06) * smoothstep(0.05, 0.0, abs(d - rim)) * 1.2;
                }
                return half4((colour + glow * _Glow) * card, alpha * card);
            }
            ENDHLSL
        }
    }
}
