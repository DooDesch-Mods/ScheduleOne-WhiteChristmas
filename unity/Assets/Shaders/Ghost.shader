// The see-through model that shows where a firework will stand: a bright rim, a faint body and a line that wanders up.
Shader "WhiteChristmas/Ghost"
{
    Properties { _Tint ("Tint", Color) = (0.7, 0.9, 1, 1) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+35" }
        // Depth first, so that the inside of the model does not shine through.
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            CBUFFER_END
            float4 Vert(float3 pos : POSITION) : SV_POSITION { return TransformObjectToHClip(pos); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            CBUFFER_END
            struct A { float3 pos : POSITION; float3 normal : NORMAL; };
            struct V { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; float3 ws : TEXCOORD1; };
            V Vert(A v)
            {
                V o;
                o.ws = TransformObjectToWorld(v.pos);
                o.pos = TransformWorldToHClip(o.ws);
                o.normal = TransformObjectToWorldNormal(v.normal);
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                half rim = 1 - abs(dot(normalize(i.normal), normalize(_WorldSpaceCameraPos - i.ws)));
                half line1 = smoothstep(0.9, 1, frac(i.ws.y * 2.5 - _Time.y * 0.7));
                half a = 0.5 + 0.5 * rim * rim + 0.3 * line1;
                return half4(_Tint.rgb * (0.55 + 1.1 * rim * rim + line1), saturate(a) * _Tint.a);
            }
            ENDHLSL
        }
    }
}
