using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PlayerHeadPlacement.cs and Engine/MonsterBadgeModel.cs.
internal static class PlayerHeadPlacementTests
{
    private const float Rise = 9f, Gap = 5f, Tip = 12.5f, Frame = 1f / 60f;
    private static readonly PlateBox Screen = new PlateBox(5, 5, 1910, 1070);
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static bool Near(float a, float b, float slack = .05f) => Math.Abs(a - b) <= slack;

    public static void Main()
    {
        Alone();
        SideBySide();
        Faces();
        EdgesOfTheScreen();
        AroundTheDisplayOfTheGame();
        SomebodyOnTop();
        MarksOfTheGame();
        SignsInTheScene();
        SignsOfOthers();
        Thoughts();
        StaysWithItsOwner();
        BesideTheList();
        InANarrowPlace();
        OnTheWay();
        LittleRoom();
        ChangesSidesRarely();
        MovesOnSmoothly();
        SeenOrNot();
        WalkingPast();
        KeepsItsSide();
        Glides();
        Pointer();
        FoldAndExpand();
        NothingNew();
        AnythingNew();
        AnyScene();
        MadeSmaller();
        Console.WriteLine("PASS: " + _checks + " player head placement checks");
    }

    private static HeadSpot Person(float x, float head, float width = 150f, float body = 200f, float crest = 0f) =>
        new HeadSpot { X = x, Head = head, Body = body, Width = width, Height = 64f + crest, Crest = crest };

    private static PlayerHeadPlacement Arrange(HeadSpot[] people, MonsterBadgePlacement board = null,
        List<PlateBox> covers = null, float rise = Rise, PlayerHeadPlacement placement = null)
    {
        placement ??= new PlayerHeadPlacement();
        // The caller's list is sorted on the way.
        placement.Arrange(people.ToList(), Screen, Gap, rise, Tip, board, covers);
        return placement;
    }

    // The camera is far away: the plate is small, the names of the monsters are not. It still goes
    // around them as far as a large one, and no further than it has to.
    private static void MadeSmaller()
    {
        foreach (float zoom in new[] { .35f, .5f, .6f, .8f })
        foreach (float aside in new[] { -30f, 0f, 45f })
        {
            var board = new MonsterBadgePlacement();
            board.Begin(Screen);
            var name = new PlateBox(860f + aside, 440f, 200f, 70f);
            board.Reserve(name);
            HeadSpot small = Person(960f, 500f, 150f * zoom, 60f);
            small.Height = 64f * zoom;
            float near = small.Width + small.Height;
            small.Reach = (small.Width + small.Height) / zoom;
            Arrange(new[] { small }, board, rise: Rise * zoom);
            Check(!small.Box.Intersects(name), "a small plate keeps off the name of a monster at " + zoom);
            Check(Math.Abs(Middle(small) - small.X) + Math.Abs(small.Box.Bottom - small.Head) < 150f + 64f, "not far away at " + zoom);
            Check(near < small.Reach, "further than its own size at " + zoom);

            HeadSpot free = Person(400f, 800f, 150f * zoom, 60f);
            free.Height = 64f * zoom;
            free.Reach = 150f + 64f;
            Arrange(new[] { free }, board, rise: Rise * zoom);
            Check(Near(Middle(free), 400f) && Near(free.Box.Bottom, 800f - Rise * zoom), "it stays where nothing is in the way");
        }
        HeadSpot plain = Person(960f, 500f), same = Person(960f, 500f);
        same.Reach = same.Width + same.Height;
        foreach (HeadSpot one in new[] { plain, same })
        {
            var signs = new MonsterBadgePlacement();
            signs.Begin(Screen);
            signs.Reserve(new PlateBox(860f, 440f, 200f, 70f));
            Arrange(new[] { one }, signs);
        }
        Check(plain.Box.X == same.Box.X && plain.Box.Y == same.Box.Y, "nothing changes at the usual size");
    }

    private static float Middle(HeadSpot spot) => spot.Box.X + spot.Box.W * .5f;

    private static void OnScreenAndApart(HeadSpot[] people, string where)
    {
        for (int i = 0; i < people.Length; i++)
        {
            PlateBox box = people[i].Box;
            Check(Near(box.W, people[i].Width) && Near(box.H, people[i].Height), "size kept " + where);
            Check(box.X >= Screen.X - .01f && box.Y >= Screen.Y - people[i].Crest - .01f && box.Right <= Screen.Right + .01f &&
                box.Bottom <= Screen.Bottom + .01f, "on the screen " + where);
            for (int k = 0; k < i; k++) Check(!box.Intersects(people[k].Box), "apart " + where);
        }
    }

    private static void Alone()
    {
        foreach (float rise in new[] { Rise, 60f, -51f })
        {
            var one = Person(960, 500);
            var placement = Arrange(new[] { one }, rise: rise);
            Check(Near(Middle(one), 960) && Near(one.Box.Bottom, 500 - rise), "right over the head at " + rise);
            var drawn = placement.Settle(one, Frame);
            Check(Near(drawn.X, one.Box.X) && Near(drawn.Y, one.Box.Y) && PlayerHeadPlacement.Pushed(one) == 0f,
                "at once, and nothing to point at");
        }
    }

    private static void SideBySide()
    {
        // The game puts characters on one tile about half a plate apart.
        var two = new[] { Person(916, 500), Person(1004, 500) };
        Arrange(two);
        Check(Near(Middle(two[0]), 916 - 33.5f) && Near(Middle(two[1]), 1004 + 33.5f), "both give way by the same distance");
        Check(Near(two[1].Box.X - two[0].Box.Right, Gap) && Near(two[0].Box.Y, two[1].Box.Y), "one row");
        two = new[] { Person(916, 512), Person(1004, 500) };
        Arrange(two);
        Check(Near(two[0].Box.Bottom, 491) && Near(two[1].Box.Bottom, 491), "one line, though one is a little shorter");
        var three = new[] { Person(1048, 500), Person(872, 500), Person(960, 500) };
        Arrange(three);
        Check(Near(Middle(three[2]), 960) && Near(Middle(three[1]), 805) && Near(Middle(three[0]), 1115),
            "the middle one stays, whatever the order of the players");
        // Tall enough that no face is in danger: how much is still levelled out.
        foreach (float crest in new[] { 0f, 28f })
        {
            foreach (var (lower, level) in new[] { (35f, true), (42f, false) })
            {
                two = new[] { Person(916, 500 + lower, body: 400f, crest: crest), Person(1004, 500, body: 400f, crest: crest) };
                Arrange(two);
                Check(Near(two[1].Box.Bottom, 491) && Near(two[0].Box.Bottom, level ? 491 : 491 + lower), "a step of " + lower);
            }
        }
        var apart = new[] { Person(700, 500), Person(860, 500) };
        Arrange(apart);
        Check(Near(Middle(apart[0]), 700) && Near(Middle(apart[1]), 860), "nobody moves without need");

        var random = new Random(5);
        for (int round = 0; round < 300; round++)
        {
            var group = Enumerable.Range(0, 2 + round % 3).Select(i => Person(800 + 88 * i + random.Next(-15, 16),
                480 + random.Next(-20, 21), 100 + random.Next(170))).ToArray();
            Arrange(group);
            OnScreenAndApart(group, "on one tile");
            for (int i = 1; i < group.Length; i++)
                Check(Middle(group[i - 1]) < Middle(group[i]), "plates in the order of the heads");
        }
    }

    private static bool Covers(HeadSpot plate, HeadSpot person) =>
        plate.Box.X < person.X + .14f * person.Body && plate.Box.Right > person.X - .14f * person.Body &&
        plate.Box.Y < person.Head + .4f * person.Body && plate.Box.Bottom > person.Head + .12f * person.Body;

    private static void Faces()
    {
        var small = Person(916, 580, body: 140f);
        var tall = Person(1004, 500, body: 220f);
        Arrange(new[] { small, tall });
        Check(!Covers(small, tall) && !Covers(tall, small), "no plate over the face of somebody else");
        Check(Near(small.Box.Bottom, tall.Box.Bottom), "one line for almost the same height");
        Check(small.Box.Right <= tall.Box.X, "and still side by side");
        // A user may want the plates lower than that. Nothing may climb because of it.
        foreach (float rise in new[] { -40f, -80f, -120f })
        {
            foreach (var pair in new[] { new[] { small, tall }, new[] { Person(916, 500), Person(1004, 500) },
                new[] { Person(916, 540, body: 170f), Person(1004, 500, body: 210f) } })
            {
                Arrange(pair, rise: rise);
                Check(pair[1].Box.Bottom > 499f - rise && pair[0].Box.Bottom > 499f - rise, "lowered plates stay low at " + rise);
            }
        }
        // Two tiles, one behind the other: too far up, so it stays with its owner.
        foreach (float crest in new[] { 0f, 28f })
        {
            var front = Person(960, 700, crest: crest);
            var back = Person(990, 560, crest: crest);
            Arrange(new[] { front, back });
            Check(Near(front.Box.Bottom, 700 - Rise) && Near(back.Box.Bottom, 560 - Rise), "no climbing over a whole character");
        }
    }

    private static void EdgesOfTheScreen()
    {
        // Everybody moves in, and it stays a row.
        foreach (float x in new[] { 30f, 1890f })
        {
            var row = Enumerable.Range(0, 3).Select(i => Person(x + Math.Sign(960 - x) * 88 * i, 500)).OrderBy(p => p.X).ToArray();
            Arrange(row);
            Check(x < 960 ? Near(row[0].Box.X, Screen.X) : Near(row[2].Box.Right, Screen.Right), "as far as the edge");
            for (int i = 1; i < 3; i++)
                Check(Near(row[i].Box.X, row[i - 1].Box.Right + Gap) && Near(row[i].Box.Y, 427), "side by side at the edge");
        }
        // Who has enough room there stays, instead of moving in with the others.
        foreach (float width in new[] { 150f, 215f })
        {
            foreach (bool right in new[] { false, true })
            {
                float last = float.NaN;
                for (float x = 1.2f * width; x < 2f * width; x += 1f)
                {
                    var row = new[] { Person(right ? 1890 : 30, 500, width), Person(right ? 1920 - x : x, 500, width) };
                    Arrange(row);
                    float aside = Math.Abs(Middle(row[1]) - row[1].X), least = Math.Max(0f, 5f + 1.5f * width + Gap - x);
                    Check(Near(aside, least, .1f), $"moved in as far as necessary at {x}");
                    Check(float.IsNaN(last) || Math.Abs(aside - last) < 1.1f, "and never all of a sudden");
                    last = aside;
                }
            }
        }
        foreach (float x in new[] { 0f, 30f, 960f, 1890f, 1920f })
        {
            foreach (float y in new[] { -40f, 10f, 80f, 540f, 1070f, 1100f })
            {
                var group = Enumerable.Range(0, 4).Select(i =>
                    Person(Math.Max(0, Math.Min(1920, x + (i - 1.5f) * 88)), y + i, 120 + 25 * i)).ToArray();
                var placement = Arrange(group);
                OnScreenAndApart(group, $"near {x},{y}");
                foreach (var spot in group)
                {
                    var drawn = placement.Settle(spot, Frame);
                    Check(Near(drawn.X, spot.Box.X) && Near(drawn.Y, spot.Box.Y), "drawn there");
                }
            }
        }
    }

