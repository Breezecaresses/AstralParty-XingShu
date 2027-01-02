using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

internal static class AutoFrontTests
{
    private static int _checks, _failed;

    private static void Check(bool good, string label)
    {
        _checks++;
        if (good) return;
        _failed++;
        Console.WriteLine("FAIL: " + label);
    }

    private static string Names(List<FrontMoment> told)
    {
        string names = string.Join(" ", told);
        told.Clear();
        return names;
    }

    private static void Is(string got, string wanted, string label) => Check(got == wanted, label + ": got '" + got + "', wanted '" + wanted + "'");

    private static readonly List<FrontMoment> Told = new List<FrontMoment>();

    private static string See(FrontWatch watch, FrontSight sight, double time)
    {
        watch.Look(sight, time, Told);
        return Names(Told);
    }

    // ready: how many of them are. The one who is missing is the player when onlyMe is set.
    private static FrontSight Room(int people, int ready, bool onlyMe = false, bool host = false, long id = 7) => new FrontSight
    {
        Room = id, Stage = FrontStage.Wait, Away = true, People = people, Ready = ready, AllReady = people > 1 && ready == people, OnlyMe = onlyMe, IsHost = host,
    };

    private static FrontSight At(FrontStage stage) => new FrontSight { Room = stage == FrontStage.None ? 0 : 7, Stage = stage, Away = true, People = 4 };

    private static void Kinds()
    {
        foreach (int id in new[] { 5037, 5043, 5049, 5053, 5059, 5071, 5259, 5417, 0, -1 }) Check(AutoFrontPolicy.KindOf(id) == null, "the game answers " + id);
        foreach (int id in new[] { 5021, 5027, 5055, 5067, 5073, 5075 }) Check(AutoFrontPolicy.KindOf(id) == FrontMoment.Turn, "a move " + id);
        foreach (int id in new[] { 5035, 5039, 5047 }) Check(AutoFrontPolicy.KindOf(id) == FrontMoment.Fight, "a fight " + id);
        Check(AutoFrontPolicy.KindOf(5313) == FrontMoment.Pick && AutoFrontPolicy.KindOf(5999) == FrontMoment.Pick, "everything else is a choice");
    }

    private static void Settings()
    {
        int all = AutoFrontPolicy.DefaultMoments;
        foreach (FrontMoment one in Enum.GetValues(typeof(FrontMoment)))
        {
            Check(AutoFrontPolicy.Wants(all, one) == (one != FrontMoment.Enter && one != FrontMoment.Result), "by default " + one);
            Check(AutoFrontPolicy.Says(one).Length > 0, "words for " + one);
            int off = AutoFrontPolicy.With(all, one, false);
            Check(!AutoFrontPolicy.Wants(off, one) && AutoFrontPolicy.With(off, one, true) == (all | 1 << (int)one), "switches alone " + one);
        }
        Check(AutoFrontPolicy.ReadyFor(1) == null && AutoFrontPolicy.ReadyFor(2) == FrontMoment.Ready2
            && AutoFrontPolicy.ReadyFor(3) == FrontMoment.Ready3 && AutoFrontPolicy.ReadyFor(4) == FrontMoment.Ready4, "how many are ready");
    }

    private static void Asks()
    {
        var asks = new FrontAsks();
        bool counting = false, answered = false;
        string Look(double now)
        {
            asks.Look(_ => counting, _ => answered, now, Told);
            return Names(Told);
        }
        asks.Add(1, 5021, true, 0);
        Is(Look(9), "", "no clock yet");
        counting = true;
        Is(Look(10), "", "the clock has just begun");
        Is(Look(10.31), "Turn", "the clock runs");
        Is(Look(11), "", "told once");
        asks.Add(2, 5039, true, 20);
        Look(20);
        answered = true;
        Is(Look(20.5), "", "answered in time");
        Check(asks.Count == 0, "and forgotten");
        answered = counting = false;
        asks.Add(3, 5061, false, 30);
        Is(Look(31), "", "without a clock it waits");
        Is(Look(31.3), "Pick", "and then tells");
        asks.Add(4, AutoFrontPolicy.Story, true, 40);
        Is(Look(41.3), "Pick", "a story has no clock");
        asks.Add(5, 5037, true, 50);
        Check(asks.Count == 0, "what the game answers is not kept");
        asks.Add(6, 5021, true, 50);
        asks.Add(6, 5021, true, 51);
        Check(asks.Count == 1, "asked again after a reconnect");
        for (int i = 10; i < 100; i++) asks.Add(i, 5021, true, 60);
        Check(asks.Count == 32, "never more than it can hold");
        asks.Clear();
        Check(asks.Count == 0, "cleared");
    }

