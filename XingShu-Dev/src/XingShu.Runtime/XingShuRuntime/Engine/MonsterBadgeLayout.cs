using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine;

// Where our own information goes on the native plate of a monster, in the units of that
// plate: the origin is its upper left corner, and its own height is 100.
//
//   above that   tape with what plugins write
//   y -39 .. 7   strip: the pixel head of the monster, which is taller than the strip, and its
//                number, then the stopwatch of the skill, the odds, the coins, and a yellow
//                triangle for those that strike back
//   y 14 .. 56   name and index. Behind them, on the line under the name, the slanted
//                paper: whom it goes for and how far that is, the steps left, the dice
//   y 57 .. 100  HP, and from there on nothing of ours: while the map is held or dragged,
//                the game moves the HP and puts attack, defense and movement beside it. A
//                locked HP has another line below, then come the buffs, and the monster
//
// What a monster is and has stands on the dark strip, where it goes stands on paper.
// Independent of Unity, so tests can check the numbers and draw the pictures.
internal static class BadgePlate
{
    internal const float Height = 100f;
    // The upper part ends with the line under the name, the lower one begins there.
    internal const float NameTop = 7f, Split = 56.5f;

    internal static PanelBox Union(PanelBox a, PanelBox b)
    {
        if (b.W <= 0f || b.H <= 0f) return a;
        if (a.W <= 0f || a.H <= 0f) return b;
        float x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new PanelBox(x, y, Math.Max(a.Right, b.Right) - x, Math.Max(a.Bottom, b.Bottom) - y);
    }

    // Whether that is a number at all. What is put anywhere else cannot be seen, and nothing in the
    // game says so.
    internal static bool Real(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}

// What there is on the strip.
internal struct BadgeValues
{
    // Whose strip it is: its pixel head, and the number it has among those of its kind.
    internal bool Head, Number;
    internal StripDial Dial;
    // How much of the ring is still ahead, which is all of it after a cast in this round.
    internal int Remaining, Rounds;
    internal bool Odds, Coins, Counter;
    // As the how manieth it acts, or 0, and whether it does so now or has done so.
    internal int Turn;
    internal bool Acts, Acted;

    internal static BadgeValues Of(MonsterBadgeModel model)
    {
        if (model.Turn > 0) return new BadgeValues { Head = !string.IsNullOrEmpty(model.Avatar), Turn = model.Turn, Acts = model.Acts, Acted = model.Acted };
        var values = new BadgeValues { Odds = !string.IsNullOrEmpty(model.Knockback), Coins = model.Coins.HasValue, Counter = model.Counter };
        values.Head = !string.IsNullOrEmpty(model.Avatar);
        // The game writes 0 for one it has not counted.
        values.Number = values.Head && !string.IsNullOrEmpty(model.Number) && model.Number != "0";
        int left = Math.Max(0, model.Remaining ?? 0);
        values.Rounds = Math.Max(1, Math.Max(model.Total, left));
        values.Remaining = left;
        switch (model.State)
        {
            case MonsterBadgeModel.CooldownState.Blocked:
                values.Dial = StripDial.Blocked;
                break;
            case MonsterBadgeModel.CooldownState.Ready:
                values.Dial = StripDial.Ready;
                break;
            case MonsterBadgeModel.CooldownState.Cooling:
                values.Dial = StripDial.Cooling;
                break;
            case MonsterBadgeModel.CooldownState.Full:
                values.Dial = StripDial.Cooling;
                values.Remaining = values.Rounds;
                break;
            default:
                // Without a reading there is no skill, and a wrong one is a question mark.
                if (model.Remaining.HasValue) values.Dial = StripDial.Unknown;
                break;
        }
        return values;
    }

    internal bool Any => Head || Dial != StripDial.None || Odds || Coins || Counter || Turn > 0;

    internal bool Same(BadgeValues other) => Head == other.Head && Number == other.Number &&
        Dial == other.Dial && Remaining == other.Remaining && Rounds == other.Rounds &&
        Odds == other.Odds && Coins == other.Coins && Counter == other.Counter &&
        Turn == other.Turn && Acts == other.Acts && Acted == other.Acted;
}

// The widths of its texts.
internal struct BadgeWidths
{
    internal float Number, Unit, Word, Whole, Tail, Coins;
    // Of the turn: before the number, the number, and after it.
    internal float Before, Turn, After;
}

// The strip over the name. It begins with whose it is: where several plates are on top of each
// other, all of them look alike, and the lines to their monsters cross. The skill has a round
// shape and the counterattack a pointed one, so both are known without reading.
internal sealed class BadgeStrip
{
    internal const float Edge = 2f, Line = 1f;
    // The index first. Of the odds: large digits, and a small tail with the decimals.
    internal const int IndexSize = 27, UnitSize = 16, WordSize = 16, WholeSize = 30, TailSize = 19, CoinsSize = 23;
    internal const float DialR = 18.5f;
    // Axis: as low as the native icon and the name allow.
    private const float Axis = -15f, Half = 15.5f, DialMiddle = 24f, Left = 23f, Gap = 12f, CoinSide = 24f;
    // The head: its left side, what it stands on, and how tall it may be. Far away it may be taller,
    // for there only the pixels of the screen count.
    private const float HeadLeft = 5f, HeadFoot = Axis + 16f, HeadMost = 53.5f, HeadFar = 92f;
    // The triangle, and how much of it is over the middle of the strip.
    internal const float CounterWide = 38f, CounterTall = 33f, CounterRise = 19f;

    // The turn is on a slanted piece of yellow paper, right behind the head. Pink is the one that acts.
    internal const int TurnSize = 34, TurnWordSize = 19;
    internal const float TurnSlant = 7f, TurnEdge = 5f, TurnLine = 3f;
    private const float TurnHalf = 16f, TurnPad = 7f, TurnNear = 2f;
    internal const int Waits = 0xFFC83D, WaitsDots = 0xE8A21C, Acts = 0xD81F68, ActsDots = 0x9F114B, Acted = 0xC9C4D6, ActedDots = 0xACA5BF;

