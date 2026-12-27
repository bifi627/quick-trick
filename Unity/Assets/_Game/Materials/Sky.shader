// The sky: three colours above each other. The lowest is also the colour of the fog, so the ground fades into the sky without an edge.
Shader "Quick Trick/Sky"
{
    Properties
    {
        _Horizon ("Horizon", Color) = (0.94, 0.94, 0.98, 1)
        _Middle ("Middle", Color) = (0.68, 0.78, 0.94, 1)
        _Top ("Top", Color) = (0.35, 0.58, 0.87, 1)
        _MistTo ("Height up to which it is all horizon", Range(0, 0.5)) = 0
        _MiddleAt ("Height of the middle", Range(0.01, 0.99)) = 0.14
        _TopAt ("Height of the top", Range(0.02, 1)) = 0.42
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Horizon, _Middle, _Top;
                float _MistTo, _MiddleAt, _TopAt;
            CBUFFER_END

            struct Corner { float4 onScreen : SV_POSITION; float3 direction : TEXCOORD0; };

            // Runs once per corner of the sky's box.
            Corner Vertex(float4 position : POSITION)
            {
                Corner corner;
                corner.onScreen = TransformObjectToHClip(position.xyz);
                corner.direction = position.xyz;
                return corner;
            }

            // Runs once per pixel: the higher it looks, the further it is from the horizon's colour.
            half4 Fragment(Corner pixel) : SV_Target
            {
                float height = normalize(pixel.direction).y;
                half4 low = lerp(_Horizon, _Middle, saturate((height - _MistTo) / (_MiddleAt - _MistTo)));
                return lerp(low, _Top, saturate((height - _MiddleAt) / (_TopAt - _MiddleAt)));
            }
            ENDHLSL
        }
    }
}
