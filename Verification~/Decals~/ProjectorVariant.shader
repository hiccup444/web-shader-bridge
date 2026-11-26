Shader "FieldworkTests/ProjectorVariant"
{
    Properties
    {
        Base_Map ("Decal texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+225" }
        Pass
        {
            Name "DecalScreenSpaceProjector"
            Tags { "LightMode"="DecalScreenSpaceProjector" }
            Cull Off
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _DECAL_NORMAL_BLEND_LOW _DECAL_NORMAL_BLEND_MEDIUM _DECAL_NORMAL_BLEND_HIGH
            #pragma shader_feature_local _ FIELDWORK_BROKEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float3 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.position);
            }

            half4 Frag() : SV_Target
            {
                #if defined(SHADER_API_GLES3) && defined(FIELDWORK_BROKEN) && defined(_DECAL_NORMAL_BLEND_LOW)
                    #error FIELDWORK_PROJECTOR_BAD_LOW
                #endif
                return half4(0, .02, 1, 1);
            }
            ENDHLSL
        }
    }
}
