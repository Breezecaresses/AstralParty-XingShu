using System;
using System.Collections.Generic;
using UnityEngine;

namespace XingShuRuntime.Utilities;

// Where the head of a board character is, in the coordinates of its sprite.
//
// Neither the bounds nor the mesh can tell. The sprites are diced: the mesh is
// made of whole tiles of a mostly empty animation frame, the visible top sits
// anywhere from 48% to 91% of its height depending on the skin, and
// Renderer.bounds is not even centred on that mesh. So the picture is read once
// per action, at a quarter of its size, and every frame the animator shows is
// measured until the action has looped. The pivot is at the feet, which keeps
// the result valid for any zoom, facing or tilt.
//
// The game interprets the code of a mod, which makes loops over pixels tens of
// times slower than on a desktop test. Hence about one frame is measured per
// tick, for all characters together, and only a few thousand pixels of it.
internal sealed class PlayerHeadTop
{
    // Median over all skins, times CharacterAnimator.defaultAnimationScale. Only
    // for pictures that cannot be read.
    internal const float TypicalHeight = 22.7f;
    private const float Follow = 12f;
    // The animator shows a new frame every thirtieth of a second. One that stays
    // this long is a pose, such as lying in hospital.
    private const float Held = .5f;
    // The longest entrance takes 5.3 seconds.
    private const float Patience = 6f;

    // One action of one skin, whose frames share one atlas texture, or one pose.
    private sealed class Motion
    {
        // Standing or walking. Cheering, for example, is not.
        internal readonly bool Steady, Walking;
        private readonly bool _pose;
        private readonly HashSet<int> _seen = new HashSet<int>();
        private Color32[] _pixels;
        private int _width, _height, _repeats, _measured;
        private float _sumX;
        internal bool Done { get; private set; }
        internal bool Known => _measured > 0;
        internal Vector2 Head { get; private set; }

        internal Motion(string name)
        {
            Walking = name.StartsWith("walk", StringComparison.OrdinalIgnoreCase);
            Steady = Walking || name.StartsWith("idle", StringComparison.OrdinalIgnoreCase);
        }

        internal Motion() => _pose = true;

        // An action starts at its first frame again after every interruption.
        internal void Restart() => _repeats = 0;

        // False when the frame should be offered again on the next tick.
        internal bool Add(Sprite sprite, int id, Texture texture)
        {
            if (Done) return true;
            if (_seen.Contains(id))
            {
                // A whole lap without anything new.
                if (++_repeats > _seen.Count) Finish();
                return true;
            }
            _repeats = 0;
            // Whoever has not been measured yet goes first. Otherwise the others
            // would wait until the first character has finished its lap.
            int now = Time.frameCount;
            if (Known ? _lastLook == now : _lastRead == now) return false;
            _lastLook = now;
            if (!Known) _lastRead = now;
            _seen.Add(id);
            try
            {
                _pixels ??= Read(texture, out _width, out _height);
                if (Find(sprite.vertices, sprite.uv, sprite.triangles, _pixels, _width, _height, out Vector2 head))
                {
                    _sumX += head.x;
                    _measured++;
                    // The highest frame: the plate stays put while the character breathes.
                    Head = new Vector2(_sumX / _measured, _measured == 1 ? head.y : Mathf.Max(Head.y, head.y));
                }
                if (_pose || _seen.Count >= 120) Finish();
            }
            catch (Exception)
            {
                // Not readable on this device: keep what is known and do not retry.
                Finish();
            }
            return true;
        }

        private void Finish()
        {
            Done = true;
            _pixels = null;
            _seen.Clear();
        }
    }

    // By the instance of the atlas, or of the sprite for a pose.
    private static readonly Dictionary<int, Motion> _motions = new Dictionary<int, Motion>();
    private static int _lastLook = -1, _lastRead = -1;

    private int _sprite;
    // The frame on screen may still have something to tell.
    private bool _open;
    private float _still, _patience = Patience;
    private Motion _current, _source;
    private Vector2 _head;

    internal bool Walking => _current != null && _current.Walking;

    // The pictures of a match are unloaded with it.
    internal static void Forget() => _motions.Clear();

