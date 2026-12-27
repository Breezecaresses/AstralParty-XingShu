using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>A mug of cocoa. When it is opened the cream comes up and lifts the figure. The mug itself is hard, so it is the cocoa that moves.</summary>
internal sealed class BallMug : BallLook
{
    private static readonly BallInks Inks = new BallInks(Common + " AFFFFFF aEAEAF7 eB9BDDC n7A4326 NA8653C SFFF3D6 zF3D09A qFFC2DA");

    private static readonly string[] Rim = { "...KKKKKKKKKKK...", ".KKAAAAAAAAAAAKK.", "KAAnnnnnnnnnnnAAK", "KAnnnnnnnnnnnnnAK" };
    private static readonly string[] Cup =
    {
        "KaaAAAAAAAAAAAAeKKKK.", "KAaaaaaaaaaaaaaeKAAeK", "KAaaaaaaaaaaaaaeKKKaK", "KAaaaaaaaaaaaaaeK.KaK", "KAaaaaaaaaaaaaeeKKKeK", ".KaeeeeeeeeeeeeKeeeK.", "..KKKKKKKKKKKKKKKKK..",
    };
    private static readonly string[] Band = { "1A1111111111123", "2A2222222222233", "333333333333334" };

    // The cocoa in front of the figure, from row 11 on: at rest, higher, and gone over to one side.
    private static readonly string[] Calm = { ".................", "KAnNNnnnnnnnNNnAK", "KAAAnnnnnnnnnAAeK" };
    private static readonly string[] High = { "KAAnNNnnnnnNNnAAK", "KAnnnnnnnnnnnnnAK", Calm[2] };
    private static readonly string[] SlopRight = { ".........nnnNNnAK", "KAeennNNnnnnnnnAK", "KAAAeennnnnnnnAeK" }, SlopLeft = { "KAnNNnnn.........", "KAnnnnnnnNNnneeAK", "KAAnnnnnnnneeAAeK" };

    // The cream, from a little of it to more than the mug can hold.
    private static readonly string[] Ooze = { "....SS....SSS....", "KAnSSSSnnSSSSSnAK", "KAAAzzznnnzzzAAeK" };
    private static readonly string[] Swell = { ".KKKK......KKKKK.", "KSSSSKKKKKKSSSSSK", "KSSSSSSSSSSSSSSSK", "KzzzzzzzzzzzzzzzK" };
    private static readonly string[] Lap = { "..KK........KKK..", ".KSSKK....KKSSSK.", "KSSSSSKKKKSSSSSSK", "KSSSSSSSSSSSSSSSK", "KzSSSzzSSSSSzzSzK", "KzzzzzzzzzzzzzzzK" };
    private static readonly string[] Dome = { Lap[0], Lap[1], Lap[2], Lap[3], Lap[3], Lap[4], Lap[5] };
    private static readonly string[] DomeDrip = { Lap[0], Lap[1], Lap[2], Lap[3], Lap[3], Lap[4], "KzzzzKKzzzzzKKzzK", "KKKKK..KKKKK..KKK" };
    private static readonly string[] Puffed = { Lap[0], Lap[1], Lap[2], Lap[3], Lap[4], "KzzzzKKzzzzzKKzzK", "KKzzK..KzzzK..KzK", "..KK....KKK....K." };
    private static readonly string[] LapLow = { Swell[0], Swell[1], Swell[2], Lap[4], Lap[5] };
    private static readonly string[] PuffedLow = { Swell[0], Swell[1], Swell[2], Lap[4], Puffed[5], Puffed[6], Puffed[7] };
    // By number: which one, which one under a number, and from which row on.
    private static readonly string[][] Creams = { Ooze, Swell, Lap, DomeDrip, Puffed }, CreamsFast = { Ooze, Swell, Lap, Dome, Lap };
    private static readonly int[] CreamAt = { 11, 10, 8, 7, 8 };

    private static readonly string[][] Hearts =
    {
        new[] { ".K.", "KPK", ".K." }, new[] { ".K.K.", "KPKPK", "KPPpK", ".KpK.", "..K.." }, new[] { ".KK.KK.", "KqPKPPK", "KPPPPPK", ".KPPpK.", "..KpK..", "...K..." },
    };
    private static readonly string[] SpillRight = { ".N.", "n.." }, SprayRight = { "..N", "N..", "...", ".n." }, SpillLeft = Turned(SpillRight), SprayLeft = Turned(SprayRight);
    private static readonly string[][] Steam = { null, new[] { ".w", "W." }, new[] { ".w", ".W", "W.", "W." }, new[] { "w.", "W.", ".W", ".w" }, new[] { ".w", "w." } };
    private static readonly int[] SteamAt = { 0, 7, 4, 2, 1 };

