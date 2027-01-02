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
        desk.Forget();
        Check(!desk.Page && desk.With == 0, "another match");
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
