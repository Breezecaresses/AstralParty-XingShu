using System;
using System.Collections.Generic;
using System.Text;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Cards;
using XingShu.Truth;
using XingShuRuntime.Core;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities
{
    // Inline avatar-adjacent hand strip layered over UIBattleInfoPanel.
    // Preserves XingShu's 3-source HandTruthSource + movable HandCardDock,
    // enhanced with native UICom_Card rendering, same-card ×N grouping,
    // single/double-row compact layout, live local card-count reconciliation,
    // PC hover tooltips, auto-expand teammates on enter, and hover-paused auto-collapse.
    public sealed class HandCardRoster : MonoBehaviour
    {
        private sealed class Row
        {
            internal GComponent Root, Grid, CardsLayer, Toggle, StatusBadge;
            internal GGraph Highlight, BorderOverlay, StatusBg;
            internal GImage CardIcon;
            internal GTextField Caption, Indicator, StatusLabel;
            internal Vector2 DragLast;
            internal int DragPointer = int.MinValue;
            internal UIBattleInfo_Button_PlayerInfo Head;
            internal TrackedPlayerHand Hand;
            internal HandRosterPlan Plan;
            internal HandRosterSyncView SyncView;
            internal long Player;
            internal string Signature, DataSignature, StatusSignature, LastKnownCardsKey;
            internal bool Logged, LastExpanded, HasCardCells;
            internal float LastCell, RenderedCardW, RenderedCardH, RenderedUnit, RenderedOffset, RenderedStep;
            internal int LastCount, RenderedCount = -1, RenderedRows;
            internal int Generation;
            internal Rect Anchor, StableAnchor, PendingAnchor, LastSafe;
            internal float PendingSince, InvalidSince;
            internal readonly List<TrackedCard> RawKnown = new List<TrackedCard>();
            internal readonly List<HandRosterCardGroup> Groups = new List<HandRosterCardGroup>();
            internal readonly List<GObject> Tiles = new List<GObject>();
            internal int Unknown, Count;
        }

        private static HandCardRoster _instance;
        private readonly HandRosterState _state = new HandRosterState();
        private readonly Row[] _rows = new Row[4];
        private float _nextData, _nextError, _nextMismatchFetch;
        private bool _active, _chipHidden;
        private readonly Dictionary<long, TrackedPlayerHand> _hands = new Dictionary<long, TrackedPlayerHand>();

        internal static bool Enabled
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterEnabled, true);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterEnabled, value);
                XingShuConfigService.Save();
                if (value) HandCardDisplayManager.IsEnabled = true;
            }
        }
        internal static float Scale
        {
            get => XingShuConfigService.GetFloat(XingShuConfigKeys.HandRosterScale, .8f, .6f, 1.5f);
            set
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) return;
                XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterScale, value, .6f, 1.5f);
                XingShuConfigService.Save();
            }
        }
        internal static bool MergeSameCards
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterMergeSameCards, XingShuConfigKeys.HandRosterMergeSameCardsDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterMergeSameCards, value);
                XingShuConfigService.Save();
                InvalidateAllRows();
            }
        }
        internal static bool DoubleRow
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterDoubleRow, XingShuConfigKeys.HandRosterDoubleRowDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterDoubleRow, value);
                XingShuConfigService.Save();
                InvalidateAllRows();
            }
        }
        internal static bool AutoExpandOnEnter
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterAutoExpandOnEnter, XingShuConfigKeys.HandRosterAutoExpandOnEnterDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterAutoExpandOnEnter, value);
                XingShuConfigService.Save();
            }
        }
        internal static int AutoCollapseSeconds
        {
            get => Mathf.Clamp(XingShuConfigService.GetInt(XingShuConfigKeys.HandRosterAutoCollapseSeconds, XingShuConfigKeys.HandRosterAutoCollapseSecondsDefault), 0, 60);
            set
            {
                int clamped = Mathf.Clamp(value, 0, 60);
                XingShuConfigService.SetInt(XingShuConfigKeys.HandRosterAutoCollapseSeconds, clamped);
                XingShuConfigService.Save();
                if (clamped == 0 && _instance != null) _instance._state.ClearAllTimers();
            }
        }
        internal static float ToggleOffsetX
        {
            get => XingShuConfigService.GetFloat(XingShuConfigKeys.HandRosterToggleOffsetX, XingShuConfigKeys.HandRosterToggleOffsetXDefault, XingShuConfigKeys.HandRosterOffsetMinX, XingShuConfigKeys.HandRosterToggleOffsetMaxX);
            set { if (!float.IsNaN(value) && !float.IsInfinity(value)) { XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterToggleOffsetX, Mathf.Clamp(value, XingShuConfigKeys.HandRosterOffsetMinX, XingShuConfigKeys.HandRosterToggleOffsetMaxX)); XingShuConfigService.Save(); } }
        }
        internal static float ToggleOffsetY
        {
            get => XingShuConfigService.GetFloat(XingShuConfigKeys.HandRosterToggleOffsetY, XingShuConfigKeys.HandRosterToggleOffsetYDefault, XingShuConfigKeys.HandRosterOffsetMinY, XingShuConfigKeys.HandRosterOffsetMaxY);
            set { if (!float.IsNaN(value) && !float.IsInfinity(value)) { XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterToggleOffsetY, Mathf.Clamp(value, XingShuConfigKeys.HandRosterOffsetMinY, XingShuConfigKeys.HandRosterOffsetMaxY)); XingShuConfigService.Save(); } }
        }
        internal static float GridOffsetX
        {
            get => XingShuConfigService.GetFloat(XingShuConfigKeys.HandRosterGridOffsetX, XingShuConfigKeys.HandRosterGridOffsetXDefault, XingShuConfigKeys.HandRosterGridOffsetMinX, XingShuConfigKeys.HandRosterGridOffsetMaxX);
            set { if (!float.IsNaN(value) && !float.IsInfinity(value)) { XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterGridOffsetX, Mathf.Clamp(value, XingShuConfigKeys.HandRosterGridOffsetMinX, XingShuConfigKeys.HandRosterGridOffsetMaxX)); XingShuConfigService.Save(); } }
        }
        internal static float GridOffsetY
        {
            get => XingShuConfigService.GetFloat(XingShuConfigKeys.HandRosterGridOffsetY, XingShuConfigKeys.HandRosterGridOffsetYDefault, XingShuConfigKeys.HandRosterOffsetMinY, XingShuConfigKeys.HandRosterOffsetMaxY);
            set { if (!float.IsNaN(value) && !float.IsInfinity(value)) { XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterGridOffsetY, Mathf.Clamp(value, XingShuConfigKeys.HandRosterOffsetMinY, XingShuConfigKeys.HandRosterOffsetMaxY)); XingShuConfigService.Save(); } }
        }
        internal static void ResetOffsets()
        {
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterToggleOffsetX, XingShuConfigKeys.HandRosterToggleOffsetXDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterToggleOffsetY, XingShuConfigKeys.HandRosterToggleOffsetYDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterGridOffsetX, XingShuConfigKeys.HandRosterGridOffsetXDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterGridOffsetY, XingShuConfigKeys.HandRosterGridOffsetYDefault);
            XingShuConfigService.Save();
        }
        private static void InvalidateAllRows()
        {
            if (_instance == null) return;
            _instance._nextData = 0f;
            foreach (var r in _instance._rows)
            {
                if (r != null) { r.Signature = null; r.DataSignature = null; r.StatusSignature = null; }
            }
        }
        internal static bool IsExpanded(long player) => _instance != null && _instance._active && _instance._state.IsExpanded(player);
        internal static bool HasExpanded
        {
            get
            {
                if (_instance == null || !_instance._active) return false;
                foreach (var row in _instance._rows) if (row != null && row.Root != null && !row.Root.isDisposed && row.Root.visible && row.Root.onStage && _instance._state.IsExpanded(row.Player)) return true;
                return false;
            }
        }
        internal static void Ensure(GameObject host)
        {
            if (host != null && host.GetComponent<HandCardRoster>() == null) host.AddComponent<HandCardRoster>();
        }
        private void Awake()
        {
            _instance = this;
            if (!XingShuConfigService.GetBool(XingShuConfigKeys.HandRosterCompactDefaultApplied, false))
            {
                float previous = XingShuConfigService.GetFloat(XingShuConfigKeys.HandRosterScale, .8f);
                if (Mathf.Abs(previous - 1f) < .04f) XingShuConfigService.SetFloat(XingShuConfigKeys.HandRosterScale, .8f);
                XingShuConfigService.SetBool(XingShuConfigKeys.HandRosterCompactDefaultApplied, true);
                XingShuConfigService.Save();
            }
            XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[HandRoster] native avatar layer ready; movable dock preserved");
        }

        private void Build()
        {
            for (int i = 0; i < _rows.Length; i++) _rows[i] = new Row();
        }
        private void EnsureRow(Row row, GComponent host, GObject anchorSibling)
        {
            if (host == null || host.isDisposed) return;
            if (row.Root != null && !row.Root.isDisposed && row.Root.parent == host)
            {
                if (row.Root.sortingOrder != 0) row.Root.sortingOrder = 0;
                if (anchorSibling != null && anchorSibling.parent == host &&
                    host.GetChildIndex(row.Root) < host.GetChildIndex(anchorSibling))
                {
                    host.SetChildIndex(row.Root, Math.Min(host.numChildren - 1, host.GetChildIndex(anchorSibling) + 1));
                }
                return;
            }
            if (row.Root != null && !row.Root.isDisposed) row.Root.Dispose();
            row.Root = new GComponent { name = "__xingshu_roster_hand", sortingOrder = 0, opaque = false };
            int targetIndex = anchorSibling != null && anchorSibling.parent == host
                ? Math.Min(host.numChildren, host.GetChildIndex(anchorSibling) + 1)
                : host.numChildren;
            host.AddChildAt(row.Root, targetIndex);
            row.Toggle = new GComponent { name = "ExpandPlayerHand" };
            XingShuOverlayInput.Protect(row.Toggle); row.Root.AddChild(row.Toggle);
            row.Highlight = new GGraph { touchable = false, visible = false }; row.Toggle.AddChild(row.Highlight);
            row.CardIcon = new GImage { touchable = false }; row.Toggle.AddChild(row.CardIcon);
            row.Caption = Label(row.Toggle, "", 0, 0, 38, 40, 16, Color.white);
            row.Caption.stroke = 2f; row.Caption.strokeColor = Color.black;
            row.Indicator = Label(row.Toggle, "▸", 0, 34, 38, 16, 11, Color.white);
            row.Indicator.stroke = 1.5f; row.Indicator.strokeColor = Color.black;
            row.Toggle.onClick.Add((EventCallback0)(() => Toggle(row)));

            row.Grid = new GComponent { name = "IndividualCards" };
            XingShuOverlayInput.Protect(row.Grid); row.Root.AddChild(row.Grid);
            row.CardsLayer = new GComponent { name = "CardsLayer", opaque = false };
            row.Grid.AddChild(row.CardsLayer);
            row.BorderOverlay = new GGraph { touchable = false, visible = false };
            row.Grid.AddChild(row.BorderOverlay);
            row.StatusBadge = new GComponent { touchable = false, visible = false };
            row.StatusBg = new GGraph { touchable = false };
            row.StatusLabel = Label(row.StatusBadge, "", 0, 0, 60, 16, 10, Color.white);
            row.StatusBadge.AddChildAt(row.StatusBg, 0);
            row.Grid.AddChild(row.StatusBadge);

            row.Grid.onRollOver.Add((EventCallback0)(() => _state.SetHovered(row.Player, true, Time.unscaledTime)));
            row.Grid.onRollOut.Add((EventCallback0)(() => _state.SetHovered(row.Player, false, Time.unscaledTime)));
            row.Grid.onTouchBegin.Add((EventCallback1)(context =>
            {
                var input = context.inputEvent; if (input == null) return;
                row.DragLast = input.position; row.DragPointer = input.touchId; context.CaptureTouch();
            }));
            row.Grid.onTouchMove.Add((EventCallback1)(context =>
            {
                var input = context.inputEvent;
                if (input == null || row.DragPointer != input.touchId) return;
                Scroll(row, row.DragLast.x - input.position.x); row.DragLast = input.position;
            }));
            row.Grid.onTouchEnd.Add((EventCallback1)(context => row.DragPointer = int.MinValue));
            row.Grid.AddEventListener("onMouseWheel", (EventCallback1)(context =>
            {
                if (context.inputEvent != null) Scroll(row, -context.inputEvent.mouseWheelDelta * row.Plan.CardWidth);
            }));
            row.Signature = null; row.StatusSignature = null; row.RenderedCount = -1;
        }
        private static GTextField Label(GComponent parent, string text, float x, float y, float width, float height, int fontSize, Color color, bool singleLine = true)
        {
            var label = new GTextField { autoSize = AutoSizeType.None, singleLine = singleLine, touchable = false, verticalAlign = VertAlignType.Middle };
            label.SetXY(x, y); label.SetSize(width, height);
            var format = label.textFormat; format.size = fontSize; format.color = color; format.align = AlignType.Center; format.bold = true;
            label.textFormat = format; label.text = text; parent.AddChild(label); return label;
        }

        private void LateUpdate()
        {
            try
            {
                var logic = SimpleSingletonProvider<GameLogicManager>.inst;
                long room = HandSessionLifecycle.ActiveRoomId();
                bool supported = HandCardDisplayManager.IsPVEMode() || XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession();
                bool battle = SimpleSingletonProvider<SceneManager>.inst?.currentType?.Value == SceneType.Battle;
                string session = room > 0 && battle && supported ? room + "/" + logic?.room?.curRoomInfo?.info?.StartTime : null;
                if (_state.BeginSession(session))
                {
                    _hands.Clear(); _nextData = 0; _nextMismatchFetch = 0;
                    if (_rows[0] != null) foreach (var row in _rows) { Reset(row); row.StableAnchor = default(Rect); row.PendingAnchor = default(Rect); row.LastSafe = default(Rect); row.PendingSince = row.InvalidSince = 0f; }
                }
                bool enabled = Enabled && HandCardDisplayManager.IsEnabled;
                if (session == null || !enabled)
                {
                    Hide();
                    if (!enabled) _state.BeginSession(null);
                    return;
                }
                if (XingShuUICenter.IsOpen) { Hide(); return; }
                var fight = logic?.fight?.battleFightData;
                var uiMgr = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
                NativeHideUiHelper.MaintainHiddenWindowPassthrough();
                var fightWin = ShownNativeWindows.Find<FightWindow>(uiMgr);
                bool fightBlocking = fightWin != null && !NativeHideUiHelper.IsWindowInHideUi(fightWin);
                bool combat = (fight != null && !fight.isEnd) || fightBlocking;
                bool chipHidden = StreamPrivacyHands.Enabled || combat;
                if (_chipHidden != chipHidden)
                {
                    _chipHidden = chipHidden;
                    XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[HandRoster] nativeModalHidden=" + chipHidden + "; window=" + HandCardVisibility.BlockingWindow);
                }
                if (chipHidden) { Hide(); return; }
                var battleInfoUi = logic?.battle?.battleInfo?.UIObject;
                var battlePlayer = battleInfoUi?.com_BattlePlayer;
                var container = battlePlayer?.com_Container;
                if (container == null || !Visible(container)) { Hide(); return; }
                GComponent host = battleInfoUi != null && battlePlayer != null && battlePlayer.parent == battleInfoUi
                    ? (GComponent)battleInfoUi
                    : (battlePlayer != null && container.parent == battlePlayer ? (GComponent)battlePlayer : container);
                GObject anchorSibling = host == battleInfoUi ? (GObject)battlePlayer : container;
                bool modalOpen = HandCardVisibility.BlockingWindow != null;
                if (_rows[0] == null) Build();
                _active = true;
                _rows[0].Head = container.com_Player_1; _rows[1].Head = container.com_Player_2;
                _rows[2].Head = container.com_Player_3; _rows[3].Head = container.com_Player_4;
                float now = Time.unscaledTime;
                _state.TickTimers(now);

                bool refreshData = now >= _nextData;
                if (refreshData)
                {
                    _nextData = now + .25f;
                    _hands.Clear();
                    var roster = HandTruthSource.GetActiveRoomPlayerIds();
                    foreach (var pair in HandCardDisplayManager.PlayerHands)
                        if (pair.Value != null && (roster == null || roster.Count == 0 || roster.Contains(pair.Key))) _hands[pair.Key] = pair.Value;
                }

                // One-shot per-match auto-expand for non-self teammates when enabled
                if (AutoExpandOnEnter && _state.ShouldAutoExpandSession(session))
                {
                    long selfId = logic?.account != null ? logic.account.GetPlayerID() : 0L;
                    if (selfId > 0L)
                    {
                        int opened = 0;
                        int entryCollapse = HandRosterPolicy.EntryCollapseSeconds(AutoCollapseSeconds);
                        for (int i = 0; i < _rows.Length; i++)
                        {
                            var p = _rows[i].Head?.PlayerData?.player;
                            if (p != null && p.Id > 0L && p.Id != selfId && _hands.ContainsKey(p.Id))
                            {
                                _state.OpenForEntry(p.Id, now, entryCollapse);
                                opened++;
                            }
                        }
                        if (opened > 0)
                        {
                            _state.MarkSessionAutoExpanded(session);
                            if (HandCardDisplayManager.NeedFetchFromServer)
                                HandCardDisplayManager.TriggerFetchCards("RosterAutoExpandOnEnter");
                            XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[HandRoster] auto-expanded teammates on match entry: count=" + opened + ", collapseSec=" + entryCollapse);
                        }
                    }
                }

                Rect safe = XingShuMobileUIHelper.SafeScreenRect;
                safe.y = Screen.height - safe.yMax;
                bool mobile = XingShuMobileUIHelper.IsMobile;
                float size = Scale;
                bool doubleRow = DoubleRow;
                bool mergeSame = MergeSameCards;
                float unit = HandRosterLayout.Clamp(Mathf.Min(safe.width / 1600f, safe.height / 900f), .55f, 2f);
                float tOffX = ToggleOffsetX, tOffY = ToggleOffsetY, gOffX = GridOffsetX, gOffY = GridOffsetY;
                var rawAnchors = new Rect[_rows.Length];
                for (int i = 0; i < _rows.Length; i++)
                    rawAnchors[i] = _rows[i].Head != null && _rows[i].Head.parent == container ? Anchor(_rows[i].Head) : default(Rect);
                for (int i = 0; i < _rows.Length; i++)
                {
                    var row = _rows[i];
                    var raw = rawAnchors[i];
                    bool safeReset = row.LastSafe.width > 0 && (Mathf.Abs(safe.x - row.LastSafe.x) > 1f || Mathf.Abs(safe.y - row.LastSafe.y) > 1f || Mathf.Abs(safe.width - row.LastSafe.width) > 1f || Mathf.Abs(safe.height - row.LastSafe.height) > 1f);
                    row.LastSafe = safe;
                    if (safeReset) { row.StableAnchor = default(Rect); row.PendingAnchor = default(Rect); row.PendingSince = 0f; }
                    if (raw.width <= 0 || raw.height <= 0)
                    {
                        if (row.Head == null || row.Head.parent != container || !Visible(row.Head))
                        {
                            if (row.InvalidSince <= 0f) row.InvalidSince = now;
                            if (now - row.InvalidSince >= .5f) { row.Anchor = row.StableAnchor = row.PendingAnchor = default(Rect); row.PendingSince = 0f; }
                        }
                        continue;
                    }
                    row.InvalidSince = 0f;
                    if (row.StableAnchor.width <= 0 || row.StableAnchor.height <= 0)
                    {
                        row.StableAnchor = raw; row.PendingAnchor = default(Rect); row.PendingSince = 0f;
                    }
                    else
                    {
                        float moveThresh = 18f * unit;
                        bool shifted = Mathf.Abs(raw.center.y - row.StableAnchor.center.y) > moveThresh || Mathf.Abs(raw.x - row.StableAnchor.x) > moveThresh;
                        if (!shifted) { row.PendingAnchor = default(Rect); row.PendingSince = 0f; }
                        else if (row.PendingAnchor.width <= 0 || Mathf.Abs(raw.center.y - row.PendingAnchor.center.y) > 3f * unit || Mathf.Abs(raw.x - row.PendingAnchor.x) > 3f * unit)
                        {
                            row.PendingAnchor = raw; row.PendingSince = now;
                        }
                        else if (now - row.PendingSince >= .45f)
                        {
                            row.StableAnchor = raw; row.PendingAnchor = default(Rect); row.PendingSince = 0f;
                        }
                    }
                    row.Anchor = row.StableAnchor;
                }

                bool anyLiveMismatchOnExpanded = false;
                foreach (var row in _rows)
                {
                    var player = row.Head?.PlayerData?.player;
                    TrackedPlayerHand hand;
                    if (row.Anchor.width <= 0 || player == null || player.Slot < 0 || player.Slot > 3 ||
                        !_hands.TryGetValue(player.Id, out hand) || hand.PlayerId != player.Id)
                    { Reset(row); continue; }
                    if (row.Player != player.Id) { Reset(row); row.Player = player.Id; }
                    row.Hand = hand;

                    bool isSelf = logic?.account != null && logic.account.IsSelf(row.Player);
                    if (refreshData || row.DataSignature == null)
                    {
                        ReadEntries(row, mergeSame, isSelf, now);
                        row.DataSignature = CardSignature(row, mergeSame, doubleRow);
                    }
                    float lane = float.PositiveInfinity;
                    foreach (var other in _rows)
                        if (other != row && other.Anchor.width > 0)
                        { float gap = Mathf.Abs(other.Anchor.center.y - row.Anchor.center.y); if (gap > 1) lane = Mathf.Min(lane, gap); }
                    if (float.IsInfinity(lane)) lane = row.Anchor.height;
                    bool expanded = _state.IsExpanded(row.Player);
                    if (expanded && (row.SyncView.UnknownTailCount > 0 || row.SyncView.MissingFromLocalCount > 0))
                    {
                        anyLiveMismatchOnExpanded = true;
                    }
                    int tileCount = row.Groups.Count + (row.SyncView.UnknownTailCount > 0 ? 1 : 0);
                    if (tileCount == 0) tileCount = 1;
                    row.Plan = HandRosterLayout.Build(row.Anchor, safe, lane, tileCount, size, expanded, mobile, tOffX, tOffY, gOffX, gOffY, doubleRow);
                    if (!row.Plan.Valid) { Reset(row); continue; }
                    EnsureRow(row, host, anchorSibling); row.Root.visible = true; row.Root.touchable = !modalOpen;
                    ApplyRow(row, expanded, isSelf);
                }

                if (anyLiveMismatchOnExpanded && now >= _nextMismatchFetch)
                {
                    _nextMismatchFetch = now + 1.5f;
                    HandCardDisplayManager.TriggerFetchCards("RosterLiveCountMismatch");
                }
            }
            catch (Exception ex)
            {
                Hide();
                if (Time.unscaledTime >= _nextError)
                { _nextError = Time.unscaledTime + 10; Debug.LogWarning("[XingShu HandRoster] " + ex.Message); }
            }
        }

        private static int? ReadLiveLocalHandCount(UIBattleInfo_Button_PlayerInfo head)
        {
            try
            {
                var container = head?.PlayerData?.cardContainer;
                return container != null ? (int?)container.CardCount : null;
            }
            catch
            {
                return null;
            }
        }

        private static bool Visible(GObject item)
        {
            if (item == null || item.isDisposed || !item.onStage) return false;
            for (GObject node = item; node != null; node = node.parent)
                if (node.isDisposed || !node.visible || node.alpha <= .01f || node.displayObject == null || !node.displayObject.visible) return false;
            return true;
        }
        private static Rect ObjectBounds(GObject item)
        {
            if (!Visible(item) || item.width <= 0 || item.height <= 0) return default(Rect);
            var a = item.LocalToGlobal(Vector2.zero); var b = item.LocalToGlobal(new Vector2(item.width, item.height));
            if (float.IsNaN(a.x) || float.IsNaN(a.y) || float.IsNaN(b.x) || float.IsNaN(b.y) ||
                float.IsInfinity(a.x) || float.IsInfinity(a.y) || float.IsInfinity(b.x) || float.IsInfinity(b.y)) return default(Rect);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }
        private static Rect Anchor(UIBattleInfo_Button_PlayerInfo head)
        {
            if (!Visible(head)) return default(Rect);
            if (Mathf.Abs(head.scaleX - 1f) > .02f || Mathf.Abs(head.scaleY - 1f) > .02f) return default(Rect);
            if (head.com_player != null && (Mathf.Abs(head.com_player.scaleX - 1f) > .02f || Mathf.Abs(head.com_player.scaleY - 1f) > .02f)) return default(Rect);
            Rect result = ObjectBounds(head.com_player), label = ObjectBounds(head.btn_Label);
            if (result.width <= 0) result = ObjectBounds(head);
            if (label.width > 0) result = Rect.MinMaxRect(Mathf.Min(result.xMin, label.xMin), Mathf.Min(result.yMin, label.yMin), Mathf.Max(result.xMax, label.xMax), Mathf.Max(result.yMax, label.yMax));
            return result;
        }
        private void ReadEntries(Row row, bool mergeSame, bool isSelf, float now)
        {
            row.RawKnown.Clear();
            int explicitUnknown = 0;
            var items = new List<HandRosterCardItem>(row.Hand.Cards.Count);
            var keySb = new StringBuilder();
            for (int i = 0; i < row.Hand.Cards.Count; i++)
            {
                var card = row.Hand.Cards[i];
                if (card != null && card.CardId > 0)
                {
                    int knownIdx = row.RawKnown.Count;
                    row.RawKnown.Add(card);
                    CardInfoConfigure cardCfg = card.Config;
                    if (cardCfg == null)
                    {
                        try { cardCfg = card.CardId.GetCardConfigure(); } catch { }
                    }
                    int effectiveCost = HandRosterPolicy.NormalizeEffectiveCost(card.BattleCost, cardCfg != null ? cardCfg.Cost : -1);
                    items.Add(new HandRosterCardItem
                    {
                        OriginalIndex = knownIdx,
                        CardId = card.CardId,
                        PurifyNum = card.PurifyNum,
                        IsTemp = card.IsTemp,
                        BattleCost = effectiveCost,
                    });
                    keySb.Append(card.CardId).Append(':').Append(effectiveCost).Append(':').Append(card.PurifyNum).Append(':').Append(card.IsTemp ? 1 : 0).Append('|');
                }
                else
                {
                    explicitUnknown++;
                }
            }

            string knownKey = keySb.ToString();
            if (row.LastKnownCardsKey != null && row.LastKnownCardsKey != knownKey && row.RawKnown.Count > 0)
            {
                _state.ExtendOnSnapshot(row.Player, now);
            }
            row.LastKnownCardsKey = knownKey;

            row.Groups.Clear();
            var grouped = HandRosterPolicy.GroupCards(items, mergeSame);
            row.Groups.AddRange(grouped);

            int? liveLocal = ReadLiveLocalHandCount(row.Head);
            int fallbackTotal = Math.Max(row.Hand.Cards.Count, row.Hand.MaskedHandCount);
            bool isLatest = row.Hand.SyncState == HandSyncState.Latest;
            bool isFetching = HandCardDisplayManager.NeedFetchFromServer && !isLatest;
            row.SyncView = HandRosterPolicy.EvaluateSync(row.RawKnown.Count, fallbackTotal, liveLocal, isLatest, isFetching, isSelf);

            row.Count = row.SyncView.LiveCount;
            row.Unknown = Math.Max(explicitUnknown, row.SyncView.UnknownTailCount);
        }
        private static XingShu.Runtime.CloudHandDiagnosticState ResolveCloudDiagnostic(out int poolWatching, out int poolTotal)
        {
            long activeRoom = XingShu.Truth.HandSessionLifecycle.ActiveRoomId();
            var diag = HandTruthSource.GetActiveCloudHandStatus(activeRoom, out poolWatching, out poolTotal);
#if XINGSHU_ANDROID_PREVIEW
            if (diag == XingShu.Runtime.CloudHandDiagnosticState.None)
            {
                diag = XingShu.Runtime.AndroidCloudHands.CurrentHandDiagnostic;
            }
#endif
            return diag;
        }

        private static string CardSignature(Row row, bool mergeSame, bool doubleRow)
        {
            var diag = ResolveCloudDiagnostic(out int poolWatching, out int poolTotal);
            var signature = new StringBuilder()
                .Append(row.Player).Append(':')
                .Append(row.Hand.SyncState).Append(':')
                .Append(row.Hand.IsAuthoritative).Append(':')
                .Append(row.SyncView.UnknownTailCount).Append(':')
                .Append(mergeSame ? 1 : 0).Append(':')
                .Append(doubleRow ? 1 : 0).Append(':')
                .Append((int)diag).Append(':').Append(poolWatching).Append('/').Append(poolTotal);
            for (int i = 0; i < row.Groups.Count; i++)
            {
                var g = row.Groups[i];
                signature.Append('|').Append(g.CardId).Append(':').Append(g.BattleCost).Append(':').Append(g.PurifyNum).Append(':').Append(g.IsTemp ? 1 : 0).Append('x').Append(g.Count);
            }
            try { signature.Append(':').Append(global::Core.GameSettings.angelMode); } catch { }
            return signature.ToString();
        }
        private void ApplyRow(Row row, bool expanded, bool isSelf)
        {
            var p = row.Plan;
            var parent = row.Root.parent ?? row.Head;
            // Layout uses physical pixels; cancel the native parent's UI scale.
            var origin = parent.GlobalToLocal(new Vector2(p.Bounds.x, p.Bounds.y));
            var pixel = parent.GlobalToLocal(new Vector2(p.Bounds.x + 1, p.Bounds.y + 1)) - origin;
            if (pixel.x <= 0 || pixel.y <= 0 || float.IsNaN(pixel.x) || float.IsNaN(pixel.y)) { row.Root.visible = false; return; }
            row.Root.SetXY(origin.x, origin.y); row.Root.SetScale(pixel.x, pixel.y); row.Root.SetSize(p.Bounds.width, p.Bounds.height);
            row.Toggle.SetXY(p.ToggleX, p.ToggleY); row.Toggle.SetSize(p.ToggleWidth, p.ToggleHeight);
            float pad = Mathf.Max(1.5f, 2f * p.Unit);
            float highlightWidth = p.ToggleWidth + 2f * pad, highlightHeight = p.ToggleHeight + 2f * pad;
            row.Highlight.visible = expanded;
            if (expanded)
            {
                row.Highlight.SetXY(-pad, -pad);
                if (Mathf.Abs(row.Highlight.width - highlightWidth) > .1f || Mathf.Abs(row.Highlight.height - highlightHeight) > .1f)
                {
                    float radius = Mathf.Round(highlightWidth * .22f);
                    row.Highlight.DrawRoundRect(highlightWidth, highlightHeight, new Color(1f, .80f, .14f, .95f), new[] { radius, radius, radius, radius });
                }
            }
            var cardTexture = NativeHandCardAssets.Get();
            if (row.CardIcon.texture != cardTexture) row.CardIcon.texture = cardTexture;
            row.CardIcon.SetXY(0, 0); row.CardIcon.SetSize(p.ToggleWidth, p.ToggleHeight);
            row.CardIcon.color = expanded ? new Color(1f, .94f, .72f, 1f) : Color.white;
            row.Caption.SetXY(0, -p.ToggleHeight * .05f); row.Caption.SetSize(p.ToggleWidth, p.ToggleHeight);
            var format = row.Caption.textFormat; format.size = Mathf.Max(13, Mathf.RoundToInt((XingShuMobileUIHelper.IsMobile ? 18 : 16) * p.Unit)); row.Caption.textFormat = format;
            bool showNumber = row.Hand.SyncState == HandSyncState.Latest || row.SyncView.LiveCount > 0 || isSelf;
            row.Caption.text = showNumber ? row.SyncView.LiveCount.ToString() : "…";
            float indicatorHeight = Mathf.Max(12f, p.ToggleHeight * .30f);
            row.Indicator.SetXY(0, p.ToggleHeight - indicatorHeight - 2f * p.Unit); row.Indicator.SetSize(p.ToggleWidth, indicatorHeight);
            var indicatorFormat = row.Indicator.textFormat;
            indicatorFormat.size = Mathf.Max(10, Mathf.RoundToInt((XingShuMobileUIHelper.IsMobile ? 12 : 11) * p.Unit));
            indicatorFormat.color = expanded ? new Color(1f, .90f, .42f, 1f) : Color.white;
            row.Indicator.textFormat = indicatorFormat;
            row.Indicator.text = expanded ? "◂" : "▸";
            row.Indicator.alpha = expanded && row.SyncView.IsOutdated ? 0.72f : 1f;

            if (!XingShuMobileUIHelper.IsMobile)
            {
                row.Toggle.tooltips = (expanded ? "点击收起手牌" : "点击展开并刷新手牌")
                    + "\n实时手牌：" + row.SyncView.LiveCount + " 张"
                    + (isSelf ? "" : " · 快照：" + row.SyncView.SnapshotCount + " 张");
                row.Grid.tooltips = "悬停卡牌查看详情 · 滚轮/拖拽横向查看"
                    + (AutoCollapseSeconds > 0 ? " · 悬停暂停自动收回" : "");
            }

            row.Grid.visible = expanded;
            if (!row.Logged || row.LastExpanded != expanded || row.LastCount != p.Count || Mathf.Abs(row.LastCell - p.Cell) > .05f)
            {
                row.Logged = true; row.LastExpanded = expanded; row.LastCount = p.Count; row.LastCell = p.Cell;
                XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[HandRoster] native layout slot=" + (row.Hand.Slot + 1) + "; expanded=" + expanded + "; rows=" + p.Rows + "; bounds=" + p.Bounds +
                    "; anchor=" + row.Anchor + "; gridX=" + p.GridX.ToString("F1") + "; card=" + p.CardWidth.ToString("F1") + "x" + p.CardHeight.ToString("F1") + "; step=" + p.Step.ToString("F1") + "; cards=" + p.Count + "; host=" + parent.name);
            }
            if (!expanded) return;

            float offset = _state.Offset(row.Player, p.MaxOffset);
            row.Grid.SetXY(p.GridX, p.GridY); row.Grid.SetSize(p.GridWidth, p.GridHeight);
            row.CardsLayer.SetSize(p.GridWidth, p.GridHeight);
            var gridContainer = (Container)row.Grid.displayObject;
            var nextClip = new Rect(0, 0, p.GridWidth, p.GridHeight);
            if (gridContainer.clipRect == null || gridContainer.clipRect.Value != nextClip) gridContainer.clipRect = nextClip;

            if (row.Signature != row.DataSignature || row.RenderedCount != p.Count || row.RenderedRows != p.Rows ||
                Mathf.Abs(row.RenderedStep - p.Step) > .01f ||
                Mathf.Abs(row.RenderedCardW - p.CardWidth) > .01f ||
                Mathf.Abs(row.RenderedCardH - p.CardHeight) > .01f ||
                Mathf.Abs(row.RenderedUnit - p.Unit) > .01f)
            {
                row.Signature = row.DataSignature; row.RenderedCount = p.Count; row.RenderedRows = p.Rows;
                row.RenderedOffset = offset; row.RenderedStep = p.Step;
                row.RenderedCardW = p.CardWidth; row.RenderedCardH = p.CardHeight; row.RenderedUnit = p.Unit;
                Render(row, offset);
            }
            else if (Mathf.Abs(row.RenderedOffset - offset) > .01f)
            {
                row.RenderedOffset = offset;
                for (int i = 0; i < row.Tiles.Count; i++)
                {
                    row.Tiles[i].SetXY(HandRosterLayout.CardX(p, i, offset), HandRosterLayout.CardY(p, i));
                }
            }

            string statusSig = (row.HasCardCells ? "1" : "0") + "/" + row.SyncView.IsOutdated + "/" + row.SyncView.IsWarning + "/" + row.SyncView.BadgeText + "/" + Mathf.RoundToInt(p.GridWidth) + "/" + Mathf.RoundToInt(p.GridHeight);
            if (row.StatusSignature != statusSig)
            {
                row.StatusSignature = statusSig;
                RenderStatusOverlay(row, p);
            }
        }

        private void Render(Row row, float offset)
        {
            row.Generation++;
            row.CardsLayer.RemoveChildren(0, -1, true);
            row.Tiles.Clear();
            var p = row.Plan;
            bool allowHoverTips = !XingShuMobileUIHelper.IsMobile;
            int groupCount = row.Groups.Count;
            bool hasUnknownTail = row.SyncView.UnknownTailCount > 0;
            int totalTiles = groupCount + (hasUnknownTail ? 1 : 0);
            row.HasCardCells = totalTiles > 0;

            var cloudDiag = ResolveCloudDiagnostic(out int poolWatching, out int poolTotal);
            bool allBots = HandTruthSource.AllTeammatesBotInActiveRoom();

            if (totalTiles == 0)
            {
                var tile = new GComponent { name = "UnavailableHandSummary", touchable = false };
                tile.SetXY(HandRosterLayout.CardX(p, 0, offset), HandRosterLayout.CardY(p, 0));
                tile.SetSize(p.CardWidth, p.CardHeight);
                row.CardsLayer.AddChild(tile);
                row.Tiles.Add(tile);
                var background = new GGraph { touchable = false }; tile.AddChild(background);
                Color emptyBorder = cloudDiag == XingShu.Runtime.CloudHandDiagnosticState.Busy
                    ? new Color(1f, 0.56f, 0.28f, 0.95f)
                    : Color.black;
                background.DrawRect(p.CardWidth, p.CardHeight, 1, emptyBorder, new Color(.13f, .12f, .17f, .94f));
                string emptyText = XingShu.Runtime.MobileCloudPollPolicy.ShortRosterTileLabel(
                    cloudDiag,
                    allBots,
                    row.Unknown,
                    row.Hand.SyncState == HandSyncState.Latest,
                    poolWatching,
                    poolTotal);
                Label(tile, emptyText, 0, 0, p.CardWidth, p.CardHeight, Mathf.Max(9, Mathf.RoundToInt(11 * p.Unit)), new Color(.92f, .83f, .55f), singleLine: false);
                return;
            }

            var logic = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;
            bool isSelf = logic?.account != null && logic.account.IsSelf(row.Player);

            for (int slot = 0; slot < totalTiles; slot++)
            {
                var tile = new GComponent
                {
                    name = slot < groupCount ? "HandCard" : "UnknownTailCard",
                    touchable = allowHoverTips,
                    opaque = allowHoverTips,
                };
                tile.SetXY(HandRosterLayout.CardX(p, slot, offset), HandRosterLayout.CardY(p, slot));
                tile.SetSize(p.CardWidth, p.CardHeight);
                row.CardsLayer.AddChild(tile);
                row.Tiles.Add(tile);

                if (slot >= groupCount)
                {
                    float uInset = Mathf.Max(1f, 1.5f * p.Unit);
                    float uInnerW = Mathf.Max(4f, p.CardWidth - uInset * 2f);
                    float uPlateH = p.Rows > 1
                        ? Mathf.Clamp(p.CardHeight * 0.36f, 11f * p.Unit, 14f * p.Unit)
                        : Mathf.Clamp(p.CardHeight * 0.34f, 13f * p.Unit, 17f * p.Unit);

                    bool isBusy = cloudDiag == XingShu.Runtime.CloudHandDiagnosticState.Busy;
                    Color uBorder = isBusy
                        ? new Color(1f, 0.56f, 0.28f, 0.96f)
                        : new Color(1f, 0.72f, 0.28f, 0.92f);
                    Color uPlateColor = isBusy
                        ? new Color(0.32f, 0.12f, 0.06f, 0.94f)
                        : new Color(0.24f, 0.13f, 0.04f, 0.92f);

                    var unknownBg = new GGraph { touchable = false };
                    tile.AddChild(unknownBg);
                    unknownBg.DrawRect(p.CardWidth, p.CardHeight, 1, uBorder, new Color(0.08f, 0.11f, 0.18f, 0.94f));

                    Label(tile, "?", 0, 0, p.CardWidth, Mathf.Max(12f, p.CardHeight - uPlateH), Mathf.Max(11, Mathf.RoundToInt(15 * p.Unit)), new Color(1f, 0.85f, 0.45f), singleLine: true);

                    var uPlate = new GGraph { touchable = false };
                    uPlate.SetXY(uInset, p.CardHeight - uPlateH - uInset);
                    tile.AddChild(uPlate);
                    uPlate.DrawRect(uInnerW, uPlateH, 0, Color.clear, uPlateColor);
                    string rawCaption = XingShu.Runtime.MobileCloudPollPolicy.ShortUnknownTailCaption(cloudDiag, poolWatching, poolTotal);
                    string uCaption = HandRosterPolicy.FormatCompactCardName(
                        rawCaption, uInnerW - 2f, Mathf.Max(8, Mathf.RoundToInt((p.Rows > 1 ? 8.5f : 10f) * p.Unit)), 7, out int uFont);
                    var uLabel = Label(tile, uCaption, uInset, p.CardHeight - uPlateH - uInset, uInnerW, uPlateH, uFont, new Color(1f, 0.88f, 0.56f), singleLine: true);
                    uLabel.stroke = 1f;
                    uLabel.strokeColor = Color.black;

                    if (row.SyncView.UnknownTailCount > 0)
                    {
                        AddCountBadge(tile, row.SyncView.UnknownTailCount, p, "+");
                    }
                    if (allowHoverTips)
                    {
                        tile.tooltips = XingShu.Runtime.MobileCloudPollPolicy.DescribeUnknownTailTooltip(
                            cloudDiag, row.SyncView.UnknownTailCount, poolWatching, poolTotal, allBots);
                    }
                    continue;
                }

                HandRosterCardGroup grp = row.Groups[slot];
                TrackedCard card = grp.RepresentativeIndex >= 0 && grp.RepresentativeIndex < row.RawKnown.Count
                    ? row.RawKnown[grp.RepresentativeIndex]
                    : null;
                CardInfoConfigure cfg = card?.Config;
                if (cfg == null && grp.CardId > 0)
                {
                    try { cfg = grp.CardId.GetCardConfigure(); } catch { }
                }

                string localName = cfg != null && cfg.NameID > 0
                    ? cfg.NameID.GetLocal(UIStringType.Card)
                    : CardRegistryGenerated.GetCardName(grp.CardId);
                string plainName = HandCardDock.PlainCardText(localName);
                string dynamicDesc = ResolveDynamicCardDescription(logic, row.Player, cfg, grp);

                // Render full-bleed high-res card artwork (far sharper at compact roster sizes
                // than squeezing a full UICom_Card with microscopic description text).
                bool alt; string altTitle;
                var images = HandCardDisplayManager.GetCardImageCandidates(cfg, row.Hand, isSelf, out alt, out altTitle);
                if (images.Count == 0 && CardRegistryGenerated.TryGetCard(grp.CardId, out var fallback) && !string.IsNullOrEmpty(fallback.ImageKey))
                {
                    images.Add(fallback.ImageKey);
                }
                int cardType = cfg != null ? (int)cfg.CardType : 0;
                Color borderColor = alt
                    ? new Color(0.95f, 0.48f, 0.84f, 0.96f)
                    : CardBorderAccent(cardType);
                var background = new GGraph { touchable = false };
                tile.AddChild(background);
                background.DrawRect(p.CardWidth, p.CardHeight, 1, borderColor, new Color(.11f, .10f, .15f, .96f));

                float inset = Mathf.Max(1f, 1.5f * p.Unit);
                float innerW = Mathf.Max(4f, p.CardWidth - inset * 2f);
                var image = new GImage { touchable = false };
                image.SetXY(inset, inset);
                image.SetSize(innerW, Mathf.Max(4f, p.CardHeight - inset * 2f));
                tile.AddChild(image);
                if (images.Count > 0)
                {
                    HandCardDisplayManager.SafeLoadCardTexture(images, image, tile);
                }

                float nameHeight = p.Rows > 1
                    ? Mathf.Clamp(p.CardHeight * 0.36f, 11f * p.Unit, 14f * p.Unit)
                    : Mathf.Clamp(p.CardHeight * 0.34f, 13f * p.Unit, 17f * p.Unit);
                var plate = new GGraph { touchable = false };
                plate.SetXY(inset, p.CardHeight - nameHeight - inset);
                tile.AddChild(plate);
                plate.DrawRect(innerW, nameHeight, 0, Color.clear, new Color(.04f, .04f, .07f, .88f));
                int maxNameFont = Mathf.Max(8, Mathf.RoundToInt((p.Rows > 1 ? 8.5f : 10.5f) * p.Unit));
                int minNameFont = 7;
                string fittedName = HandRosterPolicy.FormatCompactCardName(plainName, innerW - 2f, maxNameFont, minNameFont, out int chosenNameFont);
                var nameLabel = Label(
                    tile,
                    fittedName,
                    inset,
                    p.CardHeight - nameHeight - inset,
                    innerW,
                    nameHeight,
                    chosenNameFont,
                    Color.white,
                    singleLine: true);
                nameLabel.stroke = 1f;
                nameLabel.strokeColor = Color.black;

                int displayCost = grp.BattleCost >= 0 ? grp.BattleCost : (cfg != null ? cfg.Cost : 0);
                if (displayCost > 0)
                {
                    AddCostBadge(tile, displayCost, inset, p);
                }

                if (grp.Count > 1)
                {
                    AddCountBadge(tile, grp.Count, p);
                }

                if (allowHoverTips)
                {
                    var tip = new StringBuilder();
                    tip.Append(plainName);
                    if (grp.Count > 1) tip.Append(" ×").Append(grp.Count);
                    tip.Append("\n费用 ").Append(displayCost);
                    if (grp.PurifyNum > 0) tip.Append(" · 净化 ").Append(grp.PurifyNum);
                    if (grp.IsTemp) tip.Append(" · 临时牌");
                    if (!string.IsNullOrEmpty(dynamicDesc)) tip.Append('\n').Append(HandCardDock.PlainCardText(dynamicDesc));
                    tile.tooltips = tip.ToString();
                }
            }
        }

        private static Color CardBorderAccent(int cardType)
        {
            switch (cardType)
            {
                case 1: return new Color(0.95f, 0.38f, 0.50f, 0.96f); // 攻击
                case 2: return new Color(0.36f, 0.84f, 0.96f, 0.96f); // 防御
                case 3: return new Color(0.76f, 0.92f, 0.34f, 0.96f); // 效果
                case 4:
                case 9: return new Color(0.92f, 0.75f, 0.42f, 0.96f); // 反击 / 建筑
                case 5: return new Color(0.76f, 0.62f, 0.94f, 0.96f); // 事件
                case 8: return new Color(0.78f, 0.40f, 0.96f, 0.96f); // 诅咒
                default: return new Color(0.56f, 0.62f, 0.74f, 0.92f);
            }
        }

        private static string ResolveDynamicCardDescription(GameLogicManager logic, long playerId, CardInfoConfigure cfg, HandRosterCardGroup grp)
        {
            if (cfg == null) return "";
            string desc = "";
            try { if (cfg.DescId > 0) desc = cfg.DescId.GetLocal(UIStringType.Card); } catch { }
            try
            {
                var actions = logic?.card?.cardActions;
                if (actions != null && actions.TryGetValue(grp.CardId, out var cardAction) && cardAction != null)
                {
                    var data = new HandCardData(grp.CardId, 0, grp.PurifyNum, grp.IsTemp, grp.BattleCost);
                    string dyn = cardAction.CardDescription(playerId, data);
                    if (!string.IsNullOrEmpty(dyn)) desc = dyn;
                }
            }
            catch { }
            return desc ?? "";
        }

        private static void AddCostBadge(GComponent tile, int cost, float inset, HandRosterPlan p)
        {
            string label = cost.ToString();
            int fontSize = Mathf.Max(8, Mathf.RoundToInt((p.Rows > 1 ? 8.5f : 10.5f) * p.Unit));
            float badgeH = Mathf.Clamp(p.CardHeight * 0.30f, 12f * p.Unit, 17f * p.Unit);
            float badgeW = Mathf.Clamp((label.Length >= 2 ? 19f : 14f) * p.Unit, 12f, p.CardWidth * 0.42f);
            var bg = new GGraph { touchable = false };
            bg.SetSize(badgeW, badgeH);
            bg.SetXY(inset, inset);
            bg.DrawRect(badgeW, badgeH, 1, new Color(0.42f, 0.80f, 1f, 0.95f), new Color(0.06f, 0.17f, 0.38f, 0.94f));
            tile.AddChild(bg);
            var txt = Label(tile, label, inset, inset, badgeW, badgeH, fontSize, Color.white, singleLine: true);
            txt.stroke = 1f;
            txt.strokeColor = Color.black;
        }

        private static void AddCountBadge(GComponent tile, int count, HandRosterPlan p, string prefix = "×")
        {
            string label = (prefix ?? "×") + count;
            int fontSize = Mathf.Max(8, Mathf.RoundToInt((p.Rows > 1 ? 9.5f : 11f) * p.Unit));
            float badgeH = Mathf.Clamp(p.CardHeight * 0.34f, 14f * p.Unit, 20f * p.Unit);
            float badgeW = HandRosterPolicy.ComputeCountBadgeWidth(label, fontSize, p.Unit, p.CardWidth);
            var bg = new GGraph { touchable = false };
            bg.SetSize(badgeW, badgeH);
            bg.SetXY(Mathf.Max(0f, p.CardWidth - badgeW), 0f);
            bg.DrawRect(badgeW, badgeH, 1, new Color(1f, 0.86f, 0.40f, 0.98f), new Color(0.07f, 0.08f, 0.15f, 0.96f));
            tile.AddChild(bg);
            var txt = Label(tile, label, bg.x, 0f, badgeW, badgeH, fontSize, new Color(1f, 0.94f, 0.62f), singleLine: true);
            txt.stroke = 1f;
            txt.strokeColor = Color.black;
        }

        private static void RenderStatusOverlay(Row row, HandRosterPlan p)
        {
            if (!row.HasCardCells)
            {
                row.CardsLayer.alpha = 1f;
                row.BorderOverlay.visible = false;
                row.StatusBadge.visible = false;
                return;
            }

            row.CardsLayer.alpha = row.SyncView.IsOutdated ? 0.72f : 1f;

            if (row.SyncView.IsWarning)
            {
                row.BorderOverlay.SetSize(p.GridWidth, p.GridHeight);
                row.BorderOverlay.DrawRect(p.GridWidth, p.GridHeight, 1, new Color(1f, 0.68f, 0.2f, 0.88f), Color.clear);
                row.BorderOverlay.visible = true;
            }
            else if (row.SyncView.IsOutdated)
            {
                row.BorderOverlay.SetSize(p.GridWidth, p.GridHeight);
                row.BorderOverlay.DrawRect(p.GridWidth, p.GridHeight, 1, new Color(0.58f, 0.82f, 1f, 0.50f), Color.clear);
                row.BorderOverlay.visible = true;
            }
            else
            {
                row.BorderOverlay.visible = false;
            }

            // UnknownTailCard already renders its own "+N" badge + "待同步" plate cleanly;
            // avoid stamping a duplicate StatusBadge directly on top of the tile.
            bool duplicatedByUnknownTile = row.SyncView.UnknownTailCount > 0
                && row.SyncView.BadgeText == "待同步 +" + row.SyncView.UnknownTailCount;
            if (string.IsNullOrEmpty(row.SyncView.BadgeText) || duplicatedByUnknownTile)
            {
                row.StatusBadge.visible = false;
                return;
            }

            int fontSize = Mathf.Max(8, Mathf.RoundToInt(10f * p.Unit));
            float pillH = Mathf.Clamp(16f * p.Unit, 13f, p.GridHeight - 2f);
            float estW = Mathf.Clamp(row.SyncView.BadgeText.Length * fontSize * 0.92f + 12f * p.Unit, 34f, Mathf.Max(34f, p.GridWidth - 4f));
            Color border = row.SyncView.IsWarning ? new Color(1f, 0.68f, 0.2f, 0.95f) : new Color(0.58f, 0.82f, 1f, 0.88f);
            Color fill = row.SyncView.IsWarning ? new Color(0.28f, 0.12f, 0.04f, 0.92f) : new Color(0.05f, 0.08f, 0.14f, 0.88f);

            row.StatusBg.SetSize(estW, pillH);
            row.StatusBg.DrawRect(estW, pillH, 1, border, fill);
            row.StatusLabel.SetSize(estW - 4f, pillH);
            row.StatusLabel.SetXY(2f, 0f);
            var sfmt = row.StatusLabel.textFormat;
            sfmt.size = fontSize;
            sfmt.color = Color.white;
            row.StatusLabel.textFormat = sfmt;
            row.StatusLabel.text = row.SyncView.BadgeText;
            row.StatusBadge.SetSize(estW, pillH);
            row.StatusBadge.SetXY(Mathf.Max(2f, p.GridWidth - estW - 2f), Mathf.Max(1f, p.GridHeight - pillH - 1f));
            row.StatusBadge.visible = true;
        }

        private void Toggle(Row row)
        {
            if (!_active || row.Hand == null) return;
            bool expanded = _state.Toggle(row.Player, Time.unscaledTime, AutoCollapseSeconds);
            row.Signature = null; row.StatusSignature = null; _nextData = 0;
            if (expanded && (HandCardDisplayManager.NeedFetchFromServer || row.Hand.SyncState != HandSyncState.Latest || row.SyncView.UnknownTailCount > 0 || row.SyncView.MissingFromLocalCount > 0))
            {
                HandCardDisplayManager.TriggerFetchCards("RosterGridExpanded");
            }
            XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[HandRoster] slot=" + (row.Hand.Slot + 1) + "; expanded=" + expanded + "; cards=" + row.Count);
        }
        private void Scroll(Row row, float delta)
        { _state.Scroll(row.Player, delta, row.Plan.MaxOffset); }

        private static void Reset(Row row)
        {
            if (row.Root != null && !row.Root.isDisposed) row.Root.visible = false;
            row.Player = 0; row.Hand = null;
            row.Signature = null; row.DataSignature = null; row.StatusSignature = null; row.LastKnownCardsKey = null;
            row.Logged = false; row.RenderedCount = -1; row.Generation++;
        }
        private void Hide()
        {
            _active = false;
            foreach (var row in _rows)
            {
                try
                {
                    if (row?.Root != null && !row.Root.isDisposed && row.Root.displayObject != null)
                        row.Root.visible = false;
                }
                catch { }
            }
        }
        private void OnDisable() { Hide(); }
        private void OnDestroy()
        {
            Hide();
            foreach (var row in _rows)
            {
                try
                {
                    if (row?.Root != null && !row.Root.isDisposed) row.Root.Dispose();
                }
                catch { }
            }
            if (_instance == this) { _instance = null; NativeHandCardAssets.Reset(); }
        }
    }
}
