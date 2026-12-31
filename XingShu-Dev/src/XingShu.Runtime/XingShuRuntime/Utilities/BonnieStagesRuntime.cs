using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Core.Unit;
using GameLogic;
using party.model;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Part of the module "hero-tools", for everything that is made for one character: in a co-op match with Bonnie it shows
/// how far "隐匿调查" has come, and what beating the next marked monster takes it to. In a replay, and while watching
/// others, it is about whoever is being watched.
/// It only reads what the game knows already.
/// </summary>
[DefaultExecutionOrder(122)] // After whatever it makes room for.
internal sealed class BonnieStagesRuntime : MonoBehaviour
{
    internal const string Head = "UT_AccountHeadShot_70927";
    private const float LookAgain = .15f;
    // Of the numbers of a state: the event that it triggers.
    private const int EventOfState = 87, MostNumbers = 130;

    private static BonnieStagesRuntime _instance;
    private static float _size = -1f;

    private readonly PanelGuard _guard = new PanelGuard("bonnie stages");
    private readonly BonnieView _view = new BonnieView();
    private readonly Dictionary<long, BonnieTrail> _trails = new Dictionary<long, BonnieTrail>();
    private readonly Dictionary<long, string> _told = new Dictionary<long, string>();
    private readonly BonnieMarks _marks = new BonnieMarks();
    private readonly HashSet<long> _there = new HashSet<long>();
    private readonly List<PanelBox> _others = new List<PanelBox>();
    // What it has learned stays true for the next match.
    private readonly BonnieMemory _memory = new BonnieMemory();
    private RoomInfo _room;
    private string _key;
    private int _round;
    private float _again;
    // early: a step was taken in the first round already. moved: the match has been set up anew, the characters may not be.
    private bool _shown, _early, _moved;

    internal static bool IsEnabled
    {
        get => XingShuConfigService.GetBool(XingShuConfigKeys.BonnieStagesEnabled, XingShuConfigKeys.BonnieStagesEnabledDefault);
        set => Save(() => XingShuConfigService.SetBool(XingShuConfigKeys.BonnieStagesEnabled, value));
    }

    internal static BonnieStyle Style
    {
        get
        {
            int style = XingShuConfigService.GetInt(XingShuConfigKeys.BonnieStagesStyle, 0);
            return style > 0 && style <= (int)BonnieStyle.Clipping ? (BonnieStyle)style : BonnieStyle.Petals;
        }
        set => Save(() => XingShuConfigService.SetInt(XingShuConfigKeys.BonnieStagesStyle, (int)value));
    }

