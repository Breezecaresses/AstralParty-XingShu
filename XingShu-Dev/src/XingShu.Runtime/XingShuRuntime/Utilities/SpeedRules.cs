using System;
using System.Globalization;

namespace XingShuRuntime.Utilities;

/// <summary>Countdowns that are only there to be looked at, by what they are for.</summary>
[Flags]
internal enum SpeedClockKind
{
    None = 0,
    /// <summary>What another player still has to do.</summary>
    Others = 1,
    Results = 2, Room = 4, Story = 8,
    /// <summary>Chat, and windows that go away by themselves.</summary>
    Messages = 16,
    All = 31,
}

/// <summary>What the player has chosen for the speed-up. 0 stands for "the same as usual" in the choices for one occasion.</summary>
internal struct SpeedPlan
{
    internal bool On, OnlyInMatch;
    internal float Speed, Replay, MyTurn, Hold;
}

/// <summary>What is going on in the game right now.</summary>
internal struct SpeedMoment
{
    internal bool InMatch, Replay, WaitingForMe, Held;

    /// <summary>A replay has a speed of its own, which the game applies to characters, dice and effects by itself.</summary>
    internal float ReplaySpeed;

    /// <summary>That share can be taken out of those again, so everything runs at one speed, the interface and videos too.</summary>
    internal bool ReplayGivesWay;
}

/// <summary>Pure rules of the speed-up: how fast the game is to run now, and what must not run as fast.</summary>
internal static class SpeedRules
{
    /// <summary>Unity itself goes no further than Most. Handy is as far as sliders and a held key go, since hardly any computer keeps up with more.</summary>
    internal const float Usual = 2f, Most = 100f, Handy = 10f, StepSize = .5f, StepLeast = .05f, StepMost = 10f;

    internal static float Clean(float speed) => float.IsNaN(speed) || float.IsInfinity(speed) ? 1f : Math.Max(0f, Math.Min(Most, speed));

    internal static bool IsNormal(float speed) => Math.Abs(speed - 1f) < .005f;

    internal static float Choose(in SpeedPlan plan, in SpeedMoment now)
    {
        float speed = Clean(plan.Speed);
        if (now.Held && plan.Hold > 1f) speed = Math.Max(plan.On ? speed : 1f, Clean(plan.Hold));
        else if (!plan.On) return 1f;
        else if (now.Replay) speed = plan.Replay > 0f ? Clean(plan.Replay) : speed;
        else if (plan.OnlyInMatch && !now.InMatch) return 1f;
        else if (now.WaitingForMe && plan.MyTurn > 0f) speed = Math.Min(speed, Clean(plan.MyTurn));

        // The replay has done its share already; the faster of the two counts, not both.
        if (now.Replay && speed > 1f) speed = now.ReplayGivesWay ? Clean(Math.Max(speed, now.ReplaySpeed)) : Math.Max(1f, speed / Math.Max(1f, now.ReplaySpeed));
        return speed;
    }

    /// <summary>What is left to do when something else speeds the game up already. The faster of the two counts, not both.</summary>
    internal static float Beside(float speed, float others) => speed > 1f && others > 1f ? Math.Max(1f, speed / others) : speed;

    /// <summary>The new length of something that began at one speed and goes on at another: what is left takes the same real time.</summary>
    internal static float Stretched(float seconds, float passed, float before, float now)
    {
        return passed >= seconds ? seconds : passed + (seconds - passed) * Math.Max(1f, now) / Math.Max(1f, before);
    }

    /// <summary>
    /// The next stop up or down. Stops are counted from the original speed, so that one is always among them. From 1.75
    /// that is 2 or 1.5, so odd values from the slider get back in line.
    /// </summary>
    internal static float Step(float speed, int direction, float least = StepSize, float size = StepSize, float most = Most)
    {
        // The slider goes lower than the steps do. From there, slower must not become faster.
        if (direction < 0 && Clean(speed) <= least) return Clean(speed);
        double at = (Clean(speed) - 1d) / size;
        double next = direction > 0 ? Math.Floor(at + .01) + 1 : Math.Ceiling(at - .01) - 1;
        return Math.Max(least, Math.Min(most, (float)Math.Round(1d + next * size, 2)));
    }

    /// <summary>What a time to look at something is multiplied by, for it to last as long as before. A slower game leaves more time already.</summary>
    internal static float Stretching(float speed) => float.IsNaN(speed) || float.IsInfinity(speed) ? 1f : Math.Max(1f, Math.Min(Most, speed));

    internal static float CleanStep(float size) => float.IsNaN(size) ? StepSize : (float)Math.Round(Math.Max(StepLeast, Math.Min(StepMost, size)), 2);

    /// <summary>The slowest that steps lead to. Nobody gets to a game that stands still by pressing once too often.</summary>
    internal static float LeastByStep(float size) => size < StepSize ? Math.Max(.1f, size) : StepSize;

    /// <summary>Switching on at the original speed would change nothing, so it takes the usual one instead.</summary>
    internal static float ToSwitchOn(float chosen) => IsNormal(Clean(chosen)) ? Usual : Clean(chosen);

    // ── Videos ──────────────────────────────────────────────────────────────

    /// <summary>The player cannot go faster than this.</summary>
    internal const float VideoMost = 3f;

    // Every frame is decoded, also the ones that are not shown.
    private const double PixelsPerSecond = 500e6, PixelsPerSecondOnPhone = 250e6;

