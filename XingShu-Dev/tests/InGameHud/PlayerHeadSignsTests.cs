using System;
using System.Collections.Generic;
using Core;
using UnityEngine;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PlayerHeadSigns.cs and Engine/MonsterBadgeModel.cs.
// The types of the game and of the engine are stand-ins at the end of this file.
// The camera looks down on the board like that of the game.
internal static class PlayerHeadSignsTests
{
    private const float Margin = 5f, Reach = 69f;
    private static readonly Vector3 Root = new Vector3(2.5f, 2f, -2.5f);
    // From the feet to both sides and upwards, on a screen of 1080 lines. Calculated apart
    // from this, from where the pictures are in the files of the game.
    private static readonly (string Name, bool Thought, float Left, float Right, float Top, float Bottom)[] Known =
    {
        ("ShouBenglei", false, -37.1f, 37.1f, 203.1f, 111.4f), ("Event_30208_Buff", false, -30.3f, 71.2f, 324.4f, 222.3f),
        ("Buff_1071_Lock", false, -57.9f, 57.9f, 303.1f, 206.9f), ("Skill_lanhaiqing", false, -36.2f, 36.7f, 367.3f, 301.1f),
        ("Lockin_loop", false, -59.6f, 77.6f, 268.5f, 162.3f), ("301_Buff", false, -112.4f, 20.1f, 255.5f, 193.4f),
        ("Buff_114_Lock", false, -9f, 62.6f, 255.4f, 183.8f), ("Buff_123_02", false, -107.1f, -36f, 295.2f, 187.1f),
        ("Thinking", true, -64.8f, 73.5f, 254.1f, 187f)
    };
    private static readonly Camera Camera = new Camera();
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    public static void Main()
    {
        WhereTheyAre();
        WhatDoesNotCount();
        MoreThanOne();
        Console.WriteLine("PASS: " + _checks + " player head sign checks");
    }

    private static Transform Effect(string name, float scale = 1f) => new Transform
    {
        position = Root, lossyScale = new Vector3(scale, scale, scale), Part = new Effect { effectPoolKey = name }
    };

    private static Transform All(params Transform[] children)
    {
        var effects = new Transform { position = Root };
        effects.Children.AddRange(children);
        return effects;
    }

    private static PlateBox Find(Transform effects, out PlateBox thought, float away = 0f)
    {
        PlayerHeadSigns.Find(effects, Camera, Camera.WorldToScreenPoint(Root).x + away, Reach, Margin, out PlateBox sign, out thought);
        return sign;
    }

    private static bool Is(PlateBox box, float left, float right, float top, float bottom)
    {
        Vector3 feet = Camera.WorldToScreenPoint(Root);
        float ground = Screen.height - feet.y;
        return Math.Abs(box.X - feet.x - left + Margin) < .2f && Math.Abs(box.Right - feet.x - right - Margin) < .2f &&
            Math.Abs(ground - box.Y - top - Margin) < .2f && Math.Abs(ground - box.Bottom - bottom + Margin) < .2f;
    }

    private static void WhereTheyAre()
    {
        foreach (var known in Known)
        {
            foreach (int height in new[] { 720, 1080, 1440, 2160 })
            {
                Screen.height = height;
                float size = height / 1080f;
                PlateBox sign = Find(All(Effect(known.Name)), out PlateBox thought);
                Check(Is(known.Thought ? thought : sign, known.Left * size, known.Right * size, known.Top * size, known.Bottom * size),
                    $"{known.Name} on {height} lines");
                Check((known.Thought ? sign : thought).W == 0f, known.Name + " is only one of both");
            }
            Screen.height = 1080;
        }
        // Some characters grow, and what they carry with them.
        Check(Is(Find(All(Effect("ShouBenglei", 2f)), out _), -85.4f, 85.4f, 467.1f, 256.2f), "a bomb twice as large");
        Check(Is(Find(All(Effect("301_Buff", 2f)), out _), -242.1f, 43.4f, 550.5f, 416.7f), "a letter twice as large");
        // Closer to the board everything is larger.
        PlateBox before = Find(All(Effect("Lockin_loop")), out _);
        Camera.Back = 60f;
        PlateBox close = Find(All(Effect("Lockin_loop")), out _);
        Check(close.W > 1.5f * before.W && close.H > 1.5f * before.H, "the camera comes closer");
        Camera.Back = 0f;
    }

