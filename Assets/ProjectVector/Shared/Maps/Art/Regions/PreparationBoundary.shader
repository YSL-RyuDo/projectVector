Shader "Vector/Environment/Preparation boundary"
{
    Properties
    {
        _Color ("Boundary tint", Color) = (0.26, 0.91, 0.91, 0.84)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "Boundary"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            struct Varyings
            {
                float4 clipPos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };

            Varyings Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                o.worldPos = TransformObjectToWorld(positionOS);
                o.clipPos = TransformWorldToHClip(o.worldPos);
                o.normal = TransformObjectToWorldNormal(normalOS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Mark the near face of the blocking volume without projecting onto scenery.
                float3 p = i.worldPos;
                float fade = 1.0 - smoothstep(6.0, 13.0, distance(p, GetCameraPositionWS()));
                float h = frac(p.y - 0.25) - 0.5;
                float across = abs(i.normal.x) > abs(i.normal.z) ? p.z : p.x;
                float aa = max(fwidth(p.y), 0.001);
                float stripe = 1.0 - smoothstep(0.009, 0.009 + aa, abs(h));
                float dash = 1.0 - smoothstep(0.32, 0.34, abs(frac(across * 1.25 + h * 1.3) - 0.5));
                float glow = saturate(1.0 - abs(h) * 8.0);
                float strength = stripe * dash + 0.12 * glow * glow;
                float visibility = saturate(1.0 - abs(i.normal.y)) * fade;
                return half4(_Color.rgb, _Color.a * visibility * saturate(strength));
            }
            ENDHLSL
        }
    }
}
