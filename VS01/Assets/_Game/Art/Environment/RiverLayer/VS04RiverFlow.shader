Shader "TrollVsElves/VS04 River Flow"
{
    Properties
    {
        [HideInInspector] _Water ("Water surface", Float) = 1
        _FlowSpeed ("Flow speed (metres/s)", Range(0, 1.5)) = .64
        _ShallowColor ("Shallow water", Color) = (.28, .63, .53, 1)
        _DeepColor ("Deep water", Color) = (.075, .38, .48, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Water, _FlowSpeed;
                half4 _ShallowColor, _DeepColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                Varyings output;
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.uv = input.uv;
                output.fog = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(.1031, .11369));
                p += dot(p, p.yx + 19.19);
                return frac((p.x + p.y) * p.x);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1,0)), f.x),
                    lerp(Hash(i + float2(0,1)), Hash(i + 1), f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float u = saturate(input.uv.x);
                float distanceFromBank = min(u, 1 - u);
                float depth = smoothstep(.015, .42, distanceFromBank);
                float z = input.positionWS.z + _Time.y * _FlowSpeed * lerp(.35, 1, depth);
                float channel = Noise(float2(u * 18, z * .15));
                float cross = Noise(float2(9 + u * 41, z * .25));
                half3 water = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth * .92);
                water *= .92 + .16 * channel;

                float thinRipples = sin(u * 87 + z * .75 + channel * 4.1 + sin(z * .38) * .53);
                float glints = smoothstep(.82, .995, thinRipples) * smoothstep(.40, .78, cross);
                float currents = smoothstep(.69, .94, channel) * (.24 + .76 * cross);
                water += half3(.14, .19, .18) * (glints * .32 + currents * .40);

                float froth = (1 - smoothstep(.013, .066, distanceFromBank)) * smoothstep(.57, .85, cross);
                float wetLine = (1 - smoothstep(.001, .020, distanceFromBank)) * (.32 + .38 * channel);
                water = lerp(water, half3(.31, .48, .37), wetLine * .43);
                water += half3(.19, .23, .19) * froth;
                half angle = 1 - saturate(GetWorldSpaceNormalizeViewDir(input.positionWS).y);
                water += half3(.060, .099, .13) * angle * angle;
                return half4(MixFog(water, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