    private static void WhatDoesNotCount()
    {
        void Nothing(Transform effects, string name, float away = 0f) =>
            Check(Find(effects, out PlateBox thought, away).W == 0f && thought.W == 0f && thought.H == 0f, "nothing: " + name);
        Nothing(null, "no effects at all");
        Nothing(All(), "none right now");
        Nothing(All(Effect("Buff_1021_ExActive")), "one that is nowhere near the head");
        Nothing(All(new Transform { position = Root }), "something else");
        // The game keeps an effect it has put away for the next time, without a name.
        Nothing(All(Effect(null)), "one that is put away");
        var hidden = Effect("ShouBenglei");
        hidden.gameObject.activeInHierarchy = false;
        Nothing(All(hidden), "a hidden one");
        // The bubble stays there all the time, shrunk to nothing.
        Nothing(All(Effect("Thinking", 0f)), "nobody is thinking");
        // Those of a defeated character.
        var far = Effect("ShouBenglei");
        far.position = new Vector3(10000f, 10000f, 10000f);
        Nothing(All(far), "behind the camera");
        var flat = Effect("ShouBenglei");
        flat.position = new Vector3(65f, 104.5f - 22f, -65f);
        Nothing(All(flat), "right in the camera");
        foreach (float side in new[] { -1f, 1f })
        {
            Check(Find(All(Effect("ShouBenglei")), out _, side * 109f).W > 0f, "behind the edge of the plate");
            Nothing(All(Effect("ShouBenglei")), "beside the plate", side * 114f);
            // It hangs closer to the camera than the head. Towards the side of the screen it
            // is seen next to its owner, but the plate is wide enough to hide it there.
            var bomb = Effect("ShouBenglei");
            bomb.position = Root + new Vector3(side * 38f, 0f, side * 38f);
            float x = Camera.WorldToScreenPoint(bomb.position).x;
            PlateBox seen = Find(All(bomb), out _, x - Camera.WorldToScreenPoint(Root).x);
            Check(Math.Abs(x - 960f) > 450f && Math.Abs(x - 960f) < 550f, "far from the middle of the screen");
            Check(seen.W > 0f && (side < 0f ? seen.Right < x : seen.X > x), "a bomb next to the head");
        }
    }

    private static void MoreThanOne()
    {
        var second = Effect("ShouBenglei");
        second.position = Root + new Vector3(0f, 6f, 0f);
        PlateBox one = Find(All(Effect("ShouBenglei")), out _), other = Find(All(second), out _), both = Find(All(Effect("ShouBenglei"), second), out _);
        Check(both.Y == other.Y && both.Bottom == one.Bottom && other.Y < one.Y - 20f, "two bombs, one on the other");
        Check(both.X == Math.Min(one.X, other.X) && both.Right == Math.Max(one.Right, other.Right), "as wide as the wider one");
        // Everything at once, and what does not count in between.
        PlateBox sign = Find(All(Effect("Thinking"), Effect(null), Effect("ShouBenglei"), Effect("other"), Effect("Buff_1071_Lock")), out PlateBox thought);
        Check(Is(sign, -57.9f, 57.9f, 303.1f, 111.4f), "a bomb and the attention of somebody");
        Check(Is(thought, -64.8f, 73.5f, 254.1f, 187f), "and a thought apart from them");
    }
}

namespace Core
{
    internal sealed class Effect
    {
        internal string effectPoolKey;
    }
}

namespace UnityEngine
{
    internal struct Vector3
    {
        internal float x, y, z;
        internal Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator *(Vector3 a, float by) => new Vector3(a.x * by, a.y * by, a.z * by);
        internal double Along(Vector3 b) => (double)x * b.x + (double)y * b.y + (double)z * b.z;
    }

    internal static class Screen
    {
        internal static int height = 1080;
    }

    internal sealed class GameObject
    {
        internal bool activeInHierarchy = true;
    }

    // Nothing the game puts there is turned, so neither are these.
    internal sealed class Transform
    {
        internal readonly List<Transform> Children = new List<Transform>();
        internal readonly GameObject gameObject = new GameObject();
        internal Vector3 position, lossyScale = new Vector3(1f, 1f, 1f), right, up;
        internal object Part;
        internal int childCount => Children.Count;
        internal Transform GetChild(int i) => Children[i];
        internal T GetComponent<T>() where T : class => Part as T;
        internal Vector3 TransformPoint(Vector3 at) => new Vector3(
            position.x + at.x * lossyScale.x, position.y + at.y * lossyScale.y, position.z + at.z * lossyScale.z);
    }

    // That of the board: 45 degrees from top to bottom, looking down from one corner.
    internal sealed class Camera
    {
        private const float Half = .70710678f;
        private static readonly Vector3 Forward = new Vector3(-.5f, -Half, .5f);
        internal readonly Transform transform = new Transform { right = new Vector3(Half, 0f, Half), up = new Vector3(-.5f, Half, .5f) };
        internal readonly float nearClipPlane = .3f;
        // How much closer it is than usual.
        internal float Back;

        internal Vector3 WorldToScreenPoint(Vector3 at)
        {
            Vector3 from = at + new Vector3(-65f, -104.5f, 65f) + Forward * -Back;
            double z = from.Along(Forward), zoom = Screen.height * .5 / Math.Tan(Math.PI / 8) / z;
            return new Vector3((float)(Screen.height * 8.0 / 9 + from.Along(transform.right) * zoom),
                (float)(Screen.height * .5 + from.Along(transform.up) * zoom), (float)z);
        }
    }
}
