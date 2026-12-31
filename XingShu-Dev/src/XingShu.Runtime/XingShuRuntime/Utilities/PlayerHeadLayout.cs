using System;
using System.Globalization;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

internal enum HeadTone { Normal, Ready, Cooling, Used, Muted, Danger }
internal enum HeadIcon { Health, Attack, Defense, Move }
internal enum HeadLabel { Health, MaxHealth, Attack, AttackChange, Defense, DefenseChange, Move, Cooldown }

// Everything one plate says. A field that is switched off stays false, so a
// default value is an empty plate and nothing can linger between refreshes.
internal struct HeadReading : IEquatable<HeadReading>
{
    internal bool HasCooldown, HasHealth, HasStats, HasMove;
    internal HeadTone Cooldown;
    internal int Remaining, Rounds, Hp, MaxHp, Attack, Defense, Move;
    internal long AttackChange, DefenseChange;

    internal bool Empty => !HasCooldown && !HasHealth && !HasStats && !HasMove;
    internal bool Low => HasHealth && PlayerHeadLayout.Health(Hp) == HeadTone.Danger;

    // Digits, slash and signs only: the game's number font has no other glyphs.
    internal string Text(HeadLabel label) => label switch
    {
        HeadLabel.Health => HasHealth ? Number(Hp) : "",
        HeadLabel.MaxHealth => HasHealth ? "/" + Number(MaxHp) : "",
        HeadLabel.Attack => HasStats ? Number(Attack) : "",
        HeadLabel.AttackChange => HasStats && AttackChange != 0 ? Number(Math.Abs(AttackChange)) : "",
        HeadLabel.Defense => HasStats ? Number(Defense) : "",
        HeadLabel.DefenseChange => HasStats && DefenseChange != 0 ? Number(Math.Abs(DefenseChange)) : "",
        HeadLabel.Move => HasMove ? (Move > 0 ? "+" : "") + Number(Move) : "",
        // Ready is a check mark and unknown is a drawn question mark.
        _ => HasCooldown && (Cooldown == HeadTone.Cooling || Cooldown == HeadTone.Used) ? Number(Remaining) : ""
    };

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    public bool Equals(HeadReading other) =>
        HasCooldown == other.HasCooldown && HasHealth == other.HasHealth && HasStats == other.HasStats &&
        HasMove == other.HasMove && Cooldown == other.Cooldown && Remaining == other.Remaining &&
        Rounds == other.Rounds && Hp == other.Hp && MaxHp == other.MaxHp && Attack == other.Attack &&
        Defense == other.Defense && Move == other.Move && AttackChange == other.AttackChange &&
        DefenseChange == other.DefenseChange;

    public override bool Equals(object other) => other is HeadReading reading && Equals(reading);
    public override int GetHashCode() => (Hp * 397 ^ Attack) * 397 ^ Defense;
}

// Where every part of one plate goes, in panel units. Independent of FairyGUI:
// the view passes in the measured text widths. Edges that must look sharp are
// rounded to whole screen pixels, which assumes the panel itself starts on one.
internal sealed class PlayerHeadLayout
{
    internal const int LabelCount = 8, IconCount = 4;
    // From the outline of the plate to the hair. The anchor is the measured top
    // of the character, so this no longer has to cover for tall hats.
    internal const float HeadGap = 9f;

