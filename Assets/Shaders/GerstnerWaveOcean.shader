Shader "Stormwatch/GerstnerWaveOcean"
{
    Properties
    {
        _DepthTex ("Depth Texture", 2D) = "white" {}
        _WaterNormalA ("Ocean Ripple Normal A", 2D) = "bump" {}
        _WaterNormalB ("Ocean Ripple Normal B", 2D) = "bump" {}
        _FoamTex ("Foam Detail Tex", 2D) = "white" {}
        _FoamMask ("Foam Lace Mask", 2D) = "white" {}
        _PlanarTex ("Planar Reflection RT", 2D) = "black" {}
        _PlanarStrength ("Planar Reflection Strength", Float) = 0.86
        _PlanarEnabled ("Planar Enabled", Float) = 1
        _NormalStrength ("Normal Map Strength", Float) = 0.72
        _WorldHalf ("World Half Size", Float) = 360
        _WaveTime ("Wave Time", Float) = 0
        _WaveScale ("Wave Scale", Float) = 0.9
        _SpeedScale ("Speed Scale", Float) = 0.92
        _WindStrength ("Wind Strength", Float) = 0.55
        _SunDir ("Sun Direction", Vector) = (0.72, 0.21, -0.66, 0)
        _SunColor ("Sun Color", Color) = (1, 0.82, 0.61, 1)
        _SkyZenith ("Sky Zenith", Color) = (0.13, 0.28, 0.46, 1)
        _SkyHorizon ("Sky Horizon", Color) = (0.95, 0.71, 0.52, 1)
        _FogColor ("Fog Color", Color) = (0.76, 0.70, 0.64, 1)
        _FogDensity ("Fog Density", Float) = 0.00145
        _WaterDeep ("Water Deep", Color) = (0.02, 0.14, 0.21, 1)
        _WaterShallow ("Water Shallow", Color) = (0.09, 0.39, 0.42, 1)
        _WaterScatter ("Water Scatter", Color) = (0.17, 0.49, 0.50, 1)
        _FoamTint ("Foam Tint", Color) = (0.93, 0.95, 0.97, 1)
        _Lightning ("Lightning", Float) = 0
        _SpotPos ("Spot Position", Vector) = (0, 5, 0, 0)
        _SpotDir ("Spot Direction", Vector) = (0, -0.2, 1, 0)
        _SpotIntensity ("Spot Intensity", Float) = 0
        _FlarePos ("Flare Position", Vector) = (0, 20, 0, 0)
        _FlareColor ("Flare Color", Color) = (1, 0.28, 0.12, 1)
        _FlareIntensity ("Flare Intensity", Float) = 0
        _BoatPos ("Boat Position", Vector) = (0, 0, 0, 0)
        _BoatDir ("Boat Forward XZ", Vector) = (1, 0, 0, 0)
        _WakePower ("Wake Power", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        LOD 300

        Pass
        {
            Name "OceanForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_DepthTex); SAMPLER(sampler_DepthTex);
            TEXTURE2D(_WaterNormalA); SAMPLER(sampler_WaterNormalA);
            TEXTURE2D(_WaterNormalB); SAMPLER(sampler_WaterNormalB);
            TEXTURE2D(_FoamTex); SAMPLER(sampler_FoamTex);
            TEXTURE2D(_FoamMask); SAMPLER(sampler_FoamMask);
            TEXTURE2D(_PlanarTex); SAMPLER(sampler_PlanarTex);

            CBUFFER_START(UnityPerMaterial)
                float _WorldHalf;
                float _WaveTime;
                float _WaveScale;
                float _SpeedScale;
                float _WindStrength;
                float4 _SunDir;
                float4 _SunColor;
                float4 _SkyZenith;
                float4 _SkyHorizon;
                float4 _FogColor;
                float _FogDensity;
                float4 _WaterDeep;
                float4 _WaterShallow;
                float4 _WaterScatter;
                float4 _FoamTint;
                float _Lightning;
                float4 _SpotPos;
                float4 _SpotDir;
                float _SpotIntensity;
                float4 _FlarePos;
                float4 _FlareColor;
                float _FlareIntensity;
                float4 _BoatPos;
                float4 _BoatDir;
                float _WakePower;
                float _PlanarStrength;
                float _PlanarEnabled;
                float _NormalStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float foamFold : TEXCOORD2;
                float waterDepth : TEXCOORD3;
                float waveCrest : TEXCOORD4;
                float4 screenPos : TEXCOORD5;
            };

            static const float G = 9.81;

            void EvalWave(
                float2 posXZ, float t, float localScale,
                float2 d, float amp, float len, float steep, float speedMul,
                inout float3 disp, inout float3 tangent, inout float3 binormal, inout float foamFold)
            {
                float k = 6.2831853 / len;
                float c = sqrt(G / k) * speedMul;
                float a = amp * localScale;
                float q = steep / max(k * a * 8.0, 0.0001);
                float phase = k * dot(d, posXZ) - k * c * t;
                float s = sin(phase);
                float cs = cos(phase);
                disp.x += q * a * d.x * cs;
                disp.z += q * a * d.y * cs;
                disp.y += a * s;
                float wa = k * a;
                tangent += float3(-q * d.x * d.x * wa * s, d.x * wa * cs, -q * d.x * d.y * wa * s);
                binormal += float3(-q * d.x * d.y * wa * s, d.y * wa * cs, -q * d.y * d.y * wa * s);
                foamFold += max(0.0, steep * s);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);
                float2 posXZ = wp.xz;

                float2 dUv = (posXZ / (_WorldHalf * 2.0)) + 0.5;
                float inBounds = step(0.0, dUv.x) * step(dUv.x, 1.0) * step(0.0, dUv.y) * step(dUv.y, 1.0);
                float rawDepth = lerp(1.0, SAMPLE_TEXTURE2D_LOD(_DepthTex, sampler_DepthTex, clamp(dUv, 0.0, 1.0), 0).r, inBounds);
                float depthMeters = rawDepth * 42.0;

                float distEdge = length(posXZ);
                float horizonFade = 1.0 - smoothstep(2000.0, 5400.0, distEdge);
                float shoreDamp = lerp(0.28, 1.0, smoothstep(0.0, 8.5, depthMeters));
                float localScale = _WaveScale * shoreDamp * horizonFade;

                float t = _WaveTime * _SpeedScale;
                float3 disp = float3(0, 0, 0);
                float3 tangent = float3(1, 0, 0);
                float3 binormal = float3(0, 0, 1);
                float foamFold = 0.0;

                EvalWave(posXZ, t, localScale, float2(0.86, 0.51), 0.72, 58.0, 0.34, 1.00, disp, tangent, binormal, foamFold);
                EvalWave(posXZ, t, localScale, float2(0.42, 0.91), 0.48, 41.0, 0.32, 1.04, disp, tangent, binormal, foamFold);
                EvalWave(posXZ, t, localScale, float2(0.97, -0.24), 0.32, 29.0, 0.30, 0.98, disp, tangent, binormal, foamFold);
                EvalWave(posXZ, t, localScale, float2(-0.28, 0.96), 0.24, 22.0, 0.28, 1.08, disp, tangent, binormal, foamFold);
                EvalWave(posXZ, t, localScale, float2(0.65, -0.76), 0.16, 15.5, 0.26, 1.12, disp, tangent, binormal, foamFold);
                EvalWave(posXZ, t, localScale, float2(-0.72, 0.69), 0.12, 11.2, 0.24, 1.16, disp, tangent, binormal, foamFold);
                EvalWave(posXZ, t, localScale, float2(0.22, -0.97), 0.08, 8.4, 0.20, 1.20, disp, tangent, binormal, foamFold);
                EvalWave(posXZ, t, localScale, float2(-0.94, -0.34), 0.06, 6.2, 0.18, 1.25, disp, tangent, binormal, foamFold);

                float3 displaced = wp + disp;
                float3 n = normalize(cross(binormal, tangent));

                OUT.positionCS = TransformWorldToHClip(displaced);
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                OUT.worldPos = displaced;
                OUT.worldNormal = n;
                OUT.foamFold = (foamFold / 2.12) * (0.55 + 0.45 * _WaveScale);
                OUT.waterDepth = depthMeters;
                OUT.waveCrest = saturate((disp.y / max(1.25 * max(_WaveScale, 0.4), 0.1)) * 0.5 + 0.5);
                return OUT;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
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
                for (int i = 0; i < 4; i++)
                {
                    v += a * VNoise(p);
                    p = mul(rot, p) * 2.04;
                    a *= 0.5;
                }
                return v;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - IN.worldPos;
                float dist = length(toCam);
                float3 V = toCam / max(dist, 0.001);

                // ===== Multi-octave real water ripple normal maps (two scrolling layers + gentle chop) =====
                float2 uvA = IN.worldPos.xz * 0.038 + float2(_WaveTime * 0.013, _WaveTime * 0.007);
                float2 uvB = IN.worldPos.xz * 0.085 - float2(_WaveTime * 0.019, -_WaveTime * 0.012);
                float2 uvC = IN.worldPos.xz * 0.190 + float2(-_WaveTime * 0.031, _WaveTime * 0.023);
                float2 uvD = IN.worldPos.xz * 0.420 + float2(_WaveTime * 0.052, -_WaveTime * 0.041);

                float3 nA = SAMPLE_TEXTURE2D(_WaterNormalA, sampler_WaterNormalA, uvA).xyz * 2.0 - 1.0;
                float3 nB = SAMPLE_TEXTURE2D(_WaterNormalB, sampler_WaterNormalB, uvB).xyz * 2.0 - 1.0;
                float3 nC = SAMPLE_TEXTURE2D(_WaterNormalB, sampler_WaterNormalB, uvC).xyz * 2.0 - 1.0;
                float3 nD = SAMPLE_TEXTURE2D(_WaterNormalA, sampler_WaterNormalA, uvD).xyz * 2.0 - 1.0;

                // Ground the fine ripple octaves in the distance so the sea never turns into noisy "grass-like" fuzz.
                float detailFade = 1.0 - smoothstep(35.0, 620.0, dist) * 0.72;
                float hiFade = 1.0 - smoothstep(16.0, 210.0, dist);
                float ripStrength = _NormalStrength * (0.50 + _WindStrength * 0.36) * detailFade;
                float2 microSlope = (nA.xy * 0.62 + nB.xy * 0.42 + nC.xy * 0.20 * hiFade + nD.xy * 0.08 * hiFade) * ripStrength;
                // Very gentle wind-driven variation (kept low to avoid high-frequency speckle)
                float windGrain = (Fbm(IN.worldPos.xz * 0.22 + float2(_WaveTime * 0.11, -_WaveTime * 0.08)) - 0.5) * 0.06 * ripStrength;
                microSlope += float2(windGrain, windGrain * 0.65);
                microSlope = clamp(microSlope, float2(-0.34, -0.34), float2(0.34, 0.34));

                float3 N = normalize(float3(
                    IN.worldNormal.x + microSlope.x,
                    IN.worldNormal.y,
                    IN.worldNormal.z + microSlope.y
                ));

                // Schlick Fresnel (water F0 ~ 0.02) — capped so deep blue-teal body colour stays visible at low chase angles
                float NoV = max(dot(N, V), 0.001);
                float fresnel = clamp(0.022 + 0.80 * pow(1.0 - NoV, 5.0), 0.022, 0.84);
                // Body-colour retaining term for grazing angles (keeps the sea blue-teal instead of a flat mirror of the sunset sky)
                float bodyKeep = (1.0 - smoothstep(0.02, 0.42, NoV)) * 0.26;

                // ===== Depth-based body color (Beer-Lambert shallow turquoise -> deep North Sea blue) =====
                float shallowFactor = 1.0 - smoothstep(0.4, 17.5, IN.waterDepth);
                float3 bodyColor = lerp(_WaterDeep.rgb, _WaterShallow.rgb, shallowFactor);

                // Subsurface scattering through tall wave crests when backlit
                float3 L = normalize(_SunDir.xyz);
                float backLit = pow(saturate(dot(V, -L + N * 0.42)), 3.0);
                float sss = backLit * smoothstep(0.42, 0.96, IN.waveCrest) * (0.48 + _WaveScale * 0.46);
                bodyColor += _WaterScatter.rgb * sss * (0.42 + _SunColor.rgb * 0.75);

                // ===== Reflection: procedural cool sky fallback + real planar reflection of world =====
                float3 R = reflect(-V, N);
                float ry = max(R.y, 0.0);
                // Blend the warm horizon tint toward cool marine sky-blue so reflections read as water, not golden field
                float3 coolHorizon = lerp(_SkyHorizon.rgb, float3(0.52, 0.69, 0.86), 0.72);
                float3 coolZenith = lerp(_SkyZenith.rgb, float3(0.14, 0.36, 0.64), 0.50);
                float3 skyRefl = lerp(coolHorizon, coolZenith, pow(ry, 0.40));
                float cloudRef = Fbm(R.xz / (ry + 0.24) * 1.10 + float2(_WaveTime * 0.012, _WaveTime * 0.006));
                float3 cloudTint = min(coolHorizon * 1.18, float3(0.86, 0.90, 0.96));
                skyRefl = lerp(skyRefl, cloudTint, smoothstep(0.56, 0.88, cloudRef) * 0.18 * (1.0 - ry * 0.5));
                skyRefl += float3(0.65, 0.78, 1.0) * _Lightning * 0.95;

                float3 reflColor = skyRefl;
                if (_PlanarEnabled > 0.5)
                {
                    float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 0.0001);
                    // Distort mirrored screen UV by wave slope for realistic rippling mirror
                    float distFade = saturate(28.0 / (dist * 0.075 + 4.0));
                    float2 distort = (N.xz * 0.085 + microSlope * 0.34) * distFade;
                    float2 reflUV = float2(screenUV.x, 1.0 - screenUV.y) + distort * float2(0.62, 1.0);

                    // Multi-tap softened planar sample (roughness blur on choppy water)
                    float blurSpread = lerp(0.0016, 0.0072, saturate(dist / 420.0));
                    float3 planar = SAMPLE_TEXTURE2D(_PlanarTex, sampler_PlanarTex, clamp(reflUV, 0.002, 0.998)).rgb * 0.40;
                    planar += SAMPLE_TEXTURE2D(_PlanarTex, sampler_PlanarTex, clamp(reflUV + float2(blurSpread, 0.3 * blurSpread), 0.002, 0.998)).rgb * 0.15;
                    planar += SAMPLE_TEXTURE2D(_PlanarTex, sampler_PlanarTex, clamp(reflUV - float2(blurSpread, 0.3 * blurSpread), 0.002, 0.998)).rgb * 0.15;
                    planar += SAMPLE_TEXTURE2D(_PlanarTex, sampler_PlanarTex, clamp(reflUV + float2(-0.3 * blurSpread, blurSpread), 0.002, 0.998)).rgb * 0.15;
                    planar += SAMPLE_TEXTURE2D(_PlanarTex, sampler_PlanarTex, clamp(reflUV + float2(0.3 * blurSpread, -blurSpread), 0.002, 0.998)).rgb * 0.15;
                    // Keep planar reflection natural: partially desaturate & cool toward marine blue so sunset sky doesn't turn the sea orange
                    float plLum = dot(planar, float3(0.299, 0.587, 0.114));
                    planar = lerp(planar, plLum * float3(0.60, 0.79, 1.04), 0.56) * float3(0.92, 0.98, 1.05);

                    float edge = smoothstep(0.0, 0.035, reflUV.x) * smoothstep(1.0, 0.965, reflUV.x)
                               * smoothstep(0.0, 0.035, reflUV.y) * smoothstep(1.0, 0.965, reflUV.y);
                    float planarBlend = _PlanarStrength * edge * lerp(0.50, 0.78, saturate(1.0 - dist / 700.0));
                    reflColor = lerp(skyRefl, planar * 1.02 + float3(0.65, 0.78, 1.0) * _Lightning * 0.55, planarBlend);
                }

                float3 color = lerp(bodyColor, reflColor, fresnel);
                color = lerp(color, bodyColor * 1.35 + _WaterScatter.rgb * 0.22, bodyKeep);

                // ===== Dual-lobe sun specular sparkle path using multi-scale ripples =====
                float3 H = normalize(L + V);
                float NoH = max(dot(N, H), 0.0);
                float specTight = pow(NoH, 520.0) * 2.6;
                float specMid = pow(NoH, 96.0) * 0.46;
                float specBroad = pow(NoH, 20.0) * 0.10;
                color += _SunColor.rgb * (specTight + specMid + specBroad);

                // Ship halogen searchlight reflection/sheen
                if (_SpotIntensity > 0.01)
                {
                    float3 toW = IN.worldPos - _SpotPos.xyz;
                    float sDist = length(toW);
                    float3 sDir = toW / max(sDist, 0.001);
                    float cone = smoothstep(0.83, 0.97, dot(sDir, normalize(_SpotDir.xyz)));
                    float atten = exp(-sDist * 0.009) * cone;
                    float3 sH = normalize(-sDir + V);
                    float sSpec = pow(max(dot(N, sH), 0.0), 64.0) * 4.2;
                    float sDiff = max(dot(N, -sDir), 0.0) * 0.75;
                    color += float3(1.0, 0.95, 0.84) * (sDiff + sSpec) * atten * _SpotIntensity * 0.55;
                }

                // Red distress flare shimmering across wave crests
                if (_FlareIntensity > 0.01)
                {
                    float3 fVec = _FlarePos.xyz - IN.worldPos;
                    float fDist = length(fVec);
                    float3 fDir = fVec / max(fDist, 0.001);
                    float fAtten = 1.0 / (1.0 + fDist * fDist * 0.00042);
                    float3 fH = normalize(fDir + V);
                    color += _FlareColor.rgb * (max(dot(N, fDir), 0.0) * 0.40 + pow(max(dot(N, fH), 0.0), 38.0) * 3.2) * fAtten * _FlareIntensity;
                }

                // ===== Photoreal lacy foam: real foam texture + lace mask + shoreline surf + crest whitecaps =====
                float2 fuv1 = IN.worldPos.xz * 0.068 + float2(_WaveTime * 0.020, -_WaveTime * 0.014);
                float2 fuv2 = IN.worldPos.xz * 0.175 - float2(_WaveTime * 0.034, _WaveTime * 0.022);
                float lace = SAMPLE_TEXTURE2D(_FoamMask, sampler_FoamMask, fuv1).r * 0.62
                           + SAMPLE_TEXTURE2D(_FoamMask, sampler_FoamMask, fuv2).r * 0.42;
                float foamTex = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, fuv2 * 1.3).g;
                float fn1 = Fbm(IN.worldPos.xz * 0.13 + float2(_WaveTime * 0.05, -_WaveTime * 0.035));
                float foamDetail = saturate(lace * 0.72 + foamTex * 0.42 + fn1 * 0.35);

                // Shoreline breaking surf pulsing inward around rocks & cliffs
                float shoreBand = 1.0 - smoothstep(0.15, 8.2, IN.waterDepth);
                float surfWave = sin(IN.waterDepth * 1.55 - _WaveTime * 2.3 + fn1 * 4.4) * 0.5 + 0.5;
                float shoreFoam = shoreBand * smoothstep(0.22, 0.72, surfWave * 0.62 + foamDetail * 0.78);
                float contactFoam = (1.0 - smoothstep(0.0, 2.3, IN.waterDepth)) * saturate(foamDetail * 1.35);
                shoreFoam = clamp(max(shoreFoam, contactFoam), 0.0, 1.0);

                // Open-sea whitecaps: naturally rare on gentle dawn swell, lacy and abundant in gale storm!
                float windCrest = smoothstep(0.55, 1.22, _WindStrength);
                float crestPeak = smoothstep(0.45, 0.88, IN.waveCrest);
                float crestMask = crestPeak * smoothstep(0.42 - _WindStrength * 0.10, 0.96, IN.foamFold + foamDetail * 0.52) * windCrest;
                float windStreak = smoothstep(0.70, 0.94, Fbm(float2(IN.worldPos.x * 0.08 + _WaveTime * 0.09, IN.worldPos.z * 0.23))) * _WindStrength * 0.22 * windCrest;

                // Boat hull froth ring + speed-driven Kelvin V-wake & propeller wash
                float bDist = length(IN.worldPos.xz - _BoatPos.xz);
                float hullFoam = (1.0 - smoothstep(2.5, 9.2, bDist)) * smoothstep(0.25, 0.72, foamDetail) * 0.85;
                float2 fwd2 = normalize(_BoatDir.xz + float2(0.0001, 0.0));
                float2 bDelta = IN.worldPos.xz - _BoatPos.xz;
                float behind = -dot(bDelta, fwd2);
                float lateral = abs(dot(bDelta, float2(-fwd2.y, fwd2.x)));
                float wakeBand = exp(-pow((lateral - (2.0 + behind * 0.24)) / (1.1 + behind * 0.035), 2.0));
                float wakeTrail = smoothstep(-1.0, 7.0, behind) * exp(-max(behind, 0.0) * 0.028) * wakeBand;
                float propWash = exp(-pow(lateral / (1.4 + max(behind, 0.0) * 0.06), 2.0)) * smoothstep(-5.5, -1.0, behind) * smoothstep(38.0, 4.0, behind) * 0.8;
                float wakeFoam = saturate((wakeTrail * 0.95 + propWash * 0.65) * _WakePower * (0.45 + foamDetail * 0.95));
                hullFoam = saturate(hullFoam + wakeFoam);

                float totalFoam = saturate(shoreFoam * 0.94 + crestMask * (0.80 + _WindStrength * 0.32) + windStreak + hullFoam);
                float foamDaylight = 0.30 + 0.62 * max(dot(N, L), 0.0) + 0.18 * saturate(_SunColor.r) + _Lightning * 0.90;
                float3 foamLit = _FoamTint.rgb * foamDaylight * (0.78 + 0.42 * foamDetail);
                color = lerp(color, foamLit, totalFoam * 0.94);

                // Exponential atmospheric fog blending seamlessly into horizon sky
                float fogFactor = 1.0 - exp(-pow(max(dist * _FogDensity, 0.0), 1.48));
                float3 fogCol = _FogColor.rgb + float3(0.52, 0.65, 0.88) * _Lightning * 0.42;
                color = lerp(color, fogCol, saturate(fogFactor));

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
