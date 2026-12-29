using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal enum StatsHit
{
    None,
    // Belongs to the board, but a click does nothing. It must not get to what is below either.
    Block,
    Previous, Next, Open, Close, Settings, Player, Metric,
    // Of the report.
    Report, Save, Numbers, Names
}

internal struct StatsArea
{
    internal StatsHit Hit;
    internal int Index;
    internal PanelBox Box;
}

// Something of the game has unfolded below the board, which fades away until that is gone. All
// the way: even a trace of its numbers blurs those below.
internal struct StatsFade
{
    internal const float Seconds = .16f;

    private float _away;

    // Of how solid the board is otherwise.
    internal float Share => 1f - _away;

    // atOnce: it has only just come into sight, so there is nothing to fade from.
    internal void Step(bool aside, float seconds, bool atOnce)
    {
        float to = aside ? 1f : 0f, by = atOnce ? 1f : Math.Max(0f, seconds) / Seconds;
        _away = to > _away ? Math.Min(to, _away + by) : Math.Max(to, _away - by);
    }
}

// What there is to show, and what the pointer is doing.
internal struct StatsScene
{
    internal StatsBoardData Data;
    // All: the rows of a table. Ranked: those that a podium or a track can show.
    internal List<StatsMetric> All, Ranked;
    internal StatsMetric Metric;
    internal bool Open;
    // A player that has been picked out, by seat. -1: nobody.
    internal int Chosen;
    // Where the pointer rests.
    internal StatsHit Hover;
    internal int HoverIndex;
    // A finger needs more room than a pointer.
    internal bool Finger;

    // The screen, and the four cards of the player panel on it: only for what lies among them.
    internal float Width, Height, CardLeft;
    internal float[] CardTop;
    // The place of the button there, and how far its four bars have grown. Without a size
    // there is none.
    internal PanelBox Column;
    internal float[] Grown;

    // Of the report.
    internal string Note;
    internal bool Figures, Nameless;
    // What its first button says.
    internal string Keep;

    // For a card that is not on the screen.
    internal const float Absent = -9999f;

    // Looks the same, as long as it is about the same numbers.
    internal bool Same(in StatsScene other) => Data == other.Data && Metric == other.Metric && Open == other.Open && Chosen == other.Chosen
        && Hover == other.Hover && HoverIndex == other.HoverIndex && Finger == other.Finger && Width == other.Width && Height == other.Height
        && CardLeft == other.CardLeft && Same(CardTop, other.CardTop) && Column.X == other.Column.X && Column.Y == other.Column.Y
        && Column.W == other.Column.W && Same(Grown, other.Grown) && Note == other.Note && Figures == other.Figures
        && Nameless == other.Nameless && Keep == other.Keep;

    private static bool Same(float[] a, float[] b)
    {
        if (a == null || b == null) return a == b;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }
}

// Turns what there is to show into parts and areas. The places are those of the design, in
// which the screen is 977 units high. It knows nothing of the game or of FairyGUI.
internal abstract class StatsBoardLook
{
    // One unit of the design in units of the game, whose screen is 1080 high.
    internal const float Unit = 1.105f;
    internal const float HeadSide = 36f;
    private const int HeadCells = 16;

    // The width of a text. Measured by whoever draws it.
    internal delegate float Ruler(string words, bool digits, float size);

    internal readonly List<StatsPart> Parts = new List<StatsPart>();
    internal readonly List<StatsArea> Areas = new List<StatsArea>();
    protected readonly Ruler Measure;
    protected StatsScene Scene;
    // One unit of the design in pixels of the screen.
    private float _pixels = 1f;
    private int _used;

    protected StatsBoardLook(Ruler ruler) => Measure = ruler;

    internal static StatsBoardLook Of(StatsBoardStyle style, Ruler ruler) => style switch
    {
        StatsBoardStyle.Race => new StatsRace(ruler),
        StatsBoardStyle.Drawer => new StatsDrawer(ruler),
        _ => new StatsPodium(ruler)
    };

    // The places are those of the screen. Otherwise they start at the right end of what is
    // always there, and at its upper edge.
    internal virtual bool OnScreen => false;

    internal void Lay(in StatsScene scene, float pixels)
    {
        Scene = scene;
        _pixels = pixels > 0f ? pixels : 1f;
        _used = 0;
        Areas.Clear();
        Lay();
        // Parts that are left over from before have nothing in them.
        for (int i = _used; i < Parts.Count; i++) Parts[i].Start();
    }

    protected abstract void Lay();

    // The last one is on top.
    internal StatsArea At(float x, float y)
    {
        for (int i = Areas.Count - 1; i >= 0; i--)
        {
            PanelBox box = Areas[i].Box;
            if (x >= box.X && y >= box.Y && x < box.Right && y < box.Bottom) return Areas[i];
        }
        return default;
    }

