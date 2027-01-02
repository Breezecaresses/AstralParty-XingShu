using System;
using Core.Scene;
using GameLogic;
using party.model;
using party.protocol;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Features;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The speed-up as the player sees it, whichever of the two ways is in use: by the game's own clock, or by the system
/// component. Keys, buttons, the ball and the launcher all go through here.
/// </summary>
internal static class SpeedControls
{
    internal const string NoComponent = "没有检测到系统组件。请在启动器的加速设置里安装，或把加速方式换成“游戏内”";

    private static int _clockFrame = -1;
    private static float _clock = 1f;

    internal static bool Native => XingShuSpeedEngineCoordinator.CurrentEngine == XingShuSpeedEngineMode.NativeHook;

    internal static bool UsingNative => XingShuSpeedEngineCoordinator.UsingNative;

    internal static bool FallingBackToManaged => XingShuSpeedEngineCoordinator.IsFallingBackToManaged;

    /// <summary>Goes up with every change, so others need not compare.</summary>
    internal static int Revision { get; private set; }

    /// <summary>Always changeable: when PC prefers system component without version.dll, runtime transparently falls back to managed Time.timeScale.</summary>
    internal static bool CanChange => true;

    /// <summary>What the player has set, also while falling back from a missing system component.</summary>
    internal static bool Switched => Native ? XingShuSpeedEngineCoordinator.NativeEnabled : GameSpeedControllerGUI.IsSpeedEnabled;

    internal static bool IsOn => CanChange && Switched;

    internal static float Chosen => Native ? XingShuSpeedEngineCoordinator.NativeSpeed : GameSpeedControllerGUI.CurrentTimeScale;

    internal static float Least => Native ? XingShuConfigKeys.NativeSpeedValueMin : XingShuConfigKeys.TimeScaleMin;

    /// <summary>The older components stop at ten times.</summary>
    internal static float Most => Component ? XingShuNativeSpeedAdapter.Most : SpeedRules.Most;

    /// <summary>How fast everything really runs, other tools included.</summary>
    internal static float Applied
    {
        get
        {
            if (_clockFrame != Time.frameCount)
            {
                _clockFrame = Time.frameCount;
                // The component says at once how fast it is; measuring takes a second.
                _clock = Component ? XingShuSpeedEngineCoordinator.NativeEffectiveSpeed : GameSpeedControllerGUI.EffectiveTimeScale * Others;
            }
            return _clock;
        }
    }

    /// <summary>The share of it that comes from the system clock. Whatever ignores the game's own clock follows that by itself.</summary>
    internal static float System => Component ? Applied : Others;

    /// <summary>The share that videos follow by themselves. Our own component leaves everything alone that is not the game itself.</summary>
    internal static float VideosAlready => Component && XingShuNativeSpeedAdapter.OnlyTheGame ? 1f : System;

    private static bool Component => UsingNative;

    /// <summary>How fast another tool makes the game by its system clock. 1 when there is none.</summary>
    internal static float Others => GameSpeedControllerGUI.OtherToolsSpeed;

    /// <summary>A setting has changed.</summary>
    internal static void Changed()
    {
        Revision++;
        Applies();
    }

    /// <summary>The speed the game runs at has changed.</summary>
    internal static void Applies() => _clockFrame = -1;

    internal static void SetSpeed(float speed)
    {
        if (Native) XingShuSpeedEngineCoordinator.SetNativeSpeed(speed);
        else GameSpeedControllerGUI.SetTimeScale(speed);
    }

    internal static void Set(bool on)
    {
        if (on && !CanChange)
        {
            SpeedPad.Tell(NoComponent);
            return;
        }
        if (on && SpeedRules.IsNormal(Chosen)) SetSpeed(SpeedRules.Usual);
        Switch(on);
        SpeedPad.Tell();
    }

    internal static void Switch(bool on)
    {
        if (Native) XingShuSpeedEngineCoordinator.SetNativeEnabled(on);
        else GameSpeedControllerGUI.SetEnabled(on);
    }

    // At the original speed there is nothing to switch off yet.
    internal static void Toggle() => Set(!IsOn || SpeedRules.IsNormal(Chosen));

    /// <summary>One step up or down. Back at the original speed it is switched off, and the speed from before is kept for the next time.</summary>
    /// <param name="held">The key is still down. That goes no further than most computers do; pressing it again does.</param>
    internal static void Step(int direction, bool held = false)
    {
        if (!CanChange)
        {
            SpeedPad.Tell(NoComponent);
            return;
        }
        float now = IsOn ? Chosen : 1f, size = SpeedSettings.StepSize;
        if (held && direction > 0 && now >= SpeedRules.Handy - .005f) return;
        float next = SpeedRules.Step(now, direction, now < 1f ? SpeedRules.LeastByStep(size) : 1f, size, held ? Math.Max(now, SpeedRules.Handy) : Most);
        if (SpeedRules.IsNormal(next))
        {
            Set(false);
            return;
        }
        SetSpeed(next);
        if (IsOn) SpeedPad.Tell();
        else Set(true);
    }

