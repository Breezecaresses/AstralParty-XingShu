using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal enum MissionAlign { Left, Right }

internal struct MissionText
{
    // X: where it begins. Rim: dark around the letters, for what lies on the screen itself.
    internal string Words;
    internal float X, Baseline, Rim;
    internal int Size, Color;
    internal bool Digits;
}

internal struct MissionPicture
{
    internal PanelBox Box;
    internal float Corner;
    // Exactly one of them.
    internal string Name;
    internal int Monster;
    internal bool Thumb, Faint;
}

// From the bottom up: plates, pictures, what lies on them, texts.
internal sealed class MissionSheet
{
    internal readonly PanelMesh Under = new PanelMesh(), Over = new PanelMesh(), BackKey = new PanelMesh(), NextKey = new PanelMesh();
    internal readonly List<MissionPicture> Pictures = new List<MissionPicture>();
    internal readonly List<MissionText> Texts = new List<MissionText>();
    internal PanelBox Bounds;
    // The buttons to turn the pages. Each is drawn around its own middle.
    internal PanelBox Back, Next;
    internal int Page, Pages;

    internal void Clear(float pixel)
    {
        Under.Clear(pixel);
        Over.Clear(pixel);
        BackKey.Clear(pixel);
        NextKey.Clear(pixel);
        Pictures.Clear();
        Texts.Clear();
        Bounds = Back = Next = default;
        Page = Pages = 0;
    }
}

internal sealed class MissionSize
{
    internal static readonly MissionSize
        Match = new MissionSize { Row = 63f, Picture = 51f, Cell = 18f, Turn = 38f, Name = 25, Number = 33, Say = 18, Widest = 640f, Menu = true },
        MatchPhone = new MissionSize { Row = 75f, Picture = 61f, Cell = 21f, Turn = 52f, Name = 29, Number = 39, Say = 21, Widest = 760f, Menu = true },
        Room = new MissionSize { Row = 87f, Picture = 70f, Cell = 24f, Turn = 44f, Name = 30, Number = 42, Say = 21, Widest = 826f },
        RoomPhone = new MissionSize { Row = 90f, Picture = 72f, Cell = 25f, Turn = 56f, Name = 32, Number = 44, Say = 23, Widest = 930f };

    internal static MissionSize Of(bool match, bool phone) => match ? phone ? MatchPhone : Match : phone ? RoomPhone : Room;

    internal float Row, Picture, Cell, Turn, Widest;
    internal int Name, Number, Say;
    // A column on the page of the menu: it has the edges and the head of the others there.
    internal bool Menu;
}

// Lays out and draws the list of missions: one square for every time something has to be done, yellow for
// what has been done before, pink for what this match has added, and a star where there is a reward.
internal sealed class MissionPanelLook
{
    internal const float Rim = 4f, Corner = 24f;
    // More squares than this can no longer be counted, each stands for more than one then.
    internal const int MostCells = 20;
    internal const int Card = 0x3B3552, CardFaint = 0x2C273C, Behind = 0x6A6482, RowCard = 0x262136, RowFaint = 0x322C47, Pink = 0xFF2E93, PinkText = 0xFF8FC4, Faint = 0xA39CBE, Key = 0x4A4460;
    private const float Apart = 7f, Above = 14f, StateWide = 5.6f;

    private readonly Func<string, bool, float, float> _measure;
    private MissionSheet _sheet;
    private MissionSize _size;
    private float _pixel, _width, _inset;
    private bool _rims;

    // measure: how wide a text is, in digits or words, at a size.
    internal MissionPanelLook(Func<string, bool, float, float> measure) => _measure = measure;

    private static float Head(MissionSize size) => size.Menu ? 52f : size.Name + 40f;

    private static float Foot(MissionSize size, bool pages) => size.Menu || pages ? size.Turn + (size.Menu ? 6f : 16f) : size.Say + 24f;

    // How many lines fit into a height.
    internal static int Fits(MissionSize size, float high) =>
        Math.Max(1, (int)((high - Head(size) - Math.Max(Foot(size, false), Foot(size, true)) + Apart) / (size.Row + Apart)));

