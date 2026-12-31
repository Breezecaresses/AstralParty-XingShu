using System;
using System.Collections.Generic;
using XingShuRuntime.Engine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.CameraPort;

// How much smaller the plates have to get while the map is small. Only as much as it takes: they
// keep their size where there is room, and shrink where they would push each other far away from
// their owners. Those of the monsters and those of the players shrink together, each down to its
// own least size. All of it in the units of the interface.
internal sealed class PlateCrowd
{
	private struct Part
	{
		internal bool Head;
		// The place that stays while the plate gets smaller, and the plate around it at full size.
		internal float X, Y;
		internal PanelBox Plate;
	}

	// Between the full size and the least one.
	internal const int Most = 8;
	// Two plates on the same tile push each other by half of their height and of the gap, or
	// less when they are small. They do not make a crowd, three of them do. Growing needs a little more
	// room than staying, but never more than those two leave.
	private const float Pushed = 10f, Roomy = 6f;
	// What we put on top of the plate of a monster.
	private const float Strip = 39f;
	private const float Every = .25f, Glide = 6f;
	// The room to grow has to be there for four seconds. Somebody who walks by would make all
	// plates breathe otherwise.
	private const int Rest = 16;

	private readonly List<Part> _parts = new List<Part>(16);
	private readonly BadgeSpread _spread = new BadgeSpread();
	// Calm: how often there has been room for more. Enough: the least that would have done all the time.
	private int _steps, _calm, _enough;
	private float _wait, _monster = 1f, _head = 1f;

	// 0 for the full size, 1 for the least one.
	internal float Share { get; private set; }

	internal void Forget()
	{
		_parts.Clear();
		_steps = _calm = _enough = 0;
		Share = _wait = 0f;
	}

	internal void Clear() => _parts.Clear();

	// x, y: the feet. right: the plate is on that side of them. See LabelRise and LabelSide.
	internal void AddMonster(float x, float y, float width, bool right, float zoom) => _parts.Add(new Part
	{
		X = x + (right ? 1f : -1f) * PortMath.LabelSide(width, zoom, 0f), Y = y - PortMath.LabelRise(zoom, 0f),
		Plate = new PanelBox(right ? 0f : -width, -BadgePlate.Height - Strip, width, BadgePlate.Height + Strip)
	});

	// x, y: the top of the hair. gap: from there to the plate.
	internal void AddHead(float x, float y, float width, float height, float gap) => _parts.Add(new Part
	{
		Head = true, X = x, Y = y, Plate = new PanelBox(-.5f * width, -height - gap, width, height)
	});

	// monster, head: how small both can get with the map as it is. seconds: since the last frame.
	internal void Tick(float monster, float head, float seconds)
	{
		if (!(seconds > 0f)) return;
		_monster = monster;
		_head = head;
		if ((_wait -= seconds) <= 0f)
		{
			_wait = Every;
			Aim();
		}
		float goal = _steps / (float)Most;
		Share += (goal - Share) * (1f - (float)Math.Exp(-Glide * Math.Min(seconds, .1f)));
		if (Math.Abs(goal - Share) < .005f) Share = goal;
	}

	private void Aim()
	{
		int enough = _steps;
		if (!Fits(_steps, Pushed)) _steps = enough = Least(_steps, Most, Pushed);
		else if (_steps > 0 && Fits(_steps - 1, Roomy)) enough = Fits(0, Roomy) ? 0 : Least(0, _steps - 1, Roomy);
		if (enough == _steps)
		{
			_calm = _enough = 0;
			return;
		}
		_enough = Math.Max(_enough, enough);
		if (++_calm < Rest) return;
		_steps = _enough;
		_calm = _enough = 0;
	}

	// The first one after crowded that fits.
	private int Least(int crowded, int enough, float room)
	{
		while (enough - crowded > 1)
		{
			int middle = (enough + crowded) / 2;
			if (Fits(middle, room)) enough = middle;
			else crowded = middle;
		}
		return enough;
	}

	// Whether all plates can stay near their owners with that size. Those that must not get
	// smaller are only in the way of the others.
	private bool Fits(int steps, float room)
	{
		_spread.Clear();
		foreach (Part part in _parts)
		{
			float size = 1f - steps * (1f - (part.Head ? _head : _monster)) / Most;
			var plate = new PanelBox(part.X + part.Plate.X * size, part.Y + part.Plate.Y * size, part.Plate.W * size, part.Plate.H * size);
			// The edges of the screen push as well, but nobody has more room there for being smaller.
			_spread.Add(plate.MiddleY, plate, default, float.MaxValue, 0f);
		}
		_spread.Solve();
		for (int i = 0; i < _parts.Count; i++)
		{
			Part part = _parts[i];
			if ((part.Head ? _head : _monster) < .999f && Math.Abs(_spread[i]) > .5f * part.Plate.H + room) return false;
		}
		return true;
	}
}
