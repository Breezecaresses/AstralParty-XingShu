using System;
using System.Collections.Generic;
using System.Globalization;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine;

// What our modules and plugins tell about one monster, on its native plate: the plate carries
// it along, hides it and fades it. Where everything goes is up to MonsterBadgeLayout, where
// the plate goes is up to MonsterHeadBadgeHost.
internal sealed class MonsterBadgeView
{
    // Com_PlayerInfo -> Com_Icon_Gold.gold, and Button_MonsterItem -> Com_Icon_Counter.atk
    private const string CoinUrl = "ui://xuaw6o8jmmmw3x", CounterUrl = "ui://xuaw6o8jbfwlq2s";
    // How long a change has to last before anything is drawn anew for it.
    private const float FadeSeconds = .12f, ScaleSeconds = .25f;
    // How long a place is kept for a head that is still loading.
    private const float PatientSeconds = 3f;
    // The odds can run through all colors. This often is enough for the eye.
    private const float TintSeconds = .05f;
    private const float OddsRim = 1.6f;

    // Each of the three is drawn as a whole. What it showed before stays until then, unless
    // nobody has seen it for a while.
    private sealed class Piece
    {
        internal GComponent Group;
        internal bool Wanted, Due, Drawn;

        internal void Change(bool wanted, bool keep)
        {
            Wanted = wanted;
            Due = wanted;
            if (!wanted || !keep) Drawn = false;
        }

        internal void Refresh() => PanelParts.Show(Group, Wanted && Drawn);
    }

    // Its own head: on its way, never come, or there.
    private enum Face { None, Nobody, Known }

    // Something the pointer can rest on.
    private sealed class Spot
    {
        internal readonly Func<string> Say;
        internal PanelBox Box;

        internal Spot(Func<string> say) => Say = say;
    }

    internal readonly UICom_AttrInfo Info;
    // Set by the host: whose plate it is, and its place among all of them.
    internal BattlePlayerData Owner;
    internal int Place;
    // Where it is, and where it goes from there.
    internal readonly BadgeStand Stand = new BadgeStand();
    internal int SeenInFrame = -1;
    // Until then it is left alone.
    internal float Paused;
    // Where the name with its index ends, and what the game has below the line under it.
    internal float NameRight { get; private set; }
    internal PanelBox Lower { get; private set; }

    private readonly GObject _locked;
    private readonly Piece _stripPiece = new Piece(), _paperPiece = new Piece(), _tapePiece = new Piece();
    private readonly BadgeStrip _strip = new BadgeStrip();
    private readonly BadgePaper _paper = new BadgePaper();
    private readonly Spot _headSpot, _dialSpot, _oddsSpot, _coinsSpot, _counterSpot, _turnSpot, _targetSpot, _stepsSpot, _diceSpot;
    private readonly Spot[] _spots;
    private readonly List<PanelCanvas> _rims = new List<PanelCanvas>(4), _heads = new List<PanelCanvas>(4);
    private readonly List<PanelLabel> _dice = new List<PanelLabel>(0);
    private GComponent _layer, _under, _over;
    private PanelCanvas _shade, _plate, _head, _sheet, _band;
    private PanelLabel _index, _indexWord, _word, _whole, _tail, _plus, _rounds, _distance, _unit, _stepWord, _number, _restWord, _restNumber;
    private PanelImage _coin, _counter;
    private NTexture _coinPicture, _counterPicture;
    private PanelWait _wait;
    private GTextField _text;

    private MonsterBadgeModel _model;
    private string _markup, _oddsHex;
    private BadgeValues _values;
    private BadgeSteps _steps;
    private PanelBox _tape, _originalBox;
    private Spot _rest;
    private Face _face;
    private float _faceFrom;
    private float _start, _pixel, _nextPixel, _pixelFrom, _fadeFrom, _facesFrom, _nextTint, _right;
    private float _userScale = 1f;
    private int _tapeLines, _originalLines, _oddsColor;
    private bool _hasHints, _skipHints, _tooWide;
    private string _originalTape;
    // Heads that are missing on the paper as it is, and -1 while it waits for them.
    private int _missing;
    private bool _faded, _hidden = true, _rimmed;

    internal MonsterBadgeView(UICom_AttrInfo info)
    {
        Info = info;
        _locked = info.GetChild("txt_LockHp"); // Not present on all channels.
        _spots = new[]
        {
            _headSpot = new Spot(SayHead), _dialSpot = new Spot(SayDial), _oddsSpot = new Spot(SayOdds), _coinsSpot = new Spot(SayCoins), _counterSpot = new Spot(SayCounter), _turnSpot = new Spot(SayTurn),
            _targetSpot = new Spot(SayTarget), _stepsSpot = new Spot(SaySteps), _diceSpot = new Spot(SayDice)
        };
    }

    // Everything above the line under the name, in the units of the plate. It is known as soon
    // as there is something new to tell, before that has been drawn.
    internal PanelBox Upper
    {
        get
        {
            float top = BadgePlate.NameTop;
            if (_stripPiece.Wanted) top = Math.Min(top, Strip.Y);
            if (_paperPiece.Wanted) top = Math.Min(top, Paper.Y);
            if (HasTape) top = Math.Min(top, Tape.Y);
            return new PanelBox(0f, top, _right, BadgePlate.Split - top);
        }
    }

    internal bool HasStrip => _stripPiece.Wanted;
    internal bool HasPaper => _paperPiece.Wanted;
    internal bool HasTape => _tapePiece.Wanted && (!_tooWide || _originalTape != null);
    internal PanelBox Strip => ScaleBox(_strip.Bounds, 0f, BadgePlate.NameTop, _userScale);
    internal PanelBox Paper => ScaleBox(_paper.Bounds, _start, BadgePlate.Split, _userScale);
    internal PanelBox Tape => ScaleBox((_tooWide ? _originalBox : _tape).Grow(3f), 0f, BadgePlate.NameTop, _userScale);

