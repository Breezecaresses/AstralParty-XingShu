using System;
using System.Collections.Generic;
using System.Reflection;
using XingShuRuntime.Core;
using XingShuRuntime.DataService;
using XingShuRuntime.Engine;
using XingShuRuntime.MatchPort;
using XingShuRuntime.UI;
using UnityEngine;
using XingShu.Runtime;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Boot entry point for the independent XingShu Core Engine.
/// Strict separation of concerns:
/// 1. Binds <c>AppDomain.AssemblyResolve</c> for HybridCLR cross-assembly resolution.
/// 2. Boots ONLY minimal Core Engine infrastructure (zero hardcoded gameplay mods).
/// 3. Explicitly activates ONLY installed official modules allowed by <see cref="LauncherModules"/>.
/// 4. Discovers and mounts external third-party plugin DLLs via <see cref="XingShuPluginEngine"/>.
/// </summary>
public static class UtilityRuntime
{
	public const string RuntimeVersion = "2026-12-14-engine-v2";

	private static bool _assemblyResolveBound;

	private static Assembly OnResolveAssembly(object sender, ResolveEventArgs args)
	{
		try
		{
			if (args != null)
			{
				PropertyInfo property = typeof(ResolveEventArgs).GetProperty("Name");
				string text = ((property != null) ? (property.GetValue(args, null) as string) : null);
				if (!string.IsNullOrEmpty(text))
				{
					string name = new AssemblyName(text).Name;
					Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
					foreach (Assembly assembly in assemblies)
					{
						if (assembly != null && string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase))
						{
							return assembly;
						}
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static void Install()
	{
		BindAssemblyResolve();

		// 1. Core Host & Minimal Engine Infrastructure (zero gameplay overlays)
		GameObject host = XSRuntimeBridge.EnsureInitialized();
		EnsureComponent<XingShuSceneWatcher>(host);
		EnsureComponent<XingShuCentralInputManager>(host);
		EnsureComponent<CharacterAnimProbe>(host);

		InvokeSafeInstall(typeof(StarEngineDataService), host);
		InvokeSafeInstall(typeof(MatchProtocolObserver), host);
		InvokeSafeInstall(typeof(LoseCardHitboxGuard), host);
		InvokeSafeInstall(typeof(XingShuUICenter), host);
		InvokeSafeInstall(typeof(AssistBallGUI), host);
#if XINGSHU_DIAGNOSTIC_PROBE
		InvokeSafeInstall(typeof(XingShuRuntime.Diagnostics.DiagnosticProbeHost), host);
#endif

		// 2. Built-in Official Modules (strict allowlist: ONLY explicitly installed .module types)
		InstallAllowedBuiltinModules(host);

		// 3. Shared native selection showcase overlay: mounted ONLY if at least one consumer mod is active
		if (LauncherModules.CanLoad("SkillChoiceShowcaseModule")
			|| LauncherModules.CanLoad(nameof(MatchShopPanel))
			|| LauncherModules.CanLoad(nameof(MatchChipPanel)))
		{
			InvokeSafeInstall(typeof(SelectionShowcaseOverlay), host);
		}

		// 4. External Third-Party Plugin DLL Discovery (xingshu/plugins/*.dll)
		try
		{
			XingShuPluginEngine.DiscoverAndLoadExternalPlugins(host);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[XingShu Core Engine] 外部插件发现阶段异常: " + ex.Message);
		}

		Debug.Log("[XingShu Core Engine] Engine v" + XingShuPluginEngine.EngineVersion + " activated (active official mods=" + LauncherModules.GetActiveModuleIds().Length + ", dir=" + LauncherModules.ActivePluginsDirectory + ")");
	}

	/// <summary>
	/// Re-scans official <c>xingshu.launcher.*.module</c> descriptors on disk and mounts any
	/// newly enabled built-in modules in-place (helpful when a mobile user toggled modules in
	/// the launcher while the game stayed alive in background RAM).
	/// </summary>
	internal static bool ReloadAndMountOfficialModules(GameObject host = null)
	{
#if XINGSHU_MODULAR_LAUNCHER
		try
		{
			bool hadStaticPortraits = LauncherModules.CanLoad("StaticPortraitGUI");
			bool changed = LauncherModules.ReloadFromDisk();
			bool hasStaticPortraits = LauncherModules.CanLoad("StaticPortraitGUI");
			if (changed)
			{
				GameObject targetHost = host != null ? host : XSRuntimeBridge.EnsureInitialized();
				if (targetHost != null)
				{
					InstallAllowedBuiltinModules(targetHost);
					XingShuPluginEngine.RestReplacedPlugins();
					if (LauncherModules.CanLoad("SkillChoiceShowcaseModule")
						|| LauncherModules.CanLoad(nameof(MatchShopPanel))
						|| LauncherModules.CanLoad(nameof(MatchChipPanel)))
					{
						InvokeSafeInstall(typeof(SelectionShowcaseOverlay), targetHost);
					}
				}
				AssistBallGUI.NotifyOfficialModulesChanged();
				XingShuUICenter.NotifyOfficialModulesChanged();
				Debug.Log("[XingShu Core Engine] 热刷新官方模块完成: active=" + LauncherModules.GetActiveModuleIds().Length + ", dir=" + LauncherModules.ActivePluginsDirectory);
			}

			bool staticPortraitsToggled = hadStaticPortraits != hasStaticPortraits;
			bool modImgChanged = false;
			if (hasStaticPortraits)
			{
				if (staticPortraitsToggled)
				{
					ModImgTextureLoader.InvalidateCache();
				}
				modImgChanged = ModImgTextureLoader.RefreshAfterFocus();
			}
			else if (staticPortraitsToggled)
			{
				ModImgTextureLoader.InvalidateCache();
			}

			if (LauncherModules.CanLoad(nameof(CardArtChoiceRuntime)))
			{
				CardArtChoiceRuntime.InvalidateDirectoryCache();
			}

			if (staticPortraitsToggled || modImgChanged)
			{
				CardArtChoiceRuntime.RedrawLiveCards(includeModImg: true);
			}

			return changed;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[XingShu Core Engine] 热刷新官方模块异常: " + ex.Message);
			return false;
		}
#else
		try
		{
			bool modImgChanged = ModImgTextureLoader.RefreshAfterFocus();
			CardArtChoiceRuntime.InvalidateDirectoryCache();
			if (modImgChanged)
			{
				CardArtChoiceRuntime.RedrawLiveCards(includeModImg: true);
			}
		}
		catch { }
		return false;
#endif
	}

	private static void BindAssemblyResolve()
	{
		if (_assemblyResolveBound) return;
		try
		{
			MethodInfo method = typeof(AppDomain).GetMethod("add_AssemblyResolve", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (method != null)
			{
				ParameterInfo[] parameters = method.GetParameters();
				if (parameters.Length != 0 && parameters[0].ParameterType != null)
				{
					MethodInfo method2 = typeof(UtilityRuntime).GetMethod("OnResolveAssembly", BindingFlags.Static | BindingFlags.NonPublic);
					if (method2 != null)
					{
						Delegate @delegate = Delegate.CreateDelegate(parameters[0].ParameterType, method2);
						method.Invoke(AppDomain.CurrentDomain, new object[1] { @delegate });
						_assemblyResolveBound = true;
					}
				}
			}
		}
		catch
		{
		}
	}

	private static void EnsureComponent<T>(GameObject host) where T : Component
	{
		if (host != null && host.GetComponent<T>() == null)
		{
			host.AddComponent<T>();
		}
	}

	private static void InstallAllowedBuiltinModules(GameObject host)
	{
		try
		{
			Assembly assembly = typeof(UtilityRuntime).Assembly;
			Type[] types = assembly.GetTypes();
			var byName = new Dictionary<string, Type>(StringComparer.Ordinal);
			for (int i = 0; i < types.Length; i++)
			{
				Type t = types[i];
				if (t != null && !string.IsNullOrEmpty(t.Name) && !byName.ContainsKey(t.Name))
				{
					byName[t.Name] = t;
				}
			}

			int mounted = 0;
#if XINGSHU_MODULAR_LAUNCHER
			string[] allowedNames = LauncherModules.GetEnabledModuleTypeNames();
			for (int i = 0; i < allowedNames.Length; i++)
			{
				string name = allowedNames[i];
				if (LauncherModules.CoreInfrastructureTypes.Contains(name)) continue;
				if (!byName.TryGetValue(name, out Type type)) continue;
				if (InvokeSafeInstall(type, host)) mounted++;
			}
#else
			for (int i = 0; i < types.Length; i++)
			{
				Type type = types[i];
				if (type == null || type == typeof(UtilityRuntime) || LauncherModules.CoreInfrastructureTypes.Contains(type.Name)) continue;
				if (type == typeof(MatchEconomyPanel)) continue;
				if (InvokeSafeInstall(type, host)) mounted++;
			}
#endif
			Debug.Log("[XingShu Core Engine] 官方独立模块装配完成，共激活 " + mounted + " 个模块组件。");
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[XingShu Core Engine] 模块装配异常: " + ex);
		}
	}

	private static bool InvokeSafeInstall(Type type, GameObject host)
	{
		if (type == null) return false;
		try
		{
			MethodInfo withHost = type.GetMethod("Install", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[1] { typeof(GameObject) }, null);
			if (withHost != null)
			{
				withHost.Invoke(null, new object[1] { host });
				XSRuntimeBridge.RegisterPlugin(type.FullName, type);
				return true;
			}
			MethodInfo noArgs = type.GetMethod("Install", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
			if (noArgs != null)
			{
				noArgs.Invoke(null, null);
				XSRuntimeBridge.RegisterPlugin(type.FullName, type);
				return true;
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[XingShu Core Engine] 模块装配失败 (" + type.FullName + "): " + ex.Message);
		}
		return false;
	}
}