    // The rounds in the stopwatch.
    internal static int DialSize(int length) => length > 1 ? 15 : 19;

    // One cell of the head is a whole number of pixels, and as large as there is room: about 3.
    // Those on the paper have 2. Whose plate this is comes before whom it goes for, so it is larger
    // from far away as well, where nobody would know a head with one pixel for each cell.
    internal static float Cells(float pixel)
    {
        float count = Math.Max(1f, (float)Math.Floor(HeadMost / BadgePaper.FaceCells / pixel)), next = (count + 1f) * pixel;
        return count * pixel < BadgePaper.Cells(pixel) + .001f && next * BadgePaper.FaceCells <= HeadFar ? next : count * pixel;
    }

    internal bool HasHead, HasDial, HasPlate, HasOdds, HasCoins, HasCounter, HasTurn;
    internal float Middle, IndexX, UnitX, DialX, WordX, WholeX, TailX, CoinsX, CounterX, BeforeX, TurnX, AfterX;
    // Turn: from its lower left corner to the upper right one.
    internal PanelBox Turn, Head, Plate, Coin, CounterIcon, Bounds;
    // What the pointer can rest on.
    internal PanelBox HeadCell, DialCell, OddsCell, CoinsCell, CounterCell, TurnCell;

    internal void Place(BadgeValues values, BadgeWidths widths, float pixel)
    {
        HasTurn = values.Turn > 0;
        HasHead = values.Head;
        HasDial = values.Dial != StripDial.None;
        HasOdds = values.Odds;
        HasCoins = values.Coins;
        HasCounter = values.Counter;
        // The triangle alone is a sign of its own. Next to the stopwatch it takes a bit of a plate
        // to hold the two together.
        HasPlate = HasOdds || HasCoins || HasCounter && HasDial || HasHead && (values.Number || HasDial || HasCounter);
        float left = Left, dial = DialMiddle, end = 0f;
        Head = default;
        if (HasHead)
        {
            float side = BadgePaper.FaceCells * Cells(pixel);
            Head = new PanelBox(PanelGrid.Snap(HeadLeft, pixel), PanelGrid.Snap(HeadFoot, pixel) - side, side, side);
            left = Head.Right + 5f;
            if (values.Number)
            {
                IndexX = left;
                UnitX = IndexX + widths.Number + 1.5f;
                left = UnitX + widths.Unit;
            }
            end = left;
            dial = left + 6f + DialR;
        }
        Turn = TurnCell = default;
        if (HasTurn)
        {
            PlaceTurn(widths, pixel);
            return;
        }
        DialX = dial;
        float from = HasHead ? Head.MiddleX : HasDial ? dial : left, x = HasDial ? dial + DialR + 6f : left + 12f;
        if (HasOdds)
        {
            WordX = x;
            WholeX = WordX + widths.Word + 4f;
            TailX = WholeX + widths.Whole;
            x = TailX + widths.Tail;
        }
        float coin = 0f;
        if (HasCoins)
        {
            if (HasOdds) x += Gap;
            coin = x;
            CoinsX = x + CoinSide + 3f;
            x = CoinsX + widths.Coins;
        }
        bool texts = HasOdds || HasCoins;
        if (HasCounter)
        {
            CounterX = texts ? x + 7f : HasDial ? dial + DialR + 3.6f : HasHead ? left + 6f : left;
            // Under the middle of the triangle, which is the right end.
            end = CounterX + CounterWide * .5f;
        }
        else end = texts ? x + 11f : HasDial ? dial + DialR : end + 11f;

        Plate = new PanelBox(from, Axis - Half, end - from, 2f * Half).Snap(pixel);
        Middle = Plate.MiddleY;
        Coin = new PanelBox(coin, Middle - CoinSide * .5f, CoinSide, CoinSide);
        CounterIcon = new PanelBox(CounterX + 7f, Middle - 9.5f, 24f, 24f);

        const float rim = Edge + Line;
        HeadCell = DialCell = OddsCell = CoinsCell = CounterCell = default;
        float top = Plate.Y - rim, height = Plate.H + 2f * rim;
        if (HasHead) HeadCell = BadgePlate.Union(Head.Grow(rim), values.Number ? new PanelBox(IndexX, top, left - IndexX, height) : default);
        // With the two buttons on its top.
        if (HasDial) DialCell = new PanelBox(DialX - DialR * 1.03f - rim, Middle - DialR * 1.08f - rim, 2f * (DialR * 1.03f + rim), DialR * 2.08f + 2f * rim);
        if (HasOdds) OddsCell = new PanelBox(WordX - 2f, top, TailX + widths.Tail - WordX + 4f, height);
        if (HasCoins) CoinsCell = new PanelBox(Coin.X - 2f, top, CoinsX + widths.Coins - Coin.X + 4f, height);
        if (HasCounter) CounterCell = new PanelBox(CounterX, Middle - CounterRise - rim, CounterWide + rim, CounterTall + 2f * rim);
        // As far as the round corners of the triangle go.
        PanelBox triangle = HasCounter ? new PanelBox(CounterX + 1.5f - rim, Middle - CounterRise - .5f, CounterWide - 3f + 2f * rim, CounterTall + 1.5f + rim) : default;
        Bounds = BadgePlate.Union(BadgePlate.Union(HasPlate ? Plate.Grow(rim) : default, BadgePlate.Union(HeadCell, DialCell)), BadgePlate.Union(CounterCell, triangle));
    }

    private void PlaceTurn(BadgeWidths widths, float pixel)
    {
        const float rim = Edge + Line;
        float x = PanelGrid.Snap(HasHead ? Head.Right + TurnEdge + TurnNear : Left, pixel);
        BeforeX = x + TurnPad;
        TurnX = BeforeX + widths.Before + 3f;
        AfterX = TurnX + widths.Turn + 3f;
        Turn = new PanelBox(x, Axis - TurnHalf, AfterX + widths.After + TurnPad - x, 2f * TurnHalf).Snap(pixel);
        Middle = Turn.MiddleY;
        Plate = Coin = CounterIcon = DialCell = OddsCell = CoinsCell = CounterCell = default;
        HeadCell = HasHead ? Head.Grow(rim) : default;
        TurnCell = Turn.Grow(TurnEdge);
        Bounds = BadgePlate.Union(HeadCell, TurnCell);
    }

