using System;
using XingShuRuntime.Social;
using XingShuRuntime.Utilities;
using FairyGUI;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Auto Praise (结算自动点赞, Tab 20, <c>auto-praise</c>).
    /// </summary>
    internal sealed class XingShuAutoPraiseView
    {
        // One of the two icons to choose from.
        private sealed class Choice
        {
            internal bool Bless;
            internal Button Button;
            internal RawImage Picture;
        }

        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private readonly Choice[] _choices = new Choice[2];
        private Action _afterChoicePeek;
        private Toggle _autoPraiseToggle;
        private XingShuPanelPlaceRows _place;
        private int _shown = -1;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuAutoPraiseView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_AutoPraise", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "AutoPraiseScrollView", out GameObject content);

            const float placeAt = 128f;
            GameObject praiseCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_AutoPraise", placeAt + XingShuPanelPlaceRows.Height + 6f);
            Text praiseTitle = XingShuUIFactory.CreateText(praiseCard, "PraiseTitle", "结算自动点赞", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(praiseTitle.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 24f));

            Text praiseDesc = XingShuUIFactory.CreateText(praiseCard, "PraiseDesc",
                "在对局里点击玩家的点赞图标，选择结算时是否为其点赞：彩色表示会点赞，再次点击可取消。人机玩家没有点赞图标",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(praiseDesc.rectTransform, 38f, 20f, 40f);

            _autoPraiseToggle = XingShuUIFactory.CreateToggle(praiseCard, "AutoPraiseToggle", "开启点赞", XingShuAutoPraise.IsEnabled,
                v => { if (!_suppressCallbacks) XingShuAutoPraise.IsEnabled = v; });
            XingShuViewCardHelper.PlaceTopRight(_autoPraiseToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(150f, 32f));

            Text iconLabel = XingShuUIFactory.CreateText(praiseCard, "PraiseIconLabel", "图标样式", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(iconLabel.rectTransform, new Vector2(20f, -70f), new Vector2(76f, 44f));
            _choices[0] = AddChoice(praiseCard, "PraiseIconThumb", "点赞", false, 104f);
            _choices[1] = AddChoice(praiseCard, "PraiseIconBless", "祝", true, 232f);
            _afterChoicePeek = _peek.After(_choices[0].Button, _choices[1].Button);

            _place = new XingShuPanelPlaceRows(praiseCard, "LikePlace", "点赞图标", PanelPlace.Like, placeAt);
        }

        private Choice AddChoice(GameObject card, string id, string label, bool bless, float x)
        {
            var choice = new Choice { Bless = bless };
            choice.Button = XingShuViewCardHelper.CreateActionButton(card, id, label,
                () => { XingShuAutoPraise.Bless = bless; UpdateSync(); _afterChoicePeek?.Invoke(); }, 120f, 44f, 14);
            XingShuViewCardHelper.PlaceTopLeft(choice.Button.GetComponent<RectTransform>(), new Vector2(x, -70f), new Vector2(120f, 44f));
            choice.Button.GetComponentInChildren<Text>().rectTransform.offsetMin = new Vector2(40f, 0f);

            choice.Picture = XingShuUIFactory.CreateUIObject("Picture", choice.Button.gameObject).AddComponent<RawImage>();
            choice.Picture.raycastTarget = false;
            RectTransform picture = choice.Picture.rectTransform;
            picture.anchorMin = picture.anchorMax = picture.pivot = new Vector2(0f, .5f);
            picture.anchoredPosition = new Vector2(12f, 0f);
            picture.sizeDelta = new Vector2(34f, 34f);
            return choice;
        }

        internal void UpdateSync()
        {
            _place.Sync();
            // The pictures belong to the panel, which lets go of them after a match.
            foreach (Choice choice in _choices)
            {
                NTexture picture = choice.Bless ? PlayerPanelArt.Bless(true) : PlayerPanelArt.Thumb(true);
                bool ready = picture != null;
                if (choice.Picture.enabled != ready) choice.Picture.enabled = ready;
                if (!ready || choice.Picture.texture == picture.nativeTexture) continue;
                choice.Picture.texture = picture.nativeTexture;
                choice.Picture.uvRect = picture.uvRect;
            }

            bool enabled = XingShuAutoPraise.IsEnabled, bless = XingShuAutoPraise.Bless;
            // Other colours of the glass look count as well, see XingShuTickList.Sync.
            int now = (enabled ? 1 : 0) + (bless ? 2 : 0) + 4 * XingShuGlassSkin.PaletteRevision;
            if (_shown == now) return;
            _shown = now;
            _suppressCallbacks = true;
            _autoPraiseToggle.isOn = enabled;
            _suppressCallbacks = false;
            foreach (Choice choice in _choices) XingShuTickList.Choose(choice.Button, choice.Bless == bless);
        }
    }
}
