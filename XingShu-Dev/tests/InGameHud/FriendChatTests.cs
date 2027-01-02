using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using XingShuRuntime.Utilities;

// Standalone: what may be sent, who stands where in the list, what counts as new, how the player gets back to
// what they were typing, and that nothing on the page lies outside or on something else.
internal static class FriendChatTests
{
    private static int _checks;
    private static readonly List<string> Failed = new List<string>();

    private static void Check(bool result, string message)
    {
        _checks++;
        if (!result) Failed.Add(message);
    }

    private static void Same(object found, object wanted, string message) => Check(Equals(found, wanted), message + ": \"" + found + "\" instead of \"" + wanted + "\"");

    public static void Main()
    {
        Sends();
        Friends();
        Times();
        Wraps();
        News();
        Returns();
        Lists();
        Hushes();
        Pages();
        Scrolls();
        Talks();
        Notes();
        Marks();
        Logs();
        Matches();
        Words();
        Lines();
        // The same thing goes wrong at many sizes: the first of each is enough.
        if (Failed.Count > 0)
            throw new Exception(Failed.Count + " of " + _checks + " failed:\n" + string.Join("\n",
                Failed.GroupBy(f => Regex.Replace(f, "[0-9.]+", "#")).Select(g => g.First() + (g.Count() > 1 ? " (and " + (g.Count() - 1) + " more)" : ""))));
        Console.WriteLine("PASS: " + _checks + " friend chat checks");
    }

    private static void Sends()
    {
        Same(FriendChatRules.Clean("来不来\U0001F600？", 100), "来不来？", "emoji do not get through the chat of the game");
        Same(FriendChatRules.Clean("一\r\n二\t三", 100), "一  二 三", "a pasted text is one line");
        Same(FriendChatRules.Clean(new string('长', 140), 100).Length, 100, "as long as the game allows");
        Same(FriendChatRules.Clean(null, 100), "", "nothing typed");
        Check(!FriendChatRules.CanSend("   ") && !FriendChatRules.CanSend("") && FriendChatRules.CanSend(" 好 "), "blanks alone are no message");
        Same(FriendChatRules.Expression(30204), "[e:30204]", "an expression as the game sends it");
    }

    private static ChatFriend Friend(long id, string name, bool online, string note = "") => new ChatFriend { Id = id, Name = name, Online = online, Note = note };

    private static void Friends()
    {
        var all = new List<ChatFriend> { Friend(1, "甲", false), Friend(2, "乙", true), Friend(3, "丙", false), Friend(4, "Ding", true, "小丁") };
        FriendChatRules.Sort(all);
        Same(string.Join(",", all.Select(f => f.Id)), "2,4,1,3", "who is here first, apart from that as before");
        Same(all[1].Shown, "小丁", "the note of the player");
        Check(FriendChatRules.Matches(all[1], " din ") && FriendChatRules.Matches(all[1], "丁") && !FriendChatRules.Matches(all[0], "丁"), "found by name and by note");
        Check(FriendChatRules.Matches(all[0], "") && FriendChatRules.Matches(all[0], null), "without a word everybody");
        ChatFriend one = all[0];
        Same(FriendChatRules.State(one), "在线", "here");
        one.Busy = true;
        Same(FriendChatRules.State(one), "对局中", "in a match");
        one.Online = false;
        foreach (KeyValuePair<long, string> wanted in new Dictionary<long, string>
            { { 0, "离线" }, { 20, "1 分钟前在线" }, { 3599, "59 分钟前在线" }, { 3600, "1 小时前在线" }, { 86399, "23 小时前在线" }, { 200000, "2 天前在线" } })
        {
            one.Away = wanted.Key;
            Same(FriendChatRules.State(one), wanted.Value, "last here");
        }
    }

    private static void Times()
    {
        var today = new DateTime(2027, 1, 2, 4, 0, 0);
        Same(FriendChatRules.Time("2027-01-02 03:11", today), "今天 03:11", "a message of today");
        Same(FriendChatRules.Time("01/02/2027 03:11", today), "今天 03:11", "as the English game writes it");
        Same(FriendChatRules.Time("2027-01-01 23:59", today), "2027-01-01 23:59", "a message of yesterday");
        Same(FriendChatRules.Time("?", today), "?", "what cannot be read stays as it is");
        Check(FriendChatRules.Apart(null, "2027-01-02 03:11"), "the first one has its time");
        Check(!FriendChatRules.Apart("2027-01-02 03:11", "2027-01-02 03:15"), "four minutes are one talk");
        Check(FriendChatRules.Apart("2027-01-02 03:11", "2027-01-02 03:16"), "five minutes are not");
        Check(!FriendChatRules.Apart("2027-01-02 03:11", ""), "without a time there is nothing to say");
    }

    private static float Wide(char letter) => letter >= 0x2E80 ? 20f : 10f;

