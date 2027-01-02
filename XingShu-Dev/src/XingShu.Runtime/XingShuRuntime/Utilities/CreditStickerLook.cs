using System;

namespace XingShuRuntime.Utilities;

// The sticker for a like of XingShu, in the manner of those that the game has for achievements: a picture with a white
// edge, and a number. Drawn around the origin, and independent of FairyGUI.
internal static class CreditStickerLook
{
    // From the right end of the name plate to its middle, and how far that lies above the middle of the plate.
    internal const float FromRight = 56f, Above = 7f;
    // How far it reaches, and the small stars that fly off.
    internal const float Reach = 46f, Spread = 104f;
    // In degrees.
    internal const float Tilt = -8f;
    internal const int NumberSize = 27, NumberColor = 0xF2266B, NumberRim = 0x3A0A24, MostShown = 9999;
    internal const float NumberX = 24f, NumberY = 33f, NumberEdge = 2.6f;
    // In seconds.
    internal const float Lands = .26f, Flies = .5f;
    private const int Rim = 0x6E3410, Glow = 0xFFE173, Dots = 0xFF8A2B, Small = 8;

    // The words beside it while it can be taken back, on the free part of the name plate: above the name, right of the level.
    internal const string TakeBack = "点一下取消", TakenBack = "已取消";
    internal const float HintRight = -34f, HintY = -5f, HintHigh = 32f, HintPad = 12f, HintRim = 2.6f;
    internal const int HintSize = 20;
    internal const float Peels = .34f, Reads = 1.3f, Fades = .2f;

    // A hand with the thumb up. Only shapes without dents can be drawn in one piece, so it has three.
    private static readonly float[] Cuff = { -26f, -3f, -18f, -3f, -18f, 21f, -26f, 21f };
    private static readonly float[] Fist = { -9f, -3f, 20f, -5f, 23f, 0f, 17f, 20f, -9f, 20f };
    private static readonly float[] Thumb = { -9f, 0f, 1f, -13f, 4f, -25f, 10f, -25f, 12f, -18f, 8f, 0f };

    internal static void Draw(PanelMesh mesh)
    {
        Hand(mesh, 9.5f, PanelInk.Edge);
        Star(mesh, 27f, -25f, 9f, 5f, PanelInk.Edge);
        Hand(mesh, 5.4f, Rim);
        Hand(mesh, 3f, PanelInk.Lit);
        // Light from above, and printed dots that grow to the bottom.
        mesh.Rounded(new[] { 3.5f, -15f, 5.5f, -24f, 8f, -24f, 6.5f, -15f }, 1.6f, Glow);
        mesh.Rounded(new[] { -6f, 0f, 15f, -1.5f, 15f, 0f, -6f, 1.5f }, 1.2f, Glow);
        for (int row = 0; row < 4; row++)
            for (float x = -8f + row % 2 * 3f; x < 21f - 1.5f * row; x += 6f) mesh.Dot(x, 6f + 4.6f * row, .9f + .38f * row, Dots);
        for (int row = 0; row < 3; row++) mesh.Dot(-22f, 8f + 5f * row, .9f + .4f * row, Dots);
        Star(mesh, 27f, -25f, 9f, 1.6f, PanelInk.Lit);
    }

    internal static string Number(int likes) => likes <= 0 ? string.Empty : Math.Min(likes, MostShown).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // Comes down from above, goes a little too far, and sits. since: in seconds.
    internal static float Land(float since)
    {
        float t = Math.Max(0f, Math.Min(1f, since / Lands));
        if (t >= 1f) return 1f;
        return t < .6f ? 1.8f - .92f * (t / .6f) * (t / .6f) : .88f + .12f * (float)Math.Sin((t - .6f) / .4f * Math.PI * .5);
    }

    // Comes off at the lower left corner first, and falls. Returns what is left of it.
    internal static float Peel(float since, out float turn, out float down, out float scale)
    {
        float t = Math.Max(0f, Math.Min(1f, since / Peels));
        turn = 38f * t * t;
        down = 46f * t * t;
        scale = 1f + .16f * (float)Math.Sin(t * Math.PI * .5);
        return 1f - t * t;
    }

    // wide: of the whole label. left: the time that is left is yellow, and runs out to the left.
    internal static void DrawHint(PanelMesh mesh, float wide, float left)
    {
        Label(mesh, wide, HintRim, PanelInk.Ink);
        Label(mesh, wide, 0f, PanelInk.Edge);
        float now = HintHigh + (wide - HintHigh) * left;
        if (left > 0f) Label(mesh, now, 0f, PanelInk.Lit, wide);
    }

    private static void Label(PanelMesh mesh, float wide, float grow, int color, float from = 0f)
    {
        const float round = 9f;
        float x = HintRight - (from > 0f ? from : wide) + round, right = x + wide - 2f * round, half = HintHigh * .5f - round;
        mesh.Rounded(new[] { x, HintY - half, right, HintY - half, right, HintY + half, x, HintY + half }, round + grow, color);
    }

    // Returns whether there is anything to see of them.
    internal static bool Sparks(PanelMesh mesh, float since)
    {
        float t = (since - Lands * .6f) / Flies;
        if (t <= 0f || t >= 1f) return false;
        float left = 1f - t, away = 44f + 42f * (1f - left * left * left), size = 2.5f + 8f * left;
        for (int i = 0; i < Small; i++)
        {
            double turn = (i + .5) * Math.PI * 2.0 / Small;
            float x = away * (float)Math.Cos(turn), y = away * .8f * (float)Math.Sin(turn);
            Star(mesh, x, y, size, 2.6f, PanelInk.Ink);
            Star(mesh, x, y, size, .8f, i % 2 == 0 ? PanelInk.Edge : PanelInk.Lit);
        }
        return true;
    }

    private static void Hand(PanelMesh mesh, float grow, int color)
    {
        mesh.Rounded(Cuff, grow, color);
        mesh.Rounded(Fist, grow, color);
        mesh.Rounded(Thumb, grow, color);
    }

    // Four points, each of them one piece, down to the middle.
    private static void Star(PanelMesh mesh, float x, float y, float radius, float grow, int color)
    {
        float side = radius * .44f * .7071f;
        mesh.Rounded(new[] { x, y - radius, x + side, y - side, x, y, x - side, y - side }, grow, color);
        mesh.Rounded(new[] { x + radius, y, x + side, y + side, x, y, x + side, y - side }, grow, color);
        mesh.Rounded(new[] { x, y + radius, x - side, y + side, x, y, x + side, y + side }, grow, color);
        mesh.Rounded(new[] { x - radius, y, x - side, y - side, x, y, x - side, y + side }, grow, color);
    }
}
