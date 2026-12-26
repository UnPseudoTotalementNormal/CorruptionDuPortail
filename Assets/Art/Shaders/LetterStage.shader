// The letter held before the player: the envelope, its seal and the sheet being written on. Drawn above the blur, so it carries its own
// light (the room is dark when somebody else plays): the same three lamps and the same pixels as the mockup it was chosen on
// (tools/maquettes/message-anonyme/v1-scene.js), whatever the picture level. _ToStage gives the place in pixels of a 1600 x 900
// screen, x right, y up, -z to the reader (LetterStageView).
Shader "Corruption/Letter Stage"
{
    Properties
    {
        [MainTexture] _BaseMap("Paper", 2D) = "white" {}
        [MainColor] _BaseColor("Outside", Color) = (1, 1, 1, 1)
        _BackColor("Inside (the other face)", Color) = (1, 1, 1, 1)
        [Normal] _BumpMap("Normal map (the seal)", 2D) = "bump" {}
        _Bump("Normal map strength", Range(0, 1)) = 0
        [NoScaleOffset] _Ink("What is written", 2D) = "black" {}
        _InkColor("Ink", Color) = (0.17, 0.10, 0.063, 1)
        _InkStrength("Ink on the page", Range(0, 1)) = 0
        _InkThrough("Ink seen through the paper", Range(0, 1)) = 0.05
        _Room("Its light as it joins the room's (red, green, blue)", Vector) = (1, 1, 1, 1)
        _Lip("Edge drawn where the paper is cut (0 or 1)", Range(0, 1)) = 0
        _Gloss("Gloss (the wax)", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Face left out (the seal has no underside)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull [_Cull]

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex StageVertex
            #pragma fragment StageFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _BackColor;
                half4 _InkColor;
                float4 _Room;
                float4x4 _ToStage;
                float4 _SheetRect;   // what throws a shadow on the envelope: left, bottom, right, top (pixels) ; its height is _SheetLift.x
                float4 _FoldRect;    // the half of the sheet folding over the other, the same way ; its height is _SheetLift.y
                float4 _SheetLift;   // z: how much of a fold there is
                float _Cull;
                half _Bump;
                half _InkStrength;
                half _InkThrough;
                half _Lip;
                half _Gloss;
            CBUFFER_END

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_Ink); SAMPLER(sampler_Ink);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float2 edge : TEXCOORD2; // x: how far inside the cut edge, in heights of the envelope
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 stage : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 tangent : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float edge : TEXCOORD4;
            };

            Varyings StageVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.stage = mul(_ToStage, float4(input.positionOS.xyz, 1)).xyz;
                output.normal = mul((float3x3)_ToStage, input.normalOS);
                output.tangent = float4(mul((float3x3)_ToStage, input.tangentOS.xyz), input.tangentOS.w);
                output.uv = input.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                output.edge = input.edge.x;
                return output;
            }

            // The mockup's lamps, in its own units (three.js: light x colour / pi).
            static const float3 SkyLight = float3(1.0, 0.922, 0.791) * 1.68, GroundLight = float3(0.238, 0.162, 0.102) * 1.68;
            static const float3 SunLight = float3(1.0, 0.905, 0.745) * 1.62, SunWay = float3(-0.2799, 0.4132, -0.8664);
            static const float3 CandleLight = float3(1.0, 0.624, 0.314) * 105000.0, CandlePlace = float3(330, -230, -330);

            // A soft shadow of a rectangle floating `lift` pixels above this point, as the sun throws it.
            float ShadowOf(float4 rect, float lift, float2 p)
            {
                if (lift <= 0.5) return 0;
                p += SunWay.xy / -SunWay.z * lift;
                float soft = 2.0 + 0.16 * lift;
                float2 inside = smoothstep(-soft, soft, p - rect.xy) * smoothstep(-soft, soft, rect.zw - p);
                return inside.x * inside.y;
            }

            half4 StageFragment(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(input.normal);
                if (_Bump > 0)
                {
                    float3 bump = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
                    float3 t = normalize(input.tangent.xyz), b = cross(n, t) * input.tangent.w;
                    n = normalize(lerp(n, t * bump.x + b * bump.y + n * bump.z, _Bump));
                }
                if (!front) n = -n;

                half4 paper = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                float3 albedo = paper.rgb * (front ? _BaseColor.rgb : _BackColor.rgb);

                // The cut edge: a thin dark line, then a pale lip (580 = the texture's height the mockup drew them on).
                float d = input.edge * 580.0;
                float dark = smoothstep(7.5, 4.0, d) * _Lip, pale = smoothstep(5.5, 7.5, d) * smoothstep(12.5, 10.5, d) * _Lip;
                albedo = lerp(albedo, float3(0.117, 0.048, 0.012), 0.55 * dark);
                albedo = lerp(albedo, float3(1.0, 0.871, 0.610), 0.55 * pale);

                half ink = SAMPLE_TEXTURE2D(_Ink, sampler_Ink, input.uv).r * _InkStrength;
                albedo = lerp(albedo, _InkColor.rgb, ink * (front ? 0.985 : _InkThrough));

                float height = -input.stage.z; // towards the reader
                float shade = max(ShadowOf(_SheetRect, _SheetLift.x - height, input.stage.xy), ShadowOf(_FoldRect, _SheetLift.y - height, input.stage.xy) * _SheetLift.z);
                if (_InkStrength > 0 && (!front || input.uv.y < 0.5)) shade = 0; // the half that folds throws that shadow, it does not take it
                float3 light = lerp(GroundLight, SkyLight, 0.5 + 0.5 * n.y) * (1.0 - 0.22 * shade);
                light += SunLight * saturate(dot(n, SunWay)) * (1.0 - 0.86 * shade);
                float3 toCandle = CandlePlace - input.stage;
                float away = dot(toCandle, toCandle);
                light += CandleLight / max(away, 4000.0) * saturate(dot(n, toCandle * rsqrt(away)));

                float3 colour = albedo * light * INV_PI * _Room.rgb;
                float3 middle = normalize(SunWay + float3(0, 0, -1));
                colour += _Gloss * pow(saturate(dot(n, middle)), 38.0) * 0.35;
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
