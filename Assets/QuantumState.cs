// QuantumState.cs  —  叠加态的核心
//
// 设计意图（读这个再改代码）：
//   一个单位的「叠加态」= 每个兵种上挂一个权重，权重和为 1。
//   观察  = 按权重随机抽一个兵种，抽完权重塌成 100%（坍缩）。
//   干涉  = 直接指定成某个兵种，不掷骰（这是「第二次魔摇」）。
//   叠加卡 = 把权重往某个兵种挪一点。
//
// 为什么需要「干涉」这个操作：
//   如果只有「观察」，那这个状态和一个骰子没有区别——
//   而骰子是经典概率，不是量子叠加。
//   干涉让玩家能「不掷骰而确定」，这是概率做不到的事，
//   也是玩家亲手验证「叠加态 ≠ 概率」的唯一渠道。

using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[Serializable]
public class QuantumState
{
    readonly Dictionary<UnitKind, float> weights = new Dictionary<UnitKind, float>();

    public bool IsCollapsed { get; private set; }
    public UnitKind CollapsedKind { get; private set; } = UnitKind.None;

    // 安全取值（不用 GetValueOrDefault，兼容老版本 Unity）
    float W(UnitKind k) => weights.ContainsKey(k) ? weights[k] : 0f;

    public int KindCount => weights.Count;

    public static QuantumState Definite(UnitKind kind)
    {
        var q = new QuantumState();
        q.SetDefinite(kind);
        return q;
    }

    /// <summary>叠加态：传入若干 (兵种, 权重)，自动归一化</summary>
    public static QuantumState Spread(params (UnitKind kind, float w)[] parts)
    {
        var q = new QuantumState();
        float sum = 0f;
        foreach (var p in parts)
        {
            if (p.w <= 0f) continue;
            float cur = q.W(p.kind);
            q.weights[p.kind] = cur + p.w;
            sum += p.w;
        }
        if (sum <= 0f) { q.SetDefinite(UnitKind.Pike); return q; }
        var keys = new List<UnitKind>(q.weights.Keys);
        foreach (var k in keys) q.weights[k] /= sum;
        return q;
    }

    void SetDefinite(UnitKind kind)
    {
        weights.Clear();
        weights[kind] = 1f;
        IsCollapsed = true;
        CollapsedKind = kind;
    }

    // ---------- 查询 ----------

    public float WeightOf(UnitKind kind) => W(kind);

    public UnitKind MostLikely()
    {
        UnitKind best = UnitKind.None;
        float bw = -1f;
        foreach (var kv in weights)
            if (kv.Value > bw) { bw = kv.Value; best = kv.Key; }
        return best;
    }

    public bool Has(UnitKind kind) => W(kind) > 0f;

    public IEnumerable<UnitKind> Kinds => weights.Keys;

    /// <summary>用于「行动点消耗 = 基础 × 概率」那条规则</summary>
    public float WeightOfCurrent()
    {
        if (IsCollapsed) return 1f;
        return Mathf.Max(0.01f, W(MostLikely()));
    }

    // ---------- 改变状态 ----------

    /// <summary>观察：按权重抽一个结果并坍缩。已坍缩则原样返回。</summary>
    public UnitKind Observe()
    {
        if (IsCollapsed) return CollapsedKind;

        float r = UnityEngine.Random.value;
        float acc = 0f;
        UnitKind picked = MostLikely();
        foreach (var kv in weights)
        {
            acc += kv.Value;
            if (r <= acc) { picked = kv.Key; break; }
        }
        SetDefinite(picked);
        return picked;
    }

    /// <summary>干涉（第二次魔摇）：直接指定兵种，不掷骰。</summary>
    public void Interfere(UnitKind kind) => SetDefinite(kind);

    /// <summary>
    /// 干涉：把 kind 的权重设成 target（0~1），其余等比分配。
    ///   target = 1  → 完美相长，变成确定态（但不是「观测」来的）
    ///   target = 0  → 完美相消，这个兵种彻底消失
    /// 整个过程**不掷骰**，这是它和「观测」的根本区别。
    /// </summary>
    public void InterfereTo(UnitKind kind, float target)
    {
        target = Mathf.Clamp01(target);
        if (!weights.ContainsKey(kind)) weights[kind] = 0f;

        float othersSum = 0f;
        foreach (var kv in weights) if (kv.Key != kind) othersSum += kv.Value;

        if (othersSum <= 1e-6f)
        {
            if (target >= 1f) SetDefinite(kind);
            return;
        }

        float rest = 1f - target;
        float scale = rest / othersSum;

        var keys = new List<UnitKind>(weights.Keys);
        foreach (var k in keys)
            weights[k] = (k == kind) ? target : weights[k] * scale;

        // 清掉被压到 0 的项（相消）
        for (int i = keys.Count - 1; i >= 0; i--)
            if (weights[keys[i]] <= 1e-6f) weights.Remove(keys[i]);

        if (weights.Count == 1)
        {
            UnitKind only = UnitKind.None;
            foreach (var k in weights.Keys) only = k;
            IsCollapsed = true;
            CollapsedKind = only;
        }
        else
        {
            Normalize();
        }
    }

