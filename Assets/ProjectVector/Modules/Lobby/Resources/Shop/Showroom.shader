Shader "ProjectVector/Showroom"
{
    Properties
    {
        [PerRendererData] _MainTex("UI",2D)="white"{}
        _City("Skyline",2D)="gray"{}
        _Art("Portrait",2D)="black"{}
        _Crop("Portrait rect",Vector)=(0,0,1,1)
        _Accent("Palette",Color)=(.6,.8,1,1)
        _Hero("Character",Float)=0
        _ArtOffset("Portrait offset",Float)=0
        _Myth("Reveal",Float)=0
        _Receipt("Weapon receipt",Float)=0
        _Summary("Reward list",Float)=0
        _Progress("Entrance",Float)=1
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
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half alpha:COLOR; };
            v2f vert(appdata_full v)
            {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy; o.alpha=v.color.a;
                return o;
            }
            sampler2D _City, _Art;
            float4 _Crop, _Accent;
            float _Progress, _Hero, _Myth, _ArtOffset, _Receipt, _Summary;

            float3 displayColor(float3 x)
            {
                #ifndef UNITY_COLORSPACE_GAMMA
                    return LinearToGammaSpace(x);
                #else
                    return x;
                #endif
            }
            float falloff(float2 d) { return exp2(-dot(d,d)); }
            float3 studio(float2 uv)
            {
                float2 p=uv-float2(.52,.202);
                float window=uv.x + uv.y*.34 - .09*(1-_Progress);
                float panes=smoothstep(.45,.54,window)-smoothstep(.62,.65,window)
                          + smoothstep(.665,.69,window)-smoothstep(.82,.9,window);
                float3 wall=lerp(float3(.43,.52,.64),float3(.70,.78,.86),uv.y);
                wall += (.13*panes+.024)*float3(1,.99,.94);
                wall += (displayColor(_Accent.rgb)-.56)*falloff((p-float2(.05,.27))*float2(4,2))*.18;
                float3 floorTint=lerp(float3(.64,.72,.81),float3(.80,.86,.93),saturate(uv.y*3.5));
                floorTint+=.048*panes;
                float3 c=lerp(floorTint,wall,smoothstep(.28,.4,uv.y));
                c=lerp(c,float3(.82,.87,.92),smoothstep(.18,.32,abs(p.x)));
                float shade=falloff(p*float2(10,50))*.16;
                shade+=_Hero*(falloff(p*float2(22,182))*.31 + .10*falloff(float2(p.x*7,(p.y+p.x*.15)*61)));
                return c*(1-shade*_Progress);
            }
            // Sparse floating flecks in two focal planes.
            float sparks(float2 p,float scale,float speed)
            {
                p=p*float2(1.78,1)*scale - float2(.45,1)*(_Time.y*speed+_Progress*1.3);
                float2 cell=floor(p);
                float2 rnd=frac(sin(float2(dot(cell,float2(32.7,18.4)),dot(cell,float2(9.4,53.1))))*1745.39);
                float2 d=frac(p)-(.12+.76*rnd);
                d.x-=d.y*.45;
                float a=.5+.5*sin(_Time.y*2+43*rnd.x);
                return a*a*(falloff(d*float2(48,22))+.23*falloff(d*10))*smoothstep(.36,.7,rnd.y);
            }
            // Tint only the reveal portrait. Keep the original ink lines, skin and highlights.
            float3 tintPortrait(float3 paint, float3 accent)
            {
                float y=dot(paint,float3(.26,.64,.10));
                float3 mid=lerp(accent*.68,accent,smoothstep(.2,.75,y));
                float3 ink=lerp(float3(.018,.028,.068),mid,smoothstep(.035,.60,y));
                float3 tint=lerp(ink,float3(1,.99,.98),smoothstep(.55,1,y));
                float skin=smoothstep(.72,.95,paint.r)*smoothstep(.52,.80,paint.g)
                         *smoothstep(.41,.72,paint.b)*smoothstep(.0,.10,paint.r-paint.b);
                float strength=.81*smoothstep(.04,.28,y)*(1-.77*skin);
                return lerp(paint,tint,strength);
            }
            // The halo opens on the same beat as the model light and the mythic sound.
            float3 halo(float2 p, float t, float3 tint)
            {
                float r=length(p);
                float phase=atan2(p.y,p.x+.00001);
                float beat=exp2(-125*(t-.29)*(t-.29));
                float ring=.14+.18*smoothstep(.08,.47,t);
                float rim=abs(r-ring);
                float petals=pow(saturate(.5+.5*cos(phase*12-4*t-_Time.y*.17)),8);
                float slits=step(.33,frac(phase*15.2789-.4*t));
                float glint=pow(saturate(cos(phase-5*t+_Time.y*.41)),17);
                float3 gold=float3(1,.69,.25);
                float3 c=gold*((.4+glint)*exp2(-rim*430)+.26*exp2(-rim*62));
                c+=gold*(.46+glint)*slits*exp2(-abs(rim-.013)*570);
                c+=gold*.43*exp2(-abs(r-ring*.88)*460);
                c+=lerp(tint,gold,.6)*petals*(.22+beat)*exp2(-9*abs(r-ring));
                c+=gold*beat*(.78*exp2(-abs(p.y)*74)+.42*exp2(-5*r));
                c+=float3(1,.91,.65)*exp2(-abs(r-(.01+t*.93))*155)*(1-smoothstep(.32,.72,t));
                return c*smoothstep(.03,.27,t);
            }

            float3 honors(float2 uv)
            {
                float t=_Progress;
                float intro=1-smoothstep(.08,.74,t);
                float2 p=uv-float2(.651,.094);
                float2 landscape=(uv-.5)*float2(.82,.89)*(1-.13*intro)+float2(.5,.46);
                float3 scene=displayColor(tex2D(_City,landscape).rgb);
                float luma=dot(scene,float3(.24,.63,.13));
                float3 night=float3(.035,.066,.135);
                float3 gold=float3(1,.72,.35);
                float3 c=night + scene*.23 + float3(.16,.13,.14)*luma;
                float across=uv.x-.31*uv.y+.14*intro;
                float sun=falloff((p-float2(.052,.32))*float2(3.9,1.95));
                float beam=smoothstep(.27,.48,across)-smoothstep(.55,.69,across);
                beam+=.32*(smoothstep(.56,.60,across)-smoothstep(.61,.635,across));
                float3 accent=displayColor(_Accent.rgb);
                float3 backlight=lerp(gold,accent,.56*_Hero);
                c+=backlight*(.21*beam+.41*sun)*(.58+.84*luma);
                c+=accent*falloff((p-float2(-.08,.5))*float2(5,2.3))*.27;
                float horizon=smoothstep(.16,.21,uv.y);
                float3 floorTint=night + (.065+.34*falloff(p*float2(4,6)))*gold;
                floorTint+=gold*.13*falloff(p*float2(18,4));
                c=lerp(floorTint,c,horizon);
                c*=1-.33*falloff(p*float2(7,35))-.4*_Hero*falloff(p*float2(19,140));
                c*=1-.50*smoothstep(.85,1.05,uv.x);

                // Match the portrait crop authored for the roster and preserve its proportions.
                float2 center=(uv-float2(.651,.605))*float2(1.778,1);
                c*=1-.36*smoothstep(.18,.57,length(center));
                c+=halo(center,t,accent)*smoothstep(.18,.32,uv.y);
                c+=gold*(.24+.55*intro)*exp2(-abs(p.y)*95)*exp2(-abs(p.x)*4);
                c+=accent*.13*exp2(-abs(p.y)*17);
                float split=uv.x-.155*uv.y-.315+.043*intro;
                float2 artUV=(uv-float2(.166+_ArtOffset,.64))*float2(1.98,1.114)*(1-.14*intro)+.5;
                float4 art=tex2D(_Art,_Crop.xy+saturate(artUV)*_Crop.zw);
                float3 plate=lerp(night,float3(.14,.18,.27)+accent*.34,uv.y);
                plate=lerp(plate,night+scene*.23,1-_Hero);
                plate=lerp(night,plate,smoothstep(-.05,.04,artUV.x));
                plate=lerp(float3(.022,.035,.085),plate,smoothstep(.28,.73,uv.y));
                c=lerp(plate,c,smoothstep(-.001,.001,split));
                float steel=abs(split);
                c+=gold*(1-smoothstep(.0005,.0014,steel))*(.2+.7*uv.y);
                c+=gold*exp2(-steel*85)*(.18+.55*intro);
                c+=gold*(sparks(uv,12,.38)+sparks(uv,7,.62))*(.24+smoothstep(.25,.68,uv.x));
                float pulse=1-smoothstep(0,.175,abs(t-.29));
                c+=float3(1,.84,.56)*pulse*pulse*(.17+.68*sun);
                float3 portrait=tintPortrait(displayColor(art.rgb),accent);
                float coverage=art.a*_Hero*smoothstep(.34,.62,uv.y)*(1-smoothstep(-.009,-.002,split));
                coverage*=smoothstep(.0,.025,artUV.x)*smoothstep(0,.04,artUV.y);
                return lerp(c*(.32+.68*smoothstep(0,.3,t)),portrait,coverage*smoothstep(0,.25,t));
            }
            float3 weaponReceipt(float2 uv)
            {
                float t=_Progress;
                float3 accent=displayColor(_Accent.rgb);
                float2 p=(uv-float2(.5,.60))*float2(1.778,1);
                float x=p.x-.43*p.y;
                float3 scene=displayColor(tex2D(_City,(uv-.5)*(.95-.07*t)+.5).rgb);
                float luma=dot(scene,float3(.24,.63,.13));
                float3 base=float3(.025,.043,.086);
                float spot=falloff(p*float2(1.95,3.85));
                float3 color=base+accent*(.08+.68*spot)+spot*.22;
                color+=accent*(luma-.36)*.32*smoothstep(.12,.58,abs(p.x));
                // Backlit angled glass with a travelling band of reflected light.
                float glass=abs(x)+.095*(1-t);
                color+=accent*(.10*smoothstep(.52,.525,glass)-.14*smoothstep(.59,.592,glass));
                color+=accent*(1-smoothstep(0,.002,abs(glass-.54)))*.33;
                color+=accent*(1-smoothstep(0,.005,abs(glass-.575)))*.68;
                color+=accent*exp2(-48*abs(glass-.575))*.21;
                float r=length(p);
                float arc=1-smoothstep(.0006,.0022,abs(r-(.30+.06*t)));
                color+=accent*.35*arc*smoothstep(.18,.27,abs(p.x));
                color+=accent*(sparks(uv,13,.27)+.44*sparks(uv,7,.45))*.55;
                if (_Myth>.5)
                {
                    float3 gold=float3(1,.68,.24);
                    float2 crown=float2(p.x,p.y*1.08);
                    color=lerp(float3(.046,.023,.062),color,.66);
                    color+=halo(crown,t,gold);
                    float shard=abs(abs(p.x)+.42*p.y-.62-.20*(1-t));
                    color+=gold*(exp2(-shard*270)+.23*exp2(-shard*32));
                    color+=gold*(sparks(uv,8,.9)+sparks(uv,17,.45))*.83;
                    color+=gold*.18*falloff(p*float2(1.7,6));
                    base=float3(.048,.027,.068);
                }
                float band=x+1.15-2.3*t;
                color+=float3(.65,.83,1)*.3*exp2(-42*band*band);
                color=lerp(base,color,smoothstep(.12,.47,uv.y)*(1-.62*smoothstep(.75,1,uv.y)));
                // Fine rules either side of the rarity. Fade the stage below the model.
                float a=abs(p.x);
                float ruleMask=(1-smoothstep(.0006,.0016,abs(uv.y-.904)))*step(.146,a);
                color+=ruleMask*accent*.74*(1-smoothstep(.16,.45,a));
                color+=accent*.92*step(.146,a)*step(a,.179)*step(abs(uv.y-.904),.003);
                return color*(.52+.48*t);
            }
            float3 rewardList(float2 uv)
            {
                float2 p=uv-.5;
                float3 scene=displayColor(tex2D(_City,uv).rgb);
                float3 base=float3(.016,.036,.079)+scene*float3(.17,.23,.34);
                float d=abs(p.x)-.24*uv.y;
                base+=float3(.12,.23,.36)*falloff(float2(1.5*p.x,2.35*(uv.y-.69)));
                base+=float3(.08,.12,.17)*smoothstep(.20,.21,d)*(1-smoothstep(.24,.26,d));
                base*=.50+.5*smoothstep(.02,.54,uv.y);
                float3 gold=float3(1,.74,.40);
                base+=gold*.17*falloff(float2(p.x*5,(uv.y-.905)*9));
                base+=gold*(.18*exp2(-abs(d-.254)*400)+sparks(uv,11,.19)*.33);
                return base;
            }
            half4 frag(v2f i):SV_Target
            {
                float3 rgb;
                UNITY_BRANCH if (_Summary>.5) rgb=rewardList(i.uv);
                else if (_Receipt>.5) rgb=weaponReceipt(i.uv);
                else if (_Myth>.5) rgb=honors(i.uv);
                else rgb=studio(i.uv);
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb=GammaToLinearSpace(saturate(rgb));
                #endif
                return half4(rgb,i.alpha);
            }
            ENDCG
        }
    }
}
