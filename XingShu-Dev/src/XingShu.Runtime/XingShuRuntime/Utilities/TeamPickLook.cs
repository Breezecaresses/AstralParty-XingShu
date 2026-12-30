using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal enum TeamPickStyle
{
    // Behind the hand of whoever chooses, on the left.
    Beside,
    // Slips of paper on the right.
    Slip
}

internal enum TeamPickKind
{
    Shop,
    Chips,
    Cards
}

// One of the things somebody chooses from.
internal sealed class TeamPickThing
{
    internal int Id, Cost = -1, Quality;
    internal bool Defends, Picked;
    // By the names its picture can have in the game, from the best one down.
    internal List<string> Pictures = new List<string>();
}

// What somebody chooses from, and how it went.
internal sealed class TeamPickOffer
{
    internal long Sequence, Player;
    internal TeamPickKind Kind;
    // Seat gives the color.
    internal int Seat, Price = -1;
    // Of whoever chooses, and of whoever gets the money or the card.
    internal string Head, GaveHead;
    internal bool Done, Gives;
    internal readonly List<TeamPickThing> Things = new List<TeamPickThing>();

    internal int Picks
    {
        get
        {
            int count = 0;
            foreach (TeamPickThing thing in Things) if (thing.Picked) count++;
            return count;
        }
    }

    internal bool Buys => Kind == TeamPickKind.Shop;

    // It says who gets it. A card that nobody has taken in the end goes to nobody.
    internal bool Passes => Gives && (Buys || !Done || Picks > 0);

    // The only words there are. What has been taken says so itself.
    internal string Said => Passes ? Buys ? "转给" : "给" : !Done || Picks > 0 ? "" : Buys ? "没买" : "没选";

    // Something else has been taken instead. As long as nothing has, all of them stay as they are.
    internal bool PassedOver(TeamPickThing thing) => Done && !thing.Picked && Picks > 0;
}

internal struct TeamPickText
{
    internal string Words;
    // Where it starts or what it is centered on.
    internal float X, Baseline, Rim;
    internal int Size, Color;
    internal bool Digits;
    internal StatsAlign Align;
}

internal struct TeamPickPicture
{
    internal int Thing;
    internal PanelBox Box;
    // 0 for a chip, which is round and has a ring in the color of its quality.
    internal float Corner;
    internal bool Faint;
}

internal struct TeamPickHead
{
    internal string Picture;
    internal float X, Y, Cell;
}

// The offer of one player in one piece, from the corner it is laid out from. Independent of
// FairyGUI, so that tests and pictures can be made from the same code.
internal sealed class TeamPickSheet
{
    // From the bottom up: paper, pictures, heads, what lies on them, texts. The cross has one of its
    // own because it changes with the pointer.
    internal readonly PanelMesh Under = new PanelMesh(), Over = new PanelMesh(), Cross = new PanelMesh();
    internal readonly List<TeamPickPicture> Pictures = new List<TeamPickPicture>();
    internal readonly List<TeamPickHead> Heads = new List<TeamPickHead>();
    internal readonly List<TeamPickText> Texts = new List<TeamPickText>();
    // Paper: without what sticks out. Bounds: with it. Close: where a click on the cross counts.
    internal PanelBox Paper, Bounds, CrossBox, Close;

    internal void Clear(float pixel)
    {
        Under.Clear(pixel);
        Over.Clear(pixel);
        Cross.Clear(pixel);
        Pictures.Clear();
        Heads.Clear();
        Texts.Clear();
        Paper = Bounds = CrossBox = Close = default;
    }
}

internal static class TeamPickInk
{
    internal const int Paper = 0xFFFFFF, PaperDots = 0xCFC8DF;
    // How much is left to see of what has been passed over.
    internal const float Left = .62f;
    // By the seat, as on the player panel: red, green, blue and orange.
    private static readonly int[] Faces = { 0xF0444A, 0x7ED23C, 0x3F82F2, 0xFFAB3A }, Shades = { 0xC22A35, 0x5AA826, 0x2B60C4, 0xDD8420 };

    internal static int Face(int seat) => Faces[Seat(seat)];

    internal static int Dots(int seat) => Shades[Seat(seat)];

    // As it looks through the paper.
    internal static int Faint(int color)
    {
        int mixed = 0;
        for (int shift = 0; shift <= 16; shift += 8) mixed |= (int)(255f + ((color >> shift & 255) - 255f) * Left) << shift;
        return mixed;
    }

