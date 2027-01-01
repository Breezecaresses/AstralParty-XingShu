using System;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.VoiceSubtitle;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Official settings page for Character Voice Subtitles (角色语音字幕, Tab 37, <c>voice-subtitle</c>).
    /// Preserves live-preview fade-out while tweaking style/opacity/bilingual options, supports both
    /// Frosted Glass and Native UI skins, and includes full CC BY-SA 4.0 & author attribution.
    /// </summary>
    internal sealed class XingShuVoiceSubtitleView
    {
        private const string DefaultAbout = "对局中角色说话时，在画面上显示中文台词。对战中的喊声、裁判艾米和 Z3000 的语音没有字幕。";
        private const float AfterSlide = 0.7f;
        private const float AfterClick = 2.0f;
        private const float FadeOutDuration = 0.08f;
        private const float FadeInDuration = 0.20f;

        private static readonly string[] LookNames = { "底部字幕", "底部对话条", "头顶气泡", "右侧发言" };
        private static readonly string[] LookNotes =
        {
            "白字加粗黑边，前面是说话人的名牌，没有底板。",
            "左边是说话人的头像和名字，右边白底黑字。",
            "显示在说话人头顶，对战时在人物旁边；移动、出牌、使用技能或头顶放不下时，改在画面下方显示。",
            "显示在右侧短语和表情出现的那一列，叠在玩家发言上方；放不下时，改在画面下方显示。"
        };

        private sealed class FadeDestroyGuard : MonoBehaviour
        {
            internal Action OnDestroyed;
            private void OnDestroy()
            {
                OnDestroyed?.Invoke();
            }
        }

        private readonly GameObject _root;
        private Toggle _showToggle;
        private Text _aboutText;
        private Text _lookNoteText;
        private Button[] _lookButtons;
        private Slider _opacitySlider;
        private Text _opacityText;
        private Toggle _bilingualToggle;

        private CanvasGroup _centerGroup;
        private Canvas _centerCanvas;
        private GameObject _keptCard;
        private float _centerAlpha = 1f;
        private float _hideUntil;
        private bool _sliding;
        private bool _suppressCallbacks;
        private int _lastChanges = -1;
        private bool _lastGlass = false;
        private bool _hasSyncedOnce;

        internal GameObject Root => _root;

        internal XingShuVoiceSubtitleView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_VoiceSubtitle", parent.gameObject);
            FindCenterCanvas(_root.transform);
            BuildUI();

            FadeDestroyGuard guard = _root.AddComponent<FadeDestroyGuard>();
            guard.OnDestroyed = Cleanup;

            if (VoiceSubtitleRuntime.Instance != null)
            {
                VoiceSubtitleRuntime.Instance.AttachViewTick(TickFade);
            }

            UpdateSync();
        }

        private void FindCenterCanvas(Transform start)
        {
            Transform cur = start;
            while (cur != null)
            {
                CanvasGroup cg = cur.GetComponent<CanvasGroup>();
                Canvas cv = cur.GetComponent<Canvas>();
                if (cg != null && cv != null)
                {
                    _centerGroup = cg;
                    _centerCanvas = cv;
                }
                cur = cur.parent;
            }
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "VoiceSubtitleScrollView", out GameObject content);
            SubtitleSettings settings = VoiceSubtitleRuntime.Instance?.Settings;
            bool initShow = settings == null || settings.Show;
            int initLook = settings == null ? (int)SubtitleSettings.DefaultLook : (int)settings.Look;
            float initOpacity = settings == null ? SubtitleSettings.MaxOpacity : settings.Opacity;
            bool initBilingual = settings != null && settings.Bilingual;

            // Card 1: 主开关与状态说明
            GameObject mainCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_VoiceSubtitleMain", 96f);
            Text mainTitle = XingShuUIFactory.CreateText(mainCard, "Title", "角色语音字幕", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(mainTitle.rectTransform, new Vector2(20f, -14f), new Vector2(360f, 28f));

            _showToggle = XingShuUIFactory.CreateToggle(mainCard, "VoiceSubtitleShow", "显示字幕", initShow, OnShowChanged);
            XingShuViewCardHelper.PlaceTopRight(_showToggle.GetComponent<RectTransform>(), new Vector2(-20f, -14f), new Vector2(132f, 32f));

            _aboutText = XingShuUIFactory.CreateText(mainCard, "Description", VoiceSubtitleRuntime.Instance?.Problem ?? DefaultAbout, 12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(_aboutText.rectTransform, 48f, 40f, 40f);

            // Card 2: 外观（保留不随父画布隐去的实时预览效果）
            GameObject lookCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_VoiceSubtitleLook", 282f);
            Text lookTitle = XingShuUIFactory.CreateText(lookCard, "Title", "外观设置", 17, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(lookTitle.rectTransform, new Vector2(20f, -14f), new Vector2(220f, 26f));

            Text lookDesc = XingShuUIFactory.CreateText(lookCard, "Description", "调整样式、不透明度或双语时，本页其余区域会暂时隐去，画面上会实时显示一句示例。", 12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(lookDesc.rectTransform, 44f, 22f, 40f);

            Text styleLabel = XingShuUIFactory.CreateText(lookCard, "StyleLabel", "样式", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(styleLabel.rectTransform, new Vector2(20f, -76f), new Vector2(60f, 34f));

            _lookButtons = new Button[LookNames.Length];
            for (int i = 0; i < LookNames.Length; i++)
            {
                int idx = i;
                Button btn = XingShuViewCardHelper.CreateActionButton(lookCard, "Style_" + i, LookNames[i], () => OnPickLook(idx), 130f, 34f, 13);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(88f + i * 138f, -76f), new Vector2(130f, 34f));
                _lookButtons[i] = btn;
            }

            _lookNoteText = XingShuUIFactory.CreateText(lookCard, "LookNote", LookNotes[Mathf.Clamp(initLook, 0, LookNotes.Length - 1)], 12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(_lookNoteText.rectTransform, 118f, 30f, 40f);

            XingShuViewCardHelper.AddPercentSliderRow(
                lookCard,
                "VoiceSubtitleOpacity",
                "不透明度（30%–100%，越小越浅）",
                156f,
                SubtitleSettings.MinOpacity,
                SubtitleSettings.MaxOpacity,
                initOpacity,
                OnOpacityChanged,
                () => _suppressCallbacks,
                out _opacitySlider,
                out _opacityText);

            _bilingualToggle = XingShuUIFactory.CreateToggle(lookCard, "VoiceSubtitleBilingual", "双语对照（用较小的字附上日文台词；部分台词无日文仅显示中文）", initBilingual, OnBilingualChanged);
            XingShuViewCardHelper.PlaceStretchTop(_bilingualToggle.GetComponent<RectTransform>(), 228f, 32f, 40f);

            CanvasGroup keptCg = lookCard.AddComponent<CanvasGroup>();
            keptCg.ignoreParentGroups = true;
            _keptCard = lookCard;

            // Card 3: 对局中调整与恢复默认
            GameObject playCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_VoiceSubtitlePlay", 104f);
            Text playTitle = XingShuUIFactory.CreateText(playCard, "Title", "在对局中调整", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(playTitle.rectTransform, new Vector2(20f, -14f), new Vector2(240f, 26f));

            Text playDesc = XingShuUIFactory.CreateText(playCard, "Description", "收起功能中心并在画面上方打开调整面板。对局中按 F6（或点击悬浮球「调整语音字幕」）也可随时呼出或收起。", 12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(playDesc.rectTransform, 44f, 44f, 300f);

            Button adjustBtn = XingShuViewCardHelper.CreateActionButton(playCard, "OpenAdjustBar", "在画面上调整", OnOpenAdjustBar, 132f, 34f, 13);
            XingShuViewCardHelper.PlaceTopRight(adjustBtn.GetComponent<RectTransform>(), new Vector2(-138f, -34f), new Vector2(132f, 34f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(playCard, "ResetVoiceSubtitle", "恢复默认", OnReset, 108f, 34f, 13);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-20f, -34f), new Vector2(108f, 34f));

            // Card 4: 台词来源与致谢（CC BY-SA 4.0）
            GameObject sourceCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_VoiceSubtitleSource", 118f);
            Text sourceTitle = XingShuUIFactory.CreateText(sourceCard, "Title", "台词来源与致谢", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(sourceTitle.rectTransform, new Vector2(20f, -14f), new Vector2(260f, 26f));

            Text sourceBody = XingShuUIFactory.CreateText(
                sourceCard,
                "SourceText",
                "模块设计与实现致谢：南瓜马车。\n台词整理自英文 Astral Party Wiki（astralparty.miraheze.org），按 CC BY-SA 4.0 许可使用（creativecommons.org/licenses/by-sa/4.0）；没有官方中文的台词由作者翻译，整理和翻译后的台词按同一许可提供。",
                12,
                XingShuUITheme.SecondaryText,
                TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(sourceBody.rectTransform, 46f, 64f, 40f);
        }

        private void OnShowChanged(bool on)
        {
            if (_suppressCallbacks || VoiceSubtitleRuntime.Instance == null) return;
            VoiceSubtitleRuntime.Instance.Settings.SetShow(on);
            VoiceSubtitleRuntime.Instance.Settings.Save();
            UpdateSync();
        }

        private void OnPickLook(int idx)
        {
            if (VoiceSubtitleRuntime.Instance == null) return;
            VoiceSubtitleRuntime.Instance.Settings.SetLook((Look)idx);
            VoiceSubtitleRuntime.Instance.Settings.Save();
            UpdateSync();
            Peek(AfterClick);
        }

        private void OnOpacityChanged(float value)
        {
            if (_suppressCallbacks || VoiceSubtitleRuntime.Instance == null) return;
            _sliding = Input.GetMouseButton(0) || Input.touchCount > 0;
            VoiceSubtitleRuntime.Instance.Settings.SetOpacity(value);
            if (!_sliding) VoiceSubtitleRuntime.Instance.Settings.Save();
            UpdateSync();
            Peek(_sliding ? AfterSlide : AfterClick);
        }

        private void OnBilingualChanged(bool on)
        {
            if (_suppressCallbacks || VoiceSubtitleRuntime.Instance == null) return;
            VoiceSubtitleRuntime.Instance.Settings.SetBilingual(on);
            VoiceSubtitleRuntime.Instance.Settings.Save();
            UpdateSync();
            Peek(AfterClick);
        }

        private void OnOpenAdjustBar()
        {
            RestoreCenter();
            VoiceSubtitleRuntime.Instance?.OpenAdjustBar();
        }

        private void OnReset()
        {
            if (VoiceSubtitleRuntime.Instance == null) return;
            VoiceSubtitleRuntime.Instance.Settings.Reset();
            VoiceSubtitleRuntime.Instance.Settings.Save();
            UpdateSync();
            Peek(AfterClick);
        }

        private void Peek(float seconds)
        {
            if (VoiceSubtitleRuntime.Instance != null && VoiceSubtitleRuntime.Instance.Preview(seconds + 0.2f))
            {
                _hideUntil = Time.unscaledTime + seconds;
            }
        }

        private void TickFade()
        {
            if (_sliding && !Input.GetMouseButton(0) && Input.touchCount == 0)
            {
                _sliding = false;
                VoiceSubtitleRuntime.Instance?.Settings?.Save();
            }
            if (_sliding)
            {
                Peek(AfterSlide);
            }
            if (_centerGroup == null || _centerCanvas == null) return;
            if (!_centerCanvas.enabled || _keptCard == null || !_keptCard.activeInHierarchy)
            {
                _hideUntil = 0f;
            }
            bool hiding = Time.unscaledTime < _hideUntil;
            float target = hiding ? 0f : 1f;
            if (Mathf.Abs(_centerAlpha - target) > 0.001f)
            {
                _centerAlpha = Mathf.MoveTowards(_centerAlpha, target, Time.unscaledDeltaTime / (hiding ? FadeOutDuration : FadeInDuration));
                _centerGroup.alpha = _centerAlpha;
                _centerGroup.blocksRaycasts = _centerCanvas.enabled && _centerAlpha > 0.5f;
            }
        }

        private void RestoreCenter()
        {
            if (_centerGroup != null)
            {
                _centerGroup.alpha = 1f;
                if (_centerCanvas != null)
                {
                    _centerGroup.blocksRaycasts = _centerCanvas.enabled;
                }
            }
            _centerAlpha = 1f;
            _hideUntil = 0f;
        }

        private void Cleanup()
        {
            if (_sliding)
            {
                _sliding = false;
                try { VoiceSubtitleRuntime.Instance?.Settings?.Save(); } catch { }
            }
            if (VoiceSubtitleRuntime.Instance != null)
            {
                VoiceSubtitleRuntime.Instance.DetachViewTick(TickFade);
            }
            RestoreCenter();
            _centerGroup = null;
            _centerCanvas = null;
        }

        internal void UpdateSync()
        {
            VoiceSubtitleRuntime rt = VoiceSubtitleRuntime.Instance;
            SubtitleSettings settings = rt?.Settings;
            if (settings == null) return;

            bool glass = XingShuGlassSkin.IsDarkSurfaceActive;
            string about = rt.Problem ?? DefaultAbout;
            if (_aboutText != null && _aboutText.text != about)
            {
                _aboutText.text = about;
            }

            if (_hasSyncedOnce && _lastChanges == settings.Changes && _lastGlass == glass)
            {
                return;
            }
            _hasSyncedOnce = true;
            _lastChanges = settings.Changes;
            _lastGlass = glass;

            _suppressCallbacks = true;
            try
            {
                if (_showToggle != null && _showToggle.isOn != settings.Show)
                {
                    _showToggle.SetIsOnWithoutNotify(settings.Show);
                }
                int curLook = Mathf.Clamp((int)settings.Look, 0, LookNames.Length - 1);
                if (_lookButtons != null)
                {
                    for (int i = 0; i < _lookButtons.Length; i++)
                    {
                        XingShuGlassSkin.ApplySelectableButton(_lookButtons[i], i == curLook);
                    }
                }
                if (_lookNoteText != null)
                {
                    _lookNoteText.text = LookNotes[curLook];
                }
                if (_opacitySlider != null)
                {
                    _opacitySlider.SetValueWithoutNotify(settings.Opacity);
                }
                if (_opacityText != null)
                {
                    _opacityText.text = Mathf.RoundToInt(settings.Opacity * 100f) + "%";
                }
                if (_bilingualToggle != null && _bilingualToggle.isOn != settings.Bilingual)
                {
                    _bilingualToggle.SetIsOnWithoutNotify(settings.Bilingual);
                }
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }
    }
}
