// Unit.cs  —  场上的一个单位（v0.2：伤害变成「条件单据」）
//
// 核心改动：血量不再是 int，而是 BaseHp 减去一串 DamageClaim。
//
//   一条 DamageClaim = 「如果那个敌人在开火时真的是 AssumedKind，这 Amount 点伤害就成立」
//
// 观测某个敌人时，把它名下 AssumedKind 和真实兵种不符的单据删掉——
// 血量就自动加回来了。这就是「伤害来源回溯」的实现。
//
// 血量有两个读数：
//   HpBest  = 只算已经确定的伤害（最好的世界）
//   HpWorst = 把所有未决单据都算上（最坏的世界）
//   两者不同 ⇒ 这个单位正处在「被打到 / 没被打到」的叠加里。
//
// 死亡规则：
//   HpBest <= 0  ⇒ 所有分支都死 ⇒ 自动死亡
//   HpWorst <= 0 < HpBest ⇒ 叠加在「生与死」之间 ⇒ 必须观测才能定

using System.Collections.Generic;
using UnityEngine;

public class DamageClaim
{
    public Unit Source;          // 打人的那个敌人
    public UnitKind AssumedKind; // 开火时它被当成什么兵种
    public int Amount;
    public bool Certain;         // 源已坍缩且兵种吻合 ⇒ 这条伤害板上钉钉

    /// <summary>
    /// 这一次**攻击事件**的编号。同一个敌人同一次开火的所有分支共享同一个编号。
    /// 用途：判断「两条单据是否互斥」——只有同一次开火的分支才互斥（取 max），
    /// 不同回合的两轮开火是独立的攻击，必须相加。
    /// </summary>
    public int AttackId;
}

/// <summary>按 (来源, 攻击事件) 合并伤害时的临时桶</summary>
public class AttackBucket
{
    public Unit Src;
    public int Id;
    public int Amt;
}

public class Unit : MonoBehaviour
{
    public Team Team;
    public Vector2Int Pos;
    public Vector2Int Facing = Vector2Int.up;

    public int BaseHp;           // 未受伤时的血量
    public QuantumState Q;       // 兵种叠加（敌人用；玩家单位通常已确定）

    /// <summary>
    /// 累计受到的**直接伤害**（玩家打敌人时累加）。
    /// 敌人每种类型有各自的基准血量，所以：
    ///   该类型当前血量 = UnitDef.Hp − DamageTaken
    /// 这就是「不同类型血量不同」的实现方式。
    /// </summary>
    public int DamageTaken;

    readonly List<DamageClaim> claims = new List<DamageClaim>();
    public IReadOnlyList<DamageClaim> Claims => claims;

    public SpriteRenderer Body;
    public TextMesh Label;
    public SpriteRenderer Ghost;
    public SpriteRenderer HpBarBg;
    public SpriteRenderer HpBarFill;
    public SpriteRenderer HpBarGhost;   // 叠加态时显示的「可能损失」暗红段

    /// <summary>纠缠连线（半透明细条，连接两个纠缠单位）</summary>
    public SpriteRenderer LinkLine;

    /// <summary>图标透明度是否由 IconFader 驱动（此时血量脉冲不能再改 alpha）</summary>
    public bool FaderDriven;

    public bool IsAlive => HpBest > 0;

    public UnitKind Type => Q.IsCollapsed ? Q.CollapsedKind : Q.MostLikely();
    public UnitDef Def => UnitDef.Get(Type);

    public bool IsFlag => Def.IsFlag;

    /// <summary>正在被移除（防止 KillEnemy 重入）</summary>
    public bool IsDying;

    /// <summary>纠缠卡：和哪个单位纠缠了。一个坍缩，另一个跟着坍缩成同一种。</summary>
    public Unit Entangled;

    /// <summary>旗帜的自然剩余回合数。-1 表示这个单位没有倒计时。</summary>
    public int TurnsLeft = -1;

    // ★ 每个单位每回合最多移动一次、攻击一次
    public bool MovedThisTurn;
    public bool AttackedThisTurn;
    public bool CanMoveThisTurn => !MovedThisTurn;
    public bool CanAttackThisTurn => !AttackedThisTurn;

