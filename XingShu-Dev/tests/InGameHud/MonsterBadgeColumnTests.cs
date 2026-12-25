using System;
using XingShuRuntime.Engine;

// EndColumn only saves time: with and without it every plate must end up in the same place.
internal static class MonsterBadgeColumnTests
{
    private static readonly Random Dice = new Random(5);
    private static int _checks, _near, _taken;

    private static float Pick(float from, float to) => from + (float)Dice.NextDouble() * (to - from);

    private static PlateBox Box(float left, float right, float width, float height)
    {
        // Edges that meet exactly are the interesting ones, and a part may be empty.
        float unit = Dice.Next(2) == 0 ? 10f : .01f;
        float Snap(float value) => (float)Math.Round(value / unit) * unit;
        return new PlateBox(Snap(Pick(left, right)), Snap(Pick(-20f, 1090f)),
            Dice.Next(12) == 0 ? 0f : Snap(Pick(4f, width)), Dice.Next(12) == 0 ? 0f : Snap(Pick(4f, height)));
    }

    private static bool Same(PlateBox a, PlateBox b) => a.X == b.X && a.Y == b.Y && a.W == b.W && a.H == b.H;

    private static void Check(bool ok, string what)
    {
        _checks++;
        if (!ok) throw new Exception("Different: " + what);
    }

    // What is between two rows, as far as both of them reach, also with a shorter one in the middle.
    private static void Rows()
    {
        var placement = new MonsterBadgePlacement();
        for (int round = 0; round < 3000; round++)
        {
            placement.Begin(new PlateBox(5f, 5f, 1910f, 1070f));
            var rows = new PlateBox[Dice.Next(5)];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new PlateBox(60f, 87f + 141f * i, 300f + 10f * Dice.Next(40), 100f + Dice.Next(47));
                placement.Reserve(rows[i]);
                placement.ReserveRow(rows[i]);
            }
            Check(!placement.InColumn(rows.Length > 0 ? rows[0] : default), "InColumn before the end");
            placement.EndColumn();
            for (int i = 0; i < 20; i++)
            {
                PlateBox box = Box(-40f, 900f, 220f, 60f);
                bool between = false;
                for (int k = 0; k < 3 * rows.Length; k++)
                {
                    int upper = k / 3, lower = upper + k % 3;
                    if (lower == upper || lower >= rows.Length) continue;
                    between |= box.X < rows[upper].Right && box.X < rows[lower].Right && box.Right > 60f &&
                        box.Bottom > rows[upper].Y && box.Y < rows[lower].Bottom;
                }
                Check(placement.InColumn(box) == between, "InColumn");
                if (between) _taken++;
            }
        }
    }

    private static int Main()
    {
        Rows();
        for (int round = 0; round < 6000; round++)
        {
            MonsterBadgePlacement quick = new MonsterBadgePlacement(), plain = new MonsterBadgePlacement();
            // Used again in every frame, so nothing of the frame before may be left.
            for (int frame = 0; frame < 2; frame++)
            {
                var screen = new PlateBox(5f, 5f, 1910f, 1070f);
                quick.Begin(screen);
                plain.Begin(screen);
                for (int i = Dice.Next(4) == 0 ? 0 : Dice.Next(30); i > 0; i--)
                {
                    PlateBox part = Box(40f, 640f, 420f, 90f);
                    quick.Reserve(part);
                    plain.Reserve(part);
                }
                if (frame == 0 || Dice.Next(3) > 0) quick.EndColumn();
                for (int i = 0; i < 14; i++)
                {
                    PlateBox box = Box(-40f, Dice.Next(2) == 0 ? 800f : 1900f, 220f, 60f), a, b;
                    float width = Pick(20f, 220f), height = Pick(12f, 40f);
                    bool hit = plain.IntersectsHud(box);
                    Check(quick.IntersectsHud(box) == hit, "IntersectsHud");
                    if (box.X < 640f) _near++;
                    if (hit) _taken++;
                    switch (Dice.Next(3))
                    {
                        case 0:
                            quick.Reserve(box);
                            plain.Reserve(box);
                            break;
                        case 1:
                            bool left = Dice.Next(2) == 0, other = Dice.Next(2) == 0;
                            Check(quick.TryBeside(box, width, height, 4f, left, other, out a)
                                == plain.TryBeside(box, width, height, 4f, left, other, out b) && Same(a, b), "TryBeside");
                            break;
                        default:
                            Check(quick.TryAbove(box, width, height, 4f, box.Y, out a)
                                == plain.TryAbove(box, width, height, 4f, box.Y, out b) && Same(a, b), "TryAbove");
                            break;
                    }
                }
            }
        }
        if (_near < 1000 || _taken < 1000) throw new Exception("Too few boxes near the column: " + _near + ", " + _taken);
        Console.WriteLine("PASS: " + _checks + " column checks, " + _taken + " boxes taken");
        return 0;
    }
}