    // Everything that takes clicks, which is everything that hides the board.
    internal PanelBox Bounds()
    {
        if (Areas.Count == 0) return default;
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (StatsArea area in Areas)
        {
            left = Math.Min(left, area.Box.X);
            top = Math.Min(top, area.Box.Y);
            right = Math.Max(right, area.Box.Right);
            bottom = Math.Max(bottom, area.Box.Bottom);
        }
        return new PanelBox(left, top, right - left, bottom - top);
    }

    protected StatsPart Part(float x = 0f, float y = 0f, bool glides = false, float alpha = 1f)
    {
        if (_used == Parts.Count) Parts.Add(new StatsPart());
        return Parts[_used++].Start(x, y, glides, alpha);
    }

    protected void Area(StatsHit hit, PanelBox box, int index = 0) => Areas.Add(new StatsArea { Hit = hit, Index = index, Box = box });

    protected bool Over(StatsHit hit, int index = 0) => Scene.Hover == hit && Scene.HoverIndex == index;

    // The cells of a head are whole pixels, so it cannot have every size. Rather a little too
    // large than too small.
    protected float Head(float side)
    {
        float cell = Math.Max(1f, (float)Math.Floor(side * _pixels / HeadCells + .58f));
        return cell * HeadCells / _pixels;
    }

    // A number, or whatever stands in its place.
    protected void Number(StatsPart part, string words, float x, float middle, float size, int color, float room = 0f, bool rim = true,
        StatsAlign align = StatsAlign.Middle)
    {
        bool digits = Digits(words);
        size = Fit(words, digits, digits ? size : size * Smaller, room);
        part.Text(words, digits, x, middle, size, color, rim ? Math.Max(1.6f, size * .1f) : 0f, align);
    }

    // The number font has no Chinese characters, and those of the other one look larger.
    private const float Smaller = .88f;

    private static bool Digits(string words)
    {
        foreach (char c in words) if (c >= 128) return false;
        return true;
    }

    protected float NumberWidth(string words, float size)
    {
        bool digits = Digits(words);
        return Measure(words, digits, digits ? size : size * Smaller);
    }

    protected void Word(StatsPart part, string words, float x, float middle, float size, int color, bool rim = true, float room = 0f,
        StatsAlign align = StatsAlign.Left)
    {
        size = Fit(words, false, size, room);
        part.Text(words, false, x, middle, size, color, rim ? Math.Max(1.5f, size * .1f) : 0f, align);
    }

    // Smaller letters, if they do not fit otherwise.
    protected float Fit(string words, bool digits, float size, float room)
    {
        if (room <= 0f) return size;
        float width = Measure(words, digits, size);
        return width <= room ? size : Math.Max(size * .55f, size * room / width);
    }

    // The beginning of a text that is too long. Names can have any length.
    protected string Cut(string words, float size, float room)
    {
        words ??= "";
        if (Measure(words, false, size) <= room) return words;
        for (int length = words.Length - 1; length > 0; length--)
        {
            if (char.IsHighSurrogate(words[length - 1])) continue;
            string shorter = words.Substring(0, length) + "…";
            if (Measure(shorter, false, size) <= room) return shorter;
        }
        return "…";
    }

    protected string NameOf(int seat) => Scene.Data.Players[seat] == null ? "空位" : Scene.Data.Players[seat].Me ? "我" : Scene.Data.Players[seat].Name;

    protected static StatsIcon IconOf(StatsMetric metric)
    {
        switch (metric)
        {
            case StatsMetric.Damage: return StatsIcon.Attack;
            case StatsMetric.Actual: return StatsIcon.Heart;
            case StatsMetric.Kills: return StatsIcon.Skull;
            case StatsMetric.Taken: return StatsIcon.Defense;
            case StatsMetric.Healing: return StatsIcon.Cross;
            case StatsMetric.Transfer: return StatsIcon.Give;
            case StatsMetric.Coins: return StatsIcon.Coin;
            case StatsMetric.Steps: return StatsIcon.Move;
            default: return StatsIcon.Grave;
        }
    }

    protected static int Face(int seat, bool known) => known ? StatsInk.Seat[seat] : StatsInk.Nobody;

    // My own head has a label, because others can have the same character.
    protected void Me(StatsPart part, float x, float y, float scale)
    {
        var box = new PanelBox(x, y, 22f * scale, 19f * scale);
        part.Tag(box, 5f * scale, PanelInk.Lit, 2f, over: true);
        part.Text("我", false, box.MiddleX, box.MiddleY, 13f * scale, PanelInk.Ink, 0f, StatsAlign.Middle);
    }