    internal const float EdgeSize = 2.35f, LineSize = 1.28f;
    internal const float Corner = 14f;
    private const float FullHeight = 56.5f, HealthHeight = 37.5f, StatHeight = 30f;
    private const float PadRight = 9f, PadLeft = 10f, PadDial = 22.5f, MinimumInner = 79f;
    private const float DialRadius = 18.2f, DialInset = 1f;
    private const float HeartSize = 18.6f, SwordSize = 17.6f, ShieldSize = 15.8f, FootSize = 16f;
    private const float IconGap = 3.9f, GroupGap = 13.5f, MoveGap = 10.5f;
    internal const float ArrowSize = 9.4f;
    private const float ArrowGap = 3.4f, ArrowTextGap = 2.1f;
    // A tick per hit point stays countable up to here; beyond it the bar is plain.
    internal const int MaxTicks = 16;
    private const float MinTick = 6.4f;
    // The little pixel figure of the character stands on the upper edge near the
    // right end, its feet a bit inside the plate. Its cells are whole screen pixels
    // wide, or it would blur.
    internal const int FigureCells = 16, FigureSink = 2;
    private const float FigureCell = 2f, FigureInset = 10f, Coarsest = 2.2f;
    // Digits of the number font reach from the baseline to 0.758 em.
    private const float HalfDigit = .379f;

    internal float Width, Height, Pixel;
    // The dark plate without its outline; empty when only the stopwatch is shown.
    internal PlateBox Plate, Bar;
    // The figure without its outline; empty when there is none or only a stopwatch.
    internal PlateBox Figure;
    // How far the figure rises above all the rest.
    internal float Crest;
    internal float Edge, Line, Tick, DialX, DialY, DialR;
    internal readonly PlateBox[] Icons = new PlateBox[IconCount];
    internal readonly float[] TextX = new float[LabelCount], Baseline = new float[LabelCount];
    // Left end and middle of the arrow in front of each change.
    internal float AttackArrowX, DefenseArrowX, ArrowY;

    internal static long Change(int current, int basis) => (long)current - basis;

    internal static HeadTone Cooldown(int remaining, int round, int lastUse)
    {
        if (remaining < 0) return HeadTone.Muted;
        if (remaining == 0) return HeadTone.Ready;
        return round >= 0 && round == lastUse ? HeadTone.Used : HeadTone.Cooling;
    }

    internal static HeadTone Health(int hp) => hp <= 2 ? HeadTone.Danger : HeadTone.Normal;

    internal static bool Ticked(int max, float width) => max <= MaxTicks && width / max >= MinTick;

    internal static int FontSize(HeadLabel label, int length) => label switch
    {
        HeadLabel.Health => 25,
        HeadLabel.MaxHealth => 18,
        HeadLabel.AttackChange or HeadLabel.DefenseChange => 17,
        HeadLabel.Move => 19,
        HeadLabel.Cooldown => length > 1 ? 14 : 18,
        _ => 22
    };

    // Lower edge of the plate, or of the stopwatch when it is alone. The tip starts here.
    internal float Bottom => Plate.W > 0f ? Plate.Bottom : DialY + DialR;

    internal float Snap(float value) => (float)Math.Round(value / Pixel) * Pixel;
    private float Thick(float value) => Math.Max(1f, (float)Math.Round(value / Pixel)) * Pixel;

    // From the figure to the right end. Some sizes take a pixel more: beside the outline
    // of the figure that of the round corner has to go on, or the dark line around both
    // has a gap. The chords of the corner stay within a sixth of a pixel.
    private float Inset()
    {
        float outer = Corner + Edge + Line - Pixel / 6f, level = Corner + Edge - .5f * Pixel;
        double least = Corner + Edge + .5f * Pixel - Math.Sqrt(outer * outer - level * level);
        return Math.Max(Snap(FigureInset), (float)Math.Ceiling(least / Pixel) * Pixel);
    }

    // How many screen pixels a cell of the figure takes.
    private static float CellPixels(float pixel) => Math.Max(1f, (float)Math.Floor(FigureCell / pixel + .41f));

    // What to draw a plate for that is shown smaller than usual. The figure would jump to another
    // size as soon as its cells took another number of pixels, so only those sizes are used that
    // leave it as large as before, compared to its plate. From Coarsest on it is only stretched:
    // the parts of a plate would no longer fall into place.
    internal static float Coarser(float pixel, float zoom)
    {
        float cells = CellPixels(pixel);
        float fewer = Math.Max((float)Math.Round(cells * zoom), (float)Math.Ceiling(cells * pixel / Coarsest));
        return pixel * (cells / Math.Min(cells, fewer));
    }

