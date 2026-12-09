Shader "Surface Fragments/Stylized Shore Foam"
{
    Properties
    {
        [HDR] _FoamColor ("Foam Color", Color) = (1, 0.98, 0.87, 1)
        _FoamWidth ("Foam Width", Float) = 0.85
        _WaveHeight ("Wave Height", Float) = 0.09
        _WaveSpeed ("Wave Speed", Float) = 1.1
        _PatternChaos ("Pattern Chaos", Float) = 0.85
        _WaterLevelWS ("Water Height", Float) = -0.35
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-9" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _FoamColor;
                float _FoamWidth;
                float _WaveHeight;
                float _WaveSpeed;
                float _PatternChaos;
                float _WaterLevelWS;
            CBUFFER_END
            #include "StylizedWaterCommon.hlsl"
            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 heights : TEXCOORD1;
                float2 offset : TEXCOORD2;
                float4 coverage : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float edge : TEXCOORD1;
                float2 heights : TEXCOORD2;
                float2 coverage : TEXCOORD3;
                float fog : TEXCOORD4;
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = float3(input.positionOS.x, _WaterLevelWS, input.positionOS.z);
                float4 clipPosition = TransformWorldToHClip(position);
                float pixelWidth = 2.0 * abs(clipPosition.w) / max(abs(UNITY_MATRIX_P._m11) * _ScreenParams.y, 0.001);
                float motionTime = _Time.y * _WaveSpeed;
                float swell = WaterFlow(position.xz * 0.6, motionTime);
                float width = max(_FoamWidth, pixelWidth * 1.5) * lerp(0.65, 1.0, swell);
                position.xz += input.offset * width * input.uv.y;
                float height;
                float3 normal;
                WaterWaves(position.xz, height, normal);
                position.y += height + 0.003;
                output.positionWS = position;
                output.positionCS = TransformWorldToHClip(position);
                output.edge = input.uv.y;
                output.heights = input.heights;
                output.coverage = input.coverage.rg;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float source = smoothstep(0.15, 0.8, input.coverage.x) * step(input.positionWS.y, input.heights.x);
                float neighbor = smoothstep(0.15, 0.8, input.coverage.y) * step(input.positionWS.y, input.heights.y);
                float motionTime = _Time.y * _WaveSpeed;
                float noise = WaterFlow(input.positionWS.xz * 1.3, motionTime);
                float swell = WaterFlow(input.positionWS.xz * 0.32, motionTime * 0.7);
                float lap = 0.22 + 0.25 * sin(motionTime * 1.6 + swell * 7.0);
                float wash = exp(-pow((input.edge - lap) / 0.22, 2.0));
                float foamEdge = lerp(0.35, 0.9, noise);
                float contact = (1.0 - smoothstep(max(0.0, foamEdge - 0.3), foamEdge, input.edge)) * 0.8;
                float breakup = smoothstep(0.25, 0.7, noise);
                float alpha = saturate(contact + wash * breakup * 0.35) * (1.0 - smoothstep(0.65, 1.0, input.edge));
                alpha *= source * (1.0 - neighbor);
                clip(alpha - 0.001);
                half3 color = _FoamColor.rgb * lerp(0.93, 1.05, noise);
                return half4(MixFog(color, input.fog), alpha * _FoamColor.a);
            }
            ENDHLSL
        }
    }
}
