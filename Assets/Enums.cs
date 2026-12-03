// Enums.cs  —  CCST9077 Quantum Tactics prototype  (v0.3)

public enum Team { Player = 0, Enemy = 1 }

public enum Phase
{
    Resource,
    Deploy,
    PlayerTurn,
    EnemyTurn,
    GameOver
}

public enum UnitKind
{
    None = 0,
    Pike,
    Cleave,
    Shield,
    Cannon,
    Archer,
    Rider,
    Assassin,
    Demon,
    Flag        // ★ 旗帜：不能移动、不能攻击，会被敌人打，6 回合自然消失
}

public enum CardKind
{
    None = 0,
    Interfere,              // 相消干涉：删掉 X 的概率
    InterfereConstructive,  // 相长干涉：放大 X 的概率（暂时共用同一张卡面）
    Entangle,
    Superpose,
    BlackHole,
    Teleport                // 量子隐形传态
}

/// <summary>手牌里一张牌的类别</summary>
public enum HandType
{
    PlayerUnit,   // 己方棋子，部署在下方 4 排
    EnemyUnit,    // 敌方棋子，由玩家部署在上方 4 排（压手超时会掉血）
    Card          // 量子卡
}
