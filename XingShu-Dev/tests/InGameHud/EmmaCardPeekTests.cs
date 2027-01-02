using System;
using System.Collections.Generic;
using XingShuRuntime.Utilities;

// Standalone checks for Emma's card-selection hide-UI policy, eye/tip layout clamping,
// and NativeHideUiPolicy integration for UILoseCardWindow.
internal static class EmmaCardPeekTests
{
    private static int _checks;
    private static readonly List<string> Failed = new List<string>();

    private static void Check(bool cond, string message)
    {
        _checks++;
        if (!cond) Failed.Add(message);
    }

    private static void Near(float actual, float expected, string message)
    {
        Check(Math.Abs(actual - expected) <= 0.5f, message + ": got " + actual + ", expected " + expected);
    }

    public static void Main()
    {
        AttachGating();
        InjectedControlNames();
        Layout16By9();
        LayoutUltrawideAndNarrow();
        NativeHideUiIntegration();

        if (Failed.Count > 0)
        {
            throw new Exception(Failed.Count + " of " + _checks + " failed:\n" + string.Join("\n", Failed));
        }
        Console.WriteLine("PASS: " + _checks + " checks of Emma's card-selection hide-UI eye");
    }

    private static void AttachGating()
    {
        Check(EmmaCardPeekPolicy.ShouldAttach(true, true, true, 308, 4), "attaches for Emma (308) in SelectCard (type=4)");
        Check(!EmmaCardPeekPolicy.ShouldAttach(false, true, true, 308, 4), "blocks when hero-tools module not loaded");
        Check(!EmmaCardPeekPolicy.ShouldAttach(true, false, true, 308, 4), "blocks when Emma setting is off");
        Check(!EmmaCardPeekPolicy.ShouldAttach(true, true, false, 308, 4), "blocks outside running match");
        Check(!EmmaCardPeekPolicy.ShouldAttach(true, true, true, 127, 4), "blocks for Bonnie (127)");
        Check(!EmmaCardPeekPolicy.ShouldAttach(true, true, true, 303, 4), "blocks for Jill (303)");
        Check(!EmmaCardPeekPolicy.ShouldAttach(true, true, true, 0, 4), "blocks when hero id unknown");
        for (int t = 0; t <= 3; t++)
        {
            Check(!EmmaCardPeekPolicy.ShouldAttach(true, true, true, 308, t), "blocks LoseCardWindow mode type=" + t);
        }
        Check(!EmmaCardPeekPolicy.ShouldAttach(true, true, true, 308, -1), "blocks invalid LoseCardWindow type=-1");
        Check(!EmmaCardPeekPolicy.ShouldAttach(true, true, true, 308, 5), "blocks unknown LoseCardWindow type=5");
    }

    private static void InjectedControlNames()
    {
        Check(EmmaCardPeekPolicy.IsInjectedControlName(EmmaCardPeekPolicy.HideButtonChildName), "recognizes hide button name");
        Check(EmmaCardPeekPolicy.IsInjectedControlName(EmmaCardPeekPolicy.ShowButtonChildName), "recognizes show button name");
        Check(EmmaCardPeekPolicy.IsInjectedControlName(EmmaCardPeekPolicy.HideTipChildName), "recognizes txt_HideTip name");
        Check(!EmmaCardPeekPolicy.IsInjectedControlName("list_Card"), "does not treat list_Card as injected");
        Check(!EmmaCardPeekPolicy.IsInjectedControlName("btn_Select"), "does not treat btn_Select as injected");
        Check(!EmmaCardPeekPolicy.IsInjectedControlName("n39"), "does not treat backdrop n39 as injected");
        Check(!EmmaCardPeekPolicy.IsInjectedControlName(null), "handles null name");
        Check(!EmmaCardPeekPolicy.IsInjectedControlName(""), "handles empty name");
    }

