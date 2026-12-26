using System;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Character Damage &amp; Mechanic Insight (角色伤害理解, Tab 15, <c>megath-damage</c>).
    /// Native teammate selection card popups (Emma / Fanny) now live in standalone <c>skill-choice-showcase</c> (Tab 29).
    /// </summary>
    internal sealed class XingShuMegathDamageView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _megathEnabledToggle;
        private Toggle _fannyEnabledToggle;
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
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "MegathDamageScrollView", out GameObject content);

            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "MegathDamageHintCard", 282f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "角色伤害与机制理解", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(450f, 26f));

            Text desc = XingShuUIFactory.CreateText(card, "Description",
                "对照《吉星派对焚决 v1.3》实时推演梅加斯轰炸伤害、米米星币/治愈预测与全角色叠加伤害；无有效信息时自动隐藏。",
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

            Action afterReset = null;
            Button resetBtn = XingShuViewCardHelper.CreateActionButton(card, "ResetMegathLayout", "恢复默认",
                () => { MegathSkillDamageHint.ResetLayout(); UpdateSync(); afterReset?.Invoke(); }, 104f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -66f), new Vector2(104f, 30f));
            afterReset = _peek.After(resetBtn);

            XingShuViewCardHelper.AddPercentSliderRow(card, "MegathScale", "显示大小（60%–180%）", 106f,
                XingShuConfigKeys.MegathDamageHintScaleMin, XingShuConfigKeys.MegathDamageHintScaleMax,
                MegathSkillDamageHint.Scale,
                v => { MegathSkillDamageHint.SetScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _megathScaleSlider, out _megathScaleText, _peek);

            XingShuViewCardHelper.AddPercentSliderRow(card, "MegathX", "水平位置 X（左 → 右）", 160f,
                0f, 1f, MegathSkillDamageHint.PosX,
                v => { MegathSkillDamageHint.SetPosition(v, MegathSkillDamageHint.PosY); UpdateSync(); },
                () => _suppressCallbacks,
                out _megathXSlider, out _megathXText, _peek);

            XingShuViewCardHelper.AddPercentSliderRow(card, "MegathY", "垂直位置 Y（上 → 下）", 214f,
                0f, 1f, MegathSkillDamageHint.PosY,
                v => { MegathSkillDamageHint.SetPosition(MegathSkillDamageHint.PosX, v); UpdateSync(); },
                () => _suppressCallbacks,
                out _megathYSlider, out _megathYText, _peek);

            GameObject subCard = XingShuViewCardHelper.CreateCardContainer(content, "GameInsightFeaturesCard", 164f);
            Text subTitle = XingShuUIFactory.CreateText(subCard, "SubTitle", "推演子项开关", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(subTitle.rectTransform, new Vector2(20f, -12f), new Vector2(320f, 24f));

            _fannyEnabledToggle = XingShuUIFactory.CreateToggle(subCard, "EnableFannyReveal",
                "芬妮二选一浮窗文字摘要（原生选卡框已独立为「技能选牌透视」模块）",
                MegathSkillDamageHint.FannyEnabled,
                value => { if (!_suppressCallbacks) MegathSkillDamageHint.SetFannyEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_fannyEnabledToggle.GetComponent<RectTransform>(), new Vector2(20f, -44f), new Vector2(540f, 30f));

            _mimiEnabledToggle = XingShuUIFactory.CreateToggle(subCard, "EnableMimiInsight",
                "米米「商品补货」预计星币与「维生素药丸」治愈层数预测",
                MegathSkillDamageHint.MimiEnabled,
                value => { if (!_suppressCallbacks) MegathSkillDamageHint.SetMimiEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_mimiEnabledToggle.GetComponent<RectTransform>(), new Vector2(20f, -80f), new Vector2(540f, 30f));

            _stackDamageToggle = XingShuUIFactory.CreateToggle(subCard, "EnableStackDamage",
                "全角色叠加伤害（美工刀+治愈、标靶/鹰眼/飞镖、星光与特殊筹码）",
                MegathSkillDamageHint.StackDamageEnabled,
                value => { if (!_suppressCallbacks) MegathSkillDamageHint.SetStackDamageEnabled(value); });
            XingShuViewCardHelper.PlaceTopLeft(_stackDamageToggle.GetComponent<RectTransform>(), new Vector2(20f, -116f), new Vector2(540f, 30f));

            GameObject ruleCard = XingShuViewCardHelper.CreateCardContainer(content, "MegathRuleCard", 148f);
            Text ruleTitle = XingShuUIFactory.CreateText(ruleCard, "RuleTitle", "计算与机制口径说明（对照《吉星派对焚决 v1.3》核验）", 14, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(ruleTitle.rectTransform, new Vector2(20f, -12f), new Vector2(460f, 22f));
            Text ruleBody = XingShuUIFactory.CreateText(ruleCard, "RuleBody",
                "• 梅加斯与米米：轰炸伤害按费用向上取整（先轰炸再触发手持风扇）；米米按手牌战斗牌统计星币并预测维生素药丸治愈与回合末衰减。\n" +
                "• 全角色叠加与联动：区分已入面板与攻击实时加攻，涵盖美工刀满血战前锁定、忍术飞镖+魔法箭袋先叠 1 标、可口糖果满血出牌 +1 及惊涛御守/肾上腺素风险提醒。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(ruleBody.rectTransform, 38f, 98f, 40f);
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
