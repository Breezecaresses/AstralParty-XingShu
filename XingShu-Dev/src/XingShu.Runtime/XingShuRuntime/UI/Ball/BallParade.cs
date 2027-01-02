using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>A little thing that flies about. Its middle and size are in units of a screen that is 1080 high, from the upper left corner.</summary>
internal struct BallSpark
{
    internal float X, Y, W, H, Alpha;
    internal int Color;
}

/// <summary>
/// How a new medal is shown in the lobby: a slanted bar sweeps in, the medal slams into it and turns once, and its name drops in.
/// This only says where everything is at a moment; who shows it on a screen does not have to know why.
/// </summary>
internal sealed class BallParade
{
    internal const double Leaves = 3300, Ends = 3700;
    /// <summary>From when on the medal and its name can be read.</summary>
    internal const double Named = 1420;
    /// <summary>How far the bar is turned, in degrees, rising to the right, and how far the name is.</summary>
    internal const float BarTilt = 5.7f, NameTilt = 3.4f;
    internal const int Sparks = 28;
    /// <summary>How high the light behind the medal is, once all of it is there.</summary>
    internal const float RaysHigh = 648f;

    /// <summary>How large a cell of the medal is once it has come down. A phone is small, so it takes more of it.</summary>
    internal static float Cell(bool phone) => phone ? 7f : 5f;

    // The bar is as long as it has to be to reach over both edges although it is slanted.
    internal float Dim, Flash, BarX, BarY, BarW, BarH;
    internal float RaysX, RaysY, RaysSize, RaysTurn;
    // As wide as its cells, before it is stretched by MedalWide and MedalHigh. MedalRoll: how far it leans to the right, in degrees.
    internal float MedalX, MedalY, MedalSide, MedalWide, MedalHigh, MedalRoll;
    internal double Spin, Sheen;
    internal float NameX, NameY, NameSize, NameScale, NameAlpha, LineY, LineSize, LineAlpha;
    internal readonly BallSpark[] Spark = new BallSpark[Sparks];