    private static void AroundTheDisplayOfTheGame()
    {
        // The name of a monster, right where the plate belongs.
        var board = new MonsterBadgePlacement();
        board.Begin(Screen);
        var monster = new PlateBox(900, 430, 130, 40);
        board.Reserve(monster);
        var one = Person(960, 500);
        Arrange(new[] { one }, board);
        Check(!one.Box.Intersects(monster), "beside the plate of a monster");
        Check(Math.Abs(Middle(one) - 960) < 200 && Math.Abs(one.Box.Bottom - 491) < 120, "but not far away");
        Check(board.IntersectsHud(one.Box) && board.IntersectsHud(monster), "forecasts keep clear of both");
        board.Begin(Screen);
        Arrange(new[] { one }, board);
        Check(Near(Middle(one), 960) && Near(one.Box.Bottom, 491), "back as soon as the monster is gone");

        // The progress of a campaign lies over the plates.
        var covers = new List<PlateBox> { new PlateBox(548, -5, 824, 53) };
        var below = Person(960, 60);
        Arrange(new[] { below }, covers: covers);
        Check(Near(below.Box.Y, 48) && Near(Middle(below), 960), "right below the progress bar");
        var beside = Person(300, 60);
        Arrange(new[] { beside }, covers: covers);
        Check(Near(beside.Box.Y, Screen.Y), "the rest of the upper edge stays free");
        var crowd = Enumerable.Range(0, 4).Select(i => Person(900 + 60 * i, 55 + 3 * i)).ToArray();
        Arrange(crowd, covers: covers);
        OnScreenAndApart(crowd, "below the progress bar");
        Check(crowd.All(s => !s.Box.Intersects(covers[0])), "all of them readable");

        // Nowhere to go at all: readable plates matter more than what is behind them.
        covers.Add(new PlateBox(0, 0, 1920, 1080));
        Arrange(crowd, covers: covers);
        OnScreenAndApart(crowd, "with everything taken");
        // Some parts lie one below the other: a plate goes below all of them, in any order.
        var task = new[] { new PlateBox(1510, 12, 384, 85), new PlateBox(1571, 82, 310, 70) };
        foreach (var parts in new[] { task, task.Reverse().ToArray() })
        {
            var under = Person(1720, 70);
            Arrange(new[] { under }, covers: parts.ToList());
            Check(Near(under.Box.Y, 152) && Near(Middle(under), 1720), "below both parts of a task");
        }
        // Right below means touching it. Rounding must not count as an overlap.
        var random = new Random(3);
        for (int round = 0; round < 3000; round++)
        {
            float edge = 40f + 100f * (float)random.NextDouble(), crest = 60f * (float)random.NextDouble();
            var close = Person(960, 30, crest: crest);
            Arrange(new[] { close }, covers: new List<PlateBox> { new PlateBox(400, -5, 1100, edge + 5) });
            Check(Near(close.Box.Y + crest, edge) && Near(Middle(close), 960), $"touches the edge at {edge}, {crest}");
        }
        // Nothing may be left over from the frame before.
        Arrange(new[] { below });
        Check(Near(below.Box.Y, Screen.Y), "no cover, no detour");
    }

    // The character on the plate may leave the screen and pass behind the game.
    private static void SomebodyOnTop()
    {
        const float crest = 28f;
        foreach (float head in new[] { 500f, 110f, 90f, 60f, 20f, -30f })
        {
            HeadSpot with = Person(960, head, crest: crest), without = Person(960, head);
            var placement = Arrange(new[] { with });
            Arrange(new[] { without });
            var drawn = placement.Settle(with, Frame);
            Check(Near(with.Box.Bottom, without.Box.Bottom) && Near(drawn.Bottom, without.Box.Bottom),
                "the plate is not pressed down for it at " + head);
            Check(Near(with.Box.H, 92) && Near(PlayerHeadPlacement.Pushed(with), 0f), "nor is there anything to point at");
        }
        var covers = new List<PlateBox> { new PlateBox(548, -5, 824, 53) };
        foreach (float head in new[] { 60f, 125f })
        {
            var one = Person(960, head, crest: crest);
            Arrange(new[] { one }, covers: covers);
            Check(Near(one.Box.Bottom, Math.Max(48 + 64, head - Rise)) && Near(Middle(one), 960), "only the plate has to be free at " + head);
        }
        var beside = Person(485, 30, crest: crest);
        Arrange(new[] { beside }, covers: covers);
        Check(Near(beside.Box.Y, Screen.Y - crest) && beside.Box.Right < 548 && beside.Box.Right > 500, "a step aside is not a step down");
        var board = new MonsterBadgePlacement();
        board.Begin(Screen);
        board.Reserve(new PlateBox(900, 380, 130, 40));
        var below = Person(960, 500, crest: crest);
        Arrange(new[] { below }, board);
        Check(Near(below.Box.Bottom, 491), "the name of a monster may touch it");
        Check(board.IntersectsHud(new PlateBox(890, 400, 5, 5)), "forecasts keep clear of it");
        board.Begin(Screen);
        board.Reserve(new PlateBox(0, 75, 1920, 30));
        var above = Person(960, 133, crest: crest);
        Arrange(new[] { above }, board);
        Check(above.Box.Bottom <= 75 && above.Box.Y >= Screen.Y - crest - .01f && Near(Middle(above), 960),
            "up to where only the figure leaves the screen");
        // Plates of other players do not.
        var front = Person(960, 600, body: 90f, crest: crest);
        var back = Person(970, 505, body: 90f, crest: crest);
        Arrange(new[] { front, back });
        OnScreenAndApart(new[] { front, back }, "one behind the other");
        var random = new Random(9);
        for (int round = 0; round < 300; round++)
        {
            var group = Enumerable.Range(0, 2 + round % 3).Select(i => Person(800 + 88 * i + random.Next(-15, 16),
                random.Next(-20, 1100), 100 + random.Next(170), crest: random.Next(2) * crest)).ToArray();
            Arrange(group);
            OnScreenAndApart(group, "with somebody on top");
        }
    }

    // The sign of a hospital: 60 units wide and high, with some space around it.
    private static HeadSpot Marked(HeadSpot spot, float up = 101f, float height = 70f, float aside = 0f, float slack = 7.5f)
    {
        spot.Carry(ref spot.Mark, new PlateBox(spot.X - 35f + aside, spot.Head - up, 70f, height), slack);
        return spot;
    }

    private static PlateBox MarkOf(HeadSpot spot) => new PlateBox(spot.X + spot.Mark.X, spot.Head + spot.Mark.Y, spot.Mark.W, spot.Mark.H);

