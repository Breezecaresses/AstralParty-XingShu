using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;

// Standalone with the parts of the settings that do not need the game. The collection is opened and pressed like a player would.
internal static class CenterEggsTests
{
    private const float Wide = 1920f, High = 1080f;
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
            NothingYet(phone);
            SomeOfThem(phone);
            TheRareOnes(phone);
            Cakes(phone);
            AfterTheHolidays(phone);
            AllOfThem(phone);
            WaysOut(phone);
            SwitchedOff(phone);
            MedalShow(phone);
        }
        Console.WriteLine("CenterEggsTests: " + _checks + " checks passed");
    }

    private static IEnumerable<CenterNode> All(CenterNode node)
    {
        yield return node;
        foreach (CenterNode child in node.Children)
        foreach (CenterNode one in All(child)) yield return one;
    }

    private static List<CenterNode> Seen(CenterWindow window) => All(window.Draw(Wide, High)).ToList();

    private static bool Reads(CenterWindow window, string words) => Seen(window).Any(node => node.Text != null && node.Text.Contains(words));

    private static CenterNode Named(CenterWindow window, string key) => Seen(window).Single(node => node.Key == key);

    private static void Press(CenterWindow window, string says) => Seen(window).First(node => node.Press != null && node.Says == says).Press();

    private static CenterShow Stage(CenterWindow window) => Seen(window).SingleOrDefault(node => node.Key == "stage")?.Show;

    private static CenterWindow Opened(Outside world)
    {
        var window = new CenterWindow(world) { Open = true };
        window.Choose(CenterWindow.LookPage);
        Named(window, "eggs").Children.First(node => node.Press != null).Press();
        Check(window.Picking, "the window of the collection is there");
        return window;
    }

    // Nothing of what was not seen yet is told but when it comes, and of the rare ones not even that there are any.
    private static void Silent(CenterWindow window, Outside world)
    {
        foreach (BallEgg egg in BallEggs.Days.Concat(BallEggs.Treats))
        {
            bool open = Named(window, egg.Id).Press != null;
            Check(Reads(window, egg.Name) == open, egg.Name + " is only named when it is open");
            Check(Named(window, egg.Id).Children.Single(node => node.Show != null).Show.Hidden == !open, egg.Id + " is only a shape before");
            Check(Named(window, egg.Id).Children.Any(node => node.Text == "rare") == (egg.Rare != null && world.EggSeen(egg.Rare) != 0), egg.Id + " has its mark only then");
            if (egg.Rare != null && world.EggSeen(egg.Rare) == 0) Check(!Reads(window, egg.RareName), egg.RareName + " is kept quiet about");
        }
    }

    private static void NothingYet(bool phone)
    {
        var world = new Outside(phone, 20270103);
        CenterWindow window = Opened(world);
        Silent(window, world);
        Check(Stage(window) == null && Reads(window, "还没有看过"), "nothing to play");
        Check(Reads(window, "0 / 10") && Reads(window, "0 / 8"), "none of them");
        Check(!Reads(window, "隐藏") && !Reads(window, "别的"), "not a word of the rare ones");
    }

    private static void SomeOfThem(bool phone)
    {
        var world = new Outside(phone, 20270107, "year-cards=20270101", "sparkler=20270101", "ducks=202701042115", "dice=202701040900");
        CenterWindow window = Opened(world);
        Silent(window, world);
        CenterShow stage = Stage(window);
        Check(stage.Id == "ducks" && stage.Turn == 0, "the newest one, and it stands");
        Check(Reads(window, "第一次看到：2027 年 1 月 4 日 21:15") && Reads(window, "看过 4 个"), "since when, and how many");
        Press(window, "翻牌跨年");
        stage = Stage(window);
        Check(stage.Id == "year-cards" && stage.Turn == 1 && stage.Whole, "a click plays it");
        Press(window, "再看一遍");
        Check(Stage(window).Turn == 2 && Stage(window).Same(stage), "once more");
        Check(!Seen(window).Any(node => node.Says == "播放"), "nothing else to play");
        Check(Seen(window).Count(node => node.Show != null && node.Show.Turn != 0) == 1, "only the large one plays");
        window.EndEggs();
        window.BeginEggs();
        Check(Stage(window).Turn == 0, "opened again it stands");
    }

    private static void TheRareOnes(bool phone)
    {
        var world = new Outside(phone, 20270107, "sparkler=20270101", "phoenix=202701060703", "drink=20270102");
        CenterWindow window = Opened(world);
        Silent(window, world);
        Press(window, "仙女棒");
        Check(Stage(window).Id == "sparkler" && Reads(window, "火凤凰"), "the ordinary one first");
        Press(window, "播放");
        Check(Stage(window).Id == "phoenix" && Reads(window, "隐藏款") && Reads(window, "第一次看到：2027 年 1 月 6 日 07:03"), "then the rare one");
        Press(window, "再看一遍");
        Check(Stage(window).Id == "phoenix" && Stage(window).Turn == 3, "it stays with it");
        Press(window, "播放");
        Check(Stage(window).Id == "sparkler" && Reads(window, "第一次看到：2027 年 1 月 1 日"), "and back");
        Press(window, "热饮");
        Check(!Reads(window, "隐藏款") && !Reads(window, "蒸汽青龙"), "nothing is said of one that was not seen");
        Press(window, "仙女棒");
        Press(window, "播放");
        Press(window, "热饮");
        Check(Stage(window).Id == "drink", "another one begins with the ordinary one");
    }

    private static void Cakes(bool phone)
    {
        var world = new Outside(phone, 20270109, "birthday-127=20270101", "birthday-104=20270108");
        CenterWindow window = Opened(world);
        Check(Reads(window, "1 / 10") && Reads(window, "2 / " + BallDays.Born.Length), "one card for all of them");
        Check(Stage(window).Id == "birthday-104" && Reads(window, "1 月 8 日"), "the last one");
        Check(Seen(window).Count(node => node.Shape == CenterShape.Head && !node.Hidden) == 2, "only those are seen");
        Check(Named(window, "cake-101").Press == null, "the others cannot be pressed");
        Named(window, "cake-127").Press();
        Check(Stage(window).Id == "birthday-127" && Stage(window).Turn == 1 && Reads(window, "邦妮的生日") && Reads(window, "1 月 1 日"), "the one of Bonnie");
        foreach (CenterNode node in Seen(window).Where(node => node.Key != null && node.Key.StartsWith("cake-")))
            Check(node.Y + node.H < 908f, "all of them have room");
    }

    private static void AfterTheHolidays(bool phone)
    {
        var world = new Outside(phone, 20270108, "sparkler=20270101");
        CenterWindow window = Opened(world);
        Silent(window, world);
        foreach (string id in new[] { "year-cards", "finale" }) Check(Named(window, id).Press != null, id + " does not come back");
        foreach (string id in new[] { "lion", "crown", "drink", BallEggs.Cake }) Check(Named(window, id).Press == null, id + " is still to come");
        Press(window, "翻牌跨年");
        Check(Reads(window, "可以在这里补看") && !Reads(window, "第一次看到") && Reads(window, "0 / 10"), "it does not count as seen");
        Press(window, "播放");
        Check(Stage(window).Id == "year-cards" && Stage(window).Turn == 2, "it plays");
        world.Day = 20280103;
        foreach (BallEgg egg in BallEggs.Days.Concat(BallEggs.Treats)) Check(Named(window, egg.Id).Press != null == (egg.Id != BallEggs.Cake), egg.Id + " a year later");
        Silent(window, world);
        window = Opened(new Outside(phone, 20280103));
        Check(Stage(window).Id == "year-cards" && Stage(window).Turn == 0 && Reads(window, "可以补看"), "for somebody who was not there");
    }

    private static void AllOfThem(bool phone)
    {
        string[] plain = BallEggs.Days.Concat(BallEggs.Treats).Select(egg => egg.Id == BallEggs.Cake ? "birthday-127" : egg.Id).Select(id => id + "=20270105").ToArray();
        CenterWindow window = Opened(new Outside(phone, 20270212, plain));
        Check(!Reads(window, "好像还有别的"), "they do not come any more");
        window = Opened(new Outside(phone, 20270211, plain));
        Check(Reads(window, "好像还有别的") && !Reads(window, "隐藏") && !Reads(window, "补看"), "a hint at the end");
        window = Opened(new Outside(phone, 20270211, plain.Concat(BallEggs.Treats.Select(egg => egg.Rare + "=20270106")).ToArray()));
        Check(!Reads(window, "好像还有别的") && Reads(window, "看过 18 个"), "nothing is left");
        window = Opened(new Outside(phone, 20270211, plain.Skip(1).ToArray()));
        Check(!Reads(window, "好像还有别的"), "not before");
    }

    private static void WaysOut(bool phone)
    {
        CenterWindow window = Opened(new Outside(phone, 20270107, "sparkler=20270101"));
        window.Back();
        Check(!window.Picking && window.Open && Named(window, "eggs") != null, "one step back");
        window.BeginEggs();
        Seen(window).Last(node => node.Says == "关闭").Press();
        Check(!window.Picking, "the cross");
        window.BeginEggs();
        window.Leave();
        Check(!window.Picking, "left");
        window.BeginEggs();
        window.Choose(CenterWindow.LookPage);
        Check(!window.Picking, "another page");
    }

    private static void SwitchedOff(bool phone)
    {
        var world = new Outside(phone, 20270103, "sparkler=20270101") { Greets = false };
        Check(Reads(Opened(world), "节日彩蛋现在是关闭的"), "nothing new will come");
        world.Day = 20270301;
        world.Saw["birthday-127"] = BallMoment.Read("20270101");
        Check(!Reads(Opened(world), "节日彩蛋现在是关闭的"), "nothing to wait for");
    }

    private static void MedalShow(bool phone)
    {
        var world = new Outside(phone, 20270103, "sparkler=20270101");
        var window = new CenterWindow(world) { Open = true };
        window.Choose(CenterWindow.LookPage);
        Check(Named(window, "medal-show").Y > Named(window, "eggs").Y, "it is below the collection");
        Press(window, "获得成就时弹出动画");
        Check(!world.ShowsMedals && world.Greets, "one click, and no medal is shown");
        Press(window, "获得成就时弹出动画");
        Check(world.ShowsMedals && world.Greets, "and back");
        world.ShowsMedals = world.Greets = false;
        Press(window, "外观恢复默认");
        Check(world.ShowsMedals && world.Greets, "as it was in the beginning");
    }

    private sealed class Outside : CenterWorld
    {
        internal readonly Dictionary<string, long> Saw = new Dictionary<string, long>();
        internal int Day;
        internal bool Greets = true, ShowsMedals = true;
        private readonly bool _phone;

        internal Outside(bool phone, int day, params string[] seen)
        {
            _phone = phone;
            Day = day;
            foreach (string one in seen) Saw[one.Substring(0, one.IndexOf('='))] = BallMoment.Read(one.Substring(one.IndexOf('=') + 1));
            Store.Switch("look/ball-greeting", () => Greets, value => Greets = value, true);
            Store.Switch("look/medal-show", () => ShowsMedals, value => ShowsMedals = value, true);
        }

        internal override long EggSeen(string id) => id != null && Saw.TryGetValue(id, out long when) ? when : 0;
        internal override int Today => Day;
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
        internal override float WordsWidth(string text, float size, bool plain) => text.Length * size;
        internal override float WordsHeight(string text, float size, bool plain, float width) => size * 1.5f;
    }
}
