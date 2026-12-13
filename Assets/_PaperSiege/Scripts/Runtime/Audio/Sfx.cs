// 音效播放：3D 空间声（敌城的声音从敌城那边来），一个小对象池；设置里能关。
// 11-26 整套换成离线合成的 wav（Tools/audio/make_audio.py → Resources/Audio/Sfx/<名字>_<n>.wav），
// 每种 2～4 个变体随机轮换（连续两次不重复）；缺文件时退回旧的运行时合成（Synth.cs），不会没声。
using System.Collections.Generic;
using UnityEngine;

namespace PaperSiege
{
    public static class Sfx
    {
        static AudioSource[] pool;
        static int next;
        static readonly Dictionary<string, AudioClip[]> bank = new();
        static readonly Dictionary<string, int> lastPick = new();

        // 拉弓：每多拉开一截就“咯吱”一下（11-26 用户：原来的持续“吱——”很难听）
        static float stretchMark = -1f;
        const float StretchStep = 0.14f;

        static void Init()
        {
            if (pool != null && pool[0]) return;
            var root = new GameObject("Sfx");
            Object.DontDestroyOnLoad(root);
            pool = new AudioSource[20];
            for (int i = 0; i < pool.Length; i++)
            {
                var s = root.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Logarithmic;
                s.minDistance = 0.6f; s.maxDistance = 12f; s.dopplerLevel = 0;
                pool[i] = s;
            }
        }

        /// <summary>按名字取一个变体（Resources/Audio/Sfx/名字_1.wav、名字_2.wav…），和上一次不同</summary>
        static AudioClip Pick(string key, System.Func<AudioClip> fallback)
        {
            if (!bank.TryGetValue(key, out var arr))
            {
                var list = new List<AudioClip>();
                for (int i = 1; i <= 8; i++)
                {
                    var c = Resources.Load<AudioClip>($"Audio/Sfx/{key}_{i}");
                    if (!c) break;
                    list.Add(c);
                }
                bank[key] = arr = list.ToArray();
            }
            if (arr.Length == 0) return fallback?.Invoke();
            int k = Random.Range(0, arr.Length);
            if (arr.Length > 1 && lastPick.TryGetValue(key, out var last) && k == last) k = (k + 1) % arr.Length;
            lastPick[key] = k;
            return arr[k];
        }

        /// <summary>minDist / maxDist：多远以内不衰减、多远以外不再变小。桌面上的声音用默认 0.6 / 12 m；
        /// 烟花这种远处的大声源要放大（12-13：原来按 12 m 衰减，天窗里 9 m 外的烟花只剩约 7%，沉浸模式 50 m 外几乎听不见）</summary>
        static void Play(AudioClip c, Vector3 p, float vol = 1f, float pitch = 1f, float spread = 0.04f, float minDist = 0.6f, float maxDist = 12f)
        {
            if (!Progress.Sfx || !c) return;
            Init();
            var s = pool[next++ % pool.Length];
            s.minDistance = minDist; s.maxDistance = maxDist;
            s.transform.position = p;
            s.pitch = pitch * Random.Range(1f - spread, 1f + spread);
            s.PlayOneShot(c, vol);
        }

        public static void Hit(Ammo a, Mat m, Vector3 p)
        {
            switch (a)
            {
                case Ammo.Bomb: Play(Pick("bomb", Synth.Boom), p, 1f); Play(Pick("clatter", Synth.Clatter), p, 0.6f); return;
                case Ammo.Ice: Play(Pick("ice", Synth.IceCrack), p, 0.8f); break;
                case Ammo.Fire: Play(Pick("fire", Synth.Fire), p, 0.6f); break;
            }
            Play(m == Mat.Stone ? Pick("stone_hit", () => Synth.StoneHit(0)) : Pick("wood_hit", () => Synth.WoodHit(0)), p, 0.9f);
            Play(Pick("clatter", Synth.Clatter), p, 0.4f, Random.Range(0.92f, 1.1f));
        }

        /// <summary>整座城塌下来（结局）：一段约 3 秒的“断裂 + 隆隆 + 积木哗啦啦滚落”</summary>
        public static void Collapse(Vector3 p)
        {
            Play(Pick("collapse", Synth.Clatter), p, 1f, 1f, 0f);
            Play(Pick("clatter", Synth.Clatter), p + Vector3.right * 0.3f, 0.5f, 0.85f);
        }

        /// <summary>火药桶引信：嗤嗤冒火星（约 1.2 秒）</summary>
        public static void Fuse(Vector3 p) => Play(Pick("fuse", Synth.Hiss), p, 0.8f, 1f, 0.03f);
        /// <summary>铜钟：pitch 区分三口钟（低 / 中 / 高）</summary>
        public static void Bell(Vector3 p, float pitch) => Play(Pick("bell", Synth.Ding), p, 0.9f, pitch, 0f);

