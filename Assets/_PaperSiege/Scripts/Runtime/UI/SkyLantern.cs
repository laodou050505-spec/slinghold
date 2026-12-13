// 小孔明灯（12-12 用户：沉浸模式里暂停板 / 结算横木的绳子伸进天空、吊在“天花板”上很怪）。
// 沉浸模式没有天花板，吊着的牌子改成系在孔明灯底下：上宽下窄的八角纸筒 + 竹骨 + 底部竹圈，开口里一点火苗；
// 白天是纸色，入夜发暖光（SkyDome 每帧写 Night），一直轻轻上下浮、微微晃。原点 = 底部竹圈中心，绳子拴在竹圈上。
using UnityEngine;

namespace PaperSiege
{
    public class SkyLantern : MonoBehaviour
    {
        /// <summary>0 = 白天（纸色），1 = 夜里（暖光）。SkyDome 按时段写</summary>
        public static float Night;
        const float H = 0.16f, RTop = 0.068f, RBot = 0.05f;   // 原始尺寸（米），Make 时按 height 缩放
        static Mesh mesh, ringMesh;
        static Material paper, bamboo, flame;
        static int lastTint = -1;
        Transform body, fire;
        float seed, size;

        /// <summary>在 parent 下（本地坐标 localPos 处）放一盏，高 height 米</summary>
        public static SkyLantern Make(Transform parent, Vector3 localPos, float height)
        {
            Init();
            var go = new GameObject("SkyLantern");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<SkyLantern>();
            l.size = height / H;
            l.seed = Random.value * 10f;
            l.body = new GameObject("Body").transform; l.body.SetParent(go.transform, false);
            l.body.localScale = Vector3.one * l.size;
            Part("Paper", l.body, mesh, paper);
            Part("Ring", l.body, ringMesh, bamboo);
            var f = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(f.GetComponent<Collider>());
            f.name = "Flame"; f.transform.SetParent(l.body, false);
            f.transform.localPosition = new Vector3(0, 0.012f, 0); f.transform.localScale = new Vector3(0.016f, 0.024f, 0.016f);
            f.GetComponent<MeshRenderer>().sharedMaterial = flame;
            f.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.fire = f.transform;
            return l;
        }

        /// <summary>竹圈上的一点（ang 弧度，0 = 本地 +X），世界坐标：绳子拴这里</summary>
        public Vector3 RingPoint(float ang) => body.TransformPoint(new Vector3(Mathf.Cos(ang) * RBot * 0.95f, 0, Mathf.Sin(ang) * RBot * 0.95f));
        /// <summary>离 p 最近的竹圈点</summary>
        public Vector3 RingPointToward(Vector3 p)
        {
            var lp = body.InverseTransformPoint(p); lp.y = 0;
            float a = lp.sqrMagnitude > 1e-8f ? Mathf.Atan2(lp.z, lp.x) : 0f;
            return RingPoint(a);
        }

