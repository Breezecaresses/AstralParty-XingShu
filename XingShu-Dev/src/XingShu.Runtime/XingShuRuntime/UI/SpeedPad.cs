using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Targeting;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI;

// Tells how fast the game runs now, and has the buttons to change that.
internal static class SpeedPad
{
    private static GameObject _home;
    private static SpeedPadHost _host;

    internal static void Install(GameObject host)
    {
        if (host == null) return;
        _home = host;
        Host();
    }

    // The speed has just changed. problem: say this instead.
    internal static void Tell(string problem = null)
    {
        SpeedPadHost host = Host();
        if (host != null) host.Tell(problem);
    }

    internal static void ResetPlace() => SpeedPadPlace.Reset();

    private static SpeedPadHost Host()
    {
        if (_host == null && _home != null)
        {
            _host = _home.GetComponent<SpeedPadHost>();
            if (_host == null) _host = _home.AddComponent<SpeedPadHost>();
        }
        return _host;
    }
}

// Where somebody has put it: its middle, as a share of the screen, so it stays there with another resolution.
internal static class SpeedPadPlace
{
    private const string KeyX = "XINGSHU_SPEED_PAD_X", KeyY = "XINGSHU_SPEED_PAD_Y";
    private const float Nowhere = -1f;

    private static bool _loaded;
    private static float _x = Nowhere, _y = Nowhere;

    internal static float X { get { Load(); return _x; } }
    internal static float Y { get { Load(); return _y; } }

    internal static void Move(float x, float y)
    {
        _loaded = true;
        _x = x;
        _y = y;
    }

    internal static void Save()
    {
        XingShuConfigService.SetFloat(KeyX, _x);
        XingShuConfigService.SetFloat(KeyY, _y);
        XingShuConfigService.Save();
    }

    internal static void Reset()
    {
        Move(Nowhere, Nowhere);
        XingShuConfigService.ResetKey(KeyX);
        XingShuConfigService.ResetKey(KeyY);
        XingShuConfigService.Save();
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        _x = FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(KeyX, Nowhere), Nowhere, 1f, Nowhere);
        _y = FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(KeyY, Nowhere), Nowhere, 1f, Nowhere);
    }
}

[DisallowMultipleComponent]
public sealed class SpeedPadHost : MonoBehaviour
{
    private const float Notice = 1.6f, WithKeys = 4f;

    private readonly PanelGuard _guard = new PanelGuard("speed pad");
    private readonly SpeedPadView _view = new SpeedPadView();
    private string _problem;
    private float _left;

    internal void Tell(string problem)
    {
        _problem = string.IsNullOrEmpty(problem) ? null : problem;
        bool phone = XingShuMobileUIHelper.IsMobile;
        // Whoever does not want to be told still has to hear why nothing happens.
        _left = _problem != null ? WithKeys : !SpeedSettings.Notice ? 0f : phone ? WithKeys : Notice;
    }

    private void LateUpdate()
    {
        bool stays = SpeedSettings.Pad;
        if (!stays && _left <= 0f && !_view.InSight) return;
        if (!_guard.Ready) return;
        try
        {
            float passed = Passed();
            if (_left > 0f) _left -= passed;
            bool tells = _left > 0f, phone = XingShuMobileUIHelper.IsMobile;
            string problem = tells ? _problem : null;
            _view.Tick(stays, tells, new SpeedPadScene
            {
                Phone = phone, Keys = stays || phone && _problem == null, On = SpeedControls.IsOn, CanChange = SpeedControls.CanChange,
                Chosen = SpeedControls.Chosen, Applied = SpeedControls.Applied, Problem = problem,
                Least = SpeedRules.LeastByStep(SpeedSettings.StepSize), Most = SpeedControls.Most
            }, passed);
        }
        catch (Exception ex)
        {
            _view.Clear();
            _guard.Report(ex);
        }
    }

    // Seconds of the person in front of it: the system component and the like speed up every clock of the game, this
    // one too. A long frame is loading, and what is to be read must not be over by then.
    private static float Passed()
    {
        float system = SpeedControls.System;
        return Math.Min(.1f, Time.unscaledDeltaTime / (system > .01f ? system : 1f));
    }

    private void OnDisable() => _view.Clear();

    private void OnDestroy() => _view.Clear();
}

internal sealed class SpeedPadView : StatsTouch
{
    // The plates on the board look for this name to stay clear of the one that is there all the time.
    internal const string CoverName = "XINGSHU_SpeedPad";
    // Over the windows of the game, but under those of ours that explain something. While something has to be
    // chosen there it goes below that window, like the other panels of a match.
    private const int High = int.MaxValue - 110, Low = 514;
    private const float Fading = .12f, Pressing = .12f, BetweenLooks = .25f;

