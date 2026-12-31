using System;
using XingShuRuntime.Engine;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

/// <summary>What always leaving a shop, or always letting a monster go, can cost.</summary>
internal enum SkipCost { Shop, Monster }

/// <summary>
/// Whether the two switches that always skip may do so now. When it costs something, it is up to the player: this once, for the rest of
/// the match, or always without a question. Nothing is ever decided for them by waiting.
/// </summary>
internal sealed class SkipAsk
{
    private readonly bool[] _anyway = new bool[2];
    private long _room, _started;
    private bool _stays;

    // The answers are for one match. It is still the same one after the connection was lost.
    internal void Follow(long room, long started)
    {
        if (room == _room && started == _started) return;
        _room = room;
        _started = started;
        _anyway[0] = _anyway[1] = false;
        EndVisit();
    }

    internal void Anyway(SkipCost what)
    {
        _anyway[(int)what] = true;
        if (what == SkipCost.Shop) EndVisit();
    }

    internal bool AsksForMonster(bool asks, bool costs) => asks && costs && !_anyway[(int)SkipCost.Monster];

    // Whether the player is to be asked, and whether the shop stays open. Whoever has been asked and then buys something wants to be
    // there, so the shop is not closed on them afterwards.
    internal bool AsksForShop(bool asks, bool costs, out bool stays)
    {
        if (!asks || _anyway[(int)SkipCost.Shop])
        {
            EndVisit();
            stays = false;
            return false;
        }
        if (costs) _stays = true;
        stays = _stays;
        return stays && costs;
    }

    // The player has been asked during this visit.
    internal bool Asked => _stays;

    // The shop has been closed.
    internal void EndVisit()
    {
        _stays = false;
    }

    // What leaving costs with so many coins. Without a coin there is nothing to lose, and where nothing can be bought there is no way
    // around it, so that nobody needs to be asked. But whoever has been asked already, and then gave coins to a teammate, still has to
    // be told: the shop waits for them.
    internal static bool FeeMatters(int fee, int gold, ShopOffer offer, bool asked) =>
        fee > 0 && gold > 0 && (offer == null || !offer.Bought && (asked || offer.Prices.Count > 0 && gold >= offer.Cheapest));
}

/// <summary>
/// The slip at the left of the button of the game for leaving: what it costs, and a button of its own for doing it all the same. The
/// origin is the tip that points at the button of the game.
/// </summary>
internal struct SkipAskSlip
{
    internal const string MonsterAnyway = "本局照样放过", ShopAnyway = "本局照样离开";
    private const float Line = 3f, Edge = 1.4f, Slant = 9f, Gap = 3f, PadX = 13f, Tip = 14f, SignWide = 25f;
    private const int Hot = 0xFFDD85, YellowDots = 0xF0A51E;

    internal float Scale, Width, SayTall, ButtonTall;
    internal int SaySize, ButtonSize;
    internal float SayX, SayBaseline, ButtonX, ButtonBaseline, SignX;

    internal static string MonsterSays(string state) => "放过它会得到【" + state + "】";

    internal static string ShopSays(int fee) => "不买牌离开会扣 " + fee + " 星币";

    // On a phone the button is as tall as those of the game, for a thumb. With a mouse it can be smaller.
    internal static SkipAskSlip Sized(bool phone) => phone
        ? new SkipAskSlip { Scale = 1.15f, SaySize = 26, ButtonSize = 31, SayTall = 38f, ButtonTall = 74f }
        : new SkipAskSlip { Scale = 1f, SaySize = 22, ButtonSize = 24, SayTall = 36f, ButtonTall = 48f };

    // say, button: how wide the two texts are.
    internal void Place(float say, float button)
    {
        float pad = PadX * Scale, sign = SignWide * Scale;
        Width = Math.Max(sign + say, button) + 2f * pad + Slant * Scale;
        SignX = Left + pad + sign * .32f;
        SayX = Left + pad + sign + (Width - Slant * Scale - 2f * pad - sign - say) * .5f;
        SayBaseline = Top + SayTall * .5f + SaySize * .35f;
        ButtonX = Left + (Width - button) * .5f;
        ButtonBaseline = ButtonTop + ButtonTall * .5f + ButtonSize * .35f;
    }