    internal float Baseline(float size) => Middle + size * .379f;
    internal float WordBaseline => Middle + WordSize * .35f;
    // Where the head ends, with its rim. Nothing without one.
    internal float HeadEnd => HasHead ? Head.Right + Edge + Line : 0f;

    // "16.7%": what counts are the digits before the point.
    internal static void Split(string odds, out string whole, out string tail)
    {
        int at = 0;
        while (at < odds.Length && odds[at] >= '0' && odds[at] <= '9') at++;
        whole = odds.Substring(0, at);
        tail = odds.Substring(at);
    }

    // The color of the odds is up to the player. One that sinks into the plate gets an edge.
    internal static bool Sinks(int color) => (Light(color) + .05) / (Light(PanelInk.Plate) + .05) < 3.0;

    private static double Light(int color) =>
        .2126 * Linear(color >> 16 & 255) + .7152 * Linear(color >> 8 & 255) + .0722 * Linear(color & 255);

    private static double Linear(int channel)
    {
        double value = channel / 255.0;
        return value <= .03928 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
    }
}

// A piece of the paper: one tile with those who stand there, the steps, or the dice.
internal struct BadgePane
{
    internal float Left, Right;
    internal int Face, Dots;
}

internal enum BadgePaneKind { Target, Me, Steps, Dice }

// The texts on the paper, and how wide they are.
internal struct BadgeSteps
{
    // Behind the faces: how many tiles away.
    internal string Distance;
    // On its way: "剩 7 /10", "剩 3 步", "10 步", or a word alone.
    internal string Word, Number, Rest;
    // Whether the rest is "步" and not digits.
    internal bool RestIsWord;

    internal static BadgeSteps Of(MonsterRouteHint hint, MonsterWalk walk)
    {
        var steps = new BadgeSteps();
        // Only for a single tile. There is no distance to several of them.
        if (hint.Range.Length > 0) steps.Distance = hint.Distance.ToString();
        if (!walk.Walks) return steps;
        if (walk.Left > 0)
        {
            steps.Word = "剩";
            steps.Number = walk.Left.ToString();
            steps.RestIsWord = walk.Total < walk.Left;
            steps.Rest = steps.RestIsWord ? "步" : "/" + walk.Total;
        }
        else if (walk.Total > 0)
        {
            steps.Number = walk.Total.ToString();
            steps.Rest = "步";
            steps.RestIsWord = true;
        }
        else steps.Word = "移动中";
        return steps;
    }
}

// The slanted paper behind the name. A walking monster changes the numbers with every step,
// so they have room for the widest digits: nothing else moves then, or has to be drawn.
internal sealed class BadgePaper
{
    internal const float Top = 21f, Bottom = 53f, Slant = 8f, Line = 3f;
    internal const float Baseline = 48.5f, WordBaseline = 48f, FaceBottom = 49f;
    internal const int NumberSize = 32, WordSize = 17, RestSize = 18;
    // In cells of the pixel heads: how much wider a group gets with each of them.
    internal const int FaceCells = 16, FaceStep = 13;
    internal const float InkRim = 5f, PaneRim = 2f;
    internal const float Die = 21f, DieStep = 27f, DieTop = Top + 5.5f, DieRim = 2f;
    // More of them would only make the paper longer: the sum is on it as well.
    internal const int MostDice = 4;
    private const float Pad = 6f;

    internal const int White = 0xFFFFFF, WhiteDots = 0xCFC8DF, Red = 0xF0323C, RedDots = 0xBE1F2C, Green = 0xB9EC5C, GreenDots = 0x93CB40;

    internal readonly List<BadgePane> Panes = new List<BadgePane>(6);
    internal readonly List<BadgePaneKind> Kinds = new List<BadgePaneKind>(6);
    // The left edges of the heads in the order they are drawn, whose they are, and the color
    // of the paper under them.
    internal readonly List<float> Faces = new List<float>(4);
    internal readonly List<int> Who = new List<int>(4), FaceInks = new List<int>(4);
    internal readonly List<float> Dice = new List<float>(MostDice);
    internal float FaceSide, FaceTop, DistanceX, DistanceRoom, UnitX, WordX, NumberX, NumberRoom, RestX;
    // The ink of the distance: white on red.
    internal int DistanceInk;
    internal PanelBox Bounds;

    internal bool Any => Panes.Count > 0;

    // One cell of a pixel head is a whole number of pixels: about 2, so the head is as tall
    // as the paper.
    internal static float Cells(float pixel) => Math.Max(1f, (float)Math.Round(2f / pixel)) * pixel;

