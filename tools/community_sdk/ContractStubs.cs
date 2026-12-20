// Offline contract fixtures only. Do not ship this assembly with a plugin.
using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Smoke")]

namespace UnityEngine
{
    public class Component { }
    public sealed class GameObject { }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }
        public static Color white => new Color(1f, 1f, 1f);
    }

    public static class Debug
    {
        // The real event bus catches listener exceptions and reports them through LogWarning.
        internal static int EventErrors { get; private set; }

        public static void LogWarning(object message)
        {
            string text = Convert.ToString(message) ?? "";
            if (text.StartsWith("[XingShu Engine] Event handler error (", StringComparison.Ordinal))
                EventErrors++;
            Console.Error.WriteLine(text);
        }
    }
}

namespace GameLogic
{
    public class BattlePlayerData { }
}
