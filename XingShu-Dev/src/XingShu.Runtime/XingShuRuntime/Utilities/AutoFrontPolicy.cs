using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

/// <summary>What can call the player back. The numbers are the bits of the saved setting: add at the end, never renumber.</summary>
internal enum FrontMoment
{
    // The game waits for something only this player can do.
    Turn = 0, Fight = 1, Pick = 2,
    // Everybody in the room is ready, by how many they are.
    Ready2 = 3, Ready3 = 4, Ready4 = 5,
    // The others are ready and this player is not.
    OnlyMe = 6,
    // Somebody sent one of the short messages.
    Call = 7,
    Host = 8, Out = 9,
    // Everybody in the team is ready, and this player is the one who starts the search.
    Team = 10,
    Choose = 11, Swap = 12, Enter = 13, Result = 14, Back = 15,
    Invite = 16, Dialog = 17,
}

internal enum FrontStage { None, Wait, Choose, Loading, Running, Settled }

/// <summary>What the game shows at one look.</summary>
internal struct FrontSight
{
    // A replay, or somebody else's match: nothing in it is asked of this player.
    internal bool Aside;
    internal long Room;
    internal FrontStage Stage;
    // The player is in another window.
    internal bool Away;
    // Those who sit in the room, without the ones who only watch, and how many of them are ready. The host always is.
    internal int People, Ready;
    internal bool AllReady, OnlyMe, IsHost;
    // How many have asked to change places with this player and have no answer.
    internal int Swaps;
    internal bool TeamReady;
    // Which window with a message is on top, 0 for none.
    internal int Dialog;
}

/// <summary>Which moments the player wants, and which kind of moment a request of the server is.</summary>
internal static class AutoFrontPolicy
{
    // Not in it: entering the board and the results. Nothing is lost by coming later.
    internal const int DefaultMoments = (1 << 18) - 1 - (1 << (int)FrontMoment.Enter) - (1 << (int)FrontMoment.Result);

    // The game answers these by itself.
    private static readonly HashSet<int> ByItself = new HashSet<int> { 5037, 5043, 5049, 5053, 5059, 5071, 5259, 5417 };
    private static readonly HashSet<int> Turns = new HashSet<int> { 5021, 5027, 5055, 5067, 5073, 5075 };
    private static readonly HashSet<int> Fights = new HashSet<int> { 5035, 5039, 5047 };
    // A story: the others wait until it was read, and there is no clock for it.
    internal const int Story = 5313;

    internal static bool Wants(int moments, FrontMoment moment) => (moments >> (int)moment & 1) != 0;

    internal static int With(int moments, FrontMoment moment, bool on) => on ? moments | 1 << (int)moment : moments & ~(1 << (int)moment);

    /// <summary>
    /// What a request is about, null when the game answers it without the player. One that a later version of the game adds
    /// counts as a choice: its clock tells that the player is needed.
    /// </summary>
    internal static FrontMoment? KindOf(int action)
    {
        if (action <= 0 || ByItself.Contains(action)) return null;
        return Turns.Contains(action) ? FrontMoment.Turn : Fights.Contains(action) ? FrontMoment.Fight : FrontMoment.Pick;
    }

    internal static FrontMoment? ReadyFor(int people) =>
        people == 2 ? FrontMoment.Ready2 : people == 3 ? FrontMoment.Ready3 : people >= 4 ? FrontMoment.Ready4 : (FrontMoment?)null;

    /// <summary>What happened, for the line that says why the window came to the front.</summary>
    internal static string Says(FrontMoment moment)
    {
        switch (moment)
        {
            case FrontMoment.Turn: return "轮到你行动";
            case FrontMoment.Fight: return "战斗中等你操作";
            case FrontMoment.Pick: return "等你做选择";
            case FrontMoment.Ready2: return "房间里两个人都准备好了";
            case FrontMoment.Ready3: return "房间里三个人都准备好了";
            case FrontMoment.Ready4: return "房间里四个人都准备好了";
            case FrontMoment.OnlyMe: return "房间里只差你没有准备";
            case FrontMoment.Call: return "有人发来快捷消息";
            case FrontMoment.Host: return "房主转给了你";
            case FrontMoment.Out: return "你离开了房间，或房间已解散";
            case FrontMoment.Team: return "小队都准备好了，等你开始匹配";
            case FrontMoment.Choose: return "开始选角色";
            case FrontMoment.Swap: return "有人申请和你换位置";
            case FrontMoment.Enter: return "进入对局";
            case FrontMoment.Result: return "对局结束";
            case FrontMoment.Back: return "回到了房间";
            case FrontMoment.Invite: return "收到邀请";
            case FrontMoment.Dialog: return "游戏弹出了提示窗口";
            default: return "";
        }
    }
}

