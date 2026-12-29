using System;
using System.Collections.Generic;

namespace XingShuRuntime.UI.Center;

/// <summary>Putting the parts where one wants them, on the play itself: the window is gone, the parts can be dragged, and a bar at the bottom has the rest.</summary>
internal sealed partial class CenterWindow
{
    private sealed class Part
    {
        internal CenterFeature Feature;
        internal CenterPlace Place;
        internal Action Back;
    }

    private List<Part> _parts;
    private int _part;

    internal bool PlacingNow => _parts != null;

    /// <summary>Without a feature: all parts of everything that is on.</summary>
    internal void BeginPlacing(CenterFeature only)
    {
        var parts = new List<Part>();
        foreach (CenterFeature feature in Shown())
        {
            if (only != null ? feature != only : HasSwitch(feature) && !IsOn(feature)) continue;
            // Features can share a part. It is there once, so it is put in place once.
            foreach (CenterPlace place in PlacesOf(feature))
                if (!parts.Exists(part => part.Place == place)) parts.Add(new Part { Feature = feature, Place = place, Back = Remember(place) });
        }
        if (parts.Count == 0)
        {
            Say("现在没有能摆的东西，先启用一个功能");
            return;
        }
        // To undo something now would move the parts, or take away the one that is just being put in place.
        _news = null;
        _undo = null;
        _parts = parts;
        _part = 0;
        foreach (Part part in parts) part.Place.SetLocked?.Invoke(false);
        Stale = true;
        _world.Placing(true);
        parts[0].Place.Show?.Invoke(true);
    }

    internal void CancelPlacing()
    {
        if (_parts == null) return;
        // Whatever is still being dragged is let go first, or it would be moved again once it is back.
        _parts[_part].Place.Show?.Invoke(false);
        foreach (Part part in _parts) part.Back();
        EndPlacing();
    }

    internal void SavePlacing()
    {
        foreach (Part part in _parts) part.Place.SetLocked?.Invoke(true);
        EndPlacing();
        Say("位置已保存");
    }

    private void EndPlacing()
    {
        _parts[_part].Place.Show?.Invoke(false);
        _parts = null;
        Stale = true;
        _world.Placing(false);
    }

    private void Take(int part)
    {
        if (part == _part) return;
        _parts[_part].Place.Show?.Invoke(false);
        _part = part;
        _parts[_part].Place.Show?.Invoke(true);
        Stale = true;
    }

    private void Nudge(CenterPlace place, float x, float y)
    {
        if (place.Step != null) place.Step(x, y);
        else if (x != 0f) place.SetX?.Invoke(Within(place.X() + x * place.StepX, place.LeastX, place.MostX));
        else if (y != 0f) place.SetY?.Invoke(Within(place.Y() + y * place.StepY, place.LeastY, place.MostY));
        Stale = true;
    }

    private void Grow(CenterPlace place, float by)
    {
        place.SetScale(Within((float)Math.Round(place.Scale() + by, 2), place.LeastScale, place.MostScale));
        Stale = true;
    }

    private static float Within(float value, float least, float most) => Math.Max(least, Math.Min(most, value));

