// CardUI.cs  —  一张手牌的样子（嵌入式卡面）
//
// 布局（自上而下）：
//   ┌──────────────┐
//   │              │  卡面图（Image，按原图比例塞进上半部）
//   │   card art   │
//   ├──────────────┤
//   │  标题（牌名）  │  Text
//   │  效果说明      │  Text（自动换行）
//   └──────────────┘
//
// 牌面外观遵循王哲浩的方案：画嵌在上面，效果文字写在下面。
//
// ⚠️ 中文字体：`Text` 默认是 Arial，显示不了中文。
//    把任意中文 TTF 放到 Assets/Resources/Fonts/ui.ttf 即可自动使用；
//    也可以在 HandUI 的 Inspector 里直接指定 uiFont。

using UnityEngine;
using UnityEngine.UI;

public class CardUI : MonoBehaviour
{
    public const float W = 240f;
    public const float H = 330f;
    public const float ART_H = 150f;

    public int Index;
    public RectTransform Rect;

    Image bg, border, art;
    Text title, desc;
    CanvasGroup group;
    public Color categoryColor = Color.white;

    public static CardUI Build(Transform parent, HandItem item, Font font)
    {
        var root = new GameObject("Card", typeof(RectTransform));
        root.transform.SetParent(parent, false);

        var ui = root.AddComponent<CardUI>();
        ui.Rect = root.GetComponent<RectTransform>();
        ui.Rect.sizeDelta = new Vector2(W, H);
        ui.Rect.anchorMin = ui.Rect.anchorMax = new Vector2(0.5f, 0f);
        ui.Rect.pivot = new Vector2(0.5f, 0f);

        ui.group = root.AddComponent<CanvasGroup>();

        // 外框（比内容大 4px）
        var bgGo = new GameObject("bg", typeof(RectTransform), typeof(Image));
        bgGo.transform.SetParent(root.transform, false);
        ui.bg = bgGo.GetComponent<Image>();
        ui.bg.color = new Color(0.10f, 0.09f, 0.14f, 0.98f);
        ui.bg.raycastTarget = true;
        var br = bgGo.GetComponent<RectTransform>();
        br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one;
        br.offsetMin = new Vector2(-4, -4); br.offsetMax = new Vector2(4, 4);

        // 内底：按类别上色（量子卡 / 我方 / 敌方 / 旗帜）
        var inner = new GameObject("inner", typeof(RectTransform), typeof(Image));
        inner.transform.SetParent(root.transform, false);
        ui.border = inner.GetComponent<Image>();

        Color cat = HandItem.ColorOf(item.Category());
        ui.border.color = new Color(cat.r * 0.24f + 0.06f,
                                    cat.g * 0.24f + 0.06f,
                                    cat.b * 0.24f + 0.08f, 1f);
        ui.categoryColor = cat;

        var ir = inner.GetComponent<RectTransform>();
        ir.anchorMin = Vector2.zero; ir.anchorMax = Vector2.one;
        ir.offsetMin = Vector2.zero; ir.offsetMax = Vector2.zero;

        // 卡面
        var artGo = new GameObject("art", typeof(RectTransform), typeof(Image));
        artGo.transform.SetParent(root.transform, false);
        ui.art = artGo.GetComponent<Image>();
        ui.art.preserveAspect = true;
        ui.art.raycastTarget = false;
        var ar = artGo.GetComponent<RectTransform>();
        ar.anchorMin = new Vector2(0f, 1f);
        ar.anchorMax = new Vector2(1f, 1f);
        ar.pivot = new Vector2(0.5f, 1f);
        ar.offsetMin = new Vector2(8, -ART_H - 8);
        ar.offsetMax = new Vector2(-8, -8);

        // 标题
        ui.title = MakeText(root.transform, font, 15, FontStyle.Bold, TextAnchor.MiddleCenter);
        var tr = ui.title.rectTransform;
        tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f);
        tr.pivot = new Vector2(0.5f, 1f);
        tr.offsetMin = new Vector2(8, -ART_H - 8 - 34);
        tr.offsetMax = new Vector2(-8, -ART_H - 8);

