using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

// Standalone with Utilities/MonsterOrder.cs, Utilities/MonsterOrderLook.cs, Utilities/OrderSpot.cs and the shapes that are drawn with.
internal static class MonsterOrderTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Orders();
        Places();
        Turns();
        Groups();
        Windows();
        Lines();
        Queues();
        Told();
        Spots();
        Console.WriteLine("PASS: " + _checks + " monster order checks");
    }

    private static List<OrderedMonster> Sorted(params (long Id, int Weight)[] all)
    {
        List<OrderedMonster> list = all.Select(one => new OrderedMonster { Id = one.Id, Weight = one.Weight }).ToList();
        list.Sort(MonsterOrder.Compare);
        return list;
    }

    private static string Ids(IEnumerable<OrderedMonster> list) => string.Join(" ", list.Select(one => one.Id));

    private static void Orders()
    {
        Check(Ids(Sorted((7, 60), (9, 20), (3, 60), (8, 30))) == "9 8 3 7", "the smaller weight first, then the smaller id");
        Check(Ids(Sorted((long.MaxValue, 1), (1, 1), (5, -1))) == "5 1 " + long.MaxValue, "large ids do not overflow");
        Check(MonsterOrder.PeacefulKind(1014) && MonsterOrder.PeacefulKind(1017) && MonsterOrder.PeacefulKind(1058) && !MonsterOrder.PeacefulKind(1050), "three kinds are never fought in passing");
        // Blocking (20001) only keeps a monster from fighting those it passes itself.
        Check(MonsterOrder.PeacefulBuff(20000) && MonsterOrder.PeacefulBuff(20003) && !MonsterOrder.PeacefulBuff(20001), "two states keep everybody from a fight");
        foreach (int buff in new[] { 1030101, 1030201, 1270202, 10331101 }) Check(MonsterOrder.PeacefulBuff(buff), buff + ": it cannot be challenged");
    }

    // The numbers of BattleLogic.DeployPlayers.
    private static void Places()
    {
        for (int all = 1; all <= 12; all++)
        for (int i = 1; i <= all; i++)
        foreach (float middle in new[] { 0f, 37.25f, -412.5f })
        {
            float by = (i - (all + 1) * .5f) * 7f, x = middle + by, z = middle + by + i * .2f;
            Check(MonsterOrder.Place(x - middle, z - middle, out int place, out int of) && place == i && of == all, i + " of " + all + " at " + middle + " is " + place + " of " + of);
            MonsterOrder.Stand(i, all, out float dx, out float dz);
            Check(Math.Abs(dx - by) < .0001f && Math.Abs(dz - by - i * .2f) < .0001f, "and stands there again");
        }
        Check(!MonsterOrder.Place(0f, 0f, out _, out _), "somebody in the middle of the tile has come alone");
        Check(!MonsterOrder.Place(3f, 3.3f, out _, out _) && !MonsterOrder.Place(1.2f, 1.6f, out _, out _) && !MonsterOrder.Place(-20f, 4f, out _, out _), "somebody on the way has no place");
        var places = new List<int> { 4, 1, 3 };
        Check(MonsterOrder.Sort(places) && places.SequenceEqual(new[] { 1, 3, 4 }), "the same places from left to right, and the one of a player is left out");
        Check(!MonsterOrder.Sort(places), "nothing to do afterwards");
    }

    private static void Turns()
    {
        var turns = new MonsterTurns();
        List<OrderedMonster> all = Sorted((1, 60), (2, 20), (3, 30));
        turns.Update(all, 0);
        Check(Ids(turns.Line) == "2 3 1" && turns.Done == 0 && turns.Now == -1, "all of them are still to come while the players act");
        turns.Update(all, 2);
        Check(turns.Now == 0 && turns.Done == 0, "the first one acts");
        turns.Update(all, 3);
        Check(turns.Now == 1 && turns.Done == 1, "then the second one");
        // One with the smallest weight comes while they act.
        all = Sorted((1, 60), (2, 20), (3, 30), (4, 5));
        turns.Update(all, 3);
        Check(Ids(turns.Line) == "2 3 1 4", "whoever comes now is the last of this round: " + Ids(turns.Line));
        turns.Update(Sorted((1, 60), (3, 30), (4, 5)), 1);
        Check(Ids(turns.Line) == "3 1 4" && turns.Done == 1 && turns.Now == 1, "one that is gone is not counted");
        turns.Update(Sorted((3, 30), (4, 5)), 1);
        Check(Ids(turns.Line) == "3 4" && turns.Done == 1 && turns.Now == -1, "beaten in its own turn: the next one still waits");
        turns.Update(Sorted((3, 30), (4, 5)), 4);
        Check(turns.Done == 1 && turns.Now == 1, "and acts");
        turns.Update(Sorted((3, 30), (4, 5)), 0);
        Check(Ids(turns.Line) == "4 3" && turns.Done == 0, "in the next round it has its usual place");
        // No turn of a player has been seen between two rounds.
        turns.Update(all, 1);
        turns.Update(all, 4);
        Check(turns.Now == 0 && turns.Done == 0, "the one that acts again begins a new round");
        turns.Update(new List<OrderedMonster>(), 9);
        Check(turns.Line.Count == 0 && turns.Now == -1 && turns.Done == 0, "nobody there");
        // We come in while the third one acts.
        turns.Forget();
        turns.Update(Sorted((1, 60), (2, 20), (3, 30)), 1);
        Check(turns.Done == 2 && turns.Now == 2, "those before it have acted");
    }

    private static List<OrderGroup> GroupsOf(MonsterTurns turns)
    {
        var groups = new List<OrderGroup>();
        turns.Groups(groups);
        return groups;
    }

    private static void Groups()
    {
        var turns = new MonsterTurns();
        List<OrderedMonster> all = Sorted((1, 60), (2, 20), (3, 20), (4, 20), (5, 30), (6, 60)).Select(one => { one.Hero = 1000 + one.Weight; return one; }).ToList();
        turns.Update(all, 0);
        List<OrderGroup> groups = GroupsOf(turns);
        Check(string.Join(" ", groups.Select(one => one.Label)) == "1-3 4 5-6", "one for each kind: " + string.Join(" ", groups.Select(one => one.Label)));
        Check(groups.All(one => one.Step == OrderStep.Waiting), "nobody acts yet");
        turns.Update(all, 3);
        Check(string.Join(" ", GroupsOf(turns).Select(one => one.Step)) == "Now Waiting Waiting" && turns.StepOf(0) == OrderStep.Done && turns.StepOf(1) == OrderStep.Now && turns.StepOf(2) == OrderStep.Waiting, "a kind acts from its first one to its last one");
        turns.Update(all, 5);
        Check(string.Join(" ", GroupsOf(turns).Select(one => one.Step)) == "Done Now Waiting", "then it is the turn of the next kind");
        turns.Update(all, 0);
        groups = GroupsOf(turns);
        Check(turns.After(groups[0], 0) == 0 && turns.After(groups[0], 2) == 1 && turns.After(groups[0], 3) == 2 && turns.After(groups[0], 4) == 0, "all of them in turn, and then the first one again");
        Check(turns.After(groups[1], 5) == 3 && turns.After(groups[2], 3) == 4, "another kind begins with its first one");
        // Two of one kind with another one between them are two groups.
        OrderedMonster guest = all[1];
        guest.Hero = 7;
        all[1] = guest;
        turns.Forget();
        turns.Update(all, 0);
        Check(string.Join(" ", GroupsOf(turns).Select(one => one.Label)) == "1 2 3 4 5-6", "only those who act one right after another");
        turns.Forget();
        Check(GroupsOf(turns).Count == 0, "nobody there");
    }

    private static void Windows()
    {
        for (int count = 0; count < 15; count++)
        for (int done = 0; done <= count; done++)
        {
            MonsterTurns.Window(count, done, 6, out int from, out int shown);
            Check(from >= 0 && shown == Math.Min(6, count) && from + shown <= count && from <= done, "a window of " + count + " with " + done + " done");
            Check(done == count || done >= from && done < from + shown, "the next one is in it");
        }
    }

    private static bool Inside(PanelMesh mesh, PanelBox box, out string where)
    {
        foreach (PanelVertex v in mesh.Vertices)
        {
            if (v.X >= box.X && v.X <= box.Right && v.Y >= box.Y && v.Y <= box.Bottom) continue;
            where = v.X + " " + v.Y + " in " + box.X + " " + box.Y + " " + box.Right + " " + box.Bottom;
            return false;
        }
        where = "";
        return mesh.Vertices.Count > 0;
    }

    private static bool Within(PanelBox inner, PanelBox outer) => inner.X >= outer.X && inner.Y >= outer.Y && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;

    // What lies in front of a tile.
    private static void Lines()
    {
        var mesh = new PanelMesh();
        foreach (float scale in new[] { .735f, 1.05f, 1.4f, 2.24f })
        foreach (float pixel in new[] { .5f, 1f, 1.5f })
        for (int count = 2; count <= 9; count++)
        {
            var line = new OrderLine();
            line.Place(60f * scale, Enumerable.Range(0, count).Select(i => (i % 3 == 2 ? 28f : 14f) * scale).ToList(), scale);
            mesh.Clear(pixel);
            line.Draw(mesh);
            string name = count + " at " + scale + ": ";
            Check(Inside(mesh, line.Bounds, out string where), name + "drawn within its bounds, not at " + where);
            for (int i = 0; i < count; i++)
            {
                Check(Within(line.Tag(i), line.Bounds) && line.Tag(i).X > line.WordX + 60f * scale, name + "each number is behind the flag");
                // With an arrow between them.
                Check(i == 0 || line.Tag(i).X - line.Tag(i - 1).Right > 12f * scale, name + "side by side");
            }
        }
    }

    // What is beside the button.
    private static void Queues()
    {
        var mesh = new PanelMesh();
        foreach (float scale in new[] { .665f, .95f, 1.18f, 1.9f })
        foreach (float pixel in new[] { .5f, 1f, 1.5f })
        foreach (bool down in new[] { false, true })
        foreach (bool more in new[] { false, true })
        foreach (float label in new[] { 12f, 40f, 64f })
        for (int count = 1; count <= 8; count++)
        {
            var queue = new OrderQueue();
            queue.Place(Enumerable.Range(0, count).Select(i => (i % 2 == 0 ? label : 12f) * scale).ToList(), more, down, scale);
            mesh.Clear(pixel);
            queue.Draw(mesh, i => i == 0 ? OrderStep.Done : i == 1 ? OrderStep.Now : OrderStep.Waiting, count - 1);
            queue.DrawTags(mesh, i => OrderStep.Waiting);
            string name = count + (down ? " below each other at " : " beside each other at ") + scale + " with " + label + ": ";
            Check(Inside(mesh, queue.Bounds, out string where), name + "drawn within its bounds, not at " + where);
            for (int i = 0; i < count; i++)
            {
                Check(Within(queue.Cell(i), queue.Bounds) && Within(queue.Tag(i), queue.Bounds), name + "each has its own part");
                Check(i == 0 || !queue.Tag(i).Grow(4f * scale).Meets(queue.Tag(i - 1).Grow(4f * scale)), name + "the numbers do not touch");
                Check(i == 0 || (down ? queue.Cell(i).Y >= queue.Cell(i - 1).Bottom : queue.Cell(i).X >= queue.Cell(i - 1).Right), name + "one after another");
                Check(queue.FootY(i) - 48f * scale >= queue.Bounds.Y, name + "the head is within it");
                // The one above must not be under the head of the next one.
                Check(!down || i == 0 || queue.FootY(i) - 48f * scale >= queue.Tag(i - 1).Bottom + 3f * scale, name + "nor is a number under a head");
            }
            Check(!more || (down ? queue.MoreBaseline > queue.Tag(count - 1).Bottom + 12f * scale && queue.MoreBaseline < queue.Bounds.Bottom : queue.MoreX > queue.Cell(count - 1).Right && queue.MoreX < queue.Bounds.Right), name + "what is left over comes last");
            if (!down) continue;
            // It is asked whether there is room before it is drawn.
            var button = new PanelBox(1840f, 400f, 72f, 72f);
            PanelBox asked = OrderQueue.Below(button, count, more, scale, 1920f), there = OrderQueue.Below(button, queue.Bounds.W, queue.Bounds.H, 1920f);
            Check(there.Bottom <= asked.Bottom + .01f && there.Right <= 1920.01f && there.Y > button.Bottom, name + "it is no taller than expected: " + there.Bottom + " and " + asked.Bottom);
        }
    }

    // With what each of them can do below it.
    private static void Told()
    {
        var mesh = new PanelMesh();
        var at = new float[3];
        foreach (float scale in new[] { 1f, 1.5f, 1.85f })
        foreach (float digit in new[] { 11f, 22f, 33f })
        for (int count = 1; count <= 6; count++)
        for (int more = 0; more < 2; more++)
        {
            float wide = digit * scale, told = OrderTrack.Told(wide, wide, wide, scale);
            var track = new OrderTrack();
            track.Place(80f * scale, count, more, scale, told);
            mesh.Clear(1f);
            track.Draw(mesh);
            string name = count + " at " + scale + " with numbers of " + digit + ": ";
            float end = 0f;
            for (int i = 0; i < count; i++)
            {
                track.Tell(mesh, i, wide, wide, wide, at);
                Check(at[0] > end && at[0] + wide < at[1] && at[2] > end, name + "each number has its own place");
                end = Math.Max(at[1], at[2]) + wide;
                Check(track.FootY - 48f * scale >= track.Flag.Bottom, name + "the heads are below the flag");
            }
            Check(more == 0 || track.MoreX > track.Cell(count - 1).Right, name + "what is left over comes last");
            Check(track.StatBaseline(0) > track.FootY && track.StatBaseline(1) > track.StatBaseline(0), name + "one line below the other");
            Check(Inside(mesh, track.Bounds, out string where), name + "drawn within its bounds, not at " + where);
        }
        for (int room = 150; room < 1200; room += 7)
        foreach (float told in new[] { 86f, 120f })
        foreach (bool more in new[] { false, true })
        {
            int count = OrderTrack.Fitting(room, told, more);
            if (count == 1) continue;
            var track = new OrderTrack();
            track.Place(80f, count, more ? 2 : 0, 1f, told);
            Check(track.Bounds.Right <= room + 1f, count + " do not fit into " + room + ": " + track.Bounds.Right);
        }
    }

    private static bool Meets(PanelBox a, PanelBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    private static void Spots()
    {
        var none = new List<PanelBox>();
        var screen = new PanelBox(8f, 8f, 1904f, 1064f);
        var tile = new PanelBox(900f, 500f, 90f, 40f);
        var spot = new OrderSpot();
        var free = new List<OrderTie>();
        spot.Choose(tile, 300f, 70f, none, none, screen, none, free);
        PanelBox at = spot.Follow(tile, 300f, 70f, screen, .02f);
        Check(at.Y > tile.Bottom && Math.Abs(at.MiddleX - tile.MiddleX) < .01f, "right below the tile");
        // The board is moved: it goes along at once and does not wander about.
        for (int i = 0; i < 40; i++)
        {
            tile = new PanelBox(900f - 12f * i, 500f - 6f * i, 90f, 40f);
            PanelBox now = spot.Follow(tile, 300f, 70f, screen, .02f);
            Check(Math.Abs(now.MiddleX - tile.MiddleX) < .01f && Math.Abs(now.Y - tile.Bottom - 12f) < .01f, "stays where it is, seen from the tile");
        }
        // Whatever is there, it stays on the screen, and what is firm is left free if there is room at all.
        var random = new Random(4);
        int kept = 0;
        for (int run = 0; run < 400; run++)
        {
            tile = new PanelBox(random.Next(0, 1830), random.Next(0, 1040), 90f, 40f);
            var hand = new PanelBox(random.Next(100, 900), 850f, 900f, 230f);
            spot = new OrderSpot();
            spot.Choose(tile, 300f, 70f, new[] { hand }, new[] { new PanelBox(tile.X - 60f, tile.Y - 200f, 200f, 190f) }, screen, none, free);
            for (int i = 0; i < 60; i++) at = spot.Follow(tile, 300f, 70f, screen, .02f);
            Check(at.X >= 8f && at.Y >= 8f && at.Right <= 1912.1f && at.Bottom <= 1072.1f, "on the screen");
            if (tile.Bottom < 780f) Check(!Meets(at, hand), "not over the hand: " + at.X + " " + at.Y + " from " + tile.X + " " + tile.Y);
            if (tile.Y > 300f && tile.Bottom < 780f) Check(!Meets(at, tile), "nor over its tile");
            // Nothing has changed, so it stays.
            PanelBox before = at;
            spot.Choose(tile, 300f, 70f, new[] { hand }, new[] { new PanelBox(tile.X - 60f, tile.Y - 200f, 200f, 190f) }, screen, none, free);
            at = spot.Follow(tile, 300f, 70f, screen, .5f);
            if (Math.Abs(at.X - before.X) < 1f && Math.Abs(at.Y - before.Y) < 1f) kept++;
        }
        Check(kept == 400, "it does not jump about: " + kept);
        // Two tiles close to each other: neither covers the other one, and the lines do not cross.
        for (int run = 0; run < 400; run++)
        {
            var low = new PanelBox(random.Next(500, 1300), random.Next(400, 700), 90f, 40f);
            var high = new PanelBox(low.X + random.Next(-260, 260), low.Y - random.Next(0, 160), 90f, 40f);
            if (Meets(low, high)) continue;
            OrderSpot first = new OrderSpot(), second = new OrderSpot();
            first.Choose(low, 300f, 70f, none, none, screen, new[] { high }, free);
            PanelBox a = first.Goal(low, 300f, 70f, screen);
            OrderTie tie = OrderTie.Of(low, a);
            second.Choose(high, 300f, 70f, none, none, screen, new[] { a, low }, new[] { tie });
            PanelBox b = second.Goal(high, 300f, 70f, screen);
            string where = low.X + " " + low.Y + ", " + high.X + " " + high.Y;
            Check(!Meets(a, b) && !Meets(a, high) && !Meets(b, low), "one covers what belongs to the other: " + where);
            Check(!tie.Crosses(OrderTie.Of(high, b)) && !OrderTie.Of(high, b).Crosses(low) && !tie.Crosses(b), "the lines cross: " + where);
        }
    }
}