    /// <summary>
    /// 恶魔 / 刺客的「灵活落点」：对方每一个单位的**身前**（恶魔）或**身后**（刺客）那一格，
    /// 前提是那一格在棋盘内且空着。
    /// 这个集合要算进它的「行动范围」，也要算进干涉牌的作用范围。
    /// </summary>
    public List<Vector2Int> SpecialReachTiles(Board board)
    {
        var res = new List<Vector2Int>();
        if (Q == null || board == null) return res;

        bool hasDemon = false, hasAssassin = false;
        foreach (var k in Q.Kinds)
        {
            if (k == UnitKind.Demon) hasDemon = true;
            if (k == UnitKind.Assassin) hasAssassin = true;
        }
        if (!hasDemon && !hasAssassin) return res;

        var foes = board.UnitsOf(Team == Team.Player ? Team.Enemy : Team.Player);
        foreach (var f in foes)
        {
            if (f == null || f.IsDying) continue;

            if (hasDemon)
            {
                var front = f.Pos + f.Facing;
                if (board.InBounds(front) && board.IsEmpty(front) && !res.Contains(front))
                    res.Add(front);
            }
            if (hasAssassin)
            {
                var behind = f.Pos - f.Facing;
                if (board.InBounds(behind) && board.IsEmpty(behind) && !res.Contains(behind))
                    res.Add(behind);
            }
        }
        return res;
    }

    public void ResetTurnFlags()
    {
        MovedThisTurn = false;
        AttackedThisTurn = false;
    }

    /// <summary>打伤过我、而且还没坍缩的敌人（用于「血量见底时强制观测来源」）</summary>
    public List<Unit> SourcesToCollapse()
    {
        var res = new List<Unit>();
        foreach (var c in claims)
            if (c.Source != null && !c.Source.Q.IsCollapsed && !res.Contains(c.Source))
                res.Add(c.Source);
        return res;
    }

    /// <summary>我身上所有未决单据的来源（不管坍没坍缩）</summary>
    public List<Unit> AllSources()
    {
        var res = new List<Unit>();
        foreach (var c in claims)
            if (c.Source != null && !res.Contains(c.Source))
                res.Add(c.Source);
        return res;
    }

    // ---------- 血量 ----------

    /// <summary>最好的世界：只算板上钉钉的伤害</summary>
    public int HpBest
    {
        get
        {
            int d = 0;
            foreach (var c in claims) if (c.Certain) d += c.Amount;
            return BaseHp - d;
        }
    }

    /// <summary>
    /// 最坏的世界：把未决伤害全算上。
    ///
    /// ⚠️ 两条关键规则：
    ///   1. **同一次开火**的不同兵种分支是**互斥**的（敌人不可能同时是火炮和骑士）→ 组内取 max
    ///   2. **不同回合**开火是**独立攻击** → 组间相加
    ///
    /// 所以分组键是 (Source, AttackId)，不是只按 Source。
    /// 只按 Source 分组会把跨回合的两轮攻击也并成一次，导致严重低估。
    /// </summary>
    public int HpWorst
    {
        get
        {
            int certain = 0;
            var buckets = new List<AttackBucket>();

            foreach (var c in claims)
            {
                // 已经确定的伤害照加
                if (c.Certain || c.Source == null) { certain += c.Amount; continue; }

                AttackBucket hit = null;
                for (int i = 0; i < buckets.Count; i++)
                    if (buckets[i].Src == c.Source && buckets[i].Id == c.AttackId)
                    { hit = buckets[i]; break; }

                if (hit != null) hit.Amt = Mathf.Max(hit.Amt, c.Amount);
                else buckets.Add(new AttackBucket { Src = c.Source, Id = c.AttackId, Amt = c.Amount });
            }

            int total = certain;
            for (int i = 0; i < buckets.Count; i++) total += buckets[i].Amt;
            return BaseHp - total;
        }
    }

    /// <summary>有没有未决伤害（决定 UI 是否显示两个数字）</summary>
    public bool IsSuperposedHP
    {
        get
        {
            // ★ 判断标准必须和 HpWorst 完全一致：
            //   来源已经被销毁（Source == null）的单据，HpWorst 是当作「确定伤害」算的，
            //   这里也必须当作确定 —— 否则会出现「血量数字已经确定，血条却还在脉冲」的死循环。
            foreach (var c in claims)
                if (!c.Certain && c.Source != null) return true;
            return false;
        }
    }

    /// <summary>玩家能不能真的杀掉它：必须所有分支都死</summary>
    public bool AllBranchesDead => HpWorst <= 0;

    /// <summary>处在「生死叠加」</summary>
    public bool IsDeadOrAlive => HpWorst <= 0 && HpBest > 0;

    // ---------- 初始化 ----------

    public void Init(Team team, Vector2Int pos, QuantumState q, Vector2Int facing)
    {
        Team = team;
        Pos = pos;
        Facing = facing;
        Q = q;
        BaseHp = BaseHpOf(team, Type);
        claims.Clear();
        Refresh();
    }