    // plate: whether it brings a plate of its own. The corner of it is at 0, 0.
    internal void Lay(MissionSheet sheet, MissionBoard board, MissionSize size, float width, float high, int page, float pixel, bool plate, bool match)
    {
        _sheet = sheet;
        _size = size;
        _width = width;
        _pixel = pixel;
        _inset = size.Menu ? 0f : 10f;
        // Only what lies on the screen itself has to stand out from it.
        _rims = !plate && !size.Menu;
        sheet.Clear(pixel);
        int fits = Fits(size, high), count = board.Lines.Count;
        sheet.Pages = Math.Max(1, (count + fits - 1) / fits);
        sheet.Page = Math.Min(Math.Max(0, page), sheet.Pages - 1);
        int from = sheet.Page * fits, to = Math.Min(count, from + fits);
        // Every page is as high as the first one, so that the buttons to turn them stay under the pointer.
        int rows = sheet.Pages > 1 ? fits : count;
        float foot = Foot(size, sheet.Pages > 1), head = Head(size);
        // In the menu it ends where the columns beside it do.
        float bottom = size.Menu ? high : PanelGrid.Snap(head + rows * (size.Row + Apart) - Apart + foot, pixel);
        var whole = new PanelBox(0f, 0f, width, bottom);
        if (plate) PanelDraw.Sheet(sheet.Under, whole, Corner, Rim);
        sheet.Bounds = whole;
        Header(board);
        for (int i = from; i < to; i++) Row(board.Lines[i], head + (i - from) * (size.Row + Apart));
        Footer(board, bottom - foot, foot, match);
    }

    private void Header(MissionBoard board)
    {
        bool menu = _size.Menu;
        float middle = menu ? 20f : Above + 4f + _size.Name * .5f + 3f, side = menu ? 0f : 18f;
        int say = _size.Say + 1;
        float wide = _measure(board.Chip, false, say) + 24f, high = say + 15f;
        var chip = new PanelBox(_width - side - wide, middle - high * .5f, wide, high);
        Fitted(board.Title, side + 2f, middle, _size.Name + (menu ? 4 : 6), PanelInk.Text, chip.X - side - 14f);
        if (_rims) _sheet.Over.RoundRect(chip.Grow(3f), 12f, PanelInk.Ink);
        _sheet.Over.RoundRect(chip, 9f, PanelInk.Lit);
        Word(board.Chip, chip.X + 12f, middle, say, PanelInk.Ink, MissionAlign.Left, false);
    }

    private void Row(MissionLine line, float top)
    {
        MissionSize size = _size;
        var box = new PanelBox(_inset, PanelGrid.Snap(top, _pixel), _width - 2f * _inset, size.Row);
        _sheet.Under.RoundRect(box, size.Menu ? 13f : 16f, size.Menu ? line.Blocked ? RowFaint : RowCard : line.Blocked ? CardFaint : Card);
        var picture = new PanelBox(box.X + 9f, box.MiddleY - size.Picture * .5f, size.Picture, size.Picture);
        Picture(line, picture);
        float left = picture.Right + 13f, right = box.Right - 14f, column = size.Say * StateWide, end = right - column - 13f;
        float words = box.Y + 9f + size.Name * .5f, bar = box.Bottom - 9f - size.Cell;
        // What stands beside the name gives way before the name does.
        string more = line.Now > line.Before ? "本局 +" + (line.Now - line.Before) : "";
        float moreWide = more.Length > 0 ? _measure(more, false, size.Say) + 9f : 0f;
        if (more.Length > 0 && _measure(line.Name, false, size.Name * 7 / 10) > end - left - moreWide)
        {
            // The squares tell it as well.
            more = "";
            moreWide = 0f;
        }
        float name = Fitted(line.Name, left, words, size.Name, line.Blocked ? Faint : PanelInk.Text, end - left - moreWide, false);
        float x = left + name + 9f;
        if (line.Note.Length > 0 && x + _measure(line.Note, false, size.Say) + moreWide <= end)
            x += Word(line.Note, x, words + 2f, size.Say, line.Blocked ? Faint : PanelInk.Soft, MissionAlign.Left, false) + 9f;
        if (more.Length > 0) Word(more, x, words + 2f, size.Say, PinkText, MissionAlign.Left, false);
        Cells(line, left, bar, end - left);

        float number = box.Y + 6f + size.Number * .5f, state = box.Bottom - 6f - size.Say * .5f;
        int small = PanelGrid.Font(size.Number * .66f), color = line.Blocked ? Faint : line.Done ? PanelInk.Lit : PanelInk.Text;
        int soft = line.Blocked ? Faint : PanelInk.Soft;
        float drop = (size.Number - small) * PanelLabelHalf;
        float at = right - Digits(line.Most.ToString(), right, number + drop, small, soft);
        at -= Word("/", at, number + drop, small, soft, MissionAlign.Right, false) + 1f;
        Digits(line.Now.ToString(), at, number, size.Number, color);
        Fitted(line.State, right, state, size.Say, line.Blocked ? Faint : PanelInk.Lit, column + 6f, false, MissionAlign.Right);
    }

