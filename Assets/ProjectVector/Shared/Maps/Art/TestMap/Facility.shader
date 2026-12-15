Shader "Vector/Environment/Facility"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Output { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; half4 paint:COLOR; };
            Output Vert(float4 vertex:POSITION, float3 normal:NORMAL, half4 color:COLOR)
            {
                Output o;
                o.world = TransformObjectToWorld(vertex.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.paint = color;
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 n = normalize(i.normal);
                half3 sky = lerp(half3(.18,.21,.25), half3(.51,.63,.78), n.y*.5+.5);
                half3 light = sky + sun.color * saturate(dot(n,sun.direction))*sun.shadowAttenuation;
                // Alpha controls retroreflective paint without additive bloom.
                return half4(i.paint.rgb * lerp(light,1.0h,i.paint.a),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
