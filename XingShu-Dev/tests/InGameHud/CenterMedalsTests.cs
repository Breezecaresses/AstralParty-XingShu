using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;

// Standalone with the parts of the settings that do not need the game. The medals are opened and pressed like a player would.
internal static class CenterMedalsTests
{
    private const float High = 1080f;
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        foreach (bool phone in new[] { false, true })
        {
            WithoutMedals(phone);
            NothingYet(phone);
            WhatIsSeenFirst(phone);
            EveryOneCanBePressed(phone);
            HowFar(phone);
            SilentAboutHidden(phone);
            NewOnes(phone);
            Merging(phone);
            WaysOut(phone);
            PlayingTells(phone);
            EverythingFits(phone);
            TheSwitchFits(phone);
        }
        SamePicture();
        Console.WriteLine("CenterMedalsTests: " + _checks + " checks passed");
    }

    private static IEnumerable<CenterNode> All(CenterNode node)
    {
        yield return node;
        foreach (CenterNode child in node.Children)
        foreach (CenterNode one in All(child)) yield return one;
    }

    private static CenterNode Root(CenterWindow window, Outside world) => window.Draw(world.IsMobile ? 2340f : 1920f, High);

    private static List<CenterNode> Seen(CenterWindow window, Outside world) => All(Root(window, world)).ToList();

    private static bool Reads(CenterWindow window, Outside world, string words) =>
        Seen(window, world).Any(node => node.Text != null && node.Text.Contains(words) || node.Says != null && node.Says.Contains(words));

    private static CenterNode Named(CenterWindow window, Outside world, string key) => Seen(window, world).SingleOrDefault(node => node.Key == key);

    private static void Press(CenterWindow window, Outside world, string says) => Seen(window, world).First(node => node.Press != null && node.Says == says).Press();

    private static CenterMedal Stage(CenterWindow window, Outside world) => Named(window, world, "medal-stage")?.Medal;

    private static CenterMedal OnShelf(CenterWindow window, Outside world, string id) => Named(window, world, id).Children.Single(node => node.Medal != null).Medal;

    private static CenterWindow Eggs(Outside world)
    {
        var window = new CenterWindow(world) { Open = true };
        window.Choose(CenterWindow.LookPage);
        window.BeginEggs();
        return window;
    }

    private static CenterWindow Opened(Outside world)
    {
        CenterWindow window = Eggs(world);
        Press(window, world, "成就");
        return window;
    }

    private static IEnumerable<BallMedal> Everyone() => BallMedals.Books.SelectMany(book => book.Medals.Concat(new[] { book.Large }));

    private static string Got(IEnumerable<BallMedal> medals, string news = "") =>
        string.Join(";", medals.Select((medal, i) => "+" + medal.Id + "=2027010" + (1 + i % 7) + "2115").Concat(news.Split(' ').Where(id => id.Length > 0).Select(id => "*" + id)));

    private static BallBook Spring => BallMedals.Books[1];

    private static void WithoutMedals(bool phone)
    {
        var world = new Outside(phone, null);
        CenterWindow window = Eggs(world);
        Check(!Seen(window, world).Any(node => node.Says == "成就"), "no tab where there are none");
        window.EndEggs();
        Check(world.Looked == 0, "and nothing was looked at");
    }

    private static void NothingYet(bool phone)
    {
        var world = new Outside(phone, "");
        CenterWindow window = Eggs(world);
        Check(Named(window, world, "medal-news") == null && Reads(window, world, "过节时没看到的可以补看"), "the collection as before");
        Press(window, world, "成就");
        Check(Reads(window, world, Everyone().Count() + " 枚里拿到 0 枚") && !Reads(window, world, "过节时没看到的"), "how many there are");
        foreach (BallBook book in BallMedals.Books) Check(Reads(window, world, book.Name) && Reads(window, world, "0 / " + book.Medals.Length), book.Name + " has its head");
        Check(Stage(window, world).Locked && Stage(window, world).Live && Reads(window, world, "开门红") && Reads(window, world, "看到第一个彩蛋"), "the first one, and how to get it");
        Check(!Reads(window, world, "获得于") && !Reads(window, world, "新获得") && !Reads(window, world, "再合成一次"), "nothing that is not so");
        Check(Reads(window, world, "下一批") && Reads(window, world, "敬请期待。以后出了新彩蛋，会在这里多出一批，已经拿到的不受影响。"), "there is more to come");
        Check(Seen(window, world).Count(node => node.Medal != null && node.Medal.Empty && node.Press == null) >= 5, "with empty places");
    }

    private static void WhatIsSeenFirst(bool phone)
    {
        var world = new Outside(phone, "+first=202701012115;+midnight=202701020003;+dice=20270101");
        CenterWindow window = Opened(world);
        Check(Reads(window, world, "获得于 2027 年 1 月 2 日 00:03") && Stage(window, world).Art == "midnight" && !Stage(window, world).Locked, "the last one");
        world = new Outside(phone, "+first=202701012115;+midnight=202701020003;*first");
        window = Opened(world);
        Check(Reads(window, world, "获得于 2027 年 1 月 1 日 21:15"), "a new one before it");
        world = new Outside(phone, Got(BallMedals.Books[2].Medals.Where(medal => !medal.Hidden), "poke seen-25"));
        window = Opened(world);
        Check(Named(window, world, "medals").KeepTo > 0f && Stage(window, world).Art == "star-dome", "the best of the new ones, and it is scrolled to");
        Check(Named(window, world, "medals").KeepTo == 0f, "but only once");
    }

    private static void EveryOneCanBePressed(bool phone)
    {
        foreach (string text in new[] { "", Got(Everyone()) })
        {
            var world = new Outside(phone, text);
            CenterWindow window = Opened(world);
            foreach (BallMedal medal in Everyone())
            {
                Named(window, world, medal.Id).Press();
                bool mine = text != "", unsaid = medal.Hidden && !mine;
                CenterMedal stage = Stage(window, world);
                Check(stage.Locked == !mine && stage.Secret == unsaid && stage.Live && (unsaid || stage.Art == medal.Art && stage.Tier == medal.Tier), medal.Id + " is the large one");
                Check(Reads(window, world, unsaid ? "继续看彩蛋，也许会遇到" : medal.How) && Reads(window, world, unsaid ? "还没发现的成就" : medal.TierName), medal.Id + " tells how");
                Check(Reads(window, world, "获得于") == mine && Reads(window, world, "再合成一次") == (mine && medal.Tier == BallMedal.Grand), medal.Id + " tells when");
                CenterMedal shelf = OnShelf(window, world, medal.Id);
                Check(shelf.Locked == !mine && shelf.Secret == unsaid && !shelf.Live && !shelf.Fresh, medal.Id + " on its shelf");
            }
            if (text == "") continue;
            int[] turns = Seen(window, world).Where(node => node.Medal != null && node.Medal.Of > 0).Select(node => node.Medal.Order).OrderBy(order => order).ToArray();
            Check(turns.SequenceEqual(Enumerable.Range(0, Everyone().Count())) && OnShelf(window, world, "first").Of == turns.Length, "each of them rocks, one after the other");
        }
    }

    private static void HowFar(bool phone)
    {
        var world = new Outside(phone, "", "sparkler=20270103", "drink=20270103", "dud=20270103");
        CenterWindow window = Opened(world);
        Named(window, world, "treats").Press();
        Check(Reads(window, world, "3 / 8"), "how far");
        Named(window, world, "first").Press();
        Check(!Seen(window, world).Any(node => node.Text == "0 / 1" || node.Text == "1 / 1"), "not where there is only one step");
        world = new Outside(phone, Got(Spring.Medals.Take(3)));
        window = Opened(world);
        Check(Named(window, world, "spring-large").Children.Any(node => node.Text == "3 / 6"), "the large one tells how many it still waits for");
    }

    private static void SilentAboutHidden(bool phone)
    {
        foreach (string text in new[] { "", Got(Everyone().Where(medal => !medal.Hidden)) })
        {
            var world = new Outside(phone, text);
            CenterWindow window = Opened(world);
            foreach (BallMedal pressed in Everyone())
            {
                if (pressed.Hidden) Named(window, world, pressed.Id).Press();
                foreach (BallMedal medal in Everyone().Where(one => one.Hidden))
                    Check(!Reads(window, world, medal.Name) && !Reads(window, world, medal.How), medal.Name + " is kept quiet about");
                Check(!Reads(window, world, "隐藏"), "not that there is such a thing either");
            }
            Check(Named(window, world, "rare-1").Children.Any(node => node.Text == "？？？"), "only that there is something");
            Check(OnShelf(window, world, "rare-1").Secret, "not even its shape");
            Named(window, world, "rare-1").Press();
            Check(!Reads(window, world, "稀有成就") && !Reads(window, world, "传说成就") && !Reads(window, world, "普通成就"), "nor how good it is");
        }
        var found = new Outside(phone, "+rare-1=20270105");
        CenterWindow has = Opened(found);
        Check(Reads(has, found, "百里挑一") && Reads(has, found, "看到一个隐藏款") && !Reads(has, found, "深藏不露"), "the one that was found");
    }

    private static void NewOnes(bool phone)
    {
        var world = new Outside(phone, "+first=20270101;+dice=20270102;*dice");
        CenterWindow window = Eggs(world);
        CenterNode dot = Named(window, world, "medal-news");
        Check(dot != null, "a dot at the tab");
        Press(window, world, "成就");
        Check(Named(window, world, "medal-news") == null, "not any more once it is open");
        Check(OnShelf(window, world, "dice").Fresh && !OnShelf(window, world, "first").Fresh, "only the new one falls into its place");
        Check(Named(window, world, "dice").Children.Any(node => node.Text == "新获得") && !Named(window, world, "first").Children.Any(node => node.Text == "新获得"), "and has the mark");
        Check(world.Looked == 0, "it stays new while it is open");
        Press(window, world, "彩蛋");
        Check(world.Looked == 1 && Named(window, world, "medals") == null && Named(window, world, "medal-news") == null, "looked at");
        Press(window, world, "成就");
        Check(!OnShelf(window, world, "dice").Fresh && !Reads(window, world, "新获得"), "no longer new");
    }

    private static void Merging(bool phone)
    {
        BallMedal[] plain = Spring.Medals.Where(medal => !medal.Hidden).ToArray();
        var world = new Outside(phone, Got(plain.Concat(new[] { Spring.Large }), "spring-large spring-eve"));
        CenterWindow window = Opened(world);
        CenterNode over = Named(window, world, "merge");
        CenterMerge merge = over.Children.Single().Merge;
        Check(merge.Medals.Count == plain.Length && merge.Medals.All(medal => !medal.Locked) && merge.Large.Tier == BallMedal.Grand && merge.Turn == 1, "a new large one is made when it is opened");
        Check(plain.Concat(new[] { Spring.Large }).All(medal => OnShelf(window, world, medal.Id).Locked && !OnShelf(window, world, medal.Id).Fresh), "only shapes are left on the shelves");
        Check(Stage(window, world) == null && Reads(window, world, "春节大奖章"), "the large one is the one that is seen");
        Check(over.Clip && merge.ToX > 0f && merge.ToX < over.W && merge.ToY > 0f && merge.ToY < over.H, "where they meet");
        for (int i = 0; i < merge.X.Count; i++)
            Check(merge.X[i] > merge.Side * .5f && merge.X[i] < over.W - merge.Side && merge.Y[i] > merge.Side * .5f - 30f && merge.Y[i] < over.H - merge.Side * .5f, "where medal " + i + " comes from");
        // The place on the shelf, as the list is scrolled then.
        CenterNode list = Named(window, world, "medals"), cell = list.Children.Single(node => node.Key == plain[0].Id), medalNode = cell.Children.Single(node => node.Medal != null);
        float scrolled = Math.Min(list.ScrollTo.Value, list.Content - list.H);
        Check(Math.Abs(list.Y + cell.Y + medalNode.Y + medalNode.H * .5f - scrolled - over.Y - merge.Y[0]) < .01f && Math.Abs(list.X + cell.X + medalNode.X + medalNode.W * .5f - over.X - merge.X[0]) < .01f, "it sets out from its place");
        Check(Named(window, world, "merge").Children.Single().Merge.Turn == 1, "drawn again it does not begin anew");
        merge.Done();
        Check(window.Stale && Named(window, world, "merge") == null && !Stage(window, world).Locked && !OnShelf(window, world, "lion").Locked, "then everything is back");
        Check(Stage(window, world).Made, "it goes on from where the merge ended");
        Named(window, world, "lion").Press();
        Named(window, world, "spring-large").Press();
        Check(!Stage(window, world).Made, "but not any more once another one was looked at");
        Check(!OnShelf(window, world, "spring-eve").Fresh && Reads(window, world, "新获得"), "nothing falls a second time");
        Press(window, world, "再合成一次");
        Check(Named(window, world, "merge").Children.Single().Merge.Turn == 2, "once more");
        Named(window, world, "merge").Press();
        Check(Named(window, world, "merge") == null, "a click ends it");

        world = new Outside(phone, Got(plain.Concat(new[] { Spring.Large })));
        window = Opened(world);
        Check(Named(window, world, "merge") == null, "not by itself when it is not new");
        foreach (BallBook book in BallMedals.Books)
        {
            world = new Outside(phone, Got(Everyone(), book.Large.Id));
            window = Opened(world);
            over = Named(window, world, "merge");
            merge = over.Children.Single().Merge;
            Check(merge.Medals.Count == book.Medals.Length, book.Name + " with the hidden ones");
            for (int i = 0; i < merge.Y.Count; i++) Check(merge.Y[i] > 0f && merge.Y[i] < over.H - merge.Side * .5f, book.Name + " is in sight");
        }
    }

    private static void WaysOut(bool phone)
    {
        var ways = new Dictionary<string, Action<CenterWindow, Outside>>
        {
            ["the cross"] = (window, world) => Seen(window, world).Last(node => node.Says == "关闭").Press(),
            ["one step back"] = (window, world) => window.Back(),
            ["left"] = (window, world) => window.Leave(),
            ["another page"] = (window, world) => window.Choose(CenterWindow.LookPage),
            ["the other tab"] = (window, world) => Press(window, world, "彩蛋"),
        };
        foreach (KeyValuePair<string, Action<CenterWindow, Outside>> way in ways)
        {
            var world = new Outside(phone, Got(Everyone(), "spring-large"));
            CenterWindow window = Opened(world);
            way.Value(window, world);
            Check(world.Looked == 1 && Named(window, world, "merge") == null, way.Key + ": looked at");
            Check(window.Picking == (way.Key == "the other tab"), way.Key + ": closed");
            window.BeginEggs();
            Check(Named(window, world, "medals") == null && Named(window, world, "list") != null, way.Key + ": it opens with the shows");
            window.EndEggs();
            Check(world.Looked == 1, way.Key + ": only once");
        }
    }

    private static void PlayingTells(bool phone)
    {
        var world = new Outside(phone, "", "sparkler=20270101", "phoenix=20270106", "birthday-127=20270101", "birthday-104=20270108");
        CenterWindow window = Eggs(world);
        Press(window, world, "仙女棒");
        Press(window, world, "播放");
        Press(window, world, "生日蛋糕");
        Named(window, world, "cake-127").Press();
        Check(world.Played.SequenceEqual(new[] { "sparkler", "phoenix", "birthday-104", "birthday-127" }), "each by its own name: " + string.Join(" ", world.Played));
    }

    // Nothing reaches out of what it is in, and all the words have room.
    private static void EverythingFits(bool phone)
    {
        foreach (string text in new[] { "", "+first=20270101;*first", Got(Everyone(), string.Join(" ", Everyone().Where(medal => medal.Tier != BallMedal.Grand).Select(medal => medal.Id))), Got(Everyone(), "newyear-large") })
        foreach (BallMedal medal in Everyone())
        {
            var world = new Outside(phone, text);
            CenterWindow window = Opened(world);
            Named(window, world, medal.Id).Press();
            CenterNode root = Root(window, world), frame = All(root).Single(node => node.Key == "window");
            foreach (CenterNode node in frame.Children) Inside(node, frame.W, frame.H, medal.Id);
            CenterNode tabs = frame.Children.Single(node => node.Children.Any(one => one.Says == "成就")), line = frame.Children.Single(node => node.Text != null && node.Text.Contains("枚里拿到"));
            Check(line.X > tabs.X + tabs.W && line.X + world.WordsWidth(line.Text, line.Size, true) < frame.Children.Single(node => node.Says == "关闭").X, "the line is beside the tabs");
            CenterNode list = frame.Children.Single(node => node.Key == "medals");
            foreach (CenterNode node in All(frame).Where(node => node.Medal != null))
            {
                float cell = node.W / (node.Medal.Tier == BallMedal.Grand ? BallCoin.LargeCells : BallCoin.Cells);
                Check(node.W == node.H && cell == (float)Math.Floor(cell) && node.X == (float)Math.Floor(node.X) && node.Y == (float)Math.Floor(node.Y), "all cells of a medal are alike");
            }
            // The one beside the list, when it jumps as high as it can.
            CenterNode stage = frame.Children.SingleOrDefault(node => node.Key == "medal-stage");
            if (stage != null)
            {
                bool grand = stage.Medal.Tier == BallMedal.Grand;
                float cell = stage.H / (grand ? BallCoin.LargeCells : BallCoin.Cells), top = stage.Y - (float)BallTurn.Jump(850, grand).Up * cell, foot = stage.Y + (grand ? BallCoin.LargeFoot : BallCoin.Foot) * cell;
                CenterNode around = frame.Children.Single(node => node.Plate == CenterPlate.Frame && stage.Y < node.Y + node.H && foot > node.Y && node.X + node.W > stage.X);
                Check(around.Y > list.Y && top >= around.Y - (grand ? 9f : 0f) && foot <= around.Y + around.H - 6f, "it neither leaves its frame nor stands on the words");
            }
            foreach (BallBook book in BallMedals.Books)
            {
                CenterNode large = list.Children.Single(node => node.Key == book.Large.Id), last = list.Children.Single(node => node.Key == book.Medals[book.Medals.Length - 1].Id);
                CenterNode one = large.Children.Single(node => node.Medal != null), other = last.Children.Single(node => node.Medal != null);
                Check(large.Y + one.Y + one.H / BallCoin.LargeCells * BallCoin.LargeFoot == last.Y + other.Y + other.H / BallCoin.Cells * BallCoin.Foot, book.Name + ": they stand on the same height");
            }
            CenterNode[] cells = list.Children.Where(node => node.Press != null).ToArray();
            Check(cells.Length == Everyone().Count() && cells.All(cell => cell.W >= 100f && cell.H >= 52f), "large enough to be pressed");
            for (int i = 0; i < cells.Length; i++)
            for (int k = 0; k < i; k++)
                Check(cells[i].X >= cells[k].X + cells[k].W || cells[k].X >= cells[i].X + cells[i].W || cells[i].Y >= cells[k].Y + cells[k].H || cells[k].Y >= cells[i].Y + cells[i].H, cells[i].Key + " is not on " + cells[k].Key);
        }
    }

    private static void TheSwitchFits(bool phone)
    {
        foreach (int look in new[] { CenterWindow.Tiles, CenterWindow.Beside })
        {
            var world = new Outside(phone, "") { Look = look };
            var window = new CenterWindow(world) { Open = true };
            window.Choose(CenterWindow.LookPage);
            List<CenterNode> seen = Seen(window, world);
            CenterNode page = seen.Single(node => node.Shape == CenterShape.Scroll && All(node).Any(one => one.Key == "medal-show")), line = All(page).Single(node => node.Key == "medal-show");
            CenterNode next = All(page).Single(node => node.Key == "quick"), before = All(page).Single(node => node.Key == "eggs");
            foreach (CenterNode node in line.Children) Inside(node, line.W, next.Y - line.Y, "the switch");
            CenterNode flip = line.Children.Single(node => node.Press != null);
            Check(line.Y > before.Y + before.Children.Max(node => node.Y + node.H) - 1f && flip.H >= 44f, "it has a place of its own");
            Check(line.Children.Where(node => node.Shape == CenterShape.Text).All(node => node.X + node.W <= flip.X), "the words do not reach the switch");
        }
    }

    private static void Inside(CenterNode node, float w, float h, string with)
    {
        string name = with + ": " + (node.Key ?? node.Text ?? node.Shape.ToString());
        Check(node.X >= 0f && node.Y >= 0f && node.X + node.W <= w + .01f && node.Y + node.H <= h + .01f, name + " reaches out at " + node.X + ", " + node.Y + " with " + node.W + " by " + node.H + " of " + w + " by " + h);
        if (node.Shape == CenterShape.Text && node.Text != null)
        {
            if (node.Wrap) Check(Outside.Lines(node.Text, node.Size, node.W) * node.Size * 1.5f <= node.H + .01f, name + " has no room");
            else Check(Outside.Width(node.Text, node.Size) <= node.W + .01f, name + " is too long");
        }
        float high = node.Shape == CenterShape.Scroll ? node.Content : node.H;
        foreach (CenterNode child in node.Children) Inside(child, node.W, high, with);
    }

    private static void SamePicture()
    {
        CenterMedal One() => new CenterMedal { Art = "door", Tier = 3 };
        Check(One().Same(One()) && !One().Same(null), "the same");
        foreach (Action<CenterMedal> change in new Action<CenterMedal>[]
                 { one => one.Art = "dice", one => one.Tier = 1, one => one.Locked = true, one => one.Secret = true, one => one.Empty = true, one => one.Live = true })
        {
            CenterMedal other = One();
            change(other);
            Check(!One().Same(other), "another picture");
        }
        CenterMedal moved = One();
        moved.Order = 5;
        moved.Fresh = moved.Made = true;
        Check(One().Same(moved), "its place does not change the picture");
    }

    private sealed class Outside : CenterWorld
    {
        internal readonly List<string> Played = new List<string>();
        internal int Looked;
        private readonly Dictionary<string, long> _saw = new Dictionary<string, long>();
        private readonly BallCase _case;
        private readonly bool _phone;

        /// <summary>medals: what the case would have on the disk, or null where there is none.</summary>
        internal Outside(bool phone, string medals, params string[] seen)
        {
            _phone = phone;
            foreach (string one in seen) _saw[one.Substring(0, one.IndexOf('='))] = BallMoment.Read(one.Substring(one.IndexOf('=') + 1));
            if (medals != null) _case = new BallCase(medals, EggSeen);
            Store.Switch("look/ball-greeting", () => true, value => { }, true);
            Store.Switch("look/medal-show", () => true, value => { }, true);
        }

        // A letter is half as wide as a Chinese character.
        internal static float Width(string text, float size) => text.Sum(one => one < 128 ? size * .56f : size);

        internal static int Lines(string text, float size, float width) => (int)Math.Ceiling(Width(text, size) / (width - size));

        internal override BallCase Medals => _case;
        internal override void EggPlayed(string id) => Played.Add(id);
        internal override void MedalsLookedAt()
        {
            Looked++;
            _case.LookedAt();
        }

        internal override void SafeMargins(out float left, out float top, out float right, out float bottom)
        {
            left = right = _phone ? 90f : 0f;
            top = 0f;
            bottom = _phone ? 30f : 0f;
        }

        internal override long EggSeen(string id) => id != null && _saw.TryGetValue(id, out long when) ? when : 0;
        internal override int Today => 20270109;
        internal override bool IsMobile => _phone;
        internal override List<BallSitter> Sitters { get; } = new List<BallSitter> { new BallSitter { Id = 127, Name = "邦妮" }, new BallSitter { Id = 104, Name = "四号" } };
        internal override int UsualSitter => 127;
        internal override bool UsualKnown => true;
        internal override bool UsualAsked => true;
        internal override float BallStep => 21f;
        internal override bool Available(CenterFeature feature) => true;
        internal override List<CenterFeature> Plugins() => new List<CenterFeature>();
        internal override bool InMatch => false;
        internal override string KeyText(string shortcut) => "";
        internal override string KeyWaiting => null;
        internal override string KeyNews => null;
        internal override void ChangeKey(string shortcut) { }
        internal override void ClearKey(string shortcut) { }
        internal override void ResetKey(string shortcut) { }
        internal override void ResetKeys() { }
        internal override void CancelKey() { }
        internal override void OpenPage(int tab, object external) { }
        internal override void Close() { }
        internal override void OpenCenter() { }
        internal override void Placing(bool placing) { }
        internal override int Look { get; set; }
        internal override int Side { get; set; }
        internal override string Quick { get; set; } = "";
        internal override List<CenterDeed> QuickDeeds() => new List<CenterDeed>();
        internal override string About => "";
        internal override float WordsWidth(string text, float size, bool plain) => Width(text, size);
        internal override float WordsHeight(string text, float size, bool plain, float width) => Lines(text, size, width) * size * 1.5f;
    }
}