    private static void Waits()
    {
        var waits = new FrontWaiting();
        bool counting = false, answered = false;
        FrontMoment? not = null;
        bool Look(double now) => waits.Look(_ => counting, _ => answered, now, (kind, waited) => kind != not || waited >= 2);
        Check(!Look(0), "nothing is asked");
        waits.Add(1, 5021, true, 0);
        Check(!Look(9), "no clock yet");
        counting = true;
        Check(!Look(10) && !Look(10.2), "the clock has just begun");
        Check(Look(10.31) && Look(11) && Look(20), "for as long as the clock runs");
        not = FrontMoment.Turn;
        Check(Look(21), "the window should have come back by itself long ago");
        not = null;
        counting = false;
        Check(!Look(22), "the clock is gone");
        counting = true;
        Check(!Look(23) && Look(23.4), "and runs again");
        answered = true;
        Check(!Look(24) && waits.Count == 0, "answered");
        answered = false;
        not = FrontMoment.Turn;
        waits.Add(5, 5021, true, 25);
        Check(!Look(25) && !Look(25.4) && !Look(27.2) && Look(27.4), "it is given time to come back by itself");
        answered = true;
        Look(28);
        not = null;
        answered = counting = false;
        waits.Add(2, 5061, false, 30);
        Check(!Look(31) && Look(31.3) && Look(90), "without a clock until it is answered");
        waits.Add(3, 5037, false, 91);
        Check(Look(91), "what the game answers changes nothing");
        waits.Add(4, 5061, false, 92);
        Check(waits.Count == 1 && !Look(92) && Look(93.3), "the next question ends the one before");
        waits.Clear();
        Check(!Look(94), "the match is left");
    }

    private static void Rooms()
    {
        var watch = new FrontWatch();
        Is(See(watch, Room(4, 4), 0), "", "what was there before");
        Is(See(watch, Room(3, 3), 1), "", "one of the ready leaves");
        Is(See(watch, Room(4, 3), 2), "", "one comes");
        Is(See(watch, Room(4, 4), 3), "Ready4", "four ready");
        Is(See(watch, Room(4, 4), 4), "", "still ready");
        See(watch, Room(2, 1), 5);
        Is(See(watch, Room(2, 2), 6), "Ready2", "two ready");
        Is(See(watch, Room(3, 2), 7), "", "somebody looks in");
        Is(See(watch, Room(2, 2), 8), "", "and leaves again");
        See(watch, At(FrontStage.None), 9);
        Is(See(watch, Room(2, 2), 10), "", "a short break is no news");
        Is(See(watch, Room(3, 3), 11), "Ready3", "a third comes ready");
        See(watch, Room(3, 2), 12);
        Is(See(watch, Room(3, 3), 13), "Ready3", "one took it back and is ready again");
        See(watch, Room(3, 2), 14);
        See(watch, Room(4, 2), 15);
        Is(See(watch, Room(2, 2), 16), "", "the ones who were not ready leave");
        See(watch, Room(1, 1), 17);
        Is(See(watch, Room(3, 2, onlyMe: true), 18), "OnlyMe", "they wait for me");
        Is(See(watch, Room(3, 2, onlyMe: true), 19), "", "told once");
        See(watch, Room(4, 2), 20);
        Is(See(watch, Room(3, 2, onlyMe: true), 21), "", "somebody looked in");
        Is(See(watch, Room(3, 1, host: true), 22), "Host", "host now");
        Is(See(watch, Room(3, 1, host: true, id: 8), 23), "", "my own new room");
        See(watch, Room(2, 1), 24);
        Is(See(watch, Room(2, 2, id: 9), 25), "Ready2", "another room");
        See(watch, At(FrontStage.Choose), 26);
        See(watch, At(FrontStage.Settled), 27);
        Is(See(watch, Room(2, 2, id: 9), 28), "Back Ready2", "ready for the next match");
        Is(See(watch, new FrontSight { TeamReady = true }, 29), "Team", "the team is ready");
    }

