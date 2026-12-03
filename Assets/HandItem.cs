// HandItem.cs  —  手牌里的一张牌
//
// 四类：量子卡 / 我方棋子 / 敌方棋子 / 旗帜
// 每个类别有自己的颜色，手牌区里同类排在一起（排序在 GameManager.SortHand）。

using UnityEngine;

public enum HandCategory
{
    Card = 0,        // 量子卡
    PlayerUnit = 1,  // 我方棋子
    EnemyUnit = 2,   // 敌方棋子
    Flag = 3         // 旗帜
}

public class HandItem
{
    public HandType Type;
    public QuantumState Q;       // PlayerUnit / EnemyUnit 用
    public CardKind Card;        // Card 用
    public int TurnsHeld;        // 只在手牌里待了几个回合（EnemyUnit 用来判超时）

    public static HandItem PlayerUnit(QuantumState q)
        => new HandItem { Type = HandType.PlayerUnit, Q = q };

    public static HandItem EnemyUnit(QuantumState q)
        => new HandItem { Type = HandType.EnemyUnit, Q = q };

    public static HandItem FromCard(CardKind c)
        => new HandItem { Type = HandType.Card, Card = c };

    /// <summary>这张牌属于哪一类（决定颜色和排序位置）</summary>
    public HandCategory Category()
    {
        if (Type == HandType.Card) return HandCategory.Card;
        if (Type == HandType.EnemyUnit) return HandCategory.EnemyUnit;
        if (Q != null && Q.IsCollapsed && Q.CollapsedKind == UnitKind.Flag) return HandCategory.Flag;
        return HandCategory.PlayerUnit;
    }

    /// <summary>每个类别一个固定颜色</summary>
    public static Color ColorOf(HandCategory c)
    {
        switch (c)
        {
            case HandCategory.Card:       return new Color(0.98f, 0.82f, 0.36f);  // 金
            case HandCategory.PlayerUnit: return new Color(0.48f, 0.70f, 1.00f);  // 蓝
            case HandCategory.EnemyUnit:  return new Color(1.00f, 0.50f, 0.48f);  // 红
            default:                      return new Color(0.80f, 0.52f, 0.98f);  // 紫
        }
    }

    public string Label()
    {
        switch (Type)
        {
            case HandType.PlayerUnit: return "Ally\n" + Q;
            case HandType.EnemyUnit:  return "Enemy\n" + Q + "\n(" + TurnsHeld + ")";
            default:                  return "Card\n" + CardDef.Get(Card).NameEN;
        }
    }

    public Color Tint(bool selected)
    {
        var c = ColorOf(Category());
        if (selected) return new Color(Mathf.Min(1f, c.r + 0.18f),
                                       Mathf.Min(1f, c.g + 0.18f),
                                       Mathf.Min(1f, c.b + 0.18f));
        return c;
    }
}