    private static void Wraps()
    {
        var into = new List<string>();
        Lines("一二三四五六七", 60f, "一二三|四五六|七");
        Lines("一二三，四五", 60f, "一二|三，四|五");
        Lines("ab cdef gh", 60f, "ab|cdef|gh");
        Lines("abcdefghij", 60f, "abcdef|ghij");
        Lines("一\n二", 60f, "一|二");
        Lines("", 60f, "");
        foreach (string text in new[] { "打完这把就来，你们先开一局等我！！！", "gg wp, see you tomorrow evening at 8", "啊啊啊啊啊啊啊啊abc啊啊啊 def啊", "，，，，，，，，，，" })
            for (float most = 40f; most < 400f; most += 13f)
            {
                FriendChatRules.Wrap(text, most, Wide, into);
                Same(string.Concat(into).Replace(" ", ""), text.Replace(" ", ""), "no letter is lost at " + most);
                foreach (string line in into) Check(line.Sum(Wide) <= most + .01f, "a line is as wide as its room at " + most + ": " + line);
            }

        void Lines(string text, float most, string wanted)
        {
            FriendChatRules.Wrap(text, most, Wide, into);
            Same(string.Join("|", into), wanted, "the lines of " + text);
        }
    }

    private static void News()
    {
        var news = new FriendChatNews();
        Check(!news.Look(1, 3, 100, true, false), "what was unread before the match is no news");
        Check(!news.Look(2, 5, 90, false, false), "neither is what was read");
        news.Begun();
        Same(news.All, 1, "but it is unread");
        Same(news.First, 1L, "and comes first");
        Check(news.Look(2, 6, 110, true, false), "a new message");
        Check(news.Look(2, 8, 111, true, false), "two more");
        Check(!news.Look(2, 8, 111, true, false), "nothing since");
        Same(news.Of(2), 3, "three of them");
        Same(news.All, 4, "four in all");
        Same(news.First, 2L, "who has written last");
        Check(!news.Look(1, 4, 120, true, true), "one reads along");
        Same(news.Of(1), 0, "so it is read");
        news.Read(2);
        Same(news.All, 0, "all read");
        Same(news.First, 0L, "nobody waits");
        Check(!news.Look(2, 8, 111, false, false), "and it stays read");
        Check(news.Look(9, 1, 130, true, false), "somebody who has never written before");
        Same(news.First, 9L, "is the one to go to");
        news.Look(2, 9, 90, false, false);
        Same(news.Of(2), 0, "an own message is not unread");
        Same(FriendChatNews.Number(99) + FriendChatNews.Number(100), "9999+", "no more than two digits");
        news.Forget();
        Same(news.All, 0, "another match");
    }

    private static void Returns()
    {
        var desk = new FriendChatDesk();
        desk.Opened();
        Check(!desk.Page, "the menu opens with its own buttons");
        desk.Page = true;
        desk.Choose(7);
        desk.Closed(false);
        Check(desk.Away && desk.Writing && !desk.Page, "the game has taken the player away");
        desk.Opened();
        Check(desk.Page && desk.With == 7 && desk.Writing && !desk.Away, "and the menu leads back to the same friend");
        desk.Closed(true);
        Check(!desk.Away && !desk.Writing, "who has closed it is through with it");
        desk.Opened();
        Check(!desk.Page && desk.With == 7, "the menu again, the friend is not forgotten");
        desk.Closed(false);
        Check(!desk.Away, "taken away from the buttons of the menu there is nothing to go back to");
        desk.All = true;
        desk.Lead(9, false);
        desk.Opened();
        Check(desk.Page && desk.With == 9 && !desk.All && !desk.Writing, "from the board straight to who has written");
        desk.Closed(true);
        desk.Lead(9, true);
        desk.Opened();
        Check(desk.Page && desk.With == 9 && desk.Writing, "and to what is not finished yet");
        desk.Closed(true);
        desk.Lead(FriendChatDesk.Here, true);
        desk.Opened();
        Check(desk.Page && desk.Match && desk.Writing && desk.With == 9, "to this match, and the friend is not forgotten");
        desk.Enter(false);
        Check(!desk.Match, "a friend has written");
        desk.Enter(true);
        Check(desk.Page && desk.Match, "and back to this match");
        desk.Forget();
        Check(!desk.Page && desk.With == 0 && desk.Match, "another match");
    }

    private static void Lists()
    {
        var desk = new FriendChatDesk();
        Arranged("1,2,3", 1, 2, 3);
        Arranged("1,2,3", 3, 1, 2);
        Arranged("5,4,1,2,3", 5, 4, 3, 1, 2);
        Arranged("5,4,2,3", 5, 4, 3, 2);
        desk.Opened();
        Arranged("3,2", 3, 2);

        void Arranged(string wanted, params long[] ids)
        {
            desk.Arrange(ids.ToList());
            Same(string.Join(",", desk.Order), wanted, "nobody jumps in the list");
        }
    }

    private static void Hushes()
    {
        var hush = new FriendChatHush();
        Check(!hush.On(5f, true), "not before anything has happened");
        hush.Begin(10f);
        Check(hush.On(10f, true) && hush.On(10.2f, false) && hush.On(10.3f, true), "quiet at first, whatever is pressed");
        Check(hush.On(10.6f, true), "as long as they go on typing");
        Check(!hush.On(10.7f, false), "until they let go");
        Check(!hush.On(10.8f, true), "and then the keys belong to the game");
        hush.Begin(20f);
        Check(hush.On(21.4f, true) && !hush.On(21.5f, true), "never for long");
        // Android ThinkingClock.RealSeconds() returns UTC seconds (~6.39e10); double keeps sub-second precision.
        const double epoch = 63900000000.0;
        hush.Begin(epoch);
        Check(hush.On(epoch + .2, false) && hush.On(epoch + .6, true) && !hush.On(epoch + .7, false), "double precision at UTC epoch scale");
    }

