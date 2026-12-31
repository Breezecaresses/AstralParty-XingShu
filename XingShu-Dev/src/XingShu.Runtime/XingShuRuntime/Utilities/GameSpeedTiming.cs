using UnityEngine;

namespace XingShuRuntime.Utilities;

/// <summary>The game's own clock. What does not follow it by itself is looked after by SpeedEffects.</summary>
internal sealed class GameSpeedTiming
{
	private bool _ownsClock;

	private float _originalTime;

	public void Apply(float scale)
	{
		if (!_ownsClock)
		{
			_originalTime = Time.timeScale;
			_ownsClock = true;
		}
		Time.timeScale = Sanitize(scale);
	}

	public void Restore()
	{
		if (!_ownsClock)
		{
			return;
		}
		Time.timeScale = _originalTime;
		_ownsClock = false;
	}

	public static float Sanitize(float value)
	{
		if (!float.IsNaN(value) && !float.IsInfinity(value))
		{
			return Mathf.Clamp(value, 0f, SpeedRules.Most);
		}
		return 1f;
	}
}
