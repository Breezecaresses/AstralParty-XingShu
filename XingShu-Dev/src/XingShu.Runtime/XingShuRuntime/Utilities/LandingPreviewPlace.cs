using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities;

// Where the window with the ways goes: next to the tiles it is about, but not over them. Knows nothing of
// the game or of FairyGUI.
internal static class LandingPreviewPlace
{
    private const float StepX = 32f, StepY = 24f;
    // What it costs to lie on a tile, on something else, and to be on the other side of the screen. Moving
    // away is always better than covering a tile.
    private const float OnTile = 10f, OnOther = 7f, Away = 5f, Touched = .35f;
    // As long as it can be seen it only moves to free a tile, or when that helps a lot.
    private const float Stay = 7f, Freed = 1f;

    // room: where its upper left corner may be. wish: where that is best. now: where it is, if it can be seen.
    internal static void Choose(PanelBox room, float w, float h, float wishX, float wishY, List<PanelBox> tiles, List<PanelBox> others,
        bool seen, float nowX, float nowY, out float x, out float y)
    {
        x = wishX;
        y = wishY;
        float best = Cost(x, y);
        int columns = Math.Max(1, (int)Math.Ceiling(room.W / StepX)), rows = Math.Max(1, (int)Math.Ceiling(room.H / StepY));
        for (int row = 0; row <= rows; row++)
            for (int column = 0; column <= columns; column++)
            {
                float atX = room.X + room.W * column / columns, atY = room.Y + room.H * row / rows, cost = Cost(atX, atY);
                if (cost >= best - .001f) continue;
                best = cost;
                x = atX;
                y = atY;
            }
        if (!seen || Cost(nowX, nowY) > best + Stay || OnTiles(nowX, nowY) > OnTiles(x, y) + Freed) return;
        x = nowX;
        y = nowY;

        float Cost(float atX, float atY)
        {
            float dx = (atX - wishX) / Math.Max(1f, room.W + w), dy = (atY - wishY) / Math.Max(1f, room.H + h);
            return Away * (float)Math.Sqrt(dx * dx + dy * dy) + OnTiles(atX, atY) + On(others, OnOther, atX, atY);
        }

        float OnTiles(float atX, float atY) => On(tiles, OnTile, atX, atY);

        float On(List<PanelBox> parts, float all, float atX, float atY)
        {
            var box = new PanelBox(atX, atY, w, h);
            float cost = 0f;
            foreach (PanelBox part in parts) cost += Weigh(all, Covered(box, part));
            return cost;
        }
    }

    // Where the middle of something goes that is not to be under the window: to the wish, or else to the closest
    // side of the window where the room is large enough. Without one it stays at the wish.
    internal static void Beside(PanelBox window, PanelBox room, float w, float h, float wishX, float wishY, out float x, out float y)
    {
        const float Gap = 10f;
        x = wishX;
        y = wishY;
        float halfW = w * .5f, halfH = h * .5f, best = float.MaxValue, nearX = wishX, nearY = wishY;
        if (Covered(window, new PanelBox(x - halfW, y - halfH, w, h)) <= 0f) return;
        Try(wishX, window.Bottom + Gap + halfH);
        Try(wishX, window.Y - Gap - halfH);
        Try(window.X - Gap - halfW, wishY);
        Try(window.Right + Gap + halfW, wishY);
        x = nearX;
        y = nearY;

        void Try(float atX, float atY)
        {
            float far = Math.Abs(atX - wishX) + Math.Abs(atY - wishY);
            if (far >= best || atX - halfW < room.X || atX + halfW > room.Right || atY - halfH < room.Y || atY + halfH > room.Bottom) return;
            best = far;
            nearX = atX;
            nearY = atY;
        }
    }

    private static float Weigh(float all, float share) => share <= 0f ? 0f : all * (Touched + (1f - Touched) * share);

    // How much of the smaller one of the two lies on the other.
    internal static float Covered(PanelBox box, PanelBox part)
    {
        float w = Math.Min(box.Right, part.Right) - Math.Max(box.X, part.X), h = Math.Min(box.Bottom, part.Bottom) - Math.Max(box.Y, part.Y);
        float whole = Math.Min(box.W * box.H, part.W * part.H);
        return w <= 0f || h <= 0f || whole <= 0f ? 0f : w * h / whole;
    }

    // The part of the way from the middle of one tile to the middle of the next that lies on neither.
    internal static bool Between(PanelBox from, PanelBox to, float gap, out float ax, out float ay, out float bx, out float by)
    {
        ax = from.MiddleX;
        ay = from.MiddleY;
        bx = to.MiddleX;
        by = to.MiddleY;
        float dx = bx - ax, dy = by - ay, far = (float)Math.Sqrt(dx * dx + dy * dy);
        if (far < 1f) return false;
        dx /= far;
        dy /= far;
        float start = Reach(from, dx, dy) + gap, end = Reach(to, dx, dy) + gap;
        if (start + end >= far) return false;
        ax += dx * start;
        ay += dy * start;
        bx -= dx * end;
        by -= dy * end;
        return true;
    }

    // From the middle of an ellipse to its edge.
    private static float Reach(PanelBox tile, float dx, float dy)
    {
        float x = dx / Math.Max(1f, tile.W * .5f), y = dy / Math.Max(1f, tile.H * .5f);
        return 1f / (float)Math.Sqrt(x * x + y * y);
    }
}
