using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using XingShuRuntime.Utilities;

internal static class HeroPickTests
{
    private const float Column = PickColumn.Width, Every = 449f;
    private static int _done;

    private static int Main()
    {
        try
        {
            // About as wide as the two fonts are. Tests that need the real width say so.
            HeroPickDraw.Measure = (words, digits, size) => words.Sum(c => c < 128 ? digits ? .62f : .56f : 1f) * size;
            StatsDraw.Sign = PanelSignDraw.Stamp;
            Reasons();
            AlwaysThere();
            Free();
            Aside();
            Inside();
            Plates();
            Rows();
            Moves();
            Visits();
            Words();
        WhoIsRemoved();
            Sizes();
            Notes();
        Cards();
            Signs();
            Console.WriteLine("Hero pick: " + _done + " checks passed");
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

    private static PickPlayer Player(int score = 92, double quits = 4.0, int matches = 60, string level = "极佳") => new PickPlayer
    {
        There = true, Rated = true, Score = score, QuitRate = quits, Matches = matches, Level = level, LeastScore = 60, MostQuits = 30, Group = -1
    };

    // Everybody there can be, as far as the pieces differ in size or place.
    private static IEnumerable<PickPlayer> Everybody()
    {
        foreach (int kind in Enumerable.Range(0, 9))
        foreach (PickTool tool in new[] { PickTool.None, PickTool.Live, PickTool.Used, PickTool.Other })
        foreach (int with in new[] { -1, 0, 1, 3 })
        foreach (int tags in new[] { 0, 1, 2, 5 })
        {
            PickPlayer player = Player();
            if (kind == 1) player.Rated = false;
            if (kind == 2) player.Asking = true;
            if (kind == 3) player.Asking = player.Failed = true;
            if (kind == 4) player = Player(100, 100.0, 900);
            if (kind == 5) player = Player(38, 100.0, 40, "较差");
            if (kind == 6) player = Player(88, 45.0, 12, "观察期");
            if (kind == 7) player = Player(95, 0.0, 3, "观察期");
            if (kind == 8)
            {
                player = Player(84, 2.0, 50, "良好");
                player.LeastScore = 85;
            }
            player.Observed = kind == 6 || kind == 7;
            player.Tool = tool;
            player.ToolName = "疑似其他工具";
            player.ToolShort = "工具";
            if (with >= 0)
            {
                player.Party = with == 0 ? PersonRow.Alone() : with == 1 ? PersonRow.Team(false, false, 1).Name("早睡") : PersonRow.Team(false, true, 1).Name("早睡").Name("晚起");
                player.Group = with == 0 ? -1 : 1;
                player.Sure = with == 3;
                for (int i = 0; i < with; i++) player.With.Add(i + 2);
            }
            for (int i = 0; i < tags; i++) player.Tags.Add(new PickTag { Words = "插件说的话" + i, Say = "说明", Face = 0x336699, Ink = 0xFFFFFF });
            yield return player;
        }
    }

    private static IEnumerable<PickRoom> Rooms()
    {
        for (int i = 0; i < 16; i++) yield return new PickRoom { Details = (i & 1) != 0, Medal = (i & 2) != 0, Monsters = (i & 4) != 0, Phone = i >= 8 };
    }

    private static void Reasons()
    {
        PickPlayer good = Player();
        Check(good.Reason == PickReason.None, "nothing against somebody with a good score");
        Check(Player(59).Reason == PickReason.LowScore && Player(60).Reason == PickReason.None, "below the score one has set");
        Check(Player(quits: 31.0).Reason == PickReason.Quits && Player(quits: 30.0).Reason == PickReason.None, "more often than one has set");
        Check(Player(quits: 100.0, matches: 4).Reason == PickReason.None && Player(quits: 100.0, matches: 5).Reason == PickReason.Quits, "not after a few matches");
        PickPlayer all = Player(20, 90.0);
        all.Barred = true;
        Check(all.Reason == PickReason.Barred, "barred comes before the score");
        all.Blacklisted = true;
        Check(all.Reason == PickReason.Blacklisted, "one's own list comes first");
        foreach (Action<PickPlayer> away in new Action<PickPlayer>[] { p => p.Me = true, p => p.Asking = true, p => p.Rated = false, p => p.There = false })
        {
            PickPlayer player = Player(20, 90.0);
            away(player);
            Check(player.Reason == PickReason.None, "never oneself, nobody without an answer");
        }
        all.Clear();
        Check(!all.There && !all.Rated && all.Reason == PickReason.None && all.With.Count + all.Tags.Count == 0 && all.Party == null, "nothing stays of the one before");
    }

    private static string Texts(PickPiece piece) => string.Join("|", piece.Part.Texts.Select(text => text.Words).ToArray());

    // What one must be able to read without pointing at anything.
    private static void AlwaysThere()
    {
        var plan = new PickColumn();
        foreach (PickPlayer player in Everybody())
        foreach (PickRoom room in Rooms())
        {
            plan.Lay(player, room);
            string words = Texts(plan.Pieces[PickColumn.Credit]);
            if (!player.Rated)
            {
                Check(plan.Pieces[PickColumn.Credit].Part.Empty, "no tab when it is switched off");
                continue;
            }
            Check(words.Contains("拔线"), "says what the number is");
            if (player.Asking) Check(!words.Contains("%") && words.Contains(player.Failed ? "重试" : "查询"), "says that it is still asking");
            else Check(words.Contains(PickWords.Percent(player.QuitRate)) && words.Contains(PickWords.Number(player.Score)) && words.Contains(player.Level), "score, level and rate");
            Check((player.Reason == PickReason.None) == words.Contains("信誉") || player.Reason == PickReason.LowScore, "one label");
            if (player.Reason != PickReason.None) Check(words.Contains(PickWords.Reason(player)), "says why it is red");
        }
        plan.Lay(new PickPlayer(), default);
        Check(plan.Pieces.All(piece => piece.Part.Empty), "nothing for a bot or an empty place");
    }

    // The parts of the game that must stay free, from the upper left corner of the column.
    private static IEnumerable<KeyValuePair<string, PanelBox>> Game(PickRoom room)
    {
        yield return new KeyValuePair<string, PanelBox>("button with the person", new PanelBox(-1f, -2f, 59f, 59f));
        // The stamp of the neighbor reaches over.
        yield return new KeyValuePair<string, PanelBox>("stamp of the one before", new PanelBox(-50f, 7f, 37f, 123f));
        yield return new KeyValuePair<string, PanelBox>("own stamp", new PanelBox(206f, 7f, 230f, 167f));
        yield return new KeyValuePair<string, PanelBox>("YOU", new PanelBox(5f, 576f, 92f, 44f));
        yield return new KeyValuePair<string, PanelBox>("name", new PanelBox(0f, 629f, 399f, 91f));
        if (room.Details) yield return new KeyValuePair<string, PanelBox>("numbers of the character", new PanelBox(15f, 105f, 384f, 191f));
        if (room.Medal) yield return new KeyValuePair<string, PanelBox>("medal", new PanelBox(4f, 0f, 63f, 479f));
        if (!room.Monsters) yield break;
        // But for the long point of the star that reaches out to the left.
        yield return new KeyValuePair<string, PanelBox>("level", new PanelBox(8f, 464f, 121f, 119f));
        yield return new KeyValuePair<string, PanelBox>("level, chosen", new PanelBox(8f, 361f, 121f, 119f));
    }

    // Of the piece on the column. The ink line and what is fully round may touch.
    private static PanelBox At(PickColumn plan, int slot, PickRoom room)
    {
        PanelBox box = plan.Pieces[slot].Box;
        return PickColumn.IsTab(slot) ? new PanelBox(box.X + room.Aside, box.Y, box.W, box.H) : box;
    }

    private static void Free()
    {
        var plan = new PickColumn();
        foreach (PickPlayer player in Everybody())
        foreach (PickRoom room in Rooms())
        {
            plan.Lay(player, room);
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                if (plan.Pieces[slot].Part.Empty) continue;
                PanelBox box = At(plan, slot, room);
                Check(box.X >= Column - Every - (room.Phone ? 60f : 32f) && box.Right <= Column, "between the columns or on its own: " + slot + " " + (box.X - Column + Every));
                foreach (KeyValuePair<string, PanelBox> part in Game(room))
                    Check(!box.Grow(-3f).Meets(part.Value), "slot " + slot + " (" + box.X + "," + box.Y + " " + box.W + "x" + box.H + ") lies on: " + part.Key);
                for (int other = slot + 1; other < PickColumn.Slots; other++)
                {
                    // The figure and the chip are fastened to the tab.
                    bool fastened = slot == PickColumn.Credit && (other == PickColumn.Star || other == PickColumn.Chip);
                    if (fastened || plan.Pieces[other].Part.Empty) continue;
                    Check(!box.Grow(-1f).Meets(At(plan, other, room)), "slots " + slot + " and " + other + " lie on each other");
                }
            }
            Check(!room.Details || plan.Pieces[PickColumn.FirstTag].Part.Empty && plan.Pieces[PickColumn.SecondTag].Part.Empty, "the details have the column to themselves");
            int tags = room.Details ? 0 : Math.Min(2, player.Tags.Count);
            Check(plan.Pieces.Skip(PickColumn.FirstTag).Count(piece => !piece.Part.Empty) == tags, "two tags at most");
        }
        // The leftmost column is closer to the edge of the screen: at 16:9 it begins at 87.
        foreach (PickRoom room in Rooms())
        {
            plan.Lay(Player(38, 100.0, 40, "较差"), room);
            Check(87f + At(plan, PickColumn.Credit, room).X >= 0f, "still on the screen");
        }
    }

    // The figure is clear of the tab, and one can still read how often somebody gives up.
    private static bool Clear(PickPiece tab, PickPiece star)
    {
        StatsText rate = tab.Part.Texts.Last(text => text.Words.EndsWith("%"));
        float half = HeroPickDraw.Measure(rate.Words, true, rate.Size) * .5f, high = rate.Size * .37f;
        return !star.Box.Grow(-.5f).Meets(new PanelBox(tab.Box.X + rate.X - half, tab.Box.Y + rate.Middle - high, 2f * half, 2f * high));
    }

    // The plate with the map may have been left anywhere.
    private static void Aside()
    {
        var plan = new PickColumn();
        plan.Lay(Player(), new PickRoom());
        PanelBox only = plan.Tabs;
        Check(only.X <= -36f && only.Right >= 26f && only.Y < PickColumn.Top && only.Bottom >= PickColumn.Top + PickColumn.Tall, "with its label");
        plan.Lay(Player(), new PickRoom { Phone = true });
        Check(plan.Tabs.X < only.X - 10f && plan.Tabs.Right < only.Right + 4f && plan.Tabs.Bottom > only.Bottom, "larger for a finger, away from the column");
        plan.Lay(new PickPlayer(), new PickRoom());
        Check(plan.Tabs.H == 0f, "none for a bot");
        PickPlayer full = Player(41, 62.0, 40, "较差");
        full.Tool = PickTool.Other;
        full.ToolShort = "APX";
        full.Party = PersonRow.Team(false, false, 1).Name("早睡");
        full.With.Add(1);
        foreach (PickRoom room in Rooms())
        foreach (float width in new[] { 1920f, 2090f, 2560f })
        {
            plan.Lay(full, room);
            var tabs = new PanelBox[4];
            float first = 87f + (width - 1920f) * .5f;
            for (int i = 0; i < 4; i++) tabs[i] = new PanelBox(first + i * Every + plan.Tabs.X, plan.Tabs.Y, plan.Tabs.W, plan.Tabs.H);
            tabs[2] = default;
            foreach (float wide in new[] { 160f, 256f, 330f })
            for (float x = 12f; x + wide <= width - 12f; x += 37f)
            for (float y = 12f; y < 900f; y += 43f)
            {
                var plate = new PanelBox(x, y, wide, 121f);
                PanelBox there = PickMap.Clear(plate, tabs, width);
                Check(tabs.All(box => box.H <= 0f || !there.Meets(box)), "not on the tabs: " + x + "," + y);
                Check(there.X >= 12f && there.Right <= width - 12f && there.Y >= 12f && there.Y <= y, "on the screen, and not further down");
                if (tabs.All(box => box.H <= 0f || !plate.Meets(box))) Check(there.X == x && there.Y == y, "stays where it is in nobody's way");
            }
        }
        var tight = new PanelBox(12f, 200f, 1896f, 121f);
        Check(PickMap.Clear(tight, new[] { new PanelBox(100f, 20f, 80f, 600f) }, 1920f).Y == 200f, "no room anywhere");
    }

    // Whoever points at a piece has to hit all that can be seen of it, and the game must not cut
    // anything off.
    private static void Inside()
    {
        var plan = new PickColumn();
        foreach (PickPlayer player in Everybody())
        foreach (PickRoom room in Rooms())
        {
            plan.Lay(player, room);
            for (int slot = 0; slot < PickColumn.Slots; slot++) Whole(plan.Pieces[slot], "slot " + slot);
        }
        var piece = new PickPiece();
        foreach (string mode in new[] { "", "标准模式", "合作挑战练习" })
        foreach (string level in new[] { "", "普通", "地狱模式" })
        foreach (string name in new[] { "吉", "森秋幻境", "热带夏威夷海滩度假村", "Santa's Workshop" })
        {
            HeroPickDraw.MapLies(piece, name, mode, level);
            Whole(piece, "lying " + name);
            foreach (bool left in new[] { false, true })
            foreach (float beyond in new[] { 0f, 90f })
            {
                if (!PickMap.CanStand(name)) continue;
                HeroPickDraw.MapStands(piece, name, mode, level, left, beyond);
                Check(Near(piece.Box.W, PickMap.Wide) && piece.Box.H > 80f && piece.Box.H <= 560f, "standing " + name + ": " + piece.Box.H);
                foreach (StatsText text in piece.Part.Texts) Check(text.X >= 0f && text.X <= PickMap.Wide && text.Middle > 0f && text.Middle < piece.Box.H, "letters on it");
                Seen(piece, "standing " + name);
            }
        }
        foreach (bool phone in new[] { false, true })
        {
            for (int count = 1; count < 12; count += 5)
            {
                HeroPickDraw.Mail(piece, count, phone);
                Whole(piece, "button with the messages");
                Check(piece.Box.W == PickStage.ButtonOf(phone), "as large as its place");
            }
            HeroPickDraw.Notice(piece, "P2 低信誉，P3 已拉黑，P4 常拔线", "点各自的红色标签看详情，可以拉黑或反馈", phone);
            Whole(piece, "notice");
            Check(PickStage.Top + piece.Box.H <= PickStage.Row(true, 0, phone), "above the first row");
            float high = piece.Box.H;
            HeroPickDraw.Notice(piece, "第 2 位 低信誉", "点各自的红色标签看详情", phone, phone);
            Whole(piece, "the low notice");
            Check(phone ? piece.Box.H < high : piece.Box.H == high, "only lower where it has to be");
            HeroPickDraw.Banner(piece, new PickTag { Words = "有人在等", Face = 0x112233, Ink = 0xFFFFFF }, phone);
            Whole(piece, "row");
            Check(piece.Box.H == PickStage.HighOf(phone), "as high as its place");
        }
        HeroPickDraw.Banner(piece, new PickTag { Words = "[color=#ff0000]有人[/color]在等", Face = 0x112233, Ink = 0xFFFFFF });
        Whole(piece, "row");
        HeroPickDraw.Banner(piece, new PickTag { Words = new string('长', 200), Face = 0x112233, Ink = 0xFFFFFF });
        Check(piece.Box.W <= 1101f && Texts(piece).EndsWith("…"), "a long row is cut");
    }

    // But for a thin edge.
    private static void Whole(PickPiece piece, string what)
    {
        if (piece.Part.Empty) return;
        PanelBox most = piece.Reach.Grow(4f);
        var mesh = new PanelMesh();
        foreach (List<StatsMark> marks in new[] { piece.Part.Under, piece.Part.Over })
        {
            if (marks.Count == 0) continue;
            PanelBox box = StatsDraw.Paint(mesh, marks, 1f, 1f);
            Check(box.X >= most.X && box.Right <= most.Right && box.Y >= most.Y && box.Bottom <= most.Bottom, what + " can be pointed at: " + box.X + "," + box.Y + " " + box.W + "x" + box.H);
            Check(mesh.Vertices.Count < 2200, what + " is not too much to draw: " + mesh.Vertices.Count);
        }
        foreach (StatsText text in piece.Part.Texts)
        {
            float wide = HeroPickDraw.Measure(HeroPickDraw.Plain(text.Words), text.Digits, text.Size), left = text.Align == StatsAlign.Left ? text.X : text.Align == StatsAlign.Middle ? text.X - wide * .5f : text.X - wide;
            Check(left >= most.X && left + wide <= most.Right, what + ": " + text.Words + " does not reach out of it");
        }
        Seen(piece, what);
    }

    private static void Seen(PickPiece piece, string what)
    {
        foreach (StatsText text in piece.Part.Texts)
            Check(text.Size >= (text.Digits ? 16.9f : 19.9f) || what.StartsWith("standing", StringComparison.Ordinal) && text.Size >= 18f, what + ": " + text.Words + " is large enough to read: " + text.Size);
    }

    private static void Plates()
    {
        Check(PickMap.CanStand("森秋幻境") && PickMap.CanStand("DJ舞台") && !PickMap.CanStand("Santa's Workshop"), "only Chinese letters stand");
        Check(!PickMap.CanStand(new string('长', 13)), "not a whole sentence");
        Check(PickMap.Side("森秋幻境", .98f, 0f) == 1 && PickMap.Side("森秋幻境", 1f, 0f) == 1, "at the right edge");
        Check(PickMap.Side("森秋幻境", 0f, 114f) == -1 && PickMap.Side("森秋幻境", 0f, 29f) == 0, "at the left one only beside the tabs");
        Check(PickMap.Side("森秋幻境", .5f, 200f) == 0 && PickMap.Side("Santa's Workshop", 1f, 200f) == 0, "lying");
        foreach (float x in new[] { -1f, 0f, .03f, .5f, .97f, 2f })
            Check(PickMap.Side("森秋幻境", PickMap.Inside(x), 200f) == 0, "let go of before the edge it lies");
        foreach (float height in new[] { 160f, 300f, 520f })
        foreach (float lower in new[] { 0f, PickMap.Lower(1200f), PickMap.Lower(1440f) })
        for (float y = 0f; y <= 1f; y += .05f)
        {
            float top = PickMap.Top(y, height, lower);
            Check(top >= lower + 110f && (height > 510f || top + height <= lower + 620.01f), "between the corner and the button");
            Check(Near(PickMap.Top(PickMap.FromTop(top, lower), height, lower), top), "both ways");
        }
        // Where it stands at first: level with the tabs, below the stamp of the last player, on every screen.
        foreach (float screen in new[] { 1080f, 1200f, 1440f })
            Check(Near(PickMap.Top(.163f, 240f, PickMap.Lower(screen)), (screen - 1080f) * .5f + PickColumn.Top + 1.13f), "level with the tabs");
        // The ball rests at the same edge, 180 below the upper one.
        var ball = new PanelBox(1850f, 180f, 60f, 60f);
        Check(Near(PickMap.Past(193f, 230f, ball, 0f), 252f), "below the ball");
        Check(Near(PickMap.Past(400f, 230f, ball, 0f), 400f) && Near(PickMap.Past(193f, 230f, default, 0f), 193f), "not in its way");
        Check(PickMap.Past(560f, 180f, new PanelBox(1850f, 590f, 60f, 60f), 0f) + 180f <= 590f, "above it where there is no room below");
        PanelBox plate = new PanelBox(1837f, 193f, 83f, 240f), mail = PickStage.Mail(1920f, plate, default, 0f);
        Check(!mail.Meets(plate) && mail.Right <= 1920f && mail.Bottom < 765f, "button with the messages: below the plate");
        Check(!PickStage.Mail(1920f, default, ball, 0f).Meets(ball), "and not on the ball");
        PanelBox usual = PickStage.Mail(1920f, default, default, 0f);
        foreach (float left in new[] { 1400f, 1500f, 1579f })
        for (float y = 12f; y < 700f; y += 11f)
        {
            PanelBox lies = new PanelBox(left, y, 329f, 140f), there = PickStage.Mail(1920f, lies, default, 0f);
            Check(!there.Meets(lies) && there.Y >= 0f && there.Bottom <= PickMap.Deepest, "nor below one that lies there: " + y);
            if (!usual.Meets(lies) && (left < 1500f || y > 300f)) Check(there.Y == usual.Y, "where it always is otherwise");
        }
        Check(!PickStage.Mail(1920f, plate, new PanelBox(1850f, 440f, 60f, 60f), 0f).Meets(new PanelBox(1850f, 440f, 60f, 60f)), "not even below the plate");
    }

    private static void Rows()
    {
        for (int row = 0; row < 4; row++)
        {
            Check(PickStage.Row(false, row + 1) - PickStage.Row(false, row) >= 52f + 6f, "rows do not touch");
            Check(PickStage.Row(true, row) >= PickStage.Top + 84f + 6f, "the one about players has its own place");
        }
        Check(PickStage.Fits(PickStage.Row(true, 0), 0f) && !PickStage.Fits(PickStage.Row(true, 1), 0f), "one below the one about players, the next one waits");
        Check(PickStage.Fits(PickStage.Row(false, 1), 0f) && !PickStage.Fits(PickStage.Row(false, 2), 0f), "two without it");
        Check(PickStage.Fits(PickStage.Row(true, 1), PickMap.Lower(1200f)), "more where the columns are further down");
        for (int row = 0; row < 4; row++) Check(PickStage.Row(false, row + 1, true) - PickStage.Row(false, row, true) >= PickStage.HighOf(true) + 6f, "nor on a phone");
        Check(PickStage.Fits(PickStage.Row(true, 0, true), 0f, true) && !PickStage.Fits(PickStage.Row(true, 1, true), 0f, true), "one below the one about players there as well");
        PanelBox plate = new PanelBox(1837f, 193f, 83f, 240f), mail = PickStage.Mail(1920f, plate, new PanelBox(1850f, 440f, 60f, 60f), 0f, true);
        Check(mail.W >= 80f && mail.Right <= 1920f && !mail.Meets(plate) && !mail.Meets(new PanelBox(1850f, 440f, 60f, 60f)) && mail.Bottom < 765f, "the button is large enough for a finger, and in nobody's way");
    }

    // A phone has the sizes on its own. What is there for a mouse stays as it is.
    private static void Sizes()
    {
        PickSize desk = PickSize.Of(false), hand = PickSize.Of(true);
        Check(desk != hand && desk.Finger == 0f && desk.Wide == 62f && desk.Tall == 146f && desk.Score == 38f && desk.RedTall == 152f, "for a mouse");
        foreach (FieldInfo field in typeof(PickSize).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            if (field.Name != "SignX") Check((float)field.GetValue(hand) >= (float)field.GetValue(desk), "nothing is smaller for a finger: " + field.Name);
        var plan = new PickColumn();
        foreach (PickPlayer player in Everybody())
        foreach (PickRoom room in Rooms())
        {
            if (!room.Phone) continue;
            plan.Lay(player, room);
            if (!plan.Pieces[PickColumn.Star].Part.Empty && player.Rated && !player.Asking) Check(Clear(plan.Pieces[PickColumn.Credit], plan.Pieces[PickColumn.Star]), "the figure is clear of the rate: " + player.Level + " " + player.QuitRate);
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                PickPiece piece = plan.Pieces[slot];
                if (piece.Part.Empty) continue;
                Check(piece.Reach.W >= 50f && piece.Reach.H >= 44f, "a finger can hit slot " + slot + ": " + piece.Reach.W + "x" + piece.Reach.H);
                foreach (StatsText text in piece.Part.Texts) Check(text.Digits || text.Size >= 21.9f, "and it can be read: " + text.Words + " " + text.Size);
            }
        }
    }

    // The same figures as at the left edge of a match.
    private static void Signs()
    {
        StatsMark Of(PickPiece piece) => piece.Part.Under.Single(mark => mark.Shape == StatsShape.Sign);
        var plan = new PickColumn();
        PickPlayer player = Player();
        player.Tool = PickTool.Live;
        player.Party = PersonRow.Team(false, false, 1).Name("早睡");
        player.Group = 1;
        player.With.Add(3);
        int[] figure = Enumerable.Repeat(0x123456, PanelSigns.Side * PanelSigns.Side).ToArray();
        int Has(PickPiece piece, int color)
        {
            var mesh = new PanelMesh();
            StatsDraw.Paint(mesh, piece.Part.Under, 1f, 1f);
            return mesh.Vertices.Count(vertex => vertex.Color == color);
        }
        plan.Lay(player, default);
        StatsMark before = Of(plan.Pieces[PickColumn.Star]);
        Check(before.More == (int)StatsSign.Live && Has(plan.Pieces[PickColumn.Star], PickInk.Live) > 0, "something stands in for the figure");
        HeroPickDraw.Mascot = () => figure;
        plan.Lay(player, default);
        Check(!before.Same(Of(plan.Pieces[PickColumn.Star])) && Has(plan.Pieces[PickColumn.Star], 0x123456) > 0, "it is drawn again as soon as the picture is there");
        StatsMark mice = Of(plan.Pieces[PickColumn.Team]);
        PanelBox upper = plan.Pieces[PickColumn.Star].Box, lower = plan.Pieces[PickColumn.Team].Box;
        Check(upper.Y > plan.Pieces[PickColumn.Credit].Box.Bottom && lower.Y > upper.Bottom && Math.Abs(upper.MiddleX - lower.MiddleX) < .01f, "below each other and below the tab, like in a match");
        Check(mice.More == (int)StatsSign.Guess && mice.Color == PickInk.GroupLine[1] && Texts(plan.Pieces[PickColumn.Team]) == "", "white mice for a guess, in the color of the group. With whom is told to whoever points at them");
        player.Sure = true;
        player.Tool = PickTool.Used;
        plan.Lay(player, default);
        Check(Of(plan.Pieces[PickColumn.Team]).More == (int)StatsSign.Team && Of(plan.Pieces[PickColumn.Star]).More == (int)StatsSign.Used, "gray ones if the game says so");
        Check(Has(plan.Pieces[PickColumn.Star], 0x123456) == 0, "no color for somebody who was not heard of");
        player.Group = -1;
        player.With.Clear();
        player.Party = PersonRow.Alone();
        plan.Lay(player, default);
        Check(Of(plan.Pieces[PickColumn.Team]).More == (int)StatsSign.Alone, "one mouse for somebody on their own");
        foreach (float pixel in new[] { .5f, .75f, 1f, 1.2f, 1.40625f })
        foreach (bool phone in new[] { false, true })
        {
            plan.Lay(player, new PickRoom { Phone = phone });
            foreach (int slot in new[] { PickColumn.Star, PickColumn.Team })
            {
                PanelBox box = Of(plan.Pieces[slot]).Box, seen = StatsDraw.Paint(new PanelMesh(), plan.Pieces[slot].Part.Under, 1f, pixel);
                Check(box.Grow(5f).X <= seen.X && seen.Right <= box.Grow(5f).Right && seen.Y >= box.Y - 5f && seen.Bottom <= box.Bottom + 5f, "about as large on every screen: " + pixel + " " + seen.W + "x" + seen.H);
                Check(seen.H >= box.H * .55f, "and never tiny: " + pixel + " " + seen.H);
            }
        }
        HeroPickDraw.Mascot = null;
    }

    private static PickPlayer Much()
    {
        PickPlayer low = Player(41, 62.0, 40, "较差");
        low.Parts = new PickParts { Base = 90, Quits = -40, Risk = -5, Staff = -4 };
        low.Tool = PickTool.Other;
        low.ToolName = "疑似其他工具";
        low.Tags.Add(new PickTag { Words = "[color=#ff0000]胜率 62%[/color]" });
        low.Tags.Add(new PickTag { Words = "常玩\n三个角色", Say = "近一个月\r\n" });
        low.Party = PersonRow.Team(false, false, 1).Name("早睡").Name("名字很长很长的一位玩家");
        return low;
    }

    private static string Words(PersonPlan plan) => string.Join("|", plan.Part.Texts.Select(text => text.Words).ToArray());

    // What a tap on a phone opens has all of it at once.
    private static void Notes()
    {
        PickPlayer low = Much();
        PersonSay say = PickWords.Person(low, true);
        Check(say.Rated && say.Alarm && say.TooMany && say.Score == 41 && say.Level == "较差" && say.Matches == 40 && say.Rate == "62%", "the credit");
        Check(string.Join("|", say.Marks.ToArray()) == "拔线 -40|社区风险 -5|管理员 -4", "what speaks against them, in a few words: " + string.Join("|", say.Marks.ToArray()));
        Check(say.Rows.Count == 2 && !say.Rows[0].Sign.HasValue && say.Rows[0].Runs[0].Words == "疑似其他工具" && say.Rows[1].Label == "可能组队" && say.Rows[1].Sign == StatsSign.Guess, "the tool and who they came with");
        Check(string.Join("", say.Rows[1].Runs.Select(run => run.Words).ToArray()) == "早睡、名字很长很长的一位玩家", "by name");
        Check(say.Deeds.SequenceEqual(new[] { PersonDeed.Like, PersonDeed.Block, PersonDeed.Report, PersonDeed.Remove }), "a button for each thing");
        Check(!PickWords.Person(low, false).Deeds.Contains(PersonDeed.Remove), "only the host removes");
        string key = say.Key;
        Check(PickWords.Person(low, true).Key == key && PickWords.Person(low, false).Key != key, "tells when it has to be written again");
        low.Score = 40;
        Check(PickWords.Person(low, true).Key != key, "and when the score changes");
        low.Blacklisted = true;
        low.Note = "经常[b]拔线[/b]";
        say = PickWords.Person(low, false);
        Check(say.Deeds.SequenceEqual(new[] { PersonDeed.Free, PersonDeed.Report }) && say.Marks[0] == "拉黑过：经常拔线", "the way back, and why: " + say.Marks[0]);
        PickPlayer asking = Player(0);
        asking.Asking = true;
        say = PickWords.Person(asking, false);
        Check(say.Marks.Count == 0 && !say.Alarm && Words(Card(say)) == "正在查询信誉" && say.Deeds.Count == 3, "while it is being asked for");
        asking.Failed = true;
        Check(Words(Card(PickWords.Person(asking, false))) == "没查到，正在重试", "and after it did not work");
        PickPlayer me = Player(41, 80.0);
        me.Me = true;
        say = PickWords.Person(me, true);
        Check(say.Deeds.Count == 0 && say.Marks.Count == 0 && !say.Alarm && !say.TooMany, "nothing against oneself, and nothing to do");
        me.Rated = false;
        Check(PickWords.Person(me, true).Empty, "nothing at all, and nothing opens");
        var mail = new PickNote { Lines = PickWords.MailNote(new List<string> { "甲", "乙", "丙" }).Lines };
        Check(mail.Lines.Body == "1. 甲\n2. 乙\n3. 丙" && !mail.Empty && mail.Lines.Small == null, "the messages, and nothing about a click");
        Check(mail.Shorten() && mail.Lines.Body == "1. 甲\n2. 乙\n还有 1 条" && mail.Shorten() && mail.Lines.Body == "1. 甲\n还有 2 条" && !mail.Shorten(), "too many for the screen: " + mail.Lines.Body);
    }

    private static PersonPlan Card(PersonSay say, float most = 400f, float room = 2000f, float pixel = 1f) => PersonCard.Card(say, most, Math.Max(most, 520f), room, pixel);

    // Nothing may hang over the edge or lie on something else, no matter how much there is to say.
    private static void Within(PersonPlan plan, string where)
    {
        var text = new List<PanelBox>();
        foreach (StatsText one in plan.Part.Texts)
        {
            float wide = HeroPickDraw.Measure(one.Words, one.Digits, one.Size), x = one.X - (one.Align == StatsAlign.Middle ? wide * .5f : 0f);
            text.Add(new PanelBox(x, one.Middle - one.Size * .36f, wide, one.Size * .72f));
        }
        foreach (PanelBox one in text) Check(one.X >= 7.9f && one.Right <= plan.W - 7.9f && one.Y >= 3f && one.Bottom <= plan.H - 3f, "words leave the plate" + where);
        for (int i = 0; i < text.Count; i++)
        for (int k = 0; k < i; k++)
            Check(text[i].X >= text[k].Right - .6f || text[k].X >= text[i].Right - .6f || text[i].Y >= text[k].Bottom || text[k].Y >= text[i].Bottom, "words lie on each other" + where + ": " + plan.Part.Texts[i].Words + " and " + plan.Part.Texts[k].Words);
        foreach (StatsMark mark in plan.Part.Under) Check(mark.Box.X >= -.1f && mark.Box.Right <= plan.W + .1f && mark.Box.Y >= -.1f && mark.Box.Bottom <= plan.H + .6f, "a shape leaves the plate" + where);
        foreach (PersonButton button in plan.Buttons)
        {
            Check(button.Box.W >= 70f && button.Box.H >= 52f, "large enough for a finger" + where + ": " + button.Box.W);
            Check(button.Box.X >= 8f && button.Box.Right <= plan.W - 8f && button.Box.Bottom <= plan.H - 8f && text.All(one => one.Bottom <= button.Box.Y), "a button is clear of everything" + where);
        }
        for (int i = 1; i < plan.Buttons.Count; i++) Check(plan.Buttons[i].Box.X >= plan.Buttons[i - 1].Box.Right + 6f, "and of the next one" + where);
        var mesh = new PanelMesh();
        StatsDraw.Paint(mesh, plan.Part.Under, 1f, 1f);
        Check(mesh.Vertices.All(v => v.X >= -.6f && v.X <= plan.W + .6f && v.Y >= -.6f && v.Y <= plan.H + .6f), "what is drawn leaves the plate" + where);
    }

    private static void Cards()
    {
        string[] names = { "早", "早睡", "名字很长很长的一位玩家", "WWWWWWWWWWWWWWWWWWWW", "😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀" };
        int seen = 0;
        foreach (PickPlayer player in Everybody().Where((one, i) => i % 53 == 0).Concat(new[] { Much() }))
        foreach (string name in names)
        foreach (int count in new[] { 0, 1, 2, 3 })
        foreach (bool live in new[] { false, true })
        {
            player.Platform = live ? "手机端" : null;
            player.Note = name + name + name + name;
            player.Party = count == 0 ? null : count == 3 ? PersonRow.Team(true, false, 1).Everybody() : PersonRow.Team(count == 1, live, 1).Name(name);
            if (count == 2) player.Party.Name("晚起");
            string where = " (" + name + ", " + count + ", " + player.Tool + ", " + player.Reason + ")";
            PersonSay say = PickWords.Person(player, true);
            if (!say.Empty)
            {
                // Beside the tabs there is less room when they are wide.
                foreach (float most in new[] { 318f, 344f, 560f })
                {
                    // Only where there is more room somebody can be removed.
                    PersonPlan plan = Card(PickWords.Person(player, most > 500f), most, 2000f, live ? 1f : .703125f);
                    Check(plan.W <= 400.5f && plan.W <= most + .5f, "as wide as it may be" + where);
                    Within(plan, where + " " + most);
                }
                foreach (bool phone in new[] { false, true })
                    foreach (int slot in new[] { PickColumn.Credit, PickColumn.Star, PickColumn.Team })
                    {
                        PersonSay one = PickWords.About(player, slot).Person;
                        if (one.Empty || slot == PickColumn.Star && player.Tool == PickTool.None) continue;
                        PersonPlan plan = PersonCard.Tip(one, phone, 1f);
                        Check(plan.W <= (phone ? 480.5f : 430.5f) && plan.Buttons.Count == 0, "a tip is not too wide: " + plan.W + where);
                        Within(plan, where + " tip " + slot);
                    }
            }
            seen++;
        }
        Check(seen > 200, "all kinds: " + seen);
        PersonRow both = PersonRow.Team(true, false, 1).Name("早睡").Name(names[2] + names[2]);
        var two = new PersonSay();
        two.Rows.Add(both);
        string all = Words(PersonCard.Tip(two, false, 1f));
        Check(all.StartsWith("早睡|、|名字", StringComparison.Ordinal) && all.Contains("…") && all.EndsWith("|组队", StringComparison.Ordinal), "the long one is cut and the short one stays: " + all);
        two.Rows.Insert(0, PersonRow.Star(true, "手机端"));
        PersonPlan pair = PersonCard.Tip(two, true, 1f);
        Check(Words(pair).StartsWith("在用星枢|手机端|早睡", StringComparison.Ordinal) && pair.Part.Under.Count(mark => mark.Shape == StatsShape.Sign) == 2, "in a match a tap tells about both: " + Words(pair));
        Within(pair, " (both)");
        Check(Words(PersonCard.Tip(Only(PersonRow.Star(false, "手机端")), false, 1f)) == "用过星枢|没信号", "nobody says more than is known");
        Check(Words(PersonCard.Tip(Only(PersonRow.Alone()), false, 1f)) == "没发现组队", "on their own");
        Check(PersonRow.Team(false, true, 1).Label == "同星社" && PersonRow.Team(false, true, 1).Sign == StatsSign.Guess && PersonRow.Team(true, false, 1).Sign == StatsSign.Team, "a guild is no party");
        // On a phone it cannot be read anywhere else, so all of it is there as long as there is room.
        const string tale = "近一个月常玩三个角色，胜率都在六成以上，喜欢先去抢首领，再回头帮队友清小怪";
        PickPlayer told = Player();
        told.Tags.Add(new PickTag { Words = "插件", Say = tale });
        Check(Words(Card(PickWords.Person(told, false), 344f, 560f)).Replace("|", "").Contains(tale), "what a plugin says is cut: " + Words(Card(PickWords.Person(told, false), 344f, 560f)));
        // Above the button that confirms. What plugins say has to go first.
        PickPlayer much = Much();
        for (int i = 0; i < 6; i++) much.Tags.Add(new PickTag { Words = "插件" + i, Say = "一句很长很长的说明，一行写不下，要写成两行才行" });
        PersonSay full = PickWords.Person(much, false);
        float last = float.MaxValue;
        foreach (float room in new[] { 900f, 700f, 560f, 460f })
        {
            PersonPlan plan = Card(full, 344f, room);
            Check(plan.H <= room && plan.H <= last && plan.Buttons.Count == 3, "it fits: " + plan.H + " in " + room);
            Within(plan, " (" + room + ")");
            last = plan.H;
        }
        Check(Words(Card(full, 344f, 560f)).Contains(" 条"), "and one can see that there was more: " + Words(Card(full, 344f, 560f)));
        foreach (PersonDeed deed in new[] { PersonDeed.Like, PersonDeed.Block, PersonDeed.Free, PersonDeed.Report, PersonDeed.Remove })
        {
            var part = new StatsPart();
            PersonCard.Button(part, deed, 74f, 64f);
            var mesh = new PanelMesh();
            StatsDraw.Paint(mesh, part.Under, 1f, 1f);
            Check(part.Texts.Count == 1 && part.Texts[0].Words == PersonCard.Name(deed) && mesh.Vertices.Any(v => v.Color != StatsInk.Button) && mesh.Vertices.All(v => v.X >= -.1f && v.X <= 74.1f && v.Y >= -.1f && v.Y <= 46f || v.Color == StatsInk.Button), "a picture above its name: " + deed);
        }
    }

    private static PersonSay Only(PersonRow row)
    {
        var say = new PersonSay();
        say.Rows.Add(row);
        return say;
    }

    private static void Moves()
    {
        Check(PickMove.Left(0f, .34f) == 1f && PickMove.Left(-3f, .34f) == 1f && PickMove.Left(.34f, .34f) == 0f && PickMove.Left(9f, .34f) == 0f, "from there to here");
        float least = 1f, before = 1f;
        for (float t = 0f; t <= .34f; t += .01f)
        {
            float left = PickMove.Left(t, .34f);
            least = Math.Min(least, left);
            Check(Math.Abs(left - before) < .2f, "no jumps");
            before = left;
        }
        Check(least < 0f && least > -.12f, "a little too far, and back: " + least);
        float now = 0f;
        int frames = 0;
        while (now != -5f && frames++ < 200) now = PickMove.Near(now, -5f, 1f / 60f);
        Check(frames < 30, "gets there: " + frames);
        Check(PickMove.Near(3f, 3f, .016f) == 3f && PickMove.Near(0f, 100f, 1f) > 99f, "stays, and a long frame does not go past it");
        Check(PickMove.Pop(0f) == 1f && PickMove.Pop(PickMove.Popping) == 1f && PickMove.Pop(PickMove.Popping * .25f) > 1.1f, "pops and calms down");
    }

    private static void Visits()
    {
        var visit = new PickVisit();
        Check(!visit.There && !visit.Step(1f, false) && visit.Above == 0f && visit.Gone == 0f, "nothing yet");
        visit.Start(2f);
        Check(visit.There && visit.Above == 1f, "comes in from above");
        for (float t = 0f; t < 1f; t += .1f) Check(!visit.Step(.1f, false), "stays");
        Check(visit.Above == 0f && visit.Gone == 0f, "has arrived");
        for (float t = 0f; t < 30f; t += .1f) Check(!visit.Step(.1f, true), "waits for whoever reads it");
        int steps = 0;
        while (!visit.Step(.05f, false)) if (++steps > 100) break;
        Check(steps < 40 && !visit.There && visit.Gone == 0f, "and goes: " + steps);
        visit.Start(2f);
        visit.Leave();
        Check(visit.There && visit.Gone == 0f && visit.Above == 0f, "leaves at once when told to");
        visit.Step(.2f, true);
        Check(visit.Gone > 0f && visit.Gone < 1f, "on its way");
        visit.Start(2f);
        Check(visit.Gone == 0f && visit.There, "comes back");
        visit.End();
        Check(!visit.There, "gone without a word");
    }

    private static void WhoIsRemoved()
    {
        PickPlayer fine = Player(), low = Player(55), poor = Player(41), often = Player(90, 70.0), barred = Player(), listed = Player(), asking = Player(10), me = Player(10), unknown = Player(10);
        barred.Barred = listed.Blacklisted = asking.Asking = me.Me = true;
        unknown.Rated = false;
        Check(PickWords.Removed(fine, 0, false) == null, "nothing against them");
        Check(PickWords.Removed(low, 0, false) == "信誉 55 分", "below the score for red");
        Check(PickWords.Removed(low, 50, false) == null && PickWords.Removed(poor, 50, false) == "信誉 41 分", "a score of its own");
        Check(PickWords.Removed(Player(70), 80, false) == null, "whoever is not red stays");
        Check(PickWords.Removed(often, 50, false) == "拔线率 70%" && PickWords.Removed(barred, 50, false) == "被限制进车队", "other reasons do not depend on the score");
        foreach (PickPlayer player in new[] { low, poor, often, barred }) Check(PickWords.Removed(player, 0, true) == null, "a friend stays");
        Check(PickWords.Removed(listed, 50, true) == "你拉黑过这名玩家", "unless the player has blocked them");
        listed.Note = "经常拔线";
        Check(PickWords.Removed(listed, 50, true) == "你拉黑过这名玩家：经常拔线", "with the reason");
        foreach (PickPlayer player in new[] { asking, me, unknown }) Check(PickWords.Removed(player, 0, false) == null, "not as long as nothing is known, and never oneself");

        low.Parts = new PickParts { Base = 90, Quits = -40, Finished = 5 };
        Check(PickWords.Credit(low).Marks.Last() == "拔线 -40", "what has cost points: " + PickWords.Credit(low).Marks.Last());
        fine.Parts = new PickParts { Base = 90, Finished = 5 };
        Check(PickWords.Credit(fine).Marks.Count == 0, "nothing has");
        Check(PickWords.Signed(5) == "+5" && PickWords.Signed(-5) == "−5" && PickWords.Signed(0) == "0", "signs");
    }

    private static void Words()
    {
        Check(PickWords.Percent(62.4) == "62%" && PickWords.Percent(100.0) == "100%" && PickWords.Percent(-3.0) == "0%" && PickWords.Percent(240.0) == "100%", "rates");
        PickPlayer low = Player(41, 62.0, 40, "较差"), listed = Player(), often = Player(90, 70.0), me = Player(20, 80.0), bare = Player(41, 5.0, 40, "较差"), barred = Player();
        listed.Blacklisted = true;
        barred.Barred = true;
        me.Me = true;
        Check(!PickWords.Alarm(new[] { me, Player(), Player(), Player() }, out _, out _), "nothing to say");
        Check(PickWords.Alarm(new[] { me, low, Player(), Player() }, out string title, out string line) && title == "P2 信誉 41 分，拔线 62%" && line == "点 P2 旁边的红色标签，可以拉黑或反馈", "one: " + title);
        Check(PickWords.Alarm(new[] { me, Player(), bare }, out title, out _) && title == "P3 信誉 41 分，低于设定的 60 分", "only what speaks against them: " + title);
        Check(PickWords.Alarm(new[] { me, Player(), Player(), often }, out title, out _) && title == "P4 信誉 90 分，拔线 70%", "quits: " + title);
        Check(PickWords.Alarm(new[] { listed }, out title, out line) && title == "你拉黑过 P1" && line == "点 P1 旁边的红色标签，可以解除拉黑或反馈", "own list: " + title);
        Check(PickWords.Credit(listed).Marks[0] == "拉黑过", "on the own list");
        Check(PickWords.Alarm(new[] { me, barred }, out title, out _) && title == "P2 被限制进车队", "barred: " + title);
        Check(PickWords.Alarm(new[] { me, low, listed, often }, out title, out line) && title == "P2 低信誉，P3 已拉黑，P4 常拔线" && line.Contains("各自"), "several: " + title);
        PickPlayer good = Player(84, 2.0, 50, "良好");
        good.LeastScore = 85;
        Check(PickWords.Reason(good) == "低于85" && PickWords.Reason(low) == "低信誉", "a good score that is too low for one");
        Check(PickWords.Alarm(new[] { me, good }, out title, out _) && title == "P2 信誉 84 分，低于设定的 85 分", "says by how much: " + title);
        Check(PickWords.Alarm(new[] { me, good, bare }, out title, out _) && title == "P2 低于85，P3 低信誉", "the same words as on the tabs: " + title);
        Check(!PickWords.News("还有 12:03", "还有 9:59") && !PickWords.News("甲", "[color=#ff0000]甲[/color]") && !PickWords.News(null, ""), "nothing new");
        Check(PickWords.News("组队：甲、乙", "组队：甲、乙、丙") && PickWords.News("甲", "乙") && PickWords.News("甲乙", "甲"), "something new");
        Check(PickWords.Mail(new List<string> { "甲" }).Body == "甲" && PickWords.Mail(new List<string> { "甲", "乙" }).Body == "1. 甲\n2. 乙", "one or several messages");
        Check(PickWords.Credit(Player()).Marks.Count == 0, "the plain case");
        Check(PickWords.Credit(good).Alarm && PickWords.Credit(good).Marks.Single() == "低于 85 分" && PickWords.Credit(often).Marks.Single() == "拔线超过 30%", "why it is red if nothing else says so");
        PickPlayer few = Player();
        few.Observed = true;
        Check(PickWords.Credit(few).Marks.Single() == "局数少，观察期" && !PickWords.Credit(few).Alarm, "nothing against somebody new");
        few.Level = "观察期";
        Check(PickWords.Credit(few).Marks.Single() == "局数少", "the word beside the score has said the rest");
        List<string> lines = PersonCard.Wrap("一二三四五，六七八九十", 10f, 5f * 10f + 1f, 4);
        Check(lines.All(line => line[0] != '，') && string.Concat(lines) == "一二三四五，六七八九十", "a line does not start with a comma");
        var party = Player();
        for (int i = 0; i < 4; i++) party.Tags.Add(new PickTag { Words = "[b]牌" + i + "[/b]", Say = i == 0 ? null : "说" + i });
        Check(PickWords.Tag(party, PickColumn.FirstTag).Title == "牌0" && PickWords.Tag(party, PickColumn.FirstTag).Body.Length > 0, "a tag without a word of its own");
        Check(PickWords.Tag(party, PickColumn.SecondTag).Body == "牌1\n牌2\n牌3", "the rest of them");
        Check(PickWords.Tag(Player(), PickColumn.FirstTag).Title == null, "a tag that has just gone");
        Check(HeroPickDraw.Plain("[color=#fff]看[/color][这里] a[b]c[/b]") == "看[这里] ac", "only markup is taken away");
        Check(PickWords.Map("森秋幻境", "合作挑战练习", "普通").Body == "森秋幻境，合作挑战练习，普通" && PickWords.Map("森秋幻境", "", "").Body == "森秋幻境", "map");
    }
}
