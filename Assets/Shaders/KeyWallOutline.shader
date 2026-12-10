Shader "Custom/KeyWallOutline"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (0.22, 0.68, 1.0, 0.92)
        _OutlineWidth ("World Outline Expand", Float) = 0.018
        _RimPower ("Rim Power", Range(0.5, 6.0)) = 1.6
        _CoreFillAlpha ("Core Silhouette Alpha", Range(0.0, 1.0)) = 0.25
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+50"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "KeyWallOutlineForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite Off
            ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
                float _RimPower;
                float _CoreFillAlpha;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                posWS += normWS * _OutlineWidth;

                OUT.positionWS = posWS;
                OUT.normalWS = normWS;
                OUT.positionHCS = TransformWorldToHClip(posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = saturate(abs(dot(normalize(IN.normalWS), viewDirWS)));
                float rim = pow(1.0 - ndotv, _RimPower);
                float alphaMask = saturate(max(rim, _CoreFillAlpha));
                return half4(_OutlineColor.rgb, _OutlineColor.a * alphaMask);
            }
            ENDHLSL
        }
    }
}
