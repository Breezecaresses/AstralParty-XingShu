using System;
using System.Collections.Generic;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class UiErrors
{
	private readonly List<string> _told = new List<string>();

	public void Write(ISubtitleControl control, string what, Exception ex)
	{
		string item = what + ex.GetType().Name;
		if (!_told.Contains(item))
		{
			_told.Add(item);
			string[] array = ex.ToString().Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = array[i].Trim();
			}
			control.Log(what + "时出错：" + string.Join(" ← ", array));
		}
	}
}
