using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
    /// <summary>What the panel above the hand looks like. Saved as a number.</summary>
    internal enum HandPanelStyle
    {
        /// <summary>A tab for each kind of card, tucked in behind the hand.</summary>
        Tabs = 0,
        /// <summary>One straight bar.</summary>
        Bar = 1,
        /// <summary>A badge for each kind of card, like the one on a stack of cards.</summary>
        Badges = 2,
    }

    internal enum HandPanelIcon
    {
        Cards,
        Attack,
        Defense,
        Effect,
    }

    /// <summary>A picture on the panel. Its place is the middle of it.</summary>
    internal struct HandPanelPicture
    {
        internal HandPanelIcon Icon;
        internal float X, Y, Size, Turn;
        /// <summary>From 0 to 1: how far it steps back, because there is no such card.</summary>
        internal float Dim;
    }

    /// <summary>Some text on the panel. Its place is where the first letter stands.</summary>
    internal struct HandPanelText
    {
        internal string Text;
        /// <summary>In the number font of the game, else in the one for words.</summary>
        internal bool Digits;
        internal int Size, Spacing, Color;
        /// <summary>How far the dark outline reaches.</summary>
        internal float Rim;
        internal float Alpha;
        internal HandPanelFrame At;
    }

    /// <summary>What the panel has to show, and where. Lengths are in units of the game: the screen is at least 1080 high.</summary>
    internal struct HandPanelScene
    {
        /// <summary>The hand lies along the lower edge of this area.</summary>
        internal float Width, Height;
        /// <summary>One pixel of the screen.</summary>
        internal float Pixel;
        /// <summary>The size of the panel. It grows away from the cards.</summary>
        internal float Size;
        /// <summary>How far the player has moved it to the right, and up.</summary>
        internal float Side, Lift;
        /// <summary>From 0 to 1: the game has enlarged the whole hand.</summary>
        internal float Enlarged;
        /// <summary>Made for fingers.</summary>
        internal bool Finger;
        internal int? Cards, Limit;

        internal bool Same(in HandPanelScene other) => Width == other.Width && Height == other.Height && Pixel == other.Pixel
            && Size == other.Size && Side == other.Side && Lift == other.Lift && Enlarged == other.Enlarged
            && Finger == other.Finger && Cards == other.Cards && Limit == other.Limit;
    }

    /// <summary>A part of the panel that is painted on its own, and the figures it has been painted from.</summary>
    internal sealed class HandPanelPart
    {
        private readonly float[] _figures = new float[20];
        private int _at;

        internal readonly HandPanelMesh Mesh = new HandPanelMesh();

        /// <summary>One of the figures named since the start is another one than last time.</summary>
        internal bool Changed { get; private set; }

        internal HandPanelPart Start()
        {
            _at = 0;
            Changed = Mesh.Version == 0;
            return this;
        }

        internal HandPanelPart Is(float figure)
        {
            if (_figures[_at] != figure)
            {
                _figures[_at] = figure;
                Changed = true;
            }
            _at++;
            return this;
        }
    }

    /// <summary>
    /// The width of a text as the game draws it, with the space after each letter. The size is that of the font.
    /// </summary>
    internal delegate float HandPanelRuler(string text, bool digits, int size, int spacing);

    /// <summary>
    /// How the panel above the hand is laid out and painted, and what is where on it. The three looks have the same
    /// cells in the same order and differ in the line they stand on and in what is behind them. The first row is always
    /// there: how many cards, how many of each kind, and a button for the second row, which holds the settings.
    /// It knows nothing of the game or of FairyGUI.
    /// </summary>
    internal abstract class HandPanelLook
    {
        // Opaque throughout. The game blends in linear light, where a dark plate that lets a bright board through
        // turns to a pale grey.
        internal const int Edge = 0x0E0B15, Dusk = 0x2C273B, Rim = 0x8B84A3, White = 0xFFFFFF;
        protected const int Raised = 0x454059, Bright = 0x5E5776;
        /// <summary>The colours of the card types, as they are on the cards.</summary>
        internal const int AttackColor = 0xF5222F, DefenseColor = 0x12DDF2, EffectColor = 0xBDEB00;
        private const int Pale = 0xE4E0EE, Off = 0xCBC5DB, Nothing = 0x8F88A6, Yellow = 0xFFC83D, OnYellow = 0x2A1B00;
        private const int Orange = 0xFF8A1F, OnOrange = 0x2A1000;
        /// <summary>The outline of the letters. HandPanelLetters draws it.</summary>
        internal const int Ink = 0x0A0810;
        protected const int Black = 0x15111E;

        private const string MergeWords = "合并相同的牌", SortWords = "按类型排列";

        // The fan of the cards is a part of a circle around a point this far below the hand. An enlarged hand is
        // moved up, and its cards reach further out.
        internal const float FanMiddle = 810f, EnlargedLift = 100f;
        private const float EnlargedReach = 86f;
        // Half of a card, and of one that is enlarged, as an angle around that point.
        private const float CardHalf = 0.088f, LargeCardHalf = 0.146f;
        /// <summary>How far the panel can be moved from its place, to either side and up.</summary>
        internal const float MostSide = 420f, MostLift = 300f;

        private const float TickBox = 17f;
        private const float FreeTime = 0.04f, SinkTime = 0.03f, OverTime = 0.05f, LongestStep = 0.05f;

        // The figures of a look, at size 1. Up is measured from the line that it stands on.
        protected bool Straight;
        protected float Base, Rise;            // Where it ends towards the cards, and the line above that. It grows from there.
        protected float Middle, Top, SecondMiddle, RowHeight = 40f;
        protected float IconSize, CardSize, DigitSize, Outline;
        protected float CountLeft, CountRight, KindLeft, KindRight, MoreSide, Gap;
        protected float Low, LowUnderCard, High, Beside; // How far out it takes the pointer.
        protected float TagGap;

        private readonly HandPanelRuler _ruler;
        private readonly float[] _x = new float[HandCardPanelState.Cells];
        private readonly float[] _w = new float[HandCardPanelState.Cells];
        private readonly float[] _free = new float[HandCardPanelState.Cells];
        private readonly bool[] _bare = new bool[HandCardPanelState.Cells];
        private readonly List<float> _cardsSeen = new List<float>(32);
        private HandPanelScene _scene, _asked;
        private HandCardCounts _counts;
        private float _size = 1f, _bend, _shift, _middleX, _middleY, _tag, _over, _freeAny, _sink;
        private string _limit = "/-";
        private int? _limitWritten;
        private bool _known;

        internal readonly HandCardPanelState State = new HandCardPanelState();

        /// <summary>What is painted, from the back to the front: the ground, each cell, and how many cards are too many.</summary>
        internal readonly HandPanelPart[] Parts = new HandPanelPart[PartCount];
        internal const int PartCount = TagPart + 1;
        private const int GroundPart = 0, TagPart = HandPanelCell.Settings - HandPanelCell.Body + 1;

        internal readonly List<HandPanelText> Texts = new List<HandPanelText>(12);
        internal readonly List<HandPanelPicture> Pictures = new List<HandPanelPicture>(4);

        /// <summary>From where to where each card of the hand reaches, as angles around the middle of the fan.</summary>
        internal readonly List<float> CardsInFront = new List<float>(32);

        /// <summary>Behind the cards. Else in front of them, but still behind one that is enlarged.</summary>
        internal bool BehindCards { get; private protected set; }

        /// <summary>Where it is now. That can be less far out than the player has asked for in a larger window.</summary>
        internal float Side => _scene.Side;
        internal float Lift => _scene.Lift;

        protected float Left { get; private set; }
        protected float Right { get; private set; }

        /// <summary>The second row comes in once there is room for it.</summary>
        protected float SecondRow => Clamp((State.Open - 0.35f) / 0.65f, 0f, 1f);

        private protected HandPanelLook(HandPanelRuler ruler)
        {
            _ruler = ruler;
            for (int i = 0; i < Parts.Length; i++) Parts[i] = new HandPanelPart();
        }

        internal static HandPanelLook Of(HandPanelStyle style, HandPanelRuler ruler)
        {
            switch (style)
            {
                case HandPanelStyle.Bar: return new HandPanelBar(ruler);
                case HandPanelStyle.Badges: return new HandPanelBadges(ruler);
                default: return new HandPanelTabs(ruler);
            }
        }

        /// <summary>Moves everything on by this many seconds. False: nothing has changed, no need to draw again.</summary>
        internal bool Step(HandPanelScene scene, float seconds, HandCardFilterMode filter, HandCardCounts counts, bool visible)
        {
            seconds = Clamp(seconds, 0f, LongestStep);
            bool changed = !_known || !_asked.Same(scene) || !_counts.Same(counts);
            if (changed)
            {
                _asked = _scene = scene;
                _counts = counts;
                _size = scene.Size;
                Measure();
            }
            changed |= State.Step(seconds, filter, counts, visible);
            if (changed)
            {
                Arrange();
                _scene.Lift = Clamp(_asked.Lift, 0f, MostLift);
                Reach(_scene.Lift, out float left, out float right);
                _scene.Side = Clamp(_asked.Side, -left, right);
                Settle();
            }
            if (HaveCardsMoved() || changed)
            {
                for (HandPanelCell cell = HandPanelCell.Count; cell <= HandPanelCell.More; cell++) _bare[(int)cell] = IsFree(cell);
            }

            bool any = false;
            for (HandPanelCell cell = HandPanelCell.Count; cell <= HandPanelCell.More; cell++)
            {
                any |= _bare[(int)cell];
                changed |= Ease(ref _free[(int)cell], _bare[(int)cell] ? 1f : 0f, seconds, FreeTime);
            }
            changed |= Ease(ref _freeAny, any ? 1f : 0f, seconds, FreeTime);
            changed |= Ease(ref _sink, State.Preview != HandCardFilterMode.All ? 1f : 0f, seconds, SinkTime);
            changed |= Ease(ref _over, TooMany > 0 ? 1f : 0f, seconds, OverTime);
            _known = true;
            return changed;
        }

        // ---------- Where things are ----------

        /// <summary>The cell at this point of the area. Body: on the panel, but on none of them.</summary>
        internal HandPanelCell At(float x, float y, bool underCard)
        {
            HandPanelMesh.Find(_bend, (x - _middleX) / _size, (y - _middleY) / _size, out float along, out float up);
            along -= _shift;
            if (up < (underCard ? LowUnderCard : Low) || up > Highest || along < Leftmost || along > Rightmost) return HandPanelCell.None;
            // The first row never answers for the second one, however far that is out.
            bool above = State.Open > 0f && up > Top + 1f, second = above && State.IsInReach;
            if (above && !second) return HandPanelCell.Body;
            float best = second ? 4.5f : Gap * 0.5f + 0.5f;
            HandPanelCell found = HandPanelCell.Body;
            for (HandPanelCell cell = second ? HandPanelCell.Merge : HandPanelCell.Count; cell <= (second ? HandPanelCell.Settings : HandPanelCell.More); cell++)
            {
                float away = Math.Abs(along - _x[(int)cell]) - _w[(int)cell] * 0.5f;
                if (away >= best) continue;
                best = away;
                found = cell;
            }
            return found;
        }

        /// <summary>The middle of a cell. Only the tests ask for it.</summary>
        internal void Where(HandPanelCell cell, out float x, out float y)
        {
            HandPanelFrame frame = Frame(_x[(int)cell], IsSecond(cell) ? SecondMiddle : Middle, 1f);
            x = frame.X;
            y = frame.Y;
        }

        /// <summary>The box around everything that takes the pointer.</summary>
        internal void Bounds(out float left, out float top, out float right, out float bottom)
        {
            left = top = float.MaxValue;
            right = bottom = float.MinValue;
            const int steps = 8;
            for (int i = 0; i <= steps; i++)
            {
                float along = Leftmost + (Rightmost - Leftmost) * i / steps;
                for (int k = 0; k < 2; k++)
                {
                    HandPanelFrame at = Frame(along, k == 0 ? Low : Highest, 1f);
                    left = Math.Min(left, at.X);
                    right = Math.Max(right, at.X);
                    top = Math.Min(top, at.Y);
                    bottom = Math.Max(bottom, at.Y);
                }
            }
        }

        private float Highest => High + RowHeight * (State.IsInReach ? 1f : State.Open) + (_scene.Finger ? 8f : 0f);
        private float Leftmost => Left - Beside - _tag;
        private float Rightmost => Right + Beside;

        // ---------- Moving it ----------

        /// <summary>
        /// Where the panel is once the pointer has gone from one point to another. What has been taken hold of stays
        /// under the pointer. side and lift: where the panel was then.
        /// </summary>
        internal void Drag(float fromX, float fromY, float side, float lift, float x, float y, out float newSide, out float newLift)
        {
            if (Straight)
            {
                Reach(lift, out float left, out float right);
                newSide = Clamp(side + x - fromX, -left, right);
                newLift = Clamp(lift + fromY - y, 0f, MostLift);
                return;
            }
            float home = Home, middle = FanY;
            float radius = Radius(fromX, fromY), angle = Angle(x, y);
            float along = (Angle(fromX, fromY) - side / home) * (home + lift);
            newLift = Clamp(lift + Radius(x, y) - radius, 0f, MostLift);
            newSide = Turned(newLift);
            // Where it cannot go further to the side, it follows the pointer up and down only.
            double lean = Math.Cos(newSide / home + along / (home + newLift));
            newLift = Clamp(lift + (float)((middle - y) / Math.Max(0.2, lean)) - radius, 0f, MostLift);
            newSide = Turned(newLift);

            float Turned(float up)
            {
                Reach(up, out float left, out float right);
                return Clamp((angle - along / (home + up)) * home, -left, right);
            }
        }

        // How far it can go to both sides without leaving the screen.
        private void Reach(float lift, out float left, out float right)
        {
            float half = _scene.Width * 0.5f;
            if (Straight)
            {
                left = Clamp(half + (Left - _tag) * _size - 20f, 0f, MostSide);
                right = Clamp(half - Right * _size - 16f, 0f, MostSide);
                return;
            }
            float home = Home;
            double widest = Math.Asin(Math.Min(1.0, half / (home + lift + (Top + RowHeight + 6f) * _size)));
            left = Room(_tag - Left);
            right = Room(Right);

            float Room(float reach) => Clamp((float)(home * (widest - (reach * _size + 16f) / (home + lift))), 0f, MostSide);
        }

        private float Home => Base + EnlargedReach * _scene.Enlarged + Rise * _size;
        private float FanY => _scene.Height + FanMiddle - EnlargedLift * _scene.Enlarged;

        private float Radius(float x, float y)
        {
            float dx = x - _middleX, dy = FanY - y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private float Angle(float x, float y) => (float)Math.Atan2(x - _middleX, FanY - y);

        private void Settle()
        {
            _middleX = _scene.Width * 0.5f;
            if (Straight)
            {
                _bend = 0f;
                _shift = _scene.Side / _size;
                _middleY = _scene.Height - Home - EnlargedLift * _scene.Enlarged - _scene.Lift;
                return;
            }
            float home = Home;
            _bend = (home + _scene.Lift) / _size;
            _shift = _scene.Side / home * _bend;
            _middleY = FanY - home - _scene.Lift;
        }

        protected HandPanelFrame Frame(float along, float up, float size)
        {
            HandPanelMesh.Place(_bend, along + _shift, up, out float x, out float y, out float turn);
            return new HandPanelFrame(_middleX + x * _size, _middleY + y * _size, turn, _size * size);
        }

        // ---------- How wide things are ----------

        // A number keeps the room of one digit at least, so that the cells stay where they are when it changes.
        private void Measure()
        {
            for (HandPanelCell cell = HandPanelCell.Count; cell <= HandPanelCell.More; cell++) State.SetWidth(cell, Natural(cell, CountOf(cell)));
            _tag = TooMany > 0 ? 2f * TagHalf + 4f : 0f;
        }

        private float Natural(HandPanelCell cell, int? number)
        {
            if (cell == HandPanelCell.More) return Math.Max(22f + 2f * MoreSide, _scene.Finger ? 100f / _size : 0f);
            float digits = Math.Max(Wide(Number(number), true, DigitSize), Wide("8", true, DigitSize));
            return cell == HandPanelCell.Count
                ? CountLeft + CardSize + 6f + digits + 1f + Wide(LimitText, true, 19f) + CountRight
                : KindLeft + IconSize + 5f + digits + KindRight;
        }

        // Around the middle, as if the hand had one digit: a second one grows to the left and nothing else moves.
        // The two switches of the second row share the room up to the last cell, which has the settings above it.
        private void Arrange()
        {
            float all = 4f * Gap;
            for (HandPanelCell cell = HandPanelCell.Count; cell <= HandPanelCell.More; cell++) all += _w[(int)cell] = State.Width(cell);
            float extra = _w[(int)HandPanelCell.Count] - Natural(HandPanelCell.Count, 8);
            float at = Left = -(all - extra) * 0.5f - extra;
            Right = at + all;
            for (HandPanelCell cell = HandPanelCell.Count; cell <= HandPanelCell.More; cell++)
            {
                float width = _w[(int)cell];
                _x[(int)cell] = at + width * 0.5f;
                at += width + Gap;
            }
            float merge = SwitchWidth(MergeWords), sort = SwitchWidth(SortWords), end = Right - _w[(int)HandPanelCell.More] - 16f;
            float beside = (end - Left - merge - sort) * 0.5f;
            Put(HandPanelCell.Merge, Left, merge + beside);
            Put(HandPanelCell.Sort, Left + merge + beside + 8f, sort + beside);
            Put(HandPanelCell.Settings, Right - _w[(int)HandPanelCell.More], _w[(int)HandPanelCell.More]);

            void Put(HandPanelCell cell, float left, float width)
            {
                _w[(int)cell] = width;
                _x[(int)cell] = left + width * 0.5f;
            }
        }

        private float SwitchWidth(string words) => TickBox + 8f + Wide(words, false, WordSize);

        // Small windows shrink everything. Words stay large enough to be read.
        private float WordSize => Clamp((float)Math.Ceiling(12f * _scene.Pixel / _size), 18f, 21f);

        private float TagHalf => Wide(TagText, false, 20f) * 0.5f + 8f;
        private string TagText => TagWords[Math.Min(Math.Max(TooMany, 1), TagWords.Length) - 1];
        private int TooMany => HandCardOrganizerPolicy.CardsOverLimit(_scene.Cards, _scene.Limit);

        private float Wide(string text, bool digits, float size) => _ruler(text, digits, FontSize(size), digits ? Spacing : 0) / _size;
        private int FontSize(float size) => Math.Max(1, (int)(size * _size + 0.5f));
        private int Spacing => Math.Max(1, (int)(_size + 0.5f));

        // A replay knows the cards only once it has shown them.
        private int? CountOf(HandPanelCell cell) => cell == HandPanelCell.Count || !_scene.Cards.HasValue
            ? _scene.Cards : _counts.Of(HandCardPanelState.FilterOf(cell));

        private string LimitText
        {
            get
            {
                if (_limitWritten != _scene.Limit) _limit = "/" + ((_limitWritten = _scene.Limit)?.ToString() ?? "-");
                return _limit;
            }
        }

        private static readonly string[] Numbers = Row(100, i => i.ToString()), TagWords = Row(20, i => "超" + (i + 1));

        private static string Number(int? number) => !number.HasValue ? "-"
            : number.Value >= 0 && number.Value < Numbers.Length ? Numbers[number.Value] : number.Value.ToString();

        private static string[] Row(int count, Func<int, string> make)
        {
            var row = new string[count];
            for (int i = 0; i < count; i++) row[i] = make(i);
            return row;
        }

        // ---------- Painting ----------

        /// <summary>
        /// Paints what has changed. Parts, Texts and Pictures have all of it afterwards, in units of the area.
        /// </summary>
        internal void Draw()
        {
            Texts.Clear();
            Pictures.Clear();
            float second = SecondRow, open = State.Open;

            if (Part(GroundPart).Is(Left).Is(Right).Is(open).Is(FreeAnywhere).Is(Sunk).Changed)
            {
                Begin();
                if (open > 0.01f || Straight) Ground(open);
                Mesh.End();
            }

            for (HandPanelCell cell = HandPanelCell.Count; cell <= HandPanelCell.Settings; cell++)
            {
                bool isSecond = IsSecond(cell);
                float alpha = isSecond ? second : 1f, up = isSecond ? SecondMiddle : Middle + Raise(cell);
                float size = 1f + 0.04f * Lit(cell) - 0.07f * State.Press(cell) + 0.18f * State.Jump(cell) + 0.03f * Picked(cell);
                HandPanelFrame at = Frame(X(cell), up, size);
                if (Part(GroundPart + (cell - HandPanelCell.Body)).Is(X(cell)).Is(W(cell)).Is(up).Is(size).Is(open).Is(Lit(cell)).Is(State.Press(cell)).Is(State.Chosen(cell))
                    .Is(State.Dim(cell)).Is(Free(cell)).Is(FreeAnywhere).Is(Sunk).Changed)
                {
                    Begin();
                    if (alpha > 0.01f) Shapes(cell, at, alpha);
                    Mesh.End();
                }
                if (alpha > 0.01f) Content(cell, at, alpha);
            }

            float half = TagHalf, tagSize = 0.6f + 0.4f * _over + 0.18f * State.Jump(HandPanelCell.Count);
            HandPanelFrame tag = Frame(Left - TagGap - half, Middle, tagSize);
            if (Part(TagPart).Is(Left).Is(half).Is(tagSize).Is(_over).Changed)
            {
                Begin();
                Mesh.Flat(tag);
                if (_over > 0.01f) Mesh.Plate(-half, half, -13f, 13f, 8f, Orange, _over, new HandPanelBorder(0f, 0, 2.6f, Edge, _over));
                Mesh.End();
            }
            if (_over > 0.01f) Write(tag, 8f - half, 0f, TagText, false, 20f, OnOrange, 0f, _over);
        }

        /// <summary>The part that is being painted.</summary>
        protected HandPanelMesh Mesh { get; private set; }

        // Every figure that the part is made from is named after this. While all of them are the same, it stays as it is.
        private HandPanelPart Part(int index)
        {
            HandPanelPart part = Parts[index];
            Mesh = part.Mesh;
            return part.Start().Is(_bend).Is(_shift).Is(_size).Is(_scene.Pixel).Is(_middleX).Is(_middleY);
        }

        private void Begin() => Mesh.Begin(_bend, _scene.Pixel, _size, _middleX, _middleY);

        /// <summary>What is behind all of the cells.</summary>
        protected abstract void Ground(float open);

        /// <summary>What is behind the content of a cell of the first row, from the back to the front.</summary>
        protected abstract void Plates(HandPanelCell cell, float open);

        /// <summary>How far the content of a cell is above its place.</summary>
        protected virtual float Raise(HandPanelCell cell) => 0f;

        protected float X(HandPanelCell cell) => _x[(int)cell];
        protected float W(HandPanelCell cell) => _w[(int)cell];

        /// <summary>Whether there is no card in front of the cell, and whether there is any such cell.</summary>
        protected float Free(HandPanelCell cell) => _free[(int)cell];
        protected float FreeAnywhere => _freeAny;

        /// <summary>The cards have sunk a little, because one kind is looked at.</summary>
        protected float Sunk => _sink;

        protected float Lit(HandPanelCell cell) => State.Hover(cell) * (IsSecond(cell) ? SecondRow : 1f);
        protected float Picked(HandPanelCell cell) => IsKind(cell) ? State.Chosen(cell) : 0f;
        protected float MoreOpen(HandPanelCell cell) => cell == HandPanelCell.More ? State.Chosen(cell) : 0f;

        protected static bool IsKind(HandPanelCell cell) => cell >= HandPanelCell.Attack && cell <= HandPanelCell.Effect;
        private static bool IsSecond(HandPanelCell cell) => cell >= HandPanelCell.Merge;

        protected int KindColor(HandPanelCell cell)
        {
            int color = cell == HandPanelCell.Attack ? AttackColor : cell == HandPanelCell.Defense ? DefenseColor : EffectColor;
            return Mix(color, White, 0.14f * Lit(cell));
        }

        private int ChipColor(HandPanelCell cell) => Mix(Raised, Bright, Lit(cell));

        protected void Plate(float left, float right, float low, float high, float corner, int color, float alpha = 1f, in HandPanelBorder border = default)
        {
            Mesh.Plate(left + _shift, right + _shift, low, high, corner, color, alpha, border);
        }

        /// <summary>Around a round icon and on to the right of it.</summary>
        protected void Badge(float icon, float radius, float right, float half, float corner, float up, int color, in HandPanelBorder border)
        {
            Mesh.Badge(icon + _shift, radius, right + _shift, half, corner, up, color, 1f, border);
        }

        private void Shapes(HandPanelCell cell, HandPanelFrame at, float alpha)
        {
            float lit = Lit(cell), left = -W(cell) * 0.5f;
            // In the second row all of them have a lighter ground: something to click on.
            if (IsSecond(cell)) Plate(X(cell) + left, X(cell) - left, SecondMiddle - 14f, SecondMiddle + 14f, 9f, ChipColor(cell), alpha);
            else Plates(cell, State.Open);
            Mesh.Flat(at);
            switch (cell)
            {
                case HandPanelCell.Settings:
                    Gear(at, 9.5f, Mix(Off, White, lit), ChipColor(cell), alpha);
                    break;
                case HandPanelCell.Merge:
                case HandPanelCell.Sort:
                    Box(-SwitchWidth(WordsOf(cell)) * 0.5f, State.Chosen(cell), alpha);
                    break;
                case HandPanelCell.More:
                    int dots = Mix(Off, White, Math.Max(lit, State.Chosen(cell)));
                    for (int i = -1; i <= 1; i++) Mesh.Disc(i * 8f, 0f, 2.7f, dots, alpha);
                    break;
                case HandPanelCell.Count:
                    break;
                default:
                    // An icon without a ground of its own would let the board through.
                    if (Outline <= 0f && State.Dim(cell) > 0.01f) Mesh.Disc(left + KindLeft + IconSize * 0.5f, 0f, IconSize * 0.5f - 1f, Black, alpha);
                    break;
            }
        }

        private void Content(HandPanelCell cell, HandPanelFrame at, float alpha)
        {
            float left = -W(cell) * 0.5f;
            switch (cell)
            {
                case HandPanelCell.Merge:
                case HandPanelCell.Sort:
                    string words = WordsOf(cell);
                    int color = Mix(Off, White, Math.Max(State.Chosen(cell), Lit(cell)));
                    Write(at, TickBox + 8f - SwitchWidth(words) * 0.5f, 0f, words, false, WordSize, color, 0f, alpha);
                    break;
                case HandPanelCell.Count:
                    left += CountLeft;
                    Picture(HandPanelIcon.Cards, at, left + CardSize * 0.5f, CardSize * 1.32f, 0f);
                    left += CardSize + 6f;
                    left += Write(at, left, 0f, Number(_scene.Cards), true, DigitSize, White, Outline, alpha) + 1f;
                    Write(at, left, 3f, LimitText, true, 19f, Pale, Outline, alpha);
                    break;
                case HandPanelCell.Attack:
                case HandPanelCell.Defense:
                case HandPanelCell.Effect:
                    left += KindLeft;
                    // Dim means one thing only: there is no such card in the hand.
                    float dim = State.Dim(cell), rim = Outline + (Math.Max(Outline, 2.5f) - Outline) * Picked(cell);
                    Picture(HandPanelIcon.Attack + (cell - HandPanelCell.Attack), at, left + IconSize * 0.5f, IconSize, dim);
                    Write(at, left + IconSize + 5f, 0f, Number(CountOf(cell)), true, DigitSize, Mix(White, Nothing, dim), rim, alpha);
                    break;
            }
        }

        private static string WordsOf(HandPanelCell cell) => cell == HandPanelCell.Merge ? MergeWords : SortWords;

        // Next to it stands what it is for. Both of them can be ticked.
        private void Box(float left, float on, float alpha)
        {
            int rim = Mix(Off, Yellow, on);
            Mesh.Plate(left + 2f, left + TickBox - 2f, 2f - TickBox * 0.5f, TickBox * 0.5f - 2f, 3f, Mix(Dusk, rim, on), alpha, new HandPanelBorder(2f, rim, 0f, 0, alpha));
            if (on <= 0.01f) return;
            Mesh.Line(left + 4.2f, -0.2f, left + 7.4f, -3.4f, 1.4f, OnYellow, on * alpha);
            Mesh.Line(left + 7.4f, -3.4f, left + 13f, 3.4f, 1.4f, OnYellow, on * alpha);
        }

        private void Gear(HandPanelFrame at, float radius, int color, int hole, float alpha)
        {
            for (int i = 0; i < 4; i++)
            {
                Mesh.Flat(at.Turned(45f * i));
                Mesh.Plate(-radius, radius, -radius * 0.23f, radius * 0.23f, 0f, color, alpha);
            }
            Mesh.Flat(at);
            Mesh.Disc(0f, 0f, radius * 0.74f, color, alpha);
            Mesh.Disc(0f, 0f, radius * 0.34f, hole, alpha);
        }

        private void Picture(HandPanelIcon icon, HandPanelFrame at, float right, float size, float dim)
        {
            at.At(right, 0f, out float x, out float y);
            Pictures.Add(new HandPanelPicture { Icon = icon, X = x, Y = y, Size = size * at.Size, Turn = at.Turn, Dim = dim });
        }

        // The middle of the letters is this far below the middle of the cell. Returns how wide they are.
        private float Write(HandPanelFrame at, float right, float down, string text, bool digits, float size, int color, float rim, float alpha)
        {
            int font = FontSize(size), spacing = digits ? Spacing : 0;
            at.At(right, down + font / _size * (digits ? 0.36f : 0.37f), out float x, out float y);
            Texts.Add(new HandPanelText
            {
                Text = text, Digits = digits, Size = font, Spacing = spacing, Color = color, Rim = rim * _size, Alpha = alpha,
                At = new HandPanelFrame(x, y, at.Turn, at.Size / _size),
            });
            return Wide(text, digits, size);
        }

        // ---------- Whether cards are in front ----------

        /// <summary>Adds a card of the hand to CardsInFront. Its place is the middle of it.</summary>
        internal void SeeCard(in HandPanelScene scene, float x, float y, bool enlarged)
        {
            double down = scene.Height + FanMiddle - EnlargedLift * scene.Enlarged - y;
            float angle = (float)Math.Atan2(x - scene.Width * 0.5f, down), half = enlarged ? LargeCardHalf : CardHalf;
            CardsInFront.Add(angle - half);
            CardsInFront.Add(angle + half);
        }

        private bool HaveCardsMoved()
        {
            bool same = _cardsSeen.Count == CardsInFront.Count;
            for (int i = 0; same && i < _cardsSeen.Count; i++) same = _cardsSeen[i] == CardsInFront[i];
            if (same) return false;
            _cardsSeen.Clear();
            _cardsSeen.AddRange(CardsInFront);
            return true;
        }

        private bool IsFree(HandPanelCell cell)
        {
            if (!BehindCards || _scene.Lift > 8f) return true;
            const int steps = 12;
            int open = 0;
            for (int i = 0; i < steps; i++)
            {
                float along = X(cell) + W(cell) * ((i + 0.5f) / steps - 0.5f), angle = (along + _shift) / _bend;
                bool covered = false;
                for (int k = 0; k + 1 < CardsInFront.Count && !covered; k += 2) covered = angle > CardsInFront[k] && angle < CardsInFront[k + 1];
                if (!covered) open++;
            }
            return open > 4;
        }

        private bool Ease(ref float value, float goal, float seconds, float pace)
        {
            float left = goal - value;
            if (left == 0f) return false;
            value = !_known || Math.Abs(left) < 0.02f ? goal : value + left * (1f - (float)Math.Exp(-seconds / pace));
            return true;
        }

        protected static int Mix(int from, int to, float t) => HandPanelMesh.Mix(from, to, t);
        protected static float Between(float from, float to, float t) => from + (to - from) * t;
        private static float Clamp(float value, float low, float high) => value < low ? low : value > high ? high : value;
    }

    /// <summary>A tab for each kind of card and for the number of cards, tucked in behind the hand.</summary>
    internal sealed class HandPanelTabs : HandPanelLook
    {
        internal HandPanelTabs(HandPanelRuler ruler) : base(ruler)
        {
            BehindCards = true;
            Base = 1060f;
            Rise = 25f;
            Middle = -2f;
            Top = 18f;
            SecondMiddle = 37.5f;
            IconSize = 30f;
            CardSize = 20f;
            DigitSize = 28f;
            Outline = 1.6f;
            CountLeft = CountRight = KindLeft = KindRight = 9f;
            MoreSide = 7f;
            Gap = 14f;
            Low = -23f;
            LowUnderCard = -13f;
            High = 30f;
            Beside = 12f;
            TagGap = 2f;
        }

        protected override float Raise(HandPanelCell cell) => cell <= HandPanelCell.More ? 0.8f * Out(cell) : 0f;

        // The one that is chosen is pulled out furthest. With the second row out they are cells of one large tab.
        private float Out(HandPanelCell cell)
        {
            float picked = Picked(cell);
            return (10f * picked + 5f * Lit(cell) * (1f - picked) - 4f * State.Press(cell)) * (1f - State.Open);
        }

        // It reaches in behind the cards. Where there is none in front it stops short, and a whole tab can be seen.
        private float Foot(float free, float end) => Between(-35f - 16f * Sunk, end, free);

        protected override void Ground(float open) => Tab(Left - 12f, Right + 12f, Foot(FreeAnywhere, -28f), Top + RowHeight * open, 14f, Dusk, 0f, 1f);

        protected override void Plates(HandPanelCell cell, float open)
        {
            float lit = Lit(cell), picked = Picked(cell), edge = Math.Max(lit, picked), left = X(cell) - W(cell) * 0.5f, right = left + W(cell);
            int color = Mix(Mix(Dusk, Raised, Math.Max(lit, 0.6f * MoreOpen(cell))), KindColor(cell), picked);
            if (open < 0.99f) Tab(left, right, Foot(Free(cell), -21f), Top + Out(cell), 12f, color, edge, 1f - open);
            if (open > 0.01f) Plate(left, right, Foot(FreeAnywhere, -20f), Top - 3f, 10f, color, open, new HandPanelBorder(1.6f, Mix(Bright, White, edge), 0f, 0, open));
        }

        // bright: how white its border is.
        private void Tab(float left, float right, float low, float high, float corner, int color, float bright, float alpha)
        {
            float border = Between(1.6f, 2.2f, bright);
            Plate(left, right, low, high, corner, color, alpha, new HandPanelBorder(border, Mix(Rim, White, bright), border + 3f, Edge, alpha));
        }
    }

    /// <summary>One straight bar with a key for each kind of card.</summary>
    internal sealed class HandPanelBar : HandPanelLook
    {
        internal HandPanelBar(HandPanelRuler ruler) : base(ruler)
        {
            Straight = true;
            Base = 265f;
            Rise = 26f;
            Top = 18f;
            RowHeight = SecondMiddle = 38f;
            IconSize = 30f;
            CardSize = 20f;
            DigitSize = 28f;
            Outline = 1.6f;
            CountLeft = 2f;
            CountRight = MoreSide = 6f;
            KindLeft = KindRight = Gap = 8f;
            Low = -30f;
            LowUnderCard = -24f;
            High = 28f;
            Beside = 14f;
            TagGap = 10f;
        }

        protected override void Ground(float open) => Plate(Left - 11f, Right + 7f, -21f, 21f + RowHeight * open, 14f, Dusk, 1f, new HandPanelBorder(2f, Rim, 5f, Edge));

        protected override void Plates(HandPanelCell cell, float open)
        {
            bool isCount = cell == HandPanelCell.Count;
            float lit = Lit(cell), picked = Picked(cell), left = X(cell) - W(cell) * 0.5f, right = left + W(cell);
            // The number of cards is no key, only something to hold on to, and neither is a kind without cards.
            float key = Math.Max(lit, isCount ? 0f : 1f - (IsKind(cell) ? State.Dim(cell) : 0f));
            if (key > 0.01f)
            {
                int color = isCount ? Raised : Mix(Raised, Bright, Math.Max(lit, 0.5f * MoreOpen(cell)));
                Plate(left - (isCount ? 4f : 0f), right, -15f, 15f, 8f, Mix(Dusk, color, key));
            }
            if (picked <= 0.01f) return;
            // The one that is chosen has its colour and stands out a little above and below.
            float tall = Between(26f, 18f, open);
            Plate(left - 1f, right + 1f, -tall, tall, 11f, KindColor(cell), picked, new HandPanelBorder(2.2f, White, Between(4.6f, 3f, open), Edge, picked));
        }
    }

    /// <summary>A badge for each kind of card. The board can be seen between them.</summary>
    internal sealed class HandPanelBadges : HandPanelLook
    {
        internal HandPanelBadges(HandPanelRuler ruler) : base(ruler)
        {
            Base = 1066f;
            Rise = 21f;
            Top = 18f;
            SecondMiddle = 37.5f;
            IconSize = 32f;
            CardSize = 21f;
            DigitSize = 25f;
            CountLeft = 9f;
            CountRight = KindRight = 11f;
            MoreSide = 4f;
            Gap = 13f;
            Low = -25f;
            LowUnderCard = -15f;
            High = 30f;
            Beside = 12f;
            TagGap = 2f;
        }

        protected override float Raise(HandPanelCell cell) => 4f * Picked(cell) * (1f - State.Open);

        protected override void Ground(float open)
        {
            float alpha = Math.Min(1f, open * 2f);
            Plate(Left - 10f, Right + 10f, -20f, 17f + RowHeight * open, 16f, Dusk, alpha, new HandPanelBorder(1.6f, Rim, 4.6f, Edge, alpha));
        }

        protected override void Plates(HandPanelCell cell, float open)
        {
            float picked = Picked(cell), shine = Lit(cell) * (1f - picked), up = Raise(cell), left = X(cell) - W(cell) * 0.5f, right = left + W(cell);
            int color = Mix(Black, Raised, MoreOpen(cell));
            var border = shine > 0.01f ? new HandPanelBorder(2.2f, White, 4.4f, Edge, shine) : default;
            if (IsKind(cell)) Badge(left + 16f, 17f, right, 14f, 13f, up, color, border);
            else Plate(left, right, up - 14f, up + 14f, 13f, color, 1f, border);
            if (picked <= 0.01f) return;
            Plate(left - 2f, right + 1f, up - 17f, up + 17f, 15f, KindColor(cell), picked, new HandPanelBorder(2.2f, White, Between(4.6f, 3f, open), Edge, picked));
        }
    }
}