    private static void MarksOfTheGame()
    {
        foreach (float crest in new[] { 0f, 28f })
        {
            var one = Marked(Person(960, 500, crest: crest));
            var placement = Arrange(new[] { one });
            var drawn = placement.Settle(one, Frame);
            Check(Near(one.Box.Bottom, 399) && Near(Middle(one), 960) && Near(drawn.Bottom, 399), "on top of the mark");
            Check(PlayerHeadPlacement.Pushed(one) == 0f, "which needs no pointer");
            // The user may have moved all plates up or down.
            Check(Near(Placed(Marked(Person(960, 500, crest: crest)), -30f), 399), "also when plates are lowered");
            Check(Near(Placed(Marked(Person(960, 500, crest: crest)), 110f), 390), "high enough anyway");
            // There is room between the two, for all of the plate.
            Check(Near(Placed(Marked(Person(960, 500, crest: crest), 73f + crest + 70f)), 491), "between the hair and the mark");
            Check(Near(Placed(Marked(Person(960, 500, crest: crest), 72f + crest + 70f)), 500 - 142 - crest), "almost is not enough");
            // Beside the hair or lower than that.
            Check(Near(Placed(Marked(Person(960, 500, crest: crest), 5f)), 491), "nothing in the way");
        }
        // Up there it stays until there is clearly room again, and then slides back.
        var spot = Marked(Person(960, 500), slack: 0f);
        var kept = Arrange(new[] { spot });
        kept.Settle(spot, Frame);
        foreach (float up in new[] { 141f, 144f, 147f })
        {
            Arrange(new[] { Marked(spot, up, slack: 0f) }, placement: kept);
            kept.Settle(spot, 1f);
            Check(Near(spot.Box.Bottom, 500 - up), "still up at " + up);
        }
        float before = spot.Head - 9f - 64f + spot.ShiftY;
        Arrange(new[] { Marked(spot, 149f, slack: 0f) }, placement: kept);
        Check(Near(spot.Box.Bottom, 491), "back between the two");
        for (int i = 0; i < 40; i++)
        {
            float y = kept.Settle(spot, Frame).Y;
            Check(y >= before && (y > before || Near(y, 427)), "sliding down");
            Check(PlayerHeadPlacement.Pushed(spot) < 1f, "without a pointer on the way");
            before = y;
        }
        Check(Near(before, 427), "all the way");
        // The same when the mark goes, and when another one comes.
        spot.Carry(ref spot.Mark, default, 7.5f);
        Check(spot.Mark.W == 0f, "no mark any more");
        Arrange(new[] { Marked(spot) }, placement: kept);
        for (int i = 0; i < 40; i++)
        {
            float y = kept.Settle(spot, Frame).Y;
            Check(y <= before && PlayerHeadPlacement.Pushed(spot) < 1f, "sliding up");
            Check(i > 0 || before - y > 3f && before - y < 40f, "not in one jump");
            before = y;
        }
        Check(Near(before + 64f, 399), "on top of the new one");
        // Some marks shake.
        var shaken = Marked(Person(960, 500));
        kept = Arrange(new[] { shaken });
        kept.Settle(shaken, Frame);
        for (int i = 0; i < 20; i++)
        {
            shaken.X += 11f;
            shaken.Head -= 7f;
            shaken.Carry(ref shaken.Mark, new PlateBox(shaken.X - 35f + (i % 3 - 1) * 6f, shaken.Head - 101f + (i % 2 * 2 - 1) * 6f, 70f, 70f), 7.5f);
            Arrange(new[] { shaken }, placement: kept);
            var steady = kept.Settle(shaken, Frame);
            Check(Near(steady.Bottom, shaken.Head - 101f) && Near(steady.X, shaken.X - 75f), "steady over a mark that shakes");
        }
        shaken.Carry(ref shaken.Mark, new PlateBox(shaken.X - 35f, shaken.Head - 121f, 70f, 70f), 7.5f);
        Arrange(new[] { shaken }, placement: kept);
        Check(Near(shaken.Box.Bottom, shaken.Head - 121f), "but not when it has really moved");

        // Side by side, all of them in hospital, or only one.
        var row = Enumerable.Range(0, 4).Select(i => Marked(Person(828 + 88 * i, 500 + i))).ToArray();
        Arrange(row);
        OnScreenAndApart(row, "a row in hospital");
        Check(row.All(s => row.All(o => !s.Box.Intersects(MarkOf(o)))), "no plate behind a mark");
        Check(row.All(s => Near(s.Box.Bottom, row[0].Box.Bottom)) && Near(row[0].Box.Bottom, 399), "in one line");
        var pair = new[] { Marked(Person(916, 500)), Person(1004, 500) };
        Arrange(pair);
        OnScreenAndApart(pair, "one in hospital");
        Check(Near(pair[0].Box.Bottom, 399) && Near(pair[1].Box.Bottom, 491), "only one goes up");
        // Far enough apart that the plates do not touch, but one would hide behind the mark.
        var wide = new[] { Marked(Person(860, 500)), Person(960, 500, 170f) };
        wide[0].Width = 20f;
        Arrange(wide);
        Check(!wide[1].Box.Intersects(MarkOf(wide[0])), "keeps clear of the mark of a neighbour");
        Check(Math.Abs(Middle(wide[1]) - 960) < 60f && Near(wide[1].Box.Bottom, 491), "with a small step");
        // Who walks past does not care, and nobody else does.
        wide[0].Walking = true;
        Arrange(wide);
        Check(Near(Middle(wide[1]), 960) && Near(wide[1].Box.Bottom, 491), "the mark of somebody who walks past");
        wide[0].Walking = false;
        wide[1].Walking = true;
        Arrange(wide);
        Check(Near(Middle(wide[1]), 960) && Near(wide[0].Box.Bottom, 399), "or walking past a mark");
        // No room above the mark: beside it, not behind it.
        var high = Marked(Person(960, 130));
        Arrange(new[] { high });
        Check(!high.Box.Intersects(MarkOf(high)) && high.Box.Y >= Screen.Y - .01f, "at the upper edge of the screen");
        // The pointer comes back when more than the mark keeps the plate away.
        var pushed = new[] { Marked(Person(916, 500)), Marked(Person(1004, 500)) };
        var both = Arrange(pushed);
        both.Settle(pushed[0], Frame);
        Check(Near(PlayerHeadPlacement.Pushed(pushed[0]), 33.5f), "pushed aside over the mark");
        var raised = new[] { Marked(Person(916, 560, body: 140f)), Person(1004, 440, body: 220f) };
        both = Arrange(raised);
        both.Settle(raised[0], Frame);
        Check(raised[0].Box.Bottom < 459f && PlayerHeadPlacement.Pushed(raised[0]) > 20f, "raised further than the mark");
    }

    // A bomb: 30 units wide, 38 high. The plate hides whatever it does not make room for.
    private static HeadSpot Signed(HeadSpot spot, float up = 90f, float height = 60f, float slack = 7.5f)
    {
        spot.Carry(ref spot.Sign, new PlateBox(spot.X - 26f, spot.Head - up, 52f, height), slack);
        return spot;
    }

    private static HeadSpot Thinks(HeadSpot spot, float up = 50f, float height = 40f)
    {
        spot.Carry(ref spot.Thought, new PlateBox(spot.X - 65f, spot.Head - up, 130f, height), 7.5f);
        return spot;
    }

    private static void SignsInTheScene()
    {
        foreach (float crest in new[] { 0f, 28f })
        {
            var one = Signed(Person(960, 500, crest: crest));
            var placement = Arrange(new[] { one });
            placement.Settle(one, Frame);
            Check(Near(one.Box.Bottom, 410) && Near(Middle(one), 960), "the plate stands on the bomb");
            Check(PlayerHeadPlacement.Pushed(one) == 0f, "which needs no pointer");
            // The bomb is behind the plates, so the figure may stand in front of it.
            Check(Near(Placed(Signed(Person(960, 500, crest: crest), 73f + 60f)), 491), "between the hair and the bomb");
            Check(Near(Placed(Signed(Person(960, 500, crest: crest), 72f + 60f)), 500 - 132), "almost is not enough");
            Check(Near(Placed(Signed(Person(960, 500, crest: crest), 5f)), 491), "nothing in the way");
            // Something of both kinds, one above the other or side by side.
            foreach (var (mark, sign, bottom) in new[] { (170f, 90f, 330f), (101f, 160f, 340f), (101f, 90f, 399f) })
                Check(Near(Placed(Signed(Marked(Person(960, 500, crest: crest), mark), sign)), bottom), $"on top of {mark} and {sign}");
        }
        var pair = new[] { Signed(Person(916, 500)), Signed(Person(1004, 500), 95f) };
        Arrange(pair);
        OnScreenAndApart(pair, "two bombs");
        Check(Near(pair[0].Box.Bottom, pair[1].Box.Bottom), "still one row");
        // Once up there it takes a little more room to come back down.
        var spot = Signed(Person(960, 500), slack: 0f);
        var kept = Arrange(new[] { spot });
        kept.Settle(spot, Frame);
        foreach (var (up, bottom) in new[] { (132f, 368f), (135f, 365f), (139f, 491f) })
        {
            Arrange(new[] { Signed(spot, up, slack: 0f) }, placement: kept);
            kept.Settle(spot, 1f);
            Check(Near(spot.Box.Bottom, bottom), "a bomb that rises to " + up);
        }
        spot.Carry(ref spot.Sign, default, 7.5f);
        Arrange(new[] { spot }, placement: kept);
        Check(Near(spot.Box.Bottom, 491), "and back when it is gone");
        // No room above it, so the plate goes to its side. Others stay in front of the bomb then.
        foreach (float crest in new[] { 0f, 28f })
        {
            foreach (float head in new[] { 60f, 85f, 110f })
            {
                foreach (float x in new[] { 960f, 60f, 1860f })
                {
                    var one = Signed(Person(x, head, crest: crest));
                    Arrange(new[] { one });
                    OnScreenAndApart(new[] { one }, "beside the bomb");
                    Check(Math.Abs(Middle(one) - x) >= 95.9f && Math.Abs(Middle(one) - x) < 107f && Near(one.Box.Y + crest, 5),
                        $"right beside the bomb at {x}, {head}: {Middle(one)}, {one.Box.Bottom}");
                    var other = Person(x, head, crest: crest);
                    Arrange(new[] { other });
                    Check(Math.Abs(Middle(other) - x) < 21f, "in its place without one");
                }
            }
            // Less than a quarter of the bomb is hidden: not worth leaving the head for.
            foreach (var (head, stays) in new[] { (155f, true), (146f, true), (142f, false), (133f, false) })
            {
                var one = Signed(Person(960, head, crest: crest));
                Arrange(new[] { one });
                Check(Near(one.Box.Bottom, 69) && Math.Abs(Middle(one) - 960) < 1f == stays, $"the bomb of {head} below the edge: {Middle(one)}, {one.Box.Bottom}");
            }
            pair = new[] { Signed(Person(860, 60, 20f, crest: crest)), Person(960, 60, 170f, crest: crest) };
            Arrange(pair);
            OnScreenAndApart(pair, "one bomb");
            Check(Near(Middle(pair[1]), 960), "and the other one stays");
        }
        // The lower edge of the screen: no free place down there, so it stays behind the part.
        var low = Person(960, 1060);
        Arrange(new[] { low }, covers: new List<PlateBox> { new PlateBox(-5, 850, 1930, 240) });
        OnScreenAndApart(new[] { low }, "at the lower edge");
        Check(Near(low.Box.Bottom, 1051), "behind a part that ends below the screen");
    }

