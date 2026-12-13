// 背景音乐（程序合成，见 Audio/CREDITS.md）：轻快的木头打击乐（低鼓 + 木鱼 + 沙锤）+ 木琴旋律。
// 每个时段一首（同一套生成器，换速度 / 调式 / 种子）：白天五声大调、轻快；黄昏放慢；夜里小调、更稀。开局合成成一段 16 小节的循环。
// 标题页音量低一点；战斗最后 30 秒鼓点加密（紧张）；赢 / 输时淡出。
using System.Collections.Generic;
using UnityEngine;

namespace PaperSiege
{
    public class Music : MonoBehaviour
    {
        static readonly Dictionary<int, AudioClip> clips = new();
        AudioSource a, b;         // 两个声道交叉淡入淡出（换曲时不硬切）
        float baseVol = 0.32f;
        Director d;

        public static Music I;
        public static Music Build(Director d)
        {
            var m = new GameObject("Music").AddComponent<Music>();
            I = m;
            m.d = d;
            m.a = m.gameObject.AddComponent<AudioSource>(); m.b = m.gameObject.AddComponent<AudioSource>();
            foreach (var s in new[] { m.a, m.b }) { s.loop = true; s.spatialBlend = 0; s.volume = 0; s.playOnAwake = false; }
            m.cueA = m.gameObject.AddComponent<AudioSource>(); m.cueB = m.gameObject.AddComponent<AudioSource>();
            foreach (var s in new[] { m.cueA, m.cueB }) { s.loop = false; s.spatialBlend = 0; s.volume = 0; s.playOnAwake = false; }
            return m;
        }

        // ───── 12-13 结局配乐跟着画面走（用户：结局的音乐和音效要跟上）
        //   ① 帅旗倒下：对战曲 1 秒内淡出，0.5 秒后起“铺垫”（finale_build：低音鼓滚越来越密 + 弦乐推到属和弦，推到顶后悬着）；
        //   ② 第一朵烟花炸开的那一刻（SkyDome 按这一朵的升空时间告诉我们）：铺垫 0.2 秒收掉，“烟花段”（finale）从重音开始播，
        //      和烟花节对拍：主秀 → 8 s 高潮 → 10 s 金柳往下落的铃音；
        //   ③ 烟花段快完时交叉淡入天亮的结局曲（ending，循环，一直放到结算之后）。
        //   一次性的两段用游戏时间排：暂停时跟着暂停（烟花也停着），继续后接着放，不会和画面错开。
        AudioSource cueA, cueB;   // A = 铺垫，B = 烟花段
        int endStage;             // 0 没在结局；1 等铺垫开始；2 铺垫中（等第一朵烟花）；3 烟花段；4 结局曲
        float stageAt, finaleAt = -1f;
        bool cuePaused;

        public static void EndingBegin() { if (I) I.BeginEnding(); }
        /// <summary>delay 秒后第一朵烟花炸开（= 它的升空时间）</summary>
        public static void FinaleAt(float delay) { if (I && I.endStage is 1 or 2) { I.finaleAt = Time.time + delay; Debug.Log($"[配乐] 第一朵烟花 {delay:0.00}s 后炸开"); } }
        public int EndStage => endStage;
        public float FinaleTime => cueB && cueB.isPlaying ? cueB.time : -1f;

        void BeginEnding()
        {
            endStage = 1; stageAt = Time.time + 0.5f; finaleAt = -1f;
            cueA.Stop(); cueB.Stop();
        }

        void ResetEnding()
        {
            endStage = 0; finaleAt = -1f;
            cueA.Stop(); cueB.Stop(); cueA.volume = cueB.volume = 0f; cuePaused = false;
        }

