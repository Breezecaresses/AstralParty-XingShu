using System;
using System.Collections.Generic;
using System.Linq;
using XingShuRuntime.CameraPort;

// The rules by which plates only get smaller when they crowd each other. Compiled together with
// CameraPort/PlateCrowd.cs.
internal static class PlateCrowdTests
{
    private const float Frame = 1f / 60f;
    private static int _checks;
    // The plate over a player. How large it is, is up to the player as well.
    private static float _tall = 92f;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    // Where somebody stands at the usual size of the map, from the middle of the screen.
    private struct One
    {
        internal float X, Y;
        internal bool Head;
    }

    private static One Monster(float x, float y) => new One { X = x, Y = y };
    private static One Player(float x, float y) => new One { X = x, Y = y, Head = true };

    private static void Step(PlateCrowd crowd, IEnumerable<One> all, float zoom, float monster = .35f, float head = .35f, float seconds = Frame)
    {
        crowd.Clear();
        foreach (One one in all)
        {
            float x = 960f + one.X * zoom, y = 540f + one.Y * zoom;
            if (one.Head) crowd.AddHead(x, y - 110f * zoom, 150f, _tall, 9f);
            else crowd.AddMonster(x, y, 272f, false, zoom);
        }
        crowd.Tick(PortMath.LabelSize(zoom, monster), PortMath.LabelSize(zoom, head), seconds);
    }

    private static PlateCrowd Rest(IEnumerable<One> all, float zoom, float monster = .35f, float head = .35f)
    {
        var crowd = new PlateCrowd();
        One[] group = all.ToArray();
        for (int i = 0; i < 180; i++) Step(crowd, group, zoom, monster, head);
        return crowd;
    }

    public static void Main()
    {
        Sizes();
        OnlyWhenCrowded();
        BothKinds();
        ComesBack();
        SomebodyWalksBy();
        AnyBoard();
        Console.WriteLine("PASS: " + _checks + " plate crowd checks");
    }

    private static void Sizes()
    {
        foreach (float least in new[] { .35f, .6f, .8f, 1f })
        for (float zoom = .35f; zoom <= 1f; zoom += .05f)
        {
            float low = PortMath.LabelSize(zoom, least), before = 1f;
            Check(PortMath.LabelSize(zoom, least, 1f) == low, "as small as without the option");
            Check(PortMath.LabelSize(zoom, least, 0f) == 1f, "the full size");
            for (float share = 0f; share < 1f; share += .125f)
            {
                float size = PortMath.LabelSize(zoom, least, share);
                Check(size >= low - .0001f && size <= before, "never smaller than without the option");
                before = size;
            }
        }
    }

    private static void OnlyWhenCrowded()
    {
        foreach (float zoom in new[] { .35f, .5f, .7f })
        {
            Check(Rest(new One[0], zoom).Share == 0f, "nobody");
            Check(Rest(new[] { Monster(0f, 0f) }, zoom).Share == 0f, "one alone");
            Check(Rest(new[] { Monster(-700f, 0f), Monster(700f, 0f), Player(0f, 0f) }, zoom).Share == 0f, "far from each other");
            Check(Rest(new[] { Monster(0f, 0f), Monster(20f, 0f) }, zoom).Share == 0f, "two on a tile");
            float three = Rest(new[] { Monster(0f, 0f), Monster(20f, 0f), Monster(40f, 0f) }, zoom).Share;
            float five = Rest(Enumerable.Range(0, 5).Select(i => Monster(20f * i, 0f)), zoom).Share;
            Check(three > 0f && five >= three && five == 1f, $"three and five on a tile: {three}, {five} at {zoom}");
        }
    }

    private static void BothKinds()
    {
        One[] players = Enumerable.Range(0, 4).Select(i => Player(-600f + 10f * i, 300f)).ToArray(), alone = { Monster(700f, -300f) };
        Check(Rest(players.Concat(alone), .5f).Share > 0f, "four players on a tile");
        Check(Rest(players.Concat(alone), .5f, .35f, 1f).Share == 0f, "which is nothing to the monsters if the players keep their size");
        One[] three = Enumerable.Range(0, 3).Select(i => Player(10f * i, 0f)).Concat(new[] { Monster(110f, 40f), Monster(100f, 50f) }).ToArray();
        Check(Rest(three, .5f, .35f, 1f).Share > 0f, "but they are in the way all the same");
        Check(Rest(Enumerable.Range(0, 6).Select(i => Monster(9f * i, 0f)), .5f, 1f, 1f).Share == 0f, "nothing gets smaller that must not");
    }

