using System;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The paper a mutator speaks on: its icon, a sentence or a condition, a number, and what the number counts. The origin is the upper left
/// corner of the paper, without its rim.
/// </summary>
internal struct MutatorSlip
{
    private const float Slant = 6f, Line = 2.8f, Edge = 1.3f, Pad = 9f, Gap = 5f;
    private const int PaperFace = 0xF7F5FA, PaperDots = 0xD5CDE4, WarnDots = 0xF0A51E, GoodFace = 0xA9EE9C, GoodDots = 0x6CCB62;
    private const int DangerFace = 0xC81E3C, DangerDots = 0x9A1230;
    private const int Violet = 0x8E6BD8;

    internal float Scale, Width, Tall, Icon, SignSide;
    internal int WordSize, NumberSize;
    internal SlipSign Sign;
    internal SlipTone Tone;
    internal bool Then;
    internal float IconX, WordsX, ThenX, NumberX, SignX, WordsBaseline, NumberBaseline;

    // brief: small enough to lie on a button or a card.
    internal static MutatorSlip Sized(bool brief, float scale) => new MutatorSlip
    {
        Scale = scale, Tall = (brief ? 29f : 38f) * scale, Icon = (brief ? 23f : 29f) * scale, SignSide = (brief ? 21f : 26f) * scale,
        WordSize = brief ? 18 : 21, NumberSize = brief ? 21 : 25
    };

    // words, number: how wide they are written, 0 without them. then: the words are a condition, and an arrow leads to what follows.
    internal void Place(float words, float number, SlipSign sign, SlipTone tone, bool then)
    {
        Sign = sign;
        Tone = tone;
        Then = then;
        float gap = Gap * Scale, x = Pad * Scale;
        IconX = x;
        x += Icon;
        if (words > 0f)
        {
            WordsX = x + gap;
            x = WordsX + words;
        }
        if (then)
        {
            ThenX = x + gap;
            x = ThenX + 8f * Scale;
        }
        if (number > 0f)
        {
            NumberX = x + gap;
            x = NumberX + number;
        }
        if (sign != SlipSign.None)
        {
            SignX = x + gap * (number > 0f ? .7f : 1f);
            x = SignX + SignSide;
        }
        Width = x + Pad * Scale;
        WordsBaseline = Tall * .5f + WordSize * Scale * .35f;
        NumberBaseline = Tall * .5f + NumberSize * Scale * .379f;
    }

    private float Rim => (Line + Edge) * Scale;

    // With everything around it.
    internal PanelBox Bounds
    {
        get
        {
            float over = Rim + Slant * Scale + 1f, rim = Rim + 1f;
            return new PanelBox(-over, -rim, Width + 2f * over, Tall + 2f * rim);
        }
    }

    // The older icons of the game are white shapes, so all of them lie on a dark square.
    private PanelBox Ground => new PanelBox(IconX, (Tall - Icon) * .5f, Icon, Icon);

    internal PanelBox IconBox => Ground.Grow(-Icon * .08f);

    // The coin and the heart of the game have a wide empty rim.
    internal PanelBox SignBox => new PanelBox(SignX, (Tall - SignSide) * .5f, SignSide, SignSide).Grow(Sign is SlipSign.Coin or SlipSign.Heart ? SignSide * .05f : 0f);

    internal static int TextColor(SlipTone tone) => tone == SlipTone.Danger ? PanelInk.Edge : PanelInk.Ink;

    private float[] Corners(float grow)
    {
        float lean = Slant * Scale * .5f, away = grow * (float)Math.Sqrt(1f + 4f * lean * lean / (Tall * Tall)), tilt = 2f * lean * grow / Tall;
        return new[]
        {
            lean - away + tilt, -grow, Width + lean + away + tilt, -grow,
            Width - lean + away - tilt, Tall + grow, -lean - away - tilt, Tall + grow
        };
    }

