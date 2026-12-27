using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Official settings page for Frame Rate Unlock (帧率解锁, Tab 38, <c>fps-unlock</c>).
    /// Supports both Frosted Glass and Native UI skins across Windows PC and Android high-refresh screens.
    /// </summary>
    internal sealed class XingShuFpsUnlockView
    {
        private static readonly int[] TargetValues = { 0, 90, 120, 144, 240, -1 };
        private static readonly string[] TargetLabels = { "关闭", "90", "120", "144", "240", "不限" };

        private readonly GameObject _root;
        private Button[] _presetButtons;
        private Text _statusText;
        private int _lastTarget = int.MinValue;
        private bool _lastGlass;
        private bool _hasSyncedOnce;
        private int _lastFpsInt = -1;

        internal GameObject Root => _root;

        internal XingShuFpsUnlockView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_FpsUnlock", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "FpsUnlockScrollView", out GameObject content);

            // Card 1: 帧率档位选择
            GameObject mainCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_FpsUnlockMain", 174f);
            Text title = XingShuUIFactory.CreateText(mainCard, "Title", "帧率解锁", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(260f, 28f));

            Text desc = XingShuUIFactory.CreateText(
                mainCard,
                "Description",
                "解除游戏帧率上限与垂直同步限制；选择「关闭」立即恢复游戏原本的帧率与垂直同步设置。",
                12,
                XingShuUITheme.SecondaryText,
                TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(desc.rectTransform, 46f, 24f, 40f);

            GameObject presetRow = XingShuUIFactory.CreateUIObject("FpsPresetRow", mainCard);
            XingShuViewCardHelper.PlaceStretchTop(presetRow.GetComponent<RectTransform>(), 80f, 36f, 40f);
            HorizontalLayoutGroup presetHlg = presetRow.AddComponent<HorizontalLayoutGroup>();
            presetHlg.spacing = 8f;
            presetHlg.childAlignment = TextAnchor.MiddleLeft;
            presetHlg.childControlWidth = true;
            presetHlg.childControlHeight = true;
            presetHlg.childForceExpandWidth = true;
            presetHlg.childForceExpandHeight = true;
            _presetButtons = new Button[TargetValues.Length];
            for (int i = 0; i < TargetValues.Length; i++)
            {
                int target = TargetValues[i];
                Button btn = XingShuViewCardHelper.CreateActionButton(
                    presetRow,
                    "FpsPreset_" + i,
                    TargetLabels[i],
                    () => OnPickTarget(target),
                    92f,
                    36f,
                    13);
                _presetButtons[i] = btn;
            }

            _statusText = XingShuUIFactory.CreateText(mainCard, "Status", "当前实际帧率：-- FPS", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 128f, 28f, 40f);

            // Card 2: 说明与致谢
            GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_FpsUnlockInfo", 112f);
            Text infoTitle = XingShuUIFactory.CreateText(infoCard, "Title", "说明与致谢", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -14f), new Vector2(260f, 26f));

            string hint = XingShuMobileUIHelper.IsMobile
                ? "仅修改本地渲染帧率上限（Application.targetFrameRate）与垂直同步，不读取、不修改任何对局数据；在悬浮球快捷菜单中也可一键循环切换。高刷屏手机建议选择 90 或 120 兼顾流畅与发热。\n灵感与实现致谢：南瓜马车。"
                : "仅修改本地渲染帧率上限（Application.targetFrameRate）与垂直同步，不读取、不修改任何对局数据；局内与大厅均可按 F10 或通过悬浮球快捷菜单依次切换档位。\n灵感与实现致谢：南瓜马车。";
            Text infoBody = XingShuUIFactory.CreateText(infoCard, "InfoBody", hint, 12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(infoBody.rectTransform, 46f, 56f, 40f);
        }

        private void OnPickTarget(int target)
        {
            if (FpsUnlockRuntime.Instance == null) return;
            FpsUnlockRuntime.Instance.SetTarget(target, persist: true, showToast: true);
            UpdateSync();
        }

        internal void UpdateSync()
        {
            FpsUnlockRuntime rt = FpsUnlockRuntime.Instance;
            int target = rt != null ? rt.Target : 0;
            int fps = rt != null ? Mathf.RoundToInt(rt.MeasuredFps) : 0;
            bool glass = XingShuGlassSkin.IsDarkSurfaceActive;

            bool targetChanged = !_hasSyncedOnce || _lastTarget != target;
            if (targetChanged || _lastGlass != glass)
            {
                _hasSyncedOnce = true;
                _lastTarget = target;
                _lastGlass = glass;
                if (_presetButtons != null)
                {
                    for (int i = 0; i < _presetButtons.Length; i++)
                    {
                        XingShuGlassSkin.ApplySelectableButton(_presetButtons[i], TargetValues[i] == target);
                    }
                }
            }

            if (_statusText != null && (_lastFpsInt != fps || targetChanged))
            {
                _lastFpsInt = fps;
                string shortcut = XingShuMobileUIHelper.IsMobile ? "悬浮球快捷菜单可一键切换" : "也可按 F10 依次切换";
                string text = "当前实际帧率：" + fps + " FPS  ·  当前档位：" + FpsUnlockRuntime.DescribeTarget(target) + "  ·  " + shortcut;
                if (_statusText.text != text) _statusText.text = text;
            }
        }
    }
}
