// Fairy lights, the star and gift sparkles. One mesh holds many bulbs; every bulb is a camera-facing quad with a hot
// core and a soft halo. vertex = bulb centre, uv = corner -1..1, uv2 = (radius, blink phase), colour = bulb colour.
Shader "WhiteChristmas/Glow"
{
    Properties
    {
        _Intensity ("Intensity", Float) = 3
        _Blink ("Blink depth", Range(0, 1)) = 0.6
        _Speed ("Blink speed", Float) = 1.2
        [Toggle] _Billboard ("Bulb mesh", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+30" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Intensity;
            float _Blink;
            float _Speed;
            float _Billboard;
            CBUFFER_END
            float _WC_LightsOn; // 0 by day .. 1 at night
            struct A { float3 pos : POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; float2 extra : TEXCOORD1; };
            struct V { float4 pos : SV_POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };
            V Vert(A v)
            {
                V o;
                float3 ws = TransformObjectToWorld(v.pos);
                float glow = 1;
                if (_Billboard > 0.5)
                {
                    float3 toCam = _WorldSpaceCameraPos - ws;
                    float dist = length(toCam);
                    // Never smaller than about a pixel, so distant strings shimmer instead of flickering away.
                    float radius = max(v.extra.x, dist * 0.0022);
                    glow = saturate(v.extra.x * v.extra.x / (radius * radius) * 3) * (0.25 + 0.75 * _WC_LightsOn);
                    glow *= 1 - _Blink * (0.5 + 0.5 * sin((_Time.y * _Speed + v.extra.y) * 6.2832));
                    ws += (UNITY_MATRIX_V[0].xyz * v.uv.x + UNITY_MATRIX_V[1].xyz * v.uv.y) * radius;
                    ws += toCam / max(dist, 0.01) * 0.04;
                    o.uv = v.uv;
                }
                else o.uv = v.uv * 2 - 1;
                o.pos = TransformWorldToHClip(ws);
                o.colour = half4(v.colour.rgb * _Intensity * glow * v.colour.a, 1);
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                half d = length(i.uv);
                half core = smoothstep(0.28, 0.08, d);
                half halo = saturate(1 - d);
                halo = halo * halo * halo * 0.35;
                return half4(i.colour.rgb * halo + (i.colour.rgb + i.colour.rgb * i.colour.rgb) * core, 0);
            }
            ENDHLSL
        }
    }
}