    private static PanelBox ScaleBox(PanelBox box, float ax, float ay, float scale)
    {
        if (box.W <= 0f || box.H <= 0f || Mathf.Abs(scale - 1f) < 0.0001f) return box;
        return new PanelBox(ax + (box.X - ax) * scale, ay + (box.Y - ay) * scale, box.W * scale, box.H * scale);
    }

    private PanelBox SpotBox(Spot spot)
    {
        bool paper = spot == _targetSpot || spot == _stepsSpot || spot == _diceSpot;
        return paper
            ? ScaleBox(spot.Box, _start, BadgePlate.Split, _userScale)
            : ScaleBox(spot.Box, 0f, BadgePlate.NameTop, _userScale);
    }

    private static bool Shown(GObject part) => part != null && !part.isDisposed && part.onStage && part.visible && part.alpha > .01f &&
        part.displayObject.visible;

    private static float Left(GObject part) => part.pivotAsAnchor ? part.x - part.pivotX * part.width : part.x;

    private static float Right(GObject part) => Left(part) + part.width;

    // What the game shows on the plate at this moment.
    internal void Measure()
    {
        GTextField hp = Info.txt_HP;
        NameRight = Shown(Info.txt_Number) ? Right(Info.txt_Number) + 6f : Right(Info.txt_Name) + 8f;
        // While the map is held, the HP goes to the left and has attack, defense and movement
        // beside it. Their room is always kept, or the plates would move with every click.
        float left = Info.graph_Line.x, right = left + 100f;
        if (Shown(hp))
        {
            GTextField last = Info.showMove?.selectedIndex > 0 ? Info.txt_Move : Info.txt_DEF;
            right = Math.Max(Info.txt_Name.width * .5f + hp.width, Right(last) - (Left(hp) - left));
        }
        float bottom = BadgePlate.Height;
        if (Shown(_locked)) bottom = Math.Max(bottom, _locked.y + _locked.height);
        GList buffs = Info.list_Buff;
        int count = Shown(buffs) ? buffs.numChildren : 0;
        if (count > 0)
        {
            GObject last = buffs.GetChildAt(count - 1);
            bottom = Math.Max(bottom, buffs.y + (last.y + last.height) * buffs.scaleY);
            // A second line of them means that the first one is full.
            right = Math.Max(right, buffs.x + (last.y > 1f ? buffs.width : last.x + last.width) * buffs.scaleX);
        }
        Lower = new PanelBox(left, BadgePlate.Split, right - left, bottom - BadgePlate.Split);
        _right = Math.Max(NameRight, Reach);
    }

    private float Reach => Math.Max(_stripPiece.Wanted ? Strip.Right : 0f,
        Math.Max(_paperPiece.Wanted ? Paper.Right : 0f, HasTape ? Tape.Right : 0f));

    // In every frame in which it can be seen: takes in what there is to tell. pixel: one pixel
    // of the screen in the units of the plate.
    internal void Bind(MonsterBadgeModel model, string markup, float pixel,
                       bool hasHints = false, string originalTape = null)
    {
        bool keep = !_hidden;
        if (PanelParts.Lost(_layer, Info)) Build();
        _hidden = false;
        float userScale = MonsterCooldownRuntime.Scale;
        bool scaleChanged = Mathf.Abs(userScale - _userScale) > 0.001f;
        if (scaleChanged)
        {
            _userScale = userScale;
            _pixel = _nextPixel = pixel / userScale;
        }
        // Both of them change every shape.
        bool all = scaleChanged | Settle(pixel / _userScale) | Fade();

        // The game writes under the HP that it takes no damage at all.
        if (Shown(_locked)) model.Knockback = null;
        // The number is the one beside the name, where a boss has none.
        model.Number = Shown(Info.txt_Number) ? Info.txt_Number.text : null;
        BadgeValues values = BadgeValues.Of(model);
        MonsterBadgeModel last = _model;
        bool hadStrip = _values.Any, hadHead = _values.Head;
        _model = model;
        Face face = Look(last.Avatar);
        if (all || !values.Same(_values) || model.Avatar != last.Avatar || model.Number != last.Number || model.Remaining != last.Remaining || model.Coins != last.Coins || model.Knockback != last.Knockback)
        {
            // A color that has been hard to see keeps its edge as long as the number is the same:
            // the one for 100 % can run through all colors.
            if (model.Knockback != last.Knockback) _rimmed = false;
            _values = values;
            FitStrip();
            _stripPiece.Change(values.Any, keep);
        }
        else if (model.KnockbackColor != _oddsHex && _stripPiece.Drawn && !_stripPiece.Due && Time.unscaledTime >= _nextTint) WriteOdds();
        if (_stripPiece.Wanted && (_wait.Over || Gone(_coinPicture) || Gone(_counterPicture) || face != _face)) _stripPiece.Due = true;
        _face = face;

        int missing = Missing(model.Hint, last.Hint);
        if (all || missing != _missing || _start != NameRight || !model.Walk.SameAs(last.Walk) || !model.Hint.SameAs(last.Hint))
            FitPaper(all, missing, last, keep);

        if (all || markup != _markup || hasHints != _hasHints || originalTape != _originalTape)
        {
            // Do not leave an old hint visible while a mixed tape waits for the draw budget.
            bool keepTape = keep && !_hasHints && !hasHints;
            _hasHints = hasHints;
            _skipHints = false;
            _originalTape = originalTape;
            _markup = markup;
            FitTape();
            _tapePiece.Change(!string.IsNullOrEmpty(markup), keepTape);
        }
        if (_tapePiece.Wanted)
        {
            // It goes on top of the strip and beside the head, which may have come or gone.
            if (hadStrip != _values.Any || hadHead != _values.Head) FitTape();
        }
        // A row wider than the entire screen cannot be rescued by moving
        // its owner. Keep its extra width out of the spread of nearby plates.
        _tooWide = _hasHints && ScaleBox(_tape.Grow(3f), 0f, BadgePlate.NameTop, _userScale).Right * Stand.ScaleX > Screen.width;
        ApplyUserScale();
        _right = Math.Max(NameRight, Reach);
        Refresh();
        PanelParts.Show(_layer, true);
    }

