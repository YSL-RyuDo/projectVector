Shader "Vector/Environment/Range Panel"
{
    Properties
    {
        _BaseColor ("Panel", Color) = (.84,.845,.81,1)
        _Accent ("Stripe", Color) = (.99,.58,.19,1)
        _Trim ("Trim", Color) = (.22,.30,.36,1)
        // URP Lit depth passes read _Cull. Match the visible pass on one-sided walls.
        [HideInInspector] _Cull ("Depth culling", Float) = 2
        _Deck ("Deck surface", Float) = 0
        [NoScaleOffset] _RangeSun ("Static sun heights", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _Accent, _Trim;
                float _Deck;
            CBUFFER_END
            #include "../Regions/SunVisibility.hlsl"
            struct Varyings { float4 positionCS:SV_POSITION; float3 p:TEXCOORD0; half3 n:TEXCOORD1; };
            Varyings Vert(float4 positionOS:POSITION, float3 normalOS:NORMAL)
            {
                Varyings o;
                o.p = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.p);
                o.n = TransformObjectToWorldNormal(normalOS);
                return o;
            }

            half4 Frag(Varyings i):SV_Target
            {
                float3 p = i.p;
                half3 n = normalize(i.n);
                bool side = abs(n.y) < .55;
                float along = abs(n.x) > abs(n.z) ? p.z : p.x;
                float2 uv = side ? float2(along,p.y) : p.xz;
                float2 size = side ? float2(3,1.5) : float2(3,3);
                float2 local = frac(uv/size);
                float2 edge = min(local,1-local)*size;
                float2 aa = max(fwidth(uv),.0001);
                float2 seam = saturate((.012-edge)/aa+.5)*saturate(.085/aa);
                float variation = frac(dot(floor(uv/size),float2(.371,.618)));
                half3 paint = _BaseColor.rgb * (.94+.12*variation);
                // Fine surface grain fades with distance to avoid shimmer.
                float2 cell = floor(uv*90);
                float grain = frac(52.982 * frac(dot(cell, float2(.06711,.00584))))-.5;
                paint *= 1 + .07 * grain * saturate(1-18*max(aa.x,aa.y));
                if (side && _Deck < .5)
                {
                    // Dark kick plate, recessed top band and safety stripe.
                    float band = frac(p.y/6)*6;
                    paint = lerp(paint, _Trim.rgb, 1-smoothstep(.46,.48,band));
                    paint = lerp(paint, _Trim.rgb, smoothstep(4.56,4.58,band));
                    paint *= .8+.2*smoothstep(.55,2.2,band);
                    paint = lerp(paint, _Accent.rgb, 1-smoothstep(.13,.15,abs(band-.77)));
                    float slot = step(4.68,band)*step(band,4.79)*step(.07,local.x)*step(local.x,.29);
                    paint = lerp(paint, _Accent.rgb, slot);
                    // Recessed service hatch and latch in alternating wall modules.
                    float2 hatch=abs(float2(frac((along+2.5)/9)*9-4.5,band-1.36));
                    float frame=max(hatch.x-.32,hatch.y-.38);
                    float width=max(.001,max(aa.x,aa.y));
                    float outline=saturate((.012-abs(frame))/width+.5)*saturate(.034/width);
                    paint=lerp(paint,_Trim.rgb,.18*saturate(-frame/width)+.62*outline);
                    if(hatch.x<.10 && hatch.y<.028)paint=lerp(paint,_Trim.rgb,.65*saturate(.08/width));
                    // Flush ventilation grilles in alternate upper service bays.
                    float2 d = abs(float2(frac((along-1.5)/12+.5)*12-6,band-4.235));
                    float2 border = saturate((float2(.98,.25)-d)/aa+.5);
                    float2 opening = saturate((float2(.91,.182)-d)/aa+.5);
                    half louvre = lerp(.55,frac((band-4.235)*11),saturate(1-10*aa.y));
                    paint = lerp(paint,_Trim.rgb*1.7,border.x*border.y);
                    paint = lerp(paint,_Trim.rgb*(.37+1.18*louvre),opening.x*opening.y);
                    float stud = length(edge-.09);
                    paint *= 1-.46*(1-smoothstep(.016,.024,stud))*saturate(.02/max(aa.x,aa.y));
                }
                else if (_Deck > .5)
                {
                    // Separate raised platforms and inclined sections from level pavement.
                    paint *= 1-.15*smoothstep(.1,1.1,p.y);
                    float ramp = smoothstep(.003,.015,1-abs(n.y));
                    float tread = smoothstep(.79,.86,frac(p.y*6));
                    paint *= 1 - ramp*(.12+.22*tread);
                    // Anti-slip diamond embossing on the ramps only; fade before aliasing.
                    float2 rib=abs(frac(float2(uv.x+uv.y,uv.x-uv.y)*8)-.5);
                    paint*=1+.105*ramp*saturate(1-24*max(aa.x,aa.y))*(1-smoothstep(.02,.12,min(rib.x,rib.y)));
                    // Recessed corner screws and brushed, raised deck lips.
                    float stud=length(edge-.13);
                    paint*=1-.42*(1-smoothstep(.018,.032,stud))*saturate(.035/max(.001,max(aa.x,aa.y)));
                    float rim=abs(min(edge.x,edge.y)-.046);
                    paint*=1+.14*(1-smoothstep(.007,.019,rim))*saturate(.04/max(.001,max(aa.x,aa.y)));
                }
                paint *= 1-max(seam.x,seam.y)*.45;
                Light sun = GetMainLight(TransformWorldToShadowCoord(p));
                half3 ambient = max(SampleSH(n),half3(.22,.27,.33));
                // Combine with dynamic shadows without double-darkening at high quality.
                half shade = RangeShade(p);
                half direct = min(1-.84h*shade, sun.shadowAttenuation);
                half3 lit = ambient * (1-.12h*shade) + sun.color * saturate(dot(n,sun.direction)) * direct;
                return half4(paint * lit,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
