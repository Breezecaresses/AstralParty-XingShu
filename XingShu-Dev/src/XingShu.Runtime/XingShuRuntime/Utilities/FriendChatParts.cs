using System;
using System.Collections.Generic;
using FairyGUI;
using Tools;
using UnityEngine;

namespace XingShuRuntime.Utilities;

internal static class ChatInk
{
    internal const int Card = 0x3B3552, Deep = 0x262136, Blue = 0x2F6BFF, Pink = 0xFF2E93, Draft = 0xFF9CCB, Gone = 0xA39CBE,
        Time = 0xAAA3C0, Hint = 0x8A829E, HeadBack = 0x6A6482, Strip = 0xF4F1F8, StripLine = 0xDDD8E6, Bar = 0x36333E, Picked = 0xFFE34A,
        Secret = 0xFFB8D8, Over = 0x322C47, Writer = 0x8E1245,
        Theirs = 0xE9E4F4, Mine = 0xFFE08A, About = 0xC4175B, Heal = 0x1FAE6B, Coin = 0xE39A12, Line = 0x544D70, Group = 0x77708A,
        Team = 0xFFE3EF, TeamOver = 0xFFCDE1, Everyday = 0xF4F1F8, EverydayOver = 0xE3DCEF,
        Reads = 0x9BE15D, Cut = 0xFFB13D, Failed = 0xFF8A9B;

    // As much of it as fits into this width.
    internal static float Fit(PanelLabel label, string text, int size, int color, float most, float rim = 0f)
    {
        text ??= "";
        float width = label.Write(text, size, color, rim);
        if (width <= most || text.Length < 2) return width;
        // Close to where it has to end, and from there letter by letter.
        int cut = Math.Min(text.Length - 1, Math.Max(1, (int)(text.Length * most / width) + 1));
        for (; cut > 0; cut--)
        {
            if (char.IsLowSurrogate(text[cut])) continue;
            width = label.Write(text.Substring(0, cut) + "…", size, color, rim);
            if (width <= most) break;
        }
        return width;
    }

    // The red square with how many there are, its right edge at right. Returns how wide it is.
    internal static float Badge(PanelMesh mesh, PanelLabel label, int count, float right, float middle, float high)
    {
        if (count <= 0)
        {
            label.Hide();
            return 0f;
        }
        int size = PanelGrid.Font(high * .6f);
        float number = label.Write(FriendChatNews.Number(count), size, PanelInk.Text), wide = Math.Max(high, number + high * .42f);
        var box = new PanelBox(right - wide, middle - high * .5f, wide, high);
        mesh.RoundRect(box, high * .32f, PanelInk.Ink);
        mesh.RoundRect(box.Grow(-3f), high * .32f - 3f, Pink);
        label.Place(box.MiddleX - number * .5f, middle + size * PanelLabel.HalfDigit);
        return wide;
    }

    internal static void Star(PanelMesh mesh, float x, float y, float radius, int color)
    {
        for (int i = 0; i < 5; i++)
        {
            double turn = (i * 72 - 90) * Math.PI / 180.0, side = (i * 72 - 54) * Math.PI / 180.0, other = (i * 72 - 126) * Math.PI / 180.0;
            float inner = radius * .5f;
            float tipX = x + radius * (float)Math.Cos(turn), tipY = y + radius * (float)Math.Sin(turn);
            float ax = x + inner * (float)Math.Cos(other), ay = y + inner * (float)Math.Sin(other);
            float bx = x + inner * (float)Math.Cos(side), by = y + inner * (float)Math.Sin(side);
            mesh.Wedge(ax, ay, tipX, tipY, bx, by, color);
            mesh.Wedge(x, y, ax, ay, bx, by, color);
        }
        mesh.Disc(x, y, radius * .46f, color);
    }

    // What everything else lies on.
    internal static void Sheet(PanelMesh mesh, PanelBox at)
    {
        mesh.RoundRect(at.Grow(2f), ChatPlan.Corner + 2f, PanelInk.Contour);
        mesh.RoundRect(at, ChatPlan.Corner, PanelInk.Edge);
        mesh.RoundRect(at.Grow(-ChatPlan.Rim), ChatPlan.Corner - ChatPlan.Rim, PanelInk.Plate);
    }

    // What a head lies on. seat: the color of its seat in the match, -1 without one.
    internal static void HeadPlate(PanelMesh mesh, PanelBox at, int seat = -1)
    {
        float corner = at.W * .2f;
        if (seat >= 0)
        {
            mesh.RoundRect(at.Grow(1.5f), corner + 1.5f, seat);
            at = at.Grow(-1.5f);
            corner -= 1.5f;
        }
        mesh.RoundRect(at, corner, PanelInk.Ink);
        mesh.RoundRect(at.Grow(seat >= 0 ? -2f : -3f), corner - 2f, HeadBack);
    }

