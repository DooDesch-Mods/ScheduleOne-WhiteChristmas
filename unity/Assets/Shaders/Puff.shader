// Snow dust, breath and crumbs: particles that take the light of the scene instead of glowing at night. No two look the
// same: soft ones are torn clouds that fray out with age, hard ones are splinters.
Shader "WhiteChristmas/Puff"
{
    Properties
    {
        _Hard ("0 = cloud, above = splinter", Range(0, 0.95)) = 0
        _Lift ("Light it always gets, so that it shows at night", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+40" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Noise.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Hard, _Lift;
            CBUFFER_END
            // The particle system sends a random pair and the age (0..1) behind the uv.
            struct A { float3 pos : POSITION; half4 colour : COLOR; float4 uv : TEXCOORD0; float age : TEXCOORD1; };
            struct V { float4 pos : SV_POSITION; half4 colour : COLOR; float4 uv : TEXCOORD0; float age : TEXCOORD1; };
            V Vert(A v)
            {
                V o;
                o.pos = TransformWorldToHClip(TransformObjectToWorld(v.pos));
                half3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
                o.colour = half4(v.colour.rgb * (light * 1.35 + 0.02 + _Lift), v.colour.a);
                o.uv = float4(v.uv.xy * 2 - 1, v.uv.zw * 61.0);
                o.age = saturate(v.age);
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                float2 p = i.uv.xy, seed = i.uv.zw;
                float r = length(p);
                if (_Hard > 0.01)
                {
                    // The rim runs in and out around the centre, every splinter in its own way.
                    float2 dir = p / max(r, 0.001);
                    float rim = 0.70 + 0.42 * WC_Noise(dir * 1.35 + seed);
                    float a = 1 - smoothstep(rim * 0.86, rim, r);
                    float facet = 0.92 + 0.35 * WC_Noise(p * 1.7 + seed.yx);
                    return half4(i.colour.rgb * facet, i.colour.a * a);
                }
                float n = WC_Noise(p * 1.5 + seed) * 0.55 + WC_Noise(p * 3.4 + seed.yx) * 0.3 + WC_Noise(p * 7.5 + seed) * 0.15;
                float body = (1 - r) * 1.1 + n * 1.5;
                float fray = 0.12 + 0.5 * i.age;
                float a = smoothstep(fray, fray + 0.5, body) * saturate((1 - r) * 4.0);
                // Thick parts are bright, the thin ones show the shade inside the cloud.
                float shade = 0.80 + 0.28 * smoothstep(0.2, 0.9, body);
                return half4(i.colour.rgb * shade, i.colour.a * a);
            }
            ENDHLSL
        }
    }
}
