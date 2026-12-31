using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal enum BonnieStyle
{
    // The flower with four petals from the sign of her targets.
    Petals,
    // The stairs and the pennant from the cards of the event.
    Stairs,
    // A piece of the newspaper she hides behind.
    Clipping
}

internal struct BonnieScene
{
    // -1 if nobody knows.
    internal int Stage;
    // A monster with her mark is on the board.
    internal bool Target;

    internal bool Last => Stage >= BonnieTrail.Last;
}

internal struct BonnieText
{
    internal string Words;
    // Where it starts, or its middle.
    internal float X, Baseline, Rim;
    internal int Size, Color;
    internal bool Middle;
}

// One picture, from its upper left corner. Independent of FairyGUI, so that tests and pictures can be made from the
// same code.
internal sealed class BonnieSheet
{
    internal readonly PanelMesh Mesh = new PanelMesh();
    internal readonly List<BonnieText> Texts = new List<BonnieText>();
    internal PanelBox Box, Bounds;
    // She belongs into it.
    internal bool Herself;
}

internal static class BonnieWords
{
    private static readonly string[] Names = { "隐匿调查", "阶段 1", "阶段 2", "阶段 3", "真相揭露" };

    internal static string Name(int stage) => stage < 0 ? "进度未知" : Names[Math.Min(stage, BonnieTrail.Last)];

    internal static string Next(BonnieScene scene) => scene.Last ? "已是最后阶段" : !scene.Target ? "先指定调查目标"
        : scene.Stage < 0 ? "击倒后推进一步" : "击倒后 → " + Name(scene.Stage + 1);

    // By the stage they belong to, from the first.
    internal static readonly string[][] Effects =
    {
        new[] { "6 格内的非首领怪物 +1 层标记", "邦妮和触发者隐匿 1 轮" },
        new[] { "6 格内的非首领怪物 +1 层标记", "邦妮和触发者各得 1 张战斗牌，隐匿 1 轮" },
        new[] { "所有非首领怪物 +1 层标记", "邦妮和触发者各得 1 张战斗牌，隐匿 1 轮" },
        new[] { "首领 +2 层标记", "所有角色各得 1 张战斗牌，隐匿 1 轮" },
    };
}

// Her colors, taken from her cards and from the signs of her states.
internal static class BonnieInk
{
    internal const int Ink = PanelInk.Ink, Plum = 0x4D4853, Paper = 0xEBF1F4, White = 0xFFFFFF, Pink = 0xFF67B0, Flag = 0xE52266,
        Cap = 0xFBE09C, Pole = 0xEEB86E, Yellow = 0xFFBA1F, Blue = 0x1D6FC5, Step = 0xCAD0D8, Shade = 0x959FB0, Faint = 0xD5CAD7,
        Row = 0xDDE3E9, News = 0xFFF3CC, Print = 0xFFE3A0, Dull = 0x6D6675;
}

// Where it goes: to the right of the portrait at the lower left, below the four rows of the players and above the hand.
internal static class BonniePlace
{
    internal const float Left = 485f, FromBottom = 400f, Wide = 300f, High = 104f;
    internal const float LeastSize = .6f, MostSize = 1.3f;
    // The hand is a fan around a point below the screen. The panel above it has the same middle.
    private const float Pivot = 810f, Cards = 1062f, CardsReach = 620f, Clear = 6f;

    // Of the design, in units of the screen. wanted: what the player has chosen. A phone is held closer, but it is smaller
    // by far. Where the hand would be in the way it gets smaller.
    internal static float Scale(float width, bool phone, float wanted)
    {
        float scale = (phone ? 1f : .86f) * PanelGrid.Clamp(wanted, LeastSize, MostSize);
        while (scale > .5f && !Fits(width, phone, scale)) scale -= .01f;
        return scale;
    }

    internal static bool Fits(float width, bool phone, float scale)
    {
        float bottom = High * scale - FromBottom, half = phone ? 398f : 266f, panel = phone ? 1130f : 1094f;
        for (int i = 0; i <= 30; i++)
        {
            float away = Math.Abs(Left + Wide * scale * i / 30f - width * .5f);
            float top = Pivot - Rise(Cards, Math.Min(away, CardsReach));
            if (away <= half) top = Math.Min(top, Pivot - Rise(panel, away));
            if (bottom > top - Clear) return false;
        }
        return true;
    }

