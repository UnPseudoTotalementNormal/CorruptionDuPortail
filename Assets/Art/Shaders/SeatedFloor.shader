// Floor of the seated first-person view (board task T11): the room's wood, laid as procedural planks (staggered rows,
// one shade per plank, a dark groove and a bevel between them), then fading to black in a circle centred on the players
// (_Center, _FadeStart -> _FadeEnd, world units). Lit by the day's lamp and by the candle standing on it (maquettes
// jolie-lumiere v1, L1): the chairs and the cats throw their shadows on it, the wax shines under the bulb. Opaque; the camera
// clears to black around it (SeatedSurroundings). It carries the lamp's own rendering layer only (DayLamp.CircleLayer): the
// cats' lights make no pools on it.
Shader "Corruption/Seated Floor"
{
    Properties
    {
        [MainTexture] _BaseMap("Wood", 2D) = "white" {}
        [Normal] _NormalMap("Wood normal map", 2D) = "bump" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Brightness("Brightness", Range(0.0, 2.0)) = 0.6
        _Tile("Wood texture tiles per world unit", Float) = 0.055

        _PlankSize("Plank width (x) and length (z), world units", Vector) = (1.6, 9, 0, 0)
        _PlankShade("Shade spread between planks", Range(0.0, 1.0)) = 0.25
        _GrooveWidth("Groove half width", Float) = 0.05
        _GrooveDarkness("Groove darkness", Range(0.0, 1.0)) = 0.8
        _BevelWidth("Bevel width", Float) = 0.12
        _Relief("Relief strength", Range(0.0, 1.0)) = 0.6
        _Smoothness("Wax", Range(0.0, 1.0)) = 0.5

        _Center("Fade centre (world xz)", Vector) = (0,0,0,0)
        _FadeStart("Fade start radius", Float) = 25
        _FadeEnd("Fade end radius (black)", Float) = 40
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _NormalMap_ST;
            half4 _BaseColor;
            half _Brightness;
            float _Tile;
            float4 _PlankSize;
            half _PlankShade;
            float _GrooveWidth;
            half _GrooveDarkness;
            float _BevelWidth;
            half _Relief;
            half _Smoothness;
            float4 _Center;
            float _FadeStart;
            float _FadeEnd;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.positionWS.xz;
                // Circle of visibility around the players, fading to black.
                half visible = 1.0h - smoothstep(_FadeStart, _FadeEnd, length(p - _Center.xz));
                if (visible <= 0.0h) return half4(0.0h, 0.0h, 0.0h, 1.0h);

                // Planks: rows along x (width), each row's joints staggered along z (length) by a random offset.
                float row = floor(p.x / _PlankSize.x);
                float along = p.y / _PlankSize.y + Hash(float2(row, 7.0));
                float column = floor(along);
                float2 cell = float2(frac(p.x / _PlankSize.x), frac(along));
                float plankId = Hash(float2(row, column));

                // Distance (world units) to the plank's long edges and to its ends.
                float toSide = min(cell.x, 1.0 - cell.x) * _PlankSize.x;
                float toEnd = min(cell.y, 1.0 - cell.y) * _PlankSize.y;
                float toEdge = min(toSide, toEnd);

                // Wood: the grain runs along the plank (texture v along z), each plank cut from another part of it.
                float2 uv = p * _Tile + float2(plankId * 3.7, plankId * 11.3);
                float2 uvDx = ddx(p) * _Tile, uvDy = ddy(p) * _Tile; // no seam of blurred texels between two planks
                half3 wood = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv, uvDx, uvDy).rgb;
                wood *= lerp(1.0h - _PlankShade, 1.0h + _PlankShade * 0.5h, (half)plankId);

                // Relief: the wood's normal map plus a bevel at each plank's edges.
                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_NormalMap, sampler_NormalMap, uv, uvDx, uvDy));
                // Fade the plank lines out where they get thinner than a pixel (no shimmering far away).
                float pixel = max(fwidth(p.x) + fwidth(p.y), 1e-4);
                half lineFade = saturate(1.0 - (pixel - _GrooveWidth) / (_GrooveWidth * 2.0));
                half bevelFade = saturate(1.0 - (pixel - _BevelWidth) / (_BevelWidth * 2.0));
                float bevelSide = 1.0 - smoothstep(0.0, _BevelWidth, toSide);
                float bevelEnd = 1.0 - smoothstep(0.0, _BevelWidth, toEnd);
                float2 tilt = float2((cell.x < 0.5 ? -1.0 : 1.0) * bevelSide, (cell.y < 0.5 ? -1.0 : 1.0) * bevelEnd) * bevelFade * 0.5;
                half3 normalWS = normalize(half3((normalTS.x + tilt.x) * _Relief, 1.0, (normalTS.y + tilt.y) * _Relief));
                half groove = (1.0h - smoothstep(_GrooveWidth, _GrooveWidth + pixel, toEdge)) * lineFade;

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = wood * _BaseColor.rgb * _Brightness * (1.0h - _GrooveDarkness * groove);
                surface.smoothness = _Smoothness * (1.0h - groove) * lerp(0.7h, 1.0h, (half)Hash(float2(plankId, 1.3)));
                surface.occlusion = 1.0h;
                surface.alpha = 1.0h;
                surface.normalTS = half3(0, 0, 1);

                InputData data = (InputData)0;
                data.positionWS = input.positionWS;
                data.positionCS = input.positionCS;
                data.normalWS = normalWS;
                data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                data.bakedGI = SampleSH(normalWS);
                data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                data.shadowMask = half4(1, 1, 1, 1);
                return half4(UniversalFragmentPBR(data, surface).rgb * visible, 1.0h);
            }
            ENDHLSL
        }

        // The air under the lamp stops on the floor: it needs its depth.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half Frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
    }
}
