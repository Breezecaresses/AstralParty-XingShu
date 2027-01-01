using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PlayerHeadLayout.cs, Utilities/PlayerHeadShape.cs and
// Engine/MonsterBadgeModel.cs.
internal static class PlayerHeadLayoutTests
{
    private static int _checks;
    private const float Epsilon = .01f;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) <= Epsilon;
    private static bool Apart(PlateBox a, PlateBox b) =>
        a.Right <= b.X + Epsilon || b.Right <= a.X + Epsilon ||
        a.Bottom <= b.Y + Epsilon || b.Bottom <= a.Y + Epsilon;

    public static void Main()
    {
        Check(PlayerHeadLayout.Change(4, 2) == 2, "show gain, not the base stat");
        Check(PlayerHeadLayout.Change(1, 2) == -1, "show penalty");
        Check(PlayerHeadLayout.Change(0, 0) == 0, "no lingering modifier after reset");
        Check(PlayerHeadLayout.Change(int.MaxValue, int.MinValue) == 4294967295L, "gain overflow");
        Check(PlayerHeadLayout.Change(int.MinValue, int.MaxValue) == -4294967295L, "loss overflow");
        Check(PlayerHeadLayout.Health(2) == HeadTone.Danger && PlayerHeadLayout.Health(3) == HeadTone.Normal,
            "low HP boundary and recovery");
        Check(PlayerHeadLayout.Cooldown(-1, 4, 4) == HeadTone.Muted, "passive skill");
        Check(PlayerHeadLayout.Cooldown(0, 4, 4) == HeadTone.Ready, "reset on cast round");
        Check(PlayerHeadLayout.Cooldown(1, 4, 4) == HeadTone.Used, "fresh use even with reduced CD");
        Check(PlayerHeadLayout.Cooldown(2, 5, 4) == HeadTone.Cooling, "fresh tint ends next round");
        Check(PlayerHeadLayout.Cooldown(2, -1, -1) == HeadTone.Cooling, "unknown rounds do not prove a cast");

        // The anchor is the measured top of the hair, so a small gap is enough. A
        // wide one would only push the plate towards whoever stands behind.
        Check(PlayerHeadLayout.HeadGap >= 6f && PlayerHeadLayout.HeadGap <= 16f, "close to the hair, but clear of it");
        Texts();
        Measure(false);
        Measure(true);
        Ticks();
        Figure();
        SmallerWithTheCamera();
        Console.WriteLine("PASS: " + _checks + " player head checks");
    }

    // Plates that the free camera has made smaller are drawn again for it. Compared to its plate the
    // figure stays as large as it was, whatever the size: it must not jump when the camera stops.
    private static void SmallerWithTheCamera()
    {
        var usual = new PlayerHeadLayout();
        var small = new PlayerHeadLayout();
        for (float pixel = .25f; pixel < 3f; pixel += .013f)
        {
            Check(PlayerHeadLayout.Coarser(pixel, 1f) == pixel, "nothing changes at the usual size, pixel " + pixel);
            Fill(usual, Full(), pixel, true);
            float last = 0f;
            for (float zoom = 1f; zoom >= .35f; zoom -= .05f)
            {
                float drawn = PlayerHeadLayout.Coarser(pixel, zoom);
                string name = $" (pixel {pixel}, zoom {zoom})";
                Check(drawn >= pixel && drawn >= last && drawn <= Math.Max(pixel, 2.2f) + .001f, "coarser, step by step" + name);
                last = drawn;
                Fill(small, Full(), drawn, true);
                Check(Near(small.Figure.W, usual.Figure.W), "the figure stays as large" + name);
            }
        }
    }

    private static HeadReading Full() => new HeadReading
    {
        HasCooldown = true, Cooldown = HeadTone.Cooling, Remaining = 1, Rounds = 3,
        HasHealth = true, Hp = 11, MaxHp = 11,
        HasStats = true, Attack = 3, AttackChange = 2, Defense = 3, DefenseChange = 2
    };

    private static void Texts()
    {
        var reading = Full();
        string All() => string.Join(" ", Enumerable.Range(0, PlayerHeadLayout.LabelCount).Select(i => reading.Text((HeadLabel)i)));
        // The amount next to an arrow has no sign: the arrow says which way.
        Check(All() == "11 /11 3 2 3 2  1", "all values");
        reading.DefenseChange = -12;
        reading.AttackChange = 0;
        reading.HasMove = true;
        reading.Move = 1;
        Check(All() == "11 /11 3  3 12 +1 1", "loss, no change and extra movement");
        reading.Move = -2;
        reading.Cooldown = HeadTone.Used;
        Check(All() == "11 /11 3  3 12 -2 1", "less movement, just used");
        foreach (var tone in new[] { HeadTone.Ready, HeadTone.Muted })
        {
            reading.Cooldown = tone;
            Check(reading.Text(HeadLabel.Cooldown) == "", "a sign instead of a number at " + tone);
        }
        // Everything else would come out blank: the number font has only these.
        Check(All().All(c => "0123456789/+- ".IndexOf(c) >= 0), "only glyphs of the number font");
        Check(new HeadReading().Empty && !reading.Empty, "empty reading");
        Check(!new HeadReading { Hp = 1 }.Low && new HeadReading { HasHealth = true, Hp = 1 }.Low,
            "no alarm for health that is switched off");
        Check(new HeadReading().Equals(default(HeadReading)) && !Full().Equals(reading) && Full().Equals(Full()),
            "a changed reading is noticed");
    }

    // Advance of the game's number font, rounded to whole units like FairyGUI does.
    private static float Advance(string text, int size)
    {
        const string glyphs = "0123456789/+-";
        float[] em = { .631f, .444f, .492f, .526f, .606f, .535f, .572f, .575f, .587f, .589f, .455f, .579f, .444f };
        return (float)Math.Round(text.Sum(c => em[glyphs.IndexOf(c)]) * size);
    }

    private static float[] Fill(PlayerHeadLayout layout, HeadReading reading, float pixel, bool figure = false)
    {
        var widths = new float[PlayerHeadLayout.LabelCount];
        for (int i = 0; i < widths.Length; i++)
        {
            string text = reading.Text((HeadLabel)i);
            widths[i] = Advance(text, PlayerHeadLayout.FontSize((HeadLabel)i, text.Length));
        }
        layout.Measure(reading, widths, pixel, figure);
        return widths;
    }

    private static bool Whole(float value, float pixel) => Math.Abs(value / pixel - Math.Round(value / pixel)) < .01;

    private static IEnumerable<HeadReading> Readings()
    {
        // All switches, with small, large and lowered values. The last one is empty.
        for (int mask = 15; mask >= 0; --mask)
        {
            foreach (int kind in new[] { 0, 1, 2, 3 })
            {
                var r = new HeadReading
                {
                    HasCooldown = (mask & 1) != 0, HasHealth = (mask & 2) != 0,
                    HasStats = (mask & 4) != 0, HasMove = (mask & 8) != 0,
                    Cooldown = HeadTone.Cooling, Remaining = 1, Rounds = 2, Hp = 11, MaxHp = 11, Attack = 1, Defense = 1, Move = 1
                };
                if (kind == 1) { r.Attack = 3; r.AttackChange = 2; r.Defense = 3; r.DefenseChange = 2; }
                if (kind == 2)
                {
                    r.Remaining = r.Rounds = 12; r.Hp = 100; r.MaxHp = 120; r.Move = 12;
                    r.Attack = 20; r.AttackChange = 18; r.Defense = 14; r.DefenseChange = 10;
                }
                if (kind == 3) { r.Hp = 2; r.Attack = 0; r.AttackChange = -2; r.Defense = -10; r.DefenseChange = -12; r.Move = -10; }
                yield return r;
            }
        }
    }

    // One tick per hit point, or one plain bar: that depends on the maximum alone.
    // A bonus makes the plate wider and must not change the looks of the bar.
    private static void Ticks()
    {
        var layout = new PlayerHeadLayout();
        foreach (float pixel in new[] { .45f, .5f, .6f, .75f, 1f, 1.09f, 1.5f, 1.67f, 1.9f, 2.2f })
        {
            for (int max = 1; max <= 40; max++)
            {
                for (int mask = 0; mask < 16; mask++)
                {
                    var reading = new HeadReading
                    {
                        HasHealth = true, Hp = max, MaxHp = max, HasStats = (mask & 1) != 0, Attack = 1, Defense = 1,
                        AttackChange = (mask & 2) != 0 ? 1 : 0, DefenseChange = (mask & 2) != 0 ? 1 : 0,
                        HasMove = (mask & 4) != 0, Move = 1, HasCooldown = (mask & 8) != 0, Cooldown = HeadTone.Ready, Rounds = 3
                    };
                    Fill(layout, reading, pixel);
                    Check(PlayerHeadLayout.Ticked(max, layout.Bar.W) == max <= 16,
                        $"looks of the bar for {max} hit points, parts {mask}, pixel {pixel}");
                    Check(max > 16 || layout.Bar.W / max >= 6.4f, "ticks are wide enough to be counted");
                }
            }
        }
    }

    // The character on top adds height and changes nothing else.
    private static void Figure()
    {
        PlayerHeadLayout with = new PlayerHeadLayout(), without = new PlayerHeadLayout();
        foreach (float pixel in new[] { .3f, .45f, .5f, .667f, .75f, 1f, 1.09f, 1.25f, 1.5f, 1.9f, 2.14f, 2.2f })
        {
            foreach (var reading in Readings())
            {
                Fill(with, reading, pixel, true);
                Fill(without, reading, pixel);
                string name = $" (cd {reading.HasCooldown}, hp {reading.HasHealth} {reading.Hp}, stats {reading.HasStats}, move {reading.HasMove}, pixel {pixel})";
                Check(without.Figure.W == 0f && without.Crest == 0f, "nobody on top" + name);
                Check(Near(with.Width, without.Width) && Near(with.Height, without.Height + with.Crest), "only higher" + name);
                Check(Near(with.DialX, without.DialX) && Near(with.DialY, without.DialY + with.Crest) &&
                    Near(with.Plate.X, without.Plate.X) && Near(with.Plate.W, without.Plate.W) &&
                    Near(with.Plate.H, without.Plate.H), "the same plate" + name);
                if (with.Plate.W == 0f)
                {
                    Check(with.Figure.W == 0f && with.Crest == 0f, "nobody on a stopwatch alone" + name);
                    continue;
                }
                PlateBox box = with.Figure, plate = with.Plate;
                float cell = box.W / PlayerHeadLayout.FigureCells, rim = with.Edge + with.Line;
                Check(Near(plate.Y, without.Plate.Y + with.Crest) && Whole(with.Crest, pixel) && with.Crest > 0f, "lowered by whole pixels" + name);
                Check(box.W == box.H && cell >= pixel - Epsilon && Whole(cell, pixel) && Whole(box.X, pixel) && Whole(box.Y, pixel),
                    "every cell on whole pixels" + name);
                Check(cell > 1.2f && cell < 2.6f, "about the same size on every screen" + name);
                Check(Near(box.Bottom, plate.Y + PlayerHeadLayout.FigureSink * cell), "feet inside the plate" + name);
                Check(box.X - rim >= -Epsilon && box.Y - rim >= -Epsilon && box.Right + rim <= with.Width, "outline inside the panel" + name);
                // On the straight part of the upper edge, at the right end.
                Check(box.Right <= plate.Right - PlayerHeadLayout.Corner * .4f && box.Right >= plate.Right - PlayerHeadLayout.Corner, "at the right end" + name);
                Check(box.X - plate.X >= plate.Right - box.Right - Epsilon, "as far from the other round corner" + name);
                Check(!reading.HasCooldown || box.X >= with.DialX + with.DialR - 1f, "clear of the stopwatch" + name);
                foreach (var icon in with.Icons) Check(icon.W == 0f || Apart(box, icon), "clear of the icons" + name);
                for (int i = 0; i < PlayerHeadLayout.LabelCount; i++)
                {
                    string text = reading.Text((HeadLabel)i);
                    int size = PlayerHeadLayout.FontSize((HeadLabel)i, text.Length);
                    // The digits lie on top, so a pixel does no harm.
                    Check(text.Length == 0 || Apart(box, new PlateBox(with.TextX[i], with.Baseline[i] - .76f * size + pixel, Advance(text, size), .5f * size)),
                        $"clear of {(HeadLabel)i}" + name);
                }
            }
        }
        Fill(with, Full(), 1f, true);
        Check(with.Figure.W == 32f && Near(with.Crest, 28f), "two pixels a cell at 1080p");
        Fill(with, Full(), .5f, true);
        Check(with.Figure.W == 32f, "four pixels a cell at 2160p");
        // The last digits of the scale change with the camera. They must not decide about the
        // size of a cell, at any setting on any usual screen.
        var full = Full();
        var digits = Fill(with, full, 1f, true);
        foreach (float height in new[] { 720f, 768f, 900f, 1050f, 1080f, 1200f, 1440f, 1600f, 2160f })
        {
            for (int step = 12; step <= 36; step++)
            {
                float exact = 1080f / (height * step * .05f);
                float[] cells = new[] { .99999f, 1f, 1.00001f }.Select(off =>
                {
                    with.Measure(full, digits, exact * off, true);
                    return (float)Math.Round(with.Figure.W / (exact * off));
                }).ToArray();
                Check(cells.Min() == cells.Max() && cells[0] % 16 == 0, $"one size at {height}, {step * 5}%");
            }
        }
    }

    private static void Measure(bool figure)
    {
        // One layout for all of them: nothing may stay behind from the reading before.
        var layout = new PlayerHeadLayout();
        foreach (float pixel in new[] { .45f, .6f, 1f, 1.09f, 1.5f, 1.9f, 2.2f })
        {
            foreach (var reading in Readings())
            {
                var widths = Fill(layout, reading, pixel, figure);
                string name = $" (cd {reading.HasCooldown}, hp {reading.HasHealth} {reading.Hp}, stats {reading.HasStats}, move {reading.HasMove}, pixel {pixel})";
                var plate = layout.Plate;
                var parts = new List<PlateBox>();
                for (int i = 0; i < widths.Length; i++)
                {
                    if (widths[i] == 0f) continue;
                    int size = PlayerHeadLayout.FontSize((HeadLabel)i, reading.Text((HeadLabel)i).Length);
                    var box = new PlateBox(layout.TextX[i], layout.Baseline[i] - .76f * size, widths[i], .76f * size);
                    Check(Whole(layout.Baseline[i], pixel), "digits stand on a whole pixel" + name);
                    if (i == (int)HeadLabel.Cooldown)
                    {
                        float corner = (float)Math.Sqrt(Math.Pow(Math.Max(layout.DialX - box.X, box.Right - layout.DialX), 2) +
                            Math.Pow(Math.Max(layout.DialY - box.Y, box.Bottom - layout.DialY), 2));
                        Check(corner < layout.DialR * (1f - 6.2f / 21f) + pixel, "rounds fit into the ring" + name);
                        continue;
                    }
                    parts.Add(box);
                }
                if (reading.Empty)
                {
                    Check(layout.Width == 0f && layout.Height == 0f && plate.W == 0f &&
                        layout.DialR == 0f && layout.Crest == 0f && layout.Figure.W == 0f, "reset bounds");
                    continue;
                }
                Check(layout.DialR > 0f == reading.HasCooldown, "stopwatch" + name);
                Check(plate.W > 0f == (reading.HasHealth || reading.HasStats || reading.HasMove), "plate" + name);
                for (int i = 0; i < PlayerHeadLayout.IconCount; i++)
                {
                    bool shown = i == 0 ? reading.HasHealth : i == 3 ? reading.HasMove : reading.HasStats;
                    Check(layout.Icons[i].W > 0f == shown, "icon " + i + name);
                    if (shown) parts.Add(layout.Icons[i]);
                }
                if (reading.HasStats)
                {
                    const float arrow = PlayerHeadLayout.ArrowSize;
                    float y = layout.ArrowY - arrow * .43f;
                    if (reading.AttackChange != 0) parts.Add(new PlateBox(layout.AttackArrowX, y, arrow, arrow * .86f));
                    if (reading.DefenseChange != 0) parts.Add(new PlateBox(layout.DefenseArrowX, y, arrow, arrow * .86f));
                }
                Check(layout.Bar.W > 0f == reading.HasHealth, "bar" + name);
                if (reading.HasHealth) parts.Add(layout.Bar);
                if (plate.W == 0f) continue;

                foreach (float edge in new[] { plate.X, plate.Y, plate.Right, plate.Bottom, layout.Edge, layout.Line })
                    Check(Whole(edge, pixel), "sharp outline" + name);
                Check(!reading.HasHealth || Whole(layout.Bar.Y, pixel) && Whole(layout.Bar.H, pixel), "sharp bar" + name);
                Check(layout.Edge >= pixel - Epsilon && layout.Line >= pixel - Epsilon, "outline never disappears" + name);
                Check(plate.X >= layout.Edge && plate.Y >= layout.Edge && plate.Right + layout.Edge <= layout.Width &&
                    plate.Bottom + layout.Edge <= layout.Height, "outline inside the panel" + name);
                float left = reading.HasCooldown ? layout.DialX + layout.DialR + 2f : plate.X + 6f;
                for (int i = 0; i < parts.Count; i++)
                {
                    var part = parts[i];
                    Check(part.X >= left && part.Right <= plate.Right - 6f && part.Y >= plate.Y + 3f &&
                        part.Bottom <= plate.Bottom - 3f, "part " + i + " inside" + name);
                    for (int j = 0; j < i; j++) Check(Apart(part, parts[j]), $"parts {j} and {i} apart" + name);
                }
            }
        }

        // The common cases, in units: the plate is as wide as what it says.
        Fill(layout, Full(), 1f);
        float wide = layout.Width, tall = layout.Height;
        Check(wide > 170f && wide < 195f && tall > 58f && tall < 68f, $"size with bonuses {wide}x{tall}");
        var plain = Full();
        plain.Attack = plain.Defense = 1;
        plain.AttackChange = plain.DefenseChange = 0;
        Fill(layout, plain, 1f);
        Check(layout.Width < wide - 35f && Near(layout.Height, tall), "narrower without bonuses, same rows");
        float shield = layout.Icons[2].X + layout.Icons[2].W * .5f, sword = layout.Icons[1].X + layout.Icons[1].W * .5f;
        Check(shield - sword > 45f, "attack and defence keep their distance on a narrow plate");
        Fill(layout, Full(), 1f);
        Check(Near(layout.Width, wide), "back to the old size");
        plain.HasMove = true;
        plain.Move = 1;
        Fill(layout, plain, 1f);
        float end = layout.TextX[6] + Advance("+1", 19);
        Check(Near(end, layout.Bar.Right), "movement ends where the bar ends");
        // Movement alone, on a plate that is wider than it because of the figure.
        foreach (float pixel in new[] { .45f, 1f, 1.09f, 1.9f, 2.2f })
        {
            foreach (int move in new[] { 1, -2, 12 })
            {
                var widths = Fill(layout, new HeadReading { HasMove = true, Move = move }, pixel);
                float before = layout.Icons[3].X - layout.Plate.X, after = layout.Plate.Right - layout.TextX[6] - widths[6];
                Check(before > 9f && Math.Abs(before - after) < 1f + pixel, $"in the middle: {before} and {after} at {pixel}");
            }
        }
    }
}
