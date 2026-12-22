// The snow surface: a grid that lies on the captured height map and writes into the deferred G-buffer,
// so street lamps, headlights, shadows and SSAO reach it like any other surface of the game.
// Near the camera a second layer carries the lower ground on under walls and overhangs.
Shader "WhiteChristmas/Snow"
{
    Properties
    {
        _Fresh ("Fresh snow", Color) = (0.86, 0.90, 0.97, 1)
        _Packed ("Packed snow", Color) = (0.66, 0.73, 0.84, 1)
        _Slush ("Road slush", Color) = (0.42, 0.42, 0.44, 1)
        _Layer ("0 open surface, 1 under edges", Float) = 0
        _HasLow ("1 when layer 1 is drawn too", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+20" "UniversalMaterialType" = "Lit" }

        Pass
        {
            Name "GBuffer"
            Tags { "LightMode" = "UniversalGBuffer" }
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityGBuffer.hlsl"
            #include "SnowField.hlsl"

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

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(float3(v.positionOS.x, 0, v.positionOS.z));
                float2 g = WC_Base(ws.xz, _Layer);
                // Where the snow runs out the sheet dips below the ground, so its border is the line where both meet.
                ws.y = g.x + WC_Thickness(ws.xz, g.y, WC_Pressed(ws.xz), _Layer) - 0.004 + v.positionOS.y * 0.25;
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            FragmentOutput Frag(Varyings i)
            {
                float2 xz = i.positionWS.xz;
                float dist = distance(_WorldSpaceCameraPos, i.positionWS);
                float2 g = WC_Base(xz, _Layer);
                float t = max(WC_GroundTexel(xz), 0.06);

                float hl = WC_Base(xz - float2(t, 0), _Layer).x, hr = WC_Base(xz + float2(t, 0), _Layer).x;
                float hd = WC_Base(xz - float2(0, t), _Layer).x, hu = WC_Base(xz + float2(0, t), _Layer).x;
                float top = max(max(hl, hr), max(hd, hu)), low = min(min(hl, hr), min(hd, hu));
                float3 pressed = WC_Pressed(xz);
                float thick = WC_Thickness(xz, g.y, pressed, _Layer);

                if (_Layer > 0.5)
                {
                    // Under covers, and a strip in the open next to them; everywhere else layer 0 is the surface.
                    float covered = SAMPLE_TEXTURE2D_LOD(_WC_LowNear, sampler_point_clamp_wc, (xz - _WC_NearRect.xy) * _WC_NearRect.w, 0).z;
                    clip(covered > 0 ? WC_COVERED_MAX - covered : 0.25 - WC_Edge(xz).z);
                    clip(max(0.3, t * 3.0) - (top - low));
                    clip(0.12 - abs(i.positionWS.y - g.x - thick));
                }
                else
                {
                    // A wall or roof edge runs through here: the interpolated grid would hang between both levels.
                    clip(max(0.3, t * 3.0) - (top - low));
                    clip((_HasLow > 0.5 ? 0.09 : 0.35) - abs(i.positionWS.y - g.x - thick));
                }
                clip(thick - 0.003);
                // Thin snow breaks up into grains, so it has no hard border.
                float grains = WC_Hash(floor(WC_Turn(xz) * lerp(140, 30, saturate(dist / 20))));
                clip(thick - 0.003 - grains * 0.011 * saturate(_WC_Amount));

                // Coarse shape from the ground, fine shape from tracks and drifts.
                float3 n = float3((hl - hr) / (2 * t), 1, (hd - hu) / (2 * t));
                float s = lerp(max(_WC_Texel.z, 0.015), 0.09, saturate(dist / 25.0));
                float tl = WC_Thickness(xz - float2(s, 0), g.y, WC_Pressed(xz - float2(s, 0)), _Layer);
                float tr = WC_Thickness(xz + float2(s, 0), g.y, WC_Pressed(xz + float2(s, 0)), _Layer);
                float td = WC_Thickness(xz - float2(0, s), g.y, WC_Pressed(xz - float2(0, s)), _Layer);
                float tu = WC_Thickness(xz + float2(0, s), g.y, WC_Pressed(xz + float2(0, s)), _Layer);
                n.x += clamp((tl - tr) / (2 * s), -2, 2);
                n.z += clamp((td - tu) / (2 * s), -2, 2);

                float grainFade = saturate(1 - dist / 18.0);
                float2 q = WC_Turn(xz);
                float2 grain = float2(WC_Noise(q * 23.0), WC_Noise(q * 23.0 + 91.7)) * 0.10
                             + float2(WC_Noise(q * 61.0 + 7.1), WC_Noise(q * 61.0 + 33.3)) * 0.14 * saturate(1 - dist / 7.0);
                n.xz += grain * grainFade;
                n = normalize(n);

                float press = saturate(pressed.x);
                float melted = saturate(WC_Edge(xz).y * 1.6);
                half3 albedo = lerp(_Fresh.rgb, _Packed.rgb, smoothstep(0.1, 0.8, press));
                albedo = lerp(albedo, _Slush.rgb, saturate(g.y) * smoothstep(0.55, 0.95, press) * 0.8);
                albedo *= 0.93 + 0.1 * WC_Drift(xz * 0.6 + 40);
                // Wet, grey snow around whatever is warm.
                albedo *= lerp(1, half3(0.62, 0.66, 0.72), melted);
                // Thin snow lets a hint of the ground through.
                albedo *= lerp(0.8, 1.0, saturate(thick / 0.03));

                half smoothness = lerp(lerp(0.2, 0.5, press * saturate(g.y)), 0.75, melted);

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
                return BRDFDataToGbuffer(brdf, inputData, smoothness, gi, occlusion);
            }
            ENDHLSL
        }
    }
}
