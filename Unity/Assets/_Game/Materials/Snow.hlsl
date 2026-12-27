// How the snow takes the light. Shared by Snow.shader and SnowMark.shader, so a pressed track has the colour of the snow around it.
#ifndef QUICK_TRICK_SNOW
#define QUICK_TRICK_SNOW

float Random(float2 cell)
{
    float3 p = frac(cell.xyx * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

// normal: of the surface. slope: of the small bumps, across and along the track. open: 1 under free sky, 0 deep in a crease.
half3 SnowColour(float3 at, half3 normal, half2 slope, half open)
{
    normal = normalize(normal);
    normal = normalize(half3(normal.x - slope.x * normal.y, normal.y, normal.z - slope.y * normal.y));

    Light sun = GetMainLight(TransformWorldToShadowCoord(at, false), at, half4(1, 1, 1, 1), true, false); // the one that lets shadows fade out with distance
    half facing = saturate((dot(normal, sun.direction) + _Soft) / (1 + _Soft)); // light goes a little into snow, so its dark side is not dark
    half3 light = sun.color * (facing * sun.shadowAttenuation) + SampleSH(normal) * lerp(0.6, 1, open);
    half3 colour = lerp(_Crease.rgb, _Snow.rgb, open) * light;

    float3 toCamera = GetCameraPositionWS() - at;
    float away = length(toCamera);
    half edge = 1 - saturate(dot(normal, toCamera / away));
    colour += _Rim * edge * edge * edge * SampleSH(normal);

    // One grain in some hundred is a small mirror. Which one, changes as the camera moves.
    float2 grain = floor(at.xz * 45);
    half glint = step(0.985, Random(grain + 17)) * saturate(1 - abs(frac(Random(grain) + dot(toCamera / away, float3(3, 5, 4))) - 0.5) * 5);
    return colour + _Sparkle * glint * sun.shadowAttenuation * saturate(1 - away / _SparkleTo) * facing;
}

half2 ReliefSlope(half4 relief) { return (relief.rg * 2 - 1) * _Strength; }

#endif
