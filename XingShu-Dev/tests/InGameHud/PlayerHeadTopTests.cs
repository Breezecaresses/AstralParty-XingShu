using System;
using UnityEngine;
using XingShuRuntime.Utilities;

// Standalone with Utilities/PlayerHeadTop.cs. The few engine types it needs are
// stand-ins at the end of this file; no game picture is involved.
internal static class PlayerHeadTopTests
{
    private const int Atlas = 1024, Tile = 16, Stride = 18;
    private static int _checks;

    private static void Check(bool result, string message)
    {
        if (!result) throw new Exception(message);
        _checks++;
    }

    private static bool Near(float a, float b, float slack = .05f) => Math.Abs(a - b) <= slack;

    public static void Main()
    {
        FindsTheHair();
        ReadsEachActionOnce();
        WaitsForTheEntrance();
        TakesTurns();
        FollowsTheAction();
        FollowsAPose();
        LearnsInShortWalks();
        SurvivesUnreadablePictures();
        Console.WriteLine("PASS: " + _checks + " player head top checks");
    }

    private static Texture NewAtlas()
    {
        var quarter = new byte[Atlas / 4 * (Atlas / 4)];
        // Whatever lies between the tiles belongs to somebody else.
        for (int i = 0; i < quarter.Length; i++) quarter[i] = 255;
        return new Texture { width = Atlas, height = Atlas, Quarter = quarter };
    }

    // Cuts a frame of 3.2 by 5.12 units, feet at the origin, into tiles that are
    // scattered over the atlas. Every other tile is stored mirrored. A quarter of
    // the size leaves pixels on the rim of a tile that are half its neighbour.
    private static Sprite Dice(string name, Texture atlas, int firstSlot, Func<float, float, bool> drawing)
    {
        const int columns = 5, rows = 8, count = columns * rows;
        const float size = .64f, left = -1.6f, rim = .5f, step = size / (Tile - 2f * rim);
        int side = atlas.width / 4;
        var sprite = new Sprite
        {
            name = name, texture = atlas, vertices = new Vector2[count * 4], uv = new Vector2[count * 4],
            triangles = new ushort[count * 6]
        };
        for (int t = 0; t < count; t++)
        {
            int slot = firstSlot + t * 7 % count, u = slot % 14 * Stride, v = slot / 14 * Stride;
            float x = left + t % columns * size, y = t / columns * size;
            bool mirrored = t % 2 == 1;
            for (int i = 0; i < Tile * Tile; i++)
            {
                int column = i % Tile, row = i / Tile, px = mirrored ? Tile - 1 - column : column;
                bool foreign = column == 0 || column == Tile - 1 || row == 0 || row == Tile - 1;
                atlas.Quarter[(v + row) * side + u + px] =
                    (byte)(foreign || drawing(x + (column + .5f - rim) * step, y + (row + .5f - rim) * step) ? 255 : 0);
            }
            float from = (mirrored ? u + Tile - rim : u + rim) / side, to = (mirrored ? u + rim : u + Tile - rim) / side;
            float low = (v + rim) / side, high = (v + Tile - rim) / side;
            Corner(sprite, t * 4, x, y, from, low);
            Corner(sprite, t * 4 + 1, x, y + size, from, high);
            Corner(sprite, t * 4 + 2, x + size, y + size, to, high);
            Corner(sprite, t * 4 + 3, x + size, y, to, low);
            int[] order = { 0, 1, 2, 2, 3, 0 };
            for (int i = 0; i < 6; i++) sprite.triangles[t * 6 + i] = (ushort)(t * 4 + order[i]);
        }
        return sprite;
    }

    private static void Corner(Sprite sprite, int i, float x, float y, float u, float v)
    {
        sprite.vertices[i] = new Vector2(x, y);
        sprite.uv[i] = new Vector2(u, v);
    }

    // A body of the given height around x = .3.
    private static Func<float, float, bool> Body(float height) => (x, y) => y < height && x > -.3f && x < .9f;

    private static bool Shown;

    // One tick of the game. A frame of 60 per second unless told otherwise.
    private static Vector2 Next(PlayerHeadTop head, Sprite sprite, float scale = 8f, float seconds = .016f)
    {
        Time.frameCount++;
        Shown = head.Track(sprite, scale, seconds, out Vector2 at);
        return at;
    }

