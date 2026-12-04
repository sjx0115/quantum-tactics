// UnitDef.cs  —  兵种与卡牌的数据表（全英文）
//
// 数值都在这里，不用动逻辑。
// 攻击形状用 AttackShape 描述，具体偏移由 AttackOffsets() 按朝向算。

using System.Collections.Generic;
using UnityEngine;

public enum AttackShape
{
    Forward1,        // the tile directly in front
    Forward1Wide,    // front-left + front-right
    Forward1x2,      // one row in front, spanning the unit's width
    Column,          // the whole column in front -- CANNON: only the nearest target
    AnyTile,         // any tile on the board -- ARCHER
    JumpOver,        // the tile jumped over + the two beside the landing spot
    Adjacent,        // the four neighbours
    Forward1Demon    // the tile directly in front (demon)
}

[System.Serializable]
public class UnitDef
{
    public UnitKind Kind;
    public string NameEN;
    public string Abbr;        // 1-2 chars for the world-space label

    public int MoveRange;
    public int Hp;
    public int Damage;
    public bool Piercing;      // 未使用（火炮现在打最近目标）
    public AttackShape Shape;
    public bool IsFlag;        // flag: cannot move, cannot attack
    public bool CanSwap;       // demon: may swap with a friendly unit

    /// <summary>移动消耗多少行动点</summary>
    public int MoveCost;
    /// <summary>攻击消耗多少行动点</summary>
    public int AttackCost;

    /// <summary>粗略强度排序（越大越强）。用于一强一弱配对和退相干。</summary>
    public int Power;
    /// <summary>廉价近战：存活太久会开始退相干</summary>
    public bool Cheap;

    /// <summary>体型宽度（占几格）。盾兵 = 2。</summary>
    public int BodyW = 1;
    /// <summary>体型高度</summary>
    public int BodyH = 1;

    public static readonly List<UnitDef> All = new List<UnitDef>
    {
        //                              HP  DMG  MOVE  ATK  MOV  POWER  CHEAP
        new UnitDef { Kind = UnitKind.Pike,     NameEN = "Pike",     Abbr = "P",
                      MoveRange = 1, Hp = 7,  Damage = 3,  Shape = AttackShape.Forward1,
                      AttackCost = 0, MoveCost = 0, Power = 1, Cheap = true },
        new UnitDef { Kind = UnitKind.Cleave,   NameEN = "Cleave",   Abbr = "C",
                      MoveRange = 1, Hp = 7,  Damage = 3,  Shape = AttackShape.Forward1Wide,
                      AttackCost = 0, MoveCost = 0, Power = 2, Cheap = true },
        new UnitDef { Kind = UnitKind.Shield,   NameEN = "Shield",   Abbr = "S",
                      MoveRange = 1, Hp = 15, Damage = 2,  Shape = AttackShape.Forward1x2,
                      AttackCost = 0, MoveCost = 1, Power = 3, Cheap = true,
                      BodyW = 2, BodyH = 1 },
        new UnitDef { Kind = UnitKind.Cannon,   NameEN = "Cannon",   Abbr = "K",
                      MoveRange = 0, Hp = 15, Damage = 7,  Shape = AttackShape.Column,
                      AttackCost = 2, MoveCost = 0, Power = 4 },
        new UnitDef { Kind = UnitKind.Archer,   NameEN = "Archer",   Abbr = "A",
                      MoveRange = 1, Hp = 6,  Damage = 6,  Shape = AttackShape.AnyTile,
                      AttackCost = 3, MoveCost = 1, Power = 5 },
        new UnitDef { Kind = UnitKind.Rider,    NameEN = "Rider",    Abbr = "R",
                      MoveRange = 2, Hp = 5,  Damage = 4,  Shape = AttackShape.JumpOver,
                      AttackCost = 0, MoveCost = 2, Power = 6 },
        new UnitDef { Kind = UnitKind.Assassin, NameEN = "Assassin", Abbr = "X",
                      MoveRange = 3, Hp = 7,  Damage = 5,  Shape = AttackShape.Adjacent,
                      AttackCost = 1, MoveCost = 1, Power = 7 },
        new UnitDef { Kind = UnitKind.Demon,    NameEN = "Demon",    Abbr = "D",
                      MoveRange = 0, Hp = 2,  Damage = 8,  Shape = AttackShape.Forward1Demon,
                      AttackCost = 1, MoveCost = 0, Power = 8, CanSwap = true },
        new UnitDef { Kind = UnitKind.Flag,     NameEN = "Flag",     Abbr = "F",
                      MoveRange = 0, Hp = 7,  Damage = 0,  Shape = AttackShape.AnyTile,
                      AttackCost = 0, MoveCost = 0, Power = 0, IsFlag = true },
    };

    public static UnitDef Get(UnitKind k)
    {
        for (int i = 0; i < All.Count; i++) if (All[i].Kind == k) return All[i];
        return All[0];
    }

    public static string Short(UnitKind k)
    {
        if (k == UnitKind.None) return "-";
        return Get(k).NameEN;
    }