    // Call once per frame. False until the character stands for the first time:
    // its entrance does not tell where the head is going to be. Other actions,
    // such as cheering, keep the last height so the plate does not jump with them.
    internal bool Track(Sprite sprite, float scale, float seconds, out Vector2 head)
    {
        int id = sprite.GetInstanceID();
        if (id != _sprite)
        {
            _sprite = id;
            _open = true;
            _still = 0f;
        }
        else _still += seconds;
        bool known = _source != null;
        if (_open) _open = !Look(sprite, id);
        if (_source == null)
        {
            _patience -= seconds;
            head = new Vector2(0f, TypicalHeight / Mathf.Max(scale, .1f));
            return _patience <= 0f;
        }
        if (!known) _head = _source.Head;
        else _head += (_source.Head - _head) * (1f - Mathf.Exp(-Follow * Mathf.Clamp(seconds, 0f, .1f)));
        head = _head;
        return true;
    }

    // True when this frame has nothing more to tell.
    private bool Look(Sprite sprite, int id)
    {
        Texture texture = sprite.texture;
        if (texture == null) return true;
        int atlas = texture.GetInstanceID();
        if (!_motions.TryGetValue(atlas, out Motion motion))
        {
            motion = _motions[atlas] = new Motion(sprite.name);
        }
        if (motion != _current) motion.Restart();
        _current = motion;
        if (!motion.Steady)
        {
            if (_still < Held) return false;
            if (!_motions.TryGetValue(id, out motion)) motion = _motions[id] = new Motion();
        }
        if (!motion.Add(sprite, id, texture)) return false;
        if (motion.Known) _source = motion;
        // The pictures cannot be read, so there is nothing to wait for.
        else if (motion.Done && motion.Steady) _patience = 0f;
        return true;
    }

    private static Color32[] Read(Texture texture, out int width, out int height)
    {
        width = Mathf.Max(1, texture.width / 4);
        height = Mathf.Max(1, texture.height / 4);
        RenderTexture previous = RenderTexture.active;
        RenderTexture small = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
        Texture2D copy = null;
        try
        {
            Graphics.Blit(texture, small);
            RenderTexture.active = small;
            copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
            return copy.GetPixels32();
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(small);
            if (copy != null) UnityEngine.Object.Destroy(copy);
        }
    }

    // A glance at every third row and column tells roughly how high the picture
    // goes and which columns are the body. Then the rows around its top are looked
    // at closely: the hair ends at the first one with a few solid cells.
    // pixels start at the bottom row.
    internal static bool Find(Vector2[] vertices, Vector2[] uv, ushort[] triangles, Color32[] pixels,
        int width, int height, out Vector2 head)
    {
        const int step = 3;
        head = default(Vector2);
        if (vertices.Length < 3 || uv.Length != vertices.Length || pixels.Length < width * height) return false;
        float minX = vertices[0].x, maxX = minX, minY = vertices[0].y, maxY = minY;
        for (int i = 1; i < vertices.Length; i++)
        {
            Vector2 v = vertices[i];
            if (v.x < minX) minX = v.x; else if (v.x > maxX) maxX = v.x;
            if (v.y < minY) minY = v.y; else if (v.y > maxY) maxY = v.y;
        }
        float cell = Mathf.Max(.04f, Mathf.Max(maxX - minX, maxY - minY) / 250f), coarse = step * cell;
        var tall = new int[Mathf.CeilToInt((maxX - minX) / coarse)];
        var rows = new int[Mathf.CeilToInt((maxY - minY) / coarse)];
        Count(vertices, uv, triangles, pixels, width, height, minX, minY, coarse, tall, rows);
        // Sideways, centre on the tall columns. That is the body: a pet, a drone or
        // a weapon next to the head is much shorter and hardly counts.
        float sum = 0f, weight = 0f;
        for (int q = 0; q < tall.Length; q++)
        {
            float square = (float)tall[q] * tall[q];
            sum += (q + .5f) * square;
            weight += square;
        }
        if (weight <= 0f) return false;
        // Upwards as well: something small that floats beside or over the head must
        // not raise the plate.
        int most = 0;
        for (int q = 0; q < tall.Length; q++) most = Mathf.Max(most, tall[q]);
        var body = new bool[tall.Length * step];
        for (int q = 0; q < body.Length; q++) body[q] = 3 * tall[q / step] >= most;
        int top = rows.Length - 1;
        while (rows[top] == 0) top--;
        var columns = new int[body.Length];
        // One more row, for whatever the glance has missed.
        for (int row = Mathf.Min(top + 1, rows.Length - 1); row >= 0; row--)
        {
            float bottom = minY + row * coarse;
            var solid = new int[step];
            Count(vertices, uv, triangles, pixels, width, height, minX, bottom, cell, columns, solid, body);
            for (int r = step - 1; r >= 0; r--)
            {
                if (solid[r] < 3) continue;
                head = new Vector2(minX + sum / weight * coarse, bottom + (r + 1) * cell);
                return true;
            }
        }
        return false;
    }

