using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.Utilities
{
    /// <summary>Puts a HandPanelMesh on the screen. What it is put on has to be as large as the picture.</summary>
    internal sealed class HandPanelPainter : IMeshFactory
    {
        internal readonly GGraph Graph = new GGraph { touchable = false };
        private HandPanelMesh _mesh;
        private int _version;

        internal HandPanelPainter(GComponent parent)
        {
            Graph.shape.graphics.meshFactory = this;
            parent.AddChild(Graph);
        }

        internal void Take(HandPanelMesh mesh)
        {
            _mesh = mesh;
            _version = -1;
        }

        /// <summary>Shows the mesh as it is now.</summary>
        internal void Refresh()
        {
            if (_version == _mesh.Version) return;
            _version = _mesh.Version;
            Graph.shape.graphics.SetMeshDirty();
        }

        public void OnPopulateMesh(VertexBuffer vb)
        {
            if (_mesh == null) return;
            float[] x = _mesh.X, y = _mesh.Y;
            List<Vector3> places = vb.vertices;
            List<Color32> colors = vb.colors;
            List<Vector2> uvs = vb.uvs;
            List<HandPanelMesh.Run> runs = _mesh.Runs;
            int i = 0;
            for (int k = 0; k < runs.Count; k++)
            {
                HandPanelMesh.Run run = runs[k];
                Color32 color = ColorOf(run.Color, run.Alpha);
                if (color.a == 255)
                {
                    for (; i < run.End; i++)
                    {
                        places.Add(new Vector3(x[i], -y[i], 0f));
                        colors.Add(color);
                        uvs.Add(Vector2.zero);
                    }
                }
                else
                {
                    // FairyGUI has to know of points that are not opaque, or it makes them so.
                    for (; i < run.End; i++) vb.AddVert(new Vector3(x[i], y[i], 0f), color, Vector2.zero);
                }
            }
            vb.triangles.AddRange(_mesh.Triangles);
        }

        internal static Color32 ColorOf(int color, float alpha = 1f)
        {
            return new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, (byte)(alpha * 255f + 0.5f));
        }
    }

    /// <summary>
    /// A text in one of the two fonts of the game. The outline of FairyGUI is four copies of the text, which leaves gaps
    /// at the corners of a thick one, so this has its own.
    /// </summary>
    internal sealed class HandPanelLetters : IMeshFactory
    {
        internal const string WordFont = "JingNanBoBoHei", DigitFont = "SHOWG";
        // FairyGUI leaves this much free around a text.
        private const float Gutter = 2f;

        internal readonly GTextField Field = new GTextField { touchable = false, singleLine = true };
        private readonly TextField _inner;
        private readonly int _fine;
        private string _text;
        private bool _digits;
        private int _size, _spacing, _color = -1;
        private float _rim, _turn, _alpha = 1f;

        /// <summary>fine: letters are made this many times as large as they are seen.</summary>
        internal HandPanelLetters(GComponent parent, int fine)
        {
            _fine = fine;
            _inner = (TextField)Field.displayObject;
            _inner.graphics.meshFactory = this;
            parent.AddChild(Field);
        }

        internal void Show(in HandPanelText text)
        {
            if (_size != text.Size || _spacing != text.Spacing || _digits != text.Digits)
            {
                _size = text.Size;
                _spacing = text.Spacing;
                _digits = text.Digits;
                TextFormat format = Field.textFormat;
                format.font = _digits ? DigitFont : WordFont;
                format.size = _size * _fine;
                format.letterSpacing = _spacing * _fine;
                format.color = Color.white;
                Field.textFormat = format;
            }
            if (_text != text.Text) Field.text = _text = text.Text;
            if (_color != text.Color || _rim != text.Rim)
            {
                _color = text.Color;
                _rim = text.Rim;
                _inner.graphics.SetMeshDirty();
            }
            if (_alpha != text.Alpha) Field.alpha = _alpha = text.Alpha;

            // The letters stand this far below the top of the field. Their size is a whole number of pixels.
            float scale = UIContentScaler.scaleFactor, height = Gutter + Mathf.Floor(_size * _fine * scale) / scale;
            text.At.At(-Gutter / _fine, -height / _fine, out float x, out float y);
            Field.SetScale(text.At.Size / _fine, text.At.Size / _fine);
            if (_turn != text.At.Turn) Field.rotation = _turn = text.At.Turn;
            Field.SetXY(x, y);
            Field.visible = true;
        }

        public void OnPopulateMesh(VertexBuffer vb)
        {
            _inner.OnPopulateMesh(vb);
            int count = vb.currentVertCount;
            Color32 color = HandPanelPainter.ColorOf(_color);
            for (int i = 0; i < count; i++) vb.colors[i] = color;
            if (count == 0 || _rim <= 0f) return;

            Color32 ink = HandPanelPainter.ColorOf(HandPanelLook.Ink);
            int copies = _rim > 2f ? 12 : 8;
            VertexBuffer under = VertexBuffer.Begin(vb);
            for (int k = 0; k < copies; k++)
            {
                float turn = (k + 0.5f) * 2f * Mathf.PI / copies;
                var way = new Vector3(Mathf.Cos(turn), Mathf.Sin(turn), 0f) * (_rim * _fine);
                for (int i = 0; i < count; i++)
                {
                    under.vertices.Add(vb.vertices[i] + way);
                    under.colors.Add(ink);
                }
                under.uvs.AddRange(vb.uvs);
            }
            vb.triangles.Clear();
            vb.Insert(under);
            vb.AddTriangles();
            under.End();
        }
    }
}
