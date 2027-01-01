using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

// Standalone with Utilities/SpeedPadLayout.cs, StepAside.cs, SpeedRules.cs and the ink of the fight display.
internal static class SpeedPadTests
{
    private const string Bad = "没有检测到系统组件，请在设置里把加速方式换成“游戏内”";

    private static int _checks;
    private static readonly FightInk Ink = new FightInk((text, digits, size) => text.Length * size * (digits ? .62f : 1f));
    private static readonly SpeedPadLayout Layout = new SpeedPadLayout();

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        Words();
        Changes();
        Keys();
        Fingers();
        Still();
        Problems();
        Places();
        Moving();
        Room();
        Crowds();
        Hands();
        Console.WriteLine("PASS: " + _checks + " speed pad checks");
    }

    private static SpeedPadScene Scene(float chosen, float applied, bool phone = false, bool keys = true, bool on = true) =>
        new SpeedPadScene { Chosen = chosen, Applied = applied, Phone = phone, Keys = keys, On = on, CanChange = true, Least = .5f, Most = SpeedRules.Most };

    private static PanelBox Draw(SpeedPadScene scene, float touch = 110f)
    {
        Layout.Draw(Ink, scene, SpeedPadLayout.Scale(scene.Phone, touch), 1f);
        return Layout.Slip;
    }

    private static string Said()
    {
        string said = "";
        for (int i = 0; i < Ink.Count; i++)
            foreach (var text in Ink.Sheets[i].Texts) said += text.Text + "|";
        return said;
    }

    private static void Words()
    {
        foreach (var pair in new[] { (2f, "2"), (2.5f, "2.5"), (1.25f, "1.25"), (10f, "10"), (.5f, "0.5"), (1f, ""), (0f, "") })
            Check(SpeedPadLayout.Number(pair.Item1) == pair.Item2, "the number of " + pair.Item1);
        Draw(Scene(2.5f, 2.5f, keys: false));
        Check(Said() == "加速|2.5|倍|", "faster: " + Said());
        Draw(Scene(2f, 1f, keys: false, on: false));
        Check(Said() == "原速|", "the original speed: " + Said());
        Draw(Scene(.5f, .5f, keys: false));
        Check(Said() == "放慢|0.5|倍|", "slower: " + Said());
        Draw(Scene(0f, 0f, keys: false));
        Check(Said() == "暂停|", "standing still: " + Said());
        Draw(Scene(3f, 1f));
        Check(Said().Contains("原速|设定 3 倍|"), "what it really runs at is said large, and what was chosen small: " + Said());
        Draw(Scene(3f, 3f));
        Check(!Said().Contains("设定"), "nothing about a choice that is in effect");
        Draw(Scene(3f, 1f, on: false));
        Check(!Said().Contains("设定") && Said().EndsWith("加速|"), "switched off, the last key switches it on: " + Said());
    }

    private static void Changes()
    {
        SpeedPadScene scene = Scene(2f, 2f), other = scene;
        Check(scene.Same(other), "nothing has changed");
        other.Applied = 2.001f;
        Check(scene.Same(other), "a measured speed is never quite the same");
        other.Applied = 2.01f;
        Check(!scene.Same(other), "another speed");
        other = scene;
        other.Lit = SpeedPadKey.Faster;
        Check(!scene.Same(other), "the pointer is on a key");
        other = scene;
        other.Problem = Bad;
        Check(!scene.Same(other), "there is a problem");

        Check(Scene(10f, 10f).Works(SpeedPadKey.Slower) && Scene(10f, 10f).Works(SpeedPadKey.Faster), "on past ten times");
        Check(Scene(100f, 100f).Works(SpeedPadKey.Slower) && !Scene(100f, 100f).Works(SpeedPadKey.Faster), "nothing above the highest speed");
        Check(!Scene(.5f, .5f).Works(SpeedPadKey.Slower) && Scene(.5f, .5f).Works(SpeedPadKey.Faster), "nothing below the lowest");
        Check(Scene(1.5f, 1.5f).Works(SpeedPadKey.Slower), "back to the original speed");
        Check(!Scene(3f, 1f, on: false).Works(SpeedPadKey.Slower) && Scene(10f, 1f, on: false).Works(SpeedPadKey.Faster), "switched off, it can only become faster");
        scene.CanChange = false;
        for (SpeedPadKey key = SpeedPadKey.Slower; key <= SpeedPadKey.Switch; key++) Check(!scene.Works(key), "nothing works without the component");
    }

    private static void Keys()
    {
        foreach (bool phone in new[] { false, true })
        {
            PanelBox slip = Draw(Scene(2f, 2f, phone));
            float middle = slip.Y + slip.H * .5f;
            var last = SpeedPadKey.None;
            string order = "";
            for (float x = slip.X - 20f; x < slip.Right + 20f; x += 1f)
            {
                SpeedPadKey key = Layout.At(x, middle, out bool on);
                Check(on || key == SpeedPadKey.None, "a key is on the paper");
                if (key != last) order += (int)key;
                last = key;
            }
            Check(order == "10230", "minus, the speed, plus, and the switch right beside it: " + order);
            for (SpeedPadKey key = SpeedPadKey.Slower; key <= SpeedPadKey.Switch; key++)
            {
                PanelBox room = Layout.Room(key);
                float lean = phone ? 8f : 4f;
                Check(Layout.At(room.MiddleX + lean, room.MiddleY, out _) == key, "the middle of the key " + key);
            }
            Layout.At(slip.X + slip.W * .42f, middle, out bool grip);
            Check(grip, "the speed is where it is held");
            Layout.At(slip.X + slip.W * .42f, slip.Bottom + 1f, out bool below);
            Check(!below, "below it the board begins");

            Draw(Scene(2f, 2f, phone, keys: false));
            for (float x = -10f; x < 300f; x += 5f) Check(Layout.At(x, middle, out bool on) == SpeedPadKey.None && !on, "a mere notice takes no click");
        }
    }

    private static void Fingers()
    {
        // Points are 1/163 of an inch where they come from.
        foreach (var screen in new[] { (400f, 1f), (440f, .75f), (320f, 1.5f * .75f), (460f, 1080f / 1179f) })
        {
            float touch = SpeedPadLayout.Touch(screen.Item1, screen.Item2);
            Draw(Scene(2f, 2f, phone: true), touch);
            for (SpeedPadKey key = SpeedPadKey.Slower; key <= SpeedPadKey.Switch; key++)
            {
                PanelBox room = Layout.Room(key);
                float points = Math.Min(room.W, room.H) / screen.Item2 / screen.Item1 * 163f;
                Check(points >= 44f, key + " is " + points + " points large on a screen with " + screen.Item1 + " dots per inch");
            }
        }
        Check(SpeedPadLayout.Touch(0f, 1f) >= 110f, "a screen that says nothing about itself");
        Check(SpeedPadLayout.Touch(2000f, 1f) == SpeedPadLayout.MostTouch && SpeedPadLayout.Touch(96f, 1f) == SpeedPadLayout.LeastTouch, "whatever a screen says, it stays usable");
        Check(SpeedPadLayout.Scale(false, 200f) == 1f, "on a desk it is as drawn");
    }

    // Whoever taps a key several times must not lose it.
    private static void Still()
    {
        foreach (bool phone in new[] { false, true })
        {
            PanelBox slip = Draw(Scene(2f, 2f, phone));
            float at = Layout.Room(SpeedPadKey.Faster).X;
            foreach (var other in new[] { Scene(10f, 10f, phone), Scene(100f, 100f, phone), Scene(12.25f, 10.55f, phone), Scene(1.25f, 1.25f, phone), Scene(3f, 1f, phone), Scene(3f, 1f, phone, on: false), Scene(10f, 1.25f, phone) })
            {
                for (SpeedPadKey key = SpeedPadKey.None; key <= SpeedPadKey.Switch; key++)
                {
                    SpeedPadScene scene = other;
                    scene.Lit = key;
                    scene.Down = key;
                    if (key == SpeedPadKey.Switch) scene.Problem = Bad;
                    Check(Draw(scene).Equals(slip) && Layout.Room(SpeedPadKey.Faster).X == at, "it stays where it is and as wide as it is");
                }
            }
        }
    }

    private static void Problems()
    {
        SpeedPadScene scene = Scene(2f, 1f, keys: false);
        scene.Problem = Bad;
        Draw(scene);
        Check(Said() == Bad + "|", "a problem alone: " + Said());
        scene.Keys = true;
        PanelBox slip = Draw(scene);
        Check(Ink.Bounds.Bottom > slip.Bottom + 30f && Ink.Bounds.Y >= slip.Y - .5f, "below the keys");
        Check(Ink.Bounds.Right > slip.Right && Ink.Bounds.X >= slip.X - .5f, "from their left end");
        scene.Upwards = scene.Leftwards = true;
        Draw(scene);
        Check(Ink.Bounds.Y < slip.Y - 30f && Ink.Bounds.Bottom <= slip.Bottom + .5f, "above the keys near the lower edge");
        Check(Ink.Bounds.X < slip.X && Ink.Bounds.Right <= slip.Right + .5f, "to their right end near the right edge");
    }

    private static void Places()
    {
        foreach (float screen in new[] { 1920f, 2340f, 2560f, 1440f })
        foreach (bool phone in new[] { false, true })
        {
            PanelBox slip = Draw(Scene(2f, 2f, phone)), safe = new PanelBox(0f, 0f, screen, 1080f);
            PanelBox box = SpeedPadLayout.Place(screen, safe, slip.W, slip.H, phone, -1f, -1f);
            string where = " on a screen of " + screen + (phone ? " of a phone" : "");
            Check(box.Y >= 170f, "below the bar with whose turn it is" + where);
            Check(box.Bottom < 300f, "far above the cards" + where);
            Check(box.Right <= screen - (phone ? 130f : 90f), "beside the buttons at the right edge" + where);
            Check(box.X >= 685f || screen < 1500f && box.X >= 680f, "beside the open hands" + where + ": " + box.X);
            if (screen >= 2300f) Check(Math.Abs(box.MiddleX - screen * .5f) < .5f, "in the middle" + where);
        }
        var notch = new PanelBox(90f, 0f, 2160f, 1050f);
        PanelBox corner = SpeedPadLayout.Place(2340f, notch, 600f, 100f, true, 0f, 0f);
        Check(corner.X == 90f + SpeedPadLayout.Margin && corner.Y == SpeedPadLayout.Margin, "not under the notch");
        corner = SpeedPadLayout.Place(2340f, notch, 600f, 100f, true, 1f, 1f);
        Check(corner.Right == 2250f - SpeedPadLayout.Margin && corner.Bottom == 1050f - SpeedPadLayout.Margin, "not beyond the other corner");
    }

    private static void Moving()
    {
        var safe = new PanelBox(60f, 0f, 2220f, 1080f);
        PanelBox box = SpeedPadLayout.Inside(safe, 700f, 400f, 332f, 52f);
        SpeedPadLayout.Share(safe, box, out float x, out float y);
        PanelBox again = SpeedPadLayout.Place(2340f, safe, 332f, 52f, false, x, y);
        Check(Math.Abs(again.X - 700f) < .01f && Math.Abs(again.Y - 400f) < .01f, "it is where it was put");
        // The same place with another resolution.
        again = SpeedPadLayout.Place(1920f, new PanelBox(0f, 0f, 1920f, 1080f), 332f, 52f, false, x, y);
        Check(again.X >= 0f && again.Right <= 1920f && Math.Abs(again.MiddleX / 1920f - x) < .001f, "and at the same share of another screen");
        box = SpeedPadLayout.Inside(safe, 9999f, -500f, 332f, 52f);
        Check(box.Right == safe.Right - SpeedPadLayout.Margin && box.Y == SpeedPadLayout.Margin, "it cannot be pulled out of the screen");
        SpeedPadLayout.Share(new PanelBox(0f, 0f, 0f, 0f), box, out x, out y);
        Check(x == .5f && y == .5f, "a screen without a size");
    }

    // ── What else comes up around it ──

    // The interface has at least 1920 by 1080 units whatever the screen: one of 1440 by 1080 pixels is 1920 by 1440.
    // Inset: of a notch at both sides. The game stays clear of that.
    private struct Glass
    {
        internal string Name;
        internal float Wide, High, Inset, Touch;
        internal bool Phone;

        internal float Right => Wide - Inset;
        internal PanelBox Safe => new PanelBox(Inset, 0f, Wide - 2f * Inset, High);
        // The left edge of the buttons of the game at the right, less the gap the statistics and the tickets keep.
        internal float Column => Right - (Phone ? 54f + 62f : 38.3f + 40.3f) - 13f;
        internal float Size => Phone ? 1.2f : 1f;
    }

    private static readonly Glass[] Glasses =
    {
        new Glass { Name = "1920x1080", Wide = 1920f, High = 1080f },
        new Glass { Name = "1440x1080", Wide = 1920f, High = 1440f },
        new Glass { Name = "phone 2340x1080", Wide = 2340f, High = 1080f, Phone = true, Touch = 112f },
        new Glass { Name = "phone 2400x1080", Wide = 2400f, High = 1080f, Phone = true, Touch = 119f },
        new Glass { Name = "phone 2340x1080 with a notch", Wide = 2340f, High = 1080f, Inset = 122f, Phone = true, Touch = 117f }
    };

    // Its own place, the lower corners, and where somebody likes to have it at the right side.
    private static readonly (string, float, float)[] Homes = { ("home", -1f, -1f), ("lower right", 1f, 1f), ("lower left", 0f, 1f), ("right", .88f, .45f), ("right, low", .85f, .68f), ("middle", .5f, .5f) };

    private sealed class Neighbor
    {
        internal string Name;
        internal List<PanelBox> Boxes;
        // Of the four rows, and all four of them are long.
        internal bool Hand, Full;
    }

    private static Neighbor Of(string name, params PanelBox[] boxes) => new Neighbor { Name = name, Boxes = boxes.ToList() };

    // From the files of the game, for 1920 by 1080: BattleInfo_Com_PVEProgress. The list grows with the tasks. Three are
    // usual, and how high three are is a guess from the size of one.
    private static Neighbor Tasks(Glass glass, int count) => Of(count + " tasks", new PanelBox(glass.Wide * .5f - 414f, 45f, 540f, 52f + 138f * count - (count == 2 ? 34f : 0f)));

    // ExpressionListWindow, as in TeamPickTests: from the bottom up, four pictures or eight sentences at most.
    private static Neighbor Said(Glass glass, int pictures, int sentences)
    {
        var boxes = new List<PanelBox>();
        float bottom = glass.High * .5f + 298f;
        for (int i = 0; i < pictures; i++) boxes.Add(new PanelBox(glass.Right - 275f, bottom -= 175f, 194f, 175f));
        for (int i = 0; i < sentences; i++) boxes.Add(new PanelBox(glass.Right - 520f, bottom -= 84f, 439f, 84f));
        return Of(pictures + " pictures and " + sentences + " sentences", boxes.ToArray());
    }

    // As TeamPickTests has them: x and y from the left end of the buttons and 84 below the upper edge.
    private static Neighbor Board(Glass glass, string name, float x, float y, float wide, float high) =>
        Of(name, new PanelBox(glass.Column + x * glass.Size, 84f + y * glass.Size, wide * glass.Size, high * glass.Size));

    // The bar with the places one can go to. How wide it is depends on them: 800 and two full lines are guesses.
    private static Neighbor Way(Glass glass, int lines, int unfolded)
    {
        float line = glass.Phone ? 52f : 44f, wide = lines == 1 ? 800f : 1280f;
        Neighbor way = Of("the way in " + lines + " lines", new PanelBox((glass.Wide - wide) * .5f, 96f, wide, 14f + line * lines + 6f * (lines - 1)));
        if (unfolded == 0) return way;
        way.Name += ", " + unfolded + " places unfolded";
        way.Boxes.Add(new PanelBox(glass.Wide * .5f - 100f, way.Boxes[0].Bottom - 1f, 356f, 16f + unfolded * (glass.Phone ? 51f : 43f) - 5f));
        return way;
    }

    // What the others choose from: at the right edge, or beside their cards.
    private static Neighbor Tickets(Glass glass, int count, float wide) => Of(count + " tickets",
        Enumerable.Range(0, count).Select(i => new PanelBox(glass.Column - wide * glass.Size, 292f + 79f * i * glass.Size, wide * glass.Size, 71f * glass.Size)).ToArray());
    private static Neighbor BesideCards(Glass glass, float wide, params int[] rows) => Of("tickets beside the cards " + string.Join(" ", rows),
        rows.Select(row => new PanelBox(glass.Inset + 609f, 183f + PanelGrid.Pitch * row - 35.5f * glass.Size, wide * glass.Size, 71f * glass.Size)).ToArray());

    // As the panel at the left lays them out. tasks: the open list, which they make room for.
    private static Neighbor Open(Glass glass, int cards, bool large, PanelBox? tasks, params int[] rows)
    {
        float scale = glass.Phone ? 1.45f : 1f, from = PanelTray.Start(PanelHand.Size(glass.Phone ? 1.3f : 1f, glass.Phone)), x = 60f + glass.Inset;
        var hands = new Neighbor { Name = cards + (large ? " large" : "") + " cards in " + string.Join(" ", rows), Hand = true, Full = rows.Length > 2 && cards > 6, Boxes = new List<PanelBox>() };
        foreach (int row in rows)
        {
            float top = 87f + row * PanelGrid.Pitch;
            float Limit(int line)
            {
                PanelBox at = PanelTray.Line(line, scale, large);
                float most = from + PanelTray.Reach(scale, large);
                if (!large && top + at.Y < PanelNative.BarBottom && top + at.Bottom > PanelNative.BarTop) most = Math.Min(most, glass.Wide * .5f - PanelNative.BarHalfWidth - x - 3f);
                if (tasks is PanelBox list && list.Y < top + at.Bottom && list.Bottom > top + at.Y) most = Math.Min(most, list.X - x - 6f);
                return most;
            }
            var room = new PanelRoom { Single = Limit(0), Upper = Limit(1), Lower = Limit(2) };
            PanelTray tray = large ? PanelTray.BuildLarge(cards, scale, from, room, 1f) : PanelTray.Build(cards, scale, from, room, 1f);
            PanelBox seen = tray.Bounds.Grow(tray.Gutter * .5f);
            hands.Boxes.Add(new PanelBox(x + seen.X, top + seen.Y, seen.W, seen.H));
        }
        return hands;
    }

    private static List<Neighbor> Boards(Glass glass) => new List<Neighbor>
    {
        Board(glass, "podium", -232f, 9f, 232f, 190f), Board(glass, "races", -486f, -7f, 491f, 111f),
        Board(glass, "podium with its table", -448f, 9f, 449f, 566f), Board(glass, "races with their table", -572f, 0f, 573f, 591f),
        // Beside the cards, as StatsBoardLook lays them out for nine values.
        Of("ribbons", new PanelBox(glass.Inset + 462f, 96f, 1064f, 572f)), Of("clues", new PanelBox(glass.Right - 641f, 57f, 501f, 628f))
    };

    private static List<Neighbor> Others(Glass glass) => new List<Neighbor>
    {
        Of("pictures to choose from", new PanelBox(glass.Right - 699f, -14f, 699f, 317f)), Of("sentences to choose from", new PanelBox(glass.Right - 346f, -24f, 346f, 522f)),
        // BattleLandTipWindow has them there on a wider screen too.
        Of("a tile", new PanelBox(1498f, 280f, 335f, 510f)), Of("a building", new PanelBox(1514f, 274f, 332f, 360f)),
        // At its longest, when it does not fit below the buttons.
        Of("chips", new PanelBox(glass.Column - 77f * (glass.Phone ? 1.22f : 1f), glass.High - 746f, 78f * (glass.Phone ? 1.22f : 1f), 494f))
    };

    private static List<Neighbor> Picks(Glass glass) => new List<Neighbor>
    {
        Tickets(glass, 1, 290f), Tickets(glass, 3, 346f), BesideCards(glass, 290f, 0), BesideCards(glass, 346f, 1), BesideCards(glass, 346f, 0, 1, 3)
    };

    private static List<Neighbor> Talk(Glass glass) => new List<Neighbor> { Said(glass, 1, 0), Said(glass, 4, 0), Said(glass, 0, 4), Said(glass, 2, 4), Said(glass, 0, 8) };

    private static List<Neighbor> Ways(Glass glass) => new List<Neighbor> { Way(glass, 1, 0), Way(glass, 2, 0), Way(glass, 1, 4), Way(glass, 1, 8) };

    private static List<Neighbor> Trays(Glass glass, PanelBox? tasks)
    {
        var trays = new List<Neighbor>();
        foreach (int cards in new[] { 4, 7, 10 })
            foreach (bool large in new[] { false, true })
                foreach (int[] rows in new[] { new[] { 0 }, new[] { 1 }, new[] { 0, 1 }, new[] { 0, 1, 2, 3 } }) trays.Add(Open(glass, cards, large, tasks, rows));
        return trays;
    }

    // The same as the view does with what it finds.
    private sealed class Pad
    {
        private readonly SpeedPadBeside _beside = new SpeedPadBeside();
        private readonly Glass _glass;
        internal readonly PanelBox Home;
        internal readonly StepAside Aside = new StepAside();
        internal float By;

        internal Pad(Glass glass, float x, float y)
        {
            _glass = glass;
            PanelBox slip = Draw(Scene(2f, 2f, glass.Phone), glass.Touch);
            Home = SpeedPadLayout.Place(glass.Wide, glass.Safe, slip.W, slip.H, glass.Phone, x, y);
        }

        internal float Least => SpeedPadLayout.LeftEnd(_glass.Phone, _glass.Inset);

        internal PanelBox Look(float now, params Neighbor[] others)
        {
            List<PanelBox> hands = others.Where(other => other.Hand).SelectMany(other => other.Boxes).ToList(), taken = others.Where(other => !other.Hand).SelectMany(other => other.Boxes).Concat(hands).ToList();
            By = _beside.Find(Home, hands, taken, Least, SpeedPadLayout.RightEnd(_glass.Safe, Home.W, _glass.Phone), _glass.Wide);
            Aside.Choose(new PanelBox(Home.X + By, Home.Y, Home.W, Home.H), taken, Least, _glass.Wide, false, now);
            Aside.Move(10f);
            return new PanelBox(Home.X + By + Aside.X, Home.Y + Aside.Y, Home.W, Home.H);
        }

        internal bool OnGlass(PanelBox box) => box.X >= _glass.Safe.X && box.Right <= _glass.Safe.Right && box.Y >= 0f && box.Bottom <= _glass.High;
    }

    private static bool Clear(PanelBox box, params Neighbor[] others) => !others.Any(other => other.Boxes.Any(box.Meets));

    // Anywhere it may go to, whichever way.
    private static bool AnyRoom(Pad pad, Glass glass, Neighbor[] others)
    {
        float least = Math.Min(pad.Least, pad.Home.X), most = Math.Max(pad.Home.X, SpeedPadLayout.RightEnd(glass.Safe, pad.Home.W, glass.Phone));
        for (float x = least; x <= most; x += 6f)
            for (float y = Math.Min(StepAside.Highest, pad.Home.Y); y + pad.Home.H <= Math.Max(StepAside.Lowest, pad.Home.Bottom); y += 6f)
                if (Clear(new PanelBox(x - StepAside.Apart, y - StepAside.Apart, pad.Home.W + 2f * StepAside.Apart, pad.Home.H + 2f * StepAside.Apart), others)) return true;
        return false;
    }

    // One of them after the other, wherever it has been put.
    private static void Room()
    {
        foreach (Glass glass in Glasses)
        foreach ((string, float, float) place in Homes)
        {
            var all = new List<Neighbor> { Tasks(glass, 2), Tasks(glass, 3) };
            foreach (var some in new[] { Boards(glass), Others(glass), Picks(glass), Talk(glass), Ways(glass), Trays(glass, null) }) all.AddRange(some);
            foreach (Neighbor other in all)
            {
                string where = other.Name + ", " + place.Item1 + " on " + glass.Name;
                var pad = new Pad(glass, place.Item2, place.Item3);
                Check(pad.Look(0f).Equals(pad.Home), "it stays at its place: " + where);
                PanelBox box = pad.Look(1f, other);
                Check(Clear(box, other), "it makes room for " + where);
                Check(pad.OnGlass(box), "it stays on the screen: " + where);
                Check(box.X >= Math.Min(pad.Least, pad.Home.X), "beside the cards of the players: " + where);
                Check(!Clear(pad.Home.Grow(SpeedPadLayout.Margin), other) || box.Equals(pad.Home), "it only moves if it has to: " + where);
                pad.Look(2f);
                PanelBox back = pad.Look(2f + StepAside.Rest * 1.1f);
                Check(back.Equals(pad.Home), "it goes back: " + where);
            }
        }
        var usual = new Pad(Glasses[0], -1f, -1f);
        Check(usual.Look(0f, Tasks(Glasses[0], 2)).Y == 45f + 294f + StepAside.Apart, "below the open list of tasks");
        foreach (Neighbor board in Boards(Glasses[0]).Take(4)) Check(new Pad(Glasses[0], -1f, -1f).Look(0f, board, Said(Glasses[0], 0, 8)).Equals(usual.Home), "the right side does not reach its place: " + board.Name);
    }

    // Everything at once.
    private static void Crowds()
    {
        int crowds = 0, full = 0, handsAtOnce = 0;
        foreach (Glass glass in Glasses)
        foreach ((string, float, float) place in Homes.Take(4))
        {
            var pad = new Pad(glass, place.Item2, place.Item3);
            foreach (Neighbor tasks in new[] { null, Tasks(glass, 2), Tasks(glass, 3) })
            {
                PanelBox? list = tasks?.Boxes[0];
                List<Neighbor> left = Trays(glass, list), right = new List<Neighbor>(Boards(glass)) { null };
                // The ribbons take the place of the open hands.
                foreach (Neighbor board in right)
                foreach (Neighbor talk in new[] { null, Said(glass, 4, 0), Said(glass, 0, 8) })
                foreach (Neighbor more in Others(glass).Concat(Ways(glass)).Concat(Picks(glass)))
                foreach (Neighbor hand in left.Where((_, i) => i % 7 == crowds % 7).Concat(new Neighbor[] { null }))
                {
                    if (hand != null && (board != null && board.Name == "ribbons" || more.Name.StartsWith("tickets beside"))) continue;
                    Neighbor[] others = new[] { tasks, board, talk, more, hand }.Where(other => other != null).ToArray();
                    pad.Aside.Leave();
                    PanelBox box = pad.Look(0f, others);
                    crowds++;
                    if (hand != null && hand.Boxes.Count == 4) handsAtOnce++;
                    bool clear = Clear(box, others), on = pad.OnGlass(box) && box.X >= Math.Min(pad.Least, pad.Home.X);
                    _checks += 2;
                    if (clear && on) continue;
                    string where = string.Join(", ", others.Select(other => other.Name)) + ", " + place.Item1 + " on " + glass.Name;
                    Check(on, "it stays on the screen, beside the cards of the players: " + where);
                    // A phone on which all four hands are open. The buttons are large there.
                    full++;
                    Check(glass.Phone && hand != null && hand.Boxes.Count == 4, "there is room for it with " + where);
                    Check(full % 7 != 0 || !AnyRoom(pad, glass, others), "it finds the room there is with " + where);
                }
            }
        }
        Check(full * 25 < handsAtOnce, "that is rare: " + full + " of " + handsAtOnce);
        Console.WriteLine("No room, only on a phone with four open hands: " + full + " of " + crowds);
    }

    // A long hand reaches the place it has on a phone.
    private static void Hands()
    {
        Glass phone = Glasses[2];
        Neighbor hand = Open(phone, 10, false, null, 0), low = Open(phone, 10, false, null, 3);
        var pad = new Pad(phone, -1f, -1f);
        Check(!Clear(pad.Home, hand) && hand.Boxes[0].Right > SpeedPadLayout.LeftEnd(true), "ten cards go farther than most hands");
        PanelBox box = pad.Look(0f, hand);
        Check(box.Y == pad.Home.Y && Math.Abs(box.X - hand.Boxes[0].Right - SpeedPadLayout.Margin) < .01f, "it goes to the right of them, at the same height");
        Check(pad.Look(1f, hand, Said(phone, 0, 8)).Equals(box), "what is farther away does not matter");
        Check(pad.Look(2f).Equals(pad.Home), "and back when they are put away");
        Check(new Pad(phone, -1f, -1f).Look(0f, low).Equals(pad.Home), "nor does a hand farther down");
        // The list of tasks pushes it down to where the longer hands are.
        Neighbor tasks = Tasks(phone, 2), all = Open(phone, 10, false, tasks.Boxes[0], 0, 1, 2, 3);
        box = pad.Look(3f, tasks, all);
        Check(Clear(box, tasks, all) && box.X > pad.Home.X && box.Y > pad.Home.Y, "below the tasks and beside the hands");
        foreach (Glass glass in Glasses)
        {
            pad = new Pad(glass, -1f, -1f);
            Neighbor long10 = Open(glass, 10, true, null, 0, 1);
            Check(Clear(pad.Look(0f, long10), long10), "nor on large cards on " + glass.Name);
        }
        // Somebody has put it where the hands open.
        pad = new Pad(phone, .3f, .2f);
        box = pad.Look(0f, hand);
        Check(Clear(box, hand) && box.X > pad.Home.X, "it leaves the cards to be read");
        Check(pad.Look(1f).Equals(pad.Home), "and comes back");
        // The largest table on a phone with a notch: only where the closed hands are is there room.
        Glass notch = Glasses[4];
        Neighbor table = Boards(notch)[3];
        pad = new Pad(notch, -1f, -1f);
        box = pad.Look(0f, table);
        Check(Clear(box, table) && box.X >= notch.Inset + 600f, "beside the largest table on " + notch.Name);
    }
}
