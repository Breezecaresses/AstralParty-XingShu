using System;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

internal enum PanelStar { None, Used, Live }

internal enum PanelTeam { None, Alone, Together }

// What the signs beside a player say.
internal struct PanelMark
{
    internal PanelStar Star;
    internal PanelTeam Team;
    // Everybody of a team has the same.
    internal int Color;
    // The game says so. Otherwise it is a guess.
    internal bool Sure;

    internal bool Empty => Star == PanelStar.None && Team == PanelTeam.None;

    internal bool Same(in PanelMark other) => Star == other.Star && Team == other.Team && Color == other.Color && Sure == other.Sure;
}

// Where the signs at the left edge of the screen go: the figure of XingShu, and below it two
// mice for a team. Each has the same place in every row, so one look down the edge is enough.
// In the units of the card, like everything in PlayerPanelLayout.
//
// Independent of Unity, so tests can check the numbers.
internal struct PanelSigns
{
    // The game counts evidence right above, down to NumberBottom. The hit points begin at HitTop, and
    // at HitLeft from the edge of the game for 10 to 19. From 20 on they reach up to 6 further to the left.
    internal const float NumberBottom = 35f, HitLeft = 36f, HitTop = 79f;
    // As far as a finger may go: the hit points beside it take no clicks, the portrait does.
    internal const float Touch = 56f;
    internal const int Side = BadgePaper.FaceCells, TeamWide = 14, TeamHigh = 11;
    private const float White = 1.6f, Ink = 1.2f, DeskFoot = 113f, Apart = 1f;
    // What can be seen of the board between the two.
    private const float Between = 4f;
    // Beside the notch of a phone: how much of that strip is free, and the most that is needed.
    private const float FreeOfNotch = .35f, MostOut = 18f, MostAside = 6f;
    // So much may go beyond the edge, or a screen with few pixels would get the next smaller size.
    private const float Spare = 2.6f;

    // Of a cell, of the white line and of the one around it. All are whole pixels.
    internal float Cell, Line, Rim;
    // The cells alone, without the lines around them.
    internal PanelBox Figure, Team;

    internal float Around => Line + Rim;

    internal static PanelSigns Lines(float pixel) => new PanelSigns { Line = PanelGrid.Thick(White, pixel), Rim = PanelGrid.Thick(Ink, pixel) };

    // edge: the left edge of the game, seen from the card. screen: that of the screen, which is
    // further out on a phone with a notch.
    internal static PanelSigns Place(float edge, float screen, bool phone, float pixel)
    {
        if (!(pixel > 0f)) pixel = 1f;
        PanelSigns at = Lines(pixel);
        float around = at.Around, free = Math.Min(MostOut, Math.Max(0f, edge - screen) * FreeOfNotch), room = HitLeft + free + Spare - 2f * around;
        int count = Math.Max(1, (int)Math.Round((phone ? 3f : 2f) / pixel));
        // A figure so large that its feet are beside the hit points has to fit there as well.
        while (count > 1 && (TeamWide * count * pixel > room || NumberBottom + Apart + 2f * around + Side * count * pixel > HitTop + pixel && Side * count * pixel > room)) count--;
        float cell = at.Cell = count * pixel, gap = 2f * around + PanelGrid.Snap(Between, pixel), high = (Side + TeamHigh) * cell + gap;
        // What is left beside them goes to hit points from 20 on.
        float aside = Math.Min(MostAside, Math.Max(0f, HitLeft + free - 2f * around - TeamWide * cell));
        float right = (float)Math.Floor((edge + HitLeft - aside - around) / pixel + .01f) * pixel, middle = right - TeamWide * cell * .5f;
        // The team is beside the hit points and the figure above them. Large ones start right below the evidence
        // and go as far down as they have to.
        float top = PanelGrid.Snap(Math.Max(NumberBottom + Apart + around, Math.Min(DeskFoot - high, HitTop - around - Side * cell)), pixel);
        // It is wider than the team. Above the hit points it may go further to the right instead of beyond the edge.
        float left = Math.Max(PanelGrid.Snap(middle - Side * cell * .5f, pixel), (float)Math.Ceiling((edge - free + at.Line) / pixel - .01f) * pixel);
        at.Figure = new PanelBox(left, top, Side * cell, Side * cell);
        at.Team = new PanelBox(right - TeamWide * cell, top + Side * cell + gap, TeamWide * cell, TeamHigh * cell);
        return at;
    }

