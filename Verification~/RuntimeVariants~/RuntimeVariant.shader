Shader "Fixture/Runtime variant"
{
    SubShader
    {
        Pass
        {
            CGPROGRAM
            #pragma only_renderers d3d11
            #pragma vertex vert_img
            #pragma fragment Color
            #pragma shader_feature_local _ RUNTIME_RED
            #include "UnityCG.cginc"

            half4 Color(v2f_img i) : SV_Target
            {
                #if defined(RUNTIME_RED)
                    return half4(1, 0, 0, 1);
                #else
                    return half4(0, 1, 0, 1);
                #endif
            }
            ENDCG
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Shadow
            #include "UnityCG.cginc"
            half4 Shadow(v2f_img i) : SV_Target { return 0; }
            ENDCG
        }
    }
    Fallback Off
}
