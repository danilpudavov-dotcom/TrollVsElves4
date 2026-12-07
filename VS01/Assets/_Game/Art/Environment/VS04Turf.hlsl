#ifndef VS04_TURF_INCLUDED
#define VS04_TURF_INCLUDED

TEXTURE2D(_TurfDetail);
SAMPLER(sampler_TurfDetail);

float TurfHash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float TurfBrush(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(TurfHash(i), TurfHash(i + float2(1, 0)), f.x),
        lerp(TurfHash(i + float2(0, 1)), TurfHash(i + 1), f.x), f.y);
}

half3 TurfDetail(float2 worldXZ, half patches)
{
    half3 a = SAMPLE_TEXTURE2D(_TurfDetail, sampler_TurfDetail, worldXZ * .20).rgb;
    float2 diagonals = mul(float2x2(.8, -.6, .6, .8), worldXZ);
    half3 b = SAMPLE_TEXTURE2D(_TurfDetail, sampler_TurfDetail, diagonals * .146 + .31).rgb;
    return lerp(a, b, smoothstep(.19, .81, patches));
}

half3 TurfLight(half3 color, half3 normal, float3 world)
{
    #ifndef UNITY_COLORSPACE_GAMMA
        color = SRGBToLinear(color);
    #endif
    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
        float4 shadowPosition = ComputeScreenPos(TransformWorldToHClip(world));
    #else
        float4 shadowPosition = TransformWorldToShadowCoord(world);
    #endif
    Light sun = GetMainLight(shadowPosition);
    half3 fill = max(SampleSH(normal) * .75, half3(.28, .32, .26));
    half incidence = saturate(dot(normal, sun.direction));
    return color * (fill + sun.color * (.12 + .72 * incidence * sun.shadowAttenuation));
}

#endif