        /// <summary>王城晃动（结局）：越来越响的隆隆 + 木头吱嘎</summary>
        public static void Tremble(Vector3 p) => Play(Pick("tremble", Synth.Boom), p, 1f, 1f, 0f);

        /// <summary>松手：力度越大越响、略低一点（更“饱”）</summary>
        public static void Launch(Vector3 p, float power) { StopCreak(); Play(Pick("sling_release", Synth.Snap), p, 0.55f + power * 0.45f, 1.06f - power * 0.12f); }
        /// <summary>右手捏住皮兜</summary>
        public static void Grab(Vector3 p) => Play(Pick("sling_grab", null), p, 0.6f);
        public static void Throw(Vector3 p) => Play(Pick("throw", Synth.Throw), p, 0.9f);
        public static void Catch(Vector3 p) => Play(Pick("catch", Synth.Ding), p, 0.85f, 1f, 0f);   // 带音高的奖励音不随机变调（不然会跑调）
        public static void Block(Vector3 p) => Play(Pick("block", Synth.Block), p, 0.8f);
        public static void Windup(Vector3 p) => Play(Pick("windup", Synth.Windup), p, 0.9f);
        public static void Fire(Vector3 p) => Play(Pick("fire", Synth.Fire), p, 0.5f);
        public static void Extinguish(Vector3 p) => Play(Pick("extinguish", Synth.Hiss), p, 0.75f);
        public static void Place(Vector3 p) => Play(Pick("place", Synth.Place), p, 0.75f);
        /// <summary>按木签（菜单 / 结算 / 暂停的按钮）</summary>
        public static void Button(Vector3 p) => Play(Pick("button", Synth.Place), p, 0.8f, 1f, 0.02f);
        /// <summary>结算时铜星钉上</summary>
        public static void Star(Vector3 p) => Play(Pick("star", Synth.Ding), p, 0.6f, 1f, 0f);
        /// <summary>烟花炸开。烟花节高潮时一瞬间好几朵：间隔不到 0.09 秒的只放一个，叠在一起会糊成一团爆音</summary>
        public static void Firework(Vector3 p, bool big = false)
        {
            if (Time.time - lastFw < 0.09f && !big) return;
            lastFw = Time.time;
            if (big) Play(Pick("firework_big", Synth.Firework), p, 1f, Random.Range(0.94f, 1.04f), 0f, 30f, 400f);
            else Play(Pick("firework", Synth.Firework), p, Random.Range(0.7f, 0.9f), Random.Range(0.88f, 1.12f), 0.04f, 22f, 400f);
        }
        static float lastFw = -1f;

        /// <summary>12-13：烟花升空的“咚 + 咻——”（发射点的位置；挤在一起的只放一个）</summary>
        public static void FwLaunch(Vector3 p)
        {
            if (Time.time - lastLaunch < 0.11f) return;
            lastLaunch = Time.time;
            Play(Pick("fw_launch", null), p, Random.Range(0.55f, 0.7f), Random.Range(0.9f, 1.1f), 0.04f, 18f, 400f);
        }
        static float lastLaunch = -1f;

        /// <summary>12-13：积木化成金色光点时一小串轻轻的叮（一大片一起散时每 0.15 秒最多一个）</summary>
        public static void Sparkle(Vector3 p)
        {
            if (Time.time - lastSparkle < 0.15f) return;
            lastSparkle = Time.time;
            Play(Pick("sparkle", null), p, Random.Range(0.5f, 0.7f), 1f, 0f, 1.5f, 20f);
        }
        static float lastSparkle = -1f;

        /// <summary>12-13：一群鸟被惊起的扑翅声</summary>
        public static void Flutter(Vector3 p) => Play(Pick("flutter", null), p, 0.9f, 1f, 0.05f, 5f, 60f);

        /// <summary>拉弓时每帧调：tension 0～1。只在“又拉开了一截”时咯吱一下，停着不动就没声</summary>
        public static void Creak(Vector3 p, float tension)
        {
            if (!Progress.Sfx) return;
            if (stretchMark < 0f) stretchMark = tension;
            if (tension > stretchMark + StretchStep)
            {
                stretchMark = tension;
                Play(Pick("sling_stretch", null), p, 0.25f + tension * 0.35f, 0.94f + tension * 0.18f);
            }
            else if (tension < stretchMark - 0.25f) stretchMark = tension;   // 往回松了一截：重新起算
        }

        public static void StopCreak() => stretchMark = -1f;
    }
}