    internal static double Clamp(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

    internal static double Part(double t, double from, double to) => Clamp((t - from) / (to - from));

    internal static double Out(double v) => 1 - Math.Pow(1 - Clamp(v), 3);

    internal static double Both(double v) => (v = Clamp(v)) < .5 ? 4 * v * v * v : 1 - Math.Pow(2 - 2 * v, 3) / 2;

    internal static double Back(double v) => (v = Clamp(v)) >= 1 ? 1 : 1 + 2.7 * Math.Pow(v - 1, 3) + 1.7 * Math.Pow(v - 1, 2);

    /// <summary>Slow at both ends, but not as fast between them as Both.</summary>
    internal static double Smooth(double v) => (v = Clamp(v)) * v * (3 - 2 * v);

    internal static double Mix(double a, double b, double v) => a + (b - a) * v;

    /// <summary>The same number between 0 and 1 for the same two.</summary>
    internal static double Chance(int i, int k)
    {
        uint v = unchecked((uint)(i * 73856093 ^ (k + 7) * 19349663));
        v ^= v >> 13;
        v = unchecked(v * 1274126177);
        return (v ^ v >> 16) / 4294967296.0;
    }

    /// <summary>t: milliseconds since it began. When somebody clicks it is put to Leaves. cells: how many the medal is wide.</summary>
    internal void Step(double t, float width, bool phone, int cells)
    {
        const float High = 1080f;
        float lies = cells * Cell(phone);
        double stays = 1 - Both(Part(t, Leaves, Ends - 50)), away = (1 - stays) * width * .75;
        Dim = (float)(.45 * Part(t, 200, 500) * stays);
        Flash = t > 930 && t < 1060 ? (float)(.75 * (1 - Part(t, 960, 1060))) : 0f;

        double swept = Out(Part(t, 300, 600)), length = width * 1.16;
        BarW = (float)(length * (t > Leaves ? stays : swept));
        BarH = High * (phone ? .78f : .7f);
        BarX = (float)(t > Leaves ? width * 1.08 - BarW * .5 : BarW * .5 - width * .08);
        BarY = High * .49f;

        bool hit = t > 950;
        double falls = Part(t, 700, 950), shakes = hit ? Math.Sin(t / 12) * 18 * (1 - Part(t, 950, 1200)) : 0;
        MedalX = (float)(width * .5 + away + shakes);
        MedalY = High * .41f + (float)shakes;
        MedalSide = t <= 700 ? 0f : lies * (float)(hit ? 1 : Mix(4, 1, falls * falls));
        Spin = !hit ? falls * 2 * Math.PI : t < 1950 ? 2 * Math.PI * Out(Part(t, 950, 1950)) : 0;
        Sheen = t > 2100 && t < 2700 ? Part(t, 2100, 2700) : -1;
        RaysX = MedalX;
        RaysY = High * .41f;
        var stance = new BallStance();
        if (hit && t < 1950) stance.Squash = BallTurn.Landed(t - 950);
        else if (hit) stance.Tilt = BallTurn.Rocking(t - 1950, cells > BallCoin.Cells);
        stance.Place(cells > BallCoin.Cells, out float aside, out float down, out MedalWide, out MedalHigh, out MedalRoll);
        MedalX += aside * MedalSide / cells;
        MedalY += down * MedalSide / cells;
        RaysSize = RaysHigh * (float)(Out(Part(t, 850, 1050)) * stays);
        RaysTurn = (float)(t * .038 % 360);

        double flies = Part(t, 950, 1650);
        for (int i = 0; i < Sparks; i++)
        {
            double a = i * 2 * Math.PI / Sparks, far = lies * .45 + Out(flies) * width * (.1 + .22 * Chance(i, 0));
            bool large = flies < .5;
            Spark[i].X = (float)(width * .5 + Math.Cos(a) * far * 1.3);
            Spark[i].Y = (float)(High * .41 + Math.Sin(a) * far * .8);
            Spark[i].W = large ? 24f : 12f;
            Spark[i].H = large ? 12f : 6f;
            Spark[i].Alpha = hit && flies < 1 && t <= Leaves ? 1f : 0f;
            Spark[i].Color = i % 3 == 0 ? 0xFFFFFF : i % 3 == 1 ? 0xFFC83D : 0xFF4F93;
        }

        double name = Part(t, 1250, 1420), line = Part(t, 1600, 1720);
        NameX = (float)(width * .5 + away);
        NameY = High * (phone ? .7f : .63f);
        NameSize = phone ? 118f : 112f;
        NameScale = (float)Mix(3, 1, name * name);
        NameAlpha = (float)Math.Min(name, stays);
        LineY = High * (phone ? .795f : .715f);
        LineSize = phone ? 46f : 40f;
        LineAlpha = (float)Math.Min(line, stays);
    }
}

/// <summary>
/// How a medal that is not one of the great ones is shown: it hops out of the ball, stands beside it while its name unfolds from
/// behind it, and goes back into the ball. In the same units as BallParade. On the left half of the screen all of it is the other way round.
/// </summary>
internal sealed class BallHop
{
    internal const double Lands = 520, Leaves = 2800;
    /// <summary>How long it takes to go, whenever that begins.</summary>
    internal const double Going = 350;
    /// <summary>From when on the medal and its name can be read.</summary>
    internal const double Named = 900;
    // The name goes first.
    private const double Folds = 200, Waits = 120;
    /// <summary>The plate, in Unit: how high it is, how round, how wide its edges are, and how far something of it may be seen around it.</summary>
    internal const float High = 60f, Round = 12f, Edge = 1.5f, Around = 6f;
    // From the end of the plate to the words, and from them to the medal. Then how far the medal is from the ball, and how high it hops.
    private const float Side = 20f, Apart = 14f, Hop = 96f * .7f;
    // How much smaller it is inside of the ball.
    private const double Small = .25;
    // While it flies it is stretched, and its foot does not move for that.
    private const double Stretched = -.04;
    private const float Taller = 1.08f;
    // Close to the upper edge it cannot hop, so it is thrown to the side and comes down so much lower.
    private const float Drop = 40f;

