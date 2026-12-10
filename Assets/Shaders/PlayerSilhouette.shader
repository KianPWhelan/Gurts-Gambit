Shader "Custom/PlayerSilhouette"
{
    Properties
    {
        _SilhouetteColor ("Core Silhouette Color", Color) = (0.16, 0.68, 1.0, 0.55)
        _RimColor ("Rim Highlight Color", Color) = (0.78, 0.95, 1.0, 0.92)
        _RimPower ("Rim Power", Range(0.5, 6.0)) = 1.85
        _StencilRef ("Stencil Ref", Int) = 47
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+60"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "PlayerSilhouettePass"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Back
            ZWrite Off
            ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref [_StencilRef]
                ReadMask 255
                WriteMask 255
                Comp NotEqual
                Pass Replace
            }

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
                half4 _SilhouetteColor;
                half4 _RimColor;
                float _RimPower;
                int _StencilRef;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);

                OUT.positionWS = posWS;
                OUT.normalWS = normWS;
                OUT.positionHCS = TransformWorldToHClip(posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 n = normalize(IN.normalWS);
                float ndotv = saturate(abs(dot(n, viewDirWS)));
                float rim = pow(1.0 - ndotv, _RimPower);

                half3 rgb = lerp(_SilhouetteColor.rgb, _RimColor.rgb, rim);
                half alpha = lerp(_SilhouetteColor.a, _RimColor.a, rim);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