    private static float Rise(float radius, float away) => (float)Math.Sqrt(radius * radius - away * away);
}

// Lays out and draws one style. All of them are as large, with a picture at the left and the words at the right.
internal abstract class BonnieLook
{
    // Of the pictures of her, 16 by 16 cells.
    protected const int Cells = 16;

    protected BonnieSheet Sheet;
    protected PanelMesh Mesh;
    protected BonnieScene Scene;
    protected int[] Figure;
    protected float K, Pixel;
    private Func<string, float, float> _measure;

    private static readonly BonnieLook[] All = { new BonniePetals(), new BonnieStairs(), new BonnieClipping() };

    internal static BonnieLook Of(BonnieStyle style) => All[(int)style >= 0 && (int)style < All.Length ? (int)style : 0];

    // figure: her head, -1 where nothing is, or null while it is not there. measure: how wide words are in a size.
    internal void Lay(BonnieSheet sheet, BonnieScene scene, int[] figure, float scale, float pixel, Func<string, float, float> measure)
    {
        Begin(sheet, scale, pixel, measure, BonniePlace.Wide, BonniePlace.High, 5f);
        Scene = scene;
        Figure = figure;
        Draw();
        Figure = null;
    }

    protected void Begin(BonnieSheet sheet, float scale, float pixel, Func<string, float, float> measure, float w, float h, float over)
    {
        Sheet = sheet;
        Mesh = sheet.Mesh;
        K = scale;
        Pixel = pixel;
        _measure = measure;
        Mesh.Clear(pixel);
        sheet.Texts.Clear();
        sheet.Herself = false;
        sheet.Box = new PanelBox(0f, 0f, U(w), U(h));
        sheet.Bounds = sheet.Box.Grow(U(over));
    }

    protected abstract void Draw();

    // ── Pieces, in units of the design ──

    protected float U(float value) => value * K;

    protected PanelBox Box(float x, float y, float w, float h) => new PanelBox(U(x), U(y), U(w), U(h));

    protected void Rect(float x, float y, float w, float h, float round, int color) => Mesh.RoundRect(Box(x, y, w, h), U(round), color);

    // With a line around it, half of it outside.
    protected void Plate(float x, float y, float w, float h, float round, int color, float line, int ink = BonnieInk.Ink)
    {
        float half = line * .5f;
        Rect(x - half, y - half, w + line, h + line, round > 0f ? round + half : 0f, ink);
        Rect(x + half, y + half, w - line, h - line, Math.Max(0f, round - half), color);
    }

    protected void Disc(float x, float y, float r, int color) => Mesh.Disc(U(x), U(y), U(r), color);

    protected void Line(float ax, float ay, float bx, float by, float wide, int color) => Mesh.Stroke(U(ax), U(ay), U(bx), U(by), U(wide * .5f), color);

    // Without dents, clockwise.
    protected void Shape(float grow, int color, params float[] points) => Mesh.Rounded(Scaled(points), U(grow), color);

    protected void Dashes(float ax, float ay, float bx, float by, float on, float off, float wide, int color)
    {
        float dx = bx - ax, dy = by - ay, length = (float)Math.Sqrt(dx * dx + dy * dy);
        for (float at = 0f; at < length; at += on + off)
        {
            float end = Math.Min(length, at + on);
            Line(ax + dx * at / length, ay + dy * at / length, ax + dx * end / length, ay + dy * end / length, wide, color);
        }
    }

    private float[] Scaled(float[] points)
    {
        var scaled = new float[points.Length];
        for (int i = 0; i < points.Length; i++) scaled[i] = U(points[i]);
        return scaled;
    }

    // Two slim rhombs across each other look like a star with four points.
    protected void Star(float x, float y, float r, int color, float line)
    {
        float slim = r * .46f;
        for (int layer = 0; layer < 2; layer++)
        {
            float grow = layer == 0 ? line : 0f;
            int ink = layer == 0 ? BonnieInk.Ink : color;
            Shape(grow, ink, x, y - r, x + slim, y, x, y + r, x - slim, y);
            Shape(grow, ink, x, y - slim, x + r, y, x, y + slim, x - r, y);
        }
    }