    // ── The page ──

    private static void Inside(PanelBox part, PanelBox whole, string what) =>
        Check(part.X >= whole.X - .01f && part.Y >= whole.Y - .01f && part.Right <= whole.Right + .01f && part.Bottom <= whole.Bottom + .01f, what);

    private static void Pages()
    {
        foreach (bool phone in new[] { false, true })
            foreach (float width in phone ? new[] { 1920f, 2160f, 2340f, 2400f, 2520f } : new[] { 1440f, 1680f, 1728f, 1920f, 2560f, 3840f })
                foreach (float high in new[] { 1080f, 1200f })
                    foreach (float keys in phone ? new[] { 0f, 430f, 560f, 700f } : new[] { 0f })
                        foreach (bool all in new[] { false, true })
                        {
                            ChatSize size = ChatSize.Of(phone);
                            float notch = phone ? 60f : 0f, right = width - notch - (phone ? 174f : 233f);
                            ChatPlan plan = ChatPlan.Make(size, width, high, notch, right, keys, all);
                            string at = " at " + width + " × " + high + (phone ? " on a phone, keyboard " + keys : "");
                            Inside(plan.Sheet, new PanelBox(notch, 0f, (keys > 0f ? width - notch : right) - notch, high - keys), "the sheet stays clear of the others" + at);
                            var sheet = new PanelBox(0f, 0f, plan.Sheet.W, plan.Sheet.H);
                            var parts = new Dictionary<string, PanelBox> { { "people", plan.People }, { "talk", plan.Talk }, { "box", plan.Box }, { "send", plan.Send } };
                            if (all) parts.Add("find", plan.Find);
                            if (!plan.Short)
                            {
                                parts.Add("menu", plan.MenuTab);
                                parts.Add("match", plan.MatchTab);
                                parts.Add("chat", plan.ChatTab);
                                parts.Add("status", plan.Status);
                                parts.Add("recent", plan.Recent);
                                parts.Add("everyone", plan.Everyone);
                                parts.Add("pack", plan.Pack);
                                Inside(plan.PackGrid, plan.Pack, "the expressions in their frame" + at);
                                Inside(plan.PackStrip, plan.Pack, "the packs in their frame" + at);
                                Inside(plan.Pin, plan.Pack, "the pin in its frame" + at);
                                Check(!plan.PackGrid.Meets(plan.PackStrip) && !plan.PackGrid.Meets(plan.Pin), "the parts of the frame" + at);
                                Check(plan.Cell >= 100f, "an expression is large enough to be known, " + plan.Cell + at);
                                // Above the buttons of the menu: clear of the players below and of the buttons in the middle.
                                Check(plan.Columns == (width >= 1900f ? 4 : plan.Columns), "four in a row" + at);
                            }
                            foreach (KeyValuePair<string, PanelBox> part in parts)
                            {
                                Check(part.Value.W > 40f && part.Value.H > 40f, part.Key + " has room" + at + ": " + part.Value.W + " × " + part.Value.H);
                                Inside(part.Value, sheet, part.Key + " lies in the sheet" + at);
                                foreach (KeyValuePair<string, PanelBox> other in parts)
                                    if (string.CompareOrdinal(part.Key, other.Key) < 0) Check(!part.Value.Meets(other.Value), part.Key + " does not lie on " + other.Key + at);
                            }
                            Check(plan.Talk.W >= 330f, "room to read, " + plan.Talk.W + at);
                            if (keys == 0f) Check(plan.People.H >= 4f * size.RowStep, "at least four friends" + at);
                            Check(plan.Same(ChatPlan.Make(size, width, high, notch, right, keys, all)), "the same again" + at);
                            if (plan.Short) Check(plan.People.H >= 1.5f * size.RowStep, "somebody is to be seen above the keyboard, " + plan.People.H + at);
                            Check(!plan.Same(ChatPlan.Make(size, width, high, notch, right, keys, !all)), "the box to search in changes it" + at);
                        }
        ChatPlan desk = ChatPlan.Make(ChatSize.Desk, 1920f, 1080f, 0f, 1687f, 0f, false);
        Same(desk.Sheet.X + "/" + desk.Sheet.Y + "/" + desk.Sheet.W + "/" + desk.Sheet.H, "28/146/1635/856", "as it was chosen");
    }

