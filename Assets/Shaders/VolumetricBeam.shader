Shader "Stormwatch/VolumetricBeam"
{
    Properties
    {
        _Color ("Beam Color", Color) = (1.0, 0.94, 0.78, 0.28)
        _Intensity ("Intensity", Float) = 1.0
        _EdgeSoft ("Edge Softness", Float) = 2.2
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BeamPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _EdgeSoft;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float3 viewDir : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(wp);
                OUT.worldNormal = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDir = normalize(_WorldSpaceCameraPos - wp);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float fresnel = pow(abs(dot(normalize(IN.worldNormal), normalize(IN.viewDir))), _EdgeSoft);
                // uv.y = 0 at apex/lamp, 1 at far end; smooth near-camera fade prevents bridge glare
                float axialFade = pow(saturate(1.0 - IN.uv.y), 1.75) * smoothstep(0.05, 0.30, IN.uv.y);
                float alpha = _Color.a * fresnel * axialFade * _Intensity;
                return half4(_Color.rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