    // Eight rays from one point, as far as this shape goes. It has no dents and is given clockwise.
    protected void Rays(float x, float y, float[] shape)
    {
        for (int i = 0; i < 8; i++)
        {
            double from = i * Math.PI / 4.0, to = from + .4;
            const float far = 200f;
            float[] ray =
            {
                x, y, x + far * (float)Math.Cos(from), y + far * (float)Math.Sin(from),
                x + far * (float)Math.Cos(to), y + far * (float)Math.Sin(to)
            };
            ray = Clip(ray, shape);
            if (ray.Length >= 6) Shape(0f, BonnieInk.Yellow, ray);
        }
    }

    // Printed dots, in rows that are offset by half a step.
    protected void Dots(PanelBox area, float step, float r, int color, Func<float, float, bool> inside)
    {
        int row = 0;
        for (float y = area.Y + step * .25f; y <= area.Bottom; y += step * .5f, row++)
            for (float x = area.X + (row % 2 == 0 ? step * .25f : step * .75f); x <= area.Right; x += step)
                if (inside(x, y)) Mesh.Dot(U(x), U(y), U(r), color);
    }

    // What is left of one shape inside another one, both without dents and clockwise.
    internal static float[] Clip(float[] shape, float[] by)
    {
        var points = new List<float>(shape);
        for (int i = 0; i < by.Length && points.Count > 0; i += 2)
        {
            int j = (i + 2) % by.Length;
            float ax = by[i], ay = by[i + 1], dx = by[j] - ax, dy = by[j + 1] - ay;
            var kept = new List<float>();
            for (int k = 0; k < points.Count; k += 2)
            {
                int next = (k + 2) % points.Count;
                float px = points[k], py = points[k + 1], qx = points[next], qy = points[next + 1];
                // The inside is at the right hand of whoever walks along the edge, with y going down.
                float p = dx * (py - ay) - dy * (px - ax), q = dx * (qy - ay) - dy * (qx - ax);
                if (p >= 0f) Add(kept, px, py);
                if (p > 0f && q < 0f || p < 0f && q > 0f) Add(kept, px + (qx - px) * p / (p - q), py + (qy - py) * p / (p - q));
            }
            // The last point can be the first once more.
            if (kept.Count > 2 && Same(kept[0], kept[1], kept[kept.Count - 2], kept[kept.Count - 1])) kept.RemoveRange(kept.Count - 2, 2);
            points = kept;
        }
        return points.ToArray();
    }

    private static void Add(List<float> points, float x, float y)
    {
        if (points.Count >= 2 && Same(points[points.Count - 2], points[points.Count - 1], x, y)) return;
        points.Add(x);
        points.Add(y);
    }

    private static bool Same(float ax, float ay, float bx, float by) => Math.Abs(ax - bx) + Math.Abs(ay - by) < .01f;

    // How large a cell of her is when she is about this large: whole pixels of the screen, or she gets blurred.
    protected float Cell(float side) => Math.Max(1f, (float)Math.Floor(U(side) / Cells / Pixel + .55f)) * Pixel;

    // Her head, with its middle at x and its lower edge at bottom, or its upper edge at top when she hangs down.
    protected void Her(float x, float edge, float cell, bool hangs)
    {
        Sheet.Herself = true;
        if (Figure == null) return;
        int left = Cells, right = -1, top = Cells, bottom = -1;
        for (int i = 0; i < Figure.Length; i++)
        {
            if (Figure[i] < 0) continue;
            left = Math.Min(left, i % Cells);
            right = Math.Max(right, i % Cells);
            top = Math.Min(top, i / Cells);
            bottom = Math.Max(bottom, i / Cells);
        }
        if (right < 0) return;
        float x0 = PanelGrid.Snap(U(x) - (right - left + 1) * cell * .5f, Pixel);
        float y0 = PanelGrid.Snap(hangs ? U(edge) : U(edge) - (bottom - top + 1) * cell, Pixel);
        for (int row = top; row <= bottom; row++)
        {
            for (int from = left, to; from <= right; from = to)
            {
                int color = Look(row, from, left, right, top, bottom, hangs);
                for (to = from + 1; to <= right && Look(row, to, left, right, top, bottom, hangs) == color; to++) { }
                if (color >= 0) Mesh.RoundRect(new PanelBox(x0 + (from - left) * cell, y0 + (row - top) * cell, (to - from) * cell, cell), 0f, color);
            }
        }
    }

