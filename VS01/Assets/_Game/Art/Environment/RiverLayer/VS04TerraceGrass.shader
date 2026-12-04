Shader "TrollVsElves/VS04 Terrace Grass"
{
    Properties
    {
        [NoScaleOffset] _OccupiedMask ("Visible building cells", 2D) = "black" {}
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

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
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color.rgb;
                output.cellUV = input.cellUV;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(.5 - SAMPLE_TEXTURE2D(_OccupiedMask, sampler_OccupiedMask, input.cellUV).r);
                half3 grass = input.color;
                #ifndef UNITY_COLORSPACE_GAMMA
                grass = SRGBToLinear(grass);
                #endif
                return half4(MixFog(grass, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