    public static string Ascii(UnitKind k)
    {
        if (k == UnitKind.None) return "-";
        return Get(k).Abbr;
    }

    /// <summary>Offsets this unit can hit, given its facing. (0,0) is excluded.</summary>
    public List<Vector2Int> AttackOffsets(Vector2Int facing)
    {
        var res = new List<Vector2Int>();
        switch (Shape)
        {
            case AttackShape.Forward1:
            case AttackShape.Forward1Demon:
                res.Add(facing);
                break;

            case AttackShape.Forward1Wide:
                // ★ 只打左前 + 右前，**不打正前方**（对应原始设计的「左前及右前1格」）
                res.Add(Rotate(facing, 45));
                res.Add(Rotate(facing, -45));
                break;

            case AttackShape.Forward1x2:
                // ★ 正前方**一格**，横向铺满单位宽度（盾兵是 2 格，所以正面 1x2 的一排）。
                //
                // ⚠️ 横向必须用固定的 +X 轴，**不能用 Perp(facing)**：
                //    Perp((0,1))  = (1,0)   —— 我方朝上时对
                //    Perp((0,-1)) = (-1,0)  —— 敌方朝下时整排向左偏一格，看起来就「歪了」
                //    而体型永远是水平排布的（BodyW 沿 +X、BodyH 沿 +Y），
                //    所以前后位移用 facing，横向位移用 Vector2Int.right。
                for (int dx = 0; dx < Mathf.Max(1, BodyW); dx++)
                    res.Add(facing + new Vector2Int(dx, 0));
                break;

            case AttackShape.Column:
                for (int i = 1; i < Board.Size; i++) res.Add(facing * i);
                break;

            case AttackShape.JumpOver:
                res.Add(facing * 2);
                res.Add(Rotate(facing * 2, 90));
                res.Add(Rotate(facing * 2, -90));
                break;

            case AttackShape.Adjacent:
                res.Add(new Vector2Int(1, 0));  res.Add(new Vector2Int(-1, 0));
                res.Add(new Vector2Int(0, 1));  res.Add(new Vector2Int(0, -1));
                break;

            case AttackShape.AnyTile:
                break;
        }
        return res;
    }

    static Vector2Int Perp(Vector2Int v) => new Vector2Int(v.y, -v.x);

    static Vector2Int Rotate(Vector2Int v, int degrees)
    {
        int d = ((degrees % 360) + 360) % 360;
        if (d == 90)  return new Vector2Int(-v.y, v.x);
        if (d == 270) return new Vector2Int(v.y, -v.x);
        if (d == 45)
            return new Vector2Int(Mathf.RoundToInt(v.x * 0.7071f - v.y * 0.7071f),
                                  Mathf.RoundToInt(v.x * 0.7071f + v.y * 0.7071f));
        if (d == 315)
            return new Vector2Int(Mathf.RoundToInt(v.x * 0.7071f + v.y * 0.7071f),
                                  Mathf.RoundToInt(-v.x * 0.7071f + v.y * 0.7071f));
        return v;
    }
}

[System.Serializable]
public class CardDef
{
    public CardKind Kind;
    public string NameEN;
    public string DescEN;

    /// <summary>抽卡权重（默认 100）。黑洞调得很低。</summary>
    public int Weight = 100;

    public static readonly List<CardDef> All = new List<CardDef>
    {
        new CardDef
        {
            Kind = CardKind.Interfere,
            NameEN = "Destructive Interference",
            Weight = 120,
            DescEN = "Pick an enemy.\nIts likeliest type X is cancelled on every other " +
                     "enemy inside X's range. The rest scale up."
        },
        new CardDef
        {
            Kind = CardKind.InterfereConstructive,
            NameEN = "Constructive Interference",
            Weight = 120,
            DescEN = "Pick an enemy.\nIts likeliest type X gains 50% on every other " +
                     "enemy inside X's range. The rest scale down."
        },
        new CardDef
        {
            Kind = CardKind.Superpose,
            NameEN = "Superposition",
            Weight = 120,
            DescEN = "Pick an enemy.\nThe type of your last-acted unit gains 50% on it."
        },
        new CardDef
        {
            Kind = CardKind.Entangle,
            NameEN = "Entanglement",
            Weight = 100,
            DescEN = "Link two units.\nWhen one collapses, the other takes the same type."
        },
        new CardDef
        {
            Kind = CardKind.Teleport,
            NameEN = "Quantum Teleportation",
            Weight = 25,
            DescEN = "Pick an entangled enemy, then a third unentangled one.\n" +
                     "The third one's odds move onto its partner; both measured ones collapse."
        },
        new CardDef
        {
            Kind = CardKind.BlackHole,
            NameEN = "Black Hole",
            Weight = 10,
            DescEN = "Clear the board.\nDiscard your whole hand."
        },
    };

    public static CardDef Get(CardKind k)
    {
        for (int i = 0; i < All.Count; i++) if (All[i].Kind == k) return All[i];
        return All[0];
    }

    public static string Name(CardKind k) => Get(k).NameEN;
}
