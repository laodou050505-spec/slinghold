// 特效（代码生成的粒子）：火、蒸汽、碎片、灰、爆炸、冰雾、尘、接住的闪光。
// 火 / 灭火已换手绘贴图（11-26），其余仍是软圆点。所有尺寸按积木格（unit）缩放，敌城放大时特效跟着大。
using System.Collections.Generic;
using UnityEngine;

namespace PaperSiege
{
    public static class Fx
    {
        public static readonly Color IceColor = new(0.78f, 0.9f, 1f);
        public static readonly Color StoneColor = new(0.62f, 0.63f, 0.64f);
        static Material softMat, meshMat;
        static Texture2D soft;
        static Mesh shardMesh;
        static readonly Dictionary<Block, ParticleSystem> fires = new();

        static Material skyMat;
        /// <summary>天上的粒子（烟花）：混合现实只在天花板开口里看得到（PaperSiege/SkyParticle），白热核心 + 彩色光晕、叠加发光</summary>
        static Material SkyMat
        {
            get
            {
                if (skyMat) return skyMat;
                var sh = Shader.Find("PaperSiege/SkyParticle");
                if (!sh) return Soft;
                skyMat = new Material(sh) { name = "FwStar" };
                skyMat.SetTexture("_BaseMap", StarTex);   // 12-12：白热核心 + 彩色光晕
                return skyMat;
            }
        }

        static Material Soft
        {
            get
            {
                if (softMat) return softMat;
                soft = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                        float a = Mathf.Clamp01(1f - d); a = a * a * (3 - 2 * a);
                        soft.SetPixel(x, y, new Color(1, 1, 1, a));
                    }
                soft.Apply();
                var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                softMat = new Material(sh);
                softMat.SetTexture("_BaseMap", soft);
                softMat.SetFloat("_Surface", 1);   // 透明
                softMat.SetFloat("_Blend", 0);
                softMat.SetOverrideTag("RenderType", "Transparent");
                softMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                softMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                softMat.SetInt("_ZWrite", 0);
                softMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                softMat.renderQueue = 3000;
                MatAlpha.Fix(softMat);   // 12-01 真机：不设的话火苗四周露出真实房间
                return softMat;
            }
        }

        static Material MeshMat
        {
            get
            {
                if (meshMat) return meshMat;
                meshMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Simple Lit"));
                return meshMat;
            }
        }

