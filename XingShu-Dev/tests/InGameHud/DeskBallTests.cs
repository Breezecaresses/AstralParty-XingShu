using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.Utilities;

// The ball on the desk: when the launcher is told, what it may ask for, and when the ball comes back by itself.
internal static class DeskBallTests
{
    private static int _checks, _failed;

    private static void Check(bool good, string label)
    {
        _checks++;
        if (good) return;
        _failed++;
        Console.WriteLine("FAIL: " + label);
    }

    private static readonly string[] Forbidden = { "password", "secret", "accessToken" };

    private static int[] Ink(int color)
    {
        int[] ink = Enumerable.Repeat(-1, 256).ToArray();
        ink[17] = color;
        return ink;
    }

    private static DeskBallSight Sight() => new DeskBallSight
    {
        Ready = true, Shown = true, Speed = "", Look = "duck", Figure = 0, Usual = 107, Size = 64f, Alpha = .9f,
        X = .9f, Y = .1f, W = .03f, H = .06f, Sits = 107, Ink = null, Quick = Quick(false),
    };

    private static List<DeskSwitch> Quick(bool on) => new List<DeskSwitch>
    {
        new DeskSwitch { Id = "game-speed", Name = "加速", On = on }, new DeskSwitch { Id = "hand-monitor", Name = "队友手牌", On = true },
    };

    private static void News()
    {
        var news = new DeskBallNews(Forbidden);
        DeskBallSight now = Sight();
        Dictionary<string, object> said = news.Tell(now, false);
        Check(said != null && string.Join(" ", said.Keys) == "ready shown hidden turn speed look figure usual size alpha x y w h quick", "the first one has all in it");
        Check(!said.ContainsKey("cells"), "the picture is not there yet");
        now.Quick = Quick(false);
        Check(news.Tell(now, false) == null, "nothing new");
        Check(news.Tell(now, true) != null, "asked for");

        now.Ink = Ink(0x0A0B0C);
        said = news.Tell(now, false);
        var cells = said?["cells"] as Dictionary<string, object>;
        string all = cells?["cells"] as string;
        Check(all != null && (int)cells["id"] == 107 && all.Length == 256 * 6, "the picture has come");
        Check(all != null && all.Substring(17 * 6, 6) == "0A0B0C" && all.Replace(".", "") == "0A0B0C", "every cell has its place");
        said = news.Tell(now, true);
        Check(said != null && !said.ContainsKey("cells"), "the picture goes once");
        now.Sits = 108;
        now.Figure = 108;
        now.Ink = null;
        said = news.Tell(now, false);
        Check(said != null && !said.ContainsKey("cells") && (int)said["figure"] == 108, "another one, still loading");
        now.Ink = Ink(1);
        Check(news.Tell(now, false)?.ContainsKey("cells") == true, "and there");
        news.Forget();
        said = news.Tell(now, false);
        Check(said != null && said.ContainsKey("cells") && said.ContainsKey("quick"), "a new launcher gets all of it");
    }

    private static void Changes()
    {
        var news = new DeskBallNews(Forbidden);
        DeskBallSight now = Sight();
        news.Tell(now, false);
        void Is(bool told, string label) => Check(news.Tell(now, false) != null == told, label);
        now.X += .004f;
        Is(false, "a small step");
        now.X += .004f;
        Is(true, "two of them, counted from the last message");
        now.Y += .01f;
        Is(true, "further down");
        now.W += .01f;
        Is(true, "wider");
        now.Shown = false;
        Is(true, "put away");
        now.Hidden = true;
        Is(true, "hidden");
        now.Turn = true;
        Is(true, "waits for the player");
        now.Speed = "1.5x";
        Is(true, "faster");
        now.Look = "ufo";
        Is(true, "another look");
        now.Usual = 101;
        Is(true, "another one is played most");
        now.Size = 72f;
        Is(true, "larger");
        now.Alpha = .8f;
        Is(true, "fainter");
        now.Quick = Quick(true);
        Is(true, "a switch");
        now.Quick = null;
        Is(true, "the switches are gone");
        Check(!news.Tell(now, true).ContainsKey("quick"), "and nothing is said about them");
        now.X = float.NaN;
        now.H = float.PositiveInfinity;
        Dictionary<string, object> said = news.Tell(now, true);
        Check((float)said["x"] == 0f && (float)said["h"] == 0f, "there is no word for what is not a number");
        Is(false, "and it does not change all the time");
        now.Quick = new List<DeskSwitch>
        {
            new DeskSwitch { Id = "plugin:a", Name = "My Secret Helper" }, new DeskSwitch { Id = "plugin:password.b", Name = "b" }, new DeskSwitch { Id = "plugin:c", Name = "c" },
        };
        var quick = (List<object>)news.Tell(now, false)["quick"];
        Check(quick.Count == 1 && (string)((Dictionary<string, object>)quick[0])["id"] == "plugin:c", "what the launcher would throw the message away for");
    }

    private static DeskBallOrder Read(params object[] said)
    {
        var payload = new Dictionary<string, object>();
        for (int i = 0; i < said.Length; i += 2) payload[(string)said[i]] = said[i + 1];
        return DeskBallOrder.Read(payload, id => id == "duck" || id == "ufo", id => id == 107);
    }

    private static void Orders()
    {
        DeskBallOrder order = Read("shown", false, "look", "ufo", "figure", 107L, "tell", true,
            "switches", new Dictionary<string, object> { ["game-speed"] = true, ["hand-monitor"] = false, ["x"] = 1L, [""] = true });
        Check(order.Shown == false && order.Look == "ufo" && order.Figure == 107 && order.Tell, "several things at once");
        Check(order.Switches.Count == 2 && order.Switches[0].Key == "game-speed" && order.Switches[0].Value && !order.Switches[1].Value, "the switches");
        order = Read();
        Check(order.Shown == null && order.Look == null && order.Figure == null && order.Switches.Count == 0 && !order.Tell, "nothing");
        order = Read("shown", "false", "look", "tank", "figure", 999L, "switches", "all", "tell", 1L);
        Check(order.Shown == null && order.Look == null && order.Figure == null && order.Switches.Count == 0 && !order.Tell, "nothing that makes sense");
        Check(Read("figure", 0L).Figure == 0, "the one that is played most");
        Check(Read("figure", -1L).Figure == null && Read("figure", 1L << 40).Figure == null && Read("figure", 1.5).Figure == null, "no such number");
        Check(Read("shown", true).Shown == true, "back into the game");
        Check(DeskBallOrder.Read(null, _ => true, _ => true).Shown == null, "without anything in it");
    }

    private static void Return()
    {
        var back = new DeskBallReturn();
        Check(!back.Due(false, false, true, 0), "it is here");
        Check(!back.Due(true, true, false, 1), "the player is elsewhere");
        Check(back.Due(true, false, false, 2), "the launcher is gone");
        Check(!back.Due(true, true, true, 10), "the player is back");
        Check(!back.Due(true, true, true, 12.9), "the launcher has some time");
        Check(!back.Due(true, true, false, 12.95) && !back.Due(true, true, true, 13) && !back.Due(true, true, true, 15.9), "a short look counts anew");
        Check(back.Due(true, true, true, 16), "nobody has said anything");
        Check(!back.Due(false, true, true, 17) && !back.Due(true, true, true, 18), "and the next time");
    }

    private static int Main()
    {
        News();
        Changes();
        Orders();
        Return();
        Console.WriteLine(_failed == 0 ? _checks + " checks passed" : _failed + " of " + _checks + " checks failed");
        return _failed == 0 ? 0 : 1;
    }
}