        /// <summary>结局的一次性配乐；返回对循环声道（对战曲 / 结局曲）该用的音量系数</summary>
        float UpdateEnding(float target)
        {
            if (!d.ending) { if (endStage != 0) ResetEnding(); return 1f; }
            if (endStage == 0) return 1f;   // 没走 Ending() 开头（不该发生）：退回老办法（天亮换结局曲）
            // 暂停：一次性配乐跟着停
            if (d.paused != cuePaused)
            {
                cuePaused = d.paused;
                foreach (var c in new[] { cueA, cueB }) { if (cuePaused) c.Pause(); else c.UnPause(); }
            }
            if (d.paused) return endStage == 4 ? 1f : 0f;
            if (endStage == 1 && Time.time >= stageAt)
            {
                endStage = 2;
                cueA.clip = Clip("finale_build", 5); cueA.time = 0; cueA.volume = target; cueA.Play();
                Debug.Log("[配乐] 结局铺垫开始");
            }
            // 第一朵烟花炸开（没收到通知就按 9 秒兜底）
            if (endStage <= 2 && ((finaleAt >= 0f && Time.time >= finaleAt) || Time.time >= stageAt + 8.5f))
            {
                endStage = 3;
                cueB.clip = Resources.Load<AudioClip>("Audio/Music/finale"); cueB.time = 0; cueB.volume = target;
                if (cueB.clip) cueB.Play();
                Debug.Log($"[配乐] 烟花段开始（{(finaleAt >= 0f ? "卡第一朵烟花" : "兜底")}）");
            }
            cueA.volume = Mathf.MoveTowards(cueA.volume, endStage == 2 ? target : 0f, Time.deltaTime * (endStage == 2 ? 0.6f : 1.6f));
            if (endStage >= 3 && cueA.isPlaying && cueA.volume <= 0f) cueA.Stop();
            if (endStage == 3 && (!cueB.clip || !cueB.isPlaying || cueB.time >= cueB.clip.length - 3.5f)) { endStage = 4; Debug.Log("[配乐] 接结局曲"); }
            if (endStage == 4) cueB.volume = Mathf.MoveTowards(cueB.volume, 0f, Time.deltaTime * 0.12f);   // 约 2.7 秒和结局曲交叉
            else if (endStage == 3) cueB.volume = target;
            return endStage == 4 ? 1f : 0f;   // 1～3：循环声道静音（对战曲淡出）；4：结局曲淡入
        }

        // 时段 → (BPM, 是否小调, 种子)
        static (float bpm, bool minor, int seed) Style(int tod) => tod switch
        {
            0 => (104, false, 11), 1 => (116, false, 23), 2 => (112, false, 37),
            3 => (96, false, 41), 4 => (88, true, 53), _ => (100, true, 67),
        };

        public static AudioClip Track(int tod)
        {
            if (clips.TryGetValue(tod, out var c)) return c;
            var (bpm, minor, seed) = Style(tod);
            var rng = new System.Random(seed);
            const int R = Synth.Rate;
            float beat = 60f / bpm;
            int bars = 16, steps = bars * 8;   // 八分音符一步
            float step = beat / 2;
            int n = Mathf.CeilToInt(steps * step * R);
            var d = new float[n];
            // 音阶（以 D 为主音）：大调五声 / 小调五声
            int[] scale = minor ? new[] { 0, 3, 5, 7, 10 } : new[] { 0, 2, 4, 7, 9 };
            float root = 293.66f;   // D4
            float Freq(int deg) { int oct = Mathf.FloorToInt(deg / 5f); int i = ((deg % 5) + 5) % 5; return root * Mathf.Pow(2, (scale[i] + 12 * oct) / 12f); }
            void Add(float t0, float dur, System.Func<float, float> f, float vol)
            {
                int i0 = Mathf.Max(0, (int)(t0 * R)), i1 = (int)((t0 + dur) * R);
                for (int i = i0; i < i1; i++) d[i % n] += f((i - i0) / (float)R) * vol;   // 超出末尾的余音绕回开头（无缝循环）
            }
            // 和声进行（每 2 小节一个）：I - V - vi - IV（五声里用 0 / 3 / 4 / 2 级代替）
            int[] prog = { 0, 3, 4, 2, 0, 3, 2, 3 };
            // 打击乐
            for (int s = 0; s < steps; s++)
            {
                float t = s * step;
                int inBar = s % 8;
                bool night = tod >= 4;
                if (inBar == 0 || inBar == 4 || (!night && inBar == 6 && rng.NextDouble() < 0.5)) Add(t, 0.3f, x => Mathf.Sin(2 * Mathf.PI * (110 - 60 * x) * x) * Mathf.Exp(-x / 0.09f), 0.55f);          // 低鼓
                if (inBar == 2 || inBar == 6) Add(t, 0.15f, x => (Mathf.Sin(2 * Mathf.PI * 820 * x) + 0.5f * Mathf.Sin(2 * Mathf.PI * 1240 * x)) * Mathf.Exp(-x / 0.03f), 0.22f);        // 木鱼
                if (!night || s % 2 == 0) { var r2 = new System.Random(s * 7 + seed); Add(t, 0.06f, x => (float)(r2.NextDouble() * 2 - 1) * Mathf.Exp(-x / 0.015f), 0.05f); }                     // 沙锤
            }
            // 木琴旋律：每小节 4～6 个音，沿和声的音阶级进为主、偶尔跳进
            int deg0 = 5;
            for (int bar = 0; bar < bars; bar++)
            {
                int chord = prog[(bar / 2) % prog.Length];
                for (int k = 0; k < 8; k++)
                {
                    bool play = k == 0 || (rng.NextDouble() < (tod >= 4 ? 0.35 : 0.55));
                    if (!play) continue;
                    int mv = rng.NextDouble() < 0.75 ? (rng.Next(3) - 1) : (rng.Next(5) - 2) * 2;
                    deg0 = Mathf.Clamp(deg0 + mv, 3, 10);
                    if (k == 0) deg0 = chord + 5 + (rng.Next(2) * 2);
                    float f = Freq(deg0);
                    float t = (bar * 8 + k) * step;
                    Add(t, 0.6f, x => (Mathf.Sin(2 * Mathf.PI * f * x) + 0.3f * Mathf.Sin(2 * Mathf.PI * f * 4 * x) * Mathf.Exp(-x / 0.05f)) * Mathf.Exp(-x / 0.22f), 0.18f);
                }
                // 低音：小节第一拍、第三拍
                float bf = Freq(chord) / 2;
                Add(bar * 8 * step, beat * 1.8f, x => Mathf.Sin(2 * Mathf.PI * bf * x) * Mathf.Exp(-x / 0.4f), 0.16f);
                Add((bar * 8 + 4) * step, beat * 1.8f, x => Mathf.Sin(2 * Mathf.PI * bf * 1.5f * x) * Mathf.Exp(-x / 0.4f), 0.1f);
            }
            float peak = 1e-4f; foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
            for (int i = 0; i < n; i++) d[i] = d[i] / peak * 0.8f;
            // 循环接缝：把超出末尾的余音（最后一拍的鼓和木琴还没响完）卷回开头叠加 —— 循环播放时它们本来就该接着开头响；
            // 再在最后 30 ms 淡到和第一个样本相同（循环点的波形连续，不会“咔”）
            // （余音已经因为 Add 在 n 处截断而丢失，这里改为：生成时就把 i ≥ n 的部分绕回 i - n）
            int x0 = R * 3 / 100;
            float first = d[0];
            for (int i = 0; i < x0; i++) { float k = i / (float)(x0 - 1); d[n - x0 + i] = Mathf.Lerp(d[n - x0 + i], first, k * k); }
            c = AudioClip.Create("music_" + tod, n, 1, R, false);
            c.SetData(d, 0);
            clips[tod] = c;
            return c;
        }

