using System;
using System.Collections.Generic;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Cards;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// What the others choose from while they do it, and what they took:
    /// 1) Emma's skill cards (SelectCardC2S 5403) and reward cards (5377);
    /// 2) Fanny's two events (SelectEventC2S 5317);
    /// 3) card shops (PVE 5215, PVP 5029, vendor 5323, plants 5401);
    /// 4) chips (SelectRelicC2S 5211).
    /// TeamPickView draws all of them. The two shops of the local player whose own windows do not say what is
    /// for sale (vendor 5323, plants 5399) are drawn here, with the native cards.
    /// </summary>
    internal sealed class SelectionShowcaseOverlay : MonoBehaviour
    {
        private static SelectionShowcaseOverlay _instance;

        private bool _emmaEnabled = XingShuConfigKeys.GameInsightEmmaCardShowcaseEnabledDefault;
        private bool _fannyEnabled = XingShuConfigKeys.GameInsightFannyCardShowcaseEnabledDefault;
        private bool _shopEnabled = XingShuConfigKeys.EconomyShopCardShowcaseEnabledDefault;
        private bool _chipEnabled = XingShuConfigKeys.EconomyChipCardShowcaseEnabledDefault;
        private bool _autoHide = XingShuConfigKeys.SelectionShowcaseAutoHideDefault;

        // Chips and shops go away after a time of their own.
        private bool _chipAutoHide = XingShuConfigKeys.ChipShowcaseAutoHideDefault;
        private int _chipAutoHideSec = XingShuConfigKeys.ChipShowcaseAutoHideSecDefault;
        private bool _shopAutoHide = XingShuConfigKeys.ShopShowcaseAutoHideDefault;
        private int _shopAutoHideSec = XingShuConfigKeys.ShopShowcaseAutoHideSecDefault;
        private bool _shopSelfVendor = XingShuConfigKeys.ShopShowcaseSelfVendorDefault;
        private bool _shopSelfBuildShop = XingShuConfigKeys.ShopShowcaseSelfBuildShopDefault;
        private LandBuildShopWindow _dismissedFallbackBuildShopWin;

        // An example for the settings, in the lobby as well.
        private SelectionShowcaseKind? _previewKind;
        // Shown for somebody else, who has the buttons and says when it ends.
        private bool _previewBare;
        private int _previewReopenTab = -1;

        // What belongs to the others.
        private TeamPickView _view;
        private readonly List<TeamPickOffer> _offers = new List<TeamPickOffer>();
        private int _offersVersion = -1;
        private SelectionShowcaseKind _exampleKind;
        private List<TeamPickOffer> _example;
        private float _offersAgain;
        private int _offersTries;

        // What belongs to the local player.
        private GComponent _layer;
        private GComponent _panelGroup;
        private string _renderedSig = "";
        private int _renderedVersion = -1;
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

        internal static bool ChipAutoHide => _instance != null
            ? _instance._chipAutoHide
            : ReadBoolWithLegacy(XingShuConfigKeys.ChipShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.ChipShowcaseAutoHideDefault);

        internal static int ChipAutoHideSeconds => _instance != null
            ? _instance._chipAutoHideSec
            : SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(XingShuConfigService.GetInt(XingShuConfigKeys.ChipShowcaseAutoHideSec, XingShuConfigKeys.ChipShowcaseAutoHideSecDefault));

        internal static bool ShopAutoHide => _instance != null
            ? _instance._shopAutoHide
            : ReadBoolWithLegacy(XingShuConfigKeys.ShopShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.ShopShowcaseAutoHideDefault);

        internal static int ShopAutoHideSeconds => _instance != null
            ? _instance._shopAutoHideSec
            : SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(XingShuConfigService.GetInt(XingShuConfigKeys.ShopShowcaseAutoHideSec, XingShuConfigKeys.ShopShowcaseAutoHideSecDefault));

        internal static bool ShopSelfVendor => _instance != null
            ? _instance._shopSelfVendor
            : XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowcaseSelfVendor, XingShuConfigKeys.ShopShowcaseSelfVendorDefault);

        internal static bool ShopSelfBuildShop => _instance != null
            ? _instance._shopSelfBuildShop
            : XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowcaseSelfBuildShop, XingShuConfigKeys.ShopShowcaseSelfBuildShopDefault);

        internal static bool IsPreviewActive => _instance != null && _instance._previewKind.HasValue;

        private static bool ReadBoolWithLegacy(string key, string legacyKey, bool defaultVal)
        {
            if (XingShuConfigService.HasKey(key)) return XingShuConfigService.GetBool(key, defaultVal);
            return XingShuConfigService.GetBool(legacyKey, defaultVal);
        }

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

        internal static void SetChipAutoHide(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowcaseAutoHide, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._chipAutoHide = value; _instance.InvalidateView(); }
        }

        internal static void SetChipAutoHideSeconds(int seconds)
        {
            int clamped = SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(seconds);
            XingShuConfigService.SetInt(XingShuConfigKeys.ChipShowcaseAutoHideSec, clamped);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._chipAutoHideSec = clamped; _instance.InvalidateView(); }
        }

        internal static void SetShopAutoHide(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowcaseAutoHide, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._shopAutoHide = value; _instance.InvalidateView(); }
        }

        internal static void SetShopAutoHideSeconds(int seconds)
        {
            int clamped = SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(seconds);
            XingShuConfigService.SetInt(XingShuConfigKeys.ShopShowcaseAutoHideSec, clamped);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._shopAutoHideSec = clamped; _instance.InvalidateView(); }
        }

        internal static void SetShopSelfVendor(bool enabled)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowcaseSelfVendor, enabled);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._shopSelfVendor = enabled; _instance.InvalidateView(); }
        }

        internal static void SetShopSelfBuildShop(bool enabled)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowcaseSelfBuildShop, enabled);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._shopSelfBuildShop = enabled;
                if (enabled) _instance._dismissedFallbackBuildShopWin = null;
                _instance.InvalidateView();
            }
        }

        internal static void StartPositionPreview(SelectionShowcaseKind kind, int reopenTab = -1, bool bare = false)
        {
            if (_instance == null)
            {
                var host = GameObject.Find(XingShu.Runtime.XingShuRuntimeHost.CanonicalHostName)
                    ?? GameObject.Find(XingShu.Runtime.XingShuRuntimeHost.LegacyHostName);
                if (host != null) Install(host);
            }
            if (_instance == null) return;
            _instance._previewKind = kind;
            _instance._previewBare = bare;
            _instance._previewReopenTab = reopenTab;
            _instance.InvalidateView();
            if (!bare) XingShuRuntime.UI.XingShuUICenter.Close();
        }

        internal static void StopPositionPreview(bool reopenSettings)
        {
            if (_instance == null) return;
            int tab = _instance._previewReopenTab;
            _instance._previewKind = null;
            _instance._previewBare = false;
            _instance._previewReopenTab = -1;
            _instance._view?.Clear();
            if (reopenSettings)
            {
                if (tab == 30) XingShuRuntime.UI.XingShuUICenter.OpenShopTrackerPage();
                else if (tab == 31) XingShuRuntime.UI.XingShuUICenter.OpenChipTrackerPage();
                else XingShuRuntime.UI.XingShuUICenter.Open();
            }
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

            _chipAutoHide = ReadBoolWithLegacy(XingShuConfigKeys.ChipShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.ChipShowcaseAutoHideDefault);
            _chipAutoHideSec = SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(XingShuConfigService.GetInt(XingShuConfigKeys.ChipShowcaseAutoHideSec, XingShuConfigKeys.ChipShowcaseAutoHideSecDefault));
            _shopAutoHide = ReadBoolWithLegacy(XingShuConfigKeys.ShopShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.ShopShowcaseAutoHideDefault);
            _shopAutoHideSec = SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(XingShuConfigService.GetInt(XingShuConfigKeys.ShopShowcaseAutoHideSec, XingShuConfigKeys.ShopShowcaseAutoHideSecDefault));
            _shopSelfVendor = XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowcaseSelfVendor, XingShuConfigKeys.ShopShowcaseSelfVendorDefault);
            _shopSelfBuildShop = XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowcaseSelfBuildShop, XingShuConfigKeys.ShopShowcaseSelfBuildShopDefault);
        }

        private bool GetAutoHideForKind(SelectionShowcaseKind kind)
        {
            if (kind == SelectionShowcaseKind.RelicChoices) return _chipAutoHide;
            if (kind == SelectionShowcaseKind.ShopCards) return _shopAutoHide;
            return _autoHide;
        }

        private double GetAutoHideSecondsForKind(SelectionShowcaseKind kind)
        {
            if (kind == SelectionShowcaseKind.RelicChoices) return _chipAutoHideSec;
            if (kind == SelectionShowcaseKind.ShopCards) return _shopAutoHideSec;
            return SelectionShowcaseStore.DefaultAutoHideSeconds;
        }

        private void InvalidateView()
        {
            _renderedSig = "";
            _renderedVersion = -1;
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
                _view?.Hide();
            }
        }

        private void Tick()
        {
            if (GRoot.inst == null) return;

            bool inBattle = SimpleSingletonProvider<SceneManager>.hasInstance
                && SimpleSingletonProvider<SceneManager>.inst.currentType != null
                && SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle
                && SimpleSingletonProvider<GameLogicManager>.hasInstance;

            if (_previewKind.HasValue)
            {
                HideLayer();
                if (!_previewBare && Input.GetKeyDown(KeyCode.Escape))
                {
                    StopPositionPreview(reopenSettings: true);
                    return;
                }
                if (XingShuRuntime.UI.XingShuUICenter.IsOpen || (inBattle && IsLocalInteractiveModalBlocking()))
                {
                    // It comes back as soon as the other thing is gone.
                    if (_previewBare) _view?.Hide();
                    else StopPositionPreview(reopenSettings: false);
                    return;
                }
                Others().Tick(Example(_previewKind.Value), preview: true);
                return;
            }

            if (!inBattle)
            {
                HideAll();
                return;
            }

            // Respect independent split module permissions strictly so each showcase is decoupled
            bool canSkillChoice = LauncherModules.CanLoad(nameof(SkillChoiceShowcaseModule));
            bool canShop = LauncherModules.CanLoad(nameof(MatchShopPanel)) && MatchEconomyPreferences.ShopTrackerEnabled;
            bool canChip = LauncherModules.CanLoad(nameof(MatchChipPanel)) && MatchEconomyPreferences.ChipTrackerEnabled;
            bool allowEmma = canSkillChoice && _emmaEnabled;
            bool allowFanny = canSkillChoice && _fannyEnabled;
            bool allowShop = canShop && _shopEnabled;
            bool allowChip = canChip && _chipEnabled;
            bool allowSelfVendor = canShop && _shopSelfVendor;
            bool allowSelfBuildShop = canShop && _shopSelfBuildShop;

            if (!allowEmma && !allowFanny && !allowShop && !allowChip && !allowSelfVendor && !allowSelfBuildShop)
            {
                HideAll();
                return;
            }

            // Defer cleanly while XingShu settings or local player's own interactive modal/fight is active.
            // Allow LandVendorWindow / LandBuildShopWindow through when self preview is enabled so we can dock cleanly without blocking buttons.
            // The table of the statistics that takes the place of the open hands reaches across the whole screen.
            if (XingShuRuntime.UI.XingShuUICenter.Covers || PlayerPanelRows.Ribbons.Value > 0f || IsLocalInteractiveModalBlocking(allowLandVendor: allowSelfVendor, allowLandBuildShop: allowSelfBuildShop))
            {
                if (_layer != null && !_layer.isDisposed) _layer.visible = false;
                _view?.Hide();
                return;
            }

            long localId = ResolveLocalPlayerId();
            bool isSpec = XingShu.Spectator.SpectatorStateStore.IsInSpectatorSession();
            double realNow = ThinkingClock.RealSeconds();

            LandVendorWindow vendorWin = SimpleSingletonProvider<UIManager>.hasInstance
                ? ShownNativeWindows.Find<LandVendorWindow>(SimpleSingletonProvider<UIManager>.inst)
                : null;
            LandBuildShopWindow buildShopWin = SimpleSingletonProvider<UIManager>.hasInstance
                ? ShownNativeWindows.Find<LandBuildShopWindow>(SimpleSingletonProvider<UIManager>.inst)
                : null;
            if (buildShopWin == null) _dismissedFallbackBuildShopWin = null;

            var activeList = MatchProtocolObserver.Showcase.GetActiveEntries(
                localId,
                isSpec,
                realNow,
                allowEmma,
                allowFanny,
                allowShop,
                allowChip,
                GetAutoHideForKind,
                GetAutoHideSecondsForKind,
                selfVendorEnabled: allowSelfVendor,
                selfBuildShopEnabled: allowSelfBuildShop);

            // Reconnect fallback: if LandBuildShopWindow is already open for self even if 5399 was missed before reconnect,
            // synthesize the live official plant building card pool cleanly.
            bool isFallbackBuildShop = false;
            if (allowSelfBuildShop && !isSpec && buildShopWin != null && _dismissedFallbackBuildShopWin != buildShopWin)
            {
                bool hasLivePlantPrompt = activeList != null
                    && activeList.Count == 1
                    && localId > 0
                    && activeList[0].PlayerId == localId
                    && SelectionShowcaseStore.IsPlantShopPromptEntry(activeList[0]);
                if (!hasLivePlantPrompt)
                {
                    int[] pool = MatchProtocolObserver.ResolvePlantBuildingCardPool();
                    if (pool != null && pool.Length > 0)
                    {
                        isFallbackBuildShop = true;
                        activeList = new List<SelectionShowcaseEntry>(1)
                        {
                            new SelectionShowcaseEntry
                            {
                                SequenceId = -201,
                                Kind = SelectionShowcaseKind.ShopCards,
                                PlayerId = localId,
                                SourceLabel = SelectionShowcaseStore.PlantShopPromptLabel,
                                ItemIds = pool,
                                SelectedSlots = new bool[pool.Length],
                                UnitPrice = -1,
                                CandidateCount = 0,
                                IsPending = true,
                            }
                        };
                    }
                }
            }

            if (activeList == null || activeList.Count == 0)
            {
                HideAll();
                return;
            }

            bool isSelfVendor = activeList.Count == 1
                && !isSpec
                && localId > 0
                && activeList[0].PlayerId == localId
                && SelectionShowcaseStore.IsVendorShopEntry(activeList[0]);

            bool isSelfBuildShop = activeList.Count == 1
                && !isSpec
                && (isFallbackBuildShop || (localId > 0 && activeList[0].PlayerId == localId))
                && SelectionShowcaseStore.IsPlantShopPromptEntry(activeList[0]);

            // Never let a teammate's lingering showcase sit on top of our own LandVendorWindow or LandBuildShopWindow
            if ((vendorWin != null && !isSelfVendor) || (buildShopWin != null && !isSelfBuildShop))
            {
                HideLayer();
                _view?.Hide();
                return;
            }

            if (!isSelfVendor && !isSelfBuildShop)
            {
                HideLayer();
                Others().Tick(Offers(activeList, MatchProtocolObserver.Showcase.Version), preview: false);
                return;
            }
            _view?.Hide();

            // Synchronize self previews strictly with their live native windows and Hide-UI eye toggles
            if (isSelfVendor)
            {
                if (vendorWin == null || IsVendorWindowHiddenByUser(vendorWin))
                {
                    HideLayer();
                    return;
                }
            }
            else if (isSelfBuildShop)
            {
                if (buildShopWin == null || IsBuildShopWindowHiddenByUser(buildShopWin))
                {
                    HideLayer();
                    return;
                }
            }

            EnsureLayer();
            _layer.sortingOrder = Math.Max(220, (isSelfVendor ? vendorWin.sortingOrder : buildShopWin.sortingOrder) + 5);
            _layer.visible = true;

            int storeVer = isFallbackBuildShop ? -3 : MatchProtocolObserver.Showcase.Version;
            bool screenChanged = Mathf.Abs(_lastScreenW - GRoot.inst.width) > 1f
                || Mathf.Abs(_lastScreenH - GRoot.inst.height) > 1f;
            int modalAnchorBucket = Mathf.RoundToInt((isSelfVendor
                ? ResolveSelfVendorButtonTop(vendorWin)
                : ResolveSelfBuildShopButtonRight(buildShopWin)) / 4f);
            string sig = $"{activeList[0].SequenceId}|{(isSelfVendor ? 1 : 2)}|{modalAnchorBucket}|{Mathf.RoundToInt(OwnScale * 100f)}";
            if (_renderedSig == sig && _renderedVersion == storeVer && !screenChanged) return;
            _renderedSig = sig;
            _renderedVersion = storeVer;
            _lastScreenW = GRoot.inst.width;
            _lastScreenH = GRoot.inst.height;
            if (isSelfVendor)
            {
                RebuildSelfVendorShowcase(activeList[0], vendorWin, XingShuMobileUIHelper.IsMobile);
            }
            else
            {
                RebuildSelfBuildShopShowcase(activeList[0], buildShopWin, isFallbackBuildShop, XingShuMobileUIHelper.IsMobile);
            }
        }

        // ── What the others choose from ──

        private TeamPickView Others() => _view ??= new TeamPickView(CloseOne, CloseAll);

        private void CloseOne(long sequence)
        {
            if (_offers.Count > 1) MatchProtocolObserver.Showcase.Dismiss(sequence);
            else CloseAll();
        }

        private void CloseAll()
        {
            var shown = new List<long>(_offers.Count);
            foreach (TeamPickOffer offer in _offers) shown.Add(offer.Sequence);
            MatchProtocolObserver.Showcase.DismissMany(shown);
        }

        // Read again only when something has changed, or when the game did not know a head yet.
        private List<TeamPickOffer> Offers(List<SelectionShowcaseEntry> entries, int version)
        {
            bool same = version == _offersVersion && entries.Count == _offers.Count && Time.unscaledTime < _offersAgain;
            for (int i = 0; same && i < entries.Count; i++) same = _offers[i].Sequence == entries[i].SequenceId;
            if (same) return _offers;
            _offers.Clear();
            if (version != _offersVersion) _offersTries = 0;
            _offersVersion = version;
            _offersAgain = float.MaxValue;
            bool headless = false;
            foreach (SelectionShowcaseEntry entry in entries)
            {
                TeamPickOffer offer = Offer(entry);
                _offers.Add(offer);
                headless |= string.IsNullOrEmpty(offer.Head) || offer.Gives && string.IsNullOrEmpty(offer.GaveHead);
            }
            if (headless && ++_offersTries < 10) _offersAgain = Time.unscaledTime + 1f;
            return _offers;
        }

        private static TeamPickOffer Offer(SelectionShowcaseEntry entry)
        {
            // In a shop the money goes to somebody else, and Emma can choose a card for one of the others.
            long gets = entry.Kind == SelectionShowcaseKind.ShopCards ? entry.AssistPlayerId : entry.TargetPlayerId;
            if (gets == entry.PlayerId) gets = 0L;
            var offer = new TeamPickOffer
            {
                Sequence = entry.SequenceId, Player = entry.PlayerId, Seat = entry.SeatIndex - 1, Price = entry.UnitPrice, Done = !entry.IsPending,
                Kind = entry.Kind == SelectionShowcaseKind.RelicChoices ? TeamPickKind.Chips
                    : entry.Kind == SelectionShowcaseKind.ShopCards ? TeamPickKind.Shop : TeamPickKind.Cards,
                Head = Head(entry.PlayerId), Gives = gets > 0L, GaveHead = Head(gets)
            };
            for (int i = 0; i < entry.ItemIds.Length; i++)
            {
                TeamPickThing thing = entry.Kind == SelectionShowcaseKind.RelicChoices ? Chip(entry.ItemIds[i])
                    : entry.Kind == SelectionShowcaseKind.FannyEvent ? Event(entry.ItemIds[i]) : Card(entry.ItemIds[i], entry.PlayerId);
                thing.Picked = entry.SelectedSlots != null && i < entry.SelectedSlots.Length && entry.SelectedSlots[i];
                offer.Things.Add(thing);
            }
            return offer;
        }

        private static string Head(long player)
        {
            if (player <= 0) return null;
            try
            {
                return SimpleSingletonProvider<GameLogicManager>.inst.battle?.GetPlayerDataById(player)?.GetCharacterHeadUrl();
            }
            catch
            {
                return null;
            }
        }

        private static TeamPickThing Chip(int id)
        {
            var thing = new TeamPickThing { Id = id, Quality = GameTextResolver.GetRelicQuality(id) };
            try
            {
                Name(thing, UIHelper.GetRelicInfoConfigure(id)?.Icon);
            }
            catch { }
            return thing;
        }

        private static TeamPickThing Event(int id)
        {
            var thing = new TeamPickThing { Id = id };
            try
            {
                Name(thing, id.GetEventConfigure()?.GetImage());
            }
            catch { }
            return thing;
        }

        private static void Name(TeamPickThing thing, string picture)
        {
            if (!string.IsNullOrEmpty(picture) && !thing.Pictures.Contains(picture)) thing.Pictures.Add(picture);
        }

        // With the picture its owner has for it. Only what is played in a fight has a cost.
        private static TeamPickThing Card(int id, long owner)
        {
            var thing = new TeamPickThing { Id = id };
            CardInfoConfigure cfg = null;
            try
            {
                cfg = id.GetCardConfigure();
            }
            catch { }
            if (cfg != null)
            {
                try
                {
                    CardView own = owner > 0 ? cfg.GetBattlePlayerCardView(owner) : null;
                    if (own != null && !own.IsVideo) Name(thing, own.Key);
                }
                catch { }
                try
                {
                    Name(thing, cfg.GetImage());
                    Name(thing, cfg.Image);
                }
                catch { }
            }
            if (thing.Pictures.Count == 0 && CardRegistryGenerated.TryGetCard(id, out CardDefinition known) && !string.IsNullOrEmpty(known.ImageKey))
                thing.Pictures.Add(known.ImageKey);
            int kind = cfg != null ? (int)cfg.CardType : 0;
            if (kind != 1 && kind != 2) return thing;
            thing.Defends = kind == 2;
            thing.Cost = cfg.Cost;
            if (owner <= 0) return thing;
            try
            {
                if (SimpleSingletonProvider<GameLogicManager>.inst.card.cardActions.TryGetValue(cfg.Id, out var action) && action != null)
                    thing.Cost = action.GetCostValue(owner);
            }
            catch { }
            return thing;
        }

        // Of a player who is not there: somebody in a shop or with the cards of a skill, or two of them with chips.
        private List<TeamPickOffer> Example(SelectionShowcaseKind kind)
        {
            if (_example != null && _exampleKind == kind) return _example;
            _exampleKind = kind;
            _example = new List<TeamPickOffer>();
            if (kind == SelectionShowcaseKind.ShopCards)
            {
                _example.Add(Sample(-102, 1, TeamPickKind.Shop, 4, 10001, 10002, 10007, 10008));
                _example[0].Things[2].Picked = true;
                return _example;
            }
            if (kind != SelectionShowcaseKind.RelicChoices)
            {
                _example.Add(Sample(-105, 1, TeamPickKind.Cards, -1, 10001, 10002, 10007));
                return _example;
            }
            _example.Add(Sample(-103, 1, TeamPickKind.Chips, -1, 50018, 50019, 50020));
            _example.Add(Sample(-104, 2, TeamPickKind.Chips, -1, 50019, 50020, 50018));
            _example[1].Things[1].Picked = _example[1].Done = true;
            return _example;
        }

        private static TeamPickOffer Sample(long sequence, int seat, TeamPickKind kind, int price, params int[] ids)
        {
            var offer = new TeamPickOffer { Sequence = sequence, Seat = seat, Kind = kind, Price = price, Head = Hero(seat == 1 ? 116 : 123) };
            foreach (int id in ids) offer.Things.Add(kind == TeamPickKind.Chips ? Chip(id) : Card(id, 0L));
            return offer;
        }

        private static string Hero(int id)
        {
            try
            {
                return CharacterHandle.GetCharacterMap(id, CharacterType.Hero);
            }
            catch
            {
                return null;
            }
        }

        private void HideAll()
        {
            HideLayer();
            _view?.Clear();
            _offers.Clear();
        }

        // ── The shops of the local player ──

        // As large as the popups of the others, which have the setting for it.
        private static float OwnScale => .92f * TeamPickSettings.Size / TeamPickSettings.DefaultSize;

        private static bool IsLocalInteractiveModalBlocking(bool allowLandVendor = false, bool allowLandBuildShop = false)
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
            var ui = SimpleSingletonProvider<UIManager>.inst;
            if (ShownNativeWindows.Find<FightWindow>(ui) != null) return true;
            var loseWin = ShownNativeWindows.Find<LoseCardWindow>(ui);
            if (loseWin != null && !NativeHideUiHelper.IsWindowInHideUi(loseWin)) return true;
            if (ShownNativeWindows.Find<LandEventWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<RelicWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<ChooseRoundCardWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<LandShopWindow>(ui) != null) return true;
            if (!allowLandVendor && ShownNativeWindows.Find<LandVendorWindow>(ui) != null) return true;
            if (!allowLandBuildShop && ShownNativeWindows.Find<LandBuildShopWindow>(ui) != null) return true;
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

        private static bool IsVendorWindowHiddenByUser(LandVendorWindow vendorWin)
        {
            if (vendorWin == null) return true;
            try
            {
                if (vendorWin.contentPane is UILandVendorWindow uvw && uvw.Hide != null)
                {
                    return uvw.Hide.selectedIndex != 0;
                }
            }
            catch { }
            return false;
        }

        private static float ResolveSelfVendorButtonTop(LandVendorWindow vendorWin)
        {
            float rootH = GRoot.inst != null ? GRoot.inst.height : 1080f;
            float fallback = rootH * (748f / 1080f);
            if (vendorWin == null || GRoot.inst == null) return fallback;
            try
            {
                if (vendorWin.contentPane is UILandVendorWindow uvw)
                {
                    if (uvw.Cut_in != null && uvw.Cut_in.playing) return fallback;
                    float top = float.MaxValue;
                    if (uvw.btn_Sure != null && !uvw.btn_Sure.isDisposed)
                    {
                        Vector2 p = GRoot.inst.GlobalToLocal(uvw.btn_Sure.LocalToGlobal(Vector2.zero));
                        if (p.y < top) top = p.y;
                    }
                    if (uvw.btn_Cancel != null && !uvw.btn_Cancel.isDisposed)
                    {
                        Vector2 p = GRoot.inst.GlobalToLocal(uvw.btn_Cancel.LocalToGlobal(Vector2.zero));
                        if (p.y < top) top = p.y;
                    }
                    if (top >= rootH * 0.52f && top <= rootH * 0.88f)
                    {
                        return top;
                    }
                }
            }
            catch { }
            return fallback;
        }

        /// <summary>
        /// Renders a click-through native UICom_Card preview strictly inside the upper display area of
        /// Ghost Alley's LandVendorWindow ("怪奇糖果机"), guaranteed never to overlap 离开 / 开奖！ / 隐藏.
        /// </summary>
        private void RebuildSelfVendorShowcase(SelectionShowcaseEntry entry, LandVendorWindow vendorWin, bool isMobile)
        {
            if (_layer == null || _layer.isDisposed || _panelGroup == null || _panelGroup.isDisposed || entry == null || entry.ItemIds == null || entry.ItemIds.Length == 0)
                return;

            _panelGroup.RemoveChildren(0, -1, true);

            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;

            float baseCardW = 240f;
            float baseCardH = 340f;
            int cardId = entry.ItemIds[0];
            GObject cardView = CreateNativeCard(entry, cardId);
            if (cardView != null)
            {
                if (cardView.width > 40f && cardView.height > 40f)
                {
                    baseCardW = cardView.width;
                    baseCardH = cardView.height;
                }
            }
            else
            {
                cardView = BuildFallbackCardView(entry, cardId, baseCardW, baseCardH);
            }

            float btnTop = ResolveSelfVendorButtonTop(vendorWin);
            float topSafe = Math.Max(isMobile ? 92f : 112f, rootH * (142f / 1080f));
            float promptReserve = Math.Max(68f, rootH * (92f / 1080f));
            float maxBottom = Math.Min(btnTop - promptReserve, rootH * 0.615f);
            if (maxBottom - topSafe < 240f)
            {
                // Short aspect ratio fallback: still stay strictly above 离开 / 开奖！ buttons
                topSafe = Math.Max(56f, rootH * 0.08f);
                maxBottom = Math.Min(btnTop - 16f, rootH * 0.68f);
            }

            float headerH = isMobile ? 38f : 34f;
            float headerGap = 10f;
            float availH = Math.Max(150f, (maxBottom - topSafe) - headerH - headerGap - 8f);
            float availW = Math.Max(180f, rootW * (isMobile ? 0.48f : 0.40f));

            float fitScaleW = availW / Math.Max(1f, baseCardW);
            float fitScaleH = availH / Math.Max(1f, baseCardH);
            float targetScale = Mathf.Clamp(OwnScale, 0.55f, 1.15f);
            float cardScale = Mathf.Clamp(Mathf.Min(targetScale, Mathf.Min(fitScaleW, fitScaleH)), 0.36f, 1.15f);

            float dispW = baseCardW * cardScale;
            float dispH = baseCardH * cardScale;

            string pricePart = entry.UnitPrice > 0 ? $" [color=#FDE68A]· {entry.UnitPrice}星币[/color]" : "";
            string headerUbb = $"[color=#34D399][b]糖果商店[/b][/color]{pricePart}  |  [color=#FDE047][b]本次出售[/b][/color]";
            int hdrFontSize = isMobile ? 16 : 15;
            var hdrTxt = CreateLabel(headerUbb, hdrFontSize, Color.white, bold: false, ubb: true);
            hdrTxt.autoSize = AutoSizeType.Both;

            float xBtnSz = isMobile ? 30f : 26f;
            float headerPillW = Mathf.Clamp(hdrTxt.width + xBtnSz + 38f, Math.Max(dispW, 240f), Math.Min(rootW - 32f, Math.Max(dispW + 64f, 360f)));
            float groupW = Math.Max(dispW + 24f, headerPillW);
            float groupH = headerH + headerGap + dispH + 12f;

            float gx = (rootW - groupW) * 0.5f;
            float gy = topSafe + Math.Max(0f, (maxBottom - topSafe - groupH) * 0.5f);

            _panelGroup.SetSize(groupW, groupH);
            _panelGroup.SetXY(gx, gy);
            _panelGroup.touchable = true;
            _panelGroup.opaque = false; // Click-through everywhere except the compact dismiss × button

            // 1. Header pill with inline compact dismiss '×' button
            float pillX = (groupW - headerPillW) * 0.5f;
            AddBorderedRoundRect(_panelGroup, pillX, 0f, headerPillW, headerH, 1.6f,
                new Color(0.24f, 0.86f, 0.64f, 0.92f),
                new Color(0.05f, 0.08f, 0.14f, 0.92f), headerH * 0.5f);

            hdrTxt.autoSize = AutoSizeType.Shrink;
            hdrTxt.align = AlignType.Center;
            hdrTxt.verticalAlign = VertAlignType.Middle;
            hdrTxt.SetSize(headerPillW - xBtnSz - 24f, headerH);
            hdrTxt.SetXY(pillX + 12f, 0f);
            _panelGroup.AddChild(hdrTxt);

            var xBtn = new GComponent { touchable = true, opaque = true };
            xBtn.SetSize(xBtnSz, xBtnSz);
            xBtn.SetXY(pillX + headerPillW - xBtnSz - 6f, (headerH - xBtnSz) * 0.5f);
            AddBorderedRoundRect(xBtn, 0f, 0f, xBtnSz, xBtnSz, 1.2f,
                new Color(1f, 1f, 1f, 0.36f), new Color(0.14f, 0.18f, 0.26f, 0.90f), xBtnSz * 0.5f);
            var xLbl = CreateLabel("×", isMobile ? 19 : 17, new Color(0.92f, 0.96f, 1f), bold: true);
            xLbl.autoSize = AutoSizeType.None;
            xLbl.align = AlignType.Center;
            xLbl.verticalAlign = VertAlignType.Middle;
            xLbl.SetSize(xBtnSz, xBtnSz);
            xBtn.AddChild(xLbl);
            long seqId = entry.SequenceId;
            xBtn.onTouchBegin.Add((EventCallback1)(ctx => ctx?.StopPropagation()));
            xBtn.onClick.Set((EventCallback0)delegate
            {
                MatchProtocolObserver.Showcase.Dismiss(seqId);
                InvalidateView();
                HideLayer();
            });
            _panelGroup.AddChild(xBtn);

            // 2. Native UICom_Card with crisp luminous emerald/gold highlight rim (100% click-through)
            float cardX = (groupW - dispW) * 0.5f;
            float cardY = headerH + headerGap;
            var cardHolder = new GComponent { touchable = false, opaque = false };
            cardHolder.SetSize(dispW, dispH);
            cardHolder.SetXY(cardX, cardY);

            var outerGlow = new GGraph { touchable = false };
            outerGlow.SetXY(-8f, -8f);
            outerGlow.DrawRoundRect(dispW + 16f, dispH + 16f, new Color(0.18f, 0.85f, 0.62f, 0.30f), new[] { 18f, 18f, 18f, 18f });
            cardHolder.AddChild(outerGlow);

            var frame = new GGraph { touchable = false };
            frame.SetXY(-3.5f, -3.5f);
            frame.DrawRoundRect(dispW + 7f, dispH + 7f, new Color(0.96f, 0.82f, 0.38f, 0.94f), new[] { 14f, 14f, 14f, 14f });
            cardHolder.AddChild(frame);

            cardView.touchable = false;
            cardView.SetPivot(0f, 0f, false);
            cardView.SetScale(cardScale, cardScale);
            cardView.SetXY(0f, 0f);
            cardHolder.AddChild(cardView);

            _panelGroup.AddChild(cardHolder);
        }

        private static bool IsBuildShopWindowHiddenByUser(LandBuildShopWindow buildShopWin)
        {
            if (buildShopWin == null) return true;
            try
            {
                if (buildShopWin.contentPane is UILandBuildShopWindow ubs && ubs.Hide != null)
                {
                    return ubs.Hide.selectedIndex != 0;
                }
            }
            catch { }
            return false;
        }

        private static float ResolveSelfBuildShopButtonRight(LandBuildShopWindow buildShopWin)
        {
            float rootW = GRoot.inst != null ? GRoot.inst.width : 1920f;
            float fallback = rootW * (862f / 1920f);
            if (buildShopWin == null || GRoot.inst == null) return fallback;
            try
            {
                if (buildShopWin.contentPane is UILandBuildShopWindow ubs)
                {
                    if (ubs.cut_in != null && ubs.cut_in.playing) return fallback;
                    float right = 0f;
                    if (ubs.btn_Sure != null && !ubs.btn_Sure.isDisposed)
                    {
                        Vector2 p0 = GRoot.inst.GlobalToLocal(ubs.btn_Sure.LocalToGlobal(Vector2.zero));
                        Vector2 p1 = GRoot.inst.GlobalToLocal(ubs.btn_Sure.LocalToGlobal(new Vector2(ubs.btn_Sure.width, 0f)));
                        float r = Math.Max(p0.x, p1.x);
                        if (r > right) right = r;
                    }
                    if (ubs.btn_Cancel != null && !ubs.btn_Cancel.isDisposed)
                    {
                        Vector2 p0 = GRoot.inst.GlobalToLocal(ubs.btn_Cancel.LocalToGlobal(Vector2.zero));
                        Vector2 p1 = GRoot.inst.GlobalToLocal(ubs.btn_Cancel.LocalToGlobal(new Vector2(ubs.btn_Cancel.width, 0f)));
                        float r = Math.Max(p0.x, p1.x);
                        if (r > right) right = r;
                    }
                    if (right >= rootW * 0.25f && right <= rootW * 0.62f)
                    {
                        return right;
                    }
                }
            }
            catch { }
            return fallback;
        }

        private static string ResolveBuildingEffectText(int cardId)
        {
            try
            {
                BuildInfoConfigure bInfo = null;
                var cardLogic = SimpleSingletonProvider<GameLogicManager>.hasInstance
                    ? SimpleSingletonProvider<GameLogicManager>.inst?.card
                    : null;
                if (cardLogic?.cardActions != null
                    && cardLogic.cardActions.TryGetValue(cardId, out var cardAction)
                    && cardAction is Card_Building cb)
                {
                    bInfo = cb.GetBuildingInfoConfigure();
                }
                if (bInfo == null)
                {
                    var cfg = cardId.GetCardConfigure();
                    if (cfg != null && cfg.Params != null && cfg.Params.Count >= 2 && StaticConfigure.Build?.InfoDict != null)
                    {
                        StaticConfigure.Build.InfoDict.TryGetValue(cfg.Params[1], out bInfo);
                    }
                }
                if (bInfo != null && bInfo.DescId != 0)
                {
                    string desc = bInfo.DescId.GetLocal(UIStringType.Build);
                    if (!string.IsNullOrEmpty(desc))
                    {
                        return desc.Replace("\r", "").Replace("\n", " ").Trim();
                    }
                }
            }
            catch { }
            return "";
        }

        /// <summary>
        /// Renders Forest Autumn's purchasable plant building card pool (6 CardType.Build cards + building effects)
        /// strictly in the open right half of LandBuildShopWindow, never overlapping 离开 / 购买！ / 隐藏.
        /// Note: BuyPlantC2S (5399) does not roll/send the specific 3-choose-1 subset until after payment (5401).
        /// </summary>
        private void RebuildSelfBuildShopShowcase(
            SelectionShowcaseEntry entry,
            LandBuildShopWindow buildShopWin,
            bool isFallback,
            bool isMobile)
        {
            if (_layer == null || _layer.isDisposed || _panelGroup == null || _panelGroup.isDisposed || entry == null || entry.ItemIds == null || entry.ItemIds.Length == 0)
                return;

            _panelGroup.RemoveChildren(0, -1, true);

            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;
            int count = entry.ItemIds.Length;

            float baseCardW = 240f;
            float baseCardH = 340f;
            var cardViews = new List<GObject>(count);
            var effectTexts = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                int cid = entry.ItemIds[i];
                GObject view = CreateNativeCard(entry, cid);
                if (view != null)
                {
                    if (i == 0 && view.width > 40f && view.height > 40f)
                    {
                        baseCardW = view.width;
                        baseCardH = view.height;
                    }
                    cardViews.Add(view);
                }
                else
                {
                    cardViews.Add(BuildFallbackCardView(entry, cid, baseCardW, baseCardH));
                }
                effectTexts.Add(ResolveBuildingEffectText(cid));
            }

            // Dock strictly in the right open zone clear of 离开/购买！ (left-bottom) and 隐藏 (bottom-right y=890)
            float btnRight = ResolveSelfBuildShopButtonRight(buildShopWin);
            float safeLeft = Math.Max(btnRight + 24f, rootW * 0.465f);
            float safeRight = rootW - (isMobile ? 16f : 26f);
            float topSafe = Math.Max(isMobile ? 44f : 62f, rootH * 0.065f);
            float bottomSafe = Math.Min(rootH - (isMobile ? 156f : 186f) * (rootH / 1080f), rootH * 0.835f);

            float maxPanelW = Math.Max(340f, safeRight - safeLeft);
            float maxPanelH = Math.Max(300f, bottomSafe - topSafe);

            int cols = count <= 4 ? 2 : 3;
            int rows = (count + cols - 1) / cols;

            float padX = isMobile ? 14f : 18f;
            float padY = isMobile ? 12f : 14f;
            float headerH = isMobile ? 36f : 34f;
            float headerGap = 10f;
            float colGap = isMobile ? 12f : 16f;
            float rowGap = isMobile ? 10f : 14f;
            float effectBoxH = isMobile ? 54f : 56f;
            float effectGap = 5f;

            float availGridW = Math.Max(220f, maxPanelW - padX * 2f - Math.Max(0, cols - 1) * colGap);
            float availGridH = Math.Max(180f, maxPanelH - padY * 2f - headerH - headerGap - Math.Max(0, rows - 1) * rowGap - rows * (effectBoxH + effectGap));

            float fitScaleW = (availGridW / cols) / Math.Max(1f, baseCardW);
            float fitScaleH = (availGridH / rows) / Math.Max(1f, baseCardH);
            float userCap = Mathf.Clamp(OwnScale, 0.55f, 1.05f);
            float cardScale = Mathf.Clamp(Mathf.Min(userCap, Mathf.Min(fitScaleW, fitScaleH)), 0.28f, 0.92f);

            float dispW = baseCardW * cardScale;
            float dispH = baseCardH * cardScale;
            float cellW = Math.Max(dispW, isMobile ? 148f : 172f);
            float cellH = dispH + effectGap + effectBoxH;

            float gridW = cols * cellW + Math.Max(0, cols - 1) * colGap;
            float gridH = rows * cellH + Math.Max(0, rows - 1) * rowGap;

            float groupW = Math.Min(maxPanelW, gridW + padX * 2f);
            float groupH = Math.Min(maxPanelH, padY * 2f + headerH + headerGap + gridH);

            float gx = safeLeft + Math.Max(0f, (maxPanelW - groupW) * 0.5f);
            float gy = topSafe + Math.Max(0f, (maxPanelH - groupH) * 0.5f);

            _panelGroup.SetSize(groupW, groupH);
            _panelGroup.SetXY(gx, gy);
            _panelGroup.touchable = true;
            _panelGroup.opaque = false;

            // Translucent botanical scrim card framing the right-side pool cleanly
            AddBorderedRoundRect(_panelGroup, 0f, 0f, groupW, groupH, 1.8f,
                new Color(0.28f, 0.86f, 0.62f, 0.86f),
                new Color(0.04f, 0.08f, 0.12f, 0.82f), 18f);

            string pricePart = entry.UnitPrice > 0 ? $" [color=#FDE68A]· {entry.UnitPrice}星币[/color]" : "";
            string drawPart = entry.CandidateCount > 0 ? $"付费后随机 {entry.CandidateCount} 选 1" : "付费后随机抽取";
            string headerUbb = $"[color=#4ADE80][b]植物建筑商店[/b][/color]{pricePart}  |  [color=#E2E8F0]可购卡池 {count} 张（[color=#FDE047]{drawPart}[/color]）[/color]";
            float xBtnSz = isMobile ? 30f : 26f;

            var hdrTxt = CreateLabel(headerUbb, isMobile ? 16 : 15, Color.white, bold: false, ubb: true);
            hdrTxt.autoSize = AutoSizeType.Shrink;
            hdrTxt.align = AlignType.Left;
            hdrTxt.verticalAlign = VertAlignType.Middle;
            hdrTxt.SetSize(Math.Max(120f, groupW - padX * 2f - xBtnSz - 10f), headerH);
            hdrTxt.SetXY(padX, padY);
            _panelGroup.AddChild(hdrTxt);

            var xBtn = new GComponent { touchable = true, opaque = true };
            xBtn.SetSize(xBtnSz, xBtnSz);
            xBtn.SetXY(groupW - padX - xBtnSz, padY + (headerH - xBtnSz) * 0.5f);
            AddBorderedRoundRect(xBtn, 0f, 0f, xBtnSz, xBtnSz, 1.2f,
                new Color(1f, 1f, 1f, 0.36f), new Color(0.14f, 0.19f, 0.25f, 0.90f), xBtnSz * 0.5f);
            var xLbl = CreateLabel("×", isMobile ? 19 : 17, new Color(0.92f, 0.96f, 1f), bold: true);
            xLbl.autoSize = AutoSizeType.None;
            xLbl.align = AlignType.Center;
            xLbl.verticalAlign = VertAlignType.Middle;
            xLbl.SetSize(xBtnSz, xBtnSz);
            xBtn.AddChild(xLbl);
            long seqId = entry.SequenceId;
            LandBuildShopWindow capturedWin = buildShopWin;
            bool capturedFallback = isFallback;
            xBtn.onTouchBegin.Add((EventCallback1)(ctx => ctx?.StopPropagation()));
            xBtn.onClick.Set((EventCallback0)delegate
            {
                if (capturedFallback)
                {
                    _dismissedFallbackBuildShopWin = capturedWin;
                }
                else
                {
                    MatchProtocolObserver.Showcase.Dismiss(seqId);
                }
                InvalidateView();
                HideLayer();
            });
            _panelGroup.AddChild(xBtn);

            float gridStartX = (groupW - gridW) * 0.5f;
            float gridStartY = padY + headerH + headerGap;

            for (int i = 0; i < count; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float cx = gridStartX + c * (cellW + colGap);
                float cy = gridStartY + r * (cellH + rowGap);

                var cell = new GComponent { touchable = false, opaque = false };
                cell.SetSize(cellW, cellH);
                cell.SetXY(cx, cy);

                float cardOffsetX = (cellW - dispW) * 0.5f;
                var frame = new GGraph { touchable = false };
                frame.SetXY(cardOffsetX - 2.5f, -2.5f);
                frame.DrawRoundRect(dispW + 5f, dispH + 5f, new Color(0.96f, 0.78f, 0.42f, 0.80f), new[] { 12f, 12f, 12f, 12f });
                cell.AddChild(frame);

                var view = cardViews[i];
                view.touchable = false;
                view.SetPivot(0f, 0f, false);
                view.SetScale(cardScale, cardScale);
                view.SetXY(cardOffsetX, 0f);
                cell.AddChild(view);

                // Compact official BuildInfoConfigure effect footer directly beneath each card
                string eff = effectTexts[i];
                if (!string.IsNullOrEmpty(eff))
                {
                    float effY = dispH + effectGap;
                    AddBorderedRoundRect(cell, 0f, effY, cellW, effectBoxH, 1.0f,
                        new Color(0.32f, 0.78f, 0.58f, 0.48f),
                        new Color(0.06f, 0.11f, 0.16f, 0.90f), 8f);
                    var effLbl = new GRichTextField
                    {
                        touchable = false,
                        UBBEnabled = true,
                        singleLine = false,
                        autoSize = AutoSizeType.Shrink,
                        align = AlignType.Left,
                        verticalAlign = VertAlignType.Middle,
                        stroke = 1.2f,
                        strokeColor = new Color(0.02f, 0.04f, 0.07f, 0.95f),
                    };
                    var tf = effLbl.textFormat;
                    tf.size = isMobile ? 12 : 11;
                    tf.color = new Color(0.90f, 0.96f, 0.94f, 1f);
                    tf.lineSpacing = 1;
                    effLbl.textFormat = tf;
                    effLbl.SetSize(cellW - 10f, effectBoxH - 6f);
                    effLbl.SetXY(5f, effY + 3f);
                    effLbl.text = eff;
                    cell.AddChild(effLbl);
                }

                _panelGroup.AddChild(cell);
            }
        }

        private void EnsureLayer()
        {
            if (_layer != null && !_layer.isDisposed && _layer.parent == GRoot.inst
                && _panelGroup != null && !_panelGroup.isDisposed && _panelGroup.parent == _layer)
            {
                _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
                return;
            }
            DisposeLayer();
            _layer = new GComponent
            {
                name = TeamPickView.LayerName,
                touchable = true,
                opaque = false, // Click-through outside showcase group so hand cards/board remain accessible
                sortingOrder = 220,
            };
            _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
            GRoot.inst.AddChild(_layer);

            _panelGroup = new GComponent
            {
                name = TeamPickView.GroupName,
                touchable = true,
                opaque = false,
            };
            _panelGroup.SetPivot(0f, 0f, false);
            _layer.AddChild(_panelGroup);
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
                        var cardLogic = SimpleSingletonProvider<GameLogicManager>.hasInstance
                            ? SimpleSingletonProvider<GameLogicManager>.inst?.card
                            : null;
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

        private static void AddBorderedRoundRect(GComponent parent, float x, float y, float w, float h, float border, Color borderColor, Color fillColor, float radius)
        {
            // Map legacy translucent dark-navy fills to PR #13 opaque purple-charcoal plates
            // while preserving saturated semantic fills (mint confirm, violet selected, amber reset, etc.).
            bool isLegacyDarkNavy = fillColor.r < 0.17f && fillColor.g < 0.20f && fillColor.b < 0.28f;
            int faceRgb = isLegacyDarkNavy
                ? (fillColor.r >= 0.10f ? ComicChrome.Card : (w >= 420f ? ComicChrome.Face : ComicChrome.Plate))
                : ComicChrome.Rgb(fillColor);
            bool hasSemanticRing = borderColor.a >= 0.50f && !(borderColor.r > 0.9f && borderColor.g > 0.9f && borderColor.b > 0.9f && borderColor.a < 0.55f);
            int ringRgb = hasSemanticRing ? ComicChrome.Rgb(borderColor) : -1;
            float outerRim = Mathf.Clamp(border + 1.0f, 2.0f, 3.0f);
            bool halftone = w >= 48f && h >= 22f && w < 620f;
            ComicChrome.AddPlate(parent, x, y, w, h,
                faceRgb: faceRgb,
                corner: radius,
                rim: outerRim,
                borderRgb: ComicChrome.Ink,
                dieCut: false,
                halftone: halftone,
                innerRingRgb: ringRgb,
                innerRingW: Mathf.Clamp(border, 1.3f, 2.0f));
        }

        private static GTextField CreateLabel(string text, int size, Color color, bool bold, bool ubb = false)
        {
            return ComicChrome.CreateComicLabel(text, size, ComicChrome.Rgb(color), bold, ubb, stroke: 1.5f);
        }

        private void HideLayer()
        {
            if (_layer != null && !_layer.isDisposed)
            {
                _layer.visible = false;
            }
            _renderedSig = "";
            _renderedVersion = -1;
        }

        private void DisposeLayer()
        {
            if (_layer != null && !_layer.isDisposed) _layer.Dispose();
            _layer = null;
            _panelGroup = null;
            _renderedSig = "";
            _renderedVersion = -1;
        }

        private void OnDisable()
        {
            HideAll();
        }

        private void OnDestroy()
        {
            DisposeLayer();
            _view?.Dispose();
            if (_instance == this) _instance = null;
        }
    }
}
