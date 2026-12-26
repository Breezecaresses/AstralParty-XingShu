using System;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// 功能中心 - 战绩回放快捷播放器 Modern UI 页面 (Phase 2C-2A)
    /// 纯粹的 View 层，100% 委托 ReplayPlayerGUI 底层解析与播放调度
    /// 遵循 R3.2 / R4 纯色半透拟态磨砂玻璃规范 (4 张紧凑卡片，无滚动条)
    /// </summary>
    internal sealed class XingShuReplayView
    {
        private readonly GameObject _root;
        private Text _statusIndicatorText;
        private Text _hotkeyBadgeText;

        // Card 2: 录像代码输入卡片
        private InputField _replayIdInput;
        private Button _pasteBtn;
        private Button _clearBtn;

        // Card 3: 播放控制卡片
        private Button _playStandardBtn;
        private Button _playDirectBtn;

        // Card 4: 状态反馈卡片
        private Text _statusMsgText;

        private bool _suppressCallbacks;
        private string _lastObservedReplayId = "";
        private string _lastObservedStatusMsg = "";
        private bool _lastObservedIsBusy;
        private string _lastObservedHotkey;

        internal GameObject Root => _root;

        internal XingShuReplayView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_Replay", parent.gameObject);
            RectTransform rootRt = _root.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            BuildUI();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "ReplayScrollView", out GameObject content);

            // 1. 特色功能卡片
            BuildHeaderCard(content);

            // 2. 录像识别码输入卡片
            BuildInputCard(content);

            // 3. 播放控制卡片
            BuildControlCard(content);

            // 4. 状态反馈卡片
            BuildStatusCard(content);

            // 初始状态同步
            UpdateSync(force: true);
        }

        private void BuildHeaderCard(GameObject parent)
        {
            GameObject headerGo = XingShuViewCardHelper.CreateCardContainer(parent, "FeatureHeaderCard", 76f, featureHeader: true);

            // 标题: 录像回放
            Text titleTxt = XingShuUIFactory.CreateText(headerGo, "Title", "录像回放", 20, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform titleRt = titleTxt.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 0.5f);
            titleRt.anchorMax = new Vector2(0f, 0.5f);
            titleRt.pivot = new Vector2(0f, 0.5f);
            titleRt.anchoredPosition = new Vector2(24f, 10f);
            titleRt.sizeDelta = new Vector2(260f, 26f);

            // 说明文案
            Text subTxt = XingShuUIFactory.CreateText(headerGo, "Subtitle", "本地 / 在线录像文件解析与复盘回放", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            RectTransform subRt = subTxt.rectTransform;
            subRt.anchorMin = new Vector2(0f, 0.5f);
            subRt.anchorMax = new Vector2(0f, 0.5f);
            subRt.pivot = new Vector2(0f, 0.5f);
            subRt.anchoredPosition = new Vector2(24f, -14f);
            subRt.sizeDelta = new Vector2(360f, 22f);

            // 状态指示文本 (置于快捷键徽章左侧，避免重叠)
            _statusIndicatorText = XingShuUIFactory.CreateText(headerGo, "StatusIndicator", "● 准备就绪", 15, XingShuUITheme.Positive, TextAnchor.MiddleRight, FontStyle.Bold);
            RectTransform statusRt = _statusIndicatorText.rectTransform;
            statusRt.anchorMin = new Vector2(1f, 0.5f);
            statusRt.anchorMax = new Vector2(1f, 0.5f);
            statusRt.pivot = new Vector2(1f, 0.5f);
            statusRt.anchoredPosition = new Vector2(-246f, 0f);
            statusRt.sizeDelta = new Vector2(120f, 26f);

            // 快捷键徽章 (绑定 XingShuHotkeys.Display(XingShuShortcut.ReplayPanel), 圆角 8px)
            _lastObservedHotkey = XingShuHotkeys.Display(XingShuShortcut.ReplayPanel);
            GameObject badgeGo = XingShuUIFactory.CreateUIObject("HotkeyBadge", headerGo);
            RectTransform badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(1f, 0.5f);
            badgeRt.anchorMax = new Vector2(1f, 0.5f);
            badgeRt.pivot = new Vector2(1f, 0.5f);
            badgeRt.anchoredPosition = new Vector2(-24f, 0f);
            badgeRt.sizeDelta = new Vector2(210f, 26f);

            Image badgeImg = badgeGo.AddComponent<Image>();
            badgeImg.sprite = XingShuUIAssetService.GetSprite("hotkey_badge.png");
            badgeImg.type = Image.Type.Sliced;
            badgeImg.color = XingShuUIAssetService.IsFallbackSprite(badgeImg.sprite) ? new Color(0.15f, 0.18f, 0.24f, 0.85f) : Color.white;

            _hotkeyBadgeText = XingShuUIFactory.CreateText(badgeGo, "Text", $"[{_lastObservedHotkey}]", 12, XingShuUITheme.CyanAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            RectTransform btRt = _hotkeyBadgeText.rectTransform;
            btRt.anchorMin = Vector2.zero;
            btRt.anchorMax = Vector2.one;
            btRt.pivot = new Vector2(0.5f, 0.5f);
            btRt.offsetMin = Vector2.zero;
            btRt.offsetMax = Vector2.zero;
        }

        private void BuildInputCard(GameObject parent)
        {
            GameObject cardGo = XingShuViewCardHelper.CreateCardContainer(parent, "Card_ReplayId", 88f);

            // 标签: 对战识别码 / 录像文件名 (14px Bold, #F4F7FA)
            Text labelTxt = XingShuUIFactory.CreateText(cardGo, "Label", "对战识别码 / 录像文件名", 14, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform lRt = labelTxt.rectTransform;
            lRt.anchorMin = new Vector2(0f, 1f);
            lRt.anchorMax = new Vector2(1f, 1f);
            lRt.pivot = new Vector2(0f, 1f);
            lRt.anchoredPosition = new Vector2(24f, -14f);
            lRt.sizeDelta = new Vector2(-280f, 20f);

            // 辅助提示 (12px, #7F8998)
            Text tipTxt = XingShuUIFactory.CreateText(cardGo, "Tip", "(支持粘贴对战结算ID或本地录像文件名)", 12, XingShuUITheme.MutedText, TextAnchor.MiddleRight);
            RectTransform tipRt = tipTxt.rectTransform;
            tipRt.anchorMin = new Vector2(1f, 1f);
            tipRt.anchorMax = new Vector2(1f, 1f);
            tipRt.pivot = new Vector2(1f, 1f);
            tipRt.anchoredPosition = new Vector2(-24f, -14f);
            tipRt.sizeDelta = new Vector2(250f, 20f);

            // 输入框
            _replayIdInput = XingShuUIFactory.CreateInputField(
                cardGo,
                "Input_ReplayId",
                "请输入或粘贴录像识别码...",
                ReplayPlayerGUI.ReplayId,
                "ReplayPlayerGUI.ReplayId",
                delegate(string val)
                {
                    if (_suppressCallbacks) return;
                    ReplayPlayerGUI.ReplayId = val;
                },
                delegate(string val)
                {
                    if (_suppressCallbacks) return;
                    ReplayPlayerGUI.ReplayId = val;
                },
                13
            );
            RectTransform inputRt = _replayIdInput.GetComponent<RectTransform>();
            inputRt.anchorMin = new Vector2(0f, 1f);
            inputRt.anchorMax = new Vector2(1f, 1f);
            inputRt.pivot = new Vector2(0f, 1f);
            inputRt.anchoredPosition = new Vector2(24f, -42f);
            inputRt.sizeDelta = new Vector2(-172f, 34f);

            Sprite btnSec = XingShuUIAssetService.GetSprite("button_secondary.png");

            // 粘贴按钮
            _pasteBtn = XingShuUIFactory.CreateButton(
                cardGo,
                "Btn_Paste",
                "粘贴",
                btnSec,
                Color.white,
                XingShuUITheme.PrimaryText,
                delegate
                {
                    ReplayPlayerGUI.PasteReplayId();
                    if (_replayIdInput != null)
                    {
                        _replayIdInput.text = ReplayPlayerGUI.ReplayId;
                    }
                },
                13
            );
            RectTransform pasteRt = _pasteBtn.GetComponent<RectTransform>();
            pasteRt.anchorMin = new Vector2(1f, 1f);
            pasteRt.anchorMax = new Vector2(1f, 1f);
            pasteRt.pivot = new Vector2(1f, 1f);
            pasteRt.anchoredPosition = new Vector2(-88f, -42f);
            pasteRt.sizeDelta = new Vector2(60f, 34f);

            // 清空按钮
            _clearBtn = XingShuUIFactory.CreateButton(
                cardGo,
                "Btn_Clear",
                "清空",
                btnSec,
                Color.white,
                XingShuUITheme.SecondaryText,
                delegate
                {
                    ReplayPlayerGUI.ClearReplayId();
                    if (_replayIdInput != null)
                    {
                        _replayIdInput.text = "";
                    }
                },
                13
            );
            RectTransform clearRt = _clearBtn.GetComponent<RectTransform>();
            clearRt.anchorMin = new Vector2(1f, 1f);
            clearRt.anchorMax = new Vector2(1f, 1f);
            clearRt.pivot = new Vector2(1f, 1f);
            clearRt.anchoredPosition = new Vector2(-24f, -42f);
            clearRt.sizeDelta = new Vector2(56f, 34f);
        }

        private void BuildControlCard(GameObject parent)
        {
            GameObject cardGo = XingShuViewCardHelper.CreateCardContainer(parent, "Card_PlayActions", 72f);

            Sprite btnPri = XingShuUIAssetService.GetSprite("button_primary.png");
            Sprite btnSec = XingShuUIAssetService.GetSprite("button_secondary.png");

            // 主按钮: 播放回放 (标准流程)
            _playStandardBtn = XingShuUIFactory.CreateButton(
                cardGo,
                "Btn_PlayStandard",
                "播放回放 (标准流程)",
                btnPri,
                Color.white,
                Color.white,
                delegate
                {
                    ReplayPlayerGUI.RequestPlayStandard();
                },
                14
            );
            RectTransform psRt = _playStandardBtn.GetComponent<RectTransform>();
            psRt.anchorMin = new Vector2(0f, 0.5f);
            psRt.anchorMax = new Vector2(0.5f, 0.5f);
            psRt.pivot = new Vector2(0.5f, 0.5f);
            psRt.offsetMin = new Vector2(24f, -20f);
            psRt.offsetMax = new Vector2(-8f, 20f);

            // 次按钮: 直接进入 (跳过结算)
            _playDirectBtn = XingShuUIFactory.CreateButton(
                cardGo,
                "Btn_PlayDirect",
                "直接进入 (跳过结算)",
                btnSec,
                Color.white,
                XingShuUITheme.PrimaryText,
                delegate
                {
                    ReplayPlayerGUI.RequestPlayDirect();
                },
                14
            );
            RectTransform pdRt = _playDirectBtn.GetComponent<RectTransform>();
            pdRt.anchorMin = new Vector2(0.5f, 0.5f);
            pdRt.anchorMax = new Vector2(1f, 0.5f);
            pdRt.pivot = new Vector2(0.5f, 0.5f);
            pdRt.offsetMin = new Vector2(8f, -20f);
            pdRt.offsetMax = new Vector2(-24f, 20f);
        }

        private void BuildStatusCard(GameObject parent)
        {
            GameObject cardGo = XingShuViewCardHelper.CreateCardContainer(parent, "Card_StatusFeedback", 56f);

            // 状态标签
            Text labelTxt = XingShuUIFactory.CreateText(cardGo, "Label", "状态:", 13, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            RectTransform lRt = labelTxt.rectTransform;
            lRt.anchorMin = new Vector2(0f, 0.5f);
            lRt.anchorMax = new Vector2(0f, 0.5f);
            lRt.pivot = new Vector2(0f, 0.5f);
            lRt.anchoredPosition = new Vector2(24f, 0f);
            lRt.sizeDelta = new Vector2(45f, 24f);

            // 状态文本
            _statusMsgText = XingShuUIFactory.CreateText(cardGo, "StatusMessage", "等待输入录像代码并开始播放...", 13, XingShuUITheme.MutedText, TextAnchor.MiddleLeft);
            _statusMsgText.supportRichText = true;
            RectTransform smRt = _statusMsgText.rectTransform;
            smRt.anchorMin = new Vector2(0f, 0.5f);
            smRt.anchorMax = new Vector2(1f, 0.5f);
            smRt.pivot = new Vector2(0f, 0.5f);
            smRt.offsetMin = new Vector2(72f, -14f);
            smRt.offsetMax = new Vector2(-24f, 14f);
        }

        internal void UpdateSync(bool force = false)
        {
            string curId = ReplayPlayerGUI.ReplayId;
            string curMsg = ReplayPlayerGUI.StatusMsg;
            bool curBusy = ReplayPlayerGUI.IsBusy;
            string curHotkey = XingShuHotkeys.Display(XingShuShortcut.ReplayPanel);

            // 1. 同步热键徽章
            if (force || curHotkey != _lastObservedHotkey)
            {
                _lastObservedHotkey = curHotkey;
                if (_hotkeyBadgeText != null)
                {
                    _hotkeyBadgeText.text = $"[{curHotkey}]";
                }
            }

            // 2. 同步繁忙状态与指示器
            if (force || curBusy != _lastObservedIsBusy)
            {
                _lastObservedIsBusy = curBusy;
                if (_statusIndicatorText != null)
                {
                    _statusIndicatorText.text = curBusy ? "○ 处理中..." : "● 准备就绪";
                    _statusIndicatorText.color = curBusy ? XingShuUITheme.SecondaryText : XingShuUITheme.Positive;
                }

                if (_replayIdInput != null)
                {
                    _replayIdInput.interactable = !curBusy;
                }
                if (_pasteBtn != null)
                {
                    _pasteBtn.interactable = !curBusy;
                }
                if (_clearBtn != null)
                {
                    _clearBtn.interactable = !curBusy;
                }
            }

            // 3. 播放按钮可交互性门禁 (非繁忙且有非空 ID，对齐 Legacy: !_isBusy && !string.IsNullOrEmpty(_replayId))
            bool canPlay = !curBusy && !string.IsNullOrEmpty(curId);
            if (_playStandardBtn != null && _playStandardBtn.interactable != canPlay)
            {
                _playStandardBtn.interactable = canPlay;
            }
            if (_playDirectBtn != null && _playDirectBtn.interactable != canPlay)
            {
                _playDirectBtn.interactable = canPlay;
            }

            // 4. 输入框外部文本同步 (来自粘贴或清空操作)
            if (force || curId != _lastObservedReplayId)
            {
                _lastObservedReplayId = curId;
                if (_replayIdInput != null && _replayIdInput.text != curId)
                {
                    _suppressCallbacks = true;
                    _replayIdInput.text = curId;
                    _suppressCallbacks = false;
                }
            }

            // 5. 状态反馈消息同步
            if (force || curMsg != _lastObservedStatusMsg)
            {
                _lastObservedStatusMsg = curMsg;
                if (_statusMsgText != null)
                {
                    if (string.IsNullOrEmpty(curMsg))
                    {
                        _statusMsgText.text = "等待输入录像代码并开始播放...";
                        _statusMsgText.color = XingShuGlassSkin.IsDarkSurfaceActive ? XingShuGlassSkin.TextMuted : XingShuUITheme.MutedText;
                    }
                    else
                    {
                        _statusMsgText.text = curMsg;
                        _statusMsgText.color = XingShuGlassSkin.IsDarkSurfaceActive ? XingShuGlassSkin.TextPrimary : XingShuUITheme.PrimaryText;
                    }
                }
            }
        }
    }
}