    protected void Tool(StatsPart part, StatsHit hit, StatsIcon icon, float x, float y)
    {
        var box = new PanelBox(x, y, 36f, 34f);
        part.Round(box, 9f, PanelInk.Ink);
        part.Round(box.Grow(-3f), 6f, Over(hit) ? StatsInk.Mix(StatsInk.Button, PanelInk.Edge, .22f) : StatsInk.Button);
        part.Icon(icon, x + 8f, y + 7f, 20f);
        Area(hit, Scene.Finger ? box.Grow(9f) : box.Grow(3f));
    }

    // A button of the kind that leans and says what it does.
    protected void Label(StatsPart part, StatsHit hit, PanelBox box, string words, float size)
    {
        part.Tag(box, 9f, Over(hit) ? StatsInk.Mix(PanelInk.Lit, PanelInk.Edge, .35f) : PanelInk.Lit, edge: true);
        Word(part, words, box.MiddleX, box.MiddleY, size, PanelInk.Ink, false, box.W - 16f, StatsAlign.Middle);
        Area(hit, Scene.Finger ? box.Grow(10f) : box.Grow(3f));
    }

    // A track of ten cells. With an edge it can stand on the board by itself.
    protected static void Track(StatsPart part, PanelBox at, bool edge)
    {
        const float line = 3f, gap = 2f;
        float radius = at.H * .5f;
        if (edge) part.Round(at.Grow(2f), radius + 2f, PanelInk.Edge);
        part.Round(at, radius, PanelInk.Ink);
        PanelBox inner = at.Grow(-line);
        float cell = (inner.W + gap) / 10f;
        part.Round(inner, inner.H * .5f, StatsInk.LaneLight);
        for (int i = 0; i < 10; i++)
        {
            var box = new PanelBox(inner.X + i * cell, inner.Y, cell - gap, inner.H);
            if (i % 2 == 1)
            {
                // The last one ends as round as the track.
                if (i == 9)
                {
                    part.Round(box, inner.H * .5f, StatsInk.LaneDark);
                    box.W -= inner.H * .5f;
                }
                part.Round(box, 0f, StatsInk.LaneDark);
                part.Stripes(box, 10f, StatsInk.Stripe);
            }
            if (i > 0) part.Round(new PanelBox(inner.X + i * cell - gap, inner.Y, gap, inner.H), 0f, PanelInk.Ink);
        }
    }

    // Players at one place of a track. Those with the same number share it.
    protected sealed class Group
    {
        internal readonly List<int> Seats = new List<int>(4);
        internal long Value;
        internal bool Known;
        // Where they belong, and where there is room for them.
        internal float Want, X;

        internal float Of(int index, float apart) => X + (index - (Seats.Count - 1) * .5f) * apart;
    }

    internal const float Together = 16f;

    // The order in which heads are drawn, and in which those at the same place stand there:
    // my own is the last one, or its label would be behind the others or hide them.
    protected int InFront(int index) => (Math.Max(0, Array.FindIndex(Scene.Data.Players, p => p?.Me == true)) + 1 + index) % StatsBoardData.Seats;

    // gap: how far two groups are apart at least, more if their numbers of this size need it.
    // from, width: where the middle of a head can be.
    protected List<Group> Places(StatsMetric metric, float from, float width, float gap, float size)
    {
        StatsBoardData data = Scene.Data;
        float most = width / (StatsBoardData.Seats - .5f);
        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
            if (data.Players[seat] != null) gap = Math.Max(gap, Math.Min(most, NumberWidth(data.Show(metric, seat), size) + 5f));
        var groups = new List<Group>(4);
        for (int i = 0; i < StatsBoardData.Seats; i++)
        {
            int seat = InFront(i);
            if (data.Players[seat] == null) continue;
            bool known = data.Known(metric, seat);
            long value = data.Value(metric, seat) ?? 0;
            Group group = groups.Find(g => g.Known == known && g.Value == value);
            if (group == null)
            {
                group = new Group { Known = known, Value = value, Want = from + data.Part(metric, seat) * width };
                int at = 0;
                while (at < groups.Count && (groups[at].Known ? known && groups[at].Value < value : true)) at++;
                groups.Insert(at, group);
            }
            group.Seats.Add(seat);
        }
        // They push each other aside until all of them fit. Four of them always do.
        foreach (Group group in groups) group.X = group.Want;
        for (int round = 0; round < 60 && groups.Count > 0; round++)
        {
            bool moved = false;
            for (int i = 1; i < groups.Count; i++)
            {
                float missing = gap + Wide(groups[i]) + Wide(groups[i - 1]) - (groups[i].X - groups[i - 1].X);
                if (missing <= .05f) continue;
                groups[i - 1].X -= missing * .5f;
                groups[i].X += missing * .5f;
                moved = true;
            }
            Group first = groups[0], last = groups[groups.Count - 1];
            if (first.X < from + Wide(first)) first.X = from + Wide(first);
            if (last.X > from + width - Wide(last)) last.X = from + width - Wide(last);
            if (!moved) break;
        }
        return groups;
    }

