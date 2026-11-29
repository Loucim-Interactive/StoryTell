Shader "StoryTell/CoastalGround"
{
    Properties
    {
        _BaseMap("Ground", 2D) = "white" {}
        _BaseColor("Terrain tint", Color) = (.54,.57,.49,1)
        _PeatColor("Peat variation", Color) = (.19,.22,.18,1)
        _HorizonColor("Horizon", Color) = (.48,.55,.59,1)
        _VariationStrength("Variation strength", Range(0,1)) = .34
        _FogDensity("Coastal haze", Float) = .0048
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _PeatColor, _HorizonColor;
            float _VariationStrength, _FogDensity;
            CBUFFER_END
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
            struct V { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; float2 uv:TEXCOORD2; };
            V Vert(A i)
            {
                V o; o.world=TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.normalOS);
                o.uv=TRANSFORM_TEX(i.uv,_BaseMap); return o;
            }
            half4 Frag(V i):SV_Target
            {
                half3 normal=normalize(i.normal);
                Light sun=GetMainLight();
                half3 light=max(SampleSH(normal),half3(.08,.08,.08))+sun.color*saturate(dot(normal,sun.direction));
                half3 albedo=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_BaseColor.rgb;
                float2 cell=floor(i.world.xz*.045);
                half variation=frac(sin(dot(cell,float2(12.9898,78.233)))*43758.5453);
                half slope=1-saturate(normal.y);
                albedo=lerp(albedo,_PeatColor.rgb,saturate(variation*_VariationStrength+slope*.22));
                half3 ground=albedo*light;
                // The visual coast must merge into the sky even in isolated review cameras.
                float depth=length(i.world-GetCameraPositionWS())*_FogDensity;
                return half4(lerp(_HorizonColor.rgb,ground,exp(-depth*depth)),1);
            }
            ENDHLSL
        }
    }
}
