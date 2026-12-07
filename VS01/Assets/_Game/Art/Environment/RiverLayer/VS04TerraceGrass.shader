Shader "TrollVsElves/VS04 Terrace Grass"
{
    Properties
    {
        [NoScaleOffset] _OccupiedMask ("Visible building cells", 2D) = "black" {}
        [NoScaleOffset] _TurfDetail ("Turf and packed earth", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../VS04Turf.hlsl"

            TEXTURE2D(_OccupiedMask);
            SAMPLER(sampler_OccupiedMask);

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 cellUV : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 color : COLOR;
                float2 cellUV : TEXCOORD0;
                half fog : TEXCOORD1;
                float3 world : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color.rgb;
                output.cellUV = input.cellUV;
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(.5 - SAMPLE_TEXTURE2D(_OccupiedMask, sampler_OccupiedMask, input.cellUV).r);
                half patch = TurfBrush(input.world.xz * .26);
                half detail = TurfDetail(input.world.xz, patch).r;
                half3 tint = lerp(half3(.43, .535, .165), half3(.63, .69, .245), patch);
                half3 grass = lerp(input.color, tint, .52) * (1 + (detail - .51) * .28);
                return half4(MixFog(TurfLight(grass, half3(0, 1, 0), input.world), input.fog), 1);
            }
            ENDHLSL
        }
    }
}
