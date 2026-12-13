// 沉浸模式的夜（12-12 用户：沉浸模式光照另做，夜里不能一片黑）。光本身在 SkyDome.ImmTimes 里调（月光冷、弱、能看清），这里是夜里的“活物”：
//   ① 萤火虫：两座城之间的草地上一层（近、小）+ 四周林边一大圈（远、大一点），一闪一闪慢慢飘；
//   ② 远处的孔明灯：山谷里六七盏大孔明灯慢慢往上飘、被风带着斜走，飘出天顶后再从远山后面升起一盏。
// 都跟着夜色（SkyLantern.Night）来去：天黑下来萤火虫才一只只亮起来、孔明灯才开始放；天亮时不再放新的，已经在天上的照常飘走。
// 只在沉浸模式；切回真实房间时立刻清掉（换场景有幕布遮着）。
using System.Collections.Generic;
using UnityEngine;

namespace PaperSiege
{
    public class NightLife : MonoBehaviour
    {
        ParticleSystem nearFly, farFly;
        readonly List<(SkyLantern l, float speed, float drift, float sway)> lanterns = new();
        float K;
        const int LanternCount = 7;
        const float TopY = 46f;

        void Update()
        {
            var d = Director.I;
            bool imm = Progress.Immersive && d && d.level != null && d.arena;
            if (!imm) { if (nearFly || lanterns.Count > 0) Clear(); K = 0; return; }
            float target = Mathf.InverseLerp(0.35f, 0.9f, SkyLantern.Night);
            K = Mathf.MoveTowards(K, target, Time.deltaTime * 0.25f);
            if (K <= 0.001f && !nearFly && lanterns.Count == 0) return;
            var a = d.arena;
            var f = a.forward; var r = Vector3.Cross(Vector3.up, f);
            var e = a.enemy ? a.enemy.transform.position : a.tableCenter + f * 2.4f;
            float len = Vector3.Dot(e - a.tableCenter, f);
            if (!nearFly)
            {
                nearFly = Fx.Fireflies(Vector3.zero, Vector3.one, 0.03f, 60);
                farFly = Fx.Fireflies(Vector3.zero, Vector3.one, 0.11f, 140);
                nearFly.transform.SetParent(transform, true); farFly.transform.SetParent(transform, true);
            }
            // 近：从自己城前 0.8 m 起到敌城后 2 m（不飘到脸上），宽 6 m、离地 0.1～1.3 m
            nearFly.transform.SetPositionAndRotation(new Vector3(0, 0.7f, 0) + a.tableCenter.WithY(0) + f * (0.8f + (len + 1.2f) * 0.5f), Quaternion.LookRotation(f));
            var sh = nearFly.shape; sh.scale = new Vector3(6f, 1.2f, len + 1.2f);
            // 远：前方 4～38 m、宽 40 m 的一大片，离地 0.3～3.5 m（不包住玩家：大颗的飘到眼前会变成一团绿光）
            farFly.transform.SetPositionAndRotation(a.tableCenter.WithY(1.9f) + f * 21f, Quaternion.LookRotation(f));
            var sh2 = farFly.shape; sh2.scale = new Vector3(40f, 3.2f, 34f);
            var em = nearFly.emission; em.rateOverTime = 7f * K;
            var em2 = farFly.emission; em2.rateOverTime = 16f * K;

            // 孔明灯
            if (K > 0.4f && lanterns.Count < LanternCount)
            {
                bool first = lanterns.Count == 0;
                for (int i = lanterns.Count; i < LanternCount; i++) Spawn(a, f, r, first ? Random.Range(2f, 34f) : -3f);
            }
            float dt = Time.deltaTime, t = Time.time;
            for (int i = lanterns.Count - 1; i >= 0; i--)
            {
                var (l, speed, drift, sway) = lanterns[i];
                if (!l) { lanterns.RemoveAt(i); continue; }
                var p = l.transform.position;
                p += (Vector3.up * speed + r * drift + Vector3.right * Mathf.Sin(t * 0.21f + sway) * 0.06f) * dt;
                l.transform.position = p;
                if (p.y > TopY)
                {
                    Destroy(l.gameObject); lanterns.RemoveAt(i);
                    if (K > 0.4f) Spawn(a, f, r, -3f);   // 夜里：飘走一盏，远山后面再升起一盏
                }
            }
        }

        void Spawn(Arena a, Vector3 f, Vector3 r, float y)
        {
            // 前方 ±75°，30～58 m（有的在近一圈远山前面、有的从山后面升起来）
            float ang = Random.Range(-75f, 75f) * Mathf.Deg2Rad, dist = Random.Range(30f, 58f);
            var dir = f * Mathf.Cos(ang) + r * Mathf.Sin(ang);
            var p = a.tableCenter.WithY(y) + dir * dist;
            var l = SkyLantern.Make(transform, Vector3.zero, Random.Range(1.1f, 1.7f));
            l.transform.position = p;
            lanterns.Add((l, Random.Range(0.28f, 0.5f), Random.Range(-0.12f, 0.12f), Random.Range(0f, 10f)));
        }

        void Clear()
        {
            if (nearFly) Destroy(nearFly.gameObject);
            if (farFly) Destroy(farFly.gameObject);
            nearFly = farFly = null;
            foreach (var (l, _, _, _) in lanterns) if (l) Destroy(l.gameObject);
            lanterns.Clear();
        }
    }

    static class VecExt
    {
        public static Vector3 WithY(this Vector3 v, float y) => new Vector3(v.x, y, v.z);
    }
}