        static void Part(string n, Transform parent, Mesh m, Material mat)
        {
            var g = new GameObject(n); g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void LateUpdate()
        {
            float t = Time.unscaledTime + seed;
            body.localPosition = Vector3.up * (Mathf.Sin(t * 0.9f) * 0.006f * size);
            body.localRotation = Quaternion.Euler(Mathf.Sin(t * 0.7f) * 2.5f, t * 6f, Mathf.Sin(t * 0.53f + 1f) * 2.5f);
            fire.localScale = new Vector3(0.016f, 0.024f * (0.85f + 0.15f * Mathf.Sin(t * 13f) * Mathf.Sin(t * 7.3f)), 0.016f);
            if (lastTint != Time.frameCount) { lastTint = Time.frameCount; Tint(); }
        }

        static void Tint()
        {
            // 白天：纸色、跟环境一样亮；夜里：纸被火照亮，暖橙、比周围亮一截
            if (!paper || !flame) return;   // 退出运行模式时材质先被销毁
            var day = new Color(0.93f, 0.88f, 0.78f); var night = new Color(1f, 0.74f, 0.42f);
            paper.SetColor("_BaseColor", Color.Lerp(day, night, Night));
            flame.SetColor("_BaseColor", Color.Lerp(new Color(1f, 0.8f, 0.45f), new Color(1f, 0.95f, 0.75f), Night));
        }

        static void Init()
        {
            if (mesh) return;
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            // 纸：竖向渐变（底下离火近更亮）+ 八根竹骨 + 顶上一道纸褶，手绘的深色线
            var tex = new Texture2D(128, 128, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "LanternPaper" };
            var px = new Color32[128 * 128];
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float v = y / 127f, u = x / 127f;
                    float g = Mathf.Lerp(1f, 0.6f, Mathf.Pow(v, 0.8f));                          // 底亮顶暗（12-12：拉开到 40%，小灯夜里不再是一块平的橙色）
                    float n = Mathf.PerlinNoise(u * 18f, v * 9f) * 0.08f;                        // 纸纹
                    float rib = Mathf.Repeat(u * 8f, 1f); rib = Mathf.Min(rib, 1f - rib);        // 竹骨：每 1/8 一根
                    float line = Mathf.SmoothStep(0.05f, 0.018f, rib) * 0.5f;
                    float band = Mathf.SmoothStep(0.03f, 0f, Mathf.Abs(v - 0.86f)) * 0.3f + Mathf.SmoothStep(0.04f, 0f, Mathf.Abs(v - 0.02f)) * 0.35f;
                    float c = Mathf.Clamp01(g - n - line - band);
                    px[y * 128 + x] = new Color(c, c * 0.97f, c * 0.92f, 1);
                }
            tex.SetPixels32(px); tex.Apply(true, true);
            paper = new Material(unlit) { name = "LanternPaper" }; paper.SetTexture("_BaseMap", tex); paper.SetFloat("_Cull", 0);
            bamboo = new Material(unlit) { name = "LanternBamboo" }; bamboo.SetColor("_BaseColor", new Color(0.5f, 0.36f, 0.22f)); bamboo.SetFloat("_Cull", 0);
            flame = new Material(unlit) { name = "LanternFlame" };

            // 纸筒：八角，下口 RBot、上口 RTop，顶封口（微微隆起）；下口开着
            mesh = new Mesh { name = "SkyLantern" };
            const int S = 8;
            var vs = new System.Collections.Generic.List<Vector3>(); var uvs = new System.Collections.Generic.List<Vector2>(); var tr = new System.Collections.Generic.List<int>();
            for (int i = 0; i <= S; i++)
            {
                float a = i / (float)S * Mathf.PI * 2f;
                float bulge = 1.04f;
                vs.Add(new Vector3(Mathf.Cos(a) * RBot, 0, Mathf.Sin(a) * RBot)); uvs.Add(new Vector2(i / (float)S, 0));
                vs.Add(new Vector3(Mathf.Cos(a) * RTop * bulge * 0.97f, H * 0.55f, Mathf.Sin(a) * RTop * bulge * 0.97f)); uvs.Add(new Vector2(i / (float)S, 0.55f));
                vs.Add(new Vector3(Mathf.Cos(a) * RTop, H, Mathf.Sin(a) * RTop)); uvs.Add(new Vector2(i / (float)S, 1f));
            }
            for (int i = 0; i < S; i++)
                for (int k = 0; k < 2; k++)
                {
                    int a0 = i * 3 + k, b0 = (i + 1) * 3 + k;
                    tr.AddRange(new[] { a0, a0 + 1, b0 + 1, a0, b0 + 1, b0 });
                }
            int top = vs.Count; vs.Add(new Vector3(0, H * 1.06f, 0)); uvs.Add(new Vector2(0.5f, 0.95f));
            for (int i = 0; i < S; i++) tr.AddRange(new[] { top, (i + 1) * 3 + 2, i * 3 + 2 });
            mesh.SetVertices(vs); mesh.SetUVs(0, uvs); mesh.SetTriangles(tr, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();

            // 底部竹圈：一圈扁环
            ringMesh = new Mesh { name = "SkyLanternRing" };
            var rv = new System.Collections.Generic.List<Vector3>(); var rt = new System.Collections.Generic.List<int>();
            const int R = 16; float r0 = RBot * 0.93f, r1 = RBot * 1.06f, h0 = -0.003f, h1 = 0.004f;
            for (int i = 0; i <= R; i++)
            {
                float a = i / (float)R * Mathf.PI * 2f; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                rv.Add(d * r0 + Vector3.up * h0); rv.Add(d * r1 + Vector3.up * h0); rv.Add(d * r1 + Vector3.up * h1); rv.Add(d * r0 + Vector3.up * h1);
            }
            for (int i = 0; i < R; i++)
                for (int k = 0; k < 4; k++)
                {
                    int a0 = i * 4 + k, a1 = i * 4 + (k + 1) % 4, b0 = a0 + 4, b1 = a1 + 4;
                    rt.AddRange(new[] { a0, b0, b1, a0, b1, a1 });
                }
            ringMesh.SetVertices(rv); ringMesh.SetTriangles(rt, 0); ringMesh.RecalculateNormals();
        }
    }
}