    private static void Scrolls()
    {
        var glide = new ChatGlide();
        glide.Measure(1000f, 400f, true);
        Same(glide.At, 600f, "a conversation begins at its end");
        glide.Measure(1100f, 400f, true);
        Same(glide.At, 700f, "and goes on there");
        glide.Wheel(-200f);
        glide.Measure(1200f, 400f, true);
        Same(glide.At, 500f, "but not under the eyes of somebody who reads further up");
        glide.Wheel(-9999f);
        Same(glide.At, 0f, "no further than its beginning");
        glide.Hold(100f, 0f);
        glide.Drag(95f, .02f);
        Check(glide.Tap, "a finger is never quite still");
        glide.Drag(40f, .04f);
        Check(!glide.Tap && glide.At == 60f, "pulled up with the finger");
        glide.Let(.05f);
        float before = glide.At;
        glide.Pass(.05f);
        Check(glide.At > before, "it runs on");
        for (int i = 0; i < 400; i++) glide.Pass(.02f);
        before = glide.At;
        glide.Pass(.1f);
        Same(glide.At, before, "and comes to rest");
        glide.Hold(100f, 10f);
        glide.Drag(50f, 10.01f);
        glide.Let(10.5f);
        before = glide.At;
        glide.Pass(.1f);
        Same(glide.At, before, "a finger that rested does not throw it");
        glide.To(0f);
        glide.Show(450f, 510f, 400f);
        Same(glide.At, 110f, "just so far that it is seen");
        glide.Show(200f, 260f, 400f);
        Same(glide.At, 110f, "no need to move");
        glide.Measure(100f, 400f, false);
        Same(glide.At, 0f, "a short one does not move");
        // Epoch-scale double timestamps keep fling velocity accurate on Android UTC clock.
        glide.Measure(1000f, 400f, false);
        const double epoch = 63900000000.0;
        glide.Hold(100f, epoch);
        glide.Drag(40f, epoch + .04);
        glide.Let(epoch + .05);
        before = glide.At;
        glide.Pass(.05f);
        Check(glide.At > before, "double epoch fling runs on");
    }

    private static void Talks()
    {
        var today = new DateTime(2027, 1, 2);
        var lines = new List<ChatLine>
        {
            new ChatLine { Text = "在吗", Time = "2027-01-02 03:00" }, new ChatLine { Text = new string('长', 100), Time = "2027-01-02 03:01", Mine = true },
            new ChatLine { Expression = 30204, Text = "30204", Time = "2027-01-02 03:20" }, new ChatLine { Text = "", Time = "2027-01-02 03:20" },
            new ChatLine { Text = "a", Time = "2027-01-02 03:21", Mine = true }
        };
        foreach (ChatSize size in new[] { ChatSize.Desk, ChatSize.Phone })
            foreach (float width in new[] { 330f, 470f, 760f, 1500f })
            {
                var pieces = new List<ChatPiece>();
                float high = ChatTalkLayout.Lay(lines, size, width, today, letter => letter >= 0x2E80 ? size.Words : size.Words * .55f, pieces), y = 0f;
                string at = " at " + width;
                Same(pieces.Count, lines.Count, "every message" + at);
                Same(string.Join("|", pieces.Select(p => p.Time)), "今天 03:00||今天 03:20||", "the time only where there was a pause" + at);
                foreach (ChatPiece piece in pieces)
                {
                    Check(piece.Y >= y, "one below the other" + at);
                    y = piece.Bottom;
                    var whole = new PanelBox(0f, 0f, width, piece.High);
                    Inside(piece.Head, whole, "the head" + at);
                    Inside(piece.Bubble, whole, "the message" + at);
                    Check(!piece.Head.Meets(piece.Bubble), "the message beside the head" + at);
                    Check(piece.Mine == piece.Head.X > piece.Bubble.X, "the own ones at the right" + at);
                    if (piece.Time.Length > 0) Check(Math.Min(piece.Head.Y, piece.Bubble.Y) >= size.Say * 1.5f, "the time above it" + at);
                }
                Check(high >= y, "all of it" + at);
                Same(ChatTalkLayout.First(pieces, 0f), 0, "the first one" + at);
                Same(ChatTalkLayout.First(pieces, pieces[2].Y + 1f), 2, "the one that is cut" + at);
                Same(ChatTalkLayout.First(pieces, high + 1f), pieces.Count, "beyond the last one" + at);
            }
        Same(ChatTalkLayout.Lay(new List<ChatLine>(), ChatSize.Desk, 500f, today, Wide, new List<ChatPiece>()), 0f, "nothing said yet");
    }

    private static string Said(List<MatchRun> runs) => string.Join("|", runs.Select(r => (r.Marked ? "*" : "") + r.Text));

    private static void Marks()
    {
        Same(Said(MatchChatRules.Read("集火[color=#FF0000]家禽服务员(2)[/color]")), "集火|*家禽服务员(2)", "whom it is about");
        Same(Said(MatchChatRules.Read("[color=#FF0000][b]甲[/b][color=#00FF00]乙[/color][/color] 打得\n不错")), "*甲|*乙|打得 不错".Replace("|*乙", "乙"), "a name with a color inside");
        Same(Said(MatchChatRules.Read("<color=#FFF>OK</color>")), "OK", "the other way to write it");
        Same(Said(MatchChatRules.Read("[好的] [/color]")), "[好的]", "what is no tag stays");
        Same(Said(MatchChatRules.Read(null)), "", "nothing");
        Same(MatchChatRules.Sign(3, "3,40003,12"), MatchSign.Fight, "a mark on a tile");
        Same(MatchChatRules.Sign(10, "10,77,40005"), MatchSign.Heal, "a mark on a player");
        Same(MatchChatRules.Sign(10, "10"), MatchSign.Look, "a broken one");
        Same(MatchChatRules.Sign(1, null), MatchSign.None, "a sentence has none");
        Check(MatchChatRules.Together(23001) && MatchChatRules.Together(21003) && !MatchChatRules.Together(21016) && !MatchChatRules.Together(10001), "what one says to play together");
    }

