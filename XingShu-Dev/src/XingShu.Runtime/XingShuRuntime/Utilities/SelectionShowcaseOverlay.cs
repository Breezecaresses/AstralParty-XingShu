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

        // Independent Chip showcase settings (auto-close, scale, draggable position, lock)
        private bool _chipAutoHide = XingShuConfigKeys.ChipShowcaseAutoHideDefault;
        private int _chipAutoHideSec = XingShuConfigKeys.ChipShowcaseAutoHideSecDefault;
        private float _chipScale = XingShuConfigKeys.ChipShowcaseScaleDefault;
        private bool _chipPosCustom = XingShuConfigKeys.ChipShowcasePosCustomDefault;
        private float _chipPosX = XingShuConfigKeys.ChipShowcasePosXDefault;
        private float _chipPosY = XingShuConfigKeys.ChipShowcasePosYDefault;
        private bool _chipPosLocked = XingShuConfigKeys.ChipShowcasePosLockedDefault;

        // Independent Shop showcase settings (auto-close, scale, draggable position, lock)
        private bool _shopAutoHide = XingShuConfigKeys.ShopShowcaseAutoHideDefault;
        private int _shopAutoHideSec = XingShuConfigKeys.ShopShowcaseAutoHideSecDefault;
        private float _shopScale = XingShuConfigKeys.ShopShowcaseScaleDefault;
        private bool _shopPosCustom = XingShuConfigKeys.ShopShowcasePosCustomDefault;
        private float _shopPosX = XingShuConfigKeys.ShopShowcasePosXDefault;
        private float _shopPosY = XingShuConfigKeys.ShopShowcasePosYDefault;
        private bool _shopPosLocked = XingShuConfigKeys.ShopShowcasePosLockedDefault;
        private bool _shopSelfVendor = XingShuConfigKeys.ShopShowcaseSelfVendorDefault;
        private bool _shopSelfBuildShop = XingShuConfigKeys.ShopShowcaseSelfBuildShopDefault;
        private LandBuildShopWindow _dismissedFallbackBuildShopWin;

        // Live preview calibration state (lets user drag & scale from Settings anytime, even in Lobby)
        private SelectionShowcaseKind? _previewKind;
        // Shown for somebody else, who has the buttons and says when it ends.
        private bool _previewBare;
        private int _previewReopenTab = -1;
        private int _previewRevision;
        private bool _dragging;
        private SelectionShowcaseKind _activeGroupKind = SelectionShowcaseKind.RelicChoices;
        private bool _activeGroupCustomizable;

        private GComponent _layer;
        private GComponent _dragShield;
        private GComponent _panelGroup;
        private GTextField _closeText;
        private GTextField _previewStatusText;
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
            : SelectionShowcaseLayoutPolicy.ClampScale(XingShuConfigService.GetFloat(XingShuConfigKeys.SelectionShowcaseScale, XingShuConfigKeys.SelectionShowcaseScaleDefault));

        internal static bool ChipAutoHide => _instance != null
            ? _instance._chipAutoHide
            : ReadBoolWithLegacy(XingShuConfigKeys.ChipShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.ChipShowcaseAutoHideDefault);

        internal static int ChipAutoHideSeconds => _instance != null
            ? _instance._chipAutoHideSec
            : SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(XingShuConfigService.GetInt(XingShuConfigKeys.ChipShowcaseAutoHideSec, XingShuConfigKeys.ChipShowcaseAutoHideSecDefault));

        internal static float ChipScale => _instance != null
            ? _instance._chipScale
            : ReadScaleWithLegacy(XingShuConfigKeys.ChipShowcaseScale, XingShuConfigKeys.SelectionShowcaseScale, XingShuConfigKeys.ChipShowcaseScaleDefault);

        internal static bool ChipPosCustom => _instance != null
            ? _instance._chipPosCustom
            : XingShuConfigService.GetBool(XingShuConfigKeys.ChipShowcasePosCustom, XingShuConfigKeys.ChipShowcasePosCustomDefault);

        internal static float ChipPosX => _instance != null
            ? _instance._chipPosX
            : SelectionShowcaseLayoutPolicy.ClampRatio(XingShuConfigService.GetFloat(XingShuConfigKeys.ChipShowcasePosX, XingShuConfigKeys.ChipShowcasePosXDefault), XingShuConfigKeys.ChipShowcasePosXDefault);

        internal static float ChipPosY => _instance != null
            ? _instance._chipPosY
            : SelectionShowcaseLayoutPolicy.ClampRatio(XingShuConfigService.GetFloat(XingShuConfigKeys.ChipShowcasePosY, XingShuConfigKeys.ChipShowcasePosYDefault), XingShuConfigKeys.ChipShowcasePosYDefault);

        internal static bool ChipPosLocked => _instance != null
            ? _instance._chipPosLocked
            : XingShuConfigService.GetBool(XingShuConfigKeys.ChipShowcasePosLocked, XingShuConfigKeys.ChipShowcasePosLockedDefault);

        internal static bool ShopAutoHide => _instance != null
            ? _instance._shopAutoHide
            : ReadBoolWithLegacy(XingShuConfigKeys.ShopShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.ShopShowcaseAutoHideDefault);

        internal static int ShopAutoHideSeconds => _instance != null
            ? _instance._shopAutoHideSec
            : SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(XingShuConfigService.GetInt(XingShuConfigKeys.ShopShowcaseAutoHideSec, XingShuConfigKeys.ShopShowcaseAutoHideSecDefault));

        internal static float ShopScale => _instance != null
            ? _instance._shopScale
            : ReadScaleWithLegacy(XingShuConfigKeys.ShopShowcaseScale, XingShuConfigKeys.SelectionShowcaseScale, XingShuConfigKeys.ShopShowcaseScaleDefault);

        internal static bool ShopPosCustom => _instance != null
            ? _instance._shopPosCustom
            : XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowcasePosCustom, XingShuConfigKeys.ShopShowcasePosCustomDefault);

        internal static float ShopPosX => _instance != null
            ? _instance._shopPosX
            : SelectionShowcaseLayoutPolicy.ClampRatio(XingShuConfigService.GetFloat(XingShuConfigKeys.ShopShowcasePosX, XingShuConfigKeys.ShopShowcasePosXDefault), XingShuConfigKeys.ShopShowcasePosXDefault);

        internal static float ShopPosY => _instance != null
            ? _instance._shopPosY
            : SelectionShowcaseLayoutPolicy.ClampRatio(XingShuConfigService.GetFloat(XingShuConfigKeys.ShopShowcasePosY, XingShuConfigKeys.ShopShowcasePosYDefault), XingShuConfigKeys.ShopShowcasePosYDefault);

        internal static bool ShopPosLocked => _instance != null
            ? _instance._shopPosLocked
            : XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowcasePosLocked, XingShuConfigKeys.ShopShowcasePosLockedDefault);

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

        private static float ReadScaleWithLegacy(string key, string legacyKey, float defaultVal)
        {
            float raw = XingShuConfigService.HasKey(key)
                ? XingShuConfigService.GetFloat(key, defaultVal)
                : XingShuConfigService.GetFloat(legacyKey, defaultVal);
            return SelectionShowcaseLayoutPolicy.ClampScale(raw);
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

        internal static void SetScale(float value)
        {
            float clamped = SelectionShowcaseLayoutPolicy.ClampScale(value);
            XingShuConfigService.SetFloat(XingShuConfigKeys.SelectionShowcaseScale, clamped,
                SelectionShowcaseLayoutPolicy.ScaleMin, SelectionShowcaseLayoutPolicy.ScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._scale = clamped; _instance.InvalidateView(); }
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

        internal static void SetChipScale(float value)
        {
            float clamped = SelectionShowcaseLayoutPolicy.ClampScale(value);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ChipShowcaseScale, clamped,
                SelectionShowcaseLayoutPolicy.ScaleMin, SelectionShowcaseLayoutPolicy.ScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._chipScale = clamped; _instance._previewRevision++; _instance.InvalidateView(); }
        }

        internal static void SetChipPosition(float ratioX, float ratioY, bool custom)
        {
            float rx = SelectionShowcaseLayoutPolicy.ClampRatio(ratioX, XingShuConfigKeys.ChipShowcasePosXDefault);
            float ry = SelectionShowcaseLayoutPolicy.ClampRatio(ratioY, XingShuConfigKeys.ChipShowcasePosYDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ChipShowcasePosX, rx);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ChipShowcasePosY, ry);
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowcasePosCustom, custom);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._chipPosX = rx;
                _instance._chipPosY = ry;
                _instance._chipPosCustom = custom;
                _instance._previewRevision++;
                _instance.InvalidateView();
            }
        }

        internal static void SetChipPosLocked(bool locked)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ChipShowcasePosLocked, locked);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._chipPosLocked = locked; _instance._previewRevision++; _instance.InvalidateView(); }
        }

        internal static void ResetChipLayout()
        {
            SetChipPosition(XingShuConfigKeys.ChipShowcasePosXDefault, XingShuConfigKeys.ChipShowcasePosYDefault, false);
            SetChipScale(XingShuConfigKeys.ChipShowcaseScaleDefault);
            SetChipPosLocked(false);
            if (_instance != null) _instance.InvalidateView();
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

        internal static void SetShopScale(float value)
        {
            float clamped = SelectionShowcaseLayoutPolicy.ClampScale(value);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ShopShowcaseScale, clamped,
                SelectionShowcaseLayoutPolicy.ScaleMin, SelectionShowcaseLayoutPolicy.ScaleMax);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._shopScale = clamped; _instance._previewRevision++; _instance.InvalidateView(); }
        }

        internal static void SetShopPosition(float ratioX, float ratioY, bool custom)
        {
            float rx = SelectionShowcaseLayoutPolicy.ClampRatio(ratioX, XingShuConfigKeys.ShopShowcasePosXDefault);
            float ry = SelectionShowcaseLayoutPolicy.ClampRatio(ratioY, XingShuConfigKeys.ShopShowcasePosYDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ShopShowcasePosX, rx);
            XingShuConfigService.SetFloat(XingShuConfigKeys.ShopShowcasePosY, ry);
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowcasePosCustom, custom);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._shopPosX = rx;
                _instance._shopPosY = ry;
                _instance._shopPosCustom = custom;
                _instance._previewRevision++;
                _instance.InvalidateView();
            }
        }

        internal static void SetShopPosLocked(bool locked)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.ShopShowcasePosLocked, locked);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._shopPosLocked = locked; _instance._previewRevision++; _instance.InvalidateView(); }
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

        internal static void ResetShopLayout()
        {
            SetShopPosition(XingShuConfigKeys.ShopShowcasePosXDefault, XingShuConfigKeys.ShopShowcasePosYDefault, false);
            SetShopScale(XingShuConfigKeys.ShopShowcaseScaleDefault);
            SetShopPosLocked(false);
            if (_instance != null) _instance.InvalidateView();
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
            _instance._previewRevision++;
            _instance._dragging = false;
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
            _instance._dragging = false;
            _instance.HideLayer();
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
            _scale = SelectionShowcaseLayoutPolicy.ClampScale(XingShuConfigService.GetFloat(XingShuConfigKeys.SelectionShowcaseScale, XingShuConfigKeys.SelectionShowcaseScaleDefault));

            _chipAutoHide = ReadBoolWithLegacy(XingShuConfigKeys.ChipShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.ChipShowcaseAutoHideDefault);
            _chipAutoHideSec = SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(XingShuConfigService.GetInt(XingShuConfigKeys.ChipShowcaseAutoHideSec, XingShuConfigKeys.ChipShowcaseAutoHideSecDefault));
            _chipScale = ReadScaleWithLegacy(XingShuConfigKeys.ChipShowcaseScale, XingShuConfigKeys.SelectionShowcaseScale, XingShuConfigKeys.ChipShowcaseScaleDefault);
            _chipPosCustom = XingShuConfigService.GetBool(XingShuConfigKeys.ChipShowcasePosCustom, XingShuConfigKeys.ChipShowcasePosCustomDefault);
            _chipPosX = SelectionShowcaseLayoutPolicy.ClampRatio(XingShuConfigService.GetFloat(XingShuConfigKeys.ChipShowcasePosX, XingShuConfigKeys.ChipShowcasePosXDefault), XingShuConfigKeys.ChipShowcasePosXDefault);
            _chipPosY = SelectionShowcaseLayoutPolicy.ClampRatio(XingShuConfigService.GetFloat(XingShuConfigKeys.ChipShowcasePosY, XingShuConfigKeys.ChipShowcasePosYDefault), XingShuConfigKeys.ChipShowcasePosYDefault);
            _chipPosLocked = XingShuConfigService.GetBool(XingShuConfigKeys.ChipShowcasePosLocked, XingShuConfigKeys.ChipShowcasePosLockedDefault);

            _shopAutoHide = ReadBoolWithLegacy(XingShuConfigKeys.ShopShowcaseAutoHide, XingShuConfigKeys.SelectionShowcaseAutoHide, XingShuConfigKeys.ShopShowcaseAutoHideDefault);
            _shopAutoHideSec = SelectionShowcaseLayoutPolicy.ClampAutoHideSeconds(XingShuConfigService.GetInt(XingShuConfigKeys.ShopShowcaseAutoHideSec, XingShuConfigKeys.ShopShowcaseAutoHideSecDefault));
            _shopScale = ReadScaleWithLegacy(XingShuConfigKeys.ShopShowcaseScale, XingShuConfigKeys.SelectionShowcaseScale, XingShuConfigKeys.ShopShowcaseScaleDefault);
            _shopPosCustom = XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowcasePosCustom, XingShuConfigKeys.ShopShowcasePosCustomDefault);
            _shopPosX = SelectionShowcaseLayoutPolicy.ClampRatio(XingShuConfigService.GetFloat(XingShuConfigKeys.ShopShowcasePosX, XingShuConfigKeys.ShopShowcasePosXDefault), XingShuConfigKeys.ShopShowcasePosXDefault);
            _shopPosY = SelectionShowcaseLayoutPolicy.ClampRatio(XingShuConfigService.GetFloat(XingShuConfigKeys.ShopShowcasePosY, XingShuConfigKeys.ShopShowcasePosYDefault), XingShuConfigKeys.ShopShowcasePosYDefault);
            _shopPosLocked = XingShuConfigService.GetBool(XingShuConfigKeys.ShopShowcasePosLocked, XingShuConfigKeys.ShopShowcasePosLockedDefault);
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

        private float GetScaleForKind(SelectionShowcaseKind kind)
        {
            if (kind == SelectionShowcaseKind.RelicChoices) return _chipScale;
            if (kind == SelectionShowcaseKind.ShopCards) return _shopScale;
            return _scale;
        }

        private bool IsPositionCustomizable(SelectionShowcaseKind kind)
        {
            return kind == SelectionShowcaseKind.RelicChoices || kind == SelectionShowcaseKind.ShopCards;
        }

        private bool IsPositionLockedForKind(SelectionShowcaseKind kind)
        {
            if (kind == SelectionShowcaseKind.RelicChoices) return _chipPosLocked;
            if (kind == SelectionShowcaseKind.ShopCards) return _shopPosLocked;
            return true;
        }

        private void GetSavedPositionForKind(SelectionShowcaseKind kind, out bool custom, out float ratioX, out float ratioY)
        {
            if (kind == SelectionShowcaseKind.RelicChoices)
            {
                custom = _chipPosCustom;
                ratioX = _chipPosX;
                ratioY = _chipPosY;
                return;
            }
            if (kind == SelectionShowcaseKind.ShopCards)
            {
                custom = _shopPosCustom;
                ratioX = _shopPosX;
                ratioY = _shopPosY;
                return;
            }
            custom = false;
            ratioX = 0.50f;
            ratioY = 0.48f;
        }

        private void SaveDraggedPosition(SelectionShowcaseKind kind, float ratioX, float ratioY)
        {
            if (kind == SelectionShowcaseKind.RelicChoices)
            {
                SetChipPosition(ratioX, ratioY, true);
            }
            else if (kind == SelectionShowcaseKind.ShopCards)
            {
                SetShopPosition(ratioX, ratioY, true);
            }
        }

        private void ConfirmAndLockPosition(SelectionShowcaseKind kind, bool exitPreview)
        {
            if (_panelGroup != null && !_panelGroup.isDisposed && GRoot.inst != null && _panelGroup.width > 10f && _panelGroup.height > 10f)
            {
                float margin = 14f;
                SelectionShowcaseLayoutPolicy.ComputeNormalizedCenter(
                    GRoot.inst.width, GRoot.inst.height,
                    _panelGroup.x, _panelGroup.y,
                    _panelGroup.width, _panelGroup.height,
                    margin,
                    out float rx, out float ry);
                SaveDraggedPosition(kind, rx, ry);
            }

            if (kind == SelectionShowcaseKind.RelicChoices) SetChipPosLocked(true);
            else if (kind == SelectionShowcaseKind.ShopCards) SetShopPosLocked(true);

            if (exitPreview)
            {
                StopPositionPreview(reopenSettings: true);
            }
            else
            {
                InvalidateView();
            }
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
            if (GRoot.inst == null)
            {
                HideLayer();
                return;
            }

            bool inBattle = SimpleSingletonProvider<SceneManager>.hasInstance
                && SimpleSingletonProvider<SceneManager>.inst.currentType != null
                && SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle
                && SimpleSingletonProvider<GameLogicManager>.hasInstance;

            // Live position/size calibration preview works in both Lobby and Battle
            if (_previewKind.HasValue)
            {
                if (!_previewBare && Input.GetKeyDown(KeyCode.Escape))
                {
                    StopPositionPreview(reopenSettings: true);
                    return;
                }
                if (XingShuRuntime.UI.XingShuUICenter.IsOpen || (inBattle && IsLocalInteractiveModalBlocking()))
                {
                    if (_previewBare)
                    {
                        // It comes back as soon as the other thing is gone.
                        _dragging = false;
                        if (_layer != null && !_layer.isDisposed) _layer.visible = false;
                        return;
                    }
                    StopPositionPreview(reopenSettings: false);
                    return;
                }

                if (_dragging)
                {
                    return;
                }

                SelectionShowcaseKind pKind = _previewKind.Value;
                EnsureLayer();
                _layer.visible = true;

                bool screenChangedP = Mathf.Abs(_lastScreenW - GRoot.inst.width) > 1f
                    || Mathf.Abs(_lastScreenH - GRoot.inst.height) > 1f;
                string previewSig = $"PREVIEW:{(int)pKind}:{_previewRevision}:{Mathf.RoundToInt(GetScaleForKind(pKind) * 100f)}:{(IsPositionLockedForKind(pKind) ? 1 : 0)}";
                if (_renderedSig != previewSig || screenChangedP)
                {
                    _renderedSig = previewSig;
                    _renderedVersion = -2;
                    _lastScreenW = GRoot.inst.width;
                    _lastScreenH = GRoot.inst.height;
                    _lastCountdownSec = -1;
                    RebuildContent(BuildPreviewEntries(pKind), ThinkingClock.RealSeconds(), isPreview: true);
                }
                return;
            }

            if (!inBattle)
            {
                HideLayer();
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
                HideLayer();
                return;
            }

            // Defer cleanly while XingShu settings or local player's own interactive modal/fight is active.
            // Allow LandVendorWindow / LandBuildShopWindow through when self preview is enabled so we can dock cleanly without blocking buttons.
            if (XingShuRuntime.UI.XingShuUICenter.Covers || IsLocalInteractiveModalBlocking(allowLandVendor: allowSelfVendor, allowLandBuildShop: allowSelfBuildShop))
            {
                _dragging = false;
                if (_layer != null && !_layer.isDisposed) _layer.visible = false;
                return;
            }

            // Pause auto-hide expiration & DOM rebuild while the user is actively dragging the popup
            if (_dragging)
            {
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
                HideLayer();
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
                return;
            }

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
            if (isSelfVendor && vendorWin != null)
                _layer.sortingOrder = Math.Max(220, vendorWin.sortingOrder + 5);
            else if (isSelfBuildShop && buildShopWin != null)
                _layer.sortingOrder = Math.Max(220, buildShopWin.sortingOrder + 5);
            else
                _layer.sortingOrder = 220;
            _layer.visible = true;

            SelectionShowcaseKind leadKind = activeList[0].Kind;
            int storeVer = isFallbackBuildShop ? -3 : MatchProtocolObserver.Showcase.Version;
            bool screenChanged = Mathf.Abs(_lastScreenW - GRoot.inst.width) > 1f
                || Mathf.Abs(_lastScreenH - GRoot.inst.height) > 1f;
            bool lockedNow = IsPositionLockedForKind(leadKind);
            int scalePct = Mathf.RoundToInt(GetScaleForKind(leadKind) * 100f);
            bool autoHideNow = GetAutoHideForKind(leadKind);
            double autoHideSecNow = GetAutoHideSecondsForKind(leadKind);
            int modalAnchorBucket = isSelfVendor
                ? Mathf.RoundToInt(ResolveSelfVendorButtonTop(vendorWin) / 4f)
                : (isSelfBuildShop ? Mathf.RoundToInt(ResolveSelfBuildShopButtonRight(buildShopWin) / 4f) : 0);
            int selfModeTag = isSelfVendor ? 1 : (isSelfBuildShop ? 2 : 0);
            string sig = BuildActiveSignature(activeList, storeVer)
                + $"|{(lockedNow ? 1 : 0)}|{scalePct}|{(autoHideNow ? 1 : 0)}|{(int)autoHideSecNow}|{selfModeTag}|{modalAnchorBucket}";

            if (_renderedSig != sig || _renderedVersion != storeVer || screenChanged)
            {
                _renderedSig = sig;
                _renderedVersion = storeVer;
                _lastScreenW = GRoot.inst.width;
                _lastScreenH = GRoot.inst.height;
                _lastCountdownSec = -1;
                if (isSelfVendor)
                {
                    RebuildSelfVendorShowcase(activeList[0], vendorWin, XingShuMobileUIHelper.IsMobile);
                }
                else if (isSelfBuildShop)
                {
                    RebuildSelfBuildShopShowcase(activeList[0], buildShopWin, isFallbackBuildShop, XingShuMobileUIHelper.IsMobile);
                }
                else
                {
                    RebuildContent(activeList, realNow, isPreview: false);
                }
            }
            else if (!isSelfVendor && !isSelfBuildShop && autoHideNow && _closeText != null && !_closeText.isDisposed)
            {
                ComputeGroupStatus(activeList, out bool anyPending, out double maxFinishTs);
                if (!anyPending)
                {
                    int remain = SelectionShowcaseLayoutPolicy.ComputeRemainingCountdownSeconds(autoHideSecNow, realNow - maxFinishTs);
                    if (remain != _lastCountdownSec)
                    {
                        _lastCountdownSec = remain;
                        _closeText.text = $"点我关闭 ({remain}s)";
                    }
                }
            }
        }

        private static List<SelectionShowcaseEntry> BuildPreviewEntries(SelectionShowcaseKind kind)
        {
            if (kind == SelectionShowcaseKind.RelicChoices)
            {
                return new List<SelectionShowcaseEntry>(1)
                {
                    new SelectionShowcaseEntry
                    {
                        SequenceId = -101,
                        Kind = SelectionShowcaseKind.RelicChoices,
                        Round = 1,
                        PlayerId = -1,
                        PlayerName = "位置与大小预览",
                        HeroName = "按住拖动",
                        SeatIndex = 1,
                        SourceLabel = "筹码三选一",
                        ItemIds = new[] { 50018, 50019, 50020 },
                        SelectedSlots = new[] { false, true, false },
                        UnitPrice = -1,
                        IsPending = false,
                    }
                };
            }

            return new List<SelectionShowcaseEntry>(1)
            {
                new SelectionShowcaseEntry
                {
                    SequenceId = -102,
                    Kind = SelectionShowcaseKind.ShopCards,
                    Round = 1,
                    PlayerId = -1,
                    PlayerName = "位置与大小预览",
                    HeroName = "按住拖动",
                    SeatIndex = 1,
                    SourceLabel = "PVE商店",
                    ItemIds = new[] { 10001, 10002, 10007, 10008 },
                    SelectedSlots = new[] { false, false, true, false },
                    UnitPrice = 4,
                    FreeCardCount = 1,
                    IsPending = false,
                }
            };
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

        private static bool IsLocalInteractiveModalBlocking(bool allowLandVendor = false, bool allowLandBuildShop = false)
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
            var ui = SimpleSingletonProvider<UIManager>.inst;
            if (ShownNativeWindows.Find<FightWindow>(ui) != null) return true;
            if (ShownNativeWindows.Find<LoseCardWindow>(ui) != null) return true;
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
            _closeText = null;
            _previewStatusText = null;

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
            float targetScale = Mathf.Clamp(_shopScale, 0.55f, 1.15f);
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

            _activeGroupKind = SelectionShowcaseKind.ShopCards;
            _activeGroupCustomizable = false;
            _panelGroup.SetSize(groupW, groupH);
            _panelGroup.SetXY(gx, gy);
            _panelGroup.touchable = true;
            _panelGroup.opaque = false; // Click-through everywhere except the compact dismiss × button
            _panelGroup.StopDrag();
            _panelGroup.draggable = false;
            _panelGroup.dragBounds = null;

            if (_dragShield != null && !_dragShield.isDisposed)
            {
                _dragShield.visible = false;
                _dragShield.touchable = false;
                _dragShield.opaque = false;
            }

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
            _closeText = null;
            _previewStatusText = null;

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
            float userCap = Mathf.Clamp(_shopScale, 0.55f, 1.05f);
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

            _activeGroupKind = SelectionShowcaseKind.ShopCards;
            _activeGroupCustomizable = false;
            _panelGroup.SetSize(groupW, groupH);
            _panelGroup.SetXY(gx, gy);
            _panelGroup.touchable = true;
            _panelGroup.opaque = false;
            _panelGroup.StopDrag();
            _panelGroup.draggable = false;
            _panelGroup.dragBounds = null;

            if (_dragShield != null && !_dragShield.isDisposed)
            {
                _dragShield.visible = false;
                _dragShield.touchable = false;
                _dragShield.opaque = false;
            }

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
                && _dragShield != null && !_dragShield.isDisposed && _dragShield.parent == _layer
                && _panelGroup != null && !_panelGroup.isDisposed && _panelGroup.parent == _layer)
            {
                _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
                return;
            }
            DisposeLayer();
            _layer = new GComponent
            {
                name = "XINGSHU_SelectionShowcase",
                touchable = true,
                opaque = false, // Click-through outside showcase group so hand cards/board remain accessible
                sortingOrder = 220,
            };
            _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
            GRoot.inst.AddChild(_layer);

            // Dedicated input shield behind _panelGroup: active ONLY while unlocked/previewing so
            // dragging blocks MapCamera panning, while locked popups remain click-through on non-button areas.
            _dragShield = new GComponent
            {
                name = "XINGSHU_SelectionShowcase_DragShield",
                touchable = false,
                opaque = false,
                visible = false,
            };
            _dragShield.SetPivot(0f, 0f, false);
            XingShuOverlayInput.Protect(_dragShield);
            _dragShield.visible = false;
            _dragShield.touchable = false;
            _dragShield.opaque = false;
            _layer.AddChild(_dragShield);

            _panelGroup = new GComponent
            {
                name = "XINGSHU_SelectionShowcase_Group",
                touchable = true,
                opaque = false,
                draggable = false,
            };
            _panelGroup.SetPivot(0f, 0f, false);
            _panelGroup.onTouchBegin.Add((EventCallback1)(ctx =>
            {
                if (_panelGroup != null && _panelGroup.draggable) ctx?.StopPropagation();
            }));
            _panelGroup.onClick.Add((EventCallback1)(ctx =>
            {
                if (_panelGroup != null && _panelGroup.draggable) ctx?.StopPropagation();
            }));

            _panelGroup.onDragStart.Set((EventCallback0)OnGroupDragStart);
            _panelGroup.onDragMove.Set((EventCallback0)OnGroupDragMove);
            _panelGroup.onDragEnd.Set((EventCallback0)OnGroupDragEnd);

            _layer.AddChild(_panelGroup);
        }

        private void OnGroupDragStart()
        {
            if (!_activeGroupCustomizable && !_previewKind.HasValue) return;
            if (!_previewKind.HasValue && IsPositionLockedForKind(_activeGroupKind)) return;
            _dragging = true;
        }

        private void OnGroupDragMove()
        {
            if (!_dragging || _panelGroup == null || _panelGroup.isDisposed || GRoot.inst == null) return;
            float gx = _panelGroup.x;
            float gy = _panelGroup.y;
            const float margin = 14f;
            SelectionShowcaseLayoutPolicy.ClampDragPosition(
                GRoot.inst.width, GRoot.inst.height,
                _panelGroup.width, _panelGroup.height,
                margin, ref gx, ref gy);
            _panelGroup.SetXY(gx, gy);
            if (_dragShield != null && !_dragShield.isDisposed) _dragShield.SetXY(gx, gy);

            if (_previewStatusText != null && !_previewStatusText.isDisposed)
            {
                SelectionShowcaseLayoutPolicy.ComputeNormalizedCenter(
                    GRoot.inst.width, GRoot.inst.height,
                    gx, gy, _panelGroup.width, _panelGroup.height,
                    margin, out float rx, out float ry);
                int pct = Mathf.RoundToInt(GetScaleForKind(_activeGroupKind) * 100f);
                _previewStatusText.text = FormatPreviewStatusText(_activeGroupKind, pct, rx, ry);
            }
        }

        private void OnGroupDragEnd()
        {
            if (!_dragging) return;
            _dragging = false;
            if (_panelGroup == null || _panelGroup.isDisposed || GRoot.inst == null) return;
            float gx = _panelGroup.x;
            float gy = _panelGroup.y;
            const float margin = 14f;
            SelectionShowcaseLayoutPolicy.ComputeNormalizedCenter(
                GRoot.inst.width, GRoot.inst.height,
                gx, gy, _panelGroup.width, _panelGroup.height,
                margin, out float rx, out float ry);
            SelectionShowcaseLayoutPolicy.ClampDragPosition(
                GRoot.inst.width, GRoot.inst.height,
                _panelGroup.width, _panelGroup.height,
                margin, ref gx, ref gy);
            _panelGroup.SetXY(gx, gy);
            if (_dragShield != null && !_dragShield.isDisposed) _dragShield.SetXY(gx, gy);
            SaveDraggedPosition(_activeGroupKind, rx, ry);
        }

        private static string FormatPreviewStatusText(SelectionShowcaseKind kind, int scalePct, float rx, float ry)
        {
            string kindName = kind == SelectionShowcaseKind.RelicChoices ? "筹码弹窗" : "商店弹窗";
            return $"✥ {kindName}调整模式（按住任意位置拖动）· 大小 {scalePct}% · 位置 {Mathf.RoundToInt(rx * 100f)}%, {Mathf.RoundToInt(ry * 100f)}%";
        }

        private void ConfigurePanelGroupFrame(SelectionShowcaseKind kind, float groupW, float groupH, float defaultX, float defaultY, bool isPreview)
        {
            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;
            bool customizable = IsPositionCustomizable(kind);
            bool locked = !isPreview && IsPositionLockedForKind(kind);
            bool canDrag = (customizable && !locked) || isPreview;

            _activeGroupKind = kind;
            _activeGroupCustomizable = customizable;

            GetSavedPositionForKind(kind, out bool hasCustom, out float rx, out float ry);
            const float margin = 14f;
            SelectionShowcaseLayoutPolicy.ComputeGroupOrigin(
                rootW, rootH, groupW, groupH,
                defaultX, defaultY,
                hasCustom, rx, ry,
                margin,
                out float gx, out float gy);

            _panelGroup.SetSize(groupW, groupH);
            _panelGroup.SetXY(gx, gy);
            _panelGroup.touchable = true;
            _panelGroup.opaque = canDrag;
            if (!canDrag) _panelGroup.StopDrag();
            _panelGroup.draggable = canDrag;
            _panelGroup.dragBounds = canDrag
                ? new Rect(margin, margin, Math.Max(groupW, rootW - margin * 2f), Math.Max(groupH, rootH - margin * 2f))
                : (Rect?)null;

            if (_dragShield != null && !_dragShield.isDisposed)
            {
                _dragShield.SetSize(groupW, groupH);
                _dragShield.SetXY(gx, gy);
                _dragShield.visible = canDrag;
                _dragShield.touchable = canDrag;
                _dragShield.opaque = canDrag;
            }
        }

        private void RebuildContent(List<SelectionShowcaseEntry> entries, double realNow, bool isPreview)
        {
            if (_layer == null || _layer.isDisposed || _panelGroup == null || _panelGroup.isDisposed || entries == null || entries.Count == 0) return;
            _panelGroup.RemoveChildren(0, -1, true);
            _closeText = null;
            _previewStatusText = null;

            bool isMobile = XingShuMobileUIHelper.IsMobile;
            if (entries[0].Kind == SelectionShowcaseKind.RelicChoices)
            {
                RebuildOfficialRelicShowcase(entries, realNow, isMobile, isPreview);
                return;
            }

            if (entries.Count == 1)
            {
                RebuildSingleCardShowcase(entries[0], realNow, isMobile, isPreview);
            }
            else
            {
                RebuildMultiCardShowcase(entries, realNow, isMobile, isPreview);
            }
        }

        private void RebuildOfficialRelicShowcase(List<SelectionShowcaseEntry> entries, double realNow, bool isMobile, bool isPreview)
        {
            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;
            int rowCount = entries.Count;
            bool locked = !isPreview && IsPositionLockedForKind(SelectionShowcaseKind.RelicChoices);
            bool canDrag = !locked || isPreview;
            float targetScale = GetScaleForKind(SelectionShowcaseKind.RelicChoices);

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

            float dragBannerH = canDrag ? (isMobile ? 34f : 30f) : 0f;
            float dragBannerGap = canDrag ? 8f : 0f;
            float bottomBarH = isPreview ? (isMobile ? 54f : 46f) : (isMobile ? 48f : 42f);
            float bottomBarGap = 12f;

            float availW = rootW * (isMobile ? 0.94f : 0.90f);
            float availH = Math.Max(220f, rootH - 36f - dragBannerH - dragBannerGap - bottomBarH - bottomBarGap);

            float fitScaleW = availW / Math.Max(1f, rawRowW);
            float fitScaleH = availH / Math.Max(1f, rawTotalH);
            float maxCap = rowCount == 1 ? targetScale : Math.Min(targetScale, 0.90f);
            float scale = Mathf.Clamp(Mathf.Min(maxCap, Mathf.Min(fitScaleW, fitScaleH)), 0.36f, SelectionShowcaseLayoutPolicy.ScaleMax);

            float dispRowW = rawRowW * scale;
            float dispRowH = rawRowH * scale;
            float dispRowGap = rowGap * scale;
            float totalDispH = rowCount * dispRowH + Math.Max(0, rowCount - 1) * dispRowGap;

            float minBarW = isPreview ? (isMobile ? 640f : 560f) : (canDrag ? (isMobile ? 420f : 370f) : 200f);
            float groupW = Math.Min(rootW - 28f, Math.Max(dispRowW, minBarW));
            float contentOffsetX = Math.Max(0f, (groupW - dispRowW) * 0.5f);
            float contentTopY = dragBannerH + dragBannerGap;
            float groupH = contentTopY + totalDispH + bottomBarGap + bottomBarH;

            float topSafe = isMobile ? 76f : 84f;
            float bottomSafe = isMobile ? 116f : 120f;
            float defaultX = (rootW - groupW) * 0.5f;
            float defaultY = topSafe + Math.Max(0f, rootH - topSafe - bottomSafe - groupH) * 0.5f;

            ConfigurePanelGroupFrame(SelectionShowcaseKind.RelicChoices, groupW, groupH, defaultX, defaultY, isPreview);

            if (canDrag)
            {
                BuildTopDragBanner(SelectionShowcaseKind.RelicChoices, groupW, dragBannerH, isPreview, isMobile);
            }

            var shownIds = new List<long>(rowCount);
            for (int r = 0; r < rowCount; r++)
            {
                var entry = entries[r];
                shownIds.Add(entry.SequenceId);
                float ry = contentTopY + r * (dispRowH + dispRowGap);

                // Build canonical unscaled row container and scale uniformly so inline <img width='32'/> & text scale together cleanly
                var rowContainer = new GComponent
                {
                    touchable = rowCount > 1,
                    opaque = false,
                };
                rowContainer.SetSize(rawRowW, rawRowH);
                rowContainer.SetPivot(0f, 0f, false);
                rowContainer.SetScale(scale, scale);
                rowContainer.SetXY(contentOffsetX, ry);

                // Sleek dark translucent scrim (matches official RelicWindow backdrop contrast without clunky solid cards)
                Color scrimBorder = isPreview
                    ? new Color(0.22f, 0.85f, 0.65f, 0.88f)
                    : (entry.IsPending
                        ? new Color(0.96f, 0.80f, 0.34f, 0.52f)
                        : new Color(0.84f, 0.52f, 0.98f, 0.62f));
                AddBorderedRoundRect(rowContainer, 0f, 0f, rawRowW, rawRowH, isPreview ? 2.2f : 1.6f,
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
                    xBtn.onTouchBegin.Add((EventCallback1)(ctx => ctx?.StopPropagation()));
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

                _panelGroup.AddChild(rowContainer);
            }

            // Bottom action bar: preview calibration toolbar OR confirm-lock + close buttons
            float bottomY = contentTopY + totalDispH + bottomBarGap;
            if (isPreview)
            {
                if (!_previewBare) BuildPreviewControlBar(SelectionShowcaseKind.RelicChoices, groupW, bottomY, bottomBarH, isMobile);
            }
            else
            {
                BuildBottomActionBar(entries, shownIds, groupW, bottomY, bottomBarH, realNow, isMobile, canDrag);
            }
        }

        private void RebuildSingleCardShowcase(SelectionShowcaseEntry entry, double realNow, bool isMobile, bool isPreview)
        {
            int count = entry.ItemIds != null ? entry.ItemIds.Length : 0;
            if (count <= 0) return;

            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;
            bool customizable = IsPositionCustomizable(entry.Kind);
            bool locked = !isPreview && IsPositionLockedForKind(entry.Kind);
            bool canDrag = (customizable && !locked) || isPreview;
            float targetScale = GetScaleForKind(entry.Kind);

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

            float dragBannerH = canDrag ? (isMobile ? 34f : 30f) : 0f;
            float dragBannerGap = canDrag ? 8f : 0f;
            float headerAreaH = isMobile ? 42f : 38f;
            float cardPadX = canDrag ? 18f : 12f;
            float cardTopGap = 14f;
            float bottomBarH = isPreview ? (isMobile ? 54f : 46f) : (isMobile ? 48f : 42f);
            float bottomBarGap = 14f;

            float rawGap = count >= 5 ? 16f : (count == 4 ? 22f : 32f);
            float availW = rootW * (isMobile ? 0.92f : 0.88f) - cardPadX * 2f;
            float availH = Math.Max(180f, rootH - 48f - dragBannerH - dragBannerGap - headerAreaH - cardTopGap - bottomBarH - bottomBarGap);

            float totalRawW = cardViews.Count * baseCardW + (cardViews.Count - 1) * rawGap;
            float fitScaleW = availW / Math.Max(1f, totalRawW);
            float fitScaleH = availH / Math.Max(1f, baseCardH);
            float cardScale = Mathf.Clamp(Mathf.Min(targetScale, Mathf.Min(fitScaleW, fitScaleH)), 0.38f, SelectionShowcaseLayoutPolicy.ScaleMax);

            float dispW = baseCardW * cardScale;
            float dispH = baseCardH * cardScale;
            float gap = rawGap * Math.Min(1f, cardScale + 0.12f);
            float rowW = cardViews.Count * dispW + (cardViews.Count - 1) * gap;

            float minBarW = isPreview ? (isMobile ? 640f : 560f) : (canDrag ? (isMobile ? 420f : 370f) : 280f);
            float groupW = Math.Min(rootW - 28f, Math.Max(rowW + cardPadX * 2f, minBarW));
            float contentStartX = Math.Max(cardPadX, (groupW - rowW) * 0.5f);

            float headerTopY = dragBannerH + dragBannerGap;
            float rowY = headerTopY + headerAreaH + cardTopGap;
            float frameBottomY = rowY + dispH + (canDrag ? 14f : 0f);
            float bottomBarY = frameBottomY + bottomBarGap;
            float groupH = bottomBarY + bottomBarH;

            float defaultX = (rootW - groupW) * 0.5f;
            float defaultY = Math.Max(20f, rootH * 0.47f - groupH * 0.5f);

            ConfigurePanelGroupFrame(entry.Kind, groupW, groupH, defaultX, defaultY, isPreview);

            if (canDrag)
            {
                Color frameBorder = isPreview
                    ? new Color(0.22f, 0.85f, 0.65f, 0.88f)
                    : new Color(0.20f, 0.83f, 0.60f, 0.56f);
                AddBorderedRoundRect(_panelGroup, 0f, headerTopY - 4f, groupW, (frameBottomY - headerTopY) + 4f,
                    isPreview ? 2.0f : 1.5f, frameBorder, new Color(0.03f, 0.06f, 0.11f, 0.62f), 18f);
                BuildTopDragBanner(entry.Kind, groupW, dragBannerH, isPreview, isMobile);
            }

            // 1. Header pill above card row
            BuildHeaderPill(_panelGroup, entry, groupW * 0.5f, headerTopY + headerAreaH - 2f, groupW - 16f, isMobile);

            // 2. Native UICom_Card row with violet selection glow frame
            RenderCardSlots(_panelGroup, entry, cardViews, contentStartX, rowY, dispW, dispH, gap, cardScale, isMobile);

            // 3. Bottom action bar
            var singleList = new List<SelectionShowcaseEntry>(1) { entry };
            var singleIds = new List<long>(1) { entry.SequenceId };
            if (isPreview)
            {
                if (!_previewBare) BuildPreviewControlBar(entry.Kind, groupW, bottomBarY, bottomBarH, isMobile);
            }
            else
            {
                BuildBottomActionBar(singleList, singleIds, groupW, bottomBarY, bottomBarH, realNow, isMobile, canDrag);
            }
        }

        private void RebuildMultiCardShowcase(List<SelectionShowcaseEntry> entries, double realNow, bool isMobile, bool isPreview)
        {
            float rootW = GRoot.inst.width;
            float rootH = GRoot.inst.height;
            int rowCount = entries.Count;
            SelectionShowcaseKind kind = entries[0].Kind;
            bool customizable = IsPositionCustomizable(kind);
            bool locked = !isPreview && IsPositionLockedForKind(kind);
            bool canDrag = (customizable && !locked) || isPreview;
            float targetScale = GetScaleForKind(kind);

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

            float dragBannerH = canDrag ? (isMobile ? 34f : 30f) : 0f;
            float dragBannerGap = canDrag ? 8f : 0f;
            float rawGap = 24f;
            float headerStripH = 34f;
            float rowGap = 18f;
            float bottomBarH = isPreview ? (isMobile ? 54f : 46f) : (isMobile ? 48f : 42f);
            float bottomBarGap = 14f;
            float cardPadX = canDrag ? 16f : 12f;

            float rawW = maxCols * baseCardW + Math.Max(0, maxCols - 1) * rawGap;
            float availW = rootW * (isMobile ? 0.90f : 0.84f) - cardPadX * 2f;
            float availH = Math.Max(200f, rootH - 56f - dragBannerH - dragBannerGap - bottomBarH - bottomBarGap - rowCount * headerStripH - Math.Max(0, rowCount - 1) * rowGap);

            float fitScaleW = availW / Math.Max(1f, rawW);
            float fitScaleH = availH / Math.Max(1f, rowCount * baseCardH);
            float cardScale = Mathf.Clamp(Mathf.Min(targetScale, Mathf.Min(fitScaleW, fitScaleH)), 0.34f, 0.90f);

            float dispW = baseCardW * cardScale;
            float dispH = baseCardH * cardScale;
            float gap = rawGap * Math.Min(1f, cardScale + 0.12f);
            float maxRowW = maxCols * dispW + Math.Max(0, maxCols - 1) * gap;
            float eachBlockH = headerStripH + dispH;
            float totalCardsH = rowCount * eachBlockH + Math.Max(0, rowCount - 1) * rowGap;

            float minBarW = canDrag ? (isMobile ? 420f : 370f) : 280f;
            float groupW = Math.Min(rootW - 28f, Math.Max(maxRowW + cardPadX * 2f, minBarW));
            float contentTopY = dragBannerH + dragBannerGap;
            float bottomBarY = contentTopY + totalCardsH + bottomBarGap;
            float groupH = bottomBarY + bottomBarH;

            float defaultX = (rootW - groupW) * 0.5f;
            float defaultY = Math.Max(24f, (rootH - groupH) * 0.5f);

            ConfigurePanelGroupFrame(kind, groupW, groupH, defaultX, defaultY, isPreview);

            if (canDrag)
            {
                AddBorderedRoundRect(_panelGroup, 0f, contentTopY - 4f, groupW, totalCardsH + 14f, 1.5f,
                    new Color(0.20f, 0.83f, 0.60f, 0.56f), new Color(0.03f, 0.06f, 0.11f, 0.62f), 18f);
                BuildTopDragBanner(kind, groupW, dragBannerH, isPreview, isMobile);
            }

            float curY = contentTopY;
            var shownIds = new List<long>(rowCount);
            for (int r = 0; r < rowCount; r++)
            {
                var entry = entries[r];
                var views = allRowViews[r];
                shownIds.Add(entry.SequenceId);
                BuildHeaderPill(_panelGroup, entry, groupW * 0.5f, curY + headerStripH - 4f, groupW - 16f, isMobile);
                float rowW = views.Count * dispW + Math.Max(0, views.Count - 1) * gap;
                float startX = (groupW - rowW) * 0.5f;
                RenderCardSlots(_panelGroup, entry, views, startX, curY + headerStripH, dispW, dispH, gap, cardScale, isMobile);
                curY += eachBlockH + rowGap;
            }

            BuildBottomActionBar(entries, shownIds, groupW, bottomBarY, bottomBarH, realNow, isMobile, canDrag);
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

        private void BuildTopDragBanner(SelectionShowcaseKind kind, float groupW, float bannerH, bool isPreview, bool isMobile)
        {
            int pct = Mathf.RoundToInt(GetScaleForKind(kind) * 100f);
            float rx = 0.50f;
            float ry = 0.48f;
            if (_panelGroup != null && GRoot.inst != null && _panelGroup.width > 1f)
            {
                SelectionShowcaseLayoutPolicy.ComputeNormalizedCenter(
                    GRoot.inst.width, GRoot.inst.height,
                    _panelGroup.x, _panelGroup.y,
                    _panelGroup.width, _panelGroup.height,
                    14f, out rx, out ry);
            }
            string text = isPreview
                ? FormatPreviewStatusText(kind, pct, rx, ry)
                : "✥ 按住弹窗可拖动调整位置 · 满意后点下方「确认并锁定位置」";

            int fontSize = isMobile ? 15 : 13;
            var lbl = CreateLabel(text, fontSize, isPreview ? new Color(0.68f, 0.98f, 0.86f) : new Color(0.86f, 0.93f, 1f), bold: true);
            lbl.autoSize = AutoSizeType.Both;
            float pw = Mathf.Clamp(lbl.width + 28f, Math.Min(groupW, 240f), groupW);
            float px = (groupW - pw) * 0.5f;

            Color borderCol = isPreview
                ? new Color(0.20f, 0.86f, 0.64f, 0.88f)
                : new Color(0.42f, 0.72f, 0.98f, 0.70f);
            AddBorderedRoundRect(_panelGroup, px, 0f, pw, bannerH, 1.4f,
                borderCol, new Color(0.05f, 0.09f, 0.16f, 0.90f), bannerH * 0.5f);

            lbl.autoSize = AutoSizeType.Shrink;
            lbl.align = AlignType.Center;
            lbl.verticalAlign = VertAlignType.Middle;
            lbl.SetSize(pw - 16f, bannerH);
            lbl.SetXY(px + 8f, 0f);
            _panelGroup.AddChild(lbl);
            if (isPreview) _previewStatusText = lbl;
        }

        private void BuildHeaderPill(GComponent parent, SelectionShowcaseEntry entry, float centerX, float bottomY, float maxW, bool isMobile)
        {
            string accentHex = ResolveHeaderAccentHex(entry.Kind);
            int fontSize = isMobile ? 17 : 15;
            var txt = CreateLabel(BuildHeaderUbb(entry), fontSize, Color.white, bold: false, ubb: true);
            txt.autoSize = AutoSizeType.Both;
            float pw = Mathf.Clamp(txt.width + 32f, Math.Min(maxW, 220f), Math.Max(220f, maxW));
            float ph = Mathf.Max(isMobile ? 36f : 32f, txt.height + 12f);
            float px = Mathf.Clamp(centerX - pw * 0.5f, 4f, Math.Max(4f, parent.width - pw - 4f));
            float py = Math.Max(2f, bottomY - ph);

            Color borderCol = ParseHexColor(accentHex, Color.cyan);
            AddBorderedRoundRect(parent, px, py, pw, ph, 1.5f,
                new Color(borderCol.r, borderCol.g, borderCol.b, 0.78f),
                new Color(0.05f, 0.08f, 0.14f, 0.90f), ph * 0.5f);

            txt.autoSize = AutoSizeType.Shrink;
            txt.align = AlignType.Center;
            txt.verticalAlign = VertAlignType.Middle;
            txt.SetSize(pw - 18f, ph);
            txt.SetXY(px + 9f, py);
            parent.AddChild(txt);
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

        private GComponent CreatePillButton(
            string label,
            float w,
            float h,
            int fontSize,
            Color borderCol,
            Color fillCol,
            Color textCol,
            Action onClick,
            out GTextField textField)
        {
            var btn = new GComponent
            {
                touchable = true,
                opaque = true,
            };
            btn.SetSize(w, h);
            AddBorderedRoundRect(btn, 0f, 0f, w, h, 1.5f, borderCol, fillCol, h * 0.5f);

            textField = CreateLabel(label, fontSize, textCol, bold: true);
            textField.stroke = 2.0f;
            textField.strokeColor = new Color(0.03f, 0.04f, 0.08f, 0.98f);
            textField.autoSize = AutoSizeType.Shrink;
            textField.align = AlignType.Center;
            textField.verticalAlign = VertAlignType.Middle;
            textField.SetSize(w - 14f, h);
            textField.SetXY(7f, 0f);
            btn.AddChild(textField);

            btn.onTouchBegin.Add((EventCallback1)(ctx => ctx?.StopPropagation()));
            btn.onClick.Set((EventCallback0)delegate { onClick?.Invoke(); });
            return btn;
        }

        private void BuildPreviewControlBar(SelectionShowcaseKind kind, float groupW, float topY, float barH, bool isMobile)
        {
            int fontSize = isMobile ? 18 : 15;
            float gap = isMobile ? 10f : 8f;
            float smallW = isMobile ? 76f : 64f;
            float resetW = isMobile ? 112f : 96f;
            float confirmW = isMobile ? 196f : 168f;
            float doneW = isMobile ? 106f : 92f;
            float totalW = smallW * 2f + resetW + confirmW + doneW + gap * 4f;
            float scaleBar = totalW > groupW - 8f ? Math.Max(0.72f, (groupW - 8f) / totalW) : 1f;

            smallW *= scaleBar;
            resetW *= scaleBar;
            confirmW *= scaleBar;
            doneW *= scaleBar;
            gap *= scaleBar;
            totalW = smallW * 2f + resetW + confirmW + doneW + gap * 4f;

            float x = Math.Max(4f, (groupW - totalW) * 0.5f);
            SelectionShowcaseKind capKind = kind;

            var btnMinus = CreatePillButton("缩小 −", smallW, barH, fontSize,
                new Color(0.56f, 0.72f, 0.96f, 0.75f), new Color(0.08f, 0.13f, 0.22f, 0.90f), Color.white,
                () => AdjustKindScale(capKind, -0.05f), out _);
            btnMinus.SetXY(x, topY);
            _panelGroup.AddChild(btnMinus);
            x += smallW + gap;

            var btnPlus = CreatePillButton("放大 +", smallW, barH, fontSize,
                new Color(0.56f, 0.72f, 0.96f, 0.75f), new Color(0.08f, 0.13f, 0.22f, 0.90f), Color.white,
                () => AdjustKindScale(capKind, +0.05f), out _);
            btnPlus.SetXY(x, topY);
            _panelGroup.AddChild(btnPlus);
            x += smallW + gap;

            var btnReset = CreatePillButton("重置居中", resetW, barH, fontSize,
                new Color(0.95f, 0.76f, 0.36f, 0.80f), new Color(0.16f, 0.13f, 0.06f, 0.90f), new Color(1f, 0.94f, 0.76f),
                () =>
                {
                    if (capKind == SelectionShowcaseKind.RelicChoices)
                        SetChipPosition(XingShuConfigKeys.ChipShowcasePosXDefault, XingShuConfigKeys.ChipShowcasePosYDefault, false);
                    else
                        SetShopPosition(XingShuConfigKeys.ShopShowcasePosXDefault, XingShuConfigKeys.ShopShowcasePosYDefault, false);
                    InvalidateView();
                }, out _);
            btnReset.SetXY(x, topY);
            _panelGroup.AddChild(btnReset);
            x += resetW + gap;

            var btnConfirm = CreatePillButton("✓ 确认并锁定位置", confirmW, barH, fontSize,
                new Color(0.28f, 0.92f, 0.66f, 0.95f), new Color(0.06f, 0.34f, 0.24f, 0.94f), Color.white,
                () => ConfirmAndLockPosition(capKind, exitPreview: true), out _);
            btnConfirm.SetXY(x, topY);
            _panelGroup.AddChild(btnConfirm);
            x += confirmW + gap;

            var btnCancel = CreatePillButton("退出预览", doneW, barH, fontSize,
                new Color(1f, 1f, 1f, 0.42f), new Color(0.09f, 0.12f, 0.18f, 0.86f), new Color(0.90f, 0.94f, 1f),
                () => StopPositionPreview(reopenSettings: true), out _);
            btnCancel.SetXY(x, topY);
            _panelGroup.AddChild(btnCancel);
        }

        private void AdjustKindScale(SelectionShowcaseKind kind, float delta)
        {
            float next = Mathf.Round((GetScaleForKind(kind) + delta) * 20f) / 20f;
            if (kind == SelectionShowcaseKind.RelicChoices) SetChipScale(next);
            else if (kind == SelectionShowcaseKind.ShopCards) SetShopScale(next);
            else SetScale(next);
        }

        private void BuildBottomActionBar(
            List<SelectionShowcaseEntry> entries,
            List<long> shownIds,
            float groupW,
            float topY,
            float barH,
            double realNow,
            bool isMobile,
            bool showConfirmLock)
        {
            SelectionShowcaseKind leadKind = entries[0].Kind;
            bool autoHide = GetAutoHideForKind(leadKind);
            double autoHideSec = GetAutoHideSecondsForKind(leadKind);
            ComputeGroupStatus(entries, out bool anyPending, out double maxFinishTs);

            string label = "点我关闭";
            if (!anyPending && autoHide)
            {
                int remain = SelectionShowcaseLayoutPolicy.ComputeRemainingCountdownSeconds(autoHideSec, realNow - maxFinishTs);
                _lastCountdownSec = remain;
                label = $"点我关闭 ({remain}s)";
            }

            int closeFontSize = isMobile ? 22 : 20;
            float closeW = isMobile ? 210f : 186f;
            float lockW = isMobile ? 196f : 168f;
            float gap = isMobile ? 12f : 10f;

            var capturedIds = new List<long>(shownIds);
            var closeBtn = CreatePillButton(label, closeW, barH, closeFontSize,
                new Color(1f, 1f, 1f, 0.42f), new Color(0.05f, 0.08f, 0.14f, 0.78f), Color.white,
                () =>
                {
                    MatchProtocolObserver.Showcase.DismissMany(capturedIds);
                    InvalidateView();
                    HideLayer();
                },
                out _closeText);

            if (showConfirmLock)
            {
                float totalW = lockW + gap + closeW;
                float startX = Math.Max(4f, (groupW - totalW) * 0.5f);
                SelectionShowcaseKind capKind = leadKind;
                var lockBtn = CreatePillButton("✓ 确认并锁定位置", lockW, barH, isMobile ? 18 : 15,
                    new Color(0.28f, 0.92f, 0.66f, 0.92f), new Color(0.06f, 0.34f, 0.24f, 0.92f), Color.white,
                    () => ConfirmAndLockPosition(capKind, exitPreview: false),
                    out _);
                lockBtn.SetXY(startX, topY);
                closeBtn.SetXY(startX + lockW + gap, topY);
                _panelGroup.AddChild(lockBtn);
                _panelGroup.AddChild(closeBtn);
            }
            else
            {
                closeBtn.SetXY(Math.Max(4f, (groupW - closeW) * 0.5f), topY);
                _panelGroup.AddChild(closeBtn);
            }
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
            _dragging = false;
            if (_panelGroup != null && !_panelGroup.isDisposed) _panelGroup.StopDrag();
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
            _dragging = false;
            if (_panelGroup != null && !_panelGroup.isDisposed) _panelGroup.StopDrag();
            if (_layer != null && !_layer.isDisposed) _layer.Dispose();
            _layer = null;
            _dragShield = null;
            _panelGroup = null;
            _closeText = null;
            _previewStatusText = null;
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