    private static void ComesBack()
    {
        One[] crowded = Enumerable.Range(0, 6).Select(i => Monster(15f * i, 0f)).ToArray(), alone = { Monster(0f, 0f) };
        PlateCrowd crowd = Rest(crowded, .4f);
        Check(crowd.Share == 1f, "crowded");
        float last = 1f;
        for (int i = 0; i < 200; i++)
        {
            Step(crowd, alone, .4f);
            Check(crowd.Share == 1f, "not at once");
        }
        for (int i = 0; i < 300; i++)
        {
            Step(crowd, alone, .4f);
            Check(crowd.Share <= last && last - crowd.Share < .1f, "not all of it in one frame, and never back and forth");
            last = crowd.Share;
        }
        Check(last == 0f, "at its full size again");
        // Two on a tile are no crowd, neither before nor after there have been more of them.
        foreach (float least in new[] { .35f, .6f, .8f })
        foreach (float zoom in new[] { .35f, .5f, .7f })
        foreach (float tall in new[] { 60f, 92f, 140f, 180f })
        foreach (bool head in new[] { false, true })
        {
            _tall = tall;
            One[] many = Enumerable.Range(0, 4).Select(i => new One { X = 5f * i, Head = head }).ToArray(), two = many.Take(2).ToArray();
            Check(Rest(two, zoom, least, least).Share == 0f, $"two of them, {head}, {tall}");
            crowd = Rest(many, zoom, least, least);
            Check(crowd.Share > 0f, $"four of them, {head}, {tall}");
            for (int i = 0; i < 600; i++) Step(crowd, two, zoom, least, least);
            Check(crowd.Share == 0f, $"two of them again, {head}, {tall}, {zoom}, {least}: {crowd.Share}");
        }
        _tall = 92f;
        // The map as the game has it. That is long enough to start anew.
        crowd = Rest(crowded, .4f);
        for (int i = 0; i < 400; i++) Step(crowd, new One[0], 1f);
        Check(crowd.Share == 0f, "nothing is left of it");
        crowd = Rest(crowded, .4f);
        crowd.Forget();
        Check(crowd.Share == 0f, "forgotten with the match");
        Step(crowd, crowded, .4f, .35f, .35f, 0f);
        Check(crowd.Share == 0f, "nothing happens while no time passes");
    }

    // How often the size turns round.
    private static int Turns(PlateCrowd crowd, Func<int, One[]> scene, int frames, float zoom)
    {
        int turns = 0, way = 0;
        float last = crowd.Share;
        for (int i = 0; i < frames; i++)
        {
            Step(crowd, scene(i), zoom);
            int now = Math.Sign(crowd.Share - last);
            Check(Math.Abs(crowd.Share - last) < .11f, "no jumps");
            if (now != 0 && way != 0 && now != way) turns++;
            if (now != 0) way = now;
            last = crowd.Share;
        }
        return turns;
    }

    private static void SomebodyWalksBy()
    {
        foreach (float zoom in new[] { .35f, .5f, .7f })
        {
            One[] still = { Monster(0f, 0f), Monster(30f, 10f), Monster(420f, 60f), Monster(-500f, -200f) };
            int turns = Turns(new PlateCrowd(), i => still.Concat(new[] { Monster(-1200f + 2f * i, 20f) }).ToArray(), 1200, zoom);
            Check(turns <= 4, $"at most smaller and larger again for each group it passes: {turns} at {zoom}");
            // Trembling a little, as monsters do that stand still.
            var random = new Random(3);
            for (int round = 0; round < 40; round++)
            {
                One[] group = Enumerable.Range(0, 3 + round % 6).Select(i => Monster(random.Next(-300, 300), random.Next(-200, 200))).ToArray();
                PlateCrowd crowd = Rest(group, zoom);
                turns = Turns(crowd, i => group.Select(one => Monster(one.X + 4f * (float)Math.Sin(i * .2f), one.Y + 3f * (float)Math.Cos(i * .13f))).ToArray(), 900, zoom);
                Check(turns <= 1, $"it comes to rest: {turns} at {zoom}, {round}");
            }
        }
    }

    private static void AnyBoard()
    {
        var random = new Random(5);
        for (int round = 0; round < 400; round++)
        {
            float zoom = .35f + .6f * (float)random.NextDouble(), least = .35f + .65f * (float)random.NextDouble(), head = .35f + .65f * (float)random.NextDouble();
            One[] all = Enumerable.Range(0, random.Next(14)).Select(i => new One { X = random.Next(-900, 900), Y = random.Next(-500, 500), Head = i < 4 }).ToArray();
            PlateCrowd crowd = Rest(all, zoom, least, head);
            for (int i = 0; i < 1200; i++) Step(crowd, all, zoom, least, head);
            float share = crowd.Share;
            Check(share >= 0f && share <= 1f, "between both sizes");
            for (int i = 0; i < 400; i++)
            {
                Step(crowd, all, zoom, least, head);
                Check(crowd.Share == share, "at rest while nobody moves, " + round);
            }
        }
    }
}
