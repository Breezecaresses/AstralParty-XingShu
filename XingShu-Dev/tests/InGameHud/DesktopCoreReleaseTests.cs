using System;
using XingShuRuntime.Engine;

/// <summary>What the desktop plugin makes of the list of the published plugin. Needs neither the game nor the network.</summary>
internal static class DesktopCoreReleaseTests
{
    private const string Running = "1.0.0-game-ui-r9.02", Newest = "1.0.0-game-ui-r9.05", Game = "3.3.0";
    private static int _failed;

    private static int Main()
    {
        string list = List(Newest, "3.3.0");
        Same("an older plugin is told", Newest, Newer(list, "STEAM_CN", Game, Running));
        Same("the way the channel is written does not matter", Newest, Newer(list, "steam_cn", Game, Running));
        Same("a byte order mark is no fault", Newest, Newer("\uFEFF" + list, "STEAM_CN", Game, Running));
        Same("the newest plugin has nothing to update", "", Newer(list, "STEAM_CN", Game, Newest));
        Same("a plugin that is not published yet has nothing to update", "", Newer(list, "STEAM_CN", Game, "1.0.0-game-ui-r9.06"));

        // The channel.
        Same("a channel without a plugin", "", Newer(list, "STEAM_GLOBAL", Game, Running));
        Same("one of the channels that share a name", Newest, Newer(list, "UNKNOWN", Game, Running));
        Same("one of them, and the plugin is the newest", "", Newer(list, "UNKNOWN", Game, Newest));
        Same("one of them, and it does not fit all of them", "", Newer(list, "UNKNOWN", "3.1.0", Running));
        Same("one of them, and it fits only the first", "", Newer(list.Replace("]}, \"inventory\"", ", {\"Id\": \"BILIBILI\", \"GameVersion\": \"3.4.0\"}]}, \"inventory\""), "UNKNOWN", Game, Running));
        Same("one of them, and only Steam has a plugin", "", Newer(list.Replace("TAPTAP", "STEAM_GLOBAL"), "UNKNOWN", Game, Running));
        Same("one of them, and Steam got the next game first", Newest, Newer(List(Newest, "3.4.0"), "UNKNOWN", Game, Running));

        // The game. A plugin for an older one is adapted by the launcher, one for a game that is still to come cannot be installed.
        Same("a plugin for an older game", Newest, Newer(list, "STEAM_CN", "3.4.0", Running));
        Same("a plugin for a game that is still to come", "", Newer(List(Newest, "3.4.0"), "STEAM_CN", Game, Running));
        Same("only the game of the own channel counts", Newest, Newer(list, "TAPTAP", "3.2.0", Running));
        Same("the version of the game is not known", Newest, Newer(list, "STEAM_CN", "", Running));

        // The newest plugin can say an old number of itself. The file tells.
        Same("the newest file with an old number", "", Newer(list, "STEAM_CN", Game, Running, "AstralParty_CN_Data\\a\\__data", "EB97"));
        Same("another file", Newest, Newer(list, "STEAM_CN", Game, Running, "AstralParty_CN_Data\\a\\__data", "06c8"));
        Same("the newest file of another channel", Newest, Newer(list, "TAPTAP", Game, Running, "AstralParty_CN_Data\\a\\__data", "eb97"));
        Same("a list without the file", Newest, Newer(list.Replace("eb97", ""), "STEAM_CN", Game, Running, "AstralParty_CN_Data\\a\\__data", ""));

        // By the numbers, not by the letters.
        Order("1.0.0-game-ui-r9.05", "1.0.0-game-ui-r9.10");
        Order("1.0.0-game-ui-r9.9", "1.0.0-game-ui-r9.10");
        Order("1.0.0-game-ui-r9.99", "1.0.0-game-ui-r10.00");
        Order("1.0.0-game-ui-r9.05", "1.0.0-game-ui-r9.05.1");
        Order("3.3.0", "3.10.0");
        Order("1.5", "1.9223372036854775809");

        // Lists that cannot be read. Nothing is said about them, and the ball stays as it is.
        foreach (string broken in new[]
        {
            null, "", "<html>502</html>", "[]", "{", list.Substring(0, list.Length / 2), list.Replace("\"formatVersion\": 1", "\"formatVersion\": 2"),
            List("", "3.3.0"), List("latest", "3.3.0"), List(new string('9', 65), "3.3.0"), list.Replace("\"release\"", "\"other\""), list.Replace("\"Platforms\"", "\"Channels\""),
            "{\"formatVersion\": 1, \"runtimeVersion\": \"" + Newest + "\", \"release\": {\"Platforms\": 5}}",
        })
            Same("a list that cannot be read: " + (broken == null ? "none" : broken.Substring(0, Math.Min(40, broken.Length))), null, Newer(broken, "STEAM_CN", Game, Running));
        Same("entries that are none", "", Newer("{\"formatVersion\": 1, \"runtimeVersion\": \"" + Newest + "\", \"release\": {\"Platforms\": [null, 5, {}]}}", "STEAM_CN", Game, Running));

        Same("the ball shows it in short", "r9.05", AndroidCoreHotUpdaterCore.ShortVersionLabel(Newest));
        Same("the list is the one of the launcher", "https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/core-manifest.json", DesktopCoreRelease.Address);
        Console.WriteLine(_failed == 0 ? "DesktopCoreReleaseTests passed" : _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }

    // Like the published one, which also has the files and the modules. TapTap got the last game later.
    private static string List(string version, string game) =>
        "{\"formatVersion\": 1, \"runtimeVersion\": \"" + version + "\", \"pathPrefix\": \"/xingshu-hub/assets/launcher-runtime/r9.05\", \"payloadSizes\": {\"STEAM_CN\": 10973229}, "
        + "\"release\": {\"FormatVersion\": 1, \"RuntimeVersion\": \"" + version + "\", \"Platforms\": ["
        + "{\"Id\": \"STEAM_CN\", \"Label\": \"Steam \\u56fd\\u670d\", \"GameVersion\": \"" + game + "\", \"ResourceVersion\": \"232\", \"BundleRelativePath\": \"AstralParty_CN_Data\\\\a\\\\__data\", \"PayloadSha256\": \"eb97\", \"AcceptedHashes\": [\"06c8\"]}, "
        + "{\"Id\": \"TAPTAP\", \"GameVersion\": \"3.2.0\", \"ResourceVersion\": \"228\"}]}, \"inventory\": [], \"officialModules\": []}";

    private static string Newer(string list, string channel, string game, string running, string path = null, string hash = null) =>
        DesktopCoreRelease.Newer(list, channel, game, running, file => file == path ? hash : null);

    private static void Order(string older, string newer)
    {
        bool right = DesktopCoreRelease.Compare(older, newer) < 0 && DesktopCoreRelease.Compare(newer, older) > 0 && DesktopCoreRelease.Compare(older, older) == 0;
        Same(older + " is older than " + newer, "True", right.ToString());
    }

    private static void Same(string what, string expected, string found)
    {
        if (expected == found) return;
        _failed++;
        Console.WriteLine("FAIL: " + what + ": expected " + (expected ?? "null") + ", found " + (found ?? "null"));
    }
}
