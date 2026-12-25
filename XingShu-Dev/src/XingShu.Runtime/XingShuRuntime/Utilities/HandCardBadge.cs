using FairyGUI;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// How many cards lie in a stack. It is a part of the upper card and goes on from the sign of its kind in the corner:
    /// attack ×3. No other card lies on that corner.
    /// </summary>
    internal sealed class HandCardBadge
    {
        // On the face of a card, which is 440 wide: where the plate starts, and around what its left side is hollow.
        private const float Left = 78f, Middle = 50.5f, Hollow = -27.55f, HollowRadius = 32f, Half = 28.5f;
        private const float OneDigit = 52f, TwoDigits = 72f;
        private const int Yellow = 0xFFC83D;
        // A card is seen at 0.44 of its size, and at 0.72 once it is raised.
        private const float Seen = 0.55f;
        private const int LetterSize = 32;

        private HandPanelMesh _mesh;
        private HandPanelPainter _plate;
        private HandPanelLetters _number;
        private float _scale;

        /// <summary>1: there is none.</summary>
        internal int Count { get; private set; } = 1;

        /// <summary>True if it lies on top of everything else on the card now.</summary>
        internal bool Show(GComponent face, int count)
        {
            if (count <= 1)
            {
                Drop();
                return false;
            }
            if (Count == count && _scale == UIContentScaler.scaleFactor) return false;
            Count = count;
            _scale = UIContentScaler.scaleFactor;
            bool first = _mesh == null;
            if (first)
            {
                _mesh = new HandPanelMesh();
                _plate = new HandPanelPainter(face);
                _plate.Take(_mesh);
                _number = new HandPanelLetters(face, 1);
            }

            float end = count > 9 ? TwoDigits : OneDigit, corner = Hollow, above = Half + 2f;
            _mesh.Begin(0f, 1f / (_scale * Seen));
            _mesh.Flat(new HandPanelFrame(-corner, above, 0f, 1f));
            _mesh.Tail(Hollow, HollowRadius, end, Half, 0f, 0);
            _mesh.Line(20f, 8.5f, 37f, -8.5f, 4f, Yellow);
            _mesh.Line(20f, -8.5f, 37f, 8.5f, 4f, Yellow);
            _mesh.End();
            _plate.Graph.SetXY(Left + corner, Middle - above);
            _plate.Graph.SetSize(end + Half - corner + 2f, 2f * above);
            _plate.Refresh();
            _number.Show(new HandPanelText
            {
                Text = count.ToString(), Digits = true, Size = LetterSize, Color = Yellow, Alpha = 1f,
                At = new HandPanelFrame(Left + 46f, Middle + 16.5f, 0f, 1.5f),
            });
            return first;
        }

        internal void Drop()
        {
            if (_mesh == null) return;
            _plate.Graph.Dispose();
            _number.Field.Dispose();
            _mesh = null;
            _plate = null;
            _number = null;
            Count = 1;
        }
    }
}
