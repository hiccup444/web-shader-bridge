Shader "FieldworkTests/TransparentDepthProbe"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 Vert(float3 position : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(position);
            }

            half4 Frag(float4 position : SV_POSITION) : SV_Target
            {
                float depth = SampleSceneDepth(GetNormalizedScreenSpaceUV(position.xy));
                #if UNITY_REVERSED_Z
                    bool nearSurface = depth > .001;
                #else
                    bool nearSurface = depth < .999;
                #endif
                return nearSurface ? half4(0, 1, 0, 1) : half4(0, 0, 1, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "KeepFrame"
            ColorMask 0
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