    // The plates of the neighbours are in front of it as well.
    private static void SignsOfOthers()
    {
        foreach (float crest in new[] { 0f, 28f })
        {
            HeadSpot[] Row(int count, int who, float up = 100f, float head = 500f, float step = 88f)
            {
                var row = Enumerable.Range(0, count).Select(i => Person(960 + step * i, head, crest: crest)).ToArray();
                row[who].Carry(ref row[who].Sign, new PlateBox(row[who].X - 60, head - up, 120, up - 30f), 0f);
                return row;
            }
            for (int who = 0; who < 2; who++)
            {
                var pair = Row(2, who);
                var further = Person(950, 900, crest: crest);
                Arrange(new[] { pair[0], pair[1], further });
                Check(pair.All(s => Near(s.Box.Bottom, 400)), "both plates stand above the bomb");
                Check(Near(Middle(pair[0]), 960 - 33.5f) && Near(Middle(pair[1]), 1048 + 33.5f), "side by side");
                Check(Near(Middle(further), 950) && Near(further.Box.Bottom, 891), "nobody else moves");
            }
            // Those that are not in the way stay down there, right over their heads.
            var four = Row(4, 3, 100f + crest);
            var placement = Arrange(four);
            OnScreenAndApart(four, "four and a bomb");
            Check(Near(four[2].Box.Bottom, 400 - crest) && Near(four[3].Box.Bottom, 400 - crest), "two above the bomb");
            Check(Near(Middle(four[2]), 1136 - 33.5f) && Near(Middle(four[3]), 1224 + 33.5f), "one row up there");
            Check(Near(four[0].Box.Bottom, 491) && Near(four[1].Box.Bottom, 491), "two below");
            Check(Near(Middle(four[0]), 960 - 33.5f) && Near(Middle(four[1]), 1048 + 33.5f), "and one row down here");
            foreach (var spot in four) placement.Settle(spot, Frame);
            Check(PlayerHeadPlacement.Pushed(four[3]) < 34f && PlayerHeadPlacement.Pushed(four[2]) > 80f,
                "only the owner of the bomb needs no pointer to the place below it");
            // Only as they stand side by side, not where they were before that.
            var near = new[] { Signed(Person(960, 500, crest: 28f), 100f, 70f), Person(1048, 500, crest: 28f) };
            Arrange(near);
            Check(Near(near[1].Box.Bottom, 491) && Near(Middle(near[1]), 1048 + 33.5f), "side by side already");
            var pushed = new[] { Person(960, 500, crest: crest), Person(1048, 500, crest: crest), Signed(Person(1160, 500, 20f, crest: crest), 100f + crest, 70f + crest) };
            Arrange(pushed);
            Check(Near(pushed[1].Box.Bottom, 400 - crest) && Near(pushed[0].Box.Bottom, 491) && Near(Middle(pushed[0]), 960), "pushed in front of the bomb");
            // Next to it, or in front of not much more than a quarter.
            var beside = new[] { Person(960, 500, crest: crest), Signed(Person(1056, 500, crest: crest), 100f, 70f) };
            beside[1].Width = 20f;
            Arrange(beside);
            Check(Near(beside[0].Box.Bottom, 491) && Near(Middle(beside[0]), 960), "it touches only the space around the bomb");
            beside[1].X = 1054;
            Arrange(beside);
            Check(Near(beside[0].Box.Bottom, 400) && Near(Middle(beside[0]), 960), "a little further in");
            // Here the plate of the owner fits in between.
            foreach (var (head, bottom) in new[] { (325f, 316f), (328f, 300f) })
            {
                var higher = new[] { Person(960, head, body: 90f, crest: crest), Signed(Person(1020, 500, crest: crest), 200f, 70f) };
                Arrange(higher);
                Check(Near(higher[0].Box.Bottom, bottom) && Near(higher[1].Box.Bottom, 491), $"in front of the upper end: {higher[0].Box.Bottom}");
            }
            // The figure on a plate may stand in front of a bomb.
            var under = new[] { Person(960, 500, crest: crest), Signed(Person(1020, 500, crest: crest), 140f, 70f) };
            Arrange(under);
            Check(Near(under[0].Box.Bottom, 491) && Near(Middle(under[0]), 960) && Near(under[1].Box.Bottom, 360), "right below the bomb");
            // No room above the bomb: the edge of the screen, the display of the game, another mark.
            var low = Row(2, 1, head: 169.5f);
            Arrange(low);
            Check(Near(low[0].Box.Bottom, 69.5f) && Near(Middle(low[0]), 960 - 33.5f), "just enough room below the edge");
            low = Row(2, 0, head: 168.5f);
            Arrange(low);
            Check(Near(low[1].Box.Bottom, 159.5f) && Near(low[0].Box.Bottom, 69), "not enough");
            var part = new List<PlateBox> { new PlateBox(1060, 300, 200, 50) };
            low = Row(2, 0);
            Arrange(low, covers: part);
            Check(Near(low[1].Box.Bottom, 491), "a part of the game above");
            foreach (bool there in new[] { false, true })
            {
                low = Row(2, 0);
                var third = Person(1300, 500, crest: crest);
                Marked(third, 170f, 60f, there ? -170f : 0f);
                Arrange(new[] { low[0], low[1], third });
                OnScreenAndApart(new[] { low[0], low[1], third }, "a mark above");
                Check(Near(low[1].Box.Bottom, there ? 491 : 400), "somebody else has a mark there: " + there);
            }
            // Somebody far behind has it high up. The plate does not leave its own head for that.
            foreach (var (body, most) in new[] { (200f, 110f), (90f, 102.4f) })
            {
                foreach (float more in new[] { -.1f, .1f })
                {
                    HeadSpot front = Person(960, 600, crest: crest), behind = Person(1110, 600 - most - more, 20f, body, crest);
                    behind.Carry(ref behind.Sign, new PlateBox(1010, behind.Head - 10, 200, 80), 0f);
                    Arrange(new[] { front, behind });
                    Check(Near(front.Box.Bottom, more > 0f ? 591 : behind.Head - 10) && Near(Middle(front), 960), $"{most + more} behind: {front.Box.Bottom}");
                }
            }
            // Behind a part of the game the plate looks for another place, rather beside a bomb than
            // in front of it, and stops beside it on the way back to the head.
            foreach (bool walks in new[] { false, true })
            {
                HeadSpot one = Person(960, 500, crest: crest), over = Person(1110, 300, 20f, crest: crest);
                over.Carry(ref over.Sign, new PlateBox(1010, 300, 200, 100), 0f);
                over.Walking = walks;
                // The owner of the bomb has to look for one as well, and does so later.
                Arrange(new[] { one, over }, covers: new List<PlateBox> { new PlateBox(900, 400, 120, 400), new PlateBox(1060, 200, 100, 95) });
                Check(walks ? one.Box.Bottom > 392 && one.Box.Bottom <= 395.01f && Near(Middle(one), 960)
                    : one.Box.Right > 892 && one.Box.Right <= 895.01f && Near(one.Box.Bottom, 491), $"above or beside: {one.Box.Right}, {one.Box.Bottom}");
                over.X = 1300;
                over.Carry(ref over.Sign, new PlateBox(883, 400, 17, 100), 0f);
                Arrange(new[] { one, over }, covers: new List<PlateBox> { new PlateBox(900, 300, 500, 500) });
                float end = walks ? 895f : 883f;
                Check(one.Box.Right > end - 2.5f && one.Box.Right <= end + .01f && Near(one.Box.Bottom, 491), $"up to {end}: {one.Box.Right}, {one.Box.Bottom}");
                // In front of it either way, so it does not matter on the way back.
                over.Carry(ref over.Sign, new PlateBox(395, 150, 1110, 350), 0f);
                Arrange(new[] { one, over }, covers: new List<PlateBox> { new PlateBox(900, 300, 500, 500) });
                Check(one.Box.Right > 892.5f && one.Box.Right <= 895.01f && Near(one.Box.Bottom, 491), $"a very large one: {one.Box.Right}, {one.Box.Bottom}");
                // Again the figure may stand in front of it.
                over.Carry(ref over.Sign, new PlateBox(700, 340, 200, 80), 0f);
                Arrange(new[] { one, over }, covers: new List<PlateBox> { new PlateBox(900, 300, 500, 500) });
                Check(one.Box.Right > 892.5f && one.Box.Right <= 895.01f && Near(one.Box.Bottom, 491), $"right below it: {one.Box.Right}, {one.Box.Bottom}");
            }
            // Whoever walks past is not in the way for long.
            foreach (bool bomb in new[] { true, false })
            {
                var walks = Row(2, 0);
                walks[bomb ? 0 : 1].Walking = true;
                Arrange(walks);
                Check(Near(Middle(walks[1]), 1048) && Near(walks[1].Box.Bottom, 491), "not for or by somebody who walks past");
            }
        }
        // Not in front of one that lies between two of the steps back either, or behind another part.
        foreach (bool bomb in new[] { true, false })
        {
            HeadSpot moved = Person(960, 500, 120f, crest: 28f), owner = Person(1700, 200, 20f, crest: 28f);
            if (bomb) owner.Carry(ref owner.Sign, new PlateBox(890, 310, 70, 110), 0f);
            Arrange(new[] { moved, owner }, covers: new List<PlateBox> { new PlateBox(840, 480, 170, 50), new PlateBox(895, 337.5f, bomb ? 0 : 60, 77.5f) });
            Check(moved.Box.X >= 955f || moved.Box.Y + 28f >= 415f, $"still beside it: {moved.Box.X}, {moved.Box.Bottom}");
        }
        // It takes six rounds until these stand side by side, and one more to see that they do.
        var late = new[] { Person(980, 590, 90f, crest: 28f), Person(1070, 670, 90f, crest: 28f), Person(1120, 600, 110f, crest: 28f) };
        late[0].Sign = new PlateBox(-45, -160, 90, 50);
        late[2].Sign = new PlateBox(-60, -100, 120, 50);
        Arrange(late);
        OnScreenAndApart(late, "after many rounds");
        Check(Near(Middle(late[0]), 958.33f) && Near(Middle(late[1]), 1053.33f) && Near(Middle(late[2]), 1158.33f), "all of them in one row");
        // The last two are almost in one place. Once they changed sides in every frame here.
        var crowd = new[] { Person(72, 873, 125f, 207f), Person(179, 974, 106f, 251f), Person(187, 906, 130f, 299f), Person(195, 894, 140f, 286f) };
        crowd[0].Sign = new PlateBox(-158, -146, 191, 95);
        crowd[1].Mark = new PlateBox(-40, -52, 84, 90);
        crowd[3].Sign = new PlateBox(-158, -68, 191, 95);
        var kept = new PlayerHeadPlacement();
        var last = new PlateBox[4];
        for (int i = 0; i < 9; i++)
        {
            Arrange(crowd, placement: kept);
            foreach (var spot in crowd) kept.Settle(spot, Frame);
            OnScreenAndApart(crowd, "in a crowd");
            Check(i < 3 || crowd.Select(s => s.Box).SequenceEqual(last), "at rest in a crowd");
            last = crowd.Select(s => s.Box).ToArray();
        }
        // Several of them on one tile, with some of what the game keeps over their heads.
        var random = new Random(17);
        for (int round = 0; round < 1500; round++)
        {
            float x = 300 + random.Next(1400), head = 120 + random.Next(700), zoom = .7f + .1f * random.Next(8);
            var group = Enumerable.Range(0, 2 + round % 3).Select(i => Person(x + 88 * zoom * i + random.Next(-15, 16),
                head + random.Next(-20, 21), 110 + random.Next(120), 200 * zoom, 28f)).ToArray();
            foreach (var spot in group)
            {
                if (random.Next(2) == 0) Signed(spot, (60 + random.Next(80)) * zoom, 60 * zoom);
                if (random.Next(4) == 0) Marked(spot, 80 + random.Next(60));
                if (random.Next(4) == 0) Thinks(spot);
            }
            var placement = Arrange(group);
            OnScreenAndApart(group, "with bombs " + round);
            PlateBox[] before = null;
            for (int i = 0; i < 6; i++)
            {
                foreach (var spot in group) placement.Settle(spot, Frame);
                Arrange(group, placement: placement);
                var now = group.Select(s => s.Box).ToArray();
                Check(i < 2 || now.SequenceEqual(before), "at rest with bombs " + round);
                before = now;
            }
        }
    }

