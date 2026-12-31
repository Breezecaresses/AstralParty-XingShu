using System;
using System.Collections.Generic;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Targeting;

// What the note on a tile says.
internal enum LandingWord
{
    // How likely it is, in percent.
    Number,
    // One may come, but its way is not known.
    Maybe,
    OutOfReach,
    LeftAlone,
    // Nobody gets there, but the officer challenges from afar, or may do so.
    Called,
    MaybeCalled
}

// The slip of paper at a tile where somebody may stop: which monsters get there, and how likely
// it is that one of them does. Red when that is as likely as not. The same paper as on the
// plates of the monsters. All of it is measured from its middle.
internal struct LandingNote
{
    internal const float Tall = 26f, LowTall = 21f, Slant = 7f, Line = 3f;
    internal const int NumberSize = 26, SignSize = 17, MaybeSize = 19, WordSize = 15, MoreSize = 14;
    // At the card of a monster there is less room, and what the note is about has to be said there.
    internal const int MostHeads = 3, HalfOdds = 50;
    internal const string LeadOnCard = "之后被打";
    private const float Pad = 6f, End = 7f, HeadPad = 4f, Gap = 4f, SignGap = 1.5f, LeadGap = 8f;
    // Where the next head begins, in cells. They lie over each other like cards.
    private const int HeadStep = 11;

    internal int Heads;
    internal float Scale, Cell, Width;
    // Of so many monsters. The rest is a number.
    internal static int HeadsOf(int monsters, bool onCard) => onCard ? monsters > 2 ? 1 : monsters : Math.Min(MostHeads, monsters);

    internal float LeadX, MoreX, TextX, SignX;
    private float _lead;
    internal bool Low;

    internal float Height => (Low ? LowTall : Tall) * Scale;
    private float Lean => Slant * (Low ? .86f : 1f) * .5f * Scale;

    internal static LandingWord Say(LandingThreatResult result) =>
        result.Threats.Count == 0 && result.Lockdown != LandingLockdown.None ? result.Lockdown == LandingLockdown.Sure ? LandingWord.Called : LandingWord.MaybeCalled :
        result.Threats.Count == 0 ? result.TargetUntargetable ? LandingWord.LeftAlone : LandingWord.OutOfReach :
        result.OnlyUnsure ? LandingWord.Maybe : LandingWord.Number;

    // The odds to knock the monster out are written on its card too.
    internal static string TextOnCard(LandingWord word) => word == LandingWord.Number || word == LandingWord.Maybe ? Text(word) : "之后" + Text(word);

    internal static string Text(LandingWord word) =>
        word == LandingWord.Maybe ? "可能" : word == LandingWord.LeftAlone ? "不会被打" : word == LandingWord.OutOfReach ? "怪物打不到" :
        word == LandingWord.Called ? "会被挑战" : word == LandingWord.MaybeCalled ? "可能被挑战" : "";

    // With one more monster that may come, the number is only the least it can be.
    internal static string Sign(LandingThreatResult result) => result.AtLeast && result.Percent < 100 ? "%+" : "%";

    internal static bool Alarms(LandingThreatResult result) => result.Percent >= HalfOdds;

    // A whole number of pixels for each cell, about two units.
    internal static float CellSide(float scale, float pixel) => Math.Max(1f, (float)Math.Round(2f * scale / pixel)) * pixel;

    // cell: the side of a cell of a head. more, text, sign: how wide "+2", the number or the word,
    // and the percent sign are, and nothing for what is not there. lead: what stands before the heads.
    internal static LandingNote Place(int heads, float cell, float more, float text, float sign, float scale, float lead = 0f)
    {
        var note = new LandingNote { Heads = heads, Cell = cell, Scale = scale, Low = heads == 0, _lead = lead > 0f ? lead + LeadGap * scale : 0f };
        if (note.Low)
        {
            note.Width = text + 2f * Pad * scale;
            note.TextX = -text * .5f;
            return note;
        }
        float faces = (BadgePaper.FaceCells + (heads - 1) * HeadStep) * cell + Gap * scale;
        float rest = (more > 0f ? more + Gap * scale : 0f) + text + (sign > 0f ? sign + SignGap * scale : 0f);
        note.Width = Pad * scale + note._lead + faces + rest + End * scale;
        note.LeadX = -note.Width * .5f + Pad * scale;
        note.MoreX = note.LeadX + note._lead + faces;
        note.TextX = note.MoreX + (more > 0f ? more + Gap * scale : 0f);
        note.SignX = note.TextX + text + SignGap * scale;
        return note;
    }

    // The upper left cell of a head. They stand on the lower edge and look out over the upper one.
    internal float HeadX(int index) => -Width * .5f + HeadPad * Scale + _lead + index * HeadStep * Cell;
    internal float HeadY => Height * .5f - Scale - BadgePaper.FaceCells * Cell;

    // With everything around it.
    internal PanelBox Bounds
    {
        get
        {
            float side = Width * .5f + Lean + Line * Scale + 1f, low = Height * .5f + Line * Scale + 1f, top = -low;
            float left = -side;
            if (Heads > 0)
            {
                top = Math.Min(top, HeadY - BadgePaper.InkRim);
                left = Math.Min(left, HeadX(0) - BadgePaper.InkRim);
            }
            return new PanelBox(left, top, side - left, low - top);
        }
    }

