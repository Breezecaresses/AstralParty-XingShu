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
                player.Party = with == 0 ? "单排" : with == 1 ? "可能组队A" : "同星社";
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
                    // The star and the chip are fastened to the tab.
                    bool fastened = slot == PickColumn.Credit && (other == PickColumn.Star || other == PickColumn.Chip) || slot == PickColumn.Star && other == PickColumn.Ribbon;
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

    // Its star lies on the corner of the tab, and one can still read how often somebody gives up.
    private static bool Clear(PickPiece tab, PickPiece star)
    {
        StatsText rate = tab.Part.Texts.Last(text => text.Words.EndsWith("%"));
        float half = HeroPickDraw.Measure(rate.Words, true, rate.Size) * .5f, x = tab.Box.X + rate.X, y = tab.Box.Y + rate.Middle, high = rate.Size * .37f;
        float dx = Math.Max(0f, x - half - (star.Box.X + star.Box.W * .5f)), dy = Math.Max(0f, star.Box.Y + star.Box.H * .5f - y - high);
        return dx * dx + dy * dy >= star.Box.W * star.Box.W * .25f - 6f;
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
        full.Party = "可能组队";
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
            Check((float)field.GetValue(hand) >= (float)field.GetValue(desk), "nothing is smaller for a finger: " + field.Name);
        var plan = new PickColumn();
        foreach (PickPlayer player in Everybody())
        foreach (PickRoom room in Rooms())
        {
            if (!room.Phone) continue;
            plan.Lay(player, room);
            if (!plan.Pieces[PickColumn.Star].Part.Empty && player.Rated && !player.Asking) Check(Clear(plan.Pieces[PickColumn.Credit], plan.Pieces[PickColumn.Star]), "the star is clear of the rate: " + player.Level + " " + player.QuitRate);
            for (int slot = 0; slot < PickColumn.Slots; slot++)
            {
                PickPiece piece = plan.Pieces[slot];
                // The star on a tab only belongs to it: a tap on either opens the same.
                if (piece.Part.Empty || slot == PickColumn.Star && player.Rated) continue;
                Check(piece.Reach.W >= 50f && piece.Reach.H >= 44f, "a finger can hit slot " + slot + ": " + piece.Reach.W + "x" + piece.Reach.H);
                foreach (StatsText text in piece.Part.Texts) Check(text.Digits || text.Size >= 21.9f, "and it can be read: " + text.Words + " " + text.Size);
            }
        }
    }

    // What a tap on a phone opens has all of it at once.
    private static void Notes()
    {
        PickPlayer low = Player(41, 62.0, 40, "较差");
        low.Tool = PickTool.Other;
        low.ToolName = "疑似其他工具";
        low.ToolSay = "战绩里带着别的标记";
        low.Tags.Add(new PickTag { Words = "[color=#ff0000]胜率 62%[/color]" });
        low.Tags.Add(new PickTag { Words = "常玩\n三个角色", Say = "近一个月\r\n" });
        PickNote note = PickWords.Note(low, "第 2 位", new PickSay { Title = "组队" }, "移出、");
        Check(string.Join("|", note.Parts.Select(part => part.Title).ToArray()) == "信誉 41 分，较差|组队|疑似其他工具|其他插件的信息", "all of it");
        Check(note.Parts[3].Body == "胜率 62%\n常玩 三个角色：近一个月" && note.Place == "第 2 位", "what plugins say is one part: " + note.Parts[3].Body);
        Check(note.Button == "移出、点赞、拉黑、反馈" && note.Parts[0].Small == null, "what the page can do is on the button only");
        string key = note.Key;
        // Too much for the screen: the lines of the plugins first, and one can see that there were more.
        low.Tags.Add(new PickTag { Words = "丙" });
        note = PickWords.Note(low, null, new PickSay { Title = "可能组队", Body = "乙", Small = "推测依据" }, null);
        Check(note.Shorten() && note.Parts[3].Body == "胜率 62%\n常玩 三个角色：近一个月\n还有 1 条", "the last one: " + note.Parts[3].Body);
        Check(note.Shorten() && note.Parts[3].Body == "胜率 62%\n还有 2 条", "and the next: " + note.Parts[3].Body);
        int left = 0;
        while (note.Shorten()) left++;
        Check(left == note.Parts.Count(part => part.Title == "可能组队" || part.Title == "疑似其他工具") && note.Parts.Count == 4 && note.Parts.All(part => part.Small == null && part.Body != null), "then the reasons, and everything else stays: " + left);
        low.Tags.RemoveAt(2);
        low.Score = 40;
        Check(PickWords.Note(low, "第 2 位", null).Key != key, "tells when it has to be written again");
        low.Blacklisted = true;
        Check(PickWords.Note(low, null, null).Button == "解除拉黑、反馈", "the way back");
        PickPlayer asking = Player();
        asking.Asking = true;
        note = PickWords.Note(asking, null, null);
        Check(note.Parts.Count == 1 && note.Parts[0].Body == "正在查询" && note.Button != null, "while it is being asked for");
        PickPlayer me = Player();
        me.Me = true;
        Check(PickWords.Note(me, null, null).Button == null && PickWords.Note(me, null, null).Parts[0].Small == "这是你自己的信誉", "nothing to do about oneself");
        me.Rated = false;
        Check(PickWords.Note(me, null, null).Parts.Count == 0, "nothing at all, and nothing opens");
        Check(PickWords.MailNote(new List<string> { "甲", "乙" }).Parts[0].Body == "1. 甲\n2. 乙" && PickWords.MailNote(new List<string> { "甲" }).Parts[0].Small == null, "the messages, and nothing about a click");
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
        Check(PickWords.Credit(low).Body.EndsWith("扣分：拔线 −40", StringComparison.Ordinal), "what has cost points: " + PickWords.Credit(low).Body);
        fine.Parts = new PickParts { Base = 90, Finished = 5 };
        Check(!PickWords.Credit(fine).Body.Contains("扣分"), "nothing has");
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
        Check(PickWords.Credit(listed).Small.Contains("解除拉黑") && !PickWords.Credit(low).Small.Contains("解除"), "the way back");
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
        PickSay say = PickWords.Credit(low);
        Check(say.Title == "信誉 41 分，较差" && say.Body.Contains("低于设定的 60 分") && say.Body.Contains("拔线率 62%，超过设定的 30%") && say.Body.Contains("记录了 40 局"), "all reasons: " + say.Body);
        Check(PickWords.Credit(me).Small == "这是你自己的信誉" && !PickWords.Credit(me).Body.Contains("低于"), "nothing against oneself");
        Check(PickWords.Credit(Player()).Body == "记录了 60 局，拔线率 4%", "the plain case");
        var party = Player();
        party.Party = "可能组队B";
        party.With.Add(3);
        party.PartySay = "和 早睡 可能组队\n在同一个星社";
        Check(party.PartyName == "可能组队" && PickWords.Party(party).Body == "和 早睡 可能组队" && PickWords.Party(party).Small == "在同一个星社", "the reason on its own line");
        party.With.Clear();
        Check(party.PartyName == "可能组队B", "the letter stays when nobody else can be shown");
        foreach (PickTool tool in new[] { PickTool.Live, PickTool.Used, PickTool.Other })
        {
            party.Tool = tool;
            party.ToolName = "疑似其他工具";
            Check(!string.IsNullOrEmpty(PickWords.Tool(party).Title) && (PickWords.Tool(party).Small != null) == (tool != PickTool.Live), "whatever is not sure says so");
        }
        for (int i = 0; i < 4; i++) party.Tags.Add(new PickTag { Words = "[b]牌" + i + "[/b]", Say = i == 0 ? null : "说" + i });
        Check(PickWords.Tag(party, PickColumn.FirstTag).Title == "牌0" && PickWords.Tag(party, PickColumn.FirstTag).Body.Length > 0, "a tag without a word of its own");
        Check(PickWords.Tag(party, PickColumn.SecondTag).Body == "牌1\n牌2\n牌3", "the rest of them");
        Check(PickWords.Tag(Player(), PickColumn.FirstTag).Title == null, "a tag that has just gone");
        Check(HeroPickDraw.Plain("[color=#fff]看[/color][这里] a[b]c[/b]") == "看[这里] ac", "only markup is taken away");
        Check(PickWords.Map("森秋幻境", "合作挑战练习", "普通").Body == "森秋幻境，合作挑战练习，普通" && PickWords.Map("森秋幻境", "", "").Body == "森秋幻境", "map");
    }
}
