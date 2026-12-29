// Everything in the air and everything that glows.
Shader "WhiteChristmas/Flakes"
{
    Properties
    {
        _Size ("Flake size", Float) = 0.022
        _BoxScale ("Share of the box around the camera", Vector) = (1, 1, 1, 0)
        _Share ("Share of the flakes", Float) = 1
    }
    SubShader
    {
        // Solid, in the G-buffer: the game lays its fog over everything at the end, by the depth it copied right after
        // the G-buffer. A flake that is not in it counts as far as the sky behind it and vanishes there.
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest+50" "IgnoreProjector" = "True" "UniversalMaterialType" = "Unlit" }
        Pass
        {
            Tags { "LightMode" = "UniversalGBuffer" }
            ZWrite On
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
            float4 _BoxScale;
            float _Share;
            CBUFFER_END
            float4 _WC_FlakeBox;    // extent xyz of the box around the camera
            float4 _WC_FlakeDrift;  // how far wind and gravity have carried the flakes
            float _WC_FlakeHole;    // m around the camera without flakes, the inside of a car
            float _WC_FlakeAmount;  // share of the flakes that fall, 0..1
            float _WC_FlakeStreak;  // 0..1, how much the wind of a storm draws the flakes out

            // position = random 0..1 per flake, uv = corner -1..1
            struct A { float3 seed : POSITION; float2 corner : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; };

            V Vert(A v)
            {
                V o;
                float3 box = _WC_FlakeBox.xyz * _BoxScale.xyz;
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
                a *= step(frac(v.seed.x * 13.7 + v.seed.z * 7.1), _WC_FlakeAmount * _Share);
                // Nothing falls under a roof or into the ground.
                a *= step(WC_Sky(ws.xz) + 0.04, ws.y);

                float size = _Size * (0.6 + 0.8 * frac(v.seed.y * 31.7)) * (a > 0 ? 1 : 0);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                // Drawn out along the way they fly, as far as the camera sees that way.
                float2 way = mul((float3x3)UNITY_MATRIX_V, normalize(float3(0.9, -0.55, 0.45))).xy;
                way = dot(way, way) > 0.01 ? normalize(way) : float2(0, -1);
                float3 along = right * way.x + up * way.y, across = up * way.x - right * way.y;
                ws += (along * v.corner.x * (1 + 1.6 * _WC_FlakeStreak) + across * v.corner.y) * size;
                o.pos = TransformWorldToHClip(ws);
                o.uv = v.corner;
                half3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
                o.colour = half4(light * 1.05 + 0.02, a * 0.9);
                return o;
            }
            // As see-through as the soft dot, in a pattern of whole and missing pixels.
            void Cut(V i)
            {
                half a = saturate(i.colour.a * 1.2 * smoothstep(1.0, 0.45, length(i.uv)));
                float pattern = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715))));
                clip(a - max(pattern, 0.01));
            }
            // Black surface, no lit material: the colour is the light it sends out.
            struct G { half4 albedo : SV_Target0; half4 specular : SV_Target1; half4 normal : SV_Target2; half4 light : SV_Target3; };
            G Frag(V i)
            {
                Cut(i);
                G o;
                o.albedo = 0;
                o.specular = half4(0, 0, 0, 1);
                o.normal = half4(0, 1, 0, 0);
                o.light = half4(i.colour.rgb, 1);
                return o;
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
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
            float4 _BoxScale;
            float _Share;
            CBUFFER_END
            float4 _WC_FlakeBox;    // extent xyz of the box around the camera
            float4 _WC_FlakeDrift;  // how far wind and gravity have carried the flakes
            float _WC_FlakeHole;    // m around the camera without flakes, the inside of a car
            float _WC_FlakeAmount;  // share of the flakes that fall, 0..1
            float _WC_FlakeStreak;  // 0..1, how much the wind of a storm draws the flakes out

            // position = random 0..1 per flake, uv = corner -1..1
            struct A { float3 seed : POSITION; float2 corner : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; };

            V Vert(A v)
            {
                V o;
                float3 box = _WC_FlakeBox.xyz * _BoxScale.xyz;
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
                a *= step(frac(v.seed.x * 13.7 + v.seed.z * 7.1), _WC_FlakeAmount * _Share);
                // Nothing falls under a roof or into the ground.
                a *= step(WC_Sky(ws.xz) + 0.04, ws.y);

                float size = _Size * (0.6 + 0.8 * frac(v.seed.y * 31.7)) * (a > 0 ? 1 : 0);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                // Drawn out along the way they fly, as far as the camera sees that way.
                float2 way = mul((float3x3)UNITY_MATRIX_V, normalize(float3(0.9, -0.55, 0.45))).xy;
                way = dot(way, way) > 0.01 ? normalize(way) : float2(0, -1);
                float3 along = right * way.x + up * way.y, across = up * way.x - right * way.y;
                ws += (along * v.corner.x * (1 + 1.6 * _WC_FlakeStreak) + across * v.corner.y) * size;
                o.pos = TransformWorldToHClip(ws);
                o.uv = v.corner;
                half3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
                o.colour = half4(light * 1.05 + 0.02, a * 0.9);
                return o;
            }
            // As see-through as the soft dot, in a pattern of whole and missing pixels.
            void Cut(V i)
            {
                half a = saturate(i.colour.a * 1.2 * smoothstep(1.0, 0.45, length(i.uv)));
                float pattern = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715))));
                clip(a - max(pattern, 0.01));
            }
            half4 Frag(V i) : SV_Target
            {
                Cut(i);
                return half4(i.colour.rgb, 1);
            }
            ENDHLSL
        }
    }
}
