// The sparks, smoke and glows of the power objects' animations (ActParticles): quads that face the camera, added to what is
// behind. Per vertex: the quad's centre (POSITION), its corner (uv0), its size / strength / kind (uv1), its colour.
// Kind 0 = spark (hot core), 1 = smoke, 2 = glow.
Shader "Corruption/Act Particles"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Particles"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 centreOS : POSITION; float2 corner : TEXCOORD0; float3 look : TEXCOORD1; half4 colour : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 corner : TEXCOORD0; float2 look : TEXCOORD1; half3 colour : COLOR; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float3 centreWS = TransformObjectToWorld(input.centreOS.xyz);
                float3 positionWS = centreWS + (UNITY_MATRIX_V[0].xyz * input.corner.x + UNITY_MATRIX_V[1].xyz * input.corner.y) * input.look.x * 0.5;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.corner = input.corner;
                output.look = input.look.yz;
                output.colour = input.colour.rgb;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float d = saturate(1.0 - length(input.corner));
                half3 colour = input.colour;
                float k;
                if (input.look.y < 0.5)
                {
                    k = d * d * 1.6;
                    float core = saturate(1.0 - length(input.corner) * 1.7);
                    colour = lerp(colour, half3(1.0, 0.71, 0.32), core * core);
                }
                else if (input.look.y < 1.5)
                {
                    k = pow(d, 1.4) * 0.55;
                }
                else
                {
                    k = pow(d, 2.6);
                }
                return half4(colour * k * input.look.x, 0);
            }
            ENDHLSL
        }
    }
}