    // The part of a letter that lies above its middle, of digits and of words.
    private const float PanelLabelHalf = .379f, WordHalf = .35f;

    private void Cells(MissionLine line, float x, float y, float room)
    {
        int count = Math.Min(line.Most, MostCells);
        float gap = count > 10 ? 2f : 4f, corner = count > 10 ? 3f : 5f;
        float wide = count == 1 ? 46f : (room - gap * (count - 1)) / count;
        y = PanelGrid.Snap(y, _pixel);
        for (int i = 0; i < count; i++)
        {
            float from = PanelGrid.Snap(x + i * (wide + gap), _pixel), to = PanelGrid.Snap(x + i * (wide + gap) + wide, _pixel);
            var cell = new PanelBox(from, y, to - from, _size.Cell);
            int face = i < Filled(line.Before, line.Most, count) ? PanelInk.Lit : i < Filled(line.Now, line.Most, count) ? Pink : -1;
            _sheet.Over.RoundRect(cell, corner, face >= 0 ? PanelInk.Ink : PanelInk.Mark);
            _sheet.Over.RoundRect(cell.Grow(-2f), corner - 2f, face >= 0 ? face : PanelInk.Ink);
            if (Rewarded(line, i, count))
                Star(_sheet.Over, cell.MiddleX, cell.MiddleY, Math.Min(_size.Cell * .33f, cell.W * .42f), face >= 0 ? PanelInk.Ink : PanelInk.Text);
        }
    }

    // How many squares are full. Something that has begun but not reached a whole one leaves it empty.
    internal static int Filled(int reached, int most, int count) => most <= 0 ? 0 : (int)Math.Min(count, (long)Math.Max(0, reached) * count / most);

    // Whether a reward lies within what a square stands for.
    internal static bool Rewarded(MissionLine line, int cell, int count)
    {
        foreach (int end in line.Ends)
            if ((int)(((long)end * count + line.Most - 1) / line.Most) - 1 == cell) return true;
        return false;
    }

    private void Picture(MissionLine line, PanelBox box)
    {
        _sheet.Under.RoundRect(box, 13f, PanelInk.Ink);
        PanelBox inner = box.Grow(-3f);
        _sheet.Under.RoundRect(inner, 10f, line.Blocked ? PanelInk.Mark : Behind);
        if (line.Picture.Length > 0) _sheet.Pictures.Add(new MissionPicture { Box = inner, Corner = 10f, Name = line.Picture, Faint = line.Blocked });
        else if (line.Monster != 0) _sheet.Pictures.Add(new MissionPicture { Box = inner, Monster = line.Monster, Faint = line.Blocked });
        else if (line.Glyph == MissionGlyph.Thumb) _sheet.Pictures.Add(new MissionPicture { Box = inner.Grow(-inner.W * .16f), Thumb = true, Faint = line.Blocked });
        else Glyph(_sheet.Over, line.Glyph, inner.MiddleX, inner.MiddleY, inner.W * .72f / 24f, line.Blocked);
    }

