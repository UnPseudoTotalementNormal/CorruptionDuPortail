// Ugës's seaweed on a copied power (maquettes objets-animes v1, H1). The strands are draped on each object by a cloth
// simulation (SeaweedDraper, Tools > Props > Drape seaweed), so they lie on its real shape. Here they live: where a strand
// touches the object it only breathes outwards, along the surface's normal, and never goes in; the ends that hang sway.
// uv0: across and along the strand (0 to 1). uv1: how free it is (0 = stuck to the object), its length so far (world
// units), its seed, its half width (world units). Tangent: along the strand.
Shader "Corruption/Seaweed"
{
    Properties
    {
        _Dark("Dark", Color) = (0.105, 0.165, 0.055, 1)
        _Pale("Pale", Color) = (0.46, 0.56, 0.16, 1)
        _Rib("Middle rib", Color) = (0.33, 0.37, 0.12, 1)
        _Through("Light through it", Color) = (0.62, 0.72, 0.18, 1)
        _Film("Slime on it (set by SeaweedStrands from the coat)", Color) = (0.35, 0.62, 0.05, 1)
        _FilmAmount("How much slime", Range(0, 1)) = 0.45
        _Smoothness("Wetness", Range(0, 1)) = 0.86
        _Breath("Breath where it sticks (world units)", Float) = 0.014
        _Sway("Sway where it hangs (world units)", Float) = 0.075
        _Speed("Speed", Float) = 1
        _Shift("Seconds added to the clock (still renders)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "ActNoise.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Dark, _Pale, _Rib, _Through, _Film;
            half _Smoothness, _FilmAmount;
            float _Breath, _Sway, _Speed, _Shift;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float4 strand : TEXCOORD1; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 strand : TEXCOORD1; float3 positionWS : TEXCOORD2; float3 normalWS : TEXCOORD3; float3 tangentWS : TEXCOORD4; };

        float Clock() { return (_TimeParameters.x + _Shift) * _Speed; }

        Varyings Vertex(Attributes input)
        {
            Varyings output;
            float t = Clock(), along = input.strand.y, seed = input.strand.z, loose = input.strand.x;
            float side = input.uv.x * 2.0 - 1.0, rim = side * side;
            float3 along3 = input.tangentOS.xyz, across = normalize(cross(input.normalOS, along3));
            // a slow swell runs down the strand; its frilled edges ripple faster
            float swell = 0.5 + 0.5 * sin(along * 3.1 - t * 1.25 + seed * 6.28);
            float frill = 0.5 + 0.5 * sin(along * 11.0 - t * 2.3 + seed * 9.0 + side * 1.6);
            float3 p = input.positionOS.xyz + input.normalOS * (_Breath * (0.55 * swell + 0.95 * frill * rim) + loose * _Sway * 0.55 * swell);
            float sway = sin(t * 0.95 - along * 1.7 + seed * 6.28) + 0.45 * sin(t * 1.7 - along * 2.9 + seed * 17.0);
            p += across * sway * loose * _Sway + along3 * cos(t * 0.8 + seed * 5.0) * loose * _Sway * 0.25;
            // the normal follows the frill
            float slope = cos(along * 11.0 - t * 2.3 + seed * 9.0 + side * 1.6) * 11.0 * 0.5 * _Breath * rim;
            float3 n = normalize(input.normalOS - along3 * slope * 1.6);
            output.positionWS = TransformObjectToWorld(p);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.normalWS = TransformObjectToWorldNormal(n);
            output.tangentWS = TransformObjectToWorldDir(along3);
            output.uv = input.uv;
            output.strand = input.strand;
            return output;
        }

        // The outline of a leaf: narrow at both ends, torn along the edges, a few holes. Returns how far inside (0 = edge).
        float Leaf(Varyings input)
        {
            float x = input.uv.x * 2.0 - 1.0, along = input.strand.y, seed = input.strand.z;
            float ends = smoothstep(0.0, 0.10, input.uv.y) * smoothstep(1.0, 0.86, input.uv.y);
            float torn = 0.97 - 0.42 * pow(ActFbm(float2(along * 4.2 + seed * 31.0, (x > 0.0 ? 3.7 : 0.0) + seed * 5.0)), 1.25);
            float width = torn * (0.16 + 0.84 * ends);
            float hole = smoothstep(0.80, 0.86, ActNoise(float2(x * 2.3 + seed * 13.0, along * 8.0))) * step(0.22, abs(x));
            return width - abs(x) - hole;
        }

        void Cut(Varyings input) { clip(Leaf(input)); }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "ActLit.hlsl"

            half4 Fragment(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float inside = Leaf(input);
                clip(inside);
                float x = input.uv.x * 2.0 - 1.0, along = input.strand.y, seed = input.strand.z, t = Clock();

                float flesh = ActFbm(float2(x * 1.7 + seed * 7.0, along * 5.0));
                float ribs = pow(1.0 - abs(sin(along * 16.0 - abs(x) * 7.0 + flesh * 2.0)), 5.0);
                float rib = smoothstep(0.13, 0.03, abs(x) + (flesh - 0.5) * 0.05);
                half3 colour = lerp(_Dark.rgb, _Pale.rgb, saturate(smoothstep(0.25, 0.80, flesh) * 0.75 + 0.30 * abs(x)));
                colour = lerp(colour, _Pale.rgb * 1.25, smoothstep(0.16, 0.02, inside) * 0.55);
                colour = lerp(colour, _Rib.rgb, rib * 0.8);
                colour *= 1.0 - 0.25 * ribs;

                // slime running down the leaf: beads and streaks in its normal
                float2 wet = float2(x * 2.6 + seed * 3.0, along * 6.5 - t * 0.22);
                float e = 0.06, w0 = ActFbm(wet);
                float film = smoothstep(0.42, 0.72, w0) * _FilmAmount;
                colour = lerp(colour, _Film.rgb * 0.45, film);
                float2 bend = float2(ActFbm(wet + float2(e, 0)) - w0, ActFbm(wet + float2(0, e)) - w0) / e;
                half3 n = normalize(input.normalWS) * (front ? 1.0h : -1.0h);
                half3 tangent = normalize(input.tangentWS);
                half3 across = normalize(cross(n, tangent));
                n = normalize(n - across * (bend.x * 0.34 + rib * sign(x) * 0.25) - tangent * (bend.y * 0.30 - ribs * 0.10));

                half4 lit = ActLit(input.positionCS, input.positionWS, n, colour, _Smoothness, 0, lerp(0.72h, 1.0h, saturate(input.strand.x + abs((half)x) * 0.5h)));
                // a thin leaf lets some of the light through, more at the edges
                half3 through = SampleSH(-n) + max(0.0h, dot(-n, GetMainLight().direction)) * GetMainLight().color;
                lit.rgb += _Through.rgb * through * colour * 2.0h * (1.0h - (half)rib) * (0.4h + 0.6h * input.strand.x);
                return lit;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            Varyings ShadowVertex(Attributes input)
            {
                Varyings output = Vertex(input);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 towards = normalize(_LightPosition - output.positionWS);
            #else
                float3 towards = _LightDirection;
            #endif
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, towards)));
                return output;
            }
            half4 ShadowFragment(Varyings input) : SV_Target { Cut(input); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment DepthFragment
            half DepthFragment(Varyings input) : SV_Target { Cut(input); return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment NormalsFragment
            half4 NormalsFragment(Varyings input) : SV_Target { Cut(input); return half4(normalize(input.normalWS), 0); }
            ENDHLSL
        }
    }
}
