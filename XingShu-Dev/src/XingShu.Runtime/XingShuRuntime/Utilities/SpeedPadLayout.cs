using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

internal enum SpeedPadKey { None, Slower, Faster, Switch }

// What the slip about the speed says. Nothing has to be drawn as long as that stays the same.
internal struct SpeedPadScene
{
    // Phone: for a finger, so everything is larger. Keys: with the buttons, and not only the speed.
    internal bool Phone, Keys, On, CanChange;
    internal float Chosen, Applied;
    // As far as the buttons go.
    internal float Least, Most;
    internal string Problem;
    // What is wrong stands above the keys, since they are near the lower edge, or ends where they do, since they are
    // near the right one. It is longer than they are.
    internal bool Upwards, Leftwards;
    // Lit: the pointer is on it. Down: it has just been pressed.
    internal SpeedPadKey Lit, Down;

    // The speed that was chosen, when it is not the one the game runs at.
    internal bool Differs => On && Math.Abs(Chosen - Applied) >= .005f;

    // Applied is measured now and then, so it is never quite the same twice.
    internal bool Same(SpeedPadScene other) => Phone == other.Phone && Keys == other.Keys && On == other.On && CanChange == other.CanChange
        && Math.Abs(Chosen - other.Chosen) < .005f && Least == other.Least && Most == other.Most && Math.Abs(Applied - other.Applied) < .005f && Lit == other.Lit && Down == other.Down && Upwards == other.Upwards && Leftwards == other.Leftwards
        && string.Equals(Problem, other.Problem);

    internal bool Works(SpeedPadKey key)
    {
        if (!CanChange) return false;
        // While it is off the steps begin at the original speed, and there are none below that.
        if (key == SpeedPadKey.Slower) return On && Chosen > Least + .005f;
        return key != SpeedPadKey.Faster || !On || Chosen < Most - .005f;
    }
}

// The slip of paper with the speed, and the keys beside it. The same ink and printed dots as on the plates of
// the monsters. Only what can be pressed is yellow paper. Independent of Unity.
internal sealed class SpeedPadLayout
{
    // Units of the design. On a phone a key is as large as Touch says.
    private struct Sizes
    {
        internal float High, Key, Switch, Sign, Said, Slant, Line, Dotted, Pad, Gap, Sink, More;
        internal float Number, Word, Small, Label, Problem, Up, Under;
        internal int Dots;
    }

    private static readonly Sizes Desk = new Sizes
    {
        High = 46f, Key = 50f, Switch = 66f, Sign = 42f, Said = 100f, Slant = 9f, Line = 3f, Dotted = 40f, Dots = 3, Pad = 11f, Gap = 5f, Sink = 2f, More = 0f,
        Number = 29f, Word = 21f, Small = 14f, Label = 20f, Problem = 19f, Up = -7.5f, Under = 13.5f
    };

    private static readonly Sizes Phone = new Sizes
    {
        High = 92f, Key = 110f, Switch = 128f, Sign = 72f, Said = 158f, Slant = 17f, Line = 4.5f, Dotted = 74f, Dots = 4, Pad = 18f, Gap = 8f, Sink = 4f, More = 9f,
        Number = 52f, Word = 36f, Small = 25f, Label = 36f, Problem = 32f, Up = -14f, Under = 26f
    };

    internal const float LeastTouch = 84f, MostTouch = 124f;
    private const float UsualTouch = 112f, TouchInches = .275f;

    // Below what the game has at the upper edge, and below the bar that comes down there for a moment.
    internal const float FromTop = 178f, Margin = 8f;
    // Most of the open hands of the players end here, and the buttons of the game at the right edge begin so far from it.
    private const float HandsOnDesk = 690f, HandsOnPhone = 760f, RowsOnPhone = 610f, ColumnOnDesk = 92f, ColumnOnPhone = 136f;

    // How far to the left it may go to make room for something. inset: of the notch, which the game stays clear of.
    // On a phone it is so wide that it needs the room there as long as no hand is open.
    internal static float LeftEnd(bool phone, float inset = 0f) => phone ? Math.Min(HandsOnPhone, RowsOnPhone + inset) : HandsOnDesk;

    private Sizes _sizes;
    private float _k = 1f;
    private bool _keys;

    // The slip with its line, seen from its upper left corner. Neither a key that moves nor what is said about a
    // problem makes it any larger, or all of it would jump.
    internal PanelBox Slip { get; private set; }

    // How large a key has to be for a finger: 44 points, whatever the screen. dots: of the screen, per inch, or 0
    // when it does not say. pixel: one of them, in units.
    internal static float Touch(float dots, float pixel)
    {
        float size = dots > 1f && pixel > 0f ? dots * TouchInches * pixel : UsualTouch;
        return Math.Max(LeastTouch, Math.Min(MostTouch, size));
    }

