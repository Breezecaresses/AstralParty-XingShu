using System;

namespace XingShuRuntime.UI.Ball;

/// <summary>How the ball stands at one moment. All of them are steps of a movement and 0 when there is none.</summary>
internal struct BallPose
{
    // Opening: where in the movement it is. The last step of Opening is how it stays while something is open.
    internal int Open;
    // 1 while it is held down.
    internal int Press;
    // A hello to the mouse, and a small thing it does now and then by itself.
    internal int Hop, Idle;
    // While it is carried: 1 and 2 in turn, and the upper part stays behind by a cell, 1 to the right and -1 to the left.
    internal int Carry, Lean;
    // Put down: 1 pressed flat, 2 up again.
    internal int Land;
    // Another figure takes its place: 1 to 3 is it going down behind what it sits in. At 3 nothing is seen of it.
    internal int Hide;
    // 1 while the number of the speed lights up.
    internal int Tick;
    // 1 when only its left part looks out from the edge of the screen.
    internal int Dock;
    // 1 with the dot of a new version.
    internal int News;
    // "1.5x", or nothing at the usual speed.
    internal string Speed;
    internal bool Mirror;

    internal bool Same(BallPose other) =>
        Open == other.Open && Press == other.Press && Hop == other.Hop && Idle == other.Idle && Carry == other.Carry && Lean == other.Lean &&
        Land == other.Land && Hide == other.Hide && Tick == other.Tick && Dock == other.Dock && News == other.News && Mirror == other.Mirror &&
        string.Equals(Speed ?? "", other.Speed ?? "", StringComparison.Ordinal);
}

/// <summary>What the figure sits in. Each one draws itself on a sheet of cells for whatever pose is asked of it.</summary>
internal abstract class BallLook
{
    internal readonly string Id, Name;
    internal readonly int Side, Margin;

    // The steps of its movements, and how long each step stays, in milliseconds.
    internal int[] Opening, Closing, Hopping, Idling;
    internal int OpenStep = 65, CloseStep = 65, HopStep = 75, IdleStep = 110;

    // Of all looks: how many of 21 parts are seen when it rests at the edge.
    internal const int Parts = 21, PeekParts = 11;

    protected BallLook(string id, string name, int side = Parts, int margin = 3)
    {
        Id = id;
        Name = name;
        Side = side;
        Margin = margin;
    }

    internal int Opened => Opening[Opening.Length - 1];

    // How many parts further to the left the figure is when it looks in from the edge. Coming out from there it goes on from
    // where it was seen.
    internal virtual int Shift(bool fast) => 0;

    internal abstract void Draw(BallCells cells, BallFigure figure, BallPose pose);

    internal BallCells Sheet() => new BallCells(Side, Margin);

    internal void Paint(BallCells cells, BallFigure figure, BallPose pose)
    {
        cells.Clear();
        cells.Mirror = pose.Mirror;
        // It leans on the screen, whichever way it looks.
        if (pose.Mirror) pose.Lean = -pose.Lean;
        Draw(cells, figure, pose);
    }

    // The colours most of them have in common.
    protected const string Common = "K0E0B15 WFFFFFF wD9D4E8 YFFC83D yE09A1C HFFE9A0 PF0307F pB01858 D2C273B d454059";

    // How far the figure is down, by Hide.
    protected static readonly int[] Down = { 0, 4, 8, 13 };

    protected static string Bare(string speed) => speed.Replace("x", "");

    protected static string[] Turned(string[] rows)
    {
        var turned = new string[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            char[] row = rows[i].ToCharArray();
            Array.Reverse(row);
            turned[i] = new string(row);
        }
        return turned;
    }

    // ── All of them ──

    private static BallLook[] _all;

    internal static BallLook[] All => _all ??= new BallLook[]
    {
        new BallDuck(), new BallUfo(), new BallCarton(), new BallMug(), new BallSign(), new BallPatch(), new BallTile(), new BallHandheld(),
    };

    internal static BallLook Find(string id)
    {
        foreach (BallLook look in All)
            if (look.Id == id) return look;
        return All[0];
    }
}
