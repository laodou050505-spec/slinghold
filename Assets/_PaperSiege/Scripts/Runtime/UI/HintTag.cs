// 提示木牌（实物界面）：一块手刻小木牌挂在一根绳上，浮在视野右前方，毛笔字写提示。
// 换提示有过程：旧牌往上荡出去（淡出）→ 换字 → 新牌从上面落下来、晃几下停住。头转得多了牌子才慢慢跟过去（不黏在脸上）。
using System.Collections;
using TMPro;
using System.Collections.Generic;
using UnityEngine;

namespace PaperSiege
{
    public class HintTag : MonoBehaviour
    {
        public Transform head;
        /// <summary>挂在固定点（比如桌上的演示台上方）；null = 跟着视线浮在右前方</summary>
        public Vector3? pin;
        Transform tag, hang;
        TextMeshPro text;
        LineRenderer cord;
        Vector3 anchor, anchorGoal;
        float swing, swingVel, drop = 1f, pauseK;
        float lean, yaw; Vector3 jitter;   // 每次换牌随机一点：歪一点、转一点、挂的位置错开几厘米（不死板）
        string current = "";
        Coroutine co;
        const float Scale = 3.2f;          // 模型 6×4 cm → 约 19×13 cm
        const float Cord = 0.07f;
        SkyLantern lantern;

        static readonly System.Collections.Generic.List<HintTag> all = new();
        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDestroy() { all.Remove(this); }

        /// <summary>结算 / 回标题时：所有提示木牌往上荡走收起（不和结算横木叠在一起）</summary>
        public static void HideAll() { foreach (var h in all.ToArray()) if (h && h.gameObject.activeSelf) h.Show(""); }

        /// <summary>已分出胜负（结算挂着）时不再挂提示</summary>
        static bool Over => Director.I && (Director.I.phase == Director.Phase.Won || Director.I.phase == Director.Phase.Lost);

        // 12-13 夜里字要认得清：纸牌用一份打开 _SignLit 的道具材质（夜里被灯笼照亮）；道具本身那份不动
        static Material signMat;
        static Material SignMat(Material src)
        {
            if (!signMat && src) { signMat = new Material(src) { name = src.name + "_Sign" }; signMat.SetFloat("_SignLit", 1f); }
            return signMat ? signMat : src;
        }

        public static HintTag Build(Transform head)
        {
            var h = new GameObject("HintTag").AddComponent<HintTag>();
            h.head = head;
            h.BuildLook();
            h.gameObject.SetActive(false);
            return h;
        }