    private static MatchWord Word(long who, string text, int round = 1, bool typed = false, string id = "")
    {
        var word = new MatchWord { Who = who, Round = round, Typed = typed, Id = id, Mine = who == 1 };
        word.Runs.Add(new MatchRun { Text = text });
        return word;
    }

    private static void Logs()
    {
        var log = new MatchChatLog();
        for (int i = 0; i < 3; i++) log.Add(Word(2, "集火"));
        Check(log.All.Count == 1 && log.All[0].Count == 3 && log.Ready == 3, "the same three times in a row is one line");
        log.Add(Word(3, "集火"));
        log.Add(Word(2, "集火"));
        log.Add(Word(2, "集火", 2));
        Same(log.All.Count, 4, "of somebody else, or in another round, it is not");
        log.Add(Word(2, "好", 2, true));
        log.Add(Word(2, "好", 2, true));
        Check(log.All.Count == 6 && log.Typed.Count == 2, "what is typed stands for itself");
        log.Add(Word(1, "来", 2, true, "a-1"));
        int version = log.Version;
        log.Mark("a-1", false);
        Check(!log.Typed[2].Failed && log.Version == version, "it got there, and nothing changes");
        log.Add(Word(1, "来", 2, true, "a-2"));
        version = log.Version;
        log.Mark("a-2", true);
        log.Mark("", true);
        log.Mark("unknown", true);
        Check(log.Typed[3].Failed && !log.Typed[2].Failed && log.Version == version + 1, "it did not get there");
        log.Mark("a-2", false);
        Check(!log.Typed[3].Failed && log.Version == version + 2, "or it did after all, which one learns later");
        for (int i = 0; i < 500; i++) log.Add(Word(2 + i % 2, "快点行动啊~", 3));
        Check(log.Typed.Count == 4 && log.All.Count == MatchChatLog.Most + 4, "sentences push nothing out that was typed");
        for (int i = 0; i < 300; i++) log.Add(Word(2, "字" + i, 3, true));
        Check(log.Typed.Count == MatchChatLog.Most && log.Typed[0].Runs[0].Text == "字100" && log.All.Count == 2 * MatchChatLog.Most, "and there is an end to that as well");
        log.Clear();
        Check(log.All.Count == 0 && log.Typed.Count == 0 && log.Ready == 0, "another match");
    }

    private static void Matches()
    {
        foreach (bool phone in new[] { false, true })
            foreach (float width in phone ? new[] { 1920f, 2160f, 2400f, 2520f } : new[] { 1440f, 1680f, 1728f, 1920f, 2560f, 3840f })
                foreach (float high in new[] { 1080f, 1200f })
                    foreach (float keys in phone ? new[] { 0f, 430f, 560f, 700f } : new[] { 0f })
                        foreach (int may in new[] { 0, 1, 2 })
                        {
                            ChatSize size = ChatSize.Of(phone);
                            float notch = phone ? 60f : 0f, right = width - notch - (phone ? 174f : 233f);
                            ChatPlan sheet = ChatPlan.Make(size, width, high, notch, right, keys, false);
                            MatchPlan plan = MatchPlan.Make(sheet, size, may > 0, may > 1);
                            string at = " at " + width + " × " + high + (phone ? " on a phone, keyboard " + keys : "") + ", may " + may;
                            var parts = new Dictionary<string, PanelBox> { { "people", plan.People }, { "talk", plan.Talk } };
                            if (may > 1)
                            {
                                parts.Add("bar", plan.Bar);
                                parts.Add("box", plan.Box);
                                parts.Add("send", plan.Send);
                            }
                            else Check(plan.Box.W == 0f && plan.Bar.W == 0f, "no box without typing" + at);
                            Same(plan.HasPack, may > 0 && keys == 0f, "the sentences" + at);
                            if (plan.HasPack)
                            {
                                parts.Add("pack", plan.Pack);
                                Inside(plan.List, plan.Pack, "the sentences in their frame" + at);
                                Inside(plan.Words, plan.Pack, "the switch in the frame" + at);
                                Inside(plan.Faces, plan.Pack, "the other half of it" + at);
                                Check(!plan.Words.Meets(plan.Faces) && !plan.List.Meets(plan.Words), "the parts of the frame" + at);
                                Check(plan.Cell >= 100f, "an expression is large enough, " + plan.Cell + at);
                            }
                            foreach (KeyValuePair<string, PanelBox> part in parts)
                            {
                                Check(part.Value.W > 40f && part.Value.H > 30f, part.Key + " has room" + at + ": " + part.Value.W + " × " + part.Value.H);
                                Inside(part.Value, sheet.Body, part.Key + " lies on the card" + at);
                                foreach (KeyValuePair<string, PanelBox> other in parts)
                                    if (string.CompareOrdinal(part.Key, other.Key) < 0) Check(!part.Value.Meets(other.Value), part.Key + " does not lie on " + other.Key + at);
                            }
                            Check(plan.Talk.W >= 330f, "room to read, " + plan.Talk.W + at);
                            if (keys == 0f)
                                for (int i = 0; i < 4; i++) Inside(plan.Person(size, i), plan.People, "four players" + at);
                            else Check(plan.Talk.H >= size.Line * 2f, "the last message above the keyboard, " + plan.Talk.H + at);
                        }
        var says = new List<MatchSay>
        {
            new MatchSay { Id = 1, Text = "好", Group = MatchGroup.Everyday }, new MatchSay { Id = 2, Text = "集火", Group = MatchGroup.Team }, new MatchSay { Id = 3, Text = "奶", Group = MatchGroup.Team },
            new MatchSay { Id = 4, Text = "来", Group = MatchGroup.Team }
        };
        var cells = new List<MatchCell>();
        float all = MatchSayLayout.Lay(says, ChatSize.Desk, 440f, cells);
        Same(string.Join("|", cells.Select(c => c.Id == 0 ? c.Text : c.Id.ToString())), "配合|2|3|4|日常|1", "in their groups");
        for (int i = 0; i < cells.Count; i++)
        {
            Inside(cells[i].Box, new PanelBox(0f, 0f, 440f, all), "a sentence");
            Same(MatchSayLayout.At(cells, cells[i].Box.MiddleX, cells[i].Box.MiddleY), cells[i].Id == 0 ? -1 : i, "what lies there");
            for (int k = 0; k < i; k++) Check(!cells[i].Box.Meets(cells[k].Box), "one beside the other");
        }
        // A match against each other has nothing to say together.
        says.RemoveAll(s => s.Group == MatchGroup.Team);
        MatchSayLayout.Lay(says, ChatSize.Desk, 440f, cells);
        Same(cells.Count, 2, "a group of nothing is not there");
        Same(MatchSayLayout.Lay(new List<MatchSay>(), ChatSize.Desk, 440f, cells), 0f, "nothing at all");
    }

