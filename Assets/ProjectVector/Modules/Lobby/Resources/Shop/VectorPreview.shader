Shader "ProjectVector/ShopPreview"
{
    Properties
    {
        _EdgeColor("Rim", Color) = (0,0,0,0)
        _Reveal("Reveal", Float) = 1
        _Sweep("Highlight", Float) = -1
        _BaseMap("Albedo", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
            struct V { float4 positionCS:SV_POSITION; float3 normalWS:TEXCOORD0; float2 uv:TEXCOORD1; };
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _BaseColor, _EdgeColor;
            float _Sweep, _Reveal;
            CBUFFER_END
            V vert(A i)
            {
                V o; o.positionCS=TransformObjectToHClip(i.positionOS.xyz);
                o.normalWS=TransformObjectToWorldNormal(i.normalOS);
                o.uv=TRANSFORM_TEX(i.uv,_BaseMap); return o;
            }
            half4 frag(V i):SV_Target
            {
                half4 albedo=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv)*_BaseColor;
                clip(albedo.a-.1);
                float3 n = normalize(i.normalWS);
                float key = saturate(dot(n, normalize(float3(-.54,.64,-.72))) * .7 + .3);
                float edge = pow(1-saturate(abs(n.z)), 2.6);
                float kick = saturate(dot(n, normalize(float3(.93,.46,.36))));
                float2 uv = i.positionCS.xy / _ScreenParams.xy;
                float sweep = 1-smoothstep(0,.22,abs(uv.x+.25*uv.y-_Sweep));
                float3 color = albedo.rgb * (float3(.47,.51,.63) + key*float3(.68,.64,.54));
                color += (.06 + kick*.45) * edge * lerp(float3(.86,.93,1),_EdgeColor.rgb,.58);
                color += sweep * (.035 + edge*.11) + kick*kick*.032;

                // Backlight first, then a diagonal key moving down over the actual dyed fabric.
                float cut = _Reveal*3.5 - .51 - uv.y - .24*uv.x;
                float3 amber = float3(1,.64,.25);
                float3 silhouette = color*.055 + float3(.012,.018,.038) + edge*(.18+kick)*amber;
                color = lerp(silhouette,color,smoothstep(-.19,.17,cut));
                color += amber * (1-smoothstep(0,.20,abs(cut))) * (.22+edge);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