    /// <summary>What it needs to know of the screen. Left to Bottom is what nothing covers.</summary>
    internal struct Room
    {
        internal float Width, Left, Top, Right, Bottom;
        internal float BallX, BallY, BallR;
        /// <summary>How large a pixel of the screen is.</summary>
        internal float Pixel;
    }

    internal static float Cell(bool phone) => phone ? 2.5f : 2f;

    internal static float UnitOf(bool phone) => phone ? 1.62f : 1.35f;

    internal readonly float Unit, NameSize, LineSize;
    private readonly float _side;
    private bool _began;

    /// <summary>How wide the longer one of the two lines is.</summary>
    internal float Words;

    /// <summary>The plate is to the right of the medal.</summary>
    internal bool Mirrored { get; private set; }

    // As in BallParade.
    internal float MedalX, MedalY, MedalSide, MedalWide, MedalHigh, MedalRoll;
    internal double Spin, Sheen;
    // From behind the middle of the medal to the other end of the plate, and the middle of its height.
    internal float PlateX, PlateY, PlateW;
    // Where the words begin, and the middle of each line.
    internal float NameX, NameY, LineY, Alpha;

    internal BallHop(bool phone)
    {
        Unit = UnitOf(phone);
        NameSize = 26f * Unit;
        LineSize = 14.5f * Unit;
        _side = BallCoin.Cells * Cell(phone);
    }

    /// <summary>t: milliseconds since it began. leaves: when it begins to go, which is earlier than Leaves if something has come up.</summary>
    internal void Step(double t, double leaves, Room room)
    {
        // It does not change sides, also if the ball is carried over the middle.
        if (!_began) Mirrored = room.BallX < room.Width * .5f;
        _began = true;
        float half = _side * .5f, whole = half + Words + 2f * Side * Unit, edges = 2f * Edge * Unit, far = room.BallR + half + Apart * Unit;
        float standsX = Mirrored
            ? Math.Max(Math.Min(room.BallX + far, room.Right - whole - edges), room.Left + half)
            : Math.Min(Math.Max(room.BallX - far, room.Left + whole + edges), room.Right - half);
        float top = room.Top + half * Taller, standsY = Math.Min(Math.Max(room.BallY, top + Drop * Unit), room.Bottom - half);
        float hop = Math.Max(0f, Math.Min((room.BallY + standsY) * .5f - top, Hop * Unit));

        // Also when it has to go before it has landed, it goes from where it is.
        double flies = BallParade.Part(Math.Min(t, leaves + Waits), 0, Lands), gone = BallParade.Both(BallParade.Part(t, leaves + Waits, leaves + Going));
        double x = BallParade.Mix(BallParade.Mix(room.BallX, standsX, flies), room.BallX, gone);
        double y = BallParade.Mix(BallParade.Mix(room.BallY, standsY, flies) - hop * 4 * flies * (1 - flies), room.BallY, gone);
        double size = _side * BallParade.Mix(Math.Min(1, Small + flies * 1.5), Small, gone);
        x = Even(x, size, room.Pixel);
        y = Even(y, size, room.Pixel);

        var stance = new BallStance();
        double since = t - Lands;
        Spin = 0;
        Sheen = -1;
        if (flies < 1)
        {
            Spin = 2 * Math.PI * (Mirrored ? 1 - flies : flies) * (1 - gone);
            stance.Squash = Stretched;
        }
        else
        {
            stance.Squash = BallTurn.Landed(since, .15);
            stance.Tilt = BallTurn.Ring(since - 100, Mirrored ? -.2 : .2, 420, 620);
            if (since > 1000 && since < 1500) Sheen = BallParade.Part(since, 1000, 1500);
        }
        stance.Place(false, out float aside, out float down, out MedalWide, out MedalHigh, out MedalRoll);
        MedalSide = t <= 0 || t >= leaves + Going ? 0f : (float)size;
        MedalX = (float)(x + aside * size / BallCoin.Cells);
        MedalY = (float)(y + down * size / BallCoin.Cells);

        double shown = Math.Min(t, leaves), open = BallParade.Out(BallParade.Part(shown, 640, Named)) * (1 - BallParade.Both(BallParade.Part(t, leaves, leaves + Folds)));
        PlateX = (float)x;
        PlateY = (float)y + _side * .04f;
        PlateW = open > .02 ? whole * (float)open : 0f;
        NameX = PlateX + (Mirrored ? half + Side * Unit : Side * Unit - whole);
        NameY = PlateY - 9f * Unit;
        LineY = PlateY + 18f * Unit;
        Alpha = (float)BallParade.Part(shown, 760, Named);
    }

