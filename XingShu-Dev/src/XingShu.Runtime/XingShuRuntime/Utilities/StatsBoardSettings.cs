using System;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

// How somebody wants to see the statistics. Every style has a size and a place of its own, the
// latter from where the layout has it: zero is the layout itself.
internal static class StatsBoardSettings
{
    internal const float LeastSize = .7f, MostSize = 2.0f, LeastAlpha = .3f;
    internal const float LeastX = -600f, MostX = 400f, LeastY = -200f, MostY = 600f;
    internal static float DefaultSize => XingShuMobileUIHelper.IsMobile ? 1.2f : 1f;
    internal const float Far = 4000f;

    private struct Place
    {
        internal float Size, X, Y;
    }

    private static readonly string[] Names = { "PODIUM", "RACE", "DRAWER" };
    private static readonly Place[] Places = new Place[Names.Length];
    private static bool _loaded, _locked, _report, _keepDuringFight;
    private static StatsBoardStyle _style;
    private static StatsMetric _metric;
    private static float _alpha;

    // Grows with every change, for the page that shows the values.
    internal static int Version { get; private set; }

    internal static StatsBoardStyle Style
    {
        get
        {
            Load();
            return _style;
        }
        set
        {
            Load();
            _style = value;
            Save();
        }
    }

    // What a podium or a track shows while it is closed.
    internal static StatsMetric Metric
    {
        get
        {
            Load();
            return _metric;
        }
        set
        {
            Load();
            if (_metric == value) return;
            _metric = value;
            Save();
        }
    }

    internal static bool Locked
    {
        get
        {
            Load();
            return _locked;
        }
        set
        {
            Load();
            _locked = value;
            Save();
        }
    }

    // The button for the report, at the end of a match.
    internal static bool Report
    {
        get
        {
            Load();
            return _report;
        }
        set
        {
            Load();
            _report = value;
            Save();
        }
    }

    internal static float Alpha
    {
        get
        {
            Load();
            return _alpha;
        }
        set
        {
            Load();
            _alpha = PanelGrid.Clamp(value, LeastAlpha, 1f);
            Save();
        }
    }

    // Of the style that is on.
    internal static float Size
    {
        get
        {
            Load();
            return Places[(int)_style].Size;
        }
        set
        {
            Load();
            Places[(int)_style].Size = PanelGrid.Clamp(value, LeastSize, MostSize);
            Save();
        }
    }

    internal static float X
    {
        get
        {
            Load();
            return Places[(int)_style].X;
        }
    }

    internal static float Y
    {
        get
        {
            Load();
            return Places[(int)_style].Y;
        }
    }

    // Keep the board visible during fights (e.g. teammate encounters) when enabled.
    internal static bool KeepDuringFight
    {
        get
        {
            Load();
            return _keepDuringFight;
        }
        set
        {
            Load();
            if (_keepDuringFight == value) return;
            _keepDuringFight = value;
            Save();
        }
    }

    // Nobody has touched it, so it is where the layout has it.
    internal static bool AtHome => Math.Abs(Size - DefaultSize) < .001f && X == 0f && Y == 0f;

    // While it is dragged. Save when it is let go.
    internal static void Move(float x, float y)
    {
        Load();
        Places[(int)_style].X = PanelGrid.Clamp(x, -Far, Far);
        Places[(int)_style].Y = PanelGrid.Clamp(y, -Far, Far);
        Version++;
    }

    internal static void SetX(float x)
    {
        Load();
        Places[(int)_style].X = PanelGrid.Clamp(x, -Far, Far);
        Save();
    }

    internal static void SetY(float y)
    {
        Load();
        Places[(int)_style].Y = PanelGrid.Clamp(y, -Far, Far);
        Save();
    }

    internal static void BringHome()
    {
        Load();
        Places[(int)_style] = new Place { Size = DefaultSize };
        Save();
    }

    internal static void Save()
    {
        Load();
        XingShuConfigService.SetInt(XingShuConfigKeys.StatsBoardStyle, (int)_style);
        XingShuConfigService.SetInt(XingShuConfigKeys.StatsBoardMetric, (int)_metric);
        XingShuConfigService.SetBool(XingShuConfigKeys.StatsBoardLocked, _locked);
        XingShuConfigService.SetBool(XingShuConfigKeys.StatsBoardReport, _report);
        XingShuConfigService.SetBool(XingShuConfigKeys.StatsBoardKeepDuringFight, _keepDuringFight);
        XingShuConfigService.SetFloat(XingShuConfigKeys.StatsBoardAlpha, _alpha);
        for (int i = 0; i < Names.Length; i++)
        {
            string key = XingShuConfigKeys.StatsBoardPrefix + Names[i];
            XingShuConfigService.SetFloat(key + "_SIZE", Places[i].Size);
            XingShuConfigService.SetFloat(key + "_X", Places[i].X);
            XingShuConfigService.SetFloat(key + "_Y", Places[i].Y);
        }
        XingShuConfigService.Save();
        Version++;
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        _style = (StatsBoardStyle)Among(XingShuConfigService.GetInt(XingShuConfigKeys.StatsBoardStyle, 0), Names.Length);
        _metric = (StatsMetric)Among(XingShuConfigService.GetInt(XingShuConfigKeys.StatsBoardMetric, 0), StatsBoardData.Count);
        _locked = XingShuConfigService.GetBool(XingShuConfigKeys.StatsBoardLocked, true);
        _report = XingShuConfigService.GetBool(XingShuConfigKeys.StatsBoardReport, true);
        _keepDuringFight = XingShuConfigService.GetBool(XingShuConfigKeys.StatsBoardKeepDuringFight, XingShuConfigKeys.StatsBoardKeepDuringFightDefault);
        _alpha = Read(XingShuConfigKeys.StatsBoardAlpha, 1f, LeastAlpha, 1f);
        float normalSize = DefaultSize;
        for (int i = 0; i < Names.Length; i++)
        {
            string key = XingShuConfigKeys.StatsBoardPrefix + Names[i];
            Places[i] = new Place { Size = Read(key + "_SIZE", normalSize, LeastSize, MostSize), X = Read(key + "_X", 0f, -Far, Far), Y = Read(key + "_Y", 0f, -Far, Far) };
        }
    }

    private static int Among(int value, int count) => value < 0 || value >= count ? 0 : value;

    private static float Read(string key, float normal, float least, float most) =>
        FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(key, normal), least, most, normal);
}
