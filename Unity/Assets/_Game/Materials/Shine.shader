// Drawn over a model as a second material: a band of light at one height, and light along the model's edges.
Shader "Quick Trick/Shine"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _Height ("Height of the band's middle in the world", Float) = 0
        _Wide ("Half its width in metres", Float) = 0.3
        _Edge ("Light along the edges", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Height;
                float _Wide;
                half _Edge;
            CBUFFER_END

            struct Corner { float4 position : POSITION; float3 normal : NORMAL; };
            struct Pixel { float4 onScreen : SV_POSITION; float3 world : TEXCOORD0; half3 normal : TEXCOORD1; };

            Pixel Vertex(Corner corner)
            {
                Pixel pixel;
                pixel.world = TransformObjectToWorld(corner.position.xyz);
                pixel.normal = TransformObjectToWorldNormal(corner.normal);
                pixel.onScreen = TransformWorldToHClip(pixel.world);
                return pixel;
            }

            half4 Fragment(Pixel pixel) : SV_Target
            {
                half band = smoothstep(_Wide, _Wide * 0.4, abs(pixel.world.y - _Height));
                half edge = _Edge * pow(1 - saturate(dot(normalize(pixel.normal), GetWorldSpaceNormalizeViewDir(pixel.world))), 2);
                return half4(_Color.rgb, _Color.a * saturate(band + edge));
            }
            ENDHLSL
        }
    }
}