    // On a field of 24 by 24 around the middle.
    private static void Glyph(PanelMesh mesh, MissionGlyph glyph, float x, float y, float k, bool faint)
    {
        int main = faint ? Faint : PanelInk.Lit, ink = PanelInk.Ink, white = faint ? Faint : PanelInk.Edge;
        float[] At(params float[] points)
        {
            var moved = new float[points.Length];
            for (int i = 0; i < points.Length; i += 2)
            {
                moved[i] = x + (points[i] - 12f) * k;
                moved[i + 1] = y + (points[i + 1] - 12f) * k;
            }
            return moved;
        }
        PanelBox Box(float left, float top, float w, float h) => new PanelBox(x + (left - 12f) * k, y + (top - 12f) * k, w * k, h * k);
        switch (glyph)
        {
            case MissionGlyph.Flag:
                float[] upper = At(6f, 3f, 21f, 3f, 17f, 8f, 6f, 8f), lower = At(6f, 8f, 17f, 8f, 21f, 13f, 6f, 13f);
                mesh.Rounded(upper, .9f * k, ink);
                mesh.Rounded(lower, .9f * k, ink);
                mesh.RoundRect(Box(3.6f, 2f, 3f, 20f), 1.2f * k, ink);
                mesh.Rounded(upper, 0f, main);
                mesh.Rounded(lower, 0f, main);
                mesh.RoundRect(Box(6f, 7.4f, 10.6f, 1.2f), 0f, main);
                break;
            case MissionGlyph.Crown:
                float[][] parts = { At(3f, 7f, 10f, 14f, 10f, 20f, 5f, 20f), At(12f, 4f, 17f, 13f, 17f, 20f, 7f, 20f, 7f, 13f), At(21f, 7f, 19f, 20f, 14f, 20f, 14f, 14f) };
                foreach (float[] part in parts) mesh.Rounded(part, k, ink);
                foreach (float[] part in parts) mesh.Rounded(part, 0f, main);
                break;
            case MissionGlyph.Calendar:
                mesh.RoundRect(Box(2f, 4f, 20f, 18f), 2f * k, ink);
                mesh.RoundRect(Box(3f, 10f, 18f, 11f), k, white);
                mesh.RoundRect(Box(6.4f, 1.6f, 3.2f, 6f), k, ink);
                mesh.RoundRect(Box(14.4f, 1.6f, 3.2f, 6f), k, ink);
                mesh.RoundRect(Box(7f, 13f, 4.4f, 4.4f), .6f * k, faint ? PanelInk.Mark : Pink);
                break;
            case MissionGlyph.Sun:
                for (int pass = 0; pass < 2; pass++)
                {
                    float more = pass == 0 ? .9f * k : 0f;
                    int color = pass == 0 ? ink : main;
                    for (int i = 0; i < 8; i++)
                    {
                        float dx = (float)Math.Sin(i * Math.PI / 4d), dy = (float)Math.Cos(i * Math.PI / 4d);
                        mesh.Stroke(x + dx * 8.4f * k, y + dy * 8.4f * k, x + dx * 10.6f * k, y + dy * 10.6f * k, 1.2f * k + more, color);
                    }
                    mesh.Disc(x, y, 5.8f * k + more, color);
                }
                break;
            case MissionGlyph.Lens:
                mesh.Stroke(x + 3f * k, y + 3f * k, x + 8.5f * k, y + 8.5f * k, 2.6f * k, ink);
                mesh.Disc(x - 2.5f * k, y - 2.5f * k, 8f * k, ink);
                mesh.Disc(x - 2.5f * k, y - 2.5f * k, 6.8f * k, main);
                mesh.Disc(x - 2.5f * k, y - 2.5f * k, 4.4f * k, faint ? CardFaint : PanelInk.Plate);
                break;
            default:
                Star(mesh, x, y, 11.5f * k, ink);
                Star(mesh, x, y, 9f * k, main);
                break;
        }
    }

