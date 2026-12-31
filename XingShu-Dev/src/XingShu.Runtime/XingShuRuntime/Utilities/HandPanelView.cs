using System;
using System.Collections.Generic;
using FairyGUI;
using UI;
using UnityEngine;

namespace XingShuRuntime.Utilities
{
    /// <summary>What the panel above the hand has to show, and how the player wants it.</summary>
    internal struct HandPanelOrder
    {
        internal HandPanelStyle Style;
        /// <summary>1 is the usual size. Side and Lift: how far it has been moved to the right, and up.</summary>
        internal float Size, Side, Lift;
        internal bool Locked;
        /// <summary>Whether the two switches of the second row are on.</summary>
        internal bool Merge, Sort;
        /// <summary>The game has enlarged the whole hand.</summary>
        internal bool Enlarged;
        internal int? Cards, Limit;
        internal HandCardFilterMode Filter;
        internal HandCardCounts Counts;
        /// <summary>Visible, but not Interactive: a card is being dragged.</summary>
        internal bool Visible, Interactive;
    }

    /// <summary>
    /// The panel above the hand, in the game. HandPanelLook knows what it looks like and HandCardPanelState how it
    /// answers; this puts it on the screen and tells them where the pointer is. What has been clicked, and where the
    /// panel has been moved to, is kept until the owner asks for it.
    /// </summary>
    internal sealed class HandPanelView : IHitTest
    {
        private static readonly string[] IconUrls = { "ui://xuaw6o8jmmmw3w", "ui://xuaw6o8jxmq42t", "ui://xuaw6o8jxmq430", "ui://xuaw6o8jxmq432" };
        private const float FingerSize = 1.5f;
        // Letters are made twice as large as they are seen. They stand at an angle, and grow when they are pointed at.
        private const int Fine = 2;
        // In the hand: above the cards, but below one that is raised. The game gives that one 100.
        private const int InFront = 60, RaisedOrder = 100;
        private const float HomePace = 0.04f, EnlargePace = 0.05f, LongestStep = 0.05f, AskAgain = 0.5f;

        // Small copies of the icons, for as long as the game runs.
        private static readonly NTexture[] Icons = new NTexture[IconUrls.Length];

        private struct Width
        {
            internal bool Digits;
            internal int Size;
            internal float Letters;
        }

        private readonly Dictionary<string, Width> _widths = new Dictionary<string, Width>(32);
        private readonly TextFormat _ruler = new TextFormat();
        private float _scale;

        // The picture lies among the cards. What takes the pointer lies on top of them: a card behind the panel must
        // not come up while the panel is used, and the panel can still be used where a card covers it.
        private UIHandCardPanel _hand;
        private GComponent _cards, _board, _catcher;
        private readonly List<HandPanelPainter> _painters = new List<HandPanelPainter>(HandPanelLook.PartCount);
        private readonly GImage[] _icons = new GImage[IconUrls.Length];
        private readonly List<HandPanelLetters> _texts = new List<HandPanelLetters>(8);
        private bool _iconsMissing;
        private double _askedAt;

        private HandPanelLook _look;
        private HandPanelStyle _style;
        private HandPanelOrder _order;
        private bool _placed;
        private float _side, _lift, _enlarged;
        private double _steppedAt, _pointedAt;

        // Where the pointer is on the panel, once Point has settled who has it.
        private bool _aims;
        private HandPanelCell _aim;

        // The press that is on. Under: it went to the raised card that covers the panel.
        private bool _held, _under;
        private int _touch;
        private float _fromX, _fromY, _fromSide, _fromLift;
        private HandPanelCell _click;
        private bool _moved;

        // The one in the hand, for whoever else puts something there.
        private static HandPanelView _latest;

        /// <summary>It is there, or on its way.</summary>
        internal bool Visible => _look != null && _order.Visible;

        /// <summary>The kind of card to pick out while the pointer rests on it. All: none.</summary>
        internal HandCardFilterMode Preview => Visible ? _look.State.Preview : HandCardFilterMode.All;

