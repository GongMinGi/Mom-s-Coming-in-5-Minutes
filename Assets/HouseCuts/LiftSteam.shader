Shader "House/LiftSteam"
{
    Properties { _Tint("Light",Color)=(1,1,1,1) _Phase("Time",Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            float _Phase;
            CBUFFER_END
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(float4 p:POSITION, float2 uv:TEXCOORD0) {
                Output o;
                o.pos = TransformObjectToHClip(p.xyz);
                o.uv = uv;
                return o;
            }
            float hash(float2 p) {
                float3 v = frac(p.xyx * .1031);
                v += dot(v, v.yzx + 33.33);
                return frac((v.x + v.y) * v.z);
            }
            float noise(float2 p) {
                float2 q = floor(p), t = frac(p);
                t = t*t*(3-2*t);
                return lerp(lerp(hash(q), hash(q+float2(1,0)),t.x),
                            lerp(hash(q+float2(0,1)),hash(q+1),t.x),t.y);
            }
            half4 frag(Output i):SV_Target {
                float2 uv=i.uv;
                float x=abs(uv.x-.5)*2;
                float2 p=float2(uv.x*9, uv.y*2.5)-_Phase*float2(.65,.32);
                p.x+=noise(p.yx+_Phase)*1.5;
                float n=.5*noise(p)+.28*noise(p*2.1)+.15*noise(p*4.3)+.07*noise(p*8.1);
                float density=smoothstep(.026,.51,n-.64*uv.y-.67*x*x*x);
                return half4(_Tint.rgb, _Tint.a*density*saturate(uv.y*5.1)*saturate((1-uv.y)*6));
            }
            ENDHLSL
        }
    }
}
