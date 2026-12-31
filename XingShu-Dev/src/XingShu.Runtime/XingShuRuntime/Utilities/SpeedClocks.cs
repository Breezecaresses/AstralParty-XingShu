using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using GameLogic;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The countdowns of the game go along with the speed, so a faster game would run out of time earlier than the server and
/// answer in the player's place. This ties the ones a person watches to the real time, whichever way the game is sped up.
/// The timers of effects stay. The timer class is in an assembly that is not referenced here.
/// </summary>
internal sealed class SpeedClocks
{
    private const SpeedClockKind Always = SpeedClockKind.All + 1;

    private const string OfOthers = nameof(OperationTimer.StartShowPlayerTimer);
    private const float Off = .01f;
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    // Classes that start countdowns. Their callbacks are what tells a timer of theirs.
    private static readonly Dictionary<string, SpeedClockKind> Owners = new Dictionary<string, SpeedClockKind>(StringComparer.Ordinal)
    {
        // At the end of these the game answers in the player's place, so they are never left to the speed.
        ["GameLogic.OperationTimer"] = Always,
        // The same class shows how long another player still has.
        ["GameLogic.OperationTimer/" + OfOthers] = SpeedClockKind.Others,
        ["UI.RoomHeroPanel"] = Always,
        ["UI.BattleSettlementPanel"] = SpeedClockKind.Results,
        ["UI.RoomWaitPanel"] = SpeedClockKind.Room,
        ["UI.StoryWindow"] = SpeedClockKind.Story,
        // What somebody says in the room.
        ["UI.UIRoomPlayer_Com_PlayerLabel"] = SpeedClockKind.Messages,
        ["UI.UIExpression_Com_ChatItem"] = SpeedClockKind.Messages,
        ["UI.UIExpression_Com_ExpressionItem"] = SpeedClockKind.Messages,
        ["UI.MessageBoxWindow"] = SpeedClockKind.Messages,
        ["UI.LoadingTipWindow"] = SpeedClockKind.Messages,
        ["GameLogic.LoginServiceHelper"] = SpeedClockKind.Messages,
    };

    private static readonly Dictionary<string, SpeedClockKind> Effects = new Dictionary<string, SpeedClockKind>(StringComparer.Ordinal)
    {
        ["Core.GameEffect"] = Always, ["Core.GameCycleEffect"] = Always,
    };

    private static readonly FieldInfo MineField = typeof(OperationTimer).GetField("timerDict", Hidden);
    private static readonly Type Clock = MineField?.FieldType.GetGenericArguments()[1];
    private static readonly FieldInfo Manager = Clock?.GetField("_manager", Hidden);
    private static readonly FieldInfo Running = Manager?.FieldType.GetField("_timers", Hidden);
    private static readonly FieldInfo Waiting = Manager?.FieldType.GetField("_timersToAdd", Hidden);
    private static readonly FieldInfo Unscaled = Clock?.GetField("<usesRealTime>k__BackingField", Hidden);
    private static readonly FieldInfo Looped = Clock?.GetField("<isLooped>k__BackingField", Hidden);
    private static readonly FieldInfo Paused = Clock?.GetField("_timeElapsedBeforePause", Hidden);
    private static readonly FieldInfo Delayed = Clock?.GetField("_delay", Hidden);
    private static readonly FieldInfo Started = Clock?.GetField("_startTime", Hidden);
    private static readonly FieldInfo Length = Clock?.GetField("<duration>k__BackingField", Hidden);
    private static readonly FieldInfo Seen = Clock?.GetField("_lastUpdateTime", Hidden);
    private static readonly FieldInfo[] Callbacks = { Clock?.GetField("_onComplete", Hidden), Clock?.GetField("_onUpdate", Hidden), Clock?.GetField("_onCancel", Hidden) };

    /// <summary>Every timer there is, with the real time it was started at. NaN for the ones that are not a countdown.</summary>
    private Dictionary<object, double> _known = new Dictionary<object, double>(), _still = new Dictionary<object, double>();

    private SpeedClockKind _kinds;

    /// <summary>The game is counting down for this player: a card, a target, a way to go.</summary>
    internal static bool Mine => MineField?.GetValue(null) is ICollection clocks && clocks.Count > 0;

