// Smooths the edges of the finished picture (LateAntialiasingFeature), after the tonemapping: what is far brighter than white
// (the lamp on the edge of the fur) is still cut hard by the MSAA, whose average is taken before. An edge is found on the
// perceived brightness, followed both ways, and the pixel is taken a little aside, across it.
Shader "Hidden/CdP/Late Antialiasing"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        float4 _LateAaTexel; // xy: size of a pixel, z: smallest contrast that is an edge, w: how much thin details are softened

        float3 Fetch(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb; }
        float Luma(float3 c) { return sqrt(saturate(dot(c, float3(0.299, 0.587, 0.114)))); }
        float LumaAt(float2 uv) { return Luma(Fetch(uv)); }
        ENDHLSL

        Pass
        {
            Name "Late AA Copy"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings input) : SV_Target { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, input.texcoord, 0); }
            ENDHLSL
        }

        Pass
        {
            Name "Late AA"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            static const int Steps = 10;
            static const float Stride[Steps] = { 1, 1, 1, 1, 1.5, 2, 2, 2, 4, 8 };

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord, px = _LateAaTexel.xy;
                float4 centre = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
                float m = Luma(centre.rgb);
                float n = LumaAt(uv + float2(0, px.y)), s = LumaAt(uv - float2(0, px.y));
                float e = LumaAt(uv + float2(px.x, 0)), w = LumaAt(uv - float2(px.x, 0));
                float low = min(m, min(min(n, s), min(e, w))), high = max(m, max(max(n, s), max(e, w)));
                float range = high - low;
                if (range < max(_LateAaTexel.z, high * 0.125)) return centre;

                float ne = LumaAt(uv + px), sw = LumaAt(uv - px);
                float nw = LumaAt(uv + float2(-px.x, px.y)), se = LumaAt(uv + float2(px.x, -px.y));
                float across = abs(nw + sw - 2 * w) + 2 * abs(n + s - 2 * m) + abs(ne + se - 2 * e); // a horizontal edge
                float along = abs(nw + ne - 2 * n) + 2 * abs(w + e - 2 * m) + abs(sw + se - 2 * s);
                bool horizontal = across >= along;

                float a = horizontal ? s : w, b = horizontal ? n : e;
                float ga = abs(a - m), gb = abs(b - m);
                bool first = ga >= gb;
                float gradient = 0.25 * max(ga, gb);
                float stepLength = (horizontal ? px.y : px.x) * (first ? -1 : 1);
                float middle = 0.5 * ((first ? a : b) + m);

                float2 at = uv + (horizontal ? float2(0, 0.5 * stepLength) : float2(0.5 * stepLength, 0));
                float2 run = horizontal ? float2(px.x, 0) : float2(0, px.y);
                float2 p1 = at, p2 = at;
                float d1 = 0, d2 = 0;
                bool done1 = false, done2 = false;
                UNITY_LOOP for (int i = 0; i < Steps && !(done1 && done2); i++)
                {
                    if (!done1) { p1 -= run * Stride[i]; d1 = LumaAt(p1) - middle; done1 = abs(d1) >= gradient; }
                    if (!done2) { p2 += run * Stride[i]; d2 = LumaAt(p2) - middle; done2 = abs(d2) >= gradient; }
                }
                float l1 = horizontal ? uv.x - p1.x : uv.y - p1.y, l2 = horizontal ? p2.x - uv.x : p2.y - uv.y;
                bool nearFirst = l1 < l2;
                float shift = 0.5 - min(l1, l2) / (l1 + l2);
                bool rightSide = ((nearFirst ? d1 : d2) < 0) != (m - middle < 0);
                shift = rightSide ? shift : 0;

                float around = (2 * (n + s + e + w) + ne + nw + se + sw) / 12;
                float thin = smoothstep(0, 1, saturate(abs(around - m) / range));
                shift = max(shift, thin * thin * _LateAaTexel.w);
                uv += horizontal ? float2(0, shift * stepLength) : float2(shift * stepLength, 0);
                return float4(Fetch(uv), centre.a);
            }
            ENDHLSL
        }
    }
}
