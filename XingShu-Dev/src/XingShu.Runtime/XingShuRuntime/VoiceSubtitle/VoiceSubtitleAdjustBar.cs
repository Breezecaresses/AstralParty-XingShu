using System;
using FairyGUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.VoiceSubtitle
{
    /// <summary>
    /// Floating in-match quick adjust bar for Voice Subtitle (toggled via F6 or the settings page button).
    /// Supports both Frosted Glass and Native UI skins and registers with <see cref="XingShuOverlayInput"/>.
    /// </summary>
    internal sealed class VoiceSubtitleAdjustBar : MonoBehaviour
    {
        private const float HoldSeconds = 1f;
        private static readonly string[] LookNames = { "底部字幕", "底部对话条", "头顶气泡", "右侧发言" };

        internal ISubtitleControl Control;

        private readonly UiErrors _errors = new UiErrors();
        private GameObject _canvas;
        private RectTransform _card;
        private Button[] _lookButtons;
        private Slider _opacitySlider;
        private Text _opacityText;
        private Toggle _bilingualToggle;
        private int _seenChanges = -1;
        private bool _sliding;
        private bool _shielded;
        private bool _backToCenter;
        private bool _suppressCallbacks;

        internal bool Showing => _canvas != null;

        internal void Toggle()
        {
            if (Showing) Close();
            else Open();
        }

        internal void Open()
        {
            if (Showing || Control == null || Control.Settings == null) return;
            Do("收起功能中心", LeaveCenter);
            try
            {
                Build();
            }
            catch (Exception ex)
            {
                _errors.Write(Control, "打开调整条", ex);
                Close();
                return;
            }
            Do("放示例", KeepPreview);
            if (!_shielded)
            {
                _shielded = true;
                Do("挡住调整条下面的点击", Shield);
            }
        }

        internal void Close()
        {
            Do("收起调整条", Discard);
            if (_backToCenter)
            {
                _backToCenter = false;
                Do("回到功能中心", ReturnToCenter);
            }
        }

        private void Update()
        {
            if (Control == null || Control.Settings == null) return;
            try
            {
                if (Input.GetKeyDown(KeyCode.F6) && !Typing())
                {
                    Toggle();
                }
                if (Showing)
                {
                    if (_sliding && !Input.GetMouseButton(0))
                    {
                        _sliding = false;
                        Control.Settings.Save();
                    }
                    SyncControls();
                    if (XingShuUICenter.IsOpen)
                    {
                        _backToCenter = false;
                        Close();
                    }
                    else
                    {
                        KeepPreview();
                    }
                }
            }
            catch (Exception ex)
            {
                _errors.Write(Control, "更新调整条", ex);
            }
        }

        private void OnDestroy()
        {
            if (Showing)
            {
                Do("收起调整条", Discard);
            }
        }

        private void Do(string what, Action act)
        {
            try
            {
                act();
            }
            catch (Exception ex)
            {
                if (Control != null) _errors.Write(Control, what, ex);
            }
        }

        private void KeepPreview()
        {
            Control?.Preview(HoldSeconds);
        }

        private void Build()
        {
            _canvas = new GameObject("VoiceSubtitle_AdjustBar", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(_canvas);

            Canvas canvas = _canvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30990;

            CanvasScaler scaler = _canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            GameObject cardGo = XingShuViewCardHelper.CreateCardContainer(_canvas, "Card_VoiceSubtitleAdjustBar", 214f);
            _card = cardGo.GetComponent<RectTransform>();
            _card.anchorMin = _card.anchorMax = _card.pivot = new Vector2(0.5f, 1f);
            _card.anchoredPosition = new Vector2(0f, -96f);
            _card.sizeDelta = new Vector2(616f, 214f);

            SubtitleSettings settings = Control.Settings;
            Text title = XingShuUIFactory.CreateText(
                cardGo,
                "Title",
                settings.Show ? "调整语音字幕" : "调整语音字幕（字幕已关闭）",
                17,
                XingShuUITheme.PrimaryText,
                TextAnchor.MiddleLeft,
                FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(22f, -12f), new Vector2(360f, 28f));

            Button doneBtn = XingShuViewCardHelper.CreateActionButton(cardGo, "Done", "完成", Close, 86f, 30f, 13);
            XingShuViewCardHelper.PlaceTopRight(doneBtn.GetComponent<RectTransform>(), new Vector2(-22f, -11f), new Vector2(86f, 30f));

            _lookButtons = new Button[LookNames.Length];
            for (int i = 0; i < LookNames.Length; i++)
            {
                int idx = i;
                Button btn = XingShuViewCardHelper.CreateActionButton(
                    cardGo,
                    "Look_" + i,
                    LookNames[i],
                    () => PickLook(idx),
                    136f,
                    34f,
                    13);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(22f + i * 144f, -50f), new Vector2(136f, 34f));
                _lookButtons[i] = btn;
            }

            XingShuViewCardHelper.AddPercentSliderRow(
                cardGo,
                "VoiceSubtitleBarOpacity",
                "不透明度（30%–100%，越小越浅）",
                96f,
                SubtitleSettings.MinOpacity,
                SubtitleSettings.MaxOpacity,
                settings.Opacity,
                SlideOpacity,
                () => _suppressCallbacks,
                out _opacitySlider,
                out _opacityText);

            _bilingualToggle = XingShuUIFactory.CreateToggle(
                cardGo,
                "VoiceSubtitleBarBilingual",
                "双语对照（附日文台词）",
                settings.Bilingual,
                SetBilingual);
            XingShuViewCardHelper.PlaceTopLeft(_bilingualToggle.GetComponent<RectTransform>(), new Vector2(22f, -162f), new Vector2(260f, 32f));

            if (XingShuGlassSkin.IsActive)
            {
                XingShuGlassSkin.RestylePageForGlass(_canvas);
            }

            _seenChanges = -1;
            SyncControls();
        }

        private void PickLook(int index)
        {
            if (Control == null || Control.Settings == null) return;
            Do("换样式", () =>
            {
                Control.Settings.SetLook((Look)index);
                Control.Settings.Save();
                SyncControls();
            });
        }

        private void SlideOpacity(float value)
        {
            if (_suppressCallbacks || Control == null || Control.Settings == null) return;
            Do("调不透明度", () =>
            {
                _sliding = Input.GetMouseButton(0);
                Control.Settings.SetOpacity(value);
                if (!_sliding) Control.Settings.Save();
                SyncControls();
            });
        }

        private void SetBilingual(bool on)
        {
            if (_suppressCallbacks || Control == null || Control.Settings == null) return;
            Do("开关双语对照", () =>
            {
                Control.Settings.SetBilingual(on);
                Control.Settings.Save();
                SyncControls();
            });
        }

        private void SyncControls()
        {
            if (!Showing || Control == null || Control.Settings == null) return;
            SubtitleSettings settings = Control.Settings;
            if (_seenChanges == settings.Changes) return;
            _seenChanges = settings.Changes;
            _suppressCallbacks = true;
            try
            {
                if (_lookButtons != null)
                {
                    int cur = (int)settings.Look;
                    for (int i = 0; i < _lookButtons.Length; i++)
                    {
                        XingShuGlassSkin.ApplySelectableButton(_lookButtons[i], i == cur);
                    }
                }
                if (_opacitySlider != null) _opacitySlider.SetValueWithoutNotify(settings.Opacity);
                if (_opacityText != null) _opacityText.text = Mathf.RoundToInt(settings.Opacity * 100f) + "%";
                if (_bilingualToggle != null) _bilingualToggle.SetIsOnWithoutNotify(settings.Bilingual);
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private void Discard()
        {
            if (!Showing) return;
            if (_sliding && Control != null && Control.Settings != null)
            {
                _sliding = false;
                try { Control.Settings.Save(); } catch { }
            }
            Destroy(_canvas);
            _canvas = null;
            _card = null;
            _lookButtons = null;
            _opacitySlider = null;
            _opacityText = null;
            _bilingualToggle = null;
            Control?.StopPreview();
        }

        private void Shield()
        {
            XingShuOverlayInput.Register(this, () => Showing, () => XingShuOverlayInput.ScreenRect(_card));
        }

        private void LeaveCenter()
        {
            _backToCenter = false;
            if (XingShuUICenter.IsOpen)
            {
                XingShuUICenter.Toggle();
                _backToCenter = true;
            }
        }

        private void ReturnToCenter()
        {
            if (!XingShuUICenter.IsOpen)
            {
                XingShuUICenter.Toggle();
            }
        }

        private bool Typing()
        {
            try
            {
                if (Stage.inst != null && Stage.inst.focus is InputTextField) return true;
                EventSystem current = EventSystem.current;
                GameObject go = current == null ? null : current.currentSelectedGameObject;
                InputField field = go == null ? null : go.GetComponent<InputField>();
                return field != null && field.isFocused;
            }
            catch
            {
                return false;
            }
        }
    }
}
