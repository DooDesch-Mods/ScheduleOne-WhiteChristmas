// Everything that falls or blows through the air as snow. Flakes.hlsl places and colours it.
Shader "WhiteChristmas/Flakes"
{
    Properties
    {
        _Size ("Flake size", Float) = 0.022
        _BoxScale ("Share of the box around the camera", Vector) = (1, 1, 1, 0)
        _Share ("Share of the flakes", Float) = 0
        _Kind ("0 = falling, 1 = blown low over streets and roofs, 2 = around lamps", Float) = 0
        _Inner ("m around the camera left to the other layers", Float) = 0
        _Bright ("Brightness in a storm", Float) = 1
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
            #include "Flakes.hlsl"
            // Black surface, no lit material: the colour is the light it sends out.
            struct G { half4 albedo : SV_Target0; half4 specular : SV_Target1; half4 normal : SV_Target2; half4 light : SV_Target3; };
            G Frag(V i)
            {
                G o;
                o.light = half4(WC_Flake(i), 1);
                o.albedo = 0;
                o.specular = half4(0, 0, 0, 1);
                o.normal = half4(0, 1, 0, 0);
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
            #include "Flakes.hlsl"
            half4 Frag(V i) : SV_Target { return half4(WC_Flake(i), 1); }
            ENDHLSL
        }
    }
}
