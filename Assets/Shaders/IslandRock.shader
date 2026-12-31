Shader "Stormwatch/IslandRock"
{
    Properties
    {
        _RockTex ("Rock Albedo", 2D) = "gray" {}
        _RockNormalTex ("Rock Normal", 2D) = "bump" {}
        _GrassColor ("Moss / Grass Tint", Color) = (0.19, 0.25, 0.14, 1)
        _WetColor ("Wet Basalt Tint", Color) = (0.12, 0.14, 0.16, 1)
        _FogColor ("Fog Color", Color) = (0.76, 0.70, 0.64, 1)
        _FogDensity ("Fog Density", Float) = 0.00145
        _SunDir ("Sun Direction", Vector) = (0.72, 0.21, -0.66, 0)
        _SunColor ("Sun Color", Color) = (1, 0.82, 0.61, 1)
        _AmbientSky ("Ambient Sky", Color) = (0.52, 0.70, 0.85, 1)
        _AmbientGround ("Ambient Ground", Color) = (0.15, 0.20, 0.24, 1)
        _Lightning ("Lightning", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        LOD 250

        Pass
        {
            Name "IslandForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_RockTex);
            SAMPLER(sampler_RockTex);
            TEXTURE2D(_RockNormalTex);
            SAMPLER(sampler_RockNormalTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _GrassColor;
                float4 _WetColor;
                float4 _FogColor;
                float _FogDensity;
                float4 _SunDir;
                float4 _SunColor;
                float4 _AmbientSky;
                float4 _AmbientGround;
                float _Lightning;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = vpi.positionCS;
                OUT.worldPos = vpi.positionWS;
                OUT.worldNormal = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 V = normalize(_WorldSpaceCameraPos - IN.worldPos);
                float dist = length(_WorldSpaceCameraPos - IN.worldPos);

                // Triplanar cliff sampling eliminates cliff UV stretching!
                float3 gN = normalize(IN.worldNormal);
                float3 blend = pow(abs(gN), float3(5.0, 5.0, 5.0));
                blend /= max(blend.x + blend.y + blend.z, 0.0001);

                float scale = 0.078;
                float3 tx = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, IN.worldPos.zy * scale).rgb;
                float3 ty = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, IN.worldPos.xz * scale).rgb;
                float3 tz = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, IN.worldPos.xy * scale).rgb;
                float3 rock = tx * blend.x + ty * blend.y + tz * blend.z;
                // Secondary finer octave for crisp cliff detail
                float3 detail = SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, IN.worldPos.zy * 0.22).rgb * blend.x
                              + SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, IN.worldPos.xz * 0.22).rgb * blend.y
                              + SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, IN.worldPos.xy * 0.22).rgb * blend.z;
                rock = lerp(rock, rock * detail * 1.65, 0.42);

                // Fine strata banding on vertical faces
                float strata = sin(IN.worldPos.y * 1.6 + rock.r * 6.5) * 0.12 + 0.94;
                rock *= strata;

                // Triplanar tangent-space normal perturbation
                float3 nX = SAMPLE_TEXTURE2D(_RockNormalTex, sampler_RockNormalTex, IN.worldPos.zy * scale).xyz * 2.0 - 1.0;
                float3 nY = SAMPLE_TEXTURE2D(_RockNormalTex, sampler_RockNormalTex, IN.worldPos.xz * scale).xyz * 2.0 - 1.0;
                float3 nZ = SAMPLE_TEXTURE2D(_RockNormalTex, sampler_RockNormalTex, IN.worldPos.xy * scale).xyz * 2.0 - 1.0;
                float3 bump = float3(nX.z * sign(gN.x), nX.y, nX.x) * blend.x
                            + float3(nY.x, nY.z * sign(gN.y), nY.y) * blend.y
                            + float3(nZ.x, nZ.y, nZ.z * sign(gN.z)) * blend.z;
                float3 N = normalize(lerp(gN, bump, 0.58 * (1.0 - smoothstep(90.0, 420.0, dist))));

                // Top moss / coastal grass blending
                float h = IN.worldPos.y;
                float grassMask = smoothstep(0.70, 0.88, gN.y) * smoothstep(3.6, 8.8, h);
                float grassVar = 0.72 + 0.46 * detail.g;
                float3 grassCol = lerp(float3(0.08, 0.13, 0.06), float3(0.14, 0.18, 0.09), detail.r) * grassVar;
                float3 albedo = lerp(rock * 1.08, grassCol, grassMask * 0.82);

                // Wet glossy intertidal rock zone near ocean surface
                float wetMask = 1.0 - smoothstep(0.4, 4.4, h);
                albedo = lerp(albedo, _WetColor.rgb * (0.65 + rock.r * 0.60), wetMask * 0.76);

                // Subtle underwater darkening
                float subMask = 1.0 - smoothstep(-3.0, 0.3, h);
                albedo = lerp(albedo, float3(0.015, 0.07, 0.085), subMask * 0.68);
                albedo *= (0.72 + 0.28 * saturate(rock.r * 2.1));

                // Main directional light + URP shadows
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.worldPos));
                float3 L = normalize(_SunDir.xyz);
                float NoL = saturate(dot(N, L));
                float shadow = lerp(0.38, 1.0, mainLight.shadowAttenuation);

                // Hemisphere ambient
                float hemi = N.y * 0.5 + 0.5;
                float3 amb = lerp(_AmbientGround.rgb, _AmbientSky.rgb, hemi) * 0.88;

                // Wet specular sheen on spray-soaked basalt
                float3 H = normalize(L + V);
                float specPower = lerp(14.0, 96.0, wetMask);
                float specAmt = lerp(0.04, 0.68, wetMask) * pow(max(dot(N, H), 0.0), specPower);

                float3 col = albedo * (amb + _SunColor.rgb * NoL * shadow * 1.28)
                           + _SunColor.rgb * specAmt * shadow
                           + albedo * float3(0.55, 0.68, 0.90) * _Lightning * (0.28 + 0.6 * max(N.y, 0.1));

                // Exponential atmospheric fog
                float fogFactor = 1.0 - exp(-pow(max(dist * _FogDensity, 0.0), 1.48));
                float3 fogCol = _FogColor.rgb + float3(0.52, 0.65, 0.88) * _Lightning * 0.42;
                col = lerp(col, fogCol, saturate(fogFactor));

                return half4(col, 1.0);
            }
            ENDHLSL
        }

        // Shadow caster pass so cliffs cast crisp shadows onto harbor and water edges
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
    FallBack Off
}