    // Five points. Only shapes without dents can be drawn in one piece, so each point is one of its own.
    internal static void Star(PanelMesh mesh, float x, float y, float radius, int color)
    {
        const float inner = .46f, into = .3f;
        var core = new float[10];
        for (int i = 0; i < 5; i++)
        {
            double turn = (i + .5d) * Math.PI * .4d;
            core[2 * i] = x + (float)Math.Sin(turn) * radius * inner;
            core[2 * i + 1] = y - (float)Math.Cos(turn) * radius * inner;
        }
        mesh.Rounded(core, 0f, color);
        for (int i = 0; i < 5; i++)
        {
            double turn = i * Math.PI * .4d;
            int right = 2 * i, left = 2 * ((i + 4) % 5);
            // The foot of each point reaches into the middle, or one could see through the joint.
            mesh.Wedge(x + (float)Math.Sin(turn) * radius, y - (float)Math.Cos(turn) * radius,
                core[right] + (x - core[right]) * into, core[right + 1] + (y - core[right + 1]) * into,
                core[left] + (x - core[left]) * into, core[left + 1] + (y - core[left + 1]) * into, color);
        }
    }

    private void Footer(MissionBoard board, float top, float high, bool match)
    {
        float middle = top + high * .5f - 1f, side = _size.Menu ? 4f : 20f;
        int say = _size.Say;
        bool pages = _sheet.Pages > 1;
        float square = say * .85f, end = _width - side;
        if (pages)
        {
            string words = _sheet.Page + 1 + "/" + _sheet.Pages;
            // As wide on every page, or the button on the left would move.
            float wide = 0f, key = PanelGrid.Snap(_size.Turn * 1.2f, _pixel);
            for (int i = 1; i <= _sheet.Pages; i++) wide = Math.Max(wide, _measure(i + "/" + _sheet.Pages, false, say));
            _sheet.Next = new PanelBox(_width - (_size.Menu ? 2f : side - 6f) - key, middle - _size.Turn * .5f, key, _size.Turn);
            _sheet.Back = new PanelBox(_sheet.Next.X - wide - 20f - key, _sheet.Next.Y, key, _size.Turn);
            Arrow(_sheet.BackKey, key, -1f, _sheet.Page > 0);
            Arrow(_sheet.NextKey, key, 1f, _sheet.Page + 1 < _sheet.Pages);
            float between = (_sheet.Back.Right + _sheet.Next.X) * .5f;
            Word(words, between - _measure(words, false, say) * .5f, middle, say, PanelInk.Text, MissionAlign.Left, _rims);
            end = _sheet.Back.X - 14f;
        }
        // The most useful one first: when there is not enough room, the last ones are left out.
        var notes = new List<KeyValuePair<int, string>>();
        if (match) notes.Add(new KeyValuePair<int, string>(Pink, "这一局的，结算为准"));
        if (board.Waiting > 0) notes.Add(new KeyValuePair<int, string>(-1, "★ " + board.Waiting + " 份奖励没领"));
        else notes.Add(new KeyValuePair<int, string>(-1, "★ 有奖励"));
        if (!match) notes.Add(new KeyValuePair<int, string>(PanelInk.Lit, "已经刷的"));
        if (board.Done > 0) notes.Add(new KeyValuePair<int, string>(-2, "已完成 " + board.Done + " 项"));
        float Wide(KeyValuePair<int, string> note) => _measure(note.Value.TrimStart('★', ' '), false, say) + (note.Key == -2 ? 0f : square + 7f);
        float whole = 0f, room = end - side;
        int shown = 0;
        while (shown < notes.Count && whole + (shown > 0 ? 18f : 0f) + Wide(notes[shown]) <= room) whole += (shown > 0 ? 18f : 0f) + Wide(notes[shown++]);
        float x = pages || _size.Menu ? side : side + (room - whole) * .5f;
        for (int i = 0; i < shown; i++)
        {
            KeyValuePair<int, string> note = notes[i];
            if (note.Key >= 0)
            {
                var box = new PanelBox(x, middle - square * .5f, square, square);
                _sheet.Over.RoundRect(box.Grow(2f), 5f, PanelInk.Ink);
                _sheet.Over.RoundRect(box, 3f, note.Key);
            }
            else if (note.Key == -1)
            {
                Star(_sheet.Over, x + square * .5f, middle, square * .72f, PanelInk.Ink);
                Star(_sheet.Over, x + square * .5f, middle, square * .52f, board.Waiting > 0 ? PanelInk.Lit : PanelInk.Text);
            }
            Word(note.Value.TrimStart('★', ' '), x + (note.Key == -2 ? 0f : square + 7f), middle, say,
                note.Key == -1 && board.Waiting > 0 ? PanelInk.Lit : PanelInk.Soft, MissionAlign.Left, _rims);
            x += Wide(note) + 18f;
        }
    }

