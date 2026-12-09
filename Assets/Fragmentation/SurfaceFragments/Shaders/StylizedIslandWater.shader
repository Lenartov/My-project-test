Shader "Surface Fragments/Stylized Island Water"
{
    Properties
    {
        _ShallowColor ("Shallow Color / Opacity", Color) = (0.1, 0.55, 0.52, 0.6)
        _DeepColor ("Deep Color / Opacity", Color) = (0.03, 0.34, 0.42, 0.9)
        [HDR] _FoamColor ("Foam Color", Color) = (1, 0.98, 0.87, 1)
        _DepthRange ("Depth Range", Float) = 4
        _RefractionStrength ("Refraction", Float) = 0.003
        _WaveHeight ("Wave Height", Float) = 0.09
        _WaveSpeed ("Wave Speed", Float) = 1.1
        _FoamWidth ("Contact Foam Width", Float) = 0.85
        _SurfaceScale ("Surface Pattern Scale", Float) = 0.4
        _PatternChaos ("Pattern Chaos", Range(0, 1)) = 0.85
        _WaveFoamStrength ("White Wave Strength", Range(0, 1)) = 0.6
        _CausticStrength ("Underwater Light Strength", Float) = 0.2
        _SpecularStrength ("Sun Highlight Strength", Float) = 0.8
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" }
        Pass
        {
            Name "StylizedWater"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend One Zero

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float _DepthRange;
                float _RefractionStrength;
                float _WaveHeight;
                float _WaveSpeed;
                float _FoamWidth;
                float _SurfaceScale;
                float _PatternChaos;
                float _WaveFoamStrength;
                float _CausticStrength;
                float _SpecularStrength;
            CBUFFER_END
            #include "StylizedWaterCommon.hlsl"

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = TransformObjectToWorld(input.positionOS);
                float height;
                WaterWaves(position.xz, height, output.normalWS);
                position.y += height;
                output.positionWS = position;
                output.positionCS = TransformWorldToHClip(position);
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(screenUV);
                #if UNITY_REVERSED_Z
                    float hasGeometry = step(0.00001, rawDepth);
                    float deviceDepth = rawDepth;
                #else
                    float hasGeometry = 1.0 - step(0.99999, rawDepth);
                    float deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif
                float3 underwaterPosition = ComputeWorldSpacePosition(screenUV, deviceDepth, UNITY_MATRIX_I_VP);
                float depthRange = max(_DepthRange, 0.001);
                float depth = lerp(depthRange * 4.0, max(0.0, input.positionWS.y - underwaterPosition.y), hasGeometry);
                float depthBlend = saturate(depth / depthRange);
                float motionTime = _Time.y * _WaveSpeed;
                float2 coordinates = input.positionWS.xz * max(_SurfaceScale, 0.001);
                float broad = WaterFlow(coordinates * 0.38, motionTime * 0.65);
                float field = WaterFlow(coordinates, motionTime);
                half4 tint = lerp(_ShallowColor, _DeepColor, smoothstep(0.0, 1.0, depthBlend));
                tint.rgb *= lerp(0.82, 1.18, smoothstep(0.2, 0.8, broad));

                // Fine moving slopes keep reflections fluid even on a sparsely tessellated surface.
                float2 slope = float2(WaterFlow(coordinates + float2(0.12, 0), motionTime) - field,
                    WaterFlow(coordinates + float2(0, 0.12), motionTime) - field) / 0.12;
                float3 normal = normalize(float3(input.normalWS.x - slope.x * 0.65, 1.0,
                    input.normalWS.z - slope.y * 0.65));
                float2 refractedUV = saturate(screenUV + normal.xz * min(_RefractionStrength, 0.1) * saturate(depth));
                float waterEyeDepth = -TransformWorldToView(input.positionWS).z;
                if (LinearEyeDepth(SampleSceneDepth(refractedUV), _ZBufferParams) <= waterEyeDepth) refractedUV = screenUV;
                half3 background = SampleSceneColor(refractedUV);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    shadowCoord = ComputeScreenPos(TransformWorldToHClip(input.positionWS));
                #endif
                Light sun = GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1));
                half3 illumination = max(SampleSH(normal), 0.0h) * 0.35h + sun.color *
                    (0.5h + 0.2h * saturate(dot(normal, sun.direction))) * lerp(0.65h, 1.0h, sun.shadowAttenuation);
                half3 water = lerp(background, tint.rgb * (0.45h + illumination), saturate(tint.a));

                // Soft advected patches replace contour lines; no fixed white lattice remains.
                float waveFoam = smoothstep(0.52, 0.8, field) * smoothstep(0.35, 0.7, broad);
                water = lerp(water, _FoamColor.rgb, waveFoam * saturate(_WaveFoamStrength) * 0.26);

                float bottomPattern = WaterFlow(underwaterPosition.xz * max(_SurfaceScale, 0.001) * 1.1, motionTime * 1.2);
                float caustic = smoothstep(0.48, 0.78, bottomPattern);
                water += _FoamColor.rgb * caustic * _CausticStrength * hasGeometry * exp(-depth * 0.7) * 0.3;

                float3 viewDirection = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float sunAlignment = saturate(dot(normal, normalize(viewDirection + sun.direction)));
                float highlight = pow(sunAlignment, 48.0) * 0.1 + pow(sunAlignment, 96.0) * 0.7 + pow(sunAlignment, 256.0) * 0.8;
                water += lerp(_FoamColor.rgb, sun.color, 0.35) * highlight * _SpecularStrength * sun.shadowAttenuation;
                float fresnel = pow(1.0 - saturate(dot(normal, viewDirection)), 4.0);
                water = lerp(water, max(SampleSH(reflect(-viewDirection, normal)), 0.0h), fresnel * 0.25);

                // Depth contacts still add foam around unrelated opaque props; terrain shores use dedicated ribbons.
                float foamWidth = max(_FoamWidth * 0.25, 0.001);
                float contact = (1.0 - smoothstep(0.0, foamWidth, depth)) * hasGeometry * step(0.0001, _FoamWidth);
                water = lerp(water, _FoamColor.rgb, contact * (0.45 + field * 0.3) * _FoamColor.a);
                float rim = min(min(input.uv.x, 1.0 - input.uv.x), min(input.uv.y, 1.0 - input.uv.y));
                return half4(MixFog(lerp(SampleSceneColor(screenUV), water, smoothstep(0.0, 0.025, rim)), input.fog), 1);
            }
            ENDHLSL
        }
    }
}
