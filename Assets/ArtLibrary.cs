// ArtLibrary.cs  —  按名字从 Resources 取图，取不到就用白方块兜底
//
// 目录约定（都在 Assets/Resources/ 下）：
//   Sprites/units/blue_<kind>.png     己方单位
//   Sprites/units/red_<kind>.png      敌方单位
//   Sprites/cards/<card>.png          卡面
//   Sprites/bg/cosmo.png              棋盘背景
//
// 缺图不会报错，只是画成白方块 —— 所以可以边画边接。

using System.Collections.Generic;
using UnityEngine;

public static class ArtLibrary
{
    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
    static Sprite fallback;

    /// <summary>白方块兜底（1x1 白纹理）</summary>
    public static Sprite Fallback
    {
        get
        {
            if (fallback == null)
            {
                var tex = new Texture2D(4, 4);
                var px = new Color32[16];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px);
                tex.filterMode = FilterMode.Point;
                tex.Apply();
                fallback = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            }
            return fallback;
        }
    }

    static Sprite Load(string path)
    {
        if (cache.TryGetValue(path, out var s)) return s;
        s = Resources.Load<Sprite>(path);
        cache[path] = s;
        return s;
    }

    /// <summary>UnitKind → 文件名后缀</summary>
    public static string UnitKey(UnitKind k)
    {
        switch (k)
        {
            case UnitKind.Pike:     return "pike";
            case UnitKind.Cleave:   return "cleave";
            case UnitKind.Shield:   return "shield";
            case UnitKind.Cannon:   return "cannon";
            case UnitKind.Archer:   return "archer";
            case UnitKind.Rider:    return "rider";
            case UnitKind.Assassin: return "assassin";
            case UnitKind.Demon:    return "demon";
            case UnitKind.Flag:     return "flag";
            default:                return "pike";
        }
    }

    public static Sprite Unit(Team team, UnitKind kind)
    {
        string teamPart = team == Team.Player ? "blue" : "red";
        var s = Load($"Sprites/units/{teamPart}_{UnitKey(kind)}");

        // 己方缺深蓝图时，退到浅蓝
        if (s == null && team == Team.Player)
            s = Load($"Sprites/units/lightblue_{UnitKey(kind)}");

        // 敌方缺红图时（比如恶魔还没画），先借用己方那套
        if (s == null && team == Team.Enemy)
        {
            s = Load($"Sprites/units/blue_{UnitKey(kind)}");
            if (s == null) s = Load($"Sprites/units/lightblue_{UnitKey(kind)}");
        }

        return s;
    }

    public static bool HasUnitArt(Team team, UnitKind kind)
        => Unit(team, kind) != null;

    public static Sprite Card(CardKind kind)
    {
        string name;
        switch (kind)
        {
            case CardKind.Interfere:             name = "interfere"; break;
            case CardKind.InterfereConstructive: name = "interfere"; break;  // 暂时共用同一张卡面
            case CardKind.Entangle:              name = "entangle";  break;
            case CardKind.Teleport:              name = "teleport";  break;
            case CardKind.Superpose:             name = "superpose"; break;
            case CardKind.BlackHole:             name = "blackhole"; break;
            default:                             name = "interfere"; break;
        }
        return Load($"Sprites/cards/{name}");
    }

    public static Sprite Background => Load("Sprites/bg/cosmo");

    /// <summary>弓手落点上的瞄准图标（手绘素材，没有时退回程序生成的圆环）</summary>
    public static Sprite Aim => Load("Sprites/ui/aim");

    // =====================================================================
    // 程序生成的圆环（弓手瞄准标记用）
    // =====================================================================
    static Sprite ring;

    public static Sprite Ring
    {
        get
        {
            if (ring != null) return ring;

            const int S = 48;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];

            float cx = S * 0.5f, cy = S * 0.5f;
            float outer = S * 0.5f - 1f;
            float inner = outer * 0.58f;

            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));

                    byte a = 0;
                    if (d <= outer) a = 255;
                    if (d <= inner) a = 0;                    // 挖空中心 → 只剩环
                    // 内外各软化 1.5px，避免锯齿
                    if (d > outer - 1.5f && d <= outer) a = (byte)(255 * (outer - d) / 1.5f);
                    if (d > inner && d < inner + 1.5f) a = (byte)(255 * (d - inner) / 1.5f);

                    px[y * S + x] = new Color32(255, 255, 255, a);
                }

            tex.SetPixels32(px);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();

            ring = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S); // PPU=S → 1×1 世界单位
            return ring;
        }
    }

    // =====================================================================
    // 字体
    //
    // ⚠️ 运行时 AddComponent<Text>() 拿到的 Text，font 是 null。
    //    Unity 只在编辑器里手动 Add Component 时才填默认 Arial。
    //    所以必须自己兜底，否则卡面上一个字都不会显示。
    // =====================================================================
    static Font cachedFont;

    public static Font UIFont()
    {
        if (cachedFont != null) return cachedFont;

        // (1) 你自己放的字体（可选）：Assets/Resources/Fonts/ui.ttf
        cachedFont = Resources.Load<Font>("Fonts/ui");
        if (cachedFont != null) return cachedFont;

        // (2) 系统里更好看的字体。Unity 内置 Arial 在小字号下很糊，
        //     Windows 上的 Segoe UI 会清晰很多。
        string[] candidates =
        {
            "Segoe UI", "Segoe UI Semibold", "Microsoft YaHei UI", "Microsoft YaHei",
            "Noto Sans", "Helvetica Neue", "Verdana", "Tahoma", "Arial"
        };

        try
        {
            var installed = new HashSet<string>(Font.GetOSInstalledFontNames());
            foreach (var name in candidates)
            {
                if (!installed.Contains(name)) continue;
                var f = Font.CreateDynamicFontFromOSFont(name, 22);
                if (f != null)
                {
                    cachedFont = f;
                    return f;
                }
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[ArtLibrary] OS font enumeration failed: " + e.Message);
        }

        // (3) Unity builtin (2023+ LegacyRuntime, 2022 and older Arial)
        cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (cachedFont == null) cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

        // (4) last resort
        if (cachedFont == null) cachedFont = Font.CreateDynamicFontFromOSFont("Arial", 22);

        if (cachedFont == null)
            Debug.LogError("[ArtLibrary] no usable font found; UI text will be invisible.");


        return cachedFont;
    }
}
