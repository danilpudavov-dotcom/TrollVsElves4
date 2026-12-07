Shader "TrollVsElves/VS04 River Flow"
{
    Properties
    {
        [HideInInspector] _Water ("Water surface", Float) = 1
        _ChannelWidth ("Channel width (metres)", Float) = 8
        _FlowSpeed ("Flow speed (metres/s)", Range(0, 1.5)) = .45
        _ShallowColor ("Shallow water", Color) = (.26, .64, .54, 1)
        _DeepColor ("Deep water", Color) = (.045, .43, .47, 1)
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Water, _FlowSpeed, _ChannelWidth;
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

            half3 PebbleBed(float2 bedPosition, half3 water)
            {
                float2 tile = floor(bedPosition);
                float2 local = frac(bedPosition);
                float nearest = 3;
                float tone = 0;
                float2 profile = 0;
                // Checking the neighbouring centres lets the same stone continue across tile edges.
                [unroll] for (int x = -1; x <= 1; x++)
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    float2 offset = float2(x, y);
                    float2 cell = tile + offset;
                    float seed = Hash(cell);
                    float2 centre = offset + .5 + (float2(seed, Hash(cell + 17.2)) - .5) * .70;
                    float2 p = local - centre;
                    p.x *= lerp(.78, 1.22, seed);
                    float d = dot(p, p) * lerp(.84, 1.56, Hash(cell + 7.7));
                    if (d < nearest)
                    {
                        nearest = d;
                        tone = seed;
                        profile = p;
                    }
                }
                float edge = 1 - smoothstep(.09, .27, nearest);
                float light = saturate(.53 - profile.x * .66 - profile.y * .45);
                half3 stone = lerp(half3(.12, .28, .23), half3(.43, .53, .34), tone);
                return lerp(water * .86, stone * (.68 + .48 * light), edge);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float u = saturate(input.uv.x);
                float bank = min(u, 1 - u) * _ChannelWidth;
                float2 world = input.positionWS.xz;
                float shelf = Noise(world * float2(.29, .21));
                float depth = smoothstep(.12, 2.45 + shelf * 1.45, bank);
                float2 current = world + float2(0, _Time.y * _FlowSpeed);
                float swell = Noise(current * float2(.51, .27));
                float flecks = Noise(current * float2(1.46, .71) + 32);
                half3 water = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth);
                water *= .92 + .20 * swell;

                float bottom = 1 - smoothstep(.22, 1.28 + shelf * 2.55, bank + (Noise(world * .83) - .5) * .68);
                float2 distortion = float2(swell - .5, flecks - .5) * .10;
                float2 bedPosition = (world + distortion) * float2(1.71, 1.93);
                half3 bed = PebbleBed(bedPosition, water);
                water = lerp(water, bed, bottom * lerp(.38, .68, shelf));

                float ripples = sin(current.x * 2.2 + current.y * 3.2 + swell * 7);
                float glints = smoothstep(.83, .997, ripples) * smoothstep(.49, .85, flecks);
                water += half3(.15, .31, .30) * glints * lerp(.22, .45, depth);
                float wetEdge = 1 - smoothstep(.025, .17, bank);
                water = lerp(water, water * half3(.72, .87, .83), wetEdge * .68);
                float seam = .19 + (swell - .5) * .29;
                float foam = 1 - smoothstep(.024, .100, abs(bank - seam));
                water += half3(.25, .48, .44) * foam * smoothstep(.46, .82, flecks) * .46;
                half grazing = 1 - saturate(GetWorldSpaceNormalizeViewDir(input.positionWS).y);
                water += half3(.039, .074, .089) * grazing * grazing;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowPosition = ComputeScreenPos(TransformWorldToHClip(input.positionWS));
                #else
                    float4 shadowPosition = TransformWorldToShadowCoord(input.positionWS);
                #endif
                half shade = GetMainLight(shadowPosition).shadowAttenuation;
                water *= lerp(half3(.60, .71, .76), half3(1, 1, 1), shade);
                return half4(MixFog(water, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
