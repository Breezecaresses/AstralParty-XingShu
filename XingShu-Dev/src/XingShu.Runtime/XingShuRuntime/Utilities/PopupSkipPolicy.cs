using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
    internal enum PopupSkipStage
    {
        Notice = 0,
        AutoStart = 1,
        HomePopups = 2,
        Done = 3
    }

    internal struct PopupSkipOptions
    {
        internal bool Enabled;
        internal bool SkipNotice;
        internal bool AutoClickStart;
        internal bool SkipCollabPopups;
        internal bool SkipPromoAndGift;
    }

    /// <summary>
    /// Pure, Unity-free startup popup-skip state policy and safety blocklist for <c>popup-skip-boost</c>.
    /// Guarantees that payment, compliance, credit-warning, match-ready, and generic system dialogs
    /// are NEVER dismissed, and that the state machine halts permanently once cold start finishes.
    /// </summary>
    internal static class PopupSkipPolicy
    {
        internal const int PanelTypeHome = 14;
        internal const int PanelTypeProductRecommendation = 25;
        internal const int PanelTypeStore = 26;
        internal const int PanelTypeActivityComeback = 51;
        internal const int PanelTypeMgwtStore = 62;

        private static readonly HashSet<string> ProtectedWindowNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "CreditWarningWindow",
            "PurchaseWindow",
            "MatchSuccessWindow",
            "MessageBoxWindow",
            "UserAgreementWindow",
            "RegisterAgeWindow",
            "RechargeTipWindow",
            "AccountInfoWindow",
            "SettingWindow",
            "LoadingWindow",
            "GuideWindow",
            "TutorialWindow",
            "PlayerRenameWindow",
            "InviteWindow",
            "MatchInfoWindow",
            "RoomTermsWindow"
        };

        private static readonly HashSet<string> CollabWindowNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "WitchWeaponWindow",
            "VA11HallAWindow",
            "NGOStoreWindow",
            "MGWTStoreWindow",
            "ActivityPopupWindow",
            "NoticeWindow"
        };

        private static readonly HashSet<string> PromoGiftWindowNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "SignInWindow",
            "Anniversary_2ndWindow"
        };

        private static readonly HashSet<int> UserNavigationPanelTypes = new HashSet<int>
        {
            15, // RoomList
            16, // RoomWait
            17, // RoomHero
            18, // Bag
            19, // Mail
            20, // Gacha
            21, // Fashion
            22, // Task
            23, // Hero
            27, // Friend
            28, // Watch
            29, // BattlePass
            30, // MatchEntrance
            31, // Match
            32, // Campaign
            33, // SoloLevel
            34, // TrainingLevel
            54, // GuildDiscovery
            55, // Guild
            201, // BattleInfo
            202, // BattlePlayer
            203, // HandCard
            204, // BattleSettlement
            206, // SinglePlayerStart
            207, // SinglePlayer
        };

        internal static bool IsProtectedWindowTypeName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return true;
            return ProtectedWindowNames.Contains(typeName);
        }

        internal static bool IsBlockingLoginModal(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            return typeName == "MessageBoxWindow"
                || typeName == "UserAgreementWindow"
                || typeName == "RegisterAgeWindow"
                || typeName == "CreditWarningWindow"
                || typeName == "PurchaseWindow";
        }

        internal static bool IsUserNavigationPanel(int panelTypeValue)
        {
            return UserNavigationPanelTypes.Contains(panelTypeValue);
        }

        internal static bool ShouldSkipHomeMessageType(string typeName, PopupSkipOptions options)
        {
            if (!options.Enabled || string.IsNullOrEmpty(typeName)) return false;
            if (typeName == "HomeMessage_Collaborate")
            {
                return options.SkipCollabPopups;
            }
            if (typeName == "HomeMessage_7DailyGiftPVP"
                || typeName == "HomeMessage_7DailyGiftPVE"
                || typeName == "HomeMessage_MonthCard"
                || typeName == "HomeMessage_Comeback"
                || typeName == "NewYearSignIn")
            {
                return options.SkipPromoAndGift;
            }
            return false;
        }

        internal static bool ShouldDismissLobbyPanel(int panelTypeValue, string typeName, PopupSkipOptions options)
        {
            if (!options.Enabled) return false;
            if (panelTypeValue == PanelTypeMgwtStore || string.Equals(typeName, "MGWTStorePanel", StringComparison.Ordinal))
            {
                return options.SkipCollabPopups;
            }
            if (panelTypeValue == PanelTypeProductRecommendation || string.Equals(typeName, "ProductRecommendationPanel", StringComparison.Ordinal))
            {
                return options.SkipCollabPopups;
            }
            if (panelTypeValue == PanelTypeActivityComeback || string.Equals(typeName, "ActivityComebackPanel", StringComparison.Ordinal))
            {
                return options.SkipPromoAndGift;
            }
            return false;
        }

        internal static bool ShouldDismissLobbyWindow(string typeName, PopupSkipOptions options)
        {
            if (!options.Enabled || string.IsNullOrEmpty(typeName)) return false;
            if (IsProtectedWindowTypeName(typeName)) return false;
            if (CollabWindowNames.Contains(typeName)) return options.SkipCollabPopups;
            if (PromoGiftWindowNames.Contains(typeName)) return options.SkipPromoAndGift;
            return false;
        }

        /// <summary>
        /// Scores candidate UGUI/FairyGUI child button names for safely closing a NoticeWindow.
        /// Rejects purchase/confirm/download buttons with negative score so we never misclick CTAs.
        /// </summary>
        internal static int RankCloseButtonName(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            string lower = name.ToLowerInvariant();
            if (lower.Contains("buy") || lower.Contains("pay") || lower.Contains("purchase")
                || lower.Contains("recharge") || lower.Contains("download") || lower.Contains("link")
                || lower.Contains("jump") || lower.Contains("goto") || lower.Contains("confirm")
                || lower.Contains("sure") || lower.Contains("agree"))
            {
                return -1;
            }
            if (lower == "close" || lower == "btn_close" || lower == "closebtn" || lower == "button_close") return 4;
            if (lower.Contains("close") || lower.Contains("return") || lower.Contains("back")) return 3;
            if (name.Contains("关闭") || name.Contains("返回")) return 2;
            if (lower.Contains("mask") || lower == "bg" || lower.Contains("bg_mask")) return 1;
            return 0;
        }

        internal static bool ShouldTriggerAutoStart(
            PopupSkipStage stage,
            PopupSkipOptions options,
            bool rootTouchable,
            bool hasBlockingModal,
            bool startButtonReady,
            bool isCnInteraction,
            bool hasSdkSid,
            float elapsedSinceSdkReady,
            int attempts,
            float elapsedSinceLastAttempt)
        {
            if (!options.Enabled || !options.AutoClickStart) return false;
            if (stage != PopupSkipStage.AutoStart) return false;
            if (!rootTouchable || hasBlockingModal || !startButtonReady) return false;
            if (attempts >= 2) return false;
            if (attempts > 0 && elapsedSinceLastAttempt < 2.0f) return false;
            if (isCnInteraction)
            {
                if (!hasSdkSid) return false;
                if (elapsedSinceSdkReady < 0.25f) return false;
            }
            return true;
        }

        internal static PopupSkipStage ResolveStageAfterAutoStartTimeout(PopupSkipOptions options)
        {
            if (!options.Enabled) return PopupSkipStage.Done;
            if (options.SkipCollabPopups || options.SkipPromoAndGift) return PopupSkipStage.HomePopups;
            return PopupSkipStage.Done;
        }

        internal static bool ShouldFastForwardToHomePopups(int panelTypeValue, string panelTypeName, PopupSkipOptions options)
        {
            if (!options.Enabled) return false;
            if (panelTypeValue == PanelTypeHome || string.Equals(panelTypeName, "HomePanel", StringComparison.Ordinal))
            {
                return true;
            }
            return ShouldDismissLobbyPanel(panelTypeValue, panelTypeName, options);
        }

        internal static PopupSkipStage ResolveInitialStage(PopupSkipOptions options)
        {
            if (!options.Enabled) return PopupSkipStage.Done;
            if (options.SkipNotice) return PopupSkipStage.Notice;
            if (options.AutoClickStart) return PopupSkipStage.AutoStart;
            if (options.SkipCollabPopups || options.SkipPromoAndGift) return PopupSkipStage.HomePopups;
            return PopupSkipStage.Done;
        }

        internal static string DescribeStage(PopupSkipStage stage)
        {
            switch (stage)
            {
                case PopupSkipStage.Notice: return "等待/跳过登录公告";
                case PopupSkipStage.AutoStart: return "等待 SDK 就绪并自动开始";
                case PopupSkipStage.HomePopups: return "首进大厅弹窗清理窗口";
                default: return "本次启动已完成（已停机，零后台占用）";
            }
        }
    }
}