    // A message. The corner beside the head is a sharp one.
    internal static void Said(PanelMesh mesh, PanelBox at, float corner, bool mine, int color)
    {
        mesh.RoundRect(at, corner, color);
        mesh.RoundRect(new PanelBox(mine ? at.Right - corner - 4f : at.X, at.Y, corner + 4f, corner + 4f), corner * .3f, color);
    }

    internal static void PinMark(PanelMesh mesh, float x, float y, float size, int color)
    {
        mesh.RoundRect(new PanelBox(x - size * .3f, y - size * .5f, size * .6f, size * .16f), size * .08f, color);
        mesh.RoundRect(new PanelBox(x - size * .18f, y - size * .4f, size * .36f, size * .44f), size * .05f, color);
        mesh.RoundRect(new PanelBox(x - size * .36f, y, size * .72f, size * .16f), size * .08f, color);
        mesh.Stroke(x, y + size * .1f, x, y + size * .5f, size * .05f, color);
    }
}

// A picture of the game by its address. It comes a little later.
internal sealed class ChatPicture
{
    private readonly GLoader _loader;

    internal ChatPicture(GComponent parent)
    {
        _loader = new global::UI.TextureLoader
        {
            touchable = false, fill = FillType.Scale, align = AlignType.Center, verticalAlign = VertAlignType.Middle, visible = false
        };
        parent.AddChild(_loader);
    }

    internal void Show(string url, PanelBox box, bool gray = false)
    {
        _loader.SetXY(box.X, box.Y);
        _loader.SetSize(box.W, box.H);
        if (_loader.url != url) _loader.url = url;
        if (_loader.grayed != gray) _loader.grayed = gray;
        PanelParts.Show(_loader, !string.IsNullOrEmpty(url));
    }

    internal void Hide() => PanelParts.Show(_loader, false);
}

// How wide a letter of a message is.
internal sealed class ChatRuler
{
    private readonly PanelLabel _label;
    private readonly Dictionary<char, float> _letters = new Dictionary<char, float>();
    private float _pixel;
    private int _size;

    internal ChatRuler(GComponent parent)
    {
        _label = new PanelLabel(parent, PanelLabel.Words);
        _label.Hide();
    }

    internal float Wide(char letter, int size)
    {
        // Every one of these is as wide as the other.
        if (letter >= 0x2E80 && letter < 0xFF00) letter = '国';
        float pixel = PlayerPanelRows.Pixel;
        if (_pixel != pixel || _size != size)
        {
            _pixel = pixel;
            _size = size;
            _letters.Clear();
        }
        if (_letters.TryGetValue(letter, out float wide)) return wide;
        // A space alone has no width for the game.
        wide = letter == ' ' ? _label.Write("i i", size, PanelInk.Text) - _label.Write("ii", size, PanelInk.Text)
            : _label.Write(letter.ToString(), size, PanelInk.Text);
        _label.Hide();
        return _letters[letter] = wide;
    }
}

// Takes the clicks on something that is drawn elsewhere.
internal sealed class ChatSpot
{
    private readonly GComponent _area = new GComponent { name = "XINGSHU_ChatSpot" };

    internal ChatSpot(GComponent layer, Action click)
    {
        XingShuOverlayInput.Protect(_area);
        _area.onClick.Add((EventCallback0)(() => click()));
        layer.AddChild(_area);
    }

    internal void Show(PanelBox box)
    {
        _area.SetXY(box.X, box.Y);
        _area.SetSize(box.W, box.H);
        PanelParts.Show(_area, box.W > 0f && box.H > 0f);
    }

    internal void Hide() => PanelParts.Show(_area, false);
}

// A window onto something longer, moved by a finger or the wheel.
internal sealed class ChatScroll
{
    private const int NoFinger = int.MinValue;

    internal readonly GComponent Area, Inner;
    internal readonly ChatGlide Glide = new ChatGlide();

    private readonly bool _across;
    private readonly PanelCanvas _mark;
    private int _finger = NoFinger;
    private float _markFrom = -1f, _markLong = -1f;