    // Half of what several heads in one place need more than one.
    private static float Wide(Group group) => (group.Seats.Count - 1) * Together * .5f;

    // The points under the heads show the exact place.
    protected static void Points(StatsPart part, Group group, float middle)
    {
        for (int i = 0; i < group.Seats.Count; i++)
        {
            float x = group.Want + (i - (group.Seats.Count - 1) * .5f) * 5f;
            part.Round(new PanelBox(x - 5f, middle - 5f, 10f, 10f), 5f, PanelInk.Ink);
            part.Round(new PanelBox(x - 3f, middle - 3f, 6f, 6f), 3f, Face(group.Seats[i], group.Known));
        }
    }

    // How often somebody died, where only what can be ranked has a place of its own.
    protected void Deaths(StatsPart part, float x, float middle)
    {
        part.Icon(StatsIcon.Grave, x, middle - 11f, 22f);
        x += 30f;
        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
        {
            if (Scene.Data.Players[seat] == null) continue;
            part.Round(new PanelBox(x, middle - 6f, 12f, 12f), 6f, PanelInk.Ink);
            part.Round(new PanelBox(x + 2f, middle - 4f, 8f, 8f), 4f, StatsInk.Seat[seat]);
            long deaths = Scene.Data.Value(StatsMetric.Deaths, seat) ?? 0;
            Number(part, Scene.Data.Show(StatsMetric.Deaths, seat), x + 17f, middle, 18f, deaths > 0 ? StatsInk.Bad : StatsInk.Quiet, 32f, align: StatsAlign.Left);
            x += 52f;
        }
    }
}

// Four pillars, as high as the numbers are large. A click on one of them pulls a table out from
// under them, whose head they are then.
internal sealed class StatsPodium : StatsBoardLook
{
    internal const float Width = 202f, High = 62f, Lowest = 14f;
    private const float Base = 112f, Step = 49f, OpenStep = 70f, Names = 110f, Row = 36f, Between = 7f, Foot = 57f;
    // What of a pillar can be seen when it is as high as it gets, and what is hidden below.
    private const float Long = High + 12f;

    internal StatsPodium(Ruler ruler) : base(ruler)
    {
    }

    protected override void Lay()
    {
        StatsBoardData data = Scene.Data;
        bool open = Scene.Open;
        float width = open ? Names + OpenStep * 4f + 8f : Width, left = -width, step = open ? OpenStep : Step;
        float height = open ? TableHeight() : High;

        // The pillars come first: they stand behind the plate, and a low one goes down there.
        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
        {
            bool known = data.Known(Scene.Metric, seat);
            float middle = left + (open ? Names + 4f : 3f) + step * (seat + .5f);
            float high = Lowest + (High - Lowest) * data.Part(Scene.Metric, seat);
            bool faint = open && Scene.Chosen >= 0 && Scene.Chosen != seat;
            StatsPart pillar = Part(middle, Base - high, true, faint ? .35f : 1f);
            Pillar(pillar, seat, known, !open && Over(StatsHit.Player, seat));
            Area(StatsHit.Player, new PanelBox(middle - step * .5f, Base - high - 42f, step, high + 42f + (open ? 0f : 32f)), seat);
        }

        StatsPart plate = Part();
        plate.Plate(new PanelBox(left, Base, width, height), 14f);
        // Behind the pillars for a click as well: their lower ends reach into it.
        Areas.Insert(0, new StatsArea { Hit = StatsHit.Block, Box = new PanelBox(left - 4f, Base - 4f, width + 8f, height + 8f) });
        if (open) Table(left, width);
        else Closed(plate, left);
    }

    private void Pillar(StatsPart part, int seat, bool known, bool lit)
    {
        int face = Face(seat, known), deep = known ? StatsInk.Deep[seat] : StatsInk.NobodyDeep;
        part.Round(new PanelBox(-20f, 0f, 40f, Long), 3f, PanelInk.Ink);
        var body = new PanelBox(-17f, 0f, 34f, Long - 3f);
        part.Round(body, 0f, face);
        part.Dots(new PanelBox(-17f, 8f, 34f, Long - 11f), 6.4f, StatsInk.Mix(face, PanelInk.Ink, .5f));
        // It stands on a round step, like the ones on the board.
        part.Oval(new PanelBox(-23f, -6.6f, 46f, 17f), PanelInk.Ink);
        part.Oval(new PanelBox(-20f, -3.9f, 40f, 11.4f), deep);
        part.Oval(new PanelBox(-23f, -11f, 46f, 17f), PanelInk.Ink);
        part.Oval(new PanelBox(-20f, -8.2f, 40f, 11.4f), lit ? StatsInk.Mix(face, PanelInk.Edge, .45f) : face);
        if (Scene.Data.Players[seat] == null) return;
        float side = Head(HeadSide);
        part.Head(seat, 0f, 0f, side, known);
        if (Scene.Data.Players[seat].Me) Me(part, 7f, -side - 2f, 1.12f);
    }

