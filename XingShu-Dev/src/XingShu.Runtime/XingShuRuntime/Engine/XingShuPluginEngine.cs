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
    /// Independent, fault-isolated XingShu Core Plugin Engine (v2.1.0).
    /// Responsibilities:
    /// 1. Strict allowlist enforcement for built-in official modules.
    /// 2. External third-party C# plugin discovery and loading from <c>xingshu/plugins/*.dll</c>,
    ///    <c>xingshu/plugins/*/*.dll</c>, and manifest-driven <c>plugin.json</c>/<c>mod.json</c>
    ///    packages (including versioned <c>hotpatches/*.dll</c>) via HybridCLR-safe <c>Assembly.Load(byte[])</c>.
    /// 3. In-game hot-reload, Commit-After-Init transactional hot-swap, live enable/disable,
    ///    live uninstall, optional state handoff (<see cref="IXingShuHotReloadablePlugin"/>),
    ///    and HybridCLR 4-tier dynamic assembly slot budget protection (<see cref="XingShuAssemblyLoadBudget"/>).
    /// 4. Scoped resource tracking so stopping or replacing a plugin cleanly tears down its
    ///    components, settings pages, AssistBall quick actions, and badge providers without
    ///    affecting newly hot-swapped instances.
    /// </summary>
    public static class XingShuPluginEngine
    {
        public const string EngineVersion = "2.1.0";
        public const int ApiVersion = 1;

        private sealed class LoadedAssemblyEntry
        {
            public string Name;
            public string Sha256;
            public Assembly Assembly;
        }

        private sealed class PluginSlot
        {
            public string SlotKey; // Normalized plugin directory (or dll path for loose top-level DLL)
            public string PluginDirectory;
            public string ActiveDllPath;
            public string ActiveAssemblyName;
            public string ActiveSha256;
            public string WorkshopModId;
            public List<IXingShuPlugin> LivePlugins = new List<IXingShuPlugin>();
            public List<PluginScope> LiveScopes = new List<PluginScope>();
            public List<XingShuPluginRecord> Records = new List<XingShuPluginRecord>();
        }

        private static readonly object SyncRoot = new object();
        private static readonly Dictionary<string, PluginSlot> SlotsByKey = new Dictionary<string, PluginSlot>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, LoadedAssemblyEntry> LoadedAssembliesByName = new Dictionary<string, LoadedAssemblyEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly XingShuAssemblyLoadBudget LoadBudget = new XingShuAssemblyLoadBudget();
        private static readonly XingShuEngineEvents SharedEvents = new XingShuEngineEvents();
        private static GameObject _hostObject;
        private static bool _externalBooted;
        private static int _revision;

        public static event Action PluginsChanged;

        /// <summary>
        /// Engine-level read-only match &amp; room event bus.
        /// </summary>
        public static XingShuEngineEvents Events => SharedEvents;

        /// <summary>
        /// Monotonically increasing revision incremented whenever plugins load, hot-swap, toggle, or uninstall.
        /// </summary>
        public static int Revision
        {
            get { lock (SyncRoot) return _revision; }
        }

        /// <summary>
        /// HybridCLR session dynamic-assembly budget statistics.
        /// </summary>
        public static void GetLoadBudgetStats(out int used, out int max)
        {
            used = LoadBudget.UsedCount;
            max = LoadBudget.MaxCount;
        }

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
                    string resolved = LauncherModules.ActivePluginsDirectory;
                    if (!string.IsNullOrEmpty(resolved) && Directory.Exists(resolved))
                        return resolved;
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
        /// Snapshot of all discovered external plugin DLLs (loaded, disabled, failed, or pending restart).
        /// </summary>
        public static XingShuPluginRecord[] GetExternalPluginSnapshot()
        {
            lock (SyncRoot)
            {
                var list = new List<XingShuPluginRecord>();
                foreach (var kv in SlotsByKey)
                {
                    if (kv.Value?.Records == null) continue;
                    for (int i = 0; i < kv.Value.Records.Count; i++)
                    {
                        list.Add(CloneRecord(kv.Value.Records[i]));
                    }
                }
                list.Sort((a, b) => string.Compare(a.Name ?? a.Id, b.Name ?? b.Id, StringComparison.OrdinalIgnoreCase));
                return list.ToArray();
            }
        }

        /// <summary>
        /// Registers an optional cleanup callback bound to the currently active plugin scope.
        /// </summary>
        public static void RegisterPluginCleanup(string pluginId, Action cleanup)
        {
            if (string.IsNullOrEmpty(pluginId) || cleanup == null) return;
            lock (SyncRoot)
            {
                foreach (var slot in SlotsByKey.Values)
                {
                    for (int i = 0; i < slot.LiveScopes.Count; i++)
                    {
                        if (string.Equals(slot.LiveScopes[i].PluginId, pluginId, StringComparison.OrdinalIgnoreCase))
                        {
                            slot.LiveScopes[i].AddCleanup(cleanup);
                            return;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Backwards-compatible entry point: immediately disables or enables an external plugin live in-game
        /// and persists the <c>.disabled</c> marker on disk.
        /// </summary>
        public static bool SetExternalPluginDisabledOnDisk(string dllPath, bool disabled)
        {
            return HotSetPluginDisabled(dllPath, disabled, out _);
        }

        /// <summary>
        /// Live enables or disables an external plugin immediately without restarting the game.
        /// Disabling tears down components/pages/quick-actions/badges cleanly; enabling hot-loads immediately.
        /// </summary>
        public static bool HotSetPluginDisabled(string dllPath, bool disabled, out string statusMessage)
        {
            statusMessage = string.Empty;
            if (string.IsNullOrEmpty(dllPath))
            {
                statusMessage = "无效的插件路径。";
                return false;
            }

            try
            {
                string pluginsDir = PluginsDirectory;
                if (!string.IsNullOrEmpty(pluginsDir) && Directory.Exists(pluginsDir))
                {
                    XingShuPluginMetadata.RejectEscapingOrSymlink(pluginsDir, dllPath);
                }

                string marker = dllPath + ".disabled";
                if (disabled)
                {
                    File.WriteAllText(marker, "disabled-by-xingshu-engine\n");
                    PluginSlot slot = FindSlotByPath(dllPath);
                    if (slot != null)
                    {
                        StopSlotInstances(slot);
                        string name = slot.Records.Count > 0 ? slot.Records[0].Name : Path.GetFileNameWithoutExtension(dllPath);
                        string id = slot.Records.Count > 0 ? slot.Records[0].Id : name;
                        string ver = slot.Records.Count > 0 ? slot.Records[0].Version : "-";
                        string author = slot.Records.Count > 0 ? slot.Records[0].Author : "外部插件";
                        string cat = slot.Records.Count > 0 ? slot.Records[0].Category : "扩展插件";
                        string wsId = slot.WorkshopModId;
                        slot.Records.Clear();
                        slot.Records.Add(new XingShuPluginRecord
                        {
                            Id = id,
                            Name = name,
                            Version = ver,
                            Author = author,
                            Description = "已即时停用（点「启用插件」可立即恢复，无需重启）",
                            Category = cat,
                            FilePath = dllPath,
                            PluginDirectory = slot.PluginDirectory,
                            WorkshopModId = wsId,
                            AssemblyName = slot.ActiveAssemblyName,
                            Sha256 = slot.ActiveSha256,
                            State = XingShuPluginState.Disabled,
                            StatusNote = "已热停用",
                        });
                        NotifyChanged();
                    }
                    statusMessage = "已即时停用插件（页面与悬浮球项已回收）。";
                    return true;
                }
                else
                {
                    if (File.Exists(marker)) File.Delete(marker);
                    bool ok = HotReloadPlugin(dllPath, forceRestart: true, out statusMessage);
                    if (ok && string.IsNullOrEmpty(statusMessage))
                        statusMessage = "已即时启用并激活插件。";
                    return ok;
                }
            }
            catch (Exception ex)
            {
                statusMessage = "切换插件状态失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Immediately stops and removes an external plugin from disk (and frees all live UI/components/badges).
        /// Never touches <c>xingshu/plugins/</c> root or official <c>.module</c> files.
        /// </summary>
        public static bool HotUninstallPlugin(string dllOrFolderPath, out string statusMessage)
        {
            statusMessage = string.Empty;
            if (string.IsNullOrEmpty(dllOrFolderPath))
            {
                statusMessage = "无效的插件路径。";
                return false;
            }

            string pluginsDir = PluginsDirectory;
            if (string.IsNullOrEmpty(pluginsDir) || !Directory.Exists(pluginsDir))
            {
                statusMessage = "插件目录不存在。";
                return false;
            }

            try
            {
                string fullRoot = Path.GetFullPath(pluginsDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                XingShuPluginMetadata.RejectEscapingOrSymlink(fullRoot, dllOrFolderPath);

                PluginSlot slot = FindSlotByPath(dllOrFolderPath);
                if (slot != null)
                {
                    StopSlotInstances(slot);
                    lock (SyncRoot)
                    {
                        SlotsByKey.Remove(slot.SlotKey);
                    }
                }

                string targetDir = null;
                if (Directory.Exists(dllOrFolderPath))
                {
                    targetDir = Path.GetFullPath(dllOrFolderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }
                else if (File.Exists(dllOrFolderPath) || File.Exists(dllOrFolderPath + ".disabled"))
                {
                    string parent = Path.GetFullPath(Path.GetDirectoryName(dllOrFolderPath) ?? string.Empty)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (!string.Equals(parent, fullRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        // Dedicated plugin subfolder (e.g. xingshu/plugins/XingShu.LowHpMusic)
                        targetDir = GetTopLevelSubfolderUnderRoot(fullRoot, parent);
                    }
                }

                if (!string.IsNullOrEmpty(targetDir) && !string.Equals(targetDir, fullRoot, StringComparison.OrdinalIgnoreCase))
                {
                    XingShuPluginMetadata.RejectEscapingOrSymlink(fullRoot, targetDir);
                    if (Directory.Exists(targetDir))
                    {
                        // Guard: never delete a directory containing official .module files
                        string[] officialModules = Directory.GetFiles(targetDir, "*.module", SearchOption.AllDirectories);
                        if (officialModules.Length > 0)
                        {
                            statusMessage = "目标目录包含官方模块文件，已中止卸载以保护核心。";
                            return false;
                        }
                        Directory.Delete(targetDir, recursive: true);
                    }
                }
                else
                {
                    // Loose top-level DLL inside xingshu/plugins/
                    if (File.Exists(dllOrFolderPath) && dllOrFolderPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                        File.Delete(dllOrFolderPath);
                    if (File.Exists(dllOrFolderPath + ".disabled"))
                        File.Delete(dllOrFolderPath + ".disabled");
                }

                NotifyChanged();
                statusMessage = "已热卸载插件并清理全部文件。";
                XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 已热卸载外部插件: " + dllOrFolderPath);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "卸载插件失败：" + ex.Message;
                XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 卸载外部插件异常: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Rescans <c>xingshu/plugins/</c> live in-game:
        /// - Stops and removes plugins whose files disappeared;
        /// - Hot-loads newly dropped DLLs / folders;
        /// - Hot-swaps or flags PendingRestart for plugins whose DLL or manifest changed on disk.
        /// </summary>
        public static string RescanAndHotReloadAll()
        {
            GameObject host = ResolveHostObject();
            if (host == null) return "宿主尚未就绪，请稍后重试。";

            string dir = PluginsDirectory;
            if (string.IsNullOrEmpty(dir)) return "插件目录不可用。";
            try { Directory.CreateDirectory(dir); } catch { }

            List<string> candidates = CollectCandidateDlls(dir);
            var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int loadedNew = 0, reloaded = 0, pending = 0, failed = 0, removed = 0;

            for (int i = 0; i < candidates.Count; i++)
            {
                string dllPath = candidates[i];
                string slotKey = ComputeSlotKey(dir, dllPath);
                activeKeys.Add(slotKey);

                PluginSlot existing;
                lock (SyncRoot) SlotsByKey.TryGetValue(slotKey, out existing);

                if (existing == null)
                {
                    if (HotReloadPlugin(dllPath, forceRestart: false, out _)) loadedNew++;
                    else failed++;
                    continue;
                }

                // Check if disk DLL path, SHA-256, or disabled marker changed
                bool diskDisabled = File.Exists(dllPath + ".disabled");
                bool wasDisabled = existing.Records.Count > 0 && existing.Records[0].State == XingShuPluginState.Disabled;
                if (diskDisabled != wasDisabled)
                {
                    HotSetPluginDisabled(dllPath, diskDisabled, out _);
                    reloaded++;
                    continue;
                }
                if (diskDisabled) continue;

                string diskSha = SafeReadFileSha256(dllPath);
                bool changed = !string.Equals(existing.ActiveDllPath, dllPath, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrEmpty(diskSha) && !string.Equals(existing.ActiveSha256, diskSha, StringComparison.OrdinalIgnoreCase));
                if (changed)
                {
                    HotReloadPlugin(dllPath, forceRestart: true, out _);
                    PluginSlot after;
                    lock (SyncRoot) SlotsByKey.TryGetValue(slotKey, out after);
                    if (after != null && after.Records.Count > 0 && after.Records[0].State == XingShuPluginState.PendingRestart)
                        pending++;
                    else if (after != null && after.Records.Count > 0 && after.Records[0].State == XingShuPluginState.Loaded)
                        reloaded++;
                    else
                        failed++;
                }
            }

            // Stop & remove slots whose files were deleted from disk
            var toRemove = new List<PluginSlot>();
            lock (SyncRoot)
            {
                foreach (var kv in SlotsByKey)
                {
                    if (!activeKeys.Contains(kv.Key))
                        toRemove.Add(kv.Value);
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                StopSlotInstances(toRemove[i]);
                lock (SyncRoot) SlotsByKey.Remove(toRemove[i].SlotKey);
                removed++;
            }

            if (loadedNew > 0 || reloaded > 0 || pending > 0 || failed > 0 || removed > 0)
                NotifyChanged();

            if (loadedNew == 0 && reloaded == 0 && pending == 0 && failed == 0 && removed == 0)
                return $"扫描完成：当前共 {candidates.Count} 项插件，均无变动。";

            var parts = new List<string>();
            if (loadedNew > 0) parts.Add($"新热载 {loadedNew}");
            if (reloaded > 0) parts.Add($"热替换 {reloaded}");
            if (pending > 0) parts.Add($"待重启 {pending}");
            if (removed > 0) parts.Add($"已移除 {removed}");
            if (failed > 0) parts.Add($"异常 {failed}");
            return "热扫描完成：" + string.Join(" · ", parts.ToArray());
        }

        /// <summary>
        /// Transactional Commit-After-Init hot-reload / hot-swap of a single plugin DLL or folder.
        /// - If <c>AssemblyName</c> is new: reserves HybridCLR budget, loads new assembly, initializes new instance,
        ///   and ONLY stops the old instance after the new instance succeeds (rolling back automatically on failure).
        /// - If <c>AssemblyName</c> matches a cached assembly with identical SHA-256: reuses cached assembly (0 slots)
        ///   and cleanly restarts the instance with optional state handoff.
        /// - If <c>AssemblyName</c> collides with a previously loaded assembly having DIFFERENT bytes: safely preserves
        ///   the running old version and marks <see cref="XingShuPluginState.PendingRestart"/> so HybridCLR never corrupts.
        /// </summary>
        public static bool HotReloadPlugin(string dllOrFolderPath, bool forceRestart, out string statusMessage)
        {
            statusMessage = string.Empty;
            GameObject host = ResolveHostObject();
            if (host == null)
            {
                statusMessage = "宿主对象未就绪。";
                return false;
            }

            string pluginsDir = PluginsDirectory;
            if (string.IsNullOrEmpty(pluginsDir))
            {
                statusMessage = "插件根目录不可用。";
                return false;
            }

            string dllPath = ResolveTargetDllPath(pluginsDir, dllOrFolderPath);
            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
            {
                statusMessage = "未找到可加载的插件 DLL 文件。";
                return false;
            }

            try
            {
                XingShuPluginMetadata.RejectEscapingOrSymlink(pluginsDir, dllPath);
            }
            catch (Exception ex)
            {
                statusMessage = ex.Message;
                return false;
            }

            string fileName = Path.GetFileName(dllPath);
            if (IsReservedSystemDll(fileName))
            {
                statusMessage = "禁止加载保留系统/框架 DLL: " + fileName;
                return false;
            }

            string slotKey = ComputeSlotKey(pluginsDir, dllPath);
            string pluginDir = ResolvePluginFolder(pluginsDir, dllPath);
            XingShuPluginSidecar sidecar = !string.IsNullOrEmpty(pluginDir)
                ? XingShuPluginMetadata.TryReadSidecar(pluginDir)
                : null;

            PluginSlot slot;
            lock (SyncRoot)
            {
                if (!SlotsByKey.TryGetValue(slotKey, out slot))
                {
                    slot = new PluginSlot
                    {
                        SlotKey = slotKey,
                        PluginDirectory = pluginDir,
                        ActiveDllPath = dllPath,
                        WorkshopModId = sidecar != null ? sidecar.WorkshopModId : string.Empty,
                    };
                    SlotsByKey[slotKey] = slot;
                }
                else
                {
                    slot.PluginDirectory = pluginDir;
                    if (sidecar != null && !string.IsNullOrEmpty(sidecar.WorkshopModId))
                        slot.WorkshopModId = sidecar.WorkshopModId;
                }
            }

            string stem = Path.GetFileNameWithoutExtension(dllPath) ?? "plugin";
            if (File.Exists(dllPath + ".disabled"))
            {
                StopSlotInstances(slot);
                slot.ActiveDllPath = dllPath;
                slot.Records.Clear();
                slot.Records.Add(new XingShuPluginRecord
                {
                    Id = sidecar != null && !string.IsNullOrEmpty(sidecar.Id) ? sidecar.Id : stem,
                    Name = sidecar != null && !string.IsNullOrEmpty(sidecar.Name) ? sidecar.Name : stem,
                    Version = sidecar != null && !string.IsNullOrEmpty(sidecar.Version) ? sidecar.Version : "-",
                    Author = "外部插件",
                    Description = "已在插件管理器中停用（点「启用插件」可即时恢复）",
                    Category = "扩展插件",
                    FilePath = dllPath,
                    PluginDirectory = pluginDir,
                    WorkshopModId = slot.WorkshopModId,
                    State = XingShuPluginState.Disabled,
                    StatusNote = "已停用",
                });
                NotifyChanged();
                statusMessage = "插件当前处于停用状态。";
                return true;
            }

            byte[] raw;
            try
            {
                raw = File.ReadAllBytes(dllPath);
                if (!XingShuPluginMetadata.HasPeMzHeader(raw))
                    throw new InvalidOperationException("文件不是有效的 .NET PE/DLL 程序集。");
            }
            catch (Exception ex)
            {
                RecordSlotFailure(slot, stem, dllPath, pluginDir, "读取 DLL 失败", ex);
                statusMessage = "读取 DLL 失败：" + ex.Message;
                return false;
            }

            string newSha256 = XingShuPluginMetadata.ComputeSha256Hex(raw);
            if (sidecar != null && XingShuPluginMetadata.IsValidSha256(sidecar.Sha256)
                && !string.IsNullOrEmpty(sidecar.File)
                && string.Equals(Path.GetFullPath(Path.Combine(pluginDir, sidecar.File.Replace('/', Path.DirectorySeparatorChar))), Path.GetFullPath(dllPath), StringComparison.OrdinalIgnoreCase)
                && !string.Equals(sidecar.Sha256, newSha256, StringComparison.OrdinalIgnoreCase))
            {
                RecordSlotFailure(slot, stem, dllPath, pluginDir, "清单 SHA-256 校验不匹配", new InvalidOperationException("DLL 哈希与清单不一致"));
                statusMessage = "插件 SHA-256 与清单不一致，已拒绝加载。";
                return false;
            }

            string peAsmName = XingShuPluginMetadata.TryReadPeAssemblySimpleName(raw);
            string declaredAsmName = sidecar != null && !string.IsNullOrEmpty(sidecar.Assembly) ? sidecar.Assembly : peAsmName;
            string effectiveAsmName = !string.IsNullOrEmpty(peAsmName) ? peAsmName : (!string.IsNullOrEmpty(declaredAsmName) ? declaredAsmName : stem);

            // Check assembly identity cache BEFORE calling Assembly.Load(raw)
            LoadedAssemblyEntry cachedAsm = null;
            lock (SyncRoot)
            {
                LoadedAssembliesByName.TryGetValue(effectiveAsmName, out cachedAsm);
            }

            if (cachedAsm != null && !string.Equals(cachedAsm.Sha256, newSha256, StringComparison.OrdinalIgnoreCase))
            {
                // Same AssemblyName with DIFFERENT bytes cannot be safely unloaded/reloaded in HybridCLR.
                // Preserve running old version & clearly mark PendingRestart.
                string pendingVer = sidecar != null && !string.IsNullOrEmpty(sidecar.Version) ? sidecar.Version : "新版";
                if (slot.Records.Count > 0)
                {
                    for (int i = 0; i < slot.Records.Count; i++)
                    {
                        slot.Records[i].State = XingShuPluginState.PendingRestart;
                        slot.Records[i].PendingVersion = pendingVer;
                        slot.Records[i].FilePath = dllPath;
                        slot.Records[i].StatusNote = $"已更新至 {pendingVer}（同名程序集需重启游戏生效）";
                    }
                }
                else
                {
                    slot.Records.Add(new XingShuPluginRecord
                    {
                        Id = sidecar != null && !string.IsNullOrEmpty(sidecar.Id) ? sidecar.Id : stem,
                        Name = sidecar != null && !string.IsNullOrEmpty(sidecar.Name) ? sidecar.Name : stem,
                        Version = pendingVer,
                        Author = "外部插件",
                        Description = "新版 DLL 已安全写入磁盘，因程序集名与已载入版本相同，重启游戏即可切换至新版。",
                        Category = "扩展插件",
                        FilePath = dllPath,
                        PluginDirectory = pluginDir,
                        WorkshopModId = slot.WorkshopModId,
                        AssemblyName = effectiveAsmName,
                        Sha256 = newSha256,
                        PendingVersion = pendingVer,
                        State = XingShuPluginState.PendingRestart,
                        StatusNote = "同名程序集需重启生效",
                    });
                }
                NotifyChanged();
                statusMessage = $"新版文件已落地 ({pendingVer})，因复用程序集名「{effectiveAsmName}」需重启游戏生效。";
                XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 检测到同名程序集更新，已标记待重启: " + effectiveAsmName + " -> " + pendingVer);
                return true;
            }

            // If exact same assembly & SHA-256 is already live and caller didn't request forceRestart, no-op.
            if (!forceRestart && slot.LivePlugins.Count > 0
                && string.Equals(slot.ActiveSha256, newSha256, StringComparison.OrdinalIgnoreCase)
                && string.Equals(slot.ActiveDllPath, dllPath, StringComparison.OrdinalIgnoreCase))
            {
                statusMessage = "插件已是当前运行版本。";
                return true;
            }

            // Capture optional in-memory state from running old plugin instances before transition
            var carriedState = new Dictionary<string, string>(StringComparer.Ordinal);
            CaptureSlotState(slot, carriedState);

            // If reusing the SAME Assembly (same SHA-256 hot-restart), stop old instance FIRST
            // so AddComponent<T>() on HostObject doesn't pick up a soon-to-be-destroyed same-Type component.
            bool sameAssemblyRestart = cachedAsm != null && slot.LivePlugins.Count > 0
                && string.Equals(slot.ActiveAssemblyName, effectiveAsmName, StringComparison.OrdinalIgnoreCase);
            if (sameAssemblyRestart)
            {
                StopSlotInstances(slot);
            }

            Assembly asm;
            if (cachedAsm != null)
            {
                asm = cachedAsm.Assembly;
            }
            else
            {
                if (!LoadBudget.TryReserve(effectiveAsmName, raw.Length, out string budgetErr))
                {
                    if (slot.Records.Count > 0)
                    {
                        for (int i = 0; i < slot.Records.Count; i++)
                        {
                            slot.Records[i].State = XingShuPluginState.PendingRestart;
                            slot.Records[i].StatusNote = budgetErr;
                        }
                        NotifyChanged();
                    }
                    else
                    {
                        RecordSlotFailure(slot, stem, dllPath, pluginDir, "动态加载槽位已满", new InvalidOperationException(budgetErr));
                    }
                    statusMessage = budgetErr;
                    return false;
                }

                try
                {
                    asm = Assembly.Load(raw);
                    string realAsmName = asm.GetName().Name ?? effectiveAsmName;
                    effectiveAsmName = realAsmName;
                    lock (SyncRoot)
                    {
                        LoadedAssembliesByName[realAsmName] = new LoadedAssemblyEntry
                        {
                            Name = realAsmName,
                            Sha256 = newSha256,
                            Assembly = asm,
                        };
                    }
                }
                catch (Exception ex)
                {
                    XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 外部 DLL 加载失败 (" + stem + "): " + ex.Message);
                    if (slot.LivePlugins.Count == 0)
                        RecordSlotFailure(slot, stem, dllPath, pluginDir, "程序集加载失败", ex);
                    statusMessage = "程序集加载失败：" + ex.Message;
                    return false;
                }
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
                catch { types = Array.Empty<Type>(); }
            }
            catch (Exception ex)
            {
                if (slot.LivePlugins.Count == 0)
                    RecordSlotFailure(slot, stem, dllPath, pluginDir, "扫描插件入口失败", ex);
                statusMessage = "扫描插件入口失败：" + ex.Message;
                return false;
            }

            // Stage candidate instances & scopes BEFORE stopping old instances (Commit-After-Init!)
            var newPlugins = new List<IXingShuPlugin>();
            var newScopes = new List<PluginScope>();
            var newRecords = new List<XingShuPluginRecord>();
            Exception firstInitError = null;
            int mountedCount = 0;

            // 1. Primary path: IXingShuPlugin implementations
            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i];
                if (t == null || t.IsAbstract || t.IsInterface) continue;
                if (!typeof(IXingShuPlugin).IsAssignableFrom(t)) continue;

                mountedCount++;
                IXingShuPlugin plugin = null;
                PluginScope scope = null;
                try
                {
                    plugin = (IXingShuPlugin)Activator.CreateInstance(t);
                    string id = string.IsNullOrEmpty(plugin.Id) ? t.FullName : plugin.Id;
                    scope = new PluginScope(id, plugin);
                    var ctx = new PluginContextImpl(id, host, pluginsDir, scope);
                    plugin.Initialize(ctx);

                    if (carriedState.Count > 0 && plugin is IXingShuHotReloadablePlugin hotPlugin)
                    {
                        try { hotPlugin.RestoreHotReloadState(carriedState); }
                        catch (Exception rex) { XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 恢复热载状态异常 (" + id + "): " + rex.Message); }
                    }

                    XSRuntimeBridge.RegisterPlugin(id, plugin);
                    newPlugins.Add(plugin);
                    newScopes.Add(scope);
                    newRecords.Add(new XingShuPluginRecord
                    {
                        Id = id,
                        Name = string.IsNullOrEmpty(plugin.Name) ? id : plugin.Name,
                        Version = string.IsNullOrEmpty(plugin.Version) ? (sidecar != null && !string.IsNullOrEmpty(sidecar.Version) ? sidecar.Version : "1.0.0") : plugin.Version,
                        Author = string.IsNullOrEmpty(plugin.Author) ? "社区作者" : plugin.Author,
                        Description = plugin.Description ?? string.Empty,
                        Category = string.IsNullOrEmpty(plugin.Category) ? "扩展插件" : plugin.Category,
                        FilePath = dllPath,
                        PluginDirectory = pluginDir,
                        WorkshopModId = slot.WorkshopModId,
                        AssemblyName = effectiveAsmName,
                        Sha256 = newSha256,
                        State = XingShuPluginState.Loaded,
                        IsHotReloadable = true,
                        StatusNote = sameAssemblyRestart ? "已热重载" : (slot.LivePlugins.Count > 0 ? "已热替换生效" : "运行中"),
                    });
                }
                catch (Exception ex)
                {
                    firstInitError = firstInitError ?? ex;
                    XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 外部插件初始化异常 (" + t.FullName + "): " + ex.Message);
                    TeardownSingle(plugin, scope);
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
                    string id = attr != null && !string.IsNullOrEmpty(attr.Id) ? attr.Id : (t.FullName ?? stem);
                    string name = attr != null && !string.IsNullOrEmpty(attr.Name) ? attr.Name : stem;
                    try
                    {
                        if (installHost != null) installHost.Invoke(null, new object[] { host });
                        else installEmpty.Invoke(null, null);

                        XSRuntimeBridge.RegisterPlugin(id, t);
                        newRecords.Add(new XingShuPluginRecord
                        {
                            Id = id,
                            Name = name,
                            Version = attr != null ? attr.Version : "1.0.0",
                            Author = attr != null ? attr.Author : "外部插件",
                            Description = attr != null ? attr.Description : "通过静态 Install 入口适配接入",
                            Category = attr != null ? attr.Category : "扩展插件",
                            FilePath = dllPath,
                            PluginDirectory = pluginDir,
                            WorkshopModId = slot.WorkshopModId,
                            AssemblyName = effectiveAsmName,
                            Sha256 = newSha256,
                            State = XingShuPluginState.Loaded,
                            IsLegacyEntry = true,
                            IsHotReloadable = false,
                            StatusNote = "静态入口接入",
                        });
                    }
                    catch (Exception ex)
                    {
                        firstInitError = firstInitError ?? ex;
                        XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 静态 Install 入口调用异常 (" + id + "): " + ex.Message);
                    }
                }
            }

            // Transaction Decision: if candidate failed to mount anything, roll back and keep old live version!
            if (newRecords.Count == 0)
            {
                if (slot.LivePlugins.Count > 0)
                {
                    statusMessage = "新版本初始化失败，已自动回滚保留原版本：" + (firstInitError != null ? firstInitError.Message : "未找到有效入口");
                    XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] " + statusMessage);
                    return false;
                }

                Exception err = firstInitError ?? new InvalidOperationException("未找到 IXingShuPlugin 或 public static Install 入口");
                RecordSlotFailure(slot, stem, dllPath, pluginDir,
                    firstInitError != null ? "插件初始化阶段异常（已隔离）" : "未找到有效插件入口", err);
                statusMessage = err.Message;
                return false;
            }

            // Commit! Stop old instances (owner-checked unregister won't touch new instances' pages/actions/badges)
            if (slot.LivePlugins.Count > 0 || slot.LiveScopes.Count > 0)
            {
                StopSlotInstances(slot);
            }

            slot.ActiveDllPath = dllPath;
            slot.ActiveAssemblyName = effectiveAsmName;
            slot.ActiveSha256 = newSha256;
            slot.LivePlugins = newPlugins;
            slot.LiveScopes = newScopes;
            slot.Records = newRecords;

            NotifyChanged();
            string label = newRecords[0].Name + " v" + newRecords[0].Version;
            statusMessage = sameAssemblyRestart
                ? $"已热重载 {label}"
                : $"已热激活 {label}";
            XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 外部插件已激活: " + newRecords[0].Id + " (" + newRecords[0].Version + ", asm=" + effectiveAsmName + ")");
            return true;
        }

        internal static bool IsReservedSystemDll(string fileName)
        {
            return XingShuPluginMetadata.IsReservedSystemDll(fileName);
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
                _hostObject = host;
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
                HotReloadPlugin(candidates[i], forceRestart: false, out _);
            }
        }

        internal static List<string> CollectCandidateDlls(string pluginsDir)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(pluginsDir) || !Directory.Exists(pluginsDir)) return result;

            try
            {
                // 1. Top-level loose DLLs in xingshu/plugins/*.dll
                string[] topFiles = Directory.GetFiles(pluginsDir, "*.dll");
                Array.Sort(topFiles, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < topFiles.Length; i++)
                {
                    string name = Path.GetFileName(topFiles[i]);
                    if (!IsReservedSystemDll(name)) result.Add(topFiles[i]);
                }

                // 2. Plugin subfolders xingshu/plugins/<Folder>/
                string[] subDirs = Directory.GetDirectories(pluginsDir);
                Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
                for (int d = 0; d < subDirs.Length; d++)
                {
                    try
                    {
                        string folderName = Path.GetFileName(subDirs[d]);
                        if (string.IsNullOrEmpty(folderName) || folderName.StartsWith(".", StringComparison.Ordinal))
                            continue;

                        // If subfolder declares an active DLL via plugin.json / mod.json / .xingshu-plugin-meta.json,
                        // load ONLY that declared active DLL (never double-load rollback DLLs in hotpatches/).
                        XingShuPluginSidecar sidecar = XingShuPluginMetadata.TryReadSidecar(subDirs[d]);
                        if (sidecar != null && !string.IsNullOrEmpty(sidecar.File)
                            && XingShuPluginMetadata.IsSafeRelativePath(sidecar.File.Replace('\\', '/')))
                        {
                            string declared = Path.GetFullPath(Path.Combine(subDirs[d], sidecar.File.Replace('/', Path.DirectorySeparatorChar)));
                            if (File.Exists(declared) && declared.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                                && !IsReservedSystemDll(Path.GetFileName(declared)))
                            {
                                result.Add(declared);
                                continue;
                            }
                        }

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

        private static GameObject ResolveHostObject()
        {
            if (_hostObject != null) return _hostObject;
            _hostObject = XSRuntimeBridge.GetCanonicalHostObject();
            return _hostObject;
        }

        private static string ResolveTargetDllPath(string pluginsDir, string dllOrFolderPath)
        {
            if (string.IsNullOrEmpty(dllOrFolderPath)) return null;
            if (File.Exists(dllOrFolderPath) && dllOrFolderPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                return Path.GetFullPath(dllOrFolderPath);

            if (Directory.Exists(dllOrFolderPath))
            {
                XingShuPluginSidecar sc = XingShuPluginMetadata.TryReadSidecar(dllOrFolderPath);
                if (sc != null && !string.IsNullOrEmpty(sc.File) && XingShuPluginMetadata.IsSafeRelativePath(sc.File.Replace('\\', '/')))
                {
                    string candidate = Path.GetFullPath(Path.Combine(dllOrFolderPath, sc.File.Replace('/', Path.DirectorySeparatorChar)));
                    if (File.Exists(candidate)) return candidate;
                }
                string[] dlls = Directory.GetFiles(dllOrFolderPath, "*.dll");
                Array.Sort(dlls, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < dlls.Length; i++)
                {
                    if (!IsReservedSystemDll(Path.GetFileName(dlls[i])))
                        return Path.GetFullPath(dlls[i]);
                }
            }
            return null;
        }

        private static string ComputeSlotKey(string pluginsDir, string dllPath)
        {
            string fullRoot = Path.GetFullPath(pluginsDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullDll = Path.GetFullPath(dllPath);
            string parent = Path.GetFullPath(Path.GetDirectoryName(fullDll) ?? string.Empty)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(parent, fullRoot, StringComparison.OrdinalIgnoreCase))
                return fullDll;
            return GetTopLevelSubfolderUnderRoot(fullRoot, parent) ?? fullDll;
        }

        private static string ResolvePluginFolder(string pluginsDir, string dllPath)
        {
            string fullRoot = Path.GetFullPath(pluginsDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string parent = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(dllPath)) ?? string.Empty)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(parent, fullRoot, StringComparison.OrdinalIgnoreCase))
                return string.Empty;
            return GetTopLevelSubfolderUnderRoot(fullRoot, parent) ?? parent;
        }

        private static string GetTopLevelSubfolderUnderRoot(string fullRoot, string candidateDir)
        {
            string prefix = fullRoot + Path.DirectorySeparatorChar;
            if (!candidateDir.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            string rel = candidateDir.Substring(prefix.Length);
            int sep = rel.IndexOf(Path.DirectorySeparatorChar);
            string top = sep > 0 ? rel.Substring(0, sep) : rel;
            return string.IsNullOrEmpty(top) ? null : Path.Combine(fullRoot, top);
        }

        private static PluginSlot FindSlotByPath(string dllOrFolderPath)
        {
            string full = Path.GetFullPath(dllOrFolderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            lock (SyncRoot)
            {
                if (SlotsByKey.TryGetValue(full, out PluginSlot direct)) return direct;
                foreach (var slot in SlotsByKey.Values)
                {
                    if (!string.IsNullOrEmpty(slot.ActiveDllPath)
                        && string.Equals(Path.GetFullPath(slot.ActiveDllPath), full, StringComparison.OrdinalIgnoreCase))
                        return slot;
                    if (!string.IsNullOrEmpty(slot.PluginDirectory)
                        && string.Equals(Path.GetFullPath(slot.PluginDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), full, StringComparison.OrdinalIgnoreCase))
                        return slot;
                }
            }
            return null;
        }

        private static void CaptureSlotState(PluginSlot slot, Dictionary<string, string> state)
        {
            if (slot == null || slot.LivePlugins == null) return;
            for (int i = 0; i < slot.LivePlugins.Count; i++)
            {
                if (slot.LivePlugins[i] is IXingShuHotReloadablePlugin hot)
                {
                    try { hot.CaptureHotReloadState(state); }
                    catch (Exception ex) { XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 捕获热载状态异常: " + ex.Message); }
                }
            }
        }

        private static void StopSlotInstances(PluginSlot slot)
        {
            if (slot == null) return;
            var plugins = slot.LivePlugins;
            var scopes = slot.LiveScopes;
            slot.LivePlugins = new List<IXingShuPlugin>();
            slot.LiveScopes = new List<PluginScope>();

            int count = Math.Max(plugins.Count, scopes.Count);
            for (int i = count - 1; i >= 0; i--)
            {
                IXingShuPlugin p = i < plugins.Count ? plugins[i] : null;
                PluginScope s = i < scopes.Count ? scopes[i] : null;
                TeardownSingle(p, s);
            }
        }

        private static void TeardownSingle(IXingShuPlugin plugin, PluginScope scope)
        {
            if (plugin != null)
            {
                try { plugin.Shutdown(); }
                catch (Exception ex) { XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 外部插件 Shutdown 异常: " + ex.Message); }
            }
            if (scope != null)
            {
                scope.Release();
            }
        }

        private static void RecordSlotFailure(PluginSlot slot, string stem, string dllPath, string pluginDir, string desc, Exception ex)
        {
            slot.ActiveDllPath = dllPath;
            slot.Records.Clear();
            slot.Records.Add(new XingShuPluginRecord
            {
                Id = stem,
                Name = stem,
                Version = "?",
                Author = "外部插件",
                Description = desc,
                Category = "扩展插件",
                FilePath = dllPath,
                PluginDirectory = pluginDir,
                WorkshopModId = slot.WorkshopModId,
                State = XingShuPluginState.Failed,
                ErrorMessage = ex != null ? (ex.GetType().Name + ": " + ex.Message) : desc,
            });
            NotifyChanged();
        }

        private static string SafeReadFileSha256(string path)
        {
            try
            {
                if (!File.Exists(path)) return string.Empty;
                return XingShuPluginMetadata.ComputeSha256Hex(File.ReadAllBytes(path));
            }
            catch { return string.Empty; }
        }

        private static void NotifyChanged()
        {
            lock (SyncRoot) { _revision++; }
            try { PluginsChanged?.Invoke(); }
            catch { }
        }

        private static XingShuPluginRecord CloneRecord(XingShuPluginRecord r)
        {
            return new XingShuPluginRecord
            {
                Id = r.Id,
                Name = r.Name,
                Version = r.Version,
                Author = r.Author,
                Description = r.Description,
                Category = r.Category,
                FilePath = r.FilePath,
                State = r.State,
                ErrorMessage = r.ErrorMessage,
                IsLegacyEntry = r.IsLegacyEntry,
                AssemblyName = r.AssemblyName,
                Sha256 = r.Sha256,
                WorkshopModId = r.WorkshopModId,
                PluginDirectory = r.PluginDirectory,
                PendingVersion = r.PendingVersion,
                StatusNote = r.StatusNote,
                IsHotReloadable = r.IsHotReloadable,
            };
        }

        /// <summary>
        /// Tracks every Unity component, settings page, quick action, badge provider, and cleanup action
        /// registered by a single plugin instance so teardown / hot-swap is 100% leak-free and owner-checked.
        /// </summary>
        private sealed class PluginScope
        {
            internal readonly string PluginId;
            private readonly object _pluginInstance;
            private readonly List<Component> _components = new List<Component>();
            private readonly List<KeyValuePair<string, IXingShuExternalPage>> _pages = new List<KeyValuePair<string, IXingShuExternalPage>>();
            private readonly List<KeyValuePair<string, Action>> _quickActions = new List<KeyValuePair<string, Action>>();
            private readonly List<KeyValuePair<string, MonsterHeadBadgeProvider>> _monsterBadges = new List<KeyValuePair<string, MonsterHeadBadgeProvider>>();
            private readonly List<KeyValuePair<string, PlayerCardBadgeProvider>> _cardBadges = new List<KeyValuePair<string, PlayerCardBadgeProvider>>();
            private readonly List<KeyValuePair<string, RoomBannerProvider>> _roomBanners = new List<KeyValuePair<string, RoomBannerProvider>>();
            private readonly List<Action> _cleanups = new List<Action>();
            private bool _released;

            internal PluginScope(string pluginId, object pluginInstance)
            {
                PluginId = pluginId ?? string.Empty;
                _pluginInstance = pluginInstance;
            }

            internal void TrackComponent(Component c) { if (c != null) _components.Add(c); }
            internal void TrackPage(string id, IXingShuExternalPage page) { if (!string.IsNullOrEmpty(id) && page != null) _pages.Add(new KeyValuePair<string, IXingShuExternalPage>(id, page)); }
            internal void TrackQuickAction(string id, Action wrappedCallback) { if (!string.IsNullOrEmpty(id) && wrappedCallback != null) _quickActions.Add(new KeyValuePair<string, Action>(id, wrappedCallback)); }
            internal void TrackMonsterBadge(string id, MonsterHeadBadgeProvider p) { if (!string.IsNullOrEmpty(id) && p != null) _monsterBadges.Add(new KeyValuePair<string, MonsterHeadBadgeProvider>(id, p)); }
            internal void TrackCardBadge(string id, PlayerCardBadgeProvider p) { if (!string.IsNullOrEmpty(id) && p != null) _cardBadges.Add(new KeyValuePair<string, PlayerCardBadgeProvider>(id, p)); }
            internal void TrackRoomBanner(string id, RoomBannerProvider p) { if (!string.IsNullOrEmpty(id) && p != null) _roomBanners.Add(new KeyValuePair<string, RoomBannerProvider>(id, p)); }
            internal void AddCleanup(Action a) { if (a != null) _cleanups.Add(a); }

            internal void Release()
            {
                if (_released) return;
                _released = true;

                for (int i = _cleanups.Count - 1; i >= 0; i--)
                {
                    try { _cleanups[i](); } catch { }
                }
                _cleanups.Clear();

                for (int i = _pages.Count - 1; i >= 0; i--)
                {
                    try { XingShuCenterPluginHost.UnregisterPageIfMatch(_pages[i].Key, _pages[i].Value); } catch { }
                }
                _pages.Clear();

                for (int i = _quickActions.Count - 1; i >= 0; i--)
                {
                    try { AssistBall.UnregisterIfMatch(_quickActions[i].Key, _quickActions[i].Value); } catch { }
                }
                _quickActions.Clear();

                for (int i = _monsterBadges.Count - 1; i >= 0; i--)
                {
                    try { MonsterHeadBadgeHost.UnregisterProviderIfMatch(_monsterBadges[i].Key, _monsterBadges[i].Value); } catch { }
                }
                _monsterBadges.Clear();

                for (int i = _cardBadges.Count - 1; i >= 0; i--)
                {
                    try { PlayerCardBadgeHost.UnregisterCardProviderIfMatch(_cardBadges[i].Key, _cardBadges[i].Value); } catch { }
                }
                _cardBadges.Clear();

                for (int i = _roomBanners.Count - 1; i >= 0; i--)
                {
                    try { PlayerCardBadgeHost.UnregisterBannerProviderIfMatch(_roomBanners[i].Key, _roomBanners[i].Value); } catch { }
                }
                _roomBanners.Clear();

                for (int i = _components.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        if (_components[i] != null) UnityEngine.Object.Destroy(_components[i]);
                    }
                    catch { }
                }
                _components.Clear();

                try { XSRuntimeBridge.UnregisterPluginIfMatch(PluginId, _pluginInstance); } catch { }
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
            private readonly PluginScope _scope;

            public string EngineVersion => XingShuPluginEngine.EngineVersion;
            public int ApiVersion => XingShuPluginEngine.ApiVersion;
            public bool IsMobile => XingShuMobileUIHelper.IsMobile;
            public string PluginsDirectory { get; }
            public GameObject HostObject { get; }
            public IXingShuConfigStore Config { get; }
            public XingShuEngineEvents Events => SharedEvents;

            internal PluginContextImpl(string pluginId, GameObject host, string pluginsDir, PluginScope scope)
            {
                _pluginId = pluginId ?? "ext";
                _scope = scope;
                HostObject = host;
                PluginsDirectory = pluginsDir ?? string.Empty;
                Config = new PluginConfigStoreImpl(_pluginId);
            }

            public T AddComponent<T>() where T : Component
            {
                if (HostObject == null) return null;
                T existing = HostObject.GetComponent<T>();
                T comp = existing != null ? existing : HostObject.AddComponent<T>();
                _scope?.TrackComponent(comp);
                return comp;
            }

            public void RegisterSettingsPage(IXingShuExternalPage page)
            {
                XingShuCenterPluginHost.RegisterPage(page);
                if (page != null) _scope?.TrackPage(page.Id, page);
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
                IXingShuExternalPage page = XingShuCenterPluginHost.RegisterSimplePageTracked(id, title, category, subtitle, order, buildContent, onSync, isAvailable);
                _scope?.TrackPage(id, page);
            }

            public void RegisterQuickAction(XingShuQuickActionSpec spec)
            {
                if (spec == null || string.IsNullOrEmpty(spec.Title) || spec.OnClick == null) return;
                string id = string.IsNullOrEmpty(spec.Id) ? (_pluginId + "." + spec.Title) : spec.Id;
                Action wrapped = () =>
                {
                    try { spec.OnClick(); }
                    catch (Exception ex) { LogError("QuickAction failed (" + id + "): " + ex.Message); }
                };
                AssistBall.RegisterAction(
                    id,
                    spec.Title,
                    wrapped,
                    spec.Order,
                    spec.Description ?? string.Empty,
                    string.IsNullOrEmpty(spec.Icon) ? "✦" : spec.Icon,
                    spec.IsActive == null ? null : (Func<bool>)(() =>
                    {
                        try { return spec.IsActive(); }
                        catch { return false; }
                    }));
                _scope?.TrackQuickAction(id, wrapped);
            }

            public void RegisterMonsterHeadBadge(string providerId, int order, MonsterHeadBadgeProvider provider)
            {
                MonsterHeadBadgeHost.RegisterProvider(providerId, order, provider);
                _scope?.TrackMonsterBadge(providerId, provider);
            }

            public void UnregisterMonsterHeadBadge(string providerId)
            {
                MonsterHeadBadgeHost.UnregisterProvider(providerId);
            }

            public void RegisterPlayerCardBadge(string providerId, int order, PlayerCardBadgeProvider provider)
            {
                PlayerCardBadgeHost.RegisterCardProvider(providerId, order, provider);
                _scope?.TrackCardBadge(providerId, provider);
            }

            public void UnregisterPlayerCardBadge(string providerId)
            {
                PlayerCardBadgeHost.UnregisterCardProvider(providerId);
            }

            public void RegisterRoomBanner(string providerId, int order, RoomBannerProvider provider)
            {
                PlayerCardBadgeHost.RegisterBannerProvider(providerId, order, provider);
                _scope?.TrackRoomBanner(providerId, provider);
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