    internal void Draw(PanelMesh mesh, bool alarm)
    {
        float half = Width * .5f, low = Height * .5f, lean = Lean;
        float[] corners = { -half + lean, -low, half + lean, -low, half - lean, low, -half - lean, low };
        mesh.Rounded(corners, Line * Scale, PanelInk.Ink);
        SpawnShape.Pane(mesh, corners, Scale, alarm ? BadgePaper.Red : BadgePaper.White, alarm ? BadgePaper.RedDots : BadgePaper.WhiteDots);
    }
}

// Where the note goes: in front of its tile, behind it, or beside it.
internal static class LandingSpots
{
    internal const int Count = 4;
    // At the card of a monster it is no larger than this, or it would not fit there.
    internal const float MostOnCard = 1f;
    private const float Away = 6f;
    // How tall the card is, where the ground for its buffs begins on it, and how far from its lower edge the
    // middle of a note is that hangs from it. The buttons of the window can be seen from 57 below that edge.
    private const float CardTall = 428f, CardBuffs = 347f, CardHang = 30f, HeadsUp = 4f;

    // The middle of the note at the card of a monster: where the buffs would be, or below the card when
    // one of the monsters has some. All notes of the window are in one line, with or without heads.
    internal static void OnCard(PanelBox card, bool buffs, out float x, out float y)
    {
        x = card.MiddleX;
        y = card.Y + card.H / CardTall * (buffs ? CardTall + CardHang : (CardBuffs + CardTall) * .5f + HeadsUp);
    }

    // The middle of the note. tile: the upper side of the tile on the screen.
    internal static void At(int spot, PanelBox tile, LandingNote note, out float x, out float y)
    {
        PanelBox reach = note.Bounds;
        float away = Away * note.Scale;
        x = tile.MiddleX;
        y = tile.MiddleY;
        if (spot == 0) y = tile.Bottom + away + note.Height * .5f;
        else if (spot == 1) y = tile.Y - away - reach.Bottom;
        else if (spot == 2) x = tile.Right + away - reach.X;
        else x = tile.X - away - reach.Right;
    }

    // What has to be free for it there. In front of its own tile a head may look over the edge.
    internal static PanelBox Room(int spot, PanelBox tile, PanelBox box)
    {
        if (spot != 0) return box;
        float top = Math.Max(box.Y, tile.Bottom + 1f);
        return new PanelBox(box.X, top, box.W, box.Bottom - top);
    }
}

// What the pointer finds at a landing tile: every monster that may come, with its head, how far
// it is, what it has to throw, and how likely that is.
internal sealed class LandingCard
{
    internal const int TitleSize = 22, NameSize = 18, SaySize = 15, NumberSize = 22, SignSize = 15, MaybeSize = 17;
    private const float PadX = 13f, PadY = 9f, TitleTall = 31f, RowTall = 41f, RemarkTall = 23f, HeadGap = 9f, NameGap = 8f, OddsGap = 18f;

    internal struct Row
    {
        // The upper left cell of the head.
        internal float HeadX, HeadY, NameX, SayX, OddsX, Middle;
    }

    // How wide the texts of a row are.
    internal struct Texts
    {
        internal float Name, Say, Odds;
    }

    internal readonly List<Row> Rows = new List<Row>();
    internal float Width { get; private set; }
    internal float Height { get; private set; }
    internal static float TextX => PadX;
    internal float TitleMiddle { get; private set; }
    internal float ExtraMiddle { get; private set; }
    internal float RemarkMiddle { get; private set; }

    // title, remark, extra: how wide they are, and nothing for what is not there. The extra line stands
    // above the remark. The odds stand below each other at the right edge.
    internal void Arrange(float title, List<Texts> rows, float remark, float cell, float extra = 0f)
    {
        Rows.Clear();
        float head = BadgePaper.FaceCells * cell, most = Math.Max(title, Math.Max(remark, extra));
        foreach (Texts row in rows) most = Math.Max(most, head + HeadGap + row.Name + NameGap + row.Say + OddsGap + row.Odds);
        Width = most + 2f * PadX;
        TitleMiddle = PadY + TitleTall * .5f - 2f;
        float y = PadY + TitleTall;
        foreach (Texts row in rows)
        {
            float middle = y + RowTall * .5f;
            Rows.Add(new Row
            {
                HeadX = PadX, HeadY = middle - head * .5f, NameX = PadX + head + HeadGap,
                SayX = PadX + head + HeadGap + row.Name + NameGap, OddsX = Width - PadX - row.Odds, Middle = middle
            });
            y += RowTall;
        }
        ExtraMiddle = y + RemarkTall * .5f + 1f;
        if (extra > 0f) y += RemarkTall;
        RemarkMiddle = y + RemarkTall * .5f + 1f;
        Height = y + (remark > 0f ? RemarkTall : 0f) + PadY - 2f;
    }
}
