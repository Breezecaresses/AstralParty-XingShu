using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Game Insight ("游戏理解", Tab 15, module ID "megath-damage").
    /// </summary>
    internal sealed class XingShuMegathDamageView
    {
        private readonly GameObject _root;
        private Toggle _megathEnabledToggle;
        private Toggle _fannyEnabledToggle;
        private Toggle _fannyShowcaseToggle;
        private Toggle _emmaShowcaseToggle;
        private Toggle _showcaseAutoHideToggle;
        private Toggle _mimiEnabledToggle;
        private Toggle _stackDamageToggle;
        private Toggle _megathLockToggle;
        private Button _sessionToggleBtn;
        private Text _sessionToggleBtnText;
        private Slider _megathScaleSlider;
        private Slider _megathXSlider;
        private Slider _megathYSlider;
        private Text _megathScaleText;
        private Text _megathXText;
        private Text _megathYText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuMegathDamageView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_MegathDamage", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "MegathDamageScrollView", out GameObject content);

            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "MegathDamageHintCard", 282f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "游戏理解", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(450f, 26f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "整合芬妮潜能二选一透视、梅加斯技能伤害、米米收益与全角色叠加伤害计算；无有效信息时自动隐藏",
                12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 40f, 20f, 40f);

            _megathEnabledToggle = XingShuUIFactory.CreateToggle(card, "EnableMegathHint", "显示面板", MegathSkillDamageHint.IsEnabled,
                value => { if (!_suppressCallbacks) MegathSkillDamageHint.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_megathEnabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -10f), new Vector2(165f, 34f));

            _megathLockToggle = XingShuUIFactory.CreateToggle(card, "MegathLockToggle", "锁定位置（禁止拖动）", MegathSkillDamageHint.Locked,
                value => { if (!_suppressCallbacks) MegathSkillDamageHint.SetLocked(value); });
            XingShuViewCardHelper.PlaceTopLeft(_megathLockToggle.GetComponent<RectTransform>(), new Vector2(20f, -66f), new Vector2(220f, 32f));

            _sessionToggleBtn = XingShuViewCardHelper.CreateActionButton(card, "ToggleMegathSessionBtn", "隐藏本局浮窗",
                () => { MegathSkillDamageHint.ToggleSessionVisible(); UpdateSync(); }, 118f, 30f, 12);
            _sessionToggleBtnText = _sessionToggleBtn.GetComponentInChildren<Text>();
            XingShuViewCardHelper.PlaceTopRight(_sessionToggleBtn.GetComponent<RectTransform>(), new Vector2(-132f, -66f), new Vector2(118f, 30f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetMegathLayout", "恢复默认",
                () => { MegathSkillDamageHint.ResetLayout(); UpdateSync(); }, 104f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -66f), new Vector2(104f, 30f));

            XingShuViewCardHelper.AddPercentSliderRow(card, "MegathScale", "显示大小（60%–180%）", 106f,
                XingShuConfigKeys.MegathDamageHintScaleMin, XingShuConfigKeys.MegathDamageHintScaleMax,
                MegathSkillDamageHint.Scale,
                v => { MegathSkillDamageHint.SetScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _megathScaleSlider, out _megathScaleText);

            XingShuViewCardHelper.AddPercentSliderRow(card, "MegathX", "水平位置 X（左 → 右）", 160f,
                0f, 1f, MegathSkillDamageHint.PosX,
                v => { MegathSkillDamageHint.SetPosition(v, MegathSkillDamageHint.PosY); UpdateSync(); },
                () => _suppressCallbacks,
                out _megathXSlider, out _megathXText);

            XingShuViewCardHelper.AddPercentSliderRow(card, "MegathY", "垂直位置 Y（上 → 下）", 214f,
                0f, 1f, MegathSkillDamageHint.PosY,
                v => { MegathSkillDamageHint.SetPosition(MegathSkillDamageHint.PosX, v); UpdateSync(); },
                () => _suppressCallbacks,
                out _megathYSlider, out _megathYText);

            GameObject subCard = XingShuViewCardHelper.CreateCardContainer(content, "GameInsightFeaturesCard", 268f);
            Text subTitle = XingShuUIFactory.CreateText(subCard, "SubTitle", "推演子项与选卡框开关", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(subTitle.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 24f));

            _emmaShowcaseToggle = XingShuUIFactory.CreateToggle(subCard, "EnableEmmaShowcase",
                "艾玛「可能性」选牌队友透视（原生选卡框模式，支持点我关闭）",
                SelectionShowcaseOverlay.EmmaEnabled,
                value => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetEmmaEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_emmaShowcaseToggle.GetComponent<RectTransform>(), new Vector2(20f, -44f), new Vector2(540f, 30f));

            _fannyShowcaseToggle = XingShuUIFactory.CreateToggle(subCard, "EnableFannyShowcase",
                "芬妮「潜能激发」事件二选一升级为原生选卡框弹出（支持点我关闭）",
                SelectionShowcaseOverlay.FannyEnabled,
                value => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetFannyEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_fannyShowcaseToggle.GetComponent<RectTransform>(), new Vector2(20f, -80f), new Vector2(540f, 30f));

            _fannyEnabledToggle = XingShuUIFactory.CreateToggle(subCard, "EnableFannyReveal",
                "芬妮二选一浮窗文字摘要（保留于游戏理解面板内）",
                MegathSkillDamageHint.FannyEnabled,
                value => { if (!_suppressCallbacks) MegathSkillDamageHint.SetFannyEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_fannyEnabledToggle.GetComponent<RectTransform>(), new Vector2(20f, -116f), new Vector2(540f, 30f));

            _mimiEnabledToggle = XingShuUIFactory.CreateToggle(subCard, "EnableMimiInsight",
                "米米「商品补货」预计星币与「维生素药丸」治愈层数预测",
                MegathSkillDamageHint.MimiEnabled,
                value => { if (!_suppressCallbacks) MegathSkillDamageHint.SetMimiEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_mimiEnabledToggle.GetComponent<RectTransform>(), new Vector2(20f, -152f), new Vector2(540f, 30f));

            _stackDamageToggle = XingShuUIFactory.CreateToggle(subCard, "EnableStackDamage",
                "全角色叠加伤害（美工刀+治愈、标靶/鹰眼/飞镖、星光与特殊筹码）",
                MegathSkillDamageHint.StackDamageEnabled,
                value => { if (!_suppressCallbacks) MegathSkillDamageHint.SetStackDamageEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_stackDamageToggle.GetComponent<RectTransform>(), new Vector2(20f, -188f), new Vector2(540f, 30f));

            _showcaseAutoHideToggle = XingShuUIFactory.CreateToggle(subCard, "EnableShowcaseAutoHide",
                "原生选卡框在队友选定 10 秒后自动收起（关闭则常驻直至点我关闭）",
                SelectionShowcaseOverlay.AutoHide,
                value => { if (!_suppressCallbacks) SelectionShowcaseOverlay.SetAutoHide(value); });
            XingShuViewCardHelper.PlaceTopLeft(_showcaseAutoHideToggle.GetComponent<RectTransform>(), new Vector2(20f, -224f), new Vector2(540f, 30f));

            GameObject ruleCard = XingShuViewCardHelper.CreateCardContainer(content, "MegathRuleCard", 184f);
            Text ruleTitle = XingShuUIFactory.CreateText(ruleCard, "RuleTitle", "计算与机制口径说明（对照《吉星派对焚决 v1.3》核验）", 14, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(ruleTitle.rectTransform, new Vector2(20f, -12f), new Vector2(460f, 22f));
            Text ruleBody = XingShuUIFactory.CreateText(ruleCard, "RuleBody",
                "• 艾玛可能性与芬妮二选一：队友触发选牌/选事件时，屏幕中央以游戏原生卡框实时展示全部候选并高亮选定项（自身操作时自动避让不遮挡），可随时点击下方「点我关闭」。\n" +
                "• 梅加斯与米米：轰炸伤害按费用向上取整（先轰炸再触发手持风扇）；米米按手牌战斗牌统计星币并预测维生素药丸治愈与回合末衰减。\n" +
                "• 全角色叠加与联动：区分已入面板与攻击实时加攻，涵盖美工刀满血战前锁定、忍术飞镖+魔法箭袋先叠 1 标、可口糖果满血出牌 +1 及惊涛御守/肾上腺素风险提醒。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(ruleBody.rectTransform, 38f, 136f, 40f);
        }

        internal void UpdateSync()
        {
            float scale = MegathSkillDamageHint.Scale;
            float px = MegathSkillDamageHint.PosX;
            float py = MegathSkillDamageHint.PosY;
            bool locked = MegathSkillDamageHint.Locked;
            _suppressCallbacks = true;
            if (_megathEnabledToggle != null && _megathEnabledToggle.isOn != MegathSkillDamageHint.IsEnabled)
                _megathEnabledToggle.isOn = MegathSkillDamageHint.IsEnabled;
            if (_emmaShowcaseToggle != null && _emmaShowcaseToggle.isOn != SelectionShowcaseOverlay.EmmaEnabled)
                _emmaShowcaseToggle.isOn = SelectionShowcaseOverlay.EmmaEnabled;
            if (_fannyShowcaseToggle != null && _fannyShowcaseToggle.isOn != SelectionShowcaseOverlay.FannyEnabled)
                _fannyShowcaseToggle.isOn = SelectionShowcaseOverlay.FannyEnabled;
            if (_showcaseAutoHideToggle != null && _showcaseAutoHideToggle.isOn != SelectionShowcaseOverlay.AutoHide)
                _showcaseAutoHideToggle.isOn = SelectionShowcaseOverlay.AutoHide;
            if (_fannyEnabledToggle != null && _fannyEnabledToggle.isOn != MegathSkillDamageHint.FannyEnabled)
                _fannyEnabledToggle.isOn = MegathSkillDamageHint.FannyEnabled;
            if (_mimiEnabledToggle != null && _mimiEnabledToggle.isOn != MegathSkillDamageHint.MimiEnabled)
                _mimiEnabledToggle.isOn = MegathSkillDamageHint.MimiEnabled;
            if (_stackDamageToggle != null && _stackDamageToggle.isOn != MegathSkillDamageHint.StackDamageEnabled)
                _stackDamageToggle.isOn = MegathSkillDamageHint.StackDamageEnabled;
            if (_megathScaleSlider != null && Mathf.Abs(_megathScaleSlider.value - scale) > 0.005f)
                _megathScaleSlider.value = scale;
            if (_megathXSlider != null && Mathf.Abs(_megathXSlider.value - px) > 0.005f)
                _megathXSlider.value = px;
            if (_megathYSlider != null && Mathf.Abs(_megathYSlider.value - py) > 0.005f)
                _megathYSlider.value = py;
            if (_megathLockToggle != null && _megathLockToggle.isOn != locked)
                _megathLockToggle.isOn = locked;
            _suppressCallbacks = false;
            if (_megathScaleText != null) _megathScaleText.text = $"{Mathf.RoundToInt(scale * 100f)}%";
            if (_megathXText != null) _megathXText.text = $"{Mathf.RoundToInt(px * 100f)}%";
            if (_megathYText != null) _megathYText.text = $"{Mathf.RoundToInt(py * 100f)}%";
            if (_sessionToggleBtnText != null)
            {
                bool hiddenNow = !MegathSkillDamageHint.IsEnabled || MegathSkillDamageHint.IsSessionHidden;
                _sessionToggleBtnText.text = hiddenNow ? "显示本局浮窗" : "隐藏本局浮窗";
            }
        }
    }
}
