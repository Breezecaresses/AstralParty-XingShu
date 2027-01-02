using System;
using XingShuRuntime.Utilities;

internal static class SpeedRulesTests
{
    private static int _checks;

    private static void Check(bool ok, string what)
    {
        _checks++;
        if (!ok) throw new Exception("FAIL: " + what);
    }

    private static void Close(float actual, float expected, string what) => Check(Math.Abs(actual - expected) < .001f, what + " (got " + actual + ", expected " + expected + ")");

    public static int Main()
    {
        TestChoice();
        TestStretch();
        TestSteps();
        TestEngine();
        TestHeldKey();
        TestVideos();
        TestHolding();
        TestSystemClock();
        TestKeyRepeat();
        TestMeter();
        TestDefaultEngineAndFallback();
        Console.WriteLine("SpeedRulesTests: PASS (" + _checks + " checks)");
        return 0;
    }

    private static void TestChoice()
    {
        var plan = new SpeedPlan { On = true, Speed = 3f, Hold = 5f };
        var match = new SpeedMoment { InMatch = true, ReplaySpeed = 1f };
        Close(SpeedRules.Choose(in plan, in match), 3f, "the speed that was chosen");
        Close(SpeedRules.Choose(in plan, default), 3f, "also in the lobby");

        SpeedPlan off = plan;
        off.On = false;
        Close(SpeedRules.Choose(in off, in match), 1f, "switched off");
        SpeedMoment held = match;
        held.Held = true;
        Close(SpeedRules.Choose(in off, in held), 5f, "holding the key works while it is off");
        Close(SpeedRules.Choose(in plan, in held), 5f, "and on top of the usual speed");
        plan.Speed = 8f;
        Close(SpeedRules.Choose(in plan, in held), 8f, "holding never makes it slower");
        plan.Speed = 3f;

        SpeedPlan only = plan;
        only.OnlyInMatch = true;
        Close(SpeedRules.Choose(in only, default), 1f, "only in a match");
        Close(SpeedRules.Choose(in only, in match), 3f, "and there it is");

        SpeedMoment mine = match;
        mine.WaitingForMe = true;
        Close(SpeedRules.Choose(in plan, in mine), 3f, "nothing chosen for the own turn");
        SpeedPlan turn = plan;
        turn.MyTurn = 1f;
        Close(SpeedRules.Choose(in turn, in mine), 1f, "original speed while something has to be chosen");
        Close(SpeedRules.Choose(in turn, in match), 3f, "and fast again while walking");
        turn.MyTurn = 2f;
        turn.Speed = 1.5f;
        Close(SpeedRules.Choose(in turn, in mine), 1.5f, "the own turn is never faster than the rest");

        SpeedMoment replay = match;
        replay.Replay = true;
        Close(SpeedRules.Choose(in plan, in replay), 3f, "a replay at its original speed");
        replay.ReplaySpeed = 2f;
        Close(SpeedRules.Choose(in plan, in replay) * 2f, 3f, "a replay that runs faster itself: not both");
        replay.ReplaySpeed = 4f;
        Close(SpeedRules.Choose(in plan, in replay), 1f, "a replay that is faster than this already");
        // Everything at one speed, once the game's own share can be taken out of its characters.
        SpeedMoment whole = replay;
        whole.ReplayGivesWay = true;
        Close(SpeedRules.Choose(in plan, in whole), 4f, "a replay turned up is never slower for it");
        whole.ReplaySpeed = 2f;
        Close(SpeedRules.Choose(in plan, in whole), 3f, "the faster one of the two, for the interface and videos as well");
        SpeedPlan none = plan;
        none.On = false;
        Close(SpeedRules.Choose(in none, in whole), 1f, "switched off, the replay is left to the game");
        SpeedPlan watching = plan;
        watching.Replay = 5f;
        replay.ReplaySpeed = 1f;
        Close(SpeedRules.Choose(in watching, in replay), 5f, "a speed of its own for replays");
        Close(SpeedRules.Choose(in watching, in match), 3f, "which is not used in a match");

        plan.Speed = float.NaN;
        Close(SpeedRules.Choose(in plan, in match), 1f, "nonsense is the original speed");
        Close(SpeedRules.Beside(4f, 2f) * 2f, 4f, "two tools: the faster one counts");
        Close(SpeedRules.Beside(2f, 4f), 1f, "two tools: the other one is faster");
        Close(SpeedRules.Beside(.5f, 4f), .5f, "slowing down is left alone");
    }

