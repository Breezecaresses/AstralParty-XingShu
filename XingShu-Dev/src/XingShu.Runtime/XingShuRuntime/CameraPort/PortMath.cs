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

	// The game hides a label as soon as the place 200px above the feet has left the screen, which
	// is where one of full size stands. A smaller one is closer to them, and can stay longer.
	internal static bool LabelFits(float feetX, float feetY, float scale, float width, float height)
	{
		float y = feetY - 200f * scale;
		return feetX > 0f && feetX < width && y > 0f && y < height;
	}
}
