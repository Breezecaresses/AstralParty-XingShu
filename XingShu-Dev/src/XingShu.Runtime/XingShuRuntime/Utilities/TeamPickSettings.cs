using System;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

// How somebody wants to see what the others choose from. Each of the two styles has a size and a
// place of its own, the latter from where the layout has it: zero is the layout itself.
internal static class TeamPickSettings
{
    internal const float LeastSize = .7f, MostSize = 2f, LeastAlpha = .3f, AlphaStep = .1f;
    internal const float Far = 4000f;

    private struct Place
    {
        internal float Size, X, Y;
    }

    private static readonly string[] Names = { "BESIDE", "SLIP" };
    private static readonly Place[] Places = new Place[Names.Length];
    private static bool _loaded, _locked;
    private static TeamPickStyle _style;
    private static float _alpha;

    internal static float DefaultSize => XingShuMobileUIHelper.IsMobile ? 1.2f : 1f;

    internal static TeamPickStyle Style
    {
        get
        {
            Load();
            return _style;
        }
        set
        {
            Load();
            if (_style == value) return;
            _style = value;
            Save();
        }
    }

    // It can neither be dragged nor does it get in the way of what lies below it.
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
            if (_locked == value) return;
            _locked = value;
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
            value = PanelGrid.Clamp(value, LeastAlpha, 1f);
            if (_alpha == value) return;
            _alpha = value;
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
            value = PanelGrid.Clamp(value, LeastSize, MostSize);
            if (Places[(int)_style].Size == value) return;
            Places[(int)_style].Size = value;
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

    // Where the layout has it, whatever size it is.
    internal static bool AtHome => X == 0f && Y == 0f;

    // One step of the wheel. by: 1 is down, which makes it fainter.
    internal static void Fade(int by) => Alpha = (float)Math.Round((Alpha - by * AlphaStep) / AlphaStep) * AlphaStep;

    // While it is dragged. Save when it is let go.
    internal static void Move(float x, float y)
    {
        Load();
        Places[(int)_style].X = PanelGrid.Clamp(x, -Far, Far);
        Places[(int)_style].Y = PanelGrid.Clamp(y, -Far, Far);
    }

    internal static void SetX(float x)
    {
        Move(x, Y);
        Save();
    }

    internal static void SetY(float y)
    {
        Move(X, y);
        Save();
    }

    internal static void BringHome()
    {
        Load();
        Places[(int)_style] = new Place { Size = DefaultSize };
        Save();
    }

    // Both styles, whichever of them is on. Returns what puts it back, or null where nothing was moved.
    internal static Action BringBothHome()
    {
        Load();
        var was = (Place[])Places.Clone();
        bool moved = false;
        for (int i = 0; i < Places.Length; i++)
        {
            moved |= Places[i].Size != DefaultSize || Places[i].X != 0f || Places[i].Y != 0f;
            Places[i] = new Place { Size = DefaultSize };
        }
        if (!moved) return null;
        Save();
        return () =>
        {
            Array.Copy(was, Places, was.Length);
            Save();
        };
    }

    internal static void Save()
    {
        Load();
        XingShuConfigService.SetInt(XingShuConfigKeys.TeamPickStyle, (int)_style);
        XingShuConfigService.SetBool(XingShuConfigKeys.TeamPickLocked, _locked);
        XingShuConfigService.SetFloat(XingShuConfigKeys.TeamPickAlpha, _alpha);
        for (int i = 0; i < Names.Length; i++)
        {
            string key = XingShuConfigKeys.TeamPickPrefix + Names[i];
            XingShuConfigService.SetFloat(key + "_SIZE", Places[i].Size);
            XingShuConfigService.SetFloat(key + "_X", Places[i].X);
            XingShuConfigService.SetFloat(key + "_Y", Places[i].Y);
        }
        XingShuConfigService.Save();
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        int style = XingShuConfigService.GetInt(XingShuConfigKeys.TeamPickStyle, 0);
        _style = style > 0 && style < Names.Length ? (TeamPickStyle)style : TeamPickStyle.Beside;
        _locked = XingShuConfigService.GetBool(XingShuConfigKeys.TeamPickLocked, false);
        _alpha = Read(XingShuConfigKeys.TeamPickAlpha, 1f, LeastAlpha, 1f);
        for (int i = 0; i < Names.Length; i++)
        {
            string key = XingShuConfigKeys.TeamPickPrefix + Names[i];
            Places[i] = new Place { Size = Read(key + "_SIZE", DefaultSize, LeastSize, MostSize), X = Read(key + "_X", 0f, -Far, Far), Y = Read(key + "_Y", 0f, -Far, Far) };
        }
    }

    private static float Read(string key, float normal, float least, float most) =>
        FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(key, normal), least, most, normal);
}