    private static void TestStretch()
    {
        // A banner to be seen for 1.2 s, begun at five times the speed.
        Close(SpeedRules.Stretched(6f, 0f, 5f, 1f), 1.2f, "slowed down at once");
        Close(SpeedRules.Stretched(6f, 3f, 5f, 1f), 3.6f, "half of it seen: the other .6 s are left");
        Close(SpeedRules.Stretched(1.2f, .6f, 1f, 5f), 3.6f, "sped up half way: still .6 s");
        Close(SpeedRules.Stretched(6f, 6f, 5f, 1f), 6f, "over already");
        Close(SpeedRules.Stretched(2f, 1f, .5f, .25f), 2f, "slow motion is meant to be seen");
        foreach (float before in new[] { 1f, 2f, 5f, 10f })
            foreach (float after in new[] { 1f, 1.5f, 3f, 10f })
                foreach (float part in new[] { 0f, .3f, .9f })
                {
                    float whole = 1.2f * before, passed = whole * part;
                    float real = passed / before + (SpeedRules.Stretched(whole, passed, before, after) - passed) / after;
                    Close(real, 1.2f, "x" + before + " to x" + after + " after " + part + ": the same real time");
                }
    }

    private static void TestSteps()
    {
        Close(SpeedRules.Step(1f, 1, 1f), 1.5f, "up from the original speed");
        Close(SpeedRules.Step(1.75f, 1), 2f, "back in line upwards");
        Close(SpeedRules.Step(1.75f, -1), 1.5f, "back in line downwards");
        Close(SpeedRules.Step(1.5f, -1, 1f), 1f, "down to the original speed");
        Close(SpeedRules.Step(10f, 1), 10.5f, "on past what the slider has");
        Close(SpeedRules.Step(10f, 1, most: SpeedRules.Handy), 10f, "but not with an older component, nor while the key is held");
        Close(SpeedRules.Step(100f, 1), 100f, "no faster than that");
        Close(SpeedRules.Step(50f, 1, most: SpeedRules.Handy), 10f, "back to what is possible");
        foreach (float low in new[] { .1f, .3f, .5f }) Close(SpeedRules.Step(low, -1), low, "slower never makes it faster, " + low);
        Close(SpeedRules.Step(.3f, 1), .5f, "up again from there");
        foreach (float speed in new[] { 1f, 3f, 20f, 100f }) Close(SpeedRules.Stretching(speed), speed, "as long to look at as before, " + speed);
        Close(SpeedRules.Stretching(.5f), 1f, "never shorter than the game has it");
        Close(SpeedRules.Stretching(float.NaN), 1f, "nothing to go by");
        foreach (float size in new[] { .05f, .1f, .25f, .3f, 1f, 2.5f, 10f })
        {
            float up = SpeedRules.Step(1f, 1, 1f, size);
            Close(up, 1f + size, "one step of " + size);
            Close(SpeedRules.Step(up, -1, 1f, size), 1f, "and back, " + size);
            float down = 1f;
            for (int i = 0; i < 50; i++) down = SpeedRules.Step(down, -1, SpeedRules.LeastByStep(size), size);
            Check(down >= .1f && down <= .5f, "never to a stop with steps of " + size);
        }
        Close(SpeedRules.CleanStep(float.NaN), .5f, "nonsense is the usual step");
        Close(SpeedRules.CleanStep(0f), .05f, "a step changes something");
        Close(SpeedRules.CleanStep(99f), 10f, "a step has an end");
        Close(SpeedRules.Step(.5f, -1), .5f, "no slower than that");
        Close(SpeedRules.ToSwitchOn(1f), 2f, "switching on always changes something");
        Close(SpeedRules.ToSwitchOn(.5f), .5f, "a slow speed is a choice too");
        Check(SpeedRules.Name(1f) == "原速" && SpeedRules.Name(2f) == "2 倍" && SpeedRules.Name(1.25f) == "1.25 倍", "names");
    }

