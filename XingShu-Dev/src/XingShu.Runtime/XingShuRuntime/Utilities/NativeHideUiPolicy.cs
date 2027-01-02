using System;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Pure classification policy for native Astral Party modal windows that support
/// the in-battle "隐藏UI" eye-toggle mode.
/// </summary>
internal static class NativeHideUiPolicy
{
    /// <summary>
    /// Returns true if a FightWindow is currently in the pre-battle LaunchPK step
    /// and toggled into hidden-UI state.
    /// In Fight_fui, step pages are: 0:无, 1:发起挑战 (com_LaunchPK), 2:玩家出场,
    /// 3:选择卡牌, 4:投掷骰子, 5:战略选择, 6:结果.
    /// </summary>
    internal static bool IsFightWindowLaunchPkHidden(int? stepIndex, bool hasLaunchPk, bool launchPkOpaque, int? launchPkHideIndex)
    {
        if (!hasLaunchPk)
        {
            return false;
        }
        bool inLaunchStep = !stepIndex.HasValue || stepIndex.Value == 0 || stepIndex.Value == 1;
        if (!inLaunchStep)
        {
            return false;
        }
        return launchPkHideIndex.HasValue ? launchPkHideIndex.Value != 0 : !launchPkOpaque;
    }

    /// <summary>
    /// Returns true when the given FairyGUI component represents a native modal
    /// window or LaunchPK sub-panel currently toggled into "隐藏UI" mode.
    /// </summary>
    internal static bool IsHiddenModalComponent(
        string typeName,
        int? hideIndex,
        int? hideUiIndex,
        bool hasHideTip,
        bool componentOpaque,
        int? fightStepIndex = null,
        bool hasLaunchPk = false,
        bool launchPkOpaque = true,
        int? launchPkHideIndex = null)
    {
        if (string.IsNullOrEmpty(typeName))
        {
            return false;
        }
        if (string.Equals(typeName, "UIFight_LaunchPK", StringComparison.Ordinal))
        {
            return hideIndex.HasValue ? hideIndex.Value != 0 : !componentOpaque;
        }
        if (string.Equals(typeName, "UIFightWindow", StringComparison.Ordinal))
        {
            return IsFightWindowLaunchPkHidden(fightStepIndex, hasLaunchPk, launchPkOpaque, launchPkHideIndex);
        }
        if (string.Equals(typeName, "UILandDivinationWindow", StringComparison.Ordinal))
        {
            return hideUiIndex.HasValue && hideUiIndex.Value == 0;
        }
        if (string.Equals(typeName, "UIBattleSelectMonsterWindow", StringComparison.Ordinal)
            || string.Equals(typeName, "UIRelicWindow", StringComparison.Ordinal)
            || string.Equals(typeName, "UILandShopWindow", StringComparison.Ordinal)
            || string.Equals(typeName, "UILandBuildShopWindow", StringComparison.Ordinal)
            || string.Equals(typeName, "UILandRelicWindow", StringComparison.Ordinal)
            || string.Equals(typeName, "UILandPursuitWindow", StringComparison.Ordinal)
            || string.Equals(typeName, "UILandVendorWindow", StringComparison.Ordinal)
            || string.Equals(typeName, "UIATMWindow", StringComparison.Ordinal)
            || string.Equals(typeName, "UILoseCardWindow", StringComparison.Ordinal))
        {
            return hideIndex.HasValue && hideIndex.Value != 0;
        }
        if (hasHideTip && hideIndex.HasValue && hideIndex.Value != 0)
        {
            return true;
        }
        return false;
    }

    /// <summary>
    /// A blocking modal type ceases to block board overlays while it is in native HideUI mode.
    /// </summary>
    internal static bool IsModalBlocking(bool isBlockingType, bool isInHideUi)
    {
        return isBlockingType && !isInHideUi;
    }
}
