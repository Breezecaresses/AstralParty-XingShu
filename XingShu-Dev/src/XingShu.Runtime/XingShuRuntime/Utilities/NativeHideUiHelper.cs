using System;
using System.Collections.Generic;
using FairyGUI;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Runtime bridge for detecting native "隐藏UI" modal windows and preventing their
/// non-interactive prompt banner (txt_HideTip) or full-screen opaque container
/// (UILandDivinationWindow / UIFight_LaunchPK) from blocking camera panning or
/// teammate inline hand-card interaction.
/// </summary>
internal static class NativeHideUiHelper
{
    private static int _lastMaintainFrame = -1;
    private static readonly List<GComponent> _divinationPassthrough = new List<GComponent>(2);

    internal static bool IsHiddenModalComponent(GObject obj)
    {
        if (!(obj is GComponent comp) || comp.isDisposed)
        {
            return false;
        }

        string typeName = comp.GetType().Name;
        Controller hideCtrl = comp.GetController("Hide");
        Controller hideUiCtrl = comp.GetController("HideUI");
        bool hasHideTip = comp.GetChild("txt_HideTip") != null;

        int? fightStepIndex = null;
        bool hasLaunchPk = false;
        bool launchPkOpaque = true;
        int? launchPkHideIndex = null;
        if (comp is UIFightWindow fightUi)
        {
            fightStepIndex = fightUi.step != null ? (int?)fightUi.step.selectedIndex : null;
            UIFight_LaunchPK launchPk = fightUi.com_LaunchPK;
            if (launchPk != null && !launchPk.isDisposed)
            {
                hasLaunchPk = true;
                launchPkOpaque = launchPk.opaque;
                launchPkHideIndex = launchPk.Hide != null ? (int?)launchPk.Hide.selectedIndex : null;
            }
        }

        return NativeHideUiPolicy.IsHiddenModalComponent(
            typeName,
            hideCtrl != null ? (int?)hideCtrl.selectedIndex : null,
            hideUiCtrl != null ? (int?)hideUiCtrl.selectedIndex : null,
            hasHideTip,
            comp.opaque,
            fightStepIndex,
            hasLaunchPk,
            launchPkOpaque,
            launchPkHideIndex);
    }

    internal static bool IsWindowInHideUi(Window window)
    {
        if (window == null || window.isDisposed || window.contentPane == null || window.contentPane.isDisposed)
        {
            return false;
        }
        return IsHiddenModalComponent(window.contentPane);
    }

    internal static void MaintainHiddenWindowPassthrough()
    {
        int frame = Time.frameCount;
        if (_lastMaintainFrame == frame)
        {
            return;
        }
        _lastMaintainFrame = frame;

        try
        {
            GRoot root = GRoot.inst;
            if (root != null)
            {
                int count = root.numChildren;
                for (int i = 0; i < count; i++)
                {
                    Window win = root.GetChildAt(i) as Window;
                    if (win == null || win.isDisposed || !win.onStage || !win.visible || win.contentPane == null || win.contentPane.isDisposed)
                    {
                        continue;
                    }
                    if (!IsWindowInHideUi(win))
                    {
                        if (win.contentPane is UIFightWindow shownFight && shownFight.com_LaunchPK != null && !shownFight.com_LaunchPK.isDisposed
                            && shownFight.com_LaunchPK.Hide != null && shownFight.com_LaunchPK.Hide.selectedIndex == 0
                            && !shownFight.com_LaunchPK.opaque)
                        {
                            shownFight.com_LaunchPK.opaque = true;
                        }
                        continue;
                    }

                    GComponent pane = win.contentPane;
                    GObject hideTip = pane.GetChild("txt_HideTip");
                    if (hideTip != null && !hideTip.isDisposed && hideTip.touchable)
                    {
                        hideTip.touchable = false;
                    }

                    if (pane is UIFightWindow fightUi && fightUi.com_LaunchPK != null && !fightUi.com_LaunchPK.isDisposed)
                    {
                        UIFight_LaunchPK launchPk = fightUi.com_LaunchPK;
                        GObject launchTip = launchPk.txt_HideTip ?? launchPk.GetChild("txt_HideTip");
                        if (launchTip != null && !launchTip.isDisposed && launchTip.touchable)
                        {
                            launchTip.touchable = false;
                        }
                        if (launchPk.Hide != null && launchPk.Hide.selectedIndex != 0 && launchPk.opaque)
                        {
                            launchPk.opaque = false;
                        }
                    }
                    else if (pane is UILandDivinationWindow divUi && divUi.opaque)
                    {
                        divUi.opaque = false;
                        if (!_divinationPassthrough.Contains(divUi))
                        {
                            _divinationPassthrough.Add(divUi);
                        }
                    }
                }
            }

            for (int i = _divinationPassthrough.Count - 1; i >= 0; i--)
            {
                GComponent tracked = _divinationPassthrough[i];
                if (tracked == null || tracked.isDisposed)
                {
                    _divinationPassthrough.RemoveAt(i);
                    continue;
                }
                if (!tracked.onStage || !tracked.visible || !IsHiddenModalComponent(tracked))
                {
                    tracked.opaque = true;
                    _divinationPassthrough.RemoveAt(i);
                }
            }
        }
        catch
        {
        }
    }
}
