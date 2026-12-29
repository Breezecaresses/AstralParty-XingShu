using System;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

// What can be put somewhere else. The first three only stand for themselves in the first style.
internal enum FightPlace
{
    Points,
    States,
    Odds,
    Board,
    Shelf,
    Count
}

// How somebody wants to see a fight: in which style, and how far its parts are from where the layout has them. Zero is the
// layout itself, so whoever has not moved anything gets every improvement of it. What is there twice counts away from the
// middle.
internal static class FightHudSettings
{
    internal const float LeastSize = .6f, MostSize = 1.6f;
    internal const float FarX = 1000f, FarY = 900f;

    private struct Place
    {
        internal float X, Y, Size;
    }

    private static readonly string[] Names = { "POINTS", "STATES", "ODDS", "BOARD", "SHELF" };
    private static readonly Place[] Places = new Place[Names.Length];
    private static FightHudStyle _style;
    private static bool _loaded;

    internal static FightHudStyle Style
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
            XingShuConfigService.SetInt(XingShuConfigKeys.FightHudStyle, (int)value);
            XingShuConfigService.Save();
        }
    }

    internal static float X(FightPlace place)
    {
        Load();
        return Places[(int)place].X;
    }

    internal static float Y(FightPlace place)
    {
        Load();
        return Places[(int)place].Y;
    }

    // Only the board and the shelf have one of their own. The other parts are as large as their features say.
    internal static float Size(FightPlace place)
    {
        Load();
        return Places[(int)place].Size;
    }

    internal static void SetX(FightPlace place, float x)
    {
        Move(place, x, Y(place));
        Save(place);
    }

    internal static void SetY(FightPlace place, float y)
    {
        Move(place, X(place), y);
        Save(place);
    }

    internal static void SetSize(FightPlace place, float size)
    {
        Load();
        Places[(int)place].Size = PanelGrid.Clamp(size, LeastSize, MostSize);
        Save(place);
    }

    // While it is dragged. Save when it is let go.
    internal static void Move(FightPlace place, float x, float y)
    {
        Load();
        Places[(int)place].X = PanelGrid.Clamp(x, -FarX, FarX);
        Places[(int)place].Y = PanelGrid.Clamp(y, -FarY, FarY);
    }

    internal static void Save(FightPlace place)
    {
        Load();
        string key = XingShuConfigKeys.FightHudPrefix + Names[(int)place];
        Place now = Places[(int)place];
        XingShuConfigService.SetFloat(key + "_X", now.X);
        XingShuConfigService.SetFloat(key + "_Y", now.Y);
        XingShuConfigService.SetFloat(key + "_SIZE", now.Size);
        XingShuConfigService.Save();
    }

    internal static void BringHome(FightPlace place)
    {
        Load();
        Places[(int)place] = new Place { Size = 1f };
        Save(place);
    }

    internal static FightMoves Moves(FightStatesPlace states)
    {
        Load();
        Place points = Places[(int)FightPlace.Points], icons = Places[(int)FightPlace.States], odds = Places[(int)FightPlace.Odds],
            board = Places[(int)FightPlace.Board], shelf = Places[(int)FightPlace.Shelf];
        return new FightMoves
        {
            PointsX = points.X, PointsY = points.Y, StatesX = icons.X, StatesY = icons.Y, StatesPlace = states, OddsX = odds.X, OddsY = odds.Y,
            BoardX = board.X, BoardY = board.Y, BoardSize = board.Size, ShelfX = shelf.X, ShelfY = shelf.Y, ShelfSize = shelf.Size, OddsHeld = FightHudPlacing.Holds(FightPlace.Odds)
        };
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        int style = XingShuConfigService.GetInt(XingShuConfigKeys.FightHudStyle, XingShuConfigKeys.FightHudStyleDefault);
        _style = style >= (int)FightHudStyle.Beside && style <= (int)FightHudStyle.Shelf ? (FightHudStyle)style : (FightHudStyle)XingShuConfigKeys.FightHudStyleDefault;
        for (int i = 0; i < Names.Length; i++)
        {
            string key = XingShuConfigKeys.FightHudPrefix + Names[i];
            Places[i] = new Place { X = Read(key + "_X", 0f, -FarX, FarX), Y = Read(key + "_Y", 0f, -FarY, FarY), Size = Read(key + "_SIZE", 1f, LeastSize, MostSize) };
        }
    }

    private static float Read(string key, float normal, float least, float most) =>
        FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(key, normal), least, most, normal);
}
