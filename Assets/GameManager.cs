// GameManager.cs  —  回合循环 + 输入 + 敌台 + HUD   (v0.3)
//
// v0.3 的四处改动：
//   1. 己方单位「最低血量」降到 0 时不消失，而是**强制坍缩伤害来源**，
//      坍缩后重算全局，再由结果决定生死（级联，见 ResolveCascade）
//   2. 敌人不再直接生成，而是发到玩家手上，由玩家部署到上半场
//   3. 筹码 → **玩家血量**；掉血来源：旗帜被毁 / 敌方棋子压手超时
//   4. 新增**旗帜**：部署后 6 回合自然消失（无惩罚），被摧毁则掉血
//
// 用法：空场景 → 空物体挂这个脚本 → Play（全部运行时生成）
//
// 时序（重要）：
//   己方死亡发生在**敌方回合结束后**（ResolveCascade）
//   敌方死亡发生在**玩家回合中**（DoAttack 立刻移除）

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    // ---------- 可调参数 ----------
    public int MaxHp = 10;             // 玩家血量上限

    // ----- 友军发放：第 1 回合就来第一张，之后间隔 3、2、3、2… 交替 -----
    public int FirstFriendlyTurn = 1;
    public int FriendlyGapA = 3;       // 第一个间隔
    public int FriendlyGapB = 2;       // 第二个间隔

    // ----- 敌军发放：每回合都给，>N 回合后加倍 -----
    public int EnemyPerTurn = 1;
    public int EnemyRampTurn = 10;
    public int EnemyPerTurnAfter = 2;

    public int CardEveryTurns = 1;     // 每几回合发一张卡（1 = 每回合）
    public int CardHandMax = -1;       // 手牌上限；-1 = 不限

    // ----- 刺客检索范围：自身所在列 ±N 列 -----
    public int AssassinColumnReach = 2;
    public int FlagEveryTurns = 2;     // 每几回合发一面旗
    public int FlagLifetime = 7;       // 旗帜在场上活几回合
    public int FlagLossHp = 3;         // 旗帜被摧毁扣几点血
    public int EnemyHandTtl = 3;       // 敌方棋子压手超过几回合开始扣血
    public int EnemyHandLossHp = 1;    // 压手超时扣几点血

    // ----- 行动点：持久池，不再每回合重置 -----
    public int APStart = 3;            // 开局行动点
    public int APGainPerTurn = 2;      // 每回合增加
    public int APMax = 7;              // 持有上限
    public int DeployCost = 1;         // 部署一个棋子消耗
    public int CardCost = 1;           // 打出一张卡消耗

    // ----- 发放上限（手上 + 场上合计）-----
    public int CapCheapMelee = 5;      // Pike / Cleave / Shield
    public int CapMid = 3;             // Cannon / Archer / Rider
    public int CapHeavy = 2;           // Assassin / Demon

    // ----- 退相干 -----
    public int DecohereStartTurn = 2;  // 存活超过几回合开始退相干
    public float DecoherePerTurn = 0.10f;
    public float DecohereCap = 0.90f;

    // ---------- 运行时 ----------
    Board board;
    Camera cam;
    Sprite white;
    HandUI handUI;
    bool animating;          // 卡牌动画期间锁输入
    public Font uiFont;      // 可留空：会去 Resources/Fonts/ui 找

    readonly List<SpriteRenderer> tileSr = new List<SpriteRenderer>();
    readonly List<HandItem> hand = new List<HandItem>();

    int playerHp;
    int turn;
    Phase phase = Phase.Deploy;
    int ap;
    int selectedHand = -1;
    Unit selectedUnit;
    Unit lastActed;          // the friendly unit the player moved / attacked with last
    // 量子卡预览：第一次点目标只显示范围，第二次点同一个目标才生效
    bool previewReady;
    Vector2Int previewTile;
    readonly List<Vector2Int> previewTiles = new List<Vector2Int>();
    // 选中敌人的红色范围：每一格 → 能打到它的兵种列表
    readonly Dictionary<Vector2Int, List<UnitKind>> hotKinds = new Dictionary<Vector2Int, List<UnitKind>>();

    Unit entangleA, entangleB;   // 纠缠卡的两步选择
    Unit tpA, tpB, tpC;          // 隐形传态卡的选择（A-B 纠缠对 + C）

    // =====================================================================
    // 弓手：箭矢延迟到下一回合开始时落地
    // =====================================================================
    class PendingArrow
    {
        public Team Team;
        public Vector2Int Tile;
        public int Damage;
        public UnitKind Kind;
        public Unit Source;      // 敌方射的箭要知道是谁射的（条件伤害用）
        public int AttackId;     // 这次射击的攻击事件编号
        public GameObject Marker; // 落点上那个瞄准圆环
    }

    // 攻击事件编号：同一个敌人同一次开火的所有分支共享一个编号
    int nextAttackId = 1;
    int NewAttackId() => nextAttackId++;

    // 友军发放节奏（间隔 3、2、3、2… 交替）
    int nextFriendlyTurn = 1;
    int friendlyGapIdx;        // 0 → 用 GapA(3)，1 → 用 GapB(2)

    // 重铸：每弃掉两张量子卡换一张新的
    int discardedCards;
    public int ReforgeEvery = 2;

    readonly List<PendingArrow> arrows = new List<PendingArrow>();

    void QueueArrow(Team team, Vector2Int tile, int dmg, UnitKind kind, Unit source)
    {
        arrows.Add(new PendingArrow
        {
            Team = team,
            Tile = tile,
            Damage = dmg,
            Kind = kind,
            Source = source,
            AttackId = NewAttackId(),
            Marker = CreateAimMarker(tile, team)
        });
        msg = $"Arrow in the air -> {tile.x},{tile.y} (lands next turn)";
    }

    /// <summary>落点上的瞄准标记（弓手专用，用手绘准星素材；素材缺失时退回程序生成的圆环）</summary>
    GameObject CreateAimMarker(Vector2Int tile, Team shooterTeam)
    {
        var go = new GameObject($"Aim_{tile.x}_{tile.y}");
        go.transform.SetParent(transform, false);
        go.transform.position = new Vector3(tile.x, tile.y, 0f);
        go.transform.localScale = Vector3.one * 0.62f;

        var sr = go.AddComponent<SpriteRenderer>();

        var art = ArtLibrary.Aim;
        sr.sprite = art != null ? art : ArtLibrary.Ring;

        // 准星素材本身就是红色。玩家射出的箭用原色；敌方的箭压暗一档（红色无法
        // 相乘成橙色，所以靠明度区分——两边落点本来也分区，不会看混）。
        sr.color = shooterTeam == Team.Player
            ? new Color(1f, 1f, 1f, 0.92f)
            : new Color(0.62f, 0.38f, 0.38f, 0.78f);

        sr.sortingOrder = 30;      // 画在棋子之上

        return go;
    }

    void DestroyAimMarkers()
    {
        foreach (var a in arrows)
            if (a.Marker != null) Destroy(a.Marker);
    }

    /// <summary>下一回合开始时，把所有在飞的箭结算掉</summary>
    void ResolveArrows()
    {
        if (arrows.Count == 0) return;

        foreach (var a in arrows)
        {
            var u = board.UnitAt(a.Tile);
            if (u == null || u.IsDying || u.Team == a.Team) continue;

            if (a.Team == Team.Player)
            {
                // 玩家的箭：直接伤害敌人
                u.DamageTaken += a.Damage;
                u.BaseHp = u.Q.IsCollapsed ? u.HpOfKind(u.Q.CollapsedKind) : u.EnemyHpMax;
                u.Refresh();
                u.PlayHit(a.Damage, new Color(1f, 0.92f, 0.55f));

                if (!u.Q.IsCollapsed && u.AnyBranchDead)
                {
                    var k = u.Q.Observe();
                    CollapseSource(u, k);
                }
                if (u.BaseHp <= 0) KillEnemy(u);
            }
            else
            {
                // 敌方的箭：走条件伤害（射手如果已经死了，这支箭就不算数）
                if (a.Source == null || a.Source.IsDying) continue;
                u.AddClaim(a.Source, a.Kind, a.Damage, a.AttackId);
                u.ShowPendingHit(a.Damage);
            }
        }

        DestroyAimMarkers();
        arrows.Clear();
        ResolveCascade();
        msg = "Arrows landed";
    }
    readonly HashSet<Vector2Int> moveTiles = new HashSet<Vector2Int>();
    readonly HashSet<Vector2Int> attackTiles = new HashSet<Vector2Int>();
    readonly HashSet<Vector2Int> swapTiles = new HashSet<Vector2Int>();   // 恶魔换位目标
    readonly HashSet<Vector2Int> teleportTiles = new HashSet<Vector2Int>(); // 刺客背后瞬移点
    readonly Dictionary<Vector2Int, Unit> teleportHosts = new Dictionary<Vector2Int, Unit>(); // 那一格是谁的背后
    string msg = "";

    static readonly Color C_TileDefault     = new Color(0.42f, 0.36f, 0.58f);
    static readonly Color C_TileMove        = new Color(0.30f, 0.75f, 0.45f);
    static readonly Color C_TileAttack      = new Color(0.30f, 0.55f, 0.85f);
    static readonly Color C_TileSwap        = new Color(0.35f, 0.78f, 0.78f); // 青：换位目标
    static readonly Color C_TileTeleport    = new Color(0.72f, 0.42f, 0.88f); // 紫罗兰：刺客瞬移点
    static readonly Color C_TileDangerFaint = new Color(0.56f, 0.34f, 0.42f); // 全程浅红：敌方总威胁范围
    static readonly Color C_TileEnemyZone   = new Color(0.30f, 0.26f, 0.36f);

    // =====================================================================
    void Awake()
    {
        var tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, Color.white);
        tex.filterMode = FilterMode.Point;
        tex.Apply();
        white = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);

        cam = new GameObject("Main Camera").AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.orthographic = true;
        // ★ 相机上移 + 略微拉远，让棋盘不被底部手牌挡住
        //   手牌半掩露出的高度约屏高的 25%，这样它正好停在 y=0 以下
        cam.backgroundColor = new Color(0.10f, 0.09f, 0.14f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.orthographicSize = 5.8f;
        cam.transform.position = new Vector3(3.5f, 2.6f, -10f);

        board = new Board();
        BuildTileVisuals();
        BuildBackdrop();

        // ★ 手牌 UI（Canvas + 卡牌动画 + 背景图）
        var uiGo = new GameObject("UI");
        uiGo.transform.SetParent(transform, false);
        handUI = uiGo.AddComponent<HandUI>();
        handUI.Init(uiFont);
        handUI.OnCardClicked = OnHandCardClicked;

        // ★ 背景音乐：从 Resources/Audio/bgm 加载，循环播放（开局后才开始）
        var audioGo = new GameObject("BGM");
        audioGo.transform.SetParent(transform, false);
        bgm = audioGo.AddComponent<AudioSource>();
        bgm.clip = Resources.Load<AudioClip>("Audio/bgm");
        bgm.loop = true;
        bgm.playOnAwake = false;
        bgm.spatialBlend = 0f;          // 2D，不做空间衰减
        bgm.volume = BGMVolume;
        if (bgm.clip == null)
            Debug.LogWarning("[BGM] Resources/Audio/bgm not found - music disabled");

        playerHp = MaxHp;
        ap = APStart;
        turn = 0;
        nextFriendlyTurn = FirstFriendlyTurn;
        friendlyGapIdx = 0;
        discardedCards = 0;

        // ★ HUD（行动点/血量面板、回合数、回合横幅、主界面）
        var hudGo = new GameObject("HUD");
        hudGo.transform.SetParent(transform, false);
        hud = hudGo.AddComponent<HudUI>();
        hud.Init(uiFont);
        hud.OnPlay = BeginGame;
        hud.OnRestart = RestartGame;
        hud.OnBackToMenu = BackToMainMenu;
        hud.OnEndTurn = EndTurn;

        RefreshHud();
    }

    HudUI hud;
    bool gameStarted;

    // 背景音乐（循环）：开局后播放，回主界面停下
    AudioSource bgm;
    public float BGMVolume = 0.35f;

    /// <summary>主界面按下 PLAY 之后才真正开局</summary>
    void BeginGame()
    {
        if (gameStarted) return;
        gameStarted = true;
        if (hud != null) hud.SetInGameMenuVisible(true);

        if (bgm != null && bgm.clip != null && !bgm.isPlaying) bgm.Play();

        StartTurn();
    }

    /// <summary>游戏结束：统一入口，弹窗 + 停掉输入</summary>
    void TriggerGameOver(string reason)
    {
        phase = Phase.GameOver;
        animating = false;
        ClearSelection();
        if (hud != null)
        {
            hud.SetEndTurnEnabled(false);
            hud.ShowGameOver(reason);
        }
        RefreshHud();
    }

    /// <summary>把战场和数值全部清空，回到「还没开局」的状态</summary>
    void FullReset()
    {
        StopAllCoroutines();
        animating = false;

        // 清单位
        foreach (var u in new List<Unit>(board.AllUnits()))
        {
            if (u == null) continue;
            u.BreakEntangle();
            u.IsDying = true;
            board.Remove(u);
            Destroy(u.gameObject);
        }
        board.Clear();

        // 清在飞的箭和瞄准标记
        DestroyAimMarkers();
        arrows.Clear();

        // 清手牌与各种选择状态
        hand.Clear();
        selectedHand = -1;
        entangleA = entangleB = null;
        tpA = tpB = tpC = null;
        previewReady = false;
        previewTiles.Clear();
        lastActed = null;
        selectedUnit = null;
        moveTiles.Clear();
        attackTiles.Clear();
        swapTiles.Clear();
        teleportTiles.Clear();
        teleportHosts.Clear();

        // 重置数值
        playerHp = MaxHp;
        ap = APStart;
        turn = 0;
        msg = "";

        // 重置发放节奏与重铸计数
        nextFriendlyTurn = FirstFriendlyTurn;
        friendlyGapIdx = 0;
        discardedCards = 0;

        // 让 HUD 的缓存失效，下一帧一定会重画
        lastAp = int.MinValue;
        lastHp = int.MinValue;
        lastTurn = int.MinValue;
        lastMsg = null;
        lastPhase = (Phase)(-1);
        lastSelectedHand = int.MinValue;

        RefreshTiles();
        RefreshHand();

        if (hud != null) hud.HideGameOver();

        RefreshHud();
    }

    /// <summary>重新开始</summary>
    void RestartGame()
    {
        FullReset();
        gameStarted = true;
        if (hud != null) hud.SetInGameMenuVisible(true);
        StartTurn();
    }

    /// <summary>返回主界面</summary>
    void BackToMainMenu()
    {
        FullReset();
        gameStarted = false;
        if (bgm != null && bgm.isPlaying) bgm.Stop();
        if (hud != null)
        {
            hud.SetInGameMenuVisible(false);
            hud.ShowMenu();
        }
    }

    int lastAp = int.MinValue, lastHp = int.MinValue, lastTurn = int.MinValue;
    string lastMsg = null;
    Phase lastPhase = (Phase)(-1);
    int lastSelectedHand = int.MinValue;   // 手上选中的那张牌也算「变了要重画」
    int lastSelectedUnitId;                // 棋盘上选中的单位

    void RefreshHud()
    {
        if (hud == null) return;
        if (ap == lastAp && playerHp == lastHp && turn == lastTurn
            && phase == lastPhase && msg == lastMsg
            && selectedHand == lastSelectedHand
            && (selectedUnit != null ? selectedUnit.GetInstanceID() : 0) == lastSelectedUnitId) return;

        lastAp = ap; lastHp = playerHp; lastTurn = turn;
        lastPhase = phase; lastMsg = msg;
        lastSelectedHand = selectedHand;
        lastSelectedUnitId = selectedUnit != null ? selectedUnit.GetInstanceID() : 0;

        hud.SetStats(ap, APMax, playerHp, MaxHp, Mathf.Max(1, turn), phase.ToString());
        // 棋盘上选中了棋子就显示它；否则显示手牌里选中的那张
        if (selectedUnit != null && !selectedUnit.IsDying) hud.SetUnitInfo(selectedUnit);
        else hud.SetCardInfo(gameStarted ? selectedHand : -1, hand);
        hud.SetEndTurnEnabled(!animating && phase != Phase.EnemyTurn && phase != Phase.GameOver);
    }

    /// <summary>手牌被点击（Canvas 回调）</summary>
    /// <summary>Q 键：弃掉选中的那张量子卡。棋子不能弃。</summary>
    void DiscardSelectedCard()
    {
        if (animating) return;

        if (selectedHand < 0 || selectedHand >= hand.Count)
        { Notice("Select a card first, then press Q to discard"); return; }

        if (hand[selectedHand].Type != HandType.Card)
        { Notice("Only quantum cards can be discarded"); return; }

        var c = hand[selectedHand].Card;
        hand.RemoveAt(selectedHand);
        selectedHand = -1;
        entangleA = null;
        entangleB = null;
        tpA = tpB = tpC = null;
        ClearCardPreview();
        ClearSelection();

        // ★ 重铸：每弃掉 ReforgeEvery 张，换一张新的量子卡
        discardedCards++;
        string extra = "";
        if (discardedCards >= Mathf.Max(1, ReforgeEvery))
        {
            discardedCards -= Mathf.Max(1, ReforgeEvery);
            var newCard = RollCard();
            hand.Add(HandItem.FromCard(newCard));
            extra = $"  |  reforged into {CardDef.Get(newCard).NameEN}";
        }
        else
        {
            extra = $"  ({discardedCards}/{ReforgeEvery} toward a reforge)";
        }

        RefreshHand();
        msg = $"Discarded {CardDef.Get(c).NameEN}" + extra;
        RefreshHud();
    }

    void OnHandCardClicked(int index)
    {
        if (animating) return;
        selectedHand = (selectedHand == index) ? -1 : index;

        // ★ 选中旗帜时给一句警告
        if (selectedHand >= 0 && selectedHand < hand.Count && hud != null)
        {
            var it = hand[selectedHand];
            if (it.Type != HandType.Card && it.Q != null
                && UnitDef.Get(it.Q.MostLikely()).IsFlag)
            {
                hud.Toast("Protect the flag from attack!", 2.6f);
            }
        }
        entangleA = null;          // 换牌就重置两步选择
        entangleB = null;
        tpA = tpB = tpC = null;
        ClearCardPreview();
        ClearSelection();
        RefreshHand();
        RefreshHud();          // card-info box in the top-left relies on this refresh
    }

    void RefreshHand()
    {
        SortHand();
        if (handUI != null) handUI.Refresh(hand, selectedHand);
    }

    /// <summary>
    /// 手牌分区：量子卡 → 我方棋子 → 敌方棋子 → 旗帜。
    /// 同类别内部保持原来的先后顺序（稳定排序），并把 selectedHand 重新映射。
    /// </summary>
    void SortHand()
    {
        if (hand.Count < 2) return;

        var prevSelected = (selectedHand >= 0 && selectedHand < hand.Count) ? hand[selectedHand] : null;

        var indexOf = new Dictionary<HandItem, int>();
        for (int i = 0; i < hand.Count; i++) indexOf[hand[i]] = i;

        hand.Sort((a, b) =>
        {
            int c = a.Category().CompareTo(b.Category());
            if (c != 0) return c;
            return indexOf[a].CompareTo(indexOf[b]);
        });

        selectedHand = prevSelected != null ? hand.IndexOf(prevSelected) : -1;
    }

    /// <summary>
    /// 背景板：世界空间的一张 Sprite，放在棋盘后面（z 更大 = 更远）。
    /// 不能放在 Overlay Canvas 里 —— 那会把整个棋盘盖住。
    /// </summary>
    void BuildBackdrop()
    {
        var spr = ArtLibrary.Background;
        if (spr == null) return;

        var go = new GameObject("Backdrop");
        go.transform.SetParent(transform, false);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = spr;
        sr.sortingOrder = -1000;
        sr.color = new Color(0.62f, 0.62f, 0.70f, 1f);   // 压暗，别抢棋子的视觉

        float h = cam.orthographicSize * 2f;
        float w = h * cam.aspect + 0.5f;
        Vector3 b = spr.bounds.size;
        go.transform.position = new Vector3(cam.transform.position.x,
                                            cam.transform.position.y, 6f);
        go.transform.localScale = new Vector3(w / Mathf.Max(b.x, 0.0001f),
                                              h / Mathf.Max(b.y, 0.0001f), 1f);
    }

    void BuildTileVisuals()
    {
        for (int x = 0; x < Board.Size; x++)
        for (int y = 0; y < Board.Size; y++)
        {
            var go = new GameObject($"Tile_{x}_{y}");
            go.transform.SetParent(transform);
            go.transform.position = new Vector3(x, y, 0f);
            go.transform.localScale = Vector3.one * 0.92f;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = white;
            sr.color = C_TileDefault;
            sr.sortingOrder = 0;
            tileSr.Add(sr);

            var bg = new GameObject("bg");
            bg.transform.SetParent(go.transform);
            bg.transform.localPosition = new Vector3(0, 0, 0.05f);
            bg.transform.localScale = Vector3.one * 1.09f;
            var bgsr = bg.AddComponent<SpriteRenderer>();
            bgsr.sprite = white;
            bgsr.color = new Color(0.18f, 0.16f, 0.22f);
            bgsr.sortingOrder = -1;
        }
    }

    // =====================================================================
    // 回合开始
    // =====================================================================
    void StartTurn()
    {
        turn++;
        phase = Phase.Deploy;

        // ★ 行动点是持久池：每回合 +2，上限 7。
        //   第 1 回合不加成，否则开局就变成 APStart+2 了。
        if (turn > 1) ap = Mathf.Min(ap + APGainPerTurn, APMax);

        // ★ 上一回合射出的箭，这一回合开始时落地
        ResolveArrows();

        // 新回合：所有单位恢复「可移动 / 可攻击」（敌方恶魔也要重置，它每回合只能换一次位）
        foreach (var u in board.AllUnits()) u.ResetTurnFlags();

        // ★ 退相干：每回合给强势那一边 +10%，上限 90%（不再直接坍缩）
        RunDecoherence();

        // ---- 1. 手上敌方棋子计时，超时扣血 ----
        for (int i = hand.Count - 1; i >= 0; i--)
        {
            if (hand[i].Type != HandType.EnemyUnit) continue;
            hand[i].TurnsHeld++;
            if (hand[i].TurnsHeld > EnemyHandTtl)
            {
                LoseHP(EnemyHandLossHp, "enemy piece expired in hand");
                hand.RemoveAt(i);
                msg = $"Held an enemy unit over {EnemyHandTtl} turns, -{EnemyHandLossHp} HP";
            }
        }

        // ---- 2. 场上旗帜倒计时 ----
        foreach (var u in new List<Unit>(board.UnitsOf(Team.Player)))
        {
            if (!u.IsFlag || u.TurnsLeft < 0) continue;
            u.TurnsLeft--;
            u.Refresh();
            if (u.TurnsLeft <= 0)
            {
                board.Remove(u);
                Destroy(u.gameObject);
                msg = "Flag expired on its own (no penalty)";
            }
        }

        // ---- 3. 发己方棋子：第 1 回合第一张，之后间隔 3、2、3、2… 交替 ----
        if (turn == nextFriendlyTurn)
        {
            // ★ 纯随机：在「还有余量的类别」里等概率挑一类，再在这一类里等概率挑一个。
            //   数量由类别上限约束，不再按优先级排序 —— 否则廉价近战→中坚会依次填满，
            //   刺客和恶魔要等第 10 张才可能出现，实际一局根本等不到。
            var q = RollUnit();
            if (q != null) hand.Add(HandItem.PlayerUnit(q));

            int gap = (friendlyGapIdx == 0) ? FriendlyGapA : FriendlyGapB;
            friendlyGapIdx = 1 - friendlyGapIdx;
            nextFriendlyTurn = turn + gap;

            if (msg == "") msg = $"Friendly reinforcement arrives (next at turn {nextFriendlyTurn})";
        }

        // ---- 4. 发敌方棋子：每回合都给；>10 回合后每回合 2 个 ----
        {
            int enemyCount = turn > EnemyRampTurn ? EnemyPerTurnAfter : EnemyPerTurn;
            for (int i = 0; i < enemyCount; i++)
                hand.Add(HandItem.EnemyUnit(RollEnemyState()));
        }

        // ---- 5. 卡牌：每 CardEveryTurns 回合一张（上限由 CardHandMax 控制，-1 = 不限）----
        // ⚠️ 用 (turn-1) % N，不能用 turn % N == 1 —— 当 N = 1 时 turn % 1 恒为 0，永远不发。
        if (CardEveryTurns >= 1
            && (turn - 1) % CardEveryTurns == 0
            && (CardHandMax < 0 || CountCards() < CardHandMax))
            hand.Add(HandItem.FromCard(RollCard()));

        // ---- 6. 旗帜：同样用 (turn-1) % N ----
        if (FlagEveryTurns >= 1 && (turn - 1) % FlagEveryTurns == 0)
            hand.Add(HandItem.PlayerUnit(QuantumState.Definite(UnitKind.Flag)));

        if (playerHp <= 0)
        {
            playerHp = 0;
            phase = Phase.GameOver;
            msg = "You ran out of HP.";
            TriggerGameOver(msg);
        }

        selectedHand = -1;
        ClearSelection();
        RefreshTiles();
        RefreshHand();

        if (hud != null) hud.ShowBanner($"TURN {turn}  —  DEPLOY");
        RefreshHud();
    }

    int CountCards()
    {
        int n = 0;
        foreach (var h in hand) if (h.Type == HandType.Card) n++;
        return n;
    }

    // =====================================================================
    // 己方棋子分类与上限
    // =====================================================================
    public enum UnitClass { CheapMelee, Mid, Heavy, Flag }

    public static UnitClass ClassOf(UnitKind k)
    {
        switch (k)
        {
            case UnitKind.Pike:
            case UnitKind.Cleave:
            case UnitKind.Shield:   return UnitClass.CheapMelee;
            case UnitKind.Cannon:
            case UnitKind.Archer:
            case UnitKind.Rider:    return UnitClass.Mid;
            case UnitKind.Assassin:
            case UnitKind.Demon:    return UnitClass.Heavy;
            default:                return UnitClass.Flag;
        }
    }

    int CapOf(UnitClass c)
    {
        switch (c)
        {
            case UnitClass.CheapMelee: return CapCheapMelee;
            case UnitClass.Mid:        return CapMid;
            case UnitClass.Heavy:      return CapHeavy;
            default:                   return 999;
        }
    }

    /// <summary>这一类现在「手上 + 场上」一共多少</summary>
    int CountClass(UnitClass c)
    {
        int n = 0;

        foreach (var h in hand)
            if (h.Type == HandType.PlayerUnit && h.Q.IsCollapsed && ClassOf(h.Q.CollapsedKind) == c) n++;

        foreach (var u in board.UnitsOf(Team.Player))
            if (u.Type != UnitKind.Flag && ClassOf(u.Type) == c) n++;

        return n;
    }

    bool ClassHasRoom(UnitClass c) => CountClass(c) < CapOf(c);

    /// <summary>己方棋子池：全兵种，不再按回合解锁</summary>
    UnitKind[] PlayerPool()
    {
        return new[]
        {
            UnitKind.Pike, UnitKind.Cleave, UnitKind.Shield, UnitKind.Cannon,
            UnitKind.Archer, UnitKind.Rider, UnitKind.Assassin, UnitKind.Demon
        };
    }

    /// <summary>
    /// 发一个己方棋子：在「类别还有余量」的类别里等概率挑一类，再在这一类里等概率挑一个。
    /// 只有类别上限（廉价近战 5 / 中坚 3 / 重型 2）约束数量，没有优先级。
    /// </summary>
    QuantumState RollUnit()
    {
        var pool = PlayerPool();

        var byClass = new Dictionary<UnitClass, List<UnitKind>>();
        foreach (var c in new[] { UnitClass.CheapMelee, UnitClass.Mid, UnitClass.Heavy })
            byClass[c] = new List<UnitKind>();
        foreach (var k in pool) byClass[ClassOf(k)].Add(k);

        // 只有「池子里确实有这种兵」且「这一类还没到上限」的类别才算候选
        var available = new List<UnitClass>();
        foreach (var c in new[] { UnitClass.CheapMelee, UnitClass.Mid, UnitClass.Heavy })
            if (byClass[c].Count > 0 && ClassHasRoom(c)) available.Add(c);

        if (available.Count == 0) return null;

        var chosen = available[Random.Range(0, available.Count)];
        var candidates = byClass[chosen];
        return QuantumState.Definite(candidates[Random.Range(0, candidates.Count)]);
    }

    /// <summary>
    /// 敌人一定是一强一弱配对。
    /// 弱：Pike / Cleave / Shield      强：其余全部（含刺客）
    /// 强者占 70% ~ 90%。
    /// </summary>
    QuantumState RollEnemyState()
    {
        var weakPool = new List<UnitKind>
        {
            UnitKind.Pike, UnitKind.Cleave, UnitKind.Shield
        };
        var strongPool = new List<UnitKind>
        {
            UnitKind.Cannon, UnitKind.Archer, UnitKind.Rider, UnitKind.Assassin, UnitKind.Demon
        };

        var weak = weakPool[Random.Range(0, weakPool.Count)];
        var strong = strongPool[Random.Range(0, strongPool.Count)];

        float wStrong = Random.Range(0.70f, 0.90f);
        return QuantumState.Spread((strong, wStrong), (weak, 1f - wStrong));
    }

    /// <summary>按 Weight 加权抽卡。黑洞权重 10，所以非常稀有。</summary>
    CardKind RollCard()
    {
        int total = 0;
        foreach (var c in CardDef.All) total += Mathf.Max(0, c.Weight);
        if (total <= 0) return CardKind.Interfere;

        int pick = Random.Range(0, total);
        foreach (var c in CardDef.All)
        {
            int w = Mathf.Max(0, c.Weight);
            if (pick < w) return c.Kind;
            pick -= w;
        }
        return CardDef.All[0].Kind;
    }

    Unit CreateUnitObject()
    {
        var go = new GameObject("Unit");
        go.transform.SetParent(transform);

        var u = go.AddComponent<Unit>();

        var body = new GameObject("body");
        body.transform.SetParent(go.transform);
        body.transform.localScale = Vector3.one * 0.66f;
        u.Body = body.AddComponent<SpriteRenderer>();
        u.Body.sprite = white;
        u.Body.sortingOrder = 5;

        var ghost = new GameObject("ghost");
        ghost.transform.SetParent(go.transform);
        ghost.transform.localScale = Vector3.one * 0.90f;
        u.Ghost = ghost.AddComponent<SpriteRenderer>();
        u.Ghost.sprite = white;
        u.Ghost.sortingOrder = 4;

        // ★ 血条：底 + 填充
        var barBg = new GameObject("hpbar_bg");
        barBg.transform.SetParent(go.transform);
        u.HpBarBg = barBg.AddComponent<SpriteRenderer>();
        u.HpBarBg.sprite = white;
        u.HpBarBg.color = new Color(0.10f, 0.10f, 0.12f, 0.95f);
        u.HpBarBg.sortingOrder = 20;

        var barFill = new GameObject("hpbar_fill");
        barFill.transform.SetParent(go.transform);
        u.HpBarFill = barFill.AddComponent<SpriteRenderer>();
        u.HpBarFill.sprite = white;
        u.HpBarFill.color = new Color(0.35f, 0.85f, 0.45f);
        u.HpBarFill.sortingOrder = 21;

        // ★ 叠加态时压在绿色条下面的「可能损失」暗红段
        var barGhost = new GameObject("hpbar_ghost");
        barGhost.transform.SetParent(go.transform);
        u.HpBarGhost = barGhost.AddComponent<SpriteRenderer>();
        u.HpBarGhost.sprite = white;
        u.HpBarGhost.color = new Color(0.55f, 0.18f, 0.20f, 0.95f);
        u.HpBarGhost.sortingOrder = 20;

        var lab = new GameObject("label");
        lab.transform.SetParent(go.transform);
        u.Label = lab.AddComponent<TextMesh>();
        u.Label.fontSize = 40;
        u.Label.characterSize = 0.09f;
        u.Label.anchor = TextAnchor.MiddleCenter;
        u.Label.alignment = TextAlignment.Center;
        u.Label.color = Color.black;


        return u;
    }

    // =====================================================================
    // 输入
    // =====================================================================
    void LateUpdate()
    {
        // 放在 LateUpdate：一定跑在本帧所有 RefreshTiles 之后，颜色才不会被盖掉
        UpdateCardPreviewTint();
        UpdateHotRangeTint();
    }

    void Update()
    {
        RefreshHud();

        if (!gameStarted) return;

        // ★ Q 键：弃掉当前选中的量子卡（只能弃卡，不能弃棋子）
        if (Input.GetKeyDown(KeyCode.Q)) { DiscardSelectedCard(); return; }

        if (phase == Phase.GameOver || animating) return;

        // ★ 暂停面板打开时，不响应棋盘
        if (hud != null && hud.PauseVisible) return;

        // ★ 鼠标在 Canvas 上（手牌）时，不要当成棋盘点击
        if (HandUI.PointerOverUI()) return;

        if (Input.GetMouseButtonDown(1)) { ClearCardPreview(); ClearSelection(); return; }
        if (!Input.GetMouseButtonDown(0)) return;

        Vector3 w = cam.ScreenToWorldPoint(Input.mousePosition);
        var p = new Vector2Int(Mathf.RoundToInt(w.x), Mathf.RoundToInt(w.y));
        if (!board.InBounds(p)) return;
        OnCellClicked(p);
    }

    void OnCellClicked(Vector2Int p)
    {

        if (selectedHand >= 0)
        {
            if (hand[selectedHand].Type == HandType.Card)
                StartPlayCard(p);
            else
                TryDeploy(p);
            return;
        }

        if (selectedUnit != null)
        {
            if (teleportTiles.Contains(p)) { DoTeleport(p); return; }
            if (moveTiles.Contains(p)) { DoMove(p); return; }
            if (swapTiles.Contains(p)) { DoSwap(p); return; }
            if (attackTiles.Contains(p)) { DoAttack(p); return; }

            // ★ 点到任何单位就切换选中（包括敌人）；只有点空地才取消
            var clicked = board.UnitAt(p);
            if (clicked != null)
            {
                if (clicked.Team == Team.Player) SelectUnit(clicked);
                else SelectEnemy(clicked);
                return;
            }

            ClearSelection();
            return;
        }

        var u = board.UnitAt(p);
        if (u == null) return;
        if (u.Team == Team.Player) SelectUnit(u);
        else SelectEnemy(u);
    }

    /// <summary>
    /// 选中一个敌人：把它的攻击范围涂成亮红。
    /// ⚠️ 这里以前只写了 selectedUnit 却**没有调用 RefreshTiles()**，
    ///    所以点击敌人时格子颜色根本不刷新 —— 要等别的事件顺带调一次才「偶尔生效」。
    /// </summary>
    void SelectEnemy(Unit e)
    {
        ClearSelection();
        selectedUnit = e;

        string kinds = e.Q.Describe();
        int alive = e.TurnsAlive;
        msg = $"Enemy {UnitDef.Short(e.Type)}  ({kinds})  alive {alive} turn(s) - range shown in red";

        RefreshTiles();
        RefreshHud();          // 左上角信息框
    }

    // =====================================================================
    // 部署
    // =====================================================================
    /// <summary>这块区域能不能放下一个 bodyW×bodyH 的单位</summary>
    bool TilesFreeFor(Vector2Int p, int bodyW, int bodyH)
    {
        for (int dx = 0; dx < Mathf.Max(1, bodyW); dx++)
            for (int dy = 0; dy < Mathf.Max(1, bodyH); dy++)
            {
                var t = p + new Vector2Int(dx, dy);
                if (!board.InBounds(t)) return false;
                if (board.UnitAt(t) != null) return false;
            }
        return true;
    }

    /// <summary>
    /// 把 mover 的体型放到 anchor 时是否合法。
    /// ignoreA / ignoreB 是即将一起移动的两个单位（它们原来的格子会被腾空）。
    /// </summary>
    bool FootprintFreeFor(Unit mover, Vector2Int anchor, Unit ignoreA, Unit ignoreB)
    {
        int bw = Mathf.Max(1, mover.BodyW);
        int bh = Mathf.Max(1, mover.BodyH);

        for (int dx = 0; dx < bw; dx++)
            for (int dy = 0; dy < bh; dy++)
            {
                var t = anchor + new Vector2Int(dx, dy);
                if (!board.InBounds(t)) return false;

                var occ = board.UnitAt(t);
                if (occ != null && occ != ignoreA && occ != ignoreB) return false;
            }
        return true;
    }

    /// <summary>a 和 b 交换位置后，两者的体型是否都不越界、不压到第三个单位</summary>
    bool CanSwapFootprints(Unit a, Unit b)
    {
        if (!FootprintFreeFor(a, b.Pos, a, b)) return false;
        if (!FootprintFreeFor(b, a.Pos, a, b)) return false;
        return true;
    }

    void TryDeploy(Vector2Int p)
    {
        var item = hand[selectedHand];
        bool isFlag = item.Type == HandType.PlayerUnit && item.Q.IsCollapsed
                      && item.Q.CollapsedKind == UnitKind.Flag;

        // ★ 部署敌人和旗帜不消耗行动点（它们是负担 / 义务，不该再罚一次）
        int cost = (item.Type == HandType.EnemyUnit || isFlag) ? 0 : DeployCost;

        // 体型按「所有可能兵种里最宽的」算，和 Unit.BodyW 一致
        int bw = 1, bh = 1;
        foreach (var k in item.Q.Kinds)
        {
            var d = UnitDef.Get(k);
            bw = Mathf.Max(bw, d.BodyW);
            bh = Mathf.Max(bh, d.BodyH);
        }
        if (!TilesFreeFor(p, bw, bh)) { msg = "That area is occupied"; return; }
        if (ap < cost) { Notice("Not enough action points to deploy"); return; }

        // 己方（含旗帜）只能放下面 4 排；敌方只能放上面 4 排
        if (item.Type == HandType.PlayerUnit && p.y > 3) { msg = "Friendly units go in the bottom 4 rows"; return; }
        if (item.Type == HandType.EnemyUnit && p.y < 4) { msg = "Enemy units go in the top 4 rows"; return; }

        hand.RemoveAt(selectedHand);
        selectedHand = -1;
        SpendAP(cost);

        Team team = item.Type == HandType.EnemyUnit ? Team.Enemy : Team.Player;
        var facing = team == Team.Player ? Vector2Int.up : Vector2Int.down;

        var u = CreateUnitObject();
        u.Init(team, p, item.Q, facing);

        if (u.IsFlag) u.TurnsLeft = FlagLifetime;

        // 敌人血量固定成两种兵里更厚的那个，避免坍缩把它「治活」
        if (team == Team.Enemy)
        {
            int best = 0;
            foreach (var k in item.Q.Kinds) best = Mathf.Max(best, UnitDef.Get(k).Hp);
            u.BaseHp = best;
        }

        board.Place(u, p);
        u.Refresh();
        msg = "";
        RefreshTiles();
        RefreshHand();
    }

    // =====================================================================
    // 卡牌
    // =====================================================================
    /// <summary>
    /// 其他敌方单位里，站在 target 最高概率兵种 X 的**覆盖范围**（攻击 ∪ 移动）内的那些。
    /// 干涉卡就是作用在这个集合上。
    /// </summary>
    List<Unit> EnemiesInRangeOfTop(Unit target)
    {
        UnitKind x = target.Q.MostLikely();
        var range = CoverageOf(target, x);

        var res = new List<Unit>();
        foreach (var u in board.UnitsOf(Team.Enemy))
            if (u != target && !u.IsDying && range.Contains(u.Pos)) res.Add(u);
        return res;
    }

    /// <summary>Validate only, does not consume the card.</summary>
    bool CanPlayCard(CardKind kind, Vector2Int p)
    {
        var target = board.UnitAt(p);
        switch (kind)
        {
            case CardKind.Interfere:
            case CardKind.InterfereConstructive:
                if (target == null || target.Team != Team.Enemy) { msg = "Pick an enemy unit."; return false; }
                if (target.Q.IsCollapsed) { msg = "It is already definite."; return false; }
                if (EnemiesInRangeOfTop(target).Count == 0)
                {
                    msg = "No other enemy stands in " + UnitDef.Short(target.Q.MostLikely()) + "'s range.";
                    return false;
                }
                return true;

            case CardKind.Superpose:
                if (target == null || target.Team != Team.Enemy) { msg = "Superposition targets an enemy unit."; return false; }
                if (target.Q.IsCollapsed) { msg = "It is already definite."; return false; }
                if (lastActed == null || lastActed.IsDying) { Notice("Move or attack with a friendly unit first."); return false; }
                return true;

            case CardKind.BlackHole:
                return true;

            case CardKind.Entangle:
                if (target == null || target.Team != Team.Enemy) { msg = "Pick an enemy unit."; return false; }
                if (entangleA == null) { msg = "Entanglement links two enemies - pick the first."; return false; }
                if (target == entangleA) { msg = "Pick a different unit."; return false; }
                return true;

            case CardKind.Teleport:
                if (tpA == null || tpB == null) { msg = "Pick an entangled enemy first."; return false; }
                if (tpC == null) { msg = "Now pick the third enemy."; return false; }
                return true;
        }
        return false;
    }

    /// <summary>Apply the card effect (the card is already removed from the hand).</summary>
    void ExecuteCard(CardKind kind, Vector2Int p)
    {
        var target = board.UnitAt(p);

        switch (kind)
        {
            case CardKind.Interfere:
            case CardKind.InterfereConstructive:
            {
                bool constructive = kind == CardKind.InterfereConstructive;
                UnitKind x = target.Q.MostLikely();
                var hit = EnemiesInRangeOfTop(target);

                foreach (var u in hit)
                {
                    if (u.Q.IsCollapsed) continue;
                    if (constructive) u.Q.BiasAbsolute(x, 0.5f);
                    else              u.Q.CancelKind(x);
                    u.Refresh();
                }

                // Any unit driven to a single type collapses, and all HP settles once.
                bool anyCollapsed = false;
                foreach (var u in hit)
                {
                    if (!u.Q.IsCollapsed) continue;
                    CollapseSource(u, u.Q.CollapsedKind);
                    anyCollapsed = true;
                }
                if (anyCollapsed) ResolveCascade();

                msg = (constructive ? "Constructive" : "Destructive")
                      + " interference on " + UnitDef.Short(x)
                      + " — " + hit.Count + " unit(s) affected";
                break;
            }

            case CardKind.Superpose:
            {
                UnitKind y = lastActed.Type;
                target.Q.BiasAbsolute(y, 0.5f);
                target.Refresh();

                if (target.Q.IsCollapsed)
                {
                    CollapseSource(target, target.Q.CollapsedKind);
                    ResolveCascade();
                }
                msg = "Superposition: " + UnitDef.Short(y) + " +50%";
                break;
            }

            case CardKind.BlackHole:
                foreach (var u in new List<Unit>(board.AllUnits()))
                {
                    board.Remove(u);
                    Destroy(u.gameObject);
                }
                board.Clear();
                hand.Clear();
                msg = "Black hole: board cleared";
                break;

            case CardKind.Entangle:
                if (entangleA != null && entangleB != null)
                {
                    entangleA.Entangled = entangleB;
                    entangleB.Entangled = entangleA;
                    msg = $"Entangled {UnitDef.Short(entangleA.Type)} and {UnitDef.Short(entangleB.Type)}";
                }
                entangleA = null;
                entangleB = null;
                break;

            case CardKind.Teleport:
            {
                if (tpA == null || tpB == null || tpC == null) break;

                string cTypes = tpC.Q.Describe();

                // ① 记下 C 的分布，搬到 B 身上（B 换了个新身体，伤害清零）
                var cState = tpC.Q.Clone();
                tpB.Q = cState;
                tpB.DamageTaken = 0;
                tpB.BaseHp = tpB.EnemyHpMax;
                tpB.Refresh();

                // ② 断开 A-B 的纠缠（必须在坍缩 A 之前，否则会连带坍缩 B）
                tpA.BreakEntangle();

                // ③ A 和 C 各被测量：先设成 50/50，再随机坍缩
                UniformThenCollapse(tpA);
                UniformThenCollapse(tpC);

                // ④ 全场重算
                ResolveCascade();

                msg = $"Teleported [{cTypes}] onto the partner; both measured units collapsed";
                tpA = tpB = tpC = null;
                break;
            }
        }
    }

    /// <summary>出牌：先校验 → 播卡牌动画 → 动画结束后才结算</summary>
    // =====================================================================
    // 量子卡：先显示作用范围（深紫），再真正生效
    // =====================================================================
    static readonly Color C_CardPreview = new Color(0.30f, 0.05f, 0.55f);

    void TintTile(Vector2Int t, Color c)
    {
        if (!board.InBounds(t)) return;
        var sr = tileSr[t.x * Board.Size + t.y];
        if (sr != null) sr.color = c;
    }

    /// <summary>一个单位的「威胁范围」＝ 所有可能兵种的移动范围 + 攻击范围 + 恶魔/刺客的灵活落点</summary>
    List<Vector2Int> ThreatTiles(Unit u)
    {
        var res = new List<Vector2Int>();
        if (u == null) return res;

        foreach (var k in u.Q.Kinds)
        {
            var d = UnitDef.Get(k);

            foreach (var t in u.ReachableTiles(board, d.MoveRange))
                if (!res.Contains(t)) res.Add(t);

            if (d.Damage > 0)
                foreach (var off in d.AttackOffsets(u.Facing))
                {
                    var t = u.Pos + off;
                    if (board.InBounds(t) && !res.Contains(t)) res.Add(t);
                }
        }

        // ★ 恶魔（身前）/ 刺客（身后）的落点也算进去
        foreach (var t in u.SpecialReachTiles(board))
            if (!res.Contains(t)) res.Add(t);

        foreach (var t in u.OccupiedTiles())
            if (!res.Contains(t)) res.Add(t);

        return res;
    }

    /// <summary>这张牌会「牵扯到」哪些格子（用于出牌前的深紫预览）</summary>
    List<Vector2Int> AffectedTiles(CardKind kind, Vector2Int p)
    {
        var res = new List<Vector2Int>();
        var target = board.UnitAt(p);

        switch (kind)
        {
            case CardKind.Interfere:
            case CardKind.InterfereConstructive:
                if (target != null) res.AddRange(ThreatTiles(target));
                break;

            case CardKind.Superpose:
                if (target != null) res.AddRange(ThreatTiles(target));
                break;

            case CardKind.Entangle:
                if (entangleA != null) res.AddRange(entangleA.OccupiedTiles());
                if (entangleB != null) res.AddRange(entangleB.OccupiedTiles());
                break;

            case CardKind.Teleport:
                if (tpA != null) res.AddRange(tpA.OccupiedTiles());
                if (tpB != null) res.AddRange(tpB.OccupiedTiles());
                if (tpC != null) res.AddRange(tpC.OccupiedTiles());
                break;

            case CardKind.BlackHole:
                for (int x = 0; x < Board.Size; x++)
                    for (int y = 0; y < Board.Size; y++)
                        res.Add(new Vector2Int(x, y));
                break;
        }

        return res;
    }

    void StartPlayCard(Vector2Int p)
    {
        if (selectedHand < 0 || selectedHand >= hand.Count) return;
        if (hand[selectedHand].Type != HandType.Card) return;

        var kind = hand[selectedHand].Card;

        // ★ 纠缠卡：先把第一个目标记下来，等第二次点击再出牌
        if (kind == CardKind.Entangle)
        {
            var t = board.UnitAt(p);
            if (t == null || t.Team != Team.Enemy) { msg = "Pick an enemy unit."; return; }

            if (entangleA == null)
            {
                entangleA = t;
                msg = "Entanglement: now pick the second enemy.";
                RefreshTiles();
                return;
            }

            if (t == entangleA) { msg = "Pick a different unit."; return; }
            entangleB = t;
        }

        // ★ 隐形传态：先选纠缠对里的一个（自动带出另一个），再选第三个未纠缠的敌人
        if (kind == CardKind.Teleport)
        {
            var t = board.UnitAt(p);
            if (t == null || t.Team != Team.Enemy) { msg = "Pick an enemy unit."; return; }

            if (tpA == null)
            {
                if (t.Q.IsCollapsed) { msg = "That unit is already definite."; return; }
                if (t.Q.KindCount != 2) { msg = "Teleportation needs a unit with exactly 2 types."; return; }
                if (t.Entangled == null) { msg = "That unit is not entangled - play Entanglement first."; return; }
                if (t.Entangled.IsDying || t.Entangled.Q.IsCollapsed)
                { msg = "Its partner has already collapsed."; return; }
                if (t.Entangled.Q.KindCount != 2) { msg = "Its partner needs exactly 2 types."; return; }

                tpA = t;
                tpB = t.Entangled;
                msg = "Now pick a third, unentangled enemy (exactly 2 types).";
                RefreshTiles();
                return;
            }

            if (t == tpA || t == tpB) { msg = "Pick a different unit."; return; }
            if (t.Q.IsCollapsed) { msg = "It is already definite."; return; }
            if (t.Q.KindCount != 2) { msg = "It needs exactly 2 types."; return; }
            if (t.Entangled != null) { msg = "It must not be entangled."; return; }

            tpC = t;
        }

        if (!CanPlayCard(kind, p)) return;
        if (ap < CardCost) { Notice("Not enough action points to play a card"); return; }

        // ★ 第一次点目标：只显示作用范围，不生效
        if (!previewReady || previewTile != p)
        {
            previewReady = true;
            previewTile = p;
            previewTiles.Clear();
            foreach (var t in AffectedTiles(kind, p))
                if (!previewTiles.Contains(t)) previewTiles.Add(t);

            msg = "Range shown - click the same target again to play the card";
            RefreshTiles();
            return;
        }

        // ★ 第二次点同一个目标：真正出牌
        previewReady = false;
        previewTiles.Clear();

        int idx = selectedHand;
        SpendAP(CardCost);

        if (handUI == null) { PlayCardNow(kind, p, idx); return; }

        animating = true;
        handUI.PlayOut(idx, () => PlayCardNow(kind, p, idx));
    }

    /// <summary>扣血：状态栏 + 屏幕中央醒目提示</summary>
    void LoseHP(int n, string why)
    {
        if (n <= 0) return;
        playerHp -= n;

        string s = $"-{n} HP" + (string.IsNullOrEmpty(why) ? "" : "   (" + why + ")");
        msg = s;
        if (hud != null) hud.Toast(s, 2.2f);
    }

    /// <summary>花行动点：中央闪一下「-N AP」</summary>
    void SpendAP(int n)
    {
        if (n <= 0) return;
        ap -= n;
        if (hud != null) hud.Toast($"-{n} AP", 0.85f);
    }

    /// <summary>操作被拒绝时用：状态栏 + 屏幕中央弹提示（几秒后自动消失）</summary>
    void Notice(string s)
    {
        msg = s;
        if (hud != null) hud.Toast(s);
    }

    /// <summary>预览目前关注的单位（用来同步它的兵种呼吸节奏）</summary>
    Unit PreviewFocus()
    {
        if (entangleA != null) return entangleA;
        if (tpA != null) return tpA;
        if (board != null && board.InBounds(previewTile)) return board.UnitAt(previewTile);
        return null;
    }

    /// <summary>
    /// 每帧重涂预览格子。
    /// 如果目标是叠加态，颜色会跟着它图标的渐变一起「呼吸」——同一个节奏，同一个相位。
    /// </summary>
    /// <summary>
    /// 预览格子当前该用什么颜色。
    /// 目标是叠加态时，返回的颜色跟着它图标的透明度一起呼吸（同一个相位）。
    /// </summary>
    /// <summary>
    /// 选中敌人的红色范围用色。它是叠加态时，颜色跟着它图标的透明度一起呼吸。
    /// </summary>
    static readonly Color C_HotBright = new Color(1.00f, 0.30f, 0.22f, 1f);   // 鲜红

    /// <summary>
    /// 某一格的颜色 = 能打到它的所有兵种里，此刻最亮的那个的亮度。
    /// 于是：只属于火炮的格子会随火炮亮灭；两种都能打到的格子始终较亮。
    /// </summary>
    float HotSolidity(List<UnitKind> kinds)
    {
        var e = selectedUnit;
        if (e == null) return 0f;

        float best = 0f;
        foreach (var k in kinds)
            best = Mathf.Max(best, e.RangeSolidity(k));

        return Mathf.Clamp01(best);
    }

    /// <summary>
    /// 每帧重画整张棋盘。
    /// 不能只涂「红色格子」—— 因为范围淡出后要**恢复成原本的格子颜色**，
    /// 所以必须走完整的 RefreshTiles 才正确。
    /// </summary>
    void UpdateHotRangeTint()
    {
        if (selectedUnit == null || selectedUnit.Team != Team.Enemy) return;
        RefreshTiles();
    }

    /// <summary>单个兵种的威胁范围（火炮整列 / 弓手全场 / 其余按形状 + 恶魔刺客落点）</summary>
    HashSet<Vector2Int> TilesOfKind(Unit e, UnitKind k)
    {
        var set = new HashSet<Vector2Int>();
        var def = UnitDef.Get(k);

        if (def.Shape == AttackShape.Column)
        {
            for (int i = 1; i < Board.Size; i++)
            {
                var t = e.Pos + e.Facing * i;
                if (!board.InBounds(t)) break;
                set.Add(t);
            }
        }
        else if (def.Shape != AttackShape.AnyTile)
        {
            foreach (var off in def.AttackOffsets(e.Facing))
            {
                var t = e.Pos + off;
                if (board.InBounds(t)) set.Add(t);
            }
        }

        // 恶魔（对方单位身前）/ 刺客（对方单位身后）的灵活落点
        if (k == UnitKind.Demon || k == UnitKind.Assassin)
        {
            var foes = board.UnitsOf(e.Team == Team.Player ? Team.Enemy : Team.Player);
            foreach (var f in foes)
            {
                if (f == null || f.IsDying) continue;
                var dest = (k == UnitKind.Demon) ? f.Pos + f.Facing : f.Pos - f.Facing;
                if (board.InBounds(dest) && board.IsEmpty(dest)) set.Add(dest);
            }
        }

        set.Remove(e.Pos);   // 别把自己那格涂红
        return set;
    }

    Color PreviewColor()
    {
        var focus = PreviewFocus();
        IconFader f = null;

        if (focus != null && focus.Q != null && !focus.Q.IsCollapsed && focus.Q.KindCount > 1)
            f = focus.GetComponentInChildren<IconFader>();


        if (f != null && f.enabled)
        {
            Color hot  = new Color(0.52f, 0.08f, 0.88f, 1f);   // 亮紫
            Color cold = new Color(0.10f, 0.01f, 0.20f, 1f);   // 暗紫
            return Color.Lerp(cold, hot, Mathf.Clamp01(f.CurrentAlpha));
        }

        return C_CardPreview;
    }

    void UpdateCardPreviewTint()
    {
        if (!previewReady || previewTiles.Count == 0) return;

        var c = PreviewColor();
        foreach (var t in previewTiles) TintTile(t, c);
    }

    /// <summary>取消「已选目标、正在预览」的状态</summary>
    void ClearCardPreview()
    {
        if (!previewReady && previewTiles.Count == 0) return;
        previewReady = false;
        previewTiles.Clear();
        RefreshTiles();
    }

    /// <summary>真正结算一张已经确认过的卡</summary>
    void PlayCardNow(CardKind kind, Vector2Int p, int idx)
    {
        if (idx >= 0 && idx < hand.Count) hand.RemoveAt(idx);
        selectedHand = -1;

        // ★ 注意：这里**不能**先清 entangleA / tpA —— ExecuteCard 正是靠它们生效的
        ExecuteCard(kind, p);

        animating = false;
        ClearSelection();
        RefreshHand();
        RefreshTiles();
        RefreshHud();          // the card is gone, so hide its info box
    }

    // =====================================================================
    // 选中 / 移动 / 攻击
    // =====================================================================
    void SelectUnit(Unit u)
    {
        ClearSelection();
        selectedUnit = u;
        if (u.Team != Team.Player || u.IsFlag) { RefreshTiles(); RefreshHud(); return; }

        // ★ 每回合各限一次：已经动过就不亮绿格，已经打过就不亮蓝格
        if (u.CanMoveThisTurn)
        {
            foreach (var t in u.ReachableTiles(board)) moveTiles.Add(t);

            // ★ 恶魔：不走路，但可以和任意己方单位换位（青格）
            //   注意要把他**占的每一格**都加进去 —— 盾兵是 2 格宽，只加锚点会点不中。
            if (u.Def.CanSwap)
                foreach (var other in board.UnitsOf(Team.Player))
                {
                    if (other == u || other.IsDying) continue;
                    foreach (var t in other.OccupiedTiles())
                        if (board.InBounds(t)) swapTiles.Add(t);
                }

            // ★ 刺客：可以瞬移到「自己所在列 ±2 列」内任意一个单位的背后（紫格）
            //   记下「这一格是谁的背后」，瞬移过去时顺手打他一下（原始设计是一次行动）
            if (u.Def.Kind == UnitKind.Assassin)
            {
                foreach (var other in board.AllUnits())
                {
                    if (other == null || other == u || other.IsDying) continue;
                    if (Mathf.Abs(other.Pos.x - u.Pos.x) > AssassinColumnReach) continue;

                    var behind = Unit.Behind(other);
                    if (board.InBounds(behind) && FootprintFreeFor(selectedUnit, behind, selectedUnit, null))
                    {
                        teleportTiles.Add(behind);
                        teleportHosts[behind] = other;
                    }
                }
            }
        }

        if (u.CanAttackThisTurn)
        {
            if (u.Def.Shape == AttackShape.AnyTile)
            {
                // Archer: 可以射任何一格（箭下回合才落地）
                for (int x = 0; x < Board.Size; x++)
                    for (int y = 0; y < Board.Size; y++)
                        attackTiles.Add(new Vector2Int(x, y));
            }
            else if (u.Def.Shape == AttackShape.Column)
            {
                // Cannon: only the nearest enemy in its column
                var nearest = NearestInColumn(u, Team.Enemy);
                if (nearest != null) attackTiles.Add(nearest.Pos);
            }
            else
            {
                foreach (var t in u.AttackTiles()) if (board.InBounds(t)) attackTiles.Add(t);
            }
        }

        RefreshTiles();
        RefreshHud();          // 左上角信息框：显示选中棋子的完整信息
    }

    void ClearSelection()
    {
        selectedUnit = null;
        moveTiles.Clear();
        attackTiles.Clear();
        swapTiles.Clear();
        teleportTiles.Clear();
        teleportHosts.Clear();
        RefreshTiles();
    }

    void DoMove(Vector2Int p)
    {
        int cost = selectedUnit.Def.MoveCost;
        if (ap < cost) { Notice("Not enough action points"); return; }
        if (!selectedUnit.CanMoveThisTurn) { msg = "It has already moved this turn"; return; }

        board.Move(selectedUnit, p);
        SpendAP(cost);
        selectedUnit.MovedThisTurn = true;
        lastActed = selectedUnit;
        selectedUnit.Refresh();
        msg = $"Moved - {ap} AP left";
        ClearSelection();
    }

    /// <summary>恶魔的换位：和自己一个己方单位交换位置，消耗 1 行动点，算作本回合的「移动」</summary>
    void DoSwap(Vector2Int p)
    {
        int cost = selectedUnit.Def.MoveCost;
        if (ap < cost) { Notice("Not enough action points"); return; }
        if (!selectedUnit.CanMoveThisTurn) { msg = "It has already moved this turn"; return; }

        var other = board.UnitAt(p);
        if (other == null || other == selectedUnit || other.Team != Team.Player)
        { msg = "Swap needs one of your own units"; return; }

        // 换位后两个体型都不能越界、也不能压到第三个单位
        if (!CanSwapFootprints(selectedUnit, other))
        { msg = "They do not fit after the swap"; return; }

        board.Swap(selectedUnit, other);
        SpendAP(cost);
        selectedUnit.MovedThisTurn = true;
        lastActed = selectedUnit;
        selectedUnit.Refresh();
        other.Refresh();
        msg = $"Swapped with {UnitDef.Short(other.Type)}";
        ClearSelection();
    }

    /// <summary>
    /// 刺客瞬移：落到某个单位背后，并**顺手打他一下** —— 这是**一次行动**，只花 1 点行动点。
    /// （原始设计：「移动到其身边并对其造成1次伤害，该行动耗费1点行动点数」）
    /// </summary>
    void DoTeleport(Vector2Int p)
    {
        int cost = selectedUnit.Def.MoveCost;
        if (ap < cost) { Notice("Not enough action points"); return; }
        if (!selectedUnit.CanMoveThisTurn) { msg = "It has already moved this turn"; return; }
        if (!FootprintFreeFor(selectedUnit, p, selectedUnit, null))
        { msg = "That tile is occupied"; return; }

        Unit host = null;
        teleportHosts.TryGetValue(p, out host);

        var assassin = selectedUnit;
        board.Move(assassin, p);
        SpendAP(cost);
        assassin.MovedThisTurn = true;
        lastActed = assassin;
        assassin.Refresh();

        // 瞬移过去之后，如果「背后那位」还活着并且是敌人，就立刻打一下
        if (host != null && !host.IsDying && host.IsAlive && host.Team != assassin.Team)
        {
            int dmg = assassin.EffectiveDamage();
            assassin.AttackedThisTurn = true;      // 这一次行动已经包含攻击

            if (host.Team == Team.Enemy)
            {
                host.DamageTaken += dmg;
                host.BaseHp = host.Q.IsCollapsed ? host.HpOfKind(host.Q.CollapsedKind)
                                                 : host.EnemyHpMax;
                host.Refresh();
                host.PlayHit(dmg, new Color(1f, 0.92f, 0.55f));
                msg = $"Backstab! {dmg} damage";

                if (!host.Q.IsCollapsed && host.AnyBranchDead)
                {
                    var k = host.Q.Observe();
                    CollapseSource(host, k);
                    ResolveCascade();
                }
                if (host.BaseHp <= 0) KillEnemy(host);
            }
        }
        else
        {
            msg = "Assassin slipped in behind";
        }

        ClearSelection();
    }

    void DoAttack(Vector2Int p)
    {
        var target = board.UnitAt(p);
        bool isArcher = selectedUnit.Def.Kind == UnitKind.Archer;

        if (isArcher)
        {
            if (target != null && target.Team == selectedUnit.Team) { msg = "That is your own unit"; return; }
        }
        else
        {
            if (target == null || target.Team == selectedUnit.Team) { msg = "No enemy there"; return; }
        }

        int atkCost = selectedUnit.Def.AttackCost;
        if (ap < atkCost) { Notice("Not enough action points"); return; }
        if (!selectedUnit.CanAttackThisTurn) { msg = "It has already attacked this turn"; return; }

        SpendAP(atkCost);
        selectedUnit.AttackedThisTurn = true;
        lastActed = selectedUnit;
        int dmg = selectedUnit.EffectiveDamage();

        // ★ 弓手：箭不立刻结算，先排队，下回合开始才落地
        if (isArcher)
        {
            QueueArrow(Team.Player, p, dmg, UnitKind.Archer, selectedUnit);
            ClearSelection();
            return;
        }

        if (target.Team == Team.Enemy)
        {
            target.DamageTaken += dmg;
            target.BaseHp = target.Q.IsCollapsed ? target.HpOfKind(target.Q.CollapsedKind)
                                                 : target.EnemyHpMax;
            target.Refresh();
            target.PlayHit(dmg, new Color(1f, 0.92f, 0.55f));
            msg = $"{dmg} damage";

            // ★ 只要有一个类型分支算到 0 血，就触发坍缩（随机）
            if (!target.Q.IsCollapsed && target.AnyBranchDead)
            {
                var k = target.Q.Observe();
                CollapseSource(target, k);
                ResolveCascade();
                msg += $"  |  collapsed to {UnitDef.Short(k)}";
            }

            if (target.BaseHp <= 0) KillEnemy(target);
        }
        else
        {
            // 兜底：玩家理论上只挨「条件单据」，不走这条
            target.BaseHp -= dmg;
            target.Refresh();
            target.PlayHit(dmg, new Color(1f, 0.92f, 0.55f));
            msg = $"{dmg} damage";
        }
        ClearSelection();
    }

    // =====================================================================
    // 敌方回合
    // =====================================================================
    /// <summary>手上还有没打出去的旗帜吗</summary>
    bool FlagInHand()
    {
        foreach (var h in hand)
            if (h.Type == HandType.PlayerUnit && h.Q.IsCollapsed && h.Q.CollapsedKind == UnitKind.Flag)
                return true;
        return false;
    }

    void EndTurn()
    {
        if (phase == Phase.EnemyTurn || phase == Phase.GameOver) return;

        // ★ 手上有旗帜就必须先打出去，否则不能结束回合
        if (FlagInHand())
        {
            Notice("You must deploy the flag before ending the turn");
            return;
        }

        phase = Phase.EnemyTurn;
        ClearSelection();
        if (hud != null) hud.ShowBanner($"TURN {turn}  —  ENEMY", 1.1f);
        RefreshHud();
        StartCoroutine(EnemyTurnRoutine());
    }

    static int Manhattan(Vector2Int a, Vector2Int b)
        => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);

    /// <summary>Nearest unit of `targetTeam` straight ahead along `shooter.Facing`.</summary>
    Unit NearestInColumn(Unit shooter, Team targetTeam)
    {
        for (int i = 1; i < Board.Size; i++)
        {
            var t = shooter.Pos + shooter.Facing * i;
            if (!board.InBounds(t)) break;
            var u = board.UnitAt(t);
            if (u != null && !u.IsDying && u.Team == targetTeam) return u;
        }
        return null;
    }

    /// <summary>离这个敌人最近的己方单位（曼哈顿距离）；同距离随机取一个</summary>
    Unit NearestPlayerUnit(Unit e)
    {
        var players = board.UnitsOf(Team.Player);
        if (players.Count == 0) return null;

        int best = int.MaxValue;
        var bests = new List<Unit>();
        foreach (var p in players)
        {
            int d = Mathf.Abs(p.Pos.x - e.Pos.x) + Mathf.Abs(p.Pos.y - e.Pos.y);
            if (d < best) { best = d; bests.Clear(); bests.Add(p); }
            else if (d == best) bests.Add(p);
        }
        return bests[Random.Range(0, bests.Count)];
    }

    /// <summary>
    /// 敌方恶魔：检索 → 直接瞬移到某个己方单位的「身前」→ 立刻和另一个敌方单位换位。
    /// 它自己不攻击；每回合最多换一次位置。
    ///
    /// ★ 循环顺序很重要：先挑伙伴，再为它找落点。
    ///   叠加态的敌人可能因为带盾兵概率而占 2 格，如果反过来（先定落点再找伙伴），
    ///   它们几乎永远放不进去，就会变成「只和坍缩后的 1 格单位换位」。
    /// </summary>
    void EnemyDemonAction(Unit demon)
    {
        if (demon.MovedThisTurn) return;      // 一回合只换一次位置

        var players = board.UnitsOf(Team.Player);
        if (players.Count == 0) return;
        players.Sort((a, b) => Manhattan(a.Pos, demon.Pos).CompareTo(Manhattan(b.Pos, demon.Pos)));

        // 伙伴候选：伤害高的优先（把重火力送到前排）
        var partners = board.UnitsOf(Team.Enemy);
        partners.RemoveAll(x => x == null || x == demon || x.IsDying);
        partners.Sort((a, b) => b.Def.Damage.CompareTo(a.Def.Damage));

        foreach (var partner in partners)
        {
            foreach (var p in players)
            {
                var front = p.Pos + p.Facing;     // 友方朝上 → 就是它上面那一格

                if (!board.InBounds(front)) continue;
                // 恶魔自己放得下吗
                if (!FootprintFreeFor(demon, front, demon, partner)) continue;
                // 伙伴放得下吗（它可能是 2 格宽的叠加态）
                if (!FootprintFreeFor(partner, front, demon, partner)) continue;
                // 恶魔退到伙伴原来的位置，放得下吗
                if (!FootprintFreeFor(demon, partner.Pos, demon, partner)) continue;

                board.Move(demon, front);
                demon.Refresh();

                board.Swap(demon, partner);
                demon.Refresh();
                partner.Refresh();

                demon.MovedThisTurn = true;
                msg = $"Enemy Demon swapped {UnitDef.Short(partner.Type)} into the front";
                return;
            }
        }

        // 所有组合都试过了，都不行 → 这一回合不换位
    }

    /// <summary>敌方骑兵推进：往最近的己方单位移动，按指定的移动力挑格子</summary>
    void AdvanceTowardPlayers(Unit e, int moveRange)
    {
        var nearest = NearestPlayerUnit(e);
        if (nearest == null) return;

        var tiles = e.ReachableTiles(board, moveRange);
        if (tiles.Count == 0) return;

        Vector2Int best = e.Pos;
        int bestDist = Manhattan(e.Pos, nearest.Pos);

        foreach (var t in tiles)
        {
            int d = Manhattan(t, nearest.Pos);
            if (d < bestDist) { bestDist = d; best = t; }
        }

        if (best == e.Pos) return;

        board.Move(e, best);
        e.Refresh();
        msg = "Enemy Rider advanced";
    }

    IEnumerator EnemyTurnRoutine()
    {
        msg = "Enemy firing...";
        yield return new WaitForSeconds(0.30f);

        foreach (var e in board.UnitsOf(Team.Enemy))
        {
            if (!e.IsAlive) continue;

            bool dealtAny = false;   // 这一回合这个单位有没有打到过任何己方单位
            int atkId = NewAttackId();   // 这一次开火的所有分支共享同一个攻击事件编号

            // 敌人开火不坍缩自己：它同时以两个兵种的身份打
            foreach (var k in new List<UnitKind>(e.Q.Kinds))
            {
                int dmg = UnitDef.Get(k).Damage;
                if (dmg <= 0) continue;

                // ★ 弓手分支：箭也延迟 —— 记下目标格，下回合开始才落地
                if (UnitDef.Get(k).Shape == AttackShape.AnyTile)
                {
                    var near = NearestPlayerUnit(e);
                    if (near != null)
                    {
                        QueueArrow(Team.Enemy, near.Pos, dmg, k, e);
                        dealtAny = true;
                    }
                    continue;
                }

                if (UnitDef.Get(k).Shape == AttackShape.Column)
                {
                    // Cannon: only the nearest target in its column
                    var near = NearestInColumn(e, Team.Player);
                    if (near != null) { near.AddClaim(e, k, dmg, atkId); near.ShowPendingHit(dmg); dealtAny = true; }
                    continue;
                }

                if (UnitDef.Get(k).Kind == UnitKind.Assassin)
                {
                    // Assassin: try to backstab, starting from the FARTHEST friendly unit
                    var players = board.UnitsOf(Team.Player);
                    players.Sort((a, b) => Manhattan(b.Pos, e.Pos).CompareTo(Manhattan(a.Pos, e.Pos)));

                    bool backstabbed = false;
                    foreach (var p in players)
                    {
                        // 刺客的检索范围：自身所在列 ±2 列
                        if (Mathf.Abs(p.Pos.x - e.Pos.x) > AssassinColumnReach) continue;

                        var behind = Unit.Behind(p);
                        if (!board.InBounds(behind)) continue;
                        if (!FootprintFreeFor(e, behind, e, null)) continue;

                        board.Move(e, behind);          // 瞬移到背后
                        e.Refresh();
                        p.AddClaim(e, k, dmg, atkId);
                        p.ShowPendingHit(dmg);
                        backstabbed = true;
                        dealtAny = true;
                        msg = $"Enemy Assassin backstabbed {UnitDef.Short(p.Type)}";
                        break;
                    }

                    if (!backstabbed)
                    {
                        // 偷袭不成：身边有人就打一个
                        foreach (var off in UnitDef.Get(k).AttackOffsets(e.Facing))
                        {
                            var t = e.Pos + off;
                            if (!board.InBounds(t)) continue;
                            var target = board.UnitAt(t);
                            if (target == null || target.Team != Team.Player) continue;
                            target.AddClaim(e, k, dmg, atkId);
                            target.ShowPendingHit(dmg);
                            dealtAny = true;
                            break;
                        }
                    }
                    continue;
                }

                // ★ 恶魔：检索 → 直接瞬移到某己方单位身前 → 立刻和另一个敌人换位（不攻击）
                if (UnitDef.Get(k).Kind == UnitKind.Demon)
                {
                    EnemyDemonAction(e);
                    continue;
                }

                foreach (var off in UnitDef.Get(k).AttackOffsets(e.Facing))
                {
                    var t = e.Pos + off;
                    if (!board.InBounds(t)) continue;
                    var target = board.UnitAt(t);
                    if (target == null || target.Team != Team.Player) continue;
                    target.AddClaim(e, k, dmg, atkId);
                    target.ShowPendingHit(dmg);
                    dealtAny = true;
                }
            }

            // ★ 妥协：只要这个单位**身上有骑兵的概率**，而且这一回合一个目标都没打到，
            //   就按骑兵的移动力（2）朝最近的己方单位推进一次。每个单位只判一次。
            if (!dealtAny && !e.IsDying && e.Q.Has(UnitKind.Rider))
            {
                AdvanceTowardPlayers(e, UnitDef.Get(UnitKind.Rider).MoveRange);
            }

            msg = $"Enemy {UnitDef.Short(e.Q.MostLikely())} fires";
            yield return new WaitForSeconds(0.25f);
        }

        // ★ 敌方回合结束后：处理「最低血量见底」的己方单位
        ResolveCascade();

        if (playerHp <= 0)
        {
            playerHp = 0;
            phase = Phase.GameOver;
            msg = "You ran out of HP.";
            TriggerGameOver(msg);
            yield break;
        }

        phase = Phase.Deploy;
        StartTurn();
    }

    // =====================================================================
    // ★★★ 级联：血量见底 → 坍缩来源 → 重算 → 可能连锁
    // =====================================================================
    void ResolveCascade()
    {
        for (int iter = 0; iter < 64; iter++)
        {
            bool acted = false;

            foreach (var u in new List<Unit>(board.UnitsOf(Team.Player)))
            {
                // 情况 A：生死叠加（最坏世界死了，最好世界还活着）⇒ 强制坍缩伤害来源
                if (u.HpWorst <= 0 && u.HpBest > 0)
                {
                    foreach (var src in u.SourcesToCollapse())
                    {
                        var k = src.Q.Observe();
                        CollapseSource(src, k);
                        acted = true;
                    }
                }
            }

            if (acted) continue;

            // 情况 B：已经全部坍缩完了，直接清死人
            SweepDeaths();
            break;
        }
    }

    /// <summary>
    /// 一个「被测量」的单位：先变成自身两种类型各 50%（最大混合态），再随机坍缩。
    /// 这是隐形传态里「原件被摧毁、原地只剩完全不确定」的正确表现。
    /// </summary>
    void UniformThenCollapse(Unit u)
    {
        if (u == null || u.IsDying || u.Q.IsCollapsed) return;

        var kinds = new List<UnitKind>(u.Q.Kinds);
        if (kinds.Count == 2) u.Q.SetWeight(kinds[0], 0.5f);

        var k = u.Q.Observe();
        CollapseSource(u, k);
    }

    /// <summary>让某个敌人坍缩成 kind，并把它名下所有单据全局重算（不触发清场）</summary>
    void CollapseSource(Unit enemy, UnitKind kind)
    {
        // ★ 坍缩前先记下「可能的图标」，闪烁动画要用
        var candidates = new List<UnitKind>(enemy.Q.Kinds);
        // ★ 坍缩前也要记下旧的占位：盾兵可能从 2 格缩回 1 格，多出来的那格必须释放
        var oldTiles = enemy.OccupiedTiles();

        enemy.Q.Interfere(kind);

        // 敌人不同类型血量不同：坍缩后用真实类型的血量
        if (enemy.Team == Team.Enemy) enemy.BaseHp = enemy.HpOfKind(kind);

        // 体型可能变了 → 重新占位
        foreach (var t in oldTiles) board.ClearTile(t);
        board.Place(enemy, enemy.Pos);

        enemy.Refresh();
        enemy.PlayCollapseFlash(candidates);

        foreach (var other in board.AllUnits())
            other.ResolveSource(enemy, kind);

        // ★ 纠缠：伙伴跟着坍缩成同一种
        var partner = enemy.Entangled;
        if (partner != null && !partner.IsDying && !partner.Q.IsCollapsed)
        {
            CollapseSource(partner, kind);
        }

        // ★ 坍缩之后这条纠缠就「用掉」了 —— 必须断开，否则紫色连线会一直留着
        enemy.BreakEntangle();
    }

    /// <summary>
    /// 清场：己方只在**所有分支都死**时移除；敌方 BaseHp ≤ 0 就走 KillEnemy。
    /// 旗帜被摧毁 ⇒ 扣玩家血量。
    /// 用 sweeping 防止 KillEnemy 引发的重入。
    /// </summary>
    bool sweeping;

    void SweepDeaths()
    {
        if (sweeping) return;
        sweeping = true;
        try
        {
            for (int round = 0; round < 16; round++)
            {
                bool removed = false;

                foreach (var u in new List<Unit>(board.AllUnits()))
                {
                    if (u == null || u.IsDying) continue;

                    if (u.Team == Team.Player)
                    {
                        if (!u.AllBranchesDead) continue;

                        bool wasFlag = u.IsFlag;
                        u.IsDying = true;
                        u.BreakEntangle();
                        foreach (var other in board.AllUnits()) other.DropClaimsFrom(u);
                        board.Remove(u);
                        Destroy(u.gameObject);

                        if (wasFlag)
                        {
                            LoseHP(FlagLossHp, "flag destroyed");
                            msg = $"Flag destroyed! -{FlagLossHp} HP";
                        }
                        else msg = "A unit was lost";
                        removed = true;
                    }
                    else
                    {
                        if (u.BaseHp > 0) continue;
                        KillEnemy(u);          // 会改变其他单位的血量
                        removed = true;
                    }
                }

                if (!removed) break;
            }
        }
        finally { sweeping = false; }
    }

    /// <summary>
    /// 敌人死亡（v0.5 规则）：
    ///   敌人血量是经典的，所以血量 ≤ 0 就是真的死，没有歧义。
    ///   但死之前先**随机坍缩成一种兵种**，用这个真实兵种结算它打出的所有伤害，
    ///   其他棋子据此更新血量，最后才移除。
    /// </summary>
    void KillEnemy(Unit e)
    {
        if (e == null || e.IsDying) return;
        e.IsDying = true;

        // 死了就断开纠缠，免得伙伴指向一个已销毁的对象
        e.BreakEntangle();

        // ① 死前坍缩
        UnitKind trueKind = e.Q.IsCollapsed ? e.Q.CollapsedKind : e.Q.Observe();
        e.Q.Interfere(trueKind);
        e.Refresh();

        // ② 用真实兵种结算全局伤害：吻合的留下，不吻合的作废
        foreach (var u in board.AllUnits()) u.ResolveSource(e, trueKind);

        // ③ 解绑单据（它要被销毁了，但已经结算过的伤害要留下）
        foreach (var u in board.AllUnits()) u.DetachSource(e);

        // ④ 移除
        board.Remove(e);
        Destroy(e.gameObject);

        msg = $"Enemy down (collapsed to {UnitDef.Short(trueKind)}; its damage re-settled)";
    }

    // =====================================================================
    // 退相干：每回合给「强势那一边」+10%，上限 90%（不再直接坍缩）
    // =====================================================================
    void RunDecoherence()
    {
        foreach (var e in new List<Unit>(board.UnitsOf(Team.Enemy)))
        {
            if (e == null || e.IsDying) continue;

            e.TurnsAlive++;

            if (e.Q.IsCollapsed) continue;
            if (e.TurnsAlive <= DecohereStartTurn) continue;   // 超过 2 回合才开始

            var stronger = e.Q.Strongest();
            if (stronger == UnitKind.None) continue;

            float cur = e.Q.WeightOf(stronger);
            if (cur >= DecohereCap - 0.0001f) continue;

            float target = Mathf.Min(cur + DecoherePerTurn, DecohereCap);
            e.Q.SetWeight(stronger, target);
            e.Refresh();

            msg = $"Decoherence: {UnitDef.Short(stronger)} is now "
                  + Mathf.RoundToInt(target * 100) + "%";
        }
    }

    // =====================================================================
    // 着色
    // =====================================================================
    /// <summary>某个敌人「任一兵种分支」能打到的格子（用于红色危险区显示）</summary>
    HashSet<Vector2Int> TilesOf(Unit e)
    {
        var set = new HashSet<Vector2Int>();
        foreach (var k in e.Q.Kinds)
        {
            var def = UnitDef.Get(k);

            if (def.Shape == AttackShape.Column)
            {
                // ★ 火炮：显示**整列**，而不是只显示当前能打到的那一格。
                //   因为玩家要靠这一列的完整范围来判断干涉卡能影响谁。
                for (int i = 1; i < Board.Size; i++)
                {
                    var t = e.Pos + e.Facing * i;
                    if (!board.InBounds(t)) break;
                    set.Add(t);
                }
                continue;
            }

            if (def.Shape == AttackShape.AnyTile) continue;   // 弓手威胁全场，涂满没信息量

            foreach (var off in def.AttackOffsets(e.Facing))
                set.Add(e.Pos + off);
        }

        // ★ 恶魔（对方单位身前） / 刺客（对方单位身后）的灵活落点也算进行动范围
        foreach (var t in e.SpecialReachTiles(board)) set.Add(t);

        return set;
    }

    /// <summary>
    /// 某个兵种 X（站在 u 的位置上）「覆盖」的格子 = 攻击范围 ∪ 移动范围。
    /// 干涉卡判定用这个，所以弓手（攻击没有离散格子）也能参与。
    /// </summary>
    HashSet<Vector2Int> CoverageOf(Unit u, UnitKind kind)
    {
        var set = new HashSet<Vector2Int>();
        var def = UnitDef.Get(kind);

        if (def.Shape == AttackShape.Column)
        {
            for (int i = 1; i < Board.Size; i++)
            {
                var t = u.Pos + u.Facing * i;
                if (!board.InBounds(t)) break;
                set.Add(t);
            }
        }
        else if (def.Shape != AttackShape.AnyTile)
        {
            foreach (var off in def.AttackOffsets(u.Facing))
            {
                var t = u.Pos + off;
                if (board.InBounds(t)) set.Add(t);
            }
        }
        // AnyTile（弓手）不加离散攻击格 —— 否则任何一张干涉卡都会影响全场

        // 加上移动范围（曼哈顿半径）
        int r = Mathf.Max(0, def.MoveRange);
        for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                if (Mathf.Abs(dx) + Mathf.Abs(dy) > r) continue;
                var t = u.Pos + new Vector2Int(dx, dy);
                if (board.InBounds(t)) set.Add(t);
            }

        return set;
    }

    /// <summary>所有敌人的总威胁范围（浅红）</summary>
    HashSet<Vector2Int> AllDangerTiles()
    {
        var set = new HashSet<Vector2Int>();
        foreach (var e in board.UnitsOf(Team.Enemy))
            foreach (var t in TilesOf(e)) set.Add(t);
        return set;
    }

    void RefreshTiles()
    {
        var danger = AllDangerTiles();

        // 玩家点了一个敌人 ⇒ 那个敌人的范围用亮红单独标出来
        // ★ 按兵种分别算威胁范围：哪一格被哪些兵种覆盖
        hotKinds.Clear();
        if (selectedUnit != null && selectedUnit.Team == Team.Enemy)
        {
            foreach (var k in selectedUnit.Q.Kinds)
            {
                foreach (var t in TilesOfKind(selectedUnit, k))
                {
                    if (!hotKinds.TryGetValue(t, out var list))
                    {
                        list = new List<UnitKind>();
                        hotKinds[t] = list;
                    }
                    if (!list.Contains(k)) list.Add(k);
                }
            }
        }

        for (int x = 0; x < Board.Size; x++)
        for (int y = 0; y < Board.Size; y++)
        {
            var p = new Vector2Int(x, y);
            var sr = tileSr[x * Board.Size + y];

            Color c = p.y > 3 ? C_TileEnemyZone : C_TileDefault;

            bool inHot = hotKinds.TryGetValue(p, out var hitKinds);

            // 全程浅红 —— 但被选中敌人的范围格子除外：
            // 那些格子的底色必须是中性的，红色完全由 solidity 决定，
            // 否则 solidity=0 时还留着一层淡红，范围就永远「虚」不干净。
            if (danger.Contains(p) && !inHot) c = C_TileDangerFaint;

            // 选中敌人的范围：红色叠在中性底色上，0 → 完全没有红，1 → 纯鲜红
            if (inHot) c = Color.Lerp(c, C_HotBright, HotSolidity(hitKinds));
            // 可移动 / 换位 / 可攻击覆盖上去
            if (moveTiles.Contains(p)) c = C_TileMove;
            if (swapTiles.Contains(p)) c = C_TileSwap;
            if (teleportTiles.Contains(p)) c = C_TileTeleport;
            if (attackTiles.Contains(p)) c = C_TileAttack;
        // ★ 量子卡作用范围预览（深紫）——优先级最高，颜色会跟着叠加态呼吸
        if (previewTiles.Contains(p)) c = PreviewColor();

            sr.color = c;
        }
    }

    // =====================================================================
    // HUD
    // =====================================================================
    void OnGUI()
    {
        // 所有 HUD 元素（行动点 / 血量 / 回合数 / 结束回合 / 菜单）都已搬到 Canvas。
        // 这里刻意留空 —— 之前 OnGUI 的按钮用真实屏幕像素定位，
        // 和 Canvas 的 1920×1080 参考分辨率不是同一套坐标，两个按钮会撞在一起。
    }
}
