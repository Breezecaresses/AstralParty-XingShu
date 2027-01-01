#if XINGSHU_ANDROID_PREVIEW
using System;
using FairyGUI;
using UnityEngine;
using XingShu.Runtime;
using XingShu.Truth;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// Shows what HandsPhoneLook lays out, in the middle of the screen. Only on a phone: on a computer the launcher does this.
internal sealed class HandsPhonePage : StatsTouch
{
    // Where the report after a match is. The tips come above it.
    private const int SheetOrder = 340, Outside = 1;
    private const float Dim = .68f, FadeSeconds = .14f, DoneSeconds = 2.5f;
    // The code cannot be fetched while something else is on its way to the server, so that is tried for a while.
    private const float FetchSeconds = 6f, FetchAgain = .5f;

    private static HandsPhonePage _instance;

    private readonly PanelGuard _guard = new PanelGuard("hands page");
    private readonly HandsPhoneLook _look = new HandsPhoneLook(StatsRuler.Measure);
    // It has no players and no heads.
    private readonly StatsBoardData _nobody = new StatsBoardData();
    private GComponent _table;
    private GGraph _dim;
    private StatsPainter _painter;
    private HandsPhoneScene _laid;
    private StatsHit _laidHover;
    private int _laidIndex;
    private float _pixel, _unit = 1f, _shown, _doneUntil, _fetchUntil, _fetchNext;
    private HandsPhoneKey _done;
    private bool _open, _steps, _pressed, _laidOut;

    internal static void Open()
    {
        _instance ??= new HandsPhonePage();
        _instance._open = true;
        _instance._steps = _instance._pressed = false;
        _instance._done = HandsPhoneKey.None;
        _instance._fetchUntil = 0f;
        // It would lie behind the settings.
        XingShuUICenter.Close();
        XingShuRuntimeHost.LogLifecycle("[HandsPhonePage] opened; state=" + AndroidCloudHands.CurrentHandDiagnostic);
    }

    // In every frame, in a match or not.
    internal static void Tick()
    {
        HandsPhonePage page = _instance;
        if (page == null || !page._open && page._shown <= 0f || !page._guard.Ready) return;
        try
        {
            page.Run();
        }
        catch (Exception ex)
        {
            page._guard.Report(ex);
            page.Clear();
        }
    }

    internal static void Forget()
    {
        _instance?.Clear();
        _instance = null;
    }

    private void Run()
    {
        Build();
        Fetch();
        Point(_open);
        Lay();
        if (_painter.Due && PlayerPanelRows.MayDraw()) _painter.Work();
        _painter.Move(1f);
        Arrange();
    }

    private void Build()
    {
        if (_table != null && !_table.isDisposed && _table.parent == GRoot.inst) return;
        bool open = _open;
        Clear();
        _open = open;
        _table = new GComponent { name = "XINGSHU_HandsPhonePage", touchable = false, opaque = false, sortingOrder = SheetOrder };
        GRoot.inst.AddChild(_table);
        _table.AddChild(_dim = new GGraph { touchable = false, alpha = 0f });
        _painter = new StatsPainter(_table);
        Build("XINGSHU_HandsPhoneTouch", SheetOrder);
    }

    private void Clear()
    {
        Remove();
        PanelParts.Drop(ref _table);
        _dim = null;
        _painter = null;
        _open = _laidOut = false;
        _shown = 0f;
    }

    private HandsPhoneScene Now()
    {
        string code = AndroidCloudHands.PairingCommand;
        bool bound = AndroidCloudHands.IsBound;
        var scene = new HandsPhoneScene
        {
            State = AndroidCloudHands.CurrentHandDiagnostic, Bound = bound, Steps = _steps,
            Match = HandSessionLifecycle.ActiveRoomId() > 0L && HandCardDisplayManager.IsPVEMode() && !HandSessionLifecycle.Watching() && !HandSessionLifecycle.Replaying(),
            Code = code, Seconds = code != null ? AndroidCloudHands.PairingSecondsLeft : 0, Expired = AndroidCloudHands.PairingExpired,
            Done = Time.unscaledTime < _doneUntil ? _done : HandsPhoneKey.None
        };
        // The page itself already says what to do with a code, and with one that is too old.
        scene.Note = _pressed && code == null && !scene.Expired && scene.Binds ? AndroidCloudHands.Status : "";
        return scene;
    }

