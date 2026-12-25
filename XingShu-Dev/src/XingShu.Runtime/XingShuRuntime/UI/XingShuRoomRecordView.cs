using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Social;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Official settings page for Room Record Helper (房间记录助手, Tab 39, <c>room-record-helper</c>).
    /// Built with latest XingShu Glass v2 + Native Dual Skin cards: manages one-click room presets,
    /// cross-restart memory &amp; auto-selection strategies, fixed numeric password, and No-Bot Start.
    /// </summary>
    internal sealed class XingShuRoomRecordView
    {
        private static readonly string[] DiffLabels = { "记忆上次", "自动最高难度", "关闭" };
        private static readonly string[] ThinkLabels = { "记忆上次", "自动最长", "关闭" };
        private static readonly string[] StoryLabels = { "记忆上次", "自动跳过", "关闭" };
        private static readonly string[] PwdLabels = { "记忆上次", "固定密码", "不自动填" };

        private readonly GameObject _root;
        private Toggle _enabledToggle;
        private Toggle _noBotToggle;
        private Toggle _quickBarToggle;
        private Toggle _rememberModeToggle;
        private Text _statusText;
        private Text _pwdHintText;
        private InputField _fixedPwdInput;
        private Button[] _diffButtons;
        private Button[] _thinkButtons;
        private Button[] _storyButtons;
        private Button[] _pwdButtons;
        private GameObject _presetsListContainer;
        private Text _presetsHeaderText;

        private bool _suppressCallbacks;
        private int _lastRevision = -1;
        private bool _lastGlass;
        private bool _hasSyncedOnce;
        private string _lastStatus = "";

        internal GameObject Root => _root;

        internal XingShuRoomRecordView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_RoomRecord", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "RoomRecordScrollView", out GameObject content);

            // Card 1: Master Switch + No-Bot Start + Quick Bar
            GameObject headerCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_RoomRecordHeader", 168f, featureHeader: true);
            Text title = XingShuUIFactory.CreateText(headerCard, "Title", "房间记录助手", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -14f), new Vector2(300f, 28f));

            _enabledToggle = XingShuUIFactory.CreateToggle(headerCard, "RoomRecordEnabled", "启用助手", RoomRecordRuntime.IsEnabled, val =>
            {
                if (_suppressCallbacks) return;
                RoomRecordRuntime.SetEnabled(val);
                UpdateSync();
            });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(142f, 32f));

            _statusText = XingShuUIFactory.CreateText(headerCard, "Status", "", 12, XingShuUITheme.SecondaryText, TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 46f, 34f, 40f);

            _noBotToggle = XingShuUIFactory.CreateToggle(headerCard, "RoomRecordNoBot", "缺人不补人机直接开局（自定义房房主生效，等待房内也可切换）", RoomRecordRuntime.NoBotEnabled, val =>
            {
                if (_suppressCallbacks) return;
                RoomRecordRuntime.SetNoBotEnabled(val, showToast: true);
                UpdateSync();
            });
            XingShuViewCardHelper.PlaceTopLeft(_noBotToggle.GetComponent<RectTransform>(), new Vector2(20f, -86f), new Vector2(560f, 32f));

            _quickBarToggle = XingShuUIFactory.CreateToggle(headerCard, "RoomRecordQuickBar", "在房间列表与创建房间页顶部显示「一键建房」漫画快捷条", RoomRecordRuntime.ShowQuickBar, val =>
            {
                if (_suppressCallbacks) return;
                RoomRecordRuntime.SetShowQuickBar(val);
                UpdateSync();
            });
            XingShuViewCardHelper.PlaceTopLeft(_quickBarToggle.GetComponent<RectTransform>(), new Vector2(20f, -124f), new Vector2(560f, 32f));

            // Card 2: Saved One-Click Quick-Create Presets (Dynamic height)
            GameObject presetsCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_RoomRecordPresets", 190f);
            var pLayout = presetsCard.GetComponent<LayoutElement>();
            if (pLayout != null)
            {
                pLayout.minHeight = 136f;
                pLayout.preferredHeight = -1f;
            }
            var pVlg = presetsCard.AddComponent<VerticalLayoutGroup>();
            pVlg.padding = new RectOffset(18, 18, 14, 14);
            pVlg.spacing = 8f;
            pVlg.childControlWidth = true;
            pVlg.childControlHeight = true;
            pVlg.childForceExpandWidth = true;
            pVlg.childForceExpandHeight = false;
            var pCsf = presetsCard.AddComponent<ContentSizeFitter>();
            pCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject pHead = XingShuUIFactory.CreateUIObject("PresetsHeader", presetsCard);
            var pHeadLe = pHead.AddComponent<LayoutElement>();
            pHeadLe.preferredHeight = 34f;

            _presetsHeaderText = XingShuUIFactory.CreateText(pHead, "PresetsTitle", "一键快捷建房预设（最多 4 组）", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(_presetsHeaderText.rectTransform, new Vector2(0f, -3f), new Vector2(320f, 28f));

            Button saveCurBtn = XingShuViewCardHelper.CreateActionButton(pHead, "SaveCurPresetBtn", "保存当前建房/房间", () =>
            {
                RoomRecordRuntime.SaveCurrentAsPreset(null);
                UpdateSync();
            }, 148f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(saveCurBtn.GetComponent<RectTransform>(), new Vector2(-92f, -2f), new Vector2(148f, 30f));

            Button clearPresetsBtn = XingShuViewCardHelper.CreateActionButton(pHead, "ClearPresetsBtn", "清空预设", () =>
            {
                RoomRecordRuntime.ClearAllPresets();
                UpdateSync();
            }, 84f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(clearPresetsBtn.GetComponent<RectTransform>(), new Vector2(0f, -2f), new Vector2(84f, 30f));

            _presetsListContainer = XingShuUIFactory.CreateUIObject("PresetsRows", presetsCard);
            var rowsVlg = _presetsListContainer.AddComponent<VerticalLayoutGroup>();
            rowsVlg.spacing = 6f;
            rowsVlg.childControlWidth = true;
            rowsVlg.childControlHeight = true;
            rowsVlg.childForceExpandWidth = true;
            rowsVlg.childForceExpandHeight = false;

            // Card 3: Smart Memory & Auto-Selection Strategies + Fixed Password
            GameObject stratCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_RoomRecordStrategy", 344f);
            Text sTitle = XingShuUIFactory.CreateText(stratCard, "StratTitle", "跨重启记忆与建房自动策略", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(sTitle.rectTransform, new Vector2(20f, -14f), new Vector2(320f, 26f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(stratCard, "ResetRoomRecordBtn", "恢复默认", () =>
            {
                RoomRecordRuntime.ResetDefaults();
                UpdateSync();
            }, 96f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(96f, 30f));

            _rememberModeToggle = XingShuUIFactory.CreateToggle(stratCard, "RoomRecordRemMode", "重启游戏后恢复上次房间列表模式、地图、倍速、规则与房名标签", RoomRecordRuntime.RememberMode, val =>
            {
                if (_suppressCallbacks) return;
                RoomRecordRuntime.SetRememberMode(val);
            });
            XingShuViewCardHelper.PlaceTopLeft(_rememberModeToggle.GetComponent<RectTransform>(), new Vector2(20f, -48f), new Vector2(560f, 32f));

            _diffButtons = BuildStrategyRow(stratCard, "难度策略", DiffLabels, 90f, idx =>
            {
                RoomRecordRuntime.SetDifficultyStrategy((RoomDifficultyStrategy)idx);
                UpdateSync();
            });
            _thinkButtons = BuildStrategyRow(stratCard, "思考时间", ThinkLabels, 134f, idx =>
            {
                RoomRecordRuntime.SetThinkTimeStrategy((RoomThinkTimeStrategy)idx);
                UpdateSync();
            });
            _storyButtons = BuildStrategyRow(stratCard, "跳过剧情", StoryLabels, 178f, idx =>
            {
                RoomRecordRuntime.SetSkipStoryStrategy((RoomSkipStoryStrategy)idx);
                UpdateSync();
            });
            _pwdButtons = BuildStrategyRow(stratCard, "房间密码", PwdLabels, 222f, idx =>
            {
                RoomRecordRuntime.SetPasswordStrategy((RoomPasswordStrategy)idx);
                UpdateSync();
            });

            Text pwdLbl = XingShuUIFactory.CreateText(stratCard, "FixedPwdLbl", "固定密码", 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(pwdLbl.rectTransform, new Vector2(20f, -268f), new Vector2(88f, 34f));

            _fixedPwdInput = XingShuUIFactory.CreateInputField(
                stratCard,
                "RoomRecordFixedPwdInput",
                "1–6 位纯数字（可含前导 0，如 0012）",
                RoomRecordRuntime.FixedPassword,
                "room_record_fixed_pwd",
                null,
                null,
                13);
            var inpRt = _fixedPwdInput.GetComponent<RectTransform>();
            inpRt.anchorMin = new Vector2(0f, 1f);
            inpRt.anchorMax = new Vector2(1f, 1f);
            inpRt.pivot = new Vector2(0.5f, 1f);
            inpRt.offsetMin = new Vector2(114f, -302f);
            inpRt.offsetMax = new Vector2(-194f, -268f);

            Button savePwdBtn = XingShuViewCardHelper.CreateActionButton(stratCard, "SaveFixedPwdBtn", "保存密码", () =>
            {
                string raw = _fixedPwdInput != null ? _fixedPwdInput.text : "";
                RoomRecordRuntime.SetFixedPassword(raw, out string msg);
                if (_pwdHintText != null) _pwdHintText.text = msg;
                UpdateSync();
            }, 86f, 34f, 12);
            XingShuViewCardHelper.PlaceTopRight(savePwdBtn.GetComponent<RectTransform>(), new Vector2(-100f, -268f), new Vector2(86f, 34f));

            Button clearPwdBtn = XingShuViewCardHelper.CreateActionButton(stratCard, "ClearFixedPwdBtn", "清空", () =>
            {
                if (_fixedPwdInput != null) _fixedPwdInput.text = "";
                RoomRecordRuntime.SetFixedPassword("", out string msg);
                if (_pwdHintText != null) _pwdHintText.text = msg;
                UpdateSync();
            }, 74f, 34f, 12);
            XingShuViewCardHelper.PlaceTopRight(clearPwdBtn.GetComponent<RectTransform>(), new Vector2(-20f, -268f), new Vector2(74f, 34f));

            _pwdHintText = XingShuUIFactory.CreateText(stratCard, "FixedPwdHint", "仅在打开建房页或切换模式时初始化填充，不会覆盖你在当次建房中手动修改或清空的密码。", 11, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_pwdHintText.rectTransform, 308f, 24f, 40f);

            // Card 4: Notes & Credits
            GameObject infoCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_RoomRecordInfo", 110f);
            Text infoTitle = XingShuUIFactory.CreateText(infoCard, "InfoTitle", "说明与灵感致谢", 15, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(infoTitle.rectTransform, new Vector2(20f, -12f), new Vector2(260f, 24f));
            Text infoBody = XingShuUIFactory.CreateText(
                infoCard,
                "InfoBody",
                "• 缺人不补人机仅对自定义房间房主生效（匹配房与捉迷藏自动避让，且不影响桌面端/手机端远程指令开局）；缺人点击开始游戏后确认原版提示即可直接不补人机开局。\n• 灵感参考致谢：AutoDifficulty / NoBotMod (TenkinMori)，由星枢双端原生零 Harmony 重构。",
                12,
                XingShuUITheme.SecondaryText,
                TextAnchor.UpperLeft);
            XingShuViewCardHelper.PlaceStretchTop(infoBody.rectTransform, 40f, 62f, 40f);
        }

        private static Button[] BuildStrategyRow(GameObject card, string label, string[] options, float topY, Action<int> onPick)
        {
            Text lbl = XingShuUIFactory.CreateText(card, "Lbl_" + label, label, 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(lbl.rectTransform, new Vector2(20f, -topY), new Vector2(88f, 34f));

            var buttons = new Button[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                Button btn = XingShuViewCardHelper.CreateActionButton(card, "Btn_" + label + "_" + i, options[i], () => onPick(idx), 124f, 34f, 12);
                XingShuViewCardHelper.PlaceTopLeft(btn.GetComponent<RectTransform>(), new Vector2(114f + i * 132f, -topY), new Vector2(124f, 34f));
                buttons[i] = btn;
            }
            return buttons;
        }

        internal void UpdateSync()
        {
            bool glass = XingShuGlassSkin.IsActive;
            int rev = RoomRecordRuntime.StateRevision;
            string status = RoomRecordRuntime.StatusMessage;

            if (_statusText != null && _lastStatus != status)
            {
                _lastStatus = status;
                _statusText.text = status;
            }

            if (_hasSyncedOnce && _lastRevision == rev && _lastGlass == glass) return;
            _hasSyncedOnce = true;
            _lastRevision = rev;
            _lastGlass = glass;

            _suppressCallbacks = true;
            try
            {
                if (_enabledToggle != null) _enabledToggle.SetIsOnWithoutNotify(RoomRecordRuntime.IsEnabled);
                if (_noBotToggle != null) _noBotToggle.SetIsOnWithoutNotify(RoomRecordRuntime.NoBotEnabled);
                if (_quickBarToggle != null) _quickBarToggle.SetIsOnWithoutNotify(RoomRecordRuntime.ShowQuickBar);
                if (_rememberModeToggle != null) _rememberModeToggle.SetIsOnWithoutNotify(RoomRecordRuntime.RememberMode);
            }
            finally
            {
                _suppressCallbacks = false;
            }

            ApplySelection(_diffButtons, (int)RoomRecordRuntime.DifficultyStrategy);
            ApplySelection(_thinkButtons, (int)RoomRecordRuntime.ThinkTimeStrategy);
            ApplySelection(_storyButtons, (int)RoomRecordRuntime.SkipStoryStrategy);
            ApplySelection(_pwdButtons, (int)RoomRecordRuntime.PasswordStrategy);

            RebuildPresetsList();
        }

        private static void ApplySelection(Button[] buttons, int activeIdx)
        {
            if (buttons == null) return;
            for (int i = 0; i < buttons.Length; i++)
            {
                XingShuGlassSkin.ApplySelectableButton(buttons[i], i == activeIdx);
            }
        }

        private void RebuildPresetsList()
        {
            if (_presetsListContainer == null) return;
            for (int i = _presetsListContainer.transform.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_presetsListContainer.transform.GetChild(i).gameObject);
            }

            List<RoomQuickPreset> presets = RoomRecordRuntime.GetPresetsSnapshot();
            RoomQuickPreset last = RoomRecordRuntime.GetLastCreatedSnapshot();
            int activeIdx = RoomRecordRuntime.ActivePresetIndex;

            if (_presetsHeaderText != null)
            {
                _presetsHeaderText.text = $"一键快捷建房预设（{presets.Count} / {RoomRecordPolicy.MaxSavedPresets}）";
            }

            if (presets.Count == 0 && last == null)
            {
                GameObject emptyGo = XingShuUIFactory.CreateUIObject("EmptyPresetsRow", _presetsListContainer);
                var le = emptyGo.AddComponent<LayoutElement>();
                le.preferredHeight = 40f;
                Text emptyTxt = XingShuUIFactory.CreateText(
                    emptyGo,
                    "EmptyText",
                    "暂无快捷预设。正常建房一次会自动记录「上次建房」，或在创建房间页点击「＋ 存为预设」固定常用配置与密码。",
                    12,
                    XingShuUITheme.SecondaryText,
                    TextAnchor.MiddleLeft);
                XingShuViewCardHelper.PlaceStretchTop(emptyTxt.rectTransform, 4f, 32f, 8f);
                return;
            }

            for (int i = 0; i < presets.Count; i++)
            {
                int idx = i;
                RoomQuickPreset item = presets[i];
                bool isActive = idx == activeIdx;
                AddPresetRow(
                    (isActive ? "[快捷] " : $"[预设{idx + 1}] ") + RoomRecordRuntime.FormatPresetDisplay(item),
                    item,
                    showSelectBtn: presets.Count > 1 && !isActive,
                    onSelect: () => { RoomRecordRuntime.SelectActivePreset(idx); UpdateSync(); },
                    showDeleteBtn: true,
                    onDelete: () => { RoomRecordRuntime.DeletePreset(idx); UpdateSync(); });
            }

            if (last != null)
            {
                AddPresetRow(
                    "[上次建房] " + RoomRecordRuntime.FormatPresetDisplay(last),
                    last,
                    showSelectBtn: false,
                    onSelect: null,
                    showDeleteBtn: false,
                    onDelete: null);
            }

            if (XingShuGlassSkin.IsActive)
            {
                XingShuGlassSkin.RestylePageForGlass(_root);
            }
        }

        private void AddPresetRow(
            string summary,
            RoomQuickPreset preset,
            bool showSelectBtn,
            Action onSelect,
            bool showDeleteBtn,
            Action onDelete)
        {
            GameObject row = XingShuUIFactory.CreateUIObject("PresetRow", _presetsListContainer);
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 40f;

            Image rowBg = row.AddComponent<Image>();
            rowBg.sprite = XingShuUIAssetService.GetRoundedFallbackSprite(8);
            rowBg.type = Image.Type.Sliced;
            rowBg.color = XingShuGlassSkin.IsActive
                ? new Color(1f, 1f, 1f, 0.06f)
                : new Color(0.94f, 0.95f, 0.98f, 0.90f);

            float rightPad = 8f;
            if (showDeleteBtn)
            {
                Button delBtn = XingShuViewCardHelper.CreateActionButton(row, "DelBtn", "删除", onDelete, 60f, 30f, 12);
                XingShuViewCardHelper.PlaceTopRight(delBtn.GetComponent<RectTransform>(), new Vector2(-rightPad, -5f), new Vector2(60f, 30f));
                rightPad += 66f;
            }
            if (showSelectBtn)
            {
                Button selBtn = XingShuViewCardHelper.CreateActionButton(row, "SelBtn", "设为快捷", onSelect, 78f, 30f, 12);
                XingShuViewCardHelper.PlaceTopRight(selBtn.GetComponent<RectTransform>(), new Vector2(-rightPad, -5f), new Vector2(78f, 30f));
                rightPad += 84f;
            }
            Button createBtn = XingShuViewCardHelper.CreateActionButton(row, "QuickCreateBtn", "一键建房", () =>
            {
                RoomRecordRuntime.QuickCreateFromPreset(preset);
                UpdateSync();
            }, 82f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(createBtn.GetComponent<RectTransform>(), new Vector2(-rightPad, -5f), new Vector2(82f, 30f));
            XingShuGlassSkin.ApplySelectableButton(createBtn, true);
            rightPad += 90f;

            Text lbl = XingShuUIFactory.CreateText(row, "Summary", summary, 13, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.offsetMin = new Vector2(12f, 0f);
            lrt.offsetMax = new Vector2(-rightPad, 0f);
        }
    }
}