    private readonly SpeedPadLayout _layout = new SpeedPadLayout();
    private readonly StepAside _aside = new StepAside();
    private readonly SpeedPadBeside _besides = new SpeedPadBeside();
    private readonly List<PanelBox> _others = new List<PanelBox>(), _hands = new List<PanelBox>();
    private GComponent _layer;
    private FightCanvas _canvas;
    private SpeedPadScene _drawn;
    private PanelBox _box, _safe;
    private Vector2 _grabbed;
    private SpeedPadKey _down;
    // Beside: how far to the right the open hands move it. Goes: on the way there.
    private float _pixel, _scale, _seen, _pressed, _nextLook, _nextRoom, _beside, _goes;
    private bool _stays, _covered, _fresh;

    internal bool InSight => _layer != null && !_layer.isDisposed && _layer.visible;

    protected override bool Movable => _stays;

    // stays: also while there is nothing new to tell. scene: without what the pointer does.
    internal void Tick(bool stays, bool tells, SpeedPadScene scene, float passed)
    {
        // Asking for a font before the game has brought its own would put another one in its place, for good.
        if (!FontManager.sFontFactory.ContainsKey(PanelLabel.Words) || GRoot.inst == null || GRoot.inst.isDisposed) return;
        _stays = stays;
        bool shown = stays || tells;
        Build();
        Order(stays && !tells);
        _pressed = Math.Max(0f, _pressed - passed);
        if (_pressed <= 0f) _down = SpeedPadKey.None;
        Point(shown && !_covered);
        // While it fades away it goes on saying what it said.
        if (shown)
        {
            scene.Lit = Hover == StatsHit.Next ? (SpeedPadKey)HoverIndex : SpeedPadKey.None;
            scene.Down = _down;
            scene.Upwards = _box.MiddleY > _safe.MiddleY;
            scene.Leftwards = _box.MiddleX > _safe.MiddleX + 1f;
            Lay(scene, passed);
        }
        _seen = Mathf.MoveTowards(_seen, shown ? 1f : 0f, passed / Fading);
        if (_seen <= 0f) _aside.Leave();
        PanelParts.Show(_layer, _seen > 0f);
        if (_layer.alpha != _seen) _layer.alpha = _seen;
    }

    internal void Clear()
    {
        Remove();
        PanelParts.Drop(ref _layer);
        _canvas = null;
        _seen = 0f;
        _aside.Leave();
    }

    // Also after a change of the scene has taken it away.
    private void Build()
    {
        if (PanelParts.Lost(_layer, GRoot.inst))
        {
            PanelParts.Drop(ref _layer);
            _layer = new GComponent { name = CoverName, touchable = false, opaque = false, visible = false, sortingOrder = High };
            GRoot.inst.AddChild(_layer);
            _canvas = new FightCanvas(_layer);
            _seen = 0f;
            _fresh = true;
        }
        Build("XINGSHU_SpeedPadTouch", _layer.sortingOrder);
    }

    private void Order(bool mayGiveWay)
    {
        if (!mayGiveWay) _covered = false;
        else if (Time.unscaledTime >= _nextLook)
        {
            _nextLook = Time.unscaledTime + BetweenLooks;
            string window = PlayerPanelRows.InMatch ? HandCardVisibility.BlockingWindow : null;
            // A fight is what one wants to see faster.
            _covered = window != null && window != "FightWindow";
        }
        int order = _covered ? Low : High;
        if (_layer.sortingOrder == order) return;
        _layer.sortingOrder = order;
        base.Order(order);
    }

    // What else comes up around it for a while. Marks on the board move with the board, so nobody can make room for
    // them, and the plates of the characters make room themselves.
    private void MakeRoom(PanelBox home, float passed, bool phone)
    {
        bool first = !_aside.There;
        if (Dragging || !PlayerPanelRows.InMatch)
        {
            _beside = _goes = 0f;
            _aside.Leave(seen: true);
            return;
        }
        // It holds still under the pointer, or somebody would press the wrong key.
        if (first || Time.unscaledTime >= _nextRoom && Hover != StatsHit.Next)
        {
            _nextRoom = Time.unscaledTime + BetweenLooks;
            _others.Clear();
            RightEdge.Statistics(_others);
            // Beside the cards on the left it unfolds far away from its button.
            RightEdge.Table(_others);
            RightEdge.Messages(_others);
            RightEdge.Lists(_others);
            RightEdge.Clues(_others);
            RightEdge.Chips(_others);
            RightEdge.Tiles(_others);
            EventMonsterSpawnRuntime.BarOccupied(_others);
            EventMonsterSpawnRuntime.OpenedByGame(_others);
            GComponent choices = TeamPickView.Cover;
            for (int i = 0; choices != null && i < choices.numChildren; i++) Avoid(choices.GetChildAt(i));
            Avoid(GRoot.inst.GetChild("__xs_action_nav_bar__"));
            // What one of its buttons has unfolded.
            Avoid((GRoot.inst.GetChild("__xs_action_nav_dropdown_layer__") as GComponent)?.GetChild("__xs_action_nav_dropdown__"));
            _hands.Clear();
            if (PlayerPanelRows.Find())
            {
                Avoid(PlayerPanelRows.OpenTasks);
                foreach (PanelRow row in PlayerPanelRows.All) if (row.Shown) Hand(row.Card.GetChild("XINGSHU_PanelTray") as GComponent);
            }
            _others.AddRange(_hands);
            float least = SpeedPadLayout.LeftEnd(phone, _safe.X), width = GRoot.inst.width;
            _beside = _besides.Find(home, _hands, _others, least, SpeedPadLayout.RightEnd(_safe, home.W, phone), width);
            _aside.Choose(new PanelBox(home.X + _beside, home.Y, home.W, home.H), _others, least, width, false, Time.unscaledTime);
        }
        // As fast as it makes room for the others.
        _goes = first || Math.Abs(_beside - _goes) < .5f ? _beside : _goes + (_beside - _goes) * (1f - (float)Math.Exp(-14f * passed));
        _aside.Move(passed);
    }

