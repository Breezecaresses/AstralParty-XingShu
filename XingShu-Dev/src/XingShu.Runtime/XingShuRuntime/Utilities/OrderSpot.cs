using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// The line from the front of a tile, where nobody stands, to the closest point of its track.
internal struct OrderTie
{
    internal float FromX, FromY, ToX, ToY;

    internal static OrderTie Of(PanelBox tile, PanelBox track)
    {
        float x = tile.MiddleX, y = tile.Y + tile.H * .72f, inside = track.H * .3f;
        return new OrderTie
        {
            FromX = x, FromY = y, ToX = Math.Max(track.X + inside, Math.Min(x, track.Right - inside)),
            ToY = Math.Max(track.Y + inside, Math.Min(y, track.Bottom - inside))
        };
    }

    internal bool Crosses(OrderTie other) =>
        Side(other.FromX, other.FromY) * Side(other.ToX, other.ToY) < 0f && other.Side(FromX, FromY) * other.Side(ToX, ToY) < 0f;

    internal bool Crosses(PanelBox box) =>
        Crosses(new OrderTie { FromX = box.X, FromY = box.Y, ToX = box.Right, ToY = box.Bottom }) ||
        Crosses(new OrderTie { FromX = box.Right, FromY = box.Y, ToX = box.X, ToY = box.Bottom });

    private float Side(float x, float y) => (ToX - FromX) * (y - FromY) - (ToY - FromY) * (x - FromX);
}

// Where the short track of a tile lies: close to the tile, and over as little as possible. It keeps its side of the
// tile until another one is clearly better, and moves along with the tile.
internal sealed class OrderSpot
{
    // Between the track and the tile, and how much worse another place may be before it is left.
    private const float Near = 12f, Loyal = .15f, Speed = 14f;
    private const int Columns = 5, Rows = 5, Places = Columns * Rows;

    private int _place = -1;
    private float _x, _y, _toX, _toY;

    internal void Leave() => _place = -1;

    // firm: what nobody may miss, soft: what may be covered if there is no other way. Both in units of the screen.
    // others: the tiles and the tracks of the others, ties: their lines. One could not tell them apart if they crossed.
    internal void Choose(PanelBox tile, float wide, float tall, IReadOnlyList<PanelBox> firm, IReadOnlyList<PanelBox> soft, PanelBox screen,
        IReadOnlyList<PanelBox> others, IReadOnlyList<OrderTie> ties)
    {
        float least = float.MaxValue;
        int best = 0;
        for (int i = 0; i < Places; i++)
        {
            PanelBox at = Within(Place(i, tile, wide, tall), screen);
            float dx = (at.MiddleX - tile.MiddleX) / 700f, dy = (at.MiddleY - tile.MiddleY) / 500f;
            float cost = (float)Math.Sqrt(dx * dx + dy * dy) + Covered(at, firm, 1.5f, 3f) + Covered(at, soft, .15f, 1.35f) + Covered(at, tile, .2f, 1.8f) + Covered(at, others, 1.5f, 3f);
            OrderTie tie = OrderTie.Of(tile, at);
            for (int k = 0; k < others.Count; k++) if (tie.Crosses(others[k])) cost += 1f;
            for (int k = 0; k < ties.Count; k++) if (tie.Crosses(ties[k]) || ties[k].Crosses(at)) cost += 1f;
            if (i == _place) cost -= Loyal;
            if (cost >= least) continue;
            least = cost;
            best = i;
        }
        bool first = _place < 0;
        _place = best;
        Aim(tile, wide, tall, screen);
        if (!first) return;
        _x = _toX;
        _y = _toY;
    }

    // Where it is going to be.
    internal PanelBox Goal(PanelBox tile, float wide, float tall, PanelBox screen) => Within(Place(Math.Max(0, _place), tile, wide, tall), screen);

    // In every frame. passed: seconds.
    internal PanelBox Follow(PanelBox tile, float wide, float tall, PanelBox screen, float passed)
    {
        Aim(tile, wide, tall, screen);
        float share = 1f - (float)Math.Exp(-Speed * passed);
        _x = Math.Abs(_toX - _x) < .5f ? _toX : _x + (_toX - _x) * share;
        _y = Math.Abs(_toY - _y) < .5f ? _toY : _y + (_toY - _y) * share;
        return Within(new PanelBox(tile.MiddleX + _x, tile.MiddleY + _y, wide, tall), screen);
    }

    private void Aim(PanelBox tile, float wide, float tall, PanelBox screen)
    {
        PanelBox to = Goal(tile, wide, tall, screen);
        _toX = to.X - tile.MiddleX;
        _toY = to.Y - tile.MiddleY;
    }

    // Right below the tile first of all: whoever stands on it is above.
    private static PanelBox Place(int index, PanelBox tile, float wide, float tall)
    {
        float beside = (tile.W + wide) * .5f + Near, x, y;
        switch (index % Columns)
        {
            case 1: x = wide * .35f; break;
            case 2: x = -wide * .35f; break;
            case 3: x = beside; break;
            case 4: x = -beside; break;
            default: x = 0f; break;
        }
        float below = tile.H * .5f + Near + tall * .5f;
        switch (index / Columns)
        {
            case 0: y = below; break;
            case 1: y = 0f; break;
            case 2: y = below + tall + Near; break;
            case 3: y = -below - tall; break;
            default: y = -below - 2f * tall - Near; break;
        }
        return new PanelBox(tile.MiddleX + x - wide * .5f, tile.MiddleY + y - tall * .5f, wide, tall);
    }

    private static PanelBox Within(PanelBox box, PanelBox screen) => new PanelBox(
        Math.Max(screen.X, Math.Min(box.X, screen.Right - box.W)), Math.Max(screen.Y, Math.Min(box.Y, screen.Bottom - box.H)), box.W, box.H);

    private static float Covered(PanelBox box, IReadOnlyList<PanelBox> others, float touched, float covered)
    {
        float all = 0f;
        for (int i = 0; i < others.Count; i++) all += Covered(box, others[i], touched, covered);
        return all;
    }

    // touched: what every touch counts, covered: what is added if the other one covers all of the box.
    private static float Covered(PanelBox box, PanelBox other, float touched, float covered)
    {
        float wide = Math.Min(box.Right, other.Right) - Math.Max(box.X, other.X), tall = Math.Min(box.Bottom, other.Bottom) - Math.Max(box.Y, other.Y);
        return wide <= 0f || tall <= 0f ? 0f : touched + covered * wide * tall / (box.W * box.H);
    }
}
