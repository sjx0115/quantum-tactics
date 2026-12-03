// IconFader.cs  —  敌军图标的动态透明渐变
//
// 节奏（对应设计里的描述）：
//   A 完整 → 淡出到 0 → 换成 B → 淡入到 1 → B 淡出到 0 → 换成 A → 淡入到 1 → ...
//
// 时间轴切成等长的段，每段 FadeSeconds：
//   seg 0 : A, alpha 1→0
//   seg 1 : B, alpha 0→1
//   seg 2 : B, alpha 1→0
//   seg 3 : A, alpha 0→1
//   seg 4 : A, alpha 1→0   ... 如此循环
//
// 索引规律：which = ((seg + 1) / 2) % 2   （整数除法）
//
// 同时支持棋盘上的 SpriteRenderer 和卡面上的 Image。

using UnityEngine;
using UnityEngine.UI;

public class IconFader : MonoBehaviour
{
    public Sprite[] Frames = new Sprite[0];
    [Tooltip("每一段（一次淡出或淡入）的秒数")]
    public float FadeSeconds = 0.9f;
    [Tooltip("最低透明度。不要设成 0，否则会有一瞬「东西完全没了」")]
    public const float MinAlpha = 0.05f;

    SpriteRenderer sr;
    Image img;
    float t;

    public void Bind(Sprite a, Sprite b, float fadeSeconds = 0.9f)
    {
        Bind(new[] { a, b }, fadeSeconds);
    }

    /// <summary>支持任意张图（叠加卡可能让一个单位有 3 种以上兵种）</summary>
    public void Bind(Sprite[] frames, float fadeSeconds = 0.9f)
    {
        // 过滤掉空图
        var list = new System.Collections.Generic.List<Sprite>();
        if (frames != null)
            foreach (var f in frames)
                if (f != null) list.Add(f);

        Frames = list.ToArray();
        FadeSeconds = Mathf.Max(0.15f, fadeSeconds);

        sr = GetComponent<SpriteRenderer>();
        img = GetComponent<Image>();
        t = 0f;

        ApplyImmediate();
    }

    void ApplyImmediate()
    {
        if (Frames.Length > 0 && Frames[0] != null)
        {
            if (sr != null) sr.sprite = Frames[0];
            if (img != null) img.sprite = Frames[0];
        }
        SetAlpha(1f);
    }

    /// <summary>当前这一帧的透明度（0..1）—— 外部可以拿它做「同步呼吸」的效果</summary>
    public float CurrentAlpha { get; private set; }

    /// <summary>当前正在显示第几张图</summary>
    public int CurrentFrame { get; private set; }

    int seg;
    float u;

    /// <summary>
    /// 第 i 张图此刻的透明度。
    /// 正在淡出的是 seg 对应的那张，正在淡入的是下一张，其余都是 MinAlpha。
    /// 外部用它可以做出「每个兵种的范围各自亮灭」的效果。
    /// </summary>
    public float AlphaOfIndex(int i)
    {
        if (Frames == null || Frames.Length < 2) return 1f;

        int n = Frames.Length;
        int which = ((seg + 1) / 2) % n;

        // 同一时刻只有一张图是可见的；它的透明度是 0→1→0 的**直线**
        if (i != which) return 0f;
        return (seg % 2 == 0) ? (1f - u) : u;
    }

    void Update()
    {
        if (Frames == null || Frames.Length < 2) return;

        t += Time.deltaTime;

        seg = Mathf.FloorToInt(t / FadeSeconds);
        u = (t / FadeSeconds) - seg;

        // 每两段换一张图：A 淡出 → B 淡入 → B 淡出 → C 淡入 → …
        int n = Frames.Length;
        int which = ((seg + 1) / 2) % n;
        float a = (seg % 2 == 0) ? (1f - u) : u;

        CurrentFrame = which;
        CurrentAlpha = Mathf.Clamp(a, MinAlpha, 1f);

        SetSprite(Frames[which]);
        SetAlpha(CurrentAlpha);
    }

    void SetSprite(Sprite s)
    {
        if (sr != null && sr.sprite != s) sr.sprite = s;
        if (img != null && img.sprite != s) img.sprite = s;
    }

    void SetAlpha(float a)
    {
        if (sr != null) sr.color = new Color(1f, 1f, 1f, a);
        if (img != null) img.color = new Color(1f, 1f, 1f, a);
    }

    public void StopAndClear()
    {
        enabled = false;
        if (sr != null) sr.color = Color.white;
    }
}