    private static void Thoughts()
    {
        foreach (float crest in new[] { 0f, 28f })
        {
            var one = Thinks(Person(960, 500, crest: crest));
            var placement = Arrange(new[] { one });
            placement.Settle(one, Frame);
            Check(Near(one.Box.Bottom, 450) && Near(Middle(one), 960), "the plate stands on the bubble");
            Check(PlayerHeadPlacement.Pushed(one) == 0f, "which needs no pointer");
            // High enough anyway, and a bubble that ends below the plate.
            Check(Near(Placed(Thinks(Person(960, 500, crest: crest)), 60f), 440), "nothing in the way");
            Check(Near(Placed(Thinks(Person(960, 500, crest: crest), 9f)), 491), "just below it");
            // On top of a bomb there is no bubble in the way, on top of a small one there is.
            Check(Near(Placed(Thinks(Signed(Person(960, 500, crest: crest)))), 410), "a bomb as well");
            Check(Near(Placed(Thinks(Signed(Person(960, 500, crest: crest), 30f, 20f))), 450), "a small one");
        }
        // Slides up and down again, without a pointer on the way.
        var spot = Person(960, 500);
        var kept = Arrange(new[] { spot });
        float before = kept.Settle(spot, Frame).Bottom;
        for (int i = 0; i < 80; i++)
        {
            if (i < 40) Thinks(spot);
            else spot.Carry(ref spot.Thought, default, 7.5f);
            Arrange(new[] { spot }, placement: kept);
            float bottom = kept.Settle(spot, Frame).Bottom;
            Check(i < 40 ? bottom <= before : bottom >= before, "up, then down");
            Check(Math.Abs(bottom - before) < 12f && PlayerHeadPlacement.Pushed(spot) < 1f, "not in one jump");
            before = bottom;
            if (i == 39) Check(Near(bottom, 450) && Near(spot.Hop, 41), "all the way up");
        }
        Check(Near(before, 491) && spot.Hop == 0f, "and all the way down");
        // Nobody else moves for something that is gone in a moment.
        HeadSpot[] Row() => new[] { Person(872, 500), Person(960, 500), Person(1048, 500) };
        HeadSpot[] calm = Row(), row = Row();
        Arrange(calm);
        Arrange(new[] { row[0], Thinks(row[1]), row[2] });
        OnScreenAndApart(row, "a row with a thought");
        Check(Near(row[1].Box.Bottom, 450) && Near(row[1].Box.X, calm[1].Box.X), "only the one who thinks");
        Check(Near(row[0].Box.X, calm[0].Box.X) && Near(row[2].Box.X, calm[2].Box.X) &&
            Near(row[0].Box.Bottom, 491) && Near(row[2].Box.Bottom, 491), "the others stay");
        // No room above the bubble: the edge of the screen, the display of the game, another plate.
        Check(Near(Placed(Thinks(Person(960, 100))), 91), "at the upper edge of the screen");
        // The figure may leave the screen, the plate may not.
        Check(Near(Placed(Thinks(Person(960, 130, crest: 28f))), 80) && Near(Placed(Thinks(Person(960, 115, crest: 28f))), 106), "with a figure on top");
        var covers = new List<PlateBox> { new PlateBox(548, 300, 824, 100) };
        var below = Thinks(Person(960, 500));
        Arrange(new[] { below }, covers: covers);
        Check(Near(below.Box.Bottom, 491), "below a bar");
        foreach (var (up, bottom) in new[] { (60f, 611f), (50f, 570f) })
        {
            var front = Thinks(Person(960, 620), up);
            var back = Person(970, 500);
            Arrange(new[] { front, back });
            Check(Near(front.Box.Bottom, bottom) && Near(back.Box.Bottom, 491), "below the plate of somebody else at " + up);
        }
        // Warnings of the game keep clear of where it stands in the end.
        var board = new MonsterBadgePlacement();
        board.Begin(Screen);
        Arrange(new[] { Thinks(Person(960, 500)) }, board);
        Check(board.IntersectsHud(new PlateBox(950, 388, 5, 5)) && !board.IntersectsHud(new PlateBox(950, 470, 5, 5)), "reserved up there");
    }

    // The four players at the left edge, as the game reserves them. No plate fits in between.
    private static MonsterBadgePlacement PlayerList()
    {
        var board = new MonsterBadgePlacement();
        board.Begin(Screen);
        foreach (float y in new[] { 87f, 228f, 369f, 510f }) board.Reserve(new PlateBox(60, y, 370, 118));
        return board;
    }

    private static void StaysWithItsOwner()
    {
        // Next to somebody at the other end of the screen there is always a free place.
        var random = new Random(21);
        for (int round = 0; round < 3000; round++)
        {
            float width = 101 + random.Next(115);
            var behind = Person(80 + random.Next(271), 130 + random.Next(391), width, crest: 28f);
            var other = Person(900 + random.Next(901), 130 + random.Next(801), 101 + random.Next(115), crest: 28f);
            var people = round % 2 == 0 ? new[] { behind, other } : new[] { other, behind };
            Arrange(people, PlayerList());
            OnScreenAndApart(people, "behind the list of the players");
            Check(Math.Abs(Middle(behind) - behind.X) < 2f * width && Math.Abs(behind.Box.Bottom - behind.Head) < 2f * width,
                $"the plate of {behind.X}, {behind.Head} is at {Middle(behind)}, {behind.Box.Bottom}");
            Check(Near(Middle(other), other.X), "and the other one has not moved");
        }
        // A character in the open does not hide its plate when there is a free place beside.
        var one = Person(470, 420);
        Arrange(new[] { one }, PlayerList());
        Check(one.Box.X >= 430f && one.Box.X < 440f && Near(one.Box.Bottom, 411), "right beside the list");
    }

    private static void BesideTheList()
    {
        // Several characters in a row right beside the list. The first plate gives way to the
        // others, but not to the place behind the list.
        foreach (float crest in new[] { 0f, 28f })
        {
            for (float x = 452; x <= 560; x += 4f)
            {
                foreach (float head in new[] { 300f, 420f, 480f })
                {
                    foreach (int count in new[] { 2, 3, 4 })
                    {
                        var row = Enumerable.Range(0, count).Select(i => Person(x + 85 * i, head + 12 * (i & 1), 138 + 16 * (i % 3), 190f, crest)).ToArray();
                        Arrange(row, PlayerList());
                        OnScreenAndApart(row, "beside the list");
                        PlateBox first = row[0].Box;
                        string where = $"{count} from {x}, {head}: the first plate is at {first.X}..{first.Right}, {first.Bottom}";
                        // The list ends at 430. The rest is only the space around it.
                        Check(first.X >= 383f || !PlayerList().IntersectsHud(new PlateBox(first.X, first.Y + crest, first.W, 64f)), "behind the list, " + where);
                        Check(Math.Abs(Middle(row[0]) - x) < 142f && head - first.Bottom < 260f, "far away, " + where);
                    }
                }
            }
        }
        var top = new List<PlateBox> { new PlateBox(-5, -5, 467, 110), new PlateBox(548, -5, 824, 53) };
        foreach (float head in new[] { 160f, 190f, 220f, 300f, 420f })
        {
            // Whoever stands behind the list keeps the plate there, neighbours or not.
            var behind = new[] { Person(160, head, 170, 190, 28), Person(245, head, 170, 190, 28) };
            Arrange(behind, PlayerList(), top);
            foreach (HeadSpot spot in behind)
                Check(Math.Abs(Middle(spot) - spot.X) < 50f && Near(spot.Box.Bottom, head - 9), $"behind the list with the owner at {spot.X}, {head}: {Middle(spot)}");
            // Nothing free up there: rather a little behind the list than at the far end of the row.
            var three = new[] { Person(480, head, 170, 190, 28), Person(565, head, 170, 190, 28), Person(650, head, 170, 190, 28) };
            Arrange(three, PlayerList(), top);
            Check(Math.Abs(Middle(three[0]) - 480) < 110f, $"not past the others at {head}: {Middle(three[0])}");
        }
    }

