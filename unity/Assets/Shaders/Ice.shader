// Frozen water: clear blue ice with cracks at two depths, trapped bubbles, frost and thin blown snow.
Shader "WhiteChristmas/Ice"
{
    Properties
    {
        _Deep ("Deep ice", Color) = (0.035, 0.11, 0.17, 1)
        _Clear ("Clear ice", Color) = (0.16, 0.36, 0.46, 1)
        _White ("Frost", Color) = (0.80, 0.88, 0.95, 1)
        _Scale ("Size of the plates", Float) = 1
        _Snow ("Blown snow", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+10" "UniversalMaterialType" = "Lit" }

        Pass
        {
            Name "GBuffer"
            Tags { "LightMode" = "UniversalGBuffer" }
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityGBuffer.hlsl"
            // It takes its normals from small differences, and there is little ice.
            #define WC_NOISE_COUNTED
            #include "Noise.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Deep;
            half4 _Clear;
            half4 _White;
            float _Scale;
            float _Snow;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            float Blown(float2 p)
            {
                float2 q = WC_Turn(p);
                float2 warp = float2(WC_Noise(q * 0.11), WC_Noise(q * 0.11 + 17));
                return WC_Noise(q * float2(0.05, 0.16) + warp) + 0.45 * WC_Noise(q * float2(0.3, 0.9) + warp * 3) + 0.15 * WC_Noise(q * 2.9);
            }

            FragmentOutput Frag(Varyings i)
            {
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float dist = distance(_WorldSpaceCameraPos, i.positionWS);
                float2 p = i.positionWS.xz * _Scale;
                // How far the look into the ice slides sideways per metre of depth.
                float2 slide = -view.xz / max(abs(view.y), 0.25) * _Scale;
                float px = max(fwidth(p.x) + fwidth(p.y), 0.0001);

                float2 bend = float2(WC_Noise(p * 0.6), WC_Noise(p * 0.6 + 9)) * 0.5;
                // Large floes, bent by a wide warp so that no honeycomb shows from above.
                float2 wide = float2(WC_Noise(p * 0.035), WC_Noise(p * 0.035 + 61)) * 16 + float2(WC_Noise(p * 0.12 + 5), WC_Noise(p * 0.12 + 33)) * 4;
                float2 plate = WC_Cracks((p + bend + wide) * 0.11 * float2(1, 1.35));
                float2 fine = WC_Cracks((p + bend * 0.6 + 40) * 0.7);
                float2 inner = WC_Cracks((p + slide * 0.35 + bend + 90) * 0.33);

                float wPlate = 0.004 + px * 0.13, wFine = 0.006 + px * 0.7;
                float crack = (1 - smoothstep(wPlate * 0.5, wPlate * 2, plate.x)) * (0.35 + 0.55 * saturate(1 - dist / 70)) * saturate(0.75 + WC_Noise(p * 0.07 + 80) * 1.6);
                crack = max(crack, (1 - smoothstep(wFine * 0.4, wFine * 1.6, fine.x)) * step(0.45, WC_Hash(floor(p * 0.21) + fine.y * 99)) * 0.55 * saturate(1 - dist / 60));
                float veil = exp(-inner.x * 16) * 0.35 * saturate(1 - dist / 80);

                float depth = 0.5 + 0.5 * WC_Noise(p * 0.09 + 3) + 0.25 * WC_Noise(p * 0.43);
                half3 albedo = lerp(_Deep.rgb, _Clear.rgb, saturate(depth * 0.8 + (plate.y - 0.5) * 0.35));

                // Bubbles frozen in on their way up.
                float2 bp = (p + slide * 0.18) * 3.1, bc = floor(bp);
                float2 bo = WC_Hash2(bc) * 0.6 + 0.2;
                float bubble = step(0.72, WC_Hash(bc + 5)) * (1 - smoothstep(0.04, 0.05 + 0.1 * WC_Hash(bc + 8), length(bp - bc - bo))) * saturate(1 - dist / 16);
                albedo = lerp(albedo, _White.rgb, saturate(veil + bubble * 0.35));

                float frost = saturate(WC_Noise(p * 0.35 + 70) * 1.2 + WC_Noise(p * 1.7) * 0.4 - 0.1) * 0.45;
                float snow = smoothstep(0.25 - _Snow * 0.45, 0.5 - _Snow * 0.35, Blown(i.positionWS.xz));
                albedo = lerp(albedo, _White.rgb, saturate(max(crack, frost) * 0.85));
                albedo = lerp(albedo, WC_Tone(half3(0.86, 0.90, 0.97)), snow);

                float3 n = normalize(i.normalWS);
                if (n.y < 0) n = -n;
                float2 wobble = float2(WC_Noise(p * 0.8), WC_Noise(p * 0.8 + 21)) * 0.03 + float2(WC_Noise(p * 9), WC_Noise(p * 9 + 21)) * lerp(0.015, 0.12, snow) * saturate(1 - dist / 20);
                n = normalize(n + float3(wobble.x, 0, wobble.y));
                half smoothness = lerp(lerp(0.93, 0.55, saturate(frost * 1.6 + crack)), 0.2, snow);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = view;
                inputData.bakedGI = SampleSH(n);
                inputData.shadowMask = half4(1, 1, 1, 1);

                BRDFData brdf;
                half alpha = 1;
                InitializeBRDFData(albedo, 0, half3(0.04, 0.04, 0.04), smoothness, alpha, brdf);
                half3 gi = GlobalIllumination(brdf, inputData.bakedGI, 1, i.positionWS, n, view);
                return BRDFDataToGbuffer(brdf, inputData, smoothness, gi, 1);
            }
            ENDHLSL
        }
    }
}
