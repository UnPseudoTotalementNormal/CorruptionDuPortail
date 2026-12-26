// The Repentant's ghost skull: a red smoke in the shape of the skull, brighter at its edges, that wavers and dissolves.
// The first pass writes its depth only, so its back never shows through its face.
Shader "Corruption/Ghost Skull"
{
    Properties
    {
        [HDR] _Inside("Inside", Color) = (0.52, 0.001, 0.0005, 1)
        [HDR] _Edge("Edge", Color) = (1, 0.15, 0.055, 1)
        _Centre("Middle of the skull (object space)", Vector) = (0, 1, 0, 0)
        _Strength("Strength", Range(0, 2)) = 1
        _Dissolve("Dissolve", Range(0, 1)) = 0
        _Clock("Seconds", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+12" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "ActNoise.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Inside, _Edge;
            float4 _Centre;
            float _Strength, _Dissolve, _Clock;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float3 local : TEXCOORD2; };

        Varyings Vertex(Attributes input)
        {
            Varyings output;
            output.local = input.positionOS.xyz - _Centre.xyz;
            float3 positionOS = input.positionOS.xyz;
            positionOS.x += 0.035 * sin(output.local.y * 6.0 + _Clock * 7.0);
            float3 positionWS = TransformObjectToWorld(positionOS);
            output.positionCS = TransformWorldToHClip(positionWS);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.viewWS = GetWorldSpaceViewDir(positionWS);
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "Depth"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            half4 Fragment(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            half4 Fragment(Varyings input) : SV_Target
            {
                float edge = pow(1.0 - abs(dot(normalize(input.normalWS), normalize(input.viewWS))), 1.5);
                float3 l = input.local;
                float smoke = ActFbm(l.xy * 3.0 + float2(0.0, -_Clock * 1.3));
                float k = (0.16 + edge * 1.15) * (0.55 + 0.75 * smoke) * smoothstep(_Dissolve - 0.05, _Dissolve + 0.35, smoke + 0.35);
                // its face looks along -Z: the sockets and the nose stay empty
                float2 eye = float2(abs(l.x) - 0.38, l.y - 0.05);
                float socket = smoothstep(0.27, 0.12, length(eye * float2(1.0, 1.25))) * step(0.2, -l.z);
                float nose = smoothstep(0.17, 0.07, length(float2(l.x, l.y + 0.42) * float2(1.0, 0.85))) * step(0.3, -l.z);
                float3 colour = lerp(_Inside.rgb, _Edge.rgb, edge) * k * (1.0 - 0.85 * max(socket, nose));
                return half4(colour * _Strength, 0);
            }
            ENDHLSL
        }
    }
}