    internal static float Scale(bool phone, float touch) => phone ? touch / Phone.Key : 1f;

    internal static string Label(SpeedPadScene scene) => scene.On ? "原速" : "加速";

    // Before the number.
    internal static string Lead(float speed) => speed > 1f ? "加速" : "放慢";

    private static bool Stands(float speed) => speed < .005f;

    // A speed that is no number.
    internal static string Word(float speed) => Stands(speed) ? "暂停" : SpeedRules.Name(speed);

    // The number alone, which has a font of its own, or nothing for a speed that is a word.
    internal static string Number(float speed)
    {
        if (Stands(speed)) return "";
        string name = SpeedRules.Name(speed);
        int end = name.IndexOf(' ');
        return end > 0 ? name.Substring(0, end) : "";
    }

    internal static string Chosen(float speed) => "设定 " + SpeedRules.Name(speed);

    internal void Draw(FightInk ink, SpeedPadScene scene, float scale, float pixel)
    {
        ink.Begin(scale, pixel);
        _sizes = scene.Phone ? Phone : Desk;
        _k = scale;
        _keys = scene.Keys;
        float mid = _sizes.High * .5f;
        if (!scene.Keys)
        {
            if (string.IsNullOrEmpty(scene.Problem)) Speed(ink, scene, mid);
            else Problem(ink, scene.Problem, 0f, mid);
            Slip = ink.Bounds;
        }
        else
        {
            float x = 0f;
            Key(ink, scene, SpeedPadKey.Slower, x, mid);
            x += Wide(SpeedPadKey.Slower) + _sizes.Line;
            Body(ink, scene, x, mid);
            x += _sizes.Sign + _sizes.Said + _sizes.Line;
            Key(ink, scene, SpeedPadKey.Faster, x, mid);
            x += Wide(SpeedPadKey.Faster) + _sizes.Line;
            Key(ink, scene, SpeedPadKey.Switch, x, mid);
            float line = PanelGrid.Thick(_sizes.Line * _k, pixel);
            Slip = new PanelBox(-line, -line, (x + Wide(SpeedPadKey.Switch) + _sizes.Slant) * _k + 2f * line, _sizes.High * _k + 2f * line);
            float below = _sizes.High + 2f * _sizes.Line + _sizes.Gap;
            if (string.IsNullOrEmpty(scene.Problem)) return;
            float from = scene.Leftwards ? x + Wide(SpeedPadKey.Switch) - ProblemWide(ink, scene.Problem) : 0f;
            Problem(ink, scene.Problem, from, mid + (scene.Upwards ? -below : below));
        }
    }

    private float Wide(SpeedPadKey key) => key == SpeedPadKey.Switch ? _sizes.Switch : _sizes.Key;

    // Where the lower left corner of a key is. The slips lie side by side and share their lines.
    private float Left(SpeedPadKey key)
    {
        if (key == SpeedPadKey.Slower) return 0f;
        float x = _sizes.Key + _sizes.Sign + _sizes.Said + 2f * _sizes.Line;
        return key == SpeedPadKey.Faster ? x : x + _sizes.Key + _sizes.Line;
    }

    // What is there, seen from the upper left corner of the paper. on: on the paper at all.
    internal SpeedPadKey At(float x, float y, out bool on)
    {
        x /= _k;
        y /= _k;
        on = false;
        if (!_keys || y < -_sizes.More || y > _sizes.High + _sizes.More) return SpeedPadKey.None;
        // As if it stood upright.
        x -= (_sizes.High - y) / _sizes.High * _sizes.Slant;
        float half = _sizes.Line * .5f;
        for (SpeedPadKey key = SpeedPadKey.Slower; key <= SpeedPadKey.Switch; key++)
        {
            float left = Left(key);
            if (x < left - half || x >= left + Wide(key) + half) continue;
            on = true;
            return key;
        }
        on = x >= 0f && x < Left(SpeedPadKey.Switch) && y >= 0f && y <= _sizes.High;
        return SpeedPadKey.None;
    }

    // How much room a finger has on a key, in units of the screen.
    internal PanelBox Room(SpeedPadKey key) =>
        new PanelBox((Left(key) - _sizes.Line * .5f) * _k, -_sizes.More * _k, (Wide(key) + _sizes.Line) * _k, (_sizes.High + 2f * _sizes.More) * _k);

    private void Paper(FightInk ink, float x, float mid, float first, FightPaper one, float second = 0f, FightPaper two = FightPaper.White) =>
        ink.Paper(x, mid, _sizes.High, _sizes.Slant, _sizes.Line, _sizes.Dotted, _sizes.Dots, first, one, second, two);

