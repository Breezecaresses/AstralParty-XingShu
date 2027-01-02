using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Core.Net;
using Core.Scene;
using Cysharp.Threading.Tasks;
using GameLogic;
using party.model;
using party.protocol;
using Tools;
using UI;
using UnityEngine;
using XingShu.Bridge;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Standalone official module <c>bring-to-front</c> (自动置前): brings the window of the game back to the front when the player
/// is needed. It only finds the moment (<see cref="AutoFrontPolicy"/>). The window is moved by the launcher, because code
/// that is loaded while the game runs cannot call user32. There is nothing of it on phones, where a game in the
/// background stands still and hears nothing.
/// </summary>
internal sealed class AutoFrontRuntime : MonoBehaviour
{
    private const double LookEvery = .2, HooksEvery = .5;
    // How long the player has to go to another window before the trial.
    private const double TrialAfter = 5;

    // The game hands these out as well, but only as a type from an assembly that is not referenced here.
    private static readonly FieldInfo Clocks = typeof(OperationTimer).GetField("timerDict", BindingFlags.Static | BindingFlags.NonPublic);

    private static AutoFrontRuntime _instance;

    private readonly FrontAsks _asks = new FrontAsks();
    private readonly FrontWatch _watch = new FrontWatch();
    private readonly FrontGate _gate = new FrontGate();
    private readonly List<FrontMoment> _told = new List<FrontMoment>();
    private readonly PanelGuard _guard = new PanelGuard("AutoFront");

    private bool _enabled;
    private int _moments;
    private double _nextLook, _nextHooks, _trialAt = -1;
    private long _room;

    private CommunicateSignal _chat;
    private RPCMsgManager _rpc;
    private FriendInviteNotifyS2CRPC.OnFriendInviteNotifyS2CServerDelegate _roomInvite, _roomInviteBefore;
    private MatchTeamInviteNotifyRPC.OnMatchTeamInviteNotifyServerDelegate _teamInvite, _teamInviteBefore;
    private bool _inRoomInvite, _inTeamInvite;

    // For the settings: when and why it was last asked for, and what came of it.
    private string _lastWhy, _lastAt, _lastResult;

    internal static void Install(GameObject host)
    {
#if !XINGSHU_ANDROID_PREVIEW
        if (host == null || !LauncherModules.CanLoad(nameof(AutoFrontRuntime))) return;
        if (host.GetComponent<AutoFrontRuntime>() == null) host.AddComponent<AutoFrontRuntime>();
#endif
    }

    // ── Settings ──

