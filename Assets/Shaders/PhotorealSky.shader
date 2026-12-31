Shader "Stormwatch/PhotorealSky"
{
    Properties
    {
        _MainTex ("Equirectangular HDRI", 2D) = "black" {}
        _Rotation ("Sky Yaw Rotation (deg)", Float) = 0
        _Exposure ("HDRI Exposure", Float) = 1.0
        _Tint ("Sky Tint", Color) = (1, 1, 1, 1)
        _SunDir ("Sun Direction", Vector) = (0.7, 0.2, -0.6, 0)
        _SunGlowColor ("Sun Glow Color", Color) = (1, 0.85, 0.65, 1)
        _SunGlowStrength ("Sun Glow Strength", Float) = 0.6
        _FogColor ("Horizon Fog Color", Color) = (0.6, 0.6, 0.6, 1)
        _HorizonFog ("Below Horizon Fog Blend", Float) = 0.85
        _CloudTime ("Cloud Time", Float) = 0
        _CloudDrift ("Cloud Drift Speed", Float) = 0.015
        _CloudOpacity ("Cloud Overlay Opacity", Float) = 0.0
        _CloudColor ("Cloud Overlay Color", Color) = (0.6, 0.7, 0.85, 1)
        _CloudScale ("Cloud Overlay Scale", Float) = 1.15
        _Lightning ("Lightning Flash", Float) = 0
        _Contrast ("Contrast", Float) = 1.05
        _Saturation ("Saturation", Float) = 1.08
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "PhotorealSkyPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float _Rotation;
                float _Exposure;
                float4 _Tint;
                float4 _SunDir;
                float4 _SunGlowColor;
                float _SunGlowStrength;
                float4 _FogColor;
                float _HorizonFog;
                float _CloudTime;
                float _CloudDrift;
                float _CloudOpacity;
                float4 _CloudColor;
                float _CloudScale;
                float _Lightning;
                float _Contrast;
                float _Saturation;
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

                // Rotate sky yaw so the HDRI sun aligns with our directional light
                float yaw = radians(_Rotation);
                float cs = cos(yaw), sn = sin(yaw);
                float3 rd = float3(dir.x * cs - dir.z * sn, dir.y, dir.x * sn + dir.z * cs);

                // Equirectangular lookup: zenith v=1, nadir v=0
                float u = atan2(rd.z, rd.x) * 0.15915494 + 0.5;
                float v = asin(clamp(rd.y, -1.0, 1.0)) * 0.31830989 + 0.5;

                // Slight mip bias for smooth glossy reflections & horizon softness
                float3 col = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, float2(u, v), 0.35).rgb;
                col = min(col, 6.0); // clamp sun/moon HDR spikes so dark night presets stay dark
                col *= _Exposure * _Tint.rgb;

                // Color grading
                float lum = dot(col, float3(0.2126, 0.7152, 0.0722));
                col = max(0.0, (col - lum) * _Saturation + lum);
                col = pow(max(col, 0.0), _Contrast);

                // Directional sun/moon glow aligned with main light
                float3 sunD = normalize(_SunDir.xyz);
                float sunDot = max(dot(dir, sunD), 0.0);
                float halo = pow(sunDot, 12.0) * 0.22 + pow(sunDot, 180.0) * 0.65 + pow(sunDot, 1400.0) * 1.8;
                col += _SunGlowColor.rgb * halo * _SunGlowStrength;

                // Animated procedural cloud scud overlay for living motion during storms & fog
                if (_CloudOpacity > 0.005 && dir.y > 0.005)
                {
                    float2 cuv = dir.xz / (dir.y + 0.16) * _CloudScale + float2(_CloudTime * _CloudDrift, _CloudTime * _CloudDrift * 0.42);
                    float c1 = Fbm(cuv);
                    float c2 = Fbm(cuv * 2.35 - float2(_CloudTime * _CloudDrift * 0.72, _CloudTime * _CloudDrift * 0.35));
                    float c3 = Fbm(cuv * 5.1 + float2(_CloudTime * _CloudDrift * 1.4, -_CloudTime * _CloudDrift * 0.6));
                    float dens = smoothstep(0.46, 0.84, c1 * 0.62 + c2 * 0.28 + c3 * 0.10);
                    float lit = saturate(0.35 + (c1 - c2) * 2.2 + sunDot * 0.45);
                    float3 cCol = _CloudColor.rgb * (0.55 + 0.7 * lit);
                    float horizonFade = smoothstep(0.01, 0.16, dir.y);
                    col = lerp(col, cCol, dens * horizonFade * _CloudOpacity);
                    col += float3(0.58, 0.72, 1.0) * _Lightning * (0.35 + dens * 1.35) * _CloudOpacity;
                }

                // Full-sky lightning flash
                col += float3(0.52, 0.66, 0.92) * _Lightning * 0.28;

                // Fog blend below horizon so water horizon melts seamlessly into sky
                float below = saturate(-dir.y * 14.0);
                col = lerp(col, _FogColor.rgb, below * _HorizonFog);

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