    // Its cells would be blurred between two pixels.
    private static double Even(double middle, double size, float pixel) => pixel > 0f ? Math.Round((middle - size * .5) / pixel) * pixel + size * .5 : middle;
}

/// <summary>How a medal is held. Only Spin and Sheen change its picture, as in BallCoin. Without the others it stands upright.</summary>
internal struct BallStance
{
    internal double Spin, Sheen;
    /// <summary>In radians, to the right.</summary>
    internal double Tilt;
    /// <summary>How many cells it is above the ground.</summary>
    internal double Up;
    /// <summary>How much lower it is than usual. Below 0 it is stretched.</summary>
    internal double Squash;

    /// <summary>
    /// Where that puts its picture: how many cells the middle moves to the right and down, how large it is across and upwards, and
    /// then how far it is turned to the right, in degrees. A capsule rolls on its round bottom, a large one tips over its corner.
    /// </summary>
    internal void Place(bool large, out float x, out float y, out float wide, out float high, out float roll)
    {
        const double Radius = 27, Corner = 24;
        double foot = large ? BallCoin.LargeFoot - BallCoin.LargeCells / 2 : BallCoin.Foot - BallCoin.Cells / 2, tall = 1 - Squash;
        // It turns around this.
        double aroundX = large ? Corner * Math.Sign(Tilt) : 0, aroundY = large ? foot : foot - Radius;
        double fromX = -aroundX, fromY = foot * (1 - tall) - aroundY, cos = Math.Cos(Tilt), sin = Math.Sin(Tilt);
        x = (float)(aroundX + fromX * cos - fromY * sin + (large ? 0 : Radius * Tilt));
        y = (float)(aroundY + fromX * sin + fromY * cos - Up);
        wide = (float)(1 + .7 * Squash);
        high = (float)tall;
        roll = (float)(Tilt * 180 / Math.PI);
    }
}

/// <summary>How a medal moves while it is only looked at. In milliseconds.</summary>
internal static class BallTurn
{
    /// <summary>The one beside the shelves begins again after this. From Rests on it only stands there.</summary>
    internal const double Round = 6000, Rests = 3400;
    /// <summary>On the shelves one begins after the other, and stands still before the next one begins.</summary>
    internal const double Each = 2000, Lasts = 1800;

    private const double Crouches = 350, Crouched = 530, Jumps = 550, Lands = 1150, Shines = 2700;

    internal static double Ring(double t, double most, double slow, double fast) => t <= 0 ? 0 : most * Math.Exp(-t / slow) * Math.Sin(2 * Math.PI * t / fast);

    /// <summary>How much it is squashed so long after it came down.</summary>
    internal static double Landed(double t, double most = .17) => most * Math.Exp(-t / 110) * Math.Cos(2 * Math.PI * t / 300);

    /// <summary>It leans to both sides, less and less, so long after it was pushed.</summary>
    internal static double Rocking(double t, bool large) => Ring(t, large ? .1 : .3, 550, 720);

    /// <summary>The one beside the shelves: it crouches, turns once in the air, comes down, and then light goes over it.</summary>
    internal static BallStance Jump(double t, bool large)
    {
        var stance = new BallStance { Sheen = -1 };
        if (t < Crouches || t >= Rests) return stance;
        if (t < Jumps)
        {
            if (t < Crouched) stance.Squash = .13 * Math.Sin(Math.PI * Math.Pow((t - Crouches) / 240, .8));
        }
        else if (t < Lands)
        {
            double part = (t - Jumps) / (Lands - Jumps);
            stance.Up = (large ? 8 : 13) * 4 * part * (1 - part);
            stance.Spin = 2 * Math.PI * BallParade.Smooth(part);
            stance.Squash = -.05 * Math.Abs(1 - 2 * part);
        }
        else
        {
            stance.Squash = Landed(t - Lands);
            stance.Tilt = Ring(t - Lands, large ? .035 : .13, 420, 500);
            if (t >= Shines) stance.Sheen = (t - Shines) / (Rests - Shines);
        }
        return stance;
    }