    // start: where the index or the name ends. digit: the widest digit. unit, word, rest: the
    // widths of the small texts.
    internal void Place(MonsterRouteHint hint, bool showsHint, MonsterWalk walk, BadgeSteps steps, float start, float cell, float pixel,
        float digit, float unit, float word, float rest)
    {
        Panes.Clear();
        Kinds.Clear();
        Faces.Clear();
        Who.Clear();
        FaceInks.Clear();
        Dice.Clear();
        Bounds = default;
        FaceSide = FaceCells * cell;
        FaceTop = PanelGrid.Snap(FaceBottom, pixel) - FaceSide;
        float x = PanelGrid.Snap(start, pixel);
        if (showsHint)
        {
            // Whoever sees "this one comes for me" has to do something about it: that comes first.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int from = 0, to; from < hint.Count; from = to)
                {
                    bool me = hint[from].Me;
                    for (to = from + 1; to < hint.Count && !hint.StartsGroup(to); to++) me |= hint[to].Me;
                    if (me != (pass == 0)) continue;
                    int face = me ? Red : White;
                    float left = x;
                    x = PanelGrid.Snap(x + Pad, pixel);
                    for (int i = from; i < to; i++)
                    {
                        Faces.Add(x);
                        Who.Add(i);
                        FaceInks.Add(face);
                        x += i + 1 < to ? FaceStep * cell : FaceSide;
                    }
                    if (string.IsNullOrEmpty(steps.Distance)) x += 3f;
                    else
                    {
                        DistanceInk = me ? White : PanelInk.Ink;
                        DistanceX = x + 4f;
                        DistanceRoom = steps.Distance.Length * digit;
                        UnitX = DistanceX + DistanceRoom + 1.5f;
                        x = UnitX + unit + 3f;
                    }
                    x = Add(left, x, me ? BadgePaneKind.Me : BadgePaneKind.Target, face, me ? RedDots : WhiteDots, pixel);
                }
            }
        }
        if (walk.Walks)
        {
            float left = x;
            WordX = x + Pad + 1f;
            x = WordX + word;
            if (!string.IsNullOrEmpty(steps.Number))
            {
                NumberX = word > 0f ? x + 2f : x;
                NumberRoom = steps.Number.Length * digit;
                RestX = NumberX + NumberRoom + 1.5f;
                x = RestX + rest;
            }
            x = Add(left, x + 3f, BadgePaneKind.Steps, Green, GreenDots, pixel);
            int dice = walk.Dice?.Length ?? 0;
            if (dice > 0 && dice <= MostDice)
            {
                left = x;
                x += Pad + 2f;
                for (int i = 0; i < dice; i++) Dice.Add(PanelGrid.Snap(x + i * DieStep, pixel));
                Add(left, x + dice * DieStep - 2f, BadgePaneKind.Dice, White, WhiteDots, pixel);
            }
        }
        if (!Any) return;
        float over = Math.Max(Line, InkRim);
        float upper = Faces.Count > 0 ? FaceTop - InkRim : Top - Line;
        float leftmost = Panes[0].Left - Line;
        Bounds = new PanelBox(leftmost - 1f, Math.Min(upper, Top - Line) - 1f,
            Panes[Panes.Count - 1].Right + Slant + over - leftmost + 2f, 0f);
        Bounds.H = Bottom + Line + 1f - Bounds.Y;
    }

    private float Add(float left, float right, BadgePaneKind kind, int face, int dots, float pixel)
    {
        right = PanelGrid.Snap(right, pixel);
        Panes.Add(new BadgePane { Left = left, Right = right, Face = face, Dots = dots });
        Kinds.Add(kind);
        return right + PanelGrid.Thick(Line, pixel);
    }

    // What the pointer can rest on.
    internal PanelBox Cell(int pane) =>
        new PanelBox(Panes[pane].Left + Slant * .5f, Faces.Count > 0 ? FaceTop : Top, Panes[pane].Right - Panes[pane].Left, Bottom - (Faces.Count > 0 ? FaceTop : Top));

    // Whether everything on the paper stays where it is, so that only texts have to change.
    internal static bool SameShape(BadgeSteps a, BadgeSteps b) =>
        Length(a.Distance) == Length(b.Distance) && a.Word == b.Word && Length(a.Number) == Length(b.Number) && a.Rest == b.Rest;

    private static int Length(string text) => text?.Length ?? 0;
}

// What plugins write about a monster, on a piece of torn tape over everything else.
internal static class BadgeTape
{
    // Foot: its lower edge over the name, and over the strip.
    internal const float X = 46f, Foot = 5f, FootOverStrip = -41f, LineHeight = 26f, Pad = 11f, First = 15.5f;
    internal const int FontSize = 21, TeethPerLine = 3, Face = 0x4A4460;

    // head: where the pixel head on the strip ends. It is taller than the strip, so the tape
    // begins behind it.
    internal static PanelBox Place(float textWidth, int lines, bool strip, float head) =>
        new PanelBox(Math.Max(X, head > 0f ? head + 5f : 0f), (strip ? FootOverStrip : Foot) - Tall(lines), textWidth + 2f * Pad, Tall(lines));

    internal static float Tall(int lines) => Math.Max(1, lines) * LineHeight + 5f;
}

internal enum BadgeNoteKind { Step, Last, Pursuit }

// On a tile that a monster is about to reach: the how manieth step that is, and a word where it
// stops. The same paper as on its plate, but smaller.
internal struct BadgeNote
{
    internal const float Tall = 26f, Slant = 7f, Line = 3f, Pad = 6f, Gap = 3f;
    internal const int NumberSize = 25, WordSize = 17;

    // From the middle of the note. The width is the one of its middle line.
    internal float Width, NumberX, NumberBaseline, WordX, WordBaseline;

    internal static string Word(BadgeNoteKind kind) => kind == BadgeNoteKind.Pursuit ? "追" : kind == BadgeNoteKind.Last ? "终" : "";

    // number, word: how wide they are in their sizes, and nothing for a word that is not there.
    internal static BadgeNote Place(float number, float word, float scale)
    {
        float inside = number + (word > 0f ? Gap * scale + word : 0f);
        var note = new BadgeNote { Width = Math.Max(inside + 2f * Pad * scale, Tall * scale) };
        note.NumberX = -inside * .5f;
        note.WordX = note.NumberX + number + Gap * scale;
        note.NumberBaseline = NumberSize * scale * .379f;
        note.WordBaseline = note.NumberBaseline - .5f * scale;
        return note;
    }
}