    private static void Stages()
    {
        var watch = new FrontWatch();
        See(watch, At(FrontStage.None), 0);
        Is(See(watch, At(FrontStage.Choose), 1), "Choose", "found a match");
        FrontSight swap = At(FrontStage.Choose);
        swap.Swaps = 1;
        Is(See(watch, swap, 2), "Swap", "wants my place");
        Is(See(watch, swap, 3), "", "told once");
        Is(See(watch, At(FrontStage.Loading), 4), "", "loading");
        Is(See(watch, At(FrontStage.Running), 5), "Enter", "on the board");
        See(watch, At(FrontStage.None), 6);
        Is(See(watch, At(FrontStage.Running), 7), "", "a short break is no news");
        Is(See(watch, At(FrontStage.Settled), 8), "Result", "the end");
        See(watch, At(FrontStage.None), 9);
        Is(See(watch, At(FrontStage.None), 12.1), "Back", "back without a room");
        Is(See(watch, At(FrontStage.None), 20), "", "told once");
        See(watch, Room(2, 1), 21);
        See(watch, At(FrontStage.None), 22);
        Is(See(watch, At(FrontStage.None), 24.9), "", "maybe a break");
        Is(See(watch, At(FrontStage.None), 25), "Out", "the room is gone");
        Is(See(watch, At(FrontStage.Running), 26), "", "a reconnect after a restart");
        See(watch, At(FrontStage.Settled), 27);
        Is(See(watch, Room(2, 1), 28), "Back", "back in the room");
        Is(See(watch, new FrontSight { Aside = true, Stage = FrontStage.Running }, 29), "", "somebody else's match");
        Is(See(watch, At(FrontStage.None), 40), "", "and nothing after it");
        See(watch, At(FrontStage.Running), 41);
        See(watch, At(FrontStage.None), 42);
        Is(See(watch, At(FrontStage.None), 56), "", "a slow connection");
        Is(See(watch, At(FrontStage.None), 57), "Out", "the match is gone");
        See(watch, Room(2, 1), 58);
        See(watch, default, 59);
        Is(See(watch, At(FrontStage.None), 63), "", "left by themselves, then went to another window");
    }

    private static void Dialogs()
    {
        FrontSight Shows(int window, bool away = true) => new FrontSight { Dialog = window, Away = away };
        var watch = new FrontWatch();
        See(watch, default, 0);
        See(watch, Shows(1), 1);
        Is(See(watch, Shows(1), 1.6), "", "may close by itself");
        Is(See(watch, Shows(1), 1.8), "Dialog", "stays");
        Is(See(watch, Shows(1), 5), "", "told once");
        See(watch, Shows(2), 6);
        Is(See(watch, Shows(2), 7), "Dialog", "another on top of it");
        See(watch, Shows(1), 8);
        Is(See(watch, Shows(1), 9), "", "the first one again");
        See(watch, default, 10);
        See(watch, Shows(1), 11);
        Is(See(watch, Shows(1), 12), "Dialog", "the next one");
        See(watch, Shows(3, false), 13);
        Is(See(watch, Shows(3), 14), "", "the player saw it open");
        watch.Reset();
        See(watch, Shows(4), 20);
        Is(See(watch, Shows(4), 22), "", "open before anybody looked");
    }

    private static void Gate()
    {
        int all = AutoFrontPolicy.DefaultMoments;
        List<FrontMoment> Of(params FrontMoment[] told) => new List<FrontMoment>(told);
        var gate = new FrontGate();
        Check(gate.Pass(Of(FrontMoment.Turn), all, false, 0) == null, "the player is here");
        Check(gate.Pass(Of(FrontMoment.Dialog, FrontMoment.Turn), all, true, 0) == FrontMoment.Turn, "says the most useful one");
        Check(gate.Pass(Of(FrontMoment.Turn), all, true, .5) == null, "just called");
        Check(gate.Pass(Of(FrontMoment.Turn), all, true, 1) == FrontMoment.Turn, "a second later");
        Check(gate.Pass(Of(FrontMoment.Ready2), AutoFrontPolicy.With(all, FrontMoment.Ready2, false), true, 5) == null, "switched off");
        Check(gate.Pass(Of(FrontMoment.Call), all, true, 10) == FrontMoment.Call, "a message");
        Check(gate.Pass(Of(FrontMoment.Call), all, true, 29) == null, "too many messages");
        Check(gate.Pass(Of(FrontMoment.Call, FrontMoment.Invite), all, true, 29) == FrontMoment.Invite, "do not hide the others");
        Check(gate.Pass(Of(FrontMoment.Call), all, true, 31) == FrontMoment.Call, "later again");
    }

    private static int Main()
    {
        Kinds();
        Settings();
        Asks();
        Waits();
        Rooms();
        Stages();
        Dialogs();
        Gate();
        Console.WriteLine(_failed == 0 ? _checks + " checks passed" : _failed + " of " + _checks + " checks failed");
        return _failed == 0 ? 0 : 1;
    }
}
