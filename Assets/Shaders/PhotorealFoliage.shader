Shader "Stormwatch/PhotorealFoliage"
{
    Properties
    {
        _BaseMap ("Branch Card RGBA", 2D) = "white" {}
        _NormalMap ("Normal Map", 2D) = "bump" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.32
        _NormalScale ("Normal Scale", Float) = 1.1
        _Smoothness ("Smoothness", Range(0, 1)) = 0.16
        _Translucency ("Backlight Translucency", Range(0, 2)) = 0.55
        _WindStrength ("Wind Strength (m)", Float) = 0.22
        _WindSpeed ("Wind Speed", Float) = 1.0
        _ShadeBoost ("Shade Fill", Range(0, 1)) = 0.22
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        LOD 200
        Cull Off

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            float _GlobalWindScale;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Cutoff;
                float _NormalScale;
                float _Smoothness;
                float _Translucency;
                float _WindStrength;
                float _WindSpeed;
                float _ShadeBoost;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;   // x = wind weight (0 root -> 1 tip)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                float4 screenPos : TEXCOORD4;
                float4 color : TEXCOORD5;
                float2 uv2 : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);
                float w = saturate(IN.uv2.x);
                float w2 = w * w;
                float t = _Time.y * _WindSpeed;
                float ph = wp.x * 0.21 + wp.z * 0.17 + wp.y * 0.09;
                float swayX = sin(t * 1.35 + ph) * 0.62 + sin(t * 2.45 + ph * 1.7) * 0.38;
                float swayZ = cos(t * 1.10 + ph * 1.3) * 0.55 + sin(t * 2.10 + ph * 0.8) * 0.30;
                float gust = 0.72 + 0.28 * sin(t * 0.42 + wp.x * 0.06 + wp.z * 0.05);
                float sway = _WindStrength * w2 * gust * max(_GlobalWindScale, 0.25);
                wp.x += swayX * sway * 1.35 + sway * 0.35;
                wp.z += swayZ * sway * 1.1 - sway * 0.18;
                wp.y += sin(t * 3.0 + ph * 2.1) * _WindStrength * 0.16 * w2;
                OUT.positionWS = wp;
                OUT.positionCS = TransformWorldToHClip(wp);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.uv2 = IN.uv2;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                // subtle per-card macro color variation
                float v = Hash21(floor(wp.xz * 0.35));
                OUT.color = float4(0.88 + 0.22 * v, 0.90 + 0.18 * v, 0.88 + 0.16 * v, 1.0);
                return OUT;
            }

            float3 DecodeNormal(float3 raw, float scale)
            {
                float3 n = raw * 2.0 - 1.0;
                n.xy *= scale;
                return normalize(n);
            }

            half4 frag(Varyings IN, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                clip(tex.a - _Cutoff);

                float3 gN = normalize(IN.normalWS);
                bool isFront = IS_FRONT_VFACE(facing, true, false);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Directional normal perturbation from leaf/needle relief
                float3 dp1 = ddx(IN.positionWS);
                float3 dp2 = ddy(IN.positionWS);
                float2 duv1 = ddx(IN.uv);
                float2 duv2 = ddy(IN.uv);
                float3 dp2perp = cross(dp2, gN);
                float3 dp1perp = cross(gN, dp1);
                float3 T = dp2perp * duv1.x + dp1perp * duv2.x;
                float3 B = dp2perp * duv1.y + dp1perp * duv2.y;
                float invmax = rsqrt(max(dot(T, T), dot(B, B)) + 1e-8);
                float3 mapN = DecodeNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.uv).xyz, _NormalScale);
                float3 N = normalize(T * invmax * mapN.x + B * invmax * mapN.y + gN * mapN.z);
                // two-sided foliage: flip normal on back faces and bias outward/up for soft canopy shading
                if (!isFront) N = -N;
                N = normalize(lerp(N, gN * float3(1.0, 1.25, 1.0) + float3(0, 0.35, 0), 0.22));

                float2 wp2 = IN.positionWS.xz;
                float macro = 0.86 + 0.28 * frac(sin(dot(floor(wp2 * 0.12), float2(12.9898, 78.233))) * 43758.5453);
                float3 albedo = tex.rgb * _BaseColor.rgb * IN.color.rgb * macro;
                // de-yellow old needles slightly with height & add moist depth
                float hNorm = saturate(IN.uv2.x);
                albedo *= lerp(float3(0.82, 0.88, 0.84), float3(1.04, 1.02, 0.96), hNorm);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = 0.0;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0.0, 0.0, 1.0);
                surfaceData.occlusion = lerp(0.62, 1.0, hNorm) * saturate(0.7 + 0.5 * tex.a);
                surfaceData.alpha = 1.0;

                // Sunlight transmitted through thin needles (back-lit glow) + soft canopy fill
                Light mLight = GetMainLight();
                float3 L = normalize(mLight.direction);
                float back = saturate(dot(-N, L)) * 0.55 + saturate(dot(-V, L)) * 0.55;
                float rimBack = pow(saturate(dot(V, -L)), 2.0) * 0.35;
                half3 trans = albedo * mLight.color * _Translucency * (back + rimBack) * 0.55;
                half3 fill = albedo * SampleSH(N) * _ShadeBoost * 2.0;
                surfaceData.emission = trans + fill;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogFactor;
                inputData.vertexLighting = half3(0, 0, 0);
                inputData.bakedGI = SampleSH(N);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, IN.fogFactor);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Cutoff;
                float _NormalScale;
                float _Smoothness;
                float _Translucency;
                float _WindStrength;
                float _WindSpeed;
                float _ShadeBoost;
            CBUFFER_END
            float3 _LightDirection;
            float _GlobalWindScale;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings ShadowVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);
                float w = saturate(IN.uv2.x);
                float w2 = w * w;
                float t = _Time.y * _WindSpeed;
                float ph = wp.x * 0.21 + wp.z * 0.17 + wp.y * 0.09;
                float sway = _WindStrength * w2 * (0.72 + 0.28 * sin(t * 0.42 + wp.x * 0.06 + wp.z * 0.05)) * max(_GlobalWindScale, 0.25);
                wp.x += (sin(t * 1.35 + ph) * 0.62 + sin(t * 2.45 + ph * 1.7) * 0.38) * sway * 1.35 + sway * 0.35;
                wp.z += (cos(t * 1.10 + ph * 1.3) * 0.55 + sin(t * 2.10 + ph * 0.8) * 0.30) * sway * 1.1 - sway * 0.18;
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(wp, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = positionCS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 ShadowFrag(Varyings IN) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Cutoff;
                float _NormalScale;
                float _Smoothness;
                float _Translucency;
                float _WindStrength;
                float _WindSpeed;
                float _ShadeBoost;
            CBUFFER_END
            float _GlobalWindScale;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);
                float w = saturate(IN.uv2.x);
                float w2 = w * w;
                float t = _Time.y * _WindSpeed;
                float ph = wp.x * 0.21 + wp.z * 0.17;
                float sway = _WindStrength * w2 * max(_GlobalWindScale, 0.25);
                wp.x += (sin(t * 1.35 + ph) * 0.62 + sin(t * 2.45 + ph * 1.7) * 0.38) * sway * 1.35;
                wp.z += (cos(t * 1.10 + ph * 1.3) * 0.55) * sway * 1.1;
                OUT.positionCS = TransformWorldToHClip(wp);
                OUT.uv = IN.uv;
                return OUT;
            }
            half4 DepthFrag(Varyings IN) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Cutoff;
                float _NormalScale;
                float _Smoothness;
                float _Translucency;
                float _WindStrength;
                float _WindSpeed;
                float _ShadeBoost;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings DNVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(wp);
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }
            half4 DNFrag(Varyings IN) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a - _Cutoff);
                return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
