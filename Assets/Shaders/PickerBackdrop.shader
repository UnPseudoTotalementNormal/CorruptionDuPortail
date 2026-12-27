// What stands behind the cards while the player chooses one (the FrostCanvas's image, drawn full screen by the FrostCamera): the
// room stays sharp and visible, darkened, more towards the edges, and nearly black in the right column, where the board and the
// card of the player aimed at would mix.
Shader "Corruption/Picker Backdrop"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _DarkColor ("Colour of the dark", Color) = (0.012, 0.008, 0.01, 1)
        _Dark ("Darkness of the room", Range(0, 1)) = 0.6
        _DarkSides ("Darkness added towards the edges", Range(0, 1)) = 0.26
        _DarkRight ("Darkness of the right column", Range(0, 1)) = 0.988

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "RenderPipeline" = "UniversalPipeline" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "PickerBackdrop"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _DarkColor;
                float _Dark, _DarkSides, _DarkRight;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float4 screen : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.screen = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.screen.xy / input.screen.w;
                float2 centred = (uv - float2(0.46, 0.45)) * float2(_ScreenParams.x / _ScreenParams.y, 1.0);
                float dark = saturate(_Dark + _DarkSides * smoothstep(0.35, 1.0, length(centred)));
                dark = lerp(dark, max(dark, _DarkRight), smoothstep(0.775, 0.81, uv.x));
                return half4(_DarkColor.rgb * dark, dark) * input.color.a;
            }
            ENDHLSL
        }
    }
}