    // tray: what an open hand lies in. The part with its cards is as large as what can be seen of them.
    private void Hand(GComponent tray)
    {
        if (tray == null || !tray.visible) return;
        for (int i = 0; i < tray.numChildren; i++)
            if (tray.GetChildAt(i) is GComponent part && part.numChildren > 0 && part.GetChildAt(0).name == "XINGSHU_PanelCards") Avoid(part, _hands);
    }

    private void Avoid(GObject part) => Avoid(part, _others);

    private static void Avoid(GObject part, List<PanelBox> into)
    {
        if (part == null || part.isDisposed || !part.visible || !part.onStage || part.alpha <= 0f || part.width <= 0f) return;
        Rect rect = part.displayObject.TransformRect(new Rect(0f, 0f, part.width, part.height), GRoot.inst.displayObject);
        into.Add(new PanelBox(rect.x, rect.y, rect.width, rect.height));
    }

    private void Lay(SpeedPadScene scene, float passed)
    {
        float pixel = PlayerPanelRows.Pixel;
        float scale = SpeedPadLayout.Scale(scene.Phone, scene.Phone ? SpeedPadLayout.Touch(Screen.dpi, pixel) : 0f);
        if (_fresh || _pixel != pixel || _scale != scale || !scene.Same(_drawn))
        {
            _fresh = false;
            _pixel = pixel;
            _scale = scale;
            _drawn = scene;
            _layout.Draw(_canvas.Begin(scale, pixel), scene, scale, pixel);
            _canvas.End();
        }
        Rect safe = XingShuMobileUIHelper.SafeScreenRect;
        _safe = new PanelBox(safe.x * pixel, (Screen.height - safe.yMax) * pixel, safe.width * pixel, safe.height * pixel);
        PanelBox slip = _layout.Slip;
        _box = SpeedPadLayout.Place(GRoot.inst.width, _safe, slip.W, slip.H, scene.Phone, SpeedPadPlace.X, SpeedPadPlace.Y);
        MakeRoom(_box, passed, scene.Phone);
        _box.X = PanelGrid.Snap(_box.X + _goes + _aside.X, pixel);
        _box.Y = PanelGrid.Snap(_box.Y + _aside.Y, pixel);
        _layer.SetXY(_box.X, _box.Y);
        // Nobody has to make room for what is gone in a moment.
        _layer.SetSize(_stays ? _box.W : 0f, _stays ? _box.H : 0f);
        _canvas.Home.SetXY(-slip.X, -slip.Y);
    }

    protected override StatsArea Find(Vector2 at)
    {
        if (!InSight || _covered) return default;
        PanelBox slip = _layout.Slip;
        SpeedPadKey key = _layout.At(at.x - _box.X + slip.X, at.y - _box.Y + slip.Y, out bool on);
        if (key != SpeedPadKey.None) return new StatsArea { Hit = StatsHit.Next, Index = (int)key };
        return new StatsArea { Hit = on && Movable ? StatsHit.Block : StatsHit.None };
    }

    protected override void Click(StatsArea area)
    {
        var key = (SpeedPadKey)area.Index;
        if (_drawn.Works(key))
        {
            _down = key;
            _pressed = Pressing;
        }
        else if (SpeedControls.CanChange)
        {
            // At the end of the scale: it stays as long as somebody is busy with it.
            SpeedPad.Tell();
            return;
        }
        // These tell what has come of it, or why nothing has.
        if (key == SpeedPadKey.Switch) SpeedControls.Set(!SpeedControls.IsOn);
        else SpeedControls.Step(key == SpeedPadKey.Faster ? 1 : -1);
    }

    // From where it is now, also when that is beside its place.
    protected override void Grab() => _grabbed = new Vector2(_box.X, _box.Y);

    protected override void Drag(Vector2 by)
    {
        PanelBox box = SpeedPadLayout.Inside(_safe, _grabbed.x + by.x, _grabbed.y + by.y, _box.W, _box.H);
        SpeedPadLayout.Share(_safe, box, out float x, out float y);
        SpeedPadPlace.Move(x, y);
    }

    protected override void Drop() => SpeedPadPlace.Save();
}