    // ---------- 伤害 ----------

    /// <summary>敌人开火：不立刻扣血，而是挂一张条件单据</summary>
    public void AddClaim(Unit source, UnitKind assumedKind, int amount, int attackId)
    {
        if (amount <= 0) return;
        claims.Add(new DamageClaim
        {
            Source = source,
            AssumedKind = assumedKind,
            Amount = amount,
            Certain = false,
            AttackId = attackId
        });
        Refresh();
    }

    /// <summary>
    /// 某个敌人坍缩成 trueKind 了：重算它名下所有单据。
    /// 兵种吻合 → 变成确定伤害；不吻合 → 直接删掉（伤害一笔勾销）。
    /// </summary>
    public void ResolveSource(Unit source, UnitKind trueKind)
    {
        bool wasSuperposed = IsSuperposedHP;

        bool changed = false;
        for (int i = claims.Count - 1; i >= 0; i--)
        {
            var c = claims[i];
            if (c.Source != source) continue;
            if (c.AssumedKind == trueKind) { c.Certain = true; changed = true; }
            else { claims.RemoveAt(i); changed = true; }
        }
        if (changed) Refresh();

        // ★ 血量从「叠加」变成「确定」的这一刻 —— 闪一下（在有和无之间切）
        if (changed && wasSuperposed && !IsSuperposedHP) PlayCollapseFlash();
    }

    /// <summary>清掉某个敌人的全部单据（它被打死了 / 被黑洞清了）</summary>
    public void DropClaimsFrom(Unit source)
    {
        bool changed = false;
        for (int i = claims.Count - 1; i >= 0; i--)
            if (claims[i].Source == source) { claims.RemoveAt(i); changed = true; }
        if (changed) Refresh();
    }

    /// <summary>
    /// 把「依赖某个来源」的单据解绑：来源即将被销毁，但伤害已经结算过了。
    /// 解绑后 Source = null，单据靠 Certain 字段独立存在。
    /// 必须在 ResolveSource 之后调用（那时剩下的单据都已是 Certain）。
    /// </summary>
    public void DetachSource(Unit source)
    {
        bool changed = false;
        foreach (var c in claims)
            if (c.Source == source)
            {
                // ★ 来源没了，这笔伤害就是既成事实 —— 标记为确定，
                //   否则它会永远挂着一个「未决」标记，让血条一直处于叠加态
                c.Source = null;
                c.Certain = true;
                changed = true;
            }
        if (changed) Refresh();
    }

    // ---------- 范围 ----------

    public List<Vector2Int> ReachableTiles(Board board)
        => ReachableTiles(board, Def.MoveRange);

