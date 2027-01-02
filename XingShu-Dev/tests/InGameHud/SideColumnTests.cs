using System;
using XingShuRuntime.Utilities;

internal static class SideColumnTests
{
    private static readonly float[] Pixels = { .5f, .75f, 1f, 1.40625f, 1.5f };
    private static int _done;

    private static int Main()
    {
        try
        {
            Places();
            Frames();
            Eyes();
            Moves();
            Waits();
            Console.WriteLine("Side column: " + _done + " checks passed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAILED: " + error.Message);
            return 1;
        }
    }

    private static void Check(bool good, string what)
    {
        if (!good) throw new InvalidOperationException(what);
        _done++;
    }

    private static bool Near(float a, float b, float by = .01f) => Math.Abs(a - b) <= by;

    private static void Places()
    {
        foreach (bool phone in new[] { false, true })
        foreach (bool versus in new[] { false, true })
        foreach (float right in new[] { 1440f, 1920f, 2288f, 2560f })
        {
            SideColumnPlace last = SideColumnPlace.Usual(right, phone, versus);
            Check(last.Valid && Near(last.Size, phone ? 124f : 80.6f), "as large as a button of the game");
            var before = new PanelBox(last.X - last.Size * .5f, last.Y - last.Size * .5f, last.Size, last.Size);
            for (int order = 0; order < 4; order++)
            {
                PanelBox box = last.Below(order);
                Check(Near(box.MiddleX, last.X) && Near(box.W, last.Size) && Near(box.H, last.Size), "in the same column");
                Check(Near(box.Y, before.Bottom) && !box.Meets(before.Grow(-.01f)), "right below the one before");
                Check(box.Bottom < 1080f, "on the screen");
                before = box;
            }
            // The frame is where the game has those of its own buttons.
            Check(Near(SideColumnDraw.AsideX, -.6f) && Near(SideColumnDraw.AsideY, 0f), "in line with the buttons above");
            float scale = last.Size / SideColumnPlace.Cell;
            Check(last.X + (SideColumnDraw.AsideX + SideColumnDraw.Wide * .5f) * scale <= right + 6f, "inside the edge");
        }
        // As seen in matches with others: where the fifth button goes.
        Check(Near(SideColumnPlace.Usual(1920f, false, false).Below(0).MiddleY, 403.6f, .1f), "with a mouse");
        Check(Near(SideColumnPlace.Usual(2288f, true, false).Below(0).MiddleY, 589f, .1f), "on a phone");
        // The key for moving begins at 845 on a phone.
        Check(SideColumnPlace.Usual(2288f, true, false).Below(1).Bottom < 845f, "two of ours fit on a phone");
        foreach (float bad in new[] { float.NaN, 0f, -5f, float.PositiveInfinity })
            Check(!new SideColumnPlace(bad, 300f, 80f).Valid && !new SideColumnPlace(1800f, bad, 80f).Valid &&
                !new SideColumnPlace(1800f, 300f, bad).Valid, "nothing is drawn at a broken place");
    }

    private static void Inside(PanelMesh mesh, PanelBox box, string what)
    {
        Check(mesh.Vertices.Count > 0 && mesh.Triangles.Count % 3 == 0, what + ": something to see");
        PanelBox room = box.Grow(mesh.Pixel * .5f + .01f);
        foreach (PanelVertex v in mesh.Vertices)
            Check(v.X >= room.X && v.X <= room.Right && v.Y >= room.Y && v.Y <= room.Bottom, what + ": nothing sticks out");
        foreach (int i in mesh.Triangles) Check(i >= 0 && i < mesh.Vertices.Count, what + ": whole triangles");
    }

    private static void Frames()
    {
        var mesh = new PanelMesh();
        foreach (float pixel in Pixels)
        foreach (float scale in new[] { SideColumnPlace.Desktop, 1f })
        foreach (bool lit in new[] { false, true })
        {
            mesh.Clear(pixel);
            PanelBox box = SideColumnDraw.Frame(mesh, scale, lit);
            Inside(mesh, box, "frame");
            Check(Near(box.X, PanelGrid.Snap(box.X, pixel)) && Near(box.Bottom, PanelGrid.Snap(box.Bottom, pixel)), "sharp edges");
            Check(box.H <= SideColumnPlace.Cell * scale - 2f, "a gap to the next one");
        }
    }

