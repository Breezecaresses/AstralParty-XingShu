#if !XINGSHU_ANDROID_PREVIEW
using UnityEngine;
using XingShu.Bridge;
#endif

namespace XingShuRuntime.Utilities;

/// <summary>The way from the game to the guide in the launcher that shows the hands of the others.</summary>
internal static class HandsGuideLink
{
    internal const string Guide = "xingshu://hands", ModPage = "xingshu://mod/hand-monitor";

    // A launcher that is open but too old for the guide would answer with its first page.
    // A closed one is started by Windows, and cannot be asked before.
    internal static string Address(bool open, bool hasGuide) => open && !hasGuide ? ModPage : Guide;

    /// <summary>There is no launcher on a phone, so nothing happens there.</summary>
    internal static void Open()
    {
#if !XINGSHU_ANDROID_PREVIEW
        XingShuBridgeClient hub = XingShuBridgeClient.Instance;
        Application.OpenURL(Address(hub.IsConnected && hub.IsHandshakeComplete, hub.HubHasHandsGuide));
#endif
    }
}
