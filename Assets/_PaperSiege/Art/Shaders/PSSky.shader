// 程序天空穹顶（手绘感）：天顶 → 地平线渐变、太阳 / 月亮（柔边 + 光晕）、手绘云层（分层噪声 + 硬一点的边 + 底部压暗）、星星（入夜后）。
// 画在一个包住玩家的大球内侧，深度最远，透视画面之前先画；只在“盒盖掀开”的那片天花板区域里看得到（盒盖木板挡住其余部分）。
// 时段参数由 SkyDome.cs 插值后写进来。
Shader "PaperSiege/Sky"
{
    Properties
    {
        _Zenith ("天顶色", Color) = (0.42, 0.62, 0.86, 1)
        _Horizon ("地平线色", Color) = (0.93, 0.86, 0.72, 1)
        _SunColor ("太阳色", Color) = (1, 0.92, 0.7, 1)
        _SunDir ("太阳方向", Vector) = (0.3, 0.5, 0.8, 0)
        _SunSize ("太阳大小", Range(0.005, 0.2)) = 0.045
        _CloudColor ("云色", Color) = (1, 0.98, 0.95, 1)
        _CloudShade ("云底色", Color) = (0.75, 0.72, 0.78, 1)
        _CloudCover ("云量", Range(0, 1)) = 0.45
        _Stars ("星星", Range(0, 1)) = 0
        _Moon ("月亮（1 = 太阳画成月亮）", Range(0, 1)) = 0
        _Swirl ("敌城上空的云打转", Range(0, 1)) = 0
        _SwirlDir ("打转中心方向", Vector) = (0, 0.3, 1, 0)
        _Fade ("整体透明度", Range(0, 1)) = 1
        [NoScaleOffset] _CloudTex ("手绘云全景（沉浸模式）R轮廓 G明暗 B编号", 2D) = "black" {}
        [Header(Lid mask)]
        _LidCenter ("开口中心（世界，天花板高度）", Vector) = (0, 2.5, 1.6, 0)
        _LidRight ("开口横向（单位向量）", Vector) = (1, 0, 0, 0)
        _LidFwd ("开口纵向（单位向量）", Vector) = (0, 0, 1, 0)
        _LidHalf ("开口半宽 / 半长（米）", Vector) = (1.2, 2.2, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-300" "RenderPipeline" = "UniversalPipeline" }
        Cull Front ZWrite Off ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha   // 12-01：透明度通道单独按“盖上去”叠（预乘合成下开口边缘才不发亮）
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon, _SunColor, _CloudColor, _CloudShade;
                float4 _SunDir, _SwirlDir, _LidCenter, _LidRight, _LidFwd, _LidHalf;
                half _SunSize, _CloudCover, _Stars, _Moon, _Swirl, _Fade;
            CBUFFER_END
            TEXTURE2D(_CloudTex); SAMPLER(sampler_CloudTex);
            float _PSStorm; float4 _PSStormCol;
            float4 _FwFlashDir, _FwFlashCol;   // 全局（12-12）：烟花炸开的方向（w = 亮度）和颜色，SkyDome 每帧写
            float _SkyImmersive;   // 全局（12-11）：1 = 沉浸模式，整片天空都画（不再只限天花板开口），地平线以下用地平线色垫底

            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; float3 wp : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A a)
            {
                V o; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = TransformObjectToHClip(a.pos.xyz);
                o.dir = TransformObjectToWorldDir(a.pos.xyz);
                o.wp = TransformObjectToWorld(a.pos.xyz);
                return o;
            }

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }
            float fbm(float2 p) { float v = 0, a = 0.5; for (int k = 0; k < 5; k++) { v += a * noise(p); p *= 2.03; a *= 0.5; } return v; }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // 只在“盒盖开口”里画天空：从眼睛沿视线打到天花板平面，落点在开口矩形里才算天空，其余透明（露出真实房间）
                float3 eye = _WorldSpaceCameraPos;
                float3 vd = normalize(i.wp - eye);
                float mask = 1;
                if (_SkyImmersive < 0.5)
                {
                    if (vd.y <= 0.02) discard;
                    float tc = (_LidCenter.y - eye.y) / vd.y;
                    float3 hp = eye + vd * tc - _LidCenter.xyz;
                    float2 lp = float2(dot(hp, _LidRight.xyz), dot(hp, _LidFwd.xyz));
                    float2 edge = _LidHalf.xy - abs(lp);
                    mask = saturate(min(edge.x, edge.y) / 0.03);   // 边缘 3 cm 柔一下
                    if (mask <= 0) discard;
                }
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                // 渐变：地平线附近暖，往上过渡到天顶色（曲线偏向地平线）
                half3 col = lerp(_Horizon.rgb, _Zenith.rgb, pow(up, 0.55));
                // 太阳 / 月亮
                float3 sd = normalize(_SunDir.xyz);
                float c = dot(d, sd);
                float disc = smoothstep(cos(_SunSize * 1.08), cos(_SunSize * 0.92), c);
                float glow = pow(saturate(c), 24.0) * 0.35 + pow(saturate(c), 4.0) * 0.12;
                // 月牙：再减一个偏一点的圆
                float3 sd2 = normalize(sd + float3(0.03, 0.02, 0));
                float bite = smoothstep(cos(_SunSize * 1.0), cos(_SunSize * 0.85), dot(d, sd2)) * _Moon;
                col = lerp(col, _SunColor.rgb, saturate(disc - bite));
                col += _SunColor.rgb * glow * (1 - _Moon * 0.6);
                // 烟花照亮：炸点方向一圈光，云被照得更亮（下面混云时再乘一次）
                float fwk = saturate(dot(d, _FwFlashDir.xyz));
                half3 fwl = _FwFlashCol.rgb * _FwFlashDir.w * (pow(fwk, 5.0) * 0.3 + pow(fwk, 28.0) * 0.45);
                // 星星（只在天上半球、云少的地方）
                float2 sp = d.xz / (d.y + 0.35) * 60;
                float st = step(0.9965, hash(floor(sp))) * smoothstep(0.5, 0.15, length(frac(sp) - 0.5)) * smoothstep(0.05, 0.3, up);
                // 云：天空平面上的分层噪声，手绘感 = 边缘偏硬 + 两层颜色（亮面 / 阴面）
                if (_SkyImmersive > 0.5)
                {
                    // 整片天空的星星：格子更密、更小，亮度有大有小（天窗里那种大颗的铺满天就显得又大又少）
                    float2 s2 = d.xz / (d.y + 0.55) * 95;
                    float2 ci = floor(s2); float h1 = hash(ci), h2 = hash(ci + 17.3);
                    float2 off = (float2(h2, hash(ci + 5.1)) - 0.5) * 0.5;
                    st = step(0.965, h1) * smoothstep(0.16 + 0.14 * h2, 0.04, length(frac(s2) - 0.5 - off)) * (0.35 + 0.65 * h2) * smoothstep(0.03, 0.25, up);
                    // 沉浸模式：离线画好的手绘云全景（方位 360° × 仰角 0～70°，正中 = 敌城方向），比现算两遍分层噪声好看也更省
                    float2 ae = float2(atan2(dot(d, _LidRight.xyz), dot(d, _LidFwd.xyz)) / 6.2831853, asin(clamp(d.y, -1, 1)) / 1.2217305);
                    // 敌城快破时，它上空的云打转
                    float2 c0 = float2(0, 0.26);
                    float2 q = (ae - c0) * float2(5.142857, 1);
                    float rr = length(q);
                    float aa = _Swirl * (2.2 * exp(-rr * 4.0) + sin(_Time.y * 0.35) * 0.5 * exp(-rr * 5.0));
                    float ca = cos(aa), sa = sin(aa);
                    q = float2(q.x * ca - q.y * sa, q.x * sa + q.y * ca);
                    float2 cuv = q / float2(5.142857, 1) + c0;
                    cuv.x += _Time.y * 0.0005;
                    half3 ct = SAMPLE_TEXTURE2D_LOD(_CloudTex, sampler_CloudTex, float2(frac(cuv.x + 0.5) - 0.5 + 1.0, saturate(cuv.y)), 0).rgb;
                    half keep = saturate((_CloudCover * 1.9 + 0.12 - ct.b) * 8.0);          // 云少的时段只留一部分云
                    half ca2 = smoothstep(0.35, 0.65, ct.r) * keep * step(cuv.y, 0.995) * smoothstep(0.0, 0.02, d.y);
                    half3 cc = lerp(_CloudShade.rgb, _CloudColor.rgb, ct.g);
                    // 靠近地平线的云淡一点，融进天边
                    cc = lerp(cc, _Horizon.rgb, (1 - smoothstep(0.0, 0.28, up)) * 0.45);
                    cc *= 0.93;                                                             // 亮面留一点余量，不要一整片死白
                    cc += _SunColor.rgb * glow * 0.12 * ct.g * (1 - _Moon);
                    col = lerp(col + st * _Stars * (1 - ca2), cc, ca2 * 0.97);
                    // 12-12 输了（沉浸模式）：一层暗色风暴云从敌城那边的地平线压过来，前沿推过头顶到身后（_PSStorm 0→1）
                    if (_PSStorm > 0.001)
                    {
                        float2 pl = d.xz / (d.y + 0.18);                                   // 天空平面坐标（地平线约 5.5、头顶 0）
                        float along = dot(pl, normalize(_LidFwd.xz));                      // 正 = 敌城那边
                        float front = lerp(3.4, -5.0, _PSStorm);                           // 从远山顶上方（约 3）起步，推过头顶到身后
                        float2 sp2 = pl * 1.1 - normalize(_LidFwd.xz) * _Time.y * 0.05;          // 云团本身也往玩家这边飘
                        float n2 = fbm(sp2);
                        half reach = smoothstep(front - 0.9, front + 0.9, along + (n2 - 0.5) * 1.6);   // 前沿是一道参差的云边
                        half sc = saturate(smoothstep(0.36, 0.56, n2 + 0.1) * reach * smoothstep(0.0, 0.1, up));   // 云团之间留缝
                        half sh2 = smoothstep(0.4, 0.75, fbm(sp2 * 1.7 + 3.1));
                        half3 storm = lerp(_PSStormCol.rgb * 0.55, _PSStormCol.rgb * 1.15, sh2);
                        col = lerp(col, storm, sc * 0.96);
                        ca2 = max(ca2, sc);
                    }
                    return half4(col + fwl * (1 + ca2 * 1.6), _Fade);
                }
                float2 cp = d.xz / (d.y + 0.18) * 1.6;
                // 打转：靠近 _SwirlDir 的地方把采样坐标绕中心转
                float3 sw = normalize(_SwirlDir.xyz);
                float2 swc = sw.xz / (sw.y + 0.18) * 1.6;
                float2 rel = cp - swc;
                float r = length(rel);
                float ang = _Swirl * 3.0 * exp(-r * 1.2) + _Time.y * 0.6 * _Swirl * exp(-r * 1.5);
                float cs = cos(ang), sn = sin(ang);
                cp = swc + float2(rel.x * cs - rel.y * sn, rel.x * sn + rel.y * cs);
                cp += _Time.y * float2(0.012, 0.004);
                float n = fbm(cp);
                float cover = 1.0 - _CloudCover;
                float cl = smoothstep(cover, cover + 0.08, n) * smoothstep(0.0, 0.18, up);
                float shade = smoothstep(cover + 0.02, cover + 0.22, fbm(cp + float2(0.07, 0.05)));
                half3 cloud = lerp(_CloudShade.rgb, _CloudColor.rgb, shade);
                col = lerp(col + st * _Stars * (1 - cl), cloud, cl * 0.92);
                return half4(col + fwl * (1 + cl * 1.6), _Fade * mask);
            }
            ENDHLSL
        }
    }
}