    private int Look(int row, int column, int left, int right, int top, int bottom, bool hangs) =>
        hangs ? Figure[(top + bottom - row) * Cells + left + right - column] : Figure[row * Cells + column];

    // most: how wide it may get. It becomes smaller for that.
    protected void Write(string words, float x, float baseline, float size, int color, float rim, float most, bool middle)
    {
        int points = Math.Max(8, PanelGrid.Font(U(size)));
        while (points > 8 && _measure(words, points) > U(most)) points--;
        Sheet.Texts.Add(new BonnieText { Words = words, X = U(x), Baseline = U(baseline), Rim = rim * points, Size = points, Color = color, Middle = middle });
    }

    protected float Wide(string words, float size) => _measure(words, PanelGrid.Font(U(size))) / K;

    // The two lines that the petals and the stairs have in common.
    protected void Words(int accent)
    {
        bool last = Scene.Last, lit = last || Scene.Target;
        string name = BonnieWords.Name(Scene.Stage);
        Write(name, 112f, 46f, name.Length < 5 && !last && Scene.Stage > 0 ? 40f : 36f, last ? BonnieInk.Yellow : BonnieInk.White, .1f, 184f, false);
        Plate(108f, 60f, 190f, 36f, 9f, lit ? BonnieInk.Ink : BonnieInk.Plum, 2.5f, lit ? accent : BonnieInk.Shade);
        Write(BonnieWords.Next(Scene), 203f, 85.5f, 22f, lit ? BonnieInk.White : BonnieInk.Faint, 0f, 176f, true);
    }

    // The one that comes with the next target.
    protected bool Coming(int step) => Scene.Target && step == Scene.Stage + 1;

}

internal sealed class BonniePetals : BonnieLook
{
    private const float X = 52f, Y = 52f, Out = 20f, R = 21f;

    protected override void Draw()
    {
        bool last = Scene.Last;
        if (last)
        {
            Disc(X, Y, 52f, BonnieInk.Ink);
            Disc(X, Y, 48f, BonnieInk.Blue);
            var round = new float[48];
            for (int i = 0; i < 24; i++)
            {
                double turn = i * Math.PI / 12.0;
                round[2 * i] = X + 48f * (float)Math.Cos(turn);
                round[2 * i + 1] = Y + 48f * (float)Math.Sin(turn);
            }
            Rays(X, Y, round);
            Dots(new PanelBox(4f, 4f, 96f, 96f), 11f, 1.3f, BonnieInk.Print, (x, y) => (x - X) * (x - X) + (y - Y) * (y - Y) < 45f * 45f);
        }
        for (int i = 0; i < 4; i++) Disc(At(i, true), At(i, false), R + 4f, BonnieInk.Ink);
        for (int i = 0; i < 4; i++)
        {
            float x = At(i, true), y = At(i, false);
            bool coming = !last && Coming(i + 1);
            Disc(x, y, R, last ? BonnieInk.White : i < Scene.Stage ? BonnieInk.Pink : BonnieInk.Paper);
            if (!coming) continue;
            Dots(new PanelBox(x - R, y - R, 2f * R, 2f * R), 9.9f, 2f, BonnieInk.Pink, (px, py) => (px - x) * (px - x) + (py - y) * (py - y) < (R - 6.5f) * (R - 6.5f));
            for (int k = 0; k < 10; k++) Mesh.Ring(U(x), U(y), U(R - 4.5f), U(R - 1.5f), k * 36f, k * 36f + 21f, BonnieInk.Flag);
        }
        Star(X, Y, 18f, last ? BonnieInk.Pink : BonnieInk.Cap, 2.2f);
        Words(last ? BonnieInk.Yellow : BonnieInk.Pink);
    }

    // From the top, clockwise.
    private static float At(int petal, bool across) => across ? X + (petal == 1 ? Out : petal == 3 ? -Out : 0f) : Y + (petal == 0 ? -Out : petal == 2 ? Out : 0f);
}

