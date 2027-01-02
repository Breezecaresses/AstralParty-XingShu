using System;
using System.Collections.Generic;
using FairyGUI;
using GameLogic;
using party.model;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Part of the module "hero-tools" (角色专属): adds the native shop/relic eye hide-UI toggle
/// button to Emma's (Hero 308, 樱羽艾玛) card-selection popup (<see cref="LoseCardWindow"/> in
/// <c>ShowSelectCard</c> mode, <c>type.selectedIndex == 4</c>), allowing players to fold away
/// the modal backdrop and cards to pan the board, inspect monster positions, and check teammates.
/// Pure UI presentation toggle: never sends protocol requests or automates selections.
/// </summary>
[DefaultExecutionOrder(124)]
internal sealed class EmmaCardPeekRuntime : MonoBehaviour
{
    private const float IdlePollSeconds = 0.10f;
    private const string NativeTipFont = "JingNanBoBoHei";

    private static EmmaCardPeekRuntime _instance;
    private static bool _enabledLoaded;
    private static bool _enabledCached;

    private readonly PanelGuard _guard = new PanelGuard("emma card peek");
    private readonly List<GObject> _hiddenNativeChildren = new List<GObject>(8);

    private LoseCardWindow _attachedWindow;
    private UILoseCardWindow _attachedPane;
    private Controller _hideController;
    private bool _ownsHideController;
    private GButton _btnHide;
    private GButton _btnShow;
    private GTextField _txtHideTip;
    private bool _isHidden;
    private bool _paneWasOpaque;
    private float _lastPaneWidth = -1f;
    private float _lastPaneHeight = -1f;
    private double _nextIdlePollAt;

    private EventCallback0 _onHideClick;
    private EventCallback0 _onShowClick;
    private EventCallback0 _onTypeChanged;
    private System.Action _onWindowClose;

