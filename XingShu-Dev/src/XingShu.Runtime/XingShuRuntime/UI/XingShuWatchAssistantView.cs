using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Core;
using XingShuRuntime.Social;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// Standalone UI Center page for Friend Watch Assistant (好友观战助手, Tab 36, `friend-watch`).
    /// Works seamlessly in both Pure Glass and Native Game UI skins on PC and Android PE.
    /// </summary>
    internal sealed class XingShuWatchAssistantView
    {
        private readonly GameObject _root;
        private Toggle _enabledToggle;
        private Toggle _friendListToggle;
        private Toggle _roomListToggle;
        private Toggle _autoFollowToggle;
        private Toggle _inBattleBarToggle;
        private InputField _targetInput;
        private Text _statusText;
        private Text _friendCountText;
        private GameObject _friendsListContainer;
        private GameObject _spectateStatusRow;
        private Text _spectateStatusText;
        private bool _suppressCallbacks;
        private float _nextFriendsPollAt;
        private string _lastFriendsSig;
        private string _lastStatusMsg;
        private string _lastSpectateStatus;

        internal GameObject Root => _root;

        internal XingShuWatchAssistantView(Transform parent)
        {
            _root = XingShuUIFactory.CreateUIObject("Page_FriendWatch", parent.gameObject);
            BuildUI();
            UpdateSync();
        }

        private void BuildUI()
        {
            XingShuViewCardHelper.CreatePageScroll(_root, "FriendWatchScrollView", out GameObject content);

            // Card 1: Header & Master Switch
            GameObject headerCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_FriendWatchHeader", 112f, featureHeader: true);
            Text title = XingShuUIFactory.CreateText(headerCard, "Title", "好友一键观战助手（防卡死双端版）", 18, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(title.rectTransform, new Vector2(20f, -12f), new Vector2(440f, 28f));

            _statusText = XingShuUIFactory.CreateText(headerCard, "StatusText", "", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceStretchTop(_statusText.rectTransform, 44f, 52f, 40f);

            _enabledToggle = XingShuUIFactory.CreateToggle(headerCard, "WatchAssistEnabled", "启用观战助手", WatchAssistantRuntime.IsEnabled,
                val =>
                {
                    if (_suppressCallbacks) return;
                    WatchAssistantRuntime.SetEnabled(val);
                    UpdateSync();
                });
            XingShuViewCardHelper.PlaceTopRight(_enabledToggle.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(168f, 34f));

            // Card 2: Quick Spectate by Room ID or WatchCode + Current Spectate Controls
            GameObject quickCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_WatchQuickEntry", 162f);
            Text qTitle = XingShuUIFactory.CreateText(quickCard, "QuickTitle", "房号 / 观战码直达与当前观战控制", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(qTitle.rectTransform, new Vector2(20f, -12f), new Vector2(360f, 26f));

            _targetInput = XingShuUIFactory.CreateInputField(
                quickCard,
                "WatchTargetInput",
                "输入数字房间号（自动探测观战码）或直接粘贴观战码…",
                string.Empty,
                "friend_watch_target",
                null,
                null,
                13);
            var inpRt = _targetInput.GetComponent<RectTransform>();
            inpRt.anchorMin = new Vector2(0f, 1f);
            inpRt.anchorMax = new Vector2(1f, 1f);
            inpRt.pivot = new Vector2(0.5f, 1f);
            inpRt.offsetMin = new Vector2(20f, -84f);
            inpRt.offsetMax = new Vector2(-146f, -48f);

            Button goBtn = XingShuViewCardHelper.CreateActionButton(quickCard, "WatchGoBtn", "一键观战", () =>
            {
                WatchAssistantRuntime.SpectateByInput(_targetInput != null ? _targetInput.text : string.Empty);
                UpdateSync();
            }, 116f, 36f, 13);
            XingShuViewCardHelper.PlaceTopRight(goBtn.GetComponent<RectTransform>(), new Vector2(-20f, -48f), new Vector2(116f, 36f));

            _spectateStatusRow = XingShuUIFactory.CreateUIObject("SpectateStatusRow", quickCard);
            var rowRt = _spectateStatusRow.GetComponent<RectTransform>();
            rowRt.anchorMin = new Vector2(0f, 1f);
            rowRt.anchorMax = new Vector2(1f, 1f);
            rowRt.pivot = new Vector2(0.5f, 1f);
            rowRt.offsetMin = new Vector2(20f, -142f);
            rowRt.offsetMax = new Vector2(-20f, -98f);

            _spectateStatusText = XingShuUIFactory.CreateText(_spectateStatusRow, "SpecStatusLbl", "当前未处于观战状态", 12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
            XingShuViewCardHelper.PlaceTopLeft(_spectateStatusText.rectTransform, new Vector2(0f, -6f), new Vector2(320f, 30f));

            Button copyCurBtn = XingShuViewCardHelper.CreateActionButton(_spectateStatusRow, "CopyCurCodeBtn", "复制观战码", () =>
            {
                WatchAssistantRuntime.CopyCurrentWatchCode();
            }, 104f, 32f, 12);
            XingShuViewCardHelper.PlaceTopRight(copyCurBtn.GetComponent<RectTransform>(), new Vector2(-116f, -4f), new Vector2(104f, 32f));

            Button exitCurBtn = XingShuViewCardHelper.CreateActionButton(_spectateStatusRow, "ExitSpecBtn", "安全退出观战", () =>
            {
                WatchAssistantRuntime.RequestSafeExitSpectate();
                UpdateSync();
            }, 108f, 32f, 12);
            XingShuViewCardHelper.PlaceTopRight(exitCurBtn.GetComponent<RectTransform>(), new Vector2(0f, -4f), new Vector2(108f, 32f));

            // Card 3: Live Online Friends in Rooms
            GameObject friendsCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_WatchFriendsList", 260f);
            var fLayout = friendsCard.GetComponent<LayoutElement>();
            if (fLayout != null)
            {
                fLayout.minHeight = 140f;
                fLayout.preferredHeight = -1f;
            }
            var fVlg = friendsCard.AddComponent<VerticalLayoutGroup>();
            fVlg.padding = new RectOffset(18, 18, 14, 14);
            fVlg.spacing = 8f;
            fVlg.childControlWidth = true;
            fVlg.childControlHeight = true;
            fVlg.childForceExpandWidth = true;
            fVlg.childForceExpandHeight = false;
            var fCsf = friendsCard.AddComponent<ContentSizeFitter>();
            fCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject fHead = XingShuUIFactory.CreateUIObject("FriendsHeader", friendsCard);
            var fHeadLe = fHead.AddComponent<LayoutElement>();
            fHeadLe.preferredHeight = 32f;

            _friendCountText = XingShuUIFactory.CreateText(fHead, "FriendsTitle", "正在游戏中的好友", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(_friendCountText.rectTransform, new Vector2(0f, -2f), new Vector2(360f, 28f));

            Button refreshBtn = XingShuViewCardHelper.CreateActionButton(fHead, "RefreshFriendsBtn", "刷新好友", () =>
            {
                WatchAssistantRuntime.RefreshFriendsAndProbe();
                _lastFriendsSig = null;
                _nextFriendsPollAt = 0f;
                UpdateSync();
            }, 96f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(refreshBtn.GetComponent<RectTransform>(), new Vector2(0f, -1f), new Vector2(96f, 30f));

            _friendsListContainer = XingShuUIFactory.CreateUIObject("FriendsRows", friendsCard);
            var rowsVlg = _friendsListContainer.AddComponent<VerticalLayoutGroup>();
            rowsVlg.spacing = 6f;
            rowsVlg.childControlWidth = true;
            rowsVlg.childControlHeight = true;
            rowsVlg.childForceExpandWidth = true;
            rowsVlg.childForceExpandHeight = false;

            // Card 4: Behavior Settings
            GameObject settingsCard = XingShuViewCardHelper.CreateCardContainer(content, "Card_WatchSettings", 224f);
            Text sTitle = XingShuUIFactory.CreateText(settingsCard, "SettingsTitle", "原生界面接入与防卡死选项", 16, XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            XingShuViewCardHelper.PlaceTopLeft(sTitle.rectTransform, new Vector2(20f, -12f), new Vector2(340f, 26f));

            Button resetBtn = XingShuViewCardHelper.CreateActionButton(settingsCard, "ResetWatchBtn", "恢复默认", () =>
            {
                WatchAssistantRuntime.ResetDefaults();
                UpdateSync();
            }, 104f, 30f, 12);
            XingShuViewCardHelper.PlaceTopRight(resetBtn.GetComponent<RectTransform>(), new Vector2(-18f, -12f), new Vector2(104f, 30f));

            _friendListToggle = XingShuUIFactory.CreateToggle(settingsCard, "WatchFriendListToggle", "在好友列表中房间内好友旁显示「观战」按钮（按需点击探测防串房）", WatchAssistantRuntime.FriendListEnabled,
                val => { if (!_suppressCallbacks) WatchAssistantRuntime.SetFriendListEnabled(val); });
            XingShuViewCardHelper.PlaceTopLeft(_friendListToggle.GetComponent<RectTransform>(), new Vector2(20f, -50f), new Vector2(480f, 32f));

            _roomListToggle = XingShuUIFactory.CreateToggle(settingsCard, "WatchRoomListToggle", "房间列表满员房间显示「探测观战」与房号搜索观战按钮", WatchAssistantRuntime.RoomListEnabled,
                val => { if (!_suppressCallbacks) WatchAssistantRuntime.SetRoomListEnabled(val); });
            XingShuViewCardHelper.PlaceTopLeft(_roomListToggle.GetComponent<RectTransform>(), new Vector2(20f, -88f), new Vector2(480f, 32f));

            _autoFollowToggle = XingShuUIFactory.CreateToggle(settingsCard, "WatchAutoFollowToggle", "观战好友时自动锁定跟随该好友视角（替代随机 1 号位）", WatchAssistantRuntime.AutoFollowFriend,
                val => { if (!_suppressCallbacks) WatchAssistantRuntime.SetAutoFollowFriend(val); });
            XingShuViewCardHelper.PlaceTopLeft(_autoFollowToggle.GetComponent<RectTransform>(), new Vector2(20f, -126f), new Vector2(480f, 32f));

            _inBattleBarToggle = XingShuUIFactory.CreateToggle(settingsCard, "WatchInBattleBarToggle", "观战局内顶部居中显示快捷条（一键复制观战码 / 安全退出）", WatchAssistantRuntime.InBattleBarEnabled,
                val => { if (!_suppressCallbacks) WatchAssistantRuntime.SetInBattleBarEnabled(val); });
            XingShuViewCardHelper.PlaceTopLeft(_inBattleBarToggle.GetComponent<RectTransform>(), new Vector2(20f, -164f), new Vector2(480f, 32f));
        }

        internal void UpdateSync()
        {
            bool enabled = WatchAssistantRuntime.IsEnabled;
            bool friendList = WatchAssistantRuntime.FriendListEnabled;
            bool roomList = WatchAssistantRuntime.RoomListEnabled;
            bool autoFollow = WatchAssistantRuntime.AutoFollowFriend;
            bool battleBar = WatchAssistantRuntime.InBattleBarEnabled;
            string status = WatchAssistantRuntime.StatusSummary ?? string.Empty;

            _suppressCallbacks = true;
            if (_enabledToggle != null && _enabledToggle.isOn != enabled) _enabledToggle.isOn = enabled;
            if (_friendListToggle != null && _friendListToggle.isOn != friendList) _friendListToggle.isOn = friendList;
            if (_roomListToggle != null && _roomListToggle.isOn != roomList) _roomListToggle.isOn = roomList;
            if (_autoFollowToggle != null && _autoFollowToggle.isOn != autoFollow) _autoFollowToggle.isOn = autoFollow;
            if (_inBattleBarToggle != null && _inBattleBarToggle.isOn != battleBar) _inBattleBarToggle.isOn = battleBar;

            if (_statusText != null && !string.Equals(_lastStatusMsg, status, System.StringComparison.Ordinal))
            {
                _lastStatusMsg = status;
                _statusText.text = status;
            }

            float now = Time.unscaledTime;
            if (now >= _nextFriendsPollAt)
            {
                _nextFriendsPollAt = now + 0.45f;

                if (_spectateStatusText != null)
                {
                    string specLine = WatchAssistantRuntime.IsCurrentlySpectating(out string code, out long roomId)
                        ? (string.IsNullOrEmpty(code)
                            ? $"当前观战中 · 房号 {roomId}"
                            : $"当前观战中 · 房号 {roomId} · 观战码 {code}")
                        : "当前未在观战（支持 PC 四渠道与安卓 PE 防卡死直进已开局房间）";
                    if (!string.Equals(_lastSpectateStatus, specLine, System.StringComparison.Ordinal))
                    {
                        _lastSpectateStatus = specLine;
                        _spectateStatusText.text = specLine;
                    }
                }

                RebuildFriendsRowsIfChanged();
            }

            _suppressCallbacks = false;
        }

        private void RebuildFriendsRowsIfChanged()
        {
            if (_friendsListContainer == null) return;

            List<FriendWatchEntrySnapshot> entries = WatchAssistantRuntime.GetInRoomFriendsSnapshot();
            var sb = new System.Text.StringBuilder(entries.Count * 48 + 16);
            sb.Append(entries.Count);
            int maxRows = Mathf.Min(entries.Count, 12);
            for (int i = 0; i < maxRows; i++)
            {
                var e = entries[i];
                sb.Append('|').Append(e.PlayerId).Append(':').Append(e.RoomId).Append(':').Append(e.DisplayName);
                if (e.Probe != null)
                {
                    sb.Append(':').Append((int)e.Probe.Phase)
                      .Append(':').Append(e.Probe.Round)
                      .Append(':').Append(e.Probe.WatchCode)
                      .Append(':').Append(e.Probe.WatchCount)
                      .Append(':').Append(e.Probe.LastErrId);
                }
            }
            string sig = sb.ToString();
            if (string.Equals(sig, _lastFriendsSig, System.StringComparison.Ordinal))
            {
                return;
            }
            _lastFriendsSig = sig;

            for (int i = _friendsListContainer.transform.childCount - 1; i >= 0; i--)
            {
                Object.Destroy(_friendsListContainer.transform.GetChild(i).gameObject);
            }

            int runningCount = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Probe != null && entries[i].Probe.CanSpectateNow) runningCount++;
            }

            if (_friendCountText != null)
            {
                _friendCountText.text = $"房间 / 对局中的在线好友（{entries.Count} 位 · {runningCount} 位可观战）";
            }

            if (entries.Count == 0)
            {
                GameObject emptyObj = XingShuUIFactory.CreateUIObject("EmptyRow", _friendsListContainer);
                var le = emptyObj.AddComponent<LayoutElement>();
                le.preferredHeight = 42f;
                Text emptyTxt = XingShuUIFactory.CreateText(emptyObj, "EmptyText",
                    "当前没有在线好友在房间或对局中；点右上角「刷新好友」可立即同步最新好友列表。",
                    12, XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
                XingShuViewCardHelper.PlaceStretchTop(emptyTxt.rectTransform, 4f, 34f, 4f);
                return;
            }

            bool glass = XingShuGlassSkin.IsActive;
            for (int i = 0; i < maxRows; i++)
            {
                FriendWatchEntrySnapshot entry = entries[i];
                bool canWatch = entry.Probe != null && entry.Probe.CanSpectateNow;
                GameObject row = XingShuUIFactory.CreateUIObject("Row_Friend_" + i, _friendsListContainer);
                var le = row.AddComponent<LayoutElement>();
                le.preferredHeight = 52f;
                var bg = row.AddComponent<Image>();
                if (glass)
                {
                    bg.sprite = canWatch ? XingShuGlassSkin.CardAccentSprite : XingShuGlassSkin.CardSprite;
                    bg.type = Image.Type.Sliced;
                    bg.color = Color.white;
                }
                else
                {
                    Sprite cardSp = XingShuUIAssetService.GetSprite("card_base.png");
                    bg.sprite = cardSp ?? XingShuUIAssetService.WhiteSprite;
                    bg.type = (bg.sprite != null && bg.sprite.border != Vector4.zero) ? Image.Type.Sliced : Image.Type.Simple;
                    bg.color = canWatch
                        ? new Color(0.89f, 0.97f, 0.95f, 1f)
                        : (XingShuUIAssetService.IsFallbackSprite(cardSp) ? new Color(0.95f, 0.96f, 0.98f, 1f) : Color.white);
                }

                Text nameTxt = XingShuUIFactory.CreateText(row, "Name", $"{entry.DisplayName}  (房号 {entry.RoomId})", 13, glass ? XingShuGlassSkin.TextPrimary : XingShuUITheme.PrimaryText, TextAnchor.MiddleLeft, FontStyle.Bold);
                XingShuViewCardHelper.PlaceTopLeft(nameTxt.rectTransform, new Vector2(12f, -4f), new Vector2(320f, 22f));

                string sub = WatchAssistantPolicy.FormatPhaseSummary(entry.Probe, entry.MapName, entry.WatchLimit);
                Text subTxt = XingShuUIFactory.CreateText(row, "Sub", sub, 11, glass ? XingShuGlassSkin.TextSecondary : XingShuUITheme.SecondaryText, TextAnchor.MiddleLeft);
                XingShuViewCardHelper.PlaceTopLeft(subTxt.rectTransform, new Vector2(12f, -26f), new Vector2(340f, 20f));

                long capturedPid = entry.PlayerId;
                long capturedRoom = entry.RoomId;
                int capturedSrv = entry.RoomServerId;
                string capturedCode = entry.Probe != null ? entry.Probe.WatchCode : string.Empty;

                if (!string.IsNullOrEmpty(capturedCode))
                {
                    Button copyBtn = XingShuViewCardHelper.CreateActionButton(row, "CopyBtn", "复制码", () =>
                    {
                        WatchAssistantRuntime.CopyText(capturedCode, $"已复制 {entry.DisplayName} 的观战码：{capturedCode}");
                    }, 74f, 30f, 12);
                    XingShuViewCardHelper.PlaceTopRight(copyBtn.GetComponent<RectTransform>(), new Vector2(-104f, -11f), new Vector2(74f, 30f));
                }

                string actionLbl = canWatch ? "观战TA" : "一键观战";
                Button watchBtn = XingShuViewCardHelper.CreateActionButton(row, "WatchBtn", actionLbl, () =>
                {
                    WatchAssistantRuntime.SpectateFriend(capturedPid, capturedRoom, capturedSrv);
                    UpdateSync();
                }, 88f, 30f, 12);
                if (canWatch) XingShuGlassSkin.ApplySelectableButton(watchBtn, true);
                XingShuViewCardHelper.PlaceTopRight(watchBtn.GetComponent<RectTransform>(), new Vector2(-10f, -11f), new Vector2(88f, 30f));
            }

            if (glass)
            {
                XingShuGlassSkin.RestylePageForGlass(_root);
            }
        }
    }
}
