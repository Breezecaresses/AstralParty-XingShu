using System;
using System.Collections.Generic;

namespace XingShuRuntime.Utilities
{
    /// <summary>A place that something flat stands at: how far it is turned there, and how large it is.</summary>
    internal readonly struct HandPanelFrame
    {
        internal readonly float X, Y, Turn, Size;
        private readonly float _cos, _sin;

        internal HandPanelFrame(float x, float y, float turn, float size)
        {
            X = x;
            Y = y;
            Turn = turn;
            Size = size;
            double angle = turn * Math.PI / 180.0;
            _cos = (float)Math.Cos(angle);
            _sin = (float)Math.Sin(angle);
        }

        /// <summary>Where a point of it is.</summary>
        internal void At(float right, float down, out float x, out float y)
        {
            Way(right, down, out x, out y);
            x += X;
            y += Y;
        }

        /// <summary>How far that is from its middle.</summary>
        internal void Way(float right, float down, out float x, out float y)
        {
            x = (right * _cos - down * _sin) * Size;
            y = (right * _sin + down * _cos) * Size;
        }

        internal HandPanelFrame Turned(float by) => new HandPanelFrame(X, Y, Turn + by, Size);
    }

    /// <summary>
    /// The lines around an area: a bright one, and a dark one around that. How far from the area each of them ends.
    /// </summary>
    internal readonly struct HandPanelBorder
    {
        internal readonly float Bright, Dark, Alpha;
        internal readonly int BrightColor, DarkColor;

        internal HandPanelBorder(float bright, int brightColor, float dark, int darkColor, float alpha = 1f)
        {
            Bright = bright;
            BrightColor = brightColor;
            Dark = dark;
            DarkColor = darkColor;
            Alpha = alpha;
        }

        internal float Reach => Math.Max(Bright, Dark);
    }

    /// <summary>
    /// The flat areas of a part of the panel above the hand, in the order they are painted. Places are given along the
    /// line of the panel and upwards from it; the line is straight or bent like the fan of the cards. Every edge fades
    /// over one pixel of the screen, because the game itself smooths edges only in its highest setting.
    /// The game runs this code many times slower than its own. So an area and its borders are one piece, and the
    /// triangles are made again only when the number of points has changed.
    /// </summary>
    internal sealed class HandPanelMesh
    {
        // A bent edge is made of pieces this long. A round corner comes this close to the true curve, in pixels.
        private const float Piece = 40f, Near = 0.12f;
        private const float Half = (float)Math.PI, Quarter = Half * 0.5f;

        /// <summary>The points, of which Count are in use.</summary>
        internal float[] X = new float[256], Y = new float[256];
        internal int Count { get; private set; }

        /// <summary>Points that follow each other and have the same colour: up to which one, and which colour.</summary>
        internal struct Run
        {
            internal int End, Color;
            internal float Alpha;
        }

        internal readonly List<Run> Runs = new List<Run>(32);

        internal readonly List<int> Triangles = new List<int>(1024);

        /// <summary>Another number each time it has been painted anew.</summary>
        internal int Version { get; private set; }

        // The areas that the triangles have been made for: points and rings of each.
        private readonly List<int> _areas = new List<int>(16);
        private int _area, _made;

        // The outline being built: where each point is, and the way outwards from there. The first point is the middle.
        private float[] _outX = new float[64], _outY = new float[64], _outRight = new float[64], _outDown = new float[64];
        private int _points;

        private float _bend, _half, _pixel, _x, _y, _size;
        private HandPanelFrame _frame;
        private bool _flat;

        /// <summary>
        /// bend: radius of the line, 0 for a straight one. pixel: one pixel of the screen. size: how large a unit of the
        /// panel is. x and y: where the middle of the line is. The last four are in the units of what it is drawn on.
        /// </summary>
        internal void Begin(float bend, float pixel, float size = 1f, float x = 0f, float y = 0f)
        {
            Count = _area = _made = 0;
            Runs.Clear();
            _bend = bend;
            _size = size;
            _x = x;
            _y = y;
            _pixel = pixel > 0f ? pixel : 1f;
            Bent();
        }