    internal static bool IsEnabled
    {
        get
        {
            if (!_enabledLoaded)
            {
                _enabledCached = XingShuConfigService.GetBool(
                    XingShuConfigKeys.EmmaCardPeekEnabled,
                    XingShuConfigKeys.EmmaCardPeekEnabledDefault);
                _enabledLoaded = true;
            }
            return _enabledCached;
        }
        set
        {
            _enabledCached = value;
            _enabledLoaded = true;
            XingShuConfigService.SetBool(XingShuConfigKeys.EmmaCardPeekEnabled, value);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._nextIdlePollAt = 0d;
                if (!value)
                {
                    _instance.DetachAndRestore();
                }
            }
        }
    }

    public static void Install(GameObject host)
    {
        if (host == null || !LauncherModules.CanLoad(nameof(EmmaCardPeekRuntime))) return;
        if (host.GetComponent<EmmaCardPeekRuntime>() == null)
        {
            host.AddComponent<EmmaCardPeekRuntime>();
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
        _onHideClick = OnHideButtonClicked;
        _onShowClick = OnShowButtonClicked;
        _onTypeChanged = OnLoseCardTypeChanged;
        _onWindowClose = OnLoseCardWindowClosed;
    }

    private void OnDisable()
    {
        DetachAndRestore();
    }

    private void OnDestroy()
    {
        if (_instance != this) return;
        DetachAndRestore();
        _instance = null;
    }

    private void LateUpdate()
    {
        if (!_guard.Ready) return;
        if ((_attachedWindow == null || !_isHidden) && ThinkingClock.RealSeconds() < _nextIdlePollAt) return;

        try
        {
            Tick();
        }
        catch (Exception ex)
        {
            DetachAndRestore();
            _guard.Report(ex);
        }
    }

    private void Tick()
    {
        bool moduleAllowed = LauncherModules.CanLoad(nameof(EmmaCardPeekRuntime));
        bool enabled = IsEnabled;
        if (!moduleAllowed || !enabled)
        {
            if (_attachedWindow != null) DetachAndRestore();
            _nextIdlePollAt = ThinkingClock.RealSeconds() + IdlePollSeconds;
            return;
        }

        bool inMatch = IsRunningBattleMatch(out int selfHeroId);
        LoseCardWindow win = inMatch ? FindActiveLoseCardWindow() : null;
        UILoseCardWindow pane = win != null ? win.contentPane as UILoseCardWindow : null;
        if (pane != null && pane.isDisposed) pane = null;

        int typeIndex = pane != null && pane.type != null ? pane.type.selectedIndex : -1;
        bool shouldAttach = EmmaCardPeekPolicy.ShouldAttach(moduleAllowed, enabled, inMatch, selfHeroId, typeIndex);

        if (!shouldAttach || win == null || pane == null)
        {
            if (_attachedWindow != null) DetachAndRestore();
            _nextIdlePollAt = ThinkingClock.RealSeconds() + IdlePollSeconds;
            return;
        }

        if (!ReferenceEquals(_attachedWindow, win) || !ReferenceEquals(_attachedPane, pane))
        {
            DetachAndRestore();
            Attach(win, pane);
        }

        SyncLayoutAndState();
        if (!_isHidden)
        {
            _nextIdlePollAt = ThinkingClock.RealSeconds() + IdlePollSeconds;
        }
    }

    private static bool IsRunningBattleMatch(out int selfHeroId)
    {
        selfHeroId = 0;
        if (!PlayerPanelRows.InMatch) return false;
        if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
        GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
        if (logic == null) return false;

        RoomInfo room = logic.room != null ? logic.room.curRoomInfo : null;
        if (room == null || room.info == null || room.info.Id <= 0 || room.State != Room.Types.State.Running)
        {
            return false;
        }

        BattleLogic battle = logic.battle;
        BattlePlayerData self = battle != null ? battle.GetSelfPlayerData() : null;
        if (self == null || self.player == null || self.player.Hero == null)
        {
            return false;
        }

        selfHeroId = self.player.Hero.HeroId;
        return true;
    }

    private static LoseCardWindow FindActiveLoseCardWindow()
    {
        GRoot root = GRoot.inst;
        if (root != null && !root.isDisposed)
        {
            for (int i = root.numChildren - 1; i >= 0; i--)
            {
                if (root.GetChildAt(i) is LoseCardWindow win
                    && !win.isDisposed
                    && win.isShowing
                    && win.visible
                    && win.onStage
                    && win.contentPane != null)
                {
                    return win;
                }
            }
        }
        if (SimpleSingletonProvider<UIManager>.hasInstance)
        {
            return ShownNativeWindows.Find<LoseCardWindow>(SimpleSingletonProvider<UIManager>.inst);
        }
        return null;
    }

    private void Attach(LoseCardWindow win, UILoseCardWindow pane)
    {
        _attachedWindow = win;
        _attachedPane = pane;
        _paneWasOpaque = pane.opaque;
        _isHidden = false;
        _hiddenNativeChildren.Clear();
        _lastPaneWidth = -1f;
        _lastPaneHeight = -1f;

        _hideController = pane.GetController(EmmaCardPeekPolicy.HideControllerName);
        if (_hideController == null)
        {
            _hideController = new Controller { name = EmmaCardPeekPolicy.HideControllerName };
            _hideController.AddPage("show");
            _hideController.AddPage("hide");
            pane.AddController(_hideController);
            _ownsHideController = true;
        }
        else
        {
            _ownsHideController = false;
        }
        _hideController.selectedIndex = 0;

        _txtHideTip = CreateHideTip(pane);
        pane.AddChild(_txtHideTip);

        _btnHide = CreateEyeButton(isShowButton: false);
        _btnHide.name = EmmaCardPeekPolicy.HideButtonChildName;
        _btnHide.title = EmmaCardPeekPolicy.HideButtonTitle;
        _btnHide.touchable = true;
        _btnHide.visible = true;
        _btnHide.onClick.Set(_onHideClick);
        pane.AddChild(_btnHide);

        _btnShow = CreateEyeButton(isShowButton: true);
        _btnShow.name = EmmaCardPeekPolicy.ShowButtonChildName;
        _btnShow.title = EmmaCardPeekPolicy.ShowButtonTitle;
        _btnShow.touchable = true;
        _btnShow.visible = false;
        _btnShow.onClick.Set(_onShowClick);
        pane.AddChild(_btnShow);

        if (win.onClose != null)
        {
            win.onClose.AddListener(_onWindowClose);
        }
        if (pane.type != null)
        {
            pane.type.onChanged.Add(_onTypeChanged);
        }
    }

    private void SyncLayoutAndState()
    {
        if (_attachedPane == null || _attachedPane.isDisposed)
        {
            DetachAndRestore();
            return;
        }

        if (_btnHide == null || _btnHide.isDisposed || _btnShow == null || _btnShow.isDisposed || _txtHideTip == null || _txtHideTip.isDisposed)
        {
            LoseCardWindow win = _attachedWindow;
            UILoseCardWindow pane = _attachedPane;
            DetachAndRestore();
            if (win != null && !win.isDisposed && pane != null && !pane.isDisposed)
            {
                Attach(win, pane);
            }
            else
            {
                return;
            }
        }

        float pw = _attachedPane.width;
        float ph = _attachedPane.height;
        if (Mathf.Abs(pw - _lastPaneWidth) > 0.5f || Mathf.Abs(ph - _lastPaneHeight) > 0.5f)
        {
            _lastPaneWidth = pw;
            _lastPaneHeight = ph;

            EmmaCardPeekPolicy.ComputeEyePosition(pw, ph, _btnHide.width, _btnHide.height, out float hx, out float hy);
            _btnHide.SetXY(hx, hy);

            EmmaCardPeekPolicy.ComputeEyePosition(pw, ph, _btnShow.width, _btnShow.height, out float sx, out float sy);
            _btnShow.SetXY(sx, sy);

            EmmaCardPeekPolicy.ComputeHideTipRect(pw, ph, out float tx, out float ty, out float tw, out float th);
            _txtHideTip.SetSize(tw, th);
            _txtHideTip.SetXY(tx, ty);
        }

        if (_txtHideTip.touchable) _txtHideTip.touchable = false;

        int topIndex = _attachedPane.numChildren - 1;
        if (topIndex >= 2)
        {
            if (_attachedPane.GetChildIndex(_btnShow) != topIndex)
            {
                _attachedPane.SetChildIndex(_btnShow, topIndex);
            }
            if (_attachedPane.GetChildIndex(_btnHide) != topIndex - 1)
            {
                _attachedPane.SetChildIndex(_btnHide, topIndex - 1);
            }
        }

        if (_isHidden)
        {
            if (_attachedPane.opaque) _attachedPane.opaque = false;
            if (_hideController != null && _hideController.selectedIndex != 1)
            {
                _hideController.selectedIndex = 1;
            }
            // Keep any newly visible native child hidden while folded.
            for (int i = 0; i < _attachedPane.numChildren; i++)
            {
                GObject child = _attachedPane.GetChildAt(i);
                if (child == null || child.isDisposed || IsOwnControl(child)) continue;
                if (child.visible)
                {
                    if (!_hiddenNativeChildren.Contains(child))
                    {
                        _hiddenNativeChildren.Add(child);
                    }
                    child.visible = false;
                }
            }
            NativeHideUiHelper.MaintainHiddenWindowPassthrough();
        }
    }

    private void OnHideButtonClicked()
    {
        SetHidden(true);
    }

    private void OnShowButtonClicked()
    {
        SetHidden(false);
    }

    private void OnLoseCardWindowClosed()
    {
        DetachAndRestore();
    }

    private void OnLoseCardTypeChanged()
    {
        if (_attachedPane == null || _attachedPane.isDisposed)
        {
            DetachAndRestore();
            return;
        }
        if (_attachedPane.type == null || _attachedPane.type.selectedIndex != EmmaCardPeekPolicy.SelectCardTypeIndex)
        {
            DetachAndRestore();
        }
    }

    private void SetHidden(bool hidden)
    {
        if (_attachedPane == null || _attachedPane.isDisposed) return;
        if (_isHidden == hidden) return;

        if (hidden)
        {
            _hiddenNativeChildren.Clear();
            int count = _attachedPane.numChildren;
            for (int i = 0; i < count; i++)
            {
                GObject child = _attachedPane.GetChildAt(i);
                if (child == null || child.isDisposed || IsOwnControl(child)) continue;
                if (child.visible)
                {
                    _hiddenNativeChildren.Add(child);
                    child.visible = false;
                }
            }

            _attachedPane.opaque = false;
            _isHidden = true;
            if (_hideController != null) _hideController.selectedIndex = 1;
            if (_btnHide != null && !_btnHide.isDisposed) _btnHide.visible = false;
            if (_btnShow != null && !_btnShow.isDisposed) _btnShow.visible = true;
            if (_txtHideTip != null && !_txtHideTip.isDisposed)
            {
                _txtHideTip.touchable = false;
                _txtHideTip.visible = true;
            }
            NativeHideUiHelper.MaintainHiddenWindowPassthrough();
        }
        else
        {
            RestoreNativeChildren(reapplyTypeController: false);
            _attachedPane.opaque = _paneWasOpaque;
            _isHidden = false;
            if (_hideController != null) _hideController.selectedIndex = 0;
            if (_btnHide != null && !_btnHide.isDisposed) _btnHide.visible = true;
            if (_btnShow != null && !_btnShow.isDisposed) _btnShow.visible = false;
            if (_txtHideTip != null && !_txtHideTip.isDisposed) _txtHideTip.visible = false;
        }
    }

    private void RestoreNativeChildren(bool reapplyTypeController)
    {
        for (int i = 0; i < _hiddenNativeChildren.Count; i++)
        {
            GObject child = _hiddenNativeChildren[i];
            if (child != null && !child.isDisposed)
            {
                child.visible = true;
            }
        }
        _hiddenNativeChildren.Clear();

        if (reapplyTypeController && _attachedPane != null && !_attachedPane.isDisposed && _attachedPane.type != null)
        {
            Controller typeCtrl = _attachedPane.type;
            int count = _attachedPane.numChildren;
            for (int i = 0; i < count; i++)
            {
                GObject child = _attachedPane.GetChildAt(i);
                if (child != null && !child.isDisposed && !IsOwnControl(child))
                {
                    child.HandleControllerChanged(typeCtrl);
                }
            }
        }
    }

    private void DetachAndRestore()
    {
        bool needReapplyType = _attachedPane != null
            && !_attachedPane.isDisposed
            && _attachedPane.type != null
            && _attachedPane.type.selectedIndex != EmmaCardPeekPolicy.SelectCardTypeIndex;

        RestoreNativeChildren(needReapplyType);
        if (_attachedPane != null && !_attachedPane.isDisposed)
        {
            _attachedPane.opaque = _paneWasOpaque;
        }
        _isHidden = false;

        if (_attachedWindow != null && !_attachedWindow.isDisposed && _attachedWindow.onClose != null)
        {
            _attachedWindow.onClose.RemoveListener(_onWindowClose);
        }
        if (_attachedPane != null && !_attachedPane.isDisposed && _attachedPane.type != null)
        {
            _attachedPane.type.onChanged.Remove(_onTypeChanged);
        }

        if (_hideController != null)
        {
            try
            {
                _hideController.selectedIndex = 0;
                if (_ownsHideController && _attachedPane != null && !_attachedPane.isDisposed)
                {
                    _attachedPane.RemoveController(_hideController);
                }
            }
            catch
            {
            }
        }

        DisposeInjectedObject(ref _btnHide);
        DisposeInjectedObject(ref _btnShow);
        DisposeInjectedObject(ref _txtHideTip);

        _hideController = null;
        _ownsHideController = false;
        _attachedWindow = null;
        _attachedPane = null;
        _lastPaneWidth = -1f;
        _lastPaneHeight = -1f;
    }

    private bool IsOwnControl(GObject obj)
    {
        return ReferenceEquals(obj, _btnHide)
            || ReferenceEquals(obj, _btnShow)
            || ReferenceEquals(obj, _txtHideTip)
            || EmmaCardPeekPolicy.IsInjectedControlName(obj.name);
    }

    private void DisposeInjectedObject<T>(ref T obj) where T : GObject
    {
        if (obj == null) return;
        try
        {
            if (!obj.isDisposed)
            {
                if (obj.parent != null)
                {
                    obj.parent.RemoveChild(obj, dispose: true);
                }
                else
                {
                    obj.Dispose();
                }
            }
        }
        catch
        {
        }
        obj = null;
    }

    private static GTextField CreateHideTip(UILoseCardWindow pane)
    {
        var tip = new GTextField
        {
            name = EmmaCardPeekPolicy.HideTipChildName,
            touchable = false,
            visible = false,
            autoSize = AutoSizeType.None,
            align = AlignType.Center,
            verticalAlign = VertAlignType.Top
        };

        TextFormat fmt = tip.textFormat;
        string font = NativeTipFont;
        if (pane != null && pane.txt_CardNum != null && !pane.txt_CardNum.isDisposed)
        {
            string cardFont = pane.txt_CardNum.textFormat != null ? pane.txt_CardNum.textFormat.font : null;
            if (!string.IsNullOrEmpty(cardFont))
            {
                font = cardFont;
            }
        }
        fmt.font = font;
        fmt.size = 40;
        fmt.color = Color.white;
        fmt.outline = 2f;
        fmt.outlineColor = Color.black;
        tip.textFormat = fmt;

        string text = null;
        try
        {
            text = UIHelper.GetLocal(EmmaCardPeekPolicy.HideTipLocalId, UIStringType.Message);
        }
        catch
        {
        }
        tip.text = !string.IsNullOrEmpty(text) ? text : EmmaCardPeekPolicy.FallbackHideTipText;
        return tip;
    }

    private static GButton CreateEyeButton(bool isShowButton)
    {
        string itemName = isShowButton ? EmmaCardPeekPolicy.ShowButtonItem : EmmaCardPeekPolicy.HideButtonItem;
        string url = isShowButton ? EmmaCardPeekPolicy.ShowButtonUrl : EmmaCardPeekPolicy.HideButtonUrl;

        try
        {
            if (UIPackage.GetByName(EmmaCardPeekPolicy.CommonInternalPackage) != null)
            {
                if (UIPackage.CreateObject(EmmaCardPeekPolicy.CommonInternalPackage, itemName) is GButton byName)
                {
                    return byName;
                }
            }
            if (UIPackage.CreateObjectFromURL(url) is GButton byUrl)
            {
                return byUrl;
            }
        }
        catch
        {
        }

        return CreateFallbackEyeButton(isShowButton);
    }

    /// <summary>
    /// Fallback GButton used only if Common_Internal is unavailable. Inherits FairyGUI.GButton
    /// so MapCameraNative.IsBlockingUiObject treats clicks on it as interactive UI.
    /// </summary>
    private static GButton CreateFallbackEyeButton(bool isShowButton)
    {
        var btn = new GButton { opaque = true };
        btn.SetSize(EmmaCardPeekPolicy.EyeWidth, EmmaCardPeekPolicy.EyeHeight);

        var bg = new GGraph { touchable = false };
        bg.SetSize(EmmaCardPeekPolicy.EyeWidth, EmmaCardPeekPolicy.EyeHeight);
        bg.DrawEllipse(
            EmmaCardPeekPolicy.EyeWidth,
            EmmaCardPeekPolicy.EyeHeight,
            isShowButton ? new Color(0.95f, 0.30f, 0.52f, 0.94f) : new Color(0.11f, 0.10f, 0.17f, 0.90f));
        btn.AddChild(bg);

        var label = new GTextField
        {
            touchable = false,
            autoSize = AutoSizeType.None,
            align = AlignType.Center,
            verticalAlign = VertAlignType.Middle
        };
        label.SetSize(EmmaCardPeekPolicy.EyeWidth, EmmaCardPeekPolicy.EyeHeight);
        TextFormat fmt = label.textFormat;
        fmt.size = 24;
        fmt.bold = true;
        fmt.color = Color.white;
        fmt.outline = 2f;
        fmt.outlineColor = Color.black;
        label.textFormat = fmt;
        label.text = isShowButton ? EmmaCardPeekPolicy.ShowButtonTitle : EmmaCardPeekPolicy.HideButtonTitle;
        btn.AddChild(label);

        return btn;
    }
}