    /// <summary>Those on the shelves do not turn, and have others close beside them.</summary>
    internal static BallStance Shelf(double t, bool large) => new BallStance { Sheen = -1, Tilt = t < Lasts ? Ring(t, large ? .08 : .24, 450, 720) : 0 };
}

/// <summary>
/// How the medals of a book become one: they leave their shelves, go around and meet where the large one appears. Places are
/// those of whatever it is drawn in.
/// </summary>
internal static class BallMerge
{
    internal const double Meets = 1100, Ends = 3000;
    internal const int Rockets = 4, Sparks = 14;

    /// <summary>
    /// One of count medals. size is that of its picture, 1 as on the shelf. roll: how far it is turned on the screen, in degrees,
    /// to the right. It is upright when it leaves and when it is there.
    /// </summary>
    internal static void Fly(double t, int index, int count, float fromX, float fromY, float toX, float toY, float around, out float x, out float y, out float size, out float roll)
    {
        double v = Part(t), go = BallParade.Both(v), a = index * 2 * Math.PI / count + v * 9, far = Math.Sin(v * Math.PI) * around;
        x = (float)(BallParade.Mix(fromX, toX, go) + Math.Cos(a) * far);
        y = (float)(BallParade.Mix(fromY, toY, go) + Math.Sin(a) * far);
        size = (float)(1 - .5 * v);
        roll = (float)(go * 720);
    }

    private static double Part(double t) => BallParade.Part(t, 0, Meets);

    internal static float LargeSize(double t) => t < Meets ? 0f : (float)Math.Max(.05, BallParade.Back(BallParade.Part(t, Meets, Meets + 320)));

    /// <summary>It turns slower and slower. At the end it is seen from the front, and whoever shows it next begins there.</summary>
    internal static double LargeSpin(double t)
    {
        double left = 1 - BallParade.Part(t, Meets, Ends);
        return 6 * Math.PI * (1 - left * left);
    }

    internal static float Flash(double t) => t < Meets ? 0f : (float)(.8 * (1 - BallParade.Part(t, Meets, Meets + 140)));

    internal static float Rays(double t) => t < Meets ? 0f : (float)(BallParade.Out(BallParade.Part(t, Meets, Meets + 400)) * (1 - BallParade.Part(t, Ends - 400, Ends)));

    /// <summary>Spark number index of all rockets, around 0, 0. wide and high: how far from there the rockets burst.</summary>
    internal static void Firework(double t, int index, float wide, float high, float cell, ref BallSpark spark)
    {
        int rocket = index / Sparks, k = index % Sparks;
        double v = BallParade.Part(t, Meets + 80 + rocket * 190, Meets + 1050 + rocket * 190), a = k * 2 * Math.PI / Sparks + rocket;
        spark.Alpha = v <= 0 || v >= 1 || BallParade.Chance(k, rocket + 3) >= 1.15 - v ? 0f : 1f;
        if (spark.Alpha == 0f) return;
        double far = 26 * cell * BallParade.Out(v) * (.55 + .45 * BallParade.Chance(k, rocket));
        double x = (rocket % 2 == 0 ? -1 : 1) * (.72 + .2 * BallParade.Chance(rocket, 1)) * wide, y = (rocket < 2 ? -1 : 1) * (.5 + .3 * BallParade.Chance(rocket, 2)) * high;
        spark.X = (float)(x + Math.Cos(a) * far);
        spark.Y = (float)(y + Math.Sin(a) * far + 9 * cell * v * v);
        spark.W = spark.H = v < .5 ? 2 * cell : cell;
        int color = (k + rocket) % 4;
        spark.Color = color == 0 ? 0xFFC83D : color == 1 ? 0xFF4F93 : color == 2 ? 0xA78BFA : 0xFFFFFF;
    }
}