    internal void Draw(PanelMesh mesh)
    {
        mesh.Rounded(Corners(Rim), 0f, PanelInk.Edge);
        mesh.Rounded(Corners(Line * Scale), 0f, PanelInk.Ink);
        (int face, int dots) = Tone switch
        {
            SlipTone.Warn => (PanelInk.Lit, WarnDots),
            SlipTone.Good => (GoodFace, GoodDots),
            SlipTone.Danger => (DangerFace, DangerDots),
            _ => (PaperFace, PaperDots)
        };
        SpawnShape.Pane(mesh, Corners(0f), Scale, face, dots);
        mesh.RoundRect(Ground, Icon * .2f, PanelInk.Plate);
        float middle = Tall * .5f;
        if (Then)
        {
            float half = 6f * Scale;
            mesh.Wedge(ThenX, middle - half, ThenX + 8f * Scale, middle, ThenX, middle + half, PanelInk.Ink);
        }
        DrawSign(mesh, Sign, SignX + SignSide * .5f, middle, SignSide * .5f);
    }

    // Those that the game has no picture of.
    private static void DrawSign(PanelMesh mesh, SlipSign sign, float x, float y, float half)
    {
        switch (sign)
        {
            case SlipSign.Oddity:
                Puddle(mesh, x, y, half, half * .2f, PanelInk.Ink);
                Puddle(mesh, x, y, half, 0f, Violet);
                Question(mesh, x, y - half * .08f, half * .62f);
                break;
            case SlipSign.Skull:
                StatsIcons.Draw(mesh, StatsIcon.Skull, new PanelBox(x - half, y - half, 2f * half, 2f * half));
                break;
        }
    }

    private static void Puddle(PanelMesh mesh, float x, float y, float half, float grow, int color)
    {
        mesh.Disc(x, y - half * .12f, half * .6f + grow, color);
        mesh.Disc(x - half * .42f, y + half * .3f, half * .38f + grow, color);
        mesh.Disc(x + half * .42f, y + half * .3f, half * .38f + grow, color);
        mesh.Rounded(new[] { x - half * .42f, y + half * .3f, x + half * .42f, y + half * .3f, x + half * .42f, y + half * .5f, x - half * .42f, y + half * .5f },
            half * .18f + grow, color);
    }

    private static readonly float[] Mark = { -.42f, -.42f, -.2f, -.72f, .2f, -.72f, .42f, -.4f, .28f, -.1f, 0f, .12f, 0f, .32f };

    private static void Question(PanelMesh mesh, float x, float y, float size)
    {
        for (int i = 0; i + 3 < Mark.Length; i += 2)
            mesh.Stroke(x + Mark[i] * size, y + Mark[i + 1] * size, x + Mark[i + 2] * size, y + Mark[i + 3] * size, size * .17f, PanelInk.Edge);
        mesh.Disc(x, y + size * .78f, size * .2f, PanelInk.Edge);
    }

    // The upper left corner for a paper of this size, or for several below each other, at a side of a tile: right, left, below, above, and
    // the same again a bit farther up or down, or farther away.
    internal const int Places = 16;

    internal static void Beside(PanelBox tile, float width, float height, int place, out float x, out float y)
    {
        float away = 8f, turn = place / 4;
        float slide = turn == 1f ? -height * .8f : turn == 2f ? height * .8f : 0f;
        if (turn == 3f) away += Math.Max(34f, height);
        switch (place % 4)
        {
            case 0:
                x = tile.Right + away;
                y = tile.MiddleY - height * .5f + slide;
                break;
            case 1:
                x = tile.X - away - width;
                y = tile.MiddleY - height * .5f + slide;
                break;
            case 2:
                x = tile.MiddleX - width * .5f + slide;
                y = tile.Bottom + away;
                break;
            default:
                x = tile.MiddleX - width * .5f + slide;
                y = tile.Y - away - height;
                break;
        }
    }
}
