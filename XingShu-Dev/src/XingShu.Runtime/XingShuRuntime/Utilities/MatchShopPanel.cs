using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Dedicated floating window for Shop Offers & Card Purchases (商店购牌).
    /// </summary>
    internal sealed class MatchShopPanel : MatchEconomyWindowBase
    {
        private static readonly Color EmeraldAccent = new Color(0.24f, 0.84f, 0.62f, 1f);
        private static MatchShopPanel _instance;

        protected override string RootObjectName => "XINGSHU_MatchShopPanel";
        protected override int CanvasSortingOrder => 30021;
        protected override string WindowTitle => "商店购牌";
        protected override string FooterHint => "商店购牌实时同步 · 卡牌按类型着色 · 拖动标题栏移动";
        protected override string Mode0Title => "总览 · 玩家购牌";
        protected override string Mode1Title => "回合记录 · 商店流水";
        protected override Color AccentColor => EmeraldAccent;
        protected override string VisibleConfigKey => XingShuConfigKeys.MatchShopPanelVisible;
        protected override bool VisibleDefault => XingShuConfigKeys.MatchShopPanelVisibleDefault;
        protected override string PosXConfigKey => XingShuConfigKeys.MatchShopPanelX;
        protected override float DefaultPosX => XingShuConfigKeys.MatchShopPanelXDefault;
        protected override string PosYConfigKey => XingShuConfigKeys.MatchShopPanelY;
        protected override float DefaultPosY => XingShuConfigKeys.MatchShopPanelYDefault;
        protected override string ScaleConfigKey => XingShuConfigKeys.MatchShopPanelScale;
        protected override float DefaultScale => XingShuConfigKeys.MatchShopPanelScaleDefault;
        protected override string LockedConfigKey => XingShuConfigKeys.MatchShopPanelLocked;
        protected override bool DefaultLocked => XingShuConfigKeys.MatchShopPanelLockedDefault;
        protected override bool FeatureOn => MatchEconomyPreferences.ShopTrackerEnabled;

        internal static bool IsVisible => _instance != null
            ? _instance.InstanceVisible
            : XingShuConfigService.GetBool(XingShuConfigKeys.MatchShopPanelVisible, XingShuConfigKeys.MatchShopPanelVisibleDefault);

        internal static float Scale => _instance != null
            ? _instance.InstanceScale
            : Mathf.Clamp(XingShuConfigService.GetFloat(XingShuConfigKeys.MatchShopPanelScale, XingShuConfigKeys.MatchShopPanelScaleDefault),
                XingShuConfigKeys.MatchShopPanelScaleMin, XingShuConfigKeys.MatchShopPanelScaleMax);

        internal static bool Locked => _instance != null
            ? _instance.InstanceLocked
            : XingShuConfigService.GetBool(XingShuConfigKeys.MatchShopPanelLocked, XingShuConfigKeys.MatchShopPanelLockedDefault);

        // The upper left corner, in pixels of the screen.
        internal static float X => _instance != null
            ? _instance.InstanceX
            : XingShuConfigService.GetFloat(XingShuConfigKeys.MatchShopPanelX, XingShuConfigKeys.MatchShopPanelXDefault);

        internal static float Y => _instance != null
            ? _instance.InstanceY
            : XingShuConfigService.GetFloat(XingShuConfigKeys.MatchShopPanelY, XingShuConfigKeys.MatchShopPanelYDefault);

        internal static void SetPosition(float x, float y)
        {
            if (_instance != null)
            {
                _instance.SetPositionNow(x, y);
                // The window keeps itself inside of the screen.
                x = _instance.InstanceX;
                y = _instance.InstanceY;
            }
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchShopPanelX, x);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchShopPanelY, y);
            XingShuConfigService.Save();
        }

        internal static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(MatchShopPanel))) return;
            if (host == null) return;
            MatchProtocolObserver.EnsureInstalled(host);
            SelectionShowcaseOverlay.Install(host);
            if (_instance == null)
            {
                _instance = host.GetComponent<MatchShopPanel>() ?? host.AddComponent<MatchShopPanel>();
            }
            try
            {
                AssistBall.RegisterAction(
                    "XingShu.MatchShop",
                    "商店购牌",
                    Toggle,
                    32,
                    "独立浮窗：玩家商店购牌总览、已购/未购货架与回合流水",
                    "购牌",
                    () => MatchEconomyPreferences.ShopTrackerEnabled && IsVisible);
            }
            catch { }
        }

        internal static void Toggle()
        {
            bool show = !(MatchEconomyPreferences.ShopTrackerEnabled && IsVisible);
            if (show && !MatchEconomyPreferences.ShopTrackerEnabled) MatchEconomyPreferences.ShopTrackerEnabled = true;
            SetVisible(show);
        }

        internal static void SetVisible(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MatchShopPanelVisible, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance.ApplyUserVisibility(value);
        }

        internal static void RefreshAppearance()
        {
            if (_instance != null) _instance.RefreshAppearanceNow();
        }

        internal static void SetScale(float value)
        {
            float clamped = Mathf.Clamp(value, XingShuConfigKeys.MatchShopPanelScaleMin, XingShuConfigKeys.MatchShopPanelScaleMax);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchShopPanelScale, clamped,
                XingShuConfigKeys.MatchShopPanelScaleMin, XingShuConfigKeys.MatchShopPanelScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) _instance.SetScaleNow(clamped);
        }

        internal static void SetLocked(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.MatchShopPanelLocked, value);
            XingShuConfigService.Save();
            if (_instance != null) _instance.SetLockedNow(value);
        }

        internal static void ResetPosition()
        {
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchShopPanelX, XingShuConfigKeys.MatchShopPanelXDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchShopPanelY, XingShuConfigKeys.MatchShopPanelYDefault);
            XingShuConfigService.Save();
            if (_instance != null) _instance.ResetPositionNow();
        }

        internal static void ResetLayout()
        {
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchShopPanelX, XingShuConfigKeys.MatchShopPanelXDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchShopPanelY, XingShuConfigKeys.MatchShopPanelYDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.MatchShopPanelScale, XingShuConfigKeys.MatchShopPanelScaleDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.MatchShopPanelLocked, XingShuConfigKeys.MatchShopPanelLockedDefault);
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
        protected override void OnSettingsClicked() => XingShuRuntime.UI.XingShuUICenter.OpenShopTrackerPage();

        protected override void RenderDomainRows(MatchEconomyLedger ledger, List<PlayerEconomySnapshot> snapshots, ref int usedRows)
        {
            bool showUnbought = MatchEconomyPreferences.ShopShowUnboughtShelf;
            bool aggregateOverview = MatchEconomyPreferences.ShopAggregateCards;
            bool hideEmpty = MatchEconomyPreferences.ShopHideEmptyVisits;

            if (_modeIndex == 0)
            {
                // Mode 0: Shop Overview (live active shops + per-player aggregated purchases)
                for (int i = 0; i < snapshots.Count; i++)
                {
                    var s = snapshots[i];
                    if (_filterPlayerId > 0 && s.PlayerId != _filterPlayerId) continue;
                    if (s.ActiveShopVisit != null && s.ActiveShopVisit.IsActive)
                    {
                        BindRow(ref usedRows, ActiveEventBg, FormatShopVisitCard(s.ActiveShopVisit, showUnbought: true));
                    }
                }

                if (snapshots.Count == 0)
                {
                    BindRow(ref usedRows, CardBgOdd,
                        "<b>等待商店购牌事件</b>\n玩家进入 PVE/PVP 商店或流浪商人后，将在此按玩家汇总已购卡牌与货架信息。");
                    return;
                }

                for (int i = 0; i < snapshots.Count; i++)
                {
                    var s = snapshots[i];
                    if (_filterPlayerId > 0 && s.PlayerId != _filterPlayerId) continue;
                    string boughtText = s.BoughtCardIds.Count > 0
                        ? FormatCards(s.BoughtCardIds, aggregate: aggregateOverview, dimmed: false)
                        : $"<color={MatchEconomyPreferences.MutedHex}>暂无购牌</color>";
                    BindRow(ref usedRows, (i % 2 == 0) ? CardBgEven : CardBgOdd,
                        $"<color={MatchEconomyPreferences.HeaderEmeraldHex}><b>{FormatSeatPlayerHero(s.SeatIndex, s.PlayerName, s.HeroName)}</b></color>  " +
                        $"<color={MatchEconomyPreferences.MutedHex}>逛店 {s.TotalShopVisits} 次 · 购牌 {s.TotalBoughtCards} 张</color>\n" +
                        $"<color={MatchEconomyPreferences.LabelHex}>累计已购:</color> {boughtText}");
                }
            }
            else
            {
                // Mode 1: Chronological Shop Visit History (Shop visits only)
                var entries = ledger.GetFilteredHistory(_filterPlayerId, 1, newestFirst: true);
                int shown = 0;
                int limit = Math.Min(entries.Count, 80);
                for (int i = 0; i < limit; i++)
                {
                    var v = entries[i].ShopVisit;
                    if (v == null) continue;
                    if (hideEmpty && !v.IsActive && v.BoughtCardIds.Count == 0) continue;

                    Color bgColor = v.IsActive
                        ? ActiveEventBg
                        : ((shown % 2 == 0) ? CardBgEven : CardBgOdd);
                    BindRow(ref usedRows, bgColor, FormatShopVisitCard(v, showUnbought));
                    shown++;
                }

                if (shown == 0)
                {
                    BindRow(ref usedRows, CardBgOdd,
                        hideEmpty && entries.Count > 0
                            ? "<b>当前无购牌记录</b>\n已开启「隐藏未购牌逛店」，可在设置中关闭以查看全部空逛店记录。"
                            : "<b>暂无商店记录</b>\n玩家进入商店或流浪商人后，将在此按回合记录已购与未购货架。");
                }
            }
        }

        private static string FormatShopVisitCard(ShopVisitRecord v, bool showUnbought)
        {
            string cEm = MatchEconomyPreferences.HeaderEmeraldHex;
            string cMuted = MatchEconomyPreferences.MutedHex;
            string cLabel = MatchEconomyPreferences.LabelHex;
            string cInfo = MatchEconomyPreferences.InfoHex;
            string stateTag = v.IsActive ? $" <color={cInfo}>· 浏览中</color>" : "";
            string priceTag = FormatPriceTag(v);
            string assistTag = FormatAssistTag(v);

            var sb = new System.Text.StringBuilder(256);
            sb.Append($"<color={cEm}><b>").Append(FormatSeatPlayerHero(v.SeatIndex, v.PlayerName, v.HeroName)).Append("</b></color>")
              .Append($"  <color={cMuted}>第").Append(v.Round).Append("回合 · ").Append(v.ShopKind).Append("</color>")
              .Append(priceTag).Append(stateTag).Append(assistTag);

            if (showUnbought && v.OfferedCardIds != null && v.OfferedCardIds.Length > 0)
            {
                sb.Append($"\n<color={cLabel}>商店货架 (").Append(v.OfferedCardIds.Length).Append("):</color>\n  ")
                  .Append(FormatShopShelf(v));
            }

            if (v.BoughtCardIds.Count > 0)
            {
                sb.Append($"\n<color={cEm}><b>✓ 已购卡牌 (").Append(v.BoughtCardIds.Count).Append("):</b></color> ")
                  .Append(FormatCards(v.BoughtCardIds, aggregate: false, dimmed: false));
            }
            else if (v.IsActive)
            {
                sb.Append($"\n<color={cInfo}><b>● 正在浏览商店，尚未购买...</b></color>");
            }
            else
            {
                sb.Append($"\n<color={cMuted}>— 本次未购牌</color>");
            }

            return sb.ToString();
        }

        private static string FormatShopShelf(ShopVisitRecord v)
        {
            return MatchEconomyPreferences.FormatShopShelfLine(
                v.OfferedCardIds,
                v.BoughtSlotIndices,
                v.BoughtCardIds,
                GameTextResolver.GetCardName,
                GameTextResolver.GetCardType,
                GameTextResolver.GetCardCost);
        }

        private static string FormatPriceTag(ShopVisitRecord v)
        {
            if (v == null) return "";
            if (v.CardUnitPrice > 0 && v.FreeCardCount > 0)
                return $" <color={MatchEconomyPreferences.PriceHex}>· {v.CardUnitPrice}星币/张(免{v.FreeCardCount})</color>";
            if (v.CardUnitPrice > 0)
                return $" <color={MatchEconomyPreferences.PriceHex}>· {v.CardUnitPrice}星币/张</color>";
            if (v.FreeCardCount > 0)
                return $" <color={MatchEconomyPreferences.HeaderEmeraldHex}>· 免费{v.FreeCardCount}张</color>";
            return "";
        }

        private static string FormatAssistTag(ShopVisitRecord v)
        {
            if (v == null || v.AssistPlayerIds.Count == 0) return "";
            var names = new List<string>(v.AssistPlayerIds.Count);
            for (int a = 0; a < v.AssistPlayerIds.Count; a++)
            {
                GameTextResolver.ResolvePlayerLabels(v.AssistPlayerIds[a], out string an, out _);
                names.Add(an);
            }
            return $" · <color={MatchEconomyPreferences.AssistHex}>转账给:" + string.Join("、", names.ToArray()) + "</color>";
        }

        private static string FormatCards(IList<int> ids, bool aggregate, bool dimmed)
        {
            return MatchEconomyPreferences.FormatCardListRichText(
                ids,
                aggregate,
                dimmed,
                GameTextResolver.GetCardName,
                GameTextResolver.GetCardType,
                GameTextResolver.GetCardCost);
        }
    }
}
