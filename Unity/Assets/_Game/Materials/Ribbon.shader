// The trail of a trick and the light that flies to the score: one colour per corner, seen from both sides. Soft towards the edges where uv.x goes from -1 to 1.
Shader "Quick Trick/Ribbon"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct Corner { float4 position : POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct Pixel { float4 onScreen : SV_POSITION; half4 colour : COLOR; float across : TEXCOORD0; };

            Pixel Vertex(Corner corner)
            {
                Pixel pixel;
                pixel.onScreen = TransformObjectToHClip(corner.position.xyz);
                pixel.colour = half4(SRGBToLinear(corner.colour.rgb), corner.colour.a);
                pixel.across = corner.uv.x;
                return pixel;
            }

            half4 Fragment(Pixel pixel) : SV_Target 
            {
                half soft = 1 - pixel.across * pixel.across;
                return half4(pixel.colour.rgb, pixel.colour.a * soft * soft);
            }
            ENDHLSL
        }
    }
}