    private static int Seat(int seat) => seat < 0 || seat >= Faces.Length ? 2 : seat;
}

// Lays out and draws an offer. Everything stays where it is when somebody has chosen: what has been taken
// gets a frame and a tick, and the rest becomes faint. scale: how many units of the screen a unit of the design has.
internal sealed class TeamPickLook
{
    // Of the design, which is made for a screen with 1080 lines.
    internal const float FromHand = 24f, FirstTop = 166f, SlipTop = 296f, Gap = 5f, SlipGap = 8f;
    // The player panel: how far it reaches with a full hand, and the middle of a hand in its row.
    internal const float RowsRight = 585f, InRow = PanelTray.MiddleY - 2f;
    private const float FirstRow = 100f;
    private const float Line = 3f, Lean = 8f, Side = 56f, SlipSide = 52f, Between = 7f, Words = 18f, Tooth = 7f;
    private const int Teeth = 16, Most = 6;

    private readonly Func<string, bool, float, float> _measure;
    private TeamPickSheet _sheet;
    private TeamPickOffer _offer;
    private float _k, _pixel, _line, _cell;
    private bool _finger;

    // measure: how wide a text is, in digits or words, at a size.
    internal TeamPickLook(Func<string, bool, float, float> measure) => _measure = measure;

    // Of a row that cannot be asked for it.
    internal static float RowMiddle(int row) => FirstRow + row * PanelGrid.Pitch + InRow;

    // attached: it lies next to the row it belongs to. cell: how large a pixel of a head is.
    internal void Lay(TeamPickSheet sheet, TeamPickOffer offer, TeamPickStyle style, float scale, float pixel, float cell, bool attached, bool finger)
    {
        _sheet = sheet;
        _offer = offer;
        _k = scale;
        _pixel = pixel;
        _cell = cell;
        _finger = finger;
        _line = PanelGrid.Thick(Line * scale, pixel);
        sheet.Clear(pixel);
        if (style == TeamPickStyle.Beside) Beside(attached);
        else Slip();
    }

    internal static void Cross(TeamPickSheet sheet, bool lit, float scale)
    {
        PanelMesh mesh = sheet.Cross;
        PanelBox box = sheet.CrossBox;
        mesh.Clear(sheet.Under.Pixel);
        float lean = 3f * scale, line = PanelGrid.Thick(Line * scale, mesh.Pixel);
        float[] corners = Corners(box.X, box.Y, box.W - lean, box.H, lean);
        mesh.Rounded(corners, line, PanelInk.Ink);
        mesh.Rounded(corners, 0f, lit ? PanelInk.Lit : TeamPickInk.Paper);
        float reach = box.H * .22f, half = 1.8f * scale, x = box.MiddleX, y = box.MiddleY;
        mesh.Stroke(x - reach, y - reach, x + reach, y + reach, half, PanelInk.Ink);
        mesh.Stroke(x + reach, y - reach, x - reach, y + reach, half, PanelInk.Ink);
    }

    // x = 0 is where the paper begins, y = 0 the middle of the row.
    private void Beside(bool attached)
    {
        const float high = 42f, top = -high * .5f;
        float block = Priced ? 36f : 18f, start = block + 14f, side = Fitting(Side);
        // The paper comes first, so how wide it is has to be known by now.
        float whole = End(start, side) + 38f;
        Paper(0f, top, whole, high);
        Edge(attached, 0f);
        Block(top, block, high);
        Point(attached);
        if (Priced)
        {
            Coin(block * .5f - 8f, -18f, 19f);
            Number(_offer.Price, block * .5f + 1f, 17f, 17, StatsAlign.Middle);
        }
        Fill(start, 0f, side);
        Close(whole - 29f, -12f, 24f);
        float reach = Math.Max(side * .5f + 6f, high * .5f + Line + 1f);
        Around(attached ? -18f : -38f, -reach, whole + Lean + Line + 1f, reach);
        _sheet.Paper = Box(0f, top, whole, high);
    }