    private static void Eyes()
    {
        var mesh = new PanelMesh();
        foreach (float pixel in Pixels)
        foreach (float wide in new[] { 24f, 40f, 62f })
        foreach (bool shut in new[] { false, true })
        foreach (float open in new[] { 0f, .1f, .5f, 1f, 1.08f })
        {
            mesh.Clear(pixel);
            SideColumnDraw.Eye(mesh, 5f, -7f, wide, 1, 2, shut, open);
            // The stroke goes a little beyond the lids.
            float half = wide * .55f;
            Inside(mesh, new PanelBox(5f - half, -7f - half, 2f * half, 2f * half), "eye");
            Check(mesh.Vertices.Count < 700, "eye: " + mesh.Vertices.Count + " corners");
        }
    }

    private static void Waits()
    {
        foreach (int first in new[] { 1, 500, 90000 })
        {
            var wait = new SideColumnWait();
            int frame = first;
            float now = first / 60f;
            // It comes after ten frames.
            for (int i = 0; i < 10; i++, frame++, now += 1f / 60f)
                Check(wait.Goes(true, false, frame, now), "waits from the first frame on");
            for (int i = 0; i < 300; i++, frame++, now += 1f / 60f)
                Check(!wait.Goes(true, true, frame, now), "goes as soon as it is there");
            // The next match, after a long time in which nobody has asked.
            frame += 5000;
            now += 90f;
            float start = now;
            for (int i = 0; i < 400; i++, frame++, now += 1f / 60f)
                Check(wait.Goes(true, false, frame, now) == now - start < SideColumnWait.Longest, "but not for ever");
            // One against bots.
            for (int i = 0; i < 10; i++, frame++, now += 1f / 60f)
                Check(!wait.Goes(false, false, frame, now), "nothing to wait for");
        }
    }

    private static void Moves()
    {
        const float End = SideColumnMove.Slide + 3f * SideColumnMove.Between + SideColumnMove.Rise + .2f;
        foreach (float start in new[] { 0f, 12.5f, 7200f })
        foreach (int order in new[] { 0, 1, 2 })
        {
            var move = new SideColumnMove();
            Check(move.Out(start) == 0f && move.Grown(0, start) == 0f && !move.Growing(4, start) && !move.Started, "nothing yet");
            Check(move.At(order, start) == order && move.Out(start) == 0f && move.Started, "starts behind the game");
            float most = 0f, grown = 0f;
            for (float t = 0f; t < End; t += 1f / 60f)
            {
                float now = start + t, way = move.Out(now);
                Check(move.At(order, now) == order, "stays at its place");
                Check(way >= 0f && way <= 1.1f, "goes out, and only a little too far");
                // Two next to each other never touch on the way.
                if (way < 1f) Check(way >= most - .001f, "never goes back before it is there");
                most = Math.Max(most, way);
                Check(move.Grown(0, now) + .11f >= move.Grown(1, now), "one after another");
                grown = Math.Max(grown, move.Grown(3, now));
                if (move.Grown(3, now) != 1f) Check(move.Growing(4, now), "drawn anew as long as it grows");
            }
            Check(most > 1.02f && grown > 1.02f, "a little too far");
            Check(move.Out(start + End) == 1f && move.Grown(3, start + End) == 1f && !move.Growing(4, start + End), "comes to rest");

            // The one above goes, and comes back half way.
            float later = start + 60f, half = later + SideColumnMove.Slide * .3f;
            Check(Near(move.At(order + 1, later), order), "no jump");
            float at = move.At(order + 1, half);
            Check(at > order + .2f && at < order + 1f && move.Out(half) == 1f, "on its way");
            Check(Near(move.At(order, half), at), "turns around without a jump");
            Check(move.At(order, half + SideColumnMove.Slide + .01f) == order, "back again");

            // Covered for a while: nobody asks, and it is simply there afterwards.
            Check(move.At(order, later + 900f) == order && move.Out(later + 900f) == 1f && !move.Growing(4, later + 900f), "no second time");
            move.Leave();
            Check(move.At(order, later + 1000f) == order && move.Out(later + 1000f) == 0f, "the next match has it again");
        }

        // Both come at once: the lower one is always further down, and does not touch the other.
        var upper = new SideColumnMove();
        var lower = new SideColumnMove();
        for (float t = 0f; t < End; t += 1f / 60f)
        {
            float a = (upper.At(0, t) + 1f) * upper.Out(t), b = (lower.At(1, t) + 1f) * lower.Out(t);
            Check(t < SideColumnMove.Between * 3f || b > a, "the lower one is ahead");
            if (t > SideColumnMove.Slide + SideColumnMove.Between) Check(b - a > .93f, "side by side");
        }
    }
}