    private static void InANarrowPlace()
    {
        // Somebody chooses a card: the bar for it at the top, right of the list of the players.
        // A plate still fits in between.
        var bar = new List<PlateBox> { new PlateBox(-5, -5, 110, 110), new PlateBox(71, 9, 173, 64), new PlateBox(237, 9, 225, 64),
            new PlateBox(854, -5, 210, 46), new PlateBox(634, 97, 651, 80) };
        foreach (float width in new[] { 160f, 175f, 190f })
        {
            var placement = new PlayerHeadPlacement();
            var one = Person(440, 150, width, 190, 28);
            float last = 0f;
            int jumps = 0;
            for (int x = 440; x <= 600; x++)
            {
                one.X = x;
                Arrange(new[] { one }, PlayerList(), bar, placement: placement);
                placement.Settle(one, Frame);
                float edge = one.Box.Bottom - one.Head;
                if (x > 440 && Math.Abs(edge - last) > 20f) jumps++;
                last = edge;
            }
            Check(jumps <= 3, $"a plate {width} wide jumped {jumps} times on the way");
        }
        // Between the list and something high, only a little wider than the plate. It stays in
        // there, whatever comes and goes.
        var wall = new List<PlateBox> { new PlateBox(614, -5, 500, 700) };
        for (int x = 470; x <= 570; x += 5)
        {
            var placement = new PlayerHeadPlacement();
            var one = Person(x, 420, 175, 190);
            HeadSpot[] people = { one };
            void Frames(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    Arrange(people, PlayerList(), wall, placement: placement);
                    placement.Settle(one, Frame);
                }
            }
            one.X = 522f;
            Frames(40);
            Check(one.Box.X >= 430f && one.Box.Right <= 614f && Near(one.Box.Bottom, 411), "in the narrow place");
            for (; Math.Abs(one.X - x) > .5f; one.X += Math.Sign(x - one.X)) Frames(1);
            Frames(40);
            PlateBox before = one.Box;
            Check(before.X >= 430f && before.Right <= 614f && Near(before.Bottom, 411), $"still there with the owner at {x}: {before.X}, {before.Bottom}");
            Thinks(one);
            Frames(40);
            Check(one.Hop > 30f && Near(one.Box.X, before.X), "on top of the bubble");
            one.Carry(ref one.Thought, default, 7.5f);
            Frames(40);
            Check(Near(one.Box.X, before.X) && Near(one.Box.Bottom, 411), "and back when it is gone");
            // The picture for the figure has been loaded.
            one.Crest = 28f;
            one.Height += 28f;
            Frames(40);
            Check(Near(one.Box.X, before.X) && Near(one.Box.Bottom, 411), "with the figure on top");
            // Somebody who has been out of view starts anew.
            var anew = Person(one.X, 420, 175, 190, 28);
            Arrange(new[] { anew }, PlayerList(), wall);
            one.Settled = false;
            Frames(1);
            Check(Near(one.Box.X, anew.Box.X) && Near(one.Box.Bottom, anew.Box.Bottom), $"back in view at {x}: {one.Box.X} instead of {anew.Box.X}");
        }
        // The plate becomes too large for the place that it is in.
        var corner = Person(1800, 300);
        var kept = Arrange(new[] { corner }, covers: new List<PlateBox> { new PlateBox(1500, -5, 250, 700) });
        kept.Settle(corner, 1f);
        Check(corner.Box.X >= 1750f, "between a part of the game and the edge of the screen");
        corner.Width = 200f;
        Arrange(new[] { corner }, covers: new List<PlateBox> { new PlateBox(1500, -5, 250, 700) }, placement: kept);
        OnScreenAndApart(new[] { corner }, "too wide for it");
        var low = new List<PlateBox> { new PlateBox(600, -5, 300, 500), new PlateBox(600, 75, 900, 425) };
        var under = Person(960, 60);
        kept = Arrange(new[] { under }, covers: low);
        kept.Settle(under, 1f);
        Check(Near(under.Box.Y, 5) && under.Box.X >= 900f, "below the edge of the screen");
        under.Height = 100f;
        Arrange(new[] { under }, covers: low, placement: kept);
        OnScreenAndApart(new[] { under }, "too high for it");
    }

    private static void OnTheWay()
    {
        // The camera moves on slowly. A plate goes to the next free place, but not back and
        // forth, and it leaves its old place when another plate is there.
        var side = new List<PlateBox> { new PlateBox(-5, -5, 110, 110), new PlateBox(71, 9, 173, 64), new PlateBox(237, 9, 225, 64) };
        var score = side.Append(new PlateBox(580, -5, 760, 180)).ToList();
        var task = side.Append(new PlateBox(548, -5, 824, 53)).Append(new PlateBox(854, 38, 210, 46)).ToList();
        var thinking = task.Append(new PlateBox(634, 97, 651, 80)).ToList();
        foreach (var (covers, width, head, end) in new[] { (score, 105f, 45f, 580), (score, 125f, 165f, 580), (task, 205f, 60f, 580), (thinking, 165f, 135f, 715) })
        {
            var placement = new PlayerHeadPlacement();
            var one = Person(440, head, width, 205, 28);
            float lastX = 0f, lastY = 0f, wayX = 0f, wayY = 0f;
            int turns = 0;
            for (int x = 440; x <= end; x++)
            {
                one.X = x;
                Arrange(new[] { one }, PlayerList(), covers, placement: placement);
                placement.Settle(one, Frame);
                float stepX = one.Box.X - x - lastX, stepY = one.Box.Bottom - lastY;
                if (x > 440 && Math.Abs(stepX) > 20f) { if (wayX * stepX < 0f) turns++; wayX = stepX; }
                if (x > 440 && Math.Abs(stepY) > 20f) { if (wayY * stepY < 0f) turns++; wayY = stepY; }
                lastX = one.Box.X - x;
                lastY = one.Box.Bottom;
            }
            Check(turns <= 1, $"a plate {width} wide at {head} went back and forth {turns} times");
        }
        foreach (float head in new[] { 130f, 300f })
        {
            var placement = new PlayerHeadPlacement();
            HeadSpot[] two = { Person(0, head), Person(0, head) };
            for (float x = 600; x >= 200; x -= 1.5f)
            {
                two[0].X = x;
                two[1].X = x + 85f;
                Arrange(two, PlayerList(), side, placement: placement);
                foreach (HeadSpot spot in two) placement.Settle(spot, Frame);
                Check(!two[0].Box.Intersects(two[1].Box), $"the plates of two at {head} are apart on the way, {x}");
            }
        }
        // The owner goes on behind the list. The plate does not stay outside without it.
        var last = Person(600, 300);
        var kept = new PlayerHeadPlacement();
        for (float x = 600; x >= 80; x -= 1.5f)
        {
            last.X = x;
            Arrange(new[] { last }, PlayerList(), placement: kept);
            kept.Settle(last, Frame);
        }
        Check(Near(Middle(last), last.X, 1f), $"behind the list with the owner at {last.X}: {Middle(last)}");
    }

    private static void LittleRoom()
    {
        foreach (float crest in new[] { 0f, 28f })
        {
            // A bar of the game above and something on both sides. Rather in front of the own
            // bomb than behind any of that.
            var around = new List<PlateBox> { new PlateBox(200, -5, 1520, 60), new PlateBox(200, 55, 660, 300), new PlateBox(1060, 55, 660, 300) };
            foreach (float head in new[] { 150f, 165f, 180f })
            {
                var one = Signed(Person(960, head, crest: crest));
                PlateBox bomb = one.Sign;
                var placement = Arrange(new[] { one }, covers: around);
                Check(Near(one.Box.Y + crest, 55) && Near(Middle(one), 960), $"in front of the bomb of {head}: {Middle(one)}, {one.Box.Bottom}");
                Check(one.Sign.Equals(bomb), "the bomb is still there");
                // With some room it is beside the bomb again.
                placement.Settle(one, Frame);
                Arrange(new[] { one }, covers: around.Take(2).ToList(), placement: placement);
                Check(Middle(one) >= 960 + 95.9f && Middle(one) < 1095 && one.Box.Y + crest >= 54.9f, $"beside the bomb of {head}: {Middle(one)}, {one.Box.Bottom}");
            }
            // Narrow plates get past a sign that is wider than they are as well.
            foreach (float width in new[] { 44f, 62f })
            {
                var small = Person(960, 60, width, crest: crest);
                small.Carry(ref small.Sign, new PlateBox(885, -30, 150, 80), 7.5f);
                Arrange(new[] { small });
                float aside = Math.Abs(Middle(small) - 960) - width * .5f;
                Check(aside >= 70f && aside < 81f && Near(small.Box.Y + crest, 5), $"a plate {width} wide beside a wide sign: {aside}");
            }
        }
        // One end of a plate behind the list is no reason to go past the others.
        var corner = new List<PlateBox> { new PlateBox(-5, -5, 110, 110), new PlateBox(71, 9, 173, 64), new PlateBox(237, 9, 225, 64) };
        foreach (var (x, head, width) in new[] { (535f, 190f, 150f), (555f, 190f, 165f), (535f, 140f, 165f) })
        {
            var two = new[] { Person(x, head, width, 170, 28), Person(x + 70, head - 25, width, 170, 28) };
            Arrange(two, PlayerList(), corner);
            OnScreenAndApart(two, "two beside the list");
            Check(Math.Abs(Middle(two[0]) - x) < 60f && two[0].Box.Right < two[1].Box.X, $"still on its side at {x}, {head}: {Middle(two[0])}, {Middle(two[1])}");
        }
    }

    private static void ChangesSidesRarely()
    {
        // No room above the mark, so the plate goes to one side. Both are equally far away.
        for (float width = 101; width <= 215; width += 9.7f)
        {
            for (float head = 60; head <= 170; head += 10.3f)
            {
                var spot = Person(1015.737f, head, width, crest: 28f);
                var placement = new PlayerHeadPlacement();
                int changes = 0, side = 0;
                for (int i = 0; i < 60; i++)
                {
                    spot.X += 1.613f;
                    Arrange(new[] { Marked(spot) }, placement: placement);
                    placement.Settle(spot, Frame);
                    int now = Math.Sign(Middle(spot) - spot.X);
                    if (now != 0 && side != 0 && now != side) changes++;
                    if (now != 0) side = now;
                }
                Check(changes == 0, $"changed sides {changes} times, {width} wide at {head}");
            }
        }
        // One side has become a little better: not worth it. Then a lot better.
        var one = Person(960, 60);
        var kept = new PlayerHeadPlacement();
        // left, right: how far a part of the game reaches from the middle of the head.
        float Next(float left, float right)
        {
            Arrange(new[] { one }, covers: new List<PlateBox> { new PlateBox(960 - left, -5, left + right, 300) }, placement: kept);
            kept.Settle(one, 1f);
            return Middle(one) - 960;
        }
        Check(Next(30, 70) < -100, "to the nearer side");
        Check(Next(65, 35) < -100, "stays there");
        Check(Next(70, -20) > 50, "until it is far too long");
        // Without a place of its own so far, the nearer side is the right one.
        one.Settled = false;
        Check(Next(30, 70) < -100, "a new plate goes to the nearer side");
        one.Settled = false;
        Check(Next(65, 35) > 100, "on the right as well");
    }

    private static void MovesOnSmoothly()
    {
        // The camera takes a character towards the list of the players.
        var spot = Person(560, 420, crest: 28f);
        var placement = new PlayerHeadPlacement();
        float last = float.NaN;
        int steps = 0, apart = 0;
        for (; spot.X > 436f; spot.X -= 1f)
        {
            Arrange(new[] { spot }, PlayerList(), placement: placement);
            float aside = Middle(spot) - spot.X;
            Check(Near(spot.Box.Bottom, 411) && spot.Box.X >= 430f, "beside the list");
            Check(aside <= Math.Max(0f, 430f + Gap + 75f - spot.X) + 2.5f, "right beside it at " + spot.X);
            Check(float.IsNaN(last) || Math.Abs(aside - last) < Gap + 4f, "little by little at " + spot.X);
            last = aside;
            placement.Settle(spot, Frame);
            steps++;
            if (spot.Box.X >= 430f + Gap - .1f) apart++;
        }
        Check(apart > .8f * steps, "usually not right against it");
        // Walking past the name of a monster: never behind it, and never far from the owner.
        var board = new MonsterBadgePlacement();
        var passes = Person(700, 500);
        placement = new PlayerHeadPlacement();
        float before = 700, most = 0;
        for (; passes.X < 1200; passes.X += 3f)
        {
            board.Begin(Screen);
            var monster = new PlateBox(900, 430, 130, 40);
            board.Reserve(monster);
            Arrange(new[] { passes }, board, placement: placement);
            Check(!passes.Box.Intersects(monster), "beside the name of a monster at " + passes.X);
            float drawn = placement.Settle(passes, Frame).X + 75f - passes.X;
            Check(Math.Abs(drawn) < 110f && passes.Box.Bottom > 380f, "not far away at " + passes.X);
            if (passes.X > 700) most = Math.Max(most, Math.Abs(drawn - before));
            before = drawn;
        }
        Check(most < 30f, "without a jump of " + most);
    }

    // Lower edge of the plate of somebody who is alone.
    private static float Placed(HeadSpot spot, float rise = Rise)
    {
        Arrange(new[] { spot }, rise: rise);
        return spot.Box.Bottom;
    }

    private static void SeenOrNot()
    {
        var none = new List<PlateBox>();
        var figure = new PlateBox(1000, 40, 32, 28);
        Check(PlayerHeadPlacement.Seen(figure, none, Gap) == 1f, "all of it");
        Check(Near(PlayerHeadPlacement.Seen(new PlateBox(1000, -14, 32, 28), none, Gap), .5f), "half above the screen");
        Check(PlayerHeadPlacement.Seen(new PlateBox(1000, -40, 32, 28), none, Gap) < 0f, "nothing left");
        // The space around a part of the display does not hide anything.
        foreach (var (bottom, share) in new[] { (40f, 1f), (45f, 1f), (59f, .5f), (73f, 0f), (80f, -.25f) })
        {
            var bar = new List<PlateBox> { new PlateBox(548, -5, 824, bottom + 5) };
            Check(Near(PlayerHeadPlacement.Seen(figure, bar, Gap), share), "behind a bar that ends at " + bottom);
        }
        // Only what is in front of it counts, and a corner is not enough.
        foreach (var (x, y, hidden) in new[] { (1100f, -5f, false), (900f, -5f, false), (929f, -5f, false), (945f, -5f, true),
            (1029f, -5f, false), (1010f, -5f, true), (980f, 64f, false), (980f, 60f, true) })
        {
            var part = new List<PlateBox> { new PlateBox(x, y, 80, y < 0 ? 78 : 40) };
            Check(PlayerHeadPlacement.Seen(figure, part, Gap) < .5f == hidden, $"a part at {x}, {y}");
        }
        var two = new List<PlateBox> { new PlateBox(980, -5, 80, 64), new PlateBox(980, -5, 80, 50) };
        Check(Near(PlayerHeadPlacement.Seen(figure, two, Gap), .5f), "the lowest edge decides");
    }

    private static void WalkingPast()
    {
        var stands = Person(960, 500);
        var walks = Person(980, 505);
        walks.Walking = true;
        Arrange(new[] { stands, walks });
        Check(Near(Middle(stands), 960) && Near(stands.Box.Bottom, 491), "nobody makes room for somebody who walks past");
        Check(Near(Middle(walks), 980) && Near(walks.Box.Bottom, 496), "who keeps the plate over the head");
        var follows = Person(1020, 500);
        follows.Walking = true;
        Arrange(new[] { stands, walks, follows });
        Check(!walks.Box.Intersects(follows.Box), "two who walk together keep apart");
        Check(Near(Middle(stands), 960), "still nobody else moves");
        // Nor does a plate climb out of the way of somebody taller.
        var small = Person(916, 580, body: 140f);
        var tall = Person(1004, 500, body: 220f);
        tall.Walking = true;
        Arrange(new[] { small, tall });
        Check(Near(Middle(small), 916) && Near(small.Box.Bottom, 571) && Near(tall.Box.Bottom, 491), "all plates stay where they are");
        walks.Walking = follows.Walking = false;
        var all = new[] { stands, walks, follows };
        Arrange(all);
        OnScreenAndApart(all, "after they have arrived");
    }

    private static void KeepsItsSide()
    {
        var a = Person(960, 500);
        var b = Person(963, 500);
        var placement = new PlayerHeadPlacement();
        for (int i = 0; i < 40; i++)
        {
            // Both sway a little, so that their heads change places all the time.
            a.X = 960 + (i % 2) * 6;
            Arrange(new[] { a, b }, placement: placement);
            placement.Settle(a, Frame);
            placement.Settle(b, Frame);
            Check(a.Box.X < b.Box.X, "plates do not swap back and forth");
        }
        // However wide they are, and however far they have been pushed.
        foreach (float width in new[] { 60f, 150f, 300f })
        {
            a.Width = b.Width = width;
            foreach (var (x, swap) in new[] { (982f, false), (984f, true), (944f, true), (942f, false) })
            {
                a.X = x;
                Arrange(new[] { a, b }, placement: placement);
                placement.Settle(a, Frame);
                placement.Settle(b, Frame);
                Check(a.Box.X > b.Box.X == swap, "they do once the owner has clearly passed: " + x);
            }
        }
        // Whoever was hidden in between has no side to keep.
        a.X = 960;
        a.Settled = b.Settled = false;
        Arrange(new[] { a, b }, placement: placement);
        Check(a.Box.X < b.Box.X, "a new plate starts on the side of its owner");
        // So does one that joins the others, on either side or in between.
        for (int who = 0; who < 4; who++)
        {
            var row = Enumerable.Range(0, 4).Select(i => Person(900 + 25 * i, 500)).ToArray();
            placement = Arrange(row.Where((s, i) => i != who).ToArray());
            foreach (var spot in row.Where((s, i) => i != who)) placement.Settle(spot, Frame);
            // Whatever side it has had some time ago.
            row[who].Rank = 3;
            Arrange(row, placement: placement);
            for (int i = 1; i < 4; i++) Check(row[i - 1].Box.X < row[i].Box.X, "in the order of the heads with a new one at " + who);
        }
    }

    private static void Glides()
    {
        var a = Person(916, 500);
        var b = Person(1004, 500);
        var placement = Arrange(new[] { a });
        placement.Settle(a, Frame);
        Arrange(new[] { a, b }, placement: placement);
        var arrives = placement.Settle(b, Frame);
        Check(Near(arrives.X, b.Box.X), "a new plate appears in its place");
        float last = 916 - 75;
        for (int i = 0; i < 40; i++)
        {
            Arrange(new[] { a, b }, placement: placement);
            float x = placement.Settle(a, Frame).X;
            Check(x <= last && x >= a.Box.X, "straight to the new place");
            Check(i > 0 || last - x > 3f && last - x < 15f, "in steps, not in one jump");
            last = x;
        }
        Check(last == a.Box.X, "and exactly there in the end");
        // Walking and camera moves are not displacements: no lag behind the owner.
        for (int i = 0; i < 5; i++)
        {
            a.X += 35;
            b.X += 35;
            a.Head -= 20;
            b.Head -= 20;
            Arrange(new[] { a, b }, placement: placement);
            var drawn = placement.Settle(a, Frame);
            Check(Near(drawn.X, a.Box.X) && Near(drawn.Y, a.Box.Y), "keeps up with the owner");
        }
        // Hidden and shown again.
        Arrange(new[] { a }, placement: placement);
        a.Settled = false;
        Check(Near(placement.Settle(a, Frame).X, a.X - 75), "no slide after a break");
        // A long pause of the game counts as one short step.
        Arrange(new[] { a, b }, placement: placement);
        Check(Math.Abs(placement.Settle(a, 5f).X - a.Box.X) > 1f, "even after a stall");
        // On the way it stays on the screen as well.
        var c = Person(80, 500);
        placement = Arrange(new[] { c });
        placement.Settle(c, Frame);
        c.X = 0;
        Arrange(new[] { c, Person(60, 500) }, placement: placement);
        Check(placement.Settle(c, Frame).X >= Screen.X, "never cut off by the edge");
    }

    private static float Pushed(params HeadSpot[] people)
    {
        var placement = Arrange(people);
        placement.Settle(people[0], Frame);
        return PlayerHeadPlacement.Pushed(people[0]);
    }

    private static void Pointer()
    {
        Check(Near(Pushed(Person(916, 500), Person(1004, 500)), 33.5f), "pushed to the side");
        Check(Near(Pushed(Person(916, 560, body: 140f), Person(1004, 500, body: 220f)), 60f), "raised");
        // The edge of the screen presses the plate onto its owner, who is right there.
        Check(Pushed(Person(960, 20)) == 0f, "no tip on the owner's own face");
        Check(Pushed(Person(20, 500)) > 50f, "moved in from the side");
        Check(Near(Pushed(Person(960, 1120)), 36f), "moved in from below");
    }

    private static void FoldAndExpand()
    {
        var hud = new MonsterHudSession();
        var board = new MonsterBadgePlacement();
        var one = Person(960, 500);
        var expected = new PlateBox(885, 427, 150, 64);
        bool Visible(long startTime)
        {
            board.Begin(Screen);
            if (hud.Observe(123, startTime) && !hud.Collapsed) Arrange(new[] { one }, board);
            return board.IntersectsHud(expected);
        }
        Check(Visible(111), "expanded heads reserve space");
        Check(hud.Toggle(123, 111) && !Visible(111), "fold frees the board reservation");
        Check(!Visible(111), "same match remains folded");
        Check(hud.Toggle(123, 111) && Visible(111), "expand restores reservation");
        Check(hud.Toggle(123, 111) && Visible(222), "next match starts expanded");
    }

    // As long as nothing is new the last result stays. It always has to be the one that a
    // placement without a memory comes to.
    private static void NothingNew()
    {
        var fields = typeof(HeadSpot).GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
        var random = new Random(29);
        float Some(float most) => ((float)random.NextDouble() * 2f - 1f) * most;
        PlateBox Moved(PlateBox box)
        {
            float by = Some(30f);
            int side = random.Next(4);
            return new PlateBox(box.X + (side == 0 ? by : 0f), box.Y + (side == 1 ? by : 0f), box.W + (side == 2 ? by : 0f), box.H + (side == 3 ? by : 0f));
        }
        PlateBox Other(PlateBox box) => box.W <= 0f ? new PlateBox(Some(60f) - 60f, Some(40f) - 90f, 90f + Some(30f), 70f + Some(20f)) :
            random.Next(3) == 0 ? default(PlateBox) : Moved(box);
        void Change(List<PlateBox> boxes, float x, float y)
        {
            int i = random.Next(boxes.Count + 1);
            if (i == boxes.Count) boxes.Add(new PlateBox(x + Some(150f), y + Some(150f), 80f + Some(40f), 60f + Some(20f)));
            else if (random.Next(3) == 0) boxes.RemoveAt(i);
            else boxes[i] = Moved(boxes[i]);
        }
        for (int round = 0; round < 120; round++)
        {
            float x = new[] { 90f, 500f, 1000f, 1720f }[round % 4], y = 130f + random.Next(500), level = round % 8 < 4 ? 40f : 110f;
            var group = Enumerable.Range(0, 1 + random.Next(4)).Select(i => Person(x + 70f * i + Some(20f), y + Some(level), 130f + random.Next(80), crest: 28f)).ToArray();
            List<PlateBox> covers = new List<PlateBox>(), parts = new List<PlateBox>();
            for (int i = 0; i < 4; i++) Change(i < 2 ? covers : parts, x, y);
            PlateBox screen = Screen;
            float gap = Gap, rise = Rise, tip = Tip;
            bool board = true, over = true;
            var kept = new PlayerHeadPlacement();
            void Again(PlayerHeadPlacement placement, HeadSpot[] people)
            {
                MonsterBadgePlacement taken = null;
                if (board)
                {
                    taken = new MonsterBadgePlacement();
                    taken.Begin(screen);
                    foreach (PlateBox part in parts) taken.Reserve(part);
                }
                placement.Arrange(people.ToList(), screen, gap, rise, tip, taken, over ? covers : null);
                Check(!board || taken.Taken.Count == parts.Count + people.Length, "the plates are taken as well");
                foreach (HeadSpot one in people) placement.Settle(one, Frame);
            }
            for (int frame = 0; frame < 260; frame++)
            {
                HeadSpot spot = group[random.Next(group.Length)];
                // One thing at a time, and nothing towards the end.
                switch (frame < 180 ? random.Next(200) : 200)
                {
                    case 0: spot.X += Some(40f); break;
                    case 1: spot.Head += Some(40f); break;
                    case 2: spot.Body += Some(60f); break;
                    case 3: spot.Width += Some(20f); break;
                    case 4: spot.Height += Some(8f); break;
                    case 5: spot.Crest += Some(8f); break;
                    case 6: spot.Walking = !spot.Walking; break;
                    case 7: spot.Settled = false; break;
                    case 8: spot.Mark = Other(spot.Mark); break;
                    case 9: spot.Sign = Other(spot.Sign); break;
                    case 10: spot.Thought = Other(spot.Thought); break;
                    case 11: screen = new PlateBox(5f + random.Next(60), 5f + random.Next(60), 1910f - random.Next(200), 1070f - random.Next(60)); break;
                    case 12: gap = 4f + random.Next(4); break;
                    case 13: rise = 5f + random.Next(9); break;
                    case 14: tip = 9f + random.Next(9); break;
                    case 15: Change(covers, x, y); break;
                    case 16: Change(parts, x, y); break;
                    case 17: board = !board; break;
                    case 18: over = !over; break;
                    case 19: Array.Reverse(group); break;
                }
                var twins = group.Select(one =>
                {
                    var twin = new HeadSpot();
                    foreach (var field in fields) field.SetValue(twin, field.GetValue(one));
                    return twin;
                }).ToArray();
                Again(kept, group);
                Again(new PlayerHeadPlacement(), twins);
                for (int i = 0; i < group.Length; i++)
                    Check(fields.All(field => Equals(field.GetValue(group[i]), field.GetValue(twins[i]))), $"the same without a memory, {round}, {frame}");
            }
            // At rest nothing is worked out at all.
            group[0].Middle = -1f;
            Again(kept, group);
            Check(group[0].Middle == -1f, "nothing to work out at rest");
            // After an error they are made anew, sometimes twice in a row.
            for (int i = 0; i < 2; i++)
            {
                HeadSpot[] anew = group.Select(one => Person(one.X, one.Head, one.Width, one.Body, one.Crest)).ToArray();
                Again(kept, anew);
                Check(anew.All(one => one.Box.W > 0f), "a new one gets a place of its own");
            }
        }
    }

    // Whatever a place depends on counts as new by itself, however little it is.
    private static void AnythingNew()
    {
        HeadSpot[] two = { Person(900f, 400f, crest: 28f), Person(960f, 410f, crest: 28f) };
        HeadSpot one = two[1];
        var covers = new List<PlateBox> { new PlateBox(700f, 0f, 500f, 90f) };
        var parts = new List<PlateBox> { new PlateBox(60f, 87f, 370f, 118f) };
        PlateBox screen = Screen;
        float gap = Gap, rise = Rise, tip = Tip;
        var placement = new PlayerHeadPlacement();
        void Again()
        {
            var board = new MonsterBadgePlacement();
            board.Begin(screen);
            foreach (PlateBox part in parts) board.Reserve(part);
            placement.Arrange(two.ToList(), screen, gap, rise, tip, board, covers);
            foreach (HeadSpot spot in two) placement.Settle(spot, Frame);
        }
        var changes = new Dictionary<string, Action>
        {
            ["where the head is"] = () => one.X += .1f,
            ["how high it is"] = () => one.Head += .1f,
            ["how tall somebody is"] = () => one.Body += .1f,
            ["the order"] = () => one.Rank++,
            ["a wider plate"] = () => one.Width += .1f,
            ["a higher plate"] = () => one.Height += .1f,
            ["the figure"] = () => one.Crest += .1f,
            ["walking"] = () => one.Walking = true,
            ["one that comes in"] = () => one.Settled = false,
            ["a plate on its way aside"] = () => one.ShiftX += .1f,
            ["a plate on its way up"] = () => one.ShiftY += .1f,
            ["a plate on a mark"] = () => one.Raise += .1f,
            ["a plate on a bubble"] = () => one.Hop += .1f,
            ["where the plate is"] = () => one.Box = new PlateBox(one.Box.X, one.Box.Y + .1f, one.Box.W, one.Box.H),
            ["a mark"] = () => one.Mark = new PlateBox(-20f, -40f, 40f, 40f),
            ["a sign"] = () => one.Sign = new PlateBox(-20f, -140f, 40f, 40f),
            ["a bubble"] = () => one.Thought = new PlateBox(-20f, -90f, 40f, 40f),
            ["the screen"] = () => screen = new PlateBox(5f, 5f, 1900f, 1070f),
            ["the gap"] = () => gap += .1f,
            ["the distance to the hair"] = () => rise += .1f,
            ["the pointer"] = () => tip += .1f,
            ["a part of the game"] = () => covers[0] = new PlateBox(700f, 0f, 500f, 90.1f),
            ["one part more"] = () => covers.Add(new PlateBox(1500f, 0f, 90f, 90f)),
            ["one part less"] = () => covers.RemoveAt(1),
            ["something on the board"] = () => parts[0] = new PlateBox(60f, 87f, 370f, 118.1f),
            ["a part that is on the board instead"] = () => { parts.Insert(0, covers[0]); covers.RemoveAt(0); }
        };
        foreach (var change in changes)
        {
            for (int i = 0; i < 90; i++) Again();
            one.Middle = -1f;
            Again();
            Check(one.Middle == -1f, "at rest before " + change.Key);
            change.Value();
            Again();
            Check(one.Middle != -1f, change.Key + " is new");
        }
    }

    // Everywhere, at every size, with monsters and with the display of the game.
    private static void AnyScene()
    {
        var random = new Random(11);
        float Between(float low, float high) => low + (high - low) * (float)random.NextDouble();
        var placement = new PlayerHeadPlacement();
        for (int round = 0; round < 3000; round++)
        {
            float size = Between(.7f, 1.8f), zoom = Between(.55f, 1.7f), x = Between(0, 1920), y = Between(-60, 1100);
            float crest = round % 3 == 0 ? 0f : 28f * size;
            var people = Enumerable.Range(0, 1 + round % 4).Select(i => new HeadSpot
            {
                X = Math.Max(0, Math.Min(1920, x + (i - 1.5f) * 88 * zoom)), Head = y + Between(-40, 40) * zoom,
                Body = Between(150, 230) * zoom, Width = Between(100, 215) * size, Height = 64 * size + crest, Crest = crest
            }).ToArray();
            foreach (var spot in people)
            {
                float up = Between(-20, 190) * zoom;
                if (random.Next(4) == 0) spot.Carry(ref spot.Mark, new PlateBox(spot.X - 40 + Between(-9, 9), spot.Head - up, 80, 90), 7.5f);
            }
            var board = new MonsterBadgePlacement();
            board.Begin(Screen);
            for (int i = random.Next(6); i > 0; i--)
                board.Reserve(new PlateBox(Between(0, 1750), Between(0, 1030), Between(90, 170), Between(28, 56)));
            var covers = new List<PlateBox> { new PlateBox(-5, -5, 467, 110), new PlateBox(548, -5, 824, 53) };
            Arrange(people, round % 2 == 0 ? board : null, covers, placement: placement);
            OnScreenAndApart(people, "in scene " + round);
            var before = people.Select(s => s.Box).ToArray();
            for (int i = 0; i < 4; i++)
            {
                foreach (var spot in people) placement.Settle(spot, Frame);
                if (round % 2 == 0) break;
                Arrange(people, null, covers, placement: placement);
                Check(people.Select(s => s.Box).SequenceEqual(before), "at rest in scene " + round);
            }
        }
    }
}
