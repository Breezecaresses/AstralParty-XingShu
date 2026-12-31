using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.UI.Center;
using XingShuRuntime.Utilities;

// The page for skipping things on its own: what its main switch turns on, and what it has to leave to the player.
internal static class AutoSkipPageTests
{
    private static readonly string[] Poor = { "cards", "chips", "candy", "plants" }, ByHand = { "shop", "monster" };
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private sealed class FakeWorld : CenterWorld
    {
        internal readonly HashSet<string> On = new HashSet<string>();
        internal bool Asks = true;

        internal FakeWorld()
        {
            foreach (string id in Poor.Concat(ByHand))
                Store.Switch("auto-skip/" + id, () => On.Contains(id), v => { if (v) On.Add(id); else On.Remove(id); }, Array.IndexOf(Poor, id) >= 0);
            Store.Switch("auto-skip/ask", () => Asks, v => Asks = v, true);
        }

        internal override bool Available(CenterFeature feature) => feature.Id == "auto-skip";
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

    public static void Main()
    {
        var world = new FakeWorld();
        var window = new CenterWindow(world) { Open = true };
        CenterFeature page = CenterCatalog.Features.First(feature => feature.Id == "auto-skip");
        window.Choose(page.Id);
        bool Only(params string[] ids) => world.On.SetEquals(ids);

        Check(!window.IsOn(page), "nothing is on at first, whether it would ask or not");
        window.Flip(page);
        Check(Only(Poor), "the main switch turns on what never costs anybody anything, and nothing else");
        window.Flip(page);
        Check(Only() && world.Asks, "and off, but not the question");
        world.Asks = false;
        window.Flip(page);
        Check(Only(Poor) && !world.Asks, "and on, and the question stays as the player wants it");

        world.On.Clear();
        world.On.Add("shop");
        window.Flip(page);
        window.Flip(page);
        Check(Only("shop"), "off and on again brings back what was on");

        window.Flip(page);
        Reset(window);
        Check(Only(Poor) && world.Asks, "the defaults are the four that never cost anybody anything, and to be asked");
        world.On.Clear();
        window.Flip(page);
        Check(Only(Poor), "and what was on before them is forgotten");

        world.On.Clear();
        world.On.Add("shop");
        window.Flip(page);
        world.On.Add("shop");
        window.Draw(1920, 1080);
        // In a match, without this window.
        world.On.Remove("shop");
        window.Draw(1920, 1080);
        window.Flip(page);
        Check(Only(Poor), "what the player has turned off by hand stays off");
        Console.WriteLine("PASS: " + _checks + " auto skip page checks");
    }

    private static void Reset(CenterWindow window)
    {
        var all = new List<CenterNode> { window.Draw(1920, 1080) };
        for (int i = 0; i < all.Count; i++) all.AddRange(all[i].Children);
        CenterNode hit = all.FirstOrDefault(node => node.Press != null && node.Says != null && node.Says.StartsWith("恢复默认", StringComparison.Ordinal));
        Check(hit != null, "the page can go back to its defaults");
        hit.Press();
    }
}
