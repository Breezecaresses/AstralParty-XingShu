using System;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Pure policy and layout math for Emma's (Hero 308, 樱羽艾玛) card-selection
/// ("可能性", SelectCardC2S 5403 -> LoseCardWindow type=4) hide-UI eye toggle.
/// Kept free of UnityEngine/FairyGUI types so standalone unit tests can compile it directly.
/// </summary>
internal static class EmmaCardPeekPolicy
{
    internal const int EmmaHeroId = 308;
    internal const int SelectCardTypeIndex = 4;

    internal const string CommonInternalPackage = "Common_Internal";
    internal const string HideButtonItem = "Button_Hide";
    internal const string ShowButtonItem = "Button_Show";
    internal const string HideButtonUrl = "ui://1ov1i0v9r1ee9g";
    internal const string ShowButtonUrl = "ui://1ov1i0v9r1ee9f";

    internal const string HideControllerName = "Hide";
    internal const string HideTipChildName = "txt_HideTip";
    internal const string HideButtonChildName = "XINGSHU_EmmaEyeHide";
    internal const string ShowButtonChildName = "XINGSHU_EmmaEyeShow";

    internal const int HideTipLocalId = 11023;
    internal const string FallbackHideTipText = "界面已隐藏，点击右下角眼睛恢复";
    internal const string HideButtonTitle = "隐藏";
    internal const string ShowButtonTitle = "显示";

    // Native 1920x1080 design coordinates matching RelicWindow / LandRelicWindow.
    internal const float DesignWidth = 1920f;
    internal const float DesignHeight = 1080f;
    internal const float EyeDesignX = 1760f;
    internal const float EyeDesignY = 890f;
    internal const float EyeWidth = 100f;
    internal const float EyeHeight = 100f;

    // Native txt_HideTip rect matching LandShopWindow / RelicWindow / BattleSelectMonsterWindow.
    internal const float HideTipDesignY = 729f;
    internal const float HideTipWidth = 634f;
    internal const float HideTipHeight = 64f;
    internal const float ScreenMargin = 24f;

    /// <summary>
    /// Attaches the eye button only when the hero-tools module is allowed, the Emma setting is enabled,
    /// the local player is playing Emma (308) in a running match, and LoseCardWindow is in SelectCard mode (type=4).
    /// </summary>
    internal static bool ShouldAttach(bool moduleAllowed, bool enabled, bool inMatch, int selfHeroId, int loseCardTypeIndex)
    {
        return moduleAllowed
            && enabled
            && inMatch
            && selfHeroId == EmmaHeroId
            && loseCardTypeIndex == SelectCardTypeIndex;
    }

    internal static bool IsInjectedControlName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        return string.Equals(name, HideButtonChildName, StringComparison.Ordinal)
            || string.Equals(name, ShowButtonChildName, StringComparison.Ordinal)
            || string.Equals(name, HideTipChildName, StringComparison.Ordinal);
    }

    /// <summary>
    /// Computes the eye button top-left position inside <see cref="UI.UILoseCardWindow"/>
    /// using the same center-anchored offset as native RelicWindow / LandRelicWindow,
    /// clamped inside safe margins for ultrawide monitors and mobile aspect ratios.
    /// </summary>
    internal static void ComputeEyePosition(float paneWidth, float paneHeight, float buttonWidth, float buttonHeight, out float x, out float y)
    {
        float bw = buttonWidth > 1f ? buttonWidth : EyeWidth;
        float bh = buttonHeight > 1f ? buttonHeight : EyeHeight;
        float pw = paneWidth > 0f ? paneWidth : DesignWidth;
        float ph = paneHeight > 0f ? paneHeight : DesignHeight;

        float rawX = pw * 0.5f + (EyeDesignX - DesignWidth * 0.5f);
        float rawY = ph * 0.5f + (EyeDesignY - DesignHeight * 0.5f);

        float maxX = Math.Max(ScreenMargin, pw - bw - ScreenMargin);
        float maxY = Math.Max(ScreenMargin, ph - bh - ScreenMargin);
        x = Clamp(rawX, ScreenMargin, maxX);
        y = Clamp(rawY, ScreenMargin, maxY);
    }

    /// <summary>
    /// Computes the centered native-style hide tip banner rect inside <see cref="UI.UILoseCardWindow"/>.
    /// </summary>
    internal static void ComputeHideTipRect(float paneWidth, float paneHeight, out float x, out float y, out float width, out float height)
    {
        float pw = paneWidth > 0f ? paneWidth : DesignWidth;
        float ph = paneHeight > 0f ? paneHeight : DesignHeight;

        width = Math.Min(HideTipWidth, Math.Max(200f, pw - ScreenMargin * 2f));
        height = HideTipHeight;
        x = (pw - width) * 0.5f;

        float rawY = ph * 0.5f + (HideTipDesignY - DesignHeight * 0.5f);
        float maxY = Math.Max(ScreenMargin, ph - height - ScreenMargin);
        y = Clamp(rawY, ScreenMargin, maxY);
    }

    private static float Clamp(float value, float min, float max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}
