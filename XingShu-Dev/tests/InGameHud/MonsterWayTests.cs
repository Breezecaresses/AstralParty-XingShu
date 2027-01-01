using System;
using System.Collections.Generic;
using XingShuRuntime.Targeting;

// Standalone with Targeting/MonsterWay.cs.
internal static class MonsterWayTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Pointer();
        Finger();
        Groups();
        Marks();
        Shapes();
        Console.WriteLine("PASS: " + _checks + " monster way checks");
    }

    private static void Pointer()
    {
        var focus = new WayFocus();
        focus.Point(7, 0f);
        focus.Point(7, .1f);
        Check(focus.Shown == 0, "nothing flashes while the pointer passes by");
        focus.Point(0, .15f);
        focus.Point(7, .19f);
        focus.Point(7, .25f);
        Check(focus.Shown == 0, "it has to rest there without a break");
        focus.Point(7, .4f);
        Check(focus.Shown == 7, "then it is shown");
        focus.Point(0, .5f);
        focus.Point(0, .6f);
        focus.Point(7, .62f);
        focus.Point(0, .7f);
        focus.Point(0, .8f);
        Check(focus.Shown == 7, "a gap between two figures does not end it");
        focus.Point(9, .9f);
        Check(focus.Shown == 7, "nor does one that is only passed");
        focus.Point(9, 1.01f);
        Check(focus.Shown == 9, "from one to the next it is quicker");
        focus.Point(0, 1.1f);
        focus.Point(0, 1.26f);
        Check(focus.Shown == 0, "and away");
        focus.Point(9, 1.3f);
        focus.Point(9, 1.6f);
        focus.Clear();
        focus.Point(9, 1.7f);
        Check(focus.Shown == 0, "afterwards it starts again");
    }

    private static void Finger()
    {
        var taps = new WayTaps();
        Check(taps.Tile == -1, "nothing at first");
        for (int i = 0; i < 3; i++)
        {
            taps.Tap(5, 3, i);
            Check(taps.Tile == 5 && taps.Group == i, "three taps for three ways");
        }
        taps.Tap(5, 3, 3f);
        Check(taps.Tile == -1, "the fourth one puts them away");
        taps.Tap(5, 3, 4f);
        taps.Tap(5, 3, 5f);
        taps.Tap(8, 2, 6f);
        Check(taps.Tile == 8 && taps.Group == 0, "another tile starts with its first way");
        taps.Tap(-1, 0, 7f);
        Check(taps.Tile == -1, "a tap beside them puts them away");
        taps.Tap(5, 1, 8f);
        Check(taps.Tile == 5, "all of them go the same way");
        taps.Tap(5, 1, 9f);
        Check(taps.Tile == -1, "then the second one puts it away");
        taps.Tap(5, 2, 10f);
        taps.Keep(2, 10f + WayTaps.Stay - .1f);
        Check(taps.Tile == 5, "it stays for a while");
        taps.Keep(2, 10f + WayTaps.Stay);
        Check(taps.Tile == -1, "but not for ever");
        taps.Tap(5, 2, 20f);
        taps.Tap(5, 2, 21f);
        taps.Keep(1, 21.1f);
        Check(taps.Tile == -1, "the monsters of this way have gone");
        taps.Tap(5, 0, 22f);
        Check(taps.Tile == -1, "nothing to see there");
    }

    private static void Groups()
    {
        var groups = new List<int>();
        // Everybody at a fork, where each can have come from one of the three sides.
        int count = WayGroups.Sort(new[] { new List<int> { 1, 2 }, new List<int> { 2, 3 }, new List<int> { 2, 1 }, new List<int> { 1, 3 }, new List<int> { 3, 2 } }, groups);
        Check(count == 3 && string.Join(",", groups) == "0,1,0,2,1", "whoever has come from the same side goes together");
        Check(WayGroups.Sort(new[] { new List<int> { 1 }, new List<int> { 1, 2 } }, groups) == 2, "one way less is another way");
        Check(WayGroups.Sort(new List<List<int>>(), groups) == 0 && groups.Count == 0, "nobody");
    }

    private static void Marks()
    {
        float[] at = new float[WayShape.MostMarks], solid = new float[WayShape.MostMarks];
        foreach (float length in new[] { 20f, 27f, 40f, 90f })
            for (float phase = 0f; phase < 1f; phase += .1f)
            {
                int count = WayShape.Marks(length, phase, at, solid);
                Check(count > 0 && count <= at.Length, "there is always one");
                for (int i = 0; i < count; i++)
                {
                    Check(solid[i] >= 0f && solid[i] <= 1f, "how solid");
                    Check(length < 21f || at[i] >= WayShape.TileRadius && at[i] <= length - WayShape.TileRadius, "between the two tiles");
                    Check(i == 0 || Math.Abs(at[i] - at[i - 1] - WayShape.Gap) < .001f, "evenly");
                }
            }
        // No jump from the end of one round to the beginning of the next.
        WayShape.Marks(27f, 0f, at, solid);
        float second = at[1];
        WayShape.Marks(27f, .999f, at, solid);
        Check(Math.Abs(at[0] - second) < .01f, "it goes on without a jump");
    }

    private static void Shapes()
    {
        foreach (WayMesh mesh in new[] { WayShape.Chevron(), WayShape.Ring() })
        {
            Check(mesh.Triangles.Count % 3 == 0 && mesh.Count < 65000 && mesh.Dark.Count == mesh.Count && mesh.Solid.Count == mesh.Count, "a mesh");
            foreach (int corner in mesh.Triangles) Check(corner >= 0 && corner < mesh.Count, "corners");
            bool dark = false;
            foreach (int corner in mesh.Triangles)
            {
                Check(mesh.Dark[corner] || !dark, "the light edge is below");
                dark |= mesh.Dark[corner];
            }
            Check(dark, "and there is something on it");
        }
        WayMesh head = WayShape.Chevron();
        // Every dark corner lies within the light ones, and both halves are alike.
        for (int i = 0; i < head.Count; i++)
        {
            bool twin = false;
            for (int j = 0; j < head.Count; j++)
                twin |= Math.Abs(head.X[i] - head.X[j]) < .001f && Math.Abs(head.Y[i] + head.Y[j]) < .001f && head.Dark[i] == head.Dark[j];
            Check(twin, "both arms are alike");
        }
        WayMesh ring = WayShape.Ring();
        for (int i = 0; i < ring.Count; i++)
            Check(Math.Sqrt(ring.X[i] * ring.X[i] + ring.Y[i] * ring.Y[i]) >= WayShape.TileRadius - .1f, "the picture on the tile stays free");
    }
}
