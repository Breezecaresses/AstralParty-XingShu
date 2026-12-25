using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class LineTable
{
	private static readonly char[] Bar = new char[1] { '|' };

	private static readonly char[] NewLines = new char[2] { '\r', '\n' };

	private readonly Dictionary<string, string> _rows = new Dictionary<string, string>();

	private readonly Dictionary<string, string> _heroes = new Dictionary<string, string>();

	public int Count => _rows.Count;

	public LineTable(string heroes, string rows)
	{
		string[] array = heroes.Split(NewLines, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			int num = text.IndexOf('|');
			if (num > 0)
			{
				_heroes[text.Substring(0, num)] = text.Substring(num + 1);
			}
		}
		string[] array2 = rows.Split(NewLines, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text2 in array2)
		{
			int num2 = text2.IndexOf('|', 2);
			if (num2 > 0)
			{
				_rows[text2.Substring(0, num2)] = text2;
			}
		}
	}

	public VoiceLine Find(string language, uint mediaId)
	{
		bool flag = language == "Japanese";
		if (!flag && language != "Simplified Chinese")
		{
			return null;
		}
		string text = "|" + mediaId.ToString(CultureInfo.InvariantCulture);
		if (!_rows.TryGetValue((flag ? "J" : "C") + text, out var value) && !_rows.TryGetValue((flag ? "C" : "J") + text, out value))
		{
			return null;
		}
		string[] array = value.Split(Bar);
		if (array.Length != 6)
		{
			return null;
		}
		VoiceLine voiceLine = new VoiceLine();
		voiceLine.Hero = Number(array[2]);
		voiceLine.Name = NameOf(array[2]);
		voiceLine.Cry = array[3].Length > 0;
		voiceLine.Zh = array[4];
		voiceLine.Ja = array[5];
		return voiceLine;
	}

	public string NameOf(string hero)
	{
		if (!_heroes.TryGetValue(hero, out var value))
		{
			return "";
		}
		return value;
	}

	public static int VoiceOf(string eventName)
	{
		string[] array = eventName.Split('_');
		if (array.Length >= 3)
		{
			return Number(array[1]);
		}
		return 0;
	}

	public static int HeroOf(string eventName)
	{
		int num = VoiceOf(eventName);
		return num switch
		{
			1027 => 130, 
			1026 => 126, 
			_ => num, 
		};
	}

	public static string SceneOf(string eventName)
	{
		int num = eventName.IndexOf('_');
		int num2 = ((num < 0) ? (-1) : eventName.IndexOf('_', num + 1));
		if (num2 >= 0)
		{
			return eventName.Substring(num2 + 1).ToLowerInvariant();
		}
		return "";
	}

	private static int Number(string text)
	{
		if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var result))
		{
			return 0;
		}
		return result;
	}
}
