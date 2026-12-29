using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// Puts a part of the display in a fight somewhere else by hand. Fights are few and short, so between them an example takes
// their place: with the outlines of what the game shows, or one could not tell where anything is.
internal sealed class FightHudPlacing
{
    private const string LayerName = "XINGSHU_FightHudPlacing";
    // Over the lobby and its menu, and under every window of a match. The yellow frames also have to be over a fight.
    private const int Low = 310, High = 1095;

    // A yellow frame that one can take hold of. The two sides move away from the middle and towards it together.
    private sealed class Handle
    {
        private const int NoFinger = int.MinValue;

        // The one that is being dragged. There is only ever one, as both of them move the same part.
        private static Handle _held;

        private readonly GComponent _area = new GComponent { name = "XINGSHU_FightHudHandle", visible = false };
        private readonly GGraph _frame = new GGraph { touchable = false };
        private FightPlace _place;
        // How far it is from where its numbers have it, as it does not leave the screen, and the numbers of where it is.
        private Vector2 _kept, _edge;
        private Vector2 _from;
        private float _x, _y, _outwards = 1f, _w, _h;
        private int _finger = NoFinger;

        internal Handle(GComponent layer)
        {
            _area.AddChild(_frame);
            XingShuOverlayInput.Protect(_area);
            layer.AddChild(_area);
            _area.onTouchBegin.Add((EventCallback1)(context =>
            {
                InputEvent input = context.inputEvent;
                if (input == null || input.button != 0) return;
                LetGoOfAny();
                _held = this;
                _finger = input.touchId;
                _from = GRoot.inst.GlobalToLocal(input.position);
                Settle();
                _x = FightHudSettings.X(_place);
                _y = FightHudSettings.Y(_place);
                context.CaptureTouch();
            }));
            _area.onTouchMove.Add((EventCallback1)(context =>
            {
                InputEvent input = context.inputEvent;
                if (input == null || input.touchId != _finger) return;
                Vector2 moved = GRoot.inst.GlobalToLocal(input.position) - _from;
                FightHudSettings.Move(_place, _x + moved.x * _outwards, _y + moved.y);
            }));
            _area.onTouchEnd.Add((EventCallback1)(context =>
            {
                if (context.inputEvent != null && context.inputEvent.touchId == _finger) LetGo();
            }));
            _area.onRemovedFromStage.Add((EventCallback0)LetGo);
        }

        // It has stopped at the edge of the screen while the pointer went on. Its numbers go back to where it is, or on the way back
        // nothing would be seen for as long.
        private void Settle()
        {
            FightHudSettings.Move(_place, Inside(FightHudSettings.X(_place), _edge.x, _kept.x), Inside(FightHudSettings.Y(_place), _edge.y, _kept.y));
        }

        // They may have changed since it was shown, but the edge is still where it was. Next to nothing is only rounding.
        internal static float Inside(float at, float edge, float kept) => kept > .01f ? Math.Max(at, edge) : kept < -.01f ? Math.Min(at, edge) : at;

        private void LetGo()
        {
            if (_finger == NoFinger) return;
            _finger = NoFinger;
            if (_held == this) _held = null;
            Settle();
            FightHudSettings.Save(_place);
        }

        internal static void LetGoOfAny() => _held?.LetGo();

        internal bool IsAbout(FightPlace place) => _place == place && _area.visible;
        internal float Kept(bool across) => across ? _kept.x : _kept.y;
        internal float Edge(bool across) => across ? _edge.x : _edge.y;

        internal void Show(FightPlace place, FightHudView.Part part, PanelBox box, float outwards)
        {
            _place = place;
            _outwards = outwards;
            _kept = new Vector2(part.Kept.x * outwards, part.Kept.y);
            _edge = new Vector2(FightHudSettings.X(place), FightHudSettings.Y(place)) + _kept;
            box = box.Grow(6f);
            _area.SetXY(box.X, box.Y);
            PanelParts.Show(_area, true);
            if (_w == box.W && _h == box.H) return;
            _w = box.W;
            _h = box.H;
            _area.SetSize(_w, _h);
            _frame.DrawRect(_w, _h, 2, PanelParts.Color(PanelInk.Lit), new Color(0f, 0f, 0f, 0f));
        }

        internal void Hide()
        {
            LetGo();
            PanelParts.Show(_area, false);
        }
    }

    private static FightPlace _now = FightPlace.Count;
    // Those of the layer that is there right now.
    private static Handle[] _frames;

    internal static bool Open => _now != FightPlace.Count;
    internal static bool Holds(FightPlace place) => _now == place;

    private readonly List<FightPiece> _pieces = new List<FightPiece>();
    private readonly FightFacts _facts = new FightFacts();
    private readonly Handle[] _handles = new Handle[2];
    private GComponent _layer, _example, _grips;
    private GGraph _shade;
    private FightCanvas _outlines;
    private FightHudView _view;
    private FightPlace _shown = FightPlace.Count;
    private float _wide, _high, _pixel;

