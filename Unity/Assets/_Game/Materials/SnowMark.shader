// What the board and the rider press into the snow: a picture of slopes, laid over the track. Flat, but it takes the light as a groove would.
Shader "Quick Trick/Snow Mark"
{
    Properties
    {
        _Snow ("Snow", Color) = (0.95, 0.97, 1, 1)
        _Crease ("Colour in the creases", Color) = (0.62, 0.74, 0.92, 1)
        [NoScaleOffset] _Relief ("Relief (slope across, slope along, open to the sky)", 2D) = "grey" {}
        [NoScaleOffset] _BaseMap ("Mark (slope across, slope along, open to the sky, strength)", 2D) = "grey" {}
        _Size ("Metres of the relief, across and along", Vector) = (8, 16, 0, 0)
        _Strength ("Strength of the relief", Range(0, 3)) = 1
        _Soft ("How far the light reaches around", Range(0, 1)) = 0.35
        _Rim ("Bright edge", Range(0, 1)) = 0.15
        _Sparkle ("Sparkle", Range(0, 2)) = 0.6
        _SparkleTo ("Sparkles up to (metres from the camera)", Float) = 14
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-100" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Snow, _Crease;
                float4 _Size;
                half _Strength, _Soft, _Rim, _Sparkle;
                float _SparkleTo;
            CBUFFER_END
            TEXTURE2D(_Relief);
            SAMPLER(sampler_Relief);
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            #include "Snow.hlsl"

            struct Corner { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Pixel { float4 onScreen : SV_POSITION; float3 at : TEXCOORD0; half3 normal : TEXCOORD1; float2 uv : TEXCOORD2; };

            Pixel Vertex(Corner corner)
            {
                Pixel pixel;
                pixel.at = TransformObjectToWorld(corner.position.xyz);
                pixel.onScreen = TransformWorldToHClip(pixel.at);
                pixel.normal = TransformObjectToWorldNormal(corner.normal);
                pixel.uv = corner.uv;
                return pixel;
            }

            half4 Fragment(Pixel pixel) : SV_Target
            {
                half4 relief = SAMPLE_TEXTURE2D(_Relief, sampler_Relief, pixel.at.xz / _Size.xy);
                half4 mark = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, pixel.uv);
                half2 slope = (mark.rg * 2 - 1) * 1.5 + ReliefSlope(relief) * 0.5;
                half3 colour = SnowColour(pixel.at, pixel.normal, slope, mark.b);
                return half4(BlendDistanceFog(colour, pixel.onScreen), mark.a);
            }
            ENDHLSL
        }
    }
}