    private void ApplyUserScale()
    {
        float s = _userScale;
        if (_stripPiece.Group != null)
        {
            _stripPiece.Group.SetScale(s, s);
            _stripPiece.Group.SetXY(0f, BadgePlate.NameTop * (1f - s));
        }
        if (_paperPiece.Group != null)
        {
            _paperPiece.Group.SetScale(s, s);
            _paperPiece.Group.SetXY(_start * (1f - s), BadgePlate.Split * (1f - s));
        }
        if (_tapePiece.Group != null && _tapePiece.Wanted)
        {
            PositionTape();
        }
    }

    private void Refresh()
    {
        _stripPiece.Refresh();
        _paperPiece.Refresh();
        _tapePiece.Refresh();
    }

    private static bool Gone(NTexture picture) => picture != null && picture.disposed;

    // The scale of the plate follows the camera, and every step of it would change the size of
    // a pixel: until it rests, everything is only stretched.
    private bool Settle(float pixel)
    {
        float now = Time.unscaledTime;
        if (_pixel <= 0f)
        {
            _pixel = _nextPixel = pixel;
            return true;
        }
        if (Mathf.Abs(pixel - _nextPixel) > .001f * pixel)
        {
            _nextPixel = pixel;
            _pixelFrom = now;
            return false;
        }
        if (Mathf.Abs(pixel - _pixel) <= .01f * _pixel || now - _pixelFrom < ScaleSeconds) return false;
        _pixel = pixel;
        return true;
    }

    // The game makes a plate half transparent as long as an arrow is under it.
    private bool Fade()
    {
        bool faded = Info.alpha < .99f;
        if (faded == _faded)
        {
            _fadeFrom = Time.unscaledTime;
            return false;
        }
        if (Time.unscaledTime - _fadeFrom < FadeSeconds) return false;
        _faded = faded;
        return true;
    }

    // ---- where everything goes

    private void FitStrip()
    {
        var widths = new BadgeWidths();
        if (_values.Number)
        {
            widths.Number = BadgeRuler.Digits(_model.Number, BadgeStrip.IndexSize);
            widths.Unit = BadgeRuler.Words("号", BadgeStrip.UnitSize);
        }
        if (_values.Odds)
        {
            BadgeStrip.Split(_model.Knockback, out string whole, out string tail);
            widths.Word = BadgeRuler.Words("击飞", BadgeStrip.WordSize);
            widths.Whole = BadgeRuler.Digits(whole, BadgeStrip.WholeSize);
            widths.Tail = BadgeRuler.Digits(tail, BadgeStrip.TailSize);
        }
        if (_values.Turn > 0)
        {
            widths.Before = BadgeRuler.Words("第", BadgeStrip.TurnWordSize);
            widths.Turn = BadgeRuler.Digits(_values.Turn.ToString(), BadgeStrip.TurnSize);
            widths.After = BadgeRuler.Words("个", BadgeStrip.TurnWordSize);
        }
        if (_values.Coins) widths.Coins = BadgeRuler.Digits("+" + _model.Coins.Value, BadgeStrip.CoinsSize);
        _strip.Place(_values, widths, _pixel);
        _headSpot.Box = _strip.HeadCell;
        _dialSpot.Box = _strip.DialCell;
        _oddsSpot.Box = _strip.OddsCell;
        _coinsSpot.Box = _strip.CoinsCell;
        _counterSpot.Box = _strip.CounterCell;
        _turnSpot.Box = _strip.TurnCell;
    }

    // Its own head has a place on the strip from the start, and everything else does not wait for
    // it. One that never comes gets the same shape as on the paper.
    private Face Look(string last)
    {
        if (string.IsNullOrEmpty(_model.Avatar)) return Face.None;
        bool same = _model.Avatar == last;
        if (same && _face == Face.Known || PlayerHeadFigure.Get(_model.Avatar) != null) return Face.Known;
        if (!same) _faceFrom = Time.unscaledTime;
        return Time.unscaledTime - _faceFrom < PatientSeconds ? Face.None : Face.Nobody;
    }

    // The heads that cannot be drawn yet. Without all of them there is no paper: a target that
    // is still loading must not make another one look certain.
    private int Missing(MonsterRouteHint hint, MonsterRouteHint last)
    {
        if (!hint.Visible) return 0;
        bool same = SameFaces(hint, last);
        if (same && _missing == 0) return 0;
        int missing = 0;
        for (int i = 0; i < hint.Count; i++)
            if (PlayerHeadFigure.Get(hint[i].Avatar) == null) missing++;
        if (!same || _missing == 0) _facesFrom = Time.unscaledTime;
        // One that never comes gets a shape of its own. How far it is matters more.
        return missing > 0 && Time.unscaledTime - _facesFrom < PatientSeconds ? -1 : missing;
    }

