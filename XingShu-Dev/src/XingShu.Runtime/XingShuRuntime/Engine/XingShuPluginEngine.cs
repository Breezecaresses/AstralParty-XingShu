using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Independent, fault-isolated XingShu Core Plugin Engine.
    /// Responsibilities:
    /// 1. Strict allowlist enforcement for built-in official modules (zero accidental gameplay feature leakage into bare core).
    /// 2. External third-party C# plugin discovery and loading from <c>xingshu/plugins/*.dll</c>
    ///    and <c>xingshu/plugins/*/*.dll</c> via HybridCLR-safe <c>Assembly.Load(File.ReadAllBytes(path))</c>.
    /// 3. Shared engine services: namespaced config, UI page registration (both skins), AssistBall quick actions,
    ///    composable monster-head &amp; player-card badge hosts, and fault-isolated match event bus.
    /// </summary>
    public static class XingShuPluginEngine
    {
        public const string EngineVersion = "2.0.0";
        public const int ApiVersion = 1;

        private static readonly object SyncRoot = new object();
        private static readonly List<XingShuPluginRecord> ExternalRecords = new List<XingShuPluginRecord>();
        private static readonly List<IXingShuPlugin> LiveExternalPlugins = new List<IXingShuPlugin>();
        private static readonly HashSet<string> LoadedAssemblyPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly XingShuEngineEvents SharedEvents = new XingShuEngineEvents();
        private static bool _externalBooted;

        private static readonly string[] IgnoredDllPrefixes =
        {
            "XingShu.Runtime",
            "XingShu.live2d",
            "XingShu.spine",
            "XingShu.dynamic",
            "AstralParty.",
            "Assembly-CSharp",
            "UnityEngine",
            "Unity.",
            "System",
            "mscorlib",
            "FairyGUI",
            "Google.",
            "Newtonsoft.",
            "HybridCLR",
            "DOTween",
            "UniTask",
            "EasySave3",
            "spine-",
            "Cinemachine",
        };

        /// <summary>
        /// Engine-level read-only match &amp; room event bus.
        /// </summary>
        public static XingShuEngineEvents Events => SharedEvents;

        /// <summary>
        /// Absolute plugins directory on current platform (<c>xingshu/plugins</c>).
        /// </summary>
        public static string PluginsDirectory
        {
            get
            {
                try
                {
#if XINGSHU_ANDROID_PREVIEW
                    string root = Application.persistentDataPath;
#else
                    string root = Path.GetDirectoryName(Application.dataPath);
#endif
                    return Path.Combine(root ?? string.Empty, "xingshu/plugins");
                }
                catch
                {
                    return string.Empty;
                }
            }
        }

        /// <summary>
        /// Snapshot of all discovered external plugin DLLs (loaded, disabled, or failed).
        /// </summary>
        public static XingShuPluginRecord[] GetExternalPluginSnapshot()
        {
            lock (SyncRoot)
            {
                return ExternalRecords.ToArray();
            }
        }

        /// <summary>
        /// Toggles an external plugin DLL's on-disk disabled marker (<c>.disabled</c>).
        /// Takes effect on next game restart.
        /// </summary>
        public static bool SetExternalPluginDisabledOnDisk(string dllPath, bool disabled)
        {
            if (string.IsNullOrEmpty(dllPath)) return false;
            try
            {
                string marker = dllPath + ".disabled";
                if (disabled)
                {
                    File.WriteAllText(marker, "disabled-by-xingshu-engine\n");
                }
                else if (File.Exists(marker))
                {
                    File.Delete(marker);
                }
                lock (SyncRoot)
                {
                    for (int i = 0; i < ExternalRecords.Count; i++)
                    {
                        if (string.Equals(ExternalRecords[i].FilePath, dllPath, StringComparison.OrdinalIgnoreCase))
                        {
                            ExternalRecords[i].State = disabled ? XingShuPluginState.Disabled : XingShuPluginState.Loaded;
                        }
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsReservedSystemDll(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return true;
            for (int i = 0; i < IgnoredDllPrefixes.Length; i++)
            {
                if (fileName.StartsWith(IgnoredDllPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Discovers and initializes external C# plugin DLLs placed in <c>xingshu/plugins/</c>.
        /// Runs once per runtime boot with full per-plugin exception isolation.
        /// </summary>
        internal static void DiscoverAndLoadExternalPlugins(GameObject host)
        {
            if (host == null) return;
            lock (SyncRoot)
            {
                if (_externalBooted) return;
                _externalBooted = true;
            }

            string dir = PluginsDirectory;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                return;
            }

            List<string> candidates = CollectCandidateDlls(dir);
            if (candidates.Count == 0) return;

            XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 发现外部插件候选 DLL: " + candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                LoadSingleExternalDll(candidates[i], host, dir);
            }
        }

        internal static List<string> CollectCandidateDlls(string pluginsDir)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(pluginsDir) || !Directory.Exists(pluginsDir)) return result;

            try
            {
                string[] topFiles = Directory.GetFiles(pluginsDir, "*.dll");
                Array.Sort(topFiles, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < topFiles.Length; i++)
                {
                    string name = Path.GetFileName(topFiles[i]);
                    if (!IsReservedSystemDll(name)) result.Add(topFiles[i]);
                }

                string[] subDirs = Directory.GetDirectories(pluginsDir);
                Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
                for (int d = 0; d < subDirs.Length; d++)
                {
                    try
                    {
                        string[] subFiles = Directory.GetFiles(subDirs[d], "*.dll");
                        Array.Sort(subFiles, StringComparer.OrdinalIgnoreCase);
                        for (int j = 0; j < subFiles.Length; j++)
                        {
                            string name = Path.GetFileName(subFiles[j]);
                            if (!IsReservedSystemDll(name)) result.Add(subFiles[j]);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return result;
        }

        private static void LoadSingleExternalDll(string dllPath, GameObject host, string pluginsDir)
        {
            string fileName = Path.GetFileNameWithoutExtension(dllPath) ?? "plugin";
            if (File.Exists(dllPath + ".disabled"))
            {
                RecordExternal(new XingShuPluginRecord
                {
                    Id = fileName,
                    Name = fileName,
                    Version = "-",
                    Author = "外部插件",
                    Description = "已在插件管理器中禁用（移除 .disabled 后重启生效）",
                    Category = "扩展插件",
                    FilePath = dllPath,
                    State = XingShuPluginState.Disabled,
                });
                return;
            }

            lock (SyncRoot)
            {
                if (!LoadedAssemblyPaths.Add(dllPath)) return;
            }

            Assembly asm;
            try
            {
                byte[] raw = File.ReadAllBytes(dllPath);
                if (raw == null || raw.Length < 128)
                {
                    throw new InvalidOperationException("DLL 文件过小或为空");
                }
                asm = Assembly.Load(raw);
            }
            catch (Exception ex)
            {
                XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 外部 DLL 加载失败 (" + fileName + "): " + ex.Message);
                RecordExternal(new XingShuPluginRecord
                {
                    Id = fileName,
                    Name = fileName,
                    Version = "?",
                    Author = "外部插件",
                    Description = "程序集加载失败",
                    Category = "扩展插件",
                    FilePath = dllPath,
                    State = XingShuPluginState.Failed,
                    ErrorMessage = ex.GetType().Name + ": " + ex.Message,
                });
                return;
            }

            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException rtle)
            {
                try
                {
                    PropertyInfo tp = typeof(ReflectionTypeLoadException).GetProperty("Types", BindingFlags.Instance | BindingFlags.Public);
                    types = tp != null ? (tp.GetValue(rtle, null) as Type[] ?? Array.Empty<Type>()) : Array.Empty<Type>();
                }
                catch
                {
                    types = Array.Empty<Type>();
                }
            }
            catch (Exception ex)
            {
                RecordExternal(new XingShuPluginRecord
                {
                    Id = fileName,
                    Name = fileName,
                    Version = "?",
                    Author = "外部插件",
                    Description = "扫描插件入口失败",
                    Category = "扩展插件",
                    FilePath = dllPath,
                    State = XingShuPluginState.Failed,
                    ErrorMessage = ex.GetType().Name + ": " + ex.Message,
                });
                return;
            }

            int mountedCount = 0;

            // 1. Primary path: IXingShuPlugin implementations
            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i];
                if (t == null || t.IsAbstract || t.IsInterface) continue;
                if (!typeof(IXingShuPlugin).IsAssignableFrom(t)) continue;

                mountedCount++;
                try
                {
                    IXingShuPlugin plugin = (IXingShuPlugin)Activator.CreateInstance(t);
                    string id = string.IsNullOrEmpty(plugin.Id) ? t.FullName : plugin.Id;
                    var ctx = new PluginContextImpl(id, host, pluginsDir);
                    plugin.Initialize(ctx);

                    lock (SyncRoot) { LiveExternalPlugins.Add(plugin); }
                    XSRuntimeBridge.RegisterPlugin(id, plugin);
                    RecordExternal(new XingShuPluginRecord
                    {
                        Id = id,
                        Name = string.IsNullOrEmpty(plugin.Name) ? id : plugin.Name,
                        Version = string.IsNullOrEmpty(plugin.Version) ? "1.0.0" : plugin.Version,
                        Author = string.IsNullOrEmpty(plugin.Author) ? "社区作者" : plugin.Author,
                        Description = plugin.Description ?? string.Empty,
                        Category = string.IsNullOrEmpty(plugin.Category) ? "扩展插件" : plugin.Category,
                        FilePath = dllPath,
                        State = XingShuPluginState.Loaded,
                    });
                    XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 外部插件已激活: " + id + " (" + plugin.Version + ")");
                }
                catch (Exception ex)
                {
                    XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 外部插件初始化异常 (" + t.FullName + "): " + ex.Message);
                    RecordExternal(new XingShuPluginRecord
                    {
                        Id = t.FullName ?? fileName,
                        Name = t.Name,
                        Version = "?",
                        Author = "社区作者",
                        Description = "插件初始化阶段异常（已隔离，不影响核心引擎）",
                        Category = "扩展插件",
                        FilePath = dllPath,
                        State = XingShuPluginState.Failed,
                        ErrorMessage = ex.GetType().Name + ": " + ex.Message,
                    });
                }
            }

            // 2. Compatibility fallback: [XingShuPlugin] or static Install(GameObject) / Install()
            if (mountedCount == 0)
            {
                for (int i = 0; i < types.Length; i++)
                {
                    Type t = types[i];
                    if (t == null || t.IsInterface) continue;
                    XingShuPluginAttribute attr = null;
                    try
                    {
                        object[] attrs = t.GetCustomAttributes(typeof(XingShuPluginAttribute), false);
                        if (attrs != null && attrs.Length > 0) attr = attrs[0] as XingShuPluginAttribute;
                    }
                    catch { }

                    MethodInfo installHost = t.GetMethod("Install", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(GameObject) }, null);
                    MethodInfo installEmpty = installHost == null ? t.GetMethod("Install", BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null) : null;
                    if (installHost == null && installEmpty == null) continue;

                    mountedCount++;
                    string id = attr != null && !string.IsNullOrEmpty(attr.Id) ? attr.Id : (t.FullName ?? fileName);
                    string name = attr != null && !string.IsNullOrEmpty(attr.Name) ? attr.Name : fileName;
                    try
                    {
                        if (installHost != null) installHost.Invoke(null, new object[] { host });
                        else installEmpty.Invoke(null, null);

                        XSRuntimeBridge.RegisterPlugin(id, t);
                        RecordExternal(new XingShuPluginRecord
                        {
                            Id = id,
                            Name = name,
                            Version = attr != null ? attr.Version : "1.0.0",
                            Author = attr != null ? attr.Author : "外部插件",
                            Description = attr != null ? attr.Description : "通过静态 Install 入口适配接入",
                            Category = attr != null ? attr.Category : "扩展插件",
                            FilePath = dllPath,
                            State = XingShuPluginState.Loaded,
                            IsLegacyEntry = true,
                        });
                        XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 外部兼容插件已接入: " + id);
                    }
                    catch (Exception ex)
                    {
                        RecordExternal(new XingShuPluginRecord
                        {
                            Id = id,
                            Name = name,
                            Version = attr != null ? attr.Version : "?",
                            Author = attr != null ? attr.Author : "外部插件",
                            Description = "静态 Install 入口调用异常（已隔离）",
                            Category = "扩展插件",
                            FilePath = dllPath,
                            State = XingShuPluginState.Failed,
                            ErrorMessage = ex.GetType().Name + ": " + ex.Message,
                            IsLegacyEntry = true,
                        });
                    }
                }
            }

            if (mountedCount == 0)
            {
                RecordExternal(new XingShuPluginRecord
                {
                    Id = fileName,
                    Name = fileName,
                    Version = "-",
                    Author = "外部程序集",
                    Description = "未找到 IXingShuPlugin 或 public static Install 入口",
                    Category = "扩展插件",
                    FilePath = dllPath,
                    State = XingShuPluginState.Failed,
                    ErrorMessage = "No IXingShuPlugin or Install entry point found",
                });
            }
        }

        private static void RecordExternal(XingShuPluginRecord rec)
        {
            lock (SyncRoot)
            {
                ExternalRecords.Add(rec);
            }
        }

        private sealed class PluginConfigStoreImpl : IXingShuConfigStore
        {
            private readonly string _prefix;

            internal PluginConfigStoreImpl(string pluginId)
            {
                string clean = string.IsNullOrEmpty(pluginId) ? "ext" : pluginId.Trim().Replace(' ', '_');
                _prefix = "XINGSHU_EXT_" + clean + "_";
            }

            private string Key(string key) => _prefix + (key ?? string.Empty);

            public bool HasKey(string key) => XingShuConfigService.HasKey(Key(key));
            public bool GetBool(string key, bool defaultValue = false) => XingShuConfigService.GetBool(Key(key), defaultValue);
            public void SetBool(string key, bool value) => XingShuConfigService.SetBool(Key(key), value);
            public int GetInt(string key, int defaultValue = 0) => XingShuConfigService.GetInt(Key(key), defaultValue);
            public void SetInt(string key, int value) => XingShuConfigService.SetInt(Key(key), value);
            public float GetFloat(string key, float defaultValue = 0f) => XingShuConfigService.GetFloat(Key(key), defaultValue);
            public void SetFloat(string key, float value) => XingShuConfigService.SetFloat(Key(key), value);
            public string GetString(string key, string defaultValue = "") => XingShuConfigService.GetString(Key(key), defaultValue);
            public void SetString(string key, string value) => XingShuConfigService.SetString(Key(key), value);
            public void ResetKey(string key) => XingShuConfigService.ResetKey(Key(key));
            public void Save() => XingShuConfigService.Save();
        }

        private sealed class PluginContextImpl : IXingShuPluginContext
        {
            private readonly string _pluginId;

            public string EngineVersion => XingShuPluginEngine.EngineVersion;
            public int ApiVersion => XingShuPluginEngine.ApiVersion;
            public bool IsMobile => XingShuMobileUIHelper.IsMobile;
            public string PluginsDirectory { get; }
            public GameObject HostObject { get; }
            public IXingShuConfigStore Config { get; }
            public XingShuEngineEvents Events => SharedEvents;

            internal PluginContextImpl(string pluginId, GameObject host, string pluginsDir)
            {
                _pluginId = pluginId ?? "ext";
                HostObject = host;
                PluginsDirectory = pluginsDir ?? string.Empty;
                Config = new PluginConfigStoreImpl(_pluginId);
            }

            public T AddComponent<T>() where T : Component
            {
                if (HostObject == null) return null;
                T existing = HostObject.GetComponent<T>();
                return existing != null ? existing : HostObject.AddComponent<T>();
            }

            public void RegisterSettingsPage(IXingShuExternalPage page)
            {
                XingShuCenterPluginHost.RegisterPage(page);
            }

            public void RegisterSimplePage(
                string id,
                string title,
                string category,
                string subtitle,
                int order,
                Action<GameObject> buildContent,
                Action onSync = null,
                Func<bool> isAvailable = null)
            {
                XingShuCenterPluginHost.RegisterSimplePage(id, title, category, subtitle, order, buildContent, onSync, isAvailable);
            }

            public void RegisterQuickAction(XingShuQuickActionSpec spec)
            {
                if (spec == null || string.IsNullOrEmpty(spec.Title) || spec.OnClick == null) return;
                string id = string.IsNullOrEmpty(spec.Id) ? (_pluginId + "." + spec.Title) : spec.Id;
                AssistBall.RegisterAction(
                    id,
                    spec.Title,
                    () =>
                    {
                        try { spec.OnClick(); }
                        catch (Exception ex) { LogError("QuickAction failed (" + id + "): " + ex.Message); }
                    },
                    spec.Order,
                    spec.Description ?? string.Empty,
                    string.IsNullOrEmpty(spec.Icon) ? "✦" : spec.Icon,
                    spec.IsActive == null ? null : (Func<bool>)(() =>
                    {
                        try { return spec.IsActive(); }
                        catch { return false; }
                    }));
            }

            public void RegisterMonsterHeadBadge(string providerId, int order, MonsterHeadBadgeProvider provider)
            {
                MonsterHeadBadgeHost.RegisterProvider(providerId, order, provider);
            }

            public void UnregisterMonsterHeadBadge(string providerId)
            {
                MonsterHeadBadgeHost.UnregisterProvider(providerId);
            }

            public void RegisterPlayerCardBadge(string providerId, int order, PlayerCardBadgeProvider provider)
            {
                PlayerCardBadgeHost.RegisterCardProvider(providerId, order, provider);
            }

            public void UnregisterPlayerCardBadge(string providerId)
            {
                PlayerCardBadgeHost.UnregisterCardProvider(providerId);
            }

            public void RegisterRoomBanner(string providerId, int order, RoomBannerProvider provider)
            {
                PlayerCardBadgeHost.RegisterBannerProvider(providerId, order, provider);
            }

            public void UnregisterRoomBanner(string providerId)
            {
                PlayerCardBadgeHost.UnregisterBannerProvider(providerId);
            }

            public void LogInfo(string message)
            {
                XingShuRuntimeHost.LogLifecycle("[Plugin:" + _pluginId + "] " + (message ?? string.Empty));
            }

            public void LogWarn(string message)
            {
                Debug.LogWarning("[XingShu Plugin:" + _pluginId + "] " + (message ?? string.Empty));
            }

            public void LogError(string message)
            {
                Debug.LogError("[XingShu Plugin:" + _pluginId + "] " + (message ?? string.Empty));
            }
        }
    }
}
