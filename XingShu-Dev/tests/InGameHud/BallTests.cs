using System;
using System.Collections.Generic;
using XingShuRuntime.UI.Ball;

internal static class BallTests
{
    private const int Skin = 0x00FF01, Other = 0x0100FF;
    private static int _done;

    private static int Main()
    {
        try
        {
            Looks();
            ToldApart();
            Numbers();
            Turned();
            Opens();
            Touches();
            Carries();
            Changes();
            Hides();
            Greets();
            Console.WriteLine("Ball: " + _done + " checks passed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("FAILED: " + error);
            return 1;
        }
    }

    private static void Check(bool good, string what)
    {
        if (!good) throw new InvalidOperationException(what);
        _done++;
    }

    // A figure of one colour that nothing else has. Round ones and ones with a bay make the cloth of the patch work.
    private static BallFigure Figure(int id, int color, Func<int, int, bool> has)
    {
        var ink = new int[256];
        for (int i = 0; i < ink.Length; i++) ink[i] = has(i % 16, i / 16) ? color : -1;
        return new BallFigure(id, ink);
    }

    private static readonly BallFigure[] Figures =
    {
        Figure(1, Skin, (x, y) => true),
        Figure(2, Skin, (x, y) => (x - 7) * (x - 7) + (y - 8) * (y - 8) < 60),
        Figure(3, Skin, (x, y) => y > 8 || x < 4 || x > 11),
        Figure(4, Skin, (x, y) => x == 7),
        Figure(5, Skin, (x, y) => false),
        Figure(6, Skin, (x, y) => x < 3 && y < 3),
    };

    private static IEnumerable<int> Of(params int[][] paths)
    {
        var seen = new HashSet<int> { 0 };
        foreach (int[] path in paths) foreach (int step in path) seen.Add(step);
        return seen;
    }

    // Everything it can be asked for, by looks and by what the motion can put together.
    private static IEnumerable<BallPose> Poses(BallLook look)
    {
        foreach (string speed in new[] { "", "1.5x", "2.0x", "10x" })
        foreach (int news in new[] { 0, 1 })
        {
            foreach (int open in Of(look.Opening, look.Closing))
            for (int hide = 0; hide < 4; hide++)
            {
                yield return new BallPose { Speed = speed, News = news, Open = open, Hide = hide };
                yield return new BallPose { Speed = speed, News = news, Open = open, Hide = hide, Press = 1, Tick = 1 };
                for (int land = 1; land < 3; land++) yield return new BallPose { Speed = speed, News = news, Open = open, Hide = hide, Land = land };
                for (int carry = 1; carry < 3; carry++)
                for (int lean = -1; lean < 2; lean++) yield return new BallPose { Speed = speed, News = news, Open = open, Hide = hide, Carry = carry, Lean = lean };
            }
            foreach (int hop in Of(look.Hopping)) yield return new BallPose { Speed = speed, News = news, Hop = hop };
            foreach (int idle in Of(look.Idling))
            for (int dock = 0; dock < 2; dock++) yield return new BallPose { Speed = speed, News = news, Idle = idle, Dock = dock };
            for (int hide = 0; hide < 4; hide++) yield return new BallPose { Speed = speed, News = news, Dock = 1, Hide = hide, Tick = hide & 1 };
        }
    }

    private static int Count(BallCells cells, int color)
    {
        int count = 0;
        foreach (int ink in cells.Ink) if (ink == color) count++;
        return count;
    }

    private static void Looks()
    {
        var names = new HashSet<string>();
        Check(BallLook.Find("no such look") == BallLook.All[0], "an unknown look has to become the first one");
        foreach (BallLook look in BallLook.All)
        {
            Check(names.Add(look.Id) && names.Add(look.Name) && BallLook.Find(look.Id) == look, look.Id + ": its name is taken");
            Check(look.Closing[look.Closing.Length - 1] == 0, look.Id + ": closing has to end as it usually is");
            Check(look.Opening.Length * look.OpenStep <= 500 && look.Closing.Length * look.CloseStep <= 350, look.Id + ": it takes too long");
            // Called back on the way it looks for the nearest step, so both ways have to be in order.
            for (int i = 1; i < look.Opening.Length; i++) Check(look.Opening[i] > look.Opening[i - 1], look.Id + ": opening is not in order");
            for (int i = 2; i < look.Closing.Length; i++) Check(look.Closing[i] < look.Closing[i - 1] || look.Closing[i] > look.Opened, look.Id + ": closing is not in order");

            BallCells cells = look.Sheet();
            foreach (BallFigure figure in Figures)
            foreach (BallPose pose in Poses(look))
            {
                look.Paint(cells, figure, pose);
                if (figure.Id == 1 && pose.Hide == 0 && pose.Open == 0) Check(Count(cells, Skin) > 0, look.Id + ": nobody sits in it");
                if (pose.Hide == 3) Check(Count(cells, Skin) == 0, look.Id + ": the figure is still seen when it is changed, open " + pose.Open + " dock " + pose.Dock + " carried " + pose.Carry + " " + pose.Lean + " pressed " + pose.Press + pose.Land + " figure " + figure.Id);
                if (pose.Dock == 0) continue;
                // At the edge only the left part of it is seen; the rest must not show up somewhere.
                int seen = (int)Math.Ceiling(BallLook.PeekParts * look.Side / (double)BallLook.Parts), from = cells.Margin + seen;
                for (int i = 0; i < cells.Ink.Length; i++)
                    if (cells.Ink[i] >= 0) Check(i % cells.Wide < from, look.Id + ": something is beyond the edge");
            }
            look.Paint(cells, Figures[1], default);
            var usual = (int[])cells.Ink.Clone();
            look.Paint(cells, Figures[1], new BallPose { Open = look.Opened });
            Check(!Same(usual, cells.Ink), look.Id + ": open looks like closed");
            look.Paint(cells, Figures[1], new BallPose { News = 1 });
            Check(Count(cells, 0xF0307F) >= 3, look.Id + ": no dot for a new version");
            look.Paint(cells, Figures[1], default);
            Check(Same(usual, cells.Ink), look.Id + ": something is left of another pose");
        }
    }

    // Whether something is open has to be seen from the ball alone, whoever sits in it and also with the number on it.
    private static void ToldApart()
    {
        foreach (BallLook look in BallLook.All)
        {
            BallCells one = look.Sheet(), two = look.Sheet();
            foreach (int color in new[] { Skin, 0xFFB020, 0xE06030, 0x2060FF, 0x101010 })
            foreach (string speed in new[] { "", "1.5x" })
            {
                BallFigure figure = Figure(9, color, (x, y) => true);
                look.Paint(one, figure, new BallPose { Speed = speed });
                look.Paint(two, figure, new BallPose { Speed = speed, Open = look.Opened });
                int differ = 0;
                for (int i = 0; i < one.Ink.Length; i++) if (one.Ink[i] != two.Ink[i]) differ++;
                double part = differ / (double)(look.Side * look.Side);
                Check(part > .05, look.Id + ": open and closed are hard to tell apart, " + part.ToString("0.000") + " at " + speed + " with " + color.ToString("X6"));
            }

            // Some have their head in the uppermost rows. What is carried over it must not hide it.
            BallFigure eyes = Figure(10, Skin, (x, y) => y > 1 && y < 4);
            look.Paint(one, eyes, new BallPose { Open = look.Opened });
            int cells = look.Side / BallLook.Parts;
            Check(Count(one, Skin) >= 12 * Math.Max(1, cells * cells) / (cells > 1 ? 2 : 1), look.Id + ": the head is hidden, " + Count(one, Skin));
        }
    }

    private static bool Same(int[] a, int[] b)
    {
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // The number is on it whatever it does, and also when it looks the other way.
    private static void Numbers()
    {
        foreach (BallLook look in BallLook.All)
        {
            BallCells one = look.Sheet(), two = look.Sheet();
            foreach (BallPose pose in Poses(look))
            foreach (bool mirror in new[] { false, true })
            {
                // Turned over, the label of the patch is not seen.
                if (string.IsNullOrEmpty(pose.Speed) || look.Id == "patch" && pose.Hide != 0) continue;
                BallPose a = pose, b = pose;
                a.Mirror = b.Mirror = mirror;
                a.Speed = "1.5x";
                b.Speed = "2.5x";
                look.Paint(one, Figures[1], a);
                look.Paint(two, Figures[1], b);
                int differ = 0;
                for (int i = 0; i < one.Ink.Length; i++) if (one.Ink[i] != two.Ink[i]) differ++;
                int cells = look.Side / BallLook.Parts;
                Check(differ >= 7 * Math.Max(1, cells * cells), look.Id + ": the number is not seen, " + differ + " cells, open " + pose.Open + " dock " + pose.Dock + " mirror " + mirror + " news " + pose.News + " hide " + pose.Hide + " carried " + pose.Carry + " " + pose.Lean);
            }
        }
    }

    // From the other side of the screen all of it is turned around. When it is carried it leans the same way on the screen.
    private static void Turned()
    {
        foreach (BallLook look in BallLook.All)
        {
            BallCells one = look.Sheet(), two = look.Sheet();
            foreach (BallPose pose in Poses(look))
            {
                if (!string.IsNullOrEmpty(pose.Speed)) continue;
                BallPose other = pose;
                other.Mirror = true;
                other.Lean = -pose.Lean;
                look.Paint(one, Figures[2], pose);
                look.Paint(two, Figures[2], other);
                bool same = true;
                for (int i = 0; i < one.Ink.Length && same; i++) same = one.Ink[i] == two.Ink[i / one.Wide * one.Wide + one.Wide - 1 - i % one.Wide];
                Check(same, look.Id + ": it is not turned around as a whole");
            }
        }
    }

    private static BallMotion.State Usual(BallLook look) => new BallMotion.State { Look = look, Figure = 101, Speed = "", Room = 30 };

    private static BallMotion Started(BallMotion.State state)
    {
        var motion = new BallMotion();
        motion.Reset(0, state);
        motion.Step(0, state);
        return motion;
    }

    private static void Opens()
    {
        foreach (BallLook look in BallLook.All)
        {
            BallMotion.State state = Usual(look);
            BallMotion motion = Started(state);
            Check(motion.Pose.Same(new BallPose { Speed = "" }), look.Id + ": it does something at the start");
            state.Open = true;
            Check(Started(state).Pose.Open == look.Opened, look.Id + ": found open, it has to be open at once");

            double now = 100;
            var steps = new List<int>();
            for (; now < 800; now += 5)
            {
                motion.Step(now, state);
                if (steps.Count == 0 || steps[steps.Count - 1] != motion.Pose.Open) steps.Add(motion.Pose.Open);
            }
            Check(string.Join(",", steps) == string.Join(",", look.Opening), look.Id + ": opening went " + string.Join(",", steps));
            state.Open = false;
            steps.Clear();
            for (; now < 1500; now += 5)
            {
                motion.Step(now, state);
                if (steps.Count == 0 || steps[steps.Count - 1] != motion.Pose.Open) steps.Add(motion.Pose.Open);
            }
            Check(string.Join(",", steps) == string.Join(",", look.Closing), look.Id + ": closing went " + string.Join(",", steps));

            // Called back at any moment it never jumps to the other end.
            for (int early = 5; early < 450; early += 5)
            {
                motion = Started(state);
                state.Open = true;
                double from = 100;
                for (; from < 100 + early; from += 5) motion.Step(from, state);
                int at = motion.Pose.Open;
                state.Open = false;
                motion.Step(from, state);
                Check(motion.Pose.Open <= at, look.Id + ": called back at " + at + " it went to " + motion.Pose.Open);
                for (; from < 1200; from += 5) motion.Step(from, state);
                Check(motion.Pose.Open == 0, look.Id + ": it stays half open");
            }
            for (int early = 5; early < 300; early += 5)
            {
                state.Open = true;
                motion = Started(state);
                state.Open = false;
                double from = 100;
                for (; from < 100 + early; from += 5) motion.Step(from, state);
                int at = motion.Pose.Open;
                state.Open = true;
                motion.Step(from, state);
                Check(at == look.Opened || motion.Pose.Open != look.Opened, look.Id + ": opened again at " + at + " it is open at once");
                for (; from < 1200; from += 5) motion.Step(from, state);
                Check(motion.Pose.Open == look.Opened, look.Id + ": it stays half closed");
                state.Open = false;
            }
        }
    }

    private static void Touches()
    {
        BallMotion.State state = Usual(BallLook.All[0]);
        BallMotion motion = Started(state);
        int hops = 0;
        bool was = false;
        // The mouse goes over it again and again.
        for (double now = 100; now < 1100; now += 10)
        {
            state.Hover = (int)(now / 100) % 2 == 0;
            motion.Step(now, state);
            if (motion.Pose.Hop != 0 && !was) hops++;
            was = motion.Pose.Hop != 0;
        }
        Check(hops == 1, "it says hello " + hops + " times in a second");

        state = Usual(BallLook.All[0]);
        motion = Started(state);
        int idles = 0;
        was = false;
        for (double now = 0; now < 60000; now += 20)
        {
            motion.Step(now, state);
            bool idle = motion.Pose.Idle != 0;
            Check(now >= 7900 || !idle, "it is restless");
            if (idle && !was) idles++;
            was = idle;
        }
        Check(idles >= 4, "it never does anything by itself");

        state.Press = true;
        for (double now = 60000; now < 90000; now += 50)
        {
            motion.Step(now, state);
            Check(motion.Pose.Press == 1 && motion.Pose.Idle == 0 && motion.Pose.Hop == 0, "it does something else while it is held down");
        }

        state.Press = false;
        state.Speed = "2.0x";
        var ticks = new List<int>();
        for (double now = 90000; now < 90600; now += 10)
        {
            motion.Step(now, state);
            Check(motion.Pose.Speed == "2.0x", "the number comes late");
            if (ticks.Count == 0 || ticks[ticks.Count - 1] != motion.Pose.Tick) ticks.Add(motion.Pose.Tick);
        }
        Check(string.Join(",", ticks) == "1,0,1,0", "the number blinks " + string.Join(",", ticks));
        state.News = true;
        motion.Step(91000, state);
        Check(motion.Pose.News == 1, "no dot");
        motion.Step(93000, state);
        Check(motion.Pose.News == 1, "the dot does not stay");
    }

    private static void Carries()
    {
        BallMotion.State state = Usual(BallLook.All[0]);
        BallMotion motion = Started(state);
        state.Press = state.Drag = true;
        state.Across = 80;
        int last = 0;
        for (double now = 100; now < 1000; now += 10)
        {
            state.Across = now < 500 ? 80 : -80;
            motion.Step(now, state);
            Check(motion.Pose.Carry > 0 && motion.Pose.Press == 0, "carried, it is not held down");
            Check(Math.Abs(motion.Pose.Lean - last) <= 1, "it falls from one side to the other");
            last = motion.Pose.Lean;
            if (now > 200 && now < 500) Check(last == -1, "it has to stay behind to the left");
            if (now > 750) Check(last == 1, "it has to stay behind to the right");
        }
        state.Press = state.Drag = false;
        var lands = new List<int>();
        for (double now = 1000; now < 1400; now += 5)
        {
            motion.Step(now, state);
            Check(motion.Pose.Lean == 0 && motion.Pose.Carry == 0, "put down, it still hangs");
            if (lands.Count == 0 || lands[lands.Count - 1] != motion.Pose.Land) lands.Add(motion.Pose.Land);
        }
        Check(string.Join(",", lands) == "1,2,0", "it lands " + string.Join(",", lands));
    }

    private static void Changes()
    {
        BallMotion.State state = Usual(BallLook.All[0]);
        BallMotion motion = Started(state);
        state.Figure = 102;
        for (double now = 100; now < 700; now += 5)
        {
            int before = motion.Figure;
            motion.Step(now, state);
            if (motion.Figure != before) Check(motion.Pose.Hide >= 2, "the figure changes while it is seen");
        }
        Check(motion.Figure == 102 && motion.Pose.Hide == 0, "the figure did not change");

        // Another look, and another figure at the same time, open and closed.
        foreach (bool open in new[] { false, true })
        {
            state = Usual(BallLook.All[0]);
            state.Open = open;
            motion = Started(state);
            state.Look = BallLook.All[1];
            state.Figure = 103;
            for (double now = 100; now < 1200; now += 5)
            {
                BallLook before = motion.Look;
                motion.Step(now, state);
                if (motion.Look != before) Check(motion.Puff == 3, "the look changes at " + motion.Puff + ", not behind the cloud");
            }
            Check(motion.Look == BallLook.All[1] && motion.Figure == 103 && motion.Puff == 0 && motion.Pose.Hide == 0, "the look did not change");
            Check(motion.Pose.Open == (open ? BallLook.All[1].Opened : 0), "the other look stands wrong");
        }
        var cells = new BallCells(BallLook.Parts, 3);
        for (int step = 1; step <= BallPuff.Steps; step++)
        {
            BallPuff.Paint(cells, step);
            Check(Count(cells, 0xFFFFFF) > 0, "no cloud");
        }
    }

    // Where the one column of a figure is, or -1.
    private static int Column(BallCells cells)
    {
        for (int x = 0; x < cells.Wide; x++)
        for (int y = 0; y < cells.Wide; y++)
            if (cells.Ink[y * cells.Wide + x] == Skin) return x - cells.Margin;
        return -1;
    }

    private static void Hides()
    {
        // Coming out from the edge the figure stays where it is and the rest comes out around it.
        foreach (BallLook look in BallLook.All)
        foreach (string speed in new[] { "", "1.5x" })
        {
            BallCells cells = look.Sheet();
            look.Paint(cells, Figures[3], new BallPose { Speed = speed });
            int usual = Column(cells);
            look.Paint(cells, Figures[3], new BallPose { Speed = speed, Dock = 1 });
            int docked = Column(cells), part = Math.Max(1, look.Side / BallLook.Parts);
            Check(usual - docked == look.Shift(speed.Length > 0) * part, look.Id + ": the figure jumps by " + (usual - docked) + " when it comes out, not " + look.Shift(speed.Length > 0) * part);
        }

        BallMotion.State state = Usual(BallLook.All[0]);
        BallMotion motion = Started(state);
        state.Dock = true;
        double most = 0, last = 0, now = 100;
        for (; now < 900; now += 5)
        {
            motion.Step(now, state);
            if (motion.Pose.Dock == 0) Check(motion.Out >= last - .001, "it comes back before it is gone");
            else Check(motion.Out <= BallLook.PeekParts + .001, "it looks in from further away than it is wide");
            last = motion.Pose.Dock == 0 ? motion.Out : 0;
            most = Math.Max(most, motion.Out);
        }
        Check(most >= state.Room * .9 && motion.Pose.Dock == 1 && motion.Out == 0, "it does not look in from the edge");

        state.Dock = false;
        motion.Step(now, state);
        Check(motion.Pose.Dock == 0 && Math.Abs(motion.Out - (state.Room - BallLook.PeekParts - state.Look.Shift(false))) < .001, "coming back it has to go on from where it looked in");
        for (; now < 1500; now += 5) motion.Step(now, state);
        Check(motion.Out == 0 && motion.Pose.Dock == 0, "it does not come back");

        // Called back before it was gone.
        state.Dock = true;
        for (; now < 1600; now += 5) motion.Step(now, state);
        double reached = motion.Out;
        state.Dock = false;
        motion.Step(now, state);
        Check(Math.Abs(motion.Out - reached) < 2, "called back it jumps");
        Check(Started(new BallMotion.State { Look = BallLook.All[0], Speed = "", Dock = true, Room = 30 }).Pose.Dock == 1, "found put away, it has to be there at once");

        // Clock step-back during figure swap or drag must never produce negative pose indices.
        BallMotion.State back = Usual(BallLook.All[0]);
        BallMotion mBack = Started(back);
        back.Figure = 109;
        mBack.Step(200, back);
        mBack.Step(100, back);
        Check(mBack.Pose.Hide >= 0 && mBack.Pose.Hide <= 3, "clock step-back produced negative hide index");
        back.Drag = true;
        mBack.Step(250, back);
        mBack.Step(50, back);
        Check(mBack.Pose.Carry >= 1 && mBack.Pose.Carry <= 2, "clock step-back produced invalid carry frame");
    }

    // ── The fireworks for the new year ──

    private static void Greets()
    {
        Check(!BallDays.Party(new DateTime(2026, 12, 31, 23, 59, 59)) && BallDays.NewYear(new DateTime(2027, 1, 1)), "it begins with the year");
        Check(BallDays.NewYear(new DateTime(2027, 1, 7, 23, 59, 59)) && !BallDays.Party(new DateTime(2027, 1, 8)), "it ends after the 7th");
        Check(!BallDays.Party(new DateTime(2028, 1, 1)), "the next year is another one");
        Check(!BallDays.Party(new DateTime(2027, 2, 4)) && BallDays.Spring(new DateTime(2027, 2, 5)) && BallDays.Spring(new DateTime(2027, 2, 11)) && !BallDays.Party(new DateTime(2027, 2, 12)), "the lunar new year");
        var born = new System.Collections.Generic.HashSet<int>();
        int days = 0;
        for (var day = new DateTime(2028, 1, 1); day.Year == 2028; day = day.AddDays(1))
        {
            if (BallDays.Birthday(day) == 0) continue;
            days++;
            born.Add(BallDays.Birthday(day));
        }
        Check(days == 28 && born.Count == days, "everybody has one birthday, and nobody shares it");
        Check(BallDays.Birthday(new DateTime(2030, 1, 1)) == 127 && BallDays.Birthday(new DateTime(2027, 6, 6)) == 129 && BallDays.Birthday(new DateTime(2027, 6, 7)) == 0, "whose it is");

        Fireworks();
        Collection();
        for (int day = 1; day <= 7; day++) Playlet(day);

        // The candles wait for a click, or go out after a while.
        var cake = new BallBirthday(5000, 127);
        double alone = cake.Length;
        Check(cake.Seat(0) == 0 && cake.Seat(1000) == 127 && cake.Seat(alone) == 0, "who has the birthday sits in it");
        Check(cake.Reach(0) == 0 && cake.Reach(2000) > 20, "the cake can be clicked");
        Check(cake.Click(300) && cake.Length == alone, "a click before the candles are lit is not lost to the menu");
        Check(cake.Click(3000) && cake.Length < alone && cake.Kicks(3050) && cake.Reach(3100) > 20 && cake.Reach(3700) == 0, "a click blows them out");
        Check(cake.Click(3300) && !cake.Click(4000), "after that the ball opens again");
        Check(!new BallBirthday(0, 127).Click(alone - 100), "they went out by themselves");
        Whole(() => new BallBirthday(0, 127), new double[0]);
        Whole(() => new BallBirthday(0, 127), new double[] { 2500 });

        // The lion spits three packets at most.
        var lion = new BallLion(0);
        alone = lion.Length;
        Check(lion.Seat(1000) == BallLion.Lion && lion.Click(100) && lion.Length == alone, "it is not ready yet");
        Check(lion.Click(1500) && lion.Length < alone, "the first packet");
        double first = lion.Length;
        Check(lion.Click(1550) && lion.Length == first, "not two at once");
        Check(lion.Click(2000) && lion.Click(2500) && lion.Length == first + 1000, "three of them");
        Check(lion.Click(2600) && lion.Length == first + 1000 && !lion.Click(4000), "and no more");
        lion = new BallLion(0);
        Check(lion.Click(5600) && lion.Length == alone + 600, "one by itself and one for the click");
        Whole(() => new BallLion(0), new double[0]);
        Whole(() => new BallLion(0), new double[] { 1000, 1500, 2000 });

        for (int k = 0; k < BallTreat.Kinds; k++)
        for (int s = 0; s < (k == 2 ? 24 : 1); s++)
        {
            int kind = k, seed = s;
            var treat = BallTreat.Get(0, kind, seed);
            Check(treat.Small && treat.Length <= 8000 && treat.Told == treat.Length, "a small thing");
            for (double t = 0; t < treat.Length; t += 50) Check(treat.Seat(t) == 0 && !treat.Click(t) && treat.Reach(t) == 0, "it takes nothing from the player");
            Whole(() => BallTreat.Get(0, kind, seed), new double[0]);
        }

        // Once in a blue moon it turns into something else, which nobody can tell before.
        for (int k = 0; k < BallTreat.Kinds; k++)
        {
            int kind = k;
            var rare = BallTreat.GetRare(0, kind);
            Check(rare.Rare && rare.Small && rare.Length >= 7000 && rare.Length <= 10500, "it is longer than the others");
            for (double t = 0; t < rare.Length; t += 50) Check(rare.Seat(t) == 0 && !rare.Click(t) && rare.Reach(t) == 0, "it takes nothing from the player either");
            Whole(() => BallTreat.GetRare(0, kind), new double[0]);
            foreach (int room in new[] { 100, 30, 0 }) AlikeAtFirst(kind, room);
        }
        int rares = 0;
        for (int i = 0; i < 100000; i++) if (BallTreat.IsRare(i * 7919 - 300000000)) rares++;
        Check(rares > 900 && rares < 1100, "one in a hundred");

        // It waits for somebody to look, is drawn only once meanwhile, and comes again if they left before the best of it.
        var eyes = new BallOnlookers();
        Check(!eyes.Looking(0), "nobody was seen yet");
        eyes.Look(10, true, true);
        Check(eyes.Looking(10) && eyes.Looking(15.9) && !eyes.Looking(16) && !eyes.Looking(9), "for a while after they moved");
        eyes.Look(11, false, true);
        Check(!eyes.Looking(11), "not behind another window");
        eyes.Look(17, true, false);
        Check(!eyes.Looking(17), "back in front, but nobody moved");
        Check(eyes.NextIsRare(0) && eyes.NextIsRare(1), "drawn once");
        BallTreat phoenix = BallTreat.GetRare(0, 0), sparkler = BallTreat.Get(0, 0, 0);
        Check(!eyes.Began(), "a new one");
        eyes.Watch(phoenix, phoenix.Length * .5);
        eyes.Ended(phoenix);
        Check(eyes.NextIsRare(1), "it was cut short");
        Check(eyes.Began(), "the same one once more");
        eyes.Look(20, false, false);
        for (double t = 0; t < phoenix.Length; t += 50) eyes.Watch(phoenix, t);
        eyes.Ended(phoenix);
        Check(eyes.NextIsRare(1), "nobody was there");
        Check(eyes.Began(), "and once more, until somebody sees it");
        eyes.Look(30, true, false);
        for (double t = 0; t < phoenix.Length; t += 50) eyes.Watch(phoenix, t);
        eyes.Ended(phoenix);
        Check(!eyes.NextIsRare(1), "it was seen");
        Check(!eyes.Began(), "then another one");
        eyes.Ended(sparkler);
        eyes.Ended(null);
        Check(!eyes.NextIsRare(1), "the ordinary ones do not come again");
        Check(!eyes.Began(), "nor as the same one");
        Check(BallShow.Fade(0) == 1f && BallShow.Fade(BallShow.FadeTime / 2) == .5f && BallShow.Fade(BallShow.FadeTime) == 0f && BallShow.Fade(-1) == 0f, "it fades away");

        // What was seen is kept with the time it was first seen, a rare one together with the one it comes from.
        var album = new BallAlbum(null);
        Check(album.ToString() == "" && album.First("phoenix") == 0, "nothing was seen yet");
        Check(album.Note(phoenix, 202701012115) && album.First("phoenix") == 202701012115 && album.First("sparkler") == 202701012115, "both");
        Check(!album.Note(sparkler, 202701020000) && album.First("sparkler") == 202701012115, "the first time stays");
        Check(album.Note(new BallBirthday(0, 127), 202701010005) && album.First("birthday-127") == 202701010005 && album.First("birthday-118") == 0, "each birthday by itself");
        Check(new BallAlbum(album.ToString()).ToString() == album.ToString() && album.ToString() == "birthday-127=202701010005;phoenix=202701012115;sparkler=202701012115", "read again");
        Check(BallMoment.Of(new DateTime(2027, 1, 1, 21, 5, 59)) == 202701012105 && BallMoment.Words(202701012105) == "2027 年 1 月 1 日 21:05" && BallMoment.Words(202712310000) == "2027 年 12 月 31 日 00:00", "to the minute");
        var older = new BallAlbum("dud=20270101;lion=202701012359");
        Check(BallMoment.Words(older.First("dud")) == "2027 年 1 月 1 日" && older.First("dud") > older.First("lion") && older.First("dud") < 202701020000, "only the day is known");
        Check(older.ToString() == "dud=20270101;lion=202701012359", "and no time is made up for it");
        Check(new BallAlbum(";=;a;b=;c=x;d=5;e=-20270101;g=202701011;h=9999123124001;f=20270101;=20270101").ToString() == "f=20270101", "only what makes sense");
        for (int kind = 0; kind < BallTreat.Kinds; kind++)
            Check(BallAlbum.IdOf(BallTreat.Get(0, kind, 0)) == BallAlbum.Treats[kind] && BallAlbum.IdOf(BallTreat.GetRare(0, kind)) == BallAlbum.Rares[kind] && BallAlbum.PlainOf(BallAlbum.Rares[kind]) == BallAlbum.Treats[kind], "the names of " + kind);
        Check(BallAlbum.PlainOf("sparkler") == null && BallAlbum.IdOf(null) == null, "no others");

        // None of them again before all the others were there.
        int left = 0, last = -1;
        for (int round = 0, chance = 7; round < 200; round++)
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            int before = last, many = left == 0 && last >= 0 ? BallTreat.Kinds - 1 : BallTreat.Kinds;
            for (int i = 0; i < many; i++)
            {
                last = BallTreat.Next(ref left, last, chance = chance * 1103515245 + 12345);
                Check(last >= 0 && last < BallTreat.Kinds && seen.Add(last) && last != before, "each of them once");
            }
            Check(left == 0, "then they begin anew");
        }
    }

    private static void AlikeAtFirst(int kind, int room)
    {
        BallTreat plain = BallTreat.Get(0, kind, 0), rare = BallTreat.GetRare(0, kind);
        BallScene small = new BallScene(plain.Wide, plain.High), large = new BallScene(rare.Wide, rare.High);
        for (double t = 0; t < 1000; t += 33)
        {
            plain.Paint(small, t, false, room);
            rare.Paint(large, t, false, room);
            Check(plain.Hops(t) == rare.Hops(t) && plain.Kicks(t) == rare.Kicks(t), "it moves the ball alike");
            for (int i = 0; i < small.Ink.Length; i++)
            {
                int x = small.Left + i % small.Wide - large.Left, y = small.Top + i / small.Wide - large.Top;
                if (y >= 0 && y < large.High) Check(small.Ink[i] == large.Ink[y * large.Wide + x], "it begins like the ordinary one");
            }
        }
    }

    // The collection has each show once, with the names that are kept on the disk, and something to be seen at the moment it stands at.
    private static void Collection()
    {
        BallFigure someone = Someone();
        Func<int, BallFigure> who = id => someone;
        var names = new HashSet<string>();
        var eggs = new List<BallEgg>(BallEggs.Days);
        eggs.AddRange(BallEggs.Treats);
        foreach (BallEgg egg in eggs)
        {
            string id = egg.Id == BallEggs.Cake ? BallEggs.CakeOf(127) : egg.Id;
            Check(names.Add(id) && BallAlbum.IdOf(BallReplay.Begin(id, someone, who, 1, 0)) == id, id + " is the one that is played");
            Stands(id, egg.Still, who);
            if (egg.Rare == null) continue;
            Check(names.Add(egg.Rare) && BallAlbum.PlainOf(egg.Rare) == id && BallAlbum.IdOf(BallReplay.Begin(egg.Rare, someone, who, 1, 0)) == egg.Rare, egg.Rare + " comes from " + id);
            Stands(egg.Rare, egg.RareStill, who);
        }
        Check(BallEggs.Treats.Length == BallTreat.Kinds && names.Count == 10 + 2 * BallTreat.Kinds, "none is left out");
        foreach (int born in BallDays.Born) Check(BallEggs.WhoseCake(BallEggs.CakeOf(born)) == born && BallAlbum.IdOf(new BallBirthday(0, born)) == BallEggs.CakeOf(born), "the cake of " + born);
        Check(BallDays.Born.Length == 28 && BallEggs.WhoseCake("birthday-") == 0 && BallEggs.WhoseCake("lion") == 0 && BallEggs.WhoseCake(null) == 0, "no other cakes");
        Check(BallReplay.Begin("nothing", someone, who, 1, 0) == null && BallReplay.Begin(null, someone, who, 1, 0) == null && BallReplay.Begin("dice", null, who, 1, 0) == null, "nothing to play");

        BallEgg first = BallEggs.Days[0], lion = BallEggs.Days[7], cake = BallEggs.Days[8];
        Check(!first.Over(20270107) && first.Over(20270108) && !lion.Over(20270211) && lion.Over(20270212) && !cake.Over(20990101), "when they are over");
        for (var day = new DateTime(2027, 1, 1); day.Year < 2029; day = day.AddDays(1))
        {
            int number = day.Year * 10000 + day.Month * 100 + day.Day;
            Check(BallDays.NewYear(day) == (number <= BallDays.NewYearLast) && (!BallDays.Spring(day) || number <= BallDays.SpringLast), "nothing comes after the last day: " + number);
        }
        Check(BallDays.Spring(new DateTime(2027, 2, 11)), "it is the last one");
    }

    private static void Stands(string id, double share, Func<int, BallFigure> who)
    {
        foreach (BallLook look in BallLook.All)
        {
            var replay = new BallReplay(BallReplay.Begin(id, Someone(), who, 5, 7616), look, 129);
            double at = replay.Show.Length * share;
            replay.Step(at);
            replay.Paint(at);
            replay.Bounds(false, out int left, out int top, out int right, out int bottom);
            Check(share > 0 && share < 1 && right - left > BallLook.Parts + 3, id + " shows something");
            replay.Bounds(true, out int farLeft, out int farTop, out int farRight, out int farBottom);
            Check(farLeft <= left && farTop <= top && farRight >= right && farBottom >= bottom, id + " has room for all of it");
            Check(replay.Look == look && replay.Figure != 0, id + " keeps the look");
        }
        // From the beginning to the end at any pace, and the room stays the same all the time.
        var whole = new BallReplay(BallReplay.Begin(id, Someone(), who, 9, 0), BallLook.All[0], 129);
        int wide = -1, high = -1;
        for (double t = 0; t < whole.Show.Length; t += 47)
        {
            whole.Step(t);
            whole.Paint(t);
            whole.Bounds(true, out int left, out int top, out int right, out int bottom);
            if (wide < 0) { wide = right - left; high = bottom - top; }
            Check(right - left == wide && bottom - top == high, id + " jumps at " + t);
        }
    }

    private static BallFigure Someone()
    {
        var ink = new int[BallFigure.Side * BallFigure.Side];
        for (int i = 0; i < ink.Length; i++) ink[i] = i % 16 > 1 && i % 16 < 14 && i / 16 > 0 ? 0x8040C0 + i : -1;
        return new BallFigure(129, ink);
    }

    // Nothing of a show is cut off beside the ball, whichever side it is on. What comes from above may be, and what bursts
    // with no room above.
    private static void Whole(Func<BallShow> begin, double[] clicks)
    {
        foreach (bool turned in new[] { false, true })
        foreach (int room in new[] { 100, 30, 12, 0 })
        {
            BallShow show = begin();
            var scene = new BallScene(show.Wide, show.High);
            int next = 0, seen = 0;
            for (double t = 0; t < show.Length; t += 33)
            {
                if (next < clicks.Length && t >= clicks[next]) show.Click(clicks[next++]);
                show.Paint(scene, t, turned, room);
                for (int i = 0; i < scene.Ink.Length; i++)
                {
                    if (scene.Ink[i] < 0) continue;
                    seen++;
                    int x = i % scene.Wide, y = i / scene.Wide;
                    Check(x > 0 && x < scene.Wide - 1 && y < scene.High - 1, show.GetType().Name + " is cut off at " + t + ", " + x + ", " + y + (turned ? ", turned" : "") + ", room " + room);
                }
            }
            Check(seen > 0 && scene.Top >= -room, "it is seen");
            show.Paint(scene, show.Length - 10, turned, room);
            Check(Array.TrueForAll(scene.Ink, color => color < 0) || show.Small, show.GetType().Name + " breaks off");
            show.Paint(scene, show.Length, turned, room);
            Check(Array.TrueForAll(scene.Ink, color => color < 0), "nothing of it stays");
        }
    }

    private static void Fireworks()
    {
        var greeting = new BallGreeting(5000);
        int kicks = 0;
        Check(greeting.At(5000) == 0, "its time begins with it");
        Check(greeting.Seat(0) == 0 && greeting.Seat(1000) == BallPlaylet.Cracker && greeting.Seat(greeting.Length) == 0, "whoever sat in it comes back");
        for (int t = 1; t < greeting.Length; t++) if (greeting.Kicks(t) && !greeting.Kicks(t - 1)) kicks++;
        Check(kicks == 1 && !greeting.Click(2000), "one rocket, and the ball opens as ever");
        Whole(() => new BallGreeting(0), new double[0]);
    }

    private static BallShow NewYear(int day, int seed, int wins, Func<int, BallFigure> who)
    {
        BallFigure me = Someone();
        switch (day)
        {
            case 1: return new BallYearCards(0, me, who, seed);
            case 2: return new BallDiceThrow(0, me, who, seed);
            case 3: return new BallCoinRain(0, me, who, seed);
            case 4: return new BallDuckWalk(0, me, who, seed);
            case 5: return new BallParachute(0, me, who, seed);
            case 6: return new BallGiftBox(0, me, who, seed);
            default: return new BallFinale(0, me, who, seed, wins);
        }
    }

    private static void Playlet(int day)
    {
        string name = "day " + day;
        BallFigure someone = Someone();
        Func<int, BallFigure> all = id => someone, nobody = id => null;
        var often = new double[60];
        for (int i = 0; i < often.Length; i++) often[i] = 300 + i * 211;
        Whole(() => NewYear(day, 1, 7616, all), new double[0]);
        Whole(() => NewYear(day, 2, 999999, nobody), often);

        foreach (int wins in new[] { -1, 0, 5, 1000000 })
        for (int seed = 1; seed <= 6; seed++)
        {
            BallShow show = NewYear(day, seed, wins, all);
            Check(show.Seat(0) == 0 && show.Seat(1000) == (day == 7 ? BallPlaylet.Triple : BallPlaylet.Cracker) && show.Seat(show.Length) == 0, name + ": whoever sat in it comes back");
            Check(show.Reach(2000) == 0 && !show.Small, name + ": it takes no click away from the game");
            Check(show.Length > 6000 && show.Told < show.Length, name + ": it has its time");
            // Once a click is left to the ball, all that follow are as well, and that comes before the end.
            bool left = false, clicked = false;
            for (double t = 100; t < show.Length; t += 97)
            {
                bool taken = show.Click(t);
                Check(!taken || !left, name + ": a click at " + t + " is taken again");
                Check(show.Length <= 13000, name + ": it goes on for " + show.Length);
                left |= !taken;
                clicked |= taken;
            }
            Check(left && clicked, name + ": some clicks are for it, and then the ball opens again");
        }
    }
}