        static ParticleSystem Make(string name, Vector3 pos, bool mesh = false)
        {
            var go = new GameObject("Fx_" + name);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (mesh)
            {
                if (!shardMesh) { var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube); shardMesh = tmp.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(tmp); }
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = shardMesh;
                r.sharedMaterial = MeshMat;
            }
            else r.sharedMaterial = Soft;
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0;
            return ps;
        }

        static void Burst(ParticleSystem ps, int n, float life)
        {
            var em = ps.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0, (short)n) });
            ps.Play();
            Object.Destroy(ps.gameObject, life + 0.5f);
        }

        // ── 火：附着在块上，跟着块走。三层：手绘火苗序列帧（底部钉在块顶，跳动）+ 往上蹦的火星 + 偶尔一小团卡通棕烟。
        //    贴图 Resources/Fx/fx_flame.png（4×2 帧）、fx_puff.png（2×2 种烟团），由 Tools/cover/fx_textures.py 生成。
        static Material flameMat, puffMat;
        static Material SheetMat(string res, ref Material cache)
        {
            if (cache) return cache;
            var tex = Resources.Load<Texture2D>(res);
            cache = MatAlpha.Fix(new Material(Soft));
            if (tex) { tex.wrapMode = TextureWrapMode.Clamp; cache.SetTexture("_BaseMap", tex); }
            return cache;
        }
        static Material FlameMat => SheetMat("Fx/fx_flame", ref flameMat);
        static Material PuffMat => SheetMat("Fx/fx_puff", ref puffMat);

        /// <summary>开机预热用：积木着火的三层（火苗序列帧 / 火星 / 烟团）在 root 下各画一次</summary>
        public static void PrewarmFire(Transform root)
        {
            var fl = Child(root, "Flames", FlameMat, -20); Sheet(fl, 4, 2, true);
            var sp = Child(root, "Sparks", Soft, -10);
            var sm = Child(root, "Smoke", PuffMat, 20); Sheet(sm, 2, 2, false);
            foreach (var ps in new[] { fl, sp, sm })
            {
                var m = ps.main; m.startSize = 0.001f; m.startSpeed = 0f; m.startLifetime = 0.5f;
                var em = ps.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0, 2) });
                ps.Play();
            }
        }

        static ParticleSystem Child(Transform parent, string name, Material mat, int fudge)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.sortingFudge = fudge;
            var m = ps.main; m.playOnAwake = false; m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0;
            var sh = ps.shape; sh.rotation = new Vector3(-90, 0, 0);   // 发射方向朝上
            return ps;
        }

        static void Sheet(ParticleSystem ps, int x, int y, bool animate)
        {
            var ts = ps.textureSheetAnimation; ts.enabled = true;
            ts.numTilesX = x; ts.numTilesY = y;
            if (animate)
            {
                ts.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0, 1, 1));
                ts.cycleCount = 2;
                ts.startFrame = new ParticleSystem.MinMaxCurve(0, x * y - 1);
            }
            else ts.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);   // 每颗随机一种形状、不变
        }

        public static void AttachFire(Block b)
        {
            if (fires.ContainsKey(b)) return;
            float u = b.Unit;
            var root = new GameObject("Fx_Fire").transform;
            root.position = b.WorldBounds.center;
            root.SetParent(b.transform, true);

            // 火苗：轴心在底边，底部贴着烧着的那块木面往上长，边跳边缩（发射点由 FireSurface 从模型表面挑）
            var fl = Child(root, "Flames", FlameMat, -20);
            fl.GetComponent<ParticleSystemRenderer>().pivot = new Vector3(0, 0.45f, 0);
            var m = fl.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.8f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.75f * u, 1.25f * u);
            m.startRotation = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            m.maxParticles = 24;
            var sh = fl.shape; sh.enabled = false;
            Sheet(fl, 4, 2, true);
            var sz = fl.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.35f), new Keyframe(0.22f, 1f), new Keyframe(0.7f, 0.85f), new Keyframe(1, 0f)));
            fl.Play();

            // 火星：几颗小亮点往上蹦、左右飘
            var sp = Child(root, "Embers", Soft, -25);
            m = sp.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.1f * u, 0.18f * u);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.55f, 0.2f));
            m.maxParticles = 10;
            sh = sp.shape; sh.enabled = false;
            var no = sp.noise; no.enabled = true; no.strength = 0.8f * u; no.frequency = 2f;
            Fade(sp);
            sp.Play();

            // 烟：火苗上方冒出一小团棕灰卡通烟，慢慢变大、往上飘、淡掉
            var sm = Child(root, "Smoke", PuffMat, 20);
            m = sm.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.7f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.6f * u, 0.9f * u);
            m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            m.startColor = new Color(0.46f, 0.4f, 0.36f, 0.8f);
            m.maxParticles = 8;
            sh = sm.shape; sh.enabled = false;
            Sheet(sm, 2, 2, false);
            sz = sm.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.9f));
            var rot = sm.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            Fade(sm);
            sm.Play();

            var fs = root.gameObject.AddComponent<FireSurface>();
            fs.Init(b, fl, sp, sm);
            fires[b] = fl;
        }

        /// <summary>灭火 / 烧完：火苗在约 0.3 秒内缩下去（不是瞬间消失），火星和烟停发、飘完自己没</summary>
        public static void DetachFire(Block b)
        {
            if (!fires.TryGetValue(b, out var ps)) return;
            fires.Remove(b);
            if (!ps) return;
            var root = ps.transform.parent;
            root.SetParent(null, true);
            var fsurf = root.GetComponent<FireSurface>(); if (fsurf) fsurf.enabled = false;   // 不再发新火苗
            root.gameObject.AddComponent<FxShrink>().target = ps;
            Object.Destroy(root.gameObject, 1.8f);
        }

        /// <summary>灭火的“噗”：一圈白色卡通蒸汽团贴着块往四周喷开、减速，接着中间几团往上冒，变大淡掉</summary>
        public static void Steam(Vector3 p, float unit)
        {
            var root = new GameObject("Fx_Steam").transform;
            root.position = p;
            var ring = Child(root, "Ring", PuffMat, 0);
            var m = ring.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.0f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(2.2f * unit, 3.2f * unit);
            m.startSize = new ParticleSystem.MinMaxCurve(0.7f * unit, 1.0f * unit);
            m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            m.startColor = new Color(0.97f, 0.97f, 0.95f, 0.95f);
            var sh = ring.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.35f * unit; sh.rotation = new Vector3(90, 0, 0);
            sh.radiusMode = ParticleSystemShapeMultiModeValue.Loop; sh.radiusSpread = 0;
            var lim = ring.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 0.2f * unit; lim.dampen = 0.12f;
            var vel = ring.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = vel.z = new ParticleSystem.MinMaxCurve(0); vel.y = new ParticleSystem.MinMaxCurve(0.5f * unit, 0.9f * unit);
            Sheet(ring, 2, 2, false);
            var sz = ring.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.5f), new Keyframe(0.2f, 1f), new Keyframe(1, 1.5f)));
            PuffFade(ring);
            var em = ring.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0, 8) });
            ring.Play();

            var col = Child(root, "Column", PuffMat, 0);
            m = col.main;
            m.startDelay = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.4f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1.2f * unit, 2.0f * unit);
            m.startSize = new ParticleSystem.MinMaxCurve(0.9f * unit, 1.3f * unit);
            m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            m.startColor = new Color(0.95f, 0.95f, 0.94f, 0.9f);
            sh = col.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 18; sh.radius = 0.3f * unit;
            Sheet(col, 2, 2, false);
            sz = col.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.8f));
            var rot = col.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
            PuffFade(col);
            em = col.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0, 4) });
            col.Play();
            Object.Destroy(root.gameObject, 2f);
        }

        /// <summary>烟团淡出：前 60% 保持实心（卡通烟是“一团”，不是半透明雾），后面淡掉</summary>
        static void PuffFade(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.06f), new GradientAlphaKey(1, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = g;
        }

        public static void Dust(Vector3 p, float unit, int n = 10)
        {
            var ps = Make("Dust", p);
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.4f * unit, 0.9f * unit);
            m.startColor = new Color(0.85f, 0.78f, 0.66f, 0.5f);
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.3f * unit;
            Fade(ps);
            Burst(ps, n, 0.9f);
        }

        public static void Shards(Bounds b, Color c, float unit)
        {
            var ps = Make("Shards", b.center, true);
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.3f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.0f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.12f * unit, 0.3f * unit);
            m.startRotation3D = true;
            m.startRotationX = m.startRotationY = m.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            m.startColor = c;
            m.gravityModifier = 1f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = b.size * 0.8f;
            var col = ps.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World; col.bounce = 0.2f; col.dampen = 0.5f; col.lifetimeLoss = 0.2f;
            Burst(ps, 18, 1.4f);
            Dust(b.center, unit, 6);
        }

        public static void Ash(Bounds b, float unit)
        {
            var ps = Make("Ash", b.center);
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.15f * unit, 0.5f * unit);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.25f, 0.23f, 0.22f, 0.8f), new Color(1f, 0.45f, 0.15f, 0.9f));
            m.gravityModifier = -0.08f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = b.size;
            Fade(ps);
            Burst(ps, 24, 1.7f);
        }

        public static void Explosion(Vector3 p, float radius)
        {
            var ps = Make("Boom", p);
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.5f, radius * 4f);
            m.startSize = new ParticleSystem.MinMaxCurve(radius * 0.3f, radius * 0.7f);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.8f, 0.4f, 0.95f), new Color(0.55f, 0.5f, 0.45f, 0.8f));
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius * 0.2f;
            Fade(ps);
            Burst(ps, 30, 0.7f);
        }

        public static void IceBurst(Vector3 p, float radius)
        {
            var ps = Make("Ice", p);
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(radius * 0.5f, radius * 1.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(radius * 0.15f, radius * 0.35f);
            m.startColor = new Color(0.85f, 0.95f, 1f, 0.8f);
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius * 0.3f;
            Fade(ps);
            Burst(ps, 26, 1f);
        }

        public static void Sparkle(Vector3 p, Color c, float size = 0.03f)
        {
            var ps = Make("Sparkle", p);
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
            m.startSize = new ParticleSystem.MinMaxCurve(size * 0.3f, size);
            m.startColor = c;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = size;
            Fade(ps);
            Burst(ps, 12, 0.6f);
        }

        // ── 烟花（12-12 第三轮重做，用户：烟花要好看，不能只是简单粒子）
        // 一朵 = 升空火球（先快后慢、轻摆，身后撒一路会下坠变红的小火星）→ 炸开强光（天空也被照亮）→ 星：白热核心 + 彩色光晕，
        //        颜色 白热 → 主色（变色牡丹再换一色）→ 暗红余烬，边飞边减速下坠 → 沉浸模式留一团被映亮的烟慢慢散；声音按距离晚到。
        // 拖尾一律是子发射器撒的小火星点，不用 trail / 拉伸（11-27 用户：烟花不能拉伸变形）。
        public enum FwKind { Peony, Chrysanthemum, Willow, Ring, Crackle, Crossette, Palm, Strobe }
        /// <summary>天上还活着的烟花（每朵算一个）。超过上限就不再放新的，保住帧率</summary>
        public static int FireworksAlive;
        public const int FireworksCap = 12;   // 12-12：每朵带火星尾后粒子多了，同屏上限从 22 降到 12（降档时再减半）
        /// <summary>烟的底色（SkyDome 按当前时段的云色写进来：夜里深蓝灰、白天浅灰）</summary>
        public static Color FwSmoke = new(0.22f, 0.23f, 0.3f);
        /// <summary>白天（天亮到看不清发光的星）：炸开时多放彩烟，靠烟的颜色认出花型</summary>
        public static bool FwDay;
        static float SparkMul => HeadsetPerf.Tier > 0 ? 0.5f : 1f;
        static float fwScale = 1f;   // 正在生成的这朵的缩放（重力跟着放大：大烟花落得不能像羽毛）
        static float LifeK => Progress.Immersive ? 1.35f : 1f;   // 沉浸模式的大烟花烧得久一点
        static float G(float g) => g * Mathf.Pow(Mathf.Max(0.05f, fwScale), 0.7f);

        class FwLife : MonoBehaviour
        {
            public float soundAt = -1f, launchAt = -1f; public Vector3 soundPos, launchPos; public bool big;
            void Update()
            {
                if (launchAt >= 0f && Time.time >= launchAt) { launchAt = -1f; Sfx.FwLaunch(launchPos); }
                if (soundAt >= 0f && Time.time >= soundAt) { soundAt = -1f; Sfx.Firework(soundPos, big); if (big) Debug.Log("[配乐] 大烟花炸响"); }
            }
            void OnDestroy() { FireworksAlive = Mathf.Max(0, FireworksAlive - 1); }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetFw() => FireworksAlive = 0;

        static Texture2D starTex, puffTex;
        static Material smokeMat;
        /// <summary>星点贴图：R = 白热核心（很小、很亮），A = 彩色光晕（大、柔）</summary>
        static Texture2D StarTex
        {
            get
            {
                if (starTex) return starTex;
                const int N = 64;
                starTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FwStar" };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                        float core = Mathf.Exp(-d * d / (0.16f * 0.16f));
                        float halo = Mathf.Pow(Mathf.Clamp01(1f - d), 2.4f) * 0.75f + Mathf.Exp(-d * d / (0.3f * 0.3f)) * 0.25f;
                        px[y * N + x] = new Color(core, 0, 0, Mathf.Clamp01(halo));
                    }
                starTex.SetPixels32(px); starTex.Apply(false, true);
                return starTex;
            }
        }
        /// <summary>烟团贴图：边缘起伏的软团（两层柏林噪声），A 通道</summary>
        static Texture2D PuffTex
        {
            get
            {
                if (puffTex) return puffTex;
                const int N = 64;
                puffTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FwPuff" };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                        float n = Mathf.PerlinNoise(x * 0.09f + 3.1f, y * 0.09f + 7.7f) * 0.65f + Mathf.PerlinNoise(x * 0.21f + 1.3f, y * 0.21f + 9.2f) * 0.35f;
                        float a = Mathf.Clamp01((1f - d) * 1.6f - 0.35f + (n - 0.5f) * 0.9f);
                        a = a * a * (3 - 2 * a);
                        px[y * N + x] = new Color(1, 1, 1, a * (0.75f + 0.25f * n));
                    }
                puffTex.SetPixels32(px); puffTex.Apply(false, true);
                return puffTex;
            }
        }
        /// <summary>烟：同一个天空粒子着色器，改成普通透明混合 + 只用光晕通道</summary>
        static Material SmokeMat
        {
            get
            {
                if (smokeMat) return smokeMat;
                var sh = Shader.Find("PaperSiege/SkyParticle");
                if (!sh) return Soft;
                smokeMat = new Material(sh) { name = "FwSmoke" };
                smokeMat.SetTexture("_BaseMap", PuffTex);
                smokeMat.SetFloat("_Smoke", 1f);
                smokeMat.SetInt("_Src", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                smokeMat.SetInt("_Dst", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                smokeMat.renderQueue = 2990;   // 烟在星星后面先画，星星叠加在烟上
                return smokeMat;
            }
        }

        /// <summary>平时（零星）放的一朵：菊花，原来的大小</summary>
        public static void Firework(Vector3 p, Color c) => Firework(p, c, FwKind.Chrysanthemum, 0.75f, 0.4f);

        /// <summary>
        /// 一朵烟花：火球从 from（不给就在 p 正下方 2～3 米）升空 riseTime 秒，到 p 炸开。scale 1 ≈ 炸开半径 4 米（放在 8 米外的天上）。
        /// 混合现实按距离放大到最多 1.7 倍；沉浸模式按距离放大不封顶（几十米外的山谷上空放，看起来就是真的大烟花）。
        /// 返回 false = 同屏已满没放。
        /// </summary>
        /// <summary>12-13：下一朵用“大烟花”的声音（更沉的轰 + 山谷回声）：结局开场齐射、金柳</summary>
        public static bool BigNext;

        public static bool Firework(Vector3 p, Color c, FwKind kind, float scale, float riseTime = 0.6f, bool sound = true, Vector3? from = null)
        {
            if (FireworksAlive >= (HeadsetPerf.Tier > 0 ? FireworksCap / 2 : FireworksCap)) return false;
            var camT = Camera.main ? Camera.main.transform : null;
            float dist = camT ? Vector3.Distance(camT.position, p) : 8.5f;
            scale *= Progress.Immersive ? Mathf.Max(1f, dist / 13f) : Mathf.Clamp(dist / 8.5f, 1f, 1.7f);
            FireworksAlive++;
            fwScale = scale;
            var root = new GameObject("Fx_Firework");
            root.transform.position = p;
            var life0 = root.AddComponent<FwLife>();
            if (kind == FwKind.Willow) c = new Color(1f, 0.74f, 0.36f);

            // ① 升空：火球 + 一路火星
            Vector3 a = from ?? p - Vector3.up * (Mathf.Lerp(1.8f, 3.2f, Random.value) * Mathf.Max(0.6f, scale)) + Random.insideUnitSphere * 0.2f * scale;
            float riseLen = Vector3.Distance(a, p);
            var rise = FwChild(root.transform, "Rise", SkyMat, 1);
            rise.transform.SetPositionAndRotation(a, Quaternion.LookRotation(p - a));
            var rm = rise.main;
            rm.startLifetime = riseTime; rm.startSpeed = riseLen / riseTime; rm.startSize = 0.16f * scale + 0.02f; rm.maxParticles = 1;
            rm.startColor = new Color(1f, 0.82f, 0.55f);
            var rs = rise.shape; rs.enabled = true; rs.shapeType = ParticleSystemShapeType.Cone; rs.angle = 0.5f; rs.radius = 0.001f;
            var rv = rise.velocityOverLifetime; rv.enabled = true; rv.speedModifier = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1.6f, 1, 0.4f));   // 先快后慢，平均 1 倍：正好到点
            var rn = rise.noise; rn.enabled = true; rn.strength = 0.12f * scale; rn.frequency = 1.6f; rn.damping = true;      // 轻轻摆
            var rem = rise.emission; rem.SetBursts(new[] { new ParticleSystem.Burst(0, 1) });
            Sparks(rise, (kind == FwKind.Palm ? 160f : 110f), 0.4f, 0.8f, 0.075f * scale, new Color(1f, 0.85f, 0.55f), new Color(0.9f, 0.3f, 0.08f), 0.25f, 0.25f * scale, 160);
            rise.Play();

            // ② 炸开：强光（一闪 + 余辉）
            var col2 = Color.Lerp(c, Color.white, 0.55f);
            Glow(root.transform, p, col2, 2.4f * scale, 0.2f, 1f, riseTime);
            Glow(root.transform, p, c, 4.2f * scale, 0.7f, 0.28f, riseTime);

            // ③ 星
            float life;
            Color c2 = Shift(c);
            switch (kind)
            {
                case FwKind.Willow:
                {
                    // 金柳：慢、重，火星留得久 → 一条条金丝往下垂（收尾的金色垂幕）
                    life = 4.2f;
                    var s = Shell(root.transform, p, c, c, 42, 2.3f * scale, 2.8f * scale, 3.2f, 4.2f, 0.17f * scale, 0.35f, 0.75f, riseTime);
                    Sparks(s, 20f, 0.9f, 1.4f, 0.06f * scale, new Color(1f, 0.8f, 0.45f), new Color(0.65f, 0.28f, 0.06f), 0.06f, 0.03f * scale, 900);
                    break;
                }
                case FwKind.Ring:
                {
                    // 土星环：一圈斜着的环 + 中间一团小球
                    life = 2.2f;
                    Shell(root.transform, p, c, c, 64, 3.4f * scale, 3.5f * scale, 1.6f, 2.0f, 0.2f * scale, 0.1f, 0.2f, riseTime, ring: true);
                    Shell(root.transform, p, c2, c2, 26, 1.0f * scale, 1.3f * scale, 1.2f, 1.6f, 0.17f * scale, 0.1f, 0.3f, riseTime);
                    break;
                }
                case FwKind.Crackle:
                {
                    // 碎银：星飞到头“噼啪”碎成一把一闪就灭的小白点
                    life = 2.6f;
                    var s = Shell(root.transform, p, c, c, 56, 2.8f * scale, 3.3f * scale, 1.0f, 1.3f, 0.18f * scale, 0.15f, 0.3f, riseTime);
                    Burst(s, ParticleSystemSubEmitterType.Death, 6, new Color(1f, 0.97f, 0.88f), new Color(1f, 0.9f, 0.7f), 0.1f, 0.35f, 0.07f * scale, 0.3f * scale, 0.8f * scale, 0.05f, 420, blink: true);
                    break;
                }
                case FwKind.Crossette:
                {
                    // 十字分花：十几颗星飞到一半各自一分为四
                    life = 2.4f;
                    var s = Shell(root.transform, p, c, c, 14, 2.6f * scale, 2.9f * scale, 0.7f, 0.8f, 0.22f * scale, 0.1f, 0.15f, riseTime);
                    Sparks(s, 30f, 0.3f, 0.5f, 0.05f * scale, new Color(1f, 0.85f, 0.6f), new Color(0.8f, 0.3f, 0.1f), 0.2f, 0.05f * scale, 200);
                    Burst(s, ParticleSystemSubEmitterType.Death, 4, c2, Ember(c2), 1.0f, 1.3f, 0.17f * scale, 1.3f * scale, 1.5f * scale, 0.18f, 60, blink: false);
                    break;
                }
                case FwKind.Palm:
                {
                    // 棕榈：七八根粗金臂，臂上火星很密，往外伸再弯下来
                    life = 2.6f;
                    var s = Shell(root.transform, p, new Color(1f, 0.8f, 0.45f), new Color(1f, 0.8f, 0.45f), 8, 3.4f * scale, 3.8f * scale, 1.8f, 2.2f, 0.28f * scale, 0.45f, 0.3f, riseTime);
                    Sparks(s, 70f, 0.6f, 1.0f, 0.07f * scale, new Color(1f, 0.85f, 0.5f), new Color(0.75f, 0.3f, 0.08f), 0.15f, 0.06f * scale, 700);
                    Shell(root.transform, p, c, c, 30, 1.6f * scale, 2.0f * scale, 1.2f, 1.6f, 0.15f * scale, 0.12f, 0.3f, riseTime + 0.05f);
                    break;
                }
                case FwKind.Strobe:
                {
                    // 频闪：一团暗白的星，满天随机地一下一下闪
                    life = 2.8f;
                    var s = Shell(root.transform, p, new Color(0.5f, 0.5f, 0.55f), new Color(0.4f, 0.4f, 0.45f), 60, 2.6f * scale, 3.1f * scale, 2.2f, 2.8f, 0.1f * scale, 0.1f, 0.4f, riseTime);
                    var b = Burst(s, ParticleSystemSubEmitterType.Birth, 1, Color.white, Color.Lerp(c, Color.white, 0.5f), 0.06f, 0.09f, 0.3f * scale, 0f, 0f, 0f, 260, blink: false);
                    var em = b.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0.25f, 1, 1, 0, 0.11f) { probability = 0.22f } });
                    break;
                }
                case FwKind.Peony:
                {
                    // 变色牡丹：满圆一团，飞到一半换成另一种颜色；中间一圈别色花心
                    life = 2.4f;
                    Shell(root.transform, p, c, c2, 96, 3.0f * scale, 3.5f * scale, 1.6f, 2.1f, 0.21f * scale, 0.12f, 0.3f, riseTime);
                    Shell(root.transform, p, Pistil(c), Pistil(c), 30, 1.3f * scale, 1.6f * scale, 1.0f, 1.4f, 0.17f * scale, 0.1f, 0.3f, riseTime + 0.05f);
                    break;
                }
                default:
                {
                    // 菊花：每颗星身后撒一串火星（金色），整朵像一团毛茸茸的菊花
                    life = 2.4f;
                    var s = Shell(root.transform, p, c, c, 64, 3.2f * scale, 3.7f * scale, 1.5f, 2.0f, 0.19f * scale, 0.15f, 0.25f, riseTime);
                    Sparks(s, 20f, 0.4f, 0.65f, 0.08f * scale, new Color(1f, 0.85f, 0.6f), new Color(0.85f, 0.35f, 0.1f), 0.18f, 0.04f * scale, 700);
                    if (scale > 0.9f) Shell(root.transform, p, Pistil(c), Pistil(c), 24, 1.3f * scale, 1.6f * scale, 1.0f, 1.4f, 0.16f * scale, 0.1f, 0.3f, riseTime + 0.05f);
                    break;
                }
            }

            // ④ 烟：沉浸模式（天空大、看得见）炸完留一团被映亮的烟；白天另加彩烟
            if (Progress.Immersive || FwDay) Smoke(root.transform, p, c, scale, riseTime, FwDay);

            Object.Destroy(root, riseTime + Mathf.Max(life * LifeK, Progress.Immersive || FwDay ? 7f : 0f) + 0.6f);
            bool big = BigNext; BigNext = false;
            if (sound)
            {
                life0.soundPos = p; life0.soundAt = Time.time + riseTime + dist / 340f;   // 光比声快：远处的烟花先看见、后听见
                life0.big = big;
                life0.launchPos = a; life0.launchAt = Time.time + (camT ? Vector3.Distance(camT.position, a) : 8f) / 340f;   // 12-13：升空的“咻”
            }
            SkyDome.Flash(c, riseTime, p);
            return true;
        }

        static Color Pistil(Color c)
        {
            Color.RGBToHSV(c, out var h, out var sat, out var v);
            return Color.HSVToRGB(Mathf.Repeat(h + 0.45f, 1f), Mathf.Min(sat, 0.5f), 1f);   // 花心用对比色、浅一点
        }
        /// <summary>变色用的第二色：色相转 1/4～1/3 圈</summary>
        static Color Shift(Color c)
        {
            Color.RGBToHSV(c, out var h, out var sat, out var v);
            return Color.HSVToRGB(Mathf.Repeat(h + (h < 0.5f ? 0.3f : -0.28f), 1f), Mathf.Max(sat, 0.55f), 1f);
        }
        /// <summary>余烬色：主色压暗、往橙红偏</summary>
        static Color Ember(Color c) => new Color(c.r * 0.35f + 0.42f, c.g * 0.25f + 0.1f, c.b * 0.15f + 0.02f);

        static ParticleSystem FwChild(Transform root, string name, Material m, int sort)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = m; r.sortingOrder = sort;
            r.alignment = ParticleSystemRenderSpace.Facing;   // 11-27 用户：烟花不能拉伸变形 → 每颗星正对眼睛（按屏幕平面朝向时视野边缘会被拉宽）
            r.maxParticleSize = 4f;
            var main = ps.main; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World; main.loop = false;
            var em = ps.emission; em.rateOverTime = 0;
            var sh = ps.shape; sh.enabled = false;
            return ps;
        }

        /// <summary>平方阻力：减速度 = k × 速度²（不按粒子大小放大，否则放大的烟花阻力会跟着变）</summary>
        static void Drag(ParticleSystem ps, float k) { var lv = ps.limitVelocityOverLifetime; lv.enabled = true; lv.drag = k; lv.multiplyDragByParticleVelocity = true; lv.multiplyDragByParticleSize = false; }

        static Gradient Grad(Color[] cs, float[] ct, float[] av, float[] at)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[cs.Length]; for (int i = 0; i < cs.Length; i++) ck[i] = new GradientColorKey(cs[i], ct[i]);
            var ak = new GradientAlphaKey[av.Length]; for (int i = 0; i < av.Length; i++) ak[i] = new GradientAlphaKey(av[i], at[i]);
            g.SetKeys(ck, ak);
            return g;
        }

        /// <summary>
        /// 一层星：n 颗，速度 v0～v1，寿命 l0～l1，大小 size，重力 grav，阻力 drag（0～1，越大越快停下“挂”在空中）。
        /// 颜色：白热（刚炸开）→ c → c2（变色，c2 == c 就不变）→ 余烬；大小先大后小。
        /// </summary>
        static ParticleSystem Shell(Transform root, Vector3 p, Color c, Color c2, int n, float v0, float v1, float l0, float l1, float size, float grav, float drag, float delay, bool ring = false)
        {
            var ps = FwChild(root, "Shell", SkyMat, 2);
            ps.transform.position = p;
            if (ring) ps.transform.rotation = Random.rotation;
            var m = ps.main;
            m.startDelay = delay;
            m.startLifetime = new ParticleSystem.MinMaxCurve(l0 * LifeK, l1 * LifeK);
            // v0～v1 = 炸开半径（米）。线性阻力 k：星 0.3 秒冲到约六成半径、1 秒内基本停住再往下落（真烟花“一炸就挂住”的样子），和缩放无关
            // 平方阻力（Unity 勾“乘速度”时减速度 = drag × v²，12-12 实测）：冲劲 Q = k·v0，半径 r(t) = ln(1 + Q t) / k；
            // 定 Q、让 1.2 秒时的半径 = v0～v1 → 0.4 秒冲到约七成、1.2 秒到全尺寸，之后几乎挂住往下落；k 和缩放成反比，大小严格跟着缩放走
            float Q = 10f + drag * 50f, Rm = Mathf.Max(0.01f, (v0 + v1) * 0.5f), k = Mathf.Log(1f + 1.2f * Q) / Rm, sp = Q / k / Rm;
            m.startSpeed = new ParticleSystem.MinMaxCurve(v0 * sp, v1 * sp);
            m.startSize = new ParticleSystem.MinMaxCurve(size * 1.05f, size * 1.4f);
            m.startColor = Color.white;
            m.gravityModifier = G(grav);
            m.maxParticles = n;
            var sh = ps.shape; sh.enabled = true;
            if (ring) { sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.02f; sh.radiusThickness = 0f; }
            else { sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.02f; sh.radiusThickness = 0f; }
            Drag(ps, k);
            var col = ps.colorOverLifetime; col.enabled = true;
            bool change = c2 != c;
            col.color = change
                ? Grad(new[] { Color.white, Color.Lerp(c, Color.white, 0.5f), c, c, c2, Ember(c2) }, new[] { 0f, 0.05f, 0.16f, 0.46f, 0.56f, 0.95f }, new[] { 1f, 1f, 0.75f, 0f }, new[] { 0f, 0.62f, 0.85f, 1f })
                : Grad(new[] { Color.white, Color.Lerp(c, Color.white, 0.5f), c, c, Ember(c) }, new[] { 0f, 0.05f, 0.16f, 0.6f, 0.95f }, new[] { 1f, 1f, 0.75f, 0f }, new[] { 0f, 0.62f, 0.85f, 1f });
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1.5f), new Keyframe(0.12f, 1f), new Keyframe(1, 0.45f)));
            var em = ps.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0, (short)n) });
            ps.Play();
            return ps;
        }

        /// <summary>
        /// 火星尾（Birth 子发射器）：父粒子每秒在身后留下 rate 颗不动的小火星，火星自己慢慢下坠、由亮金变暗红灭掉。
        /// 一串一串的点连起来就是拖尾，但每颗都是正圆，不会拉伸。
        /// </summary>
        static ParticleSystem Sparks(ParticleSystem parent, float rate, float l0, float l1, float size, Color c0, Color c1, float grav, float spread, int max)
        {
            var ps = FwChild(parent.transform, "Sparks", SkyMat, 0);
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(l0, l1); m.startSpeed = new ParticleSystem.MinMaxCurve(0f, spread);
            m.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size); m.startColor = Color.white; m.gravityModifier = G(grav);
            m.maxParticles = Mathf.Max(8, Mathf.RoundToInt(max * SparkMul));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.001f;
            var em = ps.emission; em.rateOverTime = rate * SparkMul;
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = Grad(new[] { Color.white, c0, c1 }, new[] { 0f, 0.15f, 1f }, new[] { 1f, 0.8f, 0f }, new[] { 0f, 0.4f, 1f });
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1f, 1, 0.3f));
            var se = parent.subEmitters; se.enabled = true;
            se.AddSubEmitter(ps, ParticleSystemSubEmitterType.Birth, ParticleSystemSubEmitterProperties.InheritNothing);
            return ps;
        }

        /// <summary>子发射器炸一把：Death = 星死时碎开（碎银 / 十字分花），Birth = 星活着时按概率一闪（频闪）</summary>
        static ParticleSystem Burst(ParticleSystem parent, ParticleSystemSubEmitterType type, int count, Color c0, Color c1, float l0, float l1, float size, float v0, float v1, float grav, int max, bool blink)
        {
            var ps = FwChild(parent.transform, "Burst", SkyMat, 3);
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(l0, l1); float bk = Mathf.Log(1f + 1.2f * 8f) / Mathf.Max(0.01f, (v0 + v1) * 0.5f), bs = v0 > 0f ? 8f / bk / ((v0 + v1) * 0.5f) : 0f;   // v = 飞出去的距离（同 Shell 的平方阻力算法，Q = 8）
            m.startSpeed = new ParticleSystem.MinMaxCurve(v0 * bs, v1 * bs);
            m.startSize = new ParticleSystem.MinMaxCurve(size * 0.8f, size * 1.2f); m.startColor = Color.white; m.gravityModifier = G(grav);
            m.maxParticles = Mathf.Max(8, Mathf.RoundToInt(max * SparkMul));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.001f;
            var em = ps.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
            if (v0 > 0f) Drag(ps, bk);
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = blink
                ? Grad(new[] { Color.white, c0, c1 }, new[] { 0f, 0.3f, 1f }, new[] { 0f, 1f, 0.15f, 1f, 0f }, new[] { 0f, 0.1f, 0.4f, 0.6f, 1f })
                : Grad(new[] { Color.white, c0, c1 }, new[] { 0f, 0.15f, 1f }, new[] { 1f, 1f, 0f }, new[] { 0f, 0.6f, 1f });
            var se = parent.subEmitters; se.enabled = true;
            se.AddSubEmitter(ps, type, ParticleSystemSubEmitterProperties.InheritNothing);
            return ps;
        }

        /// <summary>一团闪光（彩蛋：流星被许愿时闪一下）</summary>
        public static void Glow(Vector3 p, Color c, float size)
        {
            var root = new GameObject("Fx_Glow").transform;
            Glow(root, p, c, size, 0.6f, 1f, 0f);
            Object.Destroy(root.gameObject, 1.2f);
        }

        /// <summary>
        /// 流星（彩蛋）：头一颗亮星 + 一路撒下的短命星点（按走过的距离发射）= 一道渐细渐淡的光尾。调用方每帧挪它的位置。
        /// size = 星点大小（米；远处的流星要按距离给）
        /// </summary>
        public static ParticleSystem Meteor(Vector3 p, float size)
        {
            var ps = Make("Meteor", p);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = SkyMat; r.alignment = ParticleSystemRenderSpace.Facing; r.maxParticleSize = 4f;
            var m = ps.main;
            m.loop = true; m.duration = 5f;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.7f);
            m.startSpeed = 0f;
            m.startSize = new ParticleSystem.MinMaxCurve(size * 0.8f, size);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.92f, 1f), new Color(1f, 0.95f, 0.85f));
            m.maxParticles = 900;
            var em = ps.emission; em.rateOverDistance = Mathf.Min(24f / Mathf.Max(0.05f, size), 150f);   // 相邻星点重叠 → 连成一道光，不是一串珠子
            var sh = ps.shape; sh.enabled = false;   // 从一个点发射（默认是半径 1 m 的锥，天窗上方近处会撒成一大片）
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = Grad(new[] { Color.white, Color.white }, new[] { 0f, 1f }, new[] { 1f, 0.5f, 0f }, new[] { 0f, 0.3f, 1f });
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0.15f));
            ps.Play();
            return ps;
        }

        /// <summary>炸开的光：一颗大光团，life 秒内从 peak 亮度衰减到 0</summary>
        static void Glow(Transform root, Vector3 p, Color c, float size, float life, float peak, float delay)
        {
            var ps = FwChild(root, "Glow", SkyMat, 4);
            ps.transform.position = p;
            var m = ps.main; m.startDelay = delay; m.startLifetime = life; m.startSpeed = 0f; m.startSize = size; m.startColor = new Color(c.r, c.g, c.b, peak); m.maxParticles = 1;
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = Grad(new[] { Color.white, Color.white }, new[] { 0f, 1f }, new[] { 1f, 0.35f, 0f }, new[] { 0f, 0.25f, 1f });
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.6f, 1, 1.15f));
            var em = ps.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0, 1) });
            ps.Play();
        }

        /// <summary>
        /// 烟：炸点周围一圈烟团，刚炸开时被烟花的颜色映亮，随后变回天色里的烟色，随风慢慢飘散（6～8 秒）。
        /// day = 白天：烟浓一点、带主色（白天看不清发光的星，靠彩烟认出来）。
        /// </summary>
        static void Smoke(Transform root, Vector3 p, Color c, float scale, float delay, bool day)
        {
            var ps = FwChild(root, "Smoke", SmokeMat, -1);
            ps.transform.position = p;
            int n = day ? 14 : 9;
            var m = ps.main;
            m.startDelay = delay + 0.08f; m.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 7.5f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.4f * scale, 1.1f * scale);
            m.startSize = new ParticleSystem.MinMaxCurve(1.6f * scale, 2.8f * scale);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.startColor = Color.white; m.gravityModifier = -0.004f; m.maxParticles = n;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.9f * scale;
            Drag(ps, 1.5f / Mathf.Max(0.05f, scale));
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = 0.12f * scale; vel.y = 0.02f * scale; vel.z = 0.05f * scale;   // 风
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
            var lit = Color.Lerp(c, Color.white, 0.25f);
            var baseC = day ? Color.Lerp(FwSmoke, c, 0.45f) : FwSmoke;
            float a0 = day ? 0.5f : 0.3f;
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = Grad(new[] { lit, Color.Lerp(lit, baseC, 0.6f), baseC }, new[] { 0f, 0.08f, 0.3f }, new[] { 0f, a0, a0 * 0.6f, 0f }, new[] { 0f, 0.04f, 0.35f, 1f });
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.55f, 1, 1.5f));
            var em = ps.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0, (short)n) });
            ps.Play();
        }

        /// <summary>
        /// 小火苗（手势卡上的“灭火”示意）：和积木着火同一张手绘火苗序列帧，一直循环；用真实时间（暂停时也在动）。
        /// size = 火苗高度（米）。返回粒子系统，调 Stop / Play 让它缩下去 / 再着起来。
        /// </summary>
        public static ParticleSystem MiniFlame(Transform parent, Vector3 localPos, float size)
        {
            var fl = Child(parent, "MiniFlame", FlameMat, -20);
            fl.transform.localPosition = localPos;
            fl.GetComponent<ParticleSystemRenderer>().pivot = new Vector3(0, 0.45f, 0);
            var m = fl.main;
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.useUnscaledTime = true;
            m.loop = true;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.75f);
            m.startSize = new ParticleSystem.MinMaxCurve(size * 0.8f, size * 1.15f);
            m.startRotation = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            m.startSpeed = 0f;
            m.maxParticles = 8;
            var em = fl.emission; em.rateOverTime = 7f;
            var sh = fl.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(size * 0.6f, 0.001f, 0.001f);
            Sheet(fl, 4, 2, true);
            var sz = fl.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.35f), new Keyframe(0.22f, 1f), new Keyframe(0.7f, 0.85f), new Keyframe(1, 0f)));
            fl.Play();
            return fl;
        }

        /// <summary>浮尘：一块空间（中心 center、大小 size）里慢慢飘的小亮点，持续发射（发射率由调用方控制）</summary>
        public static ParticleSystem Motes(Vector3 center, Vector3 size, Color c)
        {
            var ps = Make("Motes", center);
            var m = ps.main;
            m.loop = true; m.duration = 5f;
            m.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5f);
            m.startSpeed = 0.01f;
            m.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.012f);
            m.startColor = c;
            m.maxParticles = 150;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = size;
            var em = ps.emission; em.rateOverTime = 0;
            var no = ps.noise; no.enabled = true; no.strength = 0.03f; no.frequency = 0.4f;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.y = new ParticleSystem.MinMaxCurve(-0.01f, 0.015f);
            Fade(ps);
            ps.Play();
            return ps;
        }

        /// <summary>
        /// 萤火虫（12-12 沉浸模式夜关）：亮芯 + 光晕（和烟花同一张贴图、叠加发光），慢慢飘；
        /// 一生里明灭四次（透明度曲线），每只寿命不同 → 闪的节奏错开，不会整片同时闪。发射率由调用方按夜色调。
        /// </summary>
        public static ParticleSystem Fireflies(Vector3 center, Vector3 size, float pSize, int max)
        {
            var ps = Make("Fireflies", center);
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = SkyMat;
            var m = ps.main;
            m.loop = true; m.duration = 5f;
            m.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.04f);
            m.startSize = new ParticleSystem.MinMaxCurve(pSize * 0.7f, pSize * 1.3f);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.72f, 1f, 0.35f), new Color(0.95f, 1f, 0.5f));
            m.maxParticles = max;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = size;
            var no = ps.noise; no.enabled = true; no.strength = 0.22f; no.frequency = 0.22f; no.scrollSpeed = 0.08f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.1f), new GradientAlphaKey(0.08f, 0.22f), new GradientAlphaKey(0.95f, 0.36f),
                              new GradientAlphaKey(0.06f, 0.5f), new GradientAlphaKey(1, 0.64f), new GradientAlphaKey(0.1f, 0.8f), new GradientAlphaKey(0, 1) });
            col.color = g;
            ps.Play();
            return ps;
        }

        /// <summary>
        /// 一阵风刮过草地（12-12 沉浸模式输了）：草屑 / 碎叶（小薄片、翻滚）贴着地面往 dir 方向飞，越刮越多。发射率由调用方给。
        /// </summary>
        public static ParticleSystem Gust(Vector3 center, Vector3 size, Vector3 dir)
        {
            var ps = Make("Gust", center, true);
            var m = ps.main;
            m.loop = true; m.duration = 4f;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.6f);
            m.startSpeed = 0f;
            m.startSize3D = true;
            m.startSizeX = new ParticleSystem.MinMaxCurve(0.012f, 0.03f); m.startSizeY = new ParticleSystem.MinMaxCurve(0.002f, 0.003f); m.startSizeZ = new ParticleSystem.MinMaxCurve(0.006f, 0.014f);
            m.startRotation3D = true;
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.5f, 0.22f), new Color(0.62f, 0.52f, 0.28f));
            m.maxParticles = 220;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = size;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(dir.x * 2.2f, dir.x * 3.6f); vel.y = new ParticleSystem.MinMaxCurve(-0.05f, 0.35f); vel.z = new ParticleSystem.MinMaxCurve(dir.z * 2.2f, dir.z * 3.6f);
            var no = ps.noise; no.enabled = true; no.strength = 0.6f; no.frequency = 0.5f;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f); rot.y = new ParticleSystem.MinMaxCurve(-5f, 5f); rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            var sz = ps.sizeOverLifetime; sz.enabled = true;   // 不透明的薄片：用大小进出（透明度对它不起作用）
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.1f, 1), new Keyframe(0.85f, 1), new Keyframe(1, 0)));
            ps.Play();
            return ps;
        }

        static void Fade(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.12f), new GradientAlphaKey(0, 1) });
            col.color = g;
        }
    }

    /// <summary>把一组粒子在 duration 秒内等比缩到没（灭火时火苗“缩下去”）</summary>
    public class FxShrink : MonoBehaviour
    {
        public ParticleSystem target;
        public float duration = 0.3f;
        float t;
        ParticleSystem.Particle[] buf;
        void Update()
        {
            if (!target) return;
            float dt = Time.deltaTime;
            t += dt;
            buf ??= new ParticleSystem.Particle[target.main.maxParticles];
            int n = target.GetParticles(buf);
            float k = Mathf.Clamp01(1f - dt / Mathf.Max(0.01f, duration - t + dt));
            for (int i = 0; i < n; i++) buf[i].startSize *= k;
            target.SetParticles(buf, n);
            if (t >= duration) target.Clear();
        }
    }

    /// <summary>
    /// 火苗贴着积木真实表面长：按面积在模型三角面上撒采样点（局部坐标 + 法线，按网格缓存），
    /// 每次发射挑“此刻朝上、上方没被别的块压着”的点 —— 尖顶塔就沿屋面烧，倒在桌上的块就从朝上的那面烧。
    /// </summary>
    public class FireSurface : MonoBehaviour
    {
        struct Pt { public Vector3 p, n; }
        static readonly Dictionary<Mesh, Pt[]> cache = new();
        Block b; ParticleSystem flames, embers, smoke;
        Pt[] pts;
        readonly List<int> ok = new();
        float acc0, acc1, acc2, recheck;
        const float FlameRate = 11f, EmberRate = 4f, SmokeRate = 2.2f;

        public void Init(Block blk, ParticleSystem f, ParticleSystem e, ParticleSystem s)
        {
            b = blk; flames = f; embers = e; smoke = s;
            var mf = blk.mr ? blk.mr.GetComponent<MeshFilter>() : blk.GetComponentInChildren<MeshFilter>();
            var mesh = mf ? mf.sharedMesh : null;
            if (mesh && mesh.isReadable && !cache.TryGetValue(mesh, out pts)) cache[mesh] = pts = Sample(mesh, 96);
            if (mf) meshTf = mf.transform;
        }
        Transform meshTf;

        static Pt[] Sample(Mesh mesh, int n)
        {
            var v = mesh.vertices; var t = mesh.triangles;
            int tc = t.Length / 3;
            var cum = new float[tc]; float tot = 0;
            for (int i = 0; i < tc; i++) { tot += Vector3.Cross(v[t[i * 3 + 1]] - v[t[i * 3]], v[t[i * 3 + 2]] - v[t[i * 3]]).magnitude * 0.5f; cum[i] = tot; }
            var r = new System.Random(mesh.vertexCount);
            var res = new Pt[n];
            for (int k = 0; k < n; k++)
            {
                float x = (float)r.NextDouble() * tot;
                int lo = System.Array.BinarySearch(cum, x); if (lo < 0) lo = ~lo; lo = Mathf.Min(lo, tc - 1);
                Vector3 a = v[t[lo * 3]], bb = v[t[lo * 3 + 1]], c = v[t[lo * 3 + 2]];
                float s1 = (float)r.NextDouble(), s2 = (float)r.NextDouble();
                if (s1 + s2 > 1) { s1 = 1 - s1; s2 = 1 - s2; }
                res[k] = new Pt { p = a + (bb - a) * s1 + (c - a) * s2, n = Vector3.Cross(bb - a, c - a).normalized };
            }
            return res;
        }

        /// <summary>重新挑能烧的点：此刻法线朝上（y>0.3），且正上方一格内没有别的积木</summary>
        void Refresh()
        {
            ok.Clear();
            if (pts == null || !meshTf) return;
            float u = b.Unit;
            for (int i = 0; i < pts.Length; i++)
            {
                var n = meshTf.TransformDirection(pts[i].n);
                if (n.y < 0.3f) continue;
                var p = meshTf.TransformPoint(pts[i].p) + n * 0.03f * u;
                if (Physics.Raycast(p, Vector3.up, out var hit, 1.0f * u, Layers.BlockMask, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(b.transform)) continue;
                ok.Add(i);
            }
        }

        bool Pick(out Vector3 pos, out Vector3 nrm)
        {
            if (ok.Count > 0)
            {
                var pt = pts[ok[Random.Range(0, ok.Count)]];
                nrm = meshTf.TransformDirection(pt.n);
                pos = meshTf.TransformPoint(pt.p);
                return true;
            }
            var bb = b.WorldBounds;   // 兜底：包围盒顶面
            pos = new Vector3(bb.center.x + Random.Range(-0.3f, 0.3f) * bb.size.x, bb.max.y, bb.center.z + Random.Range(-0.3f, 0.3f) * bb.size.z);
            nrm = Vector3.up;
            return true;
        }

        void Update()
        {
            if (!b) { enabled = false; return; }
            float dt = Time.deltaTime, u = b.Unit;
            recheck -= dt;
            if (recheck <= 0) { Refresh(); recheck = b.Dynamic ? 0.1f : 0.6f; }   // 块在动时勤查朝向
            acc0 += FlameRate * dt; acc1 += EmberRate * dt; acc2 += SmokeRate * dt;
            var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            while (acc0 >= 1f)
            {
                acc0 -= 1f; Pick(out var p, out var n);
                ep.position = p + n * 0.06f * u;                     // 底部压在木面上（稍外推，免得被面吃掉）
                ep.velocity = Vector3.up * Random.Range(0.15f, 0.35f) * u;
                flames.Emit(ep, 1);
            }
            while (acc1 >= 1f)
            {
                acc1 -= 1f; Pick(out var p, out var n);
                ep.position = p + n * 0.1f * u;
                ep.velocity = (Vector3.up + Random.insideUnitSphere * 0.3f) * Random.Range(1.2f, 2.4f) * u;
                embers.Emit(ep, 1);
            }
            while (acc2 >= 1f)
            {
                acc2 -= 1f; Pick(out var p, out var n);
                ep.position = p + Vector3.up * 1.1f * u;               // 从火苗尖上方冒
                ep.velocity = Vector3.up * Random.Range(0.6f, 1.0f) * u;
                smoke.Emit(ep, 1);
            }
        }
    }
}
