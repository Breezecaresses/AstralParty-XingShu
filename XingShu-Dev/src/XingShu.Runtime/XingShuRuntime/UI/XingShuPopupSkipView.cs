using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Official settings page for Startup Popup Skip &amp; Fast Entry (弹窗跳过加速, Tab 40, <c>popup-skip-boost</c>).
    /// Styled in latest XingShu Glass v2 + Native UI Dual Skin across Windows PC and Android PE.
    /// </summary>
    internal sealed class XingShuPopupSkipView
    {
        private readonly GameObject _root;
        private Toggle _enabledToggle;
        private Toggle _skipNoticeToggle;
        private Toggle _autoStartToggle;
        private Toggle _skipCollabToggle;
        private Toggle _skipPromoGiftToggle;
        private Text _statusText;

        private bool _suppressCallbacks;
        private int _lastRevision = -1;
        private bool _lastGlass;
        private bool _hasSyncedOnce;
        private string _lastStatus = "";

        internal GameObject Root => _root;

        internal XingShuPopupSkipView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_PopupSkip", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "PopupSkipScrollView", out GameObject content);

            // Card 1: Master Switch + Live Startup Telemetry
            GameObject headerCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_PopupSkipHeader", 118f, featureHeader: true);
            Text title = XingShuUIFactory.CreateText(headerCard, "Title", "弹窗跳过加速", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(300f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(headerCard, "PopupSkipEnabled", "启用加速", PopupSkipRuntime.IsEnabled, val =>
            {
                if (_suppressCallbacks) return;
                PopupSkipRuntime.SetEnabled(val);
                UpdateSync();
            });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(142f, 32f));

            _statusText = XingShuUIFactory.CreateText(headerCard, "Status", "", 12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 48f, 56f, 40f);

            // Card 2: Per-Stage Controls
            GameObject rulesCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_PopupSkipRules", 224f);
            Text rTitle = XingShuUIFactory.CreateText(rulesCard, "RulesTitle", "冷启动跳过项目（下次启动生效）", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(rTitle.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 26f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(rulesCard, "ResetPopupSkipBtn", "恢复默认", () =>
            {
                PopupSkipRuntime.ResetDefaults();
                UpdateSync();
            }, 96f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(96f, 30f));

            _skipNoticeToggle = XingShuUIFactory.CreateToggle(rulesCard, "SkipNoticeToggle", "自动关闭启动时的官方公告窗（走原生关闭按钮回调，不卡登录流程）", PopupSkipRuntime.SkipNotice, val =>
            {
                if (_suppressCallbacks) return;
                PopupSkipRuntime.SetSkipNotice(val);
                UpdateSync();
            });
            XingShuViewCardHelper.PlaceTopLeft(_skipNoticeToggle.GetComponent<RectTransform>(), new Vector2(20f, -52f), new Vector2(580f, 32f));

            _autoStartToggle = XingShuUIFactory.CreateToggle(rulesCard, "AutoStartToggle", "登录页就绪后自动点击「开始游戏」（自动等待 SDK 静默登录，不顶登录窗）", PopupSkipRuntime.AutoClickStart, val =>
            {
                if (_suppressCallbacks) return;
                PopupSkipRuntime.SetAutoClickStart(val);
                UpdateSync();
            });
            XingShuViewCardHelper.PlaceTopLeft(_autoStartToggle.GetComponent<RectTransform>(), new Vector2(20f, -92f), new Vector2(580f, 32f));

            _skipCollabToggle = XingShuUIFactory.CreateToggle(rulesCard, "SkipCollabToggle", "跳过首次进入大厅的联动与推荐弹窗（通用清理大厅弹窗队列，适配后续档期）", PopupSkipRuntime.SkipCollabPopups, val =>
            {
                if (_suppressCallbacks) return;
                PopupSkipRuntime.SetSkipCollabPopups(val);
                UpdateSync();
            });
            XingShuViewCardHelper.PlaceTopLeft(_skipCollabToggle.GetComponent<RectTransform>(), new Vector2(20f, -132f), new Vector2(580f, 32f));

            _skipPromoGiftToggle = XingShuUIFactory.CreateToggle(rulesCard, "SkipPromoGiftToggle", "同时跳过首进 7 日礼包、月卡续费提示、回归与新年签到弹窗（默认关闭）", PopupSkipRuntime.SkipPromoAndGift, val =>
            {
                if (_suppressCallbacks) return;
                PopupSkipRuntime.SetSkipPromoAndGift(val);
                UpdateSync();
            });
            XingShuViewCardHelper.PlaceTopLeft(_skipPromoGiftToggle.GetComponent<RectTransform>(), new Vector2(20f, -172f), new Vector2(580f, 32f));

            // Card 3: Safety Guardrails & Credits
            GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_PopupSkipInfo", 132f);
            Text infoTitle = XingShuUIFactory.CreateText(infoCard, "InfoTitle", "安全保护机制与致谢", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -12f), new Vector2(260f, 24f));

            Text infoBody = XingShuUIFactory.CreateText(
                infoCard,
                "InfoBody",
                "• 一次性冷启动状态机：完成开屏与首进大厅处理（或你主动打开房间/匹配/背包等任意界面）后永久停机，整局剩余时间零后台轮询，绝不会误关你手动点开的商城或活动页。\n• 安全红线：永远不会自动关闭「信誉警告」「支付购买」「匹配确认」「用户协议 / 适龄提示」或「系统异常确认框」。\n• 灵感参考致谢：AutoDismiss (rs)，由星枢双端全渠道原生重构。",
                12,
                XingShuUITheme.SecondaryText,
                TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(infoBody.rectTransform, 40f, 82f, 40f);
        }

        internal void UpdateSync()
        {
            bool glass = XingShuGlassSkin.IsDarkSurfaceActive;
            int rev = PopupSkipRuntime.StateRevision;
            string status = PopupSkipRuntime.GetStatusSummary();

            if (_statusText != null && _lastStatus != status)
            {
                _lastStatus = status;
                _statusText.text = status;
            }

            if (_hasSyncedOnce && _lastRevision == rev && _lastGlass == glass) return;
            _hasSyncedOnce = true;
            _lastRevision = rev;
            _lastGlass = glass;

            _suppressCallbacks = true;
            try
            {
                if (_enabledToggle != null) _enabledToggle.SetIsOnWithoutNotify(PopupSkipRuntime.IsEnabled);
                if (_skipNoticeToggle != null) _skipNoticeToggle.SetIsOnWithoutNotify(PopupSkipRuntime.SkipNotice);
                if (_autoStartToggle != null) _autoStartToggle.SetIsOnWithoutNotify(PopupSkipRuntime.AutoClickStart);
                if (_skipCollabToggle != null) _skipCollabToggle.SetIsOnWithoutNotify(PopupSkipRuntime.SkipCollabPopups);
                if (_skipPromoGiftToggle != null) _skipPromoGiftToggle.SetIsOnWithoutNotify(PopupSkipRuntime.SkipPromoAndGift);
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }
    }
}
