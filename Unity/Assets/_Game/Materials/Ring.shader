// A ring for the particle system that shows it: it gets thinner as the particle's colour gets more transparent. Drawn by calculation, so it is sharp at any size.
Shader "Quick Trick/Ring"
{
    Properties
    {
        _Thick ("Thickness at the start, as a share of the radius", Range(0, 1)) = 0.35
    }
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

            CBUFFER_START(UnityPerMaterial)
                half _Thick;
            CBUFFER_END

            struct Corner { float4 position : POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct Pixel { float4 onScreen : SV_POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };

            Pixel Vertex(Corner corner)
            {
                Pixel pixel;
                pixel.onScreen = TransformObjectToHClip(corner.position.xyz);
                pixel.colour = corner.colour;
                pixel.uv = corner.uv * 2 - 1;
                return pixel;
            }

            half4 Fragment(Pixel pixel) : SV_Target
            {
                float away = length(pixel.uv), soft = fwidth(away);
                float inner = 1 - _Thick * pixel.colour.a;
                half ring = smoothstep(1, 1 - 1.5 * soft, away) * smoothstep(inner - 1.5 * soft, inner, away);
                return half4(pixel.colour.rgb, ring * saturate(pixel.colour.a * 2));
            }
            ENDHLSL
        }
    }
}