    private static void TestEngine()
    {
        Close(SpeedRules.PhysicsStep(.02f, 1f, true), .02f, "as usual at the original speed");
        Close(SpeedRules.PhysicsStep(.02f, 5f, true), .1f, "as often as usual in a match");
        Close(SpeedRules.PhysicsStep(.02f, 100f, true), .2f, "but not without an end");
        Close(SpeedRules.PhysicsStep(.02f, 5f, false), .02f, "dice in the hall land as they always do");
        Close(SpeedRules.PhysicsStep(.02f, .5f, true), .02f, "slower changes nothing");
        Close(SpeedRules.LongestFrame(.333f, 10f), .333f, "up to ten times as usual");
        Close(SpeedRules.LongestFrame(.333f, 100f), 3.33f, "longer beyond");
    }

    private static void TestHeldKey()
    {
        var key = new SpeedKeyRepeat();
        Check(key.Tick(true, true, 0d) && !key.Repeats, "the press itself");
        Check(!key.Tick(false, true, .3d), "not yet");
        Check(key.Tick(false, true, .41d) && key.Repeats, "held");
        Check(!key.Tick(false, false, .6d) && key.Tick(true, true, .7d) && !key.Repeats, "pressed again");
    }

    private static void TestVideos()
    {
        const double small = 1280d * 720 * 30, large = 3840d * 2160 * 60;
        Close(SpeedRules.VideoSpeed(1f, 2f, 1f, small, false), 2f, "a small video keeps up");
        Close(SpeedRules.VideoSpeed(1f, 10f, 1f, small, false), SpeedRules.VideoMost, "the player has a limit");
        Close(SpeedRules.VideoSpeed(1f, 5f, 1f, large, false), 1.0047f, "a large one hardly gets faster");
        Close(SpeedRules.VideoSpeed(1f, 5f, 1f, large, true), 1f, "and never slower than it was");
        Close(SpeedRules.VideoSpeed(1f, 5f, 3f, large, true), 3f, "skipping is allowed whatever the size");
        Close(SpeedRules.VideoSpeed(1f, 1f, 1f, small, false), 1f, "nothing to do");
        Close(SpeedRules.VideoSpeed(0f, 3f, 3f, small, false), 0f, "a paused one stays so");
    }

    private static void TestHolding()
    {
        Close(SpeedRules.HoldingRate(2f, 1f), 1f, "original speed");
        foreach (float clock in new[] { 1.5f, 2f, 5f, 10f })
        {
            foreach (float seconds in new[] { .6f, 1.2f, 2f, 3f })
            {
                float seen = seconds / (SpeedRules.HoldingRate(seconds, clock) * clock);
                Check(seen >= Math.Min(seconds, SpeedRules.EventCardSeconds) - .001f || seen >= seconds / clock - .001f && SpeedRules.HoldingRate(seconds, clock) == 1f,
                    seconds + "s at x" + clock + " is up for " + seen);
            }
        }
    }

    private static void TestSystemClock()
    {
        var clock = new SpeedSystemClock();
        double real = 100d, game = 7d;
        void Run(double seconds, double rate)
        {
            for (double t = 0d; t < seconds; t += 1d / 60d)
            {
                real += 1d / 60d;
                game += rate / 60d;
                clock.Look(real, game);
            }
        }
        Run(3d, 1d);
        Close(clock.Rate, 1f, "no other tool");
        Run(3d, 4d);
        Check(Math.Abs(clock.Rate - 4f) < .05f, "found after a moment");
        Run(3d, 1d);
        Close(clock.Rate, 1f, "and gone again");
        game += 3600d;
        Run(.6d, 1d);
        Close(clock.Rate, 1f, "the clock of the computer was set: once is not twice");
        Run(2d, 1d);
        Close(clock.Rate, 1f, "still nothing");
        real += 60d;
        game += 60d;
        Run(2d, 1d);
        Close(clock.Rate, 1f, "after a sleep");
        Run(3d, 1.05d);
        Close(clock.Rate, 1f, "clocks are never quite the same");
    }

