// The room's light on the power objects that have a shader of their own: URP's PBR, same lights as the other objects.
#ifndef ACT_LIT_INCLUDED
#define ACT_LIT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

half4 ActLit(float4 positionCS, float3 positionWS, half3 normalWS, half3 albedo, half smoothness, half3 emission, half occlusion)
{
    SurfaceData surface = (SurfaceData)0;
    surface.albedo = albedo;
    surface.smoothness = smoothness;
    surface.emission = emission;
    surface.occlusion = occlusion;
    surface.alpha = 1.0h;
    surface.normalTS = half3(0, 0, 1);

    InputData data = (InputData)0;
    data.positionWS = positionWS;
    data.positionCS = positionCS;
    data.normalWS = normalWS;
    data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);
    data.shadowCoord = TransformWorldToShadowCoord(positionWS);
    data.bakedGI = SampleSH(normalWS);
    data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    data.shadowMask = half4(1, 1, 1, 1);
    return half4(UniversalFragmentPBR(data, surface).rgb, 1.0h);
}

#endif
