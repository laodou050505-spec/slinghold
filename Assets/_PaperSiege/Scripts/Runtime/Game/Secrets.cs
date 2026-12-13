// 彩蛋（12-12 用户：多做有趣的彩蛋交互）。共 5 个，存档（发现过的不再挂木牌）；终章结算显示“发现彩蛋 x/5”。
//   ① 天上开花：弹几乎竖直往天上射，飞到最高点（比桌面高 1.3 m 以上）在天上炸成烟花；五种弹五种花型，每种弹第一次开花奖励 1 发同种弹；
//   ② 五花齐放：五种花型都开过 → 满天一起放一次；
//   ③ 流星许愿：夜关每 25～45 秒划过一颗流星，看着它（眼动 6°，没眼动按头朝向 10°）= 许愿：流星闪一下，弹盒里多一发石丸；
//   ④ 三连中礼花：连续三发都打中敌城 → 敌方山岩那边升起一朵金色礼花（每次三连都有）；
//   ⑤ 拍拍帅旗：手掌往下拍两下自己的帅旗（没着火时；着火时那是灭火）→ 旗子欢快地抖、灯笼一闪、冒一圈星光（每次都有）。
// 手势都是现成的（射、看、拍），不加新手势；奖励只给弹，不影响胜负判定。
using System.Collections;
using UnityEngine;

namespace PaperSiege
{
    public class Secrets : MonoBehaviour
    {
        public enum Egg { Bloom, AllBlooms, Wish, Streak, PatKing }
        public const int Count = 5;
        static readonly string[] Names = { "天上开花", "五花齐放", "流星许愿", "三连中礼花", "拍拍帅旗" };
        public static Secrets I { get; private set; }

        public static int Found { get { int m = PlayerPrefs.GetInt("ps_eggs", 0), n = 0; for (int i = 0; i < Count; i++) if ((m & (1 << i)) != 0) n++; return n; } }
        static bool Has(Egg e) => (PlayerPrefs.GetInt("ps_eggs", 0) & (1 << (int)e)) != 0;
        static int Blooms { get => PlayerPrefs.GetInt("ps_blooms", 0); set { PlayerPrefs.SetInt("ps_blooms", value); PlayerPrefs.Save(); } }
        public static void ClearAll() { PlayerPrefs.DeleteKey("ps_eggs"); PlayerPrefs.DeleteKey("ps_blooms"); PlayerPrefs.Save(); }

        Director d;
        HintTag toast;

        void Awake() { I = this; }
        void Start() { d = Director.I; Projectile.Impacted += OnImpact; }
        void OnDestroy() { Projectile.Impacted -= OnImpact; if (toast) Destroy(toast.gameObject); }

        void Discover(Egg e)
        {
            if (Has(e)) return;
            PlayerPrefs.SetInt("ps_eggs", PlayerPrefs.GetInt("ps_eggs", 0) | (1 << (int)e)); PlayerPrefs.Save();
            StopCoroutine(nameof(Toast));
            StartCoroutine(Toast(e));
        }

        // 第一次发现：左前方挂一块木牌（视线左前方 32°，右边是提示木牌 / 自己城的补给盘，不挡）
        IEnumerator Toast(Egg e)
        {
            yield return new WaitForSeconds(0.6f);
            if (!d || !d.head) yield break;
            if (!toast) toast = HintTag.Build(d.head.transform);
            var h = d.head.transform; var f = Vector3.ProjectOnPlane(h.forward, Vector3.up).normalized;
            if (f.sqrMagnitude < 0.5f) f = d.arena ? d.arena.forward : Vector3.forward;
            toast.pin = h.position + Quaternion.AngleAxis(-32f, Vector3.up) * f * 0.8f - Vector3.up * 0.1f;
            toast.Show(Loc.T("彩蛋：") + Loc.T(Names[(int)e]) + $"\n{Found} / {Count}");
            Sfx.Star(toast.transform.position);
            yield return new WaitForSeconds(4.5f);
            if (toast) toast.Show("");
        }

