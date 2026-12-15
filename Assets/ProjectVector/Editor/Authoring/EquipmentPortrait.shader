Shader "Hidden/Vector/EquipmentPortrait"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Vertex { float4 position : SV_POSITION; float3 normal : TEXCOORD0; };
            Vertex vert(float3 p: POSITION, float3 n: NORMAL)
            {
                Vertex o;
                o.position = TransformObjectToHClip(p);
                o.normal = TransformWorldToViewDir(TransformObjectToWorldNormal(n));
                return o;
            }

            half4 frag(Vertex i): SV_Target
            {
                float3 n = normalize(i.normal);
                half key = saturate(dot(n,normalize(float3(-0.3,0.85,0.35))));
                half rim = pow(1 - saturate(abs(n.z)), 3);
                half3 color = lerp(half3(0.14,0.22,0.30), half3(0.84,0.95,1.0),key);
                return half4(lerp(color,half3(0.45,0.85,1),rim*0.6),1);
            }
            ENDHLSL
        }
    }
}
