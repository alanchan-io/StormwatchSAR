Shader "Stormwatch/PhotorealPBR"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _NormalMap ("Normal (OpenGL)", 2D) = "bump" {}
        _ARMMap ("ARM (R=AO G=Rough B=Metal)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _UVScale ("UV Scale", Vector) = (1, 1, 0, 0)
        _WorldScale ("Triplanar World Scale", Float) = 0.055
        _TopMap ("Top Grass Albedo", 2D) = "white" {}
        _TopNormal ("Top Grass Normal", 2D) = "bump" {}
        _TopARM ("Top Grass ARM", 2D) = "white" {}
        _TopWorldScale ("Top World Scale", Float) = 0.09
        _Triplanar ("Triplanar Mode", Float) = 0
        _UseARM ("Use ARM Map", Float) = 1
        _SolidAlbedo ("Painted Solid Albedo Mode", Float) = 0
        _NormalScale ("Normal Scale", Float) = 1.0
        _TopNormalScale ("Top Normal Scale", Float) = 1.0
        _Metallic ("Metal Scale", Float) = 1.0
        _SmoothnessScale ("Smoothness Scale", Float) = 1.0
        _SmoothnessBias ("Smoothness Bias", Float) = 0.0
        _AOStrength ("AO Strength", Float) = 1.0
        _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionStrength ("Emission Strength", Float) = 0.0
        _RimStrength ("Wet Rim Strength", Float) = 0.0
        _GrassHeightMin ("Grass Min Height", Float) = 3.2
        _GrassHeightMax ("Grass Max Height", Float) = 8.5
        _WetBandHeight ("Wet Band Height", Float) = 4.2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        LOD 300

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
            TEXTURE2D(_ARMMap); SAMPLER(sampler_ARMMap);
            TEXTURE2D(_TopMap); SAMPLER(sampler_TopMap);
            TEXTURE2D(_TopNormal); SAMPLER(sampler_TopNormal);
            TEXTURE2D(_TopARM); SAMPLER(sampler_TopARM);
            // Vessel-anchored triplanar frame (updated per-frame by RescueVessel.Tick) so painted steel keeps
            // fixed physical texel density with zero texture swimming as the boat moves & rolls.
            float4 _ShipTriOrigin;
            float4x4 _ShipTriRot;
            float4x4 _ShipTriInvRot;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _UVScale;
                float _WorldScale;
                float _TopWorldScale;
                float _Triplanar;
                float _UseARM;
                float _SolidAlbedo;
                float _NormalScale;
                float _TopNormalScale;
                float _Metallic;
                float _SmoothnessScale;
                float _SmoothnessBias;
                float _AOStrength;
                float4 _EmissionColor;
                float _EmissionStrength;
                float _RimStrength;
                float _GrassHeightMin;
                float _GrassHeightMax;
                float _WetBandHeight;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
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
                float3 localPos : TEXCOORD5;
                float3 localNormal : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = vpi.positionCS;
                OUT.positionWS = vpi.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(vpi.positionCS.z);
                OUT.screenPos = ComputeScreenPos(vpi.positionCS);
                OUT.localPos = IN.positionOS.xyz;
                OUT.localNormal = IN.normalOS;
                return OUT;
            }

            float3 DecodeNormal(float3 raw, float scale)
            {
                float3 n = raw * 2.0 - 1.0;
                n.xy *= scale;
                return normalize(n);
            }

            float3 PerturbNormalUV(float3 N, float3 wp, float2 uv, float3 mapN)
            {
                float3 dp1 = ddx(wp);
                float3 dp2 = ddy(wp);
                float2 duv1 = ddx(uv);
                float2 duv2 = ddy(uv);
                float3 Nn = normalize(N);
                float3 dp2perp = cross(dp2, Nn);
                float3 dp1perp = cross(Nn, dp1);
                float3 T = dp2perp * duv1.x + dp1perp * duv2.x;
                float3 B = dp2perp * duv1.y + dp1perp * duv2.y;
                float invmax = rsqrt(max(dot(T, T), dot(B, B)) + 1e-8);
                return normalize(T * invmax * mapN.x + B * invmax * mapN.y + Nn * mapN.z);
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            float VNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), u.x),
                            lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0, a = 0.5;
                for (int i = 0; i < 3; i++) { v += a * VNoise(p); p = p * 2.07 + 13.1; a *= 0.5; }
                return v;
            }

            half4 frag(Varyings IN, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 gN = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float dist = length(_WorldSpaceCameraPos - IN.positionWS);

                float3 albedo = float3(0.5, 0.5, 0.5);
                float3 tintMul = _BaseColor.rgb;
                float3 N = gN;
                float ao = 1.0;
                float roughness = 0.65;
                float metallic = 0.0;
                float wetMask = 0.0;

                if (_Triplanar > 2.5)
                {
                    // ===== Uniform physical-density triplanar PBR (mode 3: world-space static geometry, mode 4: object-space moving vessel) =====
                    bool objSpace = _Triplanar > 3.5;
                    float3 tp;
                    float3 tn;
                    if (objSpace)
                    {
                        float3 rel = IN.positionWS - _ShipTriOrigin.xyz;
                        tp = mul((float3x3)_ShipTriInvRot, rel);
                        tn = normalize(mul((float3x3)_ShipTriInvRot, gN));
                    }
                    else
                    {
                        tp = IN.positionWS;
                        tn = gN;
                    }
                    float3 tw = pow(abs(tn), float3(4.0, 4.0, 4.0));
                    tw /= max(tw.x + tw.y + tw.z, 0.0001);
                    float sc = _WorldScale;

                    float3 aX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, tp.zy * sc).rgb;
                    float3 aY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, tp.xz * sc).rgb;
                    float3 aZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, tp.xy * sc).rgb;
                    albedo = aX * tw.x + aY * tw.y + aZ * tw.z;
                    if (_SolidAlbedo > 0.5)
                    {
                        float lumA = dot(albedo, float3(0.2126, 0.7152, 0.0722));
                        albedo = _BaseColor.rgb * (0.74 + 0.58 * saturate(lumA * 2.6));
                        tintMul = float3(1.0, 1.0, 1.0);
                    }
                    if (_UseARM > 0.5)
                    {
                        float3 armX = SAMPLE_TEXTURE2D(_ARMMap, sampler_ARMMap, tp.zy * sc).rgb;
                        float3 armY = SAMPLE_TEXTURE2D(_ARMMap, sampler_ARMMap, tp.xz * sc).rgb;
                        float3 armZ = SAMPLE_TEXTURE2D(_ARMMap, sampler_ARMMap, tp.xy * sc).rgb;
                        float3 arm = armX * tw.x + armY * tw.y + armZ * tw.z;
                        ao = arm.r;
                        roughness = arm.g;
                        metallic = arm.b;
                    }
                    float3 nX = DecodeNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, tp.zy * sc).xyz, _NormalScale);
                    float3 nY = DecodeNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, tp.xz * sc).xyz, _NormalScale);
                    float3 nZ = DecodeNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, tp.xy * sc).xyz, _NormalScale);
                    float3 bumpLocal = float3(nX.z * sign(tn.x), nX.y, nX.x) * tw.x
                                     + float3(nY.x, nY.z * sign(tn.y), nY.y) * tw.y
                                     + float3(nZ.x, nZ.y, nZ.z * sign(tn.z)) * tw.z;
                    float3 bump = objSpace ? normalize(mul((float3x3)_ShipTriRot, bumpLocal)) : normalize(bumpLocal);
                    float nFade = 1.0 - smoothstep(140.0, 560.0, dist);
                    N = normalize(lerp(gN, normalize(bump), 0.82 * nFade));
                }
                else if (_Triplanar > 0.5)
                {
                    // ===== World-space triplanar photoreal rock (mode 1: boulders, mode 2: island cliff + grass + wet shore + surf) =====
                    float3 tw = pow(abs(gN), float3(5.0, 5.0, 5.0));
                    tw /= max(tw.x + tw.y + tw.z, 0.0001);
                    float sc = _WorldScale;
                    float sc2 = _WorldScale * 3.3;

                    float3 rX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.positionWS.zy * sc).rgb;
                    float3 rY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.positionWS.xz * sc).rgb;
                    float3 rZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.positionWS.xy * sc).rgb;
                    float3 rock = rX * tw.x + rY * tw.y + rZ * tw.z;

                    float3 dX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.positionWS.zy * sc2).rgb;
                    float3 dY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.positionWS.xz * sc2).rgb;
                    float3 dZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.positionWS.xy * sc2).rgb;
                    float3 detail = dX * tw.x + dY * tw.y + dZ * tw.z;
                    rock = lerp(rock, rock * (detail * 1.9 + 0.12), 0.46);
                    rock *= 1.35;

                    float3 armX = SAMPLE_TEXTURE2D(_ARMMap, sampler_ARMMap, IN.positionWS.zy * sc).rgb;
                    float3 armY = SAMPLE_TEXTURE2D(_ARMMap, sampler_ARMMap, IN.positionWS.xz * sc).rgb;
                    float3 armZ = SAMPLE_TEXTURE2D(_ARMMap, sampler_ARMMap, IN.positionWS.xy * sc).rgb;
                    float3 arm = armX * tw.x + armY * tw.y + armZ * tw.z;

                    // Triplanar normal maps
                    float3 nX = DecodeNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.positionWS.zy * sc).xyz, _NormalScale);
                    float3 nY = DecodeNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.positionWS.xz * sc).xyz, _NormalScale);
                    float3 nZ = DecodeNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, IN.positionWS.xy * sc).xyz, _NormalScale);
                    float3 rockBump = float3(nX.z * sign(gN.x), nX.y, nX.x) * tw.x
                                    + float3(nY.x, nY.z * sign(gN.y), nY.y) * tw.y
                                    + float3(nZ.x, nZ.y, nZ.z * sign(gN.z)) * tw.z;

                    albedo = rock;
                    float3 bump = rockBump;
                    ao = arm.r;
                    roughness = arm.g;
                    metallic = arm.b;

                    if (_Triplanar > 1.5)
                    {
                        // Top mossy / grass blend on gentler upper slopes
                        float topMask = smoothstep(0.64, 0.86, gN.y) * smoothstep(_GrassHeightMin, _GrassHeightMax, IN.positionWS.y);
                        float tsc = _TopWorldScale;
                        float3 tAlbedo = SAMPLE_TEXTURE2D(_TopMap, sampler_TopMap, IN.positionWS.xz * tsc).rgb
                                       + SAMPLE_TEXTURE2D(_TopMap, sampler_TopMap, IN.positionWS.zx * tsc * 0.37).rgb * 0.35;
                        tAlbedo *= 0.92;
                        float3 tArm = SAMPLE_TEXTURE2D(_TopARM, sampler_TopARM, IN.positionWS.xz * tsc).rgb;
                        float3 tN = DecodeNormal(SAMPLE_TEXTURE2D(_TopNormal, sampler_TopNormal, IN.positionWS.xz * tsc).xyz, _TopNormalScale);
                        float3 topBump = normalize(float3(tN.x, max(0.2, tN.z), tN.y));
                        float topNoise = Fbm(IN.positionWS.xz * 0.045);
                        topMask *= saturate(0.45 + topNoise * 0.85);

                        albedo = lerp(albedo, tAlbedo, topMask * 0.88);
                        bump = lerp(bump, topBump, topMask * 0.85);
                        ao = lerp(ao, tArm.r, topMask);
                        roughness = lerp(roughness, tArm.g, topMask);
                        metallic = 0.0;

                        // Wet spray-soaked dark intertidal rock near ocean surface
                        float h = IN.positionWS.y;
                        wetMask = 1.0 - smoothstep(0.35, _WetBandHeight, h);
                        float wetNoise = 0.72 + 0.28 * Fbm(IN.positionWS.xz * 0.11);
                        albedo = lerp(albedo, albedo * float3(0.46, 0.50, 0.56), wetMask * 0.64 * wetNoise);
                        roughness = lerp(roughness, 0.18, wetMask * 0.72);

                        // Underwater absorption tint
                        float subMask = 1.0 - smoothstep(-3.6, 0.15, h);
                        albedo = lerp(albedo, albedo * float3(0.25, 0.55, 0.62), subMask * 0.78);
                        roughness = lerp(roughness, 0.85, subMask * 0.5);

                        // Animated lacy surf foam creeping up rock waterline
                        float surfBand = (1.0 - smoothstep(-0.1, 1.55, h)) * smoothstep(-0.6, 0.05, h);
                        float surfN = Fbm(IN.positionWS.xz * 0.35 + _Time.y * float2(0.18, -0.13));
                        float surfN2 = VNoise(IN.positionWS.xz * 1.4 - _Time.y * float2(0.32, 0.21));
                        float surf = saturate(surfN * 0.72 + surfN2 * 0.5 + (1.0 - abs(h) * 0.9) * 0.35 - 0.62) * surfBand * 3.2;
                        albedo = lerp(albedo, float3(0.86, 0.90, 0.93), saturate(surf));
                        roughness = lerp(roughness, 0.5, saturate(surf));
                    }

                    // Smooth blend to untouched macro normal at distance to avoid shimmer
                    float nFade = 1.0 - smoothstep(120.0, 520.0, dist);
                    N = normalize(lerp(gN, bump, 0.72 * nFade));
                }
                else
                {
                    // ===== Classic UV-mapped photoreal PBR =====
                    float2 uv = IN.uv * _UVScale.xy;
                    albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                    if (_SolidAlbedo > 0.5)
                    {
                        // Painted marine steel / rubber: keep real normal + ARM maps, but use vivid paint tint
                        // modulated by the real texture's micro-variation instead of its dark raw albedo.
                        float lumA = dot(albedo, float3(0.2126, 0.7152, 0.0722));
                        albedo = _BaseColor.rgb * (0.78 + 0.55 * saturate(lumA * 2.4));
                        tintMul = float3(1.0, 1.0, 1.0);
                    }
                    if (_UseARM > 0.5)
                    {
                        float3 arm = SAMPLE_TEXTURE2D(_ARMMap, sampler_ARMMap, uv).rgb;
                        ao = arm.r;
                        roughness = arm.g;
                        metallic = arm.b;
                    }
                    float3 mapN = DecodeNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv).xyz, _NormalScale);
                    N = PerturbNormalUV(gN, IN.positionWS, uv, mapN);
                }

                albedo *= tintMul;
                ao = lerp(1.0, ao, _AOStrength);
                metallic = saturate(metallic * _Metallic);
                float smoothness = saturate((1.0 - roughness) * _SmoothnessScale + _SmoothnessBias + wetMask * 0.22);
                roughness = 1.0 - smoothness;

                // Wet rim / grazing Fresnel boost (for rain-soaked steel & hull)
                if (_RimStrength > 0.001)
                {
                    float grazing = pow(1.0 - saturate(dot(N, V)), 4.0);
                    albedo *= lerp(1.0, 0.86, grazing * _RimStrength);
                    roughness = saturate(roughness - grazing * 0.22 * _RimStrength);
                }

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = smoothness;
                surfaceData.normalTS = half3(0.0, 0.0, 1.0);
                surfaceData.emission = _EmissionColor.rgb * _EmissionStrength;
                surfaceData.occlusion = ao;
                surfaceData.alpha = 1.0;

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
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings ShadowVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = positionCS;
                return OUT;
            }
            half4 ShadowFrag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }
            half4 DepthFrag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings DNVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }
            half4 DNFrag(Varyings IN) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
