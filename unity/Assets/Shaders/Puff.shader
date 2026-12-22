// Snow dust, breath and crumbs: particles that take the light of the scene instead of glowing at night.
Shader "WhiteChristmas/Puff"
{
    Properties { _Hard ("Edge hardness", Range(0, 0.95)) = 0 }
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
            CBUFFER_START(UnityPerMaterial)
            float _Hard;
            CBUFFER_END
            struct A { float3 pos : POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };
            V Vert(A v)
            {
                V o;
                o.pos = TransformWorldToHClip(TransformObjectToWorld(v.pos));
                half3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
                o.colour = half4(v.colour.rgb * (light + 0.02), v.colour.a);
                o.uv = v.uv * 2 - 1;
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                half a = smoothstep(1.0, _Hard, length(i.uv));
                return half4(i.colour.rgb, i.colour.a * a * a);
            }
            ENDHLSL
        }
    }
}