        // ───── ① 天上开花（Projectile 在玩家弹飞到最高点时调）
        public static bool TryBloom(Projectile p)
        {
            var d = Director.I;
            if (!I || !d || !d.arena || !d.sky || d.phase != Director.Phase.Battle) return false;
            if (p.transform.position.y < d.arena.tableCenter.y + 1.3f) return false;
            // 回归里查出：第 14 / 15 关正常玩法要高抛（分裂丸、越墙打秤盘），只看高度会把这些弹在最高点吃掉。
            // → 只有“朝天乱打 / 打飞了”的弹才开花：按抛物线算它会落在哪，落点在敌城范围里（外扩 0.5 m）就照常飞
            if (AimedAtCastle(p, d)) return false;
            var kind = p.type switch { Ammo.Fire => Fx.FwKind.Chrysanthemum, Ammo.Ice => Fx.FwKind.Ring, Ammo.Bomb => Fx.FwKind.Crackle, Ammo.Split => Fx.FwKind.Crossette, _ => Fx.FwKind.Peony };
            var col = p.type switch { Ammo.Fire => new Color(1f, 0.62f, 0.25f), Ammo.Ice => new Color(0.55f, 0.9f, 1f), Ammo.Bomb => new Color(0.95f, 0.95f, 1f), Ammo.Split => new Color(1f, 0.85f, 0.45f), _ => new Color(1f, 0.45f, 0.4f) };
            if (!d.sky.Bloom(p.transform.position, col, kind)) return false;
            Fx.Sparkle(p.transform.position, col, 0.05f);
            I.Discover(Egg.Bloom);
            int bit = 1 << (int)p.type, m = Blooms;
            if ((m & bit) == 0)
            {
                Blooms = m | bit;
                d.ammo.Add(p.type, 1);   // 这种弹第一次开花：奖励一发同种弹
                if (Blooms == 31) I.StartCoroutine(I.AllBlooms());
            }
            return true;
        }

        /// <summary>从当前位置、速度按抛物线外推，弹落到敌城顶 / 底两个高度时的水平落点，有一个在敌城外扩 0.5 m 的范围里就算“瞄着敌城”</summary>
        static bool AimedAtCastle(Projectile p, Director d)
        {
            var e = d.arena.enemy; if (!e) return false;
            bool any = false; var bb = new Bounds();
            foreach (var b in e.blocks) { if (!b) continue; if (!any) { bb = b.WorldBounds; any = true; } else bb.Encapsulate(b.WorldBounds); }
            if (!any) return false;
            var rb = p.GetComponent<Rigidbody>(); if (!rb) return false;
            float g = -Physics.gravity.y * GameTuning.I.shotGravity; if (g <= 0.01f) return false;
            var pos = p.transform.position; var v = rb.linearVelocity;
            foreach (float y in new[] { bb.max.y, bb.min.y })
            {
                float h = pos.y - y; if (h < 0f) continue;
                float t = (v.y + Mathf.Sqrt(v.y * v.y + 2f * g * h)) / g;   // y(t) = pos.y + v.y t - ½ g t² 落到 y 的时刻
                float x = pos.x + v.x * t, z = pos.z + v.z * t;
                if (x > bb.min.x - 0.5f && x < bb.max.x + 0.5f && z > bb.min.z - 0.5f && z < bb.max.z + 0.5f) return true;
            }
            return false;
        }

        IEnumerator AllBlooms()
        {
            yield return new WaitForSeconds(1.6f);
            Discover(Egg.AllBlooms);
            var kinds = new[] { Fx.FwKind.Peony, Fx.FwKind.Chrysanthemum, Fx.FwKind.Ring, Fx.FwKind.Crackle, Fx.FwKind.Crossette };
            var cols = new[] { new Color(1f, 0.45f, 0.4f), new Color(1f, 0.62f, 0.25f), new Color(0.55f, 0.9f, 1f), new Color(0.95f, 0.95f, 1f), new Color(1f, 0.85f, 0.45f) };
            for (int i = 0; i < 5 && d.sky; i++) { d.sky.FireShow(cols[i], kinds[i], i - 2); yield return new WaitForSeconds(0.18f); }
        }

        // ───── ④ 三连中（同一发分裂出来的几颗 0.35 秒内只算一次）
        int streak; float lastHitT = -9f;
        void OnImpact(Ammo a, Vector3 p, Block b, Side from)
        {
            if (from != Side.Player || !d || !d.arena || d.phase != Director.Phase.Battle) return;
            bool hit = b && b.castle && b.castle == d.arena.enemy;
            if (Time.time - lastHitT < 0.35f) return;   // 分裂丸的几颗 / 同一发弹跳
            if (!hit) { streak = 0; return; }
            lastHitT = Time.time;
            if (++streak < 3) return;
            streak = 0;
            if (d.sky) d.sky.Salute(d.arena.enemy.transform.position);
            Discover(Egg.Streak);
        }