    internal static float Size
    {
        get => _size >= 0f ? _size : _size = FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(XingShuConfigKeys.BonnieStagesSize, 1f),
            BonniePlace.LeastSize, BonniePlace.MostSize, 1f);
        set => Save(() => XingShuConfigService.SetFloat(XingShuConfigKeys.BonnieStagesSize, _size = PanelGrid.Clamp(value, BonniePlace.LeastSize, BonniePlace.MostSize)));
    }

    private static void Save(System.Action change)
    {
        change();
        XingShuConfigService.Save();
        if (_instance != null) _instance._again = 0f;
    }

    public static void Install(GameObject host)
    {
        if (host == null || !LauncherModules.CanLoad(nameof(BonnieStagesRuntime))) return;
        if (host.GetComponent<BonnieStagesRuntime>() == null) host.AddComponent<BonnieStagesRuntime>();
        // It hears the server trigger an event. Nobody else may have brought it.
        MatchProtocolObserver.EnsureInstalled(host);
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        MatchProtocolObserver.EventTriggered += Heard;
    }

    private void OnDisable() => Stop();

    private void OnDestroy()
    {
        if (_instance != this) return;
        MatchProtocolObserver.EventTriggered -= Heard;
        Stop();
        _instance = null;
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        try
        {
            if (Time.unscaledTime >= _again)
            {
                _again = Time.unscaledTime + LookAgain;
                Look();
            }
            if (_shown) _view.Frame();
        }
        catch (Exception ex)
        {
            Hide();
            _guard.Report(ex);
        }
    }

    private void Stop()
    {
        Hide();
        Forget();
    }

    private void Hide()
    {
        _shown = false;
        _view.Drop();
    }

    private void Forget()
    {
        _trails.Clear();
        _told.Clear();
        _marks.Clear();
        _room = null;
        _key = null;
        _early = _moved = false;
    }

    // ── what the match knows ──

    private void Look()
    {
        BattleLogic battle = null;
        RoomInfo room = null;
        if (IsEnabled && PlayerPanelRows.InMatch)
        {
            GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
            battle = logic?.battle;
            room = logic?.room?.curRoomInfo;
        }
        if (battle?.PlayerDatas == null || room?.info == null || room.info.Id <= 0 || room.State != Room.Types.State.Running || !room.IsPVE())
        {
            if (!IsEnabled || !PlayerPanelRows.InMatch) Forget();
            if (_shown) Hide();
            return;
        }
        float now = Time.unscaledTime;
        Follow(room);
        if (_moved) _moved = !Arrived(battle, room);
        if (!_moved) Count(battle, room, now);
        BattlePlayerData self = battle.GetSelfPlayerData();
        UIBattleInfoPanel home = battle.battleInfo?.UIObject;
        if (self?.player == null || home == null || home.isDisposed || PlayerPanelRows.Tutorial || !_trails.TryGetValue(self.player.Id, out BonnieTrail trail))
        {
            if (_shown) Hide();
            return;
        }
        _view.Show(home, new BonnieScene { Stage = trail.Known ? trail.Stage : -1, Target = _marks.Any }, Style, Size);
        _view.Aside(Aside(home));
        _shown = true;
    }

    // Whether this is still the match, or the part of a replay, that we have seen all of.
    private void Follow(RoomInfo room)
    {
        string key = room.info.Id.ToString(CultureInfo.InvariantCulture) + "/" + room.info.StartTime.ToString(CultureInfo.InvariantCulture);
        int round = room.Round;
        bool other = key != _key, jumped = !ReferenceEquals(room, _room) || round < _round || round > _round + 1;
        if (other)
        {
            _trails.Clear();
            _told.Clear();
            _early = false;
        }
        if (other || jumped)
        {
            _marks.Clear();
            _moved = true;
            foreach (KeyValuePair<long, BonnieTrail> one in _trails)
            {
                // Back in the first round of a replay, before or after the step.
                if (round <= 1 && !_early) one.Value.Begin(true);
                else one.Value.Doubt();
            }
        }
        _key = key;
        _room = room;
        _round = round;
    }

    // Coming back, or jumping in a replay, sets up the match first. For a while the characters still have the states from before.
    private static bool Arrived(BattleLogic battle, RoomInfo room)
    {
        foreach (BattlePlayerData one in battle.PlayerDatas)
            if (one?.player != null && one.characterType == CharacterType.Hero && !ReferenceEquals(room.GetPlayerById(one.player.Id), one.player)) return false;
        return true;
    }

    // The game leaves a monster as it was if it is beaten by the time that we have jumped to.
    private static bool Outdated(RoomInfo room, RoomPlayer monster)
    {
        RoomPlayer now = room.GetPlayerById(monster.Id);
        return now != null && !ReferenceEquals(now, monster) && now.Property?.HP != null && now.Property.HP.Value <= 0;
    }

    private void Count(BattleLogic battle, RoomInfo room, float now)
    {
        int beaten = 0;
        _marks.Begin();
        _there.Clear();
        List<BattlePlayerData> all = battle.PlayerDatas;
        for (int i = 0; i < all.Count; i++)
        {
            BattlePlayerData one = all[i];
            if (one?.player == null) continue;
            long id = one.player.Id;
            if (one.characterType == CharacterType.Monster)
            {
                if (one.Property?.HP == null || Outdated(room, one.player)) continue;
                _there.Add(id);
                if (_marks.See(id, one.Property.HP.Value > 0, Find(one.player, BonnieTrail.Mark) != null, now)) beaten++;
            }
            else if (one.characterType == CharacterType.Hero && one.player.Hero?.HeroId == BonnieTrail.Hero && !_trails.ContainsKey(id))
            {
                var trail = new BonnieTrail();
                trail.Begin(_round <= 1);
                _trails[id] = trail;
            }
        }
        _marks.End(_there);
        for (int i = 0; i < all.Count; i++)
        {
            RoomPlayer player = all[i]?.player;
            if (player == null || !_trails.TryGetValue(player.Id, out BonnieTrail trail)) continue;
            // With two of them nothing tells whose mark it was: neither the mark nor the event says so.
            bool alone = _trails.Count == 1;
            if (!alone) trail.Doubt();
            for (int k = 0; k < beaten && alone; k++) trail.Down(now);
            trail.Tick(now);
            if (_round <= 1 && trail.Known && trail.Stage > 0) _early = true;
            Buff clue = Find(player, BonnieTrail.Clue);
            string look = Describe(clue);
            if (trail.Known)
            {
                if (trail.Calm) _memory.Learn(look, trail.Stage, now);
            }
            else if (alone)
            {
                int stage = _memory.Recall(look);
                if (stage >= 0) trail.Recall(stage);
            }
            Tell(player.Id, trail, clue, beaten);
        }
    }

    // The list of the player is only a copy from when they came in. This one is kept up to date, with the hidden ones.
    private static Buff Find(RoomPlayer player, int id)
    {
        Dictionary<long, Buff> buffs = player.buffContainer?._buffDict;
        if (buffs == null) return null;
        foreach (KeyValuePair<long, Buff> one in buffs)
            if (one.Value != null && one.Value.BuffId == id) return one.Value;
        return null;
    }

    private static string Describe(Buff clue)
    {
        if (clue == null) return "";
        long trigger = 0;
        clue.Params?.TryGetValue(EventOfState, out trigger);
        return clue.Progress.ToString(CultureInfo.InvariantCulture) + "/" + trigger.ToString(CultureInfo.InvariantCulture);
    }

    // For the log, whenever something is different: which number of the state is the stage has only been guessed so far.
    private void Tell(long id, BonnieTrail trail, Buff clue, int beaten)
    {
        var text = new StringBuilder();
        text.Append("stage ").Append(trail.Known ? trail.Stage.ToString(CultureInfo.InvariantCulture) : "unknown").Append(", state ");
        if (clue == null) text.Append("none");
        else
        {
            text.Append("progress=").Append(clue.Progress).Append(" uses=").Append(clue.UseTime);
            // One by one: going through all of them is not built into the game for phones.
            for (int i = 0; clue.Params != null && i <= MostNumbers; i++)
                if (clue.Params.TryGetValue(i, out long number)) text.Append(' ').Append(i).Append('=').Append(number);
        }
        string now = text.ToString();
        if (beaten == 0 && _told.TryGetValue(id, out string before) && before == now) return;
        _told[id] = now;
        XingShuRuntimeHost.LogLifecycle("[Bonnie] round " + _round + ", beaten " + beaten + ": " + now);
    }

    // ── the events ──

    private void Heard(long player, int eventId)
    {
        int stage = BonnieTrail.StageOf(eventId);
        if (stage == 0 || _trails.Count == 0) return;
        // The event of a beaten monster is not in her name, even if she has beaten it herself.
        string whose = _trails.ContainsKey(player) ? "her" : player == 0 ? "nobody" : _there.Contains(player) ? "a monster" : "somebody else";
        XingShuRuntimeHost.LogLifecycle("[Bonnie] round " + _round + ", event " + eventId + " for " + whose);
        if (_trails.Count == 1)
            foreach (KeyValuePair<long, BonnieTrail> one in _trails) one.Value.Event(stage, Time.unscaledTime);
        _again = 0f;
    }

    // ── what comes over its place ──

    // For what can go somewhere else: where it is on the screen now, in units of GRoot.
    internal static void Occupied(List<PanelBox> boxes)
    {
        if (_instance != null && _instance._view.Seen) boxes.Add(_instance._view.Box);
    }

    private bool Aside(UIBattleInfoPanel home)
    {
        PanelBox box = _view.Box;
        // The whole hand is enlarged, or the game explains the states of the player.
        if ((int)CardPool.ShowCardStatus == 1 || home.GetController("showBuff")?.selectedIndex == 1) return true;
        _others.Clear();
        Add(PlayerPanelRows.OpenTasks);
        Add(TeamPickView.Cover);
        UIBattleInfo_Com_MapInfo map = home.com_MapInfo;
        if (map?.showMap != null && map.showMap.selectedIndex == 1) Add(map.com_Minimap);
        // The list of the chips opens from below.
        if (SimpleSingletonProvider<UIManager>.hasInstance)
            Add((ShownNativeWindows.Find<BattleRelicInfoWindow>(SimpleSingletonProvider<UIManager>.inst)?.contentPane as UIBattleRelicInfoWindow)?.list_RelicGroup);
        RightEdge.Table(_others);
        RightEdge.Tiles(_others);
        RightEdge.Lists(_others);
        RightEdge.Clues(_others);
        foreach (PanelBox other in _others)
            if (other.Meets(box)) return true;
        return HandPanelView.Over(box);
    }

    private void Add(FairyGUI.GObject part)
    {
        if (!PanelParts.OnScreen(part)) return;
        Rect at = part.TransformRect(new Rect(0f, 0f, part.width, part.height), FairyGUI.GRoot.inst);
        _others.Add(new PanelBox(at.x, at.y, at.width, at.height));
    }
}
