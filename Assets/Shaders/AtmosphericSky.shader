Shader "Stormwatch/AtmosphericSky"
{
    Properties
    {
        _SkyTime ("Sky Time", Float) = 0
        _SunDir ("Sun Direction", Vector) = (0.72, 0.21, -0.66, 0)
        _ZenithColor ("Zenith Color", Color) = (0.13, 0.28, 0.46, 1)
        _MidColor ("Mid Color", Color) = (0.36, 0.54, 0.70, 1)
        _HorizonColor ("Horizon Color", Color) = (0.95, 0.71, 0.52, 1)
        _SunGlowColor ("Sun Glow Color", Color) = (1.0, 0.89, 0.72, 1)
        _CloudColor ("Cloud Color", Color) = (1.0, 0.89, 0.78, 1)
        _CloudShadow ("Cloud Shadow", Color) = (0.33, 0.42, 0.52, 1)
        _CloudCover ("Cloud Cover", Float) = 0.44
        _StarVis ("Star Visibility", Float) = 0.0
        _Lightning ("Lightning", Float) = 0.0
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "SkyPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _SkyTime;
                float4 _SunDir;
                float4 _ZenithColor;
                float4 _MidColor;
                float4 _HorizonColor;
                float4 _SunGlowColor;
                float4 _CloudColor;
                float4 _CloudShadow;
                float _CloudCover;
                float _StarVis;
                float _Lightning;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.dir = IN.positionOS.xyz;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float VNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
                for (int i = 0; i < 5; i++)
                {
                    v += a * VNoise(p);
                    p = mul(rot, p) * 2.05;
                    a *= 0.5;
                }
                return v;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.dir);
                float h = clamp(dir.y, -0.25, 1.0);
                float up = max(h, 0.0);

                float3 sky = lerp(_HorizonColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.14, up));
                sky = lerp(sky, _ZenithColor.rgb, smoothstep(0.12, 0.50, up));

                float3 sunD = normalize(_SunDir.xyz);
                float sunDot = max(dot(dir, sunD), 0.0);
                float mie = pow(sunDot, 12.0) * 0.34 + pow(sunDot, 64.0) * 0.55;
                float disk = smoothstep(0.9988, 0.9996, sunDot) * 2.4;
                sky += _SunGlowColor.rgb * (mie + disk) * smoothstep(-0.08, 0.08, sunD.y);

                if (_StarVis > 0.01 && up > 0.05)
                {
                    float2 sp = floor(dir.xz / max(up, 0.12) * 190.0);
                    float st = Hash21(sp);
                    if (st > 0.9965)
                    {
                        sky += float3(0.85, 0.92, 1.0) * (st - 0.9965) * 320.0 * _StarVis * up;
                    }
                }

                if (up > 0.008)
                {
                    float2 cloudUv = dir.xz / (up + 0.18) * 1.15 + float2(_SkyTime * 0.008, _SkyTime * 0.004);
                    float c1 = Fbm(cloudUv);
                    float c2 = Fbm(cloudUv * 2.3 + float2(-_SkyTime * 0.012, _SkyTime * 0.007));
                    float density = smoothstep(1.0 - _CloudCover - 0.24, 1.0 - _CloudCover + 0.28, c1 * 0.72 + c2 * 0.28);

                    float lightSample = Fbm(cloudUv + sunD.xz * 0.09);
                    float lit = saturate((c1 - lightSample) * 3.5 + 0.55 + sunDot * 0.35);
                    float3 cCol = lerp(_CloudShadow.rgb, _CloudColor.rgb, lit);
                    cCol += _SunGlowColor.rgb * pow(sunDot, 9.0) * 0.55 * (1.0 - density * 0.35);
                    cCol += float3(0.65, 0.78, 1.0) * _Lightning * (0.42 + density * 0.95);

                    float horizonFade = smoothstep(0.01, 0.18, up);
                    sky = lerp(sky, cCol, density * horizonFade * 0.9);
                }

                if (h < 0.0)
                {
                    sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb * 0.25, smoothstep(0.0, -0.25, h));
                }

                sky += float3(0.55, 0.70, 1.0) * _Lightning * 0.35;
                return half4(sky, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
