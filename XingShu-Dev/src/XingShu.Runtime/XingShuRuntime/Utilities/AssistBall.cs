using System;
using System.Collections.Generic;
using UnityEngine;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

public static class AssistBall
{
	public sealed class ActionItem
	{
		public string Id;

		public string Title;

		public Action Callback;
		internal object Owner;

		public int Order;

		public string Description;

		public string Icon;

		public Func<bool> IsActive;

		public ActionItem(string id, string title, Action callback, int order = 100, string description = "", string icon = "✦", Func<bool> isActive = null)
		{
			Id = id ?? Guid.NewGuid().ToString("N");
			Title = title ?? "未命名功能";
			Callback = callback;
			Order = order;
			Description = (string.IsNullOrEmpty(description) ? "扩展 Hook 战术模块" : description);
			Icon = (string.IsNullOrEmpty(icon) ? "✦" : icon);
			IsActive = isActive;
		}
	}

	private static readonly List<ActionItem> _actions = new List<ActionItem>();

	private static readonly object _syncLock = new object();
	private static int _revision;
	internal static int Revision { get { lock (_syncLock) return _revision; } }

	public static Action OnToggle;

	public static Action<bool> OnSetVisible;

	public static Func<bool> OnGetVisible;

	public static Func<bool> OnGetMenuOpen;

	public static bool IsVisible
	{
		get
		{
			try
			{
				return OnGetVisible != null && OnGetVisible();
			}
			catch
			{
				return false;
			}
		}
	}

	public static bool IsMenuOpen
	{
		get
		{
			try
			{
				return OnGetMenuOpen != null && OnGetMenuOpen();
			}
			catch
			{
				return false;
			}
		}
	}

	public static void RegisterAction(string title, Action callback, string description = "", string icon = "✦", Func<bool> isActive = null)
	{
		RegisterAction(title, title, callback, 100, description, icon, isActive);
	}

	public static void RegisterAction(string id, string title, Action callback, int order = 100, string description = "", string icon = "✦", Func<bool> isActive = null)
	{
		if (callback == null)
		{
			return;
		}
		lock (_syncLock)
		{
			var existing = _actions.Find(x => x.Id == id);
			if (existing != null) XingShuPluginEngine.CheckRegistrationOwner(existing.Owner, id);
			_actions.RemoveAll((ActionItem x) => x.Id == id);
			_actions.Add(new ActionItem(id, title, callback, order, description, icon, isActive)
			{
				Owner = XingShuPluginEngine.RegistrationOwner
			});
			_actions.Sort((ActionItem a, ActionItem b) => a.Order.CompareTo(b.Order));
			_revision++;
		}
		Debug.Log("[XingShu AssistBall] 已注册功能项: " + title + " (id=" + id + ", order=" + order + ")");
	}

	public static void Unregister(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return;
		}
		lock (_syncLock)
		{
			if (_actions.RemoveAll(x => x.Id == id && XingShuPluginEngine.CanUnregisterOwner(x.Owner)) > 0) _revision++;
		}
	}

	internal static void UnregisterIfMatch(string id, Action expectedCallback)
	{
		if (string.IsNullOrEmpty(id))
		{
			return;
		}
		lock (_syncLock)
		{
			if (_actions.RemoveAll(x => x.Id == id && (expectedCallback == null
				? XingShuPluginEngine.CanUnregisterOwner(x.Owner) : ReferenceEquals(x.Callback, expectedCallback))) > 0) _revision++;
		}
	}

	public static List<ActionItem> GetActions()
	{
		return GetActions(out _);
	}

	internal static List<ActionItem> GetActions(out int revision)
	{
		lock (_syncLock)
		{
			revision = _revision;
			return new List<ActionItem>(_actions);
		}
	}

	internal static bool IsRegistered(ActionItem item)
	{
		lock (_syncLock) return _actions.Contains(item);
	}

	public static void Toggle()
	{
		try
		{
			if (OnToggle != null)
			{
				OnToggle();
			}
		}
		catch
		{
		}
	}

	public static void Show()
	{
		try
		{
			if (OnSetVisible != null)
			{
				OnSetVisible(obj: true);
			}
		}
		catch
		{
		}
	}

	public static void Hide()
	{
		try
		{
			if (OnSetVisible != null)
			{
				OnSetVisible(obj: false);
			}
		}
		catch
		{
		}
	}
}
