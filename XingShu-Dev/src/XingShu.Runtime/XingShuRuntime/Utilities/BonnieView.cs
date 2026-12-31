using System;
using System.Collections.Generic;
using FairyGUI;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// How far the case has come, on the board of the match: beside the portrait at the lower left. It says what every stage
// does while the pointer rests on it, or after a tap on a phone.
internal sealed class BonnieView
{
    // The subtitles look for it under this name.
    internal const string LayerName = "XINGSHU_BonnieStages";
    private const float Pinned = 6f, Pop = .28f, PopBy = .14f;

    private readonly BonnieSheet _sheet = new BonnieSheet();
    private readonly BonnieCard _card = new BonnieCard();
    private readonly BonniePainter _painter = new BonniePainter(), _cardPainter = new BonniePainter();
    private readonly BonnieSheet _cardSheet = new BonnieSheet();
    private readonly Func<string> _say;
    private readonly Func<GComponent, Vector2> _fill;
    private UIBattleInfoPanel _home;
    private GComponent _root;
    private BonnieScene _scene;
    private BonnieStyle _style;
    private StatsFade _fade;
    private float _scale, _pixel, _pinned, _popped, _askAgain;
    private bool _drawn, _figure, _aside, _fresh;

    internal BonnieView()
    {
        // The same ones every time: the tip tells by them who fills it.
        _say = Said;
        _fill = Fill;
    }

    // Where it is on the screen, whether it can be seen right now or not.
    internal PanelBox Box { get; private set; }

    internal bool Seen => _drawn && PanelParts.OnScreen(_root);

    // What there is to say, a few times in a second.
    internal void Show(UIBattleInfoPanel home, BonnieScene scene, BonnieStyle style, float size)
    {
        if (_home != home || PanelParts.Lost(_root, home)) Build(home);
        // The board is as wide as the screen without the notch, and so is the hand around its middle.
        float scale = BonniePlace.Scale(home.width, XingShuMobileUIHelper.IsMobile, size), pixel = PlayerPanelRows.Pixel;
        float x = PanelGrid.Snap(BonniePlace.Left, pixel), y = PanelGrid.Snap(home.height - BonniePlace.FromBottom, pixel);
        Rect at = home.TransformRect(new Rect(x, y, BonniePlace.Wide * scale, BonniePlace.High * scale), GRoot.inst);
        Box = new PanelBox(at.x, at.y, at.width, at.height);
        int[] figure = Figure();
        bool same = _drawn && _scene.Stage == scene.Stage && _scene.Target == scene.Target && _style == style && _scale == scale &&
            _pixel == pixel && _figure == (figure != null);
        if (same || !PlayerPanelRows.MayDraw())
        {
            if (_drawn && (_root.x != x || _root.y != y)) _root.SetXY(x, y);
            return;
        }
        if (_drawn && _scene.Stage >= 0 && scene.Stage > _scene.Stage) _popped = Time.unscaledTime;
        _scene = scene;
        _style = style;
        _scale = scale;
        _pixel = pixel;
        _figure = figure != null;
        BonnieLook.Of(style).Lay(_sheet, scene, figure, scale, pixel, Measure);
        _root.SetSize(_sheet.Box.W, _sheet.Box.H);
        _root.SetXY(x, y);
        _painter.Paint(_root, _sheet);
        _drawn = true;
    }

    // aside: something else needs the place for a while.
    internal void Aside(bool aside) => _aside = aside;

    // In every frame.
    internal void Frame()
    {
        if (!_drawn || PanelParts.Lost(_root, _home)) return;
        _fade.Step(_aside, Time.unscaledDeltaTime, _fresh);
        _fresh = false;
        float share = _fade.Share;
        PanelParts.Show(_root, share > 0f);
        if (_root.alpha != share) _root.alpha = share;
        float since = (Time.unscaledTime - _popped) / Pop, grown = since < 1f ? 1f + PopBy * (1f - since) * (1f - since) : 1f;
        if (_root.scaleX != grown) _root.SetScale(grown, grown);

        // During a story the game folds the board up.
        bool ready = share >= 1f && PlayerPanelRows.Clickable && PanelParts.OnScreen(_root) && _home.scaleX > .01f;
        // With a mouse the board below gets every click. A finger has to press something.
        _root.touchable = ready && Stage.touchScreen;
        if (!ready) _pinned = 0f;
        // This also lets the tip go on, which belongs to the column of the players.
        PlayerPanelRows.Find();
        if (ready && PanelTip.Free(this) && (Stage.touchScreen ? Time.unscaledTime < _pinned : PanelTip.Points(Box) && Bare()))
            PanelTip.Rest(this, Box, _say, _fill);
    }