// How everything is drawn.
internal static class BadgeDraw
{
    // faded: the game makes a plate half transparent where a direction is to be chosen under
    // it. What lies below something else would shine through then, so it is left out.
    internal static void Strip(PanelMesh mesh, BadgeStrip at, BadgeValues values, bool faded)
    {
        if (at.HasTurn)
        {
            Turn(mesh, at.Turn, values, faded);
            return;
        }
        if (!faded)
        {
            Silhouette(mesh, at, BadgeStrip.Edge + BadgeStrip.Line, PanelInk.Contour);
            Silhouette(mesh, at, BadgeStrip.Edge, PanelInk.Edge);
        }
        // Twice then: the texts need something to stand out from. Its end would show through the
        // head, so it begins beside it.
        PanelBox plate = at.Plate;
        if (faded && at.HasHead) plate = new PanelBox(at.Head.Right, plate.Y, plate.Right - at.Head.Right, plate.H);
        for (int i = faded ? 2 : 1; at.HasPlate && i > 0; i--) mesh.RoundRect(plate, plate.H * .5f, PanelInk.Plate);
        if (at.HasDial) mesh.Dial(at.DialX, at.Middle, BadgeStrip.DialR, values.Dial, values.Remaining, values.Rounds);
        if (!at.HasCounter) return;
        Triangle(mesh, at, 0f, PanelInk.Ink);
        Triangle(mesh, at, -2.6f, PanelInk.Lit);
    }

    private static void Turn(PanelMesh mesh, PanelBox at, BadgeValues values, bool faded)
    {
        const float slant = BadgeStrip.TurnSlant;
        float[] corners = { at.X + slant, at.Y, at.Right, at.Y, at.Right - slant, at.Bottom, at.X, at.Bottom };
        if (!faded)
        {
            mesh.Rounded(corners, BadgeStrip.TurnEdge, PanelInk.Edge);
            mesh.Rounded(corners, BadgeStrip.TurnLine, PanelInk.Ink);
        }
        for (int i = faded ? 2 : 1; i > 0; i--) mesh.Rounded(corners, 0f, values.Acts ? BadgeStrip.Acts : values.Acted ? BadgeStrip.Acted : BadgeStrip.Waits);
        Dots(mesh, at.X, at.Right - slant, at.Y, at.Bottom, slant, 2, values.Acts ? BadgeStrip.ActsDots : values.Acted ? BadgeStrip.ActedDots : BadgeStrip.WaitsDots);
    }

    private static void Silhouette(PanelMesh mesh, BadgeStrip at, float grow, int color)
    {
        if (at.HasPlate) mesh.RoundRect(at.Plate.Grow(grow), at.Plate.H * .5f + grow, color);
        if (at.HasDial)
        {
            mesh.Disc(at.DialX, at.Middle, BadgeStrip.DialR + grow, color);
            mesh.Buttons(at.DialX, at.Middle, BadgeStrip.DialR, grow, color);
        }
        if (at.HasCounter) Triangle(mesh, at, grow, color);
    }

    // The three corners are circles, and the rest is what lies between them.
    private static void Triangle(PanelMesh mesh, BadgeStrip at, float grow, int color)
    {
        const float corner = 5f, wide = BadgeStrip.CounterWide, tall = BadgeStrip.CounterTall;
        float top = at.Middle - BadgeStrip.CounterRise, middle = at.CounterX + wide * .5f, heart = top + tall * .64f;
        float[] points = { middle, top, at.CounterX + wide, top + tall, at.CounterX, top + tall };
        for (int i = 0; i < 6; i += 2)
        {
            float dx = points[i] - middle, dy = points[i + 1] - heart, far = (float)Math.Sqrt(dx * dx + dy * dy);
            float share = (far - corner * 1.55f) / far;
            points[i] = middle + dx * share;
            points[i + 1] = heart + dy * share;
        }
        mesh.Rounded(points, corner + grow, color);
    }

    // Everything on the paper but the heads and the texts. dice: what they show.
    internal static void Paper(PanelMesh mesh, BadgePaper at, int[] dice, bool faded)
    {
        if (!at.Any) return;
        const float top = BadgePaper.Top, bottom = BadgePaper.Bottom, slant = BadgePaper.Slant;
        float from = at.Panes[0].Left, to = at.Panes[at.Panes.Count - 1].Right;
        if (!faded) mesh.Rounded(new[] { from + slant, top, to + slant, top, to, bottom, from, bottom }, BadgePaper.Line, PanelInk.Ink);
        foreach (BadgePane pane in at.Panes)
        {
            // Twice for the same reason as the plate of the strip.
            var corners = new[] { pane.Left + slant, top, pane.Right + slant, top, pane.Right, bottom, pane.Left, bottom };
            for (int i = faded ? 2 : 1; i > 0; i--) mesh.Rounded(corners, 0f, pane.Face);
            Dots(mesh, Math.Max(pane.Left, pane.Right - DotsWide), pane.Right, top, bottom, slant, 3, pane.Dots);
        }
        for (int i = 0; i < at.Dice.Count; i++) Die(mesh, at.Dice[i], dice[i]);
    }

    private const float DotsWide = 66f;

    // Printed dots that fade out upwards, along the lower edge of a pane. Only those that are
    // whole: the next pane has a color of its own. left, right: where its lower corners are.
    private static void Dots(PanelMesh mesh, float left, float right, float top, float bottom, float slant, int lines, int color)
    {
        const float step = 6.4f;
        for (int line = 0; line < lines; line++)
        {
            float radius = 2.3f * (1f - line * .2f), y = bottom - 3f - line * step * .5f;
            float lean = (bottom - y) / (bottom - top) * slant;
            float to = right + lean - radius - .4f, from = left + lean + radius + .4f;
            for (float x = to - line % 2 * step * .5f; x > from; x -= step) mesh.Dot(x, y, radius, color);
        }
    }

    // A note on the board, around its middle.
    internal static void Note(PanelMesh mesh, float width, BadgeNoteKind kind, float scale)
    {
        float half = width * .5f, low = BadgeNote.Tall * .5f * scale, lean = BadgeNote.Slant * .5f * scale;
        float[] corners = { -half + lean, -low, half + lean, -low, half - lean, low, -half - lean, low };
        mesh.Rounded(corners, BadgeNote.Line * scale, PanelInk.Ink);
        mesh.Rounded(corners, 0f, kind == BadgeNoteKind.Pursuit ? BadgePaper.Red : kind == BadgeNoteKind.Last ? BadgePaper.Green : BadgePaper.White);
        Dots(mesh, -half - lean, half - lean, -low, low, 2f * lean, 2,
            kind == BadgeNoteKind.Pursuit ? BadgePaper.RedDots : kind == BadgeNoteKind.Last ? BadgePaper.GreenDots : BadgePaper.WhiteDots);
    }