        internal void ToggleSecondRow()
        {
            if (Visible && _order.Interactive) _look.State.ToggleSecondRow();
        }

        /// <summary>The button that has been clicked since the last time. More is seen to in here.</summary>
        internal HandPanelCell TakeClick()
        {
            HandPanelCell click = _click;
            _click = HandPanelCell.None;
            return click;
        }

        /// <summary>Whether the panel has been moved and let go of, and where it is to stay.</summary>
        internal bool TakePlace(out float side, out float lift)
        {
            bool moved = _moved, home = HandCardPanelState.IsHome(_side, _lift);
            side = home ? 0f : _side;
            lift = home ? 0f : _lift;
            _moved = false;
            return moved;
        }

        /// <summary>
        /// Whether the panel lies over some of this box, in units of the screen, wherever it has been moved to and with its second
        /// row. It is bent, so the box around all of it would be far too large.
        /// </summary>
        internal static bool Over(PanelBox box)
        {
            HandPanelView panel = _latest;
            if (panel == null || !panel.Visible || !PanelParts.OnScreen(panel._board)) return false;
            const int across = 14, down = 6;
            for (int i = 0; i <= across; i++)
            {
                for (int k = 0; k <= down; k++)
                {
                    Vector2 at = panel._cards.GlobalToLocal(GRoot.inst.LocalToGlobal(new Vector2(box.X + box.W * i / across, box.Y + box.H * k / down)));
                    if (panel._look.At(at.x, at.y, false) != HandPanelCell.None) return true;
                }
            }
            return false;
        }

        // ---------- The pointer ----------

        /// <summary>
        /// Settles whether the panel or a card has the pointer. After this the stage has to look again, and then comes
        /// Notice.
        /// </summary>
        internal void Point(double now)
        {
            float seconds = Since(ref _pointedAt, now);
            _aims = false;
            if (_look == null || _catcher.isDisposed || !_order.Interactive) return;
            // A finger is somewhere only while it is down. HitTest answers for it.
            if (Stage.touchScreen)
            {
                if (_held && !IsDown(_touch, out _)) LetGo(); // Taken off while the game was in the background.
                _catcher.touchable = true;
                return;
            }
            if ((_held || _under) && !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0)) LetGo(); // The same.
            if (_held) return;

            Stage stage = Stage.inst;
            HandCardPanelState state = _look.State;
            Vector2 pointer = stage.touchPosition, at = _cards.GlobalToLocal(pointer);
            HandPanelCell cell = _look.At(at.x, at.y, false);
            bool elsewhere = cell == HandPanelCell.None, covered = _under;
            if (_under) PressUnder(pointer, cell);
            else if (cell != HandPanelCell.None && !state.Has)
            {
                UIHandCard_Button_Card raised = Raised();
                // Whoever is moving the map or holding a card only passes by.
                if (IsBusy()) cell = HandPanelCell.None;
                else if (raised != null)
                {
                    _catcher.touchable = false;
                    covered = IsPartOf(stage.HitTest(pointer, true), raised.displayObject);
                    bool pressed = Input.GetMouseButtonDown(0);
                    if (covered && pressed)
                    {
                        _under = true;
                        state.PressOn(cell, pointer.x, pointer.y, false, underCard: true);
                        PressUnder(pointer, cell);
                        // A quick click begins and ends within one frame, and the stage has yet to send it out. It goes to
                        // the card, to which it does nothing. The panel has the pointer from the next frame on.
                        if (!_under) return;
                    }
                    // Whoever looks through the cards keeps to the upper edge of the hand, and that of the panel is there.
                    // Whoever clicks on a part of the panel that can be seen means the panel.
                    if (!state.Has && (covered || !pressed)) cell = _look.At(at.x, at.y, true);
                }
            }

            // Elsewhere it stays open, as the camera may ask before this has run again. HitTest answers then.
            _catcher.touchable = state.Takes(cell, covered, _under, pointer.x, pointer.y, UIContentScaler.scaleFactor, seconds) || elsewhere;
            _aim = cell;
            _aims = true;
        }