    private static void Words()
    {
        var mark = Word(2, "集火");
        mark.Runs.Add(new MatchRun { Text = "家禽服务员(2)", Marked = true });
        mark.Sign = MatchSign.Fight;
        mark.Count = 12;
        var lost = Word(1, new string('长', MatchLine.Limit), 2, true);
        lost.Failed = true;
        var words = new List<MatchWord> { mark, Word(3, "OK"), Word(2, new string('字', MatchLine.Limit), 2, true), lost, new MatchWord { Who = 1, Mine = true, Expression = 5, Count = 3, Round = 2 } };
        foreach (ChatSize size in new[] { ChatSize.Desk, ChatSize.Phone })
            foreach (float width in new[] { 330f, 470f, 760f, 1500f })
            {
                var pieces = new List<MatchPiece>();
                float high = MatchTalkLayout.Lay(words, size, width, letter => letter >= 0x2E80 ? size.Words : size.Words * .55f, sign => sign != MatchSign.None, pieces), y = 0f;
                string at = " at " + width;
                Same(string.Join("|", pieces.Select(p => p.Time)), "第 1 轮||第 2 轮||", "the round only where it is another one" + at);
                foreach (MatchPiece piece in pieces)
                {
                    Check(piece.Y >= y, "one below the other" + at);
                    y = piece.Bottom;
                    var whole = new PanelBox(0f, 0f, width, piece.High);
                    Inside(piece.Head, whole, "the head" + at);
                    Inside(piece.Bubble, whole, "the message" + at);
                    Check(!piece.Head.Meets(piece.Bubble), "the message beside the head" + at);
                    var inner = new PanelBox(0f, 0f, piece.Bubble.W, piece.Bubble.H);
                    if (piece.Expression != 0) continue;
                    if (piece.Sign.W > 0f) Inside(piece.Sign, inner, "its sign" + at);
                    if (piece.Count.W > 0f) Inside(piece.Count, inner, "how many times" + at);
                    Check(piece.Sign.W == 0f || piece.Count.W == 0f || !piece.Sign.Meets(piece.Count), "both of them" + at);
                    foreach (MatchPart part in piece.Parts) Check(part.X >= 0f && part.Middle > 0f && part.Middle < piece.Bubble.H, "its words" + at);
                    if (piece.Word.Failed) Check(piece.Bubble.X >= size.Say * 4.2f, "room to say that it did not get there, " + piece.Bubble.X + at);
                }
                Same(string.Concat(pieces[2].Parts.Select(p => p.Text)), new string('字', MatchLine.Limit), "no letter gets lost" + at);
                Check(high >= y, "all of it" + at);
            }
    }

    private static Dictionary<string, object> Answer(long since, object[] here, params object[] messages) =>
        new Dictionary<string, object> { ["since"] = since, ["epoch"] = "e1", ["here"] = here.ToList(), ["messages"] = messages.ToList() };

    private static object Typed(string player, string id, string text, long ago = 0, string to = null) =>
        new Dictionary<string, object> { ["player"] = player, ["id"] = id, ["text"] = text, ["ago"] = ago, ["to"] = to };

