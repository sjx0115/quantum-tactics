// HudUI.cs  —  棋局 HUD（行动点 / 血量 / 回合数 / 回合提示 / 主界面）
//
// 三块 Canvas：
//   StatsCanvas   (order 105)  棋盘左侧的行动点与血量面板 + 顶部回合数
//   BannerCanvas  (order 150)  回合开始/结束的提示横幅
//   MenuCanvas    (order 200)  主界面（标题 + Play）
//
// ⚠️ 运行时创建的 Text 没有字体，必须显式赋值 —— 否则一个字都不渲染。

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class HudUI : MonoBehaviour
{
    Font font;

    // 统计
    Text apValue, hpValue, turnLabel;
    Image apFill, hpFill;

    // 横幅
    CanvasGroup bannerGroup;
    Text bannerText;

    // 主界面
    CanvasGroup menuGroup;
    Image menuPanel;

    // 局内菜单（右上角图标 + 暂停面板）
    CanvasGroup pauseGroup;
    Image pausePanel;
    Button menuButton;
    Button endTurnButton;

    public Action OnPlay;
    public Action OnRestart;
    public Action OnBackToMenu;
    public Action OnEndTurn;

    public bool PauseVisible => pauseGroup != null && pauseGroup.alpha > 0.01f;

    const float PANEL_W = 190f;
    const float PANEL_H = 74f;

    static readonly Color C_AP = new Color(0.42f, 0.76f, 1.00f);
    static readonly Color C_HP = new Color(1.00f, 0.42f, 0.42f);

    // =====================================================================
    public void Init(Font fontOverride)
    {
        font = fontOverride != null ? fontOverride : ArtLibrary.UIFont();

        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            es.transform.SetParent(transform, false);
        }

        BuildStats();
        BuildBanner();
        BuildMenu();
        BuildCodex();
        BuildQuitConfirm();
        BuildGameOver();
        BuildToast();
        BuildCardInfo();
        BuildGameMenu();
        SetInGameMenuVisible(false);
    }

    RectTransform statsRoot;

    Canvas NewCanvas(string name, int order)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas),
                                typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform, false);

        var c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;

        var sc = go.GetComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920, 1080);
        sc.matchWidthOrHeight = 1f;

        return c;
    }

    Text MakeText(Transform parent, int size, FontStyle style, TextAnchor anchor, Color col)
    {
        var go = new GameObject("txt", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = col;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    Image MakeImage(Transform parent, Color col)
    {
        var go = new GameObject("img", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var i = go.GetComponent<Image>();
        i.color = col;
        i.raycastTarget = false;
        return i;
    }

    static void SetRect(RectTransform rt, Vector2 anchor, Vector2 pivot,
                        Vector2 anchoredPos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
    }

    /// <summary>造一个带文字的按钮（回调在创建时就挂好，不依赖 GetComponentInChildren）</summary>
    Button MakeButton(Transform parent, string label, Vector2 anchor, Vector2 pos, Vector2 size,
                      Color bg, int fontSize, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        var img = go.GetComponent<Image>();
        img.color = bg;

        SetRect(go.GetComponent<RectTransform>(), anchor, anchor, pos, size);

        var bt = go.GetComponent<Button>();
        var cb = bt.colors;
        cb.highlightedColor = new Color(Mathf.Min(1f, bg.r + 0.12f),
                                        Mathf.Min(1f, bg.g + 0.12f),
                                        Mathf.Min(1f, bg.b + 0.18f));
        cb.pressedColor = new Color(bg.r * 0.7f, bg.g * 0.7f, bg.b * 0.7f);
        bt.colors = cb;

        if (onClick != null) bt.onClick.AddListener(onClick);

        var t = MakeText(go.transform, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        SetRect(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(size.x - 10f, size.y - 6f));
        t.text = label;

        return bt;
    }

    // =====================================================================
    // 行动点 / 血量面板（棋盘左侧）
    // =====================================================================
    void BuildStats()
    {
        var c = NewCanvas("StatsCanvas", 105);
        var root = c.GetComponent<RectTransform>();
        statsRoot = root;          // 卡牌信息框也挂到这个画布上（它确定能显示）

        // 左侧中间：两个面板上下叠放
        float leftX = 40f;

        // ---- AP ----
        var apPanel = MakeImage(root, new Color(0.10f, 0.12f, 0.18f, 0.92f));
        SetRect(apPanel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 1f),
                new Vector2(leftX, 40f), new Vector2(PANEL_W, PANEL_H));

        var apIcon = MakeImage(apPanel.transform, C_AP);
        SetRect(apIcon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -10f), new Vector2(26f, 26f));

        var apLabel = MakeText(apPanel.transform, 20, FontStyle.Bold, TextAnchor.UpperLeft, C_AP);
        SetRect(apLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(46f, -10f), new Vector2(120f, 26f));
        apLabel.text = "AP";

        apValue = MakeText(apPanel.transform, 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        SetRect(apValue.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 16f), new Vector2(PANEL_W - 24f, 30f));
        apValue.text = "0/0";

        var apBg = MakeImage(apPanel.transform, new Color(0.06f, 0.07f, 0.10f, 1f));
        SetRect(apBg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 6f), new Vector2(PANEL_W - 24f, 8f));

        apFill = MakeImage(apPanel.transform, C_AP);
        SetRect(apFill.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(12f, 6f), new Vector2(PANEL_W - 24f, 8f));

        // ---- HP ----
        var hpPanel = MakeImage(root, new Color(0.16f, 0.10f, 0.11f, 0.92f));
        SetRect(hpPanel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 1f),
                new Vector2(leftX, 40f - PANEL_H - 12f), new Vector2(PANEL_W, PANEL_H));

        var hpIcon = MakeImage(hpPanel.transform, C_HP);
        SetRect(hpIcon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -10f), new Vector2(26f, 26f));

        var hpLabel = MakeText(hpPanel.transform, 20, FontStyle.Bold, TextAnchor.UpperLeft, C_HP);
        SetRect(hpLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(46f, -10f), new Vector2(120f, 26f));
        hpLabel.text = "HP";

        hpValue = MakeText(hpPanel.transform, 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        SetRect(hpValue.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 16f), new Vector2(PANEL_W - 24f, 30f));
        hpValue.text = "0/0";

        var hpBg = MakeImage(hpPanel.transform, new Color(0.08f, 0.05f, 0.06f, 1f));
        SetRect(hpBg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 6f), new Vector2(PANEL_W - 24f, 8f));

        hpFill = MakeImage(hpPanel.transform, C_HP);
        SetRect(hpFill.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(12f, 6f), new Vector2(PANEL_W - 24f, 8f));

        // ---- 回合数（棋盘上方居中） ----
        turnLabel = MakeText(root, 30, FontStyle.Bold, TextAnchor.UpperCenter, Color.white);
        SetRect(turnLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -24f), new Vector2(900f, 40f));
        turnLabel.text = "TURN 1";

    }

    public void SetStats(int ap, int apMax, int hp, int hpMax, int turn, string phase)
    {
        if (apValue != null)
        {
            apValue.text = ap + " / " + apMax;
            float f = apMax > 0 ? Mathf.Clamp01((float)ap / apMax) : 0f;
            var rt = apFill.rectTransform;
            rt.sizeDelta = new Vector2((PANEL_W - 24f) * f, 8f);
        }

        if (hpValue != null)
        {
            hpValue.text = hp + " / " + hpMax;
            float f = hpMax > 0 ? Mathf.Clamp01((float)hp / hpMax) : 0f;
            var rt = hpFill.rectTransform;
            rt.sizeDelta = new Vector2((PANEL_W - 24f) * f, 8f);
        }

        if (turnLabel != null) turnLabel.text = $"TURN {turn}   —   {phase}";
    }

    // =====================================================================
    // 回合横幅
    // =====================================================================
    void BuildBanner()
    {
        var c = NewCanvas("BannerCanvas", 150);
        var root = c.GetComponent<RectTransform>();

        var bg = MakeImage(root, new Color(0.05f, 0.05f, 0.08f, 0.86f));
        SetRect(bg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 120f), new Vector2(720f, 96f));

        bannerGroup = bg.gameObject.AddComponent<CanvasGroup>();
        bannerGroup.alpha = 0f;
        bannerGroup.blocksRaycasts = false;
        bannerGroup.interactable = false;

        bannerText = MakeText(bg.transform, 42, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        SetRect(bannerText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(700f, 90f));
        bannerText.text = "";
    }

    public void ShowBanner(string text, float seconds = 1.4f)
    {
        if (bannerGroup == null) return;
        StopCoroutine("BannerRoutine");
        StartCoroutine(BannerRoutine(text, seconds));
    }

    IEnumerator BannerRoutine(string text, float seconds)
    {
        bannerText.text = text;
        bannerGroup.alpha = 1f;
        yield return new WaitForSeconds(seconds);

        float t = 0f;
        while (t < 0.45f)
        {
            t += Time.deltaTime;
            bannerGroup.alpha = 1f - Mathf.Clamp01(t / 0.45f);
            yield return null;
        }
        bannerGroup.alpha = 0f;
    }

    // =====================================================================
    // 主界面
    // =====================================================================
    void BuildMenu()
    {
        var c = NewCanvas("MenuCanvas", 200);
        var root = c.GetComponent<RectTransform>();

        var panel = MakeImage(root, new Color(0.04f, 0.04f, 0.07f, 0.97f));
        panel.rectTransform.anchorMin = Vector2.zero;
        panel.rectTransform.anchorMax = Vector2.one;
        panel.rectTransform.offsetMin = Vector2.zero;
        panel.rectTransform.offsetMax = Vector2.zero;
        panel.raycastTarget = true;

        menuGroup = panel.gameObject.AddComponent<CanvasGroup>();
        menuPanel = panel;

        var title = MakeText(panel.transform, 72, FontStyle.Bold, TextAnchor.MiddleCenter,
                             new Color(0.85f, 0.88f, 1f));
        SetRect(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 210f), new Vector2(1200f, 110f));
        title.text = "QUANTUM TACTICS";

        // 主界面只留标题 + 三个按钮，不放说明性文案

        // ---- PLAY ----
        MakeButton(panel.transform, "PLAY", new Vector2(0.5f, 0.5f), new Vector2(0f, 20f),
                   new Vector2(300f, 76f), new Color(0.24f, 0.34f, 0.62f, 1f), 34,
                   () => { HideMenu(); OnPlay?.Invoke(); });

        // ---- CODEX ----
        MakeButton(panel.transform, "CODEX", new Vector2(0.5f, 0.5f), new Vector2(0f, -70f),
                   new Vector2(300f, 60f), new Color(0.20f, 0.28f, 0.30f, 1f), 26,
                   ShowCodex);

        // ---- QUIT ----
        MakeButton(panel.transform, "QUIT", new Vector2(0.5f, 0.5f), new Vector2(0f, -146f),
                   new Vector2(300f, 60f), new Color(0.34f, 0.18f, 0.20f, 1f), 26,
                   ShowConfirm);
    }

    // =====================================================================
    // 退出确认：一个在 QUIT / STAY 之间虚实闪烁的按钮
    //   点下去 → 50% 真的退出，50% 只是把窗口关掉
    // =====================================================================
    CanvasGroup confirmGroup;
    Image confirmPanel;
    Text confirmLabel;
    Button confirmButton;
    bool confirmActive;
    float confirmTimer;

    // 确认窗口的三个阶段：静息闪烁 → 快速乱闪 → 揭晓结果
    enum ConfirmPhase { Hidden, Idle, Flicker, Reveal }
    ConfirmPhase confirmPhase = ConfirmPhase.Hidden;
    bool pendingQuit;

    const float FLICKER_TIME = 1.15f;   // 乱闪时长
    const float REVEAL_TIME = 0.55f;    // 揭晓停留时长

    void BuildQuitConfirm()
    {
        var c = NewCanvas("QuitConfirmCanvas", 210);
        var root = c.GetComponent<RectTransform>();

        // 全屏遮罩
        var overlay = MakeImage(root, new Color(0.02f, 0.02f, 0.04f, 0.86f));
        overlay.rectTransform.anchorMin = Vector2.zero;
        overlay.rectTransform.anchorMax = Vector2.one;
        overlay.rectTransform.offsetMin = Vector2.zero;
        overlay.rectTransform.offsetMax = Vector2.zero;
        overlay.raycastTarget = true;
        confirmPanel = overlay;
        confirmGroup = overlay.gameObject.AddComponent<CanvasGroup>();

        // 小窗
        var win = MakeImage(overlay.transform, new Color(0.11f, 0.11f, 0.16f, 1f));
        SetRect(win.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(540f, 320f));

        var title = MakeText(win.transform, 32, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        SetRect(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 96f), new Vector2(500f, 48f));
        title.text = "Are you sure?";

        var sub = MakeText(win.transform, 18, FontStyle.Normal, TextAnchor.MiddleCenter,
                           new Color(0.62f, 0.66f, 0.78f));
        SetRect(sub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 50f), new Vector2(500f, 60f));
        sub.text = "The outcome is undetermined until you look at it.";

        // 唯一的按钮（文字每帧由 Update 改写）
        var btnGo = new GameObject("ConfirmBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(win.transform, false);
        var bimg = btnGo.GetComponent<Image>();
        bimg.color = new Color(0.26f, 0.22f, 0.34f, 1f);
        SetRect(btnGo.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -46f), new Vector2(320f, 80f));

        var bt = btnGo.GetComponent<Button>();
        var cb = bt.colors;
        cb.highlightedColor = new Color(0.36f, 0.32f, 0.48f);
        cb.pressedColor = new Color(0.18f, 0.16f, 0.26f);
        bt.colors = cb;
        bt.onClick.AddListener(OnConfirmClicked);
        confirmButton = bt;

        confirmLabel = MakeText(btnGo.transform, 34, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        SetRect(confirmLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(300f, 70f));
        confirmLabel.text = "QUIT";

        SetConfirm(false);
    }

    public void ShowConfirm() => SetConfirm(true);

    void SetConfirm(bool on)
    {
        confirmActive = on;
        confirmTimer = 0f;
        confirmPhase = on ? ConfirmPhase.Idle : ConfirmPhase.Hidden;

        if (confirmButton != null) confirmButton.interactable = on;
        if (confirmLabel != null)
        {
            confirmLabel.color = Color.white;
            confirmLabel.rectTransform.localScale = Vector3.one;
        }

        if (confirmGroup != null) confirmGroup.alpha = on ? 1f : 0f;
        if (confirmGroup != null) confirmGroup.blocksRaycasts = on;
        if (confirmPanel != null) confirmPanel.raycastTarget = on;
    }

    /// <summary>点下去：先不公布结果，进乱闪阶段</summary>
    void OnConfirmClicked()
    {
        if (confirmPhase != ConfirmPhase.Idle) return;   // 动画期间不响应重复点击

        // 结果现在就已经定下了，动画只是「测量过程」
        pendingQuit = UnityEngine.Random.value < 0.5f;

        confirmPhase = ConfirmPhase.Flicker;
        confirmTimer = 0f;
        if (confirmButton != null) confirmButton.interactable = false;
    }

    void Update()
    {
        UpdateToast();

        // 图鉴打开时：左右方向键翻页，ESC 关闭
        if (CodexVisible)
        {
            if (Input.GetKeyDown(KeyCode.LeftArrow)) CodexPrev();
            if (Input.GetKeyDown(KeyCode.RightArrow)) CodexNext();
            if (Input.GetKeyDown(KeyCode.Escape)) HideCodex();
        }

        if (!confirmActive || confirmLabel == null) return;

        confirmTimer += Time.deltaTime;

        switch (confirmPhase)
        {
            case ConfirmPhase.Idle:
            {
                // 静息：每 0.45 秒换字，透明度做正弦「虚实」
                const float HALF = 0.45f;
                float phase = confirmTimer % (HALF * 2f);
                float k = (phase % HALF) / HALF;
                confirmLabel.text = (phase < HALF) ? "QUIT" : "STAY";
                confirmLabel.color = new Color(1f, 1f, 1f, 1f - 0.62f * Mathf.Sin(k * Mathf.PI));
                break;
            }

            case ConfirmPhase.Flicker:
            {
                // 乱闪：每 45ms 换一次字，透明度乱跳，尺寸轻微抖动
                int tick = Mathf.FloorToInt(confirmTimer / 0.045f);
                confirmLabel.text = (tick % 2 == 0) ? "QUIT" : "STAY";

                // 用 tick 当种子做伪随机，保证可复现但看起来是乱的
                uint h = (uint)(tick * 2654435761u);
                float a = 0.15f + 0.85f * ((h >> 8) % 1000) / 1000f;
                float s = 0.92f + 0.16f * ((h >> 18) % 1000) / 1000f;

                confirmLabel.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                confirmLabel.rectTransform.localScale = new Vector3(s, s, 1f);

                if (confirmTimer >= FLICKER_TIME)
                {
                    confirmPhase = ConfirmPhase.Reveal;
                    confirmTimer = 0f;
                    confirmLabel.rectTransform.localScale = Vector3.one;
                    confirmLabel.text = pendingQuit ? "QUIT" : "STAY";
                    confirmLabel.color = pendingQuit
                        ? new Color(1f, 0.35f, 0.35f, 1f)     // 红：真的要退
                        : new Color(0.45f, 0.95f, 0.55f, 1f); // 绿：没事
                }
                break;
            }

            case ConfirmPhase.Reveal:
            {
                if (confirmTimer >= REVEAL_TIME)
                {
                    SetConfirm(false);
                    if (pendingQuit) QuitGame();
                }
                break;
            }
        }
    }

    /// <summary>退出游戏（编辑器里就停止 Play）</summary>
    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // =====================================================================
    // 局内菜单（右上角菜单图标 + 重新开始 / 返回主界面）
    // =====================================================================
    void BuildGameMenu()
    {
        var c = NewCanvas("GameMenuCanvas", 180);
        var root = c.GetComponent<RectTransform>();

        // 右上角：END TURN 在左，MENU 在右（都锚在右上角，参考分辨率 1920×1080）
        endTurnButton = MakeButton(root, "END TURN", new Vector2(1f, 1f), new Vector2(-144f, -24f),
                                   new Vector2(150f, 44f), new Color(0.22f, 0.34f, 0.24f, 0.96f), 19,
                                   () => OnEndTurn?.Invoke());

        menuButton = MakeButton(root, "MENU", new Vector2(1f, 1f), new Vector2(-24f, -24f),
                                new Vector2(108f, 44f), new Color(0.20f, 0.20f, 0.28f, 0.95f), 20,
                                () => SetPause(true));

        // 暂停面板（全屏遮罩 + 三个按钮）
        var overlay = MakeImage(root, new Color(0.03f, 0.03f, 0.05f, 0.82f));
        overlay.rectTransform.anchorMin = Vector2.zero;
        overlay.rectTransform.anchorMax = Vector2.one;
        overlay.rectTransform.offsetMin = Vector2.zero;
        overlay.rectTransform.offsetMax = Vector2.zero;
        overlay.raycastTarget = true;
        pausePanel = overlay;
        pauseGroup = overlay.gameObject.AddComponent<CanvasGroup>();

        var title = MakeText(overlay.transform, 40, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        SetRect(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 190f), new Vector2(600f, 60f));
        title.text = "PAUSED";

        MakeButton(overlay.transform, "RESUME", new Vector2(0.5f, 0.5f), new Vector2(0f, 80f),
                   new Vector2(320f, 72f), new Color(0.22f, 0.30f, 0.50f, 1f), 26,
                   () => SetPause(false));

        MakeButton(overlay.transform, "RESTART", new Vector2(0.5f, 0.5f), new Vector2(0f, -10f),
                   new Vector2(320f, 72f), new Color(0.30f, 0.26f, 0.16f, 1f), 26,
                   () => { SetPause(false); OnRestart?.Invoke(); });

        MakeButton(overlay.transform, "MAIN MENU", new Vector2(0.5f, 0.5f), new Vector2(0f, -100f),
                   new Vector2(320f, 72f), new Color(0.26f, 0.20f, 0.30f, 1f), 26,
                   () => { SetPause(false); OnBackToMenu?.Invoke(); });

        SetPause(false);
    }

    public void SetPause(bool on)
    {
        if (pauseGroup == null) return;
        pauseGroup.alpha = on ? 1f : 0f;
        pauseGroup.blocksRaycasts = on;
        if (pausePanel != null) pausePanel.raycastTarget = on;
    }

    // =====================================================================
    // 图鉴（翻页式：一个棋子或一张卡占一页，带书签快速跳转）
    // =====================================================================
    CanvasGroup codexGroup;
    Image codexPanel;
    Image codexIcon;
    Text codexName, codexTag, codexBody, codexPageLabel;
    int codexPage;

    int TotalCodexPages => UnitDef.All.Count + CardDef.All.Count;
    int CardStartPage => UnitDef.All.Count;

    static string ShapeText(AttackShape s)
    {
        switch (s)
        {
            case AttackShape.Forward1:
            case AttackShape.Forward1Demon: return "the one tile directly in front";
            case AttackShape.Forward1Wide: return "front-left and front-right (NOT straight ahead)";
            case AttackShape.Forward1x2: return "the row directly in front, spanning its full width";
            case AttackShape.Column: return "the whole column, but only the nearest target";
            case AttackShape.AnyTile: return "any tile on the board; the arrow lands next turn";
            case AttackShape.JumpOver: return "2 tiles ahead, plus 2 to each side";
            case AttackShape.Adjacent: return "the 4 neighbouring tiles";
        }
        return "-";
    }

    void BuildCodex()
    {
        var c = NewCanvas("CodexCanvas", 205);
        var root = c.GetComponent<RectTransform>();

        var panel = MakeImage(root, new Color(0.045f, 0.045f, 0.075f, 0.99f));
        panel.rectTransform.anchorMin = Vector2.zero;
        panel.rectTransform.anchorMax = Vector2.one;
        panel.rectTransform.offsetMin = Vector2.zero;
        panel.rectTransform.offsetMax = Vector2.zero;
        panel.raycastTarget = true;
        codexPanel = panel;
        codexGroup = panel.gameObject.AddComponent<CanvasGroup>();

        // ---- 页眉 ----
        var head = MakeText(panel.transform, 24, FontStyle.Bold, TextAnchor.MiddleCenter,
                            new Color(0.78f, 0.82f, 0.94f));
        SetRect(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -28f), new Vector2(600f, 30f));
        head.text = "CODEX";

        // ---- 书签：点一下直接跳到那一类的第一页 ----
        MakeButton(panel.transform, "PIECES", new Vector2(0f, 1f), new Vector2(140f, -70f),
                   new Vector2(180f, 46f), new Color(0.22f, 0.30f, 0.46f, 1f), 20,
                   () => CodexJump(0));

        MakeButton(panel.transform, "CARDS", new Vector2(0f, 1f), new Vector2(336f, -70f),
                   new Vector2(180f, 46f), new Color(0.38f, 0.31f, 0.18f, 1f), 20,
                   () => CodexJump(CardStartPage));

        // ---- 左边：图标框 ----
        var frame = MakeImage(panel.transform, new Color(0.10f, 0.10f, 0.15f, 1f));
        SetRect(frame.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(150f, -160f), new Vector2(280f, 280f));

        var iconGo = new GameObject("CodexIcon", typeof(RectTransform), typeof(Image));
        iconGo.transform.SetParent(frame.transform, false);
        codexIcon = iconGo.GetComponent<Image>();
        codexIcon.preserveAspect = true;
        codexIcon.raycastTarget = false;
        var ir = iconGo.GetComponent<RectTransform>();
        ir.anchorMin = Vector2.zero;
        ir.anchorMax = Vector2.one;
        ir.offsetMin = new Vector2(16f, 16f);
        ir.offsetMax = new Vector2(-16f, -16f);

        // ---- 右边：名字 / 分类 / 正文 ----
        codexName = MakeText(panel.transform, 42, FontStyle.Bold, TextAnchor.UpperLeft, Color.white);
        SetRect(codexName.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(480f, -160f), new Vector2(1100f, 52f));

        codexTag = MakeText(panel.transform, 21, FontStyle.Italic, TextAnchor.UpperLeft,
                            new Color(0.62f, 0.68f, 0.84f));
        SetRect(codexTag.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(482f, -218f), new Vector2(1100f, 28f));

        codexBody = MakeText(panel.transform, 21, FontStyle.Normal, TextAnchor.UpperLeft,
                             new Color(0.86f, 0.88f, 0.95f));
        SetRect(codexBody.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(482f, -266f), new Vector2(1080f, 520f));
        codexBody.verticalOverflow = VerticalWrapMode.Overflow;

        // ---- 底部：翻页 ----
        MakeButton(panel.transform, "<", new Vector2(0.5f, 0f), new Vector2(-300f, 58f),
                   new Vector2(88f, 58f), new Color(0.20f, 0.22f, 0.30f, 1f), 30, CodexPrev);

        MakeButton(panel.transform, ">", new Vector2(0.5f, 0f), new Vector2(300f, 58f),
                   new Vector2(88f, 58f), new Color(0.20f, 0.22f, 0.30f, 1f), 30, CodexNext);

        codexPageLabel = MakeText(panel.transform, 20, FontStyle.Normal, TextAnchor.MiddleCenter,
                                  new Color(0.70f, 0.74f, 0.86f));
        SetRect(codexPageLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 64f), new Vector2(360f, 40f));

        MakeButton(panel.transform, "BACK", new Vector2(0.5f, 0f), new Vector2(0f, 58f),
                   new Vector2(180f, 54f), new Color(0.24f, 0.26f, 0.34f, 1f), 22, HideCodex);

        codexPage = 0;
        RenderCodexPage();

        HideCodex();      // ★ 开局必须是关着的
    }

    void RenderCodexPage()
    {
        int n = TotalCodexPages;
        if (n <= 0) return;

        codexPage = Mathf.Clamp(codexPage, 0, n - 1);
        codexPageLabel.text = $"page {codexPage + 1} / {n}";

        if (codexPage < UnitDef.All.Count)
        {
            var d = UnitDef.All[codexPage];

            var spr = ArtLibrary.Unit(Team.Player, d.Kind);
            codexIcon.sprite = spr;
            codexIcon.color = spr != null ? Color.white : new Color(0.45f, 0.45f, 0.58f, 1f);

            codexName.text = d.NameEN;

            string tag = d.IsFlag ? "FLAG"
                       : d.Power <= 3 ? "cheap melee"
                       : d.Power <= 6 ? "mid"
                       : "heavy";
            codexTag.text = tag + "     power " + d.Power;

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("HP            " + d.Hp);
            sb.AppendLine("Damage        " + d.Damage);
            sb.AppendLine("Move range    " + d.MoveRange);
            sb.AppendLine("Move cost     " + d.MoveCost + " AP");
            sb.AppendLine("Attack cost   " + d.AttackCost + " AP");
            sb.AppendLine("Body size     " + d.BodyW + " x " + d.BodyH + " tiles");
            sb.AppendLine();
            sb.AppendLine(d.Damage <= 0 ? "Attack:  none" : "Attack:  " + ShapeText(d.Shape));
            sb.AppendLine();

            if (d.IsFlag)
                sb.AppendLine("Cannot move, cannot attack. Vanishes on its own after 7 turns;");
            if (d.IsFlag)
                sb.AppendLine("if an enemy destroys it instead, you lose HP.");
            if (d.CanSwap)
                sb.AppendLine("May swap places with any friendly unit (this uses its move).");
            if (d.Kind == UnitKind.Assassin)
                sb.AppendLine("May teleport to the tile behind any unit within +/-2 columns,\n" +
                              "and hits that unit in the same action (1 AP total).");
            if (d.Kind == UnitKind.Archer)
                sb.AppendLine("Its arrow does NOT land immediately - it lands at the start\n" +
                              "of the next turn. A ring marks the target tile.");
            if (d.Kind == UnitKind.Cannon)
                sb.AppendLine("Hits only the nearest target in its column, even though\n" +
                              "the whole column is shown as its range.");

            codexBody.text = sb.ToString();
        }
        else
        {
            var cd = CardDef.All[codexPage - UnitDef.All.Count];

            var spr = ArtLibrary.Card(cd.Kind);
            codexIcon.sprite = spr;
            codexIcon.color = spr != null ? Color.white : new Color(0.40f, 0.45f, 0.62f, 1f);

            codexName.text = cd.NameEN;

            int total = 0;
            foreach (var x in CardDef.All) total += Mathf.Max(0, x.Weight);
            float pct = total > 0 ? 100f * Mathf.Max(0, cd.Weight) / total : 0f;
            codexTag.text = $"quantum card     {pct:0.#}% of all draws";

            codexBody.text = cd.DescEN;
        }
    }

    void CodexPrev()
    {
        if (TotalCodexPages <= 0) return;
        codexPage = (codexPage - 1 + TotalCodexPages) % TotalCodexPages;
        RenderCodexPage();
    }

    void CodexNext()
    {
        if (TotalCodexPages <= 0) return;
        codexPage = (codexPage + 1) % TotalCodexPages;
        RenderCodexPage();
    }

    void CodexJump(int page)
    {
        codexPage = Mathf.Clamp(page, 0, Mathf.Max(0, TotalCodexPages - 1));
        RenderCodexPage();
    }

    public void ShowCodex()
    {
        codexPage = 0;
        RenderCodexPage();
        if (codexGroup != null) codexGroup.alpha = 1f;
        if (codexGroup != null) codexGroup.blocksRaycasts = true;
        if (codexPanel != null) codexPanel.raycastTarget = true;
    }

    public void HideCodex()
    {
        if (codexGroup != null) codexGroup.alpha = 0f;
        if (codexGroup != null) codexGroup.blocksRaycasts = false;
        if (codexPanel != null) codexPanel.raycastTarget = false;
    }

    bool CodexVisible => codexGroup != null && codexGroup.alpha > 0.01f;

    // =====================================================================
    // 游戏结束窗口
    // =====================================================================
    CanvasGroup gameOverGroup;
    Image gameOverPanel;
    Text gameOverReason;

    void BuildGameOver()
    {
        var c = NewCanvas("GameOverCanvas", 215);
        var root = c.GetComponent<RectTransform>();

        var overlay = MakeImage(root, new Color(0.03f, 0.02f, 0.04f, 0.90f));
        overlay.rectTransform.anchorMin = Vector2.zero;
        overlay.rectTransform.anchorMax = Vector2.one;
        overlay.rectTransform.offsetMin = Vector2.zero;
        overlay.rectTransform.offsetMax = Vector2.zero;
        overlay.raycastTarget = true;
        gameOverPanel = overlay;
        gameOverGroup = overlay.gameObject.AddComponent<CanvasGroup>();

        // 窗口
        var win = MakeImage(overlay.transform, new Color(0.11f, 0.09f, 0.13f, 1f));
        SetRect(win.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(640f, 380f));

        var title = MakeText(win.transform, 48, FontStyle.Bold, TextAnchor.MiddleCenter,
                             new Color(1f, 0.42f, 0.42f));
        SetRect(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 116f), new Vector2(600f, 60f));
        title.text = "GAME OVER";

        gameOverReason = MakeText(win.transform, 21, FontStyle.Normal, TextAnchor.MiddleCenter,
                                  new Color(0.72f, 0.74f, 0.86f));
        SetRect(gameOverReason.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 52f), new Vector2(580f, 60f));
        gameOverReason.text = "";

        MakeButton(win.transform, "PLAY AGAIN", new Vector2(0.5f, 0.5f), new Vector2(0f, -42f),
                   new Vector2(340f, 72f), new Color(0.22f, 0.32f, 0.56f, 1f), 26,
                   () => { HideGameOver(); OnRestart?.Invoke(); });

        MakeButton(win.transform, "MAIN MENU", new Vector2(0.5f, 0.5f), new Vector2(0f, -128f),
                   new Vector2(340f, 64f), new Color(0.26f, 0.22f, 0.32f, 1f), 24,
                   () => { HideGameOver(); OnBackToMenu?.Invoke(); });

        HideGameOver();
    }

    public void ShowGameOver(string reason)
    {
        if (gameOverReason != null) gameOverReason.text = reason ?? "";
        if (gameOverGroup != null) gameOverGroup.alpha = 1f;
        if (gameOverGroup != null) gameOverGroup.blocksRaycasts = true;
        if (gameOverPanel != null) gameOverPanel.raycastTarget = true;
    }

    public void HideGameOver()
    {
        if (gameOverGroup != null) gameOverGroup.alpha = 0f;
        if (gameOverGroup != null) gameOverGroup.blocksRaycasts = false;
        if (gameOverPanel != null) gameOverPanel.raycastTarget = false;
    }


    // =====================================================================
    // 居中提示（几秒后自动消失）
    // =====================================================================
    CanvasGroup toastGroup;
    Image toastBg;
    Text toastText;
    float toastTimer;

    void BuildToast()
    {
        var c = NewCanvas("ToastCanvas", 190);
        var root = c.GetComponent<RectTransform>();

        var bg = MakeImage(root, new Color(0.07f, 0.07f, 0.11f, 0.94f));
        SetRect(bg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 150f), new Vector2(880f, 76f));
        bg.raycastTarget = false;
        toastBg = bg;
        toastGroup = bg.gameObject.AddComponent<CanvasGroup>();
        toastGroup.blocksRaycasts = false;

        toastText = MakeText(bg.transform, 27, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        SetRect(toastText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(840f, 64f));

        toastGroup.alpha = 0f;
    }

    /// <summary>屏幕中间弹一句提示，几秒后自动消失</summary>
    public void Toast(string s, float seconds = 2.4f)
    {
        if (toastText == null) return;

        if (string.IsNullOrEmpty(s)) { toastTimer = 0f; toastGroup.alpha = 0f; return; }

        toastText.text = s;

        // 框宽跟着文字长度自适应
        float w = Mathf.Clamp(toastText.preferredWidth + 70f, 340f, 1180f);
        toastBg.rectTransform.sizeDelta = new Vector2(w, 76f);
        toastText.rectTransform.sizeDelta = new Vector2(w - 40f, 64f);

        toastTimer = Mathf.Max(0.4f, seconds);
        toastGroup.alpha = 1f;
    }

    void UpdateToast()
    {
        if (toastTimer <= 0f) return;
        toastTimer -= Time.deltaTime;
        if (toastTimer <= 0f && toastGroup != null) toastGroup.alpha = 0f;
    }

    // =====================================================================
    // 左上角：当前选中量子卡的说明
    // =====================================================================
    CanvasGroup cardInfoGroup;
    Image cardInfoBg;
    Text cardInfoTitle;
    Text cardInfoBody;

    void BuildCardInfo()
    {
        // ★ 挂在 StatsCanvas 上 —— 那个画布确定能渲染（AP/血量面板就在上面）
        var root = statsRoot != null
            ? statsRoot
            : NewCanvas("CardInfoCanvas", 175).GetComponent<RectTransform>();

        var bg = MakeImage(root, new Color(0.14f, 0.11f, 0.24f, 0.97f));
        SetRect(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -24f), new Vector2(470f, 250f));
        bg.raycastTarget = false;
        cardInfoBg = bg;
        cardInfoGroup = bg.gameObject.AddComponent<CanvasGroup>();
        cardInfoGroup.blocksRaycasts = false;

        cardInfoTitle = MakeText(bg.transform, 24, FontStyle.Bold, TextAnchor.UpperLeft,
                                 new Color(0.95f, 0.90f, 0.62f));
        SetRect(cardInfoTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -14f), new Vector2(424f, 34f));

        cardInfoBody = MakeText(bg.transform, 17, FontStyle.Normal, TextAnchor.UpperLeft,
                                new Color(0.84f, 0.86f, 0.94f));
        SetRect(cardInfoBody.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -52f), new Vector2(434f, 188f));
        cardInfoBody.verticalOverflow = VerticalWrapMode.Overflow;

        cardInfoGroup.alpha = 0f;
    }

    /// <summary>往信息框里写内容</summary>
    public void SetInfo(string title, string body)
    {
        if (cardInfoGroup == null) return;
        cardInfoTitle.text = title ?? "";
        cardInfoBody.text = body ?? "";
        cardInfoGroup.alpha = 1f;
    }

    public void HideInfo()
    {
        if (cardInfoGroup != null) cardInfoGroup.alpha = 0f;
    }

    /// <summary>棋盘上选中的棋子：显示它的完整信息</summary>
    public void SetUnitInfo(Unit u)
    {
        if (u == null) { HideInfo(); return; }

        var d = UnitDef.Get(u.Type);
        bool mine = u.Team == Team.Player;

        var sb = new System.Text.StringBuilder();

        sb.Append(mine ? "YOUR PIECE" : "ENEMY PIECE");
        if (!u.Q.IsCollapsed && u.Q.KindCount > 1) sb.Append("    (superposed)");
        else sb.Append("    (definite)");
        sb.Append("\n\n");

        // 血量
        int lo, hi;
        if (u.Team == Team.Enemy)
        {
            lo = u.EnemyHpMin;
            hi = u.EnemyHpMax;
        }
        else
        {
            lo = u.HpWorst;
            hi = u.HpBest;
        }
        sb.Append("HP  ").Append(lo == hi ? lo.ToString() : lo + " - " + hi).Append("\n");

        sb.Append("DMG  ").Append(d.Damage).Append("      MOVE  ").Append(d.MoveRange).Append("\n");
        sb.Append("Cost  move ").Append(d.MoveCost).Append(" AP   attack ").Append(d.AttackCost).Append(" AP\n\n");

        if (d.IsFlag)
            sb.Append("A flag: cannot move or attack.\n");
        else if (d.Damage > 0)
            sb.Append("Hits: ").Append(ShapeText(d.Shape)).Append("\n");

        if (u.TurnsLeft >= 0)
            sb.Append("Flag turns left: ").Append(u.TurnsLeft).Append("\n");

        // 兵种概率
        if (u.Q != null && !u.Q.IsCollapsed && u.Q.KindCount > 1)
        {
            sb.Append("\n");
            foreach (var k in u.Q.Kinds)
                sb.Append(UnitDef.Get(k).NameEN).Append(" ")
                  .Append(Mathf.RoundToInt(u.Q.WeightOf(k) * 100f)).Append("%    ");
        }

        if (u.Entangled != null) sb.Append("\n\nEntangled with another unit.");

        SetInfo(d.NameEN, sb.ToString());
    }

    /// <summary>选中的是量子卡时，左上角显示它的说明</summary>
    public void SetCardInfo(int index, List<HandItem> hand)
    {
        if (cardInfoGroup == null) return;

        bool show = hand != null && index >= 0 && index < hand.Count;
        if (!show) { cardInfoGroup.alpha = 0f; return; }

        var item = hand[index];

        if (item.Type == HandType.Card)
        {
            var cd = CardDef.Get(item.Card);
            cardInfoTitle.text = cd.NameEN;
            cardInfoBody.text =
                "QUANTUM CARD    -    Cost 1 AP\n\n" +
                cd.DescEN + "\n\n" +
                "Click a target to preview its range.";
        }
        else
        {
            // 棋子（我方或敌方）
            bool mine = item.Type == HandType.PlayerUnit;
            string tag = mine ? "YOUR PIECE" : "ENEMY PIECE";

            string mix = "";
            if (item.Q != null)
            {
                if (!item.Q.IsCollapsed && item.Q.KindCount > 1)
                {
                    var sb = new System.Text.StringBuilder();
                    foreach (var k in item.Q.Kinds)
                        sb.Append(UnitDef.Get(k).NameEN).Append(" ")
                          .Append(Mathf.RoundToInt(item.Q.WeightOf(k) * 100f)).Append("%   ");
                    mix = sb.ToString().Trim();
                }
                else if (item.Q.IsCollapsed)
                {
                    mix = "Already definite: " + UnitDef.Get(item.Q.CollapsedKind).NameEN;
                }
            }

            // 基础数值取最可能的那个类型
            var head = UnitDef.Get(item.Q != null ? item.Q.MostLikely() : UnitKind.Pike);
            cardInfoTitle.text = head.NameEN;

            var body = new System.Text.StringBuilder();
            body.Append(tag).Append("    HP ").Append(head.Hp)
                .Append("    DMG ").Append(head.Damage)
                .Append("    MOVE ").Append(head.MoveRange).Append("\n\n");

            if (!string.IsNullOrEmpty(mix))
                body.Append(mix).Append("\n\n");

            if (head.IsFlag)
                body.Append("It vanishes on its own after 7 turns; if an enemy\n" +
                            "destroys it first, you lose HP.\n\n");
            else if (head.Damage > 0)
                body.Append("Hits: ").Append(ShapeText(head.Shape)).Append("\n\n");

            if (head.IsFlag)
                body.Append("You must deploy the flag before ending the turn.");
            else if (mine)
                body.Append("Click a highlighted tile to deploy it.");
            else
                body.Append("Deploying this enemy piece is an obligation, not an attack -\n");
            if (!mine)
                body.Append("but if you leave it in hand too long you lose HP.");

            cardInfoBody.text = body.ToString();
        }

        cardInfoGroup.alpha = 1f;
    }

    /// <summary>主菜单/局内菜单按钮的显隐</summary>
    public void SetInGameMenuVisible(bool on)
    {
        if (menuButton != null) menuButton.gameObject.SetActive(on);
        if (endTurnButton != null) endTurnButton.gameObject.SetActive(on);
        if (!on) SetPause(false);
    }

    /// <summary>敌方回合 / 游戏结束时把 END TURN 变灰</summary>
    public void SetEndTurnEnabled(bool on)
    {
        if (endTurnButton != null) endTurnButton.interactable = on;
    }

    public void HideMenu()
    {
        if (menuGroup != null) menuGroup.alpha = 0f;
        // ⚠️ 只把 alpha 调 0 是不够的：那张全屏 Image 仍然会吃掉所有射线，
        //    棋盘就点不动了。必须同时关掉射线检测。
        if (menuGroup != null) menuGroup.blocksRaycasts = false;
        if (menuPanel != null) menuPanel.raycastTarget = false;
    }

    public void ShowMenu()
    {
        if (menuGroup != null) menuGroup.alpha = 1f;
        if (menuGroup != null) menuGroup.blocksRaycasts = true;
        if (menuPanel != null) menuPanel.raycastTarget = true;
    }
}