internal sealed class BonnieStairs : BonnieLook
{
    private const float First = 20f, Tread = 20f, Ground = 100f, Rise = 13f, Edge = 3.5f;

    protected override void Draw()
    {
        bool last = Scene.Last;
        if (last)
        {
            Plate(2f, 3f, 100f, 98f, 12f, BonnieInk.Blue, 4f);
            Rays(52f, 46f, new[] { 13f, 5f, 91f, 5f, 100f, 14f, 100f, 90f, 91f, 99f, 13f, 99f, 4f, 90f, 4f, 14f });
            Dots(new PanelBox(6f, 7f, 92f, 90f), 11f, 1.3f, BonnieInk.Print, (x, y) => true);
        }
        Plate(3f, Ground - 5f, First - 2f, 6f, 1f, Scene.Stage == 0 ? BonnieInk.Pink : BonnieInk.White, 3f);
        for (int i = 0; i < 4; i++) Plate(First + i * Tread, Top(i), Tread, Ground - Top(i), 1f, Face(i), Edge);
        if (last)
        {
            Her(50f, 9f, Cell(46f), true);
            Star(14f, 26f, 9f, BonnieInk.Yellow, 1.6f);
            Star(88f, 30f, 8f, BonnieInk.White, 1.6f);
        }
        else
        {
            int at = Scene.Stage - 1;
            float floor = at < 0 ? Ground - 5f : Top(at);
            if (Scene.Target && Scene.Stage >= 0) Ghost(First + Scene.Stage * Tread + (Scene.Stage == BonnieTrail.Last - 1 ? 5f : 11f), Top(Scene.Stage));
            if (at >= 0) Pennant(First + at * Tread + 3f, floor);
            // While nobody knows how far it is, nobody stands there either.
            if (Scene.Stage >= 0) Her(at < 0 ? 11f : First + at * Tread + 10f, floor - 1.5f, Cell(24f), false);
        }
        Words(last ? BonnieInk.Yellow : BonnieInk.Flag);
    }

    private static float Top(int step) => Ground - 13f - step * Rise;

    private int Face(int step) => step >= Scene.Stage ? BonnieInk.Step : step == Scene.Stage - 1 && !Scene.Last ? BonnieInk.Pink : BonnieInk.White;

    private void Pennant(float x, float floor)
    {
        Line(x, floor, x, floor - 44f, 6f, BonnieInk.Ink);
        Line(x, floor, x, floor - 44f, 3f, BonnieInk.Pole);
        float[] cloth = { x + 1f, floor - 44f, x + 29f, floor - 33f, x + 1f, floor - 22f };
        Shape(1.8f, BonnieInk.Ink, cloth);
        Shape(0f, BonnieInk.Flag, cloth);
    }

    // Where the next one will be.
    private void Ghost(float x, float floor)
    {
        Dashes(x, floor, x, floor - 44f, 4f, 3.6f, 2.5f, BonnieInk.Ink);
        Shape(1.4f, BonnieInk.White, x + 1f, floor - 44f, x + 25f, floor - 33f, x + 1f, floor - 22f);
        Dashes(x + 1f, floor - 44f, x + 25f, floor - 33f, 4f, 5f, 2.8f, BonnieInk.Flag);
        Dashes(x + 25f, floor - 33f, x + 1f, floor - 22f, 4f, 5f, 2.8f, BonnieInk.Flag);
        Dashes(x + 1f, floor - 22f, x + 1f, floor - 44f, 4f, 5f, 2.8f, BonnieInk.Flag);
    }
}

internal sealed class BonnieClipping : BonnieLook
{
    // The lower edge, from the right: in and out in turn.
    private static readonly float[] Torn =
    {
        298f, 94f, 282f, 99f, 266f, 93f, 248f, 100f, 230f, 94f, 212f, 100f, 194f, 95f, 176f, 101f, 158f, 95f, 140f, 101f,
        122f, 95f, 104f, 101f, 86f, 95f, 68f, 101f, 50f, 95f, 32f, 101f, 16f, 96f
    };

