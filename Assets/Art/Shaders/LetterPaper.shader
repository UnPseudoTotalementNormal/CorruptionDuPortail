// The letter while it burns: the envelope's own paper under the room's lights. Ahead of the front it browns and glows from the
// flame behind it, on the front it blackens and rolls up, behind it the char keeps a few crawling embers then falls to pieces.
// Everything follows one map of arrival times (_BurnField) and one clock (_Now), set by LetterBurn.
Shader "Corruption/Letter Paper"
{
    Properties
    {
        [MainTexture] _BaseMap("Base map", 2D) = "white" {}
        [MainColor] _BaseColor("Base colour", Color) = (1, 1, 1, 1)
        [Normal] _BumpMap("Normal map", 2D) = "bump" {}
        _Smoothness("Smoothness", Range(0, 1)) = 0.2
        [NoScaleOffset] _BurnField("Arrival of the flame", 2D) = "white" {}
        _Now("Now (0 = lit, 1 = the last corner)", Float) = -1
        _Seconds("Seconds from 0 to 1", Float) = 1.9
        _Clock("Clock (seconds)", Float) = 0

        [Header(Paper)]
        _Scorch("Browning ahead of the front (s)", Float) = 0.42
        _CharLife("Char kept behind the front (s)", Float) = 0.17
        _Ragged("Raggedness of the front", Range(0, 0.2)) = 0.075
        _Layers("How much later the sheet and the back burn", Vector) = (0, 0.018, 0.030, 0.02)
        _Through("Light of the flame through the paper", Float) = 1.1

        [Header(Ember)]
        [HDR] _Hot("Front", Color) = (3.6, 1.35, 0.28, 1)
        [HDR] _Cool("Embers", Color) = (1.7, 0.34, 0.045, 1)

        [Header(Curl)]
        _CurlRadius("Radius of the roll", Float) = 0.060
        _CurlLead("Starts ahead of the front (0 to 1)", Float) = 0.010
        _CurlMost("Most it turns (radians)", Float) = 1.9
        _Crumple("Crumple", Float) = 0.022
        _Expose("The room's light on it (1 = as it lies on the table)", Float) = 1
        _Fill("Light it keeps between two lamps", Float) = 0.05
        _Bend("Bend of the whole letter (x, y)", Vector) = (0, 0, 0, 0)
        _Wax("Wax (the seal melts instead)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "LetterBurn.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float4 _BurnField_TexelSize;
            float4 _Layers;
            half4 _Hot;
            half4 _Cool;
            float4 _Bend;
            float _Smoothness;
            float _Now;
            float _Seconds;
            float _Clock;
            float _Scorch;
            float _CharLife;
            float _Ragged;
            float _Through;
            float _CurlRadius;
            float _CurlLead;
            float _CurlMost;
            float _Crumple;
            float _Wax;
            float _Expose;
            float _Fill;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_BurnField); SAMPLER(sampler_BurnField);

        struct Attributes
        {
            float4 positionOS : POSITION; // letter space: x right, y up, -z towards the reader
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            float4 plan : TEXCOORD1;      // xy: place on the letter (0 to 1), z: layer (0 front, 1 sheet, 2 back)
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        static const float2 LetterSize = float2(1.545, 0.867);

        float3 Rolled(float2 p, float height)
        {
            float2 l = p / LetterSize + 0.5;
            float4 field = SAMPLE_TEXTURE2D_LOD(_BurnField, sampler_BurnField, l, 2.0);
            float2 way = normalize(field.gb * 2.0 - 1.0 + 1e-4);
            float behind = max(0.0, _Now + _CurlLead - field.r) / max(field.a * 2.0, 0.25); // letter widths behind the first lift
            float along = min(behind * LetterSize.x, 0.30);
            float uneven = LbNoise(p * 5.3 + 3.1);
            float radius = _CurlRadius * lerp(0.75, 1.45, uneven);
            float turn = min(along / radius, _CurlMost * lerp(0.7, 1.1, LbNoise(p * 3.1 + 17.0)));
            float rest = (along - turn * radius) * 0.30; // charred paper shrinks
            float s = sin(turn), c = cos(turn);
            float2 back = way * (along - (radius * s + rest * c)) * 0.92;
            float up = radius * (1.0 - c) + rest * s;
            up += (LbFbm(p * 7.0) - 0.45) * _Crumple * smoothstep(0.0, 0.10, along) * 2.0;
            float3 r = float3(p + back, -up);
            // The height above the sheet turns with it.
            r += float3(-way * s * height, height * c);
            // The whole letter bends in the air it goes through.
            float2 k = p / LetterSize;
            r.z += _Bend.x * k.x * k.x + _Bend.y * k.y * k.y + _Bend.z * k.x * k.y;
            return r;
        }

        float3 Molten(float3 p)
        {
            // The wax sags before the paper under it goes.
            float2 l = float2(0.5, 0.5);
            float near = smoothstep(-0.20, 0.05, _Now - SAMPLE_TEXTURE2D_LOD(_BurnField, sampler_BurnField, l, 3.0).r) * _Wax;
            float2 c = p.xy;
            p.xy = c * (1.0 + 0.32 * near * (0.7 + 0.6 * LbNoise(c * 14.0)));
            p.z = p.z * lerp(1.0, 0.75, near) - 0.012 * near; // never under the paper
            return p;
        }

        void Shape(Attributes v, out float3 positionOS, out float3 normalOS, out float3 tangentOS)
        {
            float3 p = Molten(v.positionOS.xyz);
            const float e = 0.012;
            positionOS = Rolled(p.xy, p.z);
            float3 x = Rolled(p.xy + float2(e, 0), p.z) - positionOS, y = Rolled(p.xy + float2(0, e), p.z) - positionOS;
            x = normalize(x); y = normalize(y - dot(y, x) * x);
            float3 z = cross(x, y);
            normalOS = normalize(x * v.normalOS.x + y * v.normalOS.y + z * v.normalOS.z);
            tangentOS = normalize(x * v.tangentOS.x + y * v.tangentOS.y + z * v.tangentOS.z);
        }

        // Seconds since the flame reached this point of this layer (negative: still to come), and how long its char holds.
        float Age(float2 l, float layer, out float life)
        {
            float2 p = l * LetterSize;
            float arrival = SAMPLE_TEXTURE2D_LOD(_BurnField, sampler_BurnField, l, 0).r;
            arrival += (LbFbm(p * 9.0 + layer * 13.0) - 0.5) * _Ragged + (LbNoise(p * 58.0) - 0.5) * _Ragged * 0.16;
            arrival += layer < 0.5 ? _Layers.x : layer < 1.5 ? _Layers.y : layer < 2.5 ? _Layers.z : _Layers.w;
            life = _CharLife * lerp(0.25, 1.75, LbFbm(p * 12.0 + 31.0 + layer * 5.0));
            return (_Now - arrival) * _Seconds;
        }

        void Burnt(float2 l, float layer)
        {
            float life;
            float age = Age(l, layer, life);
            clip(life - age);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex PaperVertex
            #pragma fragment PaperFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float3 plan : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings PaperVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 p, n, t;
                Shape(input, p, n, t);
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(n);
                output.tangentWS = float4(TransformObjectToWorldDir(t), input.tangentOS.w);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.plan = input.plan.xyz;
                return output;
            }

            half4 PaperFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float2 l = input.plan.xy, p = l * LetterSize;
                float life;
                float age = Age(l, input.plan.z, life);
                clip(life - age);

                half3 paper = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                float sheet = step(0.5, input.plan.z) * step(input.plan.z, 1.5);
                // The letter inside, seen once the envelope opens: paler, with its lines of writing.
                float row = frac(l.y * 9.0), word = LbNoise(float2(l.x * 34.0, floor(l.y * 9.0) * 7.7));
                float ink = smoothstep(0.30, 0.36, row) * smoothstep(0.62, 0.56, row) * step(0.36, word) * step(abs(l.x - 0.5), 0.40) * step(abs(l.y - 0.5), 0.40);
                paper = lerp(paper, lerp(half3(0.80, 0.70, 0.53), half3(0.10, 0.07, 0.06), ink * 0.85), sheet);

                // Browning, then black.
                float stain = LbFbm(p * 6.0 + 11.0);
                float end = smoothstep(0.90, 1.0, _Now); // the last scraps are char, not brown paper
                float s = max(end, saturate(1.0 + age / (_Scorch * lerp(0.45, 1.5, stain))));
                half3 albedo = paper;
                albedo = lerp(albedo, paper * half3(0.86, 0.66, 0.42), smoothstep(0.0, 0.45, s));
                albedo = lerp(albedo, half3(0.105, 0.043, 0.017), smoothstep(0.38, 0.78, s));
                albedo = lerp(albedo, half3(0.020, 0.016, 0.015), smoothstep(0.70, 0.92, s));
                float black = smoothstep(0.70, 0.94, s);
                // The char cracks into plates and pales a little where it has gone to ash.
                float2 bent = p + 0.05 * float2(LbNoise(p * 11.0 + 5.0) - 0.5, LbNoise(p * 11.0 + 23.0) - 0.5); // or the plates follow a grid
                float crack = abs(LbNoise(mul(float2x2(0.8, -0.6, 0.6, 0.8), bent) * 26.0) - 0.5) * 2.0;
                float ash = smoothstep(0.35, 1.0, age / max(life, 0.01)) * LbFbm(p * 19.0 + 4.0);
                albedo = lerp(albedo, half3(0.050, 0.045, 0.042), black * ash * 0.7);

                float flicker = 0.75 + 0.5 * LbNoise(float2(_Clock * 11.0, 2.0) + p * 3.0);
                float pulse = LbNoise3(float3(p * 13.0, _Clock * 2.6));
                // The front itself: a thin line, broken, brighter where the air reaches it.
                float line_ = exp(-pow((age - 0.012) / 0.032, 2.0)) * lerp(0.25, 1.2, smoothstep(0.25, 0.75, pulse));
                // Embers crawling in the char, along its cracks.
                float vein = smoothstep(0.24, 0.02, crack) + 0.35 * smoothstep(0.62, 0.80, pulse);
                float worms = vein * black * smoothstep(0.24, 0.70, pulse) * smoothstep(-0.01, 0.05, age) * exp(-max(age, 0.0) / 0.20);
                // The edge that falls away keeps glowing.
                float rim = smoothstep(0.055, 0.0, life - age) * lerp(0.15, 1.0, pulse);
                half3 glow = _Hot.rgb * line_ + _Cool.rgb * (worms * 1.6 + rim * 1.3);
                // The flame behind the sheet shows through it.
                float through = exp(min(age, 0.0) / 0.16) * (1.0 - black);
                glow += paper * half3(1.0, 0.42, 0.10) * (through * _Through * flicker);

                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
                normalTS = lerp(normalTS, half3(0, 0, 1), sheet);
                // Blisters and plates of the char.
                float2 e = float2(0.004, 0);
                float h = LbFbm(p * 24.0), hx = LbFbm((p + e.xy) * 24.0), hy = LbFbm((p + e.yx) * 24.0);
                float3 normalWS = normalize(input.normalWS);
                float3 tangentWS = normalize(input.tangentWS.xyz), bitangentWS = cross(normalWS, tangentWS) * input.tangentWS.w * GetOddNegativeScale();
                normalTS.xy += float2(h - hx, h - hy) / e.x * 0.016 * smoothstep(0.62, 1.0, s);
                normalWS = normalize(tangentWS * normalTS.x + bitangentWS * normalTS.y + normalWS * normalTS.z);
                if (dot(normalWS, GetWorldSpaceNormalizeViewDir(input.positionWS)) < 0) normalWS = -normalWS;

                InputData inputData = (InputData)0;
                // Read a little above the paper: sheets that touch would shade one another black, in dots along the flap.
                inputData.positionWS = input.positionWS + normalWS * 0.07;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                float molten = _Wax * smoothstep(0.0, 0.6, s);
                surfaceData.smoothness = lerp(lerp(_Smoothness, 0.05, smoothstep(0.1, 0.8, s)), 0.62, molten);
                surfaceData.occlusion = lerp(1.0, 0.55 + 0.45 * crack, black);
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.emission = 0;
                surfaceData.alpha = 1;
                return half4(UniversalFragmentPBR(inputData, surfaceData).rgb * _Expose + glow + albedo * half3(1.0, 0.80, 0.56) * _Fill, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings { float4 positionCS : SV_POSITION; float3 plan : TEXCOORD0; };

            ShadowVaryings ShadowVertex(Attributes input)
            {
                ShadowVaryings output;
                float3 p, n, t;
                Shape(input, p, n, t);
                float3 positionWS = TransformObjectToWorld(p), normalWS = TransformObjectToWorldNormal(n);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirection = normalize(_LightPosition - positionWS);
                #else
                float3 lightDirection = _LightDirection;
                #endif
                // Both faces cast: pushed along its own normal, the back would come out in front of a sheet this thin.
                if (dot(normalWS, lightDirection) < 0) normalWS = -normalWS;
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection)));
                output.plan = input.plan.xyz;
                return output;
            }

            half4 ShadowFragment(ShadowVaryings input) : SV_Target { Burnt(input.plan.xy, input.plan.z); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            struct DepthVaryings { float4 positionCS : SV_POSITION; float3 plan : TEXCOORD0; };
            DepthVaryings DepthVertex(Attributes input)
            {
                DepthVaryings output;
                float3 p, n, t;
                Shape(input, p, n, t);
                output.positionCS = TransformObjectToHClip(p);
                output.plan = input.plan.xyz;
                return output;
            }
            half DepthFragment(DepthVaryings input) : SV_Target { Burnt(input.plan.xy, input.plan.z); return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex NormalsVertex
            #pragma fragment NormalsFragment
            struct NormalsVaryings { float4 positionCS : SV_POSITION; float3 plan : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };
            NormalsVaryings NormalsVertex(Attributes input)
            {
                NormalsVaryings output;
                float3 p, n, t;
                Shape(input, p, n, t);
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.plan = input.plan.xyz;
                output.normalWS = TransformObjectToWorldNormal(n);
                return output;
            }
            half4 NormalsFragment(NormalsVaryings input) : SV_Target
            {
                Burnt(input.plan.xy, input.plan.z);
                // Always towards the eye: turned away, the ambient occlusion takes it for a hole and draws it black.
                float3 normalWS = normalize(input.normalWS);
                return half4(dot(normalWS, GetWorldSpaceNormalizeViewDir(input.positionWS)) < 0 ? -normalWS : normalWS, 0);
            }
            ENDHLSL
        }
    }
}
