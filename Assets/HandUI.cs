// HandUI.cs  —  Canvas 手牌 + 卡牌升起 / 打出动画
//
// 交互：
//   鼠标悬停 → 卡片升起
//   点击     → 选中（再点一次取消）
//   打出     → 卡片飞到屏幕中央、放大、淡出，然后回调
//
// 依赖：需要一个 EventSystem（本脚本会自动建）。

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class HandUI : MonoBehaviour
{
    // 版式
    public const float CARD_W = CardUI.W;
    public const float GAP = 12f;
    public const float TUCK = 60f;      // 半掩：露出约 25% 屏高
    public const float LIFT = 34f;      // 悬停/选中时升起多少
    public const float SCALE_IDLE = 1f;

    Canvas canvas;
    RectTransform handRoot;
    Font font;

    readonly List<CardUI> cards = new List<CardUI>();
    List<HandItem> model = new List<HandItem>();
    int selected = -1;
    bool playingOut;

    public Action<int> OnCardClicked;
    public Action<int> OnCardHover;     // 悬停（可用于预览）

    // =====================================================================
    public void Init(Font fontOverride)
    {
        // ⚠️ 一定要拿到一个非空字体，否则卡面文字不渲染
        font = fontOverride != null ? fontOverride : ArtLibrary.UIFont();

        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            es.transform.SetParent(transform, false);
        }

        var canvasGo = new GameObject("HandCanvas", typeof(RectTransform), typeof(Canvas),
                                      typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;   // 以高度为准，保证 TUCK 的比例稳定

        // ⚠️ 背景不放这里。
        // Screen Space - Overlay 的 Canvas 永远画在世界之上，
        // 一张全屏背景图会把棋盘整个盖住。
        // 背景板改由 GameManager.BuildBackdrop() 在世界空间生成。

        // 手牌根
        var handGo = new GameObject("Hand", typeof(RectTransform));
        handGo.transform.SetParent(canvasGo.transform, false);
        handRoot = handGo.GetComponent<RectTransform>();
        handRoot.anchorMin = new Vector2(0.5f, 0f);
        handRoot.anchorMax = new Vector2(0.5f, 0f);
        handRoot.pivot = new Vector2(0.5f, 0f);
        handRoot.anchoredPosition = Vector2.zero;
        handRoot.sizeDelta = new Vector2(0, 0);
    }

    // =====================================================================
    /// <summary>卡牌多了自动缩小（卡牌上限已取消，手牌可能很长）</summary>
    float cardScale = 1f;

    public void Refresh(List<HandItem> hand, int selectedIndex)
    {
        model = hand;
        selected = selectedIndex;

        // 清掉旧卡
        foreach (var c in cards) if (c != null) Destroy(c.gameObject);
        cards.Clear();

        if (hand == null || hand.Count == 0) { cardScale = 1f; return; }

        // ★ 总宽超过可用宽度就整体等比压缩
        const float MAX_W = 1780f;
        float raw = hand.Count * CARD_W + Mathf.Max(0, hand.Count - 1) * GAP;
        cardScale = raw > MAX_W ? Mathf.Max(0.40f, MAX_W / raw) : 1f;

        float w = CARD_W * cardScale;
        float gap = GAP * cardScale;
        float step = w + gap;
        float total = hand.Count * w + Mathf.Max(0, hand.Count - 1) * gap;
        float startX = -total * 0.5f + w * 0.5f;

        for (int i = 0; i < hand.Count; i++)
        {
            var card = CardUI.Build(handRoot, hand[i], font);
            card.Index = i;

            card.Rect.anchoredPosition = new Vector2(startX + i * step, -TUCK);
            card.SetScale(cardScale);

            var btn = card.gameObject.AddComponent<CardPointer>();
            btn.owner = this;
            btn.index = i;

            cards.Add(card);
        }

        ApplySelectionVisual();
    }

    void ApplySelectionVisual()
    {
        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i] == null) continue;
            bool sel = i == selected;
            cards[i].SetScale(sel ? cardScale * 1.08f : cardScale);
            cards[i].SetAlpha(sel ? 1f : 0.94f);
        }
    }

    // 由 CardPointer 调用
    internal void Hover(int index, bool on)
    {
        if (playingOut) return;
        if (index < 0 || index >= cards.Count || cards[index] == null) return;
        var rt = cards[index].Rect;

        float targetY = -TUCK + (on || index == selected ? LIFT : 0f);
        float targetS = index == selected ? cardScale * 1.08f
                                          : (on ? cardScale * 1.05f : cardScale);

        StartCoroutine(AnimateCard(rt, targetY, targetS, 0.12f, index));
    }

    IEnumerator AnimateCard(RectTransform rt, float y, float scale, float dur, int index)
    {
        if (rt == null) yield break;
        Vector2 p0 = rt.anchoredPosition;
        Vector3 s0 = rt.localScale;
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float e = 1f - Mathf.Pow(1f - k, 3f);
            rt.anchoredPosition = new Vector2(p0.x, Mathf.Lerp(p0.y, y, e));
            rt.localScale = Vector3.Lerp(s0, new Vector3(scale, scale, 1f), e);
            yield return null;
        }
        if (rt != null) rt.anchoredPosition = new Vector2(p0.x, y);
    }

    internal void Click(int index)
    {
        OnCardClicked?.Invoke(index);
    }

    // =====================================================================
    /// <summary>把第 index 张牌打到屏幕中央，放大淡出，然后回调</summary>
    public void PlayOut(int index, Action onDone)
    {
        if (index < 0 || index >= cards.Count || cards[index] == null)
        {
            onDone?.Invoke();
            return;
        }
        StartCoroutine(PlayOutRoutine(cards[index], onDone));
    }

    IEnumerator PlayOutRoutine(CardUI card, Action onDone)
    {
        playingOut = true;
        var rt = card.Rect;
        var cg = card.GetComponent<CanvasGroup>();
        if (cg == null) cg = card.gameObject.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;

        card.transform.SetAsLastSibling();

        Vector2 p0 = rt.anchoredPosition;
        float t = 0f;
        const float rise = 0.18f;
        const float hold = 0.22f;
        const float fade = 0.22f;

        // ① 升到屏幕中央（参考分辨率 1920x1080，卡高 330，pivot 在底部）
        var topPos = new Vector2(0f, 380f);

        while (t < rise)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / rise);
            float e = 1f - Mathf.Pow(1f - k, 3f);
            rt.anchoredPosition = Vector2.Lerp(p0, topPos, e);
            float s = Mathf.Lerp(1.08f, 1.55f, e);
            rt.localScale = new Vector3(s, s, 1f);
            yield return null;
        }
        rt.anchoredPosition = topPos;
        rt.localScale = new Vector3(1.55f, 1.55f, 1f);

        // ② 停一下让人看清
        yield return new WaitForSeconds(hold);

        // ③ 淡出
        t = 0f;
        while (t < fade)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / fade);
            cg.alpha = 1f - k;
            float s = Mathf.Lerp(1.55f, 1.75f, k);
            rt.localScale = new Vector3(s, s, 1f);
            yield return null;
        }

        Destroy(card.gameObject);
        cards.Remove(card);
        playingOut = false;
        onDone?.Invoke();
    }

    // =====================================================================
    public static bool PointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    /// <summary>挂在每张卡上，负责悬停和点击</summary>
    public class CardPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public HandUI owner;
        public int index;

        public void OnPointerEnter(PointerEventData e) { owner.Hover(index, true); owner.OnCardHover?.Invoke(index); }
        public void OnPointerExit(PointerEventData e) { owner.Hover(index, false); }
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) owner.Click(index);
        }
    }
}