    // At rest: one number for everybody, and what it is about.
    private void Closed(StatsPart plate, float left)
    {
        StatsBoardData data = Scene.Data;
        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
        {
            float x = left + 3f + Step * seat;
            if (data.Players[seat]?.Me == true) plate.Round(new PanelBox(x + 1f, Base + 3f, Step - 2f, 29f), 8f, StatsInk.Mine);
            Number(plate, data.Show(Scene.Metric, seat), x + Step * .5f, Base + 17.5f, 23f,
                data.Best(Scene.Metric, seat) ? PanelInk.Lit : data.Known(Scene.Metric, seat) ? PanelInk.Text : StatsInk.Quiet, Step - 5f);
        }
        float middle = Base + 46f, wide = Width * .5f, extra = Scene.Finger ? 26f : 6f;
        foreach (StatsHit hit in new[] { StatsHit.Previous, StatsHit.Next })
        {
            bool next = hit == StatsHit.Next;
            float x = next ? left + Width - 28f : left + 4f;
            if (Over(hit)) plate.Round(new PanelBox(x, middle - 13f, 24f, 26f), 7f, StatsInk.Mine);
            plate.Icon(next ? StatsIcon.Right : StatsIcon.Left, x + 3f, middle - 9f, 18f);
            Area(hit, new PanelBox(next ? left + wide : left, Base + 32f, wide, High - 32f + extra));
        }
        string name = StatsBoardData.Name(Scene.Metric);
        float text = Measure(name, false, 17f), from = left + wide - (text + 25f) * .5f;
        plate.Icon(IconOf(Scene.Metric), from, middle - 11f, 22f);
        Word(plate, name, from + 25f, middle, 17f, PanelInk.Text);

        if (Scene.Hover != StatsHit.Player || Scene.HoverIndex < 0 || data.Players[Scene.HoverIndex] == null) return;
        // Who it is, and how close.
        var box = new PanelBox(left, Base + High + 10f, Width, 34f);
        StatsPart tip = Part();
        tip.Plate(box, 10f);
        tip.Round(new PanelBox(box.X, box.Y, 20f, box.H), 10f, StatsInk.Seat[Scene.HoverIndex]);
        tip.Round(new PanelBox(box.X + 9f, box.Y, 14f, box.H), 0f, PanelInk.Ink);
        tip.Round(new PanelBox(box.X + 12f, box.Y, 14f, box.H), 0f, PanelInk.Plate);
        string gap = data.Gap(Scene.Metric, Scene.HoverIndex);
        float room = Width - 26f, rest = room - Measure(" " + gap, false, 15f);
        Word(tip, Cut(NameOf(Scene.HoverIndex), 15f, Math.Max(34f, rest)) + " " + gap, box.X + 12f + (Width - 12f) * .5f, box.MiddleY, 15f,
            PanelInk.Text, false, room, StatsAlign.Middle);
    }

    private float TableHeight()
    {
        int lines = 0;
        for (int i = 1; i < Scene.All.Count; i++) if (Parted(i)) lines++;
        return 9f + Row * Scene.All.Count + Between * lines + Foot;
    }

    // What belongs together stands together.
    private bool Parted(int row) => row > 0 && (int)Scene.All[row] / 3 != (int)Scene.All[row - 1] / 3;

