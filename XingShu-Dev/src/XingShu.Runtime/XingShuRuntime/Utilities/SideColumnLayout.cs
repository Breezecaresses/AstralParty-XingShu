using System;

namespace XingShuRuntime.Utilities;

// The buttons at the right edge of the screen. The game has four of them in a cooperative
// match and two when everybody plays against everybody. Ours go on below those, one after
// another, so that all of them make one column. Independent of FairyGUI.
internal readonly struct SideColumnPlace
{
    // What a button of the game takes on a phone, and how much smaller it is with a mouse.
    internal const float Cell = 124f, Desktop = .65f;

    // The middle of the last button of the game, in units of the screen, and its size there.
    internal readonly float X, Y, Size;

    internal SideColumnPlace(float x, float y, float size)
    {
        X = x;
        Y = y;
        Size = size;
    }

    internal bool Valid => X > 0f && Y > 0f && Size > 1f && X < 1e5f && Y < 1e5f && Size < 1e4f;

    // For a match against bots, which has no such column. right: where the game ends, which
    // is further in on a phone with a notch.
    internal static SideColumnPlace Usual(float right, bool phone, bool versus) => phone
        ? new SideColumnPlace(right - 54f, versus ? 223f : 465f, Cell)
        : new SideColumnPlace(right - 38.3f, versus ? 165f : 323f, Cell * Desktop);

    // The place of one of ours. order: 0 is right below those of the game, and anything
    // between two whole numbers is on the way from one to the next.
    internal PanelBox Below(float order) =>
        new PanelBox(X - Size * .5f, Y + (order + .5f) * Size, Size, Size);
}

// The game opens its column a little later than the hand. What is to come out from behind it
// has to wait for it, but not for ever.
internal struct SideColumnWait
{
    internal const float Longest = 3f;

    private int _asked;
    private float _missing;

    // has: a match that has the column. there: it is on the screen. Asked in every frame in
    // which a button is wanted: after a longer pause the time begins anew.
    internal bool Goes(bool has, bool there, int frame, float now)
    {
        if (!has || there || frame - _asked > 2 || _asked == 0) _missing = now;
        _asked = frame;
        return has && !there && now - _missing < Longest;
    }
}

// How a button of ours gets to its place. The first time a match has it, it comes out from
// behind the last one of the game, which is of the same size and hides all of it. Several of
// them follow one another. When one above comes or goes, it makes room or closes the gap.
// Whoever has it asks in every frame in which it can be seen, so what is covered for a while
// is simply there again afterwards.
internal struct SideColumnMove
{
    internal const float Slide = .42f, Rise = .3f, Between = .07f;
    private const float Swing = 1.3f;

    private bool _there;
    private int _first, _order;
    private float _from, _since, _born;

    internal bool Started => _there;

    // The match has it no longer. The next time it comes out again.
    internal void Leave() => _there = false;

    // Which place it is at, in the terms of SideColumnPlace.Below. now: in seconds of the real
    // clock, the game can run many times faster.
    internal float At(int order, float now)
    {
        if (!_there)
        {
            _there = true;
            _first = _order = order;
            _from = order;
            _since = _born = now;
        }
        else if (_order != order)
        {
            _from = Where(now);
            _order = order;
            _since = now;
        }
        return Where(now);
    }

    // How much of the way out it has behind it: from 0 to 1, and a little more on the way.
    internal float Out(float now) => _there ? Swung((now - _born - _first * Between) / Slide) : 0f;

    // The parts of its picture grow one after another as soon as it has arrived. The same.
    internal float Grown(int part, float now) => _there ? Swung((now - Arrived - part * Between) / Rise) : 0f;

    // Whether there is anything to draw anew. The last picture has to be that of the end.
    internal bool Growing(int parts, float now) => _there && now - Arrived <= (parts - 1) * Between + Rise + .1f;

    private float Arrived => _born + _first * Between + Slide * .7f;

    private float Where(float now) => _from + (_order - _from) * Swung((now - _since) / Slide);

    // Fast at first, a little too far, and back.
    private static float Swung(float part)
    {
        if (!(part > 0f)) return 0f;
        if (part >= 1f) return 1f;
        float left = part - 1f;
        return left * left * ((Swing + 1f) * left + Swing) + 1f;
    }
}

// Looks like the buttons of the game: the same grays, the same frame. Around the middle of
// the frame. In the buttons of the game that is a little left of the middle of the place it is in.
internal static class SideColumnDraw
{
    internal const float Wide = 110f, Tall = 118f, AsideX = -.6f, AsideY = 0f;
    private const float Rim = 6.1f, Corner = 17f;
    // Off, and switched on.
    internal const int Edge = 0x898989, Face = 0x212121, Ink = 0x9B9B9B;
    internal const int LitEdge = 0x767676, LitFace = 0xDEDEDE, LitInk = 0x343434;
    private const int LidSteps = 9;

    // scale: 1 for a place of SideColumnPlace.Cell.
    internal static PanelBox Frame(PanelMesh mesh, float scale, bool lit)
    {
        PanelBox box = new PanelBox(-Wide * .5f * scale, -Tall * .5f * scale, Wide * scale, Tall * scale).Snap(mesh.Pixel);
        float rim = PanelGrid.Thick(Rim * scale, mesh.Pixel), corner = Corner * scale;
        mesh.RoundRect(box, corner, lit ? LitEdge : Edge);
        mesh.RoundRect(box.Grow(-rim), Math.Max(0f, corner - rim), lit ? LitFace : Face);
        return box;
    }

    // shut: with a stroke through it. open: how far the lids are, 1 is all the way.
    internal static void Eye(PanelMesh mesh, float x, float y, float wide, int ink, int face, bool shut, float open = 1f)
    {
        // The lids are two arcs that meet in the corners.
        float half = wide * .47f, high = wide * .26f * PanelGrid.Clamp(open, .08f, 1.1f), drop = (half * half - high * high) / (2f * high), radius = high + drop;
        double most = Math.Asin(half / radius);
        var lids = new float[4 * LidSteps];
        for (int i = 0; i < LidSteps; i++)
        {
            double turn = most * (2.0 * i / LidSteps - 1.0);
            float over = radius * (float)Math.Sin(turn), up = radius * (float)Math.Cos(turn) - drop;
            lids[2 * i] = x + over;
            lids[2 * i + 1] = y - up;
            lids[2 * (LidSteps + i)] = x - over;
            lids[2 * (LidSteps + i) + 1] = y + up;
        }
        mesh.Rounded(lids, wide * .03f, ink);
        // It stays between the lids: a closed eye is one line.
        mesh.Disc(x, y, Math.Min(wide * .2f, high * .78f), face);
        if (open > .7f) mesh.Disc(x + wide * .07f, y - wide * .07f, wide * .075f, ink);
        if (!shut) return;
        float cut = wide * .4f;
        mesh.Stroke(x - cut, y + cut, x + cut, y - cut, wide * .12f, face);
        mesh.Stroke(x - cut, y + cut, x + cut, y - cut, wide * .055f, ink);
    }
}
