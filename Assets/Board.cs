// Board.cs  —  8×8 网格
//
// 只负责三件事：边界判断、格子上的单位、格子列表。
// 渲染不在这里（由 GameManager 的 BoardView 部分负责）。

using System.Collections.Generic;
using UnityEngine;

public class Board
{
    public const int Size = 8;

    readonly Unit[,] grid = new Unit[Size, Size];

    public bool InBounds(Vector2Int p)
        => p.x >= 0 && p.x < Size && p.y >= 0 && p.y < Size;

    public Unit UnitAt(Vector2Int p)
        => InBounds(p) ? grid[p.x, p.y] : null;

    public void Place(Unit u, Vector2Int p)
    {
        if (!InBounds(p)) return;
        u.Pos = p;

        // 体型可能占多格（盾兵 1×2）：每一格都指向同一个单位
        foreach (var t in u.OccupiedTiles())
            if (InBounds(t)) grid[t.x, t.y] = u;
    }

    public void Remove(Unit u)
    {
        if (u == null) return;
        foreach (var t in u.OccupiedTiles())
            if (InBounds(t) && grid[t.x, t.y] == u) grid[t.x, t.y] = null;
    }

    /// <summary>单独清掉一格（体型缩小时用：旧的多出来的那一格要释放）</summary>
    public void ClearTile(Vector2Int t)
    {
        if (InBounds(t)) grid[t.x, t.y] = null;
    }

    public void Move(Unit u, Vector2Int to)
    {
        Remove(u);
        Place(u, to);
    }

    /// <summary>两个单位交换位置（恶魔的换位）</summary>
    public void Swap(Unit a, Unit b)
    {
        if (a == null || b == null || a == b) return;
        if (!InBounds(a.Pos) || !InBounds(b.Pos)) return;

        var pa = a.Pos;
        var pb = b.Pos;

        // ⚠️ 必须按 OccupiedTiles 清，不能只清锚点 ——
        //    否则和 2 格宽的盾兵换位会让它同时存在于两个不相邻的格子。
        foreach (var t in a.OccupiedTiles())
            if (InBounds(t) && grid[t.x, t.y] == a) grid[t.x, t.y] = null;
        foreach (var t in b.OccupiedTiles())
            if (InBounds(t) && grid[t.x, t.y] == b) grid[t.x, t.y] = null;

        a.Pos = pb;
        foreach (var t in a.OccupiedTiles())
            if (InBounds(t)) grid[t.x, t.y] = a;

        b.Pos = pa;
        foreach (var t in b.OccupiedTiles())
            if (InBounds(t)) grid[t.x, t.y] = b;
    }

    public void Clear()
    {
        for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
                grid[x, y] = null;
    }

    public IEnumerable<Unit> AllUnits()
    {
        for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
                if (grid[x, y] != null) yield return grid[x, y];
    }

    public List<Unit> UnitsOf(Team t)
    {
        var res = new List<Unit>();
        foreach (var u in AllUnits())
        {
            if (u.Team != t || !u.IsAlive) continue;
            // 2 格宽的单位会在 AllUnits 里出现两次，去重
            if (!res.Contains(u)) res.Add(u);
        }
        return res;
    }

    public bool IsEmpty(Vector2Int p) => InBounds(p) && grid[p.x, p.y] == null;
}