    protected override void Draw()
    {
        bool last = Scene.Last;
        Scrap(2.5f, 3f, 2f, BonnieInk.Ink);
        Scrap(0f, 0f, 2f, BonnieInk.Ink);
        Scrap(0f, 0f, 0f, last ? BonnieInk.News : BonnieInk.Paper);
        Plate(14f, 14f, 74f, 70f, 0f, last ? BonnieInk.Blue : BonnieInk.Pink, 3f);
        if (last)
        {
            Rays(51f, 49f, new[] { 15.5f, 15.5f, 86.5f, 15.5f, 86.5f, 82.5f, 15.5f, 82.5f });
            Her(51f, 16f, Cell(58f), true);
        }
        else if (Scene.Stage > 0) Her(51f, 82.5f, Cell(58f), false);
        else Write("?", 51f, 70f, 58f, BonnieInk.White, .08f, 60f, true);

        string name = BonnieWords.Name(Scene.Stage);
        bool numbered = Scene.Stage > 0 && !last;
        Write(name, 100f, 46f, numbered ? 40f : 35f, last ? BonnieInk.Flag : BonnieInk.Ink, 0f, numbered ? 130f : 186f, false);
        // The rest of the article.
        if (numbered)
            for (int i = 0; i < 3; i++) Rect(240f, 18f + 9f * i, i == 2 ? 30f : 46f, 3.5f, 0f, BonnieInk.Shade);
        Rect(100f, 55f, 188f, 33f, 0f, last ? BonnieInk.Blue : Scene.Target ? BonnieInk.Flag : BonnieInk.Dull);
        Write(BonnieWords.Next(Scene), 194f, 79f, 22f, BonnieInk.White, 0f, 176f, true);
    }

    private void Scrap(float dx, float dy, float grow, int color)
    {
        Shape(grow, color, 4f + dx, 6f + dy, 294f + dx, 3f + dy, 298f + dx, 94f + dy, 6f + dx, 96f + dy);
        for (int i = 0; i + 5 < Torn.Length; i += 4)
            Shape(grow, color, Torn[i] + dx, Torn[i + 1] - 4f + dy, Torn[i] + dx, Torn[i + 1] + dy, Torn[i + 2] + dx, Torn[i + 3] + dy,
                Torn[i + 4] + dx, Torn[i + 5] + dy, Torn[i + 4] + dx, Torn[i + 5] - 4f + dy);
    }
}

// What every stage does, for whoever wants to read it.
internal sealed class BonnieCard : BonnieLook
{
    internal const float W = 452f, H = 326f;

    internal void Lay(BonnieSheet sheet, int stage, float scale, float pixel, Func<string, float, float> measure)
    {
        Begin(sheet, scale, pixel, measure, W, H, 1f);
        Scene = new BonnieScene { Stage = stage };
        Draw();
    }

    protected override void Draw()
    {
        int stage = Scene.Stage;
        Rect(0f, 0f, W, H, 9f, BonnieInk.Paper);
        Write("隐匿调查", 18f, 34f, 23f, BonnieInk.Ink, 0f, 120f, false);
        string note = stage < 0 ? "目前的进度未知，下次触发后恢复" : "每击倒一只调查目标，推进一步";
        Write(note, W - 16f - Wide(note, 16f), 33f, 16f, BonnieInk.Plum, 0f, 290f, false);
        for (int i = 0; i < BonnieTrail.Last; i++)
        {
            float y = 47f + i * 68f;
            bool now = i + 1 == stage, next = stage >= 0 && i == stage;
            if (next) Plate(12f, y, 428f, 62f, 9f, BonnieInk.Pink, 3f);
            else if (now) Plate(12f, y, 428f, 62f, 9f, BonnieInk.White, 2.5f, BonnieInk.Flag);
            else Rect(12f, y, 428f, 62f, 9f, BonnieInk.Row);
            Write(BonnieWords.Name(i + 1), 24f, y + 27f, 20f, BonnieInk.Ink, 0f, 88f, false);
            if (next || now) Write(next ? "下次触发" : "现在", 24f, y + 50f, 16f, next ? BonnieInk.Ink : BonnieInk.Flag, 0f, 88f, false);
            Write(BonnieWords.Effects[i][0], 118f, y + 26f, 17f, BonnieInk.Ink, 0f, 312f, false);
            Write(BonnieWords.Effects[i][1], 118f, y + 50f, 16f, next ? BonnieInk.Ink : BonnieInk.Plum, 0f, 312f, false);
        }
    }
}