    // No window and no card that has been pulled up lies over it, and the board is not being dragged.
    private bool Bare()
    {
        if (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2)) return false;
        GObject under = GRoot.inst.touchTarget;
        if (under == null) return true;
        while (under != null && under != _home) under = under.parent;
        return under != null;
    }

    internal void Drop()
    {
        PanelTip.Leave(this);
        PanelTip.ReleaseOwner(_fill);
        PanelParts.Drop(ref _root);
        _painter.Forget();
        _cardPainter.Forget();
        _home = null;
        _drawn = false;
        _pinned = 0f;
    }

    private void Build(UIBattleInfoPanel home)
    {
        Drop();
        _home = home;
        _root = new GComponent { name = LayerName, touchable = false, opaque = true, fairyBatching = true, visible = false };
        _root.SetPivot(.5f, .5f);
        XingShuOverlayInput.Protect(_root);
        _root.onClick.Add((EventCallback0)(() =>
        {
            if (!Stage.touchScreen) return;
            _pinned = Time.unscaledTime < _pinned ? 0f : Time.unscaledTime + Pinned;
        }));
        home.AddChild(_root);
        _popped = -Pop;
        _fresh = true;
    }

    // Whoever is playing her has loaded it already. Until it is there the rest is shown without it.
    private int[] Figure()
    {
        int[] figure = PlayerHeadFigure.Get(BonnieStagesRuntime.Head);
        if (figure == null && Time.unscaledTime >= _askAgain)
        {
            _askAgain = Time.unscaledTime + 5f;
            PlayerHeadFigure.Forget(BonnieStagesRuntime.Head);
        }
        return figure;
    }

    private static float Measure(string words, float size) => StatsRuler.Measure(words, false, size);

    // Only tells when it has to be drawn again.
    private string Said() => _drawn ? _scene.Stage + "/" + PlayerPanelRows.Pixel : null;

    private Vector2 Fill(GComponent into)
    {
        // It is read on a phone at arm's length as well.
        _card.Lay(_cardSheet, _scene.Stage, XingShuMobileUIHelper.IsMobile ? 1.4f : 1.1f, PlayerPanelRows.Pixel, Measure);
        _cardPainter.Paint(into, _cardSheet);
        return new Vector2(_cardSheet.Box.W, _cardSheet.Box.H);
    }
}

// Puts a sheet on the screen.
internal sealed class BonniePainter
{
    private readonly List<PanelLabel> _rimmed = new List<PanelLabel>(), _plain = new List<PanelLabel>();
    private GComponent _home, _words;
    private PanelCanvas _canvas;

    internal void Paint(GComponent home, BonnieSheet sheet)
    {
        if (_home != home || !PanelParts.Alive(_words) || _words.parent != home)
        {
            Forget();
            _home = home;
            _canvas = new PanelCanvas(home);
            _words = PanelParts.Group(home);
        }
        _canvas.Paint(sheet.Mesh, sheet.Bounds);
        int rimmed = 0, plain = 0;
        foreach (BonnieText text in sheet.Texts)
        {
            bool rim = text.Rim > 0f;
            PanelLabel label = rim ? Next(_rimmed, rimmed++, PanelInk.Ink) : Next(_plain, plain++, -1);
            float wide = label.Write(text.Words, text.Size, text.Color, text.Rim);
            label.Place(text.Middle ? text.X - wide * .5f : text.X, text.Baseline);
        }
        for (int i = rimmed; i < _rimmed.Count; i++) _rimmed[i].Hide();
        for (int i = plain; i < _plain.Count; i++) _plain[i].Hide();
        PanelParts.Finish(home);
    }

    internal void Forget()
    {
        _home = _words = null;
        _canvas = null;
        _rimmed.Clear();
        _plain.Clear();
    }

    private PanelLabel Next(List<PanelLabel> labels, int index, int rim)
    {
        if (index == labels.Count) labels.Add(new PanelLabel(_words, PanelLabel.Words, false, rim));
        return labels[index];
    }
}