        // 说明
        ui.desc = MakeText(root.transform, font, 12, FontStyle.Normal, TextAnchor.UpperCenter);
        var dr = ui.desc.rectTransform;
        dr.anchorMin = Vector2.zero; dr.anchorMax = Vector2.one;
        dr.offsetMin = new Vector2(10, 10);
        dr.offsetMax = new Vector2(-10, -(ART_H + 8 + 34 + 6));

        // 宁可溢出也不要被裁掉（Truncate 会静默丢弃后面的行）
        ui.desc.verticalOverflow = VerticalWrapMode.Overflow;

        ui.Apply(item);
        return ui;
    }

    static Text MakeText(Transform parent, Font font, int size, FontStyle style, TextAnchor anchor)
    {
        var go = new GameObject("txt", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();

        // ⚠️ 关键：运行时创建的 Text 没有字体，必须显式赋一个，否则不渲染
        t.font = font != null ? font : ArtLibrary.UIFont();

        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = Color.white;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>把一张手牌的内容刷到这张卡上</summary>
    public void Apply(HandItem item)
    {
        switch (item.Type)
        {
            case HandType.Card:
            {
                var def = CardDef.Get(item.Card);
                var spr = ArtLibrary.Card(item.Card);
                art.sprite = spr;
                art.enabled = true;
                art.color = spr != null ? Color.white : new Color(0.35f, 0.42f, 0.75f, 1f);
                title.text = def.NameEN;
                desc.text = def.DescEN;
                break;
            }
            case HandType.PlayerUnit:
            {
                var kind = item.Q.IsCollapsed ? item.Q.CollapsedKind : item.Q.MostLikely();
                var spr = ArtLibrary.Unit(Team.Player, kind);
                art.sprite = spr;
                art.enabled = true;
                art.color = spr != null ? Color.white : new Color(0.55f, 0.55f, 0.85f, 1f);
                title.text = UnitDef.Get(kind).NameEN;
                desc.text = DescribeUnit(kind);
                break;
            }
            default:
            {
                // 敌方：叠加态 → 图标做透明渐变，并在文字里列出具体概率
                UnitKind top = item.Q.MostLikely();
                UnitKind second = UnitKind.None;
                foreach (var k in item.Q.Kinds) if (k != top) { second = k; break; }

                var sa = ArtLibrary.Unit(Team.Enemy, top);
                var sb = second != UnitKind.None ? ArtLibrary.Unit(Team.Enemy, second) : null;

                art.enabled = true;

                if (sa != null && sb != null && !item.Q.IsCollapsed && item.Q.KindCount > 1)
                {
                    var f = art.gameObject.AddComponent<IconFader>();
                    f.Bind(sa, sb, 0.9f);
                    title.text = UnitDef.Get(top).NameEN + " / " + UnitDef.Get(second).NameEN;
                }
                else
                {
                    art.sprite = sa;
                    art.color = sa != null ? Color.white : new Color(0.85f, 0.45f, 0.45f, 1f);
                    title.text = "Enemy - " + UnitDef.Get(top).NameEN;
                }

                desc.text = item.Q.Describe()
                            + $"\n\nheld {item.TurnsHeld} turn(s)";
                break;
            }
        }
    }

    static string DescribeUnit(UnitKind k)
    {
        var d = UnitDef.Get(k);
        string move = d.MoveRange <= 0 ? "immobile" : $"move {d.MoveRange}";
        string atk = d.Damage <= 0 ? "no attack" : $"dmg {d.Damage}";
        return $"HP {d.Hp}\n{atk}\n{move}";
    }

    public void SetAlpha(float a)
    {
        if (group != null) group.alpha = a;
    }

    public void SetScale(float s)
    {
        Rect.localScale = new Vector3(s, s, 1f);
    }
}
