// 沉浸模式的外景（12-11 用户：可以开混合现实，也可以只开 VR 沉浸 + 天空盒；后补：要好看，画风和积木城一致）：
// 关掉透视后，四周是天空（SkyDome 整片画手绘云）、起伏的草地、台地远山、一丛丛积木树、石块、草丛、一群鸟。
// 所有模型都走积木城那条建模流程（Tools/blender/ps_rock.py：体素磨损 + 烘焙笔触 / 棱线 / AO），用同一个积木着色器；
// 草地用 PaperSiege/Ground（和山岩草皮顶同一组颜色）。
// 布局：脚下 7 米内是平的（真实地板），往外起伏；战场那条线（玩家 → 敌城）两侧不放东西；正前方远处留一段空天，敌城轮廓才清楚。
// 性能：同类东西按方位合并成几块网格（每块一次绘制 + 一次描边），树影画进地面贴图的 A 通道，不靠实时阴影（实时阴影只有 6 米）。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PaperSiege
{
    public class ImmersiveWorld : MonoBehaviour
    {
        const float FieldSize = 64f;    // 地面色块场覆盖的边长（米），和 ps_world_tex.py / PSGround.shader 一致
        static Material worldMat, stoneMat, plantMat, grassMat, groundMat;
        static Texture2D fieldTex;
        readonly List<Mesh> made = new();

        public static ImmersiveWorld Build(Transform parent, Vector3 center, Vector3 forward)
        {
            var go = new GameObject("ImmersiveWorld");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(new Vector3(center.x, 0, center.z), Quaternion.LookRotation(forward, Vector3.up));
            var w = go.AddComponent<ImmersiveWorld>();
            w.Make();
            return w;
        }

        void OnDestroy() { foreach (var m in made) if (m) Destroy(m); }

        // ── 地形高度（米，局部坐标）：7 米内 0；往外缓坡；45 米外慢慢抬成低丘，把地平线盖住
        static float Height(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            if (r < 7f) return 0f;
            float a = Mathf.PerlinNoise(x * 0.045f + 13.1f, z * 0.06f + 7.7f) - 0.42f;
            float b = Mathf.PerlinNoise(x * 0.11f + 3.3f, z * 0.13f + 21.9f) - 0.5f;
            float h = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(7f, 24f, r)) * (a * 4.2f + b * 1.1f);
            float c = Mathf.PerlinNoise(x * 0.022f + 41f, z * 0.022f + 5f);
            return h + Mathf.SmoothStep(0, 1, Mathf.InverseLerp(42f, 88f, r)) * (2.0f + c * 7f);
        }

        struct Item { public Mesh mesh; public Matrix4x4 m; public float ang; }
        readonly List<Vector3> taken = new();   // x、z、半径
        System.Random rng;
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        bool Free(float x, float z, float r)
        {
            foreach (var t in taken) { float dx = t.x - x, dz = t.y - z, rr = t.z + r; if (dx * dx + dz * dz < rr * rr) return false; }
            return true;
        }

        /// <summary>战场那条线：玩家背后 1.5 米到敌城背后 7 米，两侧各留一段</summary>
        static bool Lane(float x, float z, float half) => z > -1.5f && z < 10f && Mathf.Abs(x) < half + Mathf.Max(0, z - 3f) * 0.18f;

        Item Put(Mesh mesh, float x, float z, Vector3 scale, float yaw, float sink, float tilt = 0f)
        {
            var q = Quaternion.Euler(R(-tilt, tilt), yaw, R(-tilt, tilt));
            return new Item { mesh = mesh, m = Matrix4x4.TRS(new Vector3(x, Height(x, z) - sink, z), q, scale), ang = Mathf.Atan2(x, z) };
        }

        void Make()
        {
            rng = new System.Random(11);
            if (!worldMat) worldMat = Resources.Load<Material>("Rock/M_World");
            if (!stoneMat) stoneMat = Resources.Load<Material>("Rock/M_Stone");
            if (!grassMat) grassMat = Resources.Load<Material>("Rock/M_Grass");
            if (!plantMat) plantMat = Resources.Load<Material>("Rock/M_Plant");
            if (!groundMat) { var g0 = Resources.Load<Material>("Rock/M_Ground"); if (g0) groundMat = new Material(g0); }
            if (!worldMat || !stoneMat || !plantMat || !grassMat || !groundMat) { Debug.LogError("[ImmersiveWorld] 缺 Resources/Rock 里的材质，先跑 PSArt.SyncRock()"); return; }
            Mesh M(string id) => EnemyRock.Mesh(id);
            var mesas = new List<Item>(); var stones = new List<Item>(); var trees = new List<Item>(); var grass = new List<Item>();
            var blobs = new List<Vector3>();

            // 敌城山岩和桌子占的地方
            taken.Add(new Vector3(0.2f, 3.05f, 1.9f)); taken.Add(new Vector3(0, 0, 1.5f));

            // ① 远山：近一圈 9 座（40～54 m），远一圈 10 座（66～82 m，融进天色）。正前方 ±13° 留空
            string[] mesa = { "M_MesaA", "M_MesaC", "M_MesaB", "M_MesaA", "M_MesaC" };
            float[] nearAng = { -24f, 21f, 47f, -58f, 88f, -97f, 130f, -138f, 176f };
            for (int i = 0; i < nearAng.Length; i++)
            {
                float a = (nearAng[i] + R(-4f, 4f)) * Mathf.Deg2Rad, dist = R(40f, 54f), s = dist * R(0.30f, 0.40f);
                mesas.Add(Put(M(mesa[i % mesa.Length]), Mathf.Sin(a) * dist, Mathf.Cos(a) * dist, new Vector3(s, s * R(0.85f, 1.1f), s), R(-40f, 40f) + (i % 2) * 180f, s * 0.04f));
            }
            for (int i = 0; i < 10; i++)
            {
                float deg = i * 36f + 18f + R(-7f, 7f), a = deg * Mathf.Deg2Rad, dist = R(66f, 82f), s = dist * R(0.32f, 0.46f);
                mesas.Add(Put(M(mesa[(i + 2) % mesa.Length] + "_LOD1"), Mathf.Sin(a) * dist, Mathf.Cos(a) * dist, new Vector3(s, s * R(0.8f, 1.1f), s), R(0, 360), s * 0.04f));
            }

            // ② 积木树：一丛一丛（每丛 3～6 棵、大小搭配），不均匀撒。前方左右两丛做近景框
            (float ang, float dist, int n)[] groves = { (-46, 10.5f, 4), (40, 12f, 5), (-22, 19f, 5), (24, 24f, 6), (-70, 16f, 5), (72, 15f, 4), (100, 11f, 4), (-108, 12f, 5), (150, 13f, 5), (-155, 15f, 5), (8, 31f, 5), (-9, 28f, 3), (125, 22f, 5), (-128, 24f, 5) };
            string[] kinds = { "M_TreeA", "M_TreeC", "M_TreeB", "M_TreeA", "M_TreeB", "M_TreeC" };
            foreach (var (ang, dist, n) in groves)
                for (int k = 0, tries = 0; k < n && tries < 40; tries++)
                {
                    float a = ang * Mathf.Deg2Rad, spread = 1.2f + dist * 0.07f;
                    float x = Mathf.Sin(a) * dist + R(-spread, spread) * 1.5f, z = Mathf.Cos(a) * dist + R(-spread, spread);
                    float s = (k == 0 ? R(2.5f, 3.0f) : R(1.4f, 2.3f));
                    if (Lane(x, z, 2.8f) || !Free(x, z, 0.30f * s)) continue;
                    taken.Add(new Vector3(x, z, 0.30f * s)); blobs.Add(new Vector3(x, z, 0.42f * s));
                    bool close = x * x + z * z < 12.5f * 12.5f;
                    trees.Add(Put(M(kinds[rng.Next(kinds.Length)] + (close ? "" : "_LOD1")), x, z, new Vector3(s, s * R(0.92f, 1.12f), s), R(0, 360), 0.04f, 2.5f));
                    k++;
                }

            // ③ 石块：大小成组，半埋；靠近敌城山岩右后方拖一串（像山岩的余脉）
            void Rock(float x, float z, float s)
            {
                if (!Free(x, z, 0.3f * s)) return;
                taken.Add(new Vector3(x, z, 0.36f * s)); blobs.Add(new Vector3(x, z, 0.42f * s));
                bool close = x * x + z * z < 9f * 9f;
                stones.Add(Put(M((rng.Next(2) == 0 ? "M_Boulder" : "M_BoulderB") + (close ? "" : "_LOD1")), x, z, Vector3.one * s, R(0, 360), 0.03f * s, 7f));
            }
            foreach (var (x, z, s) in new[] { (2.5f, 4.0f, 1.3f), (3.2f, 4.5f, 0.9f), (3.9f, 5.2f, 1.6f), (4.9f, 5.6f, 0.8f), (-2.5f, 3.9f, 0.9f), (-3.4f, 4.9f, 1.4f), (-3.0f, 2.2f, 0.6f), (3.1f, 1.7f, 0.7f) }) Rock(x, z, s);
            for (int i = 0; i < 26; i++)
            {
                float a = R(0, Mathf.PI * 2f), dist = R(5f, 26f), x = Mathf.Sin(a) * dist, z = Mathf.Cos(a) * dist;
                if (Lane(x, z, 2.4f)) continue;
                float s = R(0.8f, 2.4f); Rock(x, z, s);
                if (i % 2 == 0) Rock(x + R(0.6f, 1.0f) * s * (i % 4 == 0 ? 1 : -1), z + R(-0.4f, 0.4f) * s, s * R(0.35f, 0.55f));
            }

            // ④ 草丛：石头脚下、树脚下、山岩脚下各几丛，其余成片撒；近处密、远处稀
            void Tuft(float x, float z, float s)
            {
                if (x * x + z * z < 1.2f * 1.2f || (Mathf.Abs(x) < 0.75f && z > -0.5f && z < 2.2f)) return;   // 桌子底下、土路上不长
                grass.Add(Put(M(x * x + z * z < 9f ? "M_Tuft" : "M_Tuft_LOD1"), x, z, new Vector3(s * R(0.9f, 1.3f), s, s * R(0.9f, 1.3f)), R(0, 360), 0.005f, 8f));
            }
            for (int i = 0; i < 26; i++)
            {
                float a = i / 26f * Mathf.PI * 2f + R(-.1f, .1f);
                float x = 0.2f + Mathf.Sin(a) * R(1.62f, 1.85f), z = 3.05f + Mathf.Cos(a) * R(1.30f, 1.5f);
                if (Mathf.Cos(a) < -0.8f) continue;                                                           // 正对玩家的土路口
                Tuft(x, z, R(0.22f, 0.42f));
            }
            for (int t = 2, n = taken.Count; t < n; t++)
                for (int j = 0; j < 2; j++)
                {
                    float a = R(0, Mathf.PI * 2f), rr = taken[t].z * R(1.0f, 1.35f);
                    if (taken[t].x * taken[t].x + taken[t].y * taken[t].y < 20f * 20f) Tuft(taken[t].x + Mathf.Sin(a) * rr, taken[t].y + Mathf.Cos(a) * rr, R(0.3f, 0.6f));
                }
            for (int c = 0; c < 34; c++)
            {
                float a = R(0, Mathf.PI * 2f), dist = 1.5f + Mathf.Pow((float)rng.NextDouble(), 1.3f) * 12f;
                float cx = Mathf.Sin(a) * dist, cz = Mathf.Cos(a) * dist;
                for (int j = 0, n = 2 + rng.Next(4); j < n; j++)
                {
                    float x = cx + R(-.45f, .45f), z = cz + R(-.3f, .3f);
                    if (Free(x, z, 0f)) Tuft(x, z, R(0.22f, 0.45f));
                }
            }

            Merge("Mesas", mesas, worldMat, 6, ShadowCastingMode.Off, false);
            Merge("Stones", stones, stoneMat, 6, ShadowCastingMode.On, false);
            Merge("Trees", trees, plantMat, 6, ShadowCastingMode.On, true);
            Merge("Grass", grass, grassMat, 4, ShadowCastingMode.Off, true);
            Ground(blobs);
            BirdFlock.Build(transform);
        }

        /// <summary>同类物件按方位分 sectors 块合并（视野外的整块剔除）。sway = 把高度写进顶点色 A（随风摆的权重）</summary>
        void Merge(string name, List<Item> items, Material mat, int sectors, ShadowCastingMode shadow, bool sway)
        {
            var bins = new List<CombineInstance>[sectors];
            var cache = new Dictionary<Mesh, Mesh>();
            foreach (var it in items)
            {
                if (!it.mesh) { Debug.LogError("[ImmersiveWorld] 缺模型：" + name); continue; }
                var src = it.mesh;
                if (!cache.TryGetValue(src, out var mc))
                {
                    mc = Instantiate(src);
                    var v = src.vertices; var cols = new Color32[v.Length]; float top = Mathf.Max(0.01f, src.bounds.max.y);
                    for (int i = 0; i < v.Length; i++) { float k = sway ? Mathf.Clamp01(v[i].y / top) : 0f; cols[i] = new Color32(255, 255, 255, (byte)(k * k * 255)); }
                    mc.colors32 = cols;
                    // 平滑法线在 UV3：CombineMeshes 不会替它转方向 → 先按源网格记着，合并后再算（见下）
                    cache[src] = mc;
                }
                int b = Mathf.Clamp((int)((it.ang / (Mathf.PI * 2f) + 0.5f) * sectors), 0, sectors - 1);
                (bins[b] ??= new()).Add(new CombineInstance { mesh = mc, transform = it.m });
            }
            for (int b = 0; b < sectors; b++)
            {
                if (bins[b] == null) continue;
                var m = new Mesh { name = name + b, indexFormat = IndexFormat.UInt32 };
                m.CombineMeshes(bins[b].ToArray(), true, true, false);
                // 描边用的平滑法线跟着每一件的朝向转
                var uv3 = new List<Vector3>(); m.GetUVs(3, uv3);
                if (uv3.Count == m.vertexCount)
                {
                    int o = 0;
                    foreach (var ci in bins[b])
                    {
                        var rot = ci.transform.rotation;
                        for (int i = 0, n = ci.mesh.vertexCount; i < n; i++, o++) uv3[o] = rot * uv3[o];
                    }
                    m.SetUVs(3, uv3);
                }
                m.UploadMeshData(true);
                made.Add(m);
                var g = new GameObject(name + b);
                g.transform.SetParent(transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = m;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadow;
            }
            foreach (var mc in cache.Values) Destroy(mc);
        }

        // ── 地面：极坐标网格（近密远疏）+ 树影画进色块场的 A 通道
        void Ground(List<Vector3> blobs)
        {
            const int Seg = 72;
            var radii = new List<float> { 0f, 3.5f, 7f };
            for (float r = 8.5f; r < 100f; r *= 1.12f) radii.Add(r);
            radii.Add(104f);
            var v = new List<Vector3> { Vector3.down * 0.001f }; var tri = new List<int>();
            for (int k = 1; k < radii.Count; k++)
                for (int i = 0; i < Seg; i++)
                {
                    float a = i / (float)Seg * Mathf.PI * 2f, x = Mathf.Sin(a) * radii[k], z = Mathf.Cos(a) * radii[k];
                    v.Add(new Vector3(x, Height(x, z) - 0.001f, z));   // 比真实地板低 1 毫米（桌腿立在 0 上）
                    int j = (i + 1) % Seg, o = 1 + (k - 1) * Seg, q = o - Seg;
                    if (k == 1) tri.AddRange(new[] { 0, o + i, o + j });
                    else tri.AddRange(new[] { q + i, o + i, o + j, q + i, o + j, q + j });
                }
            var m = new Mesh { name = "Ground" };
            m.SetVertices(v); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            made.Add(m);
            var src = groundMat.GetTexture("_Field") as Texture2D;
            if (!fieldTex && src && src.isReadable)
            {
                int N = src.width;
                var px = src.GetPixels32();
                for (int i = 0; i < px.Length; i++) px[i].a = 0;
                foreach (var b in blobs)
                {
                    // 影子往背光那边（局部 +x、+z）拖长一点的椭圆
                    float cx = b.x + b.z * 0.35f, cz = b.y + b.z * 0.1f, rx = b.z * 1.5f, rz = b.z * 0.85f, to = N / FieldSize;
                    for (int y = Mathf.Max(0, (int)((cz - rz + FieldSize / 2) * to)); y <= Mathf.Min(N - 1, (int)((cz + rz + FieldSize / 2) * to)); y++)
                        for (int x = Mathf.Max(0, (int)((cx - rx + FieldSize / 2) * to)); x <= Mathf.Min(N - 1, (int)((cx + rx + FieldSize / 2) * to)); x++)
                        {
                            float u = ((x + 0.5f) / to - FieldSize / 2 - cx) / rx, w = ((y + 0.5f) / to - FieldSize / 2 - cz) / rz;
                            byte k = (byte)(Mathf.Clamp01(1.25f * (1f - (u * u + w * w))) * 255);
                            if (k > px[y * N + x].a) px[y * N + x].a = k;
                        }
                }
                fieldTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "GroundField", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
                fieldTex.SetPixels32(px); fieldTex.Apply(true, true);
                groundMat.SetTexture("_Field", fieldTex);
            }
            var g = new GameObject("Ground");
            g.transform.SetParent(transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var r0 = g.AddComponent<MeshRenderer>(); r0.sharedMaterial = groundMat;
            r0.shadowCastingMode = ShadowCastingMode.Off; r0.receiveShadows = true;
        }
    }

    /// <summary>远处盘旋的一小群鸟（扇几下翅膀、滑翔一阵），给天空一点活气。两片翅膀 + 身子，三角形剪影，深灰褐色</summary>
    public class BirdFlock : MonoBehaviour
    {
        Transform[] birds, lw, rw; float[] phase, rad, hgt;
        // 12-12 被烟花惊动：炸点在 45 m 内 → 炸开那一刻起猛扇翅膀、往上蹿、绕圈加速，两三秒后慢慢平复
        static readonly System.Collections.Generic.List<BirdFlock> flocks = new();
        float startleAt = -99f, orbit, lift;
        public static void Startle(Vector3 at, float delay)
        {
            foreach (var f in flocks)
                if (f && Vector3.Distance(f.transform.position + Vector3.up * 11f, at) < 45f) f.startleAt = Time.time + delay;
        }
        void OnEnable() => flocks.Add(this);
        void OnDisable() => flocks.Remove(this);
        internal static Mesh wing, body; internal static Material mat;

        public static void Build(Transform parent)
        {
            var f = new GameObject("Birds").AddComponent<BirdFlock>();
            f.transform.SetParent(parent, false);
            f.transform.localPosition = new Vector3(-9f, 0, 26f);
            f.Make(7);
        }

        void Make(int n)
        {
            if (!wing)
            {
                wing = new Mesh { name = "BirdWing" };
                wing.vertices = new[] { new Vector3(0, 0, 0.14f), new Vector3(0, 0, -0.12f), new Vector3(0.34f, 0.03f, 0.10f), new Vector3(0.36f, 0.02f, -0.08f), new Vector3(0.78f, 0, -0.14f) };
                wing.triangles = new[] { 0, 2, 1, 1, 2, 3, 2, 4, 3, 0, 1, 2, 1, 3, 2, 2, 3, 4 };
                wing.RecalculateBounds();
                body = new Mesh { name = "BirdBody" };
                body.vertices = new[] { new Vector3(0, 0, 0.34f), new Vector3(0.06f, 0, 0.05f), new Vector3(-0.06f, 0, 0.05f), new Vector3(0, 0.05f, 0.05f), new Vector3(0, -0.05f, 0.05f), new Vector3(0.07f, 0, -0.36f), new Vector3(-0.07f, 0, -0.36f) };
                body.triangles = new[] { 0, 3, 1, 0, 2, 3, 0, 1, 4, 0, 4, 2, 1, 3, 5, 3, 6, 5, 3, 2, 6, 1, 5, 4, 4, 5, 6, 4, 6, 2 };
                body.RecalculateBounds();
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            }
            birds = new Transform[n]; lw = new Transform[n]; rw = new Transform[n]; phase = new float[n]; rad = new float[n]; hgt = new float[n];
            var r = new System.Random(3);
            float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
            for (int i = 0; i < n; i++)
            {
                birds[i] = Part(transform, body); lw[i] = Part(birds[i], wing); rw[i] = Part(birds[i], wing);
                birds[i].localScale = Vector3.one * F(0.8f, 1.15f);
                phase[i] = i * 0.22f + F(-.05f, .05f); rad[i] = 11f + F(-1.8f, 1.8f); hgt[i] = 11f + F(-1.2f, 1.6f);
            }
            Update();
        }

        internal static Transform Part(Transform p, Mesh m)
        {
            var g = new GameObject(m.name); g.transform.SetParent(p, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return g.transform;
        }

        void Update()
        {
            // 剪影颜色跟着天色走：始终比地平线暗一截（夜里用固定灰褐色会比天还亮）
            if (!mat) return;   // 退出运行模式时材质先被销毁
            var hz = Shader.GetGlobalVector("_PSHaze"); mat.SetColor("_BaseColor", new Color(hz.x * 0.16f + 0.006f, hz.y * 0.145f + 0.005f, hz.z * 0.15f + 0.007f).gamma);
            float ts = Time.time - startleAt;
            float st = ts >= 0f ? Mathf.Exp(-ts / 1.4f) * Mathf.Clamp01(ts / 0.15f) : 0f;   // 惊动强度
            orbit += Time.deltaTime * 0.16f * (1f + 2.2f * st);
            lift = Mathf.Lerp(lift, st * 2.2f, 1f - Mathf.Exp(-Time.deltaTime * 2f));
            for (int i = 0; i < birds.Length; i++)
            {
                float t = orbit + phase[i];
                var p = new Vector3(Mathf.Cos(t) * rad[i] * (1.5f + st * 0.25f), hgt[i] + lift * (0.7f + 0.3f * Mathf.Sin(i * 2.1f)) + Mathf.Sin(t * 1.7f + i) * 0.8f, Mathf.Sin(t) * rad[i] * (1f + st * 0.2f));
                var dir = new Vector3(-Mathf.Sin(t) * 1.5f, Mathf.Cos(t * 1.7f + i) * 0.12f, Mathf.Cos(t));
                birds[i].localPosition = p;
                birds[i].localRotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(0, 0, 16f);   // 盘旋时往圈里倾
                float cyc = Mathf.Repeat(Time.time * 0.23f + i * 0.37f, 1f);
                float flap = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0f, 0.08f, cyc)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.42f, 0.55f, cyc)));
                flap = Mathf.Max(flap, Mathf.Clamp01(st * 1.5f));
                float a = 10f + Mathf.Sin(Time.time * 9f + i * 1.3f) * 32f * flap;
                rw[i].localRotation = Quaternion.Euler(0, 0, a);
                lw[i].localRotation = Quaternion.Euler(0, 0, -a); lw[i].localScale = new Vector3(-1, 1, 1);
            }
        }
    }

    /// <summary>
    /// 一群被惊起的鸟（12-12 沉浸模式胜利：敌城一倒，后面林子里的鸟呼啦一下全飞起来）：
    /// 从林边地面附近一只接一只起飞（相差零点几秒），先猛扇翅膀往上爬，再斜着飞远、越飞越高，飞出 70 m 后自己消失。
    /// </summary>
    public class ScatterBirds : MonoBehaviour
    {
        struct B { public Transform t, l, r; public Vector3 v; public float delay, flapRate, seed; }
        B[] bs;
        float age;

        public static void Launch(Vector3 origin, Vector3 away, int n)
        {
            if (!BirdFlock.wing) return;   // 盘旋鸟群还没建（不是沉浸模式）
            var g = new GameObject("ScatterBirds").AddComponent<ScatterBirds>();
            g.transform.position = origin;
            Sfx.Flutter(origin + Vector3.up * 1.5f);   // 12-13：惊起的扑翅声
            away = Vector3.ProjectOnPlane(away, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, away);
            g.bs = new B[n];
            for (int i = 0; i < n; i++)
            {
                var b = new B();
                b.t = BirdFlock.Part(g.transform, BirdFlock.body); b.l = BirdFlock.Part(b.t, BirdFlock.wing); b.r = BirdFlock.Part(b.t, BirdFlock.wing);
                b.t.localPosition = side * Random.Range(-4f, 4f) + away * Random.Range(-1.5f, 1.5f) + Vector3.up * Random.Range(0.6f, 2.2f);
                b.t.localScale = Vector3.one * Random.Range(0.75f, 1.05f);
                b.v = (away * Random.Range(0.6f, 1.2f) + side * Random.Range(-0.5f, 0.5f)).normalized;
                b.delay = i * 0.07f + Random.Range(0f, 0.25f);
                b.flapRate = Random.Range(10f, 13f); b.seed = Random.value * 10f;
                b.t.gameObject.SetActive(false);
                g.bs[i] = b;
            }
        }

        void Update()
        {
            age += Time.deltaTime;
            bool any = false;
            for (int i = 0; i < bs.Length; i++)
            {
                ref var b = ref bs[i];
                if (!b.t) continue;
                float t = age - b.delay;
                if (t < 0f) { any = true; continue; }
                if (!b.t.gameObject.activeSelf) b.t.gameObject.SetActive(true);
                // 起飞 1.2 秒几乎直着往上爬，之后斜着往远处飞、慢慢加速
                float climb = Mathf.Lerp(3.2f, 1.1f, Mathf.InverseLerp(0f, 1.6f, t));
                float speed = Mathf.Lerp(1.5f, 7f, Mathf.InverseLerp(0.3f, 3.5f, t));
                var vel = b.v * speed + Vector3.up * climb + Vector3.up * Mathf.Sin(t * 2f + b.seed) * 0.3f;
                b.t.position += vel * Time.deltaTime;
                b.t.rotation = Quaternion.LookRotation(vel.normalized, Vector3.up) * Quaternion.Euler(0, 0, Mathf.Sin(t * 1.3f + b.seed) * 12f);
                // 起飞时一直猛扇；飞稳了扇几下、滑一阵
                float cyc = Mathf.Repeat(t * 0.6f + b.seed, 1f);
                float flap = t < 2f ? 1f : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0f, 0.08f, cyc)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.5f, 0.62f, cyc)));
                float a = 10f + Mathf.Sin(t * b.flapRate) * 38f * Mathf.Max(0.15f, flap);
                b.r.localRotation = Quaternion.Euler(0, 0, a);
                b.l.localRotation = Quaternion.Euler(0, 0, -a); b.l.localScale = new Vector3(-1, 1, 1);
                if ((b.t.position - transform.position).magnitude > 70f) { Destroy(b.t.gameObject); continue; }
                any = true;
            }
            if (!any) Destroy(gameObject);
        }
    }
}