    // ── What is going on ────────────────────────────────────────────────────

    private const double StillMine = .2;
    private static double _mineUntil;

    // What the server last asked this player in a match without countdowns, where nothing else tells.
    private static long _asked;

    private static bool _replayGivesWay;

    /// <summary>
    /// The speed of the replay, while it is part of the speed of the whole game. The game has it in the speed of its
    /// characters, dice and effects as well, where it is taken out by this. 1 at all other times.
    /// </summary>
    internal static float ReplayShare
    {
        get
        {
            if (!_replayGivesWay || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return 1f;
            float speed = SimpleSingletonProvider<GameLogicManager>.inst.replay?.Session?.PlaySpeedMultiplier ?? 1f;
            return speed > 1f ? speed : 1f;
        }
    }

    internal static void LeaveReplay() => GiveWay(false);

    private static void GiveWay(bool now)
    {
        if (_replayGivesWay == now) return;
        _replayGivesWay = now;
        // Whoever is moving already has to look again.
        SkipAnimationRuntime.TellSpeedChanged();
    }

    /// <summary>What the server asks of the players. From MatchProtocolObserver, once for each message.</summary>
    internal static void Observe(PredictActionS2C model)
    {
        if (model?.Actions == null || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        if (logic.account == null) return;
        foreach (party.model.Action action in model.Actions)
        {
            if (action == null || action.NotBro || !logic.account.IsSelf(action.PlayerId)) continue;
            // With the next question the one before is over, however that came.
            _asked = AutoFrontPolicy.KindOf(action.Id) != null && (HasNoCountdown(logic.room?.curRoomInfo) || action.Id == AutoFrontPolicy.Story) ? action.Sn : 0L;
        }
    }

    // See OperationTimer.ActionDownTime.
    private static bool HasNoCountdown(RoomInfo room) => room != null && (room.IsCampaign() || room.MapType == 10 || room.IsHeroTrial());

    /// <summary>The player has to do something, and the speed for that is in effect.</summary>
    internal static bool WaitsForMe { get; private set; }

    internal static float Wanted(bool held, double real)
    {
        var plan = new SpeedPlan
        {
            On = IsOn,
            Speed = Chosen,
            OnlyInMatch = SpeedSettings.OnlyInMatch,
            Replay = SpeedSettings.Replay,
            MyTurn = SpeedSettings.MyTurn,
            Hold = CanChange ? SpeedSettings.Hold : 0f,
        };
        WaitsForMe = false;
        if (!plan.On && !held)
        {
            GiveWay(false);
            return 1f;
        }

        var now = new SpeedMoment { Held = held };
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
        SceneManager scenes = SimpleSingletonProvider<SceneManager>.hasInstance ? SimpleSingletonProvider<SceneManager>.inst : null;
        now.InMatch = scenes?.currentType != null && scenes.currentType.Value == SceneType.Battle;
        now.Replay = now.InMatch && logic?.replay?.Session != null && logic.replay.Session.IsReplay;
        // The search for a match counts on the system clock, and leaves by itself in the end.
        if (!now.InMatch)
        {
            _asked = 0L;
            if (Component && logic?.match != null && logic.match.CheckTimer())
            {
                GiveWay(false);
                return 1f;
            }
        }
        if (now.Replay)
        {
            now.ReplaySpeed = logic.replay.Session.PlaySpeedMultiplier;
            now.ReplayGivesWay = SkipAnimationRuntime.SpeedsPassHere;
        }
        else if (now.InMatch && plan.MyTurn > 0f)
        {
            if (AsksMe(logic)) _mineUntil = real + StillMine;
            now.WaitingForMe = real < _mineUntil;
        }
        WaitsForMe = now.WaitingForMe && !held;
        float speed = SpeedRules.Choose(in plan, in now);
        GiveWay(now.ReplayGivesWay && speed > 1f);
        return speed;
    }

    private static bool AsksMe(GameLogicManager logic)
    {
        if (logic == null || logic.watch != null && logic.watch.PlayerIsWatcher()) return false;
        if (SpeedClocks.Mine) return true;
        RoomInfo room = logic.room?.curRoomInfo;
        if (room == null) return false;
        if (_asked != 0L && room._finishSn.Contains(_asked)) _asked = 0L;
        return _asked != 0L || HasNoCountdown(room) && logic.action != null && logic.action.playerAction != PlayerActionEnum.NONE;
    }
}