    private void Lay()
    {
        GRoot root = GRoot.inst;
        float pixel = PlayerPanelRows.Pixel;
        HandsPhoneScene scene = Now();
        if (_laidOut && _pixel == pixel && scene.Same(_laid) && _laidHover == Hover && _laidIndex == HoverIndex) return;
        _pixel = pixel;
        _laid = scene;
        _laidHover = Hover;
        _laidIndex = HoverIndex;
        _look.Tell(scene);
        var over = new StatsScene { Data = _nobody, Finger = true, Hover = Hover, HoverIndex = HoverIndex };
        _look.Lay(over, 1f / pixel);
        // The notch and the line at the bottom of some phones stay free. The middle of the screen is far from both.
        Rect safe = Screen.safeArea;
        float factor = GRoot.contentScaleFactor, wide = Mathf.Min(root.width, safe.width / factor), high = Mathf.Min(root.height, safe.height / factor);
        _unit = Math.Min(1f, Math.Min((wide - 2f * HandsPhoneLook.Edge) / HandsPhoneLook.Wide, (high - 2f * HandsPhoneLook.Edge) / _look.High));
        _painter.Take(_look, _nobody, _unit, pixel);
        _laidOut = true;
    }

    private void Arrange()
    {
        GRoot root = GRoot.inst;
        if (_dim.width != root.width || _dim.height != root.height) _dim.DrawRect(root.width, root.height, 0, Color.clear, PanelParts.Color(PanelInk.Black));
        float step = Time.unscaledDeltaTime / FadeSeconds;
        _dim.alpha = PanelGrid.Clamp(_dim.alpha + (_open ? step : -step) * Dim, 0f, Dim);
        _shown = PanelGrid.Clamp(_shown + (_open && (_shown > 0f || _painter.Ready) ? step : -step), 0f, 1f);
        Vector2 middle = Middle;
        _painter.Root.SetXY(middle.x, middle.y);
        _painter.Root.alpha = _shown;
        PanelParts.Show(_table, _open || _shown > 0f);
    }

    // Of what the notch leaves, seen from the top.
    private Vector2 Middle
    {
        get
        {
            Rect safe = Screen.safeArea;
            Vector2 at = GRoot.inst.GlobalToLocal(new Vector2(safe.center.x, Screen.height - safe.center.y));
            return new Vector2(PanelGrid.Snap(at.x, _pixel), PanelGrid.Snap(at.y, _pixel));
        }
    }

    protected override StatsArea Find(Vector2 at)
    {
        if (!_open || !_laidOut) return default;
        Vector2 middle = Middle;
        StatsArea area = _look.At((at.x - middle.x) / _unit, (at.y - middle.y) / _unit);
        // Beside it there is only the way back.
        return area.Hit != StatsHit.None ? area : new StatsArea { Hit = StatsHit.Close, Index = Outside };
    }

    protected override void Click(StatsArea area)
    {
        if (area.Hit == StatsHit.Close)
        {
            _open = false;
            return;
        }
        if (area.Hit != StatsHit.Open) return;
        switch ((HandsPhoneKey)area.Index)
        {
            case HandsPhoneKey.Close:
                _open = false;
                break;
            case HandsPhoneKey.Helper:
                Unbind();
                // With a code on its way the first press only takes that back.
                if (AndroidCloudHands.IsPairing) AndroidCloudHands.Toggle();
                AndroidCloudHands.Toggle();
                _fetchUntil = 0f;
                _pressed = true;
                break;
            case HandsPhoneKey.Code:
                Unbind();
                _fetchUntil = Time.unscaledTime + FetchSeconds;
                _fetchNext = 0f;
                _pressed = true;
                break;
            case HandsPhoneKey.Copy:
                if (AndroidCloudHands.PairingCommand == null) break;
                AndroidCloudHands.TriggerSecondaryAction();
                Done(HandsPhoneKey.Copy);
                break;
            case HandsPhoneKey.CopyHands:
                GUIUtility.systemCopyBuffer = HandsPhoneLook.HandsWords;
                Done(HandsPhoneKey.CopyHands);
                break;
            case HandsPhoneKey.Group:
                GUIUtility.systemCopyBuffer = HandsPhoneLook.QqGroup;
                Done(HandsPhoneKey.Group);
                break;
            case HandsPhoneKey.Steps:
                _steps = true;
                break;
            case HandsPhoneKey.Back:
                _steps = false;
                break;
            case HandsPhoneKey.Again:
                AndroidCloudHands.Toggle();
                Done(HandsPhoneKey.Again);
                break;
        }
    }

    // Another account than the one that is played with is bound.
    private static void Unbind()
    {
        if (AndroidCloudHands.IsBound) AndroidCloudHands.Disconnect();
    }

    private void Done(HandsPhoneKey key)
    {
        _done = key;
        _doneUntil = Time.unscaledTime + DoneSeconds;
    }

    private void Fetch()
    {
        float now = Time.unscaledTime;
        if (now >= _fetchUntil || now < _fetchNext) return;
        _fetchNext = now + FetchAgain;
        AndroidCloudHands.RenewPairingCode();
        // On its way, or there is no account yet: that is said below the keys.
        if (AndroidCloudHands.IsBound || AndroidCloudHands.PairingCommand != null || AndroidCloudHands.IsFetchingCode || XingShuRuntimeHost.CurrentLocalPlayerId <= 0L) _fetchUntil = 0f;
    }
}
#endif