    // Puts a grid over the frame and adds up the solid cells of every column and row.
    private static void Count(Vector2[] vertices, Vector2[] uv, ushort[] triangles, Color32[] pixels,
        int width, int height, float x0, float y0, float cell, int[] columns, int[] rows, bool[] only = null)
    {
        float x1 = x0 + columns.Length * cell, y1 = y0 + rows.Length * cell;
        float lastLeft = float.NaN, lastBottom = 0f;
        for (int t = 0; t + 2 < triangles.Length; t += 3)
        {
            int ia = triangles[t], ib = triangles[t + 1], ic = triangles[t + 2];
            Vector2 a = vertices[ia], b = vertices[ib], c = vertices[ic];
            float bottom = a.y, top = a.y;
            if (b.y < bottom) bottom = b.y; else if (b.y > top) top = b.y;
            if (c.y < bottom) bottom = c.y; else if (c.y > top) top = c.y;
            if (top <= y0 || bottom >= y1) continue;
            float left = a.x, right = a.x;
            if (b.x < left) left = b.x; else if (b.x > right) right = b.x;
            if (c.x < left) left = c.x; else if (c.x > right) right = c.x;
            // The second triangle of a tile covers the same rectangle.
            if (left == lastLeft && bottom == lastBottom) continue;
            lastLeft = left;
            lastBottom = bottom;
            float bx = b.x - a.x, by = b.y - a.y, cx = c.x - a.x, cy = c.y - a.y, area = bx * cy - cx * by;
            if (area == 0f) continue;
            // From here on in pixels of the picture.
            float ua = uv[ia].x * width, ub = uv[ib].x * width, uc = uv[ic].x * width;
            float va = uv[ia].y * height, vb = uv[ib].y * height, vc = uv[ic].y * height;
            float ux = ((ub - ua) * cy - (uc - ua) * by) / area, uy = ((uc - ua) * bx - (ub - ua) * cx) / area;
            float vx = ((vb - va) * cy - (vc - va) * by) / area, vy = ((vc - va) * bx - (vb - va) * cx) / area;
            // Three source pixels away from the rim of a tile, so a cell never picks
            // up the unrelated neighbour next to it in the atlas.
            float lowU = Mathf.Max(0f, Mathf.Min(ua, Mathf.Min(ub, uc)) + .75f);
            float highU = Mathf.Min(width - .01f, Mathf.Max(ua, Mathf.Max(ub, uc)) - .75f);
            float lowV = Mathf.Max(0f, Mathf.Min(va, Mathf.Min(vb, vc)) + .75f);
            float highV = Mathf.Min(height - .01f, Mathf.Max(va, Mathf.Max(vb, vc)) - .75f);
            if (lowU > highU || lowV > highV) continue;
            int c0 = Mathf.Max(0, Mathf.CeilToInt((left - x0) / cell - .5f));
            int c1 = Mathf.Min(columns.Length, Mathf.CeilToInt((right - x0) / cell - .5f));
            int r0 = Mathf.Max(0, Mathf.CeilToInt((bottom - y0) / cell - .5f));
            int r1 = Mathf.Min(rows.Length, Mathf.CeilToInt((top - y0) / cell - .5f));
            for (int r = r0; r < r1; r++)
            {
                float x = x0 + (c0 + .5f) * cell - a.x, y = y0 + (r + .5f) * cell - a.y;
                float u = ua + ux * x + uy * y, v = va + vx * x + vy * y;
                for (int q = c0; q < c1; q++, u += ux * cell, v += vx * cell)
                {
                    float pu = u < lowU ? lowU : u > highU ? highU : u, pv = v < lowV ? lowV : v > highV ? highV : v;
                    if (pixels[(int)pv * width + (int)pu].a < 90 || only != null && !only[q]) continue;
                    columns[q]++;
                    rows[r]++;
                }
            }
        }
    }
}
