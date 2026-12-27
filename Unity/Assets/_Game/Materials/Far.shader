// Mountains and clouds (art/far.py). They stand in the mist at the horizon: its colour is the fog's, and it ends at the same height as in Sky.shader.
// The fog of the scene itself does not count here, because it ends long before.
Shader "Quick Trick/Far"
{
    Properties
    {
        _Snow ("Snow", Color) = (0.97, 0.98, 1, 1)
        _Rock ("Rock", Color) = (0.34, 0.38, 0.48, 1)
        _Cloud ("Clouds", Color) = (1, 1, 1, 1)
        _Haze ("Haze over the mountains", Range(0, 1)) = 0.6
        _CloudHaze ("Haze over the clouds", Range(0, 1)) = 0.25
        _MistFrom ("Height up to which the mist hides all", Range(0, 0.5)) = 0.055
        _MistTo ("Height at which it ends", Range(0, 0.5)) = 0.14
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+100" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Snow, _Rock, _Cloud;
                half _Haze, _CloudHaze, _MistFrom, _MistTo;
            CBUFFER_END

            struct Corner { float4 position : POSITION; float3 normal : NORMAL; half4 kind : COLOR; };
            struct Pixel { float4 onScreen : SV_POSITION; half3 colour : TEXCOORD0; float3 toIt : TEXCOORD1; };

            // The light once per corner: every face of a mountain has corners of its own, so its faces stay flat.
            Pixel Vertex(Corner corner)
            {
                Pixel pixel;
                float3 at = TransformObjectToWorld(corner.position.xyz);
                pixel.onScreen = TransformWorldToHClip(at);
                // As if ten times as far away: behind everything else and past the end of what the camera draws, but in front of the sky.
                float depth = 0.1 * _ProjectionParams.y;
                #if UNITY_REVERSED_Z
                pixel.onScreen.z = depth;
                #else
                pixel.onScreen.z = pixel.onScreen.w - 2 * depth;
                #endif
                pixel.toIt = at - GetCameraPositionWS();
                half3 normal = TransformObjectToWorldNormal(corner.normal);
                Light sun = GetMainLight();
                half cloud = corner.kind.b;
                half facing = dot(normal, sun.direction);
                facing = lerp(saturate((facing + 0.3) / 1.3), saturate(facing * 0.5 + 0.5), cloud); // light goes through a cloud
                half3 colour = lerp(lerp(_Rock.rgb, _Snow.rgb, corner.kind.r), _Cloud.rgb, cloud);
                colour *= sun.color * facing + SampleSH(normal);
                pixel.colour = lerp(colour, unity_FogColor.rgb, lerp(corner.kind.g * _Haze, _CloudHaze, cloud));
                return pixel;
            }

            half4 Fragment(Pixel pixel) : SV_Target
            {
                half mist = 1 - smoothstep(_MistFrom, _MistTo, normalize(pixel.toIt).y);
                return half4(lerp(pixel.colour, unity_FogColor.rgb, mist), 1);
            }
            ENDHLSL
        }
    }
}