    // What of it is there, with the lines.
    internal PanelBox Seen(in PanelMark mark)
    {
        bool figure = mark.Star != PanelStar.None, team = mark.Team != PanelTeam.None;
        PanelBox all = Figure;
        if (!figure) all = Team;
        else if (team)
        {
            float left = Math.Min(Figure.X, Team.X);
            all = new PanelBox(left, Figure.Y, Math.Max(Figure.Right, Team.Right) - left, Team.Bottom - Figure.Y);
        }
        return all.Grow(Around);
    }

    // What can be pointed at. Nothing beyond the edge of the screen can. One sign alone is too low for a finger.
    internal static PanelBox Reach(PanelBox seen, float edge, float screen, bool phone)
    {
        float left = Math.Max(screen, phone ? screen : seen.X);
        return new PanelBox(left, seen.Y, (phone ? edge + Touch : seen.Right) - left, phone ? Math.Max(Touch, seen.H) : seen.H);
    }
}

// What they say on a phone. There one tap tells about both, so each has its own part with its picture
// beside it, in the same order, and a line between the two. In the units of the tip.
internal struct PanelSignNote
{
    internal const float MostWide = 480f;
    private const float PadX = 12f, PadY = 9f, Away = 12f, Apart = 9f, RuleHigh = 2f, Cells = 3f;

    // Where the pictures go.
    internal PanelSigns Signs;
    internal float WordsX, StarY, TeamY, Wide, High;
    // Only there if both have something to say.
    internal PanelBox Rule;

    // How wide a text may be.
    internal static float Room(float pixel) => MostWide - 2f * PadX - Column(Sized(pixel)) - Away;

    private static PanelSigns Sized(float pixel)
    {
        if (!(pixel > 0f)) pixel = 1f;
        PanelSigns at = PanelSigns.Lines(pixel);
        at.Cell = Math.Max(1, (int)Math.Round(Cells / pixel)) * pixel;
        return at;
    }

    private static float Column(in PanelSigns at) => PanelSigns.Side * at.Cell + 2f * at.Around;

    // The size of each text. One that is not there has no height.
    internal static PanelSignNote Lay(float starWide, float starHigh, float teamWide, float teamHigh, float pixel)
    {
        if (!(pixel > 0f)) pixel = 1f;
        PanelSigns at = Sized(pixel);
        float column = Column(at), y = PadY, left = PanelGrid.Snap(PadX, pixel);
        var note = new PanelSignNote { WordsX = PanelGrid.Snap(PadX + column + Away, pixel) };
        note.Wide = note.WordsX + Math.Max(starHigh > 0f ? starWide : 0f, teamHigh > 0f ? teamWide : 0f) + PadX;
        if (starHigh > 0f)
        {
            float side = PanelSigns.Side * at.Cell, high = Math.Max(column, starHigh);
            at.Figure = new PanelBox(left + at.Around, PanelGrid.Snap(y + (high - side) * .5f, pixel), side, side);
            note.StarY = y + (high - starHigh) * .5f;
            y += high;
        }
        if (starHigh > 0f && teamHigh > 0f)
        {
            y = PanelGrid.Snap(y + Apart, pixel);
            note.Rule = new PanelBox(left, y, note.Wide - PadX - left, PanelGrid.Thick(RuleHigh, pixel));
            y = note.Rule.Bottom + Apart;
        }
        if (teamHigh > 0f)
        {
            float wide = PanelSigns.TeamWide * at.Cell, tall = PanelSigns.TeamHigh * at.Cell, high = Math.Max(tall + 2f * at.Around, teamHigh);
            at.Team = new PanelBox(PanelGrid.Snap(left + (column - wide) * .5f, pixel), PanelGrid.Snap(y + (high - tall) * .5f, pixel), wide, tall);
            note.TeamY = y + (high - teamHigh) * .5f;
            y += high;
        }
        note.High = y + PadY;
        note.Signs = at;
        return note;
    }
}

// Draws them like stickers: cells, a line in white or in the color of the team, and a dark one around it.
internal static class PanelSignDraw
{
    private const int Dark = 0x15121F, White = 0xFFFFFF;
    // A mouse, the one behind it and their feet. White ones are only a guess.
    private const int Mouse = 0xA5A5A5, Behind = 0xC6C6CE, Feet = 0x6E6C78;
    private const int Pale = White, PaleBehind = 0xECEAF3, PaleFeet = 0xC9C6D6;