    // widths: advance of each label, 0 when absent. pixel: panel units per screen pixel.
    // figure: with the character on top.
    internal void Measure(HeadReading reading, float[] widths, float pixel, bool figure)
    {
        Pixel = pixel > .05f && pixel < 20f ? pixel : 1f;
        Array.Clear(Icons, 0, IconCount);
        Array.Clear(TextX, 0, LabelCount);
        Array.Clear(Baseline, 0, LabelCount);
        Plate = Bar = Figure = default(PlateBox);
        Width = Height = Crest = DialR = AttackArrowX = DefenseArrowX = ArrowY = 0f;
        Edge = Thick(EdgeSize);
        Line = Thick(LineSize);
        Tick = Thick(1.7f);
        if (reading.Empty) return;

        float health = 0f, move = 0f, attack = 0f, defense = 0f;
        if (reading.HasHealth) health = HeartSize + 4.6f + widths[0] + 1.2f + widths[1];
        if (reading.HasMove) move = FootSize + 1.8f + widths[6];
        if (reading.HasStats)
        {
            attack = Stat(widths[2], widths[3]);
            defense = Stat(widths[4], widths[5]);
        }
        float first = health, second = reading.HasStats ? attack + GroupGap + defense : 0f;
        if (reading.HasMove)
        {
            // Beside the health when it is there, otherwise it ends the stat row.
            if (reading.HasHealth) first += MoveGap + move;
            else second += (second > 0f ? GroupGap : 0f) + move;
        }
        float inner = Math.Max(reading.HasHealth ? MinimumInner : 0f, Math.Max(first, second));
        // Room for every tick, or the bar would change its looks along with the width.
        // Two pixels more, because the width is rounded later on.
        if (reading.HasHealth && reading.MaxHp <= MaxTicks) inner = Math.Max(inner, reading.MaxHp * MinTick + 2f * Pixel);
        bool full = reading.HasHealth && reading.HasStats;
        float height = Snap(full ? FullHeight : reading.HasHealth ? HealthHeight : StatHeight);
        float border = Edge + Line;
        float outTop = border, outBottom = border, outLeft = border;
        // A little lower beside a health row of its own, so that the inner button of
        // the stopwatch stays behind the upper edge.
        float dialMiddle = height * .5f + (reading.HasHealth && !full ? 1f : .4f), dialSide = 0f;
        if (reading.HasCooldown)
        {
            DialR = DialRadius;
            PlayerHeadShape.DialReach(DialR, border, out dialSide, out float up);
            outLeft = Math.Max(outLeft, dialSide - DialInset);
            outTop = Math.Max(outTop, up - dialMiddle);
            outBottom = Math.Max(outBottom, DialR + border - (height - dialMiddle));
        }
        // Whole pixels, so the origin of the plate is as sharp as that of the panel.
        float left = (float)Math.Ceiling(outLeft / Pixel) * Pixel, top = (float)Math.Ceiling(outTop / Pixel) * Pixel;
        // .4 would put the common sizes of 80%, 130% and 180% right between two results.
        float cell = CellPixels(Pixel) * Pixel;
        // Room for the figure between both round corners, even for a bonus that is alone. The
        // width is the same without it: the option only changes the height.
        float least = FigureCells * cell + 2f * Inset();
        if (!figure || inner <= 0f) cell = 0f;
        if (cell > 0f)
        {
            Crest = Math.Max(0f, Snap((FigureCells - FigureSink) * cell + border - top));
            top += Crest;
        }
        DialX = left + DialInset;
        DialY = top + dialMiddle;
        if (reading.HasCooldown)
        {
            int digits = reading.Text(HeadLabel.Cooldown).Length;
            Put(HeadLabel.Cooldown, DialX + .4f - widths[7] * .5f, DialY + .2f, FontSize(HeadLabel.Cooldown, digits));
        }
        if (inner <= 0f)
        {
            // Only the stopwatch.
            Width = (float)Math.Ceiling(2f * dialSide / Pixel) * Pixel;
            DialX = Width * .5f;
            TextX[7] = DialX + .4f - widths[7] * .5f;
            Height = (float)Math.Ceiling((DialY + DialR + border) / Pixel) * Pixel;
            return;
        }

        float pad = reading.HasCooldown ? PadDial : PadLeft;
        Plate = new PlateBox(left, top, Math.Max(least, Snap(pad + inner + PadRight)), height);
        float x = left + Snap(pad), end = Plate.Right - Snap(PadRight);
        inner = end - x;
        if (cell > 0f)
        {
            float size = FigureCells * cell;
            Figure = new PlateBox(Plate.Right - Inset() - size, Plate.Y + FigureSink * cell - size, size, size);
        }
        Width = Plate.Right + border;
        Height = Plate.Bottom + (float)Math.Ceiling(outBottom / Pixel) * Pixel;

        float topRow = top + (full ? 14.9f : 15.4f), statRow = top + (full ? 43.6f : height * .5f);
        if (reading.HasHealth)
        {
            Icons[0] = Square(x, topRow + .4f, HeartSize);
            float value = x + HeartSize + 4.6f;
            int size = FontSize(HeadLabel.Health, 1), small = FontSize(HeadLabel.MaxHealth, 1);
            Put(HeadLabel.Health, value, topRow, size);
            Put(HeadLabel.MaxHealth, value + widths[0] + 1.2f, topRow + (size - small) * HalfDigit, small);
            float barTop = Snap(top + (full ? 27.3f : 28.2f));
            Bar = new PlateBox(x, barTop, inner, Thick(5f));
        }
        if (reading.HasStats)
        {
            Icons[1] = Square(x, statRow, SwordSize);
            AttackArrowX = PutStat(HeadLabel.Attack, x, statRow, widths[2]);
            // Line the shield up with the middle of a wide plate.
            float column = reading.HasHealth
                ? Math.Min(Math.Max(attack + GroupGap, (inner + GroupGap) * .5f), inner - defense)
                : attack + GroupGap;
            Icons[2] = Square(x + column + (SwordSize - ShieldSize) * .5f, statRow, ShieldSize);
            DefenseArrowX = PutStat(HeadLabel.Defense, x + column, statRow, widths[4]);
            ArrowY = Baseline[(int)HeadLabel.Attack] - FontSize(HeadLabel.AttackChange, 1) * HalfDigit;
        }
        if (reading.HasMove)
        {
            float row = reading.HasHealth ? topRow : statRow, at = end - move;
            // Alone it stands in the middle of a plate that is as wide as the figure needs.
            if (!reading.HasHealth && !reading.HasStats) at -= (inner - move) * .5f;
            Icons[3] = Square(at, row - .2f, FootSize);
            Put(HeadLabel.Move, at + FootSize + 1.8f, row, FontSize(HeadLabel.Move, 1));
        }
    }

    private static float Stat(float value, float change) =>
        SwordSize + IconGap + value + (change > 0f ? ArrowGap + ArrowSize + ArrowTextGap + change : 0f);

    private static PlateBox Square(float x, float middle, float size) =>
        new PlateBox(x, middle - size * .5f, size, size);

    // Sets the digits so their middle is on the given line, then moves the
    // baseline to a whole pixel.
    private void Put(HeadLabel label, float x, float middle, int size)
    {
        TextX[(int)label] = x;
        Baseline[(int)label] = Snap(middle + size * HalfDigit);
    }

    // Returns the left end of the arrow.
    private float PutStat(HeadLabel label, float x, float middle, float width)
    {
        float value = x + SwordSize + IconGap, arrow = value + width + ArrowGap;
        Put(label, value, middle, FontSize(label, 1));
        // The change stands on the same baseline as the value it explains.
        TextX[(int)label + 1] = arrow + ArrowSize + ArrowTextGap;
        Baseline[(int)label + 1] = Baseline[(int)label];
        return arrow;
    }
}
