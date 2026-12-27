using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>A cardboard box. The figure jumps up in it when it is opened, and its flaps fly up.</summary>
internal sealed class BallCarton : BallLook
{
    private static readonly BallInks Inks = new BallInks(Common + " CFCE3B4 cEAB76F bC4884B v8A5730 i5A3420");
    // The heart on a box of about the same colour as the heart would be.
    private static readonly BallInks Red = new BallInks("1FF9A9A 2EE4B5E 3B62C4B");

    private static readonly string[] Back = { ".KKKKKKKKKKKKKKK.", "KvvvvvvvvvvvvvvvK", "KiiiiiiiiiiiiiiiK" };
    private static readonly string[] Face =
    {
        "KiiiiiiiiiiiiiiiK", "KCCCCCCCCCCCCCCCK", "KCccccccccccccccK", "KccccccccccccccbK", "KccccccccccccccbK", "KccccccccccccccbK", "KcccccccccccccbbK",
        "KbbbbbbbbbbbbbbbK", ".KKKKKKKKKKKKKKK.",
    };
    private static readonly string[] Squat = { Face[0], Face[1], Face[2], Face[3], Face[4], Face[6], Face[7], Face[8] };

    // The left flap from hanging down to thrown over. They turn around the edge of the box, in row 12.
    private static readonly string[][] Left =
    {
        new[] { "..KKK", ".KCCK", "KCccK", "KccK.", "KbK..", ".K..." },
        new[] { "..KKKK", ".KCCCK", "KCcccK", "KccKK.", ".KK..." },
        new[] { ".KKK...", "KCCCKK.", "KcccccK", ".KKbbbK", "...KKKK" },
        new[] { ".KKK...", "KCCcK..", "KCcccK.", ".KccccK", "..KccbK", "...KbbK" },
        new[] { ".KKK..", "KCCcK.", "KCcccK", "KCcccK", ".KcccK", ".KcbbK", "..KbbK" },
        new[] { "..KKK.", ".KCCcK", ".KCccK", ".KCccK", ".KcccK", ".KcccK", ".KcbbK", "..KbbK" },
    };
    private static readonly string[][] Right = { Turned(Left[0]), Turned(Left[1]), Turned(Left[2]), Turned(Left[3]), Turned(Left[4]), Turned(Left[5]) };
    // Where its upper left corner is. The first two hang in front of the box.
    private static readonly int[][] FlapAt = { new[] { 0, 12 }, new[] { -1, 12 }, new[] { -3, 9 }, new[] { -2, 6 }, new[] { 0, 5 }, new[] { 0, 4 } };
    private const int InFront = 2;

    private static readonly string[] Heart = { ".22.22.", "2122223", "2222223", ".22233.", "..233..", "...3..." }, HeartLow = { Heart[0], Heart[1], Heart[3], Heart[4], Heart[5] };
    private static readonly string[] Star = { "..K..", ".KYK.", "KYHYK", ".KYK.", "..K.." }, Spark = { ".K.", "KHK", ".K." };

    // All steps in the order of how far it is open: the row of the figure, how far the box is down, how high the flaps are,
    // and the stars on the left and the right, 1 small and 2 large.
    private static readonly int[][] Steps =
    {
        new[] { 1, 0, 0, 0, 0 },
        new[] { 4, 1, 0, 0, 0 },
        new[] { 1, 0, 1, 0, 0 },
        new[] { 3, 1, 0, 0, 0 },
        new[] { 1, 0, 2, 0, 0 },
        new[] { 2, 0, 2, 0, 0 },
        new[] { -2, 0, 3, 0, 0 },
        new[] { 1, 0, 3, 1, 0 },
        new[] { -1, 0, 5, 1, 0 },
        new[] { 0, 0, 4, 2, 1 },
        new[] { 0, 0, 4, 2, 2 },
    };

    private static readonly int[] Sunk = { 0, 4, 9, 16 };

    internal BallCarton() : base("carton", "纸箱")
    {
        Opening = new[] { 1, 4, 6, 8, 9, 10 };
        Closing = new[] { 7, 5, 3, 2, 0 };
        Hopping = new[] { 1, 2 };
        Idling = new[] { 1, 2, 2, 3, 2, 3, 2, 1 };
        OpenStep = 65;
        CloseStep = 55;
        HopStep = 75;
        IdleStep = 110;
    }

    internal override int Shift(bool fast) => fast ? 2 : 0;

    internal override void Draw(BallCells c, BallFigure f, BallPose p)
    {
        Inks.Wear(f);
        bool fast = !string.IsNullOrEmpty(p.Speed), docked = p.Dock != 0;
        int x = docked && fast ? 0 : 2;
        int[] step = Steps[p.Open];
        int lifted = p.Carry != 0 ? -2 : p.Land == 2 ? -1 : 0;
        int low = step[1] != 0 || p.Press != 0 || p.Land == 1 || p.Hop == 1 ? 1 : 0;
        int sits = step[0] + lifted + Sunk[p.Hide], left = step[2], right = left;
        if (p.Press != 0 || p.Land == 1) sits += 2;
        if (p.Land == 2 || p.Hop == 2) sits--;
        if (p.Hop == 1 || p.Carry != 0) sits++;
        if (p.Idle != 0) sits += p.Idle == 1 ? 1 : 2;
        if (p.Open == 0 && !docked)
        {
            if (p.Press != 0 || p.Land == 2 || p.Hop == 2) left = right = 1;
            if (p.Idle == 3) left = 1;
            // Carried along, the wind lifts the flap at the back. Both of them flutter when it is held still.
            if (p.Carry != 0)
            {
                left = p.Lean < 0 ? 3 - p.Carry : p.Lean > 0 ? 0 : p.Carry - 1;
                right = p.Lean > 0 ? 3 - p.Carry : p.Lean < 0 ? 0 : p.Carry - 1;
            }
        }
        if (step[2] == 4 && p.Carry == 1)
        {
            if (p.Lean < 0) left = 3;
            if (p.Lean > 0) right = 3;
        }

        if (docked) c.Clip(0, -3, PeekParts, 24);
        if (step[3] == 2) c.Grid(Star, Inks, 0, lifted);
        else if (step[3] != 0) c.Grid(Spark, Inks, 1, 2 + lifted);
        if (step[4] == 2) c.Grid(Star, Inks, 16, 1 + lifted);
        else if (step[4] != 0) c.Grid(Spark, Inks, 17, 3 + lifted);
        c.Grid(Back, Inks, x, 10 + low + lifted);
        // A number needs the whole height.
        string[] front = low != 0 && !fast ? Squat : Face;
        int top = Parts - front.Length + lifted;
        c.Figure(f, x + p.Lean, sits, 0, top - sits);
        Flaps(false);
        c.Grid(front, Inks, x, top);
        Flaps(true);
        if (!fast) c.Grid(low != 0 ? HeartLow : Heart, f.Hue > 14 && f.Hue < 68 ? Red : Inks, x + 5, 14 + lifted + low);
        c.Clip();
        if (fast) c.Text(docked ? Bare(p.Speed) : p.Speed, p.Tick != 0 ? Inks['W'] : Inks['K'], x + 2, 14 + lifted);
        if (p.News != 0) c.Dot(docked ? 0 : 16, docked ? 0 : lifted);

        void Flaps(bool before)
        {
            if (left < InFront == before && x != 0) c.Grid(Left[left], Inks, FlapAt[left][0], FlapAt[left][1] + lifted + low);
            if (right < InFront == before) c.Grid(Right[right], Inks, x + 19 - FlapAt[right][0] - Right[right][0].Length, FlapAt[right][1] + lifted + low);
        }
    }
}
