using System;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The report form on the website, with what the game already knows filled in. The address stays in the history of
/// the browser, so it carries versions only: no account, no file path, no error text.
/// </summary>
internal static class FeedbackLink
{
    /// <summary>The same form inside the launcher, on a computer and on a phone.</summary>
    internal const string InLauncher = "xingshu://feedback";

    private const string Form = "https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/feedback";

    // The form has room for this much; src/shared/feedbackLink.ts of the hub cuts at the same length.
    private const int VersionMost = 48;

    /// <summary>What goes into the field for the version, and onto the clipboard.</summary>
    internal static string Versions(string runtime, string game)
    {
        string both = (string.IsNullOrWhiteSpace(runtime) ? "" : runtime.Trim()) + (string.IsNullOrWhiteSpace(game) ? "" : " / 游戏 " + game.Trim());
        both = both.StartsWith(" / ", StringComparison.Ordinal) ? both.Substring(3) : both;
        return both.Length > VersionMost ? both.Substring(0, VersionMost) : both;
    }

    internal static string Address(string runtime, string game, bool android) =>
        Form + "?write=1&mod=system.runtime&on=" + (android ? "android" : "pc") + "&v=" + Uri.EscapeDataString(Versions(runtime, game));
}
