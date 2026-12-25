using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

class HandPanelMeshTests
{
    static int _passed;

    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        _passed++;
        Console.WriteLine("PASS " + name);
    }

    struct Vertex
    {
        public float X, Y, Alpha;
        public int Color;
    }

    static List<Vertex> Vertices(HandPanelMesh mesh)
    {
        var all = new List<Vertex>();
        foreach (HandPanelMesh.Run run in mesh.Runs)
        {
            while (all.Count < run.End) all.Add(new Vertex { X = mesh.X[all.Count], Y = mesh.Y[all.Count], Alpha = run.Alpha, Color = run.Color });
        }
        if (all.Count != mesh.Count) throw new Exception("FAIL: points without a colour");
        return all;
    }

    // What is painted, counting a fading edge for as much as it covers.
    static double Area(HandPanelMesh mesh, out bool turned)
    {
        List<Vertex> all = Vertices(mesh);
        double sum = 0;
        turned = false;
        for (int i = 0; i < mesh.Triangles.Count; i += 3)
        {
            Vertex a = all[mesh.Triangles[i]], b = all[mesh.Triangles[i + 1]], c = all[mesh.Triangles[i + 2]];
            double size = ((b.X - a.X) * (double)(c.Y - a.Y) - (b.Y - a.Y) * (double)(c.X - a.X)) / 2;
            turned |= size < -0.01; // A corner without any roundness has all of its inner points in one place.
            sum += size * (a.Alpha + b.Alpha + c.Alpha) / 3;
        }
        return sum;
    }

    static bool Close(double a, double b, double by) => Math.Abs(a - b) <= by;

    static void Main()
    {
        var mesh = new HandPanelMesh();

        mesh.Begin(0f, 1f);
        mesh.Plate(-50f, 50f, 0f, 40f, 12f, 0x332E46);
        mesh.End();
        Check(Close(Area(mesh, out bool turned), 100 * 40 - (4 - Math.PI) * 144, 6) && !turned, "A straight plate covers what it should");
        float top = 0f, side = 0f;
        foreach (Vertex v in Vertices(mesh))
        {
            top = Math.Min(top, v.Y);
            side = Math.Max(side, v.X);
        }
        Check(Close(top, -40.5, 0.01) && Close(side, 50.5, 0.01), "Its edge lies in the middle of the soft pixel, upwards is up on the screen");

        int solid = 0, clear = 0;
        mesh.Begin(0f, 1.5f);
        mesh.Plate(-50f, 50f, 0f, 40f, 12f, 0x332E46, 0.4f);
        mesh.End();
        float inner = 0f, outer = 0f;
        bool plain = true;
        foreach (Vertex v in Vertices(mesh))
        {
            plain &= v.Color == 0x332E46;
            if (v.Alpha == 0.4f) { solid++; inner = Math.Max(inner, v.X); }
            if (v.Alpha == 0f) { clear++; outer = Math.Max(outer, v.X); }
        }
        Check(plain && solid + clear == mesh.Count && solid == clear + 1, "Every point has the colour asked for, and fades from the strength asked for to nothing");
        Check(Close(inner, 49.25, 0.01) && Close(outer, 50.75, 0.01), "The soft edge is one pixel wide, however large a pixel is");

        const float bend = 1085f;
        foreach (float width in new[] { 60f, 400f })
        {
            mesh.Begin(bend, 1f);
            mesh.Plate(-width / 2, width / 2, -53f, 18f, 0f, 0x332E46);
            mesh.End();
            double expected = width / bend * ((bend + 18.0) * (bend + 18.0) - (bend - 53.0) * (bend - 53.0)) / 2;
            double painted = Area(mesh, out turned);
            Check(Close(painted, expected, expected * 0.004) && !turned, "A bent plate " + width + " wide follows the fan: " + painted.ToString("0.0") + " of " + expected.ToString("0.0") + (turned ? ", folded" : ""));
        }

        mesh.Begin(0f, 1f);
        mesh.Plate(-5f, 5f, 0f, 60f, 30f, 0xFFFFFF);
        mesh.End();
        Check(Close(Area(mesh, out turned), 10 * 60 - (4 - Math.PI) * 25, 6) && !turned, "A corner is never rounder than the plate is wide");
        int before = mesh.Count;
        mesh.Plate(5f, -5f, 0f, 60f, 3f, 0xFFFFFF);
        mesh.Plate(-5f, 5f, 0f, 0f, 3f, 0xFFFFFF);
        mesh.Plate(-5f, 5f, 0f, 60f, 3f, 0xFFFFFF, 0f);
        mesh.Line(0f, 0f, 5f, 5f, 0f, 0xFFFFFF);
        mesh.Badge(0f, 17f, 60f, 14f, 13f, 0f, 0xFFFFFF, 0f);
        mesh.End();
        Check(mesh.Count == before, "Nothing is made for what cannot be seen");

        mesh.Begin(0f, 1f);
        mesh.Line(-10f, 0f, 10f, 20f, 3f, 0xFFFFFF);
        mesh.End();
        Check(Close(Area(mesh, out turned), Math.Sqrt(800) * 6 + Math.PI * 9, 2) && !turned, "A slanted line has its length, its width and round ends");
        mesh.Begin(0f, 1f);
        mesh.Disc(0f, 0f, 10f, 0xFFFFFF);
        mesh.End();
        Check(Close(Area(mesh, out turned), Math.PI * 100, 5) && !turned, "A disc is round");
        mesh.Begin(0f, 1.5f);
        mesh.Line(-10f, 0f, 10f, 0f, 0.5f, 0xFFFFFF);
        mesh.End();
        Check(!double.IsNaN(Area(mesh, out turned)) && !turned, "A line thinner than a pixel does not fold over");

        // An area with its borders is one piece. Every colour covers as much as if they were painted one over another.
        double Of(int color) => Vertices(mesh).Count(v => v.Color == color);
        double Covered(int color)
        {
            List<Vertex> all = Vertices(mesh);
            double sum = 0;
            for (int i = 0; i < mesh.Triangles.Count; i += 3)
            {
                Vertex a = all[mesh.Triangles[i]], b = all[mesh.Triangles[i + 1]], c = all[mesh.Triangles[i + 2]];
                double size = ((b.X - a.X) * (double)(c.Y - a.Y) - (b.Y - a.Y) * (double)(c.X - a.X)) / 2;
                sum += size * ((a.Color == color ? a.Alpha : 0) + (b.Color == color ? b.Alpha : 0) + (c.Color == color ? c.Alpha : 0)) / 3;
            }
            return sum;
        }
        double Round(double w, double h, double r) => w * h - (4 - Math.PI) * r * r;
        var both = new HandPanelBorder(2f, 0xFFFFFF, 5f, 0x0E0B15);
        foreach (float b in new[] { 0f, bend })
        {
            mesh.Begin(b, 1f);
            mesh.Plate(-50f, 50f, 0f, 40f, 12f, 0x332E46, 1f, both);
            mesh.End();
            double all = Area(mesh, out turned), stretch = b > 0f ? 1 + 20 / b : 1;
            Check(Close(all, Round(110, 50, 17) * stretch, 9) && !turned
                && Close(Covered(0x332E46), Round(100, 40, 12) * stretch, 9)
                && Close(Covered(0xFFFFFF), (Round(104, 44, 14) - Round(100, 40, 12)) * stretch, 5)
                && Close(Covered(0x0E0B15), (Round(110, 50, 17) - Round(104, 44, 14)) * stretch, 7), "A plate with a bright and a dark border, bend " + b);
        }
        mesh.Begin(0f, 1f);
        mesh.Plate(-50f, 50f, 0f, 40f, 12f, 0x332E46, 1f, new HandPanelBorder(0f, 0, 3f, 0x0E0B15));
        mesh.End();
        Check(Close(Covered(0x0E0B15), Round(106, 46, 15) - Round(100, 40, 12), 6) && Of(0) == 0, "A dark border alone");
        mesh.Begin(0f, 1f);
        mesh.Plate(-50f, 50f, 0f, 40f, 12f, 0x332E46, 1f, new HandPanelBorder(2f, 0xFFFFFF, 0f, 0));
        mesh.End();
        Check(Close(Covered(0xFFFFFF), Round(104, 44, 14) - Round(100, 40, 12), 5) && Of(0) == 0, "A bright border alone");
        mesh.Begin(0f, 1f);
        mesh.Plate(-50f, 50f, 0f, 40f, 12f, 0x332E46, 1f, new HandPanelBorder(2f, 0xFFFFFF, 5f, 0x0E0B15, 0f));
        mesh.End();
        Check(Close(Area(mesh, out turned), Round(100, 40, 12), 6) && Of(0xFFFFFF) == 0, "A border that cannot be seen is left out");
        mesh.Begin(0f, 2.4f);
        mesh.Plate(-50f, 50f, 0f, 40f, 12f, 0x332E46, 1f, new HandPanelBorder(1.6f, 0xFFFFFF, 4.6f, 0x0E0B15));
        mesh.End();
        Area(mesh, out turned);
        Check(!turned, "A border thinner than a pixel does not fold over");

        // A disc with a plate out of it to the right: the part of the plate that lies within the disc counts once.
        double Badge(double grow)
        {
            double r = 17 + grow, h = 14 + grow, corner = 13 + grow, meet = Math.Sqrt(r * r - h * h), turn = Math.Atan2(meet, h);
            return r * r * (Math.PI / 2 + turn) + meet * h + (60 + grow - meet) * 2 * h - (4 - Math.PI) / 2 * corner * corner;
        }
        foreach (float b in new[] { 0f, bend })
        {
            mesh.Begin(b, 1f);
            mesh.Badge(0f, 17f, 60f, 14f, 13f, 0f, 0x332E46, 1f, both);
            mesh.End();
            Check(Close(Area(mesh, out turned), Badge(5), 12) && !turned && Close(Covered(0x332E46), Badge(0), 8) && Close(Covered(0xFFFFFF), Badge(2) - Badge(0), 6),
                "A badge follows the round icon and goes on to the right of it, bend " + b + ": " + Area(mesh, out _).ToString("0.0") + " of " + Badge(5).ToString("0.0"));
        }

        // What goes on to the right from something round: hollow on its left side, where the round thing is, and round on its right.
        foreach (float end in new[] { 52f, 72f })
        {
            const double hollow = -27.55, radius = 32, half = 28.5;
            mesh.Begin(0f, 1f);
            mesh.Tail((float)hollow, (float)radius, end, (float)half, 50.5f, 0x0E0B15);
            mesh.End();
            double lean = Math.Asin(half / radius), tip = hollow + radius * Math.Cos(lean);
            double expected = 2 * half * (end - tip) + Math.PI * half * half / 2 - radius * radius * (lean - Math.Sin(lean) * Math.Cos(lean));
            double Away(Vertex v) => Math.Sqrt((v.X - hollow) * (v.X - hollow) + (v.Y + 50.5) * (v.Y + 50.5));
            Check(Close(Area(mesh, out turned), expected, 4) && !turned, "A tail to " + end + " covers what it should: " + Area(mesh, out _).ToString("0.0") + " of " + expected.ToString("0.0"));
            List<Vertex> hollowSide = Vertices(mesh).Where(v => v.X < tip + 20 && Math.Abs(v.Y + 50.5) < half - 1).ToList(); // Without its two tips.
            Check(hollowSide.Count > 8 && hollowSide.All(v => Close(Away(v), radius + (v.Alpha > 0f ? 0.5 : -0.5), 0.01)), "Its left side follows the edge of the round thing");
        }
        before = mesh.Count;
        mesh.Tail(-27.55f, 32f, 52f, 28.5f, 50.5f, 0x0E0B15, 0f);
        mesh.End();
        Check(mesh.Count == before, "A tail that cannot be seen is left out");

        // The triangles are kept from one time to the next, and are the same as if they were made anew.
        void Paint(HandPanelMesh to, int what, float grow)
        {
            to.Begin(bend, 1f);
            to.Plate(-50f - grow, 50f, 0f, 40f, 12f, 0x332E46, 1f, both);
            if (what > 0) to.Disc(0f, 20f, what * 4f, 0xFFFFFF);
            to.Plate(-20f, 20f, 5f, 15f, 4f, 0xFFFFFF);
            to.End();
        }
        bool same = true, kept = true;
        foreach (int what in new[] { 0, 1, 1, 0, 3, 2, 2, 0 })
        {
            int version = mesh.Version;
            Paint(mesh, what, what);
            var fresh = new HandPanelMesh();
            Paint(fresh, what, what);
            same &= mesh.Triangles.SequenceEqual(fresh.Triangles) && mesh.Count == fresh.Count && mesh.Triangles.Max() == mesh.Count - 1;
            kept &= mesh.Version == version + 1;
        }
        Check(same, "Kept triangles are the same as new ones");
        Check(kept, "It says that it has been painted anew");
        mesh.Begin(0f, 1f);
        mesh.End();
        Check(mesh.Count == 0 && mesh.Triangles.Count == 0 && mesh.Runs.Count == 0, "Nothing painted, nothing left over");

        foreach (float b in new[] { 0f, bend })
        {
            HandPanelMesh.Place(b, 130f, 22f, out float x, out float y, out float turn);
            HandPanelMesh.Find(b, x, y, out float along, out float up);
            Check(Close(along, 130, 0.01) && Close(up, 22, 0.01) && Close(turn, b > 0f ? 130 / b * 180 / Math.PI : 0, 0.001), "What is drawn somewhere is found there, bend " + b);
        }
        HandPanelMesh.Place(bend, 0f, 0f, out float zeroX, out float zeroY, out _);
        Check(Close(zeroX, 0, 1e-6) && Close(zeroY, 0, 1e-3), "The middle of the line is the origin");

        Check(HandPanelMesh.Mix(0x102030, 0xF0E0D0, 0f) == 0x102030 && HandPanelMesh.Mix(0x102030, 0xF0E0D0, 1f) == 0xF0E0D0 && HandPanelMesh.Mix(0x000000, 0xFFFFFF, 0.5f) == 0x808080, "Colours mix");

        Console.WriteLine($"ALL {_passed} HAND PANEL MESH TESTS PASSED.");
    }
}
