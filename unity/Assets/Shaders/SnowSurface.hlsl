#ifndef WC_SNOWSURFACE_INCLUDED
#define WC_SNOWSURFACE_INCLUDED

// The sheet of snow on the ground: placing the grid and shading it. Shared by the solid part and its soft border.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityGBuffer.hlsl"
#include "SnowField.hlsl"

#define WC_SOLID 0.018 // m of thickness from which the snow is opaque

CBUFFER_START(UnityPerMaterial)
half4 _Fresh;
half4 _Packed;
half4 _Slush;
float _Layer;
float _HasLow;
CBUFFER_END

struct Attributes
{
    float3 positionOS : POSITION; // xz on the unit tile, y = -1 on the skirt that hides cracks between tile sizes
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
};

// 0 within 70 m of the camera, 0.7 m from 270 m on.
float WC_FarOff(float dist) { return saturate((dist - 70) / 200) * 0.7; }

Varyings Vert(Attributes v)
{
    Varyings o;
    float3 ws = TransformObjectToWorld(float3(v.positionOS.x, 0, v.positionOS.z));
    float2 g = WC_Base(ws.xz, _Layer);
    // Where the snow runs out the sheet dips below the ground, so its border is the line where both meet.
    ws.y = g.x + WC_Thickness(ws.xz, g.y, WC_Pressed(ws.xz), _Layer) - 0.004 + v.positionOS.y * 0.25;
    // Below the open snow the lower sheet sinks, so that its end stays hidden and a low view meets no gap.
    if (_Layer > 0.5) ws.y -= 0.035 * (1 - WC_Deck(ws.xz, 0.18));
    // The terrain is drawn coarser there as well, so the sheet rises a little above it.
    ws.y += WC_FarOff(distance(_WorldSpaceCameraPos, ws)) * 0.4;
    o.positionWS = ws;
    o.positionCS = TransformWorldToHClip(ws);
    return o;
}

