// 天空（方案第 7 节）：一关一个时段（清晨 → 上午 → 午后 → 黄昏 → 入夜 → 烟火夜），关内跟着战局变：
//   开场：头顶一片“积木盒盖”木板先透出几道缝（预警）→ 一条条翻起来飞走（发生）→ 露出当前时段的天空（收尾）；
//   最后 30 秒：太阳明显往下沉、天色变暖（当倒计时用）；敌方完整度 < 30% 或帅旗只剩 1 点：敌城上空的云打转；
//   赢：烟花、天色往下一个时段走一小步；输：天变暗、木板一条条合回来。
// 真实房间：天空只在“盒盖”那片区域看得到（穹顶画在最远处，木板 = 天花板的替身先挡住它；木板飞走的地方露出天空）。
// 编辑器里没有透视画面：占位房间的墙 / 地板照旧，头顶的占位天花板由木板代替。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PaperSiege
{
    public class SkyDome : MonoBehaviour
    {
        [System.Serializable]
        public struct Look
        {
            public Color zenith, horizon, sun, cloud, cloudShade, light, ambient;
            public float sunElev, sunAz, sunSize, cover, stars, moon, lightI;
        }

        // 6 个时段（手调；颜色低饱和、不过曝）
        public static readonly Look[] Times =
        {
            new() { zenith = H("8fb1d6"), horizon = H("f2d9b0"), sun = H("fff0cf"), cloud = H("fff7ea"), cloudShade = H("d9c7c4"), light = H("ffe6c4"), ambient = H("c9cdd6"), sunElev = 14, sunAz = -35, sunSize = 0.05f, cover = 0.35f, stars = 0, moon = 0, lightI = 1.05f },   // 清晨
            new() { zenith = H("6f9fd8"), horizon = H("d9e6ee"), sun = H("fffaf0"), cloud = H("ffffff"), cloudShade = H("c7cfdc"), light = H("fff6e8"), ambient = H("cfd6e2"), sunElev = 42, sunAz = -20, sunSize = 0.045f, cover = 0.42f, stars = 0, moon = 0, lightI = 1.25f },  // 上午
            new() { zenith = H("7aa3d1"), horizon = H("f0dcbc"), sun = H("fff1d8"), cloud = H("fff6e6"), cloudShade = H("d6c3b6"), light = H("ffeed6"), ambient = H("d2cfcc"), sunElev = 34, sunAz = 25, sunSize = 0.045f, cover = 0.55f, stars = 0, moon = 0, lightI = 1.2f },    // 午后
            new() { zenith = H("5a6fa8"), horizon = H("f0a874"), sun = H("ffcf8a"), cloud = H("f7c9a8"), cloudShade = H("8f6f86"), light = H("ffc89a"), ambient = H("a8a0b4"), sunElev = 6, sunAz = 30, sunSize = 0.07f, cover = 0.45f, stars = 0.05f, moon = 0, lightI = 0.95f },  // 黄昏
            new() { zenith = H("1f2a4a"), horizon = H("4b4f78"), sun = H("e8ecff"), cloud = H("5a6188"), cloudShade = H("2b3050"), light = H("cdd5ff"), ambient = H("9ca3c4"), sunElev = 38, sunAz = -30, sunSize = 0.04f, cover = 0.3f, stars = 1, moon = 1, lightI = 0.85f },     // 入夜（月亮）。11-26：真实房间里灯照常亮着，原来 0.55 + 偏蓝的光让积木比房间暗一大截、像没打光 → 调亮、少一点蓝
            new() { zenith = H("17203f"), horizon = H("3c3a66"), sun = H("f2eeff"), cloud = H("4b507a"), cloudShade = H("242845"), light = H("d2d5ff"), ambient = H("989ec2"), sunElev = 44, sunAz = 20, sunSize = 0.035f, cover = 0.2f, stars = 1, moon = 1, lightI = 0.8f },        // 烟火夜（同上调亮；烟花炸开时再亮一下，见 Flash）
        };

        static Color H(string h) => Palette.Hex(h);

        public Director d;
        public Light sun;
        Material sky;
        Transform dome;
        readonly List<Transform> boards = new();
        readonly List<Vector3> boardHome = new();
        readonly List<Quaternion> boardRot = new();
        float open;            // 0 = 盒盖合着，1 = 全开（按木板逐条展开）
        float openTarget;
        float tod, todFrom, todTo;   // 当前时段（可以是小数，用于赢了往下走一小步）
        float sink, swirl, fireworksT = -1;
        int level = -1;
        Coroutine fw;

        public static SkyDome Build(Director d, Light sun)
        {
            var s = new GameObject("Sky").AddComponent<SkyDome>();
            s.d = d; s.sun = sun;
            s.BuildDome();
            return s;
        }

        void BuildDome()
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(g.GetComponent<Collider>());
            g.name = "SkyDome";
            g.transform.SetParent(transform, false);
            g.transform.localScale = Vector3.one * 40f;
            sky = new Material(Shader.Find("PaperSiege/Sky"));
            var ct = Resources.Load<Texture2D>("Rock/clouds_mask"); if (ct) sky.SetTexture("_CloudTex", ct);   // 沉浸模式的手绘云
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = sky;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            dome = g.transform;
        }

        /// <summary>按房间摆盒盖：天花板高度 ceilY，盖在玩家和敌城之间那片区域上方（宽 w、长 l）</summary>
        public void BuildLid(Vector3 center, Vector3 fwd, float ceilY, float w, float l)
        {
            foreach (var b in boards) if (b) Destroy(b.gameObject);
            boards.Clear(); boardHome.Clear(); boardRot.Clear();
            var lib = BlockLibrary.I;
            var beam = lib ? lib.Meshes("W_Beam") : null;
            var right = Vector3.Cross(Vector3.up, fwd);
            int n = Mathf.Max(6, Mathf.RoundToInt(l / 0.42f));
            float bw = l / n;
            var paints = new[] { Paint.Cream, Paint.Teal, Paint.Ochre, Paint.Cream, Paint.Sage, Paint.Brick };
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("LidBoard");
                go.transform.SetParent(transform, false);
                var pos = center + fwd * ((i + 0.5f) * bw - l * 0.5f) + Vector3.up * ceilY;
                // W_Beam：3 × 0.4 × 0.8 格（长沿 X）→ 拉成一条跨过天花板的长木板（长 w、宽 bw、厚 4 cm）
                var rot = Quaternion.LookRotation(fwd, Vector3.down);   // 正面朝下（朝玩家）
                go.transform.SetPositionAndRotation(pos, rot);
                if (beam != null && beam.lod1)
                {
                    go.AddComponent<MeshFilter>().sharedMesh = beam.lod1;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = lib.Paint(paints[i % paints.Length]);
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    go.transform.localScale = new Vector3(w / (3 * BlockLibrary.G), 0.04f / (0.4f * BlockLibrary.G), bw * 0.97f / (0.8f * BlockLibrary.G));
                    go.transform.position -= Vector3.up * 0.02f;
                }
                boards.Add(go.transform);
                boardHome.Add(go.transform.position);
                boardRot.Add(go.transform.rotation);
            }
            ApplyLid();
            lidFwd = fwd; lidRight = right; lidCeil = ceilY;
            baseCenter = center; baseHalf = new Vector2(w * 0.5f, l * 0.5f); expanded = 0f;
            if (rim) Destroy(rim);
            rim = LidRim.Build(transform, center, fwd, ceilY, w, l);
            if (Progress.Immersive) rim.SetActive(false);   // 沉浸模式没有天花板，也就没有天窗木框
            if (!shafts) { shafts = gameObject.AddComponent<LightShafts>(); shafts.sky = this; }
            SetMask(baseCenter, baseHalf);
        }

        // ── 天空遮罩（只在这片开口里画天空；头显上四周是真实房间）。结局时开口会扩到整片天花板（ExpandToCeiling）
        Vector3 baseCenter; Vector2 baseHalf;
        float expanded;   // 0 = 只有天窗，1 = 铺满整片天花板
        /// <summary>遮罩变了（编辑器里替身天花板跟着让出洞口）：中心（天花板高度）、横向 / 纵向半宽</summary>
        public event System.Action<Vector3, Vector2> MaskChanged;
        public bool Expanded => expanded > 0.001f;
        public bool RimVisible => rim && rim.activeSelf;

        void SetMask(Vector3 c, Vector2 h)
        {
            lidCenter = c; lidHalf = h;
            var cv = new Vector4(c.x, lidCeil, c.z, 0); var hv = new Vector4(h.x, h.y, 0, 0);
            // 12-11 沉浸模式：没有真实房间，天空整片都画；烟花 / 光柱的遮罩也放开（开口当成 1 km 见方）
            bool imm = Progress.Immersive;
            Shader.SetGlobalFloat("_SkyImmersive", imm ? 1f : 0f);
            // 沉浸模式：天空球放大到半径 110 m（远山在 30～55 m，要在天空球里面）；混合现实时 20 m 足够
            if (dome) dome.localScale = Vector3.one * (imm ? 220f : 40f);
            if (imm) hv = new Vector4(500f, 500f, 0, 0);
            if (sky) { sky.SetVector("_LidCenter", cv); sky.SetVector("_LidRight", lidRight); sky.SetVector("_LidFwd", lidFwd); sky.SetVector("_LidHalf", hv); }
            // 烟花粒子（SkyParticle）、光柱（LightShaft）用同一个遮罩
            Shader.SetGlobalVector("_SkyLidCenter", cv);
            Shader.SetGlobalVector("_SkyLidRight", lidRight);
            Shader.SetGlobalVector("_SkyLidFwd", lidFwd);
            Shader.SetGlobalVector("_SkyLidHalf", hv);
            MaskChanged?.Invoke(new Vector3(c.x, lidCeil, c.z), h);
        }

        /// <summary>
        /// 结局（11-27 用户：最后的烟花要铺满天空、天花板各处都看得到，光柱也是）：天窗开口往四周扩开到整片天花板。
        /// 有过程：原木盒沿先收进天花板，然后开口边缘一路往外推、边上簌簌掉细灰，约 dur 秒铺满。
        /// rectCenter / rectHalf = 整片天花板（在开口的横 / 纵坐标系里，Arena.CeilingSkyRect 算，保证不越过真实墙）。
        /// </summary>
        public void ExpandToCeiling(Vector3 rectCenter, Vector2 rectHalf, float dur = 3.2f) => StartCoroutine(ExpandRun(rectCenter, rectHalf, dur));

        IEnumerator ExpandRun(Vector3 c1, Vector2 h1, float dur)
        {
            var c0 = baseCenter; var h0 = baseHalf;
            // 木框跟着开口边缘一起往外推（11-27 用户：原来木框缩进天花板消失，很奇怪）
            float dustT = 0;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / dur);
                expanded = k;
                var c = Vector3.Lerp(c0, c1, k); var h = Vector2.Lerp(h0, h1, k);
                SetMask(c, h);
                LidRim.Fit(rim, c, lidFwd, lidCeil, h.x * 2f, h.y * 2f);
                // 木框推过去的地方掉一点细灰（像天花板被一圈圈推开）
                if ((dustT -= Time.deltaTime) <= 0f)
                {
                    dustT = 0.12f;
                    float side = Random.value * 4f, a = Random.Range(-1f, 1f);
                    var e = side < 1 ? new Vector2(h.x * a, h.y) : side < 2 ? new Vector2(h.x * a, -h.y) : side < 3 ? new Vector2(h.x, h.y * a) : new Vector2(-h.x, h.y * a);
                    var p = new Vector3(c.x, lidCeil - 0.05f, c.z) + lidRight * e.x + lidFwd * e.y;
                    Fx.Dust(p, 0.12f, 3);
                }
                yield return null;
            }
            expanded = 1f;
            SetMask(c1, h1);
            LidRim.Fit(rim, c1, lidFwd, lidCeil, h1.x * 2f, h1.y * 2f);
        }

        /// <summary>收回到只有天窗（回标题 / 开新局前）：开口连同木框一起往回缩</summary>
        IEnumerator ShrinkRun(float dur)
        {
            var c0 = lidCenter; var h0 = lidHalf;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / dur);
                expanded = 1f - k;
                var c = Vector3.Lerp(c0, baseCenter, k); var h = Vector2.Lerp(h0, baseHalf, k);
                SetMask(c, h);
                LidRim.Fit(rim, c, lidFwd, lidCeil, h.x * 2f, h.y * 2f);
                yield return null;
            }
            expanded = 0f;
            SetMask(baseCenter, baseHalf);
            LidRim.Fit(rim, baseCenter, lidFwd, lidCeil, baseHalf.x * 2f, baseHalf.y * 2f);
        }

        void ResetMaskNow()
        {
            expanded = 0f;
            if (rim) rim.SetActive(!Progress.Immersive);
            SetMask(baseCenter, baseHalf);
            LidRim.Fit(rim, baseCenter, lidFwd, lidCeil, baseHalf.x * 2f, baseHalf.y * 2f);
        }

        GameObject rim;
        LightShafts shafts;

        /// <summary>开口的半宽 / 半长（米）</summary>
        public Vector2 LidHalfSize => lidHalf;
        /// <summary>开口里的一点（天花板高度）：x 沿横向、z 沿纵向，相对开口中心（米）</summary>
        public Vector3 LidPoint(float x, float z) => new Vector3(lidCenter.x, lidCeil, lidCenter.z) + lidRight * x + lidFwd * z;

        /// <summary>把一个天花板上的点挪进开口里（离边至少 margin 米）</summary>
        public Vector3 ClampToLid(Vector3 p, float margin)
        {
            var o = new Vector3(lidCenter.x, lidCeil, lidCenter.z);
            var v = p - o;
            float x = Mathf.Clamp(Vector3.Dot(v, lidRight), -lidHalf.x + margin, lidHalf.x - margin);
            float z = Mathf.Clamp(Vector3.Dot(v, lidFwd), -lidHalf.y + margin, lidHalf.y - margin);
            return o + lidRight * x + lidFwd * z;
        }

        // 烟花炸开时照亮一下积木（炸开比升空晚 0.4 秒）
        static Color flashColor; static float flashAt = -99f;
        public static void Flash(Color c) { flashColor = c; flashAt = Time.time + 0.4f; }

        Vector3 lidCenter, lidFwd = Vector3.forward, lidRight = Vector3.right; float lidCeil = 2.5f; Vector2 lidHalf = Vector2.one;
        float idleFw;

        /// <summary>开口外的天上随机一点（烟花放这里，从头显看过去落在开口里）</summary>
        Vector3 SkyPoint() => SkyPoint(1f);

        /// <summary>
        /// 烟花节的炸点：按方向在整片天空里均匀撒（相对开口前方左右 ±75°、仰角 28°～82°），离眼睛 7～10 米；
        /// 视线必须穿过天花板开口（开口外的炸点头显里看不到），取不到就退回 SkyPoint。
        /// （第一版沿“开口里一点”往外推，炸点大多挤在视野下沿、头顶一大片空着）
        /// </summary>
        Vector3 ShowPoint()
        {
            var head = d && d.head ? d.head.transform.position : Vector3.up * 1.5f;
            for (int k = 0; k < 16; k++)
            {
                var dir = Quaternion.AngleAxis(Random.Range(-75f, 75f), Vector3.up) * Quaternion.AngleAxis(-Random.Range(28f, 74f), lidRight) * lidFwd;
                if (dir.y < 0.1f) continue;
                var hit = head + dir * ((lidCeil - head.y) / dir.y) - lidCenter;
                if (Mathf.Abs(Vector3.Dot(hit, lidRight)) > lidHalf.x * 0.92f || Mathf.Abs(Vector3.Dot(hit, lidFwd)) > lidHalf.y * 0.92f) continue;
                var q = head + dir * Random.Range(10f, 14f);   // 远一点：近处炸开的烟花透视变形（像拉伸），Fx.Firework 会按距离放大
                q.y = Mathf.Max(q.y, lidCeil + 2.5f);
                return q;
            }
            return SkyPoint(1.4f);
        }

        /// <summary>天上一个炸点：先在开口里取一点，再沿视线往外推 4～6 米 × far（烟花节用 far 1.5：更远更高、看着更大）</summary>
        Vector3 SkyPoint(float far)
        {
            var head = d.head ? d.head.transform.position : Vector3.up * 1.5f;
            // 平时只在天窗前半段；结局开口铺满天花板后，整片天花板上哪儿都可能炸开（头顶正上方也有）
            var p = Expanded
                ? lidCenter + lidFwd * Random.Range(-0.85f, 0.85f) * lidHalf.y + lidRight * Random.Range(-0.85f, 0.85f) * lidHalf.x
                : lidCenter + lidFwd * Random.Range(0.1f, 0.7f) * lidHalf.y + lidRight * Random.Range(-0.6f, 0.6f) * lidHalf.x;
            p.y = lidCeil;
            // 沿“眼睛 → 开口里那一点”的视线再往外推 1～2 米：看起来在开口外的天上
            var dir = (p - head).normalized;
            var q = p + dir * Random.Range(4.0f, 6.0f) * far;
            q.y = Mathf.Max(q.y, lidCeil + 2.0f);   // 整朵烟花（半径约 1.5 m）都在天花板以上，火星不会落进房间
            return q;
        }

        public void OnLevel(LevelDef lv)
        {
            todFrom = todTo = tod = Mathf.Clamp(lv.timeOfDay, 0, Times.Length - 1); level = lv.index;
            dawn = 0;
            open = 0;
            sink = 0; swirl = 0;
            openTarget = 0; open = 0; ApplyLid();
            StopAllCoroutines();
            if (Expanded) ResetMaskNow();
            StartCoroutine(OpenLid());
        }

        IEnumerator OpenLid()
        {
            yield return new WaitForSeconds(0.6f);
            // 预警：木板之间透出几道缝（木板稍稍错开、晃一下）
            for (float t = 0; t < 0.9f; t += Time.deltaTime) { crack = Mathf.SmoothStep(0, 1, t / 0.9f); ApplyLid(); yield return null; }
            // 发生：从敌城那头开始，一条条翻起来飞走
            openTarget = 1f;
        }

        /// <summary>标题页：盒盖合上（有过程）、回到房间原来的光</summary>
        public void Close()
        {
            StopAllCoroutines();
            if (Expanded) StartCoroutine(ShrinkRun(1.4f));
            openTarget = 0f; crack = 0f;
            dawn = 0;
            level = -2;   // 下次开局一定重新掀盖
        }

        public void OnEnd(bool win)
        {
            StopAllCoroutines();
            if (win)
            {
                todTo = Mathf.Min(Times.Length - 1, tod + 0.35f);   // 天色往下一个时段走一小步
                fw = StartCoroutine(Fireworks(6f));
            }
            else { openTarget = 0f; crack = 0f; }   // 输：木板一条条合回来
        }

        float crack;

        /// <summary>天亮进度（结局用）：0 = 当前时段，1 = 清晨、太阳升到清晨的高度</summary>
        public float dawn;

        /// <summary>
        /// 结局（第十关打下王城）：先一阵比平时密的烟花（约 7 秒，越放越稀），烟花还没放完天就开始泛白，
        /// 约 9 秒里星星、月亮淡掉，天边转暖，太阳从地平线下面升到清晨的高度。打了一整天，又是新的一天。
        /// </summary>
        /// <summary>结局：fireworksAt 秒后放一阵满天烟花（约 6 秒，越放越稀），dawnAt 秒后天开始亮（9 秒亮到清晨）</summary>
        /// <summary>结局烟花放多久（秒）。11-27 用户：烟花可以持续久一点（原 6.5 秒）</summary>
        public const float EndingFireworks = 14f;

        public void Ending(float fireworksAt = 0f, float dawnAt = 4.5f, float expandAt = -1f, Vector3 rectCenter = default, Vector2 rectHalf = default)
        {
            StopAllCoroutines();
            openTarget = 1f;
            StartCoroutine(EndingRun(fireworksAt, dawnAt, expandAt, rectCenter, rectHalf));
        }

        IEnumerator EndingRun(float fireworksAt, float dawnAt, float expandAt, Vector3 rc, Vector2 rh)
        {
            StartCoroutine(DawnRun(dawnAt, 9f));
            if (expandAt >= 0f && rh.x > 0f) StartCoroutine(ExpandLater(expandAt, rc, rh));
            yield return new WaitForSeconds(fireworksAt);
            yield return FireworkShow();
        }

        // 烟花节的颜色：饱和、亮（叠加在真实房间上要显色）
        static readonly Color[] FestColors =
        {
            new(1f, 0.32f, 0.28f), new(1f, 0.72f, 0.3f), new(0.45f, 1f, 0.45f), new(0.35f, 0.65f, 1f),
            new(0.78f, 0.45f, 1f), new(1f, 0.45f, 0.75f), new(0.9f, 0.95f, 1f), new(0.3f, 0.95f, 0.95f),
        };
        static Color Fest() => FestColors[Random.Range(0, FestColors.Length)];
        static Fx.FwKind AnyKind() { float r = Random.value; return r < 0.32f ? Fx.FwKind.Peony : r < 0.62f ? Fx.FwKind.Chrysanthemum : r < 0.76f ? Fx.FwKind.Ring : r < 0.9f ? Fx.FwKind.Crackle : Fx.FwKind.Willow; }

        /// <summary>
        /// 结局烟花节（11-27 第二轮，用户：截图里看不到烟花，要更壮观、像烟花节），共约 EndingFireworks 秒：
        ///   ① 开场齐射：五支火箭从天窗各处同时蹿上去，一起炸开；
        ///   ② 主秀：每 0.35～0.55 秒一两朵、花型轮换，每隔两秒多来一排同色扇形连发（从左到右一朵接一朵）；
        ///   ③ 高潮：每 0.16 秒一朵、满天都是；
        ///   ④ 收尾：一排金柳同时炸开，金色拖尾慢慢垂下来，再零星两朵碎银。
        /// 同屏最多 Fx.FireworksCap 朵（头显帧率），超了自动跳过。
        /// </summary>
        IEnumerator FireworkShow()
        {
            float T0 = Time.time;
            // ① 开场齐射
            for (int i = 0; i < 5; i++)
            {
                Fx.Firework(ShowPoint(), Fest(), i % 2 == 0 ? Fx.FwKind.Chrysanthemum : Fx.FwKind.Peony, 1.3f, 1.0f, i == 0);
                yield return new WaitForSeconds(0.06f);
            }
            yield return new WaitForSeconds(1.4f);
            // ② 主秀
            float mainEnd = EndingFireworks - 5.5f, nextSalvo = Time.time + 1.6f;
            while (Time.time - T0 < mainEnd)
            {
                if (Time.time >= nextSalvo)
                {
                    nextSalvo = Time.time + Random.Range(2.0f, 2.6f);
                    var c = Fest(); var kind = Random.value < 0.5f ? Fx.FwKind.Peony : Fx.FwKind.Ring;
                    // 扇形连发：在开口横向从一边到另一边排开
                    float side = Random.value < 0.5f ? -1f : 1f;
                    var c0 = ShowPoint();
                    for (int i = 0; i < 5; i++)
                    {
                        var q = c0 + lidRight * side * Mathf.Lerp(-4f, 4f, i / 4f) + Vector3.up * Mathf.Sin(i / 4f * Mathf.PI) * 0.8f;   // 一排拱形
                        Fx.Firework(q, c, kind, 1.05f, 0.6f, i % 2 == 0);
                        yield return new WaitForSeconds(0.12f);
                    }
                }
                Fx.Firework(ShowPoint(), Fest(), AnyKind(), Random.Range(0.95f, 1.3f), Random.Range(0.55f, 0.8f));
                if (Random.value < 0.6f) Fx.Firework(ShowPoint(), Fest(), AnyKind(), Random.Range(0.85f, 1.15f), Random.Range(0.5f, 0.75f));
                yield return new WaitForSeconds(Random.Range(0.35f, 0.55f));
            }
            // ③ 高潮
            float climaxEnd = EndingFireworks - 3.2f;
            while (Time.time - T0 < climaxEnd)
            {
                Fx.Firework(ShowPoint(), Fest(), Random.value < 0.5f ? Fx.FwKind.Peony : Fx.FwKind.Chrysanthemum, Random.Range(1.0f, 1.35f), 0.5f);
                yield return new WaitForSeconds(0.13f);
            }
            // ④ 收尾：一排金柳 + 碎银
            yield return new WaitForSeconds(0.5f);
            for (int i = 0; i < 8; i++) { Fx.Firework(ShowPoint(), Color.white, Fx.FwKind.Willow, 1.4f, 0.8f, i % 2 == 0); yield return new WaitForSeconds(0.07f); }
            yield return new WaitForSeconds(1.6f);
            Fx.Firework(ShowPoint(), new Color(0.9f, 0.95f, 1f), Fx.FwKind.Crackle, 1.2f, 0.7f);
            yield return new WaitForSeconds(0.3f);
            Fx.Firework(ShowPoint(), new Color(1f, 0.8f, 0.5f), Fx.FwKind.Crackle, 1.1f, 0.7f);
        }

        IEnumerator ExpandLater(float at, Vector3 c, Vector2 h) { yield return new WaitForSeconds(at); yield return ExpandRun(c, h, 3.2f); }

        IEnumerator DawnRun(float delay, float dur)
        {
            yield return new WaitForSeconds(delay);
            for (float t = 0; t < dur; t += Time.deltaTime) { dawn = Mathf.SmoothStep(0, 1, t / dur); yield return null; }
            dawn = 1f;
        }

        void ApplyLid()
        {
            int n = boards.Count;
            for (int i = 0; i < n; i++)
            {
                var b = boards[i];
                if (!b) continue;
                // 第 i 条的展开进度（敌城那头先开）
                float k = Mathf.Clamp01(open * (n + 2) - (n - 1 - i));
                k = k * k * (3 - 2 * k);
                var home = boardHome[i];
                var right = boardRot[i] * Vector3.right;
                var fwd = boardRot[i] * Vector3.forward;
                // 缝：每条往前后错开一点、轻轻歪
                float wob = crack * (1 - k) * 0.01f * Mathf.Sin(i * 1.7f + Time.time * 3f);
                // 翻起来：绕木板一侧的长边转 110°，同时往上、往外飞走、缩小
                var pivot = home + fwd * 0.2f;
                var rot = Quaternion.AngleAxis(-110f * k, right) * boardRot[i];
                var pos = pivot + Quaternion.AngleAxis(-110f * k, right) * (home - pivot) + Vector3.up * (k * k * 1.6f) + fwd * (k * k * 0.8f) + Vector3.up * wob;
                b.SetPositionAndRotation(pos, rot);
                b.gameObject.SetActive(k < 0.999f && !Progress.Immersive);   // 沉浸模式没有盒盖
            }
        }

        IEnumerator Fireworks(float dur)
        {
            float t = 0;
            while (t < dur)
            {
                Fx.Firework(SkyPoint(), Color.HSVToRGB(Random.value, 0.45f, 1f));
                float w = Random.Range(0.25f, 0.6f);
                t += w;
                yield return new WaitForSeconds(w);
            }
        }

        void Update()
        {
            if (!d || d.level == null) return;
            // 掀盖 / 时段由 Director.StartLevel 显式调 OnLevel（重开同一关也要重新掀一遍）
            float dt = Time.deltaTime;
            // 盒盖展开 / 合上（4 秒展开、3 秒合上）
            open = Mathf.MoveTowards(open, openTarget, dt / (openTarget > open ? 4f : 3f));
            ApplyLid();
            // 最后 30 秒太阳下沉
            float sinkT = d.phase == Director.Phase.Battle && !d.timerPaused ? Mathf.InverseLerp(30f, 0f, d.timeLeft) : sink;
            sink = Mathf.MoveTowards(sink, sinkT, dt * 0.2f);
            // 敌城快倒：云打转
            float sw = 0;
            if (d.phase == Director.Phase.Battle && d.arena.enemy && (d.arena.enemy.Integrity < 0.3f || (d.arena.enemy.kingHP == 1 && d.arena.enemy.kingMaxHP > 1))) sw = 1;
            swirl = Mathf.MoveTowards(swirl, sw, dt * 0.4f);
            tod = Mathf.MoveTowards(tod, todTo, dt * 0.08f);
            // 烟火夜：整关都有零星烟花（每 2～4 秒一朵）
            if (tod > 4.6f && dawn <= 0f && open > 0.9f && d.phase == Director.Phase.Battle && (idleFw -= dt) <= 0f)
            {
                idleFw = Random.Range(2f, 4f);
                Fx.Firework(SkyPoint(), Color.HSVToRGB(Random.value, 0.4f, 1f));
            }
            // 输了天变暗
            float dim = d.phase == Director.Phase.Lost ? 0.45f : 0f;
            Apply(tod, sink, swirl, dim);
            if (dome && d.head) dome.position = d.head.transform.position;
        }

        static Look Mix(Look A, Look B, float k)
        {
            Color L(Color x, Color y) => Color.Lerp(x, y, k);
            float F(float x, float y) => Mathf.Lerp(x, y, k);
            return new Look
            {
                zenith = L(A.zenith, B.zenith), horizon = L(A.horizon, B.horizon), sun = L(A.sun, B.sun), cloud = L(A.cloud, B.cloud), cloudShade = L(A.cloudShade, B.cloudShade),
                light = L(A.light, B.light), ambient = L(A.ambient, B.ambient),
                sunElev = F(A.sunElev, B.sunElev), sunAz = F(A.sunAz, B.sunAz), sunSize = F(A.sunSize, B.sunSize), cover = F(A.cover, B.cover),
                stars = F(A.stars, B.stars), moon = F(A.moon, B.moon), lightI = F(A.lightI, B.lightI),
            };
        }

        void Apply(float t, float sinkK, float swirlK, float dim)
        {
            int a0 = Mathf.FloorToInt(t), b0 = Mathf.Min(Times.Length - 1, a0 + 1);
            var cur = Mix(Times[a0], Times[b0], t - a0);
            if (dawn > 0f)
            {
                // 天亮：月亮 / 星星先淡（前 40%），天色和光随后转到清晨；太阳在东边从地平线下 8° 升到清晨的高度
                var morning = Times[0];
                float moonOff = Mathf.Clamp01(dawn / 0.4f);
                cur = Mix(cur, morning, dawn);
                cur.moon = Mathf.Lerp(Times[a0].moon, 0f, moonOff); cur.stars = Mathf.Lerp(Times[a0].stars, 0f, moonOff);
                cur.sunAz = morning.sunAz;
                cur.sunElev = Mathf.Lerp(-8f, morning.sunElev, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.3f, 1f, dawn)));
                cur.sun = dawn < 0.4f ? Color.Lerp(Times[a0].sun, morning.sun, dawn / 0.4f) : morning.sun;
            }
            var A = cur; var B = cur;
            float k = 0f;
            Color L(Color x, Color y) => Color.Lerp(x, y, k);
            float F(float x, float y) => Mathf.Lerp(x, y, k);
            var zen = L(A.zenith, B.zenith); var hor = L(A.horizon, B.horizon); var sunC = L(A.sun, B.sun);
            float elev = F(A.sunElev, B.sunElev), az = F(A.sunAz, B.sunAz);
            // 下沉：太阳往地平线压 70%，天色往暖橙走一点
            elev = Mathf.Lerp(elev, Mathf.Min(elev, 4f), sinkK * 0.7f);
            var warm = new Color(1f, 0.72f, 0.5f);
            hor = Color.Lerp(hor, hor * warm * 1.1f, sinkK * 0.5f);
            zen = Color.Lerp(zen, zen * 0.85f, sinkK * 0.4f);
            zen = Color.Lerp(zen, zen * 0.4f, dim); hor = Color.Lerp(hor, hor * 0.5f, dim);
            var fwd = d.arena ? d.arena.forward : Vector3.forward;
            var sunDir = Quaternion.AngleAxis(az, Vector3.up) * Quaternion.AngleAxis(-elev, Vector3.Cross(Vector3.up, fwd)) * fwd;
            sky.SetColor("_Zenith", zen); sky.SetColor("_Horizon", hor); sky.SetColor("_SunColor", sunC);
            sky.SetVector("_SunDir", sunDir);
            // 沉浸场景：远处融进地平线色（16 m 起、105 m 最浓）；混合现实时 a = 0，完全不起作用
            var haze = QualitySettings.activeColorSpace == ColorSpace.Linear ? hor.linear : hor; haze.a = Progress.Immersive ? 0.86f : 0f;
            Shader.SetGlobalVector("_PSHaze", haze); Shader.SetGlobalVector("_PSHazeRange", new Vector4(16f, 1f / 89f, 0, 0));
            sky.SetFloat("_SunSize", F(A.sunSize, B.sunSize));
            sky.SetColor("_CloudColor", L(A.cloud, B.cloud)); sky.SetColor("_CloudShade", L(A.cloudShade, B.cloudShade));
            sky.SetFloat("_CloudCover", F(A.cover, B.cover));
            sky.SetFloat("_Stars", F(A.stars, B.stars)); sky.SetFloat("_Moon", F(A.moon, B.moon));
            sky.SetFloat("_Swirl", swirlK);
            if (d.arena && d.arena.enemy && d.head) sky.SetVector("_SwirlDir", (d.arena.enemy.transform.position + Vector3.up * 1.5f - d.head.transform.position).normalized);
            // 灯光跟着时段（只在天空打开时完全生效：盒盖合着 = 房间原来的光）
            if (sun)
            {
                float lo = Mathf.SmoothStep(0, 1, open);
                sun.color = Color.Lerp(new Color(1f, 0.95f, 0.86f), L(A.light, B.light) * Color.Lerp(Color.white, warm, sinkK * 0.5f), lo);
                sun.intensity = Mathf.Lerp(1.2f, F(A.lightI, B.lightI) * (1 - dim * 0.5f), lo);
                var ld = -sunDir; if (ld.y > -0.35f) ld = new Vector3(ld.x, -0.35f, ld.z).normalized;   // 光别太平（积木阴影太长）
                sun.transform.rotation = Quaternion.Slerp(Quaternion.Euler(48, -30, 0), Quaternion.LookRotation(ld), lo);
                var amb = L(A.ambient, B.ambient) * (1 - dim * 0.4f);
                RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.80f, 0.82f, 0.88f), amb, lo);
                RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.72f, 0.70f, 0.68f), amb * 0.9f, lo);
                // 结局光柱：太阳光方向对齐光柱、偏暖、稍亮（倒塌的王城被这几道光照着）
                if (shafts && shafts.K > 0f)
                {
                    sun.transform.rotation = Quaternion.Slerp(sun.transform.rotation, Quaternion.LookRotation(shafts.Dir), shafts.K);
                    sun.color = Color.Lerp(sun.color, new Color(1f, 0.86f, 0.66f), shafts.K * 0.6f);
                    sun.intensity *= 1f + 0.08f * shafts.K;   // 11-27：原来 +25%，加上光柱整片过曝
                }
                // 烟花闪光：炸开那一下积木被照亮（0.35 秒衰减）
                float ft = Time.time - flashAt;
                if (ft >= 0f && ft < 1.5f)
                {
                    float e = Mathf.Exp(-ft / 0.35f) * lo;
                    sun.intensity += 0.5f * e;
                    sun.color = Color.Lerp(sun.color, Color.Lerp(flashColor, Color.white, 0.5f), 0.35f * e);
                    RenderSettings.ambientSkyColor += flashColor * 0.18f * e;
                }
            }
        }

        public float Open => open;
    }
}