    private static void Die(PanelMesh mesh, float x, int value)
    {
        const float size = BadgePaper.Die, corner = size * .22f, away = size * .27f, radius = size * .11f;
        var box = new PanelBox(x, BadgePaper.DieTop, size, size);
        mesh.RoundRect(box.Grow(BadgePaper.DieRim), corner + BadgePaper.DieRim, PanelInk.Ink);
        mesh.RoundRect(box, corner, BadgePaper.White);
        if (!HasPips(value)) return;
        if (value % 2 == 1) mesh.Disc(box.MiddleX, box.MiddleY, radius, PanelInk.Ink);
        for (int side = -1; side <= 1; side += 2)
        {
            if (value > 1) mesh.Disc(box.MiddleX + side * away, box.MiddleY + side * away, radius, PanelInk.Ink);
            if (value > 3) mesh.Disc(box.MiddleX - side * away, box.MiddleY + side * away, radius, PanelInk.Ink);
            if (value == 6) mesh.Disc(box.MiddleX + side * away, box.MiddleY, radius, PanelInk.Ink);
        }
    }

    // A value that no die has is written on it.
    internal static bool HasPips(int value) => value >= 1 && value <= 6;

    // A pixel head, with its upper left cell in the origin. ink: the color of every cell, -1
    // where nothing is. All edges lie between two pixels.
    internal static void Head(PanelMesh mesh, int[] ink, float cell)
    {
        const int size = BadgePaper.FaceCells;
        for (int row = 0; row < size; row++)
        {
            for (int from = 0, to; from < size; from = to)
            {
                int color = ink[row * size + from];
                for (to = from + 1; to < size && ink[row * size + to] == color; to++) { }
                if (color >= 0) mesh.RoundRect(new PanelBox(from * cell, row * cell, (to - from) * cell, cell), 0f, color);
            }
        }
    }

    // For a head that never comes: somebody, but nobody in particular.
    internal static int[] Nobody()
    {
        const int size = BadgePaper.FaceCells;
        var ink = new int[size * size];
        for (int i = 0; i < ink.Length; i++)
        {
            float x = i % size + .5f - size * .5f, head = i / size + .5f - 5.6f, body = i / size + .5f - 15.6f;
            bool solid = x * x + head * head < 4.4f * 4.4f || x * x / (6.8f * 6.8f) + body * body / (5.2f * 5.2f) < 1f;
            ink[i] = solid ? 0x8E889E : -1;
        }
        return ink;
    }

    // Everything within grow of it. The corners are round, in steps of one pixel, but not so
    // round that a gap of one cell leaves a notch.
    internal static void HeadRim(PanelMesh mesh, int[] ink, float cell, float grow, int color)
    {
        const int size = BadgePaper.FaceCells;
        float pixel = mesh.Pixel;
        int reach = Math.Max(1, (int)Math.Round(grow / pixel)), half = ((int)Math.Round(cell / pixel) + 1) / 2;
        float round = Math.Max((reach + .3f) * (reach + .3f), reach * reach + half * half);
        for (int row = 0; row < size; row++)
        {
            for (int from = 0, to; from < size; from = to)
            {
                bool solid = ink[row * size + from] >= 0;
                for (to = from + 1; to < size && ink[row * size + to] >= 0 == solid; to++) { }
                if (!solid) continue;
                for (int across = reach, last = -1; across > 0; across--)
                {
                    int along = Math.Min(reach, (int)Math.Sqrt(round - across * across));
                    if (along == last) continue;
                    last = along;
                    mesh.RoundRect(new PanelBox(from * cell - across * pixel, row * cell - along * pixel,
                        (to - from) * cell + 2 * across * pixel, cell + 2 * along * pixel), 0f, color);
                }
            }
        }
    }
}

// What the game does to a plate in a frame: it lets it slide towards its monster, and then
// pushes apart those that are too close to each other, all the way at once. We leave the sliding
// alone. A push is taken back, and the plate goes to its new place at a pace the eye can follow:
// when two monsters pass each other, their plates would jump otherwise.
internal struct BadgePush
{
    // How far above its monster the game puts a plate, or rather its middle.
    internal const float Rise = 200f;
    // The share of its way that a plate goes in a frame is this times the length of the frame.
    private const float Speed = 35f;
    // No monster goes as far as that in a frame. The map looks at something else, or at least
    // from another camera, and everything has to find its place again.
    private const float Jump = 110f;
    // A notch of the wheel makes it a seventh bigger or smaller. More at once is another camera
    // as well, however little the monsters move with it.
    private const float Cut = .2f;
    private const float Settling = .12f;

    private float _home, _lag, _push, _age, _zoom;

    // For a moment after it has appeared a plate stands where it is told to, without a way there.
    internal bool Settles => _age < Settling;

    // The free camera puts the plates in their places at once while the map is smaller.
    internal static bool Slides(float zoom) => zoom >= .999f;

    // y: where the plate is. away: how far down from there its place over the monster is, give or
    // take a constant. Both in the units of what the plates lie on. zoom: how large the map is, 1
    // without the free camera. Not the size of the plate, which stops where it can still be read. Tells how much farther down than in the last frame it has been pushed.
    internal float Step(float y, float away, float zoom, bool fresh, float seconds)
    {
        float home = y + away, before = _push;
        if (fresh || Math.Abs(home - _home) > Jump || Math.Abs(zoom / _zoom - 1f) > Cut) _lag = _age = 0f;
        // Where it would be now if nobody had ever pushed it.
        else _lag = Slides(zoom) ? (_lag - (home - _home)) * (1f - Math.Min(1f, seconds * Speed)) : 0f;
        _home = home;
        _zoom = zoom;
        _push = -away - _lag;
        _age += seconds;
        return Settles ? 0f : _push - before;
    }
}

