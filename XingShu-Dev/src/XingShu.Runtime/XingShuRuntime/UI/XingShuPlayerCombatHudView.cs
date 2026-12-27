using System;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Player Combat Status HUD (角色状态, Tab 16).
    /// </summary>
    internal sealed class XingShuPlayerCombatHudView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _playerHudEnabledToggle;
        private Toggle _playerHudHeadToggle;
        private Toggle _playerHudAvatarToggle;
        private Toggle _playerHudNamesToggle;
        private Toggle _playerHudStripDeltaToggle;
        private Toggle _playerHudCdToggle;
        private Toggle _playerHudHpToggle;
        private Toggle _playerHudAtkDefToggle;
        private Toggle _playerHudMoveToggle;
        private Toggle _playerHudFigureToggle;
        private Slider _playerHudScaleSlider;
        private Slider _playerHudHeadOffYSlider;
        private Text _playerHudScaleText;
        private Text _playerHudHeadOffYText;
        private XingShuPanelPlaceRows _stripPlace;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuPlayerCombatHudView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_PlayerCombatHud", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "PlayerCombatHudScrollView", out GameObject content);

            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "PlayerCombatStatusHudCard", 286f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "角色状态显示（头顶与左侧玩家栏）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(450f, 26f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "头顶秒表内的数字为技能冷却的剩余回合，对勾为可用，问号为未知；三角旁的数字为攻防增减，已计入前面的数值",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 40f, 20f, 40f);

            _playerHudEnabledToggle = XingShuUIFactory.CreateToggle(card, "EnablePlayerCombatHud", "显示状态", PlayerCombatStatusHud.IsEnabled,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_playerHudEnabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(165f, 34f));

            _playerHudHeadToggle = XingShuUIFactory.CreateToggle(card, "PlayerHudHeadToggle", "棋盘头顶(锁)", PlayerCombatStatusHud.ShowHead,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetShowHead(value); });
            XingShuViewCardHelper.PlaceTopLeft(_playerHudHeadToggle.GetComponent<RectTransform>(), new Vector2(20f, -64f), new Vector2(140f, 30f));
            Text headHint = XingShuUIFactory.CreateText(card, "PlayerHudHeadHint", "PVE 收起提示时头顶不显示，左侧玩家栏不受影响",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            headHint.rectTransform.anchorMin = new Vector2(0f, 1f);
            headHint.rectTransform.anchorMax = new Vector2(1f, 1f);
            headHint.rectTransform.offsetMin = new Vector2(174f, -94f);
            headHint.rectTransform.offsetMax = new Vector2(-136f, -64f);

            Action afterReset = null;
            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetPlayerHudLayout", "恢复默认",
                () => { PlayerCombatStatusHud.ResetLayout(); UpdateSync(); afterReset?.Invoke(); }, 104f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -64f), new Vector2(104f, 30f));
            afterReset = _peek.After(resetBtn);

            GameObject toggleRow = XingShuUIFactory.CreateUIObject("PlayerHudToggleRow", card);
            XingShuViewCardHelper.PlaceStretchTop(toggleRow.GetComponent<RectTransform>(), 102f, 30f, 40f);
            HorizontalLayoutGroup toggleHlg = toggleRow.AddComponent<HorizontalLayoutGroup>();
            toggleHlg.spacing = 8f;
            toggleHlg.childAlignment = TextAnchor.MiddleLeft;
            toggleHlg.childControlWidth = true;
            toggleHlg.childControlHeight = true;
            toggleHlg.childForceExpandWidth = true;
            toggleHlg.childForceExpandHeight = true;

            _playerHudCdToggle = XingShuUIFactory.CreateToggle(toggleRow, "PlayerHudCdToggle", "冷却 CD", PlayerCombatStatusHud.ShowCd,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetShowCd(value); });
            _playerHudHpToggle = XingShuUIFactory.CreateToggle(toggleRow, "PlayerHudHpToggle", "头顶 HP", PlayerCombatStatusHud.ShowHp,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetShowHp(value); });
            _playerHudAtkDefToggle = XingShuUIFactory.CreateToggle(toggleRow, "PlayerHudAtkDefToggle", "角色攻防", PlayerCombatStatusHud.ShowAtkDef,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetShowAtkDef(value); });
            _playerHudMoveToggle = XingShuUIFactory.CreateToggle(toggleRow, "PlayerHudMoveToggle", "额外移速", PlayerCombatStatusHud.ShowMove,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetShowMove(value); });
            _playerHudFigureToggle = XingShuUIFactory.CreateToggle(toggleRow, "PlayerHudFigureToggle", "头顶头像", PlayerCombatStatusHud.ShowFigure,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetShowFigure(value); });

            Text figureHint = XingShuUIFactory.CreateText(card, "PlayerHudFigureHint", "角色的像素头像，便于辨认；头顶只有秒表时不显示",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(figureHint.rectTransform, 136f, 20f, 40f);

            XingShuViewCardHelper.AddPercentSliderRow(card, "PlayerHudScale", "头顶显示大小（60%–180%）", 164f,
                XingShuConfigKeys.PlayerCombatHudScaleMin, XingShuConfigKeys.PlayerCombatHudScaleMax,
                PlayerCombatStatusHud.Scale,
                v => { PlayerCombatStatusHud.SetScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _playerHudScaleSlider, out _playerHudScaleText, _peek);

            XingShuViewCardHelper.AddSliderRow(card, "PlayerHudHeadOffY", "棋盘头顶高度偏移 Y（-120–120 px）", 220f,
                XingShuConfigKeys.PlayerCombatHudHeadOffsetYMin, XingShuConfigKeys.PlayerCombatHudHeadOffsetYMax,
                PlayerCombatStatusHud.HeadOffsetY, $"{Mathf.RoundToInt(PlayerCombatStatusHud.HeadOffsetY)} px",
                v => { PlayerCombatStatusHud.SetHeadOffsetY(Mathf.Round(v)); UpdateSync(); },
                () => _suppressCallbacks,
                out _playerHudHeadOffYSlider, out _playerHudHeadOffYText, _peek);

            BuildStripCard(content);
        }

        private void BuildStripCard(GameObject content)
        {
            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "PlayerPanelStripCard", 150f + XingShuPanelPlaceRows.Height);
            Text title = XingShuUIFactory.CreateText(card, "StripTitle", "左侧玩家栏信息条", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(450f, 26f));
            Text desc = XingShuUIFactory.CreateText(card, "StripDescription",
                "在每位玩家下方显示技能冷却、攻击、防御和额外移速；关闭攻防增减可仅显示当前数值",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 40f, 20f, 40f);

            _playerHudAvatarToggle = XingShuUIFactory.CreateToggle(card, "PlayerHudAvatarToggle", "显示信息条", PlayerCombatStatusHud.ShowAvatar,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetShowAvatar(value); });
            XingShuViewCardHelper.PlaceTopRight(_playerHudAvatarToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(165f, 34f));

            _playerHudNamesToggle = XingShuUIFactory.CreateToggle(card, "PlayerNamesToggle", "名字使用新字体", PlayerCombatStatusHud.RestyleNames,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetRestyleNames(value); });
            XingShuViewCardHelper.PlaceTopLeft(_playerHudNamesToggle.GetComponent<RectTransform>(), new Vector2(20f, -66f), new Vector2(190f, 30f));

            _playerHudStripDeltaToggle = XingShuUIFactory.CreateToggle(card, "PlayerStripDeltaToggle", "显示攻防增减（▲/▼）", PlayerCombatStatusHud.ShowStripDelta,
                value => { if (!_suppressCallbacks) PlayerCombatStatusHud.SetShowStripDelta(value); });
            XingShuViewCardHelper.PlaceTopLeft(_playerHudStripDeltaToggle.GetComponent<RectTransform>(), new Vector2(20f, -102f), new Vector2(260f, 30f));

            Action afterWholeReset = null;
            Button wholeBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetPlayerPanel", "恢复整栏默认排版",
                () => { PanelPlace.ResetAll(); UpdateSync(); afterWholeReset?.Invoke(); }, 144f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(wholeBtn.GetComponent<RectTransform>(), new Vector2(-20f, -66f), new Vector2(144f, 30f));
            afterWholeReset = _peek.After(wholeBtn);
            Text wholeHint = XingShuUIFactory.CreateText(card, "ResetPlayerPanelHint", "包括 Buff 图标、关键筹码、点赞和手牌", 12,
                XingShuUITheme.SecondaryText, TextAnchor.MiddleRight);
            // Up to here from the left, which puts it below its button on a phone.
            wholeHint.rectTransform.anchorMin = new Vector2(0f, 1f);
            wholeHint.rectTransform.anchorMax = new Vector2(1f, 1f);
            wholeHint.rectTransform.offsetMin = new Vector2(240f, -96f);
            wholeHint.rectTransform.offsetMax = new Vector2(-174f, -66f);

            _stripPlace = new XingShuPanelPlaceRows(card, "StripPlace", "信息条", PanelPlace.Strip, 142f);
        }

        internal void UpdateSync()
        {
            float scale = PlayerCombatStatusHud.Scale;
            float headOffY = PlayerCombatStatusHud.HeadOffsetY;
            _suppressCallbacks = true;
            if (_playerHudEnabledToggle != null && _playerHudEnabledToggle.isOn != PlayerCombatStatusHud.IsEnabled)
                _playerHudEnabledToggle.isOn = PlayerCombatStatusHud.IsEnabled;
            if (_playerHudHeadToggle != null && _playerHudHeadToggle.isOn != PlayerCombatStatusHud.ShowHead)
                _playerHudHeadToggle.isOn = PlayerCombatStatusHud.ShowHead;
            if (_playerHudAvatarToggle != null && _playerHudAvatarToggle.isOn != PlayerCombatStatusHud.ShowAvatar)
                _playerHudAvatarToggle.isOn = PlayerCombatStatusHud.ShowAvatar;
            if (_playerHudNamesToggle != null && _playerHudNamesToggle.isOn != PlayerCombatStatusHud.RestyleNames)
                _playerHudNamesToggle.isOn = PlayerCombatStatusHud.RestyleNames;
            if (_playerHudStripDeltaToggle != null && _playerHudStripDeltaToggle.isOn != PlayerCombatStatusHud.ShowStripDelta)
                _playerHudStripDeltaToggle.isOn = PlayerCombatStatusHud.ShowStripDelta;
            if (_playerHudScaleSlider != null && Mathf.Abs(_playerHudScaleSlider.value - scale) > 0.005f)
                _playerHudScaleSlider.value = scale;
            if (_playerHudHeadOffYSlider != null && Mathf.Abs(_playerHudHeadOffYSlider.value - headOffY) > 0.5f)
                _playerHudHeadOffYSlider.value = headOffY;
            if (_playerHudCdToggle != null && _playerHudCdToggle.isOn != PlayerCombatStatusHud.ShowCd)
                _playerHudCdToggle.isOn = PlayerCombatStatusHud.ShowCd;
            if (_playerHudHpToggle != null && _playerHudHpToggle.isOn != PlayerCombatStatusHud.ShowHp)
                _playerHudHpToggle.isOn = PlayerCombatStatusHud.ShowHp;
            if (_playerHudAtkDefToggle != null && _playerHudAtkDefToggle.isOn != PlayerCombatStatusHud.ShowAtkDef)
                _playerHudAtkDefToggle.isOn = PlayerCombatStatusHud.ShowAtkDef;
            if (_playerHudMoveToggle != null && _playerHudMoveToggle.isOn != PlayerCombatStatusHud.ShowMove)
                _playerHudMoveToggle.isOn = PlayerCombatStatusHud.ShowMove;
            if (_playerHudFigureToggle != null && _playerHudFigureToggle.isOn != PlayerCombatStatusHud.ShowFigure)
                _playerHudFigureToggle.isOn = PlayerCombatStatusHud.ShowFigure;
            _suppressCallbacks = false;
            if (_playerHudScaleText != null) _playerHudScaleText.text = $"{Mathf.RoundToInt(scale * 100f)}%";
            if (_playerHudHeadOffYText != null) _playerHudHeadOffYText.text = $"{Mathf.RoundToInt(headOffY)} px";
            _stripPlace?.Sync();
        }
    }
}
