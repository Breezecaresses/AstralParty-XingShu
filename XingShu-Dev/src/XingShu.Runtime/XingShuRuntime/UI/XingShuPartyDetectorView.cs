using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Party / Premade Detector (组队开黑查询, Tab 32, <c>party-detector</c>).
    /// Explains the tags, holds their switches and lists who is partied with whom, and why.
    /// </summary>
    internal sealed class XingShuPartyDetectorView
    {
        private readonly GameObject _root;
        private Toggle _enabledToggle;
        private Toggle _showRoomToggle;
        private Toggle _showBattleToggle;
        private Toggle _showBannerToggle;
        private Toggle _showSoloToggle;
        private Toggle _showToolToggle;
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

            // Card 1: 说明和开关
            GameObject ctrlCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_PartyDetectorSettings", 268f);
            Text title = XingShuUIFactory.CreateText(ctrlCard, "Title", "组队与插件识别（谁一起组队 / 是否使用插件）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(460f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyDetectorEnabled", "启用", PartyDetectorRuntime.IsEnabled,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetEnabled(v); });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(150f, 32f));

            Text desc = XingShuUIFactory.CreateText(ctrlCard, "Description",
                "标出谁和谁一起组队（同色为同组），同时识别同房玩家是否使用星枢（星枢在线/星枢用户）或检测到协议特征的其他模组/插件启动器",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft, FontStyle.Normal, HorizontalWrapMode.Wrap);
            // Two lines in a narrow window.
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 42f, 34f, 40f);

            _showRoomToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowRoom", "在房间和选人界面显示", PartyDetectorRuntime.ShowInRoom,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowInRoom(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showRoomToggle.GetComponent<RectTransform>(), new Vector2(20f, -78f), new Vector2(250f, 30f));

            _showBattleToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowBattle", "在对局的左侧玩家栏显示", PartyDetectorRuntime.ShowInBattle,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowInBattle(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showBattleToggle.GetComponent<RectTransform>(), new Vector2(290f, -78f), new Vector2(250f, 30f));

            _showBannerToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowBanner", "上一项关掉时，在房间顶部汇总", PartyDetectorRuntime.ShowRoomBanner,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowRoomBanner(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showBannerToggle.GetComponent<RectTransform>(), new Vector2(20f, -114f), new Vector2(260f, 30f));

            _showSoloToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowSolo", "没有组队的玩家标“单排”", PartyDetectorRuntime.ShowSoloTag,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowSoloTag(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showSoloToggle.GetComponent<RectTransform>(), new Vector2(290f, -114f), new Vector2(260f, 30f));

            _showToolToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyShowToolTag", "识别星枢与其他模组/插件启动器", PartyDetectorRuntime.ShowToolTag,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetShowToolTag(v); });
            XingShuViewCardHelper.PlaceTopLeft(_showToolToggle.GetComponent<RectTransform>(), new Vector2(20f, -150f), new Vector2(360f, 30f));

            _cloudToggle = XingShuUIFactory.CreateToggle(ctrlCard, "PartyCloudToggle", "联网查询近期同场战绩、星社与星枢在线", PartyDetectorRuntime.CloudEnabled,
                v => { if (!_suppressCallbacks) PartyDetectorRuntime.SetCloudEnabled(v); });
            XingShuViewCardHelper.PlaceTopLeft(_cloudToggle.GetComponent<RectTransform>(), new Vector2(20f, -186f), new Vector2(380f, 30f));

            Button refreshBtn = XingShuViewCardHelper.CreateActionButton(ctrlCard, "PartyRefreshNow", "重新查询",
                () => { PartyDetectorRuntime.RefreshNow(); _nextRefresh = 0; UpdateSync(); }, 132f, 32f, 12);
            XingShuViewCardHelper.PlaceTopRight(refreshBtn.GetComponent<RectTransform>(), new Vector2(-20f, -186f), new Vector2(132f, 32f));

            _statusText = XingShuUIFactory.CreateText(ctrlCard, "CloudStatus", "", 11, XingShuUITheme.MutedText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 228f, 24f, 40f);

            // Card 2: 当前房间的结果
            GameObject rosterCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_PartyRosterResult", 400f);
            Text rosterTitle = XingShuUIFactory.CreateText(rosterCard, "Title", "当前房间的组队与插件识别", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(rosterTitle.rectTransform, new Vector2(20f, -12f), new Vector2(360f, 24f));

            _rosterText = XingShuUIFactory.CreateText(rosterCard, "RosterBody", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _rosterText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_rosterText.rectTransform, 44f, 342f, 40f);
        }

        internal void UpdateSync()
        {
            _suppressCallbacks = true;
            if (_enabledToggle != null) _enabledToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.IsEnabled);
            if (_showRoomToggle != null) _showRoomToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowInRoom);
            if (_showBattleToggle != null) _showBattleToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowInBattle);
            if (_showBannerToggle != null) _showBannerToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowRoomBanner);
            if (_showSoloToggle != null) _showSoloToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowSoloTag);
            if (_showToolToggle != null) _showToolToggle.SetIsOnWithoutNotify(PartyDetectorRuntime.ShowToolTag);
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
