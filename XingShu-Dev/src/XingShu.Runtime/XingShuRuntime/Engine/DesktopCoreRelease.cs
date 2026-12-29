using System;
using System.Collections.Generic;

namespace XingShuRuntime.Engine;

/// <summary>Reads the list of the published plugin that the launcher reads as well. It does not touch the game or the network.</summary>
internal static class DesktopCoreRelease
{
    internal const string Address = "https://" + AndroidCoreHotUpdaterCore.OfficialHost + AndroidCoreHotUpdaterCore.RuntimePathPrefix + "core-manifest.json";

    /// <summary>
    /// The published version if it is newer than the one that runs, an empty string if there is nothing to update to,
    /// and null if the list cannot be read. The last one gives the SHA-256 of a file of the game, or null.
    /// </summary>
    internal static string Newer(string json, string platform, string gameVersion, string running, Func<string, string> hashOf)
    {
        if (!(XingShuPluginMetadata.ParseJson((json ?? "").TrimStart('\uFEFF')) is Dictionary<string, object> root)) return null;
        if (Word(root, "formatVersion") != "1") return null;
        string version = Word(root, "runtimeVersion");
        if (version.Length > 64 || Numbers(version).Count == 0) return null;
        if (!root.TryGetValue("release", out object value) || !(value is Dictionary<string, object> release)) return null;
        if (!release.TryGetValue("Platforms", out value) || !(value is List<object> platforms)) return null;
        // Three channels share the name of the game file. After an update of the game nothing tells them apart any more
        // if the folder does not, so then it has to fit every one of them that is listed. The ones of Steam are always known.
        bool unknown = string.Equals(platform, "UNKNOWN", StringComparison.OrdinalIgnoreCase), published = false, newer = Compare(version, running) > 0;
        foreach (object one in platforms)
        {
            if (!(one is Dictionary<string, object> entry)) continue;
            string id = Word(entry, "Id");
            if (unknown ? id.Length == 0 || id.StartsWith("STEAM", StringComparison.OrdinalIgnoreCase) : !string.Equals(id, platform, StringComparison.OrdinalIgnoreCase)) continue;
            // Made for a game that is not here yet. The launcher cannot install it before the game is updated.
            // One for an older game it adapts. That can fail, which only the launcher knows.
            if (!string.IsNullOrEmpty(gameVersion) && Compare(Word(entry, "GameVersion"), gameVersion) > 0) return "";
            // The file itself is what the launcher goes by. A plugin that was published with an old number in it is still the newest.
            string made = Word(entry, "PayloadSha256");
            if (newer && made.Length > 0 && string.Equals(hashOf(Word(entry, "BundleRelativePath")), made, StringComparison.OrdinalIgnoreCase)) return "";
            published = true;
        }
        return published && newer ? version : "";
    }

    // By the numbers in them, as the launcher does it: r9.9 is older than r9.10 and r10.01.
    internal static int Compare(string left, string right)
    {
        List<long> a = Numbers(left), b = Numbers(right);
        for (int i = 0; i < a.Count && i < b.Count; i++)
            if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
        return a.Count.CompareTo(b.Count);
    }

    private static List<long> Numbers(string version)
    {
        var numbers = new List<long>();
        bool inside = false;
        foreach (char c in version ?? "")
        {
            bool digit = c >= '0' && c <= '9';
            if (digit && !inside) numbers.Add(0);
            if (digit) numbers[numbers.Count - 1] = Math.Min(numbers[numbers.Count - 1] * 10 + (c - '0'), int.MaxValue);
            inside = digit;
        }
        return numbers;
    }

    private static string Word(Dictionary<string, object> from, string name) =>
        from.TryGetValue(name, out object value) && value != null ? (Convert.ToString(value) ?? "").Trim() : "";
}