    // x = 0, y = 0 is the upper left corner of the paper.
    private void Slip()
    {
        const float high = 62f, block = 50f, start = block + 15f;
        float side = Fitting(SlipSide), w = End(start, side) + 34f;
        Ticket(w, high, Tooth);
        _sheet.Under.Rounded(new[] { U(block), 0f, U(block + 6f), 0f, U(block - 2f), U(high), U(block - 8f), U(high) }, _line, PanelInk.Ink);
        _sheet.Under.Rounded(new[] { 0f, 0f, U(block + 6f), 0f, U(block - 2f), U(high), 0f, U(high) }, 0f, TeamPickInk.Face(_offer.Seat));
        Dots(_sheet.Under, 0f, 0f, block - 2f, high, 0f, Lean, TeamPickInk.Dots(_offer.Seat));
        Face(_offer.Head, 8f, Priced ? 3f : 14f);
        if (Priced)
        {
            Coin(5f, 39f, 19f);
            Number(_offer.Price, 26f, 56f, 18, StatsAlign.Left);
        }
        Fill(start, high * .5f, side);
        Close(w - 29f, 19f, 23f);
        Around(-Line - 1f, -Line - 1f, w + Line + 1f, high + Tooth + Line + 1f);
        _sheet.Paper = Box(0f, 0f, w, high);
    }

    private bool Priced => _offer.Buys && _offer.Price > 0;

    // Many of them become smaller.
    private float Fitting(float side)
    {
        int count = _offer.Things.Count;
        return count <= Most ? side : Math.Max(side * .62f, side * Most / count);
    }

    // Where it ends what Fill puts there.
    private float End(float x, float side)
    {
        x += _offer.Things.Count * (side + Between);
        string said = _offer.Said;
        if (said.Length > 0) x += Wide(said, Words) + 10f;
        return _offer.Passes ? x + 38f : x;
    }

    private void Fill(float x, float middle, float side)
    {
        for (int i = 0; i < _offer.Things.Count; i++)
        {
            if (_offer.Kind == TeamPickKind.Chips) Chip(i, x, middle - side * .5f, side);
            else Card(i, x, middle - side * .5f, side);
            x += side + Between;
        }
        string said = _offer.Said;
        if (said.Length == 0) return;
        Write(said, x + 2f, middle + Words * .36f, Words, PanelInk.Ink);
        if (_offer.Passes) Face(_offer.GaveHead, x + Wide(said, Words) + 8f, middle - 17f);
    }

    // ── Pieces ──

    private float U(float value) => value * _k;

    private PanelBox Box(float x, float y, float w, float h) => new PanelBox(U(x), U(y), U(w), U(h));

    // Of the design. The letters have a whole size on the screen.
    private float Wide(string text, float size) => _measure(text, false, PanelGrid.Font(U(size))) / _k;

    private void Around(float left, float top, float right, float bottom) => _sheet.Bounds = Box(left, top, right - left, bottom - top);

    private void Close(float x, float y, float side)
    {
        _sheet.CrossBox = Box(x, y, side + 3f, side);
        // A finger needs more room than an arrow.
        _sheet.Close = _sheet.CrossBox.Grow(_finger ? Math.Max(0f, (52f - U(side)) * .5f) : U(6f));
        Cross(_sheet, false, _k);
    }

    private static float[] Corners(float x, float y, float w, float h, float lean) =>
        new[] { x + lean, y, x + w + lean, y, x + w, y + h, x, y + h };

    // A slanted plate with three rows of printed dots at its lower edge, as the game has them.
    private void Pane(PanelMesh mesh, float x, float y, float w, float h, float lean, int face, int dots)
    {
        float[] corners = Corners(U(x), U(y), U(w), U(h), U(lean));
        mesh.Rounded(corners, _line, PanelInk.Ink);
        mesh.Rounded(corners, 0f, face);
        if (dots >= 0) Dots(mesh, x, y, w, h, lean, lean, dots);
    }

    private void Dots(PanelMesh mesh, float x, float y, float w, float h, float leanLeft, float leanRight, int color)
    {
        for (int row = 0; row < 3; row++)
        {
            float radius = 2.5f - row * .6f, up = 4f + row * 5.2f;
            float from = x + leanLeft * up / h + radius + 1f, to = x + w + leanRight * up / h - radius - 1f;
            for (float at = x + 5f + row % 2 * 3.2f; at <= to; at += 6.4f)
                if (at >= from) mesh.Dot(U(at), U(y + h - up), U(radius), color);
        }
    }

    private void Paper(float x, float y, float w, float h) => Pane(_sheet.Under, x, y, w, h, Lean, TeamPickInk.Paper, TeamPickInk.PaperDots);

    private void Block(float top, float w, float h) =>
        Pane(_sheet.Under, 0f, top, w, h, Lean, TeamPickInk.Face(_offer.Seat), TeamPickInk.Dots(_offer.Seat));

