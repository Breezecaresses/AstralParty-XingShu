using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XingShuRuntime.Utilities;

/// <summary>
/// What the launcher and the game tell each other about the speed-up, in a small text file in the folder of the game.
/// Whoever writes it says so in the first line. Pure text, so both sides can be tested.
/// </summary>
internal sealed class SpeedLink
{
    internal const string FileName = "xingshu/game-speed.ini";
    private const string Launcher = "launcher", Game = "game";
    internal static readonly string[] KeyNames = { "toggle", "faster", "slower", "hold" };

    /// <summary>Lines that were missing or made no sense stay null, and nothing is changed for them.</summary>
    internal bool FromLauncher;
    internal bool? On, System;
    internal float? Speed, Step;

    /// <summary>In the order of KeyNames, as "Ctrl+Shift+Alt+Key". Empty: no key. Null: not said.</summary>
    internal readonly string[] Keys = new string[KeyNames.Length];

    internal static SpeedLink Read(string text)
    {
        var link = new SpeedLink();
        foreach (string raw in (text ?? "").TrimStart('\uFEFF').Split('\n'))
        {
            int at = raw.IndexOf('=');
            if (at < 0) continue;
            string name = raw.Substring(0, at).Trim(), value = raw.Substring(at + 1).Trim();
            switch (name)
            {
                case "from": link.FromLauncher = value == Launcher; break;
                case "on": if (value == "0" || value == "1") link.On = value == "1"; break;
                case "engine": if (value == "game" || value == "system") link.System = value == "system"; break;
                case "speed":
                    if (float.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float speed) && speed > 0f && speed <= SpeedRules.Most) link.Speed = speed;
                    break;
                case "step":
                    if (float.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float step) && step >= SpeedRules.StepLeast && step <= SpeedRules.StepMost) link.Step = step;
                    break;
                default:
                    int key = Array.IndexOf(KeyNames, name);
                    if (key >= 0) link.Keys[key] = value;
                    break;
            }
        }
        return link;
    }

    internal string Write()
    {
        var text = new StringBuilder();
        void Line(string name, string value) => text.Append(name).Append('=').Append(value).Append('\n');
        Line("from", FromLauncher ? Launcher : Game);
        Line("on", On == true ? "1" : "0");
        Line("engine", System == true ? "system" : "game");
        Line("speed", (Speed ?? SpeedRules.Usual).ToString("0.00", CultureInfo.InvariantCulture));
        Line("step", (Step ?? SpeedRules.StepSize).ToString("0.00", CultureInfo.InvariantCulture));
        for (int i = 0; i < KeyNames.Length; i++) Line(KeyNames[i], Keys[i] ?? "");
        return text.ToString();
    }

    /// <summary>Takes "Ctrl+Alt+F5" apart. False when it is none of the names that are used here.</summary>
    internal static bool Split(string binding, out string key, out List<string> modifiers)
    {
        modifiers = new List<string>();
        string[] parts = (binding ?? "").Split('+');
        key = parts[parts.Length - 1];
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (parts[i] != "Ctrl" && parts[i] != "Shift" && parts[i] != "Alt" || modifiers.Contains(parts[i])) return false;
            modifiers.Add(parts[i]);
        }
        return key.Length > 0 || parts.Length == 1;
    }
}
