using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.UI.Ball;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
private static void BindLook(CenterStore s)
{
    bool mobile = XingShuMobileUIHelper.IsMobile;
    float ballNormal = mobile ? XingShuConfigKeys.AssistSizeMobileDefault : XingShuConfigKeys.AssistSizeDesktopDefault;

    s.Percent("look/window-size", () => XingShuUICenter.PanelScale, XingShuUICenter.SetPanelScale, XingShuUICenter.CenterScaleDefault);

    s.Choice("look/ball-look",
        () => LookIndex(XingShuConfigService.GetString(XingShuConfigKeys.AssistLook, XingShuConfigKeys.AssistLookDefault)),
        v =>
        {
            XingShuConfigService.SetString(XingShuConfigKeys.AssistLook, BallLook.All[Mathf.Clamp(v, 0, BallLook.All.Length - 1)].Id);
            XingShuConfigService.Save();
            AssistBallGUI.RefreshLook();
        },
        LookIndex(XingShuConfigKeys.AssistLookDefault));

    // The number of a character or a monster, 0 for the character that is played most.
    s.Slide("look/ball-figure", () => BallFigures.Chosen, v => BallFigures.Chosen = Mathf.RoundToInt(v), XingShuConfigKeys.AssistFigureDefault);

    // Size() holds the limits of the ball itself: a phone never goes below 48.
    s.Slide("look/ball-size",
        () => AssistBallPolicy.Size(XingShuConfigService.GetFloat(XingShuConfigKeys.AssistSize, ballNormal), mobile, false),
        v =>
        {
            // The step that looks like the usual size is the usual size.
            float step = AssistBallGUI.SizeStep;
            if (Mathf.RoundToInt(v / step) == Mathf.RoundToInt(ballNormal / step)) v = ballNormal;
            XingShuConfigService.SetFloat(XingShuConfigKeys.AssistSize, AssistBallPolicy.Size(v, mobile, false));
            XingShuConfigService.Save();
            AssistBallGUI.RefreshFromConfig();
        },
        ballNormal);

    s.Percent("look/ball-solid",
        () => XingShuMobileUIHelper.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.AssistAlpha, XingShuConfigKeys.AssistAlphaDefault),
            XingShuConfigKeys.AssistAlphaMin, XingShuConfigKeys.AssistAlphaMax, XingShuConfigKeys.AssistAlphaDefault),
        v =>
        {
            XingShuConfigService.SetFloat(XingShuConfigKeys.AssistAlpha, v);
            XingShuConfigService.Save();
            AssistBallGUI.RefreshFromConfig();
        },
        XingShuConfigKeys.AssistAlphaDefault);

    s.Switch("look/ball-hide",
        () => XingShuConfigService.GetBool(XingShuConfigKeys.AssistAutoHide, XingShuConfigKeys.AssistAutoHideDefault),
        v =>
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.AssistAutoHide, v);
            XingShuConfigService.Save();
            if (AssistBallGUI.Instance != null) AssistBallGUI.Instance.SetAutoHide(v);
            else AssistBallGUI.RefreshFromConfig();
        },
        XingShuConfigKeys.AssistAutoHideDefault);

    s.Switch("look/ball-greeting",
        () => XingShuConfigService.GetBool(XingShuConfigKeys.AssistGreeting, XingShuConfigKeys.AssistGreetingDefault),
        v =>
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.AssistGreeting, v);
            XingShuConfigService.Save();
            AssistBallGUI.RefreshLook();
        },
        XingShuConfigKeys.AssistGreetingDefault);

    s.Switch("look/medal-show",
        () => XingShuConfigService.GetBool(XingShuConfigKeys.AssistMedalShow, XingShuConfigKeys.AssistMedalShowDefault),
        v =>
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.AssistMedalShow, v);
            XingShuConfigService.Save();
            AssistBallGUI.RefreshLook();
        },
        XingShuConfigKeys.AssistMedalShowDefault);

    // The old page could also make the ball larger as a whole, up to three times.
    s.Also("look", () =>
    {
        float was = XingShuConfigService.GetFloat(XingShuConfigKeys.AssistDesktopScale, XingShuConfigKeys.AssistDesktopScaleDefault);
        if (mobile || Mathf.Abs(was - XingShuConfigKeys.AssistDesktopScaleDefault) < .005f) return null;
        KeepBallScale(XingShuConfigKeys.AssistDesktopScaleDefault);
        return () => KeepBallScale(was);
    });
}

private static int LookIndex(string id) => Array.IndexOf(BallLook.All, BallLook.Find(id));

private static void KeepBallScale(float scale)
{
    XingShuConfigService.SetFloat(XingShuConfigKeys.AssistDesktopScale, scale);
    XingShuConfigService.Save();
    AssistBallGUI.RefreshFromConfig();
}
}
