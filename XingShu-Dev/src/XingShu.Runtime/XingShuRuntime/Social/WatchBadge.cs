using System;
using FairyGUI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Social
{
    internal enum WatchBadgeShape
    {
        // The speech bubble the game has drawn for its cards of friends, pointing down at "join".
        Below,
        // The same one under a button, pointing up at it.
        Above,
        // A camera with a line of text, in the white of the lock of a room.
        Camera
    }

    /// <summary>
    /// The button that lets one watch a match, on the card of a friend, in the list of rooms and at the
    /// box for the number of a room. What came of the last click is written on it.
    /// </summary>
    internal sealed class WatchBadge
    {
        internal const float Width = 116f, Height = 70f, Tail = 16f;
        internal const float CameraWidth = 104f, CameraHeight = 95f;

        // The pink of the bubble of the game.
        private const int Pink = 0xFF1C93, PinkLit = 0xFF58B0, Shut = 0x6E6787, ShutLit = 0x827A9E;

        internal readonly GComponent Root;
        // Whom a click is about.
        internal long RoomId, PlayerId;
        internal int ServerId;

        private readonly PanelCanvas _plate;
        private readonly GTextField _words;
        private readonly WatchBadgeShape _shape;
        private string _text = "";
        private WatchBadgeTone _tone;
        private bool _over;
        private float _pixel;

        internal WatchBadge(GComponent parent, string name, WatchBadgeShape shape, Action<WatchBadge> clicked)
        {
            _shape = shape;
            Root = new GComponent { name = name, opaque = true, touchable = true, data = this };
            if (shape == WatchBadgeShape.Camera) Root.SetSize(CameraWidth, CameraHeight);
            else Root.SetSize(Width, Height);
            _plate = new PanelCanvas(Root);
            _words = ComicChrome.CreateComicLabel("", 26);
            _words.autoSize = AutoSizeType.None;
            _words.align = AlignType.Center;
            _words.verticalAlign = VertAlignType.Middle;
            _words.singleLine = true;
            Root.AddChild(_words);
            Root.onClick.Add((EventCallback1)(context =>
            {
                // What it lies on is a button too.
                context.StopPropagation();
                try { clicked(this); }
                catch (Exception ex) { UnityEngine.Debug.LogWarning("[XingShu WatchBadge] click error: " + ex.Message); }
            }));
            Root.onRollOver.Add((EventCallback0)(() => { _over = !Stage.touchScreen; Draw(); }));
            Root.onRollOut.Add((EventCallback0)(() => { _over = false; Draw(); }));
            // No one says that the pointer has left when a list takes its item away.
            Root.onRemovedFromStage.Add((EventCallback0)(() =>
            {
                _over = false;
                _pixel = 0f;
            }));
            parent.AddChild(Root);
        }

        internal static WatchBadge Of(GComponent parent, string name)
        {
            GObject child = parent.GetChild(name);
            return child == null || child.isDisposed ? null : child.data as WatchBadge;
        }

        internal void Show(string text, WatchBadgeTone tone, float x, float y, float scale)
        {
            if (Root.x != x || Root.y != y) Root.SetXY(x, y);
            if (Root.scaleX != scale) Root.SetScale(scale, scale);
            if (!Root.visible) Root.visible = true;
            float pixel = PlayerPanelRows.Pixel;
            if (text == _text && tone == _tone && pixel == _pixel) return;
            _text = text;
            _tone = tone;
            _pixel = pixel;
            Draw();
        }

        private void Draw()
        {
            if (_text.Length == 0) return;
            PanelMesh mesh = _plate.Mesh;
            mesh.Clear(PlayerPanelRows.Pixel);
            if (_shape == WatchBadgeShape.Camera)
            {
                int white = _over ? PanelInk.Lit : _tone == WatchBadgeTone.Open ? PanelInk.Edge : PanelInk.Soft;
                Camera(mesh, CameraWidth * .5f + 1f, 38f, 50f, PanelInk.Ink, 3f);
                Camera(mesh, CameraWidth * .5f + 1f, 38f, 50f, white, 0f);
                Say(0f, 58f, CameraWidth, 28f, 20, white, 2.4f);
            }
            else
            {
                bool open = _tone != WatchBadgeTone.Closed, up = _shape == WatchBadgeShape.Above, camera = _text == WatchAssistantPolicy.WatchWord;
                Bubble(mesh, up, 0f, PanelInk.Ink);
                Bubble(mesh, up, 3.5f, open ? _over ? PinkLit : Pink : _over ? ShutLit : Shut);
                if (camera)
                {
                    Camera(mesh, 30f, 34f, 34f, PanelInk.Edge, 0f);
                    Say(48f, 0f, Width - 54f, 68f, 26, PanelInk.Text, 1.6f);
                }
                else Say(2f, 0f, Width - 4f, 68f, 24, PanelInk.Text, 1.6f);
            }
            _plate.Paint(new PanelBox(-4f, -Tail - 4f, Root.width + 8f, Root.height + 2f * Tail + 8f));
        }

        private void Say(float x, float y, float width, float height, int size, int color, float rim)
        {
            ComicChrome.ApplyLabelStyle(_words, size, color, true, rim);
            _words.SetXY(x, y);
            _words.SetSize(width, height);
            _words.text = _text;
        }

        private static void Bubble(PanelMesh mesh, bool up, float rim, int color)
        {
            const float High = 68f, Middle = Width * .5f;
            mesh.RoundRect(new PanelBox(0f, 0f, Width, High).Grow(-rim), 12f - rim, color);
            float half = 13f - rim * .57f, tip = Tail - rim * 1.7f;
            mesh.Rounded(up
                ? new[] { Middle, -tip, Middle + half, 6f, Middle - half, 6f }
                : new[] { Middle - half, High - 6f, Middle + half, High - 6f, Middle, High + tip }, rim > 0f ? 1.5f : 2.5f, color);
        }

        // A film camera. grow: how far its rim reaches out.
        private static void Camera(PanelMesh mesh, float x, float y, float size, int color, float grow)
        {
            float width = size * .62f, height = size * .56f;
            mesh.RoundRect(new PanelBox(x - size * .5f, y - height * .5f, width, height).Grow(grow), 4f + grow, color);
            mesh.Rounded(new[] { x + size * .2f, y, x + size * .47f, y - height * .42f, x + size * .47f, y + height * .42f }, 1.5f + grow, color);
        }
    }
}