    private void DrawPlacing(CenterNode root)
    {
        CenterPlace place = _parts[_part].Place;
        // The names of the parts wrap into lines, at most as wide as the bar may be.
        float most = Math.Min(SafeWidth - 48f, 1500f), tools = ToolsWidth(place);
        var spots = new List<float[]>();
        float x = 0f, y = 0f, wide = 0f;
        if (_parts.Count > 1)
        {
            foreach (Part part in _parts)
            {
                float own = (float)Math.Ceiling(Wide(PartName(part), 17f)) + 28f;
                if (x > 0f && x + own > most - 48f)
                {
                    x = 0f;
                    y += 50f;
                }
                spots.Add(new[] { x, y, own });
                x += own + 8f;
                wide = Math.Max(wide, x - 8f);
            }
            y += 58f;
        }
        string how = _world.InMatch || place.Show != null ? "在画面上直接拖动它，或用右边的按钮" : "进入对局后才看得到它，现在可以先调好";
        float title = Math.Max(Wide(place.Name, 25f), Wide(how, 16f, true)) + 6f;
        float w = Math.Max(wide, title + 24f + tools) + 48f, h = y + 58f + 36f;
        float barScale = Math.Min(_world.IsMobile ? 1.08f : 1f, (SafeWidth - 24f) / w);
        float marginB = _world.IsMobile ? 18f : 28f;
        CenterNode bar = Window(root, _safeL + (SafeWidth - w * barScale) * .5f, _height - _safeB - h * barScale - marginB, w, h, barScale);

        for (int i = 0; i < spots.Count; i++)
        {
            int part = i;
            CenterNode name = bar.Group(24f + spots[i][0], 18f + spots[i][1], spots[i][2], 44f);
            name.Plate = i == _part ? CenterPlate.PickOn : CenterPlate.PickOff;
            name.Click(() => Take(part), PartName(_parts[i]));
            name.Words(PartName(_parts[i]), 0f, 0f, spots[i][2], 44f, 17f, i == _part ? CenterInk.White : CenterInk.Soft, CenterAlign.Middle);
            if (i == _part) bar.Box(CenterPlate.PartRing, name.X, name.Y, name.W, 44f);
        }

        float top = 18f + y;
        bar.Words(place.Name, 24f, top, title, 32f, 25f, CenterInk.White);
        bar.Add(new CenterNode(CenterShape.Text, 24f, top + 32f, title, 24f) { Text = how, Size = 16f, Color = CenterInk.Soft, Plain = true });
        float at = w - 24f - tools;
        top += 5f;
        if (place.SetScale != null)
        {
            Square(bar, "minus", at, top, "缩小", () => Grow(place, -.05f));
            bar.Words((int)Math.Round(place.Scale() * 100f) + "%", at + 50f, top, 76f, 48f, 22f, CenterInk.Yellow, CenterAlign.Middle);
            Square(bar, "plus", at + 128f, top, "放大", () => Grow(place, .05f));
            at += 194f;
        }
        if (place.SetX != null)
        {
            Square(bar, "left", at, top, "往左", () => Nudge(place, -1f, 0f));
            Square(bar, "right", at + 54f, top, "往右", () => Nudge(place, 1f, 0f));
            at += 108f;
        }
        if (place.SetY != null)
        {
            Square(bar, "rise", at, top, "往上", () => Nudge(place, 0f, -1f));
            Square(bar, "fall", at + 54f, top, "往下", () => Nudge(place, 0f, 1f));
            at += 108f;
        }
        at += 10f;
        if (place.Reset != null)
        {
            float home = ButtonWidth("放回原位");
            ButtonAt(bar, "放回原位", at, top, home, 48f, false, () =>
            {
                place.Reset();
                place.SetLocked?.Invoke(false);
                Stale = true;
            });
            at += home + 10f;
        }
        float cancel = ButtonWidth("取消");
        ButtonAt(bar, "取消", at, top, cancel, 48f, false, CancelPlacing);
        ButtonAt(bar, "保存", at + cancel + 10f, top, ButtonWidth("保存"), 48f, true, SavePlacing);
    }

    private float ToolsWidth(CenterPlace place) =>
        (place.SetScale != null ? 194f : 0f) + (place.SetX != null ? 108f : 0f) + (place.SetY != null ? 108f : 0f) + 10f
        + (place.Reset != null ? ButtonWidth("放回原位") + 10f : 0f) + ButtonWidth("取消") + 10f + ButtonWidth("保存");

    // Two features may call a part the same.
    private string PartName(Part part)
    {
        foreach (Part other in _parts)
            if (other != part && other.Place.Name == part.Place.Name) return part.Feature.Name + "：" + part.Place.Name;
        return part.Place.Name;
    }
}