    private static bool Find(Func<float, float, bool> drawing, out Vector2 head)
    {
        var frame = Dice("Idle_00000", NewAtlas(), 0, drawing);
        var pixels = Array.ConvertAll(frame.texture.Quarter, a => new Color32 { a = a });
        return PlayerHeadTop.Find(frame.vertices, frame.uv, frame.triangles, pixels, Atlas / 4, Atlas / 4, out head);
    }

    private static void FindsTheHair()
    {
        foreach (float height in new[] { 2.12f, 2.84f, 4.4f })
        {
            var body = Body(height);
            // One glowing dot high above the head must not lift the plate.
            Check(Find((x, y) => body(x, y) || x > 0f && x < .04f && y > 4.8f && y < 4.84f, out Vector2 head), "found");
            Check(Near(head.y, height) && Near(head.x, .3f), $"top of the hair at {head.x},{head.y} for {height}");
        }
        // Nor does a single hair that stands up.
        Check(Find((x, y) => y < 2.6f && x > -.3f && x < .9f || x > .6f && x < .65f && y < 2.8f, out Vector2 hair) &&
            Near(hair.y, 2.6f, .06f), $"not on the tip of a single hair at {hair.y}");
        // A pet hovering next to the head neither lifts the plate nor pulls it over.
        var owner = Body(2.6f);
        Check(Find((x, y) => owner(x, y) || x > -1.5f && x < -.5f && y > 2.3f && y < 2.96f, out Vector2 pet), "found with a pet");
        Check(Near(pet.y, 2.6f) && Near(pet.x, .3f, .1f), $"above the owner of the pet at {pet.x},{pet.y}");
        // A hat or ears on top of the head do belong to it.
        Check(Find((x, y) => owner(x, y) || x > .1f && x < .5f && y >= 2.6f && y < 3.1f, out Vector2 hat) &&
            Near(hat.y, 3.1f), $"above a hat at {hat.y}");
        Check(!Find((x, y) => false, out _), "an empty frame has no head");
    }

    private static void ReadsEachActionOnce()
    {
        Texture2D.Reads = 0;
        var atlas = NewAtlas();
        var low = Dice("Idle_00000", atlas, 0, Body(2.6f));
        var high = Dice("Idle_00001", atlas, 40, Body(2.8f));
        var head = new PlayerHeadTop();
        Check(Near(Next(head, low).y, 2.6f), "no slide from the estimate to the first measurement");
        Vector2 at = default;
        for (int i = 0; i < 80; i++) at = Next(head, i % 2 == 0 ? high : low);
        Check(Near(at.y, 2.8f), "highest frame of the action, so breathing does not move the plate");
        Check(Texture2D.Reads == 1 && RenderTexture.Live == 0, "one reading of the shared atlas");
        low.vertices = null;
        Check(Near(Next(head, low).y, 2.8f), "nothing is measured after the action has looped");
        Check(Near(Next(new PlayerHeadTop(), high).y, 2.8f) && Texture2D.Reads == 1, "shared by equal characters");
        Check(RenderTexture.active == null, "render target restored");
        // The engine copies the corners of a picture each time somebody asks for them.
        int copies = Sprite.Copies;
        for (int i = 0; i < 20; i++) Check(Near(Next(head, high).x, .3f, .1f), "over the middle of the body");
        for (int i = 0; i < 20; i++) Next(head, i % 2 == 0 ? high : low);
        Check(Sprite.Copies == copies, "nobody asks after the action has looped");

        // The next match may use the same numbers for other pictures.
        PlayerHeadTop.Forget();
        Next(new PlayerHeadTop(), high);
        Check(Texture2D.Reads == 2, "forgotten between matches");
    }

    private static void WaitsForTheEntrance()
    {
        // Appearing, for up to five seconds, in pictures that say nothing about
        // the height of the character.
        var head = new PlayerHeadTop();
        int reads = Texture2D.Reads;
        var atlas = NewAtlas();
        var entrance = new[] { Dice("Show_00000", atlas, 0, Body(4.6f)), Dice("Show_00001", atlas, 40, Body(1.2f)) };
        for (int i = 0; i < 330; i++)
        {
            Next(head, entrance[i / 2 % 2]);
            Check(!Shown, "no plate during the entrance");
        }
        Check(Texture2D.Reads == reads, "and no reading");
        Check(Near(Next(head, Dice("Idle_00000", NewAtlas(), 0, Body(3f))).y, 3f) && Shown, "over the hair as soon as it stands");
        // Something unknown goes on forever: better a plate at the usual height than none.
        head = new PlayerHeadTop();
        Vector2 at = default;
        for (int i = 0; i < 400; i++) at = Next(head, entrance[i / 2 % 2]);
        Check(Shown && Near(at.y, 22.7f / 8f), "a plate after six seconds in any case");
    }