        void BuildLook()
        {
            hang = new GameObject("Hang").transform;
            hang.SetParent(transform, false);
            tag = new GameObject("Tag").transform;
            tag.SetParent(hang, false);
            tag.localPosition = Vector3.down * Cord;
            tag.localScale = Vector3.one * Scale;
            var lib = BlockLibrary.I;
            var m = lib ? lib.Meshes("H_Tag") : null;
            if (m != null && m.lod0 && lib.propMaterial)
            {
                var g = new GameObject("Look"); g.transform.SetParent(tag, false);
                g.AddComponent<MeshFilter>().sharedMesh = m.lod0;
                g.AddComponent<MeshRenderer>().sharedMaterial = SignMat(lib.propMaterial);
            }
            else
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(tag, false); g.transform.localScale = new Vector3(0.06f, 0.04f, 0.004f); g.transform.localPosition = new Vector3(0, -0.014f, 0);
                g.GetComponent<Renderer>().material.color = new Color(0.9f, 0.85f, 0.74f);
            }
            // 字：写在木牌正面（模型正面朝本地 -Z）
            var tgo = new GameObject("Text");
            tgo.transform.SetParent(tag, false);
            // 11-27 用户：注意字号和排版。木牌模型 6×4 cm（y +0.6 ～ −3.4 cm），穿绳孔和孔下的木结在 y 0 ～ −0.9 cm：
            //   字只排在孔下面那块（y −1.0 ～ −3.1 cm）、左右各留 4 mm；字体从细笔画的手写体换成粗一点的思源黑体（头显分辨率下手写体的细笔画会糊）
            // 版心 = 穿绳孔下沿（−0.26 cm）再留 1.4 mm 到木牌底边倒角上方（−3.2 cm）：中心 −1.85 cm。字块在版心里上下左右都居中（11-27 用户：注意排版，居中更好）
            tgo.transform.localPosition = new Vector3(0, -0.0185f, -0.0026f);
            text = tgo.AddComponent<TextMeshPro>();
            text.font = Fonts.Sans ? Fonts.Sans : Fonts.Hand;
            text.fontStyle = FontStyles.Bold;
            text.rectTransform.sizeDelta = new Vector2(0.05f, 0.022f);   // 四周各留约 3～5 mm
            text.textWrappingMode = TextWrappingModes.NoWrap;   // 只在写好的换行处换行（自动换行会把短句再拆碎、字被缩得很小）
            text.enableAutoSizing = true; text.fontSizeMin = 0.05f; text.fontSizeMax = 0.6f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(0.13f, 0.08f, 0.05f);   // 墨色（深褐，压得住木纹）
            text.lineSpacing = 0f;
            // 绳
            cord = gameObject.AddComponent<LineRenderer>();
            cord.material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(0.55f, 0.45f, 0.32f) };
            cord.widthMultiplier = 0.0012f; cord.positionCount = 2;
            cord.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        Vector3 Goal() => Avoid(RawGoal());

        Vector3 RawGoal()
        {
            if (pin.HasValue) return pin.Value;
            var f = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized; var r = Vector3.Cross(Vector3.up, f);
            // 11-26 巡检：原来在眼前偏右 17°、比眼睛略高，正好挡住投石机出手后弹道往上走的那段（第十关还挂在敌城上空）
            // → 挪到投石机（右 12～15°、低 15°）的右下方：约右 25°、低 23°。弹道从投石机往左上走，挡不着；
            //   比补给盘（低 53°）高得多，也不挡自己城。（第一次试低 12°：加上随机偏移，第十关还是盖住了投石机）
            return head.position + f * 0.5f + r * 0.24f - Vector3.up * 0.24f + jitter;
        }

        // ── 避让（12-11 PICO 反馈：提示木牌有时插进自己的城里）
        // 木牌（含下面挂的手势卡）相对挂点的范围：落定时按实际渲染范围更新，没落定前用保守值
        Vector3 relMin = new(-0.11f, -0.24f, -0.05f), relMax = new(0.11f, 0.02f, 0.05f);
        static int obstFrame = -1;
        static readonly List<Bounds> obst = new();

        /// <summary>要避开的东西：两座城（活着的积木）、弹盒、补给盘。每帧算一次，所有木牌共用</summary>
        static List<Bounds> Obstacles()
        {
            if (obstFrame == Time.frameCount) return obst;
            obstFrame = Time.frameCount; obst.Clear();
            var d = Director.I;
            if (!d || !d.arena) return obst;
            foreach (var c in new[] { d.arena.mine, d.arena.enemy })
            {
                if (!c) continue;
                bool any = false; var b = new Bounds();
                foreach (var k in c.blocks) { if (!k || k.Dead || !k.gameObject.activeInHierarchy) continue; if (!any) { b = k.WorldBounds; any = true; } else b.Encapsulate(k.WorldBounds); }
                if (any) obst.Add(b);
            }
            foreach (var t in new Component[] { d.sling ? d.sling.Box : null, d.supply ? d.supply.Tray : null })
            {
                if (!t || !t.gameObject.activeInHierarchy) continue;
                bool any = false; var b = new Bounds();
                foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                if (any) obst.Add(b);
            }
            return obst;
        }

