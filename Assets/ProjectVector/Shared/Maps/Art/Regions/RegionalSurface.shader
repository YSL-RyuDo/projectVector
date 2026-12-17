Shader "Vector/Environment/Regional surface"
{
 Properties {
    _BaseMap("Original atlas",2D)="white"{}
    _BaseColor("Base",Color)=(1,1,1,1)
    [NoScaleOffset] _RangeSun("Sun projection",2D)="black"{}
    // Back faces invisible in the forward pass must not occlude transparent effects.
    [HideInInspector] _Cull("Depth culling",Float)=2
    _Style("Finish",Float)=0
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
        #include "SunVisibility.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        float4 _BaseMap_ST;
        float _Style;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        struct Pixel {float4 clip:SV_POSITION; float3 p:TEXCOORD0; half3 n:TEXCOORD1; float2 uv:TEXCOORD2;};
        Pixel Vert(float4 pos:POSITION,float3 normal:NORMAL,float2 uv:TEXCOORD0){
            Pixel o;
            o.p=TransformObjectToWorld(pos.xyz);
            o.clip=TransformWorldToHClip(o.p);
            o.n=TransformObjectToWorldNormal(normal);
            o.uv=TRANSFORM_TEX(uv,_BaseMap);
            return o;
        }
        float hash(float2 p){
            float3 q=frac(p.xyx*float3(.1031,.103,.0973));
            q+=dot(q,q.yzx+33.33);
            return frac((q.x+q.y)*q.z);
        }
        float value(float2 p){
            float2 s=floor(p),w=frac(p);
            w=w*w*(3-2*w);
            return lerp(lerp(hash(s),hash(s+float2(1,0)),w.x),lerp(hash(s+float2(0,1)),hash(s+1),w.x),w.y);
        }
        float joint(float2 uv,float thickness){
            float2 d=abs(frac(uv+.5)-.5);
            float2 aa=max(fwidth(uv),.001);
            float2 l=saturate((thickness-d)/aa+.5)*saturate(2*thickness/aa);
            return max(l.x,l.y);
        }
        half4 Frag(Pixel i):SV_Target{
            float3 p=i.p;
            half3 n=normalize(i.n);
            bool side=abs(n.y)<.6;
            float2 uv=side?float2(abs(n.x)>.7?p.z:p.x,p.y):p.xz;
            float2 footprint=fwidth(uv);
            float fleck=(value(uv*37)-.5)*saturate(.025/max(.001,max(footprint.x,footprint.y)));
            float patina=value(uv*.64)-.5;
            half3 col=_BaseColor.rgb*SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
            if(_Style<.5){
                float2 block=uv*float2(.70,1.4);
                block.x+=floor(block.y)*.5;
                col*=1+.12*(hash(floor(block))-.5)-.35*joint(block,.009);
                col*=1+.11*joint(block+float2(.009,.015),.006);
                col*=1-.12*(1-smoothstep(.015,.07,abs(frac(block.y+.5)-.5)));
            }else if(_Style<1.5 && side){
                // Transit station facade. Keep the sightline clear at player height.
                float2 bay=float2(uv.x/2.65,(uv.y-.24)/1.16);
                float2 f=frac(bay);
                half3 trim=p.x < -4?half3(.024,.28,.366):p.x>4?half3(.55,.124,.043):half3(.062,.141,.2);
                col*=1+.09*(hash(floor(bay))-.5)-.32*joint(bay,.005);
                if(p.y<.38) col=lerp(trim,half3(.065,.1,.145),.72);
                if(abs(p.y-.47)<.04||abs(p.y-3.84)<.055) col=trim;
                float window=frac((p.y-2.69)/3.48)*3.48;
                if(p.y>2.69 && window<1.01){
                    float2 edge=abs(float2(f.x,window/1.01)-.5);
                    col=half3(.055,.085,.11);
                    if(edge.x<.46&&edge.y<.414 && abs(f.x-.5)>.009)
                        col=lerp(half3(.055,.13,.17),half3(.36,.55,.65),edge.y+.16*hash(floor(bay))+n.z*.06)
                            +.085*smoothstep(.68,.72,frac(uv.x*.22+uv.y*.33));
                    // Two panes per bay: mullion shadow, sky reflection and occasional lit offices.
                    if(edge.x<.46 && edge.y<.414 && abs(f.x-.5)>.009){
                        float room=hash(float2(floor(bay.x*2), floor((p.y-2.69)/3.48)));
                        float3 ray=reflect(-GetWorldSpaceNormalizeViewDir(p),n);
                        float sky=smoothstep(-.15,.52,ray.y+.045*sin(11*ray.x+7*ray.z));
                        col=lerp(col,half3(.35,.55,.74),.34*sky);
                        if(room>.84)col=lerp(col,half3(.73,.49,.25),.56);
                        col*=.79+.21*smoothstep(.12,.34,window);
                        float blinds=1-smoothstep(.34,.39,window+room*.23);
                        col*=1-blinds*.22*saturate(1-7*footprint.y)*step(.45,frac(window*11));
                    }
                    if(edge.x<.46 && window>.13 && window<.25)col*=.63;
                    if(window>.96)col=half3(.27,.34,.38);
                }else if(p.y>.52 && p.y<.63){
                    col=lerp(col,trim,.55);
                }
            }else if(_Style<2.5 && _Style>1.5){
                col*=1+.2*patina+.3*fleck;
                float wear=abs(abs(uv.x)-.95);
                col*=1-.13*(1-smoothstep(.03,.29,wear+patina*.15));
                col*=1-.19*joint((uv+float2(.2,.75))/5,.003);
                // Flush cast-iron drain covers down the two shoulders.
                float2 cover=abs(float2(abs(uv.x)-1.56,frac(uv.y/9+.42)*9-4.5));
                float aa=max(.001,max(footprint.x,footprint.y));
                float frame=saturate((min(.16-cover.x,.32-cover.y))/aa+.5);
                float grille=saturate((min(.13-cover.x,.284-cover.y))/aa+.5);
                float slit=saturate((.014-abs(frac(uv.y*18)-.5)/18)/aa+.5);
                col=lerp(col,half3(.093,.109,.121)*(1-.74*slit*grille),frame);
                float stripe=abs(abs(uv.x)-1.85);
                if(abs(p.x)<2 && p.z>21 && stripe<.052 && frac(uv.y/2.4)<.66)col=half3(.9,.63,.205);
            }else if(_Style>2.5 && _Style<3.5){
                col*=1-.26*joint(uv/float2(3,1.5),.004)+.15*patina;
                if(side){
                    float2 pin=abs(frac(uv/float2(1.5,.75))-.5)*float2(1.5,.75);
                    float hole=length(pin-float2(.54,.22));
                    float aa=max(.002,max(footprint.x,footprint.y));
                    col*=1+.07*(value(uv*float2(6,.43))-.5)-.38*saturate((.023-hole)/aa+.5)*saturate(.05/aa);
                    float streak=value(float2(uv.x*8,uv.y*.34));
                    col*=1-.24*smoothstep(.6,.88,streak)*(1-smoothstep(0,1.1,p.y+patina*.27));
                    if(p.y<.43 && p.y>.34)col=lerp(col,half3(.87,.31,.045),.57);
                }
            }else if(_Style>3.5){
                if(side){
                    col*=1+.09*(value(uv*float2(1,5))-.5);
                    col=lerp(col,half3(.42,.215,.093),.34*(1-smoothstep(.04,.82,p.y+patina*.2)));
                }
                else if(n.y>.65){
                    float drift=smoothstep(.42,.86,value(uv*.24+patina*.4));
                    col=lerp(col,col*half3(1.21,1.12,.99),drift);
                    float grain=hash(floor(uv*8));
                    float fleckSize=length(frac(uv*8)-.5);
                    col*=1-.26*step(.95,grain)*(1-smoothstep(.06,.18,fleckSize))*saturate(1-25*max(footprint.x,footprint.y));
                }
                float ripples=sin(uv.y*35+uv.x*9+value(uv*.9)*6);
                col*=half3(1.07,.988,.91)*(1+(side?0:.064)*ripples*saturate(1-30*footprint.y)+.12*patina);
            }
            col*=1+.104*patina+.20*fleck;
            if(side)col*=.76+.24*smoothstep(-.1,1.25,p.y);
            Light sun=GetMainLight(TransformWorldToShadowCoord(p));
            half shade=RangeShade(p);
            half3 fill=lerp(half3(.25,.29,.34),half3(.55,.62,.7),saturate(n.y*.5+.5));
            half3 lit=fill*(1-.19*shade)+sun.color*saturate(dot(n,sun.direction))*min(sun.shadowAttenuation,1-.83*shade);
            return half4(col*lit,1);
        }
        ENDHLSL
    }
    UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    UsePass "Universal Render Pipeline/Lit/DepthOnly"
    UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
}