    private void Table(float left, float width)
    {
        StatsBoardData data = Scene.Data;
        StatsPart back = Part(), front = Part();
        float y = Base + 9f;
        for (int i = 0; i < Scene.All.Count; i++)
        {
            StatsMetric metric = Scene.All[i];
            if (Parted(i))
            {
                back.Round(new PanelBox(left + 12f, y + 2f, width - 24f, 3f), 1.5f, PanelInk.Ink);
                y += Between;
            }
            bool ranked = StatsBoardData.Ranked(metric), on = metric == Scene.Metric;
            var line = new PanelBox(left + 6f, y, width - 12f, Row - 1f);
            if (on) back.Round(line, 9f, StatsInk.Chosen);
            else if (ranked && Over(StatsHit.Metric, (int)metric)) back.Round(line, 9f, StatsInk.Mix(PanelInk.Plate, StatsInk.Chosen, .55f));
            string name = StatsBoardData.Name(metric);
            float middle = line.MiddleY;
            if (on) back.Tag(new PanelBox(line.X + 1f, y + 2f, 40f + Measure(name, false, 18f), 31f), 7f, PanelInk.Lit);
            front.Icon(IconOf(metric), line.X + 6f, middle - 12.5f, 25f);
            Word(front, name, line.X + 34f, middle, 18f, on ? PanelInk.Ink : ranked ? PanelInk.Text : PanelInk.Soft, !on, Names - 42f);
            for (int seat = 0; seat < StatsBoardData.Seats; seat++)
            {
                float x = left + Names + 4f + OpenStep * (seat + .5f);
                bool best = data.Best(metric, seat), faint = Scene.Chosen >= 0 && Scene.Chosen != seat;
                int paper = on ? StatsInk.Chosen : PanelInk.Plate;
                if (best) back.Tag(new PanelBox(x - 28f, y + 3f, 56f, 29f), 7f, Faint(StatsInk.Seat[seat], paper, faint), faint ? 0f : 3f);
                long value = data.Value(metric, seat) ?? 0;
                int ink = best ? PanelInk.Ink : value == 0 ? StatsInk.Quiet : ranked ? PanelInk.Text : StatsInk.Bad;
                Number(front, data.Show(metric, seat), x, middle, 21f, Faint(ink, paper, faint), best ? 46f : 62f, !best && !faint);
            }
            if (ranked) Area(StatsHit.Metric, line, (int)metric);
            y += Row;
        }
        back.Round(new PanelBox(left, y + 5f, width, 2f), 0f, PanelInk.Ink);
        string words = Scene.Chosen >= 0 && data.Players[Scene.Chosen] != null
            ? Cut(NameOf(Scene.Chosen), 15f, 110f) + "：" + StatsBoardData.Name(Scene.Metric) + data.Gap(Scene.Metric, Scene.Chosen)
            : StatsBoardData.Meaning(Scene.Metric);
        Word(front, words, left + 16f, y + 29f, 15f, PanelInk.Soft, false, width - 122f);
        Tool(back, StatsHit.Settings, StatsIcon.Gear, left + width - 92f, y + 12f);
        Tool(back, StatsHit.Close, StatsIcon.Close, left + width - 46f, y + 12f);
    }

    // Opaque, or the board would shine through.
    private static int Faint(int color, int paper, bool faint) => faint ? StatsInk.Mix(color, paper, .72f) : color;
}

// Everybody on one track. Opened, there is one for every number.
internal sealed class StatsRace : StatsBoardLook
{
    private const float Left = -432f, TrackLeft = -306f, TrackWide = 306f, Lane = 58f, Foot = 62f, OpenWide = 510f;

    internal StatsRace(Ruler ruler) : base(ruler)
    {
    }

    protected override void Lay()
    {
        if (Scene.Open) Lanes();
        else Closed();
    }

    private void Closed()
    {
        StatsMetric metric = Scene.Metric;
        StatsPart back = Part();
        // A click on the name is for the next one, everything else opens it.
        Area(StatsHit.Open, new PanelBox(TrackLeft - 8f, -6f, TrackWide + 16f, 100f + (Scene.Finger ? 10f : 0f)));
        var tag = new PanelBox(Left, 34f, 108f, 40f);
        back.Tag(tag, 7f, Over(StatsHit.Next) ? StatsInk.Mix(PanelInk.Lit, PanelInk.Edge, .35f) : PanelInk.Lit, edge: true);
        back.Icon(IconOf(metric), Left + 9f, 40.5f, 27f);
        Word(back, StatsBoardData.Name(metric), Left + 40f, tag.MiddleY, 22f, PanelInk.Ink, false, 58f);
        Area(StatsHit.Next, Scene.Finger ? tag.Grow(12f) : tag.Grow(4f));
        if (Over(StatsHit.Open)) back.Round(new PanelBox(TrackLeft, 42f, TrackWide, 22f).Grow(4.5f), 15.5f, PanelInk.Lit);
        Track(back, new PanelBox(TrackLeft, 42f, TrackWide, 22f), true);

        float side = Head(HeadSide);
        List<Group> groups = Places(metric, TrackLeft + 16f, TrackWide - 34f, 44f, 24f);
        StatsPart points = Part();
        var places = new float[StatsBoardData.Seats];
        var known = new bool[StatsBoardData.Seats];
        var crowned = new bool[StatsBoardData.Seats];
        foreach (Group group in groups)
        {
            Points(points, group, 53f);
            for (int i = 0; i < group.Seats.Count; i++)
            {
                int seat = group.Seats[i];
                places[seat] = group.Of(i, Together);
                known[seat] = group.Known;
                crowned[seat] = i == group.Seats.Count - 1 && Scene.Data.Best(metric, seat);
            }
            Number(points, Scene.Data.Show(metric, group.Seats[0]), group.X, 81f, 24f,
                !group.Known ? PanelInk.Soft : Scene.Data.Best(metric, group.Seats[0]) ? PanelInk.Lit : PanelInk.Text, 74f);
        }
        // One part for each seat, so that a head slides to its new place and not to that of
        // somebody else.
        for (int i = 0; i < StatsBoardData.Seats; i++)
        {
            int seat = InFront(i);
            StatsPart part = Part(places[seat], 44f, true);
            StatsPlayer player = Scene.Data.Players[seat];
            if (player == null) continue;
            part.Head(seat, 0f, 0f, side, known[seat]);
            if (player.Me) Me(part, 7f, -side - (crowned[seat] ? -6f : 2f), 1.12f);
            if (crowned[seat]) part.Icon(StatsIcon.Crown, -11f, -side - 17f, 22f, true);
        }
    }

