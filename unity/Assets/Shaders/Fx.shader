// Everything in the air and everything that glows.
Shader "WhiteChristmas/Flakes"
{
    Properties { _Size ("Flake size", Float) = 0.022 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+50" "IgnoreProjector" = "True" }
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
            #include "SnowField.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Size;
            CBUFFER_END
            float4 _WC_FlakeBox;    // extent xyz of the box around the camera
            float4 _WC_FlakeDrift;  // how far wind and gravity have carried the flakes
            float _WC_FlakeHole;    // m around the camera without flakes, the inside of a car
            float _WC_FlakeAmount;  // share of the flakes that fall, 0..1

            // position = random 0..1 per flake, uv = corner -1..1
            struct A { float3 seed : POSITION; float2 corner : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; };

            V Vert(A v)
            {
                V o;
                float3 box = _WC_FlakeBox.xyz;
                float3 cam = _WorldSpaceCameraPos;
                float speed = 0.75 + 0.5 * frac(v.seed.x * 71.3);
                float3 p = v.seed * box + _WC_FlakeDrift.xyz * float3(1, speed, 1);
                p.x += sin(_Time.y * (0.6 + v.seed.z) + v.seed.y * 40) * 0.35;
                p.z += cos(_Time.y * (0.5 + v.seed.x) + v.seed.z * 40) * 0.35;
                float3 rel = p - cam;
                rel = rel - box * floor(rel / box + 0.5);
                float3 ws = cam + rel;

                float edge = saturate((0.5 - max(abs(rel.x) / box.x, abs(rel.z) / box.z)) * 6);
                float dist = length(rel);
                float a = edge * saturate((dist - max(_WC_FlakeHole, 0.35)) * 2.5);
                a *= step(frac(v.seed.x * 13.7 + v.seed.z * 7.1), _WC_FlakeAmount);
                // Nothing falls under a roof or into the ground.
                a *= step(WC_Sky(ws.xz) + 0.04, ws.y);

                float size = _Size * (0.6 + 0.8 * frac(v.seed.y * 31.7)) * (a > 0 ? 1 : 0);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                ws += (right * v.corner.x + up * v.corner.y) * size;
                o.pos = TransformWorldToHClip(ws);
                o.uv = v.corner;
                half3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
                o.colour = half4(light * 1.05 + 0.02, a * 0.9);
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                half a = i.colour.a * smoothstep(1.0, 0.35, length(i.uv));
                clip(a - 0.01);
                return half4(i.colour.rgb, a);
            }
            ENDHLSL
        }
    }
}