/// <summary>
/// The requests of the server to this player. They come before the board has caught up with them, and some are answered
/// without the player, so each is kept until its clock runs and it is still open a moment later.
/// </summary>
internal abstract class FrontRequests
{
    // The automatic answers of the runtime, such as leaving a shop, come within .14 s.
    internal const double Settle = .3;
    // Without a clock nothing tells when the window has opened.
    internal const double Untimed = 1.2;
    private const int Most = 32;

    protected struct Ask
    {
        internal long Sn;
        internal FrontMoment Kind;
        internal bool NoClock;
        internal double Came, Counts;
    }

    protected readonly List<Ask> _open = new List<Ask>();

    internal int Count => _open.Count;

    internal void Clear() => _open.Clear();

    /// <summary>clock: whether this match gives the player a time limit at all.</summary>
    internal virtual void Add(long sn, int action, bool clock, double now)
    {
        FrontMoment? kind = AutoFrontPolicy.KindOf(action);
        if (kind == null) return;
        // After a reconnect the server asks again.
        foreach (Ask one in _open)
            if (one.Sn == sn) return;
        if (_open.Count >= Most) _open.RemoveAt(0);
        _open.Add(new Ask { Sn = sn, Kind = kind.Value, NoClock = !clock || action == AutoFrontPolicy.Story, Came = now, Counts = -1 });
    }

    // Whether it waits for the player by now.
    protected bool Due(int i, Func<long, bool> counting, double now) => Waited(i, counting, now) >= 0;

    // For how long it has been waiting for the player. Less than nothing while it is not due.
    protected double Waited(int i, Func<long, bool> counting, double now)
    {
        Ask one = _open[i];
        if (one.NoClock) return now - one.Came - Untimed;
        bool counts = counting(one.Sn);
        if (counts != one.Counts >= 0)
        {
            one.Counts = counts ? now : -1;
            _open[i] = one;
        }
        return counts ? now - one.Counts - Settle : -1;
    }
}

/// <summary>Tells once of each request.</summary>
internal sealed class FrontAsks : FrontRequests
{
    /// <summary>What the player is needed for now. Each request is told once.</summary>
    internal void Look(Func<long, bool> counting, Func<long, bool> answered, double now, List<FrontMoment> told)
    {
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            FrontMoment kind = _open[i].Kind;
            bool done = answered(_open[i].Sn);
            if (!done && !Due(i, counting, now)) continue;
            _open.RemoveAt(i);
            if (!done) told.Add(kind);
        }
    }
}

/// <summary>Says for as long as it is so that something waits for the player.</summary>
internal sealed class FrontWaiting : FrontRequests
{
    internal override void Add(long sn, int action, bool clock, double now)
    {
        // The next question to the same player: the one before is over, however that came. Without a clock nothing else tells.
        if (AutoFrontPolicy.KindOf(action) != null) _open.RemoveAll(one => one.NoClock && one.Sn != sn);
        base.Add(sn, action, clock, now);
    }

    /// <summary>counts: whether a moment of this kind is of interest, after it has waited for so many seconds.</summary>
    internal bool Look(Func<long, bool> counting, Func<long, bool> answered, double now, Func<FrontMoment, double, bool> counts)
    {
        bool waits = false;
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            if (answered(_open[i].Sn))
            {
                _open.RemoveAt(i);
                continue;
            }
            double waited = Waited(i, counting, now);
            if (waited >= 0 && counts(_open[i].Kind, waited)) waits = true;
        }
        return waits;
    }
}

/// <summary>Compares each look at the game with the one before, and tells what has begun since.</summary>
internal sealed class FrontWatch
{
    // While it connects again, the game leaves the room for a moment and comes back.
    internal const double GoneFor = 3;
    // In a match it is hardly ever gone for another reason, and the connection may take its time.
    internal const double GoneInMatch = 15;
    // Some windows of the game are closed again by the runtime itself.
    internal const double DialogFor = .7;

    private readonly HashSet<int> _dialogs = new HashSet<int>();
    private bool _seen, _toldGone, _sawGone, _sawDialog;
    private FrontSight _last;
    // For how many ready people the player was called to this room already. Somebody who comes and goes again without
    // getting ready changes nothing; one who takes it back does.
    private long _readyRoom;
    private int _toldReady, _toldOthers;
    // The last stage in a room, and since when there is none.
    private FrontStage _was;
    private double _goneSince, _dialogSince;

    internal void Reset()
    {
        _seen = false;
        _was = FrontStage.None;
    }