    private static void TestKeyRepeat()
    {
        var key = new SpeedKeyRepeat();
        Check(!key.Tick(false, true, 0d), "held from before does not count");
        Check(key.Tick(true, true, 1d), "pressed");
        int more = 0;
        for (double at = 1.01d; at < 2d; at += .01d) if (key.Tick(false, true, at)) more++;
        Check(more >= 4 && more <= 6, "repeats while held (" + more + ")");
        Check(!key.Tick(false, false, 2.5d) && !key.Tick(false, true, 3d), "let go");
    }

    private static void TestMeter()
    {
        var meter = new SpeedMeter();
        void Run(float asked, double rate)
        {
            for (int i = 0; i < 150; i++) meter.Add(asked, rate / 60d, 1d / 60d);
        }
        Run(5f, 5d);
        Check(!meter.Behind, "keeps up");
        Run(10f, 6d);
        Check(meter.Behind && Math.Abs(meter.Measured - 6f) < .01f, "does not keep up");
        Run(1f, 1d);
        Check(!meter.Behind, "nothing asked for");
        meter.Add(5f, 0d, 1d / 60d);
        Check(meter.Measured == 0f && !meter.Behind, "says nothing right after a change");
    }

    private static void TestDefaultEngineAndFallback()
    {
        // PC defaults to system component (1); Android / non-PC stays on managed (0).
        Check(SpeedRules.DefaultEngineMode(true) == 1, "PC default is system component");
        Check(SpeedRules.DefaultEngineMode(false) == 0, "non-PC default is managed");

        // Requested engine respects explicit saved choices on PC, defaults to system when unset/invalid, always managed on non-PC.
        Check(SpeedRules.ResolveRequestedEngine(true, null) == 1, "PC unset -> system");
        Check(SpeedRules.ResolveRequestedEngine(true, 0) == 0, "PC explicit managed preserved");
        Check(SpeedRules.ResolveRequestedEngine(true, 1) == 1, "PC explicit system preserved");
        Check(SpeedRules.ResolveRequestedEngine(true, 99) == 1, "PC invalid value -> default system");
        Check(SpeedRules.ResolveRequestedEngine(false, null) == 0, "Android unset -> managed");
        Check(SpeedRules.ResolveRequestedEngine(false, 1) == 0, "Android never picks system even if saved");

        // Healthy system component uses native clock; missing or errored component transparently falls back to managed.
        Check(SpeedRules.UsesNativeClock(true, 1, true, 0), "PC system + available + no error -> native");
        Check(!SpeedRules.FallsBackToManaged(true, 1, true, 0), "healthy native does not fall back");

        Check(!SpeedRules.UsesNativeClock(true, 1, false, 0), "PC system without version.dll -> not native");
        Check(SpeedRules.FallsBackToManaged(true, 1, false, 0), "PC system without version.dll -> falls back to managed");

        Check(!SpeedRules.UsesNativeClock(true, 1, true, 5), "PC system with runtime error -> not native");
        Check(SpeedRules.FallsBackToManaged(true, 1, true, 5), "PC system with runtime error -> falls back to managed");

        Check(!SpeedRules.UsesNativeClock(true, 0, true, 0), "PC explicit managed -> not native");
        Check(!SpeedRules.FallsBackToManaged(true, 0, true, 0), "PC explicit managed is not a fallback");

        Check(!SpeedRules.UsesNativeClock(false, 0, false, 0), "Android -> never native");
        Check(!SpeedRules.FallsBackToManaged(false, 1, false, 0), "Android -> never native fallback");
    }
}
