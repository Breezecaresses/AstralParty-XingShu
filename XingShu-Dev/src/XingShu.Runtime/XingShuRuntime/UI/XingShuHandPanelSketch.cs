using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// A small drawing of one look of the panel above the hand: some cards, and the panel where it stands. The settings
    /// cover the hand itself. It is not an Image, so the skins of the window leave its colours alone.
    /// </summary>
    internal sealed class XingShuHandPanelSketch : MaskableGraphic
    {
        /// <summary>The units it is drawn in. It fills what it is given and keeps this shape.</summary>
        internal const float Width = 104f, Height = 52f;

        private const int Paper = 0xFBF8F1, Stripe = 0xD9D3E3, Ink = 0x1A1624;
        private const int Plate = HandPanelLook.Dusk, Rim = HandPanelLook.Rim, Edge = HandPanelLook.Edge, White = HandPanelLook.White;
        private static readonly int[] KindColors = { HandPanelLook.AttackColor, HandPanelLook.DefenseColor, HandPanelLook.EffectColor };

        // The upper edges of the cards are a part of a circle, as they are in the hand. Its top is this far above the middle.
        private const float Fan = 230f, Top = 6.5f;
        private const float CardHalf = 10.5f, CardHeight = 26f, CardStep = 19f;
        private const float FirstCell = -27f, CellStep = 18f;

        private static readonly HandPanelMesh Mesh = new HandPanelMesh();

        private HandPanelStyle _style;

        internal static XingShuHandPanelSketch Create(GameObject parent, HandPanelStyle style)
        {
            var sketch = XingShuUIFactory.CreateUIObject("Sketch", parent).AddComponent<XingShuHandPanelSketch>();
            sketch._style = style;
            sketch.raycastTarget = false;
            return sketch;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = rectTransform.rect;
            float size = Mathf.Min(rect.width / Width, rect.height / Height);
            if (size <= 0f) return;
            Draw(1f / (size * (canvas != null ? canvas.scaleFactor : 1f)));

            Vector2 middle = rect.center;
            UIVertex point = UIVertex.simpleVert;
            int i = 0;
            for (int k = 0; k < Mesh.Runs.Count; k++)
            {
                HandPanelMesh.Run run = Mesh.Runs[k];
                point.color = HandPanelPainter.ColorOf(run.Color, run.Alpha);
                for (; i < run.End; i++)
                {
                    point.position = new Vector3(middle.x + Mesh.X[i] * size, middle.y - Mesh.Y[i] * size, 0f);
                    vh.AddVert(point);
                }
            }
            for (int t = 0; t < Mesh.Triangles.Count; t += 3)
            {
                vh.AddTriangle(Mesh.Triangles[t], Mesh.Triangles[t + 1], Mesh.Triangles[t + 2]);
            }
        }

        private void Draw(float pixel)
        {
            var border = new HandPanelBorder(1f, Rim, 2.1f, Edge);
            Mesh.Begin(_style == HandPanelStyle.Bar ? 0f : Fan, pixel, 1f, 0f, -Top);
            switch (_style)
            {
                case HandPanelStyle.Bar:
                    DrawCards();
                    Mesh.Plate(-37f, 37f, 5f, 17f, 4f, Plate, 1f, border);
                    for (int i = 0; i < 4; i++) DrawCell(i, 11f);
                    break;
                case HandPanelStyle.Badges:
                    DrawCards();
                    for (int i = 0; i < 4; i++)
                    {
                        float at = FirstCell + CellStep * i;
                        if (i == 0) Mesh.Plate(at - 7.4f, at + 6.6f, 5.4f, 14.6f, 4.4f, Plate, 1f, border);
                        else Mesh.Badge(at - 2.9f, 5f, at + 6.6f, 3.9f, 3.8f, 10f, Plate, 1f, border);
                        DrawCell(i, 10f);
                    }
                    break;
                default:
                    for (int i = 0; i < 4; i++)
                    {
                        float at = FirstCell + CellStep * i;
                        Mesh.Plate(at - 7.8f, at + 7.8f, -8f, 11.5f, 3.2f, Plate, 1f, border);
                        DrawCell(i, 6f);
                    }
                    DrawCards();
                    break;
            }
            Mesh.End();
        }

        private static void DrawCards()
        {
            var border = new HandPanelBorder(0f, 0, 1.5f, Ink);
            for (int i = -2; i <= 2; i++)
            {
                HandPanelMesh.Place(Fan, i * CardStep, 0f, out float x, out float y, out float turn);
                Mesh.Flat(new HandPanelFrame(x, y - Top, turn, 1f));
                Mesh.Plate(-CardHalf, CardHalf, -CardHeight, 0f, 2.6f, Paper, 1f, border);
                Mesh.Plate(-CardHalf + 2.6f, CardHalf - 2.6f, -CardHeight + 6.2f, -CardHeight + 9.4f, 1.6f, Stripe);
            }
            Mesh.Bent();
        }

        // The number of cards comes first, then the three kinds. A stroke stands for each number.
        private static void DrawCell(int cell, float up)
        {
            float at = FirstCell + CellStep * cell;
            if (cell == 0) Mesh.Plate(at - 5.4f, at - 1.4f, up - 3f, up + 3f, 0.9f, Paper);
            else Mesh.Disc(at - 2.9f, up, 3f, KindColors[cell - 1]);
            Mesh.Line(at + 3.2f, up - 2f, at + 3.2f, up + 2f, 0.95f, White);
        }
    }
}
