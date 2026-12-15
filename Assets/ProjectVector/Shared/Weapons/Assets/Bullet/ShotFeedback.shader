Shader "Vector/ShotFeedback"
{
    Properties { _Kind ("0 Mark, 1 Trace, 2 Spark", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Kind;
            CBUFFER_END
            struct Input { float3 pos : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varying { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Varying Vert(Input v)
            {
                Varying o;
                o.pos = TransformObjectToHClip(v.pos);
                o.uv = v.uv;
                // Interpolate the trail length in screen space, even at steep view angles.
                if (_Kind > .5 && _Kind < 1.5) o.uv.x *= o.pos.w;
                o.color = v.color;
                return o;
            }
            half4 Frag(Varying i) : SV_Target
            {
                float2 p = 2 * i.uv - 1;
                float r = length(p);
                float a = atan2(p.y, p.x + 1e-6);
                if (_Kind < 0.5)
                {
                    float edge = r + 0.05 * sin(9*a) + 0.04 * sin(17*a);
                    float rim = smoothstep(.42,.59,edge);
                    return half4(lerp(half3(.012,.009,.008),half3(.55,.49,.41),rim),
                                 (1 - smoothstep(.62,.94,edge)) * (1 - .38*rim));
                }
                if (_Kind < 1.5)
                {
                    float t = saturate(i.uv.x * i.pos.w);
                    float age = 1 - i.color.a;
                    float tail = smoothstep(-.18, .18, t - age * age);
                    float opacity = tail * (1 - smoothstep(.2, 1, age)) * lerp(.54, 1, t);
                    float across = abs(p.y);
                    float core = 1 - smoothstep(.13, .46, across);
                    float halo = 1 - smoothstep(.32, 1, across);
                    half3 color = lerp(half3(.85,.21,.018),half3(1,.95,.73),core);
                    return half4(color, opacity * (.55 * halo + .45 * core));
                }
                float ray = pow(abs(cos(5*a + .65*sin(3*a))), 14);
                float glow = 1 - smoothstep(.1,.52,r);
                float sparks = ray * (1 - smoothstep(.4,1,r));
                return half4(lerp(half3(1,.09,.014),half3(1,1,.86),glow),saturate(glow+sparks));
            }
            ENDHLSL
        }
    }
}
