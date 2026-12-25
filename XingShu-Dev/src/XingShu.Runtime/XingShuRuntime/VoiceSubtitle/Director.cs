using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Director
{
	private const float Settle = 0.1f;

	private const float PopIn = 0.16f;

	private const float PopOut = 0.12f;

	private const float Slide = 0.14f;

	private const float Worth = 0.5f;

	private const float Enough = 1f;

	private const float CoverTime = 0.25f;

	private readonly Placer _placer;

	private readonly IHeads _heads;

	private readonly Action<string> _log;

	private readonly List<Line> _waiting = new List<Line>();

	private readonly ScreenFacts _bare = new ScreenFacts();

	private float _now;

	private readonly List<string> _skipped = new List<string>();

	private int _shown;

	public readonly List<Line> Lines = new List<Line>();

	public bool Busy
	{
		get
		{
			if (Lines.Count <= 0)
			{
				return _waiting.Count > 0;
			}
			return true;
		}
	}

	public Director(Placer placer, IHeads heads, Action<string> log)
	{
		_placer = placer;
		_heads = heads;
		_log = log;
	}

	public bool Ready(float now)
	{
		for (int i = 0; i < _waiting.Count; i++)
		{
			if (now >= _waiting[i].Due)
			{
				return true;
			}
		}
		return false;
	}

	public void Say(Line line, float now)
	{
		line.Due = (line.Sample ? now : (now + 0.1f));
		line.Until = now + Layout.Stay(line.Words.Zh, line.Voice);
		_waiting.Add(line);
	}

	public bool Has(Line line)
	{
		if (!_waiting.Contains(line))
		{
			if (Lines.Contains(line))
			{
				return !line.Leaving;
			}
			return false;
		}
		return true;
	}

	public bool Speaking(Look look, bool paired)
	{
		for (int i = 0; i < _waiting.Count; i++)
		{
			if (!_waiting[i].Sample && _waiting[i].Look == look && _waiting[i].Paired == paired)
			{
				return true;
			}
		}
		for (int j = 0; j < Lines.Count; j++)
		{
			if (!Lines[j].Sample && !Lines[j].Leaving && Lines[j].Look == look && Lines[j].Paired == paired)
			{
				return true;
			}
		}
		return false;
	}

	public void Hold(Line line, float until)
	{
		line.Until = until;
	}

	public void Clear(string why = "离开对局或者停用")
	{
		for (int i = 0; i < Lines.Count; i++)
		{
			Gone(Lines[i], why);
		}
		Lines.Clear();
		_waiting.Clear();
	}

	public void Remove(bool samples, string why)
	{
		for (int num = Lines.Count - 1; num >= 0; num--)
		{
			if (Lines[num].Sample == samples)
			{
				Gone(Lines[num], why);
				Lines.RemoveAt(num);
			}
		}
		for (int num2 = _waiting.Count - 1; num2 >= 0; num2--)
		{
			if (_waiting[num2].Sample == samples)
			{
				if (!samples)
				{
					Skip(why, _waiting[num2].Words.Zh);
				}
				_waiting.RemoveAt(num2);
			}
		}
	}

	public void Tick(float now, float dt, ScreenFacts s, bool fresh)
	{
		_now = now;
		s.CopyBare(_bare);
		if (s.Silent)
		{
			Remove(samples: false, "剧情、教程或加载画面");
		}
		for (int i = 0; i < _waiting.Count; i++)
		{
			if (!(now < _waiting[i].Due))
			{
				Line line = _waiting[i];
				_waiting.RemoveAt(i--);
				Start(line, line.Sample ? _bare : s);
			}
		}
		for (int num = Lines.Count - 1; num >= 0; num--)
		{
			Line line2 = Lines[num];
			if (!line2.Leaving && now >= line2.Until)
			{
				Leave(line2, now: false, "说完了");
			}
			if (line2.Leaving && now - line2.LeftAt >= 0.12f)
			{
				Lines.RemoveAt(num);
			}
		}
		for (int j = 0; j < Lines.Count; j++)
		{
			Line line3 = Lines[j];
			if (!line3.Leaving && !line3.Sample)
			{
				if (line3.Home == Home.Side)
				{
					Beside(line3, s);
				}
				else if (line3.Home == Home.Duel && (!s.Fight || s.Clash))
				{
					line3.Lost = true;
				}
				else if (line3.Home == Home.Below)
				{
					Watch(line3, s, dt, fresh, IsNewest(line3, Home.Below));
				}
				if (line3.Lost && !Sidestep(line3, s))
				{
					Fall(line3, s, Shape.Fallen);
				}
			}
		}
		Drop();
		Queue(s);
		for (int k = 0; k < Lines.Count; k++)
		{
			Pose(Lines[k]);
		}
	}

	public void Follow(ScreenFacts s)
	{
		for (int i = 0; i < Lines.Count; i++)
		{
			Line line = Lines[i];
			if (line.Home == Home.Head && !line.Lost && !line.Sample)
			{
				bool flag = line.Spot.Side == 0;
				float x;
				float y;
				bool flag2 = _heads.Find(line, out x, out y);
				bool flag3 = flag2 && (flag ? Placer.Follow(s, line.Spot, x, y) : Placer.NextTo(s, line.Spot, line));
				if (flag3 && (line.Leaving || !Touching(line)))
				{
					Aim(line, x, y);
				}
				else if (!line.Leaving)
				{
					line.Lost = true;
					line.Why = ((!flag2) ? "看不到人" : ((!flag3) ? Placer.Why : "碰到了下方那句"));
				}
			}
		}
	}

	private void Start(Line line, ScreenFacts s)
	{
		if (s.Silent)
		{
			return;
		}
		for (int num = Lines.Count - 1; num >= 0; num--)
		{
			if (Lines[num].Sample || object.Equals(Lines[num].Owner, line.Owner))
			{
				Gone(Lines[num], "同一个人说了下一句");
				Lines.RemoveAt(num);
			}
		}
		line.Born = (line.Shown = _now);
		bool flag = (line.Look == Look.Side && ToSide(line, s)) || (line.Look == Look.Bubble && ToHead(line, s, above: true));
		if (line.Why.Length > 0 && !line.Sample)
		{
			_log("没放头顶|" + line.Why + "|" + Measured(line, s) + line.Words.Zh);
		}
		if (flag)
		{
			Lines.Add(line);
			Note(line, s, "出现");
		}
		else if (ToBelow(line, s, ShapeOf(line), line.Brief ? _placer.Slim(ShapeOf(line), line.Words, line.FaceWidth) : null, slide: false))
		{
			Lines.Add(line);
			Note(line, s, "出现");
		}
		else
		{
			_skipped.Add("没有地方");
			_log("没有地方显示这一句：" + line.Words.Zh + "，" + Describe(s));
		}
	}

	private static Shape ShapeOf(Line line)
	{
		if (line.Look != 0)
		{
			if (line.Look != Look.Bubble)
			{
				return Shape.Bar;
			}
			return Shape.Fallen;
		}
		return Shape.Caption;
	}

	private bool ToSide(Line line, ScreenFacts s)
	{
		Spot spot = new Spot();
		int num = Fence(Home.Side, line, s);
		bool flag = _placer.Beside(s, spot, line.Words, line.FaceWidth, out spot.Floor);
		s.Boxes.RemoveRange(num, s.Boxes.Count - num);
		if (!flag)
		{
			return false;
		}
		int num2 = Lines.Count - 1;
		while (num2 >= 0 && !spot.Plan.Slim)
		{
			Line line2 = Lines[num2];
			if (line2.Home == Home.Side && !line2.Leaving && !line2.Sample)
			{
				float num3 = Math.Min(line2.Spot.Floor, spot.Top - spot.Plan.Gap);
				if (!(line2.Until - _now >= 0.5f) || !(num3 < line2.Spot.Floor) || !float.IsNaN(Placer.BesideFloor(s, line2.Spot.Plan, num3)))
				{
					break;
				}
				return false;
			}
			num2--;
		}
		line.Home = Home.Side;
		line.Spot = spot;
		Jump(line);
		return true;
	}

	private bool ToHead(Line line, ScreenFacts s, bool above)
	{
		line.Why = "";
		float x;
		float y;
		if (line.Corner > 0 && s.Fight)
		{
			if (line.Grounded || s.Clash)
			{
				return Not(line, "两人冲到中间了，或者人要倒下");
			}
			Spot spot = _placer.Duel(s, line.Words, line.Corner == 1);
			x = s.W / 2f + ((line.Corner == 1) ? (-329f) : 329f);
			y = s.H / 2f;
			if (Crowded(line, spot))
			{
				return Not(line, "和别的气泡挤在一起");
			}
			line.Home = Home.Duel;
			line.Spot = spot;
			Point(line, x, y);
			return true;
		}
		if (line.Sample)
		{
			x = s.W / 2f;
			y = Placer.Usual(s) + 34f;
		}
		else
		{
			if (line.Grounded)
			{
				return Not(line, "人要倒下、挪开，或者马上要开窗口");
			}
			line.Need = _placer.Reach(line.Words);
			if (!_heads.Find(line, out x, out y))
			{
				return Not(line, "看不到人");
			}
			if (above && line.Dice && y - line.Need < line.Numbers)
			{
				above = false;
				line.Why = "头上可能要冒步数";
			}
		}
		int num = Fence(Home.Head, line, s);
		Spot spot2 = (above ? Fits(line, _placer.Head(s, line.Words, x, y, line.Dice), "") : null);
		if (spot2 == null && !line.Sample)
		{
			Spot spot3 = Fits(line, _placer.Cheek(s, line, 1), "；右边");
			int num2 = ((spot3 == null) ? 9 : _heads.Faces(line, Placer.Around(spot3)));
			Spot spot4 = ((num2 == 0) ? null : Fits(line, _placer.Cheek(s, line, -1), "；左边"));
			spot2 = ((spot4 != null && _heads.Faces(line, Placer.Around(spot4)) < num2) ? spot4 : spot3);
		}
		s.Boxes.RemoveRange(num, s.Boxes.Count - num);
		if (spot2 == null)
		{
			return false;
		}
		line.Home = Home.Head;
		line.Spot = spot2;
		Aim(line, x, y);
		return true;
	}

	private Spot Fits(Line line, Spot spot, string where)
	{
		if (spot != null && !Crowded(line, spot))
		{
			return spot;
		}
		line.Why = line.Why + where + ((spot == null) ? Placer.Why : "和别的气泡挤在一起");
		return null;
	}

	private static bool Not(Line line, string why)
	{
		line.Why = why;
		return false;
	}

	private bool Sidestep(Line line, ScreenFacts s)
	{
		if (line.Home != Home.Head)
		{
			return false;
		}
		string text = line.Why;
		line.Why = "";
		bool flag = line.Spot.Side == 0 && line.Until - _now >= 0.5f && ToHead(line, s, above: false);
		if (line.Why.Length > 0 && line.Why[0] == '；')
		{
			text += line.Why;
		}
		_log("离开头顶|" + text + "|" + Measured(line, s) + line.Words.Zh);
		if (!flag)
		{
			return false;
		}
		line.Lost = false;
		line.Born = _now;
		Note(line, s, "改到旁边");
		return true;
	}

	private bool Crowded(Line line, Spot spot)
	{
		for (int i = 0; i < Lines.Count; i++)
		{
			Line line2 = Lines[i];
			if (line2 != line && line2.Home != Home.Side && !line2.Leaving)
			{
				Box box = Placer.Around(spot);
				if (Placer.Around(line2.Spot).Hits(box.L, box.T, box.R, box.B))
				{
					return true;
				}
			}
		}
		return false;
	}

	private bool ToBelow(Line line, ScreenFacts s, Shape shape, Plan now, bool slide)
	{
		int num = Fence(Home.Below, line, s);
		Spot spot = _placer.Below(s, shape, line.Words, line.FaceWidth, now);
		s.Boxes.RemoveRange(num, s.Boxes.Count - num);
		if (spot == null)
		{
			return false;
		}
		line.Home = Home.Below;
		line.Spot = spot;
		line.Mid = spot.X;
		if (slide)
		{
			Go(line, s);
		}
		else
		{
			Jump(line);
		}
		return true;
	}

	private int Fence(Home home, Line line, ScreenFacts s)
	{
		int count = s.Boxes.Count;
		for (int i = 0; i < Lines.Count; i++)
		{
			if (line.Sample)
			{
				break;
			}
			Line line2 = Lines[i];
			if (line2 != line && !line2.Leaving && !line2.Sample && line2.Home != home && line2.Home != Home.Duel)
			{
				Spot spot = line2.Spot;
				Box box = Placer.Around(spot);
				s.Boxes.Add(new Box(box.L, spot.Top - 34f, Math.Max(box.R, spot.X + spot.Plan.Width + 18f), (line2.Home == Home.Head) ? box.B : (spot.Floor + 10f)));
			}
		}
		return count;
	}

	private bool Touching(Line line)
	{
		Spot spot = line.Spot;
		float num = spot.X - ((spot.Side > 0) ? 46f : 6f);
		float num2 = spot.X + spot.Plan.Width + ((spot.Side < 0) ? 46f : 6f);
		float num3 = spot.Floor + ((spot.Side == 0) ? 34f : 12f);
		for (int i = 0; i < Lines.Count; i++)
		{
			Line line2 = Lines[i];
			if (line2.Home == Home.Below && !line2.Leaving)
			{
				Spot spot2 = line2.Spot;
				if (num < spot2.X + spot2.Plan.Width && num2 > spot2.X && spot.Top - 14f < spot2.Floor + 8f && num3 > spot2.Top - 8f)
				{
					return true;
				}
			}
		}
		return false;
	}

	private void Watch(Line line, ScreenFacts s, float dt, bool fresh, bool newest)
	{
		if (Under(line, s, dt))
		{
			if (line.Until - _now >= 0.5f)
			{
				Again(line, s, "被手牌压住");
				return;
			}
			if (s.Fight)
			{
				Leave(line, now: false, "被手牌压住，又快说完了");
				return;
			}
		}
		if (!fresh)
		{
			return;
		}
		if (line.Spot.Zone != s.Zone)
		{
			if (s.Zone != 0)
			{
				Again(line, s, "换了画面");
				return;
			}
			line.Spot.Zone = Zone.Usual;
		}
		if (s.Zone == Zone.Usual && Placer.Blocked(s, line.Spot))
		{
			if (newest)
			{
				Again(line, s, "碰到了别的东西");
			}
			else
			{
				Leave(line, now: false, "碰到了别的东西，又不是最新的一句");
			}
		}
	}

	private bool Under(Line line, ScreenFacts s, float dt)
	{
		if (line.Spot.Lifted || s.Zone == Zone.Big)
		{
			line.Covered = 0f;
			return false;
		}
		bool flag = false;
		bool flag2 = false;
		Spot spot = line.Spot;
		for (int i = 0; i < s.Raised.Count; i++)
		{
			if (s.Raised[i].Hits(spot.X, spot.Top, spot.X + spot.Plan.Width, spot.Floor))
			{
				flag2 = true;
				flag |= s.Settled[i].T - 12f < spot.Floor;
			}
		}
		if (flag2)
		{
			line.Hidden += dt;
		}
		if (flag)
		{
			line.Covered += dt;
			line.CoverSeen = _now;
		}
		else if (_now - line.CoverSeen > 0.1f)
		{
			line.Covered = 0f;
		}
		if (flag)
		{
			return line.Covered >= (s.Fight ? 0f : 0.25f);
		}
		return false;
	}

	private void Again(Line line, ScreenFacts s, string why)
	{
		if (line.Until - _now < 0.5f || line.Moves >= 3)
		{
			Leave(line, now: false, why + "，又快说完了或者挪过三次");
			return;
		}
		Plan plan = line.Spot.Plan;
		if (!ToBelow(line, s, plan.Shape, plan, _now - line.Born >= 0.2f))
		{
			Leave(line, now: false, why + "，没有别的地方");
			return;
		}
		line.Moves++;
		Note(line, s, why);
	}

	private void Fall(Line line, ScreenFacts s, Shape shape)
	{
		line.Lost = false;
		float num = line.Until - _now;
		if ((_now - line.Shown >= 1f && num < 1f) || num < 0.5f || !ToBelow(line, s, shape, null, slide: false))
		{
			Leave(line, now: true, "原来的地方没有了，下方也放不下或者快说完了");
			return;
		}
		line.Born = _now;
		Note(line, s, "改到下方");
	}

	private void Beside(Line line, ScreenFacts s)
	{
		int num = Fence(Home.Side, line, s);
		float floor;
		bool flag = _placer.Beside(s, line.Spot, line.Words, line.FaceWidth, out floor);
		s.Boxes.RemoveRange(num, s.Boxes.Count - num);
		if (!flag)
		{
			Fall(line, s, Shape.Bar);
			return;
		}
		if (floor < line.Spot.Floor - 0.5f)
		{
			float num2 = Placer.SideLimit(s) - 10f;
			line.Spot.Floor = ((++line.Pushes < 2 || float.IsNaN(Placer.BesideFloor(s, line.Spot.Plan, num2))) ? floor : num2);
			Jump(line);
			Note(line, s, "往上让");
		}
		line.ShowX = line.Spot.X;
	}

	private bool IsNewest(Line line, Home home)
	{
		for (int num = Lines.Count - 1; num >= 0; num--)
		{
			if (Lines[num].Home == home && !Lines[num].Leaving)
			{
				return Lines[num] == line;
			}
		}
		return false;
	}

	private void Drop()
	{
		for (int i = 0; i < 2; i++)
		{
			Home home = ((i != 0) ? Home.Side : Home.Below);
			int num = 0;
			bool flag = false;
			for (int num2 = Lines.Count - 1; num2 >= 0; num2--)
			{
				Line line = Lines[num2];
				if (line.Home == home)
				{
					if (num >= 2 || (num == 1 && flag))
					{
						Gone(line, "地方留给新的一句");
						Lines.RemoveAt(num2);
					}
					else if (!line.Leaving)
					{
						if (num == 0)
						{
							flag = line.Spot.Plan.Slim || line.Spot.Lifted;
						}
						num++;
					}
				}
			}
		}
	}

	private void Queue(ScreenFacts s)
	{
		float val = float.MaxValue;
		int num = 0;
		for (int i = 0; i < Lines.Count; i++)
		{
			if (Lines[i].Home == Home.Below && !Lines[i].Leaving)
			{
				val = Math.Min(val, Lines[i].Mid);
				num++;
			}
		}
		Line line = null;
		Line line2 = null;
		for (int num2 = Lines.Count - 1; num2 >= 0; num2--)
		{
			Line line3 = Lines[num2];
			if (line3.Leaving || line3.Home == Home.Head || line3.Home == Home.Duel)
			{
				continue;
			}
			Line line4 = ((line3.Home == Home.Below) ? line : line2);
			if (line3.Home == Home.Below)
			{
				line = line3;
			}
			else
			{
				line2 = line3;
			}
			Spot spot = line3.Spot;
			float num3 = ((line4 == null) ? spot.Floor : Math.Min(spot.Floor, line4.Spot.Top - line4.Spot.Plan.Gap));
			float num4 = spot.X;
			if (line3.Home == Home.Side && num3 < spot.Floor)
			{
				num3 = Placer.BesideFloor(s, spot.Plan, num3);
				if (float.IsNaN(num3))
				{
					Leave(line3, now: true, "让上去的地方有东西");
					continue;
				}
			}
			if (line3.Home == Home.Below && num > 1)
			{
				float width = spot.Plan.Width;
				float val2 = ((spot.Zone == Zone.Usual && !spot.Lane) ? Placer.Free(s, num3 - spot.Plan.Height - 24f, num3 + 10f) : spot.L);
				num4 = Math.Max(val2, Math.Min(val, spot.R - width));
				if (num4 != spot.X && Covers(s, spot, num4, num3))
				{
					num4 = spot.X;
				}
			}
			if (num3 != spot.Floor || num4 != spot.X)
			{
				bool flag = num3 < spot.Floor;
				spot.Floor = num3;
				spot.X = num4;
				if (line3.Home == Home.Side || _now - line3.Born < 0.2f)
				{
					Jump(line3);
				}
				else
				{
					Go(line3, s);
				}
				if (flag && (spot.Top < s.H * 0.28f || (line3.Home == Home.Below && spot.Zone == Zone.Usual && Placer.Blocked(s, spot))))
				{
					Leave(line3, now: true, "让上去的地方有东西，或者太靠上");
				}
				else if (flag)
				{
					Note(line3, s, "往上让");
				}
			}
		}
	}

	private static bool Covers(ScreenFacts s, Spot spot, float x, float floor)
	{
		float x2 = spot.X;
		float floor2 = spot.Floor;
		bool flag = false;
		for (int i = 0; i < s.Settled.Count; i++)
		{
			if (spot.Lifted)
			{
				break;
			}
			flag |= s.Settled[i].T - 12f < floor && s.Settled[i].L < x + spot.Plan.Width && s.Settled[i].R > x;
		}
		if (flag || spot.Zone != 0 || s.Zone != 0)
		{
			return flag;
		}
		spot.X = x;
		spot.Floor = floor;
		flag = Placer.Blocked(s, spot);
		spot.X = x2;
		spot.Floor = floor2;
		return flag;
	}

	private void Leave(Line line, bool now, string why)
	{
		Gone(line, why);
		line.Leaving = true;
		line.LeftAt = (now ? (_now - 0.12f) : _now);
	}

	private static void Jump(Line line)
	{
		line.MovedAt = -9f;
		line.ShowX = line.Spot.X;
		line.ShowFloor = line.Spot.Floor;
	}

	private void Go(Line line, ScreenFacts s)
	{
		Plan plan = line.Spot.Plan;
		line.FromX = Math.Min(line.ShowX, s.W - 18f - plan.Width);
		line.FromFloor = Math.Max(line.ShowFloor, Math.Min(line.Spot.Floor, plan.Height + Placer.Above(plan) + 8f));
		line.MovedAt = _now;
	}

	private static void Aim(Line line, float x, float y)
	{
		if (line.Spot.Side == 0)
		{
			Point(line, x, y);
		}
		else
		{
			Point(line, Placer.Tip(line.Spot, line), line.FaceY);
		}
	}

	private static void Point(Line line, float x, float y)
	{
		Jump(line);
		line.X = line.Spot.X;
		line.Y = line.Spot.Top;
		line.TipX = x - line.X;
		line.TipY = y - line.Y;
		line.PivotX = line.TipX;
		line.PivotY = line.TipY;
	}

	private void Pose(Line line)
	{
		Plan plan = line.Spot.Plan;
		float num = Math.Min(1f, (_now - line.MovedAt) / 0.14f);
		float num2 = 1f - (1f - num) * (1f - num);
		if (num < 1f)
		{
			line.ShowX = line.FromX + (line.Spot.X - line.FromX) * num2;
			line.ShowFloor = line.FromFloor + (line.Spot.Floor - line.FromFloor) * num2;
		}
		else
		{
			Jump(line);
		}
		line.X = line.ShowX;
		line.Y = line.ShowFloor - plan.Height;
		bool flag = true;
		float num3;
		float num4;
		switch (plan.Shape)
		{
		case Shape.Caption:
			num3 = -1.2f;
			num4 = 0.8f;
			line.PivotX = plan.Width / 2f;
			line.PivotY = plan.Height - 27f - 36f * (float)plan.Small.Length;
			break;
		case Shape.Bubble:
		case Shape.Duel:
			num3 = 4f;
			num4 = 0.5f;
			flag = false;
			break;
		case Shape.Side:
		case Shape.SideLow:
			num3 = 3f;
			num4 = 0.7f;
			flag = false;
			line.PivotX = plan.Width + 12f - 40f;
			line.PivotY = plan.Height / 2f;
			break;
		default:
			num3 = ((plan.Shape == Shape.Bar) ? (-0.8f) : (-1f));
			num4 = 0.84f;
			line.PivotX = plan.Width / 2f;
			line.PivotY = plan.Height / 2f;
			break;
		}
		float num5 = Math.Min(1f, (_now - line.Born) / 0.16f);
		float num6 = num5 - 1f;
		float num7 = ((num5 < 1f) ? (num4 + (1f - num4) * (1f + 2.70158f * num6 * num6 * num6 + 1.70158f * num6 * num6)) : 1f);
		float num8 = (line.Leaving ? Math.Min(1f, (_now - line.LeftAt) / 0.12f) : 0f);
		float num9 = Math.Max(0.001f, 1f - num8 * num8);
		line.ScaleX = num7 * (flag ? 1f : num9);
		line.ScaleY = num7 * num9;
		line.Turn = num3 * (1f - num5);
	}

	public void Skip(string why, string text)
	{
		_skipped.Add(why);
		_log("不显示|" + why + "|" + text);
	}

	public string Total()
	{
		string text = "显示 " + _shown + " 句，没有显示 " + _skipped.Count + " 句";
		string text2 = "";
		while (_skipped.Count > 0)
		{
			string text3 = _skipped[0];
			int count = _skipped.Count;
			for (int num = count - 1; num >= 0; num--)
			{
				if (_skipped[num] == text3)
				{
					_skipped.RemoveAt(num);
				}
			}
			object obj = text2;
			text2 = string.Concat(obj, (text2.Length > 0) ? "；" : "（", text3, " ", count - _skipped.Count);
		}
		_shown = 0;
		if (text2.Length <= 0)
		{
			return text;
		}
		return text + text2 + "）";
	}

	private void Note(Line line, ScreenFacts s, string what)
	{
		if (!line.Sample)
		{
			if (what == "出现")
			{
				_shown++;
			}
			Plan plan = line.Spot.Plan;
			Box box = Placer.Hit(s, line.Spot);
			_log(string.Concat("字幕|", what, "|", plan.Shape, plan.Slim ? " 矮" : "", plan.Shrunk ? (" 缩字 " + plan.Size) : "", " ", plan.Rows.Length, "+", plan.Small.Length, " 行|左 ", (int)line.Spot.X, " 下 ", (int)line.Spot.Floor, " 宽 ", (int)plan.Width, line.Spot.Lane ? " 找的空行" : "", line.Spot.Lifted ? " 让开手牌" : "", (box == null) ? "" : (" 压着东西 " + Text(box)), " 座位 ", line.Seat, (line.Home == Home.Head) ? (" 尖 " + (int)(line.X + line.TipX) + "," + (int)(line.Y + line.TipY) + " " + line.From) : "", "|", Describe(s), "|", line.Words.Zh));
		}
	}

	private void Gone(Line line, string why)
	{
		if (!line.Sample && !line.Told)
		{
			line.Told = true;
			_log("字幕|收起|" + why + "|停了 " + Num(_now - line.Shown) + " 秒，该停 " + Num(line.Until - line.Shown) + " 秒，被手牌压着 " + Num(line.Hidden) + " 秒|" + line.Words.Zh);
		}
	}

	private static string Num(float value)
	{
		return value.ToString("0.0", CultureInfo.InvariantCulture);
	}

	private static string Text(Box b)
	{
		return (int)b.L + "," + (int)b.T + "-" + (int)b.R + "," + (int)b.B;
	}

	private static string Measured(Line line, ScreenFacts s)
	{
		return (line.FaceHalf > 0f) ? ("脸 " + (int)line.FaceX + "," + (int)line.FaceY + " 半宽 " + (int)line.FaceHalf + ((line.Plate == null) ? "" : (" 牌 " + Text(line.Plate))) + (s.BigWords ? " 有大字" : "") + ((line.Rising > 0) ? " 冒数字" : "") + "|") : "";
	}

	private static string Describe(ScreenFacts s)
	{
		return string.Concat("界面 ", (int)s.W, "×", (int)s.H, " ", s.Zone, s.AnyWindow ? " 有窗口" : "", (s.Board == null) ? "" : (((s.Big && s.Zone != Zone.Big) ? " 展示板挡着大牌 " : " 展示板 ") + Text(s.Board)), " 不能盖 ", s.Boxes.Count, " 块，发言 ", s.Talks.Count, " 条");
	}
}