    private void Lanes()
    {
        const float left = -OpenWide, top = 4f, track = left + 128f, wide = 350f;
        List<StatsMetric> lanes = Scene.Ranked;
        float height = Lane * lanes.Count + Foot;
        bool deaths = false;
        foreach (StatsMetric metric in Scene.All) deaths |= metric == StatsMetric.Deaths;
        var box = new PanelBox(left, top, OpenWide, height);
        StatsPart back = Part(), front = Part();
        back.Plate(box, 14f);
        Area(StatsHit.Block, box.Grow(4f));
        float side = Head(27f);
        for (int i = 0; i < lanes.Count; i++)
        {
            StatsMetric metric = lanes[i];
            float y = top + 8f + Lane * i;
            bool on = metric == Scene.Metric;
            var line = new PanelBox(left + 6f, y + 1f, OpenWide - 12f, Lane - 2f);
            if (on) back.Round(line, 9f, StatsInk.Chosen);
            else if (Over(StatsHit.Metric, (int)metric)) back.Round(line, 9f, StatsInk.Mix(PanelInk.Plate, StatsInk.Chosen, .55f));
            string name = StatsBoardData.Name(metric);
            if (on) back.Tag(new PanelBox(left + 14f, y + 14f, 44f + Measure(name, false, 19f), 34f), 7f, PanelInk.Lit);
            back.Icon(IconOf(metric), left + 20f, y + 18f, 26f);
            Word(back, name, left + 50f, y + 31f, 19f, on ? PanelInk.Ink : PanelInk.Text, !on, 68f);
            Track(back, new PanelBox(track, y + 30f, wide, 12f), false);
            foreach (Group group in Places(metric, track + 14f, wide - 28f, 38f, 16f))
            {
                Points(front, group, y + 36f);
                for (int k = 0; k < group.Seats.Count; k++)
                {
                    int seat = group.Seats[k];
                    float x = group.Of(k, Together);
                    front.Head(seat, x, y + 32f, side, group.Known);
                    if (on && Scene.Data.Players[seat].Me) Me(front, x + 6f, y + 31f - side, .9f);
                }
                Number(front, Scene.Data.Show(metric, group.Seats[0]), group.X, y + 49f, 16f,
                    Scene.Data.Best(metric, group.Seats[0]) ? PanelInk.Lit : group.Known ? PanelInk.Text : PanelInk.Soft, 60f);
            }
            Area(StatsHit.Metric, line, (int)metric);
        }
        float foot = top + Lane * lanes.Count + 35f;
        if (deaths) Deaths(front, left + 18f, foot);
        else Word(front, "点击一项，平时就显示这一项", left + 18f, foot, 15f, PanelInk.Soft, false, OpenWide - 130f);
        Tool(back, StatsHit.Settings, StatsIcon.Gear, left + OpenWide - 92f, foot - 17f);
        Tool(back, StatsHit.Close, StatsIcon.Close, left + OpenWide - 46f, foot - 17f);
    }
}

// A ribbon for every row of the player panel, as long as a key is held. Otherwise there is
// only a button below those of the game.
internal sealed class StatsDrawer : StatsBoardLook
{
    // From the left edge of a card: past the card of the hand.
    private const float From = 364f, High = 88f, Below = 43f, Head0 = 60f, Most = 98f;
    // Of the bars in the button, in the units of SideColumnPlace.Cell.
    private const float BarWide = 10f, BarStep = 14.5f, BarLeast = 8f, BarMost = 41f, BarFoot = 5f, Letters = 27f, LettersAt = 28f;

    internal StatsDrawer(Ruler ruler) : base(ruler)
    {
    }

    internal override bool OnScreen => true;

    protected override void Lay()
    {
        Button();
        if (Scene.Open) Ribbons();
    }

