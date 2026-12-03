Shader "SteelSeas/NorthAtlanticOcean"
{
    Properties
    {
        _DeepColor ("Deep Sea Color", Color) = (0.04, 0.11, 0.16, 1)
        _ShallowColor ("Surface Scatter Color", Color) = (0.10, 0.22, 0.28, 1)
        _SkyHorizonColor ("Overcast Horizon Color", Color) = (0.56, 0.63, 0.69, 1)
        _FoamColor ("Whitecap Foam Color", Color) = (0.86, 0.90, 0.93, 1)
        _NormalMapA ("Wave Normal A", 2D) = "bump" {}
        _NormalMapB ("Wave Normal B", 2D) = "bump" {}
        _FoamTex ("Foam Texture", 2D) = "white" {}
        _NormalScale ("Normal Strength", Range(0.1, 2.5)) = 1.05
        _WaveScale ("World UV Scale", Float) = 0.0085
        _WaveSpeed ("Wave Scroll Speed", Float) = 0.032
        _WaveAmp ("Gerstner Amplitude", Float) = 0.72
        _Smoothness ("Specular Smoothness", Range(0.1, 0.98)) = 0.84
        _FoamThreshold ("Foam Crest Threshold", Range(0.1, 1.5)) = 0.58
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float  waveHeight : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
            };

            TEXTURE2D(_NormalMapA); SAMPLER(sampler_NormalMapA);
            TEXTURE2D(_NormalMapB); SAMPLER(sampler_NormalMapB);
            TEXTURE2D(_FoamTex);    SAMPLER(sampler_FoamTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ShallowColor;
                half4 _SkyHorizonColor;
                half4 _FoamColor;
                float _NormalScale;
                float _WaveScale;
                float _WaveSpeed;
                float _WaveAmp;
                float _Smoothness;
                float _FoamThreshold;
            CBUFFER_END

            void ComputeGerstner(float2 xz, float t, out float h, out float3 n)
            {
                // 4 layered North Atlantic swell directions
                float2 d1 = normalize(float2(0.82, 0.57));
                float2 d2 = normalize(float2(-0.45, 0.89));
                float2 d3 = normalize(float2(0.28, -0.96));
                float2 d4 = normalize(float2(-0.91, -0.41));

                float p1 = dot(xz, d1) * 0.042 + t * 1.15;
                float p2 = dot(xz, d2) * 0.078 + t * 1.55;
                float p3 = dot(xz, d3) * 0.135 + t * 2.10;
                float p4 = dot(xz, d4) * 0.210 + t * 2.65;

                float a1 = _WaveAmp * 0.55;
                float a2 = _WaveAmp * 0.26;
                float a3 = _WaveAmp * 0.13;
                float a4 = _WaveAmp * 0.06;

                h = sin(p1) * a1 + sin(p2) * a2 + sin(p3) * a3 + sin(p4) * a4;

                float2 grad =
                    d1 * (cos(p1) * a1 * 0.042) +
                    d2 * (cos(p2) * a2 * 0.078) +
                    d3 * (cos(p3) * a3 * 0.135) +
                    d4 * (cos(p4) * a4 * 0.210);

                n = normalize(float3(-grad.x, 1.0, -grad.y));
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float distCam = distance(posWS.xz, _WorldSpaceCameraPos.xz);
                // Attenuate vertex displacement far away to eliminate horizon aliasing
                float atten = saturate(1.0 - distCam / 9000.0);

                float h;
                float3 wn;
                ComputeGerstner(posWS.xz, _Time.y, h, wn);
                posWS.y += h * atten;

                OUT.positionWS = posWS;
                OUT.normalWS = lerp(float3(0, 1, 0), wn, atten);
                OUT.waveHeight = h;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 viewDir = normalize(_WorldSpaceCameraPos - IN.positionWS);
                float dist = length(_WorldSpaceCameraPos - IN.positionWS);
                float detailFade = saturate(1.0 - dist / 6500.0);

                // Dual scrolling world-space normal maps
                float2 uvA = IN.positionWS.xz * _WaveScale + float2(_Time.y * _WaveSpeed, _Time.y * _WaveSpeed * 0.65);
                float2 uvB = IN.positionWS.xz * (_WaveScale * 1.73) + float2(-_Time.y * _WaveSpeed * 0.78, _Time.y * _WaveSpeed * 1.12);

                half3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapA, sampler_NormalMapA, uvA), _NormalScale * detailFade);
                half3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapB, sampler_NormalMapB, uvB), _NormalScale * 0.85 * detailFade);
                half3 detailN = normalize(half3(nA.x + nB.x, 1.0, nA.y + nB.y));

                float3 N = normalize(IN.normalWS + float3(detailN.x, 0, detailN.z) * 0.75);

                Light mainLight = GetMainLight();
                float3 L = normalize(mainLight.direction);
                float3 H = normalize(L + viewDir);

                float ndotl = saturate(dot(N, L));
                float fresnel = pow(1.0 - saturate(dot(N, viewDir)), 4.2);
                fresnel = saturate(0.06 + fresnel * 0.86);

                // Cold North Atlantic scatter & overcast sky reflection
                half3 waterBase = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(ndotl * 0.65 + IN.waveHeight * 0.35));
                half3 skyRefl = lerp(_SkyHorizonColor.rgb * 0.72, _SkyHorizonColor.rgb * 1.15, fresnel);
                half3 col = lerp(waterBase, skyRefl, fresnel * 0.78);

                // Sun glint through dawn overcast clouds
                float specPow = exp2(10.0 * _Smoothness + 1.0);
                float spec = pow(saturate(dot(N, H)), specPow) * 0.85;
                col += mainLight.color.rgb * spec;

                // Subtle whitecap foam on wave crests
                half foamSample = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, uvA * 2.4).a;
                float crest = saturate((IN.waveHeight / max(0.05, _WaveAmp) - _FoamThreshold) * 2.2);
                float foamMask = saturate(crest * foamSample * detailFade * 1.4);
                col = lerp(col, _FoamColor.rgb * (0.7 + 0.3 * ndotl), foamMask);

                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
