Shader "ProjectVector/RewardIcon"
{
    Properties
    {
        [PerRendererData] _MainTex("Weapon tile",2D)="white"{}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half alpha:COLOR; };
            v2f vert(appdata_full v)
            {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                o.alpha=v.color.a;
                return o;
            }
            sampler2D _MainTex;
            half4 frag(v2f i):SV_Target
            {
                half4 tile=tex2D(_MainTex,i.uv);
                // The preview utility bakes its solid navy clear color into the weapon tiles.
                float3 rgb=tile.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb=LinearToGammaSpace(rgb);
                #endif
                float3 delta=abs(rgb*255-float3(25,33,46));
                float coverage=smoothstep(1.5,7,max(delta.r,max(delta.g,delta.b)));
                return half4(tile.rgb,tile.a*i.alpha*coverage);
            }
            ENDCG
        }
    }
}