    private static void TakesTurns()
    {
        // Four characters stand still for the first time in the same frame, each
        // with twenty pictures in its lap. One reading per tick, and nobody has to
        // wait until somebody else has finished.
        var heads = new PlayerHeadTop[4];
        var laps = new Sprite[4][];
        for (int i = 0; i < 4; i++)
        {
            heads[i] = new PlayerHeadTop();
            var atlas = NewAtlas();
            float height = 2.4f + .3f * i;
            laps[i] = new Sprite[20];
            for (int k = 0; k < 20; k++) laps[i][k] = Dice("idle_" + k, atlas, k % 4 * 40, Body(height));
        }
        for (int tick = 0; tick < 4; tick++)
        {
            int before = Texture2D.Reads, shown = 0;
            Time.frameCount++;
            for (int i = 0; i < 4; i++)
            {
                if (!heads[i].Track(laps[i][tick], 8f, .016f, out Vector2 at)) continue;
                shown++;
                Check(Near(at.y, 2.4f + .3f * i), "everybody at the own height");
            }
            Check(Texture2D.Reads == before + 1, "one reading per tick");
            Check(shown == tick + 1, "one more plate per tick");
        }
    }

    private static void FollowsTheAction()
    {
        var head = new PlayerHeadTop();
        Next(head, Dice("Idle_00000", NewAtlas(), 0, Body(2.4f)));
        int reads = Texture2D.Reads;
        var cheer = Dice("Win_00000", NewAtlas(), 0, Body(4.8f));
        for (int i = 0; i < 25; i++) Check(Near(Next(head, cheer).y, 2.4f), "other actions keep the height");
        Check(Texture2D.Reads == reads, "and are not read");
        Check(!head.Walking, "standing");
        var walk = Dice("walk_00000", NewAtlas(), 0, Body(3.4f));
        float y = Next(head, walk).y;
        Check(head.Walking, "walking");
        Check(y > 2.4f && y < 2.8f, "walking starts with a small step");
        for (int i = 0; i < 60; i++)
        {
            float next = Next(head, walk).y;
            Check(next >= y, "without swinging back");
            y = next;
        }
        Check(Near(y, 3.4f), "and arrives");
    }

    private static void FollowsAPose()
    {
        var head = new PlayerHeadTop();
        var idle = Dice("Idle_00000", NewAtlas(), 0, Body(3f));
        Next(head, idle);
        // Falls down, then stays in the last picture for as long as it is in hospital.
        var atlas = NewAtlas();
        var falls = Dice("Die_00000", atlas, 0, Body(2.5f));
        var lies = Dice("Die_00001", atlas, 40, Body(1.1f));
        for (int i = 0; i < 20; i++) Check(Near(Next(head, falls).y, 3f), "not while it moves");
        int reads = Texture2D.Reads;
        for (int i = 0; i < 28; i++) Check(Near(Next(head, lies).y, 3f), "not before it rests");
        float last = 3f;
        for (int i = 0; i < 60; i++)
        {
            float y = Next(head, lies).y;
            Check(y <= last, "down to the resting character");
            last = y;
        }
        Check(Near(last, 1.1f) && Texture2D.Reads == reads + 1, "with a single reading");
        for (int i = 0; i < 60; i++) last = Next(head, idle).y;
        Check(Near(last, 3f), "and up again");
        // The same picture is known from now on, also for others.
        var other = new PlayerHeadTop();
        Next(other, idle);
        for (int i = 0; i < 100; i++) last = Next(other, lies).y;
        Check(Near(last, 1.1f) && Texture2D.Reads == reads + 1, "shared by equal characters");
    }

