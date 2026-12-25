using System;

namespace XingShuRuntime.Utilities
{
    /// <summary>What can be pointed at on the panel above the hand. Body is the rest of the panel.</summary>
    internal enum HandPanelCell
    {
        None,
        Body,
        Count,
        Attack,
        Defense,
        Effect,
        More,
        Merge,
        Sort,
        Settings,
    }

    /// <summary>
    /// How the panel above the hand answers the pointer: what it rests on, presses and drags, which kind of card
    /// it looks at, whether the second row is out, and how far every change has got. It knows neither the game nor
    /// what the panel looks like.
    /// </summary>
    internal sealed class HandCardPanelState
    {
        internal const int Cells = (int)HandPanelCell.Settings + 1;

        // Seconds. Crossing the panel on the way to a card is quicker than this and does not stir the hand.
        internal const float PreviewDelay = 0.1f;
        internal const float OpenTime = 0.17f;
        // An enlarged card lies over the panel. It makes way once the pointer has kept still this long on a button or
        // on the number of cards. Whoever stops there to take hold of the card is quicker.
        internal const float UnderCardDelay = 0.35f;
        // The second row holds settings. It leaves this long after the pointer, or after the last tap.
        internal const float MouseStay = 1.5f, FingerStay = 4f;

        // Pixels at 1080p. A hand is never quite still while it clicks, a finger even less.
        internal const float MouseSlack = 9f, FingerSlack = 20f;   // before the panel starts to move
        internal const float MouseStray = 16f, FingerStray = 40f;  // off the button, and still a click on it
        internal const float HomeRange = 24f;                      // let go this close to its place, the panel goes back there

        private const float LeaveTime = 0.08f, ComeTime = 0.12f, LongestStep = 0.05f;

        // Each value covers two thirds of what is left in this many seconds.
        private static readonly float[] Pace = { 0.045f, 0.028f, 0.055f, 0.07f, 0.09f, 0.045f };
        private const int HoverValue = 0, PressValue = 1, ChosenValue = 2, DimValue = 3, JumpValue = 4, WidthValue = 5, Values = 6;

        private readonly float[] _now = new float[Cells * Values];
        private readonly float[] _goal = new float[Cells * Values];
        private readonly float[] _step = new float[Values];
        private readonly int[] _numbers = new int[Cells];
        private readonly bool[] _on = new bool[Cells];

        private HandCardFilterMode _filter;
        private HandCardCounts _counts;
        private HandPanelCell _pressed;
        private bool _finger, _spent, _dragging, _strayed, _under, _known, _visited, _has, _left;
        private float _rested, _waited, _away, _startX, _startY, _stillX, _stillY, _open, _shown;

        internal HandPanelCell Over { get; private set; }

        /// <summary>The kind of card to pick out while the pointer rests on it. All: none.</summary>
        internal HandCardFilterMode Preview { get; private set; }

        internal bool Dragging => _dragging;

        /// <summary>The second row has been asked for. Open tells how far it is out.</summary>
        internal bool SecondRow { get; private set; }

        /// <summary>
        /// Whether the second row can be clicked: from half of the way out, as Open slows down towards the end. One
        /// that goes because it has been left alone can be until it is gone, and whoever gets hold of it has it back.
        /// </summary>
        internal bool IsInReach => Open > 0.875f || _left && _open > 0f;

        internal float Hover(HandPanelCell cell) => _now[(int)cell * Values + HoverValue];
        internal float Press(HandPanelCell cell) => _now[(int)cell * Values + PressValue];

        /// <summary>The kind that is shown, a switch that is on, or More while the second row is out.</summary>
        internal float Chosen(HandPanelCell cell) => _now[(int)cell * Values + ChosenValue];

        /// <summary>There is no card of this kind.</summary>
        internal float Dim(HandPanelCell cell) => _now[(int)cell * Values + DimValue];
        internal float Jump(HandPanelCell cell) => _now[(int)cell * Values + JumpValue];
        internal float Width(HandPanelCell cell) => _now[(int)cell * Values + WidthValue];

        /// <summary>How far the second row is out, slowing down at the end.</summary>
        internal float Open => EaseOut(_open);

        /// <summary>How far the panel has come up, from 0 to 1.</summary>
        internal float Shown => EaseOut(_shown);

        internal static HandCardFilterMode FilterOf(HandPanelCell cell)
        {
            switch (cell)
            {
                case HandPanelCell.Attack: return HandCardFilterMode.Attack;
                case HandPanelCell.Defense: return HandCardFilterMode.Defense;
                case HandPanelCell.Effect: return HandCardFilterMode.Effect;
                default: return HandCardFilterMode.All;
            }
        }

        /// <summary>The number of cards and the space between the buttons move the panel. The buttons only click.</summary>
        internal static bool IsHandle(HandPanelCell cell) => cell == HandPanelCell.Count || cell == HandPanelCell.Body;

        /// <summary>Whether a panel let go of this far from its place, in pixels at 1080p, goes back there.</summary>
        internal static bool IsHome(float x, float y) => x * x + y * y < HomeRange * HomeRange;

