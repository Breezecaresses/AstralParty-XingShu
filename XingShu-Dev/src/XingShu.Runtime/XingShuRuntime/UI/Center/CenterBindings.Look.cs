using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
private static void BindLook(CenterStore s)
{
    bool mobile = XingShuMobileUIHelper.IsMobile;
    float ballNormal = mobile ? XingShuConfigKeys.AssistSizeMobileDefault : XingShuConfigKeys.AssistSizeDesktopDefault;

    s.Percent("look/window-size", () => XingShuUICenter.PanelScale, XingShuUICenter.SetPanelScale, XingShuUICenter.CenterScaleDefault);

    // Size() holds the limits of the ball itself: a phone never goes below 48.
    s.Slide("look/ball-size",
        () => AssistBallPolicy.Size(XingShuConfigService.GetFloat(XingShuConfigKeys.AssistSize, ballNormal), mobile, false),
        v =>
        {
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

    // The old page could also make the ball larger as a whole, up to three times.
    s.Also("look", () =>
    {
        float was = XingShuConfigService.GetFloat(XingShuConfigKeys.AssistDesktopScale, XingShuConfigKeys.AssistDesktopScaleDefault);
        if (mobile || Mathf.Abs(was - XingShuConfigKeys.AssistDesktopScaleDefault) < .005f) return null;
        KeepBallScale(XingShuConfigKeys.AssistDesktopScaleDefault);
        return () => KeepBallScale(was);
    });
}

private static void KeepBallScale(float scale)
{
    XingShuConfigService.SetFloat(XingShuConfigKeys.AssistDesktopScale, scale);
    XingShuConfigService.Save();
    AssistBallGUI.RefreshFromConfig();
}
}