    // tap: where it was clicked, measured in what is shown. across: from left to right, without a mark at its side.
    internal ChatScroll(GComponent parent, string name, bool across, float wheel, Action<Vector2> tap)
    {
        _across = across;
        Area = new GComponent { name = name };
        XingShuOverlayInput.Protect(Area);
        parent.AddChild(Area);
        Inner = PanelParts.Group(Area);
        if (!across) _mark = new PanelCanvas(Area);
        Area.onTouchBegin.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (input == null || input.button != 0) return;
            _finger = input.touchId;
            Glide.Hold(Along(input.position), ThinkingClock.RealSeconds());
            context.CaptureTouch();
        }));
        Area.onTouchMove.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (input != null && input.touchId == _finger) Glide.Drag(Along(input.position), ThinkingClock.RealSeconds());
        }));
        Area.onTouchEnd.Add((EventCallback1)(context =>
        {
            InputEvent input = context.inputEvent;
            if (_finger == NoFinger || input == null || input.touchId != _finger) return;
            _finger = NoFinger;
            bool still = Glide.Tap;
            Glide.Let(ThinkingClock.RealSeconds());
            Vector2 at = Area.GlobalToLocal(input.position);
            if (still && Inside(at)) tap?.Invoke(Content(at));
        }));
        Area.onRemovedFromStage.Add((EventCallback0)(() =>
        {
            _finger = NoFinger;
            if (Glide.Held) Glide.Let(double.MaxValue);
        }));
        Area.AddEventListener("onMouseWheel", (EventCallback1)(context =>
        {
            if (context.inputEvent != null) Glide.Wheel(Math.Sign(context.inputEvent.mouseWheelDelta) * wheel);
        }));
    }

    private float Along(Vector2 at)
    {
        if (GRoot.inst != null) at = GRoot.inst.GlobalToLocal(at);
        return _across ? at.x : at.y;
    }

    private bool Inside(Vector2 at) => at.x >= 0f && at.y >= 0f && at.x < Area.width && at.y < Area.height;

    private Vector2 Content(Vector2 at) => _across ? new Vector2(at.x + Glide.At, at.y) : new Vector2(at.x, at.y + Glide.At);

    // Where the mouse is over it, or far away from everything.
    internal Vector2 Mouse
    {
        get
        {
            var nowhere = new Vector2(-9999f, -9999f);
            if (Stage.touchScreen || Stage.inst == null || !PanelParts.OnScreen(Area)) return nowhere;
            Vector2 at = Area.GlobalToLocal(Stage.inst.touchPosition);
            return Inside(at) ? Content(at) : nowhere;
        }
    }

    internal void Show(PanelBox box)
    {
        bool shown = box.W > 0f && box.H > 0f;
        PanelParts.Show(Area, shown);
        if (!shown) return;
        Area.SetXY(box.X, box.Y);
        if (Area.width == box.W && Area.height == box.H && Area.rootContainer.clipRect != null) return;
        Area.SetSize(box.W, box.H);
        Area.rootContainer.clipRect = new Rect(0f, 0f, box.W, box.H);
    }

    internal void Tick(float seconds)
    {
        Glide.Pass(seconds);
        float at = PanelGrid.Snap(Glide.At, PlayerPanelRows.Pixel);
        Inner.SetXY(_across ? -at : 0f, _across ? 0f : -at);
        if (_mark == null) return;
        float window = Area.height, whole = window + Glide.Most;
        float length = Glide.Most < 1f ? 0f : Mathf.Max(36f, window * window / whole), from = length <= 0f ? 0f : (window - length) * Glide.At / Glide.Most;
        if (Mathf.Abs(from - _markFrom) < .5f && Mathf.Abs(length - _markLong) < .5f) return;
        _markFrom = from;
        _markLong = length;
        _mark.Mesh.Clear(PlayerPanelRows.Pixel);
        if (length > 0f) _mark.Mesh.RoundRect(new PanelBox(Area.width - 5f, from, 5f, length), 2.5f, PanelInk.Mark);
        _mark.Paint(new PanelBox(Area.width - 6f, from - 1f, 7f, length + 2f));
        PanelParts.Finish(Area);
    }
}

// As many parts as can be seen at once, each of them for another place of a long list in turn.
internal sealed class ChatPool<T> where T : class
{
    private readonly Func<T> _make;
    private readonly Action<T> _hide;
    private readonly List<T> _parts = new List<T>();
    private readonly List<int> _places = new List<int>();

    internal ChatPool(Func<T> make, Action<T> hide)
    {
        _make = make;
        _hide = hide;
    }

    // from, to: what can be seen. draw: what has come into sight, or all of it when anew is set.
    // Returns whether anything was drawn.
    internal bool Show(int from, int to, bool anew, Action<T, int> draw)
    {
        bool drawn = false;
        int need = Math.Max(0, to - from);
        if (need > _parts.Count)
        {
            while (_parts.Count < need)
            {
                _parts.Add(_make());
                _places.Add(-1);
            }
            // With more parts each place belongs to another one.
            anew = true;
        }
        int count = _parts.Count;
        if (count == 0) return false;
        for (int slot = 0; slot < count; slot++)
        {
            int place = from - from % count + slot;
            if (place < from) place += count;
            if (place >= to)
            {
                if (_places[slot] < 0) continue;
                _places[slot] = -1;
                _hide(_parts[slot]);
                continue;
            }
            if (_places[slot] == place && !anew) continue;
            _places[slot] = place;
            draw(_parts[slot], place);
            drawn = true;
        }
        return drawn;
    }
}