    // An arrow to the row it belongs to. Away from that one, only a face says whose it is.
    private void Edge(bool attached, float middle)
    {
        if (!attached) return;
        _sheet.Under.Rounded(new[] { U(-13f), U(middle + 2f), U(4f), U(middle - 10f), U(4f), U(middle + 14f) }, _line, PanelInk.Ink);
    }

    private void Point(bool attached)
    {
        if (attached) _sheet.Under.Wedge(U(-13f), U(2f), U(7f), U(-11.5f), U(4.5f), U(15f), TeamPickInk.Face(_offer.Seat));
        else Face(_offer.Head, -30f, -17f);
    }

    // The lower edge is torn off.
    private void Ticket(float w, float h, float tooth)
    {
        PanelMesh mesh = _sheet.Under;
        float step = U(w) / Teeth, bottom = U(h);
        mesh.Rounded(new[] { 0f, 0f, U(w), 0f, U(w), bottom, 0f, bottom }, _line, PanelInk.Ink);
        for (int i = 0; i < Teeth; i++) mesh.Rounded(new[] { i * step, bottom, (i + 1) * step, bottom, (i + .5f) * step, bottom + U(tooth) }, _line, PanelInk.Ink);
        mesh.RoundRect(new PanelBox(0f, 0f, U(w), bottom + _pixel), 0f, TeamPickInk.Paper);
        for (int i = 0; i < Teeth; i++) mesh.Wedge(i * step, bottom, (i + 1) * step, bottom, (i + .5f) * step, bottom + U(tooth), TeamPickInk.Paper);
    }

    private static void Ring(PanelMesh mesh, PanelBox box, float corner, float grow, int color)
    {
        if (corner > 0f) mesh.RoundRect(box.Grow(grow), corner + grow, color);
        else mesh.Disc(box.MiddleX, box.MiddleY, box.W * .5f + grow, color);
    }

    // As in the hands on the left, but without a name. What has been taken has a yellow frame and a tick.
    private void Card(int index, float x, float y, float side)
    {
        TeamPickThing thing = _offer.Things[index];
        PanelBox box = Box(x, y, side, side);
        float corner = U(5.5f);
        bool faint = _offer.PassedOver(thing);
        if (thing.Picked)
        {
            Ring(_sheet.Under, box, corner, U(5.5f), PanelInk.Ink);
            Ring(_sheet.Under, box, corner, U(3f), PanelInk.Lit);
            Tick(box, side);
        }
        else _sheet.Under.RoundRect(box.Grow(_line), corner + _line, faint ? TeamPickInk.Faint(PanelInk.Ink) : PanelInk.Ink);
        _sheet.Under.RoundRect(box, corner, faint ? TeamPickInk.Paper : PanelInk.Face);
        _sheet.Pictures.Add(new TeamPickPicture { Thing = index, Box = box, Corner = corner, Faint = faint });
        // The number would be louder than the picture.
        if (thing.Cost < 0 || faint) return;
        float q = U(side > 50f ? 1f : .85f);
        var tile = new PanelBox(box.X - U(3f), box.Y - U(3f), box.W, box.H);
        PanelDraw.Cost(_sheet.Over, tile, q, thing.Defends ? PanelInk.Defense : PanelInk.Attack);
        int size = PanelGrid.Font(15f * q);
        _sheet.Texts.Add(new TeamPickText
        {
            Words = thing.Cost.ToString(), X = tile.X + 9.5f * q, Baseline = tile.Y + 9.5f * q + size * HalfDigit, Size = size, Color = PanelInk.Text,
            Digits = true, Align = StatsAlign.Middle
        });
    }

    // Half the height of a digit, see PanelLabel.
    private const float HalfDigit = .379f;

    private void Chip(int index, float x, float y, float side)
    {
        PanelBox box = Box(x, y, side, side);
        if (_offer.Things[index].Picked)
        {
            Ring(_sheet.Under, box, 0f, U(4f), PanelInk.Ink);
            Ring(_sheet.Under, box, 0f, U(1.5f), PanelInk.Lit);
            Tick(box, side);
        }
        _sheet.Pictures.Add(new TeamPickPicture { Thing = index, Box = box, Faint = _offer.PassedOver(_offer.Things[index]) });
    }

