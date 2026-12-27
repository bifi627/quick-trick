// A puff of powder snow on a particle's square: a soft ball with an uneven edge, bright where the sun is and blue away from it.
Shader "Quick Trick/Powder"
{
    Properties
    {
        _Light ("In the sun", Color) = (1, 1, 1, 1)
        _Shade ("Away from the sun", Color) = (0.45, 0.6, 0.88, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Light, _Shade;
            CBUFFER_END

            struct Corner { float4 position : POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct Pixel { float4 onScreen : SV_POSITION; float2 uv : TEXCOORD0; half2 seedAndStrength : TEXCOORD1; half3 sun : TEXCOORD2; };

            Pixel Vertex(Corner corner)
            {
                Pixel pixel;
                float3 inView = TransformWorldToView(TransformObjectToWorld(corner.position.xyz));
                pixel.onScreen = TransformWViewToHClip(inView);
                // As deep as if it were nearer, or the flat square would cut into the ground with a straight line.
                float4 nearer = TransformWViewToHClip(inView + float3(0, 0, 0.7));
                pixel.onScreen.z = nearer.z / nearer.w * pixel.onScreen.w;
                pixel.uv = corner.uv * 2 - 1;
                pixel.seedAndStrength = corner.colour.ra; // red is no colour here, but makes each puff another shape
                pixel.sun = TransformWorldToViewDir(_MainLightPosition.xyz);
                return pixel;
            }

            half4 Fragment(Pixel pixel) : SV_Target
            {
                float2 at = pixel.uv;
                half away = length(at);
                float turn = atan2(at.y, at.x), seed = pixel.seedAndStrength.x * 40;
                half lumps = 0.06 * sin(turn * 2 + seed) + 0.05 * sin(turn * 3 - seed * 1.7) + 0.02 * sin(turn * 7 + seed * 2.3);
                half ball = saturate((0.82 + lumps - away) / 0.6);
                half3 normal = half3(at, sqrt(saturate(1 - away * away)));
                half lit = smoothstep(-0.35, 0.95, dot(normal, pixel.sun));
                return half4(lerp(_Shade.rgb, _Light.rgb, lit), ball * ball * (3 - 2 * ball) * pixel.seedAndStrength.y);
            }
            ENDHLSL
        }
    }
}
