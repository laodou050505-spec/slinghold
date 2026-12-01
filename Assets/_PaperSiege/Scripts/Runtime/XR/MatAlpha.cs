// 透视合成下透明材质的透明度通道（12-01 真机：火苗四周一块矩形露出真实房间 = “火带背景”）。
// URP 的 Lit / Unlit / Particles 着色器，颜色通道按 _SrcBlend/_DstBlend 混合，透明度通道另有 _SrcBlendAlpha/_DstBlendAlpha，
// 运行时 new 出来的材质这两个默认是 One / Zero = 直接覆盖：火苗贴图四周全透明的像素把背后积木的透明度改写成 0，
// 头显合成时透明度 0 的地方显示摄像头画面。编辑器里背景不透明、也不做这种合成，所以看不出来。
// 普通透明：透明度通道按 One / OneMinusSrcAlpha 叠（和颜色通道同一种“盖上去”的关系，配合预乘合成刚好正确）。
using UnityEngine;
using UnityEngine.Rendering;

namespace PaperSiege
{
    public static class MatAlpha
    {
        /// <summary>普通透明（SrcAlpha / OneMinusSrcAlpha），透明度通道 One / OneMinusSrcAlpha</summary>
        public static Material Fix(Material m)
        {
            if (!m) return m;
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            return m;
        }
    }
}
