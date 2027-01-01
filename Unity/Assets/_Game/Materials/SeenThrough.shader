// Drawn over a rock as a second material: the part of it that is behind a coin, so that it shows through the coin.
Shader "Quick Trick/Seen through"
{
    Properties
    {
        _BaseMap ("Colours", 2D) = "white" {}
        _Show ("How much of the rock is seen: 1 covers the coin", Range(0, 1)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-19" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Greater
            Stencil { Ref 1 Comp Equal Pass Zero } // each pixel once, also where two stones are behind each other

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half _Show;
            CBUFFER_END

            struct Corner { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Pixel { float4 onScreen : SV_POSITION; half3 normal : TEXCOORD0; float2 uv : TEXCOORD1; };

            Pixel Vertex(Corner corner)
            {
                Pixel pixel;
                pixel.onScreen = TransformObjectToHClip(corner.position.xyz);
                pixel.normal = TransformObjectToWorldNormal(corner.normal);
                pixel.uv = corner.uv;
                return pixel;
            }

            half4 Fragment(Pixel pixel) : SV_Target
            {
                half3 normal = normalize(pixel.normal);
                Light sun = GetMainLight();
                // ponytail: no shadow of a tree on this part of the rock. Take the light from Snow.hlsl if that is ever seen.
                half3 light = sun.color * saturate(dot(normal, sun.direction)) + SampleSH(normal);
                half3 colour = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, pixel.uv).rgb * light;
                return half4(BlendDistanceFog(colour, pixel.onScreen), _Show);
            }
            ENDHLSL
        }
    }
}
