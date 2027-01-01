// Drawn over a coin as a second material: changes no colour, only notes in the stencil where a coin is in sight. SeenThrough reads it.
Shader "Quick Trick/Coin mark"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ColorMask 0
            ZWrite Off
            Offset -1, -1
            Stencil { Ref 1 Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 Vertex(float4 position : POSITION) : SV_POSITION { return TransformObjectToHClip(position.xyz); }
            half4 Fragment() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
