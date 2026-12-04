Shader "TrollVsElves/Map Surface"
{
    Properties
    {
        _Water ("Water", Float) = 0
        _UseMask ("Landscape mask", Float) = 0
        _LandMask ("Land channels", 2D) = "black" {}
        _GroundBounds ("World UV", Vector) = (-168,-138,0.00297619,0.00362319)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Water;
                float _UseMask;
                float4 _GroundBounds;
            CBUFFER_END
            TEXTURE2D(_LandMask);
            SAMPLER(sampler_LandMask);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.uv = input.uv;
                output.fog = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half Grain(float2 samplePosition)
            {
                return frac(sin(dot(samplePosition, float2(127.1, 311.7))) * 43758.5453);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                half3 color = input.color.rgb;
                float2 worldXZ = input.positionWS.xz;
                if (_UseMask > .5)
                {
                    half4 mask = SAMPLE_TEXTURE2D(_LandMask, sampler_LandMask,
                        (worldXZ - _GroundBounds.xy) * _GroundBounds.zw);
                    color = lerp(color, half3(.28, .40, .245), mask.g);
                    color = lerp(color, half3(.565, .645, .335), mask.a);
                    color = lerp(color, half3(.675, .494, .307), mask.b);
                    color = lerp(color, half3(.704, .529, .335), mask.r);
                    color = lerp(input.color.rgb, color, input.color.a);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = SRGBToLinear(color);
                #endif
                if (_Water > 0.5)
                {
                    half drift = .5 + .5 * sin(input.uv.y * 1.65 + input.uv.x * 17.0 - _Time.y * .72
                        + sin(input.uv.x * 12.0 + input.uv.y * .24));
                    half detail = .5 + .5 * sin(input.uv.y * 3.3 - input.uv.x * 31 + _Time.y * .47);
                    half trace = smoothstep(.91, .997, drift) * (.28 + .72 * detail);
                    color = lerp(color, half3(.28, .71, .72), trace * .12);
                    normal = normalize(normal + half3((detail - .5) * .035, 0, (drift - .5) * .065));
                }
                else
                {
                    half grain = Grain(floor(worldXZ * 5));
                    half brush = sin(worldXZ.x * 2.8 + sin(worldXZ.y * 4.7)) * sin(worldXZ.y * 2.3);
                    color *= .94 + .09 * grain + .025 * brush;
                }
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowPosition = ComputeScreenPos(TransformWorldToHClip(input.positionWS));
                #else
                    float4 shadowPosition = TransformWorldToShadowCoord(input.positionWS);
                #endif
                Light light = GetMainLight(shadowPosition);
                half glow = .30 + .47 * light.shadowAttenuation * saturate(dot(normal, light.direction));
                half3 lit = color * (glow * light.color + max(SampleSH(normal), half3(.21, .22, .23)));
                if (_Water > .5)
                {
                    half3 view = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                    half fresnel = pow(1 - saturate(dot(normal, view)), 3);
                    lit += half3(.08, .19, .23) * fresnel;
                }
                return half4(MixFog(lit, input.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float4 position : POSITION) : SV_POSITION { return TransformObjectToHClip(position.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