    private static void LearnsInShortWalks()
    {
        // Every walk ends after a few pictures and starts with the first one again.
        // The highest one comes late in the lap.
        var head = new PlayerHeadTop();
        var idle = Dice("Idle_00000", NewAtlas(), 0, Body(2.5f));
        var atlas = NewAtlas();
        var walk = new Sprite[24];
        for (int i = 0; i < walk.Length; i++) walk[i] = Dice("Walk_" + i, atlas, i == 18 ? 40 : 0, Body(i == 18 ? 2.9f : 2.6f));
        float y = 0f;
        for (int round = 0; round < 6; round++)
        {
            for (int i = 0; i < 10; i++) y = Next(head, walk[i], seconds: .05f).y;
            Check(y < 2.7f, "nothing higher so far");
            for (int i = 0; i < 10; i++) Next(head, idle, seconds: .05f);
        }
        for (int lap = 0; lap < 3; lap++)
            for (int i = 0; i < walk.Length; i++) y = Next(head, walk[i], seconds: .05f).y;
        Check(Near(y, 2.9f), "a longer walk still counts after several short ones");
    }

    private static void SurvivesUnreadablePictures()
    {
        var head = new PlayerHeadTop();
        var frame = Dice("Idle_00000", NewAtlas(), 0, Body(3f));
        frame.texture.Lost = true;
        Vector2 at = Next(head, frame, 4.8f);
        Check(Shown && at.x == 0f && Near(at.y, 22.7f / 4.8f), "typical height, larger for a smaller scale");
        Check(RenderTexture.Live == 0, "temporary picture returned");
        frame.texture.Lost = false;
        int reads = Texture2D.Reads;
        Next(head, new Sprite { name = "Idle_00001", texture = frame.texture });
        Check(Texture2D.Reads == reads, "no endless retries");
    }
}

namespace UnityEngine
{
    internal struct Vector2
    {
        internal float x, y;
        internal Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, float f) => new Vector2(a.x * f, a.y * f);
    }

    internal struct Rect { internal Rect(float x, float y, float width, float height) { } }
    internal struct Color32 { internal byte a; }
    internal enum RenderTextureFormat { ARGB32 }
    internal enum TextureFormat { RGBA32 }
    internal static class Time { internal static int frameCount = 1; }

    internal static class Mathf
    {
        internal static float Min(float a, float b) => Math.Min(a, b);
        internal static float Max(float a, float b) => Math.Max(a, b);
        internal static int Min(int a, int b) => Math.Min(a, b);
        internal static int Max(int a, int b) => Math.Max(a, b);
        internal static float Abs(float a) => Math.Abs(a);
        internal static float Exp(float a) => (float)Math.Exp(a);
        internal static int CeilToInt(float a) => (int)Math.Ceiling(a);
        internal static int RoundToInt(float a) => (int)Math.Round(a);
        internal static int Clamp(int a, int low, int high) => Math.Max(low, Math.Min(a, high));
        internal static float Clamp(float a, float low, float high) => Math.Max(low, Math.Min(a, high));
    }

    internal class Object
    {
        private static int _last;
        private readonly int _id = ++_last;
        internal string name = "";
        internal int GetInstanceID() => _id;
        internal static void Destroy(Object unused) { }
    }

    internal class Texture : Object
    {
        internal int width, height;
        internal byte[] Quarter;
        internal bool Lost;
    }

    internal sealed class RenderTexture : Texture
    {
        internal static RenderTexture active;
        internal static int Live;

        internal static RenderTexture GetTemporary(int width, int height, int depth, RenderTextureFormat format)
        {
            Live++;
            return new RenderTexture { width = width, height = height };
        }

        internal static void ReleaseTemporary(RenderTexture unused) => Live--;
    }

    internal static class Graphics
    {
        internal static void Blit(Texture from, RenderTexture to)
        {
            if (from.Lost) throw new InvalidOperationException("lost");
            to.Quarter = from.Quarter;
            RenderTexture.active = to;
        }
    }

    internal sealed class Texture2D : Texture
    {
        internal static int Reads;
        internal Texture2D(int width, int height, TextureFormat format, bool mipmaps) { }

        internal void ReadPixels(Rect area, int x, int y, bool mipmaps)
        {
            Reads++;
            Quarter = RenderTexture.active.Quarter;
        }

        internal Color32[] GetPixels32() => Array.ConvertAll(Quarter, a => new Color32 { a = a });
    }

    internal sealed class Sprite : Object
    {
        internal static int Copies;
        private Vector2[] _vertices;
        internal Vector2[] vertices
        {
            get { Copies++; return _vertices; }
            set { _vertices = value; }
        }
        internal Vector2[] uv;
        internal ushort[] triangles;
        internal Texture texture;
    }
}