    // Whether they look the same. A target that walks on is another tile, but not another head.
    private static bool SameFaces(MonsterRouteHint a, MonsterRouteHint b)
    {
        if (a.Count != b.Count || a.Visible != b.Visible) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Avatar != b[i].Avatar || a[i].Me != b[i].Me || a.StartsGroup(i) != b.StartsGroup(i)) return false;
        return true;
    }

    private static bool SameDice(MonsterWalk a, MonsterWalk b)
    {
        int count = a.Dice?.Length ?? 0;
        if (a.Walks != b.Walks || count != (b.Dice?.Length ?? 0)) return false;
        for (int i = 0; i < count; i++)
            if (a.Dice[i] != b.Dice[i]) return false;
        return true;
    }

    private void FitPaper(bool all, int missing, MonsterBadgeModel last, bool keep)
    {
        bool shows = _model.Hint.Visible && missing >= 0;
        BadgeSteps steps = BadgeSteps.Of(shows ? _model.Hint : default, _model.Walk);
        // On its way only numbers change. Everything else stays where it is.
        bool numbers = !all && missing == _missing && _start == NameRight && _paperPiece.Drawn && !_paperPiece.Due &&
            BadgePaper.SameShape(steps, _steps) && SameFaces(_model.Hint, last.Hint) && SameDice(_model.Walk, last.Walk);
        _steps = steps;
        _missing = missing;
        _start = NameRight;
        if (numbers)
        {
            WriteSteps();
            PanelParts.Finish(_paperPiece.Group);
            return;
        }
        _paper.Place(_model.Hint, shows, _model.Walk, steps, _start, BadgePaper.Cells(_pixel), _pixel,
            BadgeRuler.Digits("0", BadgePaper.NumberSize), BadgeRuler.Words("格", BadgePaper.WordSize), BadgeRuler.Words(steps.Word, BadgePaper.WordSize),
            steps.RestIsWord ? BadgeRuler.Words(steps.Rest, BadgePaper.WordSize) : BadgeRuler.Digits(steps.Rest, BadgePaper.RestSize));
        _targetSpot.Box = _stepsSpot.Box = _diceSpot.Box = default;
        for (int i = 0; i < _paper.Kinds.Count; i++)
        {
            Spot spot = _paper.Kinds[i] == BadgePaneKind.Steps ? _stepsSpot : _paper.Kinds[i] == BadgePaneKind.Dice ? _diceSpot : _targetSpot;
            spot.Box = BadgePlate.Union(spot.Box, _paper.Cell(i));
        }
        _paperPiece.Change(_paper.Any, keep);
    }

    // Keep measuring the full tape. Otherwise a crowded hint alternates between
    // fitting and not fitting on consecutive frames. Old badges retain their space.
    internal void ResolveHints(MonsterBadgePlacement screen)
    {
        if (!_hasHints || _hidden) return;
        PlateBox area = Stand.InPixels(Tape);
        bool skip = _tooWide || !(area.X >= 0f && area.Y >= 0f && area.Right <= Screen.width &&
                      area.Bottom <= Screen.height) || screen.IntersectsHud(area);
        if (skip && _originalTape == null)
        {
            _skipHints = true;
            _tapePiece.Due = _tapePiece.Drawn = false;
            _tapePiece.Refresh();
            return;
        }
        if (_skipHints == skip) return;
        _skipHints = skip;
        PositionTape();
        _tapePiece.Change(true, false);
        _tapePiece.Refresh();
    }

    private void PositionTape()
    {
        if (_tapePiece.Group == null) return;
        PanelBox box = _skipHints && _originalTape != null ? _originalBox : _tape;
        float s = _userScale;
        float parentPixel = _pixel * s;
        float cx = box.MiddleX * s;
        float cy = BadgePlate.NameTop + (box.MiddleY - BadgePlate.NameTop) * s;
        _tapePiece.Group.SetScale(s, s);
        _tapePiece.Group.SetXY(PanelGrid.Snap(cx, parentPixel), PanelGrid.Snap(cy, parentPixel));
    }

    private void FitTape()
    {
        if (string.IsNullOrEmpty(_markup)) return;
        Vector2 size = BadgeRuler.Markup(_markup);
        _tapeLines = Math.Max(1, Mathf.RoundToInt(size.y / BadgeTape.LineHeight));
        _tape = BadgeTape.Place(size.x, _tapeLines, _values.Any, _strip.HeadEnd);
        if (_originalTape != null)
        {
            size = BadgeRuler.Markup(_originalTape);
            _originalLines = Math.Max(1, Mathf.RoundToInt(size.y / BadgeTape.LineHeight));
            _originalBox = BadgeTape.Place(size.x, _originalLines, _values.Any, _strip.HeadEnd);
        }
    }

    // ---- how it is drawn

    private void Build()
    {
        PanelParts.Drop(ref _layer);
        _layer = PanelParts.Layer(Info, "XINGSHU_MonsterBadge", 1);
        _stripPiece.Group = PanelParts.Group(_layer);
        _paperPiece.Group = PanelParts.Group(_layer);
        _tapePiece.Group = PanelParts.Group(_layer);
        _plate = _sheet = _band = null;
        _rims.Clear();
        _heads.Clear();
        _dice.Clear();
        _stripPiece.Due = _stripPiece.Wanted;
        _paperPiece.Due = _paperPiece.Wanted;
        _tapePiece.Due = _tapePiece.Wanted;
        _stripPiece.Drawn = _paperPiece.Drawn = _tapePiece.Drawn = false;
        _coinPicture = _counterPicture = null;
        _wait = default;
    }

    // Draws one of the three, if there is one to draw, and tells how much work that was.
    internal int Draw()
    {
        if (_hidden || _layer == null) return 0;
        Piece piece = _stripPiece.Due ? _stripPiece : _paperPiece.Due ? _paperPiece : _tapePiece.Due ? _tapePiece : null;
        if (piece == null) return 0;
        // Also if it fails: it would fail again in the next frame. It is missing then, until
        // there is something else to draw.
        piece.Due = piece.Drawn = false;
        int work = piece == _stripPiece ? DrawStrip() : piece == _paperPiece ? DrawPaper() : DrawTape();
        PanelParts.Finish(piece.Group);
        piece.Drawn = true;
        piece.Refresh();
        return work;
    }

    private int DrawStrip()
    {
        if (_plate == null)
        {
            // The dark line around its head goes under the strip, the head itself on top of it.
            GComponent group = _stripPiece.Group;
            _shade = new PanelCanvas(group);
            _plate = new PanelCanvas(group);
            _head = new PanelCanvas(group);
            _index = new PanelLabel(group, PanelLabel.Digits);
            _indexWord = new PanelLabel(group, PanelLabel.Words);
            _word = new PanelLabel(group, PanelLabel.Words);
            _whole = new PanelLabel(group, PanelLabel.Digits, false, PanelInk.Edge);
            _tail = new PanelLabel(group, PanelLabel.Digits, false, PanelInk.Edge);
            _coin = new PanelImage(group);
            _plus = new PanelLabel(group, PanelLabel.Digits);
            _counter = new PanelImage(group);
            _rounds = new PanelLabel(group, PanelLabel.Digits);
        }
        _plate.Mesh.Clear(_pixel);
        BadgeDraw.Strip(_plate.Mesh, _strip, _values, _faded);
        _plate.Paint(_strip.Bounds.Grow(1f));

        string avatar = _face == Face.None ? null : _model.Avatar;
        float cell = BadgeStrip.Cells(_pixel);
        int work = _plate.Mesh.Vertices.Count;
        work += Head(_shade, _strip.Head.X, _strip.Head.Y, _faded ? null : avatar, cell, BadgeStrip.Edge + BadgeStrip.Line, BadgeHeads.ShadeOnly);
        work += Head(_head, _strip.Head.X, _strip.Head.Y, avatar, cell, BadgeStrip.Edge, _faded ? BadgeHeads.HeadOnly : PanelInk.Edge);
        if (_values.Turn > 0) WriteTurn();
        else
        {
            _index.Write(_values.Number ? _model.Number : "", BadgeStrip.IndexSize, PanelInk.Text);
            _index.Place(_strip.IndexX, _strip.Baseline(BadgeStrip.IndexSize));
            _indexWord.Write(_values.Number ? "号" : "", BadgeStrip.UnitSize, _faded ? PanelInk.Text : PanelInk.Soft);
            _indexWord.Place(_strip.UnitX, _strip.WordBaseline);

            _word.Write(_values.Odds ? "击飞" : "", BadgeStrip.WordSize, _faded ? PanelInk.Text : PanelInk.Soft);
            _word.Place(_strip.WordX, _strip.WordBaseline);
        }
        WriteOdds();
        _whole.Place(_strip.WholeX, _strip.Baseline(BadgeStrip.WholeSize));
        _tail.Place(_strip.TailX, _strip.Baseline(BadgeStrip.WholeSize));

        _wait.Begin();
        _coinPicture = _values.Coins ? _wait.Need(PlayerPanelArt.Icon(CoinUrl)) : null;
        _coin.Show(_coinPicture, PlayerPanelArt.Fit(_coinPicture, _strip.Coin));
        _plus.Write(_values.Coins ? "+" + _model.Coins.Value : "", BadgeStrip.CoinsSize, PanelInk.Text);
        _plus.Place(_strip.CoinsX, _strip.Baseline(BadgeStrip.CoinsSize));
        _counterPicture = _values.Counter ? _wait.Need(PlayerPanelArt.Icon(CounterUrl)) : null;
        _counter.Show(_counterPicture, PlayerPanelArt.Fit(_counterPicture, _strip.CounterIcon));

        string left = _values.Dial == StripDial.Cooling ? _model.Remaining.Value.ToString() : "";
        int size = BadgeStrip.DialSize(left.Length);
        float wide = _rounds.Write(left, size, PanelInk.Text);
        _rounds.Place(_strip.DialX - wide * .5f, _strip.Baseline(size));
        return work;
    }

    private void WriteTurn()
    {
        int ink = _values.Acts ? PanelInk.Edge : PanelInk.Ink;
        float words = _strip.Middle + BadgeStrip.TurnWordSize * PanelLabel.HalfWord;
        _word.Write("第", BadgeStrip.TurnWordSize, ink);
        _word.Place(_strip.BeforeX, words);
        _index.Write(_values.Turn.ToString(), BadgeStrip.TurnSize, ink);
        _index.Place(_strip.TurnX, _strip.Baseline(BadgeStrip.TurnSize));
        _indexWord.Write("个", BadgeStrip.TurnWordSize, ink);
        _indexWord.Place(_strip.AfterX, words);
    }

    // Its color can change in every frame, and nothing else has to be drawn for that.
    private void WriteOdds()
    {
        string whole = "", tail = "";
        _oddsHex = _model.KnockbackColor;
        _nextTint = Time.unscaledTime + TintSeconds;
        if (_values.Odds)
        {
            BadgeStrip.Split(_model.Knockback, out whole, out tail);
            // Half transparent, everything can be seen through everything, and of all colors only
            // white stands out.
            _oddsColor = _faded ? PanelInk.Text : Rgb(_oddsHex);
            _rimmed |= BadgeStrip.Sinks(_oddsColor) || whole == "100" && MonsterKillProbability.AutoColorEnabled && MonsterKillProbability.Rainbow100Enabled;
        }
        float rim = _rimmed && !_faded ? OddsRim : 0f;
        _whole.Write(whole, BadgeStrip.WholeSize, _oddsColor, rim);
        _tail.Write(tail, BadgeStrip.TailSize, _oddsColor, rim);
    }

    private static int Rgb(string hex) => hex != null && hex.Length >= 7 && hex[0] == '#' &&
        int.TryParse(hex.Substring(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb) ? rgb : PanelInk.Text;

    private int DrawPaper()
    {
        if (_sheet == null)
        {
            // The ink around the heads goes under the paper, the heads themselves on top of it.
            GComponent group = _paperPiece.Group;
            _under = PanelParts.Group(group);
            _sheet = new PanelCanvas(group);
            _over = PanelParts.Group(group);
            _distance = new PanelLabel(group, PanelLabel.Digits);
            _unit = new PanelLabel(group, PanelLabel.Words);
            _stepWord = new PanelLabel(group, PanelLabel.Words);
            _number = new PanelLabel(group, PanelLabel.Digits);
            _restWord = new PanelLabel(group, PanelLabel.Words);
            _restNumber = new PanelLabel(group, PanelLabel.Digits);
        }
        _sheet.Mesh.Clear(_pixel);
        BadgeDraw.Paper(_sheet.Mesh, _paper, _model.Walk.Dice, _faded);
        _sheet.Paint(_paper.Bounds);
        int work = _sheet.Mesh.Vertices.Count, count = _paper.Faces.Count;
        float cell = BadgePaper.Cells(_pixel);
        for (int i = 0; i < Math.Max(count, _rims.Count); i++)
        {
            if (i == _rims.Count)
            {
                _rims.Add(new PanelCanvas(_under));
                _heads.Add(new PanelCanvas(_over));
            }
            string avatar = i < count ? _model.Hint[_paper.Who[i]].Avatar : null;
            float x = i < count ? _paper.Faces[i] : 0f;
            work += Head(_rims[i], x, _paper.FaceTop, _faded ? null : avatar, cell, BadgePaper.InkRim, BadgeHeads.InkOnly);
            work += Head(_heads[i], x, _paper.FaceTop, avatar, cell, BadgePaper.PaneRim, i >= count ? 0 : _faded ? BadgeHeads.HeadOnly : _paper.FaceInks[i]);
        }
        WriteSteps();
        // A die that shows something no die has.
        for (int i = 0; i < Math.Max(_paper.Dice.Count, _dice.Count); i++)
        {
            int value = i < _paper.Dice.Count ? _model.Walk.Dice[i] : 1;
            bool written = !BadgeDraw.HasPips(value);
            if (written) while (_dice.Count <= i) _dice.Add(new PanelLabel(_paperPiece.Group, PanelLabel.Digits));
            if (i >= _dice.Count) continue;
            int size = Mathf.RoundToInt(BadgePaper.Die * .8f);
            float wide = _dice[i].Write(written ? value.ToString() : "", size, PanelInk.Ink);
            if (written) _dice[i].Place(_paper.Dice[i] + (BadgePaper.Die - wide) * .5f, BadgePaper.DieTop + BadgePaper.Die * .5f + size * PanelLabel.HalfDigit);
        }
        return work;
    }

    // x, y: where the upper left one of its cells goes. rim: what is drawn around it.
    private int Head(PanelCanvas canvas, float x, float y, string avatar, float cell, float rim, int paper)
    {
        if (avatar == null)
        {
            PanelParts.Show(canvas.Graph, false);
            return 0;
        }
        PanelMesh head = BadgeHeads.Get(avatar, cell, _pixel, paper);
        float side = BadgePaper.FaceCells * cell, grow = rim + _pixel;
        var area = new PanelBox(-grow, -grow, side + 2f * grow, side + 2f * grow);
        canvas.Paint(head, area);
        canvas.Graph.SetXY(area.X + x, area.Y + y);
        return head.Vertices.Count;
    }

    private void WriteSteps()
    {
        Middle(_distance, _steps.Distance, _paper.DistanceX, _paper.DistanceRoom, _paper.DistanceInk);
        _unit.Write(string.IsNullOrEmpty(_steps.Distance) ? "" : "格", BadgePaper.WordSize, _paper.DistanceInk);
        _unit.Place(_paper.UnitX, BadgePaper.WordBaseline);
        _stepWord.Write(_steps.Word, BadgePaper.WordSize, PanelInk.Ink);
        _stepWord.Place(_paper.WordX, BadgePaper.WordBaseline);
        Middle(_number, _steps.Number, _paper.NumberX, _paper.NumberRoom, PanelInk.Ink);
        _restWord.Write(_steps.RestIsWord ? _steps.Rest : "", BadgePaper.WordSize, PanelInk.Ink);
        _restWord.Place(_paper.RestX, BadgePaper.WordBaseline);
        _restNumber.Write(_steps.RestIsWord ? "" : _steps.Rest, BadgePaper.RestSize, PanelInk.Ink);
        _restNumber.Place(_paper.RestX, BadgePaper.Baseline);
    }

    private static void Middle(PanelLabel label, string text, float x, float room, int color)
    {
        float wide = label.Write(text, BadgePaper.NumberSize, color);
        label.Place(x + (room - wide) * .5f, BadgePaper.Baseline);
    }

    private int DrawTape()
    {
        if (_band == null)
        {
            _band = new PanelCanvas(_tapePiece.Group);
            _text = BadgeRuler.Field();
            _tapePiece.Group.AddChild(_text);
        }
        // Around the middle, which is the origin of the group.
        _band.Mesh.Clear(_pixel);
        PanelBox box = _skipHints ? _originalBox : _tape;
        int lines = _skipHints ? _originalLines : _tapeLines;
        PanelDraw.Tape(_band.Mesh, box.W, box.H, BadgeTape.Face, lines * BadgeTape.TeethPerLine);
        _band.Paint(new PanelBox(-box.W * .5f, -box.H * .5f, box.W, box.H).Grow(4f));
        _text.text = _skipHints ? _originalTape : _markup;
        PanelLabel.Place(_text, BadgeTape.FontSize, BadgeTape.Pad - box.W * .5f,
            BadgeTape.First - box.H * .5f + BadgeTape.FontSize * PanelLabel.HalfWord, true);
        return _band.Mesh.Vertices.Count;
    }

    // ---- what it says under the pointer

    // at: on the screen. Whether it lies on what we have added above the line under the name.
    internal bool Covers(Vector2 at)
    {
        if (_hidden || !PanelParts.Alive(Info)) return false;
        Vector2 local = Info.displayObject.GlobalToLocal(at);
        return HasStrip && Within(Strip) || HasPaper && Within(Paper);

        bool Within(PanelBox box) => local.x >= box.X && local.x <= box.Right && local.y >= box.Y && local.y <= box.Bottom;
    }

    // at: on the screen. Whether something of ours is there.
    internal bool Under(Vector2 at)
    {
        _rest = null;
        if (_hidden || !PanelParts.Alive(Info)) return false;
        Vector2 local = Info.displayObject.GlobalToLocal(at);
        if (local.y > BadgePlate.Split || local.y < Upper.Y || local.x < -4f || local.x > _right) return false;
        foreach (Spot spot in _spots)
        {
            PanelBox box = SpotBox(spot);
            bool there = spot == _targetSpot || spot == _stepsSpot || spot == _diceSpot ? _paperPiece.Wanted && _paperPiece.Drawn :
                _stripPiece.Wanted && _stripPiece.Drawn;
            if (!there || box.W <= 0f || local.x < box.X || local.x > box.Right || local.y < box.Y || local.y > box.Bottom) continue;
            _rest = spot;
            return true;
        }
        return false;
    }

    internal void Rest()
    {
        if (_rest == null) return;
        GRoot root = GRoot.inst;
        DisplayObject plate = Info.displayObject;
        PanelBox box = SpotBox(_rest);
        Vector2 from = root.GlobalToLocal(plate.LocalToGlobal(new Vector2(box.X, box.Y)));
        Vector2 to = root.GlobalToLocal(plate.LocalToGlobal(new Vector2(box.Right, box.Bottom)));
        PanelTip.Rest(_rest, new PanelBox(from.x, from.y, to.x - from.x, to.y - from.y), _rest.Say);
    }

    private string SayHead() => !_values.Head ? null :
        PanelTip.Compose(PanelTip.Plain(Info.txt_Name.text) + (_values.Number ? " " + _model.Number + " 号" : ""), PanelInk.Text,
            _values.Number ? "同名的怪物以编号区分" : null, null);

    private string SayDial()
    {
        string note = _model.Total > 0 ? "冷却共 " + _model.Total + " 轮" : null, title;
        int ink = PanelInk.Text;
        switch (_values.Dial)
        {
            case StripDial.None:
                return null;
            case StripDial.Ready:
                title = "技能已冷却完毕";
                ink = PanelInk.Up;
                break;
            case StripDial.Blocked:
                title = "本轮无法使用技能";
                ink = PanelInk.Down;
                break;
            case StripDial.Unknown:
                title = "技能冷却未知";
                note = "尚未收到这只怪物的冷却数据";
                break;
            default:
                title = "技能冷却中，还剩 " + _model.Remaining.Value + " 轮";
                ink = PanelInk.Lit;
                if (_model.JustUsed) note = (note == null ? "" : note + "，") + "本轮刚使用过";
                break;
        }
        if (_model.Estimated && (_values.Dial == StripDial.Ready || _values.Dial == StripDial.Cooling))
            note = (note == null ? "" : note + "，") + "剩余轮数为推算值";
        return PanelTip.Compose(title, ink, note, Skill(_model.Skill));
    }

    // Another version of the game may have its texts somewhere else.
    internal static string Skill(int id)
    {
        try
        {
            return id > 0 ? ReadSkill(id) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Its name and what it does, in the words of the game.
    private static string ReadSkill(int id)
    {
        var skills = StaticConfigure.Skill?.InfoDict;
        if (skills == null || !skills.TryGetValue(id, out var skill) || skill == null) return null;
        string name = PanelTip.Body(GameTextResolver.SafeGetLocal(skill.NameID, UIStringType.Skill));
        string text = PanelTip.Body(GameTextResolver.SafeGetLocal(skill.DescID, UIStringType.Skill));
        if (string.IsNullOrEmpty(name)) return text;
        return "【" + name + "】" + (string.IsNullOrEmpty(text) ? "" : "\n" + text);
    }

    private string SayOdds() => !_values.Odds ? null :
        PanelTip.Compose("击飞概率 " + _model.Knockback, Rgb(_model.KnockbackColor), _model.OddsNote, BadgeWords.Odds(_model.Dodge), "以实际结果为准");

    private string SayCoins() => !_values.Coins ? null :
        PanelTip.Compose("击飞可得 " + _model.Coins.Value + " 星币", PanelInk.Lit, null, null, "预计值，以实际结算为准");

    private string SayTurn() => _values.Turn <= 0 ? null :
        PanelTip.Compose("第 " + _values.Turn + " 个行动", PanelInk.Lit, _values.Acts ? "正在行动" : _values.Acted ? "这一轮已经行动过" : null, null);

    private string SayCounter() => !_values.Counter ? null :
        PanelTip.Compose("可以反击", PanelInk.Lit, null, "受到攻击后，它可以向攻击者反击。");

    private string SayTarget()
    {
        MonsterRouteHint hint = _model.Hint;
        if (!hint.Visible) return null;
        bool me = false;
        for (int i = 0; i < hint.Count; i++) me |= hint[i].Me;
        string text = PanelTip.Plain(BadgeWords.Target(hint));
        if (!string.IsNullOrEmpty(_model.Outlook)) text += "\n" + PanelTip.Plain(_model.Outlook);
        return PanelTip.Compose("行动目标", PanelInk.Text, null, text, !me ? null
            : hint.Kind == MonsterRouteKind.PassBy ? "红底表示它可能经过你"
            : hint.Kind == MonsterRouteKind.Candidates ? "红底表示你可能成为目标" : "红底表示它可能攻击你");
    }

    private int Pips()
    {
        int sum = 0;
        if (_model.Walk.Dice != null) foreach (int value in _model.Walk.Dice) sum += value;
        return sum;
    }

    private string SaySteps()
    {
        MonsterWalk walk = _model.Walk;
        if (!walk.Walks) return null;
        string title = walk.Left > 0 ? "还可移动 " + walk.Left + " 步" : walk.Total > 0 ? "移动 " + walk.Total + " 步" : "正在移动";
        // With more steps left than there have been in all, the total is an old one.
        bool known = walk.Total > 0 && walk.Total >= walk.Left;
        int more = walk.Total - Pips();
        return PanelTip.Compose(title, PanelInk.Text, known ? "本次共 " + walk.Total + " 步" : null, known && Pips() > 0 && more != 0 ?
            "骰子点数为 " + Pips() + "，另有效果使其" + (more > 0 ? "多走 " + more : "少走 " + -more) + " 步。" : null);
    }

    private string SayDice()
    {
        MonsterWalk walk = _model.Walk;
        return !walk.Walks || walk.Dice == null || walk.Dice.Length == 0 ? null :
            PanelTip.Compose("骰子点数 " + string.Join(" + ", walk.Dice), PanelInk.Text, walk.Dice.Length > 1 ? "合计 " + Pips() + " 点" : null, null);
    }

    // ---- when it is over

    // Behind a window, during a fight, or with the monster out of sight. What changes in the
    // meantime is not shown before it has been drawn.
    internal void Hide()
    {
        if (_hidden) return;
        _hidden = true;
        PanelParts.Show(_layer, false);
        _stripPiece.Drawn &= !_stripPiece.Due;
        _paperPiece.Drawn &= !_paperPiece.Due;
        _tapePiece.Drawn &= !_tapePiece.Due;
        foreach (Spot spot in _spots) PanelTip.Leave(spot);
    }

    internal void Dispose()
    {
        Hide();
        PanelParts.Drop(ref _layer);
    }
}

// How wide a text is, before it is drawn.
internal static class BadgeRuler
{
    private static readonly Dictionary<string, float> Known = new Dictionary<string, float>();
    private static GComponent _home;
    private static PanelLabel _words, _digits;
    private static GTextField _markup;
    private static float _pixel;

    internal static float Words(string text, int size) => Width(text, size, false);

    internal static float Digits(string text, int size) => Width(text, size, true);

    private static float Width(string text, int size, bool digits)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        Build();
        string key = (digits ? "0 " : "1 ") + size + " " + text;
        if (Known.TryGetValue(key, out float width)) return width;
        return Known[key] = (digits ? _digits : _words).Write(text, size, PanelInk.Text);
    }

    // Of a text in the markup of FairyGUI, without what it keeps around it.
    internal static Vector2 Markup(string text)
    {
        Build();
        _markup.text = text;
        return new Vector2(_markup.textWidth - 4f, _markup.textHeight - 4f);
    }

    internal static GTextField Field()
    {
        var field = new GTextField { touchable = false, singleLine = false, autoSize = AutoSizeType.Both, align = AlignType.Left, UBBEnabled = true };
        TextFormat format = field.textFormat;
        format.font = PanelLabel.Words;
        format.size = BadgeTape.FontSize;
        format.color = PanelParts.Color(PanelInk.Text);
        format.lineSpacing = 1;
        field.textFormat = format;
        return field;
    }

    private static void Build()
    {
        float pixel = PlayerPanelRows.Pixel;
        if (pixel != _pixel) Known.Clear();
        _pixel = pixel;
        if (_home != null && !_home.isDisposed) return;
        _home = new GComponent();
        _words = new PanelLabel(_home, PanelLabel.Words);
        _digits = new PanelLabel(_home, PanelLabel.Digits);
        _home.AddChild(_markup = Field());
    }

    internal static void Forget()
    {
        Known.Clear();
        PanelParts.Drop(ref _home);
    }
}

// The pixel heads of the monsters and their targets, as shapes that all plates share.
internal static class BadgeHeads
{
    // Instead of the color of the paper: only the ink around it, only the head itself, only the
    // dark line that goes around the strip as well.
    internal const int InkOnly = -1, HeadOnly = -2, ShadeOnly = -3;

    private static readonly Dictionary<string, PanelMesh> Known = new Dictionary<string, PanelMesh>();
    private static int[] _nobody;

    // paper: the color of the paper under it, which gets a rim of that color.
    internal static PanelMesh Get(string avatar, float cell, float pixel, int paper)
    {
        int[] ink = PlayerHeadFigure.Get(avatar);
        string key = (ink == null ? "" : avatar) + " " + cell.ToString("0.###", CultureInfo.InvariantCulture) + " " +
            pixel.ToString("0.###", CultureInfo.InvariantCulture) + " " + paper;
        if (Known.TryGetValue(key, out PanelMesh mesh)) return mesh;
        ink ??= Nobody();
        mesh = new PanelMesh();
        mesh.Clear(pixel);
        if (paper == InkOnly) BadgeDraw.HeadRim(mesh, ink, cell, BadgePaper.InkRim, PanelInk.Ink);
        else if (paper == ShadeOnly) BadgeDraw.HeadRim(mesh, ink, cell, BadgeStrip.Edge + BadgeStrip.Line, PanelInk.Contour);
        else
        {
            if (paper >= 0) BadgeDraw.HeadRim(mesh, ink, cell, BadgePaper.PaneRim, paper);
            BadgeDraw.Head(mesh, ink, cell);
        }
        // The camera has been through many scales.
        if (Known.Count > 160) Known.Clear();
        return Known[key] = mesh;
    }

    private static int[] Nobody() => _nobody ??= BadgeDraw.Nobody();

    internal static void Forget() => Known.Clear();
}