    // The slip alone: the sign, and in one line what it says.
    private void Speed(FightInk ink, SpeedPadScene scene, float mid)
    {
        ink.Dry = true;
        float said = Line(ink, scene, 0f, mid);
        ink.Dry = false;
        Paper(ink, 0f, mid, _sizes.Sign, FightPaper.Dark, said + 2f * _sizes.Pad);
        Sign(ink, scene.Applied, mid);
        Line(ink, scene, _sizes.Sign + _sizes.Pad + _sizes.Slant * .5f, mid);
    }

    private float Line(FightInk ink, SpeedPadScene scene, float x, float mid)
    {
        float from = x;
        string number = Number(scene.Applied);
        if (number.Length > 0) x += ink.Say(Lead(scene.Applied), false, _sizes.Word, PanelInk.Ink, x, mid) + _sizes.Gap * 1.4f;
        x += Value(ink, scene.Applied, number, x, mid, 1f);
        if (scene.Differs) x += _sizes.Gap * 2.6f + ink.Say(Chosen(scene.Chosen), false, _sizes.Small, PanelInk.Mark, x + _sizes.Gap * 2.6f, mid + _sizes.High * .06f);
        return x - from;
    }

    // Returns how wide it is.
    private float Value(FightInk ink, float speed, string number, float x, float mid, float size)
    {
        if (number.Length == 0) return ink.Say(Word(speed), false, _sizes.Word * 1.14f * size, PanelInk.Ink, x, mid);
        float wide = ink.Say(number, true, _sizes.Number * size, PanelInk.Ink, x, mid) + _sizes.Gap;
        return wide + ink.Say("倍", false, _sizes.Word * size, PanelInk.Ink, x + wide, mid);
    }

    // Between the keys it is always as wide as this, or they would slip away from under the finger.
    private void Body(FightInk ink, SpeedPadScene scene, float x, float mid)
    {
        // Small letters cannot be read on the printed dots.
        ink.Paper(x, mid, _sizes.High, _sizes.Slant, _sizes.Line, _sizes.Dotted, scene.Differs ? 1 : _sizes.Dots, _sizes.Sign, FightPaper.Dark, _sizes.Said);
        FightInk.Spot back = ink.Go(x, 0f);
        Sign(ink, scene.Applied, mid);
        ink.Back(back);
        float middle = x + _sizes.Sign + (_sizes.Said + _sizes.Slant) * .5f, size = scene.Differs ? .88f : 1f;
        string number = Number(scene.Applied);
        ink.Dry = true;
        float wide = Value(ink, scene.Applied, number, 0f, mid, size);
        ink.Dry = false;
        Value(ink, scene.Applied, number, middle - wide * .5f, scene.Differs ? mid + _sizes.Up : mid, size);
        if (scene.Differs) ink.Say(Chosen(scene.Chosen), false, _sizes.Small, PanelInk.Mark, middle - _sizes.Slant * .2f, mid + _sizes.Under, 0);
    }

    private float ProblemWide(FightInk ink, string text) => _sizes.Sign + ink.Wide(text, false, _sizes.Problem) + 2f * _sizes.Pad;

    private void Problem(FightInk ink, string text, float x, float mid)
    {
        Paper(ink, x, mid, _sizes.Sign, FightPaper.Dark, ProblemWide(ink, text) - _sizes.Sign);
        float half = _sizes.High * .07f, middle = x + (_sizes.Sign + _sizes.Slant) * .5f;
        ink.Rect(middle - half, mid - _sizes.High * .27f, 2f * half, _sizes.High * .32f, half * .5f, PanelInk.Lit);
        ink.Rect(middle - half, mid + _sizes.High * .13f, 2f * half, 2f * half, half * .5f, PanelInk.Lit);
        ink.Say(text, false, _sizes.Problem, PanelInk.Ink, x + _sizes.Sign + _sizes.Pad + _sizes.Slant * .5f, mid);
    }

    // Two arrows, one, one that is held up, or none: they differ in shape and not only in color.
    private void Sign(FightInk ink, float speed, float mid)
    {
        int color = SpeedRules.IsNormal(speed) ? PanelInk.Text : PanelInk.Lit;
        float middle = (_sizes.Sign + _sizes.Slant) * .5f, wide = _sizes.High * .27f, high = _sizes.High * .46f, bar = _sizes.High * .11f;
        if (Stands(speed))
        {
            ink.Rect(middle - bar * 1.7f, mid - high * .5f, bar, high, 0f, color);
            ink.Rect(middle + bar * .7f, mid - high * .5f, bar, high, 0f, color);
            return;
        }
        if (SpeedRules.IsNormal(speed))
        {
            ink.Arrow(middle - wide * .5f, mid, wide * 1.2f, high, color);
            return;
        }
        if (speed > 1f) ink.Arrow(middle - wide, mid, wide, high, color);
        else ink.Rect(middle - wide * .75f, mid - high * .5f, bar, high, 0f, color);
        ink.Arrow(middle, mid, wide, high, color);
    }

