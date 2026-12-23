// The glitter behind Santa's sleigh: every particle is a point of light with a cross of rays that flashes up and dies down
// at its own pace. _Haze draws a soft glowing cloud instead. Streams: position, colour, uv + random xy, age.
Shader "WhiteChristmas/Stardust"
{
    Properties
    {
        _Intensity ("Intensity", Float) = 3
        _Haze ("Soft cloud", Range(0, 1)) = 0
        _Rays ("Length of the rays", Range(0, 1)) = 0.8
        _Pace ("Flashes per life", Float) = 7
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+31" }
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
            float _Haze;
            float _Rays;
            float _Pace;
            CBUFFER_END
            struct A { float3 pos : POSITION; half4 colour : COLOR; float4 uv : TEXCOORD0; float age : TEXCOORD1; };
            struct V { float4 pos : SV_POSITION; half3 colour : COLOR; float2 uv : TEXCOORD0; };
            V Vert(A v)
            {
                V o;
                o.pos = TransformObjectToHClip(v.pos);
                o.uv = v.uv.xy * 2 - 1;
                float wave = 0.5 + 0.5 * sin((v.age * _Pace * (0.6 + v.uv.z) + v.uv.w) * 6.2832);
                float flash = lerp(0.18 + 1.6 * wave * wave * wave, 1, _Haze);
                o.colour = v.colour.rgb * (v.colour.a * _Intensity * flash);
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                float d = length(i.uv), edge = saturate(1 - d);
                float cloud = edge * edge * edge;
                float2 a = abs(i.uv);
                float ray = saturate(1 - (a.x * 22 + a.y * 1.15)) + saturate(1 - (a.y * 22 + a.x * 1.15));
                float star = smoothstep(0.17, 0.02, d) * 1.4 + ray * _Rays + cloud * 0.12;
                // The hot middle runs over into white.
                half3 c = i.colour * lerp(star, cloud * 0.3, _Haze);
                c += dot(i.colour, half3(0.21, 0.72, 0.07)) * smoothstep(0.1, 0.0, d) * (1 - _Haze) * 0.8;
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
}
