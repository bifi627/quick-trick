// The board at the highest multiplier, drawn over it as a second material: bright, with a white sheen that runs from the tail to the nose.
Shader "Quick Trick/Blaze"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.82, 0.1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            struct Corner { float4 position : POSITION; };
            struct Pixel { float4 onScreen : SV_POSITION; float3 place : TEXCOORD0; };

            Pixel Vertex(Corner corner)
            {
                Pixel pixel;
                pixel.onScreen = TransformObjectToHClip(corner.position.xyz);
                pixel.place = corner.position.xyz;
                return pixel;
            }

            half4 Fragment(Pixel pixel) : SV_Target
            {
                half sheen = smoothstep(0.75, 1, sin((pixel.place.z + pixel.place.x * 0.6) * 5 - _Time.y * 14));
                return half4(lerp(_Color.rgb, 1, sheen), 0.9);
            }
            ENDHLSL
        }
    }
}