    internal void Look(FrontSight now, double time, List<FrontMoment> told)
    {
        if (now.Aside)
        {
            Reset();
            return;
        }
        if (!_seen)
        {
            // What is already there was there before anybody looked.
            _seen = _toldGone = true;
            _dialogs.Clear();
            if (now.Dialog != 0) _dialogs.Add(now.Dialog);
            _readyRoom = now.Room;
            _toldReady = now.AllReady ? now.Ready : 0;
            _toldOthers = now.OnlyMe ? now.Ready : 0;
            _last = now;
            _was = now.Stage;
            return;
        }

        Stages(now, time, told);
        if (now.Stage == FrontStage.Wait)
        {
            if (now.Room != _readyRoom) _toldReady = _toldOthers = 0;
            _readyRoom = now.Room;
            _toldReady = Math.Min(_toldReady, now.Ready);
            _toldOthers = Math.Min(_toldOthers, now.Ready);
            if (now.AllReady && now.Ready > _toldReady)
            {
                _toldReady = now.Ready;
                FrontMoment? ready = AutoFrontPolicy.ReadyFor(now.People);
                if (ready != null) told.Add(ready.Value);
            }
            if (now.OnlyMe && now.Ready > _toldOthers)
            {
                _toldOthers = now.Ready;
                told.Add(FrontMoment.OnlyMe);
            }
            if (_last.Stage == FrontStage.Wait && _last.Room == now.Room && now.IsHost && !_last.IsHost) told.Add(FrontMoment.Host);
        }
        // After a match everybody has to get ready again.
        else if (now.Stage != FrontStage.None) _toldReady = _toldOthers = 0;
        if (now.Stage == FrontStage.Choose && now.Swaps > (_last.Stage == FrontStage.Choose ? _last.Swaps : 0)) told.Add(FrontMoment.Swap);
        if (now.TeamReady && !_last.TeamReady) told.Add(FrontMoment.Team);

        if (now.Dialog == 0) _dialogs.Clear();
        else
        {
            if (now.Dialog != _last.Dialog)
            {
                _dialogSince = time;
                _sawDialog = !now.Away;
            }
            // One that was below another is there again when that one closes.
            if (time - _dialogSince >= DialogFor && _dialogs.Add(now.Dialog) && !_sawDialog) told.Add(FrontMoment.Dialog);
        }
        _last = now;
    }

    private void Stages(FrontSight now, double time, List<FrontMoment> told)
    {
        if (now.Stage == FrontStage.None)
        {
            if (_last.Stage != FrontStage.None)
            {
                _goneSince = time;
                _toldGone = false;
                // Whoever leaves the room by themselves and then goes to another window knows.
                _sawGone = !now.Away;
            }
            bool match = _was == FrontStage.Choose || _was == FrontStage.Loading || _was == FrontStage.Running;
            if (_toldGone || time - _goneSince < (match ? GoneInMatch : GoneFor)) return;
            _toldGone = true;
            // After a match that was found by searching there is no room to come back to.
            if (!_sawGone) told.Add(_was == FrontStage.Settled ? FrontMoment.Back : FrontMoment.Out);
            _was = FrontStage.None;
            return;
        }
        if (now.Stage != _was)
        {
            // Straight from nothing into a match is a reconnect after a restart: what the player has to do there is asked anew.
            if (now.Stage == FrontStage.Choose) told.Add(FrontMoment.Choose);
            else if (now.Stage == FrontStage.Running && (_was == FrontStage.Choose || _was == FrontStage.Loading)) told.Add(FrontMoment.Enter);
            else if (now.Stage == FrontStage.Settled) told.Add(FrontMoment.Result);
            else if (now.Stage == FrontStage.Wait && _was != FrontStage.None) told.Add(FrontMoment.Back);
        }
        _was = now.Stage;
    }
}

/// <summary>Lets a request through when the player is elsewhere, wants this moment, and was not called just now.</summary>
internal sealed class FrontGate
{
    internal const double Pause = 1;
    // Anybody can send short messages, as often as they like.
    internal const double CallPause = 20;

    private double _last = double.MinValue, _lastCall = double.MinValue;

    /// <summary>The moment to call the player for, null for none.</summary>
    internal FrontMoment? Pass(List<FrontMoment> told, int moments, bool away, double now)
    {
        FrontMoment? first = null;
        foreach (FrontMoment one in told)
        {
            if (!AutoFrontPolicy.Wants(moments, one)) continue;
            if (one == FrontMoment.Call && now - _lastCall < CallPause) continue;
            // The lower ones say more about what to do.
            if (first == null || one < first) first = one;
        }
        if (first == null || !away || now - _last < Pause) return null;
        _last = now;
        if (first == FrontMoment.Call) _lastCall = now;
        return first;
    }
}