        /// <summary>Whether a click on it does something at the moment.</summary>
        internal bool IsLive(HandPanelCell cell)
        {
            if (cell <= HandPanelCell.Body) return false;
            if (cell == HandPanelCell.Count) return _filter != HandCardFilterMode.All;
            if (cell == HandPanelCell.More) return true;
            HandCardFilterMode filter = FilterOf(cell);
            return filter == HandCardFilterMode.All ? SecondRow : filter == _filter || _counts.Of(filter) > 0;
        }

        /// <summary>
        /// Whether the panel takes the pointer here or leaves it to the hand and the map. Asked once a frame.
        /// An enlarged card keeps the pointer: it can be read and dragged out from everywhere on it, also from
        /// where it covers the panel. Keeping still on a button that does something asks for the panel, and so does
        /// keeping still on the number of cards: that is where the panel is taken hold of.
        /// scale: pixels on screen for one at 1080p.
        /// </summary>
        internal bool Takes(HandPanelCell cell, bool cardEnlarged, bool held, float x, float y, float scale, float seconds)
        {
            if (cell == HandPanelCell.None)
            {
                _has = false;
                _waited = 0f;
            }
            else if (!_has)
            {
                bool asks = !held && (IsLive(cell) || cell == HandPanelCell.Count);
                float dx = (x - _stillX) / scale, dy = (y - _stillY) / scale;
                if (asks && dx * dx + dy * dy <= MouseSlack * MouseSlack) _waited += seconds;
                else
                {
                    _waited = 0f;
                    _stillX = x;
                    _stillY = y;
                }
                _has = !cardEnlarged || _waited >= UnderCardDelay;
            }
            return _has;
        }

        /// <summary>The panel has the pointer: it has taken it, and the pointer has not left the panel since.</summary>
        internal bool Has => _has;

        /// <summary>The pointer is on this cell now. A finger only points while it is down.</summary>
        internal void PointAt(HandPanelCell cell, bool finger)
        {
            _finger = finger;
            if (_dragging) cell = HandPanelCell.None;
            if (Over == cell) return;
            Over = cell;
            _rested = 0f;
            _spent = false;
            if (cell <= HandPanelCell.More || SecondRow || !_left || _open <= 0f) return;
            SecondRow = true;
            _away = 0f;
        }

        /// <summary>
        /// underCard: an enlarged card lies over the cell and still has the pointer. Whoever goes for a button and
        /// clicks before the card has made way means the button, and a click does nothing to a card. A finger means
        /// what it can see, and that is the card.
        /// </summary>
        internal void PressOn(HandPanelCell cell, float x, float y, bool finger, bool underCard = false)
        {
            if (!underCard) PointAt(cell, finger);
            else if (finger || !IsLive(cell)) cell = HandPanelCell.None;
            _under = underCard;
            _pressed = cell;
            _dragging = false;
            _strayed = false;
            _startX = x;
            _startY = y;
        }

        /// <summary>True once the press has turned into moving the panel. scale: pixels on screen for one at 1080p.</summary>
        internal bool MoveTo(float x, float y, float scale, bool canDrag)
        {
            if (_dragging) return true;
            if (_pressed == HandPanelCell.None) return false;
            float dx = (x - _startX) / scale, dy = (y - _startY) / scale, way = dx * dx + dy * dy;
            float stray = _finger ? FingerStray : MouseStray;
            // The number of cards is a button as well while one kind is shown.
            float slack = IsLive(_pressed) ? stray : _finger ? FingerSlack : MouseSlack;
            _strayed = way > stray * stray;
            if (_under || !canDrag || !IsHandle(_pressed) || way <= slack * slack) return false;
            _dragging = true;
            _pressed = HandPanelCell.None;
            PointAt(HandPanelCell.None, _finger);
            return true;
        }

        /// <summary>
        /// The button that has been clicked: the one that was pressed, unless the pointer has left it for good.
        /// None after a drag, or when the system has taken the finger away. A kind without cards answers with a jump.
        /// </summary>
        internal HandPanelCell Release(HandPanelCell cell, bool cancelled = false)
        {
            HandPanelCell clicked = !cancelled && !_dragging && _pressed > HandPanelCell.Body && (_pressed == cell || !_strayed)
                ? _pressed : HandPanelCell.None;
            _pressed = HandPanelCell.None;
            _dragging = false;
            if (_finger) PointAt(HandPanelCell.None, true);
            if (clicked == HandPanelCell.None) return clicked;
            if (_under)
            {
                // The card makes way now. The pointer has been on the button all along.
                _has = true;
                Over = clicked;
            }
            _spent = true; // The hand answers the click now. Looking starts again when the pointer comes back.
            if (IsLive(clicked)) return clicked;
            if (clicked != HandPanelCell.Count) _now[(int)clicked * Values + JumpValue] = 1f;
            return HandPanelCell.None;
        }