        string currentKey;

        /// <summary>
        /// 11-26 起用离线合成的曲子（Tools/audio/make_audio.py → Resources/Audio/Music/*.ogg）：
        /// 封面 title、六个时段 tod0～tod5、结局 ending；缺文件时退回上面的运行时合成。
        /// </summary>
        static readonly Dictionary<string, AudioClip> loaded = new();
        public static AudioClip Clip(string key, int fallbackTod)
        {
            if (!loaded.TryGetValue(key, out var c)) loaded[key] = c = Resources.Load<AudioClip>("Audio/Music/" + key);
            return c ? c : Track(fallbackTod);
        }

        void Update()
        {
            if (!d) return;
            int tod = d.level != null ? d.level.timeOfDay : 0;
            string key = "tod" + tod;
            if (d.phase == Director.Phase.Title) { key = "title"; tod = 0; }
            if (d.ending && (endStage == 4 || (endStage == 0 && d.sky && d.sky.dawn > 0.15f))) { key = "ending"; tod = 0; }   // 结局：烟花段收尾时接结局那首
            if (key != currentKey)
            {
                currentKey = key;
                var t = a; a = b; b = t;   // a = 新的
                a.clip = Clip(key, tod); a.time = 0; a.Play();
            }
            float target = Progress.Music ? baseVol : 0f;
            if (d.phase == Director.Phase.Title) target *= 0.8f;
            if (d.phase == Director.Phase.Won || d.phase == Director.Phase.Lost) target *= d.ending ? 0.9f : 0.35f;
            float cueTarget = Progress.Music ? baseVol : 0f;
            float loopK = UpdateEnding(cueTarget);
            if (d.paused) target *= 0.4f;   // 暂停时音乐压低（不停，免得一片死寂）
            target *= loopK;
            float fade = d.ending && endStage is 1 or 2 or 3 ? 1.0f : 0.3f;   // 帅旗倒下：对战曲 1 秒内淡出
            a.volume = Mathf.MoveTowards(a.volume, target, Time.unscaledDeltaTime * fade);
            b.volume = Mathf.MoveTowards(b.volume, 0f, Time.unscaledDeltaTime * 0.3f);
            if (b.volume <= 0f && b.isPlaying) b.Stop();
            // 11-26：去掉“最后 30 秒音乐加速 6%”——AudioSource.pitch 会连音高一起抬（约一个半音），听着像跑调
            a.pitch = 1f;
        }
    }
}
