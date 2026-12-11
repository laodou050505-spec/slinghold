// 敌人的投石机：每 4～6 秒一发。开火前蓄力约 1.2 秒（投臂往后拉、发亮、画出淡淡的弹道预告），只瞄玩家的城，不瞄人。
// 目标：玩家城里的块，40% 打托着帅旗的那一列，其余挑高处的块；加一点随机误差（随关卡变小）。
using System.Linq;
using UnityEngine;

namespace PaperSiege
{
    public class EnemyCatapult : MonoBehaviour
    {
        public Castle target;
        public LevelDef level;
        public AmmoStore playerAmmo;
        public bool active;
        public float unit = 0.09f;
        public System.Func<float> flightScale;   // 玩家没弹时变慢等
        float timer, windT = -1f;
        int shotIndex;
        Vector3 aimVel;
        Ammo nextAmmo;
        Transform frame, arm, cup;
        public Vector3 CupPosition => ReleasePoint();
        Vector3 releasePt;   // 这一发的出手点（蓄力开始时算好；速度、预告弧线、真正发射都用它）

        /// <summary>出手点 = 投臂甩到“投出”姿势时勺子的位置。
        /// 以前按蓄力时勺子的位置（贴近地面）算速度、却在投臂甩起来以后从高处发射 → 起点高了一大截，敌弹全部飞过城落到玩家身后。</summary>
        Vector3 ReleasePoint()
        {
            var r = arm.localRotation;
            arm.localRotation = Quaternion.Euler(armThrow, 0, 0);
            var p = cup.position;
            arm.localRotation = r;
            return p;
        }
        ArcDots telegraph;
        Material glowMat;
        float armRest = 0f, armBack = 10f, armThrow = -135f;   // 绕本地 X 转；投臂静止时朝 +Z（背对玩家），负角 = 往上、往玩家方向甩
        GameTuning T => GameTuning.I;

        public static EnemyCatapult Build(Transform spot, float unit)
        {
            var go = new GameObject("EnemyCatapult");
            go.transform.SetPositionAndRotation(spot.position, spot.rotation);
            var c = go.AddComponent<EnemyCatapult>();
            c.unit = unit;
            c.BuildLook();
            var tg = new GameObject("Telegraph");
            c.telegraph = tg.AddComponent<ArcDots>();
            c.telegraph.color = new Color(1f, 0.55f, 0.3f, 0.45f);
            c.telegraph.beadSize = 0.012f;
            return c;
        }

