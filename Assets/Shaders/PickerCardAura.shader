// Around and over one card of a choice (PickerCardAura): the light that spills out from behind it, or the shade that steps it
// back. A quad in the card's own plane, just under it (aura) or just over it (shade): the depth of the cards does the rest.
Shader "Corruption/Picker Card Aura"
{
    Properties
    {
        [HDR] _Color ("Light (rgb), or shade (a)", Color) = (1, 0.5, 0.15, 1)
        _Half ("Half size of the card, corner radius, reach", Vector) = (3.15, 4.4, 0.28, 1.6)
        _Line ("Bright line on the edge", Range(0, 1)) = 1
        _Shade ("0 = light, 1 = shade", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst ("Destination blend", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+50" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest LEqual
        Blend One [_Dst]

        Pass
        {
            Name "Aura"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _Half;
                float _Line, _Shade, _Dst;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 at : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.at = input.uv; // the card's own units, from its middle
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 q = abs(input.at) - (_Half.xy - _Half.z);
                float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - _Half.z; // distance to the card's edge
                if (_Shade > 0.5)
                {
                    float a = _Color.a * saturate(-d * 24.0);
                    return half4(0, 0, 0, a);
                }
                float t = saturate(d / _Half.w);
                float spill = pow(1.0 - t, 2.6) * 0.62;
                float edge = smoothstep(0.11, 0.03, abs(d - 0.03)) * _Line;
                float cut = smoothstep(-0.5, -0.02, d);
                return half4(_Color.rgb * (spill + edge) * cut, 0);
            }
            ENDHLSL
        }
    }
}
