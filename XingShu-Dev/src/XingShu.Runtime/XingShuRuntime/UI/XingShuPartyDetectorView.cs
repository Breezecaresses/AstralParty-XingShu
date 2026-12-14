using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Party / Premade Detector (组队开黑查询, Tab 32, <c>party-detector</c>).
    /// Shows exact room party groupings ("哪个跟哪个是组队的") with evidence and display toggles.
    /// </summary>
    internal sealed class XingShuPartyDetectorView
    {
        private readonly GameObject _root;
        private Toggle _enabledToggle;
        private Toggle _showRoomToggle;
        private Toggle _showBattleToggle;
        private Toggle _showBannerToggle;
        private Toggle _showSoloToggle;
        private Toggle _cloudToggle;
        private Text _statusText;
        private Text _rosterText;
        private double _nextRefresh;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuPartyDetectorView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_PartyDetector", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "PartyDetectorScrollView", out GameObject content);

            // Card 1: 开关与显示位置设置
            GameObject ctrlCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_PartyDetectorSettings", 252f);
            Text title = XingShuUIFactory.CreateText(ctrlCard, "Title", "组队与开黑关系识别（哪个跟哪个组队）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(460f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyDetectorEnabled", "开启识别", PartyDetectorRuntime.IsEnabled,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetEnabled(v); });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(150f, 32f));

            Text desc = XingShuUIFactory.CreateText(ctrlCard, "Description",
                "联合实时房间官方组队字段、近期同场战绩图谱（含非对称可见战绩交叉还原）与同星社关系，通过并查集自动将开黑队友分色标为「A组」「B组」，直观展示谁与谁组队。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 48f, 44f, 40f);

            _showRoomToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowRoom", "房间/选人卡显示组队标", PartyDetectorRuntime.ShowInRoom,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowInRoom(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showRoomToggle.GetComponent<RectTransform>(), new Vector2(20f, -100f), new Vector2(250f, 30f));

            _showBattleToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowBattle", "局内角色框显示分组标", PartyDetectorRuntime.ShowInBattle,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowInBattle(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showBattleToggle.GetComponent<RectTransform>(), new Vector2(290f, -100f), new Vector2(250f, 30f));

            _showBannerToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowBanner", "房间顶部显示组队总览横幅", PartyDetectorRuntime.ShowRoomBanner,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowRoomBanner(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showBannerToggle.GetComponent<RectTransform>(), new Vector2(20f, -138f), new Vector2(260f, 30f));

            _showSoloToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowSolo", "单排玩家也显示 [单排] 标签", PartyDetectorRuntime.ShowSoloTag,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowSoloTag(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showSoloToggle.GetComponent<RectTransform>(), new Vector2(290f, -138f), new Vector2(260f, 30f));

            _cloudToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyCloudToggle", "云端深度查询（近期同场战绩 + 星社）", PartyDetectorRuntime.CloudEnabled,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetCloudEnabled(v); });
            XingShuViewCardHelper.PlaceTopLeft(_cloudToggle.GetComponent<RectTransform>(), new Vector2(20f, -176f), new Vector2(360f, 30f));

            Button refreshBtn = XingShuViewCardHelper.CreateActionButton(ctrlCard, "PartyRefreshNow", "立即刷新查询",
                () => { PartyDetectorRuntime.RefreshNow(); _nextRefresh = 0; UpdateSync(); }, 132f, 32f, 12);
            XingShuViewCardHelper.PlaceTopRight(refreshBtn.GetComponent<RectTransform>(), new Vector2(-20f, -176f), new Vector2(132f, 32f));

            _statusText = XingShuUIFactory.CreateText(ctrlCard, "CloudStatus", "", 11, XingShuUITheme.MutedText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 218f, 24f, 40f);

            // Card 2: 当前房间组队关系实时详情
            GameObject rosterCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_PartyRosterResult", 340f);
            Text rosterTitle = XingShuUIFactory.CreateText(rosterCard, "Title", "当前房间 / 对局组队明细", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(rosterTitle.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 24f));

            _rosterText = XingShuUIFactory.CreateText(rosterCard, "RosterBody", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _rosterText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_rosterText.rectTransform, 44f, 282f, 40f);
        }

        internal void UpdateSync()
        {
            _suppressCallbacks = true;
            if (_enabledToggle != null) _enabledToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.IsEnabled);
            if (_showRoomToggle != null) _showRoomToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowInRoom);
            if (_showBattleToggle != null) _showBattleToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowInBattle);
            if (_showBannerToggle != null) _showBannerToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowRoomBanner);
            if (_showSoloToggle != null) _showSoloToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowSoloTag);
            if (_cloudToggle != null) _cloudToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.CloudEnabled);
            _suppressCallbacks = false;

            double now = ThinkingClock.RealSeconds();
            if (now >= _nextRefresh)
            {
                _nextRefresh = now + 0.35;
                if (_statusText != null)
                {
                    string st = "查询状态：" + PartyDetectorRuntime.CloudStatusLine;
                    if (_statusText.text != st) _statusText.text = st;
                }
                if (_rosterText != null)
                {
                    string body = PartyDetectorRuntime.StatusSummary;
                    if (_rosterText.text != body) _rosterText.text = body;
                }
            }
        }
    }
}
