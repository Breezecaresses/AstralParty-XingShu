using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;

// Standalone with Targeting/SpawnMarkLayout.cs and the shapes of the player panel. Reads the
// finished triangles like a screen would.
internal static class SpawnMarkLayoutTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Sizes();
        Figure();
        Tag();
        Bar();
        Opened();
        Crowd();
        States();
        Room();
        Console.WriteLine("PASS: " + _checks + " spawn mark checks");
    }

    // Every triangle over a point, from the first one drawn to the last.
    private static List<int> Over(PanelMesh mesh, float x, float y)
    {
        var colors = new List<int>();
        for (int i = 0; i < mesh.Triangles.Count; i += 3)
        {
            PanelVertex a = mesh.Vertices[mesh.Triangles[i]], b = mesh.Vertices[mesh.Triangles[i + 1]], c = mesh.Vertices[mesh.Triangles[i + 2]];
            float one = Side(a, b, x, y), two = Side(b, c, x, y), three = Side(c, a, x, y);
            if (one > 0f && two > 0f && three > 0f || one < 0f && two < 0f && three < 0f) colors.Add(a.Color);
        }
        return colors;
    }

    private static float Side(PanelVertex a, PanelVertex b, float x, float y) => (b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X);

    private static void Sizes()
    {
        Check(SpawnFigure.Cell(105f, 1f, 0) == 4, "four pixels for a cell at the usual distance");
        Check(SpawnFigure.Cell(10f, 1f, 0) == 2 && SpawnFigure.Cell(9000f, 1f, 0) == 12, "never too small to know it, never all over the screen");
        int now = 0, changes = 0;
        for (int i = 0; i < 400; i++)
        {
            int next = SpawnFigure.Cell(109f + (float)Math.Sin(i) * 2f, 1f, now);
            if (now != 0 && next != now) changes++;
            now = next;
        }
        Check(changes == 0, "a camera that trembles does not change the size");
        Check(SpawnFigure.Contour(0f) == 0f && SpawnFigure.Contour(1f) == 1f, "ends of the scale");
        for (float solid = .05f; solid < 1f; solid += .05f) Check(SpawnFigure.Contour(solid) > solid && SpawnFigure.Contour(solid) < 1f, "the contour is a little stronger");
    }

    // The board is seen through it, so what lies twice over a point would be seen as well.
    private static void Figure()
    {
        var random = new Random(7);
        foreach (float pixel in new[] { 1f, 1.1055f, .75f })
        {
            for (int sample = 0; sample < 4; sample++)
            {
                var ink = new int[256];
                for (int i = 0; i < ink.Length; i++) ink[i] = random.Next(10) < 2 + 2 * sample ? random.Next(3) == 0 ? 0 : random.Next(0x1000000) : -1;
                float cell = (sample == 2 ? 2 : sample == 3 ? 7 : 4) * pixel;
                var contour = new PanelMesh();
                var body = new PanelMesh();
                contour.Clear(pixel);
                body.Clear(pixel);
                SpawnFigure.Draw(contour, body, ink, cell);
                float rim = Math.Min(cell, PanelGrid.Thick(cell * .42f, pixel));
                Check(contour.Vertices.All(v => !v.Clear) && body.Vertices.All(v => !v.Clear), "pixels have hard edges");
                for (int row = -1; row <= 16; row++)
                {
                    for (int column = -1; column <= 16; column++)
                    {
                        foreach (float at in new[] { rim * .47f / cell, .513f, 1f - rim * .47f / cell })
                        {
                            foreach (float down in new[] { rim * .43f / cell, .519f, 1f - rim * .43f / cell })
                            {
                                float x = (column + at) * cell, y = (row + down) * cell;
                                List<int> all = Over(contour, x, y), inside = Over(body, x, y);
                                int color = Color(ink, column, row);
                                Check(all.Count + inside.Count <= 1, "no part lies over another one");
                                if (color >= 0) Check((SpawnFigure.Inked(color) ? all : inside).SequenceEqual(new[] { color }), "every cell has its color");
                                else Check(inside.Count == 0 && all.Count == (Near(ink, x, y, cell, rim) ? 1 : 0) && all.All(c => c == PanelInk.Edge), "a white line all around it, and only there");
                            }
                        }
                    }
                }
            }
        }
        int[] small = Enumerable.Repeat(-1, 256).ToArray();
        small[2 * 16 + 5] = small[14 * 16 + 2] = small[9 * 16 + 13] = 0xFF0000;
        PanelBox extent = SpawnFigure.Extent(small);
        Check(extent.X == 2f && extent.Y == 2f && extent.Right == 14f && extent.Bottom == 15f, "how much of the square is used");
        Check(SpawnFigure.Extent(Enumerable.Repeat(-1, 256).ToArray()).W == 16f, "an empty picture has a size as well");
    }

    private static int Color(int[] ink, int column, int row) => column < 0 || column > 15 || row < 0 || row > 15 ? -1 : ink[row * 16 + column];

    private static bool Near(int[] ink, float x, float y, float cell, float rim)
    {
        foreach (float dx in new[] { -rim, 0f, rim })
            foreach (float dy in new[] { -rim, 0f, rim })
                if (Color(ink, (int)Math.Floor((x + dx) / cell), (int)Math.Floor((y + dy) / cell)) >= 0) return true;
        return false;
    }

    private static void Tag()
    {
        foreach (float scale in new[] { .65f, .84f, 1f, 1.6f })
        {
            foreach (float pixel in new[] { 1f, 1.1055f })
            {
                foreach (bool named in new[] { true, false })
                {
                    SpawnTag tag = SpawnTag.Place(8f * scale, 28f * scale, named ? 80f * scale : 0f, named ? 24f * scale : 0f, scale);
                    Check(Math.Abs(tag.Left + tag.Right) < .01f, "in the middle of its tile");
                    Check(tag.NumberX > tag.Left && tag.WordX >= tag.NumberX + 8f * scale && tag.WordX + 28f * scale < tag.Split, "when it comes is in the first pane");
                    if (named) Check(tag.HeadX > tag.Split && tag.NameX > tag.HeadX + 24f * scale && tag.NameX + 80f * scale < tag.Right, "who comes is in the second one");
                    else Check(tag.Split == tag.Right, "there is no empty pane");
                    var mesh = new PanelMesh();
                    mesh.Clear(pixel);
                    tag.Draw(mesh, 1);
                    PanelBox bounds = tag.Bounds;
                    Check(mesh.Vertices.All(v => v.X >= bounds.X && v.X <= bounds.Right && v.Y >= bounds.Y && v.Y <= bounds.Bottom), "nothing is outside of what it says");
                    float middle = tag.Height * .5f;
                    Check(Over(mesh, tag.WordX, 4f * scale).Last() == SpawnInk.Near, "yellow for the next wave");
                    Check(Over(mesh, tag.Left - SpawnTag.Line * scale * .5f, middle).SequenceEqual(new[] { PanelInk.Ink }), "a dark line around it");
                    Check(Over(mesh, tag.Left - (SpawnTag.Line + SpawnTag.Edge * .4f) * scale, middle)[0] == PanelInk.Edge, "and a light one around that");
                    // From one side to the other there is no gap, and nowhere more than two layers but for the dots.
                    for (float x = tag.Left - SpawnTag.Line * scale; x < tag.Right + SpawnTag.Line * scale; x += .173f)
                    {
                        List<int> over = Over(mesh, x, 5f * scale + .013f);
                        Check(over.Count > 0 && over.Count <= 3, "no gap and no pile at " + x + ": " + over.Count);
                    }
                }
            }
        }
    }

    private static float Width(string text, int size, bool digits) => text.Sum(c => c < 128 || c == '×' ? .55f * size : size);

    private static SpawnWave Wave(int turns, params string[] faces)
    {
        var wave = new SpawnWave { EventId = turns, Turns = turns, Event = "event" };
        foreach (string face in faces) wave.Faces.Add(new SpawnFace { MonsterId = 1000 + wave.Faces.Count, Name = face.Split('*')[0], Count = face.Contains('*') ? int.Parse(face.Split('*')[1]) : 1 });
        return wave;
    }

    private static int Heads(SpawnBar bar) => bar.Parts.Count(part => part.Piece == SpawnPiece.Head);

    private static bool Says(SpawnBar bar, string text) => bar.Parts.Any(part => part.Piece == SpawnPiece.Text && part.Text == text);

    private static void Tidy(SpawnBar bar, List<SpawnWave> waves)
    {
        float end = 0f;
        foreach (SpawnBarPart part in bar.Parts)
        {
            Check(part.X >= end - .01f && part.Wide > 0f, "one thing after the other");
            end = part.X + part.Wide;
        }
        Check(end <= bar.Width + 2f * bar.Scale, "all of it is on the bar");
        for (int i = 1; i < bar.Zones.Count; i++) Check(bar.Zones[i].Box.X >= bar.Zones[i - 1].Box.Right - 7f * bar.Scale, "one zone after the other");
        Check(bar.Zones[0].Wave == -1 && bar.Zones.Skip(1).All(zone => zone.Wave >= 0 && zone.Face < Math.Max(1, waves[zone.Wave].Faces.Count)), "the eye comes first");
        var mesh = new PanelMesh();
        mesh.Clear(1f);
        bar.Draw(mesh, waves);
        PanelBox bounds = bar.Bounds;
        Check(mesh.Vertices.All(v => v.X >= bounds.X && v.X <= bounds.Right && v.Y >= bounds.Y && v.Y <= bounds.Bottom), "nothing is outside of the bar");
    }

    private static void Bar()
    {
        var bar = new SpawnBar();
        var waves = new List<SpawnWave> { Wave(1, "孩子王嘎呜", "采集小熊"), Wave(2, "玩具恐龙") };
        bar.Arrange(waves, SpawnBarState.Waves, true, 900f, 1f, Width);
        Tidy(bar, waves);
        Check(Heads(bar) == 3 && Says(bar, "孩子王嘎呜") && Says(bar, "采集小熊") && Says(bar, "玩具恐龙"), "with enough room everybody has a name");
        float all = bar.Width;
        bar.Arrange(waves, SpawnBarState.Waves, true, all - 1f, 1f, Width);
        Tidy(bar, waves);
        Check(Heads(bar) == 3 && Says(bar, "孩子王嘎呜") && !Says(bar, "玩具恐龙") && bar.Width < all, "the later wave loses its names first");
        bar.Arrange(waves, SpawnBarState.Waves, true, bar.Width - 1f, 1f, Width);
        Tidy(bar, waves);
        Check(Heads(bar) == 3 && !Says(bar, "孩子王嘎呜"), "then all of them do, but nobody is missing");

        // Next to the slanted button, from top to bottom.
        var button = new PanelBox(859f, 43f, 200f, 36f);
        float x = SpawnBar.DockX(button, bar.Width, 1f);
        Check(x + bar.Width < button.X && button.X - x - bar.Width < 8f, "it ends where the button begins");
        // The button is as slanted as the bar, and every click on it is its own.
        for (float y = 0f; y < 36f; y += 1f) Check(!bar.Covers(button.X + y * SpawnBar.Lean - x, y), "the button keeps its corner: " + y);
        Check(bar.Covers(1f, 1f) && bar.Covers(bar.Width - 1f, 1f) && bar.Covers(bar.Foot - 2f, bar.Height) && !bar.Covers(bar.Foot - 2f, 1f), "it takes what is on it");
        Check(!bar.Covers(-1f, 5f) && !bar.Covers(5f, -1f) && !bar.Covers(5f, bar.Height + 9f), "and nothing else");
        foreach (float scale in new[] { .65f, 1f, 1.6f })
        {
            bar.Arrange(waves, SpawnBarState.Waves, false, 900f, scale, Width);
            Tidy(bar, waves);
            Check(Math.Abs(bar.Height - SpawnBar.Tall * scale) < .01f, "it grows with its scale");
        }
    }

    // What the game opens below the rounds, on a screen of 1920 by 1080.
    private static void Opened()
    {
        var bar = new SpawnBar();
        var waves = new List<SpawnWave> { Wave(2, "孩子王嘎呜", "采集小熊", "闹钟猫头鹰") };
        bar.Arrange(waves, SpawnBarState.Waves, true, 900f, 1f, Width);
        var button = new PanelBox(859f, 43f, 200f, 36f);
        var docked = new PanelBox(SpawnBar.DockX(button, bar.Width, 1f), button.Y, bar.Width, bar.Height);
        PanelBox tasks = new PanelBox(546f, 45f, 540f, 294f), card = new PanelBox(480f, 43f, 440f, 644f);
        Check(tasks.Meets(docked) && docked.Meets(tasks), "the list of tasks opens over the bar");
        Check(card.Meets(docked), "so does the card of an event");
        var moved = new PanelBox(100f, 700f, bar.Width, bar.Height);
        Check(!tasks.Meets(moved) && !card.Meets(moved), "it may stay where nothing opens");
        Check(!new PanelBox(0f, 0f, 10f, 10f).Meets(new PanelBox(10f, 0f, 10f, 10f)), "side by side is not over it");
        Check(!new PanelBox(0f, 0f, 10f, 10f).Meets(new PanelBox(0f, 10f, 10f, 10f)), "nor is one below the other");
    }

    // The fullest wave there is: six monsters of three kinds, and another one behind it.
    private static void Crowd()
    {
        var bar = new SpawnBar();
        var waves = new List<SpawnWave> { Wave(1, "蟹布罗*4", "练家子", "大嗓门"), Wave(2, "姬梦枫（孔雀意识）", "天川真梦梓（友方）", "海王鲨", "海盗鲨鱼*4") };
        for (float limit = 1200f; limit >= 60f; limit -= 7f)
        {
            bar.Arrange(waves, SpawnBarState.Waves, true, limit, 1f, Width);
            Tidy(bar, waves);
            int heads = Heads(bar);
            Check(bar.Width <= limit || heads <= 1, "it stays within its room: " + limit);
            Check(heads == 7 ? !bar.Parts.Any(part => part.Piece == SpawnPiece.Text && part.Text.StartsWith("+")) : Says(bar, "+" + (7 - heads)), "whoever is missing is counted: " + heads);
            Check(bar.Parts.Any(part => part.Piece == SpawnPiece.When), "when is always there");
        }
        // Two events in the same round share one label.
        waves = new List<SpawnWave> { Wave(1, "A"), Wave(1, "B") };
        waves[1].EventId = 9;
        bar.Arrange(waves, SpawnBarState.Waves, true, 900f, 1f, Width);
        Check(bar.Parts.Count(part => part.Piece == SpawnPiece.When) == 1 && Heads(bar) == 2, "one label for one round");
    }

    // The small map takes a little more room in every frame while it opens. That is no reason to draw it again.
    private static void Room()
    {
        var bar = new SpawnBar();
        var other = new SpawnBar();
        var waves = new List<SpawnWave> { Wave(1, "A*2", "B"), Wave(2, "C", "D*3") };
        string Look(SpawnBar of) => string.Join("|", of.Parts.Select(part => part.Piece + " " + part.X + " " + part.Text));
        int same = 0;
        for (float limit = 30f; limit < 760f; limit += 7f)
        {
            bar.Arrange(waves, SpawnBarState.Waves, true, limit, 1f, Width);
            for (float now = 30f; now < 760f; now += 5f)
            {
                other.Arrange(waves, SpawnBarState.Waves, true, now, 1f, Width);
                if (bar.Suits(now)) same++;
                Check(bar.Suits(now) == (Look(bar) == Look(other)), "drawn again only when it changes: " + limit + " " + now);
            }
        }
        Check(same > 0, "some of them are the same");
    }

    private static void States()
    {
        var bar = new SpawnBar();
        var none = new List<SpawnWave>();
        bar.Arrange(none, SpawnBarState.Calm, true, 400f, 1f, Width);
        Tidy(bar, none);
        Check(bar.Zones.Count == 1 && bar.Parts.Count == 1 && bar.Width < 180f, "it is small while nothing happens");
        bar.Arrange(new List<SpawnWave> { Wave(1, "A") }, SpawnBarState.Off, true, 400f, 1f, Width);
        Check(Heads(bar) == 0 && Says(bar, "刷怪预警已停用"), "it says so when it is off");
        SpawnWave unknown = Wave(1);
        unknown.Place = SpawnPlace.Unknown;
        var waves = new List<SpawnWave> { unknown };
        bar.Arrange(waves, SpawnBarState.Waves, true, 400f, 1f, Width);
        Tidy(bar, waves);
        Check(Says(bar, "event 落点未知") && bar.Zones.Count == 2 && bar.Zones[1].Face == -1, "an event without a known place is named");
        // Its card may tell who comes. Where there is no room for that, the event is named again.
        unknown.Brief = "果冻战士、果冻护卫×2";
        bar.Arrange(waves, SpawnBarState.Waves, true, 400f, 1f, Width);
        Tidy(bar, waves);
        float whole = bar.Width;
        Check(Says(bar, "果冻战士、果冻护卫×2 落点未知") && bar.Suits(400f), "who comes, by the card");
        bar.Arrange(waves, SpawnBarState.Waves, true, whole - 10f, 1f, Width);
        Tidy(bar, waves);
        Check(Says(bar, "event 落点未知") && bar.Width < whole - 10f && !bar.Suits(whole), "the name of the event is shorter");
        waves = new List<SpawnWave> { Wave(1, "A"), unknown };
        unknown.Turns = 2;
        bar.Arrange(waves, SpawnBarState.Waves, true, 900f, 1f, Width);
        whole = bar.Width;
        bar.Arrange(waves, SpawnBarState.Waves, true, whole - 10f, 1f, Width);
        Check(Says(bar, "A") && Says(bar, "event 落点未知"), "the later wave gives way first");
        bar.Arrange(none, SpawnBarState.Calm, true, 400f, 1f, Width);
        float calm = bar.Width;
        Check(Says(bar, "近 2 轮无刷怪"), "nothing to come");
        bar.Arrange(none, SpawnBarState.Vote, true, 400f, 1f, Width);
        Tidy(bar, none);
        Check(Says(bar, "选举结束后首领登场") && bar.Zones.Count == 1 && bar.Width < calm + 40f, "nothing before the vote: " + bar.Width);
        SpawnWave random = Wave(2, "A*4");
        random.Place = SpawnPlace.Random;
        waves = new List<SpawnWave> { random };
        bar.Arrange(waves, SpawnBarState.Waves, true, 400f, 1f, Width);
        Tidy(bar, waves);
        Check(Says(bar, "随机") && Says(bar, "×4"), "who comes, how many, and that nobody knows where");
    }
}