    private float Rim => (Line + Edge) * Scale;
    private float Tall => SayTall + Gap * Scale + ButtonTall;
    private float Right => -Tip * Scale - Rim;
    private float Left => Right - Width;
    private float Top => -Tall * .5f;
    private float ButtonTop => Top + SayTall + Gap * Scale;

    // With everything around it.
    internal PanelBox Bounds
    {
        get
        {
            float rim = Rim + 2f, lean = Slant * Scale;
            return new PanelBox(Left - rim - lean, Top - rim, Width + 2f * rim + lean + Tip * Scale, Tall + 2f * rim);
        }
    }

    // On all of the paper. Nothing may be pressed through it by mistake.
    internal bool Covers(float x, float y)
    {
        float y0 = Top - Rim, y1 = Top + Tall + Rim;
        if (y < y0 || y > y1) return false;
        float lean = Slant * Scale / Tall, away = Rim * (float)Math.Sqrt(1f + lean * lean);
        float down = Tall * lean, more = Rim * lean;
        float t = (y - y0) / (y1 - y0);
        float x0 = Left - away + more, x2 = Right + away + more;
        float x6 = Left - down - away - more, x4 = Right - down + away - more;
        return x >= x0 + (x6 - x0) * t && x <= x2 + (x4 - x2) * t;
    }

    internal bool OnButton(float x, float y) => Covers(x, y) && y >= ButtonTop - Gap * .5f * Scale;

    // The corners of the part between two heights, clockwise from the upper left. Its sides lean like those of the other papers.
    private float[] Corners(float from, float to, float grow)
    {
        float lean = Slant * Scale / Tall, away = grow * (float)Math.Sqrt(1f + lean * lean);
        float up = (from - Top) * lean, down = (to - Top) * lean, more = grow * lean;
        return new[]
        {
            Left - up - away + more, from - grow, Right - up + away + more, from - grow,
            Right - down + away - more, to + grow, Left - down - away - more, to + grow
        };
    }

    internal void Draw(PanelMesh mesh, bool hot)
    {
        float bottom = Top + Tall, half = 11f * Scale, inside = Right - Slant * Scale;
        // The tip is under the paper, so that both have one outline.
        mesh.Wedge(inside, -half - Edge * Scale * 1.6f, 0f, 0f, inside, half + Edge * Scale * 1.6f, PanelInk.Edge);
        mesh.Rounded(Corners(Top, bottom, Rim), 0f, PanelInk.Edge);
        mesh.Wedge(inside, -half, -Edge * Scale * 1.8f, 0f, inside, half, PanelInk.Ink);
        mesh.Rounded(Corners(Top, bottom, Line * Scale), 0f, PanelInk.Ink);
        SpawnShape.Pane(mesh, Corners(Top, Top + SayTall, 0f), Scale, BadgePaper.White, BadgePaper.WhiteDots);
        SpawnShape.Pane(mesh, Corners(ButtonTop, bottom, 0f), Scale, hot ? Hot : PanelInk.Lit, YellowDots);
        Sign(mesh, SignX, Top + SayTall * .5f, SayTall / 36f);
    }

    // A red triangle with a stroke and a dot.
    private static void Sign(PanelMesh mesh, float x, float y, float scale)
    {
        float r = 10.5f * scale;
        mesh.Rounded(new[] { x, y - r, x + r, y + r * .78f, x - r, y + r * .78f }, 2f * scale, PanelInk.Attack);
        mesh.Stroke(x, y - r * .34f, x, y + r * .12f, 1.35f * scale, PanelInk.Edge);
        mesh.Disc(x, y + r * .58f, 1.45f * scale, PanelInk.Edge);
    }
}
