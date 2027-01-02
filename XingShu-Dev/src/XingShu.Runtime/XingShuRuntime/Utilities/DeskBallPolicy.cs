#if !XINGSHU_ANDROID_PREVIEW
using System;
using System.Collections.Generic;
using System.Text;

namespace XingShuRuntime.Utilities;

internal struct DeskSwitch
{
    internal string Id, Name;
    internal bool On;
}

/// <summary>What the launcher has to know of the ball in the game, at one look.</summary>
internal struct DeskBallSight
{
    // It could be drawn, it can be seen, and the player has hidden it with the key.
    internal bool Ready, Shown, Hidden;
    // Something waits for the player, who is in another window.
    internal bool Turn;
    internal string Speed, Look;
    // What was chosen, 0 for the character that is played most, and who that is.
    internal int Figure, Usual;
    internal float Size, Alpha;
    // In shares of the screen, from its upper left corner.
    internal float X, Y, W, H;
    // Null while they are not known.
    internal List<DeskSwitch> Quick;
    // Who sits in it, and its cells: 0xRRGGBB, -1 where it is empty. Null while the game loads the picture.
    internal int Sits;
    internal int[] Ink;
}

/// <summary>Decides when the launcher is told again, and puts it into words (BALL_STATE).</summary>
internal sealed class DeskBallNews
{
    // A smaller step is not worth a message, in shares of the screen.
    internal const float Moved = .005f;
    private const float Same = .001f;
    private const string NoCell = "......";

    private readonly string[] _forbidden;
    private bool _told;
    private DeskBallSight _last;
    private int[] _ink;
    private int _sits;

    /// <summary>forbidden: words that the launcher takes for a password. It throws away every message with one of them.</summary>
    internal DeskBallNews(string[] forbidden)
    {
        _forbidden = forbidden ?? new string[0];
    }

    /// <summary>Somebody else listens, or the message has not gone out: the next one has all in it.</summary>
    internal void Forget()
    {
        _told = false;
        _ink = null;
    }

    /// <summary>The message, or null when there is nothing new. The cells are only in it when they are not known yet.</summary>
    internal Dictionary<string, object> Tell(DeskBallSight now, bool anyway)
    {
        now.Speed ??= "";
        now.Look ??= "";
        now.Size = Number(now.Size);
        now.Alpha = Number(now.Alpha);
        now.X = Number(now.X);
        now.Y = Number(now.Y);
        now.W = Number(now.W);
        now.H = Number(now.H);
        bool cells = now.Ink != null && now.Ink.Length > 0 && (_ink == null || _sits != now.Sits || !ReferenceEquals(_ink, now.Ink));
        if (_told && !anyway && !cells && !Changed(now)) return null;
        _told = true;
        _last = now;

        var said = new Dictionary<string, object>
        {
            ["ready"] = now.Ready, ["shown"] = now.Shown, ["hidden"] = now.Hidden, ["turn"] = now.Turn, ["speed"] = now.Speed, ["look"] = now.Look,
            ["figure"] = now.Figure, ["usual"] = now.Usual, ["size"] = now.Size, ["alpha"] = now.Alpha,
            ["x"] = now.X, ["y"] = now.Y, ["w"] = now.W, ["h"] = now.H,
        };
        if (now.Quick != null)
        {
            var quick = new List<object>();
            foreach (DeskSwitch one in now.Quick)
                // The names of plugins are in here as well.
                if (!Forbidden(one.Id) && !Forbidden(one.Name))
                    quick.Add(new Dictionary<string, object> { ["id"] = one.Id ?? "", ["name"] = one.Name ?? "", ["on"] = one.On });
            said["quick"] = quick;
        }
        if (cells)
        {
            _ink = now.Ink;
            _sits = now.Sits;
            said["cells"] = new Dictionary<string, object> { ["id"] = now.Sits, ["cells"] = Cells(now.Ink) };
        }
        return said;
    }

    private bool Changed(DeskBallSight now) =>
        now.Ready != _last.Ready || now.Shown != _last.Shown || now.Hidden != _last.Hidden || now.Turn != _last.Turn ||
        now.Speed != _last.Speed || now.Look != _last.Look || now.Figure != _last.Figure || now.Usual != _last.Usual ||
        Apart(now.Size, _last.Size, Same) || Apart(now.Alpha, _last.Alpha, Same) ||
        Apart(now.X, _last.X, Moved) || Apart(now.Y, _last.Y, Moved) || Apart(now.W, _last.W, Moved) || Apart(now.H, _last.H, Moved) ||
        !SameSwitches(now.Quick, _last.Quick);

    private static bool Apart(float a, float b, float by) => Math.Abs(a - b) > by;

    private static bool SameSwitches(List<DeskSwitch> a, List<DeskSwitch> b)
    {
        if (a == null || b == null) return a == b;
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Id != b[i].Id || a[i].Name != b[i].Name || a[i].On != b[i].On) return false;
        return true;
    }

    private bool Forbidden(string text)
    {
        foreach (string word in _forbidden)
            if (text != null && text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    // There is no word for the others in a message.
    private static float Number(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;

    internal static string Cells(int[] ink)
    {
        var all = new StringBuilder(ink.Length * NoCell.Length);
        foreach (int color in ink) all.Append(color < 0 ? NoCell : (color & 0xFFFFFF).ToString("X6"));
        return all.ToString();
    }
}

/// <summary>What the launcher asks for (BALL_COMMAND), several things at once if need be. Whatever does not make sense is left out.</summary>
internal sealed class DeskBallOrder
{
    internal bool? Shown;
    internal string Look;
    internal int? Figure;
    internal readonly List<KeyValuePair<string, bool>> Switches = new List<KeyValuePair<string, bool>>();
    // All of it once more.
    internal bool Tell;

    /// <summary>looks and figures: whether there is one by that name or number. Figure 0 is always there.</summary>
    internal static DeskBallOrder Read(object payload, Func<string, bool> looks, Func<int, bool> figures)
    {
        var order = new DeskBallOrder();
        if (!(payload is Dictionary<string, object> said)) return order;
        if (said.TryGetValue("shown", out object shown) && shown is bool seen) order.Shown = seen;
        if (said.TryGetValue("look", out object look) && look is string id && looks(id)) order.Look = id;
        if (said.TryGetValue("figure", out object figure) && figure is long number && number >= 0 && number <= int.MaxValue
            && (number == 0 || figures((int)number))) order.Figure = (int)number;
        if (said.TryGetValue("switches", out object switches) && switches is Dictionary<string, object> each)
            foreach (KeyValuePair<string, object> one in each)
                if (one.Value is bool on && !string.IsNullOrEmpty(one.Key)) order.Switches.Add(new KeyValuePair<string, bool>(one.Key, on));
        order.Tell = said.TryGetValue("tell", out object tell) && tell is bool again && again;
        return order;
    }
}

/// <summary>Brings the ball back by itself, or there could be none at all.</summary>
internal sealed class DeskBallReturn
{
    // How long the player can be in the game without the launcher saying anything.
    internal const double Patience = 3;

    private double _since = -1;

    internal bool Due(bool away, bool linked, bool focused, double now)
    {
        if (away && !linked) return true;
        if (!away || !focused)
        {
            _since = -1;
            return false;
        }
        if (_since < 0 || now < _since) _since = now;
        return now - _since >= Patience;
    }
}
#endif