        void BuildLook()
        {
            var lib = BlockLibrary.I;
            float s = unit / BlockLibrary.G;
            var fm = lib ? lib.Meshes("C_Frame") : null;
            if (fm != null && fm.lod0 && lib.propMaterial)
            {
                frame = Mesh("Frame", fm.lod0, transform, Vector3.zero, s);
                var am = lib.Meshes("C_Arm");
                var axle = new GameObject("Axle").transform;
                axle.SetParent(transform, false);
                axle.localPosition = PropAnchors.CatapultAxle * unit;   // 锚点单位是“格”：× 每格米数
                arm = axle;
                if (am != null) Mesh("Arm", am.lod0, axle, Vector3.zero, s);
                var wm = lib.Meshes("C_Wheel");
                if (wm != null) foreach (var w in PropAnchors.CatapultWheels) Mesh("Wheel", wm.lod0, transform, w * unit, s);
                cup = new GameObject("Cup").transform;
                cup.SetParent(axle, false);
                cup.localPosition = PropAnchors.CatapultCup * unit;
            }
            else
            {
                // 占位：木框 + 投臂 + 勺
                var wood = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.55f, 0.38f, 0.24f) };
                frame = Box("Frame", transform, new Vector3(0, 0.25f, 0) * unit, new Vector3(2f, 0.4f, 3f) * unit, wood);
                Box("UprightL", transform, new Vector3(-0.8f, 1.1f, 0) * unit, new Vector3(0.25f, 1.6f, 0.4f) * unit, wood);
                Box("UprightR", transform, new Vector3(0.8f, 1.1f, 0) * unit, new Vector3(0.25f, 1.6f, 0.4f) * unit, wood);
                var axle = new GameObject("Axle").transform;
                axle.SetParent(transform, false);
                axle.localPosition = new Vector3(0, 1.7f, 0) * unit;
                arm = axle;
                Box("Arm", axle, PropAnchors.CatapultCup * 0.5f * unit, new Vector3(0.2f, 0.2f, 1.5f) * unit, wood);
                cup = Box("Cup", axle, PropAnchors.CatapultCup * unit, new Vector3(0.6f, 0.3f, 0.6f) * unit, wood);
                glowMat = cup.GetComponent<Renderer>().material;
            }
            arm.localRotation = Quaternion.Euler(armRest, 0, 0);
        }

        static Transform Mesh(string name, Mesh m, Transform parent, Vector3 pos, float s)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = Vector3.one * s;
            g.AddComponent<MeshFilter>().sharedMesh = m;
            g.AddComponent<MeshRenderer>().sharedMaterial = BlockLibrary.I.propMaterial;
            return g.transform;
        }

        static Transform Box(string name, Transform parent, Vector3 pos, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(g.GetComponent<Collider>());
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g.transform;
        }

        /// <summary>只设目标、不自动开火（教学关开头）</summary>
        public void Aim(LevelDef lv, Castle tgt) { level = lv; target = tgt; active = false; windT = -1f; }

        public void Begin(LevelDef lv, Castle tgt, AmmoStore ammo)
        {
            level = lv; target = tgt; playerAmmo = ammo; active = true; shotIndex = 0; hold = false;
            timer = Random.Range(lv.fireEvery.x, lv.fireEvery.y) + 2f;   // 开局多给 2 秒
            windT = -1f;
        }

        /// <summary>12-11：开局玩家还没看到敌城前不开火（计时不走）</summary>
        public bool hold;

        public void Stop() { active = false; windT = -1f; telegraph.Hide(); arm.localRotation = Quaternion.Euler(armRest, 0, 0); }

        // ── 被冰丸打中：冻住 8 秒（停火、蓄力中断，整台结霜），化开后过一会儿再开火
        float frozenFor; MaterialPropertyBlock frostMpb; Renderer[] rends;
        void OnEnable() { Projectile.Impacted += OnShot; }
        void OnDisable() { Projectile.Impacted -= OnShot; }
        void OnShot(Ammo a, Vector3 p, Block hit, Side from)
        {
            if (a != Ammo.Ice || from != Side.Player) return;
            rends ??= GetComponentsInChildren<Renderer>();
            var b = new Bounds(transform.position, Vector3.zero); foreach (var r in rends) if (r) b.Encapsulate(r.bounds);
            if (Vector3.Distance(b.ClosestPoint(p), p) > b.extents.magnitude * 0.5f) return;
            Freeze(8f);
        }
        public bool Frozen => frozenFor > 0f;
        /// <summary>正在蓄力（预警弧线亮着）</summary>
        public bool Winding => windT >= 0f;
        public void Freeze(float seconds)
        {
            frozenFor = Mathf.Max(frozenFor, seconds);
            windT = -1f; telegraph.Hide(); arm.localRotation = Quaternion.Euler(armRest, 0, 0);
            Fx.IceBurst(transform.position + Vector3.up * 0.15f, 0.25f);
            Sfx.Hit(Ammo.Ice, Mat.Stone, transform.position);
        }
        void Frost(float k)
        {
            rends ??= GetComponentsInChildren<Renderer>();
            frostMpb ??= new MaterialPropertyBlock();
            foreach (var r in rends) { if (!r) continue; r.GetPropertyBlock(frostMpb); frostMpb.SetFloat("_Frost", k); r.SetPropertyBlock(frostMpb); }
        }

        void Update()
        {
            if (frozenFor > 0f)
            {
                frozenFor -= Time.deltaTime;
                Frost(Mathf.Clamp01(frozenFor / 1.5f));   // 最后 1.5 秒慢慢化开
                if (frozenFor <= 0f) { Frost(0f); timer = Mathf.Max(timer, 1.5f); }
                return;
            }
            if (Projectile.DebugImpacts && Time.frameCount % 60 == 0) Debug.Log($"[投石机] active={active} target={(target ? target.name : "null")} timer={timer:0.0} windT={windT:0.00} ts={Time.timeScale}");
            if (!target) return;
            if (!active && windT < 0f) return;   // 停火时只处理教学指定的那一发
            if (windT < 0f)
            {
                if (!hold) timer -= Time.deltaTime;
                if (timer <= 0f) StartWindup();
                arm.localRotation = Quaternion.Slerp(arm.localRotation, Quaternion.Euler(armRest, 0, 0), Time.deltaTime * 3f);
                return;
            }
            windT += Time.deltaTime;
            float k = Mathf.Clamp01(windT / T.windup);
            // 蓄力：投臂往后压、勺发亮、预告弧线淡入
            arm.localRotation = Quaternion.Euler(Mathf.Lerp(armRest, armBack, Mathf.SmoothStep(0, 1, k)), 0, 0);
            if (glowMat) glowMat.color = Color.Lerp(new Color(0.55f, 0.38f, 0.24f), new Color(1f, 0.6f, 0.25f), k);
            telegraph.alpha = k;
            telegraph.Show(releasePt, aimVel, T.enemyBallRadius);
            if (k >= 1f) Fire();
        }

        /// <summary>教学用：指定打哪、飞多久、什么弹（照样先蓄力 + 预告弧线）</summary>
        /// <summary>下一发只许砸这一块（教学演示用，发出后清空）</summary>
        public Block onlyHit;

        public void FireAt(Vector3 aim, float flight, Ammo a)
        {
            if (windT >= 0f) { onlyHit = null; return; }   // 正在蓄力：拒收这次指令，演示目标也别留给下一发
            windT = 0f;
            nextAmmo = a;
            releasePt = ReleasePoint();
            aimVel = Ballistics.VelocityFor(releasePt, aim, Mathf.Min(flight, MaxFlight(releasePt, aim)));
            Sfx.Windup(transform.position);
        }

        /// <summary>弧顶不超过 enemyApexMax 时最长能飞多久（飞得越久弧越高）</summary>
        float MaxFlight(Vector3 a, Vector3 b)
        {
            float g = -Ballistics.G.y;
            float h = Mathf.Max(0.2f, T.enemyApexMax - Mathf.Max(a.y, b.y));
            // 两端高度差不大时近似：弧顶比端点高 g·t²/8
            return Mathf.Sqrt(8f * h / g);
        }

        void StartWindup()
        {
            windT = 0f;
            nextAmmo = level.enemyAmmo[shotIndex % level.enemyAmmo.Length];
            var aim = PickTarget();
            releasePt = ReleasePoint();
            float flight = Mathf.Min(Random.Range(T.enemyFlight.x, T.enemyFlight.y), MaxFlight(releasePt, aim));
            aimVel = Ballistics.VelocityFor(releasePt, aim, flight);
            if (Projectile.DebugImpacts)
            {
                var land = Ballistics.Predict(releasePt, aimVel, T.enemyBallRadius, null, 4f);
                var cb = CastleBounds(target);
                Debug.Log($"[瞄准] 目标 {aim.ToString("F3")} 预测落点 {land.ToString("F3")} 城盒 中心 {cb.center.ToString("F3")} 尺寸 {cb.size.ToString("F3")} 飞行 {flight:0.00}s 出手 {releasePt.ToString("F2")}");
            }
            Sfx.Windup(transform.position);
        }

        Vector3 PickTarget()
        {
            var alive = target.Alive.Where(b => !b.isKing).ToList();
            if (alive.Count == 0) return target.king ? target.king.WorldBounds.center : target.transform.position;
            Block pick;
            var kp = target.king ? target.king.transform.position : target.transform.position;
            var underKing = alive.Where(b => { var c = b.WorldBounds.center; return new Vector2(c.x - kp.x, c.z - kp.z).magnitude < 0.8f * target.unit && c.y < kp.y; }).ToList();
            if (underKing.Count > 0 && Random.value < level.kingFocus) pick = underKing[Random.Range(0, underKing.Count)];
            else
            {
                var top = alive.OrderByDescending(b => b.WorldBounds.max.y).Take(Mathf.Max(3, alive.Count / 2)).ToList();
                pick = top[Random.Range(0, top.Count)];
            }
            // 误差：我方城很小（一格 5 cm），误差按格算但封顶 0.6 格；落点夹在城的包围盒里 —— 敌弹基本都会打到城上（难度靠频率和玩家挡 / 接）
            var e = Random.insideUnitSphere * Mathf.Min(0.6f, level.aimError * 0.5f) * target.unit;
            var p = pick.WorldBounds.center + e;
            var cb = CastleBounds(target);
            return cb.ClosestPoint(p);
        }

        static Bounds CastleBounds(Castle c)
        {
            Bounds b = default; bool any = false;
            foreach (var x in c.Alive) { if (x.isKing) continue; if (!any) { b = x.WorldBounds; any = true; } else b.Encapsulate(x.WorldBounds); }
            if (!any) b = new Bounds(c.transform.position, Vector3.one * c.unit);
            b.Expand(-c.unit * 0.3f);   // 往里收一点，不打边缘
            return b;
        }

        void Fire()
        {
            windT = -1f;
            shotIndex++;
            telegraph.Hide();
            if (glowMat) glowMat.color = new Color(0.55f, 0.38f, 0.24f);
            arm.localRotation = Quaternion.Euler(armThrow, 0, 0);
            var shot = Projectile.Spawn(nextAmmo, Side.Enemy, releasePt, aimVel);
            if (onlyHit) { shot.OnlyHit(onlyHit); onlyHit = null; }
            Sfx.Throw(releasePt);
            if (level != null) timer = Random.Range(level.fireEvery.x, level.fireEvery.y) * (flightScale != null ? flightScale() : 1f);   // 玩家没弹时间隔拉长
        }
    }

    /// <summary>道具模型上的关键点（格，Unity 坐标），道具组回报后填入</summary>
    public static class PropAnchors
    {
        // 投石机：正面（朝玩家）是本地 -Z；投臂静止时向后（+Z）下倾，绕本地 X 转负角往上、往前甩
        public static Vector3 CatapultAxle = new(0, 1.55f, 0);
        public static Vector3 CatapultCup = new(0, -0.566f, 1.36f);
        public static Vector3[] CatapultWheels = { new(-0.84f, 0.35f, -1f), new(0.84f, 0.35f, -1f), new(-0.84f, 0.35f, 1f), new(0.84f, 0.35f, 1f) };
        // 弹弓：皮筋起点（叉尖绕绳中心）
        public static Vector3 ForkTipL = new(-0.814f, 1.988f, 0), ForkTipR = new(0.79f, 1.968f, -0.02f);
        // 帅旗：布旗挂点、灯笼挂钩（米，按 1 格 = 0.05 m 的模型尺寸）
        public static Vector3 FlagAttach = new(0, 0.12125f, 0), LanternHook = new(0.0233f, 0.0968f, 0);   // 挂臂铁钩（FBX 导入后 X 反向：Blender 里 -0.46 格 → Unity +X；11-26 用户截图：原来写成 -X，灯笼悬在旗面下）
        // 皮兜两个穿孔（米）
        public static Vector3 PouchHoleL = new(-0.015f, 0, -0.0045f), PouchHoleR = new(0.015f, 0, -0.0045f);
    }
}