        /// <summary>挂点 g 处木牌会碰到城 / 道具：先往上抬（最多 45 cm），抬不够再往玩家右侧让开</summary>
        Vector3 Avoid(Vector3 g)
        {
            const float M = 0.03f;   // 离城至少 3 cm
            for (int it = 0; it < 4; it++)
            {
                var box = new Bounds(); box.SetMinMax(g + relMin, g + relMax);
                bool hit = false;
                foreach (var o in Obstacles())
                {
                    var e = o; e.Expand(M * 2f);
                    if (!e.Intersects(box)) continue;
                    hit = true;
                    float up = e.max.y - box.min.y;
                    if (up <= 0.45f) g += Vector3.up * up;
                    else
                    {
                        var r = head ? Vector3.ProjectOnPlane(head.right, Vector3.up).normalized : Vector3.right;
                        float side = Vector3.Dot(e.max - box.min, r) > 0 ? Vector3.Dot(e.max, r) - Vector3.Dot(box.min, r) : 0f;
                        g += r * Mathf.Max(0.05f, side);
                    }
                    break;
                }
                if (!hit) break;
            }
            return g;
        }

        /// <summary>落定后按实际渲染范围（木牌 + 手势卡）更新相对挂点的大小</summary>
        void MeasureSelf()
        {
            bool any = false; var b = new Bounds();
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is LineRenderer || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) return;
            relMin = Vector3.Min(b.min - transform.position, new Vector3(-0.05f, -0.1f, -0.03f));
            relMax = Vector3.Max(b.max - transform.position, new Vector3(0.05f, 0f, 0.03f));
        }

        GestureCard card;
        /// <summary>
        /// 教学用：木牌下面再挂一块手势小木牌（缩小的示范手循环做这一步的动作 + 两个字 + 进度圆钉），
        /// 参考《梦境玩具战》的教学卡：一个会动的手势图 + 一句短话 + 进度点。传 null = 摘掉。
        /// </summary>
        public GestureCard Card(GestureCard.Kind? k, int done = -1, int total = 0)
        {
            if (k == null) { if (card) Destroy(card.gameObject); card = null; return null; }
            if (!card)
            {
                // 木牌下沿：按 H_Tag 网格的包围盒算（模型原点在穿绳孔）
                var lib = BlockLibrary.I;
                var m = lib ? lib.Meshes("H_Tag") : null;
                float bottom = m != null && m.lod0 ? -m.lod0.bounds.min.y * Scale : 0.13f;
                card = GestureCard.Build(hang, Vector3.down * (Cord + bottom + 0.004f), 0.012f, k.Value, 0, GestureCard.H + 0.024f);   // 比速查卡高 2.4 cm：字上面一排进度圆钉
                card.transform.localScale = Vector3.one * 1.6f;   // 约 10×14 cm，和木牌（19×13 cm）配
                card.drop = 0; card.kick = 1;
                StartCoroutine(CardIn());
            }
            else card.SetKind(k.Value);
            if (total > 0) card.SetProgress(done, total);
            return card;
        }

        IEnumerator CardIn()
        {
            yield return new WaitForSeconds(0.25f);
            for (float k = 0; card && k < 1f; k += Time.deltaTime / 0.3f) { card.drop = k; yield return null; }
            if (card) { card.drop = 1; card.kick = 1; }
        }

        /// <summary>换一句提示（中文原文，内部走 Loc）。空串 = 收起</summary>
        public void Show(string zh)
        {
            if (Over) zh = "";
            if (zh == current && gameObject.activeSelf) return;
            if (string.IsNullOrEmpty(zh) && !gameObject.activeSelf) { current = ""; return; }
            current = zh;
            if (co != null) StopCoroutine(co);
            if (!gameObject.activeSelf) { gameObject.SetActive(true); anchor = anchorGoal = Goal(); drop = 1f; }
            co = StartCoroutine(Swap(zh));
        }

        IEnumerator Swap(string zh)
        {
            // 旧牌往上荡出去
            for (float k = drop; k < 1f; k += Time.deltaTime / 0.22f) { drop = k; yield return null; }
            drop = 1f;
            if (string.IsNullOrEmpty(zh)) { gameObject.SetActive(false); yield break; }
            text.text = Loc.T(zh);
            lean = Random.Range(-5f, 5f); yaw = Random.Range(-7f, 7f);
            jitter = new Vector3(Random.Range(-0.03f, 0.03f), Random.Range(-0.02f, 0.025f), 0);
            anchor = anchorGoal = Goal();
            // 新牌从上面落下来，落定后晃几下
            for (float k = 1f; k > 0f; k -= Time.deltaTime / 0.35f) { drop = k; yield return null; }
            drop = 0f;
            swingVel = 3.2f;
        }

        void LateUpdate()
        {
            if (!head) return;
            // 头转了不少才慢慢跟过去
            if (drop < 0.02f && Time.frameCount % 15 == 0) MeasureSelf();
            var g = Goal();
            // 跟随：头转得多了才跟过去；避让：新位置会碰到城就立刻挪（不等转头）
            var cur = new Bounds(); cur.SetMinMax(anchorGoal + relMin, anchorGoal + relMax);
            bool blocked = false;
            foreach (var o in Obstacles()) { var e = o; e.Expand(0.06f); if (e.Intersects(cur)) { blocked = true; break; } }
            if (blocked || Vector3.Distance(g, anchorGoal) > 0.18f) anchorGoal = g;
            var prev = anchor;
            anchor = Vector3.Lerp(anchor, anchorGoal, 1f - Mathf.Exp(-Time.deltaTime * 2.5f));
            // 移动途中也避让（12-11 巡检：起点终点都不碰，中途滑过自己城的尖塔顶）
            if (!pin.HasValue) anchor = Avoid(anchor);
            // 绳上的牌子像钟摆：跟随移动时被带着晃
            var acc = (anchor - prev) / Mathf.Max(1e-3f, Time.deltaTime);
            swingVel += (-swing * 40f - swingVel * 3f) * Time.deltaTime - Vector3.Dot(acc, head.right) * 0.6f * Time.deltaTime;
            swing += swingVel * Time.deltaTime;
            // 12-12 暂停时往上收起（暂停板右下的场景横木会被它的挂绳穿过）；时间冻住了，用真实时间
            pauseK = Mathf.MoveTowards(pauseK, Director.I && Director.I.paused ? 1f : 0f, Time.unscaledDeltaTime / 0.3f);
            float dd = Mathf.Max(drop, pauseK * pauseK * (3f - 2f * pauseK));
            var lift = Vector3.up * (dd * dd * 0.25f);
            transform.position = anchor + lift;
            var toHead = Vector3.ProjectOnPlane(head.position - transform.position, Vector3.up);
            transform.rotation = Quaternion.LookRotation(-toHead.normalized, Vector3.up) * Quaternion.Euler(0, yaw, 0);
            hang.localRotation = Quaternion.Euler(0, 0, lean + swing * Mathf.Rad2Deg * 0.35f);
            float a = 1f - dd;
            text.alpha = a;
            float pk = pauseK * pauseK * (3f - 2f * pauseK);
            tag.localScale = Vector3.one * Scale * Mathf.Lerp(0.85f, 1f, a) * Mathf.Max(0.001f, 1f - pk);   // 暂停：边往上收边缩没
            cord.enabled = pk < 0.98f;
            // 沉浸模式：绳子顶上系一盏小孔明灯（不再是一根线伸进空中就断了）
            if (Progress.Immersive && !lantern) lantern = SkyLantern.Make(transform, Vector3.up * 0.25f, 0.075f);
            if (lantern) { lantern.transform.position = transform.position + Vector3.up * 0.25f; lantern.gameObject.SetActive(Progress.Immersive && a > 0.05f); }
            cord.SetPosition(0, lantern && lantern.gameObject.activeSelf ? lantern.RingPointToward(tag.position) : transform.position + Vector3.up * 0.25f);
            cord.SetPosition(1, tag.position);
        }
    }
}