    /// <summary>叠加卡：往某兵种挪 amount（0~1）的剩余概率。</summary>
    public void Bias(UnitKind kind, float amount)
    {
        if (IsCollapsed) return;
        amount = Mathf.Clamp01(amount);
        float old = W(kind);
        float rest = 1f - old;
        float newW = Mathf.Clamp01(old + amount * rest);
        if (rest <= 1e-6f) { SetDefinite(kind); return; }

        float scale = (1f - newW) / rest;
        var keys = new List<UnitKind>(weights.Keys);
        foreach (var k in keys)
            if (k != kind) weights[k] *= scale;
        weights[kind] = newW;
        Normalize();
    }

    /// <summary>
    /// 相长干涉：把 kind 的概率**绝对**加上 delta（不是按剩余比例），
    /// 其余兵种等比缩减。例如 0.2 + 0.5 → 0.7。
    /// </summary>
    public void BiasAbsolute(UnitKind kind, float delta)
    {
        if (IsCollapsed) return;
        SetWeight(kind, W(kind) + delta);
    }

    /// <summary>
    /// 把 kind 的概率直接设成 target（0~1），其余兵种等比填补/缩减。
    /// 退相干每回合 +10% 用的就是这个。
    /// </summary>
    public void SetWeight(UnitKind kind, float target)
    {
        if (IsCollapsed) return;

        target = Mathf.Clamp01(target);
        if (!weights.ContainsKey(kind)) weights[kind] = 0f;

        float old = W(kind);
        float rest = 1f - old;

        if (rest <= 1e-6f) { SetDefinite(kind); return; }

        float scale = (1f - target) / rest;
        var keys = new List<UnitKind>(weights.Keys);
        foreach (var k in keys)
            if (k != kind) weights[k] *= scale;
        weights[kind] = target;

        PruneAndNormalize();
    }

    /// <summary>
    /// 相消干涉：把 kind 从分布里**整个删掉**，其余按原比例放大填补空缺。
    /// 如果删完只剩一种，状态变为确定。
    /// </summary>
    public void CancelKind(UnitKind kind)
    {
        if (IsCollapsed) return;
        if (!weights.ContainsKey(kind)) return;

        weights.Remove(kind);

        if (weights.Count == 0)
        {
            // 理论上不会发生（至少两种兵），兜底
            SetDefinite(kind);
            return;
        }

        PruneAndNormalize();
    }

    /// <summary>清掉 0 权重项；只剩一种就定为确定态</summary>
    void PruneAndNormalize()
    {
        var keys = new List<UnitKind>(weights.Keys);
        for (int i = keys.Count - 1; i >= 0; i--)
            if (weights[keys[i]] <= 1e-6f) weights.Remove(keys[i]);

        if (weights.Count == 1)
        {
            UnitKind only = UnitKind.None;
            foreach (var k in weights.Keys) only = k;
            IsCollapsed = true;
            CollapsedKind = only;
            weights.Clear();
            weights[only] = 1f;
        }
        else
        {
            Normalize();
        }
    }

    void Normalize()
    {
        float sum = 0f;
        foreach (var kv in weights) sum += kv.Value;
        if (sum <= 0f) return;
        var keys = new List<UnitKind>(weights.Keys);
        foreach (var k in keys) weights[k] /= sum;
    }

    public QuantumState Clone()
    {
        var q = new QuantumState();
        foreach (var kv in weights) q.weights[kv.Key] = kv.Value;
        q.IsCollapsed = IsCollapsed;
        q.CollapsedKind = CollapsedKind;
        return q;
    }

    public override string ToString()
    {
        var sb = new StringBuilder();
        foreach (var kv in weights)
            sb.Append(UnitDef.Short(kv.Key)).Append(' ')
              .Append(Mathf.RoundToInt(kv.Value * 100)).Append("%  ");
        return sb.ToString().Trim();
    }

    /// <summary>例如 "Pike 70% / Cannon 30%"；已确定就只返回兵种名</summary>
    public string Describe()
    {
        if (IsCollapsed) return UnitDef.Short(CollapsedKind);

        var parts = new List<string>();
        foreach (var kv in weights)
            parts.Add(UnitDef.Short(kv.Key) + " " + Mathf.RoundToInt(kv.Value * 100) + "%");
        parts.Sort();                       // 固定顺序，避免每次刷新跳动
        return string.Join(" / ", parts.ToArray());
    }

    /// <summary>当前分布里最强的那个兵种（退相干用）</summary>
    public UnitKind Strongest()
    {
        UnitKind best = UnitKind.None;
        int bestPower = int.MinValue;
        foreach (var kv in weights)
        {
            int p = UnitDef.Get(kv.Key).Power;
            if (p > bestPower) { bestPower = p; best = kv.Key; }
        }
        return best;
    }

    /// <summary>分布里是否含有廉价近战</summary>
    public bool HasCheap()
    {
        foreach (var kv in weights)
            if (UnitDef.Get(kv.Key).Cheap) return true;
        return false;
    }
}
