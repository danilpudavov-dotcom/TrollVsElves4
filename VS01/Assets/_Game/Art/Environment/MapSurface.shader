Shader "TrollVsElves/Map Surface"
{
    Properties
    {
        _Water ("Water", Float) = 0
        _UseMask ("Landscape mask", Float) = 0
        _LandMask ("Land channels", 2D) = "black" {}
        [NoScaleOffset] _TurfDetail ("Turf and packed earth", 2D) = "gray" {}
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Face culling", Float) = 2
        _GroundBounds ("World UV", Vector) = (-168,-138,0.00297619,0.00362319)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull [_Cull]
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "VS04Turf.hlsl"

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

            half4 Fragment(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                half3 color = input.color.rgb;
                float2 worldXZ = input.positionWS.xz;
                if (_Water > 0.5)
                {
                    half drift = .5 + .5 * sin(input.uv.y * 1.65 + input.uv.x * 17.0 - _Time.y * .72
                        + sin(input.uv.x * 12.0 + input.uv.y * .24));
                    half detail = .5 + .5 * sin(input.uv.y * 3.3 - input.uv.x * 31 + _Time.y * .47);
                    half trace = smoothstep(.91, .997, drift) * (.28 + .72 * detail);
                    color = lerp(color, half3(.28, .71, .72), trace * .12);
                    normal = normalize(normal + half3((detail - .5) * .035, 0, (drift - .5) * .065));
                    half3 view = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                    half fresnel = pow(1 - saturate(dot(normal, view)), 3);
                    half3 water = TurfLight(color, normal, input.positionWS) + half3(.08, .19, .23) * fresnel;
                    return half4(MixFog(water, input.fog), 1);
                }
                if (input.uv.x < -1.5)
                    return half4(MixFog(TurfLight(color, half3(0, 1, 0), input.positionWS), input.fog), 1);

                half patch = TurfBrush(worldXZ * .26);
                half grain = TurfBrush(worldXZ * 1.24 + patch * 1.5);
                half3 detail = TurfDetail(worldXZ, patch);
                half rockFace = (1 - smoothstep(.36, .86, normal.y)) * (1 - _UseMask);
                half dirt = smoothstep(-.012, .12, color.r - color.g);
                if (_UseMask > .5)
                {
                    half4 mask = SAMPLE_TEXTURE2D(_LandMask, sampler_LandMask,
                        (worldXZ - _GroundBounds.xy) * _GroundBounds.zw);
                    half edge = (grain - .5) * .18 - (detail.r - .5) * .34;
                    half path = smoothstep(.20, .79, mask.r + edge);
                    half track = max(path, mask.b * .93);
                    half verge = smoothstep(.04, .31, mask.r) * (1 - path);
                    half3 meadow = lerp(half3(.472, .575, .160), half3(.600, .680, .187), patch);
                    meadow = lerp(meadow, half3(.301, .414, .206), mask.g * .77);
                    meadow = lerp(meadow, half3(.547, .638, .208), mask.a * .60);
                    meadow += half3(.083, .089, -.016) * verge;
                    half3 road = lerp(half3(.738, .515, .251), half3(.854, .640, .329), patch);
                    color = lerp(color, lerp(meadow, road, track), input.color.a);
                    dirt = lerp(dirt, track, input.color.a);
                }
                half relief = lerp((detail.r - .51) * .37, (detail.g - .50) * .57, dirt);
                color *= 1 + relief * (1 - rockFace) + (grain - .5) * .09;
                color = lerp(color, half3(.86, .82, .58), detail.b * (1 - dirt) * (1 - rockFace) * .52);
                half moss = rockFace * smoothstep(.49, .85, patch) * smoothstep(1.7, 3.1, input.positionWS.y);
                color = lerp(color, color * half3(.77, 1.13, .57), moss * .56);
                return half4(MixFog(TurfLight(color, normal, input.positionWS), input.fog), 1);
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