    private void Key(FightInk ink, SpeedPadScene scene, SpeedPadKey key, float x, float mid)
    {
        bool works = scene.Works(key), down = scene.Down == key;
        if (works) mid += down ? _sizes.Sink : scene.Lit == key ? -_sizes.Sink : 0f;
        float wide = Wide(key), middle = x + (wide + _sizes.Slant) * .5f;
        Paper(ink, x, mid, wide, !works ? FightPaper.Mute : down ? FightPaper.White : FightPaper.Yellow);
        if (key == SpeedPadKey.Switch)
        {
            ink.Say(Label(scene), false, _sizes.Label, PanelInk.Ink, middle, mid, 0);
            return;
        }
        float half = _sizes.High * .21f, thick = _sizes.High * .065f;
        ink.Rect(middle - half, mid - thick, 2f * half, 2f * thick, thick * .5f, PanelInk.Ink);
        if (key == SpeedPadKey.Faster) ink.Rect(middle - thick, mid - half, 2f * thick, 2f * half, thick * .5f, PanelInk.Ink);
    }

    // ── Where it goes ──

    // screen: how wide all of it is. safe: the part of it without a notch. x, y: where somebody has put the middle of
    // it, as a share of that part, and less than 0 when nobody has.
    internal static PanelBox Place(float screen, PanelBox safe, float wide, float high, bool phone, float x, float y)
    {
        float left, top;
        if (x >= 0f && y >= 0f)
        {
            left = safe.X + x * safe.W - wide * .5f;
            top = safe.Y + y * safe.H - high * .5f;
        }
        else
        {
            // In the middle, or beside the open hands on a screen that is not that wide.
            left = Math.Max((screen - wide) * .5f, Math.Min(RightEnd(safe, wide, phone), phone ? HandsOnPhone : HandsOnDesk));
            top = FromTop;
        }
        return Inside(safe, left, top, wide, high);
    }

    // As far to the right as the buttons there leave room for it.
    internal static float RightEnd(PanelBox safe, float wide, bool phone) => safe.Right - (phone ? ColumnOnPhone : ColumnOnDesk) - wide;

    internal static PanelBox Inside(PanelBox safe, float left, float top, float wide, float high) =>
        new PanelBox(Within(left, safe.X, safe.Right, wide), Within(top, safe.Y, safe.Bottom, high), wide, high);

    // The other way round, for keeping it.
    internal static void Share(PanelBox safe, PanelBox box, out float x, out float y)
    {
        x = safe.W > 0f ? PanelGrid.Clamp((box.MiddleX - safe.X) / safe.W, 0f, 1f) : .5f;
        y = safe.H > 0f ? PanelGrid.Clamp((box.MiddleY - safe.Y) / safe.H, 0f, 1f) : .5f;
    }

    private static float Within(float at, float from, float to, float size) => Math.Max(from + Margin, Math.Min(to - Margin - size, at));
}

// The open hands come out from the left, so it goes to their right. StepAside, which makes room for all the others,
// does not go there.
internal sealed class SpeedPadBeside
{
    private readonly StepAside _trial = new StepAside();

    // How far that is, or 0. home: its place. hands: also among the taken ones. least, most: how far to the left and
    // to the right it may go. width: of the screen.
    internal float Find(PanelBox home, IReadOnlyList<PanelBox> hands, IReadOnlyList<PanelBox> taken, float least, float most, float width)
    {
        float by = 0f;
        for (int i = 0; i < hands.Count; i++) if (home.Meets(hands[i].Grow(SpeedPadLayout.Margin))) by = Math.Max(by, Past(home, hands[i]));
        // The hands go too far. It can still go above or below them.
        if (home.X + by > most) by = 0f;
        // At another height a longer one may be in the way, and as a last resort it goes past anything.
        for (float next = by; ; )
        {
            if (Fits(new PanelBox(home.X + next, home.Y, home.W, home.H), taken, least, width)) return next;
            float after = float.MaxValue;
            for (int i = 0; i < taken.Count; i++)
            {
                float past = Past(home, taken[i]);
                if (past > next && past < after) after = past;
            }
            if (home.X + after > most) return by;
            next = after;
        }
    }

    private static float Past(PanelBox home, PanelBox other) => other.Right + SpeedPadLayout.Margin - home.X;

    private bool Fits(PanelBox home, IReadOnlyList<PanelBox> taken, float least, float width)
    {
        _trial.Leave();
        _trial.Choose(home, taken, least, width, false, 0f);
        var box = new PanelBox(home.X + _trial.X, home.Y + _trial.Y, home.W, home.H);
        for (int i = 0; i < taken.Count; i++) if (box.Meets(taken[i])) return false;
        return true;
    }
}