    // What is only for one player.
    private static void Secrets()
    {
        var players = new List<long> { 1, 2, 3 };
        var line = new MatchLine();
        line.Begin(55, 1700, 1, new string('k', 32), 0);
        line.Ask(players, true, 0);
        line.Answer(200, Answer(1, new object[] { "2" }), true, 0);
        Check(line.Say("给你", 2, 3) == null, "it does not go out to somebody who is not there");
        string id = line.Say("给你", 2, 2);
        Check(id != null && line.Say("大家好", 3.5) != null, "one for a player and one for everybody");
        Dictionary<string, object> ask = line.Ask(players, true, 4);
        var say = (Dictionary<string, object>)((List<object>)ask["say"]).Single();
        var whisper = (Dictionary<string, object>)((List<object>)ask["whisper"]).Single();
        Check((string)say["text"] == "大家好" && !say.ContainsKey("to"), "what is for everybody has no name on it");
        Check((string)whisper["id"] == id && (string)whisper["to"] == "2" && (string)whisper["text"] == "给你", "what is for one goes apart from that");
        line.Answer(200, Answer(3, new object[] { "2" }, Typed("2", "x-1", "只给你", 0, "1"), Typed("2", "x-2", "给大家")), true, 4);
        Same(string.Join("|", line.Heard.Select(h => h.Text + h.To)), "只给你1|给大家0", "one can tell them apart");

        ChatSize size = ChatSize.Of(false);
        var pieces = new List<MatchPiece>();
        MatchWord open = Word(1, "好", 1, true), secret = Word(1, "好", 1, true);
        secret.To = 2;
        MatchTalkLayout.Lay(new List<MatchWord> { open, secret }, size, 500f, _ => 20f, _ => true, pieces);
        Check(pieces[1].Bubble.Y - pieces[1].Head.Y >= size.Say && pieces[0].Bubble.Y - pieces[0].Head.Y < size.Say, "there is room above an own one to say for whom it is");
    }

    // The line to the server, with a clock in the hand.
    private static void Lines()
    {
        Secrets();
        var players = new List<long> { 1, 2, 3 };
        string key = new string('k', 32);
        var line = new MatchLine();
        Check(line.Ask(players, true, 0) == null, "nobody asks before a match");
        line.Begin(55, 1700, 1, key, 0);
        Dictionary<string, object> ask = line.Ask(players, false, 0);
        Check(ask != null && (string)ask["room"] == "55" && (string)ask["match"] == "1700" && (string)ask["epoch"] == "" && line.On(55, 1700) && !line.On(55, 1800) && (string)ask["self"] == "1" && (string)ask["key"] == key && ((List<object>)ask["players"]).Count == 3 && (long)ask["since"] == 0, "who asks");
        Check(line.Ask(players, true, 5) == null, "one at a time");
        Check(line.Say("早", 5) == null, "not before somebody has answered");
        line.Answer(200, Answer(4, new object[] { "1", "2", 99999999L }, Typed("2", "x-1", "旧的", 300), Typed("2", "x-2", " 刚说的\n ", 3), Typed("2", "x-2", "又来", 3), Typed("0", "x-3", "没有人"), "broken", Typed("3", "x-4", "")), false, 1);
        Same(line.State, MatchLineState.Open, "it is open");
        Check(line.IsHere(2) && !line.IsHere(1) && line.Others == 2, "who can read it, without oneself");
        Same(string.Join("|", line.Heard.Select(h => h.Who + h.Text + h.Old)), "2旧的True|2刚说的False", "what is broken or said twice is left out, and what was said before is known");
        line.Heard.Clear();
        Check(line.Ask(players, false, 4.9) == null, "with company it asks every four seconds");
        ask = line.Ask(players, false, 5);
        Check((long)ask["since"] == 4 && (string)ask["epoch"] == "e1", "only what is new");
        line.Answer(200, Answer(4, new object[0]), false, 5);
        Check(line.Ask(players, false, 9.9) == null, "nobody is there yet: every five seconds");
        line.Hurry(24);
        Check(line.Ask(players, true, 24) != null, "the page is opened: at once");
        line.Answer(200, Answer(4, new object[] { "2" }), true, 24);

        string id = line.Say("来了", 24.1);
        Check(id != null && line.Say("快", 24.5) == null && line.TooSoon(24.5) && !line.TooSoon(25.2), "one message a second");
        Check(line.Ask(players, true, 24.3) == null, "not twice within half a second");
        ask = line.Ask(players, true, 24.5);
        var say = (Dictionary<string, object>)((List<object>)ask["say"]).Single();
        Check((string)say["id"] == id && (string)say["text"] == "来了", "it goes out without waiting");
        Dictionary<string, object> body = Answer(5, new object[] { "2" }, Typed("1", id, "来了"));
        body["got"] = new List<object> { id };
        line.Answer(200, body, true, 24.6);
        Check(line.Went.Distinct().Single() == id && line.Heard.Count == 0, "it got there, and is not said twice");
        line.Went.Clear();
        Same(((List<object>)line.Ask(players, true, 26.3)["say"]).Count, 0, "and does not go out again");

        line.Answer(0, null, true, 26.5);
        Same(line.State, MatchLineState.Open, "one that gets lost is nothing to talk about");
        string other = line.Say("在吗", 27);
        Check(line.Ask(players, true, 27) != null, "a message does not wait for the next try");
        line.Answer(502, null, true, 27);
        Check(line.State == MatchLineState.Lost && line.Others == 0 && line.Say("喂", 30) == null, "two of them are");
        Check(line.Ask(players, true, 36.9) == null && line.Ask(players, true, 37) != null, "it tries again, later each time");
        line.Answer(500, null, true, 37);
        line.Hurry(38);
        Check(line.Ask(players, true, 38) == null, "opening the page does not hurry a server that is down");
        line.Ask(players, true, 47.1);
        Check(line.Failed.Count == 1 && line.Failed[0] == other, "after a while the message has failed");
        line.Ask(players, true, 60);
        body = Answer(1, new object[] { "3" }, Typed("3", "y-1", "服务器重开了"), Typed("1", other, "在吗"));
        body["refused"] = new List<object> { "unknown" };
        body["wait"] = 9000L;
        line.Answer(200, body, true, 60);
        Check(line.State == MatchLineState.Open && line.Heard.Count == 1 && line.Failed.Count == 1 && line.Went.Single() == other, "and back again, and the message had got there after all");
        Check(line.Ask(players, true, 68) == null && line.Ask(players, true, 69) != null, "the server says how long to wait");
        line.Answer(404, null, true, 69);
        Check(line.State == MatchLineState.Lost && line.Ask(players, true, 300) == null && line.Ask(players, true, 369) != null, "a server that does not know this is left alone");
        line.Answer(200, Answer(1, new object[0]), false, 369);
        Check(line.Ask(players, false, 388) == null && line.Ask(players, false, 389) != null, "nobody is there any more: seldom");
        line.Failed.Clear();
        string last = line.Say("走了", 389);
        line.End();
        Check(!line.Running && line.Heard.Count == 0 && line.Others == 0 && line.Failed.Single() == last, "the match is over, and nobody knows whether the last one got there");

        line.Begin(55, 1700, 1, key, 380);
        line.Ask(players, false, 380);
        line.Answer(200, Answer(9, new object[0], Typed("3", "y-1", "服务器重开了", 320), Typed("3", "y-2", "刚说的")), false, 380);
        Same(string.Join("|", line.Heard.Select(h => h.Text)), "刚说的", "switched off and on again, what was read is not new");
        Check(line.Say("再来", 381) is string next && next != id && next != other && next != last, "and no number comes twice");
        line.Forget();
        line.Begin(55, 1700, 1, key, 400);
        line.Ask(players, false, 400);
        line.Answer(200, Answer(9, new object[0], Typed("2", "x-1", "旧的", 900), Typed("1", "old-1", "我说过的", 800)), false, 400);
        Check(line.Heard.Count == 2 && line.Heard.All(h => h.Old), "back in a match that was on already, one reads what was said");
        line.Answer(200, Answer(9, new object[0], Typed("2", "x-9", new string('字', 500))), false, 401);
        Same(line.Heard[2].Text.Length, MatchLine.Limit, "nobody writes a book");
    }

