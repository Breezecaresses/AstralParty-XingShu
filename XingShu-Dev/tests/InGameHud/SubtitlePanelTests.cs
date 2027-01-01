using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;
using XingShuRuntime.Utilities;

// The small panel for the subtitles, and the line that tells what the ball or a key did.
internal static class SubtitlePanelTests
{
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private sealed class FakeWorld : CenterWorld
    {
        internal int Style, Asked;
        internal bool Shown = true, Both, Phone;
        internal float Solid = 90f, Lower;

        internal FakeWorld()
        {
            Store.Switch("voice-subtitle/on", () => Shown, v => Shown = v, true);
            Store.Choice("voice-subtitle/look", () => Style, v => Style = v, 0);
            Store.Slide("voice-subtitle/solid", () => Solid, v => Solid = v, 90f);
            Store.Switch("voice-subtitle/both", () => Both, v => Both = v, false);
        }

        internal override bool IsMobile => Phone;
        internal override float Below(float x, float y, float w, float h)
        {
            Asked++;
            return y + Lower;
        }

        internal override bool Available(CenterFeature feature) => feature.Id == "voice-subtitle";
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
        internal override List<BallSitter> Sitters => new List<BallSitter>();
        internal override int UsualSitter => 0;
        internal override bool UsualKnown => false;
        internal override bool UsualAsked => false;
        internal override float BallStep => 1f;
        internal override string About => "test";
        internal override float WordsWidth(string text, float size, bool plain) => (text?.Length ?? 0) * size * 0.65f;
        internal override float WordsHeight(string text, float size, bool plain, float width) => size * 1.4f;
    }

    private static List<CenterNode> Seen(CenterWindow window, float wide = 1920f)
    {
        var all = new List<CenterNode> { window.Draw(wide, 1080f) };
        for (int i = 0; i < all.Count; i++) all.AddRange(all[i].Children);
        return all;
    }

    private static CenterNode Named(CenterWindow window, string key, float wide = 1920f) => Seen(window, wide).Find(node => node.Key == key);

    private static void Press(CenterWindow window, string says)
    {
        CenterNode found = Seen(window).Find(node => node.Press != null && node.Says != null && node.Says.StartsWith(says, StringComparison.Ordinal));
        Check(found != null, "nothing to press that says " + says);
        found.Press();
    }

    public static void Main()
    {
        Settings();
        Closing();
        Places();
        Line();
        Room();
        Console.WriteLine("PASS: " + _checks + " checks of the panel for the subtitles");
    }

    private static void Settings()
    {
        var world = new FakeWorld();
        var window = new CenterWindow(world);
        Check(Named(window, "window") == null, "nothing is there before it is opened");
        window.TuneOpen = true;
        foreach (string look in new[] { "对话条", "头顶气泡", "右侧发言", "底部字幕" })
        {
            Press(window, look);
            Check(world.Style == Array.IndexOf(new[] { "底部字幕", "对话条", "头顶气泡", "右侧发言" }, look), look + " is set");
        }
        Press(window, "附上日文");
        Check(world.Both, "the Japanese line is set");
        Press(window, "附上日文");
        Check(!world.Both, "and taken away");
        Check(!Seen(window).Any(node => node.Says == "启用"), "no word about being off while it is on");
        world.Shown = false;
        Press(window, "启用");
        Check(world.Shown, "they can be turned on here");
    }

    private static void Closing()
    {
        var window = new CenterWindow(new FakeWorld()) { TuneOpen = true };
        Press(window, "完成");
        Check(!window.TuneOpen && Named(window, "window") == null, "the button closes it");
        window.TuneOpen = true;
        window.Back();
        Check(!window.TuneOpen, "and so does going back");
    }

    private static void Places()
    {
        foreach (bool phone in new[] { false, true })
            foreach (float wide in new[] { 1440f, 1920f, 2340f })
            {
                var world = new FakeWorld { Phone = phone, Shown = false };
                CenterNode panel = Named(new CenterWindow(world) { TuneOpen = true }, "window", wide);
                float right = panel.X + panel.W * panel.Scale, foot = panel.Y + panel.H * panel.Scale;
                Check(panel.X >= 0f && right <= wide && Math.Abs(panel.X + right - wide) < 1f, "in the middle of " + wide);
                Check(panel.Y >= 90f && foot < 540f, "under the rounds and above the middle, where the bubbles are");
            }
    }

    private static void Line()
    {
        var world = new FakeWorld { Lower = 40f };
        var window = new CenterWindow(world);
        window.Tell("帧率上限：120", 2.5f);
        CenterNode word = Named(window, "word");
        Check(window.NewsShown && word.Y == 132f, "it goes where there is room");
        world.Lower = 200f;
        Check(Named(window, "word").Y == 132f && world.Asked == 1, "and stays there while it is read");
        Check(!Seen(window).Any(node => node.Press != null), "it takes no clicks");
        window.Tell("帧率上限：144", 2.5f);
        Check(Named(window, "word").Y == 292f, "the next one looks again");

        window.TuneOpen = true;
        CenterNode panel = Named(window, "window");
        word = Named(window, "word");
        Check(word.Y >= panel.Y + panel.H * panel.Scale, "with a panel open it is under that");
        window.TuneOpen = false;
        window.Open = true;
        Check(Named(window, "word") == null && window.NewsShown, "the large window says it in its own way");
    }

    private static void Room()
    {
        var box = new PanelBox(100f, 92f, 200f, 52f);
        PanelBox At(float y, float high, float x = 0f) => new PanelBox(x, y, 400f, high);
        float Below(params PanelBox[] taken) => NewsRoom.Below(box, taken, 8f, 430f);
        Check(Below() == 92f && Below(At(300f, 50f)) == 92f && Below(At(90f, 50f, 400f)) == 92f, "it stays where nothing is in the way");
        Check(Below(At(80f, 40f)) == 128f, "it goes under what is there");
        Check(Below(At(150f, 50f), At(80f, 40f)) == 208f, "and under what is there then, in whatever order they come");
        Check(Below(At(80f, 320f)) == 92f, "but not as far down as the play");
    }
}
