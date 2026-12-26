// The burning letter: what the paper, the fire and the ashes share. The fire's path over the envelope is a map of arrival
// times (_BurnField: r = when the flame gets there, 0 to 1; gb = the way it travels, packed), so every part follows one front.
#ifndef LETTER_BURN_INCLUDED
#define LETTER_BURN_INCLUDED

float LbHash(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float LbHash3(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float LbNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    return lerp(lerp(LbHash(i), LbHash(i + float2(1, 0)), f.x), lerp(LbHash(i + float2(0, 1)), LbHash(i + float2(1, 1)), f.x), f.y);
}

float LbNoise3(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float4 a = float4(LbHash3(i), LbHash3(i + float3(1, 0, 0)), LbHash3(i + float3(0, 1, 0)), LbHash3(i + float3(1, 1, 0)));
    float4 b = float4(LbHash3(i + float3(0, 0, 1)), LbHash3(i + float3(1, 0, 1)), LbHash3(i + float3(0, 1, 1)), LbHash3(i + float3(1, 1, 1)));
    float4 c = lerp(a, b, f.z);
    float2 d = lerp(c.xz, c.yw, f.x);
    return lerp(d.x, d.y, f.y);
}

float LbFbm(float2 p)
{
    return LbNoise(p) * 0.52 + LbNoise(p * 2.13 + 7.1) * 0.27 + LbNoise(p * 4.41 + 3.7) * 0.14 + LbNoise(p * 9.07 + 1.3) * 0.07;
}

#endif
