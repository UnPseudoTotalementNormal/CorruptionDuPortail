// Shared by the shaders of the power objects' animations: value noise and its fractal sum, in 2D and 3D.
#ifndef ACT_NOISE_INCLUDED
#define ACT_NOISE_INCLUDED

float ActHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

float ActNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(ActHash(i), ActHash(i + float2(1, 0)), f.x), lerp(ActHash(i + float2(0, 1)), ActHash(i + float2(1, 1)), f.x), f.y);
}

float ActFbm(float2 p)
{
    float a = 0.5, s = 0.0;
    for (int i = 0; i < 4; i++) { s += a * ActNoise(p); p = p * 2.03 + 7.1; a *= 0.5; }
    return s;
}

#endif
