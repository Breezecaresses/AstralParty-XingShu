using System;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>Shows the slip of <see cref="SkipAskSlip"/> beside a button of the game, and hears when its own one is pressed.</summary>
internal sealed class SkipAskView : StatsTouch
{
    // From the tip to the button of the game.
    private const float Away = 4f, Margin = 4f;

    private readonly PanelGuard _guard = new PanelGuard("skip question");
    private readonly Action<SkipCost> _anyway;
    private GComponent _layer;
    private PanelCanvas _paper;
    private PanelLabel _say, _press;
    private SkipAskSlip _slip;
    private GObject _button;
    private SkipCost _what;
    private string _text, _drawn;
    private float _pixel;
    private bool _hot, _wanted, _shown;

    internal SkipAskView(Action<SkipCost> anyway) => _anyway = anyway;

    // Has to be said again in every frame for as long as the question is open.
    internal void Ask(SkipCost what, GObject button, string text)
    {
        _what = what;
        _button = button;
        _text = text;
        _wanted = true;
    }

    internal void Tick()
    {
        bool wanted = _wanted;
        _wanted = false;
        if (!wanted || !_guard.Ready)
        {
            if (_layer != null || _shown) Close();
            return;
        }
        try
        {
            Run();
        }
        catch (Exception ex)
        {
            _guard.Report(ex);
            Close();
        }
    }

    internal void Close()
    {
        _shown = _hot = _wanted = false;
        _button = null;
        _drawn = null;
        _paper = null;
        _say = _press = null;
        Remove();
        PanelParts.Drop(ref _layer);
    }

    private void Run()
    {
        // While the player looks at the board, the game folds the buttons away.
        _shown = GRoot.inst != null && PanelParts.OnScreen(_button);
        if (!_shown)
        {
            PanelParts.Show(_layer, false);
            Point(false);
            return;
        }
        GObject window = _button;
        while (window.parent != null && window.parent != GRoot.inst) window = window.parent;
        if (window is Window win && NativeHideUiHelper.IsWindowInHideUi(win))
        {
            _shown = false;
            PanelParts.Show(_layer, false);
            Point(false);
            return;
        }
        int order = window.sortingOrder + 1;
        if (PanelParts.Lost(_layer, GRoot.inst)) Build(order);
        else if (_layer.sortingOrder != order) _layer.sortingOrder = order;
        Build("XINGSHU_SkipAskTouch", order);
        Order(order);

        // The pointer is looked for where the slip was in the last frame.
        Point(true);
        float pixel = PlayerPanelRows.Pixel;
        bool hot = Hover == StatsHit.Open;
        if (_drawn != _text || _pixel != pixel || _hot != hot) Draw(pixel, hot);

        Vector2 corner = _button.pivotAsAnchor ? -Vector2.Scale(_button.pivot, _button.size) : Vector2.zero;
        Vector2 top = GRoot.inst.GlobalToLocal(_button.LocalToGlobal(corner));
        Vector2 foot = GRoot.inst.GlobalToLocal(_button.LocalToGlobal(corner + new Vector2(0f, _button.height)));
        PanelBox box = _slip.Bounds;
        float x = Mathf.Max(Mathf.Min(top.x, foot.x) - Away, Margin - box.X);
        float y = PanelGrid.Clamp((top.y + foot.y) * .5f, Margin - box.Y, GRoot.inst.height - Margin - box.Bottom);
        _layer.SetXY(PanelGrid.Snap(x, pixel), PanelGrid.Snap(y, pixel));
        PanelParts.Show(_layer, true);
    }

    private void Build(int order)
    {
        PanelParts.Drop(ref _layer);
        _layer = PanelParts.Layer(GRoot.inst, "XINGSHU_SkipAsk", order);
        _paper = new PanelCanvas(_layer);
        _say = new PanelLabel(_layer, PanelLabel.Words);
        _press = new PanelLabel(_layer, PanelLabel.Words);
        _drawn = null;
    }

    private void Draw(float pixel, bool hot)
    {
        _drawn = _text;
        _pixel = pixel;
        _hot = hot;
        _slip = SkipAskSlip.Sized(XingShuMobileUIHelper.IsMobile);
        float say = _say.Write(_text, _slip.SaySize, PanelInk.Ink);
        float press = _press.Write(_what == SkipCost.Shop ? SkipAskSlip.ShopAnyway : SkipAskSlip.MonsterAnyway, _slip.ButtonSize, PanelInk.Ink);
        _slip.Place(say, press);
        _paper.Mesh.Clear(pixel);
        _slip.Draw(_paper.Mesh, hot);
        _paper.Paint(_slip.Bounds);
        _say.Place(_slip.SayX, _slip.SayBaseline);
        _press.Place(_slip.ButtonX, _slip.ButtonBaseline);
        PanelParts.Finish(_layer);
    }

    protected override StatsArea Find(Vector2 at)
    {
        if (!_shown || _drawn == null || _layer == null || _layer.isDisposed) return default;
        float x = at.x - _layer.x, y = at.y - _layer.y;
        if (!_slip.Covers(x, y)) return default;
        return new StatsArea { Hit = _slip.OnButton(x, y) ? StatsHit.Open : StatsHit.Block, Index = (int)_what };
    }

    protected override void Click(StatsArea area)
    {
        if (area.Hit == StatsHit.Open) _anyway((SkipCost)area.Index);
    }
}
