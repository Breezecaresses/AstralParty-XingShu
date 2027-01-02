using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>The choices of the speed-up besides its switch and its speed. Read once, since they are asked for in every frame.</summary>
internal static class SpeedSettings
{
    private static bool _loaded, _onlyInMatch, _pad, _notice, _stayAlways, _keepReadable;
    private static float _replay, _myTurn, _hold, _step;
    private static SpeedClockKind _clocks;

    internal static bool OnlyInMatch { get { Load(); return _onlyInMatch; } set { Load(); _onlyInMatch = value; Save(XingShuConfigKeys.SpeedOnlyInMatch, value); } }

    /// <summary>The buttons to go faster and slower stay on the screen.</summary>
    internal static bool Pad { get { Load(); return _pad; } set { Load(); _pad = value; Save(XingShuConfigKeys.SpeedPad, value); } }

    internal static bool Notice { get { Load(); return _notice; } set { Load(); _notice = value; Save(XingShuConfigKeys.SpeedNotice, value); } }

    /// <summary>Keep played cards, results and event cards visible in real time when sped up.</summary>
    internal static bool KeepReadable { get { Load(); return _keepReadable; } set { Load(); _keepReadable = value; Save(XingShuConfigKeys.SpeedKeepReadable, value); } }

    /// <summary>Countdowns that take as long as they say, however fast the game runs.</summary>
    internal static SpeedClockKind RealClocks { get { Load(); return _clocks; } }

    internal static bool IsReal(SpeedClockKind kind) => (RealClocks & kind) != 0;

    internal static void SetReal(SpeedClockKind kind, bool real)
    {
        Load();
        _clocks = real ? _clocks | kind : _clocks & ~kind;
        XingShuConfigService.SetInt(XingShuConfigKeys.SpeedRealClockKinds, (int)_clocks);
        XingShuConfigService.Save();
    }

    /// <summary>How much one press on faster or slower changes. The launcher sets this too.</summary>
    internal static float StepSize
    {
        get { Load(); return _step; }
        set
        {
            Load();
            _step = SpeedRules.CleanStep(value);
            XingShuConfigService.SetFloat(XingShuConfigKeys.SpeedStepSize, _step, SpeedRules.StepLeast, SpeedRules.StepMost);
            XingShuConfigService.Save();
            SpeedControls.Changed();
        }
    }

    /// <summary>Marks and emotes also stay longer at the original speed.</summary>
    internal static bool StayAlways { get { Load(); return _stayAlways; } set { Load(); _stayAlways = value; Save(XingShuConfigKeys.PingExtendAlways, value); } }

    internal static float Replay { get { Load(); return _replay; } set { Load(); _replay = value; Save(XingShuConfigKeys.SpeedReplay, value); } }

    internal static float MyTurn
    {
        get { Load(); return _myTurn; }
        set { Load(); _myTurn = value; Save(XingShuConfigKeys.SpeedMyTurn, value); }
    }

    internal static float Hold { get { Load(); return _hold; } set { Load(); _hold = value; Save(XingShuConfigKeys.SpeedHold, value); } }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        _onlyInMatch = XingShuConfigService.GetBool(XingShuConfigKeys.SpeedOnlyInMatch, XingShuConfigKeys.SpeedOnlyInMatchDefault);
        _pad = XingShuConfigService.GetBool(XingShuConfigKeys.SpeedPad, XingShuConfigKeys.SpeedPadDefault);
        _notice = XingShuConfigService.GetBool(XingShuConfigKeys.SpeedNotice, XingShuConfigKeys.SpeedNoticeDefault);
        _keepReadable = XingShuConfigService.GetBool(XingShuConfigKeys.SpeedKeepReadable, XingShuConfigKeys.SpeedKeepReadableDefault);
        // Before there was a choice for each kind, there was a switch for all of them.
        bool real = XingShuConfigService.GetBool(XingShuConfigKeys.SpeedRealClocks, XingShuConfigKeys.SpeedRealClocksDefault);
        _clocks = (SpeedClockKind)XingShuConfigService.GetInt(XingShuConfigKeys.SpeedRealClockKinds, (int)(real ? SpeedClockKind.All : SpeedClockKind.None)) & SpeedClockKind.All;
        _step = SpeedRules.CleanStep(XingShuConfigService.GetFloat(XingShuConfigKeys.SpeedStepSize, SpeedRules.StepSize, SpeedRules.StepLeast, SpeedRules.StepMost));
        _stayAlways = XingShuConfigService.GetBool(XingShuConfigKeys.PingExtendAlways, XingShuConfigKeys.PingExtendAlwaysDefault);
        _replay = SpeedRules.Clean(XingShuConfigService.GetFloat(XingShuConfigKeys.SpeedReplay, 0f, 0f, SpeedRules.Most));
        _hold = SpeedRules.Clean(XingShuConfigService.GetFloat(XingShuConfigKeys.SpeedHold, XingShuConfigKeys.SpeedHoldDefault, 1f, SpeedRules.Most));
        // Before there was this choice, there was a switch for the system component alone.
        bool pause = XingShuConfigService.GetBool(XingShuConfigKeys.NativeSmartPauseEnabled, XingShuConfigKeys.NativeSmartPauseEnabledDefault);
        _myTurn = SpeedRules.Clean(XingShuConfigService.GetFloat(XingShuConfigKeys.SpeedMyTurn, pause ? 1f : 0f, 0f, SpeedRules.Most));
    }

    private static void Save(string key, bool value)
    {
        XingShuConfigService.SetBool(key, value);
        XingShuConfigService.Save();
    }

    private static void Save(string key, float value)
    {
        XingShuConfigService.SetFloat(key, value, 0f, SpeedRules.Most);
        XingShuConfigService.Save();
    }
}