// Keeps the plates off each other. The game does so as well, but in a single pass over all
// pairs and only for the height its own part has. We never tell it about the difference: it
// moves its plates towards their places in every frame, and both would push forever.
internal sealed class BadgeSpread
{
    // A plate in two parts, because the lower one is often much shorter than the upper one.
    // All of it in units of the screen.
    private struct Plate
    {
        internal int Index;
        internal float Order, Y, Down, Up, Room, Low;
        internal PanelBox Upper, Lower;
    }

    // More than between the lines of one plate, or the HP seems to belong to the strip below it.
    private const float Gap = 8f;

    // From above to below.
    private readonly List<Plate> _plates = new List<Plate>(16);
    private readonly List<(int Above, int Below, float Need)> _pairs = new List<(int, int, float)>(32);
    private readonly List<float> _moves = new List<float>(16);

    internal int Count => _plates.Count;
    // How far down each of them has to go, in the order they were added.
    internal float this[int index] => _moves[index];

    internal void Clear()
    {
        _plates.Clear();
        _moves.Clear();
    }

    // line: the height it is at. upper, lower: where its two parts are now. room: how far up it
    // can go, and with less than nothing it has to come down. moved: where it went in the last
    // frame, which settles who is above whom while two of them are at the same height. low: how
    // far down it can go.
    internal void Add(float line, PanelBox upper, PanelBox lower, float room, float moved, float low = float.MaxValue)
    {
        var plate = new Plate { Index = _plates.Count, Order = line + .25f * moved, Y = Math.Max(0f, -room), Room = room, Low = low, Upper = upper, Lower = lower };
        int at = _plates.Count;
        while (at > 0 && _plates[at - 1].Order > plate.Order) at--;
        _plates.Insert(at, plate);
        _moves.Add(plate.Y);
    }

    // A plate in one part, that is not pushed over the upper edge of the screen or the floor. One
    // that is below the floor on its own stays there.
    internal void Add(PanelBox plate, float floor) =>
        Add(plate.MiddleY, plate, default, plate.Y - 4f, 0f, Math.Max(0f, floor - plate.Bottom));

    internal void Solve()
    {
        _pairs.Clear();
        bool quiet = true;
        // Whoever is lower comes later, so a single way through the pairs settles all of them.
        for (int below = 1; below < _plates.Count; below++)
        {
            for (int above = 0; above < below; above++)
            {
                float need = Need(_plates[above], _plates[below]);
                if (need == float.MinValue) continue;
                _pairs.Add((above, below, need));
                quiet &= _plates[below].Y - _plates[above].Y >= need;
            }
        }
        if (quiet) return;
        for (int i = 0; i < _plates.Count; i++)
        {
            Plate plate = _plates[i];
            plate.Down = plate.Up = plate.Y;
            _plates[i] = plate;
        }
        // Once only the lower ones make room, once only the upper ones. Both are apart then, and
        // so is what lies in the middle: there each of them does half of it.
        for (int i = 0; i < _pairs.Count; i++)
        {
            var pair = _pairs[i];
            float least = _plates[pair.Above].Down + pair.Need;
            Plate plate = _plates[pair.Below];
            if (plate.Down >= least) continue;
            plate.Down = least;
            _plates[pair.Below] = plate;
        }
        for (int i = _pairs.Count - 1; i >= 0; i--)
        {
            var pair = _pairs[i];
            float most = _plates[pair.Below].Up - pair.Need;
            Plate plate = _plates[pair.Above];
            if (plate.Up <= most) continue;
            plate.Up = most;
            _plates[pair.Above] = plate;
        }
        bool top = false;
        for (int i = 0; i < _plates.Count; i++)
        {
            Plate plate = _plates[i];
            plate.Y = (plate.Down + plate.Up) * .5f;
            if (plate.Y < -plate.Room)
            {
                plate.Y = -plate.Room;
                top = true;
            }
            _plates[i] = plate;
        }
        // At the top of the screen there is no room, so the others have to go down.
        for (int i = 0; top && i < _pairs.Count; i++)
        {
            var pair = _pairs[i];
            Plate plate = _plates[pair.Below];
            plate.Y = Math.Max(plate.Y, _plates[pair.Above].Y + pair.Need);
            _plates[pair.Below] = plate;
        }
        // The same at its bottom, where the others have to go up. If there is no room for all of
        // them, they are rather on top of each other than out of sight.
        bool bottom = false;
        for (int i = 0; i < _plates.Count; i++)
        {
            Plate plate = _plates[i];
            if (plate.Y <= plate.Low) continue;
            plate.Y = plate.Low;
            _plates[i] = plate;
            bottom = true;
        }
        for (int i = _pairs.Count - 1; bottom && i >= 0; i--)
        {
            var pair = _pairs[i];
            Plate plate = _plates[pair.Above];
            plate.Y = Math.Min(plate.Y, Math.Max(-plate.Room, _plates[pair.Below].Y - pair.Need));
            _plates[pair.Above] = plate;
        }
        for (int i = 0; i < _plates.Count; i++) _moves[_plates[i].Index] = _plates[i].Y;
    }

    // How far the second one has to be moved against the first one to be below it. Nothing if
    // no part of the one is above a part of the other.
    private static float Need(Plate above, Plate below)
    {
        float need = float.MinValue;
        Over(above.Upper, below.Upper, ref need);
        Over(above.Upper, below.Lower, ref need);
        Over(above.Lower, below.Upper, ref need);
        Over(above.Lower, below.Lower, ref need);
        return need;
    }

    private static void Over(PanelBox a, PanelBox b, ref float need)
    {
        if (a.W > 0f && b.W > 0f && a.X < b.Right && a.Right > b.X) need = Math.Max(need, a.Bottom - b.Y + Gap);
    }
}

// The game draws its texts pixel by pixel, and they get blurred between two of them. So a plate
// stands on a whole one, and stays there until it is off by more than this, or it would tremble.
internal struct BadgePixel
{
    private const float Slack = .75f;

    private float _at;
    // Not a number that is none for "nowhere yet": the interpreter of the game can take "less than"
    // for true with that.
    private bool _known;