    private static void Notes()
    {
        foreach (float scale in new[] { 1f, 1.2f })
        {
            PanelBox home = ChatNoteLayout.Chip(416f, 10f, scale, 34f, 0f);
            var taken = new List<PanelBox>();
            PanelBox at = ChatNoteLayout.Place(home, taken, out float smaller);
            Check(at.X == home.X && at.Y == home.Y && smaller == 1f, "beside the turns");
            taken.Add(new PanelBox(home.Right - 8f, 0f, 800f, 43f));
            at = ChatNoteLayout.Place(home, taken, out smaller);
            Check(smaller < 1f && smaller > .7f && at.MiddleY == home.MiddleY && !at.Grow(ChatNoteLayout.Rim * smaller).Meets(taken[0]), "a little smaller before the bar with the rounds");
            taken.Clear();
            taken.Add(new PanelBox(420f, 43f, 300f, 40f));
            at = ChatNoteLayout.Place(home, taken, out smaller);
            Check(smaller == 1f && at.Y > 83f && !at.Grow(ChatNoteLayout.Rim).Meets(taken[0]), "below the bar with the next monsters");
            taken.Add(new PanelBox(400f, 84f, 200f, 400f));
            at = ChatNoteLayout.Place(home, taken, out smaller);
            if (scale == 1f) Check(smaller < 1f && at.Y > 0f && !taken.Any(t => at.Meets(t)), "above all of that when there is no room below");
            taken.Clear();
            taken.Add(new PanelBox(430f, 0f, 960f, 74f));
            taken.Add(new PanelBox(420f, 90f, 220f, 108f));
            at = ChatNoteLayout.Place(home, taken, out smaller);
            Check(smaller == 1f && at.Y > 198f && !taken.Any(t => at.Grow(ChatNoteLayout.Rim).Meets(t)), "below an open hand that lies under a long bar");
            taken.Clear();
            Check(ChatNoteLayout.Peek(home, scale, 200f, 2, 28f, taken, out PanelBox peek) && peek.Y > home.Bottom, "the words below it");
            taken.Add(new PanelBox(430f, 90f, 100f, 50f));
            Check(ChatNoteLayout.Peek(home, scale, 200f, 2, 28f, taken, out peek) && !peek.Meets(taken[0]), "further down when something is there");
            taken.Add(new PanelBox(430f, 120f, 100f, 500f));
            Check(!ChatNoteLayout.Peek(home, scale, 200f, 2, 28f, taken, out peek), "no words when there is no room at all");
        }
    }
}
