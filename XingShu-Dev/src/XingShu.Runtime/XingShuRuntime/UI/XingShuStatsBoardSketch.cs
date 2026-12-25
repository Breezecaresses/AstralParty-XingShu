using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI
{
    /// <summary>
    /// A small drawing of one style of the statistics. It is not an Image, so the skins of the window leave its colours alone.
    /// </summary>
    internal sealed class XingShuStatsBoardSketch : MaskableGraphic
    {
        /// <summary>The units it is drawn in. It fills what it is given and keeps this shape.</summary>
        internal const float Width = 84f, Height = 56f;

        private static readonly PanelMesh Mesh = new PanelMesh();
        // The same four players in all of them.
        private static readonly float[] Shares = { .55f, .38f, 1f, .14f };

        private StatsBoardStyle _style;

        internal static XingShuStatsBoardSketch Create(GameObject parent, StatsBoardStyle style)
        {
            var sketch = XingShuUIFactory.CreateUIObject("Sketch", parent).AddComponent<XingShuStatsBoardSketch>();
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
            Mesh.Clear(1f / (size * (canvas != null ? canvas.scaleFactor : 1f)));
            switch (_style)
            {
                case StatsBoardStyle.Race:
                    DrawRace();
                    break;
                case StatsBoardStyle.Drawer:
                    DrawDrawer();
                    break;
                default:
                    DrawPodium();
                    break;
            }

            Vector2 middle = rect.center;
            UIVertex point = UIVertex.simpleVert;
            foreach (PanelVertex vertex in Mesh.Vertices)
            {
                Color32 ink = PanelParts.Color(vertex.Color);
                ink.a = vertex.Clear ? (byte)0 : (byte)255;
                point.color = ink;
                point.position = new Vector3(middle.x + vertex.X * size, middle.y - vertex.Y * size, 0f);
                vh.AddVert(point);
            }
            for (int t = 0; t < Mesh.Triangles.Count; t += 3) vh.AddTriangle(Mesh.Triangles[t], Mesh.Triangles[t + 1], Mesh.Triangles[t + 2]);
        }

        private static void DrawPodium()
        {
            const float foot = 25f, wide = 14f, step = 19f;
            for (int seat = 0; seat < 4; seat++)
            {
                float x = (seat - 1.5f) * step, top = foot - 8f - 22f * Shares[seat];
                Outlined(new PanelBox(x - wide * .5f, top, wide, foot - top), 2.5f, StatsInk.Seat[seat]);
                Mesh.RoundRect(new PanelBox(x - wide * .5f, top + 5f, wide, 2.5f), 0f, StatsInk.Deep[seat]);
                Head(x, top - 4.5f, 5f);
            }
            Mesh.RoundRect(new PanelBox(-40f, foot, 80f, 2.6f), 1.3f, PanelInk.Soft);
        }

        private static void DrawRace()
        {
            var track = new PanelBox(-40f, -11f, 80f, 22f);
            Outlined(track, 5f, PanelInk.Plate);
            Mesh.RoundRect(new PanelBox(-35f, -6f, 62f, 12f), 2f, StatsInk.LaneLight);
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 2; column++)
                    Mesh.RoundRect(new PanelBox(27f + 4f * column, -6f + 3f * row, 4f, 3f), 0f, (row + column) % 2 == 0 ? PanelInk.Text : PanelInk.Ink);
            for (int seat = 0; seat < 4; seat++)
            {
                float x = -29f + 52f * Shares[seat];
                Head(x, -7f, 5.6f);
                Outlined(new PanelBox(x - 5f, 0f, 10f, 5f), 2f, StatsInk.Seat[seat]);
            }
        }

        private static void DrawDrawer()
        {
            for (int seat = 0; seat < 4; seat++)
            {
                float y = -24f + 13f * seat;
                Outlined(new PanelBox(-14f, y + 1.5f, 8f + 26f * Shares[seat], 6f), 1.5f, StatsInk.Seat[seat]);
                Outlined(new PanelBox(-40f, y, 25f, 9f), 2f, PanelInk.Plate);
                Mesh.RoundRect(new PanelBox(-38f, y + 2f, 5f, 5f), 1f, PanelInk.Text);
            }
            Outlined(new PanelBox(28f, -7f, 12f, 14f), 3f, SideColumnDraw.Face);
            for (int bar = 0; bar < 4; bar++)
            {
                float high = 2f + 6f * Shares[bar];
                Mesh.RoundRect(new PanelBox(30f + 2.1f * bar, 4f - high, 1.6f, high), 0f, StatsInk.Seat[bar]);
            }
        }

        private static void Head(float x, float y, float radius)
        {
            Mesh.Disc(x, y, radius + 1.4f, PanelInk.Ink);
            Mesh.Disc(x, y, radius, PanelInk.Text);
        }

        private static void Outlined(PanelBox box, float radius, int color)
        {
            Mesh.RoundRect(box.Grow(1.4f), radius + 1.4f, PanelInk.Ink);
            Mesh.RoundRect(box, radius, color);
        }
    }
}
