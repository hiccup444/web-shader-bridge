Shader "Fieldwork/Color Cards/Restricted"
{
    Properties { _Tint ("Color", Color) = (1,1,1,1) }
    SubShader
    {
        Pass
        {
            Name "Card"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma only_renderers d3d11 metal
            #pragma shader_feature_local _ CARD_BRIGHT
            #include "UnityCG.cginc"
            #include "CardColor.cginc"
            fixed4 _Tint;
            float4 vert(float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
            fixed4 frag() : SV_Target { return CardColor(_Tint); }
            ENDCG
        }
    }
    Fallback Off
}
