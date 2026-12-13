// 沉浸模式安全提醒（12-12）：沉浸模式关掉了透视，玩家看不见真实房间。第一次进入沉浸模式时挂一块木牌提醒确认安全边界，挂 5 秒。
// 安全提示不受“只提示一次”的约束，但每关都弹会烦 → 每次启动游戏提醒一次（不存档）。
// 时机：封面上（启动时就是沉浸模式，或在封面切到沉浸天空）；对局中从暂停板切过来的，等继续游戏后再挂。
using System.Collections;
using UnityEngine;

namespace PaperSiege
{
    public class SafetyHint : MonoBehaviour
    {
        public static bool shown;   // 测试可重置
        Director d;
        HintTag tag;

        void Start() { d = Director.I; }
        void OnDestroy() { if (tag) Destroy(tag.gameObject); }

        void Update()
        {
            if (shown || !d || !d.head || !Progress.Immersive) return;
            bool calm = d.phase == Director.Phase.Title || (d.phase == Director.Phase.Battle && !d.paused);
            if (!calm || ViewFade.Alpha > 0.01f) return;
            shown = true;
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            yield return new WaitForSeconds(0.8f);
            if (!tag) tag = HintTag.Build(d.head.transform);
            // 封面上固定在视线左前方 32°、略低（右边是旗子和按钮木签，不能挡）；对局中交给木牌自己找空当
            tag.pin = null;
            if (d.phase == Director.Phase.Title)
            {
                var h = d.head.transform; var f = Vector3.ProjectOnPlane(h.forward, Vector3.up).normalized;
                if (f.sqrMagnitude < 0.5f) f = Vector3.forward;
                tag.pin = h.position + Quaternion.AngleAxis(-32f, Vector3.up) * f * 0.8f - Vector3.up * 0.12f;
            }
            tag.Show("看不到真实房间了\n请确认安全边界");
            yield return new WaitForSeconds(5f);
            if (tag) tag.Show("");
        }
    }
}
