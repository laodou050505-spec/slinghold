// 目标标记（12-11 PICO 反馈：新玩家进游戏过一会儿才看到对面的城，第一次对着自己的城打了好几炮）：
// 敌城帅旗上方一支上下跳动的木箭头（朝下指），提醒“打这里”。出现有过程（从上方落下、弹一下），收起往上飘走缩小。
// 箭头用积木同一种手绘着色器的漆色材质（砖红箭头 + 奶白尾羽），不是发光图标。
using System.Collections;
using UnityEngine;

namespace PaperSiege
{
    public class TargetMarker : MonoBehaviour
    {
        Transform target, body;
        float t0, show;
        bool closing;

        public static TargetMarker Build(Transform target)
        {
            var go = new GameObject("TargetMarker");
            var m = go.AddComponent<TargetMarker>();
            m.target = target;
            m.Make();
            m.StartCoroutine(m.In());
            return m;
        }

        void Make()
        {
            body = new GameObject("Arrow").transform;
            body.SetParent(transform, false);
            var lib = BlockLibrary.I;
            Material red = lib ? lib.Paint(Paint.Brick) : null, cream = lib ? lib.Paint(Paint.Cream) : null;
            // 箭头：倒放的四棱锥（头）+ 方杆 + 两片尾羽，整体约 22 cm 长（3 米外看得清）
            Part(PrimitiveType.Cube, new Vector3(0, 0.12f, 0), new Vector3(0.035f, 0.14f, 0.035f), red);
            var head = Part(PrimitiveType.Cylinder, new Vector3(0, 0.02f, 0), new Vector3(0.11f, 0.05f, 0.11f), red);
            head.localRotation = Quaternion.identity;
            // 圆柱压扁当箭头底座，再加一个倒置的“尖”
            var tip = Part(PrimitiveType.Cube, new Vector3(0, -0.035f, 0), new Vector3(0.06f, 0.06f, 0.06f), red);
            tip.localRotation = Quaternion.Euler(45, 0, 45);
            Part(PrimitiveType.Cube, new Vector3(0.03f, 0.21f, 0), new Vector3(0.05f, 0.05f, 0.008f), cream).localRotation = Quaternion.Euler(0, 0, 30);
            Part(PrimitiveType.Cube, new Vector3(-0.03f, 0.21f, 0), new Vector3(0.05f, 0.05f, 0.008f), cream).localRotation = Quaternion.Euler(0, 0, -30);
        }

        Transform Part(PrimitiveType t, Vector3 p, Vector3 s, Material m)
        {
            var g = GameObject.CreatePrimitive(t);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(body, false);
            g.transform.localPosition = p; g.transform.localScale = s;
            var r = g.GetComponent<Renderer>();
            if (m) r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g.transform;
        }

        IEnumerator In()
        {
            for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / 0.5f) { show = 1f - (1f - k) * (1f - k) * (1f - k); yield return null; }
            show = 1f;
        }

        public void Close() { if (closing) return; closing = true; StopAllCoroutines(); StartCoroutine(Out()); }

        IEnumerator Out()
        {
            float s0 = show;
            for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / 0.4f) { show = s0 * (1f - k); yield return null; }
            Destroy(gameObject);
        }

        void LateUpdate()
        {
            if (!target) { Destroy(gameObject); return; }
            t0 += Time.unscaledDeltaTime;
            var d = Director.I;
            var basePos = target.position + Vector3.up * 0.42f;
            float bob = Mathf.Abs(Mathf.Sin(t0 * 3.2f)) * 0.08f;
            transform.position = basePos + Vector3.up * (bob + (1f - show) * 0.6f);
            // 正面朝玩家，绕竖轴慢转一点点，像挂着
            if (d && d.head)
            {
                var to = Vector3.ProjectOnPlane(d.head.transform.position - transform.position, Vector3.up);
                if (to.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(-to.normalized, Vector3.up) * Quaternion.Euler(0, Mathf.Sin(t0 * 1.3f) * 12f, 0);
            }
            transform.localScale = Vector3.one * Mathf.Max(0.001f, show);
        }
    }
}
