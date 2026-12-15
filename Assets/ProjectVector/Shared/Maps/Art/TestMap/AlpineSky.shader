Shader "Vector/Sky/Alpine"
{
    Properties
    {
        _Zenith ("Upper sky", Color) = (0.09,0.425,0.715,1)
        _Horizon ("Morning haze", Color) = (0.88,0.925,0.95,1)
        _Ridge ("Ridge shadow", Color) = (0.29,0.45,0.56,1)
        _Snow ("Sunlit snow", Color) = (1,0.966,0.87,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Zenith, _Horizon, _Ridge, _Snow;
            struct Sky { float4 pos:SV_POSITION; float3 ray:TEXCOORD0; };
            Sky vert(float4 vertex:POSITION)
            {
                Sky o;
                o.pos = UnityObjectToClipPos(vertex);
                o.ray = vertex.xyz;
                return o;
            }

            float hash(float2 p)
            {
                float3 a = frac(p.xyx * float3(.1031,.103,.0973));
                a += dot(a, a.yzx + 33.33);
                return frac((a.x + a.y) * a.z);
            }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(i), hash(i+float2(1,0)), f.x),
                            lerp(hash(i+float2(0,1)), hash(i+1), f.x), f.y);
            }
            float ridge(float2 p)
            {
                return abs(noise(p)-.5) + .32*abs(noise(p*3.2)-.5)
                    + .105*noise(p*11) + .035*noise(p*32);
            }
            half4 frag(Sky i):SV_Target
            {
                float3 d = normalize(i.ray);
                float h = d.y;
                float2 direction = d.xz * rsqrt(max(dot(d.xz,d.xz),.0001));
                half3 col = lerp(_Horizon.rgb, _Zenith.rgb, 1-exp2(-6.8*max(h,0)));
                float sun = saturate(dot(d, float3(.3214,.766,-.5567)));
                col += half3(.47,.32,.15) * (pow(sun,14) + smoothstep(.9996,.9998,sun));

                // Intersect the viewing ray with a high, horizontal cloud layer.
                float2 uv = d.xz / max(h,.075) * float2(.85,1.32);
                uv+=float2(.002,.0006)*_Time.y;
                float clouds = .58*noise(uv) + .28*noise(uv*2.3) + .14*noise(uv*6.4);
                float veil=smoothstep(.09,.32,h);
                float rim=smoothstep(.5,.59,clouds)*(1-smoothstep(.59,.72,clouds));
                col = lerp(col, _Snow.rgb, smoothstep(.48,.76,clouds)*veil*.76);
                col+=_Snow.rgb*rim*veil*(.038+.11*sun*sun);

                // Sample directions on a circle so ridgelines wrap with no angular seam.
                float peak = .093 + .33*ridge(direction*4.7 + 5);
                float nearPeak = .051 + .20*ridge(direction*8.4 + 31);
                // Sloping facets rather than screen-space gradients: stable as the camera turns.
                float2 flank = direction * (1+.8*h) + float2(.38,-.23)*h;
                float folds = noise(flank*11) + .28*noise(flank*37);
                float snow = smoothstep(.255,.29,h + .085*(folds-.65));
                half3 rock = lerp(_Ridge.rgb, _Horizon.rgb, .14+.35*folds);
                half3 mountain = lerp(rock, _Snow.rgb, snow*(.43+.30*folds));
                mountain = lerp(mountain, _Horizon.rgb, .44*(1-smoothstep(.06,.24,h)));
                col = lerp(col, mountain, 1-smoothstep(peak-.001,peak+.001,h));
                half3 foothills = lerp(_Ridge.rgb, _Horizon.rgb, .22*(1-smoothstep(.04,.16,h)));
                col = lerp(col, foothills, 1-smoothstep(nearPeak-.001,nearPeak+.001,h));
                return half4(col,1);
            }
            ENDCG
        }
    }
}
