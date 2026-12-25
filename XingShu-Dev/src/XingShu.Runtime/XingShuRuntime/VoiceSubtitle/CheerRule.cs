using System.Collections.Generic;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class CheerRule
{
	private const float Seconds = 5f;

	private readonly Dictionary<int, float> _until = new Dictionary<int, float>();

	public void Played(string eventName, float now)
	{
		int num = LineTable.HeroOf(eventName);
		if (num != 0 && num != 109 && num != 112 && LineTable.SceneOf(eventName) == "lvup")
		{
			_until[num] = now + 5f;
		}
	}

	public bool Muted(string eventName, float now)
	{
		if (LineTable.SceneOf(eventName) == "cheer" && _until.TryGetValue(LineTable.HeroOf(eventName), out var value))
		{
			return now < value;
		}
		return false;
	}
}