    // All steps in the order of how far it is open: the row of the figure, how far the mug is up, the cream, and an upper and
    // a lower heart with its place. -1 is none.
    private static readonly int[][] Steps =
    {
        new[] { 1, 0, -1, -1, 0, 0, -1, 0, 0 },
        new[] { 3, 0, -1, -1, 0, 0, -1, 0, 0 },
        new[] { 3, 1, 0, -1, 0, 0, -1, 0, 0 },
        new[] { 2, 0, 0, -1, 0, 0, -1, 0, 0 },
        new[] { 2, 0, 1, -1, 0, 0, -1, 0, 0 },
        new[] { 1, 0, 1, -1, 0, 0, -1, 0, 0 },
        new[] { 0, 0, 2, -1, 0, 0, -1, 0, 0 },
        new[] { 0, 0, 2, 1, 15, -2, 0, 17, 7 },
        new[] { -1, 0, 3, 1, 15, 4, -1, 0, 0 },
        new[] { 0, 0, 4, 2, 14, 0, 0, 17, 10 },
        new[] { 0, 0, 4, 2, 14, 1, 1, 16, 9 },
    };

    private static readonly int[] Sunk = { 0, 4, 8, 16 };

    internal BallMug() : base("mug", "马克杯")
    {
        Opening = new[] { 1, 2, 4, 6, 8, 9, 10 };
        Closing = new[] { 7, 5, 3, 0 };
        Hopping = new[] { 1, 2 };
        Idling = new[] { 1, 2, 3, 4, 0, 5, 5 };
        OpenStep = 62;
        CloseStep = 60;
        HopStep = 75;
        IdleStep = 140;
    }

    internal override void Draw(BallCells c, BallFigure f, BallPose p)
    {
        Inks.Wear(f);
        bool fast = !string.IsNullOrEmpty(p.Speed), docked = p.Dock != 0, down = p.Press != 0 || p.Land == 1;
        int[] step = Steps[p.Open];
        int cream = step[2], y = p.Carry != 0 ? -2 : p.Land == 2 ? -1 : -step[1], sits = step[0] + y + Sunk[p.Hide];
        if (down) sits += 2;
        if (p.Hop == 1 || p.Idle == 5 || p.Carry == 2) sits++;
        if (p.Hop == 2 || p.Land == 2) sits--;

        if (docked) c.Clip(0, -3, PeekParts, 24);
        if (p.Idle > 0 && p.Idle < 5) c.Grid(Steam[p.Idle], Inks, 17, SteamAt[p.Idle]);
        c.Grid(Rim, Inks, 0, 9 + y);
        c.Figure(f, p.Lean, sits, 0, 12 + y - sits);
        // Carried along, the cocoa stays behind. Held still, it goes from side to side.
        int slop = p.Carry == 0 ? 0 : p.Lean != 0 ? p.Lean : p.Carry == 1 ? 1 : -1;
        bool rises = down || p.Hop == 1 || p.Hide != 0 || p.Open == 1;
        c.Grid(slop > 0 ? SlopRight : slop < 0 ? SlopLeft : rises ? High : Calm, Inks, 0, 11 + y);
        c.Grid(Cup, Inks, 0, 14 + y);
        if (cream >= 0)
        {
            string[] rows = fast ? CreamsFast[cream] : Creams[cream];
            if (down && CreamAt[cream] == 8) c.Grid(rows == Lap ? LapLow : PuffedLow, Inks, 0, 9 + y);
            else c.Grid(rows, Inks, 0, CreamAt[cream] + y);
        }
        if (step[6] >= 0 && !docked) c.Grid(Hearts[step[6]], Inks, step[7], step[8] + y);
        if (!fast) c.Grid(Band, Inks, 1, 15 + y);
        if (cream < 0 && (p.Land != 0 || p.Carry == 2))
        {
            bool near = p.Land == 1;
            int at = (near ? 7 : 4) + y;
            if (p.Land != 0 || p.Lean > 0) c.Grid(near ? SpillRight : SprayRight, Inks, 17, at);
            if (p.Land != 0 || p.Lean < 0) c.Grid(near ? SpillLeft : SprayLeft, Inks, -3, at);
        }
        c.Clip();
        if (fast) c.Text(docked ? Bare(p.Speed) : p.Speed, p.Tick != 0 ? Inks['P'] : Inks['K'], 2, 14 + y);
        if (p.News != 0) c.Dot(docked ? 0 : 16, docked ? 0 : y);
        else if (step[3] >= 0) c.Grid(Hearts[step[3]], Inks, step[4], step[5] + y);
    }
}