    /// <param name="own">The speed the game gives this video.</param>
    /// <param name="wanted">The speed that skipping animations asks for. It has always been allowed whatever the size.</param>
    internal static float VideoSpeed(float own, float clock, float wanted, double pixelsPerSecond, bool phone)
    {
        if (!(own > 0f)) return own;
        float speed = own;
        if (clock > 1f)
        {
            double budget = phone ? PixelsPerSecondOnPhone : PixelsPerSecond;
            float limit = pixelsPerSecond > 0d ? (float)Math.Min(VideoMost, budget / pixelsPerSecond) : VideoMost;
            speed = Math.Max(own, Math.Min(own * clock, limit));
        }
        return Math.Max(speed, Math.Min(wanted, VideoMost));
    }

    // ── What the engine does for each second of the game ────────────────────

    /// <summary>
    /// How much time of the game one step of its physics covers. Nothing moves by physics in a match, so there it need
    /// not be worked out more often than usual. Elsewhere dice are thrown with it, which have to land the same way.
    /// </summary>
    internal static float PhysicsStep(float usual, float speed, bool inMatch) => inMatch && speed > 1f ? Math.Min(Math.Max(usual, .2f), usual * speed) : usual;

    /// <summary>The longest frame the engine believes in. At high speeds an ordinary one is longer than that.</summary>
    internal static float LongestFrame(float usual, float speed) => speed > Handy ? usual * speed / Handy : usual;

    // ── Cards that hold themselves ──────────────────────────────────────────

    internal const float EventCardSeconds = 1.2f;

    /// <summary>An event card comes in, stays and leaves in one transition. This rate keeps all of it up long enough to read.</summary>
    internal static float HoldingRate(float seconds, float clock)
    {
        if (!(seconds > 0f) || clock <= 1f) return 1f;
        return Math.Min(1f, seconds / (Math.Min(seconds, EventCardSeconds) * clock));
    }

    internal static string Name(float speed)
    {
        if (IsNormal(speed)) return "原速";
        return speed.ToString("0.##", CultureInfo.InvariantCulture) + " 倍";
    }

    // ── Engine choice & fallback ────────────────────────────────────────────

    /// <summary>0 = game (Unity Time.timeScale), 1 = system component (version.dll). PC defaults to system; mobile stays on game.</summary>
    internal static int DefaultEngineMode(bool supportsNative) => supportsNative ? 1 : 0;

    /// <summary>Resolves requested engine mode: honors explicit saved choice on PC, defaults to system when unset/invalid, always game on non-PC.</summary>
    internal static int ResolveRequestedEngine(bool supportsNative, int? savedMode)
    {
        if (!supportsNative) return 0;
        if (savedMode == 0) return 0;
        if (savedMode == 1) return 1;
        return 1;
    }

    /// <summary>True only when PC selected system component and version.dll is loaded and healthy.</summary>
    internal static bool UsesNativeClock(bool supportsNative, int requestedEngine, bool nativeAvailable, int nativeRuntimeError) =>
        supportsNative && requestedEngine == 1 && nativeAvailable && nativeRuntimeError == 0;

    /// <summary>True when PC wants system component but version.dll is absent or errored, so runtime transparently falls back to managed Time.timeScale.</summary>
    internal static bool FallsBackToManaged(bool supportsNative, int requestedEngine, bool nativeAvailable, int nativeRuntimeError) =>
        supportsNative && requestedEngine == 1 && (!nativeAvailable || nativeRuntimeError != 0);
}

/// <summary>
/// How fast the clock of the computer runs for this game. Some tools make a game faster by lying to it about the time,
/// among them the system component of XingShu. The game then believes that nothing has changed.
/// </summary>
internal sealed class SpeedSystemClock
{
    private const double Window = .5, Asleep = 5d;
    private double _real = -1d, _game;
    private float _last = 1f;

    internal float Rate { get; private set; } = 1f;

    /// <param name="real">Seconds from a clock that such tools leave alone.</param>
    /// <param name="game">Seconds the way the game sees them.</param>
    internal void Look(double real, double game)
    {
        double span = real - _real;
        if (_real >= 0d && span >= 0d && span < Window) return;
        double passed = game - _game;
        bool first = _real < 0d;
        _real = real;
        _game = game;
        if (first || span < 0d || span > Asleep) return;

        float rate = (float)(passed / span);
        // Setting the clock of the computer looks like this once, but not twice.
        bool again = Math.Abs(rate - _last) <= .1f * Math.Max(rate, _last);
        _last = rate;
        if (again) Rate = rate <= 0f || Math.Abs(rate - 1f) < .1f ? 1f : rate;
    }
}

/// <summary>A key that repeats while it is held, first after a pause.</summary>
internal sealed class SpeedKeyRepeat
{
    private const double First = .4, Then = .12;
    private double _next;
    private bool _held;

    /// <summary>The last time was not a press of its own.</summary>
    internal bool Repeats { get; private set; }

    internal bool Tick(bool pressed, bool held, double now)
    {
        if (pressed)
        {
            _held = true;
            Repeats = false;
            _next = now + First;
            return true;
        }
        if (!held) _held = false;
        if (!_held || now < _next) return false;
        _next = now + Then;
        Repeats = true;
        return true;
    }
}

/// <summary>How fast the game really runs, over about a second. A slow computer does not keep up with ten times.</summary>
internal sealed class SpeedMeter
{
    private double _game, _real;
    private float _asked;

    /// <summary>0 while there is nothing to say yet.</summary>
    internal float Measured { get; private set; }

    internal void Add(float asked, double game, double real)
    {
        if (Math.Abs(asked - _asked) > .005f)
        {
            _asked = asked;
            _game = _real = 0d;
            Measured = 0f;
            return;
        }
        // A long frame is loading, not a slow computer.
        if (real <= 0d || real > .5d) return;
        _game += game;
        _real += real;
        if (_real < 1d) return;
        Measured = (float)(_game / _real);
        _game = _real = 0d;
    }

    internal bool Behind => _asked > 1f && Measured > 0f && Measured < _asked * .9f;
}
