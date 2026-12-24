#ifndef WC_NOISE_INCLUDED
#define WC_NOISE_INCLUDED

float _WC_Dim; // share of its brightness snow gives up under a strong sun, 0..1; set by Snow/Glare.cs

// Snow colour that keeps its relief in full sun instead of burning out to plain white.
half3 WC_Tone(half3 snow) { return snow * (1 - _WC_Dim); }

// Integer hash: float hashes based on frac() repeat visibly at map coordinates.
float WC_Hash(float2 cell)
{
    uint2 q = uint2(int2(floor(cell))) * uint2(1597334677u, 3812015801u);
    uint n = (q.x ^ q.y) * 1597334677u;
    n ^= n >> 15; n *= 2246822519u; n ^= n >> 13;
    return n * (1.0 / 4294967295.0);
}

float2 WC_Hash2(float2 cell) { return float2(WC_Hash(cell), WC_Hash(cell + float2(4711, 917))); }

// Gradient noise, about -0.7..0.7, without the grid look of value noise. It repeats after WC_NOISE_CELLS cells, which
// Capture.shader needs to draw it into a texture once. Bed.cs counts the same on the processor.
#define WC_NOISE_CELLS 128
float WC_NoiseExact(float2 p)
{
    float2 i = floor(p), f = p - i;
    float2 u = f * f * f * (f * (f * 6 - 15) + 10);
    float v[4];
    [unroll] for (int k = 0; k < 4; k++)
    {
        float2 c = float2(k & 1, k >> 1);
        float2 at = i + c;
        at -= floor(at / WC_NOISE_CELLS) * WC_NOISE_CELLS;
        float a = WC_Hash(at) * 6.2831853;
        v[k] = dot(float2(cos(a), sin(a)), f - c);
    }
    return lerp(lerp(v[0], v[1], u.x), lerp(v[2], v[3], u.x), u.y);
}

// The same out of the texture, which is many times cheaper: the snow asks for dozens of values per pixel.
// Differences over less than a texel (1/16 cell) are too coarse for a normal.
#ifdef WC_NOISE_COUNTED
float WC_Noise(float2 p) { return WC_NoiseExact(p); }
#else
Texture2D<float> _WC_NoiseMap;
SamplerState sampler_linear_repeat_wc;
float WC_Noise(float2 p) { return _WC_NoiseMap.SampleLevel(sampler_linear_repeat_wc, p / WC_NOISE_CELLS, 0); }
#endif

// What the wind leaves on a car once it has blown off a share (0..1) of the snow: below 0 the spot is bare.
float WC_Left(float2 p, float share)
{
    // The noise gathers around 0; spread evenly, every bit of driving takes about the same amount.
    float even = smoothstep(-0.5, 0.5, WC_Noise(p * 2.1 + 5.0) * 0.8 + WC_Noise(p * 11.0) * 0.3);
    return even - lerp(-0.01, 1.01, share);
}

float2 WC_Turn(float2 p) { return float2(0.8 * p.x - 0.6 * p.y, 0.6 * p.x + 0.8 * p.y); }

// Distance to the nearest cell border (0 on a crack) and the cell's random value.
float2 WC_Cracks(float2 p)
{
    float2 i = floor(p), f = p - i, nearest = 0, toNearest = 0;
    float best = 8, id = 0;
    int x, y;
    [unroll] for (y = -1; y <= 1; y++) [unroll] for (x = -1; x <= 1; x++)
    {
        float2 g = float2(x, y), r = g + WC_Hash2(i + g) - f;
        float d = dot(r, r);
        if (d < best) { best = d; nearest = g; toNearest = r; id = WC_Hash(i + g + 31); }
    }
    float border = 8;
    [unroll] for (y = -2; y <= 2; y++) [unroll] for (x = -2; x <= 2; x++)
    {
        float2 g = nearest + float2(x, y), r = g + WC_Hash2(i + g) - f, d = r - toNearest;
        if (dot(d, d) > 0.0001) border = min(border, dot(0.5 * (toNearest + r), normalize(d)));
    }
    return float2(border, id);
}

#endif
