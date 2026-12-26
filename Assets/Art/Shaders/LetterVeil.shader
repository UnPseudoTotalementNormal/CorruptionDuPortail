// The dark around the letter being written: over the blurred game, behind the envelope and the sheet, lighter in the middle (the mockup's
// radial gradient, tools/maquettes/message-anonyme/v1.html .ma-ombre). uv is the place in pixels of a 1600 x 900 screen, from its middle.
Shader "Corruption/Letter Veil"
{
    Properties
    {
        _Middle("Middle (pixels) and reach (pixels)", Vector) = (0, 30, 760, 520)
        _Dark("Dark in the middle, dark around (as on the page)", Vector) = (0.10, 0.34, 0, 0)
        _Level("How much of it is there", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VeilVertex
            #pragma fragment VeilFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Middle;
                float4 _Dark;
                float _Level;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 at : TEXCOORD0; };

            Varyings VeilVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.at = input.uv;
                return output;
            }

            half4 VeilFragment(Varyings input) : SV_Target
            {
                float away = saturate(length((input.at - _Middle.xy) / _Middle.zw));
                float dark = lerp(_Dark.x, _Dark.y, away) * _Level;
                // The page darkens what is seen, the game blends light: the same grey needs more of it.
                return half4(0, 0, 0, 1.0 - pow(1.0 - dark, 2.2));
            }
            ENDHLSL
        }
    }
}
