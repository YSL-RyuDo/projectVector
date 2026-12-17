Shader "Vector/Environment/Freight"
{
 Properties {
    _BaseMap("Atlas",2D)="white"{}
    _Shade("Static sun",2D)="black"{}
    _Finish("Finish",Float)=0
    [HideInInspector] _Cull("Depth culling",Float)=2
 }
 SubShader {
    Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
    Pass {
        Tags {"LightMode"="UniversalForwardOnly"}
        HLSLPROGRAM
        #pragma target 3.5
        #pragma vertex Vert
        #pragma fragment Frag
        #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
        #pragma multi_compile_fragment _ _SHADOWS_SOFT
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float _Finish;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_Shade);
        struct V {float4 clip:SV_POSITION; float3 p:TEXCOORD0; half3 n:TEXCOORD1; float2 uv:TEXCOORD2; float3 local:TEXCOORD3; half4 paint:COLOR;};
        V Vert(float4 pos:POSITION,float3 normal:NORMAL,float2 uv:TEXCOORD0,half4 color:COLOR){
            V o;
            o.p=TransformObjectToWorld(pos.xyz);
            o.clip=TransformWorldToHClip(o.p);
            o.n=TransformObjectToWorldNormal(normal);
            o.uv=uv;
            o.local=pos.xyz;
            o.paint=color;
            return o;
        }
        float hash(float2 p){
            float3 q=frac(p.xyx*float3(.1031,.103,.0973));
            q+=dot(q,q.yzx+33.33);
            return frac((q.x+q.y)*q.z);
        }
        float noise2(float2 p){
            float2 s=floor(p),w=frac(p); w=w*w*(3-2*w);
            return lerp(lerp(hash(s),hash(s+float2(1,0)),w.x),lerp(hash(s+float2(0,1)),hash(s+1),w.x),w.y);
        }
        float joint(float2 uv,float thickness){
            float2 d=abs(frac(uv+.5)-.5),aa=max(fwidth(uv),.001);
            float2 l=saturate((thickness-d)/aa+.5)*saturate(2*thickness/aa);
            return max(l.x,l.y);
        }
        float shade(float3 p){
            float2 xy=(p.xz+float2(-.4195,.7267)*p.y-float2(100,144))*4+1023.5;
            int2 cell=clamp(floor(xy),0,2046);
            float4 h=float4(LOAD_TEXTURE2D(_Shade,cell).r,LOAD_TEXTURE2D(_Shade,cell+int2(1,0)).r,
                LOAD_TEXTURE2D(_Shade,cell+int2(0,1)).r,LOAD_TEXTURE2D(_Shade,cell+1).r);
            float4 cover=smoothstep(.35,.67,h*25.5-3-p.y);
            float2 row=lerp(cover.xz,cover.yw,frac(xy.y));
            return lerp(row.x,row.y,frac(xy.x));
        }
        half4 Frag(V i):SV_Target{
            float3 p=i.p,n=normalize(i.n);
            bool preview=p.y < -50;
            if(preview)p.y+=100;
            float2 uv=abs(n.y)>.65?p.xz:float2(abs(n.x)>.7?p.z:p.x,p.y);
            float2 aa=max(fwidth(uv),.0001);
            float fleck=(noise2(uv*28)-.5)*saturate(.032/max(aa.x,aa.y));
            float wear=noise2(uv*.77)-.5;
            float3 col=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
            float3 glow=0;
            float3 enamel=p.z>187?float3(.018,.34,.51):p.z<136?float3(.72,.13,.04):float3(.04,.23,.29);
            if(_Finish<.5){
                float2 slabs=uv/float2(4,3);
                col=float3(.205,.235,.253)*(1+.26*wear+.41*fleck+.12*(hash(floor(slabs))-.5));
                col*=1-.46*joint(slabs,.003)+.12*joint(slabs+.005,.003);
                float2 pins=abs(frac(slabs)-.5)-.456;
                col*=1-.42*(1-smoothstep(.004,.011,length(pins)))*saturate(.03/aa.x);
            }else if(_Finish<1.5){
                if(abs(n.y)<.6){
                    float2 plate=uv/float2(2.125,1.36);
                    col=lerp(col,float3(.56,.57,.52),.38);
                    col*=1-.32*joint(plate,.006)+.11*wear+.2*fleck;
                    if(p.y<.87)col=lerp(col,float3(.04,.075,.10),.82);
                    if(abs(p.y-.96)<.046||abs(p.y-3.55)<.09)col=enamel;
                    if(p.y>3.69){
                        col=lerp(enamel,float3(.054,.085,.13),.5+.14*sin(uv.x*32)*saturate(.14/aa.x));
                        float2 window=abs(frac(float2(plate.x,(p.y-4.1)/2.8))-.5);
                        if(window.x<.45 && window.y<.30 && window.x>.014){
                            col=lerp(float3(.045,.12,.18),float3(.44,.68,.73),window.y*2+hash(floor(plate.x))*.24);
                            if(hash(floor(plate.x))>.84)glow=float3(.6,.26,.06);
                        }
                    }
                    col*=.6+.4*smoothstep(.02,.68,p.y+wear*.18);
                }
            }else if(_Finish<2.5){
                // Locomotive paint follows the vehicle, including on curved track.
                float z=i.local.z;
                float y=p.y;
                if(col.b>col.r*1.2 && y>2.34){
                    col=float3(.036,.14,.22)+.22*saturate((y-2.4)*1.45);
                }else if(col.r>col.b*1.16 && col.r>.085 && y>.84){
                    col=float3(.015,.195,.236)*(.82+col.r);
                    float stripe=y-.95-.68*saturate((z-3.1)*.82);
                    if(stripe<.34)col=float3(.97,.39,.038);
                    if(abs(stripe-.46)<.04)col=float3(.96,.89,.68);
                    if(y>3.22)col=float3(.034,.069,.09);
                    col*=1-.22*joint(float2(z*.7,y*.56),.005);
                }else col*=float3(.66,.83,.97);
            }else if(_Finish<3.5){
                col=i.paint.rgb;
                glow=col*i.paint.a*.95;
            }else if(_Finish<4.5){
                float edge=abs(i.uv.x);
                float grit=noise2(uv*11);
                col=float3(.075,.087,.099)*(.46+grit+.48*fleck+.25*wear);
                if(edge>1.34)col=float3(.28,.27,.235)*(.94+.16*wear);
                if(edge>1.48 && edge<1.61 || edge>1.66 && edge<1.94 && frac((i.uv.y+edge)*1.54)<.51)
                    col=float3(.99,.50,.055)*(.91+.33*fleck+.17*wear);
                if(edge>1.96)col=float3(.045,.064,.075);
            }else{
                col*=1+.15*wear+.18*fleck;
                if(p.y<.32)col*=.73;
            }
            Light sun=GetMainLight(TransformWorldToShadowCoord(p));
            float shadow=(preview || (_Finish>1.5 && _Finish<2.5))?0:shade(p+n*.32);
            half3 fill=lerp(half3(.30,.34,.43),half3(.62,.70,.84),saturate(.5*n.y+.5));
            float3 lit=col*(fill*(1-.27*shadow)+float3(1,.85,.63)*saturate(dot(n,normalize(float3(.42,1,-.727))))*min(1-.87*shadow,sun.shadowAttenuation))+glow;
            lit=lerp(lit,half3(.54,.68,.79),smoothstep(40,215,distance(i.p,_WorldSpaceCameraPos))*.72);
            // The result camera is below the live map. Keep the payout column readable.
            if(preview)lit*=1-.76*smoothstep(.44,.63,GetNormalizedScreenSpaceUV(i.clip).x);
            return half4(lit,1);
        }
        ENDHLSL
    }
    UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    UsePass "Universal Render Pipeline/Lit/DepthOnly"
    UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
}
