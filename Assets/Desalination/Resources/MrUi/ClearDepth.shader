// 물체가 그려질 자리의 깊이를 "가장 먼 값"으로 지운다. 색은 그리지 않는다.
// 이걸 먼저 그리고 물체를 보통대로 그리면, 설비나 도크에 가려지지 않으면서 물체 자신의 앞뒤는 제대로 보인다.
// 쓰는 곳: ModelRotateTestPanel(도크 3D모델 탭의 모델)
Shader "Desalination/ClearDepth"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry-100" }
        Pass
        {
            ZTest Always
            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.positionCS.z = lerp(UNITY_RAW_FAR_CLIP_VALUE, UNITY_NEAR_CLIP_VALUE, 0.00001) * o.positionCS.w;
                return o;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
