// DamagePopup.cs  —  飘动的伤害数字
//
// 用法：DamagePopup.Spawn(位置, 文本, 颜色)
// 自己接管生命周期：向上飘 + 淡出 + 销毁。

using UnityEngine;

public static class DamagePopup
{
    static Transform root;

    static void EnsureRoot()
    {
        if (root != null) return;
        var go = new GameObject("~DamagePopups");
        root = go.transform;
    }

    /// <summary>飘一个字。world 是棋盘坐标（格子中心）。</summary>
    public static void Spawn(Vector3 world, string text, Color color, float rise = 1.1f, float dur = 0.85f)
    {
        EnsureRoot();

        // TextMesh 默认字体渲染不了中文，所以伤害数字必须用 ASCII
        var go = new GameObject("popup");
        go.transform.SetParent(root);
        go.transform.position = world + new Vector3(0, 0.30f, -1f);

        var tm = go.AddComponent<TextMesh>();
        tm.text = text;
        tm.fontSize = 64;
        tm.characterSize = 0.055f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;

        var sr = go.GetComponent<MeshRenderer>();
        if (sr != null) sr.sortingOrder = 500;

        go.AddComponent<PopupDriver>().Init(rise, dur, color);
    }

    class PopupDriver : MonoBehaviour
    {
        float rise, dur, t;
        Color col;
        TextMesh tm;

        public void Init(float rise, float dur, Color col)
        {
            this.rise = rise;
            this.dur = dur;
            this.col = col;
            tm = GetComponent<TextMesh>();
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);

            // 先快后慢地向上
            float ease = 1f - Mathf.Pow(1f - k, 3f);
            transform.position += Vector3.up * (rise * Time.deltaTime * (1.2f - ease));

            // 后半段淡出
            float a = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
            if (tm != null)
            {
                var c = col;
                c.a = Mathf.Clamp01(a);
                tm.color = c;
            }

            // 轻微缩放弹入
            float s = 1f + 0.35f * Mathf.Exp(-k * 12f);
            transform.localScale = Vector3.one * s;

            if (k >= 1f) Object.Destroy(gameObject);
        }
    }
}
