Shader "Fieldwork/Color Cards/Desktop"
{
    Properties { _Ink ("Color", Color) = (1,1,1,1) }
    SubShader
    {
        Pass
        {
            Name "Card"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma only_renderers d3d11 metal
            #pragma require integers
            #include "UnityCG.cginc"
            
            fixed4 _Ink;
            float4 vert(float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
            fixed4 frag() : SV_Target { return _Ink; }
            ENDCG
        }
    }
    Fallback Off
}
