// 检查安全边界（12-13 用户：加一个调整安全边界的按钮）。
// PICO 普通版 SDK 没有从应用里打开系统“重新划定安全边界”的接口（只能显示边界、读边界形状），所以做成“检查”：
//   ① 沉浸模式先淡回真实房间（Progress.PeekRoom，期间所有“是不是沉浸”的判断都按真实房间走）；
//   ② 打开系统边界显示，地上沿系统安全区画一圈粉笔白线（编辑器里没有安全区，用玩家脚下 2.4 m 见方代替）；
//   ③ 左前方挂木牌“白线是安全边界 / 要重划请到系统设置”；
//   ④ 再按一次、15 秒后、或离开封面时收起，回到原来的场景（凡事有过程：白线一段段画出来、收起时淡掉）。
using System.Collections;
using UnityEngine;

namespace PaperSiege
{
    public class BoundaryCheck : MonoBehaviour
    {
        public static BoundaryCheck I;
        public static bool Open => I && I.open;
        Director d;
        bool open, busy;
        float openedAt;
        LineRenderer line;
        HintTag tag;
        static Material chalk;

        void Awake() { I = this; }
        void Start() { d = Director.I; }
        void OnDestroy() { if (line) Destroy(line.gameObject); if (tag) Destroy(tag.gameObject); Progress.PeekRoom = false; }

        public static void Toggle() { if (I && !I.busy) I.StartCoroutine(I.open ? I.CloseRun() : I.OpenRun()); }

        void Update()
        {
            if (!open || busy || !d) return;
            if (d.phase != Director.Phase.Title || Time.unscaledTime - openedAt > 15f) StartCoroutine(CloseRun());
        }

        IEnumerator OpenRun()
        {
            busy = true;
            if (Progress.SceneMode == 2) yield return SwapRoom(true);
            SetSystemBoundary(true);
            var poly = d.arena.ReadBoundary();
            if (poly == null || poly.Length < 3)
            {
                var h = d.head.transform.position; float r = 1.2f;
                poly = new[] { new Vector2(h.x - r, h.z - r), new Vector2(h.x + r, h.z - r), new Vector2(h.x + r, h.z + r), new Vector2(h.x - r, h.z + r) };
            }
            BuildLine(poly);
            if (!tag) tag = HintTag.Build(d.head.transform);
            var hd = d.head.transform; var f = Vector3.ProjectOnPlane(hd.forward, Vector3.up).normalized;
            if (f.sqrMagnitude < 0.5f) f = Vector3.forward;
            tag.pin = hd.position + Quaternion.AngleAxis(-32f, Vector3.up) * f * 0.8f - Vector3.up * 0.12f;   // 和安全提醒同一处：右边是旗子和按钮木签
            tag.Show("白线是安全边界\n要重划请到系统设置");
            open = true; openedAt = Time.unscaledTime;
            // 白线一段段画出来（约 1.2 秒）
            int n = line.positionCount;
            var pts = new Vector3[n]; line.GetPositions(pts);
            for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / 1.2f)
            {
                int m = Mathf.Max(2, Mathf.CeilToInt(k * n));
                line.positionCount = m;
                for (int i = 0; i < m; i++) line.SetPosition(i, pts[i]);
                yield return null;
            }
            line.positionCount = n; line.SetPositions(pts);
            busy = false;
        }

        IEnumerator CloseRun()
        {
            busy = true; open = false;
            if (tag) tag.Show("");
            for (float k = 1f; line && k > 0f; k -= Time.unscaledDeltaTime / 0.4f) { var c = new Color(1, 0.97f, 0.9f, k * 0.9f); line.startColor = line.endColor = c; yield return null; }
            if (line) Destroy(line.gameObject);
            SetSystemBoundary(false);
            if (Progress.PeekRoom) yield return SwapRoom(false);
            busy = false;
        }

        IEnumerator SwapRoom(bool peek)
        {
            yield return ViewFade.To(1f, 0.35f);
            try { Progress.PeekRoom = peek; d.arena.ApplySceneMode(); MRRig.Reapply(); }
            catch (System.Exception e) { Debug.LogException(e); }
            yield return null;
            yield return ViewFade.To(0f, 0.5f);
        }

        static void SetSystemBoundary(bool on)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { ByteDance.PICO.XR.PXR_Boundary.SetVisible(on); } catch (System.Exception e) { Debug.LogWarning("[木垒] 边界显示：" + e.Message); }
#endif
        }

        void BuildLine(Vector2[] poly)
        {
            if (line) Destroy(line.gameObject);
            if (!chalk)
            {
                chalk = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "BoundaryChalk" };
                chalk.SetFloat("_Surface", 1); chalk.SetFloat("_ZWrite", 0);
                chalk.SetOverrideTag("RenderType", "Transparent");
                chalk.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                chalk.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                chalk.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                chalk.renderQueue = 3000;
                MatAlpha.Fix(chalk);
            }
            line = new GameObject("BoundaryChalk").AddComponent<LineRenderer>();
            line.sharedMaterial = chalk;
            line.useWorldSpace = true; line.loop = false;
            line.widthMultiplier = 0.03f; line.numCornerVertices = 2;
            line.alignment = LineAlignment.TransformZ;
            line.transform.rotation = Quaternion.Euler(90, 0, 0);   // 平躺在地上
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.startColor = line.endColor = new Color(1, 0.97f, 0.9f, 0.9f);
            // 每条边按 10 cm 细分（好让“一段段画出来”匀速），最后回到起点闭合
            var list = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Length];
                int seg = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 0.1f));
                for (int s = 0; s < seg; s++) { var p = Vector2.Lerp(a, b, s / (float)seg); list.Add(new Vector3(p.x, 0.012f, p.y)); }
            }
            list.Add(list[0]);
            line.positionCount = list.Count; line.SetPositions(list.ToArray());
        }
    }
}
