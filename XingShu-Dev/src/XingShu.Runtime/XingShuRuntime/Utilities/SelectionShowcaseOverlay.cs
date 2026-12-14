using System;
using System.Collections.Generic;
using System.Text;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Native-card visual showcase overlay for teammate/spectated selections:
    /// 1) Emma 3-choose-1 skill card discovery (SelectCardC2S 5403 / SelectCardS2C) &amp; reward cards (5377) — under Game Insight;
    /// 2) Fanny 2-choose-1 potential events (SelectEventC2S 5317 / SelectEventS2C) — under Game Insight;
    /// 3) Card shops (PVE 5215 / PVP 5029 / Vendor 5323) — under Battle Stats / Economy;
    /// 4) Chip / Relic 3-choose-1 (SelectRelicC2S 5211 / SelectRelicS2C / BuyRelicS2C) — under Battle Stats / Economy.
    /// Renders genuine native UICom_Card (via CommonUIManager.RendererCardInRoom) and official relic art (via UI.TextureLoader),
    /// highlights selected/bought cards with a glowing violet border + badge, and provides a clean "点我关闭" dismiss pill.
    /// </summary>
    internal sealed class SelectionShowcaseOverlay : MonoBehaviour
    {
        private static SelectionShowcaseOverlay _instance;

        private bool _emmaEnabled = XingShuConfigKeys.GameInsightEmmaCardShowcaseEnabledDefault;
        private bool _fannyEnabled = XingShuConfigKeys.GameInsightFannyCardShowcaseEnabledDefault;
        private bool _shopEnabled = XingShuConfigKeys.EconomyShopCardShowcaseEnabledDefault;
        private bool _chipEnabled = XingShuConfigKeys.EconomyChipCardShowcaseEnabledDefault;
        private bool _autoHide = XingShuConfigKeys.SelectionShowcaseAutoHideDefault;
        private float _scale = XingShuConfigKeys.SelectionShowcaseScaleDefault;

        private GComponent _layer;
        private GTextField _closeText;
        private string _renderedSig = "";
        private int _renderedVersion = -1;
        private int _lastCountdownSec = -1;
        private float _lastScreenW;
        private float _lastScreenH;
        private float _nextErrorLog;

        internal static bool EmmaEnabled => _instance != null
            ? _instance._emmaEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.GameInsightEmmaCardShowcaseEnabled, XingShuConfigKeys.GameInsightEmmaCardShowcaseEnabledDefault);

        internal static bool FannyEnabled => _instance != null
            ? _instance._fannyEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.GameInsightFannyCardShowcaseEnabled, XingShuConfigKeys.GameInsightFannyCardShowcaseEnabledDefault);

        internal static bool ShopEnabled => _instance != null
            ? _instance._shopEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.EconomyShopCardShowcaseEnabled, XingShuConfigKeys.EconomyShopCardShowcaseEnabledDefault);

        internal static bool ChipEnabled => _instance != null
            ? _instance._chipEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.EconomyChipCardShowcaseEnabled, XingShuConfigKeys.EconomyChipCardShowcaseEnabledDefault);

        internal static bool AutoHide => _instance != null
            ? _instance._autoHide
            : XingShuConfigService.GetBool(XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHideDefault);

        internal static float Scale => _instance != null
            ? _instance._scale
            : XingShuConfigService.GetFloat(XingShuConfigKeys.SelectionShowcaseScale, XingShuConfigKeys.SelectionShowcaseScaleDefault,
                XingShuConfigKeys.SelectionShowcaseScaleMin, XingShuConfigKeys.SelectionShowcaseScaleMax);

        internal static void Install(GameObject host)
        {
            if (host == null) return;
            if (_instance == null)
            {
                _instance = host.GetComponent<SelectionShowcaseOverlay>() ?? host.AddComponent<SelectionShowcaseOverlay>();
            }
        }

        internal static void SetEmmaEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.GameInsightEmmaCardShowcaseEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._emmaEnabled = value; _instance.InvalidateView(); }
        }

        internal static void SetFannyEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.GameInsightFannyCardShowcaseEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._fannyEnabled = value; _instance.InvalidateView(); }
        }

        internal static void SetShopEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EconomyShopCardShowcaseEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._shopEnabled = value; _instance.InvalidateView(); }
        }

        internal static void SetChipEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EconomyChipCardShowcaseEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._chipEnabled = value; _instance.InvalidateView(); }
        }

        internal static void SetAutoHide(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.SelectionShowcaseAutoHide, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._autoHide = value; _instance.InvalidateView(); }
        }

        internal static void SetScale(float value)
        {
            float clamped = Mathf.Clamp(value, XingShuConfigKeys.SelectionShowcaseScaleMin, XingShuConfigKeys.SelectionShowcaseScaleMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.SelectionShowcaseScale, clamped,
                XingShuConfigKeys.SelectionShowcaseScaleMin, XingShuConfigKeys.SelectionShowcaseScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._scale = clamped; _instance.InvalidateView(); }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            LoadPrefs();
        }

        private void LoadPrefs()
        {
            _emmaEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.GameInsightEmmaCardShowcaseEnabled, XingShuConfigKeys.GameInsightEmmaCardShowcaseEnabledDefault);
            _fannyEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.GameInsightFannyCardShowcaseEnabled, XingShuConfigKeys.GameInsightFannyCardShowcaseEnabledDefault);
            _shopEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.EconomyShopCardShowcaseEnabled, XingShuConfigKeys.EconomyShopCardShowcaseEnabledDefault);
            _chipEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.EconomyChipCardShowcaseEnabled, XingShuConfigKeys.EconomyChipCardShowcaseEnabledDefault);
            _autoHide = XingShuConfigService.GetBool(XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHideDefault);
            _scale = XingShuConfigService.GetFloat(XingShuConfigKeys.SelectionShowcaseScale, XingShuConfigKeys.SelectionShowcaseScaleDefault,
                XingShuConfigKeys.SelectionShowcaseScaleMin, XingShuConfigKeys.SelectionShowcaseScaleMax);
        }

        private void InvalidateView()
        {
            _renderedSig = "";
            _renderedVersion = -1;
            _lastCountdownSec = -1;
        }

        private void LateUpdate()
        {
            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                float now = Time.unscaledTime;
                if (now >= _nextErrorLog)
                {
                    _nextErrorLog = now + 10f;
                    XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[SelectionShowcase] LateUpdate error: " + ex.GetType().Name + ": " + ex.Message);
                }
                HideLayer();
            }
        }

        private void Tick()
        {
            bool inBattle = SimpleSingletonProvider<SceneManager>.hasInstance
                && SimpleSingletonProvider<SceneManager>.inst.currentType != null
                && SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle
                && SimpleSingletonProvider<GameLogicManager>.hasInstance
                && GRoot.inst != null;

            if (!inBattle)
            {
                HideLayer();
                return;
            }

            // Respect independent split module permissions strictly so each showcase is decoupled
            bool canSkillChoice = LauncherModules.CanLoad(nameof(SkillChoiceShowcaseModule));
            bool canShop = LauncherModules.CanLoad(nameof(MatchShopPanel));
            bool canChip = LauncherModules.CanLoad(nameof(MatchChipPanel));
            bool allowEmma = canSkillChoice && _emmaEnabled;
            bool allowFanny = canSkillChoice && _fannyEnabled;
            bool allowShop = canShop && _shopEnabled;
            bool allowChip = canChip && _chipEnabled;

            if (!allowEmma && !allowFanny && !allowShop && !allowChip)
            {
                HideLayer();
                return;
            }

            // Defer cleanly while XingShu settings or local player's own interactive modal/fight is active
            if (XingShuRuntime.UI.XingShuUICenter.IsOpen || IsLocalInteractiveModalBlocking())
            {
                if (_layer != null && !_layer.isDisposed) _layer.visible = false;
                return;
            }

            long localId = ResolveLocalPlayerId();
            bool isSpec = XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession();
            double realNow = ThinkingClock.RealSeconds();

            var activeList = MatchProtocolObserver.Showcase.GetActiveEntries(
                localId,
                isSpec,
                realNow,
                allowEmma,
                allowFanny,
                allowShop,
                allowChip,
                _autoHide,
                SelectionShowcaseStore.DefaultAutoHideSeconds);

            if (activeList == null || activeList.Count == 0)
            {
                HideLayer();
                return;
            }

            EnsureLayer();
            _layer.visible = true;

            int storeVer = MatchProtocolObserver.Showcase.Version;
            bool screenChanged = Mathf.Abs(_lastScreenW - GRoot.inst.width) > 1f
                || Mathf.Abs(_lastScreenH - GRoot.inst.height) > 1f;
            string sig = BuildActiveSignature(activeList, storeVer);

            if (_renderedSig != sig || _renderedVersion != storeVer || screenChanged)
            {
                _renderedSig = sig;
                _renderedVersion = storeVer;
                _lastScreenW = GRoot.inst.width;
                _lastScreenH = GRoot.inst.height;
                _lastCountdownSec = -1;
                RebuildContent(activeList, realNow);
            }
            else if (_autoHide && _closeText != null && !_closeText.isDisposed)
            {
                ComputeGroupStatus(activeList, out bool anyPending, out double maxFinishTs);
                if (!anyPending)
                {
                    int remain = Math.Max(1, (int)Math.Ceiling(SelectionShowcaseStore.DefaultAutoHideSeconds - (realNow - maxFinishTs)));
                    if (remain != _lastCountdownSec)
                    {
                        _lastCountdownSec = remain;
                        _closeText.text = $"点我关闭 ({remain}s)";
                    }
                }
            }
        }

        private static string BuildActiveSignature(List<SelectionShowcaseEntry> list, int storeVer)
        {
            var sb = new StringBuilder(64);
            sb.Append(storeVer).Append(':');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(list[i].SequenceId);
            }
            return sb.ToString();
        }

        private static void ComputeGroupStatus(List<SelectionShowcaseEntry> list, out bool anyPending, out double maxFinishTs)
        {
            anyPending = false;
            maxFinishTs = 0d;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (e.IsPending)
                {
                    anyPending = true;
                }
                else
                {
                    double ts = e.FinalizedRealTime > 0d ? e.FinalizedRealTime : e.UpdatedRealTime;
                    if (ts > maxFinishTs) maxFinishTs = ts;
                }
            }
        }

        private static bool IsLocalInteractiveModalBlocking()
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
            var ui = SimpleSingletonProvider<UIManager>.inst;
            if (ShownNativeWindows.Find<FightWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<LoseCardWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<LandEventWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<RelicWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<ChooseRoundCardWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<LandShopWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<LandVendorWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<LandBuildShopWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<BattleSelectMonsterWindow>(ui) != null) return true;

            var cw = ShownNativeWindows.Find<CardWindow>(ui);
            if (cw != null && cw.contentPane is UICardWindow ucw && ucw.showContent != null && ucw.showContent.selectedIndex == 1)
            {
                return true;
            }

            try
            {
                var fight = SimpleSingletonProvider<GameLogicManager>.inst.fight?.battleFightData;
                if (fight != null && !fight.isEnd) return true;
            }
            catch { }

            return false;
        }

        private static long ResolveLocalPlayerId()
        {
            try
            {
                var self = SimpleSingletonProvider<GameLogicManager>.inst.battle?.GetSelfPlayerData();
                if (self?.player != null && self.player.Id > 0) return self.player.Id;
            }
            catch { }
            return 0L;
        }

        private void EnsureLayer()
        {
            if (_layer != null && !_layer.isDisposed && _layer.parent == GRoot.inst)
            {
                _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
                return;
            }
            DisposeLayer();
            _layer = new GComponent
            {
                name = "XINGSHU_SelectionShowcase",
                touchable = true,
                opaque = false, // Click-through outside card row & close button so hand cards/board remain accessible
                sortingOrder = 220,
            };
            _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
            GRoot.inst.AddChild(_layer);
        }

        private void RebuildContent(List<SelectionShowcaseEntry> entries, double realNow)
        {
            if (_layer == null || _layer.isDisposed || entries == null || entries.Count == 0) return;
            _layer.RemoveChildren(0, -1, true);
            _closeText = null;

            bool isMobile = XingShuMobileUIHelper.IsMobile;
            if (entries[0].Kind == SelectionShowcaseKind.RelicChoices)
            {
                RebuildOfficialRelicShowcase(entries, realNow, isMobile);
                return;
            }

            if (entries.Count == 1)
            {
                RebuildSingleCardShowcase(entries[0], realNow, isMobile);
            }
            else
            {
                RebuildMultiCardShowcase(entries, realNow, isMobile);
            }
        }

        private void RebuildOfficialRelicShowcase(List<SelectionShowcaseEntry> entries, double realNow, bool isMobile)
        {
            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;
            int rowCount = entries.Count;

            int maxItems = 3;
            for (int r = 0; r < rowCount; r++)
            {
                int c = entries[r].ItemIds != null ? entries[r].ItemIds.Length : 0;
                if (c > maxItems) maxItems = c;
            }

            // Canonical official Battle Token item dimensions (Title + Circular UIGroup Medallion + GRichTextField Desc)
            const float itemW = 286f;
            const float itemH = 304f;
            const float itemGap = 24f;
            const float headerH = 36f;
            const float rowPadX = 24f;
            const float rowPadY = 12f;
            const float rowGap = 14f;

            float rawRowW = maxItems * itemW + Math.Max(0, maxItems - 1) * itemGap + rowPadX * 2f;
            float rawRowH = headerH + 6f + itemH + rowPadY * 2f;
            float rawTotalH = rowCount * rawRowH + Math.Max(0, rowCount - 1) * rowGap;

            float topSafe = isMobile ? 84f : 90f;
            float bottomSafe = isMobile ? 132f : 138f;
            float availW = rootW * (isMobile ? 0.94f : 0.86f);
            float availH = Math.Max(220f, rootH - topSafe - bottomSafe - 62f);

            float fitScaleW = availW / Math.Max(1f, rawRowW);
            float fitScaleH = availH / Math.Max(1f, rawTotalH);
            float maxCap = rowCount == 1 ? _scale : Math.Min(_scale, 0.86f);
            float scale = Mathf.Clamp(Mathf.Min(maxCap, Mathf.Min(fitScaleW, fitScaleH)), 0.36f, 1.05f);

            float dispRowW = rawRowW * scale;
            float dispRowH = rawRowH * scale;
            float dispRowGap = rowGap * scale;
            float totalDispH = rowCount * dispRowH + Math.Max(0, rowCount - 1) * dispRowGap;

            float startX = (rootW - dispRowW) * 0.5f;
            float startY = topSafe + (availH - totalDispH) * 0.5f;
            startY = Mathf.Clamp(startY, topSafe, Math.Max(topSafe, rootH - bottomSafe - totalDispH - 56f));

            var shownIds = new List<long>(rowCount);
            for (int r = 0; r < rowCount; r++)
            {
                var entry = entries[r];
                shownIds.Add(entry.SequenceId);
                float ry = startY + r * (dispRowH + dispRowGap);

                // Build canonical unscaled row container and scale uniformly so inline <img width='32'/> & text scale together cleanly
                var rowContainer = new GComponent
                {
                    touchable = true,
                    opaque = false,
                };
                rowContainer.SetSize(rawRowW, rawRowH);
                rowContainer.SetPivot(0f, 0f, false);
                rowContainer.SetScale(scale, scale);
                rowContainer.SetXY(startX, ry);

                // Sleek dark translucent scrim (matches official RelicWindow backdrop contrast without clunky solid cards)
                Color scrimBorder = entry.IsPending
                    ? new Color(0.96f, 0.80f, 0.34f, 0.52f)
                    : new Color(0.84f, 0.52f, 0.98f, 0.62f);
                AddBorderedRoundRect(rowContainer, 0f, 0f, rawRowW, rawRowH, 1.6f,
                    scrimBorder, new Color(0.03f, 0.05f, 0.09f, 0.78f), 18f);

                // Player header text centered on top of this row
                string headerUbb = BuildHeaderUbb(entry);
                var hdrTxt = CreateLabel(headerUbb, 18, Color.white, bold: false, ubb: true);
                hdrTxt.autoSize = AutoSizeType.Both;
                hdrTxt.SetXY((rawRowW - hdrTxt.width) * 0.5f, rowPadY + (headerH - hdrTxt.height) * 0.5f);
                rowContainer.AddChild(hdrTxt);

                // Subtle separator hairline under header
                var sep = new GGraph { touchable = false };
                sep.SetXY(rowPadX, rowPadY + headerH);
                sep.DrawRect(rawRowW - rowPadX * 2f, 1.2f, 0, Color.clear, new Color(1f, 1f, 1f, 0.14f));
                rowContainer.AddChild(sep);

                // Individual row dismiss '×' button when multiple players are stacked together
                if (rowCount > 1)
                {
                    float xBtnSz = 30f;
                    var xBtn = new GComponent { touchable = true, opaque = true };
                    xBtn.SetSize(xBtnSz, xBtnSz);
                    xBtn.SetXY(rawRowW - rowPadX - xBtnSz, rowPadY + (headerH - xBtnSz) * 0.5f);
                    AddBorderedRoundRect(xBtn, 0f, 0f, xBtnSz, xBtnSz, 1.2f,
                        new Color(1f, 1f, 1f, 0.34f), new Color(0.14f, 0.17f, 0.25f, 0.88f), xBtnSz * 0.5f);
                    var xLbl = CreateLabel("×", 19, new Color(0.92f, 0.95f, 1f), bold: true);
                    xLbl.autoSize = AutoSizeType.None;
                    xLbl.align = AlignType.Center;
                    xLbl.verticalAlign = VertAlignType.Middle;
                    xLbl.SetSize(xBtnSz, xBtnSz);
                    xBtn.AddChild(xLbl);
                    long rowSeq = entry.SequenceId;
                    xBtn.onClick.Set((EventCallback0)delegate
                    {
                        MatchProtocolObserver.Showcase.Dismiss(rowSeq);
                        InvalidateView();
                    });
                    rowContainer.AddChild(xBtn);
                }

                // Official Battle Token items across the row
                int count = entry.ItemIds != null ? entry.ItemIds.Length : 0;
                float itemsRowW = count * itemW + Math.Max(0, count - 1) * itemGap;
                float itemStartX = (rawRowW - itemsRowW) * 0.5f;
                float itemY = rowPadY + headerH + 6f;

                for (int i = 0; i < count; i++)
                {
                    bool selected = entry.SelectedSlots != null && i < entry.SelectedSlots.Length && entry.SelectedSlots[i];
                    var tokenItem = BuildOfficialRelicItem(entry.ItemIds[i], itemW, itemH, selected, !entry.IsPending);
                    tokenItem.SetXY(itemStartX + i * (itemW + itemGap), itemY + (selected ? -4f : 0f));
                    rowContainer.AddChild(tokenItem);
                }

                _layer.AddChild(rowContainer);
            }

            // Single unified centered "点我关闭" button closing all shown players at once
            BuildDismissButton(entries, shownIds, rootW * 0.5f, startY + totalDispH + 14f, realNow, isMobile);
        }

        private void RebuildSingleCardShowcase(SelectionShowcaseEntry entry, double realNow, bool isMobile)
        {
            int count = entry.ItemIds != null ? entry.ItemIds.Length : 0;
            if (count <= 0) return;

            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;

            float baseCardW = 240f;
            float baseCardH = 340f;
            var cardViews = new List<GObject>(count);

            for (int i = 0; i < count; i++)
            {
                var nativeCard = CreateNativeCard(entry, entry.ItemIds[i]);
                if (nativeCard != null)
                {
                    if (i == 0 && nativeCard.width > 40f && nativeCard.height > 40f)
                    {
                        baseCardW = nativeCard.width;
                        baseCardH = nativeCard.height;
                    }
                    cardViews.Add(nativeCard);
                }
                else
                {
                    cardViews.Add(BuildFallbackCardView(entry, entry.ItemIds[i], baseCardW, baseCardH));
                }
            }

            if (cardViews.Count == 0) return;

            float rawGap = count >= 5 ? 16f : (count == 4 ? 22f : 32f);
            float availW = rootW * (isMobile ? 0.90f : 0.80f);
            float availH = rootH * (isMobile ? 0.50f : 0.48f);

            float totalRawW = cardViews.Count * baseCardW + (cardViews.Count - 1) * rawGap;
            float fitScaleW = availW / Math.Max(1f, totalRawW);
            float fitScaleH = availH / Math.Max(1f, baseCardH);
            float cardScale = Mathf.Min(_scale, Mathf.Min(fitScaleW, fitScaleH));
            cardScale = Mathf.Clamp(cardScale, 0.42f, 1.15f);

            float dispW = baseCardW * cardScale;
            float dispH = baseCardH * cardScale;
            float gap = rawGap * Math.Min(1f, cardScale + 0.12f);
            float rowW = cardViews.Count * dispW + (cardViews.Count - 1) * gap;
            float startX = (rootW - rowW) * 0.5f;
            float rowY = rootH * 0.47f - dispH * 0.5f;
            rowY = Mathf.Clamp(rowY, 96f, Math.Max(96f, rootH - dispH - 135f));

            // 1. Header pill above card row
            BuildHeaderPill(entry, rootW * 0.5f, rowY - 14f, isMobile);

            // 2. Native UICom_Card row with violet selection glow frame
            RenderCardSlots(_layer, entry, cardViews, startX, rowY, dispW, dispH, gap, cardScale, isMobile);

            // 3. Centered "点我关闭" button
            var singleList = new List<SelectionShowcaseEntry>(1) { entry };
            var singleIds = new List<long>(1) { entry.SequenceId };
            BuildDismissButton(singleList, singleIds, rootW * 0.5f, rowY + dispH + 18f, realNow, isMobile);
        }

        private void RebuildMultiCardShowcase(List<SelectionShowcaseEntry> entries, double realNow, bool isMobile)
        {
            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;
            int rowCount = entries.Count;

            float baseCardW = 240f;
            float baseCardH = 340f;
            int maxCols = 3;
            var allRowViews = new List<List<GObject>>(rowCount);

            for (int r = 0; r < rowCount; r++)
            {
                var entry = entries[r];
                int count = entry.ItemIds != null ? entry.ItemIds.Length : 0;
                if (count > maxCols) maxCols = count;
                var views = new List<GObject>(count);
                for (int i = 0; i < count; i++)
                {
                    var nativeCard = CreateNativeCard(entry, entry.ItemIds[i]);
                    if (nativeCard != null)
                    {
                        if (r == 0 && i == 0 && nativeCard.width > 40f && nativeCard.height > 40f)
                        {
                            baseCardW = nativeCard.width;
                            baseCardH = nativeCard.height;
                        }
                        views.Add(nativeCard);
                    }
                    else
                    {
                        views.Add(BuildFallbackCardView(entry, entry.ItemIds[i], baseCardW, baseCardH));
                    }
                }
                allRowViews.Add(views);
            }

            float rawGap = 24f;
            float headerStripH = 34f;
            float rowGap = 18f;
            float rawW = maxCols * baseCardW + Math.Max(0, maxCols - 1) * rawGap;
            float topSafe = 88f;
            float bottomSafe = 136f;
            float availW = rootW * (isMobile ? 0.90f : 0.80f);
            float availH = Math.Max(220f, rootH - topSafe - bottomSafe - 60f - rowCount * headerStripH - Math.Max(0, rowCount - 1) * rowGap);

            float fitScaleW = availW / Math.Max(1f, rawW);
            float fitScaleH = availH / Math.Max(1f, rowCount * baseCardH);
            float cardScale = Mathf.Clamp(Mathf.Min(_scale, Mathf.Min(fitScaleW, fitScaleH)), 0.34f, 0.85f);

            float dispW = baseCardW * cardScale;
            float dispH = baseCardH * cardScale;
            float gap = rawGap * Math.Min(1f, cardScale + 0.12f);
            float eachBlockH = headerStripH + dispH;
            float totalH = rowCount * eachBlockH + Math.Max(0, rowCount - 1) * rowGap;
            float curY = Mathf.Clamp(topSafe + (rootH - topSafe - bottomSafe - 56f - totalH) * 0.5f, topSafe, Math.Max(topSafe, rootH - bottomSafe - totalH - 56f));

            var shownIds = new List<long>(rowCount);
            for (int r = 0; r < rowCount; r++)
            {
                var entry = entries[r];
                var views = allRowViews[r];
                shownIds.Add(entry.SequenceId);
                BuildHeaderPill(entry, rootW * 0.5f, curY + headerStripH - 4f, isMobile);
                float rowW = views.Count * dispW + Math.Max(0, views.Count - 1) * gap;
                float startX = (rootW - rowW) * 0.5f;
                RenderCardSlots(_layer, entry, views, startX, curY + headerStripH, dispW, dispH, gap, cardScale, isMobile);
                curY += eachBlockH + rowGap;
            }

            BuildDismissButton(entries, shownIds, rootW * 0.5f, curY - rowGap + 16f, realNow, isMobile);
        }

        private static void RenderCardSlots(
            GComponent container,
            SelectionShowcaseEntry entry,
            List<GObject> cardViews,
            float startX,
            float rowY,
            float dispW,
            float dispH,
            float gap,
            float cardScale,
            bool isMobile)
        {
            for (int i = 0; i < cardViews.Count; i++)
            {
                bool isSelected = entry.SelectedSlots != null && i < entry.SelectedSlots.Length && entry.SelectedSlots[i];
                bool isFinalized = !entry.IsPending;
                float cx = startX + i * (dispW + gap);
                float cy = rowY + (isSelected ? -10f : 0f);

                var slotHolder = new GComponent
                {
                    touchable = false,
                    opaque = false,
                };
                slotHolder.SetSize(dispW, dispH);
                slotHolder.SetXY(cx, cy);

                if (isSelected)
                {
                    var outerGlow = new GGraph { touchable = false };
                    outerGlow.SetXY(-10f, -10f);
                    outerGlow.DrawRoundRect(dispW + 20f, dispH + 20f, new Color(0.86f, 0.30f, 0.96f, 0.34f), new[] { 20f, 20f, 20f, 20f });
                    slotHolder.AddChild(outerGlow);

                    var midGlow = new GGraph { touchable = false };
                    midGlow.SetXY(-5f, -5f);
                    midGlow.DrawRoundRect(dispW + 10f, dispH + 10f, new Color(0.92f, 0.48f, 1f, 0.94f), new[] { 16f, 16f, 16f, 16f });
                    slotHolder.AddChild(midGlow);
                }
                else
                {
                    Color frameCol = isFinalized
                        ? new Color(0.42f, 0.47f, 0.56f, 0.55f)
                        : new Color(0.86f, 0.74f, 0.44f, 0.85f);
                    var frame = new GGraph { touchable = false };
                    frame.SetXY(-3f, -3f);
                    frame.DrawRoundRect(dispW + 6f, dispH + 6f, frameCol, new[] { 14f, 14f, 14f, 14f });
                    slotHolder.AddChild(frame);
                }

                var view = cardViews[i];
                view.touchable = false;
                view.SetPivot(0f, 0f, false);
                view.SetScale(cardScale, cardScale);
                view.SetXY(0f, 0f);
                if (isFinalized && !isSelected)
                {
                    view.alpha = 0.72f;
                }
                slotHolder.AddChild(view);

                if (isSelected)
                {
                    string badgeTxt = entry.Kind == SelectionShowcaseKind.ShopCards ? "★ 已购" : "★ 已选";
                    BuildCardBadgePill(slotHolder, dispW * 0.5f, -16f, badgeTxt,
                        new Color(0.95f, 0.65f, 1f, 1f), new Color(0.46f, 0.10f, 0.62f, 0.96f), isMobile);
                }
                else if (isFinalized)
                {
                    string unpicked = entry.Kind == SelectionShowcaseKind.ShopCards ? "未购" : "未选";
                    BuildCardBadgePill(slotHolder, dispW * 0.5f, -14f, unpicked,
                        new Color(0.50f, 0.56f, 0.66f, 0.75f), new Color(0.09f, 0.12f, 0.18f, 0.86f), isMobile);
                }

                container.AddChild(slotHolder);
            }
        }

        private static UICom_Card CreateNativeCard(SelectionShowcaseEntry entry, int itemId)
        {
            if (itemId <= 0) return null;
            try
            {
                var comCard = UICom_Card.CreateInstance();
                if (comCard == null) return null;
                comCard.touchable = false;
                comCard.opened = true;

                if (entry.Kind == SelectionShowcaseKind.FannyEvent)
                {
                    var evt = itemId.GetEventConfigure();
                    if (evt == null)
                    {
                        comCard.Dispose();
                        return null;
                    }
                    string cardIndex = evt.CardNumb == 0 ? "" : evt.CardNumb.GetLocal(UIStringType.Event);
                    string cardTips = evt.CommentId == 0 ? "" : evt.CommentId.GetLocal(UIStringType.Event);
                    string name = evt.NameID.GetLocal(UIStringType.Event);
                    string desc = evt.DescId.GetLocal(UIStringType.Event);
                    CommonUIManager.RendererCardInRoom(0L, comCard, evt.GetImage(), name, desc, cardIndex, cardTips, 0, evt.CardType);
                    return comCard;
                }
                else
                {
                    var cfg = itemId.GetCardConfigure();
                    if (cfg == null)
                    {
                        comCard.Dispose();
                        return null;
                    }
                    long ownerId = entry.PlayerId;
                    string name = cfg.NameID.GetLocal(UIStringType.Card);
                    string cardIndex = cfg.CardNumb == 0 ? "" : cfg.CardNumb.GetLocal(UIStringType.Card);
                    string cardTips = cfg.CommentId == 0 ? "" : cfg.CommentId.GetLocal(UIStringType.Card);
                    string desc = "";
                    int cost = cfg.Cost;

                    try
                    {
                        var cardLogic = SimpleSingletonProvider<GameLogicManager>.inst.card;
                        if (cardLogic?.cardActions != null && cardLogic.cardActions.TryGetValue(cfg.Id, out var act) && act != null)
                        {
                            desc = act.CardDescription(ownerId, replaceDamage: true);
                            cost = act.GetCostValue(ownerId);
                        }
                    }
                    catch { }

                    if (string.IsNullOrEmpty(desc) && cfg.DescId != 0)
                    {
                        desc = cfg.DescId.GetLocal(UIStringType.Card);
                    }

                    CommonUIManager.RendererCardInRoom(
                        ownerId,
                        comCard,
                        cfg.GetBattlePlayerCardView(ownerId),
                        name,
                        desc,
                        cardIndex,
                        cardTips,
                        cost,
                        cfg.CardType,
                        cfg.CardTargetType);
                    return comCard;
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Renders a single chip in official Battle Token style:
        /// bold yellow title on top, native circular UICom_RelicQuality_Large medallion + UI.TextureLoader icon in center,
        /// and official GRichTextField description below (natively rendering inline &lt;img src='ui://...'/&gt; icons &amp; colored values).
        /// </summary>
        private static GComponent BuildOfficialRelicItem(int relicId, float w, float h, bool selected, bool finalized)
        {
            var item = new GComponent { touchable = false, opaque = false };
            item.SetSize(w, h);

            int quality = GameTextResolver.GetRelicQuality(relicId);
            int rawQualityIndex = quality;
            string hex = MatchEconomyPreferences.GetChipColorHex(quality);
            Color rarityCol = ParseHexColor(hex, new Color(0.35f, 0.72f, 1f, 1f));
            string kw = GameTextResolver.GetRelicKeywordLabel(relicId);

            string title = GameTextResolver.GetRelicName(relicId);
            string desc = "";
            string iconUrl = "";
            try
            {
                var cfg = UIHelper.GetRelicInfoConfigure(relicId);
                if (cfg != null)
                {
                    iconUrl = cfg.Icon ?? "";
                    rawQualityIndex = (int)cfg.RelicQualityType;
                    if (cfg.DescID > 0) desc = cfg.DescID.GetLocal(UIStringType.Relic) ?? "";
                }
            }
            catch { }

            // 1. Bold official yellow title centered above circular medallion
            Color titleCol = new Color(1f, 0.89f, 0.30f, 1f);
            var titleLbl = CreateLabel(title, 23, titleCol, bold: true);
            titleLbl.stroke = 2.4f;
            titleLbl.autoSize = AutoSizeType.Shrink;
            titleLbl.align = AlignType.Center;
            titleLbl.verticalAlign = VertAlignType.Middle;
            titleLbl.SetSize(w - 12f, 34f);
            titleLbl.SetXY(6f, 2f);
            item.AddChild(titleLbl);

            // 2. Official Circular Battle Token medallion (UICom_RelicQuality_Large from Common package)
            float discSize = 162f;
            float discX = (w - discSize) * 0.5f;
            float discY = 40f;

            if (selected)
            {
                var outerAura = new GGraph { touchable = false };
                outerAura.SetXY(discX - 11f, discY - 11f);
                outerAura.DrawEllipse(discSize + 22f, discSize + 22f, new Color(0.86f, 0.30f, 0.96f, 0.38f));
                item.AddChild(outerAura);

                var innerRing = new GGraph { touchable = false };
                innerRing.SetXY(discX - 5f, discY - 5f);
                innerRing.DrawEllipse(discSize + 10f, discSize + 10f, new Color(0.95f, 0.54f, 1f, 0.96f));
                item.AddChild(innerRing);
            }

            bool usedNativeFrame = false;
            try
            {
                var nativeFrame = UICom_RelicQuality_Large.CreateInstance();
                if (nativeFrame != null)
                {
                    nativeFrame.touchable = false;
                    if (nativeFrame.qualityType != null)
                    {
                        int qIdx = Mathf.Clamp(rawQualityIndex, 0, Math.Max(0, nativeFrame.qualityType.pageCount - 1));
                        nativeFrame.qualityType.selectedIndex = qIdx;
                    }
                    float fw = nativeFrame.width > 10f ? nativeFrame.width : discSize;
                    float fh = nativeFrame.height > 10f ? nativeFrame.height : discSize;
                    nativeFrame.SetPivot(0f, 0f, false);
                    nativeFrame.SetScale(discSize / fw, discSize / fh);
                    nativeFrame.SetXY(discX, discY);
                    item.AddChild(nativeFrame);
                    usedNativeFrame = true;
                }
            }
            catch { }

            if (!usedNativeFrame)
            {
                var fallbackOuter = new GGraph { touchable = false };
                fallbackOuter.SetXY(discX, discY);
                fallbackOuter.DrawEllipse(discSize, discSize, rarityCol);
                item.AddChild(fallbackOuter);

                var fallbackInner = new GGraph { touchable = false };
                fallbackInner.SetXY(discX + 16f, discY + 16f);
                fallbackInner.DrawEllipse(discSize - 32f, discSize - 32f, new Color(0.05f, 0.06f, 0.10f, 0.96f));
                item.AddChild(fallbackInner);
            }

            if (!string.IsNullOrEmpty(iconUrl))
            {
                float iconSz = 104f;
                GLoader loader = new global::UI.TextureLoader
                {
                    touchable = false,
                    autoSize = false,
                    fill = FillType.Scale,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle,
                };
                loader.SetXY(discX + (discSize - iconSz) * 0.5f, discY + (discSize - iconSz) * 0.5f);
                loader.SetSize(iconSz, iconSz);
                item.AddChild(loader);
                loader.url = iconUrl;
            }

            // Compact keyword badge hugging top-right rim of the circular medallion
            if (!string.IsNullOrEmpty(kw))
            {
                float kwW = 54f;
                float kwH = 22f;
                float kwX = discX + discSize - 42f;
                float kwY = discY + 2f;
                AddBorderedRoundRect(item, kwX, kwY, kwW, kwH, 1.3f,
                    new Color(0.98f, 0.82f, 0.36f, 0.90f), new Color(0.18f, 0.12f, 0.04f, 0.94f), 11f);
                var kwTxt = CreateLabel(kw, 12, new Color(1f, 0.90f, 0.52f), bold: true);
                kwTxt.autoSize = AutoSizeType.None;
                kwTxt.align = AlignType.Center;
                kwTxt.verticalAlign = VertAlignType.Middle;
                kwTxt.SetSize(kwW, kwH);
                kwTxt.SetXY(kwX, kwY);
                item.AddChild(kwTxt);
            }

            // Picked / unpicked badge tucked neatly at the bottom rim of the medallion
            if (selected)
            {
                BuildCardBadgePill(item, w * 0.5f, discY + discSize - 22f, "★ 已选",
                    new Color(0.96f, 0.68f, 1f, 1f), new Color(0.46f, 0.10f, 0.62f, 0.96f), false);
            }
            else if (finalized)
            {
                BuildCardBadgePill(item, w * 0.5f, discY + discSize - 20f, "未选",
                    new Color(0.55f, 0.62f, 0.72f, 0.78f), new Color(0.08f, 0.11f, 0.16f, 0.90f), false);
            }

            // 3. Official GRichTextField description below medallion (supports inline <img src='ui://...'/> + UBB color tags!)
            var descLbl = new GRichTextField
            {
                touchable = false,
                UBBEnabled = true,
                singleLine = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Top,
                stroke = 2.0f,
                strokeColor = new Color(0.02f, 0.03f, 0.06f, 0.98f),
            };
            var dtf = descLbl.textFormat;
            dtf.size = 16;
            dtf.bold = true;
            dtf.color = new Color(0.96f, 0.98f, 1f, 1f);
            dtf.lineSpacing = 3;
            descLbl.textFormat = dtf;
            descLbl.SetSize(w - 14f, h - (discY + discSize + 10f));
            descLbl.SetXY(7f, discY + discSize + 8f);
            descLbl.text = string.IsNullOrEmpty(desc) ? "暂无描述" : desc;
            item.AddChild(descLbl);

            if (finalized && !selected) item.alpha = 0.58f;
            return item;
        }

        private static GComponent BuildFallbackCardView(SelectionShowcaseEntry entry, int itemId, float w, float h)
        {
            var card = new GComponent { touchable = false };
            card.SetSize(w, h);
            AddBorderedRoundRect(card, 0f, 0f, w, h, 2f, new Color(0.55f, 0.65f, 0.82f), new Color(0.08f, 0.10f, 0.16f, 0.95f), 12f);
            string title = entry.Kind == SelectionShowcaseKind.FannyEvent
                ? GameTextResolver.GetEventName(itemId)
                : GameTextResolver.GetCardName(itemId);
            var lbl = CreateLabel(title, 18, Color.white, bold: true);
            lbl.autoSize = AutoSizeType.None;
            lbl.align = AlignType.Center;
            lbl.verticalAlign = VertAlignType.Middle;
            lbl.SetSize(w - 24f, h - 24f);
            lbl.SetXY(12f, 12f);
            card.AddChild(lbl);
            return card;
        }

        private static string ResolveHeaderAccentHex(SelectionShowcaseKind kind)
        {
            switch (kind)
            {
                case SelectionShowcaseKind.EmmaSkillCard:
                case SelectionShowcaseKind.RewardCard:
                    return "#F472B6";
                case SelectionShowcaseKind.FannyEvent:
                    return "#A78BFA";
                case SelectionShowcaseKind.ShopCards:
                    return "#34D399";
                case SelectionShowcaseKind.RelicChoices:
                    return "#FBBF24";
                default:
                    return "#38BDF8";
            }
        }

        private static string BuildHeaderUbb(SelectionShowcaseEntry entry)
        {
            var sb = new StringBuilder(160);
            if (entry.SeatIndex > 0)
            {
                sb.Append($"[color=#FDE047][b]{MatchEconomyPreferences.FormatSeatFloor(entry.SeatIndex)}[/b][/color]");
            }
            sb.Append($"[b]{EscapeUbb(entry.PlayerName)}[/b]");
            if (!string.IsNullOrEmpty(entry.HeroName))
            {
                sb.Append($"[color=#CBD5E1]（{EscapeUbb(entry.HeroName)}）[/color]");
            }
            sb.Append("  ·  ");

            string accentHex = ResolveHeaderAccentHex(entry.Kind);
            sb.Append($"[color={accentHex}][b]{EscapeUbb(entry.SourceLabel)}[/b][/color]");

            if (entry.Kind == SelectionShowcaseKind.EmmaSkillCard && !string.IsNullOrEmpty(entry.TargetPlayerName))
            {
                sb.Append($" [color=#94A3B8]→[/color] [color=#FDE68A]给 {EscapeUbb(entry.TargetPlayerName)}[/color]");
            }
            else if (entry.Kind == SelectionShowcaseKind.RelicChoices && entry.RerollCount > 0)
            {
                sb.Append($" [color=#94A3B8]· 第 {entry.RerollCount + 1} 轮候选[/color]");
            }
            else if (entry.Kind == SelectionShowcaseKind.ShopCards)
            {
                if (entry.UnitPrice > 0) sb.Append($" [color=#FDE68A]· {entry.UnitPrice}星币/张[/color]");
                if (entry.FreeCardCount > 0) sb.Append($" [color=#6EE7B7]· 免费{entry.FreeCardCount}张[/color]");
                if (!string.IsNullOrEmpty(entry.AssistPlayerName)) sb.Append($" [color=#93C5FD]· 给 {EscapeUbb(entry.AssistPlayerName)} 转账[/color]");
            }

            sb.Append("  |  ");
            if (entry.IsPending)
            {
                if (entry.Kind == SelectionShowcaseKind.ShopCards && entry.SelectedCount > 0)
                    sb.Append($"[color=#6EE7B7][b]已购 {entry.SelectedCount} 张 · 选购中…[/b][/color]");
                else
                    sb.Append("[color=#FDE047][b]选择中…[/b][/color]");
            }
            else
            {
                if (entry.Kind == SelectionShowcaseKind.ShopCards)
                {
                    if (entry.SelectedCount > 0)
                        sb.Append($"[color=#6EE7B7][b]共购 {entry.SelectedCount} 张[/b][/color]");
                    else if (!string.IsNullOrEmpty(entry.AssistPlayerName))
                        sb.Append($"[color=#93C5FD][b]已给 {EscapeUbb(entry.AssistPlayerName)} 转账[/b][/color]");
                    else
                        sb.Append("[color=#94A3B8]未购牌离开[/color]");
                }
                else if (entry.SelectedCount > 0)
                    sb.Append("[color=#E879F9][b]已选定[/b][/color]");
                else
                    sb.Append("[color=#94A3B8]已跳过[/color]");
            }
            return sb.ToString();
        }

        private void BuildHeaderPill(SelectionShowcaseEntry entry, float centerX, float bottomY, bool isMobile)
        {
            string accentHex = ResolveHeaderAccentHex(entry.Kind);
            int fontSize = isMobile ? 17 : 15;
            var txt = CreateLabel(BuildHeaderUbb(entry), fontSize, Color.white, bold: false, ubb: true);
            txt.autoSize = AutoSizeType.Both;
            float pw = Mathf.Clamp(txt.width + 32f, 240f, _layer.width - 32f);
            float ph = Mathf.Max(isMobile ? 36f : 32f, txt.height + 12f);
            float px = Mathf.Clamp(centerX - pw * 0.5f, 16f, Math.Max(16f, _layer.width - pw - 16f));
            float py = Math.Max(10f, bottomY - ph);

            Color borderCol = ParseHexColor(accentHex, Color.cyan);
            AddBorderedRoundRect(_layer, px, py, pw, ph, 1.5f,
                new Color(borderCol.r, borderCol.g, borderCol.b, 0.78f),
                new Color(0.05f, 0.08f, 0.14f, 0.90f), ph * 0.5f);

            txt.SetXY(px + (pw - txt.width) * 0.5f, py + (ph - txt.height) * 0.5f);
            _layer.AddChild(txt);
        }

        private static void BuildCardBadgePill(GComponent parent, float centerX, float y, string label, Color borderCol, Color fillCol, bool isMobile)
        {
            int fontSize = isMobile ? 15 : 13;
            var txt = CreateLabel(label, fontSize, Color.white, bold: true);
            txt.autoSize = AutoSizeType.Both;
            float pw = Math.Max(64f, txt.width + 22f);
            float ph = isMobile ? 28f : 24f;
            float px = centerX - pw * 0.5f;

            AddBorderedRoundRect(parent, px, y, pw, ph, 1.5f, borderCol, fillCol, ph * 0.5f);
            txt.SetXY(px + (pw - txt.width) * 0.5f, y + (ph - txt.height) * 0.5f);
            parent.AddChild(txt);
        }

        private void BuildDismissButton(List<SelectionShowcaseEntry> entries, List<long> shownIds, float centerX, float topY, double realNow, bool isMobile)
        {
            ComputeGroupStatus(entries, out bool anyPending, out double maxFinishTs);
            string label = "点我关闭";
            if (!anyPending && _autoHide)
            {
                int remain = Math.Max(1, (int)Math.Ceiling(SelectionShowcaseStore.DefaultAutoHideSeconds - (realNow - maxFinishTs)));
                _lastCountdownSec = remain;
                label = $"点我关闭 ({remain}s)";
            }

            int fontSize = isMobile ? 26 : 24;
            var txt = CreateLabel(label, fontSize, Color.white, bold: true);
            txt.stroke = 2.4f;
            txt.strokeColor = new Color(0.03f, 0.04f, 0.08f, 0.98f);
            txt.autoSize = AutoSizeType.Both;
            _closeText = txt;

            float btnW = Math.Max(isMobile ? 190f : 170f, txt.width + 44f);
            float btnH = isMobile ? 48f : 42f;
            float btnX = Mathf.Clamp(centerX - btnW * 0.5f, 16f, Math.Max(16f, _layer.width - btnW - 16f));
            float btnY = Mathf.Clamp(topY, 40f, Math.Max(40f, _layer.height - btnH - 24f));

            var btn = new GComponent
            {
                touchable = true,
                opaque = true,
            };
            btn.SetSize(btnW, btnH);
            btn.SetXY(btnX, btnY);

            AddBorderedRoundRect(btn, 0f, 0f, btnW, btnH, 1.5f,
                new Color(1f, 1f, 1f, 0.42f), new Color(0.05f, 0.08f, 0.14f, 0.72f), btnH * 0.5f);

            txt.autoSize = AutoSizeType.None;
            txt.align = AlignType.Center;
            txt.verticalAlign = VertAlignType.Middle;
            txt.SetSize(btnW, btnH);
            txt.SetXY(0f, 0f);
            btn.AddChild(txt);

            var capturedIds = new List<long>(shownIds);
            btn.onClick.Set((EventCallback0)delegate
            {
                MatchProtocolObserver.Showcase.DismissMany(capturedIds);
                InvalidateView();
                HideLayer();
            });

            _layer.AddChild(btn);
        }

        private static void AddBorderedRoundRect(GComponent parent, float x, float y, float w, float h, float border, Color borderColor, Color fillColor, float radius)
        {
            float r = Mathf.Min(radius, Mathf.Min(w, h) * 0.5f);
            var outer = new GGraph { touchable = false };
            outer.SetXY(x, y);
            outer.DrawRoundRect(w, h, borderColor, new[] { r, r, r, r });
            parent.AddChild(outer);

            float iw = w - border * 2f;
            float ih = h - border * 2f;
            if (iw > 1f && ih > 1f)
            {
                float ir = Mathf.Max(0f, r - border);
                var inner = new GGraph { touchable = false };
                inner.SetXY(x + border, y + border);
                inner.DrawRoundRect(iw, ih, fillColor, new[] { ir, ir, ir, ir });
                parent.AddChild(inner);
            }
        }

        private static GTextField CreateLabel(string text, int size, Color color, bool bold, bool ubb = false)
        {
            var field = new GTextField
            {
                touchable = false,
                UBBEnabled = ubb,
                stroke = 1.4f,
                strokeColor = new Color(0.03f, 0.05f, 0.09f, 0.96f),
            };
            var tf = field.textFormat;
            tf.size = size;
            tf.bold = bold;
            tf.color = color;
            field.textFormat = tf;
            field.text = text ?? "";
            return field;
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return fallback;
            try
            {
                int r = Convert.ToInt32(s.Substring(0, 2), 16);
                int g = Convert.ToInt32(s.Substring(2, 2), 16);
                int b = Convert.ToInt32(s.Substring(4, 2), 16);
                return new Color(r / 255f, g / 255f, b / 255f, 1f);
            }
            catch
            {
                return fallback;
            }
        }

        private static string EscapeUbb(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Replace("[", "［").Replace("]", "］");
        }

        private void HideLayer()
        {
            if (_layer != null && !_layer.isDisposed)
            {
                _layer.visible = false;
            }
            _renderedSig = "";
            _renderedVersion = -1;
            _lastCountdownSec = -1;
        }

        private void DisposeLayer()
        {
            if (_layer != null && !_layer.isDisposed) _layer.Dispose();
            _layer = null;
            _closeText = null;
            _renderedSig = "";
            _renderedVersion = -1;
        }

        private void OnDestroy()
        {
            DisposeLayer();
            if (_instance == this) _instance = null;
        }
    }
}
