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
        private Toggle _eventSpawnToggle;
        private Toggle _eventSpawnShowToggle;
        private Toggle _eventSpawnShowBanner;
        private Toggle _eventSpawnLockToggle;
        private Slider _eventSpawnScaleSlider;
        private Text _eventSpawnScaleText;
        private Slider _eventSpawnToggleXSlider;
        private Text _eventSpawnToggleXText;
        private Slider _eventSpawnToggleYSlider;
        private Text _eventSpawnToggleYText;
        private Slider _eventSpawnBannerXSlider;
        private Text _eventSpawnBannerXText;
        private Slider _eventSpawnBannerYSlider;
        private Text _eventSpawnBannerYText;
        private Text _eventSpawnSummaryText;
        private bool _suppressCallbacks;

        internal GameObject Root => _root;

        internal XingShuEventSpawnView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_EventSpawnPreview", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "EventSpawnScrollView", out GameObject content);

            GameObject spawnCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_EventMonsterSpawn", 574f);
            Text spawnTitle = XingShuUIFactory.CreateText(spawnCard, "Title", "后续事件刷怪位置预警（2回合内）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(spawnTitle.rectTransform, new Vector2(20f, -14f), new Vector2(380f, 28f));

            _eventSpawnToggle = XingShuUIFactory.CreateToggle(spawnCard, "EventSpawnToggle", "显示刷怪位置", EventMonsterSpawnRuntime.IsEnabled,
                value => { if (!_suppressCallbacks) EventMonsterSpawnRuntime.SetEnabled(value); });
            XingShuViewCardHelper.PlaceTopRight(_eventSpawnToggle.GetComponent<RectTransform>(), new Vector2(-20f, -12f), new Vector2(168f, 32f));

            Text spawnHint = XingShuUIFactory.CreateText(spawnCard, "Description",
                "开启后在棋盘标注未来 2 回合内即将触发的事件刷怪位置（下回合红橙、2回合后琥珀）。棋盘点位固定绑定地图格；顶部预警开关与横幅支持局内直接拖动或在下方自定义位置与缩放。卸载本模块后顶部胶囊与棋盘标记将完全移除。",
                12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(spawnHint.rectTransform, 46f, 50f, 40f);

            _eventSpawnSummaryText = XingShuUIFactory.CreateText(spawnCard, "Summary", "", 13, XingShuUITheme.PrimaryText, TextAnchor.UpperLeft);
            _eventSpawnSummaryText.supportRichText = false;
            XingShuViewCardHelper.PlaceStretchTop(_eventSpawnSummaryText.rectTransform, 100f, 92f, 40f);

            _eventSpawnShowToggle = XingShuUIFactory.CreateToggle(spawnCard, "EventSpawnShowToggle", "显示顶部开关", EventMonsterSpawnRuntime.ShowToggle,
                value => { if (!_suppressCallbacks) EventMonsterSpawnRuntime.SetShowToggle(value); });
            XingShuViewCardHelper.PlaceTopLeft(_eventSpawnShowToggle.GetComponent<RectTransform>(), new Vector2(20f, -198f), new Vector2(168f, 30f));

            _eventSpawnShowBanner = XingShuUIFactory.CreateToggle(spawnCard, "EventSpawnShowBanner", "显示顶部横幅", EventMonsterSpawnRuntime.ShowBannerEnabled,
                value => { if (!_suppressCallbacks) EventMonsterSpawnRuntime.SetShowBanner(value); });
            XingShuViewCardHelper.PlaceTopLeft(_eventSpawnShowBanner.GetComponent<RectTransform>(), new Vector2(200f, -198f), new Vector2(168f, 30f));

            _eventSpawnLockToggle = XingShuUIFactory.CreateToggle(spawnCard, "EventSpawnLockToggle", "锁定UI位置", EventMonsterSpawnRuntime.UiLocked,
                value => { if (!_suppressCallbacks) EventMonsterSpawnRuntime.SetUiLocked(value); });
            XingShuViewCardHelper.PlaceTopRight(_eventSpawnLockToggle.GetComponent<RectTransform>(), new Vector2(-20f, -198f), new Vector2(150f, 30f));

            XingShuViewCardHelper.AddPercentSliderRow(spawnCard, "EventSpawnUiScale", "预警UI缩放（65%–160%）", 238f,
                XingShuConfigKeys.EventSpawnUiScaleMin, XingShuConfigKeys.EventSpawnUiScaleMax,
                EventMonsterSpawnRuntime.UiScale,
                v => { EventMonsterSpawnRuntime.SetUiScale(Mathf.Round(v * 20f) / 20f); UpdateSync(); },
                () => _suppressCallbacks,
                out _eventSpawnScaleSlider, out _eventSpawnScaleText);

            XingShuViewCardHelper.AddPercentSliderRow(spawnCard, "EventSpawnToggleX", "开关按钮水平位置 X（左 → 右）", 292f,
                0f, 1f, EventMonsterSpawnRuntime.ToggleX,
                v => { EventMonsterSpawnRuntime.SetTogglePosition(v, EventMonsterSpawnRuntime.ToggleY); UpdateSync(); },
                () => _suppressCallbacks,
                out _eventSpawnToggleXSlider, out _eventSpawnToggleXText);

            XingShuViewCardHelper.AddPercentSliderRow(spawnCard, "EventSpawnToggleY", "开关按钮垂直位置 Y（上 → 下）", 346f,
                0f, 1f, EventMonsterSpawnRuntime.ToggleY,
                v => { EventMonsterSpawnRuntime.SetTogglePosition(EventMonsterSpawnRuntime.ToggleX, v); UpdateSync(); },
                () => _suppressCallbacks,
                out _eventSpawnToggleYSlider, out _eventSpawnToggleYText);

            XingShuViewCardHelper.AddPercentSliderRow(spawnCard, "EventSpawnBannerX", "预警横幅水平位置 X（左 → 右）", 400f,
                0f, 1f, EventMonsterSpawnRuntime.BannerX,
                v => { EventMonsterSpawnRuntime.SetBannerPosition(v, EventMonsterSpawnRuntime.BannerY); UpdateSync(); },
                () => _suppressCallbacks,
                out _eventSpawnBannerXSlider, out _eventSpawnBannerXText);

            XingShuViewCardHelper.AddPercentSliderRow(spawnCard, "EventSpawnBannerY", "预警横幅垂直位置 Y（上 → 下）", 454f,
                0f, 1f, EventMonsterSpawnRuntime.BannerY,
                v => { EventMonsterSpawnRuntime.SetBannerPosition(EventMonsterSpawnRuntime.BannerX, v); UpdateSync(); },
                () => _suppressCallbacks,
                out _eventSpawnBannerYSlider, out _eventSpawnBannerYText);

            Button clearMem = XingShuViewCardHelper.CreateActionButton(spawnCard, "ClearSpawnMemory", "清空实测点位缓存", () => EventMonsterSpawnRuntime.ClearLearnedMemory(), 168f, 32f);
            XingShuViewCardHelper.PlaceTopLeft(clearMem.GetComponent<RectTransform>(), new Vector2(20f, -522f), new Vector2(168f, 32f));

            Button resetUiBtn = XingShuViewCardHelper.CreateActionButton(spawnCard, "ResetSpawnUiLayout", "重置预警UI位置", () => { EventMonsterSpawnRuntime.ResetUiLayout(); UpdateSync(); }, 156f, 32f);
            XingShuViewCardHelper.PlaceTopRight(resetUiBtn.GetComponent<RectTransform>(), new Vector2(-20f, -522f), new Vector2(156f, 32f));
        }

        internal void UpdateSync()
        {
            if (_eventSpawnSummaryText != null && _eventSpawnSummaryText.text != EventMonsterSpawnRuntime.Summary)
                _eventSpawnSummaryText.text = EventMonsterSpawnRuntime.Summary;

            _suppressCallbacks = true;
            if (_eventSpawnToggle != null && _eventSpawnToggle.isOn != EventMonsterSpawnRuntime.IsEnabled)
                _eventSpawnToggle.isOn = EventMonsterSpawnRuntime.IsEnabled;
            if (_eventSpawnShowToggle != null && _eventSpawnShowToggle.isOn != EventMonsterSpawnRuntime.ShowToggle)
                _eventSpawnShowToggle.isOn = EventMonsterSpawnRuntime.ShowToggle;
            if (_eventSpawnShowBanner != null && _eventSpawnShowBanner.isOn != EventMonsterSpawnRuntime.ShowBannerEnabled)
                _eventSpawnShowBanner.isOn = EventMonsterSpawnRuntime.ShowBannerEnabled;
            if (_eventSpawnLockToggle != null && _eventSpawnLockToggle.isOn != EventMonsterSpawnRuntime.UiLocked)
                _eventSpawnLockToggle.isOn = EventMonsterSpawnRuntime.UiLocked;
            float uiScale = EventMonsterSpawnRuntime.UiScale;
            if (_eventSpawnScaleSlider != null && Mathf.Abs(_eventSpawnScaleSlider.value - uiScale) > 0.005f)
                _eventSpawnScaleSlider.value = uiScale;
            if (_eventSpawnScaleText != null) _eventSpawnScaleText.text = $"{Mathf.RoundToInt(uiScale * 100f)}%";
            float tx = EventMonsterSpawnRuntime.ToggleX;
            if (_eventSpawnToggleXSlider != null && Mathf.Abs(_eventSpawnToggleXSlider.value - tx) > 0.005f)
                _eventSpawnToggleXSlider.value = tx;
            if (_eventSpawnToggleXText != null) _eventSpawnToggleXText.text = $"{Mathf.RoundToInt(tx * 100f)}%";
            float ty = EventMonsterSpawnRuntime.ToggleY;
            if (_eventSpawnToggleYSlider != null && Mathf.Abs(_eventSpawnToggleYSlider.value - ty) > 0.005f)
                _eventSpawnToggleYSlider.value = ty;
            if (_eventSpawnToggleYText != null) _eventSpawnToggleYText.text = $"{Mathf.RoundToInt(ty * 100f)}%";
            float bx = EventMonsterSpawnRuntime.BannerX;
            if (_eventSpawnBannerXSlider != null && Mathf.Abs(_eventSpawnBannerXSlider.value - bx) > 0.005f)
                _eventSpawnBannerXSlider.value = bx;
            if (_eventSpawnBannerXText != null) _eventSpawnBannerXText.text = $"{Mathf.RoundToInt(bx * 100f)}%";
            float by = EventMonsterSpawnRuntime.BannerY;
            if (_eventSpawnBannerYSlider != null && Mathf.Abs(_eventSpawnBannerYSlider.value - by) > 0.005f)
                _eventSpawnBannerYSlider.value = by;
            if (_eventSpawnBannerYText != null) _eventSpawnBannerYText.text = $"{Mathf.RoundToInt(by * 100f)}%";
            _suppressCallbacks = false;
        }
    }
}