    // # dark, M a mouse, f its feet, b the one behind. In the star T its color, L lighter, D darker.
    // They are drawn like the one the figure above them has with her, and gray like that one.
    private static readonly string[]
        Pair =
        {
            ".##...##......",
            "#bb#.#bb#.....",
            "#bb###bb#.....",
            ".##bbb##...##.",
            ".#b#b#MM#.#MM#",
            ".#bbb#MM###MM#",
            ".#fbbb##MMM##.",
            "..#####M#M#M#.",
            "......#MMMMM#.",
            "......#fMMMf#.",
            ".......#####.."
        },
        // Nobody stands behind this one.
        Alone =
        {
            "...##...##....",
            "..#MM#.#MM#...",
            "..#MM###MM#...",
            "...##MMM##....",
            "...#M#M#M#....",
            "...#MMMMM#....",
            "...#fMMMf#....",
            "....#####....."
        },
        // Stands in for the figure until the game has loaded its picture.
        Spark =
        {
            "................",
            "................",
            "................",
            ".......##.......",
            "......#LL#......",
            "......#LL#......",
            ".....#LLTT#.....",
            "...##LLLTTT##...",
            "..#LLLLTTTTTT#..",
            "..#LTTTTTTTTD#..",
            "...##TTTTTD##...",
            ".....#TTDD#.....",
            "......#TD#......",
            "......#DD#......",
            ".......##.......",
            "................"
        };

    // figure: the cells of the one that stands for XingShu, or null as long as it is not there.
    internal static void Draw(PanelMesh mesh, in PanelSigns at, in PanelMark mark, int[] figure)
    {
        int[] upper = mark.Star == PanelStar.None ? null : figure != null && figure.Length >= PanelSigns.Side * PanelSigns.Side
            ? Worn(figure, mark.Star == PanelStar.Live)
            : Cells(Spark, mark.Star == PanelStar.Live ? PickInk.Live : PickInk.Quiet);
        int[] lower = mark.Team == PanelTeam.None ? null : Cells(mark.Team == PanelTeam.Alone ? Alone : Pair, White, mark.Team == PanelTeam.Together && !mark.Sure);
        // The line around a team has its color.
        int edge = mark.Team == PanelTeam.Together ? mark.Color : White;
        for (int step = 0; step < 3; step++)
        {
            Piece(mesh, at, at.Figure, upper, White, step);
            Piece(mesh, at, at.Team, lower, edge, step);
        }
    }

    // The pictures of a note, and the line between its two parts.
    internal static void Note(PanelMesh mesh, in PanelSignNote note, in PanelMark mark, int[] figure)
    {
        if (note.Rule.W > 0f) mesh.RoundRect(note.Rule, 0f, PanelInk.Mark);
        Draw(mesh, note.Signs, mark, figure);
    }

    private static void Piece(PanelMesh mesh, in PanelSigns at, PanelBox box, int[] ink, int edge, int step)
    {
        if (ink == null) return;
        int first = mesh.Vertices.Count;
        if (step == 0) BadgeDraw.HeadRim(mesh, ink, at.Cell, at.Around, Dark);
        else if (step == 1) BadgeDraw.HeadRim(mesh, ink, at.Cell, at.Line, edge);
        else BadgeDraw.Head(mesh, ink, at.Cell);
        for (int i = first; i < mesh.Vertices.Count; i++)
        {
            PanelVertex vertex = mesh.Vertices[i];
            vertex.X += box.X;
            vertex.Y += box.Y;
            mesh.Vertices[i] = vertex;
        }
    }

    // In color for somebody who uses it now, and gray for somebody who was not heard of yet.
    private static int[] Worn(int[] figure, bool live)
    {
        if (live) return figure;
        var gray = new int[figure.Length];
        for (int i = 0; i < gray.Length; i++) gray[i] = Gray(figure[i]);
        return gray;
    }

    internal static int Gray(int color)
    {
        if (color < 0) return color;
        float light = (color >> 16 & 255) * .3f + (color >> 8 & 255) * .59f + (color & 255) * .11f;
        // What is dark belongs to the contour and stays as it is.
        if (light < 40f) return color;
        int part = (int)(light * .55f);
        return part + 52 << 16 | part + 48 << 8 | part + 68;
    }

    internal static int[] Cells(string[] rows, int color, bool pale = false)
    {
        const int side = PanelSigns.Side;
        var ink = new int[side * side];
        for (int i = 0; i < ink.Length; i++)
        {
            string row = i / side < rows.Length ? rows[i / side] : "";
            char kind = i % side < row.Length ? row[i % side] : '.';
            ink[i] = kind switch
            {
                '#' => Dark,
                'T' => color,
                'L' => Light(color),
                'D' => PanelInk.Shade(color, .68f),
                'M' => pale ? Pale : Mouse,
                'b' => pale ? PaleBehind : Behind,
                'f' => pale ? PaleFeet : Feet,
                _ => -1
            };
        }
        return ink;
    }

    // Half way to white.
    private static int Light(int color) => (color >> 1 & 0x7F7F7F) + 0x808080;
}
