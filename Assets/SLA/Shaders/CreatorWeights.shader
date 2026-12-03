// The Character Creator's WEIGHTS tab (ported 2026-12-03 from MokkiWeekend Hidden/Mokki/CastWeights): the character drawn in
// its vertex colours (one joint's weight as a heat map) with a little form shading from the view so the shape still
// reads. Opaque; writes depth and depth-normals like any body. ProjectSetup gives it a material in Resources/SLA/ShaderRefs
// so the player includes it (found by name at runtime).
Shader "SLA/CreatorWeights"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        struct A { float4 p : POSITION; float3 n : NORMAL; float4 c : COLOR; };
        struct V { float4 p : SV_POSITION; float3 n : TEXCOORD0; float3 w : TEXCOORD1; float4 c : COLOR; };
        V vert(A i)
        {
            V o; o.w = TransformObjectToWorld(i.p.xyz); o.p = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(i.n); o.c = i.c;
            return o;
        }
        ENDHLSL
        Pass
        {
            Name "Weights"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.n); float3 v = normalize(GetWorldSpaceViewDir(i.w));
                float l = 0.50 + 0.50 * saturate(dot(n, normalize(v + float3(0.25, 0.55, 0.0))));
                float rim = pow(1.0 - saturate(dot(n, v)), 3.0) * 0.18;
                return half4(i.c.rgb * l + rim, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Back ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(V i) : SV_Target { return i.p.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