// False where this pass draws nothing: the snow there is not between least and most metres thick, or belongs to another
// layer. Close to the camera four passes lie on top of each other, so each has to find that out before the costly part.
bool Shade(Varyings i, float least, float most, out float thick, out FragmentOutput result)
{
    result = (FragmentOutput)0;
    thick = 0;
    float2 xz = i.positionWS.xz;
    float dist = distance(_WorldSpaceCameraPos, i.positionWS);

    [branch] if (_Layer > 0.5)
    {
        // Only below decks; the strip next to them hides where layer 0 climbs up to the deck.
        float close_ = WC_Deck(xz, 0.18);
        if (max(close_, WC_Deck(xz, WC_STRIP)) < 0.02) return false;
        // Further out it lies on open ground and has to end before a drop like the snow above it.
        if (max(close_, WC_Edge(xz).x - WC_LIP) < 0) return false;
    }
    float2 g = WC_Base(xz, _Layer);
    float t = max(WC_GroundTexel(xz), 0.06);
    float hl = WC_Base(xz - float2(t, 0), _Layer).x, hr = WC_Base(xz + float2(t, 0), _Layer).x;
    float hd = WC_Base(xz - float2(0, t), _Layer).x, hu = WC_Base(xz + float2(0, t), _Layer).x;
    float top = max(max(hl, hr), max(hd, hu)), low = min(min(hl, hr), min(hd, hu));
    // A step in the ground runs through here: the interpolated grid would hang between both levels.
    if (max(0.3, t * 3.0) < top - low) return false;

    float3 pressed = WC_Pressed(xz);
    float drift = WC_Drift(xz);
    thick = WC_Thickness(xz, g.y, pressed, _Layer, drift);
    float r = 0.28;
    float4 wide = float4(WC_Base(xz - float2(r, 0), _Layer).x, WC_Base(xz + float2(r, 0), _Layer).x, WC_Base(xz - float2(0, r), _Layer).x, WC_Base(xz + float2(0, r), _Layer).x);
    // Over a kerb the sheet may slope down; at a bridge or a wall it has to stay on its level.
    float drop = max(max(wide.x, wide.y), max(wide.z, wide.w)) - min(min(wide.x, wide.y), min(wide.z, wide.w));
    // Far away the grid is metres wide and cuts through hills.
    if ((drop > 0.45 && (_HasLow > 0.5 || _Layer > 0.5) ? 0.09 : 0.35 + WC_FarOff(dist)) < abs(i.positionWS.y - g.x - thick)) return false;

    // Snow slides off steep banks. A step rises on one side only and is none.
    float2 before = (g.x - wide.xz) / r, after = (wide.yw - g.x) / r;
    float steep = length(min(abs(before), abs(after)) * step(0, before * after)) + WC_Noise(xz * 2.3) * 0.3 + WC_Noise(xz * 9.0) * 0.15;
    thick *= 1 - smoothstep(0.85, 1.15, steep);
    if (thick < least || thick > most) return false;

    // Coarse shape from the ground, fine shape from tracks and drifts.
    float3 n = float3((hl - hr) / (2 * t), 1, (hd - hu) / (2 * t));
    // How the drifts rise per metre, taken over one texel of the noise in the dunes, which keeps the slope smooth.
    float2 rise = (float2(WC_Drift(xz + float2(0.15, 0)), WC_Drift(xz + float2(0, 0.15))) - drift) / 0.15;
    [branch] if (dist < 90)
    {
        float s = lerp(max(_WC_Texel.z, 0.015), 0.09, saturate(dist / 25.0));
        float2 x = float2(s, 0), z = float2(0, s);
        float tl = WC_Thickness(xz - x, g.y, WC_Pressed(xz - x), _Layer, saturate(drift - rise.x * s));
        float tr = WC_Thickness(xz + x, g.y, WC_Pressed(xz + x), _Layer, saturate(drift + rise.x * s));
        float td = WC_Thickness(xz - z, g.y, WC_Pressed(xz - z), _Layer, saturate(drift - rise.y * s));
        float tu = WC_Thickness(xz + z, g.y, WC_Pressed(xz + z), _Layer, saturate(drift + rise.y * s));
        n.x += clamp((tl - tr) / (2 * s), -2, 2);
        n.z += clamp((td - tu) / (2 * s), -2, 2);
    }
    else n.xz -= rise * lerp(_WC_Depth.x, _WC_Depth.y, saturate(g.y)) * 0.8 * _WC_Amount;

    float2 q = WC_Turn(xz);
    [branch] if (dist < 18)
    {
        float2 grain = float2(WC_Noise(q * 23.0), WC_Noise(q * 23.0 + 91.7)) * 0.10
                     + float2(WC_Noise(q * 61.0 + 7.1), WC_Noise(q * 61.0 + 33.3)) * 0.14 * saturate(1 - dist / 7.0);
        n.xz += grain * saturate(1 - dist / 18.0);
    }
    n = normalize(n);

    float press = saturate(pressed.x);
    float melted = saturate(WC_Edge(xz).y * 1.6);
    half3 albedo = lerp(_Fresh.rgb, _Packed.rgb, smoothstep(0.1, 0.8, press));
    albedo = lerp(albedo, _Slush.rgb, saturate(g.y) * smoothstep(0.55, 0.95, press) * 0.8);
    albedo *= 0.98 + 0.06 * WC_Noise(q * 0.17 + 40);
    float yellow = _Layer < 0.5 && _WC_YellowCount > 0 ? WC_Yellow(xz) : 0;
    albedo = lerp(albedo, lerp(half3(0.90, 0.83, 0.42), half3(0.72, 0.52, 0.10), smoothstep(0.45, 1, yellow)), saturate(yellow * 1.5) * 0.92);
    // Wet, grey snow around whatever is warm.
    albedo *= lerp(1, half3(0.62, 0.66, 0.72), melted);
    // Thin snow lets a hint of the ground through.
    albedo *= lerp(0.88, 1.0, saturate(thick / 0.03));

    albedo = WC_Tone(albedo);

    half smoothness = lerp(lerp(0.2, 0.5, press * saturate(g.y)), 0.75, max(melted, yellow * 0.7));

    // Glitter: rare cells tilt towards a random direction and act as mirrors for every light in the scene.
    float2 cell = floor(q * 90.0);
    float sparkle = step(0.988, WC_Hash(cell)) * saturate(1 - dist / 14.0) * (1 - press);
    float2 tilt = WC_Hash2(cell + 3) - 0.5;
    n = normalize(n + float3(tilt.x, 0, tilt.y) * 1.3 * sparkle);
    smoothness = lerp(smoothness, 0.93, sparkle);

    half occlusion = 1 - 0.5 * press * (1 - 0.6 * saturate(g.y));

    InputData inputData = (InputData)0;
    inputData.positionWS = i.positionWS;
    inputData.positionCS = i.positionCS;
    inputData.normalWS = n;
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
    inputData.bakedGI = SampleSH(n);
    inputData.shadowMask = half4(1, 1, 1, 1);

    BRDFData brdf;
    half alpha = 1;
    InitializeBRDFData(albedo, 0, half3(0, 0, 0), smoothness, alpha, brdf);
    half3 gi = GlobalIllumination(brdf, inputData.bakedGI, occlusion, i.positionWS, n, inputData.viewDirectionWS);
    // Light that travels through the snow, strongest on the walls of a track.
    gi += inputData.bakedGI * half3(0.05, 0.09, 0.16) * saturate(1 - n.y) * 2;
    result = BRDFDataToGbuffer(brdf, inputData, smoothness, gi, occlusion);
    return true;
}

#endif
