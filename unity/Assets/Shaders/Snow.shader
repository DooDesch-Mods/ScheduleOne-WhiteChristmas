// The snow surface: a grid that lies on the captured height map and writes into the deferred G-buffer,
// so street lamps, headlights, shadows and SSAO reach it like any other surface of the game.
Shader "WhiteChristmas/Snow"
{
    Properties
    {
        _Fresh ("Fresh snow", Color) = (0.86, 0.90, 0.97, 1)
        _Packed ("Packed snow", Color) = (0.60, 0.67, 0.78, 1)
        _Slush ("Road slush", Color) = (0.42, 0.42, 0.44, 1)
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
                float2 g = WC_Ground(ws.xz);
                ws.y = g.x + WC_Thickness(ws.xz, g.y, WC_Pressed(ws.xz)) + v.positionOS.y * 0.25;
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            FragmentOutput Frag(Varyings i)
            {
                float2 xz = i.positionWS.xz;
                float2 g = WC_Ground(xz);
                float t = max(WC_GroundTexel(xz), 0.06);

                float hl = WC_Ground(xz - float2(t, 0)).x, hr = WC_Ground(xz + float2(t, 0)).x;
                float hd = WC_Ground(xz - float2(0, t)).x, hu = WC_Ground(xz + float2(0, t)).x;
                float top = max(max(hl, hr), max(hd, hu)), low = min(min(hl, hr), min(hd, hu));

                // A wall or roof edge runs through here: the interpolated grid would hang between both levels.
                clip(max(0.3, t * 3.0) - (top - low));
                clip(0.35 - abs(i.positionWS.y - g.x));

                float2 pressed = WC_Pressed(xz);
                float thick = WC_Thickness(xz, g.y, pressed);
                clip(thick - 0.004);

                // Coarse shape from the ground, fine shape from tracks and drifts.
                float3 n = float3((hl - hr) / (2 * t), 1, (hd - hu) / (2 * t));
                float s = max(_WC_Texel.z, 0.03);
                float tl = WC_Thickness(xz - float2(s, 0), g.y, WC_Pressed(xz - float2(s, 0)));
                float tr = WC_Thickness(xz + float2(s, 0), g.y, WC_Pressed(xz + float2(s, 0)));
                float td = WC_Thickness(xz - float2(0, s), g.y, WC_Pressed(xz - float2(0, s)));
                float tu = WC_Thickness(xz + float2(0, s), g.y, WC_Pressed(xz + float2(0, s)));
                n.x += (tl - tr) / (2 * s);
                n.z += (td - tu) / (2 * s);

                float dist = distance(_WorldSpaceCameraPos, i.positionWS);
                float nearFade = saturate(1 - dist / 25.0);
                float2 grain = float2(WC_Noise(xz * 38.0), WC_Noise(xz * 38.0 + 91.7)) - 0.5;
                n.xz += grain * 0.35 * nearFade;
                n = normalize(n);

                float press = saturate(pressed.x);
                half3 albedo = lerp(_Fresh.rgb, _Packed.rgb, smoothstep(0.1, 0.8, press));
                albedo = lerp(albedo, _Slush.rgb, saturate(g.y) * smoothstep(0.55, 0.95, press) * 0.8);
                albedo *= 0.94 + 0.08 * WC_Drift(xz * 0.7);
                // Thin snow lets a hint of the ground through.
                albedo *= lerp(0.8, 1.0, saturate(thick / 0.03));

                half smoothness = lerp(0.22, 0.5, press * saturate(g.y));

                // Glitter: rare cells tilt towards a random direction and act as mirrors for every light in the scene.
                float2 cell = floor(xz * 90.0);
                float r = WC_Hash(cell);
                float sparkle = step(0.985, r) * saturate(1 - dist / 14.0) * (1 - press);
                float2 tilt = float2(WC_Hash(cell + 3.1), WC_Hash(cell + 7.7)) - 0.5;
                n = normalize(n + float3(tilt.x, 0, tilt.y) * 1.3 * sparkle);
                smoothness = lerp(smoothness, 0.93, sparkle);

                half occlusion = 1 - 0.45 * press * (1 - saturate(g.y));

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