    // It looks like those of the game above it. Its picture is the podium of right now: gray, and
    // in the colors of the players as soon as somebody is about to use it.
    private void Button()
    {
        StatsPart part = Part(Scene.Column.MiddleX, Scene.Column.MiddleY);
        if (Scene.Column.W <= 0f) return;
        float scale = Scene.Column.W / SideColumnPlace.Cell;
        bool lit = Scene.Open, colored = Over(StatsHit.Open);
        part.X += SideColumnDraw.AsideX * scale;
        part.Y += SideColumnDraw.AsideY * scale;
        part.Frame(scale, lit);
        int ink = lit ? SideColumnDraw.LitInk : SideColumnDraw.Ink;
        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
        {
            float grown = Scene.Grown == null ? 1f : Scene.Grown[seat];
            float high = (BarLeast + (BarMost - BarLeast) * Scene.Data.Part(Scene.Metric, seat)) * grown;
            if (high < 1f) continue;
            var bar = new PanelBox((-1.5f * BarStep - BarWide * .5f + BarStep * seat) * scale, (BarFoot - high) * scale, BarWide * scale, high * scale);
            part.Round(bar, 2.2f * scale, lit ? StatsInk.Deep[seat] : colored ? StatsInk.Seat[seat] : ink);
        }
        Word(part, "统计", 0f, LettersAt * scale, Letters * scale, ink, false, 0f, StatsAlign.Middle);
        // The places of a column touch each other, so a finger does not get more either.
        Area(StatsHit.Open, Scene.Column);
    }

    private void Ribbons()
    {
        StatsBoardData data = Scene.Data;
        List<StatsMetric> all = Scene.All;
        float left = Scene.CardLeft + From, room = Scene.Width - left - 26f - 58f - 78f;
        float cell = Math.Min(Most, room / all.Count), width = cell * all.Count + 26f, wide = cell - 14f;
        int first = 0;
        while (first < StatsBoardData.Seats - 1 && Scene.CardTop[first] == StatsScene.Absent) first++;
        if (Scene.CardTop[first] == StatsScene.Absent) return;
        float top = Scene.CardTop[first] - 3f;

        StatsPart head = Part();
        var title = new PanelBox(left, top, width, Head0);
        head.Plate(title, 10f);
        Area(StatsHit.Block, title.Grow(4f));
        for (int i = 0; i < all.Count; i++)
        {
            float x = left + 16f + cell * i;
            head.Icon(IconOf(all[i]), x + 4f, top + 4f, 25f);
            Word(head, StatsBoardData.Name(all[i]), x + 32f, top + 16.5f, 18f, PanelInk.Text, true, cell - 36f);
        }

        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
        {
            if (Scene.CardTop[seat] == StatsScene.Absent || data.Players[seat] == null) continue;
            StatsPart back = Part(), front = Part();
            var ribbon = new PanelBox(left, Scene.CardTop[seat] + Below, width, High);
            back.Plate(ribbon, 10f);
            back.Round(new PanelBox(ribbon.X, ribbon.Y, 20f, High), 10f, StatsInk.Seat[seat]);
            back.Round(new PanelBox(ribbon.X + 10f, ribbon.Y, 14f, High), 0f, PanelInk.Ink);
            back.Round(new PanelBox(ribbon.X + 13f, ribbon.Y, 14f, High), 0f, PanelInk.Plate);
            Area(StatsHit.Block, ribbon.Grow(4f));
            for (int i = 0; i < all.Count; i++)
            {
                StatsMetric metric = all[i];
                float x = ribbon.X + 22f + cell * i, middle = ribbon.Y + (StatsBoardData.Ranked(metric) ? 33f : 44f);
                bool best = data.Best(metric, seat);
                long value = data.Value(metric, seat) ?? 0;
                if (i > 0) back.Round(new PanelBox(x - 8f, ribbon.Y + 12f, 2f, High - 24f), 0f, PanelInk.Ink);
                if (best) back.Tag(new PanelBox(x, middle - 20f, wide, 40f), 7f, StatsInk.Seat[seat]);
                int ink = best ? PanelInk.Ink : value == 0 ? StatsInk.Quiet : StatsBoardData.Ranked(metric) ? PanelInk.Text : StatsInk.Bad;
                Number(front, data.Show(metric, seat), x + wide * .5f, middle, 28f, ink, best ? wide - 12f : wide, !best);
                if (!StatsBoardData.Ranked(metric)) continue;
                back.Round(new PanelBox(x, ribbon.Y + 62f, wide, 13f), 4f, PanelInk.Ink);
                float full = (wide - 4f) * data.Part(metric, seat);
                if (full < 3f) continue;
                var bar = new PanelBox(x + 2f, ribbon.Y + 64f, full, 9f);
                back.Round(bar, 2f, StatsInk.Seat[seat]);
                if (full > 12f) back.Dots(new PanelBox(bar.X, bar.Y, full - 1f, 9f), 4.6f, StatsInk.Mix(StatsInk.Seat[seat], PanelInk.Ink, .5f), true);
            }
        }

        var close = new PanelBox(left + width + 12f, top, 44f, 44f);
        head.Plate(close, 11f, Over(StatsHit.Close) ? StatsInk.Button : PanelInk.Plate);
        head.Icon(StatsIcon.Close, close.X + 10f, close.Y + 10f, 24f);
        Area(StatsHit.Close, close.Grow(Scene.Finger ? 10f : 4f));
    }
}