    /// <param name="kinds">Which of the countdowns that are only there to be looked at.</param>
    internal void Tick(double real, SpeedClockKind kinds)
    {
        if (_kinds != kinds) Forget();
        _kinds = kinds;
        if (Running == null || Waiting == null || Unscaled == null || Looped == null || Paused == null || Delayed == null || Started == null || Seen == null
            || Array.IndexOf(Callbacks, null) >= 0) throw new MissingFieldException("UnityTimer.Timer");
        object manager = Manager.GetValue(null);
        // It dies with the scene it was made in.
        if (manager == null || manager is UnityEngine.Object made && made == null)
        {
            _known.Clear();
            return;
        }
        _still.Clear();
        Look((IList)Running.GetValue(manager), real);
        Look((IList)Waiting.GetValue(manager), real);
        Dictionary<object, double> gone = _known;
        _known = _still;
        _still = gone;
    }

    private void Look(IList timers, double real)
    {
        if (timers == null) return;
        for (int i = 0; i < timers.Count; i++)
        {
            object timer = timers[i];
            if (timer == null) continue;
            if (!_known.TryGetValue(timer, out double since))
            {
                if (!IsCountdown(timer)) since = double.NaN;
                // While it is paused, the timer moves its own start along. It is taken over once it goes on.
                else if (Paused.GetValue(timer) != null) continue;
                else since = real - Take(timer);
            }
            else if (!double.IsNaN(since))
            {
                if (Paused.GetValue(timer) != null) continue;
                float start = Time.realtimeSinceStartup - (float)(real - since);
                if (Math.Abs(start - (float)Started.GetValue(timer)) > Off) Started.SetValue(timer, start);
            }
            _still[timer] = since;
        }
    }

    /// <summary>Puts it on the unscaled clock without losing what has passed, and says how much that is.</summary>
    private static float Take(object timer)
    {
        bool unscaled = (bool)Unscaled.GetValue(timer);
        float now = Time.realtimeSinceStartup;
        float passed = Math.Max(0f, (unscaled ? now : Time.time) - (float)Started.GetValue(timer));
        if (unscaled) return passed;
        Started.SetValue(timer, now - passed);
        Seen.SetValue(timer, now);
        Unscaled.SetValue(timer, true);
        return passed;
    }

    private bool IsCountdown(object timer) =>
        !(bool)Looped.GetValue(timer) && !((float)Delayed.GetValue(timer) > 0f) && IsOf(timer, Owners, _kinds | Always);

    private static bool IsOf(object timer, Dictionary<string, SpeedClockKind> owners, SpeedClockKind kinds)
    {
        foreach (FieldInfo field in Callbacks)
        {
            MethodInfo callback = (field.GetValue(timer) as Delegate)?.Method;
            Type owner = callback?.DeclaringType;
            while (owner?.DeclaringType != null) owner = owner.DeclaringType;
            if (owner == null) continue;
            // The compiler names a callback after the method it is written in.
            string name = callback.Name.Contains("<" + OfOthers + ">") ? owner.FullName + "/" + OfOthers : owner.FullName;
            if (owners.TryGetValue(name, out SpeedClockKind kind) && (kind & kinds) != 0) return true;
        }
        return false;
    }

    /// <summary>Marks on the board that have been given their time at another speed. Returns those that are still there.</summary>
    internal static List<SpeedStretch.Span> Stretch(List<SpeedStretch.Span> marks, float clock)
    {
        var still = new List<SpeedStretch.Span>();
        object manager = Manager?.GetValue(null);
        if (manager == null || manager is UnityEngine.Object made && made == null) return still;
        if (Running == null || Waiting == null || Length == null || Started == null || Unscaled == null || Paused == null) throw new MissingFieldException("UnityTimer.Timer");
        foreach (FieldInfo list in new[] { Running, Waiting })
        {
            if (!(list.GetValue(manager) is IList timers)) continue;
            foreach (object timer in timers)
            {
                if (timer == null || (bool)Unscaled.GetValue(timer) || Paused.GetValue(timer) != null) continue;
                if (!SpeedStretch.Find(marks, (float)Length.GetValue(timer), out SpeedStretch.Span span) || !IsOf(timer, Effects, Always)) continue;
                span.Seconds = SpeedStretch.Left(span, Time.time - (float)Started.GetValue(timer), clock);
                span.Clock = clock;
                Length.SetValue(timer, span.Seconds);
                still.Add(span);
            }
        }
        return still;
    }

    internal void Forget()
    {
        _known.Clear();
        _still.Clear();
    }
}
