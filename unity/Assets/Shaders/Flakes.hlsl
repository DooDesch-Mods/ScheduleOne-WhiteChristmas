#ifndef WC_FLAKES_INCLUDED
#define WC_FLAKES_INCLUDED

#include "Air.hlsl"

CBUFFER_START(UnityPerMaterial)
float _Size;
float4 _BoxScale;
float _Share;
CBUFFER_END

// position = random 0..1 per flake, uv = corner -1..1
struct A { float3 seed : POSITION; float2 corner : TEXCOORD0; };
struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; };

V Vert(A v)
{
    V o = (V)0;
    // All corners in one spot outside the picture: nothing to draw.
    o.pos = float4(2, 2, 2, 1);
    if (frac(v.seed.x * 13.7 + v.seed.z * 7.1) > _Share) return o;

    float3 box = _WC_FlakeBox.xyz * _BoxScale.xyz, cam = _WorldSpaceCameraPos;
    float3 rel = WC_FlakeAt(v.seed, box, cam), ws = cam + rel;
    float a = saturate((0.5 - max(abs(rel.x) / box.x, abs(rel.z) / box.z)) * 6);
    a *= saturate((length(rel) - max(_WC_FlakeHole, 0.35)) * 2.5);
    // Nothing falls under a roof or into the ground.
    a *= step(WC_Sky(ws.xz) + 0.04, ws.y) * !WC_Indoors(ws);
    if (a <= 0) return o;

    float size = _Size * (0.6 + 0.8 * frac(v.seed.y * 31.7));
    ws += (UNITY_MATRIX_V[0].xyz * v.corner.x + UNITY_MATRIX_V[1].xyz * v.corner.y) * size;
    o.pos = TransformWorldToHClip(ws);
    o.uv = v.corner;
    float3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
    o.colour = half4(light * 1.05 + 0.02, a * 0.9);
    return o;
}

// The colour of a pixel. As see-through as a soft dot, in a pattern of whole and missing pixels.
half3 WC_Flake(V i)
{
    half a = saturate(i.colour.a * 1.2 * smoothstep(1.0, 0.45, length(i.uv)));
    float pattern = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715))));
    clip(a - max(pattern, 0.01));
    return i.colour.rgb;
}

#endif
