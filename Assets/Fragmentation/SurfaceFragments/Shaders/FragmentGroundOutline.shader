Shader "Surface Fragments/Ground Hover Outline"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.15, 0.85, 1, 1)
        _Intensity ("Intensity", Float) = 2
        _LineWidth ("Line Width (Pixels)", Float) = 4
        [HideInInspector] _ZWrite ("Depth Write", Float) = 0
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [HideInInspector] _Cull ("Cull", Float) = 0
        [HideInInspector] _DepthBias ("Depth Bias", Float) = 0.000001
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest LEqual
            ZWrite [_ZWrite]
            ColorMask [_ColorMask]
            Cull [_Cull]
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
                float _LineWidth;
                float _DepthBias;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 otherEndOS : TEXCOORD0;
                float2 sideDirection : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float side : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.side = input.sideDirection.x;
                if (_LineWidth > 0.0)
                {
                    // Trim the stroke before perspective division when close zoom puts an endpoint behind the near plane.
                    float3 currentVS = TransformWorldToView(TransformObjectToWorld(input.positionOS));
                    float3 otherVS = TransformWorldToView(TransformObjectToWorld(input.otherEndOS));
                    float nearZ = -_ProjectionParams.y;
                    if (currentVS.z > nearZ && otherVS.z > nearZ)
                    {
                        output.positionCS = float4(0.0, 0.0, 0.0, -1.0);
                        return output;
                    }
                    if (currentVS.z > nearZ)
                        currentVS = lerp(currentVS, otherVS, (nearZ - currentVS.z) / (otherVS.z - currentVS.z));
                    if (otherVS.z > nearZ)
                        otherVS = lerp(otherVS, currentVS, (nearZ - otherVS.z) / (currentVS.z - otherVS.z));
                    output.positionCS = mul(UNITY_MATRIX_P, float4(currentVS, 1.0));
                    float4 other = mul(UNITY_MATRIX_P, float4(otherVS, 1.0));
                    float2 direction = (other.xy / other.w - output.positionCS.xy / output.positionCS.w) * _ScreenParams.xy;
                    direction *= input.sideDirection.y;
                    direction /= max(length(direction), 0.000001);
                    float2 perpendicular = float2(-direction.y, direction.x);
                    output.positionCS.xy += perpendicular * input.sideDirection.x * _LineWidth / _ScreenParams.xy * output.positionCS.w;
                    #if UNITY_REVERSED_Z
                        output.positionCS.z += _DepthBias * output.positionCS.w;
                    #else
                        output.positionCS.z -= _DepthBias * output.positionCS.w;
                    #endif
                }
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half core = 1.0h - smoothstep(0.15h, 0.7h, abs(input.side));
                half alpha = _Color.a * (1.0h - smoothstep(0.25h, 1.0h, abs(input.side)));
                return half4(_Color.rgb * _Intensity * lerp(0.35h, 1.0h, core), alpha);
            }
            ENDHLSL
        }
    }
}
