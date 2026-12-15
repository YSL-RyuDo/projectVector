Shader "Vector/AbilityFlare"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Vertex { float3 position : POSITION; float2 uv : TEXCOORD0; half4 tint : COLOR; };
            struct Pixel { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 tint : COLOR; };
            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.position=TransformObjectToHClip(v.position);
                o.uv=2*v.uv-1;
                o.tint=v.tint;
                return o;
            }
            half4 Frag(Pixel p):SV_Target
            {
                float d=dot(abs(p.uv),float2(1.35,1));
                float core=1-smoothstep(0,.55,d);
                float rim=1-smoothstep(.60,.91,d);
                half3 c=lerp(p.tint.rgb,half3(1,1,1),core*.76);
                return half4(c,p.tint.a*rim);
            }
            ENDHLSL
        }
    }
}