        /// <summary>
        /// Asked for by More or by a key. It goes again by itself once the pointer has been there and left.
        /// </summary>
        internal void ToggleSecondRow()
        {
            SecondRow = !SecondRow;
            _left = false;
            // A finger has been there and is gone by now.
            _visited = _finger || Over != HandPanelCell.None;
            _away = 0f;
        }

        /// <summary>The panel goes, or a card is being dragged: nothing stays behind.</summary>
        internal void LetGo()
        {
            _pressed = HandPanelCell.None;
            _dragging = false;
            PointAt(HandPanelCell.None, _finger);
            Preview = HandCardFilterMode.All;
            SecondRow = _left = false;
            _has = false;
            _waited = 0f;
        }

        /// <summary>Whether a switch of the second row is on.</summary>
        internal void SetOn(HandPanelCell cell, bool on) => _on[(int)cell] = on;

        /// <summary>The width a cell should have. The first one is taken at once.</summary>
        internal void SetWidth(HandPanelCell cell, float width)
        {
            int i = (int)cell * Values + WidthValue;
            _goal[i] = width;
            if (_now[i] <= 0f) _now[i] = width;
        }

        /// <summary>
        /// Moves everything on by this many seconds. False: nothing has changed, no need to draw again. Shown is not
        /// counted: coming and going, the panel looks the same.
        /// </summary>
        internal bool Step(float seconds, HandCardFilterMode filter, HandCardCounts counts, bool visible)
        {
            seconds = seconds > 0f ? Math.Min(seconds, LongestStep) : 0f;
            _filter = filter;
            _counts = counts;
            Look(seconds);
            Leave(seconds);

            // Gone with this step, and nobody sees the rest of what is still moving: it comes back at rest.
            bool gone = !visible && _shown <= seconds / LeaveTime;
            bool changed = false;
            for (int cell = (int)HandPanelCell.Count; cell < Cells; cell++)
            {
                HandPanelCell id = (HandPanelCell)cell;
                HandCardFilterMode kind = FilterOf(id);
                bool isKind = kind != HandCardFilterMode.All;
                bool chosen = isKind ? kind == filter : id == HandPanelCell.More ? SecondRow : _on[cell];
                int at = cell * Values;
                bool held = _pressed == id && (Over == id || !_strayed);
                _goal[at + HoverValue] = !_finger && IsLive(id) && (held || Over == id && _pressed <= HandPanelCell.Body) ? 1f : 0f;
                _goal[at + PressValue] = held && IsLive(id) ? 1f : 0f;
                _goal[at + ChosenValue] = chosen ? 1f : 0f;
                _goal[at + DimValue] = isKind && counts.Of(kind) == 0 ? 1f : 0f;

                if (isKind || id == HandPanelCell.Count)
                {
                    int number = counts.Of(kind);
                    if (_known && _numbers[cell] != number) _now[at + JumpValue] = 1f;
                    changed |= _numbers[cell] != number;
                    _numbers[cell] = number;
                }
            }
            changed |= !_known;
            _known = true;

            bool still = true;
            for (int i = (int)HandPanelCell.Count * Values; i < _now.Length; i++)
            {
                float left = _goal[i] - _now[i];
                if (left == 0f) continue;
                if (still) for (int k = 0; k < Values; k++) _step[k] = 1f - (float)Math.Exp(-seconds / Pace[k]);
                still = false;
                // What is left is less than half a pixel by then, and another ten frames of drawing.
                bool there = gone || Math.Abs(left) < (i % Values == WidthValue ? 0.3f : 0.02f);
                _now[i] = there ? _goal[i] : _now[i] + left * _step[i % Values];
                changed = true;
            }
            float open = gone ? 1f : seconds / OpenTime;
            changed |= Slide(ref _open, SecondRow ? open : -open);
            Slide(ref _shown, visible ? seconds / ComeTime : -seconds / LeaveTime);
            return changed;
        }

        private void Look(float seconds)
        {
            HandCardFilterMode kind = FilterOf(Over);
            bool can = kind != HandCardFilterMode.All && _filter == HandCardFilterMode.All && _counts.Of(kind) > 0
                && !_finger && !_spent && !_dragging && (_pressed <= HandPanelCell.Body || _pressed == Over);
            if (!can)
            {
                Preview = HandCardFilterMode.All;
                return;
            }
            _rested += seconds;
            // Already looking: going on to the next kind needs no second wait.
            if (Preview != HandCardFilterMode.All || _rested >= PreviewDelay) Preview = kind;
        }

        private void Leave(float seconds)
        {
            if (!SecondRow) return;
            if (Over != HandPanelCell.None || _pressed != HandPanelCell.None || _dragging)
            {
                _visited = true;
                _away = 0f;
                return;
            }
            if (!_visited) return;
            _away += seconds;
            if (_away < (_finger ? FingerStay : MouseStay)) return;
            SecondRow = false;
            _left = true;
        }

        private static bool Slide(ref float value, float by)
        {
            float next = Math.Max(0f, Math.Min(1f, value + by));
            if (next == value) return false;
            value = next;
            return true;
        }

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);
    }
}
