namespace XingShuRuntime.UI.Ball;

/// <summary>A rubber duck. It stretches its neck and quacks when it is opened, and kicks its feet when it is carried.</summary>
internal sealed class BallDuck : BallLook
{
    private static readonly BallInks Inks = new BallInks("K0E0B15 WFFFFFF HFFF3AE YFFDB4D yFFBE2B oE8901C b9A4A0E RFF8B3D rDB4F1B pB01858 qFF9EB0");

    private static readonly string[] Head = { "...KKKK..", "..KWHYYK.", ".KHYYKYYK", ".KYYYKYYK", "KRRRYYYyK", "KrrrYqYyK", ".KKKYYyoK" };
    private static readonly string[] Wink = { "...KKKK..", "..KWHYYK.", ".KHYYYYYK", ".KYYKKKYK", "KRRRYYYyK", "KrrrYqYyK", ".KKKYYyoK" };
    private static readonly string[] Quack = { "...KKKK..", "..KWHYYK.", ".KHYYKYYK", "KRRYKYKYK", "KrRRYYYyK", ".KppYqYyK", "KRRRYYyoK", ".KKKYYyoK" };
    private const string Neck = "..KYYYyoK";

    private static readonly string[] Body =
    {
        "...................KK", "..KYYYyobbbbbbbbbbKYK", ".KHYYYYYHHHHHHHHHYYYK", "KHYYYYYYYYYYYYYYYYYyK", "KHYYYYYYYYYYYYYYYYYyK",
        "KYYYYYYYYYYYYYYYYYyyK", "KYYYYYYYYYYYYYYYYYyoK", "KyyyYYYYYYYYYYYyyyyoK", ".KoyyyyyyyyyyyyyyooK.", "..KKKKKKKKKKKKKKKKK..",
    };
    private static readonly string[] Flat = { Body[0], Body[1], Body[2], Body[3], Body[4], Body[6], Body[7], Body[8], Body[9] };

    private static readonly string[] Wing = { ".oooooooo.", "oHHYYYYYyo", "oYYYYYyyo.", ".oYyyyoo..", "..oooo...." };
    private static readonly string[] WingHalf = { "....KKK", "..KKHHK", ".KHYYYK", "KHYYYoK", "KYYYoK.", ".KKKK.." };
    private static readonly string[] WingUp = { "...KK.", "..KHHK", ".KHYYK", ".KYYYK", ".KYYK.", "KHYYYK", "KYYYoK", "KYYoK.", ".KKK.." };
    private static readonly string[] Foot = { "..KRK", "..KRK", "KRRrK", ".KKKK" };

    private static readonly string[] Peek =
    {
        "...KKKKKKKKK", "..KWHHYYYYYY", ".KHYYYKYYYYY", ".KHYYYKYYYYY", "KKKYYYYYYYYY", "KRRRRYYYYYYy", "KRRRRRYqqYYy", "KrrrrYYYYYyo", ".KKKKYYYYyyo", "...KKKKKKKKK",
    };
    private static readonly string[] PeekWink =
    {
        Peek[0], Peek[1], ".KHYYYYYYYYY", ".KHYYKKKYYYY", Peek[4], Peek[5], Peek[6], Peek[7], Peek[8], Peek[9],
    };
    private static readonly string[] PeekSpeed =
    {
        "KK..........", "KYKbbbbbbbbb", "KYYHHHHHHHHH", "KHYYYYYYYYYY", "KHYYYYYYYYYY", "KYYYYYYYYYYY", "KyYYYYYYYYYY", "KyyYYYYYYYYY", ".Koyyyyyyyyy", "..KKKKKKKKKK",
    };

    // While opening: it ducks, stretches its neck, quacks, closes the beak and quacks again.
    // The row of the head, how long the neck is, whether the beak is open, the row of the figure, and the wing.
    private static readonly int[][] Steps =
    {
        new[] { 5, 0, 0, 1, 0 }, new[] { 7, 0, 0, 2, 0 }, new[] { 3, 2, 0, 1, 1 }, new[] { 1, 4, 0, -1, 2 }, new[] { 2, 2, 1, 0, 2 }, new[] { 2, 3, 0, 0, 1 }, new[] { 2, 2, 1, 0, 2 },
    };

    internal BallDuck() : base("duck", "小黄鸭")
    {
        Opening = new[] { 1, 2, 3, 4, 5, 6 };
        Closing = new[] { 2, 1, 0 };
        Hopping = new[] { 1, 2 };
        Idling = new[] { 1, 0, 1, 0, 0, 2, 0, 2 };
    }

    internal override int Shift(bool fast) => 5;

    internal override void Draw(BallCells c, BallFigure f, BallPose p)
    {
        bool fast = !string.IsNullOrEmpty(p.Speed);
        int number = p.Tick != 0 ? Inks['W'] : Inks['K'];
        if (p.Dock != 0)
        {
            int down = Down[p.Hide];
            c.Clip(0, -3, PeekParts, 24);
            if (fast)
            {
                c.Figure(f, 0, down + 1, 0, 12 - down);
                c.Grid(PeekSpeed, Inks, 0, 11);
                c.Text(Bare(p.Speed), number, 2, 14);
            }
            else
            {
                c.Figure(f, 0, down, 0, 13 - down);
                c.Grid(p.Idle == 1 ? PeekWink : Peek, Inks, 0, 11);
            }
            c.Clip();
            if (p.News != 0) c.Dot(0, 0);
            return;
        }

        int[] step = Steps[p.Open];
        bool flat = p.Press != 0 || p.Land == 1 || p.Hop == 1 || p.Open == 1;
        int up = p.Land == 2 || p.Hop == 2 || p.Carry != 0 ? -1 : 0, low = p.Open >= 3 && !fast ? 1 : 0;
        if (p.Carry != 0)
        {
            c.Grid(Foot, Inks, 5, p.Carry == 1 ? 20 : 19);
            c.Grid(Foot, Inks, 12, p.Carry == 1 ? 19 : 20);
        }
        int body = 11 + up, squash = flat && p.Open != 1 ? 1 : 0;
        int sits = step[3] + up * 2 + squash + Down[p.Hide];
        if (p.Hide < 3)
        {
            // Leaning back, only its hair is seen beyond the tail.
            c.Clip(-3, -3, 24, p.Lean > 0 ? 8 : body + 3);
            c.Figure(f, 5 + p.Lean, sits);
            if (p.Lean > 0)
            {
                c.Clip(-3, 8, Parts, body + 3);
                c.Figure(f, 5 + p.Lean, sits);
            }
            c.Clip();
        }

        bool lower = flat || low != 0;
        c.Grid(lower ? Flat : Body, Inks, 0, body + (lower ? 1 : 0));
        int head = step[0] + up + squash;
        string[] face = step[2] != 0 ? Quack : p.Idle == 1 ? Wink : Head;
        for (int i = 0; i <= step[1]; i++) c.Row(Neck, Inks, 0, head + face.Length + i);
        c.Grid(face, Inks, p.Lean > 0 ? 0 : p.Lean, head);

        int wing = p.Carry != 0 ? p.Carry : step[4];
        if (wing == 2) c.Grid(WingUp, Inks, 15, 4 + low + up);
        else if (wing == 1) c.Grid(WingHalf, Inks, 14, 8 + low + up);
        if (fast) c.Text(p.Speed, number, 5, 14 + up);
        else if (wing == 0) c.Grid(Wing, Inks, 8, 14 + (lower ? 1 : 0) + up - (p.Idle == 2 ? 1 : 0));
        if (p.News != 0) c.Dot(16, 0);
    }
}
