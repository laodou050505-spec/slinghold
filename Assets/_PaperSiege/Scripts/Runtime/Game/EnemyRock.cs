// 敌城山岩（12-11 PICO 反馈：远处敌城在斜下方、瞄准时自己的城偶尔挡住目标；真实房间杂乱时看不清建筑）：
// 敌城和投石机不再直接放在真实地板上，而是搭在一座手绘山岩的平顶上（顶面高 Top 米）——
//   目标抬高到略低于平视（视线高出自己城尖塔约 0.25 m，不再被挡），岩体和背后的岩脊把城和真实房间的杂物隔开。
// 模型：Tools/blender/ps_props.py rock 模式 → Resources/Rock（M_Rock 原点 = 平台顶面中心，底面在 −0.55 m）；没同步进来时用几块石块拼的占位。
// 有过程：开局从地里升起来（扬尘、隆隆声），回标题时沉回去。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PaperSiege
{
    public class EnemyRock : MonoBehaviour
    {
        /// <summary>平台顶面离地高度（米）= 模型岩体高度</summary>
        public const float Top = 0.55f;
        /// <summary>平台可用范围（相对山岩原点，米）：横 ±HalfX、纵 ±HalfZ</summary>
        public const float HalfX = 1.10f, HalfZ = 0.80f;

        Transform body;
        float shown;   // 0 = 在地下，1 = 升到位
        bool rising;

        static Dictionary<string, Mesh> map;
        static Material mat, matRise, turfMat, turfRise, plantMat, grassMat;
        static void Load()
        {
            map = new();
            foreach (var f in new[] { "Rock/rock", "Rock/world" }) foreach (var m in Resources.LoadAll<Mesh>(f)) map[m.name] = m;
            mat = Resources.Load<Material>("Rock/M_Rock"); matRise = Resources.Load<Material>("Rock/M_Rock_Rise");
            turfMat = Resources.Load<Material>("Rock/M_Turf"); turfRise = Resources.Load<Material>("Rock/M_Turf_Rise");
            plantMat = Resources.Load<Material>("Rock/M_Plant"); grassMat = Resources.Load<Material>("Rock/M_Grass");
        }
        readonly List<(Renderer r, Material normal, Material rise)> riseMats = new();
        MeshCollider turfCol;
        public static bool HasModel { get { if (map == null) Load(); return map.ContainsKey("M_Rock") && mat; } }
        public static Mesh Mesh(string id) { if (map == null) Load(); return map.TryGetValue(id, out var m) ? m : null; }
        public static Material Material { get { if (map == null) Load(); return mat; } }

        /// <summary>pos = 平台顶面中心（世界坐标，y = Top）</summary>
        public static EnemyRock Build(Transform parent, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("EnemyRock");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.layer = Layers.Env;
            var r = go.AddComponent<EnemyRock>();
            r.Make();
            return r;
        }

        void Make()
        {
            body = new GameObject("Body").transform;
            body.SetParent(transform, false);
            if (HasModel)
            {
                var g = new GameObject("M_Rock");
                g.transform.SetParent(body, false);
                g.AddComponent<MeshFilter>().sharedMesh = Mesh("M_Rock");
                var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                riseMats.Add((mr, mat, matRise ? matRise : mat));
                // 平台顶上的草皮：单独一片，用草地着色器画（笔触清楚，和沉浸场景的草地一个样）。
                // 12-12 用户：平台不要太平 → 草皮在城和投石机的范围外起小丘、朝玩家缓缓往下；它同时是碰撞面（碎块会顺着小丘滚）
                var turf = new GameObject("M_Turf") { layer = Layers.Env };
                turf.transform.SetParent(body, false);
                turf.transform.localPosition = Vector3.up * 0.0025f;   // 盖住岩体边缘往上冒的描边
                var tm = Mesh("M_Turf");
                turf.AddComponent<MeshFilter>().sharedMesh = tm;
                var tr = turf.AddComponent<MeshRenderer>(); tr.sharedMaterial = turfMat;
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                riseMats.Add((tr, turfMat, turfRise ? turfRise : turfMat));
                turfCol = turf.AddComponent<MeshCollider>(); turfCol.sharedMesh = tm;
                Physics.SyncTransforms();
                // 山脚散几块小石头
                var bm = Mesh("M_Boulder");
                if (bm)
                {
                    var rng = new System.Random(5);
                    foreach (var (x, z, s) in new[] { (-1.45f, -0.85f, 0.9f), (1.65f, -0.62f, 0.7f), (-1.55f, 0.45f, 0.6f), (1.0f, -1.2f, 0.5f), (-0.45f, -1.28f, 0.55f) })
                    {
                        var b = Deco(bm, mat, new Vector3(x, -Top, z), s, (float)rng.NextDouble() * 360f, "Boulder");
                        riseMats.Add((b, mat, matRise ? matRise : mat));
                    }
                }
                // 小丘上两棵小积木树、一圈草丛（树在城的左后方和左边，不挡玩家看城）
                var rng2 = new System.Random(12);
                foreach (var (id, x, z, sc) in new[] { ("M_TreeB", -1.24f, 0.10f, 0.20f), ("M_TreeA", -0.78f, 1.02f, 0.17f), ("M_TreeB", 0.92f, 1.0f, 0.14f) })
                    if (Mesh(id) && plantMat) Deco(Mesh(id), plantMat, new Vector3(x, TopAt(x, z) - 0.01f, z), sc, (float)rng2.NextDouble() * 360f, "Tree");
                if (Mesh("M_Tuft") && grassMat)
                    for (int i = 0; i < 22; i++)
                    {
                        float a = (float)rng2.NextDouble() * Mathf.PI * 2f;
                        float x = Mathf.Cos(a) * Mathf.Lerp(1.12f, 1.36f, (float)rng2.NextDouble()), z = Mathf.Sin(a) * Mathf.Lerp(0.82f, 1.0f, (float)rng2.NextDouble());
                        if (Mathf.Abs(x) < 1.06f && Mathf.Abs(z) < 0.78f) continue;   // 平地上不长（城 / 投石机的地方）
                        Deco(Mesh("M_Tuft"), grassMat, new Vector3(x, TopAt(x, z), z), Mathf.Lerp(0.26f, 0.38f, (float)rng2.NextDouble()), (float)rng2.NextDouble() * 360f, "Tuft");
                    }
            }
            else
            {
                // 占位：几块石色方块叠成台地（模型同步进来之前用）
                var lib = BlockLibrary.I;
                var stone = lib ? lib.Paint(Paint.Stone) : null;
                Box(new Vector3(0, -Top * 0.5f, 0), new Vector3(HalfX * 2f + 0.15f, Top, HalfZ * 2f + 0.15f), stone);
                Box(new Vector3(0, -Top * 0.5f - 0.05f, 0), new Vector3(HalfX * 2f + 0.35f, Top - 0.1f, HalfZ * 2f + 0.35f), stone);
                Box(new Vector3(0, 0.2f, HalfZ + 0.2f), new Vector3(HalfX * 2f, 0.4f, 0.3f), stone);
            }
            // 碰撞：顶面用草皮网格（有模型时，见上）；岩体侧面一块方盒（顶在草皮下 6 cm）+ 后背岩脊
            var col = gameObject.AddComponent<BoxCollider>();
            if (turfCol) { col.center = new Vector3(0, -Top * 0.5f - 0.03f, 0); col.size = new Vector3(HalfX * 2f + 0.5f, Top - 0.06f, HalfZ * 2f + 0.4f); }
            else { col.center = new Vector3(0, -Top * 0.5f, 0); col.size = new Vector3(HalfX * 2f + 0.1f, Top, HalfZ * 2f + 0.1f); }
            var ridge = new GameObject("RidgeCollider") { layer = Layers.Env };
            ridge.transform.SetParent(transform, false);
            var rc = ridge.AddComponent<BoxCollider>();
            rc.center = new Vector3(0, 0.15f, 1.13f); rc.size = new Vector3(HalfX * 2f, 0.6f, 0.34f);
            foreach (var r in body.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            Contact();
            SetShown(0f);
        }

        // 混合现实：真实地板收不到虚拟阴影，山岩看着像浮着 → 脚下垫一圈柔和的接触阴影（沉浸模式有草地和实时阴影，不用）
        Transform contact; Material contactMat;
        static Texture2D contactTex;
        void Contact()
        {
            if (Progress.Immersive) return;
            contact = ContactShadow(transform, new Vector3(0, -Top + 0.004f, 0), new Vector2(4.6f, 3.8f), out contactMat);
        }

        /// <summary>一块圆角方形的柔和接触阴影（混合现实里垫在山岩 / 石山脚下），scale = 横 × 纵（米）</summary>
        public static Transform ContactShadow(Transform parent, Vector3 localPos, Vector2 scale, out Material m)
        {
            if (!contactTex)
            {
                const int N = 128;
                contactTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "RockContact", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float u = Mathf.Abs((x + 0.5f) / N * 2f - 1f), v = Mathf.Abs((y + 0.5f) / N * 2f - 1f);
                        float r = Mathf.Pow(Mathf.Pow(u, 3f) + Mathf.Pow(v, 3f), 1f / 3f);          // 圆角方形，和岩脚轮廓一致
                        float k = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.66f, 1f, r));
                        px[y * N + x] = new Color32(255, 255, 255, (byte)(k * k * 255));
                    }
                contactTex.SetPixels32(px); contactTex.Apply(true, true);
            }
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(g.GetComponent<Collider>());
            g.name = "Contact";
            var t = g.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos; t.localRotation = Quaternion.Euler(90, 0, 0);
            t.localScale = new Vector3(scale.x, scale.y, 1f);
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetFloat("_Surface", 1); m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 2950;
            MatAlpha.Fix(m);
            m.SetTexture("_BaseMap", contactTex);
            var r2 = g.GetComponent<MeshRenderer>(); r2.sharedMaterial = m; r2.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r2.receiveShadows = false;
            return t;
        }

        /// <summary>岩顶 (x, z)（本地）处草皮的高度</summary>
        float TopAt(float x, float z)
        {
            if (!turfCol) return 0f;
            var o = turfCol.transform.TransformPoint(new Vector3(x, 2f, z));
            return turfCol.Raycast(new Ray(o, Vector3.down), out var hit, 5f) ? body.InverseTransformPoint(hit.point).y : 0f;
        }

        Renderer Deco(Mesh mesh, Material m, Vector3 lp, float scale, float yaw, string name)
        {
            var g = new GameObject(name);
            g.transform.SetParent(body, false);
            g.transform.localPosition = lp; g.transform.localRotation = Quaternion.Euler(0, yaw, 0); g.transform.localScale = Vector3.one * scale;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            if (m != mat) riseMats.Add((r, m, m));
            return r;
        }

        /// <summary>升降途中换上“地板以下不画”的材质（混合现实）</summary>
        void RiseMats(bool on)
        {
            bool clip = on && !Progress.Immersive;
            foreach (var (r, n, ri) in riseMats) if (r) r.sharedMaterial = clip ? ri : n;
        }

        void OnDestroy() { if (contactMat) Destroy(contactMat); }

        void Box(Vector3 c, Vector3 s, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(body, false);
            g.transform.localPosition = c; g.transform.localScale = s;
            if (m) g.GetComponent<Renderer>().sharedMaterial = m;
        }

        void SetShown(float k)
        {
            shown = k;
            body.localPosition = Vector3.down * (Top + 0.02f) * (1f - k);
            body.gameObject.SetActive(k > 0.001f);
            if (contact) { contact.gameObject.SetActive(k > 0.001f); contactMat.SetColor("_BaseColor", new Color(0.10f, 0.08f, 0.09f, 0.62f * k)); }
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = k > 0.999f;
        }

        public bool Up => shown > 0.999f;
        public const float RiseTime = 1.2f;

        /// <summary>升起（有过程：地面震一下、扬尘、岩体从地里顶上来）/ 沉回去。返回还要多久</summary>
        public float Show(bool on, bool animate = true)
        {
            StopAllCoroutines();
            if (!animate) { SetShown(on ? 1f : 0f); return 0f; }
            if (on && shown > 0.999f) return 0f;
            if (!on && shown < 0.001f) return 0f;
            StartCoroutine(on ? RiseRun() : SinkRun());
            return on ? RiseTime : 0.6f;
        }

        IEnumerator RiseRun()
        {
            RiseMats(true);
            var p = transform.position;
            Fx.Dust(new Vector3(p.x, 0.02f, p.z), 0.35f, 14);
            Sfx.Tremble(p);
            float s0 = shown;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / RiseTime)
            {
                float k = Mathf.Lerp(s0, 1f, 1f - Mathf.Pow(1f - t, 3f));
                SetShown(k);
                body.localPosition += new Vector3(Mathf.Sin(t * 70f), 0, Mathf.Cos(t * 63f)) * 0.006f * (1f - t);   // 顶上来时轻轻抖
                yield return null;
            }
            SetShown(1f);
            RiseMats(false);
            Fx.Dust(new Vector3(p.x, 0.02f, p.z), 0.3f, 8);
        }

        IEnumerator SinkRun()
        {
            RiseMats(true);
            float s0 = shown;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime / 0.6f) { SetShown(Mathf.Lerp(s0, 0f, t * t)); yield return null; }
            SetShown(0f);
            RiseMats(false);
        }
    }
}