    internal float Nearest(float at)
    {
        if (!_known || Math.Abs(at - _at) >= Slack) _at = (float)Math.Round(at);
        _known = true;
        return _at;
    }
}

// One plate: where the game has put it in this frame, and where it goes from there.
internal sealed class BadgeStand
{
    // Its upper left corner on the screen, and how many pixels one of its units has.
    internal float X, Y, ScaleX, ScaleY;
    // In the units of what the plates lie on: how far down it is, how far down from there its place
    // over the monster is, its size, and how large the map is. See BadgePush.
    internal float Line, Away, Size, Zoom = 1f;
    // What is above the line under the name and what is below it, in the units of the plate.
    internal PanelBox Upper, Lower;
    // It has not been there in the last frame.
    internal bool Fresh;

    // How far it is kept away from the edge of the screen, in pixels. How far down it is, and is
    // to go, in units of the screen. How wide it is for the eye, in its own units.
    private float _aside, _down, _goal, _wide;
    // How far down it has to be, and may be, to be on the screen.
    private float _least, _most;
    private BadgePush _push;
    private BadgePixel _column, _row;
    private bool _lost;

    // How far it has to be moved, in pixels.
    internal float ByX { get; private set; }
    internal float ByY { get; private set; }

    internal bool Moves => Math.Abs(ByX) > .01f || Math.Abs(ByY) > .01f;

    // Where something on it is on the screen, once it has been moved.
    internal PlateBox InPixels(PanelBox box) =>
        new PlateBox(X + ByX + box.X * ScaleX, Y + ByY + box.Y * ScaleY, box.W * ScaleX, box.H * ScaleY);

    private PanelBox InUnits(PanelBox box, float unit) =>
        new PanelBox((X + _aside + box.X * ScaleX) * unit, (Y + box.Y * ScaleY) * unit, box.W * ScaleX * unit, box.H * ScaleY * unit);

    private static float Toward(float from, float to, bool atOnce, float ease) =>
        atOnce || Math.Abs(to - from) < .4f ? to : from + (to - from) * ease;

    internal void Ask(BadgeSpread spread, MonsterBadgePlacement screen, bool ours, float unit, float floor, float seconds, float ease)
    {
        // If any of it is no number, it has no place, and must not take its neighbours along.
        _lost = !BadgePlate.Real(X + Y + ScaleX + ScaleY + Line + Away + Size + Zoom + Upper.Right + Upper.Bottom + Lower.Right + Lower.Bottom);
        float pushed = _lost ? 0f : _push.Step(Line, Away, Zoom, Fresh, seconds);
        if (_lost || !ours)
        {
            _aside = 0f;
            spread.Add(0f, default, default, 0f, 0f);
            return;
        }
        _down -= pushed * ScaleY * unit / Size;
        // Eased where the text grows, and not when the camera moves: it would lag behind.
        _wide = Toward(_wide, Math.Max(Upper.Right, Lower.Right), Fresh, ease);
        _aside = screen.KeepInView(new PlateBox(X, Y + Upper.Y * ScaleY, _wide * ScaleX, (Lower.Bottom - Upper.Y) * ScaleY));
        PanelBox upper = InUnits(Upper, unit), lower = InUnits(Lower, unit);
        // Of two at the same height the game pushes the later one up, and the free camera
        // the first one. With another opinion of ours the plates would have to cross.
        // Not below the screen, unless the game itself has put it there.
        _least = 4f - upper.Y;
        _most = Math.Max(0f, floor - lower.Bottom);
        spread.Add(lower.Y - (BadgePush.Slides(Zoom) ? .11f * spread.Count : 0f), upper, lower, -_least, _goal, _most);
    }

    // goal: how far down. Tells whether there is such a place.
    internal bool Take(float goal, bool ours, float unit, float ease)
    {
        _goal = goal;
        _down = Toward(_down, _goal, Fresh || _push.Settles, ease);
        // The map can be faster than that, and must not push it over the edge meanwhile.
        if (ours) _down = Math.Max(Math.Min(_down, Math.Max(_goal, _most)), Math.Min(_goal, _least));
        ByX = _aside;
        ByY = _down / unit;
        if (ours && Math.Abs(ScaleX * unit - 1f) < .01f)
        {
            ByX = _column.Nearest(X + ByX) - X;
            ByY = _row.Nearest(Y + ByY) - Y;
        }
        // What is written down for the next frame counts as well, or it would never come back.
        if (!_lost && BadgePlate.Real(ByX + ByY + _down + _wide)) return true;
        Forget();
        return false;
    }

    // It stays where the game has put it, and starts anew in the next frame.
    internal void Forget()
    {
        _aside = _down = _goal = _wide = ByX = ByY = 0f;
        _push = default;
        _column = _row = default;
    }
}

// All plates of a frame. Makes room for what stands on them: everything stays where the game puts
// it as long as it does not cover its neighbour or hang over the edge of the screen.
internal sealed class BadgeStands
{
    private readonly List<BadgeStand> _stands = new List<BadgeStand>(16);
    private readonly BadgeSpread _spread = new BadgeSpread();

    internal void Clear() => _stands.Clear();

    // In the order in which the game goes through them.
    internal void Add(BadgeStand stand) => _stands.Add(stand);

    // ours: whether something of ours is on any of them. Without that, all of this is left to the
    // game. unit: a pixel of the screen in units of the screen. floor: where that ends, in units.
    // seconds: the length of the frame for the game, and for the eye. Tells how many plates have
    // got no place, which should never happen.
    internal int Arrange(MonsterBadgePlacement screen, bool ours, float unit, float floor, float seconds, float realSeconds)
    {
        float ease = 1f - (float)Math.Exp(-14f * realSeconds);
        int lost = 0;
        _spread.Clear();
        foreach (BadgeStand stand in _stands) stand.Ask(_spread, screen, ours, unit, floor, seconds, ease);
        _spread.Solve();
        for (int i = 0; i < _stands.Count; i++)
            if (!_stands[i].Take(_spread[i], ours, unit, ease)) lost++;
        return lost;
    }
}