    /// <summary>指定移动力版本（敌方骑兵推进时要按骑兵自己的 2 格算，而不是按最可能兵种）</summary>
    public List<Vector2Int> ReachableTiles(Board board, int range)
    {
        var res = new List<Vector2Int>();
        int r = range;
        if (r <= 0) return res;

        int bw = BodyW;
        int bh = BodyH;

        for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                if (Mathf.Abs(dx) + Mathf.Abs(dy) > r) continue;
                if (dx == 0 && dy == 0) continue;

                var p = Pos + new Vector2Int(dx, dy);

                // 体型所有格子都要在界内，且没有别的单位
                bool ok = true;
                for (int bx = 0; bx < bw && ok; bx++)
                    for (int by = 0; by < bh && ok; by++)
                    {
                        var t = p + new Vector2Int(bx, by);
                        if (!board.InBounds(t)) { ok = false; break; }
                        var occ = board.UnitAt(t);
                        if (occ != null && occ != this) ok = false;
                    }

                if (ok) res.Add(p);
            }
        return res;
    }

    public List<Vector2Int> AttackTiles()
    {
        var res = new List<Vector2Int>();
        foreach (var off in Def.AttackOffsets(Facing)) res.Add(Pos + off);
        return res;
    }

    public int EffectiveDamage()
    {
        if (Q.IsCollapsed) return Def.Damage;
        float d = 0f;
        foreach (var k in Q.Kinds) d += UnitDef.Get(k).Damage * Q.WeightOf(k);
        return Mathf.Max(1, Mathf.RoundToInt(d));
    }

    // 行动点消耗：v0.4 起取消「叠加态 × 概率」这条规则。
    // 所有单位的移动都是 1 点，攻击 1 点。见 GameManager.DoMove / DoAttack。

    // ---------- 显示 ----------

    public string HpText()
    {
        // 敌人：不同类型血量不同，显示成区间
        if (Team == Team.Enemy)
        {
            if (Q.IsCollapsed) return HpOfKind(Q.CollapsedKind).ToString();
            int lo = EnemyHpMin, hi = EnemyHpMax;
            return lo == hi ? lo.ToString() : lo + "-" + hi;
        }

        if (!IsSuperposedHP) return HpBest.ToString();
        return $"{HpBest}/{HpWorst}";
    }

    // =====================================================================
    // 敌人：按类型算血量
    // =====================================================================
    /// <summary>
    /// 某个兵种的基础血量。
    /// ★ 敌方恶魔是友方恶魔的 3 倍（6 血 vs 2 血）。
    /// </summary>
    public static int BaseHpOf(Team team, UnitKind kind)
    {
        int hp = UnitDef.Get(kind).Hp;
        if (team == Team.Enemy && kind == UnitKind.Demon) hp *= 3;
        return hp;
    }

    /// <summary>这个类型现在还剩多少血</summary>
    public int HpOfKind(UnitKind k) => BaseHpOf(Team, k) - DamageTaken;

    public int EnemyHpMin
    {
        get
        {
            if (Q.IsCollapsed) return HpOfKind(Q.CollapsedKind);
            int m = int.MaxValue;
            foreach (var k in Q.Kinds) m = Mathf.Min(m, HpOfKind(k));
            return m == int.MaxValue ? 0 : m;
        }
    }

    public int EnemyHpMax
    {
        get
        {
            if (Q.IsCollapsed) return HpOfKind(Q.CollapsedKind);
            int m = int.MinValue;
            foreach (var k in Q.Kinds) m = Mathf.Max(m, HpOfKind(k));
            return m == int.MinValue ? 0 : m;
        }
    }

    /// <summary>是否有任何一个类型分支已经算到 0 血 —— 触发坍缩的条件</summary>
    public bool AnyBranchDead
    {
        get
        {
            if (Q.IsCollapsed) return HpOfKind(Q.CollapsedKind) <= 0;
            foreach (var k in Q.Kinds) if (HpOfKind(k) <= 0) return true;
            return false;
        }
    }

    /// <summary>某个单位「背后」那一格 = 它朝向的反方向</summary>
    public static Vector2Int Behind(Unit u) => u.Pos - u.Facing;

    // =====================================================================
    // 体型（多格占位）
    // =====================================================================
    /// <summary>
    /// 体型宽度：取**所有可能兵种**里最宽的那个，而不是当前最可能的那个。
    /// 否则一个「30% 盾兵」的敌人在概率变化时会忽大忽小，坍缩成盾兵时还可能压到别的单位。
    /// </summary>
    public int BodyW
    {
        get
        {
            if (Q == null) return 1;                 // Q 还没初始化时不递归，直接按 1 格
            int m = 1;
            foreach (var k in Q.Kinds) m = Mathf.Max(m, UnitDef.Get(k).BodyW);
            return m;
        }
    }

    /// <summary>体型高度，规则同 BodyW</summary>
    public int BodyH
    {
        get
        {
            if (Q == null) return 1;
            int m = 1;
            foreach (var k in Q.Kinds) m = Mathf.Max(m, UnitDef.Get(k).BodyH);
            return m;
        }
    }

    /// <summary>这个单位占了哪几格。盾兵是 1×2（横向两格）。</summary>
    public List<Vector2Int> OccupiedTiles()
    {
        var res = new List<Vector2Int>();
        int w = BodyW;
        int h = BodyH;
        for (int dx = 0; dx < w; dx++)
            for (int dy = 0; dy < h; dy++)
                res.Add(Pos + new Vector2Int(dx, dy));
        return res;
    }

    /// <summary>视觉中心（多格单位要画在两格中间）</summary>
    public Vector3 Center
    {
        get
        {
            int w = BodyW;
            int h = BodyH;
            return new Vector3(Pos.x + (w - 1) * 0.5f, Pos.y + (h - 1) * 0.5f, 0f);
        }
    }

    /// <summary>假如把「锚点」挪到 p，这个单位会占哪几格（换位重叠检查用）</summary>
    public HashSet<Vector2Int> FootprintAt(Vector2Int p)
    {
        var set = new HashSet<Vector2Int>();
        int w = BodyW;
        int h = BodyH;
        for (int dx = 0; dx < w; dx++)
            for (int dy = 0; dy < h; dy++)
                set.Add(p + new Vector2Int(dx, dy));
        return set;
    }

    public void Refresh()
    {
        bool useFader = Team == Team.Enemy && !Q.IsCollapsed && Q.KindCount > 1;
        Vector3 c = Center;

        if (Body != null)
        {
            Body.transform.localPosition = c;

            if (useFader)
            {
                EnsureFader();          // 敌军叠加态：交给 IconFader 做透明渐变
            }
            else if (!flashing)         // ★ 坍缩闪烁期间，sprite / color 由闪烁协程接管
            {
                DisableFader();

                float alpha = 1f;
                if (IsSuperposedHP)
                {
                    // 叠加态：透明度由 Update 的脉冲逐帧接管，这里先给「最实」那一端
                    alpha = Mathf.Lerp(0.45f, 1f, HealthFractionBest());
                }
                if (IsDeadOrAlive) alpha *= 0.75f;
                ApplySprite(Body, Team, Type, alpha);
            }
        }

        if (Label != null)
        {
            // ★ 兵种缩写（R / S / P …）去掉了 —— 图标本身就说明了是什么兵，
            //    那个小字母又糊又挡画面。只有旗帜还保留「剩余回合数」。
            bool showLabel = IsFlag && TurnsLeft >= 0;

            Label.gameObject.SetActive(showLabel);
            if (showLabel)
            {
                Label.transform.localPosition = new Vector3(c.x, c.y - 0.34f, -0.1f);
                Label.text = "F" + TurnsLeft;
                Label.color = Color.white;
            }
        }

        UpdateHealthBar();

        // 兵种叠加：显示第二个兵种的幽灵（透明度 = 各自概率）
        bool showGhost = !Q.IsCollapsed && Q.KindCount > 1 && !useFader;
        if (Ghost != null)
        {
            Ghost.enabled = showGhost;
            if (showGhost)
            {
                UnitKind top = Q.MostLikely();
                UnitKind second = UnitKind.None;
                foreach (var k in Q.Kinds) if (k != top) { second = k; break; }

                Ghost.transform.localPosition = new Vector3(Pos.x, Pos.y, -0.05f);
                float ga = Mathf.Clamp(1f - Q.WeightOf(top), 0.15f, 0.85f);
                ApplySprite(Ghost, Team, second, ga);

            }
        }
    }

    /// <summary>单位图占一个格子的比例（留出边，让格子颜色当框）</summary>
    public const float TileArtRatio = 0.72f;

    // =====================================================================
    // 血条
    // =====================================================================
    /// <summary>
    /// 乐观血量比例（只算「已经确定」的伤害）。
    /// 玩家有未决单据时这就是「最好的世界」。
    /// </summary>
    public float HealthFractionBest()
    {
        if (Team == Team.Enemy)
        {
            int maxHp = 0;
            foreach (var k in Q.Kinds) maxHp = Mathf.Max(maxHp, BaseHpOf(Team, k));
            if (maxHp <= 0) return 0f;

            int cur = Q.IsCollapsed ? HpOfKind(Q.CollapsedKind) : EnemyHpMax;
            return Mathf.Clamp01((float)cur / maxHp);
        }

        int full = BaseHp > 0 ? BaseHp : 1;
        return Mathf.Clamp01((float)HpBest / full);
    }

    /// <summary>悲观血量比例（把所有未决伤害都算上）</summary>
    public float HealthFractionWorst()
    {
        if (Team == Team.Enemy)
        {
            int maxHp = 0;
            foreach (var k in Q.Kinds) maxHp = Mathf.Max(maxHp, BaseHpOf(Team, k));
            if (maxHp <= 0) return 0f;

            int cur = Q.IsCollapsed ? HpOfKind(Q.CollapsedKind) : EnemyHpMin;
            return Mathf.Clamp01((float)cur / maxHp);
        }

        int full = BaseHp > 0 ? BaseHp : 1;
        return Mathf.Clamp01((float)HpWorst / full);
    }

    /// <summary>当前应该画多长（叠加态时由脉冲逐帧驱动）</summary>
    public float HealthFraction() => HealthFractionBest();

    void UpdateHealthBar() => UpdateHealthBarWith(HealthFractionBest());

    /// <summary>按给定比例画血条</summary>
    void UpdateHealthBarWith(float frac)
    {
        if (HpBarBg == null || HpBarFill == null) return;

        Vector3 c = Center;
        float w = BodyW * 0.70f;
        float h = 0.11f;
        float y = c.y + (BodyH - 1) * 0.5f + 0.42f;

        HpBarBg.transform.localPosition = new Vector3(c.x, y, -0.25f);
        HpBarBg.transform.localScale = new Vector3(w, h, 1f);

        // 叠加态时，再画一段「可能损失」的暗红底，让玩家看到悲观边界
        float worst = HealthFractionWorst();
        if (worst < frac - 0.001f && HpBarGhost != null)
        {
            HpBarGhost.enabled = true;
            float gw = w * worst;
            HpBarGhost.transform.localPosition =
                new Vector3(c.x - w * 0.5f + gw * 0.5f, y, -0.255f);
            HpBarGhost.transform.localScale = new Vector3(Mathf.Max(0.002f, gw), h * 0.66f, 1f);
        }
        else if (HpBarGhost != null)
        {
            HpBarGhost.enabled = false;
        }

        if (frac <= 0f)
        {
            HpBarFill.enabled = false;
            return;
        }

        HpBarFill.enabled = true;
        HpBarFill.transform.localPosition =
            new Vector3(c.x - w * 0.5f + w * frac * 0.5f, y, -0.26f);
        HpBarFill.transform.localScale = new Vector3(Mathf.Max(0.002f, w * frac), h * 0.66f, 1f);

        // 绿 → 黄 → 红
        Color col = frac > 0.55f ? new Color(0.35f, 0.85f, 0.45f)
                  : frac > 0.28f ? new Color(0.92f, 0.80f, 0.30f)
                                 : new Color(0.88f, 0.30f, 0.30f);
        HpBarFill.color = col;
    }

    // =====================================================================
    // 叠加态脉冲：图标透明度 + 血条长度 都在乐观/悲观之间来回
    // =====================================================================
    public float PulsePeriod = 1.0f;

    void Update()
    {
        UpdateLinkLine();

        if (flashing) return;
        if (!IsSuperposedHP) return;
        if (Body == null) return;

        // 0 → 1 → 0 的平滑循环
        float t = PulsePeriod > 0.05f ? (Time.time % PulsePeriod) / PulsePeriod : 0f;
        float k = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f);

        float fBest = HealthFractionBest();
        float fWorst = HealthFractionWorst();

        // 透明度：乐观时更实，悲观时更虚。血量越低，两端都更虚。
        float aMax = Mathf.Lerp(0.45f, 1.00f, fBest);
        float aMin = Mathf.Lerp(0.10f, 0.55f, fWorst);
        float a = Mathf.Lerp(aMin, aMax, k);

        // ★ 图标由 IconFader 驱动时，alpha 归它管 —— 这里再写就会把 0→1→0 的直线冲掉，
        //    变成一条余弦波，于是图标和范围对不上、看起来还忽快忽慢。
        if (!FaderDriven)
        {
            var col = Body.color;
            col.a = a;
            Body.color = col;
        }

        // 血条：在悲观和乐观之间来回
        UpdateHealthBarWith(Mathf.Lerp(fWorst, fBest, k));
    }

    /// <summary>
    /// 纠缠连线：两个纠缠单位之间一条半透明的细条。
    /// 每帧更新（因为单位会移动）。只由 instanceID 较小的一方负责画，避免画两条重叠。
    /// </summary>
    void UpdateLinkLine()
    {
        if (Q == null) return;

        // ★ 双向校验：只要有一边不认这条链接（比如另一边被别的路径清掉了），就彻底断开
        if (Entangled != null && Entangled.Entangled != this)
        {
            Entangled = null;
        }

        bool show = Entangled != null && !Entangled.IsDying && !IsDying;

        if (!show)
        {
            if (Entangled != null) Entangled = null;   // 伙伴已经死了，链接作废
            if (LinkLine != null) LinkLine.enabled = false;
            return;
        }

        // 只需要一方负责绘制
        if (GetInstanceID() > Entangled.GetInstanceID())
        {
            if (LinkLine != null) LinkLine.enabled = false;
            return;
        }

        if (LinkLine == null)
        {
            var go = new GameObject("EntangleLine");
            go.transform.SetParent(transform, false);
            LinkLine = go.AddComponent<SpriteRenderer>();
            LinkLine.sprite = ArtLibrary.Fallback;      // 1×1 白方块，靠缩放拉成细条
            // 画在格子上方、棋子下方
            LinkLine.sortingOrder = 3;
        }

        LinkLine.enabled = true;
        LinkLine.color = new Color(0.72f, 0.55f, 1.0f, 0.38f);   // 半透明淡紫

        Vector3 a = Center;
        Vector3 b = Entangled.Center;
        Vector3 mid = (a + b) * 0.5f;
        Vector3 d = b - a;
        float len = d.magnitude;
        float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;

        LinkLine.transform.position = new Vector3(mid.x, mid.y, 0f);
        LinkLine.transform.rotation = Quaternion.Euler(0f, 0f, ang);
        LinkLine.transform.localScale = new Vector3(len, 0.055f, 1f);
    }

    /// <summary>
    /// 这个兵种此刻在图标里「有多亮」（0..1）。
    /// 用的排序和 EnsureFader 完全一致（按权重降序），所以帧索引一定对得上。
    /// 非叠加态直接返回 1（恒定亮）。
    /// </summary>
    public float AlphaOfKind(UnitKind k)
    {
        if (Q == null || Q.IsCollapsed || Q.KindCount < 2) return 1f;
        if (Body == null) return 1f;

        var f = Body.GetComponent<IconFader>();
        if (f == null || !f.enabled) return 1f;

        var kinds = new List<UnitKind>(Q.Kinds);
        kinds.Sort((a, b) => Q.WeightOf(b).CompareTo(Q.WeightOf(a)));

        int idx = kinds.IndexOf(k);
        if (idx < 0) return 1f;

        return f.AlphaOfIndex(idx);
    }

    /// <summary>
    /// 这个兵种的范围此刻「有多实」：0 = 完全透明（图标此刻隐去），1 = 完全实体。
    /// 用的是和图标一模一样的相位，所以节奏天然一致。
    /// </summary>
    public float RangeSolidity(UnitKind k)
    {
        if (Q == null || Q.IsCollapsed || Q.KindCount < 2) return 1f;   // 非叠加态：恒定实体
        return Mathf.Clamp01(AlphaOfKind(k));
    }

    /// <summary>断开纠缠（两边一起清）</summary>
    public void BreakEntangle()
    {
        if (Entangled != null)
        {
            var other = Entangled;
            Entangled = null;
            if (other != null && other.Entangled == this) other.Entangled = null;
        }
        if (LinkLine != null) LinkLine.enabled = false;
    }

    /// <summary>已经存活回合数（退相干用）</summary>
    public int TurnsAlive;

    // IconFader 只在「兵种集合」变化时重新绑定，否则每次 Refresh 都会重新开始动画
    readonly List<UnitKind> faderKinds = new List<UnitKind>();

    bool SameAsFaderKinds(List<UnitKind> cur)
    {
        if (cur.Count != faderKinds.Count) return false;
        for (int i = 0; i < cur.Count; i++)
            if (cur[i] != faderKinds[i]) return false;
        return true;
    }

    void EnsureFader()
    {
        if (Body == null) return;

        // 收集这个单位全部兵种的图（可能是 2 种，也可能是 3 种以上）
        var kinds = new List<UnitKind>(Q.Kinds);
        // 把最可能的排最前，视觉上先出现
        kinds.Sort((a, b) => Q.WeightOf(b).CompareTo(Q.WeightOf(a)));

        var sprites = new List<Sprite>();
        foreach (var k in kinds)
        {
            var s = ArtLibrary.Unit(Team, k);
            if (s != null && !sprites.Contains(s)) sprites.Add(s);
        }

        if (sprites.Count < 2)
        {
            DisableFader();
            ApplySprite(Body, Team, Type, 1f);
            return;
        }

        FitSpriteToBody(Body, sprites[0]);

        var f = Body.GetComponent<IconFader>();
        if (f == null) f = Body.gameObject.AddComponent<IconFader>();

        if (!SameAsFaderKinds(kinds))
        {
            faderKinds.Clear();
            faderKinds.AddRange(kinds);
            f.Bind(sprites.ToArray(), 0.9f);
        }
        else if (!f.enabled)
        {
            f.enabled = true;
        }

        FaderDriven = true;      // 图标透明度从此归 IconFader 管
    }

    void DisableFader()
    {
        if (Body == null) return;
        var f = Body.GetComponent<IconFader>();
        if (f != null) f.enabled = false;
        faderKinds.Clear();
        FaderDriven = false;
    }

    /// <summary>按体型把图缩放好（盾兵 2 格宽 → 图也拉成两格宽）</summary>
    void FitSpriteToBody(SpriteRenderer sr, Sprite spr)
    {
        if (sr == null || spr == null) return;

        float targetW = BodyW * TileArtRatio;
        float targetH = BodyH * TileArtRatio;

        Vector3 b = spr.bounds.size;
        float sx = b.x > 0.0001f ? targetW / b.x : targetW;
        float sy = b.y > 0.0001f ? targetH / b.y : targetH;
        float s = Mathf.Min(sx, sy);

        sr.transform.localScale = new Vector3(s, s, 1f);
    }

    /// <summary>把单位的图套到渲染器上；没图就退回白方块</summary>
    void ApplySprite(SpriteRenderer sr, Team team, UnitKind kind, float alpha)
    {
        var spr = ArtLibrary.Unit(team, kind);
        if (spr != null)
        {
            sr.sprite = spr;
            sr.color = new Color(1f, 1f, 1f, alpha);
            FitSpriteToBody(sr, spr);
        }
        else
        {
            sr.sprite = ArtLibrary.Fallback;
            Color c = team == Team.Player
                ? new Color(0.72f, 0.72f, 0.85f)
                : new Color(0.85f, 0.35f, 0.35f);
            c.a = alpha;
            sr.color = c;

            float w = BodyW * 0.60f;
            float h = BodyH * 0.60f;
            sr.transform.localScale = new Vector3(w, h, 1f);
        }
    }

    // =====================================================================
    // 受击反馈：飘字 + 闪红 + 抖动
    // =====================================================================
    Coroutine hitRoutine;

    public void PlayHit(int amount, Color color)
    {
        DamagePopup.Spawn(new Vector3(Pos.x, Pos.y, 0f), "-" + amount, color);

        if (hitRoutine != null) StopCoroutine(hitRoutine);
        hitRoutine = StartCoroutine(FlashAndShake());
    }

    /// <summary>
    /// 只飘字，不闪不抖（用于「挂上一张条件伤害单据」，还没确定的事）。
    /// </summary>
    public void ShowPendingHit(int amount)
    {
        DamagePopup.Spawn(new Vector3(Center.x, Center.y, 0f), "?" + amount,
                          new Color(1f, 0.80f, 0.35f, 0.95f), 0.9f, 1.0f);
    }

    // =====================================================================
    // 坍缩闪烁：极快地在「可能的图标」和「空白」之间来回切
    // =====================================================================
    bool flashing;

    /// <summary>用当前兵种 + 空白 闪一次（己方用：在有和无之间切）</summary>
    public void PlayCollapseFlash(float duration = 0.34f)
    {
        var kinds = new List<UnitKind> { Type };
        PlayCollapseFlash(kinds, duration);
    }

    /// <summary>用给定的候选兵种 + 空白 闪一次（敌方用：在可能图标之间切）</summary>
    public void PlayCollapseFlash(List<UnitKind> kinds, float duration = 0.34f)
    {
        if (Body == null) return;

        var sprites = new List<Sprite>();
        if (kinds != null)
            foreach (var k in kinds)
            {
                var s = ArtLibrary.Unit(Team, k);
                if (s != null && !sprites.Contains(s)) sprites.Add(s);
            }
        if (sprites.Count == 0) sprites.Add(null);      // 全空也要闪

        StopCoroutineSafe();
        flashRoutine = StartCoroutine(FlashCollapse(sprites, duration));
    }

    Coroutine flashRoutine;

    void StopCoroutineSafe()
    {
        if (flashRoutine != null) { StopCoroutine(flashRoutine); flashRoutine = null; }
        flashing = false;
    }

    System.Collections.IEnumerator FlashCollapse(List<Sprite> sprites, float duration)
    {
        flashing = true;

        // 先把叠加态的渐变关掉，不然会和闪烁打架
        var fader = Body.GetComponent<IconFader>();
        if (fader != null) fader.enabled = false;

        float t = 0f;
        const float interval = 0.028f;   // 极快：每 28ms 换一次
        int i = 0;

        while (t < duration)
        {
            // 一半概率显示图标，一半概率空白
            bool blank = (i % 2 == 1);
            if (blank)
            {
                Body.color = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                var s = sprites[i % sprites.Count];
                Body.sprite = s;
                Body.color = new Color(1f, 1f, 1f, 1f);
            }

            i++;
            t += interval;
            yield return new WaitForSeconds(interval);
        }

        flashing = false;
        flashRoutine = null;
        Refresh();          // 落到最终状态
    }

    System.Collections.IEnumerator FlashAndShake()
    {
        Vector3 baseRoot = transform.localPosition;
        const float dur = 0.22f;
        float t = 0f;

        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);

            if (Body != null)
            {
                var c = Color.Lerp(new Color(1f, 0.45f, 0.45f), Color.white, k);
                Body.color = new Color(c.r, c.g, c.b, Body.color.a);
            }

            float amp = Mathf.Sin(k * Mathf.PI) * 0.10f;
            transform.localPosition = baseRoot + new Vector3(
                Mathf.Sin(t * 90f) * amp, Mathf.Cos(t * 70f) * amp * 0.6f, 0f);

            yield return null;
        }

        transform.localPosition = baseRoot;
        Refresh();
        hitRoutine = null;
    }
}