        internal void End()
        {
            if (_area < _areas.Count) Forget();
            Version++;
        }

        /// <summary>What follows is flat and stands in this frame.</summary>
        internal void Flat(in HandPanelFrame frame)
        {
            _flat = true;
            _frame = frame;
            _half = _pixel * 0.5f / frame.Size;
        }

        /// <summary>What follows is bent like the line again.</summary>
        internal void Bent()
        {
            _flat = false;
            _half = _pixel * 0.5f / _size;
        }

        /// <summary>Where a place on the line is, y downwards, and how far things stand turned there, in degrees.</summary>
        internal static void Place(float bend, float along, float up, out float x, out float y, out float turn)
        {
            if (bend <= 0f)
            {
                x = along;
                y = -up;
                turn = 0f;
                return;
            }
            double angle = along / bend, radius = bend + up;
            x = (float)(radius * Math.Sin(angle));
            y = (float)(bend - radius * Math.Cos(angle));
            turn = (float)(angle * 180.0 / Math.PI);
        }

        /// <summary>The place on the line that is drawn at this point.</summary>
        internal static void Find(float bend, float x, float y, out float along, out float up)
        {
            if (bend <= 0f)
            {
                along = x;
                up = -y;
                return;
            }
            double below = bend - y;
            along = (float)(Math.Atan2(x, below) * bend);
            up = (float)(Math.Sqrt(x * x + below * below) - bend);
        }

        internal void Plate(float left, float right, float low, float high, float corner, int color, float alpha = 1f, in HandPanelBorder border = default)
        {
            float width = right - left, height = high - low;
            if (width <= 0f || height <= 0f || alpha <= 0f) return;
            // The inner side of the soft edge would cross itself in a corner sharper than this.
            corner = Math.Min(Math.Max(corner, _half), Math.Min(width, height) * 0.5f);
            int steps = Steps(corner + border.Reach, Quarter);
            Middle((left + right) * 0.5f, (low + high) * 0.5f);
            Arc(left + corner, high - corner, corner, -1f, 0f, Quarter / steps, steps);
            Side(left + corner, right - corner, high, 1f);
            Arc(right - corner, high - corner, corner, 0f, 1f, Quarter / steps, steps);
            Arc(right - corner, low + corner, corner, 1f, 0f, Quarter / steps, steps);
            Side(right - corner, left + corner, low, -1f);
            Arc(left + corner, low + corner, corner, 0f, -1f, Quarter / steps, steps);
            Fill(Math.Min(width, height) * 0.5f, color, alpha, border);
        }

        /// <summary>A disc, and out of it to the right a plate that is less high.</summary>
        internal void Badge(float middle, float radius, float right, float half, float corner, float up, int color, float alpha = 1f, in HandPanelBorder border = default)
        {
            if (alpha <= 0f) return;
            // Where the two meet. A border around them meets a little further to the right with every step outwards.
            float meet = (float)Math.Sqrt(radius * radius - half * half);
            float further = (radius - half) / (float)Math.Sqrt((radius + 2f) * (radius + 2f) - (half + 2f) * (half + 2f));
            float sweep = Half + 2f * (float)Math.Atan2(meet, half);
            int round = Steps(radius + border.Reach, sweep), steps = Steps(corner + border.Reach, Quarter);
            Middle(middle, up);
            Point(middle + meet, up - half, further, -1f);
            Arc(middle, up, radius, meet / radius, -half / radius, sweep / round, round, 1);
            Point(middle + meet, up + half, further, 1f);
            Side(middle + meet, right - corner, up + half, 1f);
            Arc(right - corner, up + half - corner, corner, 0f, 1f, Quarter / steps, steps);
            Arc(right - corner, up - half + corner, corner, 1f, 0f, Quarter / steps, steps);
            Side(right - corner, middle + meet, up - half, -1f);
            Fill(half, color, alpha, border);
        }

