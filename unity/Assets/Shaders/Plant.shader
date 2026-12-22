// The game's grass and shrubs with snow on them.
Shader "WhiteChristmas/Plant"
{
    Properties
    {
        _BaseMap ("Leaves", 2D) = "white" {}
        _BaseColor ("Colour", Color) = (0.21, 0.26, 0.17, 1)
        _SnowColor ("Snow", Color) = (0.86, 0.90, 0.97, 1)
        _Cutoff ("Cutoff", Range(0, 1)) = 0.5
        _Blades ("1 for grass, 0 for leaves", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "UniversalMaterialType" = "Lit" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "SnowField.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        half4 _SnowColor;
        float _Cutoff;
        float _Blades;
        CBUFFER_END

        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; };

        Varyings Shape(Attributes v)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(v);
            float3 ws = TransformObjectToWorld(v.positionOS);
            // Blades bend at the tip, leaves only shiver.
            float bend = _Blades > 0.5 ? saturate(v.uv.y) * 0.035 : 0.008;
            ws.xz += float2(sin(_Time.y * 1.7 + ws.x * 1.3 + ws.z), cos(_Time.y * 1.3 + ws.z * 1.7)) * bend;
            o.positionWS = ws;
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.uv = v.uv;
            o.positionCS = TransformWorldToHClip(ws);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "GBuffer"
            Tags { "LightMode" = "UniversalGBuffer" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Shape
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityGBuffer.hlsl"

            FragmentOutput Frag(Varyings i)
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                clip(tex.a - _Cutoff);
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 face = normalize(cross(ddy(i.positionWS), ddx(i.positionWS)));
                if (dot(face, view) < 0) face = -face;
                float clumps = WC_Noise(WC_Turn(i.positionWS.xz) * 4.0 + i.positionWS.y * 2.0) + 0.5 * WC_Noise(i.positionWS.xz * 19.0 + i.positionWS.y * 9.0);
                float above = i.positionWS.y - WC_Ground(i.positionWS.xz).x;
                // Leaves carry a cap each; between blades the snow sits deep down and rimes the tips.
                float lies = _Blades > 0.5
                    ? max(1 - smoothstep(0.17, 0.3, above + clumps * 0.12), smoothstep(0.26, 0.42, above + clumps * 0.13)) * 0.94
                    : smoothstep(0.12, 0.42, face.y * 0.75 + clumps * 0.4 + saturate(above * 0.25));
                lies *= saturate(_WC_Amount) * (WC_Open(i.positionWS + float3(0, 0.6, 0)) ? 1 : 0);
                half3 albedo = lerp(_BaseColor.rgb * tex.rgb, WC_Tone(_SnowColor.rgb), lies * 0.95);
                float3 n = normalize(i.normalWS);
                n = normalize(lerp(n, float3(face.x * 0.4, 1, face.z * 0.4), max(lies * 0.7, _Blades * 0.8)));

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = view;
                inputData.bakedGI = SampleSH(n);
                inputData.shadowMask = half4(1, 1, 1, 1);
                BRDFData brdf;
                half alpha = 1, smoothness = 0.15;
                InitializeBRDFData(albedo, 0, half3(0, 0, 0), smoothness, alpha, brdf);
                half3 gi = GlobalIllumination(brdf, inputData.bakedGI, 1, i.positionWS, n, view);
                return BRDFDataToGbuffer(brdf, inputData, smoothness, gi, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Varyings ShadowVert(Attributes v)
            {
                Varyings o = Shape(v);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 ShadowFrag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
