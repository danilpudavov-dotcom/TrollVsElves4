Shader "TrollVsElves/VS04 Camp Flame"
{
    Properties
    {
        _Brightness ("Flame brightness", Range(.6, 1.5)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Brightness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float phase : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                float3 source = TransformObjectToWorld(float3(0,0,0));
                float spread = length(TransformObjectToWorld(float3(1,0,0)) - source);
                float height = length(TransformObjectToWorld(float3(0,1,0)) - source);
                float3 cameraRight = UNITY_MATRIX_V[0].xyz;
                float3 vertex = source + cameraRight * (input.positionOS.x * spread);
                vertex.y += input.positionOS.y * height;
                Varyings output;
                output.positionCS = TransformWorldToHClip(vertex);
                output.uv = input.uv;
                output.phase = frac(dot(source.xz, float2(.173, .289))) * 19.7;
                return output;
            }

            float Tongue(float2 uv, float t, float shift, float height, float width, float phase)
            {
                float y = uv.y / height;
                float bend = (sin(t * 2.7 + y * 5.3 + phase) * .074 + sin(t * 4.1 - y * 7.6) * .026) * y;
                float tip = .014 + width * pow(saturate(1 - y), .68);
                float opening = smoothstep(-.04, .13, y) * (1 - smoothstep(.91, 1.04, y));
                return smoothstep(-.026, .035, tip - abs(uv.x - shift * (.31 + .80 * y) - bend)) * opening;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                const half3 emberRed = half3(1, .092, .009);
                const half3 amber = half3(1, .39, .037);
                const half3 hot = half3(1, .88, .43);
                float t = _Time.y + input.phase;
                float2 p = float2((input.uv.x - .5) * 1.4, input.uv.y);
                float height = .71 + .07 * sin(t * 3.1) + .051 * sin(t * 5.67);
                float main = Tongue(p, t, .018, height, .242, .1);
                float left = Tongue(p, t + .53, -.16, .43 + .085 * sin(t * 3.1 + 1), .119, 1.4);
                float right = Tongue(p, t - .27, .157, .51 + .067 * cos(t * 4.4), .112, 3.1);
                float flame = max(main, max(left, right) * .89);
                float core = Tongue(p, t + .19, -.023, .50 + .04 * sin(t * 4.9), .135, .37);
                float heart = Tongue(p, t + .33, .009, .33 + .055 * sin(t * 5.6), .089, .65);
                float heat = saturate(core * .57 + heart * .67);
                half3 color = lerp(emberRed, amber, saturate(.26 + core * .73));
                color = lerp(color, hot, heat);
                float halo = exp(-12 * dot(float2(p.x, (p.y - .24) * .91), float2(p.x, (p.y - .24) * .91)));
                float sparks = 0;
                [unroll] for (int i = 0; i < 5; i++)
                {
                    float seed = i * .38197 + input.phase * .013;
                    float age = frac(t * (.37 + i * .027) + seed);
                    float2 center = float2(sin(seed * 26 + age * 5 + t * .7) * (.078 + age * .28), .20 + age * .78);
                    float2 delta = (p - center) * float2(1, .68);
                    float streak = 1 - smoothstep(.005, .020, length(delta));
                    sparks = max(sparks, streak * (1 - age) * smoothstep(0, .17, age));
                }
                float alpha = saturate(flame * .95 + halo * .10 + sparks * .78);
                half3 rgb = color * flame + emberRed * halo * .10 + half3(1, .51, .12) * sparks;
                return half4(rgb * _Brightness, alpha);
            }
            ENDHLSL
        }
    }
}
