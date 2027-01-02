using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Camera;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using party.model;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

/// <summary>In which order the monsters act, and in which order those on one tile are fought by whoever passes it.
/// A part of the monster status module.</summary>
// Before the camera and FairyGUI's way through the stage (both 100): the game places its plates by where the monsters stand.
// What lies beside the tiles comes later, see OrderStackRuntime.
[DefaultExecutionOrder(90)]
internal sealed class MonsterOrderRuntime : MonoBehaviour
{
    private const float LookAgain = .25f, Margin = 12f;
    // From the button to those who act.
    private const float Beside = 8f;
    // Seconds. Messages come up below the button all the time.
    private const float BackAfter = 4f;
    // How far it goes for the names of monsters, and how long after a click it stays: the camera moves then, and the
    // next click is for the same place.
    private const float Astray = 320f, Held = 3f;
    // Plates at the edge of the screen tremble.
    private const float Still = 6f;
    // Over the panels of a match like the bar with the coming monsters, below every window.
    private const int Order = 514;

    private sealed class Monster
    {
        internal OrderedMonster Is;
        internal BattlePlayerData Data;
    }

    private static readonly FieldInfo FieldAttacker = typeof(FightWindow).GetField("_AttackerData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly FieldInfo FieldDefender = typeof(FightWindow).GetField("_DefenderData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly Comparison<Monster> ByOrder = (a, b) => MonsterOrder.Compare(a.Is, b.Is);

    private static MonsterOrderRuntime _instance;

    // What OrderStackRuntime draws in this frame.
    internal static readonly List<OrderStack> Stacks = new List<OrderStack>(4);

    private readonly PanelGuard _guard = new PanelGuard("monster order"), _standGuard = new PanelGuard("monster places"), _pickGuard = new PanelGuard("monster camera");
    private readonly List<Monster> _monsters = new List<Monster>(16), _spare = new List<Monster>(16);
    private readonly List<OrderedMonster> _alive = new List<OrderedMonster>(16);
    private readonly Dictionary<long, bool> _peaceful = new Dictionary<long, bool>();
    private readonly List<int> _places = new List<int>(8);
    private readonly List<Monster> _tile = new List<Monster>(8);
    private readonly MonsterTurns _turns = new MonsterTurns();
    private readonly List<OrderStack> _stacks = new List<OrderStack>(4);
    private readonly OrderButton _button;
    private readonly OrderQueueView _queue = new OrderQueueView();
    private readonly OrderTrackView _next = new OrderTrackView("XINGSHU_MonsterNext");
    private readonly List<OrderGroup> _groups = new List<OrderGroup>(8);
    private readonly List<OrderCell> _cells = new List<OrderCell>(8);
    private readonly StepAside _aside = new StepAside();
    private readonly List<PanelBox> _around = new List<PanelBox>();
    // _plates: the names of the monsters where they have last stood still. _seen: where they were the last time.
    private readonly List<PanelBox> _plates = new List<PanelBox>(), _seen = new List<PanelBox>(), _all = new List<PanelBox>();
    private readonly List<PlateBox> _windows = new List<PlateBox>();
    private readonly object[] _spots = { new object(), new object(), new object(), new object(), new object(), new object(), new object(), new object() };
    private readonly Func<string> _tell;
    // _level: they are side by side, beside the button and not below it. _room: since when there is room below it again.
    private static readonly double _clockOrigin = ThinkingClock.RealSeconds();
    private bool _lines, _shows, _there, _level;
    private float _scale;
    private double _again, _lookedAround, _room = -1d, _held;
    private static float RealFloat(double now) => (float)Math.Max(0d, now - _clockOrigin);
    // The monster the camera has been sent to last.
    private long _acting, _visited;
    private int _pointed = -1, _from;

    private MonsterOrderRuntime()
    {
        _tell = Tell;
        _button = new OrderButton(Say);
        _queue.OnPicked = Pick;
    }

    // ── what somebody has set ──
    internal static bool LinesUp => _instance != null ? _instance._lines : Read(XingShuConfigKeys.MonsterOrderLines, XingShuConfigKeys.MonsterOrderLinesDefault);
    internal static bool ShowsTurns => _instance != null ? _instance._shows : Read(XingShuConfigKeys.MonsterOrderTurns, XingShuConfigKeys.MonsterOrderTurnsDefault);
    internal static float Scale => _instance != null ? _instance._scale : ReadScale();
    private static bool Read(string key, bool otherwise) => XingShuConfigService.GetBool(key, otherwise);

    private static float ReadScale() => FloatingHintLayoutMath.FiniteClamp(
        XingShuConfigService.GetFloat(XingShuConfigKeys.MonsterOrderScale, XingShuConfigKeys.MonsterOrderScaleDefault),
        XingShuConfigKeys.MonsterOrderScaleMin, XingShuConfigKeys.MonsterOrderScaleMax, XingShuConfigKeys.MonsterOrderScaleDefault);

    private static void Keep(string key, bool value)
    {
        XingShuConfigService.SetBool(key, value);
        XingShuConfigService.Save();
    }

    internal static void SetLinesUp(bool value)
    {
        Keep(XingShuConfigKeys.MonsterOrderLines, value);
        if (_instance != null) _instance._lines = value;
    }

    internal static void SetShowsTurns(bool value)
    {
        Keep(XingShuConfigKeys.MonsterOrderTurns, value);
        if (_instance != null) _instance._shows = value;
    }

    internal static void SetScale(float value)
    {
        value = FloatingHintLayoutMath.FiniteClamp(value, XingShuConfigKeys.MonsterOrderScaleMin, XingShuConfigKeys.MonsterOrderScaleMax, XingShuConfigKeys.MonsterOrderScaleDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.MonsterOrderScale, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._scale = value;
    }

    // ── for others ──
    // For whatever looks for a place on the screen, in units of the interface.
    internal static void Occupied(List<PanelBox> boxes)
    {
        if (_instance != null && _instance._queue.Visible) boxes.Add(_instance._queue.Box);
    }

    // For the plate of a monster: as the how manieth it acts, or 0 while nobody wants to see that.
    internal static int TurnOf(BattlePlayerData monster, out OrderStep step)
    {
        step = OrderStep.Waiting;
        if (_instance == null || monster?.player == null || !_instance._button.Open || !_instance._button.Visible) return 0;
        List<OrderedMonster> line = _instance._turns.Line;
        int at = _instance.IndexOf(monster.player.Id);
        if (at < 0 || line.Count < 2) return 0;
        if (_instance._shows)
        {
            step = _instance._turns.StepOf(at);
            return at + 1;
        }
        // Only those on one tile then.
        for (int i = 0; _instance._lines && i < Stacks.Count; i++) if (Stacks[i].Numbers.Contains(at + 1)) return at + 1;
        return 0;
    }

    private int IndexOf(long id)
    {
        List<OrderedMonster> line = _turns.Line;
        for (int i = 0; i < line.Count; i++) if (line[i].Id == id) return i;
        return -1;
    }

    // ── its life ──
    internal static void Install(GameObject host)
    {
        if (host == null) return;
        if (host.GetComponent<MonsterOrderRuntime>() == null) host.AddComponent<MonsterOrderRuntime>();
        if (host.GetComponent<OrderStackRuntime>() == null) host.AddComponent<OrderStackRuntime>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        _lines = Read(XingShuConfigKeys.MonsterOrderLines, XingShuConfigKeys.MonsterOrderLinesDefault);
        _shows = Read(XingShuConfigKeys.MonsterOrderTurns, XingShuConfigKeys.MonsterOrderTurnsDefault);
        _scale = ReadScale();
    }

    private void OnDisable() => Leave();

    private void OnDestroy()
    {
        Leave();
        if (_instance == this) _instance = null;
    }

    private void Leave()
    {
        _monsters.Clear();
        _alive.Clear();
        _peaceful.Clear();
        _turns.Forget();
        _acting = 0L;
        _again = 0d;
        _visited = 0L;
        Stacks.Clear();
        HideQueue(true);
        _button.Leave();
        _queue.Drop();
        _next.Drop();
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        try
        {
            BattleLogic battle = Battle();
            if (battle == null)
            {
                if (_monsters.Count > 0 || _queue.Visible || _next.Visible || _button.Visible) Leave();
                // Without its button nobody could put it away again.
                if (!MonsterCooldownRuntime.IsEnabled) _button.Forget();
                return;
            }
            Look(battle);
            if (_lines && _standGuard.Ready) Stand();
            bool open = !MonsterHeadBadgeHost.BoardCovered(false) && !Fighting();
            ShowButton(open && !PlayerPanelRows.Covered);
            ShowQueue(open);
            ListStacks(open);
            ShowNext();
            // With the hints put away there may be nobody else to do so.
            PanelTip.Tick();
        }
        catch (Exception ex)
        {
            Leave();
            _guard.Report(ex);
        }
    }

    private static BattleLogic Battle()
    {
        if (!MonsterCooldownRuntime.IsEnabled || !LauncherModules.CanLoad(nameof(MonsterCooldownRuntime)) ||
            GRoot.inst == null || GRoot.inst.isDisposed || !SimpleSingletonProvider<GameLogicManager>.hasInstance ||
            !SimpleSingletonProvider<SceneManager>.hasInstance || SimpleSingletonProvider<SceneManager>.inst.currentType == null ||
            SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle || !HandCardDisplayManager.IsPVEMode()) return null;
        BattleLogic battle = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
        return battle?.PlayerDatas == null ? null : battle;
    }

    // ── who is there ──
    private void Look(BattleLogic battle)
    {
        double now = ThinkingClock.RealSeconds();
        bool again = now >= _again;
        if (again)
        {
            _again = now + LookAgain;
            _peaceful.Clear();
        }
        _spare.AddRange(_monsters);
        _monsters.Clear();
        long acting = PveTurnContext.CurrentPlayerId();
        // One that has been taken off the board in its own turn: the others still wait for theirs.
        if (acting == 0L) acting = _acting;
        long team = battle.GetSelfPlayerData()?.player?.TeamId ?? 0L;
        foreach (BattlePlayerData data in battle.PlayerDatas)
        {
            if (data?.player?.Hero == null) continue;
            if (data.characterType != CharacterType.Monster)
            {
                if (data.player.Id == acting) acting = 0L;
                continue;
            }
            if (data.Property?.HP == null || data.Property.HP.Value <= 0) continue;
            Monster one = _spare.Count > 0 ? _spare[_spare.Count - 1] : new Monster();
            if (_spare.Count > 0) _spare.RemoveAt(_spare.Count - 1);
            long id = data.player.Id;
            if (!_peaceful.TryGetValue(id, out bool peaceful))
            {
                peaceful = MonsterOrder.PeacefulKind(data.player.Hero.HeroId) ||
                    data.player.Hero.MonsterType == Hero.Types.MonsterType.PveAllyMonster ||
                    team != 0L && data.player.TeamId == team || HasPeace(data);
                _peaceful[id] = peaceful;
            }
            Character body = data.CharacterInst;
            bool stands = body != null && body.characterAnimator != null && body.standLand != null && body.canStep == 0 && !body.characterAnimator.IsHide();
            one.Data = data;
            one.Is = new OrderedMonster
            {
                Id = id, Weight = data.player.Hero.ActionWeight, Hero = data.player.Hero.HeroId, Number = data.player.Hero.MonsterIndex,
                Tile = stands ? body.standLand.Id + 1 : 0, Peaceful = peaceful
            };
            _monsters.Add(one);
        }
        foreach (Monster one in _spare) one.Data = null;
        if (_spare.Count > 16) _spare.RemoveRange(16, _spare.Count - 16);
        _monsters.Sort(ByOrder);
        _acting = acting;
        _alive.Clear();
        foreach (Monster one in _monsters) _alive.Add(one.Is);
        _turns.Update(_alive, acting);
    }

    private static bool HasPeace(BattlePlayerData monster)
    {
        var buffs = monster.buffContainer?._buffDict;
        if (buffs == null) return false;
        foreach (var buff in buffs)
            if (buff.Value != null && MonsterOrder.PeacefulBuff(buff.Value.BuffId)) return true;
        return false;
    }

    // ── where they stand ──
    // The game puts those on a tile side by side, in the order in which it knows them. They keep these places,
    // but from left to right they are fought, and those nobody has to fight come last.
    private void Stand()
    {
        try
        {
            for (int i = 0; i < _monsters.Count; i++)
            {
                int tile = _monsters[i].Is.Tile;
                if (tile == 0) continue;
                bool first = true;
                for (int k = 0; k < i && first; k++) first = _monsters[k].Is.Tile != tile;
                if (first) Stand(tile);
            }
        }
        catch (Exception ex)
        {
            _standGuard.Report(ex);
        }
    }

    private void Stand(int tile)
    {
        _tile.Clear();
        int fought = 0;
        foreach (Monster one in _monsters)
        {
            if (one.Is.Tile != tile) continue;
            if (one.Is.Peaceful) _tile.Add(one);
            else _tile.Insert(fought++, one);
        }
        if (fought < 2) return;
        Vector3 middle = _tile[0].Data.CharacterInst.standLand.transform.localPosition;
        _places.Clear();
        int all = 0;
        foreach (Monster one in _tile)
        {
            Vector3 at = one.Data.CharacterInst.transform.localPosition;
            // One that is not where the game puts it is on its way, or was thrown there. All of them wait for it.
            if (!MonsterOrder.Place(at.x - middle.x, at.z - middle.z, out int place, out int of) || all != 0 && of != all) return;
            all = of;
            _places.Add(place);
        }
        if (!MonsterOrder.Sort(_places)) return;
        for (int i = 0; i < _tile.Count; i++)
        {
            MonsterOrder.Stand(_places[i], all, out float dx, out float dz);
            _tile[i].Data.CharacterInst.SetCharacterPos(middle.x + dx, middle.z + dz);
        }
    }

    // ── the turns ──
    private static bool Fighting()
    {
        var fight = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData : null;
        if (fight != null && !fight.isEnd) return true;
        if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
        FightWindow window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        return window != null && (!(window.contentPane is UIFightWindow ui) || ui.step?.selectedIndex != 0) && !NativeHideUiHelper.IsWindowInHideUi(window);
    }

    // Large words of the game that are there for a moment only: the dice, the tile somebody has come to, "your turn".
    private bool Under(UIBattleInfoPanel info)
    {
        if (!_queue.Built) return false;
        var tips = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst?.tips?.contentPane as UITipsWindow : null;
        return Meets(tips?.yourRoundStart) || info != null && !info.isDisposed && (Meets(info.txt_DicePoint) || Meets(info.com_LandTip));
    }

    private bool Meets(GObject words)
    {
        if (words == null || words.isDisposed || !MonsterHeadBadgeHost.OnScreen(words)) return false;
        return BoxOf(words).Meets(_queue.Box);
    }

    // Everybody who acts, one kind after the other, at the button that has brought them up: below it, or beside it where
    // there is no room below. On a phone the thumbs are there, so they are always beside it.
    private void ShowQueue(bool open)
    {
        bool none = !_shows || _turns.Line.Count < 2 || !_button.Open;
        if (none || !open || !_button.Visible || Under(Info()))
        {
            HideQueue(none);
            return;
        }
        bool phone = XingShuMobileUIHelper.IsMobile;
        float scale = _scale * (phone ? 1.18f : .95f);
        double now = ThinkingClock.RealSeconds();
        _turns.Groups(_groups);
        int done = 0;
        while (done < _groups.Count && _groups[done].Step == OrderStep.Done) done++;
        MonsterTurns.Window(_groups.Count, done, _spots.Length, out _from, out int shown);
        int more = _groups.Count - _from - shown;
        PanelBox button = _button.Box;
        bool look = !_there || now >= _lookedAround;
        if (look)
        {
            _lookedAround = now + .1d;
            LookAround();
            bool level = phone || !Fits(OrderQueue.Below(button, shown, more > 0, scale, GRoot.inst.width));
            // What was in the way often comes back at once.
            if (level || !_there) _room = -1d;
            else if (_level && _room < 0d) _room = now;
            if (_level && !level && _there && now - _room < BackAfter) level = true;
            if (level != _level) _aside.Leave();
            _level = level;
        }
        _queue.Write(_groups, _from, shown, more, !_level, scale, Order, _pointed);
        PanelBox home = _queue.Bounds;
        if (_level) home = new PanelBox(button.X - Beside - home.W, button.MiddleY - home.H * .5f, home.W, home.H);
        else home = OrderQueue.Below(button, home.W, home.H, GRoot.inst.width);
        if (_level && look) Choose(home, now);
        _aside.Move(Time.unscaledDeltaTime);
        _queue.Put(home.X + _aside.X, home.Y + _aside.Y);
        _there = true;
        Hover();
    }

    // It makes room for everything around it, and for the names of monsters if there is some place close by.
    private void Choose(PanelBox home, double now)
    {
        LookAtPlates(now);
        float width = GRoot.inst.width - Margin;
        float nowFloat = RealFloat(now);
        _all.Clear();
        _all.AddRange(_around);
        _all.AddRange(_plates);
        _aside.Choose(home, _all, Margin, width, false, nowFloat);
        var there = new PanelBox(home.X + _aside.ToX, home.Y + _aside.ToY, home.W, home.H);
        bool fits = Math.Abs(_aside.ToX) <= Astray && Math.Abs(_aside.ToY) <= Astray;
        for (int i = 0; fits && i < _all.Count; i++) fits = !there.Meets(_all[i]);
        if (fits) return;
        _aside.Reject();
        _aside.Choose(home, _around, Margin, width, false, nowFloat);
    }

    // It does not run after them while the camera moves, nor away from the pointer.
    private void LookAtPlates(double now)
    {
        _all.Clear();
        MonsterHeadBadgeHost.NativePlates(_all);
        bool still = _all.Count == _seen.Count;
        for (int i = 0; still && i < _all.Count; i++) still = Math.Abs(_all[i].X - _seen[i].X) < Still && Math.Abs(_all[i].Y - _seen[i].Y) < Still;
        _seen.Clear();
        _seen.AddRange(_all);
        if (!still || now < _held || _pointed >= 0) return;
        _plates.Clear();
        _plates.AddRange(_all);
    }

    // home: nobody wants to see them, and next time they begin where they belong.
    private void HideQueue(bool home)
    {
        if (home)
        {
            _aside.Leave();
            _there = _level = false;
            _plates.Clear();
            _seen.Clear();
            _held = 0d;
        }
        if (_pointed >= 0) PanelTip.Leave(_spots[_pointed]);
        _pointed = -1;
        if (_queue.Visible) _queue.Hide();
    }

    private bool Fits(PanelBox box)
    {
        if (box.Bottom > GRoot.inst.height - Margin) return false;
        foreach (PanelBox other in _around) if (box.Meets(other)) return false;
        return true;
    }

    // The same as clicking the portrait of a player. Of several of one kind it goes to the next one every time.
    private void Pick(int cell)
    {
        int at = _from + cell;
        if (at < 0 || at >= _groups.Count || _groups[at].To > _turns.Line.Count) return;
        long id = _turns.Line[_turns.After(_groups[at], _visited)].Id;
        Character body = DataOf(id)?.CharacterInst;
        if (body == null || body.standLand == null) return;
        _visited = id;
        _held = ThinkingClock.RealSeconds() + Held;
        try
        {
            if (SimpleSingletonProvider<CameraManager>.hasInstance)
                MapCameraGUI.ReturnCameraToCharacter(SimpleSingletonProvider<CameraManager>.inst, body);
        }
        catch (Exception ex)
        {
            _pickGuard.Report(ex);
        }
    }

    private BattlePlayerData DataOf(long id)
    {
        foreach (Monster one in _monsters) if (one.Is.Id == id) return one.Data;
        return null;
    }

    // ── the button, and those on one tile ──
    private void ShowButton(bool open)
    {
        if (!_lines && !_shows)
        {
            _button.Forget();
            return;
        }
        _button.Refresh(SimpleSingletonProvider<GameLogicManager>.inst, _monsters.Count > 1, !open);
    }

    private string Say()
    {
        string what = !_shows ? "同一格里先挑战谁" : !_lines ? "怪物的行动顺序" : "怪物的行动顺序，以及同一格里先挑战谁";
        if (_button.Open) return "点击收起" + what + "，名牌恢复原来的内容。" + (!_shows && Stacks.Count == 0 ? "现在没有需要接连挑战的怪物。" : "");
        return "点击显示" + what + "。" + (_shows ? "名牌" : "同一格怪物的名牌") + "会换成第几个行动，再次点击恢复，仅对当前对局有效。";
    }

    // The tiles on which several monsters stand that are fought one after another.
    private void ListStacks(bool open)
    {
        Stacks.Clear();
        if (!open || !_lines || !_button.Open || !_button.Visible) return;
        for (int i = 0; i < _monsters.Count; i++)
        {
            int tile = _monsters[i].Is.Tile, used = Stacks.Count;
            if (tile == 0 || _monsters[i].Is.Peaceful || HasStack(tile)) continue;
            OrderStack stack = used < _stacks.Count ? _stacks[used] : null;
            if (stack == null) _stacks.Add(stack = new OrderStack());
            stack.Tile = tile;
            stack.Land = _monsters[i].Data.CharacterInst.standLand;
            stack.Numbers.Clear();
            for (int k = i; k < _monsters.Count; k++)
                if (_monsters[k].Is.Tile == tile && !_monsters[k].Is.Peaceful) stack.Numbers.Add(IndexOf(_monsters[k].Is.Id) + 1);
            if (stack.Numbers.Count > 1) Stacks.Add(stack);
        }
    }

    private static bool HasStack(int tile)
    {
        for (int i = 0; i < Stacks.Count; i++)
            if (Stacks[i].Tile == tile) return true;
        return false;
    }

    private static UIBattleInfoPanel Info() => SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst?.battle?.battleInfo?.UIObject : null;

    // Whoever is asked has to know what else is coming.
    private static OrderCell Told(OrderCell cell, BattlePlayerData monster)
    {
        cell.Attack = monster.Property.ATK?.Value ?? 0;
        cell.Defense = monster.Property.DEF?.Value ?? 0;
        cell.Health = monster.Property.HP.Value;
        return cell;
    }

    private static OrderCell CellOf(List<OrderedMonster> all, int index)
    {
        OrderedMonster one = all[index];
        bool alone = true;
        for (int i = 0; i < all.Count && alone; i++) alone = i == index || all[i].Hero != one.Hero;
        return new OrderCell { Hero = one.Hero, Number = alone ? 0 : one.Number };
    }

    // Everything that stands still on the screen or comes up on it for a while. What moves along with the board makes room
    // for those who act, and is not asked here: they would make room for each other in turns.
    internal static void Around(List<PanelBox> boxes)
    {
        if (_instance == null) return;
        _instance.LookAround();
        boxes.AddRange(_instance._around);
    }

    private void LookAround()
    {
        _around.Clear();
        RightEdge.Messages(_around);
        RightEdge.Lists(_around);
        RightEdge.Statistics(_around);
        RightEdge.Table(_around);
        RightEdge.Clues(_around);
        RightEdge.Chips(_around);
        RightEdge.Tiles(_around);
        VoiceSubtitle.VoiceSubtitleRuntime.Occupied(_around);
        MutatorAidRuntime.Occupied(_around);
        if (SideColumn.TryPlace(0, out PanelBox column))
            _around.Add(new PanelBox(column.X, column.Y - 4f * column.H, column.W, (4f + SideColumn.End) * column.H));
        GComponent choices = TeamPickView.Cover;
        for (int i = 0; choices != null && i < choices.numChildren; i++) Block(choices.GetChildAt(i));
        Block(GRoot.inst.GetChild("__xs_action_nav_bar__"));
        // Its keys are for clicking.
        Block(GRoot.inst.GetChild("XINGSHU_SpeedPad"));
        Block(GRoot.inst.GetChild("XINGSHU_EventSpawnBannerRoot"));
        Block(PlayerPanelRows.OpenTasks);
        BattleLogic battle = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst?.battle : null;
        UIHandCardPanel hand = battle?.handCard?.UIObject;
        if (hand != null && !hand.isDisposed)
        {
            Block(hand.btn_Move);
            Block(hand.com_Skill);
            Block(hand.GetChild("XINGSHU_HandPanelTouch"));
            GComponent cards = hand.container_Card;
            for (int i = 0; cards != null && !cards.isDisposed && i < cards.numChildren; i++)
                if (cards.GetChildAt(i) is UIHandCard_Button_Card card) Block(card);
        }
        GComponent players = battle?.battleInfo?.UIObject?.com_BattlePlayer?.com_Container;
        if (players != null && !players.isDisposed)
            for (int i = 0; i < players.numChildren; i++) Block((players.GetChildAt(i) as GComponent)?.GetChild("com_player"));
        BlockWindows();
    }

    // What has a canvas of its own lies over all of this: the windows of this mod, and the ball that somebody can put anywhere.
    private void BlockWindows()
    {
        _windows.Clear();
        XingShuOverlayInput.AddOpenWindows(_windows, 0f);
        foreach (PlateBox window in _windows)
        {
            Vector2 a = GRoot.inst.GlobalToLocal(new Vector2(window.X, window.Y)), b = GRoot.inst.GlobalToLocal(new Vector2(window.Right, window.Bottom));
            _around.Add(new PanelBox(a.x, a.y, b.x - a.x, b.y - a.y));
        }
        Rect ball = AssistBallGUI.BallShare;
        if (ball.width > 0f)
            _around.Add(new PanelBox(ball.x * GRoot.inst.width, ball.y * GRoot.inst.height, ball.width * GRoot.inst.width, ball.height * GRoot.inst.height));
    }

    private void Block(GObject part)
    {
        if (part == null || part.isDisposed || !MonsterHeadBadgeHost.OnScreen(part)) return;
        PanelBox box = BoxOf(part);
        // What covers most of the screen is a ground for something else, and leaves no place to go to.
        if (box.W < GRoot.inst.width * .6f || box.H < GRoot.inst.height * .6f) _around.Add(box);
    }

    internal static PanelBox BoxOf(GObject part)
    {
        Vector2 from = part.pivotAsAnchor ? -Vector2.Scale(part.pivot, part.size) : Vector2.zero;
        Vector2 a = GRoot.inst.GlobalToLocal(part.LocalToGlobal(from)), b = GRoot.inst.GlobalToLocal(part.LocalToGlobal(from + part.size));
        return new PanelBox(a.x, a.y, b.x - a.x, b.y - a.y);
    }

    // ── what the pointer rests on ──
    private void Hover()
    {
        int pointed = -1;
        PanelBox box = default;
        for (int i = 0; i < _queue.Count && pointed < 0; i++)
        {
            box = _queue.Cell(i);
            if (PanelTip.Points(box)) pointed = i;
        }
        if (pointed != _pointed && _pointed >= 0) PanelTip.Leave(_spots[_pointed]);
        _pointed = pointed;
        if (pointed >= 0 && PanelTip.Free(_spots[pointed])) PanelTip.Rest(_spots[pointed], box, _tell);
    }

    private string Tell()
    {
        int at = _from + _pointed;
        if (_pointed < 0 || at >= _groups.Count || _groups[at].To > _turns.Line.Count) return null;
        OrderGroup group = _groups[at];
        bool several = group.To - group.From > 1;
        string turn = several ? "第 " + (group.From + 1) + " 到第 " + group.To + " 个行动" : "第 " + group.To + " 个行动";
        if (group.Step != OrderStep.Waiting) turn += group.Step == OrderStep.Now ? "，正在行动" : "，这一轮已经行动过";
        string body = null;
        for (int i = group.From; i < group.To; i++)
        {
            BattleProperty can = DataOf(_turns.Line[i].Id)?.Property;
            if (can == null) continue;
            body = (body == null ? "" : body + "\n") + (several ? "第 " + (i + 1) + " 个：" : "") +
                "攻击 " + (can.ATK?.Value ?? 0) + "、防御 " + (can.DEF?.Value ?? 0) + "、血量 " + (can.HP?.Value ?? 0);
        }
        return PanelTip.Compose(PanelTip.Plain(CharacterHandle.GetCharacterName(group.Hero, CharacterType.Monster)), PanelInk.Lit, turn, body,
            (Stage.touchScreen ? "轻点" : "点击") + (several ? "，镜头依次移到每一只" : "，镜头移过去"));
    }

    // ── the ones after the one who is asked about ──
    private void ShowNext()
    {
        if (!_lines || !FindNext(out GObject button, out Window window))
        {
            if (_next.Visible) _next.Hide();
            return;
        }
        float scale = XingShuMobileUIHelper.IsMobile ? 1.85f : 1.5f;
        PanelBox fight = BoxOf(button);
        float x = fight.Right + 14f * scale, room = (GRoot.inst.width - Margin - x) / scale, told = OrderTrackView.Told(_cells, scale);
        // Behind them is written how many are left over if not all of them fit.
        int count = _cells.Count;
        if (count > OrderTrack.Fitting(room, told, false))
        {
            int most = OrderTrack.Fitting(room, told, true);
            _cells.RemoveRange(most, count - most);
        }
        _next.Write("接下来", _cells, count - _cells.Count, scale, window.sortingOrder + 1);
        PanelBox bounds = _next.Bounds;
        // Beside the button are the states of the player, and the one that hides all of this. So it ends above them.
        _next.Put(Mathf.Min(x, GRoot.inst.width - Margin - bounds.Right), fight.Y + fight.H * .16f - bounds.Bottom);
    }

    private bool FindNext(out GObject button, out Window window)
    {
        button = null;
        window = null;
        if (!SimpleSingletonProvider<UIManager>.hasInstance || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
        var fight = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        // The question whether to fight is the first step.
        if (fight == null || !(fight.contentPane is UIFightWindow ui) || ui.isDisposed || ui.step?.selectedIndex != 1 || NativeHideUiHelper.IsWindowInHideUi(fight)) return false;
        button = ui.com_LaunchPK?.btn_PK;
        window = fight;
        if (!PanelParts.OnScreen(button)) return false;
        var attacker = FieldAttacker?.GetValue(fight) as BattlePlayerData;
        var defender = FieldDefender?.GetValue(fight) as BattlePlayerData;
        AccountLogic account = SimpleSingletonProvider<GameLogicManager>.inst?.account;
        if (attacker?.player == null || defender?.player == null || defender.characterType != CharacterType.Monster || account == null || !account.IsSelf(attacker.player.Id)) return false;
        // A gate or a card reaches one from afar, and then there is no next one.
        int tile = attacker.CharacterInst?.standLand?.Id ?? -1;
        if (tile < 0 || defender.CharacterInst?.standLand?.Id != tile) return false;
        int asked = -1;
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsters[i].Data == defender)
            {
                asked = i;
                break;
            }
        }
        if (asked < 0) return false;
        _cells.Clear();
        for (int i = asked + 1; i < _monsters.Count; i++)
            if (_monsters[i].Is.Tile == tile + 1 && !_monsters[i].Is.Peaceful) _cells.Add(Told(CellOf(_alive, i), _monsters[i].Data));
        return _cells.Count > 0;
    }
}
