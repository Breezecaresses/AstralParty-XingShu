using UnityEngine;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

// Where somebody has put a part of the player panel: its size, and how far it is from
// its place in the layout. Zero is the layout itself, so whoever has not moved
// anything gets every improvement of it.
internal sealed class PanelPlace
{
    internal const float LeastScale = .7f, LeastX = -160f, MostX = 400f, LeastY = -140f, MostY = 140f;

    internal static readonly PanelPlace Strip = new PanelPlace("STRIP", 1.4f), Buffs = new PanelPlace("BUFFS", 1.4f),
        Chips = new PanelPlace("CHIPS", 1.4f), Like = new PanelPlace("LIKE", 1.4f), Hand = new PanelPlace("HAND", 1.3f),
        Tray = new PanelPlace("TRAY", 1f);
    private static readonly PanelPlace[] All = { Strip, Buffs, Chips, Like, Hand, Tray };

    // Grows with every change, for the pages that show the values.
    internal static int Version { get; private set; }

    internal readonly float MostScale;
    private readonly string _key;
    private float _scale, _x, _y, _fromX, _fromY;
    private bool _locked, _loaded;

    private PanelPlace(string part, float mostScale)
    {
        _key = XingShuConfigKeys.PlayerPanelPrefix + part;
        MostScale = mostScale;
    }

    internal float Scale => Load()._scale;
    internal float X => Load()._x;
    internal float Y => Load()._y;
    // Clicks go through a locked part. An unlocked one can be dragged.
    internal bool Locked => Load()._locked;
    // It can be dragged right now.
    internal bool Loose => !Locked && PlayerPanelRows.Clickable;
    internal bool Touched => Scale != 1f || X != 0f || Y != 0f;

    internal void SetScale(float scale)
    {
        Load()._scale = PanelGrid.Clamp(scale, LeastScale, MostScale);
        Save();
    }

    internal void SetX(float x)
    {
        Load()._x = PanelGrid.Clamp(x, LeastX, MostX);
        Save();
    }

    internal void SetY(float y)
    {
        Load()._y = PanelGrid.Clamp(y, LeastY, MostY);
        Save();
    }

    internal void SetLocked(bool locked)
    {
        Load()._locked = locked;
        Save();
    }

    internal void Grab()
    {
        Load();
        _fromX = _x;
        _fromY = _y;
    }

    // While it is dragged. by: from where it was grabbed, so that it stays under the
    // pointer when that comes back from too far away. Save when it is let go.
    internal void Drag(Vector2 by)
    {
        _x = PanelGrid.Clamp(_fromX + by.x, LeastX, MostX);
        _y = PanelGrid.Clamp(_fromY + by.y, LeastY, MostY);
        Version++;
    }

    internal void Save()
    {
        XingShuConfigService.SetFloat(_key + "_SCALE", _scale);
        XingShuConfigService.SetFloat(_key + "_X", _x);
        XingShuConfigService.SetFloat(_key + "_Y", _y);
        XingShuConfigService.SetBool(_key + "_LOCKED", _locked);
        XingShuConfigService.Save();
        Version++;
    }

    internal void Reset()
    {
        _loaded = _locked = true;
        _scale = 1f;
        _x = _y = 0f;
        Save();
    }

    internal static void ResetAll()
    {
        foreach (PanelPlace place in All) place.Reset();
    }

    private PanelPlace Load()
    {
        if (_loaded) return this;
        _loaded = true;
        _scale = Read("_SCALE", 1f, LeastScale, MostScale);
        _x = Read("_X", 0f, LeastX, MostX);
        _y = Read("_Y", 0f, LeastY, MostY);
        _locked = XingShuConfigService.GetBool(_key + "_LOCKED", true);
        return this;
    }

    private float Read(string name, float normal, float least, float most) =>
        FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(_key + name, normal), least, most, normal);
}
