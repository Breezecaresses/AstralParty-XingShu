using System;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone settings page for "局内查看主页" (Tab 42, <c>battle-profile</c>).
    /// </summary>
    internal sealed class XingShuBattleProfileView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _enabledToggle;
        private Toggle _detailBtnToggle;
        private Toggle _leftCardToggle;
        private Toggle _heroSelectToggle;
        private Text _statusText;
        private XingShuPanelPlaceRows _place;
        private int _shown = -1;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuBattleProfileView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_BattleProfile", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "BattleProfileScrollView", out GameObject content);

            const float placeAt = 210f;
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "Card_BattleProfile", placeAt + XingShuPanelPlaceRows.Height + 12f);

            Text title = XingShuUIFactory.CreateText(card, "Title", "局内查看主页", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 26f));

            _enabledToggle = XingShuUIFactory.CreateToggle(card, "EnableBattleProfile", "开启局内主页", BattleProfileRuntime.IsEnabled,
                v => { if (!_suppressCallbacks) BattleProfileRuntime.IsEnabled = v; });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(160f, 32f));

            Text desc = XingShuUIFactory.CreateText(card, "Desc",
                "对局、观战、回放与选人阶段直接打开任意真人玩家的官方个人主页，方便加好友、改备注、拉黑、复制 UID 与查看战绩。局内会自动隐藏「播放回放 / 跳转进度 / 聊天」等易退出战局的危险按钮。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 42f, 40f, 40f);

            _detailBtnToggle = XingShuUIFactory.CreateToggle(card, "DetailBtnToggle", "在玩家属性窗内显示「个人主页」按钮",
                BattleProfileRuntime.ShowInDetailWindow,
                v => { if (!_suppressCallbacks) BattleProfileRuntime.ShowInDetailWindow = v; });
            XingShuViewCardHelper.PlaceTopLeft(_detailBtnToggle.GetComponent<RectTransform>(), new Vector2(20f, -92f), new Vector2(380f, 30f));

            _leftCardToggle = XingShuUIFactory.CreateToggle(card, "LeftCardBtnToggle", "在左侧玩家栏头像旁显示快捷主页角标",
                BattleProfileRuntime.ShowOnLeftCards,
                v => { if (!_suppressCallbacks) BattleProfileRuntime.ShowOnLeftCards = v; });
            XingShuViewCardHelper.PlaceTopLeft(_leftCardToggle.GetComponent<RectTransform>(), new Vector2(20f, -128f), new Vector2(380f, 30f));

            _heroSelectToggle = XingShuUIFactory.CreateToggle(card, "HeroSelectBtnToggle", "选人界面也显示「主页」按钮",
                BattleProfileRuntime.ShowInHeroSelect,
                v => { if (!_suppressCallbacks) BattleProfileRuntime.ShowInHeroSelect = v; });
            XingShuViewCardHelper.PlaceTopLeft(_heroSelectToggle.GetComponent<RectTransform>(), new Vector2(20f, -164f), new Vector2(320f, 30f));

            _place = new XingShuPanelPlaceRows(card, "ProfilePlace", "主页角标", PanelPlace.Profile, placeAt);

            // Card 2: Runtime status & safety guarantee
            GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_BattleProfileInfo", 136f);
            Text infoTitle = XingShuUIFactory.CreateText(infoCard, "InfoTitle", "状态与安全护盾", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -12f), new Vector2(260f, 24f));

            _statusText = XingShuUIFactory.CreateText(infoCard, "StatusText", BattleProfileRuntime.StatusText, 12, XingShuUITheme.NumericAccent, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 42f, 22f, 40f);

            Text safetyNote = XingShuUIFactory.CreateText(infoCard, "SafetyNote",
                "• 自动跳过人机玩家，对局结束离开场景时自动收起主页窗口；支持修改备注、加好友、同意/拒绝、解除好友、拉黑、复制 UID、查看生涯与战绩详情、复制回放号及举报。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(safetyNote.rectTransform, 68f, 54f, 40f);
        }

        internal void UpdateSync()
        {
            _place.Sync();
            if (_statusText != null)
            {
                string st = BattleProfileRuntime.StatusText;
                if (_statusText.text != st) _statusText.text = st;
            }

            bool on = BattleProfileRuntime.IsEnabled;
            bool detail = BattleProfileRuntime.ShowInDetailWindow;
            bool left = BattleProfileRuntime.ShowOnLeftCards;
            bool hero = BattleProfileRuntime.ShowInHeroSelect;
            int now = (on ? 1 : 0) | (detail ? 2 : 0) | (left ? 4 : 0) | (hero ? 8 : 0);
            if (_shown == now) return;
            _shown = now;

            _suppressCallbacks = true;
            if (_enabledToggle != null) _enabledToggle.isOn = on;
            if (_detailBtnToggle != null) _detailBtnToggle.isOn = detail;
            if (_leftCardToggle != null) _leftCardToggle.isOn = left;
            if (_heroSelectToggle != null) _heroSelectToggle.isOn = hero;
            _suppressCallbacks = false;
        }
    }
}