    internal static bool IsEnabled => _instance != null ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.AutoFrontEnabled, XingShuConfigKeys.AutoFrontEnabledDefault);

    internal static void SetEnabled(bool on)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.AutoFrontEnabled, on);
        if (_instance == null || _instance._enabled == on) return;
        _instance._enabled = on;
        _instance.Forget();
    }

    private static int Moments => _instance != null ? _instance._moments
        : XingShuConfigService.GetInt(XingShuConfigKeys.AutoFrontMoments, AutoFrontPolicy.DefaultMoments);

    internal static bool Wants(FrontMoment moment) => AutoFrontPolicy.Wants(Moments, moment);

    internal static void SetWants(FrontMoment moment, bool on)
    {
        int moments = AutoFrontPolicy.With(Moments, moment, on);
        XingShuConfigService.SetInt(XingShuConfigKeys.AutoFrontMoments, moments);
        if (_instance != null) _instance._moments = moments;
    }

    /// <summary>In a few seconds, wherever the player is then.</summary>
    internal static void Try()
    {
        if (_instance != null) _instance._trialAt = ThinkingClock.RealSeconds() + TrialAfter;
    }

    internal static bool CanTry => _instance != null && XingShuBridgeClient.Instance.HubCanBringToFront;

    internal static string Status
    {
        get
        {
            XingShuBridgeClient hub = XingShuBridgeClient.Instance;
            if (!hub.IsConnected || !hub.IsHandshakeComplete)
                return "跳回来这一步由星枢启动器完成，现在没有连上它。请打开启动器，缩在托盘里也可以。";
            if (!hub.HubCanBringToFront) return "星枢启动器的版本太旧，还不能把游戏窗口跳到最前面，请先更新启动器。";
            string last = _instance != null && _instance._lastWhy != null
                ? "\n上次：" + _instance._lastAt + "，" + _instance._lastWhy + (_instance._lastResult != null ? "，" + _instance._lastResult : "") + "。" : "";
            return "已连上星枢启动器，可以使用。" + last;
        }
    }

    // ── What is heard from elsewhere ──

    /// <summary>What the server asks of the players. From <see cref="MatchProtocolObserver"/>, once for each message.</summary>
    internal static void Observe(PredictActionS2C model)
    {
        FrontAsks asks = _instance != null && _instance._enabled ? _instance._asks : null;
        FrontWaiting waits = XingShuBridgeClient.Instance.HubHasDeskBall ? Waits : null;
        if (asks == null && waits == null || model?.Actions == null || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
        GameLogicManager game = SimpleSingletonProvider<GameLogicManager>.inst;
        RoomInfo room = game.room?.curRoomInfo;
        if (room == null || game.account == null || IsAside(game)) return;
        // In these the game sets no clock, see OperationTimer.ActionDownTime.
        bool clock = !room.IsCampaign() && room.MapType != 10 && !room.IsHeroTrial();
        double now = ThinkingClock.RealSeconds();
        if (waits != null && room.Id != _waitsRoom)
        {
            waits.Clear();
            _waitsRoom = room.Id;
        }
        foreach (party.model.Action action in model.Actions)
        {
            if (!AsksMe(game, action)) continue;
            asks?.Add(action.Sn, action.Id, clock, now);
            waits?.Add(action.Sn, action.Id, clock, now);
        }
    }

    // The others are told of some requests as well; the game itself passes over those.
    private static bool AsksMe(GameLogicManager game, party.model.Action action) =>
        action != null && !action.NotBro && game.account.IsSelf(action.PlayerId);

    // The clocks of the requests, by their numbers.
    private static Func<long, bool> Counting()
    {
        var clocks = Clocks?.GetValue(null) as IDictionary;
        return sn => clocks != null && clocks.Contains(sn);
    }

    private static Func<long, bool> Finished(RoomInfo room)
    {
        List<long> done = room?._finishSn;
        return sn => done != null && done.Contains(sn);
    }

    internal static void Answered(BridgeEnvelope message)
    {
        if (_instance == null || !(message?.payload is Dictionary<string, object> told) || !told.TryGetValue("outcome", out object outcome)) return;
        switch (outcome as string)
        {
            case "front": _instance._lastResult = "已跳回"; break;
            case "already": _instance._lastResult = "当时游戏已经在最前面"; break;
            case "flashing": _instance._lastResult = "系统没有允许，已让任务栏图标闪烁"; break;
            default: _instance._lastResult = "没有找到游戏窗口"; break;
        }
        XingShuRuntimeHost.LogLifecycle("[AutoFront] " + _instance._lastWhy + ": " + outcome);
    }

    // ── For the ball on the desk. That has nothing to do with this module being on, or there at all. ──

    // The window is called to the front once for each request, when it is due. If the player left after that, or Windows did
    // not allow it, the window stays away.
    private const double ComesBack = 2;

    private static readonly FrontWaiting Waits = new FrontWaiting();
    private static long _waitsRoom;

    /// <summary>Something waits for the player, and the window will not come back by itself for it. To be asked all the time.</summary>
    internal static bool WaitsForPlayer()
    {
        if (Waits.Count == 0) return false;
        GameLogicManager game = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
        RoomInfo room = game?.room?.curRoomInfo;
        RoomController control = game?.room?.roomController;
        if (room == null || room.Id != _waitsRoom || control == null || StageOf(control.roomStateType) != FrontStage.Running || IsAside(game))
        {
            Waits.Clear();
            return false;
        }
        return Waits.Look(Counting(), Finished(room), ThinkingClock.RealSeconds(), (kind, waited) => waited >= ComesBack || !CallsFor(kind));
    }

    internal static void ForgetWaiting() => Waits.Clear();

    private static bool CallsFor(FrontMoment moment) =>
        _instance != null && _instance._enabled && Wants(moment) && XingShuBridgeClient.Instance.HubCanBringToFront;

    private void OnShortChat(long player, int message)
    {
        try
        {
            if (!_enabled || !InHall() || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
            GameLogicManager game = SimpleSingletonProvider<GameLogicManager>.inst;
            // In a match the game sends the same signal for the player's own messages.
            if (game?.account != null && !IsAside(game) && !game.account.IsSelf(player)) _told.Add(FrontMoment.Call);
        }
        catch (Exception ex) { _guard.Report(ex); }
    }

    private void OnInvited()
    {
        if (!_enabled || !InHall() || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
        GameLogicManager game = SimpleSingletonProvider<GameLogicManager>.inst;
        if (game == null || IsAside(game)) return;
        // The game shows no sign of an invitation then either.
        if (game.room?.IsInRoom == true || game.match?.matchData?.InTeam == true || game.account?.GetPlayerInfo()?.OnlineStatus == 1) return;
        _told.Add(FrontMoment.Invite);
    }

    // ── Life ──

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(this);
            return;
        }
        _instance = this;
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.AutoFrontEnabled, XingShuConfigKeys.AutoFrontEnabledDefault);
        _moments = XingShuConfigService.GetInt(XingShuConfigKeys.AutoFrontMoments, AutoFrontPolicy.DefaultMoments);
    }

    private void OnDestroy()
    {
        if (_instance != this) return;
        _instance = null;
        Unhook();
    }

    private void Update()
    {
        if (!_guard.Ready) return;
        try
        {
            double now = ThinkingClock.RealSeconds();
            if (_trialAt >= 0 && now >= _trialAt)
            {
                _trialAt = -1;
                Call("试了一下", now);
            }
            if (!_enabled || now < _nextLook) return;
            _nextLook = now + LookEvery;
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
            GameLogicManager game = SimpleSingletonProvider<GameLogicManager>.inst;
            if (now >= _nextHooks)
            {
                _nextHooks = now + HooksEvery;
                Hook(game);
            }
            FrontSight sight = See(game);
            if (sight.Aside || sight.Stage != FrontStage.Running || _room != 0L && sight.Room != _room) _asks.Clear();
            _room = sight.Room;
            if (_asks.Count > 0) _asks.Look(Counting(), Finished(game.room?.curRoomInfo), now, _told);
            _watch.Look(sight, now, _told);
            // Looked at while the player is here as well: what they have seen begin does not call them later.
            FrontMoment? moment = _gate.Pass(_told, _moments, !Application.isFocused, now);
            _told.Clear();
            if (moment != null) Call(AutoFrontPolicy.Says(moment.Value), now);
        }
        catch (Exception ex)
        {
            _told.Clear();
            _guard.Report(ex);
        }
    }

    private void Call(string why, double now)
    {
        _lastWhy = why;
        _lastAt = DateTime.Now.ToString("HH:mm:ss");
        XingShuBridgeClient hub = XingShuBridgeClient.Instance;
        if (!hub.HubCanBringToFront)
        {
            _lastResult = "启动器没有连上，没能跳回";
            return;
        }
        _lastResult = null;
        hub.SendEnvelope(BridgeProtocol.TypeGameFrontRequest, new Dictionary<string, object>());
    }

    private void Forget()
    {
        _asks.Clear();
        _watch.Reset();
        _told.Clear();
    }

    // ── What the game shows ──

    private static bool IsAside(GameLogicManager game) => game.replay?.Session?.IsReplay == true || game.watch?.PlayerIsWatcher() == true;

    private static bool InHall()
    {
        SceneManager scenes = SimpleSingletonProvider<SceneManager>.hasInstance ? SimpleSingletonProvider<SceneManager>.inst : null;
        return scenes?.currentType != null && scenes.currentType.Value == SceneType.Home;
    }

    private static FrontSight See(GameLogicManager game)
    {
        var sight = new FrontSight { Aside = IsAside(game), Away = !Application.isFocused };
        if (sight.Aside) return sight;
        MessageBoxWindow box = SimpleSingletonProvider<UIManager>.hasInstance
            ? ShownNativeWindows.Find<MessageBoxWindow>(SimpleSingletonProvider<UIManager>.inst) : null;
        sight.Dialog = box != null ? RuntimeHelpers.GetHashCode(box) : 0;

        long me = game.account != null ? game.account.GetPlayerID() : 0L;
        RoomController control = game.room?.roomController;
        RoomInfo room = control?.localRoom;
        if (room != null && control.roomStateType != RoomStateType.NONE)
        {
            sight.Room = room.Id;
            sight.Stage = StageOf(control.roomStateType);
            sight.IsHost = me != 0L && room.MasterId == me;
            if (sight.Stage == FrontStage.Wait && room.Players != null)
            {
                bool here = false, others = true, mine = sight.IsHost;
                foreach (RoomPlayer one in room.Players)
                {
                    if (one == null) continue;
                    sight.People++;
                    if (one.Id == me) here = true;
                    // The host has a start button in place of the one for being ready.
                    bool ready = one.Id == room.MasterId || one.IsBot || one.RoomReady;
                    if (ready) sight.Ready++;
                    if (one.Id == me) mine = ready;
                    else if (!ready) others = false;
                }
                // To watch a match, the game opens the room before it says that this player only watches.
                if (!here) sight.People = sight.Ready = 0;
                sight.AllReady = sight.People > 1 && others && mine;
                sight.OnlyMe = sight.People > 1 && others && !mine;
            }
            else if (sight.Stage == FrontStage.Choose && control.ChangeSlotData != null)
            {
                foreach (ApplySlotData one in control.ChangeSlotData)
                    if (one.targetId == me && !one.Reject) sight.Swaps++;
            }
            return sight;
        }

        MatchData team = game.match?.matchData;
        if (team == null || !team.InTeam || team.TeamPlayers == null || team.TeamPlayers.Count < 2 || team.MatchLeaderId != me) return sight;
        if (team.MatchStatus == MatchTeamInfo.Types.State.Matching || team.MatchStatus == MatchTeamInfo.Types.State.Playing) return sight;
        sight.TeamReady = true;
        foreach (RoomPlayer one in team.TeamPlayers)
            if (one != null && one.Id != me && !one.RoomReady) sight.TeamReady = false;
        return sight;
    }

    private static FrontStage StageOf(RoomStateType type)
    {
        switch (type)
        {
            case RoomStateType.WAIT: return FrontStage.Wait;
            case RoomStateType.CHOICE: return FrontStage.Choose;
            case RoomStateType.READY: return FrontStage.Loading;
            case RoomStateType.RUNNING: return FrontStage.Running;
            case RoomStateType.SETTLEMENT: return FrontStage.Settled;
            default: return FrontStage.None;
        }
    }

    // ── Hooks. The game can put its own callbacks back at any time, so they are looked after. ──

    private void Hook(GameLogicManager game)
    {
        CommunicateSignal chat = game.communicate?.Signal;
        if (chat != null && !ReferenceEquals(chat, _chat))
        {
            _chat?.shortChat?.RemoveListener(OnShortChat);
            _chat = chat;
            chat.shortChat?.AddListener(OnShortChat);
        }

        NetManager net = MonoSingletonProvider<NetManager>.inst;
        RPCMsgManager rpc = net != null ? net.RPC : null;
        if (rpc == null) return;
        if (!ReferenceEquals(rpc, _rpc))
        {
            UnhookInvites();
            _rpc = rpc;
        }
        if (_roomInvite == null)
            _roomInvite = (model, error, dispatch) =>
            {
                if (_inRoomInvite) return UniTask.CompletedTask;
                _inRoomInvite = true;
                try
                {
                    if (error == 0) Safely(OnInvited);
                    return _roomInviteBefore != null
                        ? MatchProtocolObserver.ShieldRpcCallback(() => _roomInviteBefore(model, error, dispatch), "AutoFront.RoomInvite") : UniTask.CompletedTask;
                }
                finally { _inRoomInvite = false; }
            };
        if (_teamInvite == null)
            _teamInvite = (model, error, dispatch) =>
            {
                if (_inTeamInvite) return UniTask.CompletedTask;
                _inTeamInvite = true;
                try
                {
                    if (error == 0) Safely(OnInvited);
                    return _teamInviteBefore != null
                        ? MatchProtocolObserver.ShieldRpcCallback(() => _teamInviteBefore(model, error, dispatch), "AutoFront.TeamInvite") : UniTask.CompletedTask;
                }
                finally { _inTeamInvite = false; }
            };
        var room = rpc.FriendInviteNotifyS2C?.OnFriendInviteNotifyS2CServerCallBackAsync;
        if (room != null && room != _roomInvite && room.Method.DeclaringType?.Assembly == typeof(RPCMsgManager).Assembly)
        {
            _roomInviteBefore = room;
            rpc.FriendInviteNotifyS2C.OnFriendInviteNotifyS2CServerCallBackAsync = _roomInvite;
        }
        var team = rpc.MatchTeamInviteNotify?.OnMatchTeamInviteNotifyServerCallBackAsync;
        if (team != null && team != _teamInvite && team.Method.DeclaringType?.Assembly == typeof(RPCMsgManager).Assembly)
        {
            _teamInviteBefore = team;
            rpc.MatchTeamInviteNotify.OnMatchTeamInviteNotifyServerCallBackAsync = _teamInvite;
        }
    }

    private void Safely(System.Action what)
    {
        try
        {
            what();
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
        }
    }

    private void UnhookInvites()
    {
        if (_rpc != null)
        {
            if (_roomInvite != null && _rpc.FriendInviteNotifyS2C?.OnFriendInviteNotifyS2CServerCallBackAsync == _roomInvite)
                _rpc.FriendInviteNotifyS2C.OnFriendInviteNotifyS2CServerCallBackAsync = _roomInviteBefore;
            if (_teamInvite != null && _rpc.MatchTeamInviteNotify?.OnMatchTeamInviteNotifyServerCallBackAsync == _teamInvite)
                _rpc.MatchTeamInviteNotify.OnMatchTeamInviteNotifyServerCallBackAsync = _teamInviteBefore;
        }
        _rpc = null;
        _roomInviteBefore = null;
        _teamInviteBefore = null;
    }

    private void Unhook()
    {
        _chat?.shortChat?.RemoveListener(OnShortChat);
        _chat = null;
        UnhookInvites();
    }
}
