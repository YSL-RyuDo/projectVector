Shader "Hidden/Vector/OutfitDye"
{
    Properties { _MainTex("Source",2D)="white"{} _Hero("Palette",Float)=0 }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Hero, _HairAtlas;
            float4 _Primary, _Accent;

            float4 frag(v2f_img i) : SV_Target
            {
                float4 source = tex2D(_MainTex,i.uv);
                float3 c = source.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    c = LinearToGammaSpace(c);
                #endif
                float v = max(c.r,max(c.g,c.b));
                float warm = smoothstep(.03,.21,c.r-c.b);
                float cool = smoothstep(.025,.16,c.b-c.r);
                float3 tint;
                if (_Hero < .5)
                {
                    // Hanbyeol: map amber and turquoise to different palette channels.
                    tint = lerp(_Accent.rgb,_Primary.rgb,warm);
                    c = lerp(c,tint*v,max(cool,warm));
                }
                else if (_Hero < 1.5)
                {
                    // Serin's atlases include skin. The second atlas also has hair, so select only saturated cyan.
                    tint = lerp(_Primary.rgb,_Accent.rgb,smoothstep(.50,1,v));
                    float cloth = _HairAtlas > .5 ? smoothstep(.15,.26,c.g-c.r) : saturate(cool*1.4);
                    c = lerp(c,tint*v,cloth);
                }
                else if (_Hero < 2.5)
                {
                    // Haeun: restrict the shared face and sleeve atlas to saturated violet fabric.
                    float fabric = smoothstep(.08,.23,c.b-max(c.r,c.g)) * smoothstep(.13,.35,c.b-c.g);
                    tint = lerp(_Accent.rgb,_Primary.rgb,smoothstep(.42,.89,v));
                    c = lerp(c,tint*min(1,v*1.32),fabric);
                }
                else
                {
                    // Dohee: the jacket, trousers and gloves have a separate atlas.
                    tint = lerp(_Primary.rgb,_Accent.rgb,warm);
                    c = lerp(c,tint*v,smoothstep(.02,.16,v-min(c.r,min(c.g,c.b))));
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    c = GammaToLinearSpace(c);
                #endif
                return float4(c,source.a);
            }
            ENDCG
        }
    }
}
