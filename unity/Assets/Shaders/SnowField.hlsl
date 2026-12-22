#ifndef WC_SNOWFIELD_INCLUDED
#define WC_SNOWFIELD_INCLUDED

// Globals set by the mod (Snow/SnowField.cs). Rects are (originX, originZ, size, 1/size) in world metres.
TEXTURE2D(_WC_HeightFar);
TEXTURE2D(_WC_HeightNear);
TEXTURE2D(_WC_Track);
SAMPLER(sampler_linear_clamp_wc);
SAMPLER(sampler_point_clamp_wc);

float4 _WC_FarRect;
float4 _WC_NearRect;
float4 _WC_TrackRect;
float4 _WC_Texel;      // far texel in m, near texel in m, track texel in m, 1 when the near map is valid
float4 _WC_Depth;      // snow depth on ground, on roads, berm height, unused
float _WC_Amount;      // 0 no snow .. 1 full depth

#define WC_SAMPLE(tex, uv) SAMPLE_TEXTURE2D_LOD(tex, sampler_linear_clamp_wc, uv, 0)

bool WC_Inside(float4 rect, float2 xz, float margin)
{
    float2 p = xz - rect.xy;
    return all(p > margin) && all(p < rect.z - margin);
}

// x = height of the open-sky surface, y = 1 on roads
float2 WC_Ground(float2 xz)
{
    if (_WC_Texel.w > 0.5 && WC_Inside(_WC_NearRect, xz, 1.0))
        return WC_SAMPLE(_WC_HeightNear, (xz - _WC_NearRect.xy) * _WC_NearRect.w).xy;
    return WC_SAMPLE(_WC_HeightFar, (xz - _WC_FarRect.xy) * _WC_FarRect.w).xy;
}

float WC_GroundTexel(float2 xz)
{
    return (_WC_Texel.w > 0.5 && WC_Inside(_WC_NearRect, xz, 1.0)) ? _WC_Texel.y : _WC_Texel.x;
}

// x = pressed down 0..1, y = pushed-up rim 0..1
float2 WC_Pressed(float2 xz)
{
    if (!WC_Inside(_WC_TrackRect, xz, 0.5)) return 0;
    float2 p = (xz - _WC_TrackRect.xy) * _WC_TrackRect.w;
    float2 e = min(p, 1 - p);
    float fade = saturate(min(e.x, e.y) * 12.0);
    return WC_SAMPLE(_WC_Track, p).xy * fade;
}

float WC_Hash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float WC_Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(WC_Hash(i), WC_Hash(i + float2(1, 0)), f.x),
                lerp(WC_Hash(i + float2(0, 1)), WC_Hash(i + float2(1, 1)), f.x), f.y);
}

float WC_Drift(float2 xz)
{
    return WC_Noise(xz * 0.35) * 0.6 + WC_Noise(xz * 1.1 + 17.0) * 0.3 + WC_Noise(xz * 3.1 + 5.0) * 0.1;
}

// Snow thickness above the open-sky surface.
float WC_Thickness(float2 xz, float road, float2 pressed)
{
    float depth = lerp(_WC_Depth.x, _WC_Depth.y, saturate(road));
    depth *= 0.65 + 0.7 * WC_Drift(xz);
    float t = depth * (1 - pressed.x) + _WC_Depth.z * pressed.y * (1 - pressed.x);
    return t * _WC_Amount;
}

#endif