        /// <summary>
        /// A plate that goes on to the right from something round: its left side is hollow, its right one is round.
        /// hollow: where the middle of the round thing is. end: where the right side starts to be round.
        /// </summary>
        internal void Tail(float hollow, float radius, float end, float half, float up, int color, float alpha = 1f)
        {
            if (alpha <= 0f) return;
            float tip = hollow + (float)Math.Sqrt(radius * radius - half * half), sweep = 2f * (float)Math.Asin(half / radius);
            // The two tips are sharp. They have one point each, and the way outwards lies between their edges.
            float outAlong = (hollow - tip) / radius, outUp = 1f - half / radius, length = (float)Math.Sqrt(outAlong * outAlong + outUp * outUp);
            int round = Steps(half, Half), steps = Steps(radius, sweep);
            // All of the edge can be seen from here, unless the tail is much shorter than the round thing.
            Middle(end, up);
            Arc(end, up, half, 0f, 1f, Half / round, round);
            Point(tip, up - half, outAlong / length, -outUp / length);
            Arc(hollow, up, -radius, outAlong, half / radius, -sweep / steps, steps, 1);
            Point(tip, up + half, outAlong / length, outUp / length);
            Fill(half, color, alpha, default);
        }

        /// <summary>A line with round ends.</summary>
        internal void Line(float fromAlong, float fromUp, float toAlong, float toUp, float half, int color, float alpha = 1f)
        {
            if (half <= 0f || alpha <= 0f) return;
            float along = toAlong - fromAlong, up = toUp - fromUp, length = (float)Math.Sqrt(along * along + up * up);
            along = length > 0f ? along / length : 0f;
            up = length > 0f ? up / length : 1f;
            int steps = Steps(half, Half);
            Middle((fromAlong + toAlong) * 0.5f, (fromUp + toUp) * 0.5f);
            Arc(toAlong, toUp, half, -up, along, Half / steps, steps);
            Arc(fromAlong, fromUp, half, up, -along, Half / steps, steps);
            Fill(half, color, alpha, default);
        }

        internal void Disc(float along, float up, float radius, int color, float alpha = 1f)
        {
            if (radius <= 0f || alpha <= 0f) return;
            int steps = Math.Max(6, Steps(radius, 2f * Half));
            Middle(along, up);
            Arc(along, up, radius, 0f, 1f, 2f * Half / steps, steps - 1);
            Fill(radius, color, alpha, default);
        }

        internal static int Mix(int from, int to, float t)
        {
            if (t <= 0f || from == to) return from;
            if (t >= 1f) return to;
            int mixed = 0;
            for (int shift = 16; shift >= 0; shift -= 8)
            {
                int a = from >> shift & 255, b = to >> shift & 255;
                mixed |= (int)(a + (b - a) * t + 0.5f) << shift;
            }
            return mixed;
        }

        private int Steps(float radius, float sweep) => Math.Max(1, (int)Math.Ceiling(sweep * Math.Sqrt(radius / (16f * Near * _half))));

        // Clockwise, from the direction given. skip: leaves out so many points at both ends.
        private void Arc(float along, float up, float radius, float outAlong, float outUp, float step, int steps, int skip = 0)
        {
            float sin = (float)Math.Sin(step), cos = (float)Math.Cos(step);
            for (int i = 0; i <= steps - skip; i++)
            {
                if (i >= skip) Point(along + outAlong * radius, up + outUp * radius, outAlong, outUp);
                float next = outAlong * cos + outUp * sin;
                outUp = outUp * cos - outAlong * sin;
                outAlong = next;
            }
        }

        // The points between two corners, only needed where the line is bent.
        private void Side(float from, float to, float up, float outUp)
        {
            if (_bend <= 0f || _flat) return;
            int pieces = (int)Math.Ceiling(Math.Abs(to - from) / Piece);
            for (int i = 1; i < pieces; i++) Point(from + (to - from) * i / pieces, up, 0f, outUp);
        }

        private void Middle(float along, float up)
        {
            _points = 0;
            Point(along, up, 0f, 0f);
        }