    // way: -1 to the left, 1 to the right. Without a page there, it can be seen that it does nothing.
    private void Arrow(PanelMesh mesh, float wide, float way, bool more)
    {
        var key = new PanelBox(-wide * .5f, -_size.Turn * .5f, wide, _size.Turn);
        mesh.RoundRect(key, 12f, PanelInk.Ink);
        mesh.RoundRect(key.Grow(-3f), 9f, more ? Key : CardFaint);
        float tip = _size.Turn * .2f, half = _size.Turn * .24f;
        // In the same order around it on either side.
        mesh.Rounded(way > 0f ? new[] { -tip * .8f, -half, tip * 1.2f, 0f, -tip * .8f, half } : new[] { tip * .8f, -half, tip * .8f, half, -tip * 1.2f, 0f },
            _size.Turn * .05f, more ? PanelInk.Text : PanelInk.Mark);
    }

    // The button in a room that opens the panel, around its own middle. Its picture lies in a square at the left end.
    internal static void Door(PanelMesh mesh, float wide, float high, bool open)
    {
        var key = new PanelBox(-wide * .5f, -high * .5f, wide, high);
        mesh.RoundRect(key, 15f, PanelInk.Ink);
        mesh.RoundRect(key.Grow(-3.5f), 11.5f, open ? Key : PanelInk.Lit);
        float x = -wide * .5f + DoorPicture(high), k = high * .46f / 24f;
        int ink = open ? PanelInk.Text : PanelInk.Ink;
        if (open)
        {
            float side = high * .15f;
            mesh.Rounded(new[] { x + side * .7f, -side * 1.3f, x + side * .7f, side * 1.3f, x - side * 1.1f, 0f }, 1.5f, ink);
            return;
        }
        // Three lines of a list, each with its square.
        for (int i = -1; i <= 1; i++)
        {
            float y = i * 8f * k;
            mesh.RoundRect(new PanelBox(x - 12f * k, y - 2.6f * k, 5.2f * k, 5.2f * k), k, ink);
            mesh.RoundRect(new PanelBox(x - 4f * k, y - 1.7f * k, 16f * k, 3.4f * k), 1.5f * k, ink);
        }
    }

    // The middle of its picture, from its left end.
    internal static float DoorPicture(float high) => high * .52f;

    // Around their middle. Gives how wide they are.
    private float Word(string words, float x, float middle, int size, int color, MissionAlign align, bool rim)
    {
        float wide = _measure(words, false, size);
        _sheet.Texts.Add(new MissionText
        {
            Words = words, Size = size, Color = color, Rim = rim ? 2f : 0f, Baseline = middle + size * WordHalf,
            X = align == MissionAlign.Left ? x : x - wide
        });
        return wide;
    }

    // Ends at right.
    private float Digits(string digits, float right, float middle, int size, int color)
    {
        float wide = _measure(digits, true, size);
        _sheet.Texts.Add(new MissionText { Words = digits, Size = size, Color = color, Digits = true, X = right - wide, Baseline = middle + size * PanelLabelHalf });
        return wide;
    }

    private float Fitted(string words, float x, float middle, int size, int color, float room) => Fitted(words, x, middle, size, color, room, _rims);

    // Smaller letters for a long one, and an end that shows there is more for one that is longer still.
    private float Fitted(string words, float x, float middle, int size, int color, float room, bool rim, MissionAlign align = MissionAlign.Left)
    {
        int least = size * 7 / 10;
        while (size > least && _measure(words, false, size) > room) size--;
        string cut = words;
        for (int end = words.Length - 1; end > 0 && _measure(cut, false, size) > room; end--) cut = words.Substring(0, end) + "…";
        return Word(cut, x, middle, size, color, align, rim);
    }
}
