using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Board : IMeshFactory
{
	private const float Line = 5f;

	private const float TagLine = 3.5f;

	private const float Divide = 2.5f;

	private const float Bleed = 1f;

	private const int CornerSteps = 5;

	private const int TailSteps = 8;

	public Plan Plan;

	public int Seat;

	public float TipX;

	public float TipY;

	public float Seen = 1f;

	private List<Vector3> _verts;

	private List<Color32> _colors;

	private List<Vector2> _uvs;

	private List<int> _tris;

	private int _n;

	private float _half;

	private Color32 _ink;

	private Color32 _white;

	private Color32 _seat;

	private Color32 _dot;

	private readonly float[] _px = new float[128];

	private readonly float[] _py = new float[128];

	private readonly float[] _nx = new float[128];

	private readonly float[] _ny = new float[128];

	private int _count;

	private readonly float[] _cx = new float[16];

	private readonly float[] _cy = new float[16];

	private readonly float[] _cc = new float[16];

	private int _cuts;

	private float[] _ax = new float[32];

	private float[] _ay = new float[32];

	private float[] _bx = new float[32];

	private float[] _by = new float[32];

	private static readonly float[] Cos6 = Circle(6, cos: true);

	private static readonly float[] Sin6 = Circle(6, cos: false);

	private static readonly float[] Cos8 = Circle(8, cos: true);

	private static readonly float[] Sin8 = Circle(8, cos: false);

	private float _x0;

	private float _y0;

	private float _x1;

	private float _y1;

	private float _x2;

	private float _y2;

	private float _x3;

	private float _y3;

	private static float[] Circle(int sides, bool cos)
	{
		float[] array = new float[sides];
		for (int i = 0; i < sides; i++)
		{
			double num = ((double)i + 0.5) * 2.0 * Math.PI / (double)sides;
			array[i] = (float)(cos ? Math.Cos(num) : Math.Sin(num));
		}
		return array;
	}

	public void OnPopulateMesh(VertexBuffer vb)
	{
		if (Plan != null)
		{
			_verts = vb.vertices;
			_colors = vb.colors;
			_uvs = vb.uvs;
			_tris = vb.triangles;
			vb.AddVert(Vector3.zero, new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, 0));
			_n = 1;
			_half = 0.5f / UIContentScaler.scaleFactor;
			float num = 1f;
			float num2 = 1f;
			if (Seen < 0.995f)
			{
				num = 1f - Mathf.Pow(1f - Seen, 1.87f);
				num2 = Mathf.Pow(Seen, 1.6f);
			}
			_ink = Faded(Tint.Ink, num);
			_white = Faded(Tint.White, num2);
			_seat = Faded(Tint.Seats[Seat], (num + num2) / 2f);
			_dot = Faded(Tint.Dots[Seat], (num + num2) / 2f);
			Plan plan = Plan;
			switch (plan.Shape)
			{
			case Shape.Caption:
				Tag(0f, 30f);
				break;
			case Shape.Bar:
				Slab(plan.Width, plan.Height, plan.Seat, left: true);
				break;
			case Shape.Side:
				Slab(plan.Width, plan.Height, plan.Width - plan.Seat, left: false);
				Tag(18f, -12f);
				break;
			case Shape.SideLow:
				Slab(plan.Width, plan.Height, plan.Width - plan.Seat, left: false);
				break;
			case Shape.Fallen:
				Bubble(plan.Body, 0f, plan.Width, plan.Height, 20f, 0, 0f, right: true);
				Tag(0f, plan.Height / 2f);
				break;
			case Shape.Bubble:
				Bubble(0f, 0f, plan.Width, plan.Height, 24f, 1, 34f, right: true);
				Tag(-12f, -4f);
				break;
			default:
			{
				bool flag = TipX > plan.Width / 2f;
				Bubble(0f, 0f, plan.Width, plan.Height, 19f, flag ? 2 : 3, 28f, !flag);
				Tag(-12f, -4f);
				break;
			}
			}
			_verts = null;
			_colors = null;
			_uvs = null;
			_tris = null;
		}
	}

	private static Color32 Faded(Color32 c, float a)
	{
		c.a = (byte)(255f * a + 0.5f);
		return c;
	}

	private void Slab(float w, float h, float split, bool left)
	{
		Piece(-1f, split, h, left ? _seat : _white);
		Piece(split, w + 1f, h, left ? _white : _seat);
		float num = Mathf.Sqrt(h * h + 144f);
		float num2 = h / num;
		float num3 = 12f / num;
		_cuts = 0;
		Cut(0f, h + 1f, 0f, 1f);
		if (left)
		{
			Cut(split, h, num2, num3);
			Dots(split - 60f, h - 36f, 72f, 36f, _dot, 11f, 0.7f, 0.6f, -0.35f, 0.85f, flip: false);
			_cuts = 1;
			Cut(w + 1f, h, num2, num3);
			Dots(w + 12f - 66f, h - 34f, 66f, 34f, _seat, 11f, 1.15f, 0.75f, -0.95f, 0.92f, flip: false);
		}
		else
		{
			Cut(split, h, 0f - num2, 0f - num3);
			Cut(w + 1f, h, num2, num3);
			Dots(split, h - 36f, w - split + 12f, 36f, _dot, 11f, 0.7f, 0.6f, -0.35f, 0.85f, flip: true);
		}
		Stroke(split + 12f, 0f, split, h, num2, num3, 2.5f);
		_count = 0;
		float num4 = Mathf.Atan2(num3, num2);
		Turn(12f, 0f, num4 - (float)Math.PI, -(float)Math.PI / 2f);
		Turn(w + 12f, 0f, -(float)Math.PI / 2f, num4);
		Turn(w, h, num4, (float)Math.PI / 2f);
		Turn(0f, h, (float)Math.PI / 2f, num4 + (float)Math.PI);
		Ring(5f, 5f);
	}

	private void Piece(float l, float r, float h, Color32 color)
	{
		float num = 12f * (1f + 1f / h);
		float num2 = -12f / h;
		int num3 = Vert(l + num, -1f, color);
		Vert(r + num, -1f, color);
		Vert(r + num2, h + 1f, color);
		Vert(l + num2, h + 1f, color);
		Triangle(num3, num3 + 1, num3 + 2);
		Triangle(num3 + 2, num3 + 3, num3);
	}

	private void Stroke(float x0, float y0, float x1, float y1, float nx, float ny, float half)
	{
		Color32 color = Clear(_ink);
		float num = half - _half;
		float num2 = half + _half;
		int n = _n;
		Vert(x0 - nx * num2, y0 - ny * num2, color);
		Vert(x0 - nx * num, y0 - ny * num, _ink);
		Vert(x0 + nx * num, y0 + ny * num, _ink);
		Vert(x0 + nx * num2, y0 + ny * num2, color);
		Vert(x1 - nx * num2, y1 - ny * num2, color);
		Vert(x1 - nx * num, y1 - ny * num, _ink);
		Vert(x1 + nx * num, y1 + ny * num, _ink);
		Vert(x1 + nx * num2, y1 + ny * num2, color);
		for (int i = 0; i < 3; i++)
		{
			Triangle(n + i, n + i + 1, n + i + 5);
			Triangle(n + i + 5, n + i + 4, n + i);
		}
	}

	private void Tag(float x, float y)
	{
		float num = (float)Plan.NameSize + 16f;
		float num2 = num * 0.2f;
		float num3 = Plan.TagWidth - num2;
		float num4 = y - num / 2f;
		float num5 = y + num / 2f;
		float num6 = Mathf.Sqrt(num * num + num2 * num2);
		float num7 = num / num6;
		float num8 = num2 / num6;
		float num9 = num2 * (1f + 1f / num);
		float num10 = (0f - num2) * 1f / num;
		int num11 = Vert(x - 1f + num9, num4 - 1f, _seat);
		Vert(x + num3 + 1f + num9, num4 - 1f, _seat);
		Vert(x + num3 + 1f + num10, num5 + 1f, _seat);
		Vert(x - 1f + num10, num5 + 1f, _seat);
		Triangle(num11, num11 + 1, num11 + 2);
		Triangle(num11 + 2, num11 + 3, num11);
		_cuts = 0;
		Cut(0f, num5 + 1f, 0f, 1f);
		Cut(x + num3 + 1f, num5, num7, num8);
		Dots(x + num3 - 34f, y, 40f, num / 2f + 2f, _dot, 9f, 0.75f, 0.6f, -0.35f, 0.8f, flip: false);
		_count = 0;
		float num12 = Mathf.Atan2(num8, num7);
		Turn(x + num2, num4, num12 - (float)Math.PI, -(float)Math.PI / 2f);
		Turn(x + num3 + num2, num4, -(float)Math.PI / 2f, num12);
		Turn(x + num3, num5, num12, (float)Math.PI / 2f);
		Turn(x, num5, (float)Math.PI / 2f, num12 + (float)Math.PI);
		Ring(3.5f, 4f);
	}

	private void Bubble(float l, float t, float r, float b, float rad, int tail, float root, bool right)
	{
		_count = 0;
		Outline(l, t, r, b, rad, 0, 0f);
		int num = Vert((l + r) / 2f, (t + b) / 2f, _white);
		for (int i = 0; i < _count; i++)
		{
			Vert(_px[i] + _nx[i] * 1f, _py[i] + _ny[i] * 1f, _white);
		}
		for (int j = 0; j < _count; j++)
		{
			Triangle(num, num + 1 + j, num + 1 + (j + 1) % _count);
		}
		_cuts = 0;
		for (int k = 0; k < _count; k++)
		{
			if (!(_ny[k] < -0.001f) && !(right ? (_nx[k] < -0.001f) : (_nx[k] > 0.001f)))
			{
				Cut(_px[k] + _nx[k] * 1f, _py[k] + _ny[k] * 1f, _nx[k], _ny[k]);
			}
		}
		Dots(right ? (r - 66f) : l, b - 34f, 66f, 34f, _seat, 11f, 1.15f, 0.75f, -0.95f, 0.92f, !right);
		if (tail != 0)
		{
			Tail(l, t, r, b, rad, tail, root);
		}
		_count = 0;
		Outline(l, t, r, b, rad, tail, root);
		Ring(5f, 6f);
	}

	private void Outline(float l, float t, float r, float b, float rad, int tail, float root)
	{
		Curve(r - rad, t, r, t, r, t + rad, 5);
		if (tail == 2)
		{
			Point(l, t, r, b, rad, tail, root);
		}
		Curve(r, b - rad, r, b, r - rad, b, 5);
		if (tail == 1)
		{
			Point(l, t, r, b, rad, tail, root);
		}
		Curve(l + rad, b, l, b, l, b - rad, 5);
		if (tail == 3)
		{
			Point(l, t, r, b, rad, tail, root);
		}
		Curve(l, t + rad, l, t, l + rad, t, 5);
	}

	private void Corners(float l, float t, float r, float b, float rad, int tail, float root)
	{
		float tipX = TipX;
		float tipY = TipY;
		if (tail == 1)
		{
			float num = Mathf.Clamp(tipX, l + rad + root / 2f, r - rad - root / 2f);
			_x0 = num + root / 2f;
			_y0 = b;
			_x1 = num + root * 0.1f + (tipX - num) * 0.4f;
			_y1 = b + (tipY - b) * 0.45f;
			_x2 = num - root * 0.3f + (tipX - num) * 0.2f;
			_y2 = b + (tipY - b) * 0.4f;
			_x3 = num - root / 2f;
			_y3 = b;
			return;
		}
		float num2 = Mathf.Clamp(tipY, t + rad + root / 2f, b - rad - root / 2f);
		if (tail == 2)
		{
			_x0 = r;
			_y0 = num2 - root / 2f;
			_x1 = r + (tipX - r) * 0.4f;
			_y1 = num2 - root * 0.25f + (tipY - num2) * 0.2f;
			_x2 = r + (tipX - r) * 0.45f;
			_y2 = num2 + root * 0.2f + (tipY - num2) * 0.4f;
			_x3 = r;
			_y3 = num2 + root / 2f;
		}
		else
		{
			_x0 = l;
			_y0 = num2 + root / 2f;
			_x1 = l + (tipX - l) * 0.45f;
			_y1 = num2 + root * 0.2f + (tipY - num2) * 0.4f;
			_x2 = l + (tipX - l) * 0.4f;
			_y2 = num2 - root * 0.25f + (tipY - num2) * 0.2f;
			_x3 = l;
			_y3 = num2 - root / 2f;
		}
	}

	private void Point(float l, float t, float r, float b, float rad, int tail, float root)
	{
		Corners(l, t, r, b, rad, tail, root);
		float nx = tail switch
		{
			3 => -1f, 
			2 => 1f, 
			_ => 0f, 
		};
		float ny = ((tail == 1) ? 1f : 0f);
		Sample(_x0, _y0, nx, ny);
		Curve(_x0, _y0, _x1, _y1, TipX, TipY, 8);
		float num = Mathf.Atan2(_ny[_count - 1], _nx[_count - 1]);
		float num2 = _x2 - TipX;
		float x = _y2 - TipY;
		float num3;
		for (num3 = Mathf.Atan2(0f - num2, x); num3 < num; num3 += (float)Math.PI * 2f)
		{
		}
		Turn(TipX, TipY, num, num3);
		Curve(TipX, TipY, _x2, _y2, _x3, _y3, 8);
		Sample(_x3, _y3, nx, ny);
	}

	private void Tail(float l, float t, float r, float b, float rad, int tail, float root)
	{
		Corners(l, t, r, b, rad, tail, root);
		_count = 0;
		Curve(_x0, _y0, _x1, _y1, TipX, TipY, 8);
		Curve(TipX, TipY, _x2, _y2, _x3, _y3, 8);
		int n = _n;
		for (int i = 0; i <= 8; i++)
		{
			Fill(i, l, r, b, tail);
			Fill(_count - 1 - i, l, r, b, tail);
		}
		for (int j = 0; j < 8; j++)
		{
			int num = n + j * 2;
			Triangle(num, num + 1, num + 3);
			Triangle(num + 3, num + 2, num);
		}
	}

	private void Fill(int i, float l, float r, float b, int tail)
	{
		float num = _px[i] + _nx[i] * 1f;
		float num2 = _py[i] + _ny[i] * 1f;
		switch (tail)
		{
		case 1:
			num2 = Math.Max(num2, b + 1f);
			break;
		case 2:
			num = Math.Max(num, r + 1f);
			break;
		default:
			num = Math.Min(num, l - 1f);
			break;
		}
		Vert(num, num2, _white);
	}

	private void Sample(float x, float y, float nx, float ny)
	{
		_px[_count] = x;
		_py[_count] = y;
		_nx[_count] = nx;
		_ny[_count] = ny;
		_count++;
	}

	private void Curve(float ax, float ay, float cx, float cy, float bx, float by, int steps)
	{
		for (int i = 0; i <= steps; i++)
		{
			float num = (float)i / (float)steps;
			float num2 = 1f - num;
			float num3 = num2 * (cx - ax) + num * (bx - cx);
			float num4 = num2 * (cy - ay) + num * (by - cy);
			float num5 = Mathf.Sqrt(num3 * num3 + num4 * num4);
			if (num5 < 0.0001f)
			{
				num5 = 1f;
			}
			Sample(num2 * num2 * ax + 2f * num * num2 * cx + num * num * bx, num2 * num2 * ay + 2f * num * num2 * cy + num * num * by, num4 / num5, (0f - num3) / num5);
		}
	}

	private void Turn(float x, float y, float from, float to)
	{
		int num = Math.Max(1, (int)Math.Ceiling((to - from) / 0.5236f - 0.01f));
		for (int i = 0; i <= num; i++)
		{
			float f = from + (to - from) * (float)i / (float)num;
			Sample(x, y, Mathf.Cos(f), Mathf.Sin(f));
		}
	}

	private void Ring(float wide, float drop)
	{
		Color32 color = Clear(_ink);
		int n = _n;
		for (int i = 0; i < _count; i++)
		{
			float num = _px[i];
			float num2 = _py[i];
			float num3 = _nx[i];
			float num4 = _ny[i];
			float num5 = num3 * _half;
			float num6 = num4 * _half;
			float num7 = num + num3 * wide;
			float num8 = num2 + num4 * wide + ((num4 > 0.001f) ? drop : 0f);
			Vert(num - num5, num2 - num6, color);
			Vert(num + num5, num2 + num6, _ink);
			Vert(num7 - num5, num8 - num6, _ink);
			Vert(num7 + num5, num8 + num6, color);
		}
		for (int j = 0; j < _count; j++)
		{
			int num9 = n + j * 4;
			int num10 = n + (j + 1) % _count * 4;
			for (int k = 0; k < 3; k++)
			{
				Triangle(num9 + k, num9 + k + 1, num10 + k + 1);
				Triangle(num10 + k + 1, num10 + k, num9 + k);
			}
		}
	}

	private void Cut(float x, float y, float nx, float ny)
	{
		_cx[_cuts] = nx;
		_cy[_cuts] = ny;
		_cc[_cuts] = nx * x + ny * y;
		_cuts++;
	}

	private void Dots(float x, float y, float w, float h, Color32 color, float step, float a, float b, float c, float most, bool flip)
	{
		int num = 0;
		float num2 = y;
		while (num2 <= y + h + step)
		{
			float num3 = b * (num2 - y) / h + c;
			for (float num4 = x + ((num % 2 == 1) ? (step * 0.5f) : 0f); num4 <= x + w + step; num4 += step)
			{
				float num5 = (num4 - x) / w;
				float num6 = Math.Min(most, a * (flip ? (1f - num5) : num5) + num3);
				if (num6 > 0.04f)
				{
					Dot(num4, num2, num6 * step * 0.5f, color);
				}
			}
			num2 += step * 0.5f;
			num++;
		}
	}

	private void Dot(float x, float y, float r, Color32 color)
	{
		bool flag = false;
		for (int i = 0; i < _cuts; i++)
		{
			float num = _cc[i] - _cx[i] * x - _cy[i] * y;
			if (num <= 0f - r)
			{
				return;
			}
			if (num < r + _half)
			{
				flag = true;
			}
		}
		bool flag2 = r < 3f;
		float[] array = (flag2 ? Cos6 : Cos8);
		float[] array2 = (flag2 ? Sin6 : Sin8);
		if (flag)
		{
			Color32 color2 = color;
			color2.a = (byte)(color.a / 2);
			Clipped(x, y, r + _half, color2, array, array2);
			Clipped(x, y, Math.Max(0.1f, r - _half), color, array, array2);
			return;
		}
		int num2 = array.Length;
		int num3 = Vert(x, y, color);
		Color32 color3 = Clear(color);
		float num4 = Math.Max(0f, r - _half);
		float num5 = r + _half;
		for (int j = 0; j < num2; j++)
		{
			Vert(x + array[j] * num4, y + array2[j] * num4, color);
			Vert(x + array[j] * num5, y + array2[j] * num5, color3);
		}
		for (int k = 0; k < num2; k++)
		{
			int num6 = num3 + 1 + k * 2;
			int num7 = num3 + 1 + (k + 1) % num2 * 2;
			Triangle(num3, num6, num7);
			Triangle(num6, num6 + 1, num7 + 1);
			Triangle(num7 + 1, num7, num6);
		}
	}

	private void Clipped(float x, float y, float r, Color32 color, float[] cos, float[] sin)
	{
		int num = cos.Length;
		for (int i = 0; i < num; i++)
		{
			_ax[i] = x + cos[i] * r;
			_ay[i] = y + sin[i] * r;
		}
		for (int j = 0; j < _cuts; j++)
		{
			if (num <= 2)
			{
				break;
			}
			float num2 = _cx[j];
			float num3 = _cy[j];
			float num4 = _cc[j];
			if (num4 - num2 * x - num3 * y >= r)
			{
				continue;
			}
			int num5 = 0;
			for (int k = 0; k < num; k++)
			{
				int num6 = ((k + 1 != num) ? (k + 1) : 0);
				float num7 = num4 - num2 * _ax[k] - num3 * _ay[k];
				float num8 = num4 - num2 * _ax[num6] - num3 * _ay[num6];
				if (num7 >= 0f)
				{
					_bx[num5] = _ax[k];
					_by[num5] = _ay[k];
					num5++;
				}
				if (num7 >= 0f != num8 >= 0f)
				{
					float num9 = num7 / (num7 - num8);
					_bx[num5] = _ax[k] + (_ax[num6] - _ax[k]) * num9;
					_by[num5] = _ay[k] + (_ay[num6] - _ay[k]) * num9;
					num5++;
				}
			}
			float[] ax = _ax;
			_ax = _bx;
			_bx = ax;
			ax = _ay;
			_ay = _by;
			_by = ax;
			num = num5;
		}
		if (num >= 3)
		{
			int n = _n;
			for (int l = 0; l < num; l++)
			{
				Vert(_ax[l], _ay[l], color);
			}
			for (int m = 2; m < num; m++)
			{
				Triangle(n, n + m - 1, n + m);
			}
		}
	}

	private static Color32 Clear(Color32 c)
	{
		c.a = 0;
		return c;
	}

	private int Vert(float x, float y, Color32 color)
	{
		_verts.Add(new Vector3(x, 0f - y, 0f));
		_colors.Add(color);
		_uvs.Add(Vector2.zero);
		return _n++;
	}

	private void Triangle(int a, int b, int c)
	{
		_tris.Add(a);
		_tris.Add(b);
		_tris.Add(c);
	}
}