    // Between "go and put it in place" and the end of that. Whatever is being dragged stays where it is by then: right now, and
    // not only when the frame around it is taken away, as whoever has cancelled it all puts it back in between.
    internal static void Show(FightPlace place, bool on)
    {
        Handle.LetGoOfAny();
        if (on)
        {
            _now = place;
            FightHudRuntime.Want();
        }
        else if (_now == place) _now = FightPlace.Count;
    }

    // One press of an arrow in the settings.
    internal static void Step(FightPlace place, float x, float y)
    {
        FightHudSettings.Move(place, Stepped(place, FightHudSettings.X(place), x, true), Stepped(place, FightHudSettings.Y(place), y, false));
        FightHudSettings.Save(place);
    }

    // Once it has stopped at the edge of the screen, its numbers stay within one press of that. Of two, both have to have
    // stopped: at the edge of the first one the other would jump.
    private static float Stepped(FightPlace place, float at, float by, bool across)
    {
        if (by == 0f || _frames == null) return at + by;
        float edge = 0f, kept = 0f;
        bool any = false;
        foreach (Handle frame in _frames)
        {
            if (!frame.IsAbout(place)) continue;
            float own = frame.Kept(across);
            if (any && Math.Abs(own) >= Math.Abs(kept)) continue;
            any = true;
            kept = own;
            edge = frame.Edge(across);
        }
        return Handle.Inside(Handle.Inside(at, edge, kept) + by, edge, kept);
    }

    // In every frame. real: the display in the fight that is on right now. open: its window is there, even if there is nothing
    // of ours on it. fighting: and it is more than a challenge, in which nothing has a place that could be changed.
    internal void Tick(FightHudView real, bool open, bool fighting)
    {
        // With the settings open again there is nothing to drag, and it comes back after that.
        if (!Open || XingShuUICenter.IsOpen && XingShuUICenter.Covers)
        {
            Close();
            return;
        }
        Build();
        bool example = !fighting;
        _layer.sortingOrder = open ? High : Low;
        PanelParts.Show(_example, example);
        if (example) ShowExample();
        Frame(example ? _view : real);
    }

    private void Build()
    {
        GRoot root = GRoot.inst;
        if (_layer == null || _layer.isDisposed || _layer.parent != root)
        {
            Close();
            _layer = new GComponent { name = LayerName, touchable = true, opaque = false, sortingOrder = Low };
            root.AddChild(_layer);
            _example = new GComponent { touchable = true, opaque = false };
            _layer.AddChild(_example);
            // Takes the clicks, or the board would turn under whatever is dragged.
            _shade = new GGraph();
            var ground = new GComponent { opaque = true };
            ground.AddChild(_shade);
            _shade.touchable = false;
            _example.AddChild(ground);
            XingShuOverlayInput.Protect(ground);
            _outlines = new FightCanvas(_example);
            _view = new FightHudView(_example, _example.numChildren);
            _view.Root.alpha = 1f;
            _grips = new GComponent { touchable = true, opaque = false };
            _layer.AddChild(_grips);
            for (int i = 0; i < _handles.Length; i++) _handles[i] = new Handle(_grips);
            _frames = _handles;
        }
        float pixel = PlayerPanelRows.Pixel;
        if (_wide == root.width && _high == root.height && _pixel == pixel) return;
        _wide = root.width;
        _high = root.height;
        _pixel = pixel;
        _shown = FightPlace.Count;
        _layer.SetSize(_wide, _high);
        _example.SetSize(_wide, _high);
        _grips.SetSize(_wide, _high);
        _shade.parent.SetSize(_wide, _high);
        _shade.DrawRect(_wide, _high, 0, new Color(0f, 0f, 0f, 0f), new Color(.05f, .04f, .08f, .72f));
    }

    private void ShowExample()
    {
        FightRoom room = FightRoom.Usual(_wide, _high, FightHudExample.StageFor(_now));
        FightHudRuntime.Margins(ref room);
        room.Seat = FightHudExample.SeatFor(_now);
        if (_shown != _now)
        {
            _shown = _now;
            FightHudExample.Fill(_facts, _now);
            FightInk ink = _outlines.Begin(1f, _pixel);
            FightHudExample.Outlines(ink, room);
            _outlines.End();
        }
        _facts.PointsSize = BattleCardPointHint.Scale;
        _facts.StatesSize = CombatDetailHudRuntime.RelativeScale;
        _facts.Detailed = CombatDetailHudRuntime.DisplayMode == 1;
        _facts.Named = CombatDetailHudRuntime.ShowCaptions;
        _facts.OddsSize = MonsterKillProbability.FightSize;
        _facts.AdviceSize = DefensePointHint.Scale;
        FightHudLayout.Place(FightHudSettings.Style, _facts, room, FightHudSettings.Moves(CombatDetailHudRuntime.StatesPlace), _pieces);
        _view.Show(_pieces, room, _pixel);
    }

