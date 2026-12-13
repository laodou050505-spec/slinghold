// 沉浸场景的草地（12-11）：手绘大色块 + 干笔触边，和山岩草皮顶同一组颜色；受光 / 阴影 / 背光色调和积木着色器一致。
// _Field（64 m 见方）：R 深浅 G 枯草 B 土路 A 树影；_Dab（2.4 m 见方平铺）：R 每一笔的随机值 G 草叶短线。
// 色块边缘 = 低频场 + 笔触值 过阈值 → 边缘就是一笔一笔的，而不是渐变；远处笔触收掉、只剩大色块，再融进地平线色。
Shader "PaperSiege/Ground"
{
    Properties
    {
        [NoScaleOffset] _Field ("色块场", 2D) = "gray" {}
        [NoScaleOffset] _Dab ("笔触", 2D) = "gray" {}
        _Mid ("草", Color) = (0.498, 0.541, 0.325, 1)
        _Dark ("深草", Color) = (0.384, 0.455, 0.278, 1)
        _Light ("浅草", Color) = (0.573, 0.608, 0.404, 1)
        _Dry ("枯草", Color) = (0.620, 0.557, 0.333, 1)
        _Dirt ("土路", Color) = (0.612, 0.506, 0.353, 1)
        _Ink ("草叶线", Color) = (0.275, 0.333, 0.208, 1)
        _Cap ("山岩顶上的草皮：城门前的土路 x 中心 / 半宽 / z 终点 / 启用", Vector) = (0, 0, 0, 0)
        _FieldOfs ("色块场偏移（山岩顶用另一块）/ 缩放", Vector) = (0, 0, 1, 0)
        _ShadowTint ("背光色调", Color) = (0.72, 0.66, 0.76, 1)
        _Ambient ("环境光强度", Range(0, 2)) = 1.1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+50" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _ _PS_FLOORCLIP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Field); SAMPLER(sampler_Field);
            TEXTURE2D(_Dab); SAMPLER(sampler_Dab);
            CBUFFER_START(UnityPerMaterial)
                half4 _Mid, _Dark, _Light, _Dry, _Dirt, _Ink, _ShadowTint;
                half _Ambient;
                float4 _Cap, _FieldOfs;
            CBUFFER_END
            half4 _PSHaze; float4 _PSHazeRange; float _PSFloorClip;
            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float2 lp : TEXCOORD1; half3 n : TEXCOORD2; half3 amb : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A a)
            {
                V o = (V)0; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(a.pos.xyz); o.pos = TransformWorldToHClip(o.wp);
                o.lp = a.pos.xz; o.n = TransformObjectToWorldNormal(a.n);
                o.amb = SampleSH(o.n) * _Ambient;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #ifdef _PS_FLOORCLIP
                clip(i.wp.y - _PSFloorClip + 0.003);
                #endif
                float dist = distance(i.wp, _WorldSpaceCameraPos);
                float2 fuv = i.lp * _FieldOfs.z / 64.0 + 0.5 + _FieldOfs.xy;
                half4 f = SAMPLE_TEXTURE2D(_Field, sampler_Field, fuv);
                half inMap = step(abs(fuv.x - 0.5), 0.5) * step(abs(fuv.y - 0.5), 0.5) * (1 - _Cap.w);   // 土路 / 树影只有中间这一张有
                half2 dab = SAMPLE_TEXTURE2D(_Dab, sampler_Dab, i.lp / 2.4).rg;
                // 远一点换大一号的笔触（近处 2.4 m 一张、远处 13 m 一张），不会看出重复，也不会糊成一片
                half2 dabF = SAMPLE_TEXTURE2D(_Dab, sampler_Dab, i.lp.yx / 13.0).rg;
                half nearK = 1 - smoothstep(5.0, 13.0, dist);
                half d = lerp(dabF.r, dab.r * 0.6h + dabF.r * 0.4h, nearK) - 0.5h;
                half w = 0.02h + saturate(dist * 0.02h) * 0.06h;                              // 远处边缘稍软，免得闪
                half t = f.r + d * 0.30h;
                half3 c = lerp(_Dark.rgb, _Mid.rgb, smoothstep(0.40h - w, 0.40h + w, t));
                c = lerp(c, _Light.rgb, smoothstep(0.68h - w, 0.68h + w, t));
                c = lerp(c, _Dry.rgb, smoothstep(0.66h - w, 0.66h + w, f.g + d * 0.34h));
                half lane = saturate(1.5 - abs(i.lp.x - _Cap.x - 0.04 * sin(i.lp.y * 7.0)) / max(0.01, _Cap.y)) * saturate((_Cap.z - i.lp.y) / 0.25) * _Cap.w;
                half p = f.b * inMap + lane + d * 0.42h;
                c = lerp(c, _Dark.rgb, smoothstep(0.36h - w, 0.36h + w, p) * 0.55h);          // 土路边上一圈深一点的草
                half road = smoothstep(0.48h - w, 0.48h + w, p);
                c = lerp(c, _Dirt.rgb, road);
                c *= 1.0h + d * 0.16h;                                                        // 每一笔自己的明暗
                c = lerp(c, _Ink.rgb, dab.g * nearK * (1 - road) * 0.55h);                     // 草叶短线
                half3 N = normalize(i.n);
                // 12-12：陡面（草皮下翻的边）画成深褐色泥土 → 石缝里看到的是草皮下一层厚土，不是一块布的边（用户：平台别像桌布）
                half side = smoothstep(0.45h, 0.75h, 1.0h - saturate(N.y));
                c = lerp(c, _Dirt.rgb * (0.42h + d * 0.12h), side);
                Light ml = GetMainLight(TransformWorldToShadowCoord(i.wp));
                half k = smoothstep(0.26h, 0.58h, dot(N, ml.direction) * 0.5h + 0.5h) * ml.shadowAttenuation;
                half blob = smoothstep(0.25h, 0.25h + 0.12h, f.a * inMap + d * 0.20h * step(0.02h, f.a));   // 树影：边缘也是笔触
                k *= 1 - blob * 0.8h;
                half3 col = c * ml.color * k + c * i.amb * lerp(_ShadowTint.rgb, 1.0h, 0.35h);
                col = lerp(col, _PSHaze.rgb, saturate((dist - _PSHazeRange.x) * _PSHazeRange.y) * _PSHaze.a);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
