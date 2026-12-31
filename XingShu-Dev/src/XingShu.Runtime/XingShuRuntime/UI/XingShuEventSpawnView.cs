using System;
using XingShuRuntime.Core;
using XingShuRuntime.Targeting;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone page view for Event Monster Spawn Preview (事件刷怪预警, Tab 28, <c>event-spawn-preview</c>).
    /// Strictly gated by its own <c>.module</c>; completely unloaded when uninstalled.
    /// </summary>
    internal sealed class XingShuEventSpawnView
    {
        private readonly GameObject _root;
        private readonly XingShuHandPanelPeek _peek;
        private Toggle _enabledToggle;
        private Toggle _barToggle;
        private Toggle _lockToggle;
        private Slider _figureSlider;
        private Text _figureText;
        private Slider _tagSlider;
        private Text _tagText;
        private Slider _scaleSlider;
        private Text _scaleText;
        private Text _summaryText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuEventSpawnView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_EventSpawnPreview", parent.gameObject);
            _peek = XingShuHandPanelPeek.Attach(_root, XingShuHandPanelPeek.IsInBattleScene);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "EventSpawnScrollView", out GameObject content);

            GameObject card = XingShuViewCardHelper.CreateCardContainer(content, "Card_EventMonsterSpawn", 500f);
            Text title = XingShuUIFactory.CreateText(card, "Title", "刷怪预警（近 2 轮）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(380f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(card, "EventSpawnToggle", "启用", EventMonsterSpawnRuntime.IsEnabled,
                value => { if (!_suppressCallbacks) EventMonsterSpawnRuntime.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(168f, 32f));

            Text hint = XingShuUIFactory.CreateText(card, "Description",
                "即将出现的怪物以半透明小人标在落点上，下方字块写明剩余轮数和怪物名称。落点随机的怪物不在棋盘上标出，只在顶部提示条中列出。" +
                "同一格只标最近一波。玩家倒下、触发事件等使进度变化时，预警随之更新。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(hint.rectTransform, 46f, 50f, 40f);

            _summaryText = XingShuUIFactory.CreateText(card, "Summary", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _summaryText.supportRichText = false;
            // With the card of an event a line can be longer than the page.
            _summaryText.horizontalOverflow = HorizontalWrapMode.Wrap;
            XingShuViewCardHelper.PlaceStretchTop(_summaryText.rectTransform, 100f, 92f, 40f);

            _barToggle = XingShuUIFactory.CreateToggle(card, "EventSpawnShowBar", "显示顶部提示条", EventMonsterSpawnRuntime.ShowBar,
                value => { if (!_suppressCallbacks) EventMonsterSpawnRuntime.SetShowBar(value); });
            XingShuViewCardHelper.PlaceTopLeft(_barToggle.GetComponent<RectTransform>(), new Vector2(20f, -198f), new Vector2(190f, 30f));

            _lockToggle = XingShuUIFactory.CreateToggle(card, "EventSpawnLockToggle", "锁定提示条位置", EventMonsterSpawnRuntime.UiLocked,
                value => { if (!_suppressCallbacks) EventMonsterSpawnRuntime.SetUiLocked(value); });
            XingShuViewCardHelper.PlaceTopRight(_lockToggle.GetComponent<RectTransform>(), new Vector2(-20f, -198f), new Vector2(190f, 30f));

            XingShuViewCardHelper.AddPercentSliderRow(card, "EventSpawnFigureSolid", "小人不透明度（0% 为不显示）", 238f,
                0f, 1f, EventMonsterSpawnRuntime.Look.Figure,
                v => { SpawnLook look = EventMonsterSpawnRuntime.Look; look.Figure = Step(v); EventMonsterSpawnRuntime.SetLook(look); UpdateSync(); },
                () => _suppressCallbacks,
                out _figureSlider, out _figureText, _peek);

            XingShuViewCardHelper.AddPercentSliderRow(card, "EventSpawnTagSolid", "字块不透明度（0% 为不显示）", 292f,
                0f, 1f, EventMonsterSpawnRuntime.Look.Tag,
                v => { SpawnLook look = EventMonsterSpawnRuntime.Look; look.Tag = Step(v); EventMonsterSpawnRuntime.SetLook(look); UpdateSync(); },
                () => _suppressCallbacks,
                out _tagSlider, out _tagText, _peek);

            XingShuViewCardHelper.AddPercentSliderRow(card, "EventSpawnUiScale", "整体大小（65%–160%）", 346f,
                XingShuConfigKeys.EventSpawnUiScaleMin, XingShuConfigKeys.EventSpawnUiScaleMax,
                EventMonsterSpawnRuntime.Look.Scale,
                v => { SpawnLook look = EventMonsterSpawnRuntime.Look; look.Scale = Step(v); EventMonsterSpawnRuntime.SetLook(look); UpdateSync(); },
                () => _suppressCallbacks,
                out _scaleSlider, out _scaleText, _peek);

            Text barText = XingShuUIFactory.CreateText(card, "BarDescription",
                "顶部提示条：点击眼睛可启用或停用预警，点击怪物可将镜头移到落点，按住可拖动，拖回原处会自动对齐。任务说明等内容在该处展开时，提示条会暂时隐藏。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(barText.rectTransform, 404f, 34f, 40f);

            Button clearMem = XingShuViewCardHelper.CreateActionButton(card, "ClearSpawnMemory", "清空本机落点记录", () => EventMonsterSpawnRuntime.ClearLearnedMemory(), 168f, 32f);
            XingShuViewCardHelper.PlaceTopLeft(clearMem.GetComponent<RectTransform>(), new Vector2(20f, -448f), new Vector2(168f, 32f));

            Action afterReset = null;
            Button reset = XingShuViewCardHelper.CreateActionButton(card, "ResetSpawnUiLayout", "恢复默认外观", () => { EventMonsterSpawnRuntime.ResetUiLayout(); UpdateSync(); afterReset?.Invoke(); }, 156f, 32f);
            XingShuViewCardHelper.PlaceTopRight(reset.GetComponent<RectTransform>(), new Vector2(-20f, -448f), new Vector2(156f, 32f));
            afterReset = _peek.After(reset);
        }

        private static float Step(float value) => Mathf.Round(value * 20f) / 20f;

        internal void UpdateSync()
        {
            if (_summaryText != null && _summaryText.text != EventMonsterSpawnRuntime.Summary)
                _summaryText.text = EventMonsterSpawnRuntime.Summary;

            _suppressCallbacks = true;
            Sync(_enabledToggle, EventMonsterSpawnRuntime.IsEnabled);
            Sync(_barToggle, EventMonsterSpawnRuntime.ShowBar);
            Sync(_lockToggle, EventMonsterSpawnRuntime.UiLocked);
            SpawnLook look = EventMonsterSpawnRuntime.Look;
            Sync(_figureSlider, _figureText, look.Figure);
            Sync(_tagSlider, _tagText, look.Tag);
            Sync(_scaleSlider, _scaleText, look.Scale);
            _suppressCallbacks = false;
        }

        private static void Sync(Toggle toggle, bool value)
        {
            if (toggle != null && toggle.isOn != value) toggle.isOn = value;
        }

        private static void Sync(Slider slider, Text text, float value)
        {
            if (slider != null && Mathf.Abs(slider.value - value) > 0.005f) slider.value = value;
            if (text != null) text.text = $"{Mathf.RoundToInt(value * 100f)}%";
        }
    }
}
