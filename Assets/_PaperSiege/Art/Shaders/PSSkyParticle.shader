// 天上的粒子（烟花）：和天空穹顶同一条规则——从眼睛到这个像素连一条视线，它穿过天花板平面的那一点必须落在“盒盖开口”里，
// 而且这个像素本身在天花板以上，才画出来。头显里真实天花板是透视画面、挡不住虚拟物体，
// 11-26 合成真实房间时看到：开口外的火星直接画在了真实天花板 / 墙上，像在屋里炸开。开口参数由 SkyDome 写成全局变量。
// 12-12：沉浸模式（_SkyImmersive = 1）整片天空都能画，不裁；贴图 R = 白热核心、A = 彩色光晕；_Smoke = 1 时当烟用（普通透明混合、只用 A）。
Shader "PaperSiege/SkyParticle"
{
    Properties
    {
        _BaseMap ("贴图（R 核心 / A 光晕）", 2D) = "white" {}
        _Smoke ("当烟用（1 = 普通透明、只用光晕通道）", Float) = 0
        [HideInInspector] _Src ("", Float) = 5
        [HideInInspector] _Dst ("", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off ZTest LEqual
        Blend [_Src] [_Dst], Zero One   // 默认叠加（SrcAlpha One）：烟花发光；透明度通道不动（12-01 预乘合成：发光直接加在画面上）。烟用 SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half _Smoke;
            CBUFFER_END
            float _SkyImmersive;   // 全局：1 = 沉浸模式
            float4 _SkyLidCenter, _SkyLidRight, _SkyLidFwd, _SkyLidHalf;   // 全局（SkyDome.BuildLid 写入）

            struct A { float4 pos : POSITION; half4 col : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; half4 col : COLOR; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A a)
            {
                V o; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(a.pos.xyz);
                o.pos = TransformWorldToHClip(o.wp);
                o.col = a.col; o.uv = TRANSFORM_TEX(a.uv, _BaseMap);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float mask = 1;
                if (_SkyImmersive < 0.5)
                {
                    float3 eye = _WorldSpaceCameraPos;
                    float ceil = _SkyLidCenter.y;
                    if (i.wp.y < ceil + 0.02) discard;                     // 掉到天花板以下：不画
                    float3 vd = i.wp - eye;
                    if (vd.y <= 0.001) discard;
                    float3 hp = eye + vd * ((ceil - eye.y) / vd.y) - _SkyLidCenter.xyz;
                    float2 lp = float2(dot(hp, _SkyLidRight.xyz), dot(hp, _SkyLidFwd.xyz));
                    float2 edge = _SkyLidHalf.xy - abs(lp);
                    mask = saturate(min(edge.x, edge.y) / 0.03);
                    if (mask <= 0) discard;
                }
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                if (_Smoke > 0.5) return half4(i.col.rgb, t.a * i.col.a * mask);
                // 光晕 = 本色；核心 = 本色 + 按亮度掺白（亮的星中间白热，快灭的余烬核心也跟着暗）
                half lum = max(i.col.r, max(i.col.g, i.col.b));
                half3 rgb = i.col.rgb * t.a * 1.15 + t.r * (i.col.rgb * 0.7 + lum * 0.4);
                return half4(rgb * (i.col.a * mask), 1);
            }
            ENDHLSL
        }
    }
}