    private void Frame(FightHudView view)
    {
        int used = 0;
        if (view != null)
        {
            switch (_now)
            {
                case FightPlace.Points:
                    used = Frame(view, FightPart.AttackerPoints, used, -1f);
                    used = Frame(view, FightPart.DefenderPoints, used, 1f);
                    break;
                case FightPlace.States:
                    used = Frame(view, FightPart.AttackerStates, used, -1f);
                    used = Frame(view, FightPart.DefenderStates, used, 1f);
                    break;
                case FightPlace.Odds:
                    used = Frame(view, FightPart.Odds, used, 1f);
                    break;
                default:
                    used = Frame(view, FightPart.Board, used, 1f);
                    break;
            }
        }
        for (int i = used; i < _handles.Length; i++) _handles[i].Hide();
    }

    private int Frame(FightHudView view, FightPart part, int used, float outwards)
    {
        FightHudView.Part shown = view.Parts[(int)part];
        if (!shown.Visible) return used;
        _handles[used].Show(_now, shown, shown.Box, outwards);
        return used + 1;
    }

    internal void Close()
    {
        if (_layer == null) return;
        // Whatever is just being dragged stays where it is by then.
        PanelParts.Drop(ref _layer);
        _frames = null;
        _example = _grips = null;
        _shade = null;
        _outlines = null;
        _view = null;
        _wide = _high = 0f;
        _shown = FightPlace.Count;
    }
}

// A fight to try things out with. Independent of Unity.
internal static class FightHudExample
{
    private const int Plate = 0x4A4266, Dark = 0x2B2540;

    // The odds are only there as long as nobody is told what to do.
    internal static FightStage StageFor(FightPlace place) => place == FightPlace.Odds || place == FightPlace.Points || place == FightPlace.States ? FightStage.AttackDie : FightStage.Answer;
    internal static FightSeat SeatFor(FightPlace place) => StageFor(place) == FightStage.Answer ? FightSeat.Defender : FightSeat.Attacker;

    internal static void Fill(FightFacts facts, FightPlace place)
    {
        facts.Attack = new FightPoints { Base = 6, Least = 13, Most = 13, Rolled = 4 };
        facts.Attack.Cards.Add(Card(10001, "攻击(中)", 2));
        facts.Attack.Cards.Add(Card(10003, "攻击(大)", 5));
        facts.Defense = new FightPoints { Base = 4, Least = 9, Most = 9 };
        facts.Defense.Cards.Add(Card(10004, "防御(大)", 5));
        facts.AttackerStates = new List<FightState> { State("强化", "UT_Buff_KuangBao", "", "生效中", "攻击力 +2，防御力 +2"), State("标记", "UT_Buff_Lock", "3", "3 层", "受到伤害 +1") };
        facts.DefenderStates = new List<FightState> { State("爆气", "UT_Buff_1072", "2", "2 层", "每层让自己攻击力 +1"), State("格挡", "UT_Buff_FightShield", "", "生效中", "不会受到伤害，被挑战后解除") };
        bool answer = StageFor(place) == FightStage.Answer;
        facts.Odds = answer ? null : new FightOdds { Percent = 62.5 };
        facts.Advice = answer ? new FightAdvice { Choosing = true, CanDodge = true, Survive = 67, After = 67, Escape = 33, Least = 4, Most = 9, MissLeast = 17, MissMost = 17, Health = 8 } : null;
        facts.Advised = answer;
    }

    private static FightCard Card(int id, string name, int adds) => new FightCard { Id = id, Name = name, Least = adds, Most = adds, Pictures = new List<string> { "UT_HandCard_" + id } };

    private static FightState State(string name, string icon, string count, string note, string meaning) => new FightState { Name = name, Title = name, Icon = icon, Count = count, Note = note, Meaning = meaning };

    // What the game shows, as plain shapes: the two plates with their numbers and their health, and the buttons.
    internal static void Outlines(FightInk ink, in FightRoom room)
    {
        for (int side = 0; side < 2; side++)
        {
            bool attacker = side == 0;
            float x = attacker ? room.AttackerX : room.DefenderX, y = attacker ? room.AttackerY : room.DefenderY;
            float plate = attacker ? x + 8f : x + 7f, health = attacker ? x + 24f : x + 287f, number = attacker ? x + 396f : x + 60f;
            ink.Rect(plate, y + 24f, 441f, 77f, 14f, Plate);
            ink.Disc(number, y + 62f, 58f, Dark);
            ink.Say(attacker ? "攻击力" : "防御力", false, 26f, PanelInk.Soft, number, y + 62f, 0);
            ink.Rect(health, y + 438f, 145f, 56f, 28f, Plate);
            ink.Say("血量", false, 26f, PanelInk.Soft, health + 72.5f, y + 466f, 0);
        }
        if (room.Stage != FightStage.Answer) return;
        for (int side = -1; side <= 1; side += 2)
        {
            float x = room.Wide * .5f + side * 139.5f, y = room.High * .5f + 355.5f;
            ink.Disc(x, y, 100.5f, Plate);
            ink.Say(side < 0 ? "防御" : "闪避", false, 40f, PanelInk.Soft, x, y, 0);
        }
    }
}