        // ───── ⑤ 拍拍帅旗（Defense.Pats 在手掌往下拍到自己帅旗时调；1.5 秒内两下）
        float patT = -9f; int patN;
        public static void PatKing(Block king)
        {
            if (!I || !king) return;
            I.patN = Time.time - I.patT < 1.5f ? I.patN + 1 : 1;
            I.patT = Time.time;
            Fx.Dust(king.WorldBounds.center, 0.02f, 3);
            if (I.patN < 2) return;
            I.patN = 0;
            foreach (var fs in king.GetComponentsInChildren<FlagSway>()) fs.Shake(1f);
            I.StartCoroutine(I.KingCheer(king));
            I.Discover(Egg.PatKing);
        }

        IEnumerator KingCheer(Block king)
        {
            var c = king.WorldBounds.center + Vector3.up * king.WorldBounds.extents.y * 0.6f;
            Sfx.Star(c);
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f;
                Fx.Sparkle(c + new Vector3(Mathf.Cos(a), 0.3f, Mathf.Sin(a)) * 0.05f, new Color(1f, 0.88f, 0.5f), 0.025f);
            }
            for (float t = 0; t < 0.7f && king; t += Time.deltaTime) { KingLook.SetGlow(king, 1f + 0.6f * Mathf.Sin(t / 0.7f * Mathf.PI)); yield return null; }
            if (king && king.castle) KingLook.SetGlow(king, (float)king.castle.kingHP / Mathf.Max(1, king.castle.kingMaxHP));
        }

        // ───── ③ 流星许愿
        float nextMeteor = 20f;
        void Update()
        {
            if (!d || !d.sky || d.phase != Director.Phase.Battle || d.paused) return;
            if (SkyLantern.Night < 0.7f) { nextMeteor = Time.time + Random.Range(12f, 20f); return; }
            if (Time.time < nextMeteor) return;
            nextMeteor = Time.time + Random.Range(25f, 45f);
            if (d.sky.MeteorPath(out var a, out var b)) StartCoroutine(Meteor(a, b));
        }

        /// <summary>测试：马上放一颗流星</summary>
        public void ForceMeteor() { if (d.sky.MeteorPath(out var a, out var b)) StartCoroutine(Meteor(a, b)); }

        IEnumerator Meteor(Vector3 a, Vector3 b)
        {
            var trail = Fx.Meteor(a, d.head ? Mathf.Max(0.05f, Vector3.Distance(a, d.head.transform.position) * 0.013f) : 0.6f);   // 70 m 外约 0.9 m：头显里看得出是一道光
            float dur = Mathf.Clamp(Vector3.Distance(a, b) / 28f, 0.9f, 1.8f), looked = 0f;
            bool wished = false;
            for (float t = 0; t < dur && trail; t += Time.deltaTime)
            {
                float k = t / dur;
                var p = Vector3.Lerp(a, b, k);
                trail.transform.position = p;
                if (!wished && d.head)
                {
                    var input = HandInput.Instance;
                    bool eye = input && input.EyeTracked;
                    var ray = eye ? input.Gaze : new Ray(d.head.transform.position, d.head.transform.forward);
                    bool on = Vector3.Angle(ray.direction, p - ray.origin) < (eye ? 6f : 10f);
                    looked = on ? looked + Time.deltaTime : Mathf.Max(0f, looked - Time.deltaTime);
                    if (looked > 0.25f)
                    {
                        wished = true;
                        Fx.Glow(p, new Color(0.85f, 0.92f, 1f), Mathf.Max(0.6f, Vector3.Distance(p, d.head.transform.position) * 0.04f));
                        d.ammo.Add(Ammo.Stone, 1);
                        Sfx.Star(d.head.transform.position + d.head.transform.forward * 0.5f);
                        Discover(Egg.Wish);
                    }
                }
                yield return null;
            }
            if (trail) { var em = trail.emission; em.enabled = false; Destroy(trail.gameObject, 1f); }
        }
    }
}
