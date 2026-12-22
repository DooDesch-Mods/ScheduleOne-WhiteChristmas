// The game's firs with snow on every branch that faces the sky. Draws both the map's instanced trees and single ones.
Shader "WhiteChristmas/Fir"
{
    Properties
    {
        _BaseMap ("Branches and bark", 2D) = "white" {}
        _Needles ("Needles", Color) = (0.17, 0.33, 0.20, 1)
        _Bark ("Bark", Color) = (0.42, 0.36, 0.33, 1)
        _SnowColor ("Snow", Color) = (0.86, 0.90, 0.97, 1)
        _Cutoff ("Cutoff", Range(0, 1)) = 0.3
        _Load ("Snow load", Range(0, 1)) = 0.55
        _Sway ("Sway", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "UniversalMaterialType" = "Lit" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_local _ WC_INSTANCED
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Noise.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
        half4 _Needles;
        half4 _Bark;
        half4 _SnowColor;
        float _Cutoff;
        float _Load;
        float _Sway;
        CBUFFER_END
        float _WC_Amount;

        #ifdef WC_INSTANCED
        StructuredBuffer<float4x4> _Instance;
        #endif

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            uint id : SV_InstanceID;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
            float height : TEXCOORD3;
        };

        float4x4 Placement(uint id)
        {
            #ifdef WC_INSTANCED
            return _Instance[id];
            #else
            return GetObjectToWorldMatrix();
            #endif
        }

        Varyings Shape(Attributes v)
        {
            Varyings o;
            float4x4 m = Placement(v.id);
            float3 root = float3(m._m03, m._m13, m._m23);
            float3 ws = mul(m, float4(v.positionOS, 1)).xyz;
            float up = max(ws.y - root.y, 0);
            float out_ = length(ws.xz - root.xz);
            float t = _Time.y;
            float phase = dot(root.xz, float2(0.13, 0.17));
            float2 sway = float2(sin(t * 0.7 + phase), sin(t * 0.53 + phase * 1.7)) * up * up * 0.0006;
            float flutter = sin(t * 1.9 + dot(ws.xz, float2(1.3, 0.9))) * out_ * 0.012;
            // The load of snow bends the branches down.
            ws.xz += sway * _Sway;
            ws.y += flutter * _Sway - out_ * out_ * 0.012 * _Load * saturate(_WC_Amount);
            o.positionWS = ws;
            o.normalWS = normalize(mul((float3x3)m, v.normalOS));
            o.uv = v.uv;
            o.height = up;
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
                bool needles = frac(i.uv.x) > 0.667;
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 face = normalize(cross(ddy(i.positionWS), ddx(i.positionWS)));
                if (dot(face, view) < 0) face = -face;

                // Snow lies where the side one looks at faces the sky, in clumps, and thicker than the bare twigs.
                float clumps = WC_Noise(WC_Turn(i.positionWS.xz) * 2.3 + i.positionWS.y * 0.7) + 0.5 * WC_Noise(i.positionWS.xz * 7.1 + i.positionWS.y * 3);
                float lies = needles ? smoothstep(0.02, 0.4, face.y * 1.1 + clumps * 0.55 - (1 - _Load) * 0.6) : smoothstep(0.55, 0.8, face.y);
                lies *= saturate(_WC_Amount);
                if (needles) clip(tex.a - lerp(_Cutoff, _Cutoff * 0.35, lies));

                half3 albedo = needles ? _Needles.rgb * (tex.rgb * 1.6) * (0.75 + 0.5 * saturate(i.height / 12)) : _Bark.rgb * tex.rgb;
                albedo = lerp(albedo, WC_Tone(_SnowColor.rgb) * (0.85 + 0.25 * tex.g), lies * (needles ? 0.96 : 0.9));

                // Needles keep the mesh's round normals; flat faces would flicker as cards.
                float3 n = normalize(lerp(normalize(i.normalWS), float3(face.x * 0.5, 1, face.z * 0.5), lies * 0.6));
                if (!needles && dot(n, view) < 0) n = -n;

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = view;
                inputData.bakedGI = SampleSH(n);
                inputData.shadowMask = half4(1, 1, 1, 1);
                BRDFData brdf;
                half alpha = 1, smoothness = lerp(0.12, 0.25, lies);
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