        /// <summary>The stage has looked again: the pointer is on the panel, unless something else lies over it.</summary>
        internal void Notice()
        {
            if (!_aims) return;
            bool mine = _catcher.touchable && Stage.inst.touchTarget == _catcher.displayObject;
            _look.State.PointAt(mine ? _aim : HandPanelCell.None, false);
        }

        // The raised card has the press as well. If it is dragged away it was the card that was meant.
        private void PressUnder(Vector2 pointer, HandPanelCell cell)
        {
            HandCardPanelState state = _look.State;
            if (GObject.draggingObject != null)
            {
                LetGo();
                return;
            }
            state.MoveTo(pointer.x, pointer.y, UIContentScaler.scaleFactor, false);
            if (!Input.GetMouseButtonUp(0)) return;
            _under = false;
            Answer(state.Release(cell));
        }

        private void OnTouchBegin(EventContext context)
        {
            InputEvent input = context.inputEvent;
            if (_held || _look == null || !_order.Interactive || input.button != 0) return;
            Vector2 at = _cards.GlobalToLocal(input.position);
            HandPanelCell cell = _look.At(at.x, at.y, false);
            if (cell == HandPanelCell.None) return;
            context.CaptureTouch();
            _held = true;
            _under = false;
            _touch = input.touchId;
            _fromX = at.x;
            _fromY = at.y;
            _fromSide = _look.Side;
            _fromLift = _look.Lift;
            _look.State.PressOn(cell, input.x, input.y, Stage.touchScreen);
        }

        private void OnTouchMove(EventContext context)
        {
            InputEvent input = context.inputEvent;
            if (!_held || input.touchId != _touch) return;
            Vector2 at = _cards.GlobalToLocal(input.position);
            if (_look.State.MoveTo(input.x, input.y, UIContentScaler.scaleFactor, !_order.Locked))
            {
                _look.Drag(_fromX, _fromY, _fromSide, _fromLift, at.x, at.y, out _side, out _lift);
            }
            else _look.State.PointAt(_look.At(at.x, at.y, false), Stage.touchScreen);
        }

        private void OnTouchEnd(EventContext context)
        {
            InputEvent input = context.inputEvent;
            if (!_held || input.touchId != _touch) return;
            _held = false;
            _moved |= _look.State.Dragging;
            Vector2 at = _cards.GlobalToLocal(input.position);
            // The system takes a finger away for a gesture of its own, or for a call.
            bool cancelled = Stage.touchScreen && IsDown(_touch, out TouchPhase phase) && phase == TouchPhase.Canceled;
            Answer(_look.State.Release(_look.At(at.x, at.y, false), cancelled));
        }