        private void Point(float along, float up, float outAlong, float outUp)
        {
            int i = _points++;
            if (i == _outX.Length)
            {
                _outX = Longer(_outX, i * 2);
                _outY = Longer(_outY, i * 2);
                _outRight = Longer(_outRight, i * 2);
                _outDown = Longer(_outDown, i * 2);
            }
            if (_flat)
            {
                _frame.At(along, -up, out _outX[i], out _outY[i]);
                _frame.Way(outAlong, -outUp, out _outRight[i], out _outDown[i]);
                return;
            }
            if (_bend <= 0f)
            {
                _outX[i] = _x + along * _size;
                _outY[i] = _y - up * _size;
                _outRight[i] = outAlong * _size;
                _outDown[i] = -outUp * _size;
                return;
            }
            double angle = along / _bend, radius = _bend + up;
            float sin = (float)Math.Sin(angle), cos = (float)Math.Cos(angle);
            _outX[i] = _x + (float)(radius * sin) * _size;
            _outY[i] = _y + (float)(_bend - radius * cos) * _size;
            outAlong *= (float)(radius / _bend);
            _outRight[i] = (outAlong * cos + outUp * sin) * _size;
            _outDown[i] = (outAlong * sin - outUp * cos) * _size;
        }

        // Rings of points around the middle. Between two of them the colour is the same, or turns into the next one
        // within a pixel, half of it on each side of the edge.
        private void Fill(float reach, int color, float alpha, in HandPanelBorder border)
        {
            float half = Math.Min(_half, reach), end = 0f;
            bool bright = border.Alpha > 0f && border.Bright > 0f, dark = border.Alpha > 0f && border.Dark > border.Bright;
            if (bright) half = Math.Min(half, border.Bright * 0.5f);
            if (dark) half = Math.Min(half, (border.Dark - border.Bright) * 0.5f);

            Room(Count + 6 * _points);
            X[Count] = _outX[0];
            Y[Count++] = _outY[0];
            Ring(-half);
            Paint(color, alpha);
            int rings = 2;
            if (bright)
            {
                Ring(half);
                Ring(border.Bright - half);
                Paint(color = border.BrightColor, border.Alpha);
                end = border.Bright;
                rings += 2;
            }
            if (dark)
            {
                Ring(end + half);
                Ring(border.Dark - half);
                Paint(color = border.DarkColor, border.Alpha);
                end = border.Dark;
                rings += 2;
            }
            Ring(end + _half);
            Paint(color, 0f);
            Join(rings);
        }

        private void Ring(float outwards)
        {
            for (int i = 1; i < _points; i++)
            {
                X[Count] = _outX[i] + _outRight[i] * outwards;
                Y[Count++] = _outY[i] + _outDown[i] * outwards;
            }
        }

        private void Paint(int color, float alpha) => Runs.Add(new Run { End = Count, Color = color, Alpha = alpha });

        private void Room(int count)
        {
            if (count <= X.Length) return;
            X = Longer(X, count * 2);
            Y = Longer(Y, count * 2);
        }

        private static float[] Longer(float[] old, int length)
        {
            var next = new float[length];
            Array.Copy(old, next, old.Length);
            return next;
        }

        private void Join(int rings)
        {
            int around = _points - 1, area = around * 8 + rings;
            if (_area < _areas.Count && _areas[_area] != area) Forget();
            bool known = _area++ < _areas.Count;
            _made += around * (2 * rings - 1) * 3;
            if (known) return;

            _areas.Add(area);
            int ring = Count - rings * around, middle = ring - 1;
            for (int i = 0; i < around; i++) Triangle(middle, ring + i, ring + (i + 1) % around);
            for (int k = 1; k < rings; k++, ring += around)
            {
                for (int i = 0; i < around; i++)
                {
                    int inner = ring + i, next = ring + (i + 1) % around;
                    Triangle(inner, inner + around, next + around);
                    Triangle(inner, next + around, next);
                }
            }
        }

        // From the current area on they are others than last time.
        private void Forget()
        {
            Triangles.RemoveRange(_made, Triangles.Count - _made);
            _areas.RemoveRange(_area, _areas.Count - _area);
        }

        private void Triangle(int a, int b, int c)
        {
            Triangles.Add(a);
            Triangles.Add(b);
            Triangles.Add(c);
        }
    }
}
