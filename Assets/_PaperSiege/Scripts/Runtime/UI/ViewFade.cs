// 幕布（12-12）：对局中途换场景时先把眼前慢慢遮暗、换好再撤掉，不让玩家看到桌子 / 外景 / 透视一下子跳变。
// 一块贴在相机前 12 cm 的深色面片，最后画、不做深度测试；透明度通道按 MatAlpha 写，透视合成时也能盖住真实房间。
// 用真实时间（暂停时 timeScale = 0 也照常动）。
using System.Collections;
using UnityEngine;

namespace PaperSiege
{
    public static class ViewFade
    {
        static GameObject quad;
        static Material mat;
        public static float Alpha { get; private set; }
        static float lastTick;   // 最近一次有淡入淡出在推进的真实时间

        /// <summary>淡到 target（0 = 全开，1 = 全遮），用 seconds 秒；在协程里 yield return</summary>
        public static IEnumerator To(float target, float seconds)
        {
            Ensure();
            float from = Alpha;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.01f, seconds))
            {
                Set(Mathf.Lerp(from, target, Mathf.SmoothStep(0, 1, t)));
                lastTick = Time.unscaledTime;
                yield return null;
            }
            Set(target);
            lastTick = Time.unscaledTime;
        }

        // 12-13 看门狗：淡入淡出的协程被别的流程打断（例如换场景途中被直接切关 / 回标题），幕布超过 0.6 秒没人推就自己撤掉，绝不停在全黑
        class Watchdog : MonoBehaviour
        {
            void Update()
            {
                if (Alpha <= 0.001f || Time.unscaledTime - lastTick < 0.6f) return;
                Set(Mathf.Max(0f, Alpha - Time.unscaledDeltaTime / 0.5f));
            }
        }

        static void Set(float a)
        {
            Alpha = a;
            if (!quad) return;
            mat.SetColor("_BaseColor", new Color(0.05f, 0.045f, 0.04f, a));
            quad.SetActive(a > 0.001f);
        }

        static void Ensure()
        {
            var cam = Director.I && Director.I.head ? Director.I.head.transform : Camera.main ? Camera.main.transform : null;
            if (quad && cam && quad.transform.parent == cam) return;
            if (quad) Object.Destroy(quad);
            quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "ViewFade";
            quad.AddComponent<Watchdog>();
            Object.Destroy(quad.GetComponent<Collider>());
            if (cam) quad.transform.SetParent(cam, false);
            quad.transform.localPosition = new Vector3(0, 0, 0.12f);
            quad.transform.localScale = new Vector3(0.6f, 0.6f, 1f);   // 12 cm 外 60 cm 宽：两只眼的视野都盖满
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "ViewFade" };
                mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0); mat.SetFloat("_ZWrite", 0); mat.SetFloat("_Cull", 0);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 4000;
                MatAlpha.Fix(mat);
            }
            var r = quad.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Set(Alpha);
        }
    }
}
