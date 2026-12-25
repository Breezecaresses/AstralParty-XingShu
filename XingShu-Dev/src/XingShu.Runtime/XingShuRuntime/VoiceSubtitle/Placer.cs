using System;
using System.Collections.Generic;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Placer
{
	private const float Over = 9f;

	private const float Row = 46f;

	private const float Under = 10f;

	private const float Full = 65f;

	private const float Narrowest = 520f;

	private const float Margin = 40f;

	private const float Spare = 24f;

	private readonly IMeasure _measure;

	private readonly List<Box> _walls = new List<Box>();

	private readonly List<float> _rows = new List<float>();

	private float _lastFloor = -1f;

	private Plan _wide;

	private Plan _thin;

	public static string Why = "";

	public Placer(IMeasure measure)
	{
		_measure = measure;
	}

	public Spot Below(ScreenFacts s, Shape shape, Words words, float face, Plan now)
	{
		float num = s.W / 2f;
		if (s.Zone == Zone.Big)
		{
			Spot spot = (s.HasBand ? Within(s, shape, words, face, slim: true, s.H / 2f + 240f, num - 466f, num + 198f) : null);
			if (spot == null)
			{
				return Within(s, shape, words, face, slim: true, s.H / 2f + 240f, num - 466f, num + 466f);
			}
			return spot;
		}
		if (s.Zone == Zone.Fight)
		{
			Spot spot2 = Within(s, shape, words, face, slim: false, s.H / 2f + 215f, num - 523f, num + 347f);
			if (spot2 != null)
			{
				Lift(s, spot2);
			}
			return spot2;
		}
		Spot spot3 = new Spot();
		spot3.Plan = ((now != null) ? now : Layout.Make(_measure, shape, words, slim: false, 5000f, face));
		spot3.Floor = Usual(s);
		if (Center(s, spot3))
		{
			if (Lift(s, spot3) && !Center(s, spot3))
			{
				return Search(s, shape, words, face);
			}
			if (!Blocked(s, spot3))
			{
				return spot3;
			}
		}
		return Search(s, shape, words, face);
	}

	public Plan Slim(Shape shape, Words words, float face)
	{
		return Layout.Make(_measure, shape, words, slim: true, 5000f, face);
	}

	public static float Usual(ScreenFacts s)
	{
		return Math.Min(s.H - 325f, s.HandTop - 12f);
	}

	private static bool Center(ScreenFacts s, Spot spot)
	{
		float width = spot.Plan.Width;
		spot.L = Free(s, spot.Top - 24f, spot.Floor + 10f);
		spot.R = s.W - 40f;
		spot.X = Math.Max(spot.L, Math.Min((s.W - width) / 2f, spot.R - width));
		return spot.X + width <= spot.R + 0.5f;
	}

	private Spot Within(ScreenFacts s, Shape shape, Words words, float face, bool slim, float floor, float left, float right)
	{
		Spot spot = new Spot();
		spot.Zone = s.Zone;
		spot.L = left;
		spot.R = right;
		spot.Floor = floor;
		spot.Plan = Fit(Layout.Make(_measure, shape, words, slim, 5000f, face), shape, words, face, slim, right - left);
		if (spot.Plan == null)
		{
			return null;
		}
		spot.X = Math.Max(left, Math.Min((s.W - spot.Plan.Width) / 2f, right - spot.Plan.Width));
		return spot;
	}

	private Plan Fit(Plan whole, Shape shape, Words words, float face, bool slim, float room)
	{
		if (whole.Width <= room)
		{
			return whole;
		}
		float num = room - Layout.Around(whole);
		if (num < 120f)
		{
			return null;
		}
		Plan plan = Layout.Make(_measure, shape, words, slim, num, face);
		if (!plan.Fits || !(plan.Width <= room + 1f))
		{
			return null;
		}
		return plan;
	}

	private static bool Lift(ScreenFacts s, Spot spot)
	{
		float num = spot.Floor;
		for (int i = 0; i < s.Settled.Count; i++)
		{
			Box box = s.Settled[i];
			if (box.L < spot.X + spot.Plan.Width && box.R > spot.X && box.T - 12f < num)
			{
				num = box.T - 12f;
			}
		}
		if (num >= spot.Floor)
		{
			return false;
		}
		spot.Floor = num;
		return spot.Lifted = true;
	}

	public static float Free(ScreenFacts s, float top, float bottom)
	{
		float num = 40f;
		for (int i = 0; i < s.Keep.Count; i++)
		{
			Box box = s.Keep[i];
			if (top < box.B + 4f && bottom > box.T - 4f)
			{
				num = Math.Max(num, box.R + 14f);
			}
		}
		return num;
	}

	public static bool Blocked(ScreenFacts s, Spot spot)
	{
		return Hit(s, spot) != null;
	}

	public static Box Hit(ScreenFacts s, Spot spot)
	{
		Plan plan = spot.Plan;
		float t = spot.Top - Above(plan);
		float b = spot.Floor + 10f;
		float l = spot.X - 6f;
		float r = spot.X + plan.Width + 18f;
		return First(s.Boxes, l, t, r, b) ?? First(s.Talks, l, t, r, b) ?? First(s.Keep, l, t, r, b);
	}

	public static float Above(Plan p)
	{
		if (p.Shape != 0)
		{
			if (p.Shape != Shape.Bar)
			{
				return 9f;
			}
			return Math.Max(9f, p.Face - p.Height);
		}
		return 0f;
	}

	private static bool Any(List<Box> boxes, float l, float t, float r, float b)
	{
		return First(boxes, l, t, r, b) != null;
	}

	private static Box First(List<Box> boxes, float l, float t, float r, float b)
	{
		for (int i = 0; i < boxes.Count; i++)
		{
			if (boxes[i].Hits(l, t, r, b))
			{
				return boxes[i];
			}
		}
		return null;
	}

	private Spot Search(ScreenFacts s, Shape shape, Words words, float face)
	{
		_walls.Clear();
		_walls.AddRange(s.Boxes);
		_walls.AddRange(s.Talks);
		_walls.AddRange(s.Settled);
		for (int i = 0; i < s.Keep.Count; i++)
		{
			Box box = s.Keep[i];
			_walls.Add(new Box(box.L, box.T, box.R + 2f, box.B));
		}
		float num = ((shape == Shape.Caption) ? 66f : 65f);
		float usual = Usual(s) + 10f - num;
		float num2 = ((s.AnyWindow && (!s.Big || s.Board == null)) ? (s.H - 95f) : ((s.Board != null && s.HandTop >= s.H) ? (s.H - 265f) : (Usual(s) + 10f + 0.5f)));
		_rows.Clear();
		_rows.Add(usual);
		for (int j = 0; j < _walls.Count; j++)
		{
			_rows.Add(_walls[j].B + 4f);
			_rows.Add(_walls[j].T - 4f - num);
		}
		_rows.Sort((float a, float b) => Math.Abs(a - usual).CompareTo(Math.Abs(b - usual)));
		_wide = Layout.Make(_measure, shape, words, slim: false, 5000f, face);
		_thin = Layout.Make(_measure, shape, words, slim: true, 5000f, face);
		Spot spot = null;
		float num3 = float.MaxValue;
		float num4 = float.NaN;
		for (int k = 0; k < _rows.Count; k++)
		{
			float num5 = _rows[k];
			float num6 = Math.Abs(num5 - usual);
			if (num6 - 40f >= num3)
			{
				break;
			}
			if (num5 == num4 || num5 < 16f || num5 + num > num2)
			{
				continue;
			}
			num4 = num5;
			float num7 = num6 + ((num5 < s.H * 0.3f) ? 120f : 0f) - ((Math.Abs(num5 + num - 10f - _lastFloor) < 3f) ? 40f : 0f);
			float num8 = 40f;
			float num9 = s.W - 40f;
			while (num8 < num9 && num7 < num3)
			{
				float num10 = num9;
				float val = num9;
				for (int l = 0; l < _walls.Count; l++)
				{
					Box box2 = _walls[l];
					if (!(box2.T - 2f >= num5 + num) && !(box2.B + 2f <= num5) && !(box2.R + 12f <= num8) && box2.L - 20f < num10)
					{
						num10 = Math.Max(num8, box2.L - 20f);
						val = box2.R + 12f;
					}
				}
				if (num10 - num8 >= 520f)
				{
					float num11 = Math.Min(Math.Max(s.W / 2f, num8 + 260f), num10 - 260f);
					float num12 = num7 + 0.45f * Math.Abs(num11 - s.W / 2f);
					Spot spot2 = ((num12 < num3) ? InRow(s, shape, words, face, num5 + num - 10f, num8, num10) : null);
					if (spot2 != null)
					{
						spot = spot2;
						num3 = num12;
					}
				}
				num8 = Math.Max(val, num8 + 1f);
			}
		}
		if (spot != null)
		{
			_lastFloor = spot.Floor;
		}
		return spot;
	}

	private Spot InRow(ScreenFacts s, Shape shape, Words words, float face, float floor, float left, float right)
	{
		Spot spot = new Spot();
		spot.Lane = true;
		spot.L = left;
		spot.R = right;
		spot.Floor = floor;
		Plan plan = Fit(_wide, shape, words, face, slim: false, right - left);
		Plan plan2 = Fit(_thin, shape, words, face, slim: true, right - left);
		if (plan != null && plan.Rows.Length == 1 && plan.Small.Length < 2 && Clear(s, spot, plan))
		{
			return spot;
		}
		if (plan2 != null && !plan2.Shrunk && Clear(s, spot, plan2))
		{
			return spot;
		}
		if (plan != null && plan.Rows.Length == 2 && Clear(s, spot, plan))
		{
			return spot;
		}
		if (plan2 == null || !Clear(s, spot, plan2))
		{
			return null;
		}
		return spot;
	}

	private bool Clear(ScreenFacts s, Spot spot, Plan p)
	{
		spot.Plan = p;
		spot.X = Math.Max(spot.L, Math.Min((s.W - p.Width) / 2f, spot.R - p.Width));
		float num = spot.Top - Above(p);
		if (num >= 8f)
		{
			return !Any(_walls, spot.X - 6f, num, spot.X + p.Width + 18f, spot.Floor + 10f);
		}
		return false;
	}

	public static float SideEnd(ScreenFacts s)
	{
		return s.SideRight - 3.4f;
	}

	public bool Beside(ScreenFacts s, Spot spot, Words words, float face, out float floor)
	{
		float from = ((spot.Plan == null) ? float.MaxValue : spot.Floor);
		if (spot.Plan == null || (s.SideLow && spot.Plan.Shape == Shape.Side))
		{
			spot.Plan = SidePlan(s, words, face, s.SideLow);
		}
		floor = BesideFloor(s, spot.Plan, from);
		if (float.IsNaN(floor) && spot.Plan.Shape == Shape.Side)
		{
			Plan plan = SidePlan(s, words, face, low: true);
			floor = BesideFloor(s, plan, from);
			if (!float.IsNaN(floor))
			{
				spot.Plan = plan;
			}
		}
		spot.X = SideEnd(s) - 12f - spot.Plan.Width;
		return !float.IsNaN(floor);
	}

	private Plan SidePlan(ScreenFacts s, Words words, float face, bool low)
	{
		if (!low)
		{
			return Layout.Make(_measure, Shape.Side, words, slim: false, 430f, face);
		}
		return Layout.Make(_measure, Shape.SideLow, words, slim: true, SideEnd(s) - 12f - s.SideEdge - 5f, face);
	}

	public static float BesideFloor(ScreenFacts s, Plan p, float from)
	{
		if (!p.Fits)
		{
			return float.NaN;
		}
		float num = ((from == float.MaxValue) ? s.SideBottom : Math.Min(s.SideBottom, from + 10f));
		float talkTop = s.TalkTop;
		float num2 = SideLimit(s);
		if (talkTop < s.SideBottom)
		{
			num = Math.Min(num, talkTop - 6f);
		}
		float num3 = p.Height + 10f + ((p.Shape == Shape.Side) ? 34f : 5f);
		float num4 = SideEnd(s) + 6f;
		float l = num4 - 24f - p.Width;
		if (s.HasBand && num - num3 < s.BandBottom - 8f && num > s.BandTop)
		{
			num = s.BandTop - 6f;
		}
		for (int i = 0; i < s.Boxes.Count; i++)
		{
			if (!(num >= num2))
			{
				break;
			}
			if (s.Boxes[i].Hits(l, num - num3, num4, num))
			{
				num = s.Boxes[i].T - 6f;
				i = -1;
			}
		}
		if (!(num < num2))
		{
			return num - 10f;
		}
		return float.NaN;
	}

	public static float SideLimit(ScreenFacts s)
	{
		return s.H / 2f - 60f;
	}

	public Spot Head(ScreenFacts s, Words words, float x, float y, bool dice = false)
	{
		if (!Open(s))
		{
			return null;
		}
		Spot spot = new Spot();
		spot.Dice = dice;
		spot.Plan = Layout.Make(_measure, Shape.Bubble, words, slim: false, 460f, 0f);
		if (!Follow(s, spot, x, y, 24f))
		{
			return null;
		}
		return spot;
	}

	public Spot Cheek(ScreenFacts s, Line line, int side)
	{
		if (!Open(s))
		{
			return null;
		}
		Spot spot = new Spot();
		spot.Side = side;
		spot.Dice = line.Dice;
		spot.Plan = Layout.Make(_measure, Shape.Duel, line.Words, slim: false, 460f, 0f);
		if (!NextTo(s, spot, line, 24f))
		{
			return null;
		}
		return spot;
	}

	public float Reach(Words words)
	{
		return 34f + Layout.Make(_measure, Shape.Bubble, words, slim: false, 460f, 0f).Height + 28f;
	}

	public static bool Follow(ScreenFacts s, Spot spot, float x, float y, float spare = 0f)
	{
		Plan plan = spot.Plan;
		if (!Open(s))
		{
			return false;
		}
		spot.Floor = y - 34f;
		float top = spot.Top;
		spot.L = Free(s, top - 26f, spot.Floor + 12f) + 12f;
		spot.R = s.W - 84f;
		spot.X = Math.Max(spot.L, Math.Min(x - plan.Width / 2f, spot.R - plan.Width));
		if (Behind(s, x, y - 100f, y + 40f))
		{
			return false;
		}
		if (top < Ceiling(s, spot) + spare)
		{
			return No("上面放不下");
		}
		if (spot.X + plan.Width > spot.R + 0.5f)
		{
			return No("左右放不下");
		}
		if (spot.Floor > Math.Min(s.HandTop, s.H - 250f))
		{
			return No("太靠下");
		}
		return Bare(s, spot.X - 18f, top - 28f, spot.X + plan.Width + 6f, spot.Floor + 12f);
	}

	public static bool NextTo(ScreenFacts s, Spot spot, Line line, float spare = 0f)
	{
		Plan plan = spot.Plan;
		if (!Open(s))
		{
			return false;
		}
		float faceX = line.FaceX;
		float faceY = line.FaceY;
		if (!(line.FaceHalf > 0f))
		{
			return No("看不到脸");
		}
		if (Behind(s, faceX, faceY - 60f, faceY + 60f))
		{
			return false;
		}
		spot.Floor = Math.Max(faceY + plan.Height / 2f, Ceiling(s, spot) + plan.Height);
		Box plate = line.Plate;
		if (plate != null && spot.Top - 33f < plate.B)
		{
			float val = (plate.L + plate.R) / 2f - faceX;
			val = (float)spot.Side * Math.Max(Math.Min(0f, line.Lean) - 12f, Math.Min(Math.Max(0f, line.Lean) + 12f, val));
			spot.Out = Math.Max(spot.Out, (plate.R - plate.L) / 2f + val + ((spot.Side > 0) ? 21f : 11f) - 40f);
		}
		spot.X = ((spot.Side > 0) ? (Tip(spot, line) + 40f) : (Tip(spot, line) - 40f - plan.Width));
		spot.L = Free(s, spot.Top - 26f, spot.Floor + 12f) + 12f;
		spot.R = s.W - 84f;
		if (faceY < spot.Top + 4f + spare / 2f)
		{
			return No("上面放不下");
		}
		if (spot.X < spot.L + spare || spot.X + plan.Width > spot.R - spare)
		{
			return No("左右放不下");
		}
		if (spot.Floor > Math.Min(s.HandTop, s.H - 250f) - spare)
		{
			return No("太靠下");
		}
		Box box = Around(spot);
		return Bare(s, box.L, box.T, box.R, box.B);
	}

	public static float Tip(Spot spot, Line line)
	{
		return line.FaceX + (float)spot.Side * Math.Max(line.FaceHalf, spot.Out);
	}

	public static Box Around(Spot o)
	{
		return new Box(o.X - ((o.Side > 0) ? 46f : 18f), o.Top - 28f, o.X + o.Plan.Width + ((o.Side < 0) ? 46f : 6f), o.Floor + ((o.Side == 0) ? 34f : 12f));
	}

	private static bool No(string why)
	{
		Why = why;
		return false;
	}

	private static bool Open(ScreenFacts s)
	{
		if (s.AnyWindow || s.Zone != 0)
		{
			return No("有窗口或者大牌挡着");
		}
		return true;
	}

	private static bool Behind(ScreenFacts s, float x, float t, float b)
	{
		if (x <= Free(s, t, b) || x > s.W - 40f)
		{
			return !No("人被挡住，或者快出画面了");
		}
		return false;
	}

	private static float Ceiling(ScreenFacts s, Spot spot)
	{
		if (!s.BigWords && !spot.Dice)
		{
			return 200f;
		}
		return 304f;
	}

	private static bool Bare(ScreenFacts s, float l, float t, float r, float b)
	{
		if (Any(s.Boxes, l, t, r, b) || Any(s.Talks, l, t, r, b) || (s.Board != null && s.Board.Hits(l, t, r, b)))
		{
			return No("会盖住别的东西");
		}
		return true;
	}

	public Spot Duel(ScreenFacts s, Words words, bool attacker)
	{
		Spot spot = new Spot();
		spot.Zone = Zone.Fight;
		Plan plan = (spot.Plan = Layout.Make(_measure, Shape.Duel, words, slim: false, 460f, 0f));
		float num = s.W / 2f + (attacker ? (-329f) : 329f);
		spot.L = s.W / 2f - 289f;
		spot.R = s.W / 2f + 289f;
		spot.X = (attacker ? (num + 40f) : (num - 40f - plan.Width));
		spot.Floor = s.H / 2f - 12f + plan.Height / 2f;
		return spot;
	}
}
