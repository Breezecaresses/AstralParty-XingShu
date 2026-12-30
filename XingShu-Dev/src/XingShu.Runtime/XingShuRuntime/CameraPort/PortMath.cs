using System;

namespace XingShuRuntime.CameraPort;

internal static class PortMath
{
	internal static bool Finite(float value)
	{
		if (!float.IsNaN(value))
		{
			return !float.IsInfinity(value);
		}
		return false;
	}

	internal static float ClampZoom(float value)
	{
		if (!Finite(value))
		{
			return 30f;
		}
		return Math.Max(3f, Math.Min(1000f, value));
	}

	// The plates of the monsters get smaller with the map only as long as they can be read. More
	// than that would cover the plates of the players when many monsters come together. What we
	// add to them is larger on a phone anyway, see MonsterCooldownRuntime.DefaultScale.
	internal const float LeastLabel = 0.8f;

	// zoom: how large the map is, 1 as the game shows it and less from farther away.
	internal static float LabelSize(float zoom)
	{
		return Math.Min(1f, Math.Max(zoom, LeastLabel));
	}

	// The game puts the middle of a plate 200px above the feet and 0.8 of its width beside them.
	// Its lower edge is 150px and its side 0.3 of the width away then, and that is what has to
	// shrink with the map: the plate stays next to its monster, and never covers it.
	internal static float LabelRise(float zoom, float size)
	{
		return 50f * size + 150f * zoom;
	}

	internal static float LabelSide(float width, float zoom, float size)
	{
		return width * (0.5f * size + 0.3f * zoom);
	}

	// The game hides a label as soon as the place 200px above the feet has left the screen, which
	// is where it stands without the free camera. A closer one can stay longer.
	internal static bool LabelFits(float feetX, float feetY, float rise, float width, float height)
	{
		float y = feetY - rise;
		return feetX > 0f && feetX < width && y > 0f && y < height;
	}
}