        // A finger that is lifted or taken away still counts in that frame.
        private static bool IsDown(int finger, out TouchPhase phase)
        {
            phase = TouchPhase.Ended;
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.fingerId != finger) continue;
                phase = touch.phase;
                return true;
            }
            return false;
        }

        private void Answer(HandPanelCell cell)
        {
            if (cell == HandPanelCell.More) _look.State.ToggleSecondRow();
            else if (cell != HandPanelCell.None) _click = cell;
        }

        private void LetGo()
        {
            _held = _under = false;
            _click = HandPanelCell.None;
            _look?.State.LetGo();
        }

        bool IHitTest.HitTest(Rect contentRect, Vector2 localPoint)
        {
            // No card comes up while the panel is moved, and the map stays where it is, also where the panel cannot follow.
            if (_held && (!Stage.touchScreen || _look.State.Dragging)) return true;
            if (_look == null || !contentRect.Contains(localPoint)) return false;
            Vector2 at = _catcher.TransformPoint(localPoint, _cards);
            if (_look.At(at.x, at.y, false) == HandPanelCell.None) return false;
            if (!Stage.touchScreen && (_look.State.Has || IsBusy())) return _look.State.Has;
            // A finger means what it can see, and so does a pointer that has only just come.
            UIHandCard_Button_Card raised = Raised();
            return raised == null || !IsOnFace(raised.com_Card, _catcher.LocalToGlobal(localPoint));
        }

        // A button that went down before this frame.
        private static bool IsBusy()
        {
            for (int i = 0; i < 3; i++)
            {
                if (Input.GetMouseButton(i) && !Input.GetMouseButtonDown(i)) return true;
            }
            return false;
        }

        private UIHandCard_Button_Card Raised()
        {
            for (int i = _cards.numChildren - 1; i >= 0; i--)
            {
                GObject child = _cards.GetChildAt(i);
                if (child.sortingOrder < RaisedOrder) return null;
                if (child is UIHandCard_Button_Card card && card.visible) return card;
            }
            return null;
        }

        private static bool IsPartOf(DisplayObject part, DisplayObject whole)
        {
            while (part != null && part != whole) part = part.parent;
            return part != null;
        }

        private static bool IsOnFace(GComponent face, Vector2 point)
        {
            if (face == null || !face.visible) return false;
            Vector2 at = face.GlobalToLocal(point);
            if (face.pivotAsAnchor) at += new Vector2(face.width * face.pivotX, face.height * face.pivotY);
            return at.x >= 0f && at.y >= 0f && at.x <= face.width && at.y <= face.height;
        }

        // ---------- The picture ----------

        /// <summary>Moves the panel on to now and shows it. Can be asked for more than once a frame.</summary>
        internal void Step(UIHandCardPanel hand, in HandPanelOrder order, double now)
        {
            float seconds = Since(ref _steppedAt, now);
            _order = order;
            if (!order.Visible && (_look == null || !_board.visible)) return;
            Build(hand);
            if (_look == null || _style != order.Style) Choose(order.Style);
            HandCardPanelState state = _look.State;
            if (!order.Interactive)
            {
                LetGo();
                _catcher.touchable = false;
            }

            float enlarged = order.Enlarged ? 1f : 0f;
            if (!_placed)
            {
                _side = order.Side;
                _lift = order.Lift;
                _enlarged = enlarged;
                _placed = true;
            }
            if (!state.Dragging)
            {
                Ease(ref _side, order.Side, seconds, HomePace, 0.5f);
                Ease(ref _lift, order.Lift, seconds, HomePace, 0.5f);
            }
            Ease(ref _enlarged, enlarged, seconds, EnlargePace, 0.005f);
            state.SetOn(HandPanelCell.Merge, order.Merge);
            state.SetOn(HandPanelCell.Sort, order.Sort);

            var scene = new HandPanelScene
            {
                Width = _cards.width,
                Height = _cards.height,
                Pixel = 1f / UIContentScaler.scaleFactor,
                Size = order.Size * (Stage.touchScreen ? FingerSize : 1f),
                Side = _side,
                Lift = _lift,
                Enlarged = _enlarged,
                Finger = Stage.touchScreen,
                Cards = order.Cards,
                Limit = order.Limit,
            };
            if (_look.BehindCards) SeeCards(scene, order.Enlarged);
            bool changed = _look.Step(scene, seconds, order.Filter, order.Counts, order.Visible);
            if (changed) Fit();
            if (changed || _iconsMissing && now >= _askedAt + AskAgain) Draw(now);

            float shown = state.Shown;
            if (_board.alpha != shown) _board.alpha = shown;
            _board.visible = shown > 0f;
            _catcher.visible = order.Visible;
            if (shown <= 0f && !order.Visible) _placed = false;
            // A card that gets the lowest place in the hand goes to the end of those without an order, not before us.
            if (_look.BehindCards && _cards.GetChildAt(0) != _board) _cards.SetChildIndex(_board, 0);
        }

        /// <summary>Takes it away at once.</summary>
        internal void Hide()
        {
            if (_look == null) return;
            LetGo();
            _look = null;
            _order = default;
            _placed = _moved = _aims = false;
            // When the game closes, the engine takes the screen down first. Only what is drawn knows of it.
            if (!_board.displayObject.isDisposed) _board.visible = false;
            if (!_catcher.displayObject.isDisposed) _catcher.visible = _catcher.touchable = false;
        }

        internal void Dispose()
        {
            Hide();
            _board?.Dispose();
            _catcher?.Dispose();
            if (_latest == this) _latest = null;
            _hand = null;
            _cards = _board = _catcher = null;
            _painters.Clear();
            _texts.Clear();
            Array.Clear(_icons, 0, _icons.Length);
            _widths.Clear();
        }

        private void Build(UIHandCardPanel hand)
        {
            if (_hand == hand && _cards == hand.container_Card && !_board.isDisposed && _board.parent == _cards
                && !_catcher.isDisposed && _catcher.parent == hand)
            {
                return;
            }
            HandPanelOrder order = _order;
            Dispose();
            _order = order;
            _hand = hand;
            _latest = this;
            _cards = hand.container_Card;

            _board = new GComponent { name = "XINGSHU_HandPanel", touchable = false, visible = false };
            _board.fairyBatching = true;
            for (int i = 0; i < HandPanelLook.PartCount; i++) _painters.Add(new HandPanelPainter(_board));
            for (int i = 0; i < _icons.Length; i++)
            {
                _icons[i] = new GImage { touchable = false };
                _icons[i].SetPivot(0.5f, 0.5f, true);
                _board.AddChild(_icons[i]);
            }
            _cards.AddChild(_board);

            _catcher = new GComponent { name = "XINGSHU_HandPanelTouch", touchable = false, visible = false };
            _catcher.rootContainer.hitArea = this;
            XingShuOverlayInput.Protect(_catcher);
            _catcher.onTouchBegin.Add(OnTouchBegin);
            _catcher.onTouchMove.Add(OnTouchMove);
            _catcher.onTouchEnd.Add(OnTouchEnd);
            // Right above the cards. The buttons of the game next to the hand stay above it.
            hand.AddChildAt(_catcher, hand.GetChildIndex(_cards) + 1);
        }

        private void Choose(HandPanelStyle style)
        {
            LetGo();
            _style = style;
            _look = HandPanelLook.Of(style, Wide);
            for (int i = 0; i < _painters.Count; i++) _painters[i].Take(_look.Parts[i].Mesh);
            _board.sortingOrder = _look.BehindCards ? 0 : InFront;
        }

        // Every part covers all of the hand. FairyGUI puts together what does not overlap, and it does not look again
        // when a part has only been painted anew.
        private void Fit()
        {
            float width = _cards.width, height = _cards.height;
            if (_board.width != width || _board.height != height)
            {
                _board.SetSize(width, height);
                for (int i = 0; i < _painters.Count; i++) _painters[i].Graph.SetSize(width, height);
            }
            _look.Bounds(out float left, out float top, out float right, out float bottom);
            Vector2 from = _cards.TransformPoint(new Vector2(left, top), _hand), to = _cards.TransformPoint(new Vector2(right, bottom), _hand);
            _catcher.SetXY(from.x, from.y);
            _catcher.SetSize(to.x - from.x, to.y - from.y);
        }

        private void SeeCards(in HandPanelScene scene, bool enlarged)
        {
            _look.CardsInFront.Clear();
            for (int i = 0; i < _cards.numChildren; i++)
            {
                if (_cards.GetChildAt(i) is UIHandCard_Button_Card card && card.visible && card != GObject.draggingObject
                    && card.com_Card != null && card.com_Card.visible)
                {
                    _look.SeeCard(scene, card.x, card.y, enlarged || card.sortingOrder == RaisedOrder);
                }
            }
        }

        private void Draw(double now)
        {
            _look.Draw();
            for (int i = 0; i < _painters.Count; i++) _painters[i].Refresh();

            _iconsMissing = false;
            for (int i = 0; i < _look.Pictures.Count; i++)
            {
                HandPanelPicture picture = _look.Pictures[i];
                GImage icon = _icons[(int)picture.Icon];
                if (icon.texture == null) icon.texture = IconOf(picture.Icon);
                _iconsMissing |= icon.texture == null;
                icon.SetSize(picture.Size, picture.Size);
                icon.SetXY(picture.X, picture.Y);
                if (icon.rotation != picture.Turn) icon.rotation = picture.Turn;
                float alpha = 1f - 0.8f * picture.Dim;
                if (icon.alpha != alpha) icon.alpha = alpha;
            }
            _askedAt = now;

            for (int i = 0; i < _look.Texts.Count; i++)
            {
                if (i == _texts.Count) _texts.Add(new HandPanelLetters(_board, Fine));
                _texts[i].Show(_look.Texts[i]);
            }
            for (int i = _look.Texts.Count; i < _texts.Count; i++) _texts[i].Field.visible = false;
        }

        private float Wide(string text, bool digits, int size, int spacing)
        {
            // Letters are a whole number of pixels wide.
            if (_scale != UIContentScaler.scaleFactor)
            {
                _scale = UIContentScaler.scaleFactor;
                _widths.Clear();
            }
            if (!_widths.TryGetValue(text, out Width width) || width.Size != size || width.Digits != digits)
            {
                width = new Width { Digits = digits, Size = size };
                BaseFont font = FontManager.GetFont(digits ? HandPanelLetters.DigitFont : HandPanelLetters.WordFont);
                if (font != null)
                {
                    _ruler.size = size * Fine;
                    font.SetFormat(_ruler, 1f);
                    font.PrepareCharacters(text);
                    for (int i = 0; i < text.Length; i++)
                    {
                        if (font.GetGlyph(text[i], out float letter, out _, out _)) width.Letters += letter / Fine;
                    }
                    _widths[text] = width;
                }
            }
            return width.Letters + spacing * text.Length;
        }

        private static float Since(ref double last, double now)
        {
            double seconds = last > 0.0 ? now - last : 0.0;
            last = now;
            return (float)Math.Max(0.0, Math.Min(seconds, LongestStep));
        }

        private static void Ease(ref float value, float goal, float seconds, float pace, float near)
        {
            float left = goal - value;
            value = Math.Abs(left) < near ? goal : value + left * (1f - (float)Math.Exp(-seconds / pace));
        }

        // The icons of the game are four times as large as they are seen here and have no smaller versions of themselves:
        // their lines would break up. Null while the game is still loading them.
        private static NTexture IconOf(HandPanelIcon icon)
        {
            NTexture small = Icons[(int)icon];
            if (small != null && !small.disposed && small.nativeTexture != null) return small;
            var source = UIPackage.GetItemAssetByURL(IconUrls[(int)icon]) as NTexture;
            // Meanwhile there is a single white point.
            if (source == null || source.disposed || source.nativeTexture == null || source.nativeTexture.width < 32) return null;
            if (source.rotated || source.alphaTexture != null) return source;

            // The atlas leaves out the empty border of a picture and remembers how wide it was.
            int width = source.width, height = source.height;
            Texture2D copy = CopyOf(source, width, height);
            return Icons[(int)icon] = copy == null ? source
                : new NTexture(new NTexture(copy), new Rect(0f, 0f, width, height), false, source.originalSize, source.offset);
        }

        private static Texture2D CopyOf(NTexture source, int width, int height)
        {
            RenderTexture before = RenderTexture.active, target = null;
            Texture2D copy = null;
            try
            {
                target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(source.nativeTexture, target, source.uvRect.size, source.uvRect.position);
                RenderTexture.active = target;
                copy = new Texture2D(width, height, TextureFormat.RGBA32, true)
                {
                    name = "XINGSHU_HandPanelIcon",
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,
                    mipMapBias = -0.5f,
                };
                copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
                copy.Apply(true, true);
                return copy;
            }
            catch (Exception ex)
            {
                HandCardOrganizerRuntime.Report("面板上的图标没有备好：", ex);
                if (copy != null) UnityEngine.Object.Destroy(copy);
                return null;
            }
            finally
            {
                RenderTexture.active = before;
                if (target != null) RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