    private static void Layout16By9()
    {
        EmmaCardPeekPolicy.ComputeEyePosition(1920f, 1080f, 100f, 100f, out float ex, out float ey);
        Near(ex, 1760f, "1920x1080 eye X matches native RelicWindow");
        Near(ey, 890f, "1920x1080 eye Y matches native RelicWindow");

        EmmaCardPeekPolicy.ComputeHideTipRect(1920f, 1080f, out float tx, out float ty, out float tw, out float th);
        Near(tx, 643f, "1920x1080 txt_HideTip X matches native");
        Near(ty, 729f, "1920x1080 txt_HideTip Y matches native");
        Near(tw, 634f, "1920x1080 txt_HideTip width matches native");
        Near(th, 64f, "1920x1080 txt_HideTip height matches native");
    }

    private static void LayoutUltrawideAndNarrow()
    {
        // 21:9 ultrawide (2560x1080) stays centered near native safe box
        EmmaCardPeekPolicy.ComputeEyePosition(2560f, 1080f, 100f, 100f, out float ux, out float uy);
        Near(ux, 2080f, "ultrawide eye X tracks center offset");
        Near(uy, 890f, "ultrawide eye Y matches");
        Check(ux >= EmmaCardPeekPolicy.ScreenMargin && ux + 100f <= 2560f - EmmaCardPeekPolicy.ScreenMargin, "ultrawide eye inside screen");

        // Narrow 4:3 or split window (1280x1080) clamps inside margin instead of overflowing right edge
        EmmaCardPeekPolicy.ComputeEyePosition(1280f, 1080f, 100f, 100f, out float nx, out float ny);
        Near(nx, 1280f - 100f - EmmaCardPeekPolicy.ScreenMargin, "narrow pane clamps eye X inside right margin");
        Near(ny, 890f, "narrow pane keeps eye Y");

        // Short pane clamps eye Y and tip Y inside bottom margin
        EmmaCardPeekPolicy.ComputeEyePosition(1920f, 720f, 100f, 100f, out float _, out float sy);
        Near(sy, 720f - 100f - EmmaCardPeekPolicy.ScreenMargin, "short pane clamps eye Y inside bottom margin");

        EmmaCardPeekPolicy.ComputeHideTipRect(500f, 400f, out float tx, out float ty, out float tw, out float th);
        Check(tx >= 0f && tx + tw <= 500f + 0.5f, "narrow hide tip stays inside pane width");
        Check(ty >= EmmaCardPeekPolicy.ScreenMargin && ty + th <= 400f - EmmaCardPeekPolicy.ScreenMargin + 0.5f, "short hide tip stays inside pane height");

        // Zero/uninitialized button dimensions fall back to 100x100
        EmmaCardPeekPolicy.ComputeEyePosition(1920f, 1080f, 0f, 0f, out float fx, out float fy);
        Near(fx, 1760f, "fallback width keeps native eye X");
        Near(fy, 890f, "fallback height keeps native eye Y");
    }

    private static void NativeHideUiIntegration()
    {
        Check(!NativeHideUiPolicy.IsHiddenModalComponent("UILoseCardWindow", 0, null, true, false), "UILoseCardWindow Hide=0 is not hidden");
        Check(NativeHideUiPolicy.IsHiddenModalComponent("UILoseCardWindow", 1, null, true, false), "UILoseCardWindow Hide=1 is hidden");
        Check(NativeHideUiPolicy.IsHiddenModalComponent("UILoseCardWindow", 1, null, false, false), "UILoseCardWindow Hide=1 recognized even without txt_HideTip");
        Check(!NativeHideUiPolicy.IsHiddenModalComponent("UILoseCardWindow", null, null, false, false), "UILoseCardWindow without Hide controller is not hidden");
        Check(NativeHideUiPolicy.IsModalBlocking(true, false), "shown LoseCardWindow blocks overlays");
        Check(!NativeHideUiPolicy.IsModalBlocking(true, true), "hidden LoseCardWindow unblocks overlays");
    }
}
