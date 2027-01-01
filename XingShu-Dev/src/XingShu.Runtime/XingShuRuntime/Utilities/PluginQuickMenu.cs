using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// The native menu has its own official toggles. Only append actions registered
// in an external plugin scope, without duplicating the legacy host actions.
internal sealed class PluginQuickMenu
{
	private readonly int _revision;
	private readonly List<AssistBall.ActionItem> _actions;
	private readonly Text[] _labels;

	// What the plugins have put here, in their order.
	internal static List<AssistBall.ActionItem> Actions() => Actions(out _);

	// These came from plugins once and have no switch in the menu, so they are listed as well.
	private static readonly HashSet<string> Own = new HashSet<string> { "voice_subtitle_adjust", "fps_unlock_cycle" };

	private static List<AssistBall.ActionItem> Actions(out int revision)
	{
		List<AssistBall.ActionItem> actions = AssistBall.GetActions(out revision);
		actions.RemoveAll(action => action.Owner == null && !Own.Contains(action.Id));
		actions.Sort((a, b) => a.Order != b.Order
			? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
		return actions;
	}

	internal PluginQuickMenu()
	{
		_actions = Actions(out _revision);
		_labels = new Text[_actions.Count];
	}

	internal int Count => _actions.Count;
	internal bool NeedsRefresh => _revision != AssistBall.Revision;

	internal void AppendButtons(GameObject body, bool mobile, Sprite background, Color foreground)
	{
		for (int i = 0; i < _actions.Count; i++)
		{
			var action = _actions[i];
			Button button = XingShuUIFactory.CreateButton(body, "PluginAction_" + i, action.Title,
				background, Color.white, foreground, () =>
				{
					// Unity destroys the old menu at the end of the frame. A replaced
					// action must not run even when the plugin instance is still live.
					if (AssistBall.IsRegistered(action)) action.Callback?.Invoke();
				}, mobile ? 16 : 14);
			LayoutElement layout = button.gameObject.AddComponent<LayoutElement>();
			layout.minHeight = layout.preferredHeight = mobile ? 54f : 48f;
			layout.flexibleHeight = 0f;
			Text label = button.GetComponentInChildren<Text>();
			if (label == null) continue;
			label.supportRichText = false;
			label.horizontalOverflow = HorizontalWrapMode.Wrap;
			_labels[i] = label;
		}
	}

	internal void Sync()
	{
		for (int i = 0; i < _labels.Length; i++)
		{
			var action = _actions[i];
			Text label = _labels[i];
			if (label == null || action.IsActive == null) continue;
			if (NeedsRefresh) return;
			bool active;
			try { active = action.IsActive(); }
			catch { active = false; }
			string text = active ? action.Title + "  ·  已开启" : action.Title;
			if (label.text != text) label.text = text;
		}
	}
}
