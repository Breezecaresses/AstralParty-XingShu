using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Dedicated floating window for Chip / Relic Choices (筹码选择),
    /// rendering every chip in its official rarity color (customizable in Settings).
    /// </summary>
    internal sealed class MatchChipPanel : MatchEconomyWindowBase
    {
        private static readonly Color GoldAccent = new Color(0.96f, 0.78f, 0.35f, 1f);
        private static MatchChipPanel _instance;

        protected override string RootObjectName => "XINGSHU_MatchChipPanel";
        protected override int CanvasSortingOrder => 30022;
        protected override string WindowTitle => "筹码选择";
        protected override string FooterHint => "筹码按品质着色（可在设置中自定义颜色与显示）· 拖动标题栏移动";
        protected override string Mode0Title => "总览 · 持有筹码";
        protected override string Mode1Title => "回合记录 · 筹码三选一";
        protected override Color AccentColor => GoldAccent;
        protected override string VisibleConfigKey => XingShuConfigKeys.MatchChipPanelVisible;
        protected override bool VisibleDefault => XingShuConfigKeys.MatchChipPanelVisibleDefault;
        protected override string PosXConfigKey => XingShuConfigKeys.MatchChipPanelX;
        protected override float DefaultPosX => Mobile ? 44f : XingShuConfigKeys.MatchChipPanelXDefault;
        protected override string PosYConfigKey => XingShuConfigKeys.MatchChipPanelY;
        protected override float DefaultPosY => Mobile ? 148f : XingShuConfigKeys.MatchChipPanelYDefault;
        protected override string ScaleConfigKey => XingShuConfigKeys.MatchChipPanelScale;
        protected override float DefaultScale => XingShuConfigKeys.MatchChipPanelScaleDefault;
        protected override string LockedConfigKey => XingShuConfigKeys.MatchChipPanelLocked;
        protected override bool DefaultLocked => XingShuConfigKeys.MatchChipPanelLockedDefault;
        protected override bool FeatureOn => MatchEconomyPreferences.ChipTrackerEnabled;

        internal static bool IsVisible => _instance != null
            ? _instance.InstanceVisible
            : XingShuConfigService.GetBool(XingShuConfigKeys.MatchChipPanelVisible, XingShuConfigKeys.MatchChipPanelVisibleDefault);

        internal static float Scale => _instance != null
            ? _instance.InstanceScale
            : Mathf.Clamp(XingShuConfigService.GetFloat(XingShuConfigKeys.MatchChipPanelScale, XingShuConfigKeys.MatchChipPanelScaleDefault),
                XingShuConfigKeys.MatchChipPanelScaleMin, XingShuConfigKeys.MatchChipPanelScaleMax);

        internal static bool Locked => _instance != null
            ? _instance.InstanceLocked
            : XingShuConfigService.GetBool(XingShuConfigKeys.MatchChipPanelLocked, XingShuConfigKeys.MatchChipPanelLockedDefault);

        // The upper left corner, in pixels of the screen.
        internal static float X => _instance != null
            ? _instance.InstanceX
            : XingShuConfigService.GetFloat(XingShuConfigKeys.MatchChipPanelX, XingShuMobileUIHelper.IsMobile ? 44f : XingShuConfigKeys.MatchChipPanelXDefault);

        internal static float Y => _instance != null
            ? _instance.InstanceY
            : XingShuConfigService.GetFloat(XingShuConfigKeys.MatchChipPanelY, XingShuMobileUIHelper.IsMobile ? 148f : XingShuConfigKeys.MatchChipPanelYDefault);

        internal static void SetPosition(float x, float y)
        {
            if (_instance != null)
            {
                _instance.SetPositionNow(x, y);
                // The window keeps itself inside of the screen.
                x = _instance.InstanceX;
                y = _instance.InstanceY;
            }
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchChipPanelX, x);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchChipPanelY, y);
            XingShuConfigService.Save();
        }

        internal static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(MatchChipPanel))) return;
            if (host == null) return;
            MatchProtocolObserver.EnsureInstalled(host);
            SelectionShowcaseOverlay.Install(host);
            if (_instance == null)
            {
                _instance = host.GetComponent<MatchChipPanel>() ?? host.AddComponent<MatchChipPanel>();
            }
            try
            {
                AssistBall.RegisterAction(
                    "XingShu.MatchChip",
                    "筹码选择",
                    Toggle,
                    33,
                    "独立浮窗：筹码按蓝/紫/金品质着色展示、三选一与刷新跳过记录",
                    "筹码",
                    () => MatchEconomyPreferences.ChipTrackerEnabled && IsVisible);
            }
            catch { }
        }

        internal static void Toggle()
        {
            bool show = !(MatchEconomyPreferences.ChipTrackerEnabled && IsVisible);
            if (show && !MatchEconomyPreferences.ChipTrackerEnabled) MatchEconomyPreferences.ChipTrackerEnabled = true;
            SetVisible(show);
        }

        internal static void SetVisible(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MatchChipPanelVisible, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance.ApplyUserVisibility(value);
        }

        internal static void RefreshAppearance()
        {
            if (_instance != null) _instance.RefreshAppearanceNow();
        }

        internal static void SetScale(float value)
        {
            float clamped = Mathf.Clamp(value, XingShuConfigKeys.MatchChipPanelScaleMin, XingShuConfigKeys.MatchChipPanelScaleMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchChipPanelScale, clamped,
                XingShuConfigKeys.MatchChipPanelScaleMin, XingShuConfigKeys.MatchChipPanelScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) _instance.SetScaleNow(clamped);
        }

        internal static void SetLocked(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MatchChipPanelLocked, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance.SetLockedNow(value);
        }

        internal static void ResetPosition()
        {
            float defX = XingShuMobileUIHelper.IsMobile ? 44f : XingShuConfigKeys.MatchChipPanelXDefault;
            float defY = XingShuMobileUIHelper.IsMobile ? 148f : XingShuConfigKeys.MatchChipPanelYDefault;
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchChipPanelX, defX);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchChipPanelY, defY);
            XingShuConfigService.Save();
            if (_instance != null) _instance.ResetPositionNow();
        }

        internal static void ResetLayout()
        {
            float defX = XingShuMobileUIHelper.IsMobile ? 44f : XingShuConfigKeys.MatchChipPanelXDefault;
            float defY = XingShuMobileUIHelper.IsMobile ? 148f : XingShuConfigKeys.MatchChipPanelYDefault;
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchChipPanelX, defX);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchChipPanelY, defY);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchChipPanelScale, XingShuConfigKeys.MatchChipPanelScaleDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.MatchChipPanelLocked, XingShuConfigKeys.MatchChipPanelLockedDefault);
            XingShuConfigService.Save();
            if (_instance != null) _instance.ResetLayoutNow();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            InitState();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (_instance == this) _instance = null;
        }

        protected override void OnCloseClicked() => SetVisible(false);
        protected override void OnSettingsClicked() => XingShuRuntime.UI.XingShuUICenter.OpenChipTrackerPage();

        protected override void RenderDomainRows(MatchEconomyLedger ledger, List<PlayerEconomySnapshot> snapshots, ref int usedRows)
        {
            bool sortOverview = MatchEconomyPreferences.ChipSortByQuality;
            bool showUnchosen = MatchEconomyPreferences.ChipShowUnchosen;
            bool showReroll = MatchEconomyPreferences.ChipShowReroll;

            if (_modeIndex == 0)
            {
                // Mode 0: Owned Chips Overview (live active grouped reroll sessions + quality-colored owned chips)
                for (int i = 0; i < snapshots.Count; i++)
                {
                    var s = snapshots[i];
                    if (_filterPlayerId > 0 && s.PlayerId != _filterPlayerId) continue;
                    if (s.ActiveRelicChoice != null && (s.ActiveRelicChoice.IsPending || s.ActiveRelicChoice.AwaitingRerollOffer))
                    {
                        BindRow(ref usedRows, ActiveEventBg, FormatRelicSessionCard(s.ActiveRelicChoice, showUnchosen: true, showReroll: showReroll));
                    }
                }

                if (snapshots.Count == 0)
                {
                    BindRow(ref usedRows, CardBgOdd,
                        "<b>等待筹码事件</b>\n玩家获得筹码或触发三选一后，将按筹码品质颜色实时汇总展示。");
                    return;
                }

                for (int i = 0; i < snapshots.Count; i++)
                {
                    var s = snapshots[i];
                    if (_filterPlayerId > 0 && s.PlayerId != _filterPlayerId) continue;
                    string qualitySummary = MatchEconomyPreferences.FormatChipQualityCounts(s.OwnedRelicIds, GameTextResolver.GetRelicQuality);
                    string summarySegment = !string.IsNullOrEmpty(qualitySummary) ? $"  {qualitySummary}" : "";
                    string ownedText = s.OwnedRelicIds.Count > 0
                        ? FormatChips(s.OwnedRelicIds, sortByQuality: sortOverview)
                        : $"<color={MatchEconomyPreferences.MutedHex}>暂无筹码</color>";
                    BindRow(ref usedRows, (i % 2 == 0) ? CardBgEven : CardBgOdd,
                        $"<color={MatchEconomyPreferences.HeaderGoldHex}><b>{FormatSeatPlayerHero(s.SeatIndex, s.PlayerName, s.HeroName)}</b></color>{summarySegment}  " +
                        $"<color={MatchEconomyPreferences.MutedHex}>选 {s.TotalChosenRelics} · 弃 {s.TotalSkippedRelics}</color>\n" +
                        $"<color={MatchEconomyPreferences.LabelHex}>持有筹码 ({s.OwnedRelicIds.Count}):</color> {ownedText}");
                }
            }
            else
            {
                // Mode 1: Chronological Chip Choice Timeline (grouped reroll history per selection session)
                var entries = ledger.GetFilteredHistory(_filterPlayerId, 2, newestFirst: true);
                int shown = 0;
                int limit = Math.Min(entries.Count, 80);
                for (int i = 0; i < limit; i++)
                {
                    var r = entries[i].RelicChoice;
                    if (r == null) continue;
                    bool isAbandonedOrSkipped = !r.IsShopBuy && !r.IsPending && !r.AwaitingRerollOffer && r.ChosenRelicId <= 0;
                    if (!showReroll && isAbandonedOrSkipped) continue;

                    Color bgColor = (r.IsPending || r.AwaitingRerollOffer)
                        ? ActiveEventBg
                        : ((shown % 2 == 0) ? CardBgEven : CardBgOdd);
                    BindRow(ref usedRows, bgColor, FormatRelicSessionCard(r, showUnchosen, showReroll));
                    shown++;
                }

                if (shown == 0)
                {
                    BindRow(ref usedRows, CardBgOdd,
                        !showReroll && entries.Count > 0
                            ? "<b>当前无已选筹码记录</b>\n已隐藏刷新/跳过记录，可在设置中重新开启。"
                            : "<b>暂无筹码记录</b>\n玩家触发筹码三选一或购买筹码后，将在此按品质颜色逐回合记录。");
                }
            }
        }

        private static string FormatRelicSessionCard(RelicChoiceRecord r, bool showUnchosen, bool showReroll)
        {
            string cGold = MatchEconomyPreferences.HeaderGoldHex;
            string cEm = MatchEconomyPreferences.HeaderEmeraldHex;
            string cMuted = MatchEconomyPreferences.MutedHex;
            string cLabel = MatchEconomyPreferences.LabelHex;
            string cInfo = MatchEconomyPreferences.InfoHex;
            string title = $"<color={cGold}><b>{FormatSeatPlayerHero(r.SeatIndex, r.PlayerName, r.HeroName)}</b></color>";
            if (r.IsShopBuy)
            {
                return $"{title}  <color={cMuted}>第{r.Round}回合 · 筹码商店</color>\n" +
                       $"<color={cEm}><b>✓ 商店购入:</b></color> {FormatChip(r.ChosenRelicId)}";
            }

            int rerollCount = r.RerollHistory != null ? r.RerollHistory.Count : 0;
            string roundMeta = rerollCount > 0
                ? $"第{r.Round}回合 · 刷新{rerollCount}次"
                : $"第{r.Round}回合";

            var sb = new System.Text.StringBuilder(256);
            sb.Append(title).Append($"  <color={cMuted}>").Append(roundMeta).Append("</color>");

            bool hasHistoryRows = showReroll && rerollCount > 0;
            bool hasCurrentOffer = r.OfferedRelicIds != null && r.OfferedRelicIds.Length > 0;
            bool showCurrentOffer = hasCurrentOffer && (showUnchosen || r.IsPending);

            if (hasHistoryRows || showCurrentOffer || r.AwaitingRerollOffer)
            {
                sb.Append($"\n<color={cLabel}>筹码候选历史:</color>");
                if (hasHistoryRows)
                {
                    for (int k = 0; k < rerollCount; k++)
                    {
                        sb.Append($"\n  <color={cLabel}>第 ").Append(k + 1).Append(" 次:</color> ")
                          .Append(FormatChips(r.RerollHistory[k], sortByQuality: false));
                    }
                }
                if (showCurrentOffer)
                {
                    string rowLabel = r.IsPending
                        ? "当前轮候选:"
                        : (r.ChosenRelicId > 0 ? "最终轮候选:" : "本轮候选:");
                    sb.Append($"\n  <color={cLabel}>").Append(rowLabel).Append("</color> ")
                      .Append(FormatChipOffer(r.OfferedRelicIds, r.ChosenRelicId));
                }
                else if (r.AwaitingRerollOffer)
                {
                    sb.Append($"\n  <color={cInfo}>正在刷新下一轮候选...</color>");
                }
            }

            if (r.ChosenRelicId > 0)
            {
                sb.Append($"\n<color={cGold}><b>✓ 最终选定:</b></color> ").Append(FormatChip(r.ChosenRelicId));
            }
            else if (r.IsPending || r.AwaitingRerollOffer)
            {
                sb.Append($"\n<color={cInfo}><b>● 正在三选一...</b></color>");
            }
            else
            {
                sb.Append($"\n<color={cMuted}>— 未选择 / 已跳过</color>");
            }

            return sb.ToString();
        }

        private static string FormatChip(int relicId)
        {
            return MatchEconomyPreferences.FormatChipRichText(
                relicId,
                GameTextResolver.GetRelicName,
                GameTextResolver.GetRelicQuality,
                GameTextResolver.GetRelicKeywordLabel);
        }

        private static string FormatChipOffer(IList<int> offeredIds, int chosenRelicId)
        {
            return MatchEconomyPreferences.FormatChipOfferLine(
                offeredIds,
                chosenRelicId,
                GameTextResolver.GetRelicName,
                GameTextResolver.GetRelicQuality,
                GameTextResolver.GetRelicKeywordLabel);
        }

        private static string FormatChips(IList<int> ids, bool sortByQuality)
        {
            return MatchEconomyPreferences.FormatChipListRichText(
                ids,
                sortByQuality,
                GameTextResolver.GetRelicName,
                GameTextResolver.GetRelicQuality,
                GameTextResolver.GetRelicKeywordLabel);
        }
    }
}