    // In the lower right corner, as large as the cost in the upper left one.
    private void Tick(PanelBox box, float side)
    {
        PanelMesh mesh = _sheet.Over;
        float q = U(side > 50f ? 1f : .85f), x = box.Right - 16f * q, y = box.Bottom - 16f * q;
        mesh.RoundRect(new PanelBox(x, y, 20f * q, 20f * q), 6.3f * q, PanelInk.Ink);
        mesh.RoundRect(new PanelBox(x + 2f * q, y + 2f * q, 16f * q, 16f * q), 4.8f * q, PanelInk.Lit);
        mesh.Stroke(x + 5.8f * q, y + 10.2f * q, x + 8.8f * q, y + 13.4f * q, 1.4f * q, PanelInk.Ink);
        mesh.Stroke(x + 8.8f * q, y + 13.4f * q, x + 14.4f * q, y + 6.8f * q, 1.4f * q, PanelInk.Ink);
    }

    private void Face(string picture, float x, float y) =>
        _sheet.Heads.Add(new TeamPickHead { Picture = picture, X = U(x) + (U(2f) - _cell) * 8f, Y = U(y) + (U(2f) - _cell) * 8f, Cell = _cell });

    private void Coin(float x, float y, float side) => StatsIcons.Draw(_sheet.Under, StatsIcon.Coin, Box(x, y, side, side));

    private void Number(int number, float x, float baseline, float size, StatsAlign align) => _sheet.Texts.Add(new TeamPickText
    {
        Words = number.ToString(), X = U(x), Baseline = U(baseline), Size = PanelGrid.Font(U(size)), Color = PanelInk.Text, Rim = U(3f), Digits = true, Align = align
    });

    private void Write(string text, float x, float baseline, float size, int color) =>
        _sheet.Texts.Add(new TeamPickText { Words = text, X = U(x), Baseline = U(baseline), Size = PanelGrid.Font(U(size)), Color = color });
}

// Where the sheets go. Everything here is in units of the screen.
internal static class TeamPickStack
{
    internal const float Margin = 6f;

    // Next to their rows, from the top down, and none of them over the one before. middles: of the rows.
    internal static void Beside(IReadOnlyList<TeamPickSheet> sheets, IReadOnlyList<float> middles, float scale, float[] into)
    {
        float low = TeamPickLook.FirstTop;
        for (int i = 0; i < sheets.Count; i++)
        {
            PanelBox bounds = sheets[i].Bounds;
            into[i] = Math.Max(middles[i], low - bounds.Y);
            low = into[i] + bounds.Bottom + TeamPickLook.Gap * scale;
        }
    }

    // One below the other. first: where the first one is laid out from.
    internal static void Down(IReadOnlyList<TeamPickSheet> sheets, float first, float scale, float[] into)
    {
        for (int i = 0; i < sheets.Count; i++)
            into[i] = i == 0 ? first : into[i - 1] + sheets[i - 1].Bounds.Bottom + TeamPickLook.SlipGap * scale - sheets[i].Bounds.Y;
    }

    // How far everything has to move so that it stays on the screen. What is too large begins at its edge.
    internal static float Inside(float from, float to, float room)
    {
        float by = to > room - Margin ? room - Margin - to : 0f;
        return Math.Max(by, Margin - from);
    }
}

// What the place that is saved becomes when somebody moves one of them. Beside the hands they hold on to
// their rows. Away from those they lie one below the other, and the one that is held stays with the pointer.
internal struct TeamPickMove
{
    // How far a row holds on to what belongs to it.
    internal const float Hold = 26f;

    // reach, row: where this one is as long as it belongs to its row. down: how far below the first one
    // it is otherwise. home: where the first one is then as long as nobody has moved it.
    internal float Reach, Row, Down, HomeX, HomeY;
    internal bool Rows;

    // What is saved: from the row or from home. In a row the height is exactly zero.
    internal float X, Y;

    internal void Drag(float toX, float toY)
    {
        bool holds = Rows && Math.Abs(toY - Row) < Hold;
        if (holds && Math.Abs(toX - Reach) < Hold * .5f) toX = Reach;
        Put(toX, toY, holds);
    }

    // One press of an arrow. in: it belongs to its row now. The first step up or down leaves the row, and
    // the last one brings it back.
    internal void Step(float fromX, float fromY, float byX, float byY, bool holds)
    {
        float toY = fromY + byY;
        if (Rows && byY != 0f)
        {
            if (holds) toY = Row + Math.Sign(byY) * (Hold + .5f);
            holds = Math.Abs(toY - Row) < Hold;
        }
        Put(fromX + byX, toY, Rows && holds);
    }

    private void Put(float toX, float toY, bool holds)
    {
        X = toX - (holds ? Reach : HomeX);
        Y = holds ? 0f : toY - Down - HomeY;
        if (Rows && !holds && Y == 0f) Y = .01f;
    }
}
