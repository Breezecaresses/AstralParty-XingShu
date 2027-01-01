using System;
using System.Collections.Generic;
using System.Globalization;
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
            public bool LegacyActive;
            public string PendingDllPath;
            public string PendingSha256;
            public List<IXingShuPlugin> LivePlugins = new List<IXingShuPlugin>();
            public List<PluginScope> LiveScopes = new List<PluginScope>();
            public List<XingShuPluginRecord> Records = new List<XingShuPluginRecord>();
        }

        private static readonly object SyncRoot = new object();
        private static readonly HashSet<string> ActivatingSlots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<Type> LegacyAttempts = new HashSet<Type>();
        private static readonly Dictionary<string, PluginSlot> SlotsByKey = new Dictionary<string, PluginSlot>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, LoadedAssemblyEntry> LoadedAssembliesByName = new Dictionary<string, LoadedAssemblyEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly XingShuAssemblyLoadBudget LoadBudget = new XingShuAssemblyLoadBudget();
        private static readonly XingShuEngineEvents SharedEvents = new XingShuEngineEvents();
        // Initialize/Restore/Shutdown run synchronously. An ID alone cannot distinguish
        // a staged instance from the still-running instance it is replacing.
        [ThreadStatic] private static PluginScope _callbackScope;

        internal static object RegistrationOwner => _callbackScope;

        internal static bool CanUnregisterOwner(object owner)
        {
            return _callbackScope == null || ReferenceEquals(owner, _callbackScope);
        }

        internal static void CheckRegistrationOwner(object current, string id)
        {
            if (_callbackScope == null || ReferenceEquals(current, _callbackScope)) return;
            if (!_callbackScope.Stopping && current is PluginScope previous && previous.Slot == _callbackScope.Slot
                && string.Equals(previous.PluginId, _callbackScope.PluginId, StringComparison.OrdinalIgnoreCase)) return;
            throw new InvalidOperationException("快捷操作或页面 ID 已被其他实例占用：" + id);
        }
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

        // The plugin that a page or an action belongs to. Null for something registered without the engine.
        internal static XingShuPluginRecord RecordOfOwner(object owner)
        {
            if (!(owner is PluginScope scope)) return null;
            lock (SyncRoot)
            {
                foreach (XingShuPluginRecord record in scope.Slot.Records)
                    if (string.Equals(record.Id, scope.PluginId, StringComparison.OrdinalIgnoreCase)) return CloneRecord(record);
            }
            return null;
        }

        /// <summary>
        /// Binds cleanup to the calling instance during Initialize/Restore/Shutdown,
        /// otherwise to the active plugin with this ID.
        /// </summary>
        public static void RegisterPluginCleanup(string pluginId, Action cleanup)
        {
            if (string.IsNullOrEmpty(pluginId) || cleanup == null) return;
            if (_callbackScope != null && string.Equals(_callbackScope.PluginId, pluginId, StringComparison.OrdinalIgnoreCase))
            {
                _callbackScope.AddCleanup(cleanup);
                return;
            }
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
        /// Toggle a plugin. Static Install entries can only be stopped by restarting the game.
        /// </summary>
        public static bool SetExternalPluginDisabledOnDisk(string dllPath, bool disabled)
        {
            return HotSetPluginDisabled(dllPath, disabled, out _);
        }

        internal static string GetPluginDisableMarkerPath(string dllPath)
        {
            string root = PluginsDirectory;
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(dllPath))
                throw new InvalidOperationException("插件路径不可用。");
            string full = Path.GetFullPath(dllPath);
            XingShuPluginMetadata.RejectEscapingOrSymlink(root, full);
            string folder = ResolvePluginFolder(root, full);
            // Dedicated folders survive versioned DLL filenames. Loose DLLs must
            // never share a marker, even when placed next to each other.
            string marker = string.IsNullOrEmpty(folder) ? full + ".disabled" : Path.Combine(folder, PluginInstallTransaction.Disabled);
            XingShuPluginMetadata.RejectEscapingOrSymlink(root, marker);
            return marker;
        }

        private static List<string> DisableMarkers(string dllPath)
        {
            string root = PluginsDirectory;
            string marker = GetPluginDisableMarkerPath(dllPath);
            var markers = new List<string> { marker };
            string folder = ResolvePluginFolder(root, dllPath);
            if (string.IsNullOrEmpty(folder)) return markers;
            string fullFolder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            void IncludeOldMarker(string path)
            {
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return;
                if (!string.Equals(ComputeSlotKey(root, path), fullFolder, StringComparison.OrdinalIgnoreCase)) return;
                string old = Path.GetFullPath(path) + ".disabled";
                XingShuPluginMetadata.RejectEscapingOrSymlink(root, old);
                if (!markers.Contains(old)) markers.Add(old);
            }
            IncludeOldMarker(dllPath);
            PluginSlot slot = FindSlotByPath(dllPath);
            if (slot != null)
            {
                IncludeOldMarker(slot.ActiveDllPath);
                IncludeOldMarker(slot.PendingDllPath);
            }
            XingShuPluginSidecar meta = XingShuPluginMetadata.TryReadSidecar(folder);
            if (meta != null)
            {
                if (File.Exists(marker) && new FileInfo(marker).Length <= 1024)
                {
                    string[] lines = File.ReadAllLines(marker);
                    string id = !string.IsNullOrEmpty(meta.WorkshopModId) ? meta.WorkshopModId : meta.Id;
                    if (lines.Length > 1 && lines[0] == "disabled-by-xingshu-engine"
                        && !string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(lines[1])
                        && !string.Equals(lines[1], id, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("停用记录属于其他插件，请检查插件目录。");
                }
                string metaFile = string.IsNullOrEmpty(meta.File) ? null : meta.File.Replace('\\', '/');
                string metaPrev = string.IsNullOrEmpty(meta.PreviousFile) ? null : meta.PreviousFile.Replace('\\', '/');
                if (XingShuPluginMetadata.IsSafeRelativePath(metaFile))
                    IncludeOldMarker(Path.Combine(folder, metaFile.Replace('/', Path.DirectorySeparatorChar)));
                if (XingShuPluginMetadata.IsSafeRelativePath(metaPrev))
                    IncludeOldMarker(Path.Combine(folder, metaPrev.Replace('/', Path.DirectorySeparatorChar)));
            }
            // Pre-slot versions could leave the only marker beside a removed DLL.
            // Look only at the two documented DLL locations, never arbitrary subtrees.
            foreach (string dir in new[] { folder, Path.Combine(folder, "hotpatches") })
            {
                if (!Directory.Exists(dir)) continue;
                XingShuPluginMetadata.RejectEscapingOrSymlink(root, dir);
                foreach (string old in Directory.GetFiles(dir, "*.dll.disabled"))
                {
                    if (markers.Contains(old)) continue;
                    XingShuPluginMetadata.RejectEscapingOrSymlink(root, old);
                    // Only migrate orphaned markers the engine itself wrote.
                    if (new FileInfo(old).Length <= 1024
                        && File.ReadAllText(old).StartsWith("disabled-by-xingshu-engine", StringComparison.Ordinal))
                        IncludeOldMarker(old.Substring(0, old.Length - ".disabled".Length));
                }
            }
            return markers;
        }

        internal static bool IsPluginDisabledOnDisk(string dllPath)
        {
            return DisableMarkers(dllPath).Exists(File.Exists);
        }

        private static void PersistDisabled(string dllPath)
        {
            string marker = GetPluginDisableMarkerPath(dllPath);
            if (File.Exists(marker)) return;
            string folder = ResolvePluginFolder(PluginsDirectory, dllPath);
            XingShuPluginSidecar meta = string.IsNullOrEmpty(folder) ? null : XingShuPluginMetadata.TryReadSidecar(folder);
            string identity = !string.IsNullOrEmpty(meta?.WorkshopModId) ? meta.WorkshopModId : meta?.Id;
            using (var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
                writer.WriteLine("disabled-by-xingshu-engine\n" + (identity ?? string.Empty));
        }

        private static void MarkLegacyState(PluginSlot slot, string dllPath, bool disabled)
        {
            foreach (var record in slot.Records)
            {
                record.FilePath = dllPath;
                record.State = disabled ? XingShuPluginState.Disabled
                    : slot.PendingDllPath != null ? XingShuPluginState.PendingRestart : XingShuPluginState.Loaded;
                record.StatusNote = disabled ? "静态入口仍在运行，重启游戏后停用。"
                    : slot.PendingDllPath != null ? "静态入口更新将在重启游戏后生效。" : "静态入口已运行，未重复初始化。";
            }
            NotifyChanged();
        }

        public static bool HotSetPluginDisabled(string dllPath, bool disabled, out string statusMessage)
        {
            statusMessage = string.Empty;
            bool restoreMarker = false;
            try
            {
                PluginInstallTransaction.RequireDesktopReady(PluginsDirectory);
                var markers = DisableMarkers(dllPath);
                lock (SyncRoot)
                    if (ActivatingSlots.Contains(ComputeSlotKey(PluginsDirectory, dllPath)))
                        throw new InvalidOperationException("此插件正在切换版本，请稍后重试。");
                PluginSlot slot = FindSlotByPath(dllPath);
                if (disabled)
                {
                    PersistDisabled(dllPath);
                    if (slot != null && slot.LegacyActive)
                    {
                        MarkLegacyState(slot, dllPath, true);
                        statusMessage = "静态入口仍在运行，重启游戏后停用。";
                        return true;
                    }
                    if (slot != null)
                    {
                        StopSlotInstances(slot);
                        foreach (var record in slot.Records)
                        {
                            record.FilePath = dllPath;
                            record.State = XingShuPluginState.Disabled;
                            record.StatusNote = "已停用";
                            record.ErrorMessage = null;
                        }
                        NotifyChanged();
                    }
                    statusMessage = "已停用插件。";
                    return true;
                }

                restoreMarker = markers.Exists(File.Exists);
                // Remove the folder marker last so a partial failure stays disabled.
                for (int i = markers.Count - 1; i >= 0; i--)
                    if (File.Exists(markers[i])) File.Delete(markers[i]);
                if (slot != null && slot.LegacyActive)
                {
                    restoreMarker = false;
                    MarkLegacyState(slot, dllPath, false);
                    statusMessage = slot.Records[0].StatusNote;
                    return true;
                }
                bool ok = HotReloadPlugin(dllPath, forceRestart: false, out statusMessage);
                if (ok) restoreMarker = false;
                return ok;
            }
            catch (Exception ex)
            {
                statusMessage = "切换插件状态失败：" + ex.Message;
                return false;
            }
            finally
            {
                if (restoreMarker)
                {
                    try
                    {
                        PersistDisabled(dllPath);
                        PluginSlot slot = FindSlotByPath(dllPath);
                        if (slot != null && slot.LivePlugins.Count == 0)
                        {
                            foreach (var record in slot.Records) record.State = XingShuPluginState.Disabled;
                            NotifyChanged();
                        }
                    }
                    catch (Exception ex) { statusMessage += " 恢复停用标记失败：" + ex.Message; }
                }
            }
        }

        /// <summary>
        /// Archives the external plugin outside scan paths before stopping its live UI/components/badges.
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
                lock (SyncRoot)
                    if (slot != null && ActivatingSlots.Contains(slot.SlotKey))
                        throw new InvalidOperationException("此插件正在切换版本，请稍后重试。");
                if (slot != null && slot.LegacyActive)
                {
                    statusMessage = "静态入口仍在运行，请先停用并重启游戏后再卸载。";
                    return false;
                }
                // Validate and retire whole trees before unregistering the running instance.
                // Manual projects, modified files and settings remain recoverable.
                string full = Path.GetFullPath(dllOrFolderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string targetDir = Directory.Exists(full) ? full : ResolvePluginFolder(fullRoot, full);
                string archived = PluginInstallTransaction.Retire(fullRoot, targetDir, full);
                // Failed and disabled records may use a DLL stem as their ID.
                // Only report an unload for scopes that actually ran.
                var stopped = slot?.LiveScopes;
                if (slot != null)
                {
                    StopSlotInstances(slot);
                    lock (SyncRoot) SlotsByKey.Remove(slot.SlotKey);
                }
                NotifyChanged();
                statusMessage = "已停止并移出插件，原文件已保留在 " + archived;
                if (stopped != null)
                    foreach (var scope in stopped)
                        Diagnostic("unloaded", scope.PluginId, scope.Version, "已热卸载外部插件");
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
            try { PluginInstallTransaction.RequireDesktopReady(dir); }
            catch (Exception ex) { return ex.Message; }
            try { Directory.CreateDirectory(dir); } catch { }

            List<string> candidates = CollectCandidateDlls(dir);
            var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int loadedNew = 0, reloaded = 0, pending = 0, failed = 0, removed = 0, disabledCount = 0;

            var notes = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                string dllPath = candidates[i];
                string slotKey = ComputeSlotKey(dir, dllPath);
                activeKeys.Add(slotKey);
                PluginSlot existing;
                lock (SyncRoot) SlotsByKey.TryGetValue(slotKey, out existing);

                string message;
                bool ok;
                try
                {
                    bool diskDisabled = IsPluginDisabledOnDisk(dllPath);
                    bool wasDisabled = existing != null && existing.Records.Count > 0
                        && existing.Records[0].State == XingShuPluginState.Disabled;
                    if (existing != null && diskDisabled != wasDisabled)
                    {
                        ok = HotSetPluginDisabled(dllPath, diskDisabled, out message);
                    }
                    else
                    {
                        bool samePath = existing != null && string.Equals(existing.ActiveDllPath, dllPath, StringComparison.OrdinalIgnoreCase);
                        if (diskDisabled && existing != null && existing.Records.Count > 0
                            && string.Equals(existing.Records[0].FilePath, dllPath, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!diskDisabled && existing != null)
                        {
                            string diskSha = SafeReadFileSha256(dllPath);
                            bool samePending = string.Equals(existing.PendingDllPath, dllPath, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(existing.PendingSha256, diskSha, StringComparison.OrdinalIgnoreCase);
                            if (samePending || (samePath && existing.PendingDllPath == null && !string.IsNullOrEmpty(diskSha)
                                && string.Equals(existing.ActiveSha256, diskSha, StringComparison.OrdinalIgnoreCase))) continue;
                        }
                        ok = HotReloadPlugin(dllPath, forceRestart: false, out message);
                    }
                }
                catch (Exception ex) { ok = false; message = ex.Message; }

                PluginSlot after;
                lock (SyncRoot) SlotsByKey.TryGetValue(slotKey, out after);
                XingShuPluginRecord record = after != null && after.Records.Count > 0 ? after.Records[0] : null;
                if (!ok)
                {
                    failed++;
                    string live = record != null && (after.LivePlugins.Count > 0 || after.LegacyActive)
                        ? "（仍运行 " + record.Name + " v" + record.Version + "）" : string.Empty;
                    notes.Add(Path.GetFileName(dllPath) + "：" + message + live);
                }
                else if (record != null && (record.State == XingShuPluginState.PendingRestart
                    || (record.State == XingShuPluginState.Disabled && after.LegacyActive))) pending++;
                else if (record != null && record.State == XingShuPluginState.Disabled) disabledCount++;
                else if (existing == null) loadedNew++;
                else reloaded++;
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
                if (toRemove[i].LegacyActive)
                {
                    foreach (var record in toRemove[i].Records)
                    {
                        record.State = XingShuPluginState.PendingRestart;
                        record.StatusNote = "入口文件已移除，静态插件将在重启游戏后停止。";
                    }
                    pending++;
                    continue;
                }
                StopSlotInstances(toRemove[i]);
                lock (SyncRoot) SlotsByKey.Remove(toRemove[i].SlotKey);
                removed++;
            }

            if (loadedNew > 0 || reloaded > 0 || pending > 0 || failed > 0 || removed > 0 || disabledCount > 0)
                NotifyChanged();

            if (loadedNew == 0 && reloaded == 0 && pending == 0 && failed == 0 && removed == 0 && disabledCount == 0)
                return $"扫描完成：当前共 {candidates.Count} 项插件，均无变动。";

            var parts = new List<string>();
            if (loadedNew > 0) parts.Add($"新热载 {loadedNew}");
            if (reloaded > 0) parts.Add($"热替换 {reloaded}");
            if (pending > 0) parts.Add($"待重启 {pending}");
            if (removed > 0) parts.Add($"已移除 {removed}");
            if (disabledCount > 0) parts.Add($"已停用 {disabledCount}");
            if (failed > 0) parts.Add($"异常 {failed}");
            parts.AddRange(notes);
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
            string slotKey = null;
            bool reserved = false;
            try
            {
                string root = PluginsDirectory;
                PluginInstallTransaction.RequireDesktopReady(root);
                string dll = string.IsNullOrEmpty(root) ? null : ResolveTargetDllPath(root, dllOrFolderPath);
                if (string.IsNullOrEmpty(dll))
                    return TryReloadPluginCore(dllOrFolderPath, forceRestart, out statusMessage);
                XingShuPluginMetadata.RejectEscapingOrSymlink(root, dll);
                slotKey = ComputeSlotKey(root, dll);
                lock (SyncRoot) reserved = ActivatingSlots.Add(slotKey);
                if (!reserved)
                {
                    statusMessage = "此插件正在切换版本，请稍后重试。";
                    return false;
                }

                string target = ResolvePluginFolder(root, dll);
                if (string.IsNullOrEmpty(target)) return TryReloadPluginCore(dll, forceRestart, out statusMessage);
                if (PluginInstallTransaction.Incomplete(target))
                    throw new InvalidOperationException("更新尚未完成，请重启游戏恢复。");
                if (!PluginInstallTransaction.Pending(target) || IsPluginDisabledOnDisk(dll))
                    return TryReloadPluginCore(dll, forceRestart, out statusMessage);
                string active = ResolveTargetDllPath(root, target);
                if (!string.Equals(active, dll, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("请先确认待激活的插件版本。");

                var previous = FindSlotByPath(target);
                string pendingPath = previous?.PendingDllPath;
                string pendingSha = previous?.PendingSha256;
                if (previous != null && previous.Records.Count > 0
                    && previous.Records[0].State == XingShuPluginState.PendingRestart
                    && string.Equals(pendingPath, dll, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(pendingSha)
                    && string.Equals(pendingSha, SafeReadFileSha256(dll), StringComparison.OrdinalIgnoreCase))
                {
                    statusMessage = "该版本已登记，将在下次启动游戏时加载。";
                    return true;
                }

                // Keep both the previous live instance and its diagnostics until
                // the new UI, config and installation journal have all succeeded.
                var oldRecords = previous?.Records.ConvertAll(CloneRecord);
                bool confirmed = false;
                bool started = false;
                string phase = "开始插件更新失败";
                try
                {
                    PluginInstallTransaction.Begin(target);
                    started = true;
                    phase = "待激活入口校验失败";
                    if (!PluginInstallTransaction.ValidPending(target))
                        throw new InvalidOperationException("待激活的入口文件与安装记录不一致。");
                    phase = null; // Core already reports its own load/commit failures.
                    bool ok = TryReloadPluginCore(dll, true, out statusMessage, () =>
                    {
                        PluginInstallTransaction.Commit(target);
                        confirmed = true;
                    });
                    if (ok)
                    {
                        // Same-name replacements and static entries cannot be
                        // confirmed by the old instance, even at the same path.
                        if (!confirmed)
                        {
                            phase = "延后插件更新失败";
                            PluginInstallTransaction.Defer(target);
                            var candidate = PluginInstallTransaction.TryDiagnosticMetadata(target);
                            Diagnostic("pending", candidate?.Id, candidate?.Version, statusMessage);
                        }
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    statusMessage = "插件更新异常：" + ex.Message;
                    if (phase != null)
                    {
                        var candidate = PluginInstallTransaction.TryDiagnosticMetadata(target);
                        Diagnostic("failed", candidate?.Id, candidate?.Version, phase + "：" + ex.Message);
                    }
                    // A failed Begin never acquired the transaction. Do not
                    // roll back a journal another caller may still own.
                    if (!started || confirmed) return false;
                }

                try
                {
                    PluginInstallTransaction.Rollback(target);
                    PluginSlot slot = FindSlotByPath(target);
                    if (slot != null && (slot.LegacyActive || slot.LivePlugins.Count > 0))
                    {
                        if (previous == slot && oldRecords != null)
                        {
                            slot.PendingDllPath = pendingPath;
                            slot.PendingSha256 = pendingSha;
                            slot.Records = oldRecords;
                            NotifyChanged();
                        }
                        statusMessage += " 已恢复旧版文件，原实例仍在运行。";
                    }
                    else if (Directory.Exists(target))
                    {
                        bool restored = TryReloadPluginCore(target, false, out string message);
                        statusMessage += restored ? " 已恢复上个版本。" : " 旧版文件已恢复，加载异常：" + message;
                    }
                    else
                    {
                        if (slot != null)
                        {
                            lock (SyncRoot) SlotsByKey.Remove(slot.SlotKey);
                            NotifyChanged();
                        }
                        statusMessage += " 首次激活未成功，已移出加载目录。";
                    }
                }
                catch (Exception ex) { statusMessage += " 文件恢复未完成，请重启游戏：" + ex.Message; }
                return false;
            }
            catch (Exception ex)
            {
                statusMessage = "插件更新异常：" + ex.Message;
                return false;
            }
            finally
            {
                if (reserved) lock (SyncRoot) ActivatingSlots.Remove(slotKey);
            }
        }

        private static void Diagnostic(string kind, string id, string version, string detail)
        {
            XingShuRuntimeHost.LogLifecycle(PluginDiagnostic.Format(kind, id, version, detail));
        }

        // One diagnostic per failed attempt, including failures discarded by
        // boot discovery. Capture identity before rollback can swap the files.
        private sealed class LoadAttempt
        {
            internal string Id, Version;
            internal bool Reported;

            internal void Failure(string detail, string id = null, string version = null)
            {
                Reported = true;
                Diagnostic("failed", id ?? Id, version ?? Version, detail);
            }
        }

        private static bool TryReloadPluginCore(string dllOrFolderPath, bool forceRestart, out string statusMessage, Action confirmInstall = null)
        {
            var attempt = new LoadAttempt();
            try
            {
                bool ok = TryActivateCandidate(dllOrFolderPath, forceRestart, out statusMessage, confirmInstall, attempt);
                if (!ok && !attempt.Reported) attempt.Failure(statusMessage);
                return ok;
            }
            catch (Exception ex)
            {
                if (!attempt.Reported) attempt.Failure("候选插件加载异常：" + ex.Message);
                throw; // Keep the existing transaction rollback path.
            }
        }

        private static bool TryActivateCandidate(string dllOrFolderPath, bool forceRestart, out string statusMessage,
            Action confirmInstall, LoadAttempt attempt)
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
            attempt.Id = sidecar?.Id;
            attempt.Version = sidecar?.Version;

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
            }

            string workshopModId = sidecar != null && !string.IsNullOrEmpty(sidecar.WorkshopModId)
                ? sidecar.WorkshopModId : slot.WorkshopModId;
            string stem = Path.GetFileNameWithoutExtension(dllPath) ?? "plugin";
            bool diskDisabled;
            try
            {
                diskDisabled = IsPluginDisabledOnDisk(dllPath);
                if (diskDisabled) PersistDisabled(dllPath);
            }
            catch (Exception ex)
            {
                statusMessage = "读取停用状态失败：" + ex.Message;
                return false;
            }
            if (diskDisabled)
            {
                if (slot.LegacyActive)
                {
                    if (!string.IsNullOrEmpty(pluginDir) && PluginInstallTransaction.Pending(pluginDir))
                    {
                        slot.PendingDllPath = dllPath;
                        slot.PendingSha256 = SafeReadFileSha256(dllPath);
                    }
                    MarkLegacyState(slot, dllPath, true);
                    statusMessage = slot.Records[0].StatusNote;
                    return true;
                }
                StopSlotInstances(slot);
                slot.PluginDirectory = pluginDir;
                slot.WorkshopModId = workshopModId;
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
                && string.Equals(Path.GetFullPath(Path.Combine(pluginDir, sidecar.File.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar))), Path.GetFullPath(dllPath), StringComparison.OrdinalIgnoreCase)
                && !string.Equals(sidecar.Sha256, newSha256, StringComparison.OrdinalIgnoreCase))
            {
                RecordSlotFailure(slot, stem, dllPath, pluginDir, "清单 SHA-256 校验不匹配", new InvalidOperationException("DLL 哈希与清单不一致"));
                statusMessage = "插件 SHA-256 与清单不一致，已拒绝加载。";
                return false;
            }

            string peAsmName = XingShuPluginMetadata.TryReadPeAssemblySimpleName(raw);
            string declaredAsmName = sidecar != null && !string.IsNullOrEmpty(sidecar.Assembly) ? sidecar.Assembly : peAsmName;
            string effectiveAsmName = !string.IsNullOrEmpty(peAsmName) ? peAsmName : (!string.IsNullOrEmpty(declaredAsmName) ? declaredAsmName : stem);

            if (XingShuPluginMetadata.IsReservedSystemDll(stem)
                || (!string.IsNullOrEmpty(peAsmName) && XingShuPluginMetadata.IsReservedSystemDll(peAsmName))
                || (!string.IsNullOrEmpty(declaredAsmName) && XingShuPluginMetadata.IsReservedSystemDll(declaredAsmName))
                || XingShuPluginMetadata.IsReservedSystemDll(effectiveAsmName))
            {
                RecordSlotFailure(slot, stem, dllPath, pluginDir, "拦截保留程序集名称", new InvalidOperationException("禁止伪装或覆盖核心/系统程序集: " + effectiveAsmName));
                statusMessage = "拦截保留程序集名称：" + effectiveAsmName;
                return false;
            }

            // Check assembly identity cache BEFORE calling Assembly.Load(raw)
            LoadedAssemblyEntry cachedAsm = null;
            lock (SyncRoot)
            {
                LoadedAssembliesByName.TryGetValue(effectiveAsmName, out cachedAsm);
            }

            bool sameRunningFile = string.Equals(slot.ActiveSha256, newSha256, StringComparison.OrdinalIgnoreCase)
                && string.Equals(slot.ActiveDllPath, dllPath, StringComparison.OrdinalIgnoreCase);
            if (confirmInstall == null && sameRunningFile && (slot.LegacyActive || (!forceRestart && slot.LivePlugins.Count > 0)))
            {
                if (slot.PendingDllPath != null || slot.LegacyActive)
                {
                    slot.PendingDllPath = slot.PendingSha256 = null;
                    foreach (var record in slot.Records)
                    {
                        record.State = XingShuPluginState.Loaded;
                        record.PendingVersion = null;
                        record.FilePath = dllPath;
                        record.StatusNote = slot.LegacyActive ? "静态入口已运行，未重复初始化。" : "运行中";
                    }
                    NotifyChanged();
                }
                statusMessage = slot.LegacyActive ? "静态入口已运行，重启游戏后才能重新加载。" : "插件已是当前运行版本。";
                return true;
            }
            if (slot.LegacyActive || (cachedAsm != null && !string.Equals(cachedAsm.Sha256, newSha256, StringComparison.OrdinalIgnoreCase)))
            {
                slot.PendingDllPath = dllPath;
                slot.PendingSha256 = newSha256;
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
                        slot.Records[i].StatusNote = slot.LegacyActive ? "静态入口更新将在重启游戏后生效。"
                            : $"已更新至 {pendingVer}（同名程序集需重启游戏生效）";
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
                statusMessage = slot.LegacyActive ? "静态入口更新将在重启游戏后生效。"
                    : $"新版文件已落地 ({pendingVer})，因复用程序集名「{effectiveAsmName}」需重启游戏生效。";
                if (confirmInstall == null) Diagnostic("pending", attempt.Id, attempt.Version, statusMessage);
                return true;
            }

            // Capture optional in-memory state from running old plugin instances before transition
            var carriedState = new Dictionary<string, string>(StringComparer.Ordinal);
            CaptureSlotState(slot, carriedState);

            // Same-assembly restarts must survive a failed candidate as well.
            bool sameAssemblyRestart = cachedAsm != null && slot.LivePlugins.Count > 0
                && string.Equals(slot.ActiveAssemblyName, effectiveAsmName, StringComparison.OrdinalIgnoreCase);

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
                    if (XingShuPluginMetadata.IsReservedSystemDll(realAsmName))
                    {
                        throw new InvalidOperationException("程序集内部名称命中核心保留名单: " + realAsmName);
                    }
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
                if (slot.LivePlugins.Count > 0 || confirmInstall != null)
                {
                    statusMessage = "插件部分类型无法加载，已取消激活：" + rtle.Message;
                    return false;
                }
                Diagnostic("warning", attempt.Id, attempt.Version, "部分插件类型无法加载：" + rtle.Message);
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
            var idleRecords = new List<XingShuPluginRecord>();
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
                PluginScope previous = _callbackScope;
                try
                {
                    plugin = (IXingShuPlugin)Activator.CreateInstance(t);
                    string id = string.IsNullOrEmpty(plugin.Id) ? t.FullName : plugin.Id;
                    if (BuiltInPlugins.Replaces(id))
                    {
                        idleRecords.Add(new XingShuPluginRecord
                        {
                            Id = id,
                            Name = string.IsNullOrEmpty(plugin.Name) ? id : plugin.Name,
                            Version = string.IsNullOrEmpty(plugin.Version) ? "1.0.0" : plugin.Version,
                            Author = string.IsNullOrEmpty(plugin.Author) ? "社区作者" : plugin.Author,
                            Description = plugin.Description ?? string.Empty,
                            Category = string.IsNullOrEmpty(plugin.Category) ? "扩展插件" : plugin.Category,
                            FilePath = dllPath,
                            PluginDirectory = pluginDir,
                            WorkshopModId = workshopModId,
                            AssemblyName = effectiveAsmName,
                            Sha256 = newSha256,
                            State = XingShuPluginState.Stopped,
                            StatusNote = BuiltInPlugins.Note,
                        });
                        continue;
                    }
                    scope = new PluginScope(slot, id, plugin, attempt.Version);
                    _callbackScope = scope;
                    var ctx = new PluginContextImpl(id, host, pluginsDir, scope);
                    plugin.Initialize(ctx);

                    if (carriedState.Count > 0 && plugin is IXingShuHotReloadablePlugin hotPlugin)
                    {
                        hotPlugin.RestoreHotReloadState(carriedState);
                    }

                    // Property getters are plugin code too. Stage the instance only
                    // after all metadata was read successfully.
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
                        WorkshopModId = workshopModId,
                        AssemblyName = effectiveAsmName,
                        Sha256 = newSha256,
                        State = XingShuPluginState.Loaded,
                        IsHotReloadable = true,
                        StatusNote = sameAssemblyRestart ? "已热重载" : (slot.LivePlugins.Count > 0 ? "已热替换生效" : "运行中"),
                    });
                    scope.Version = newRecords[newRecords.Count - 1].Version;
                    newPlugins.Add(plugin);
                    newScopes.Add(scope);
                }
                catch (Exception ex)
                {
                    firstInitError = firstInitError ?? ex;
                    attempt.Failure("初始化异常：" + t.FullName + ": " + ex.Message, scope?.PluginId, scope?.Version);
                    TeardownSingle(plugin, scope);
                }
                finally { _callbackScope = previous; }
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

                    if (slot.LivePlugins.Count > 0)
                    {
                        slot.PendingDllPath = dllPath;
                        slot.PendingSha256 = newSha256;
                        foreach (var record in slot.Records)
                        {
                            record.FilePath = dllPath;
                            record.State = XingShuPluginState.PendingRestart;
                            record.StatusNote = "新版使用静态入口，重启游戏后生效。";
                        }
                        statusMessage = "新版使用静态入口，重启游戏后生效。";
                        if (confirmInstall == null) Diagnostic("pending", attempt.Id, attempt.Version, statusMessage);
                        NotifyChanged();
                        return true;
                    }

                    mountedCount++;
                    string id = attr != null && !string.IsNullOrEmpty(attr.Id) ? attr.Id : (t.FullName ?? stem);
                    string name = attr != null && !string.IsNullOrEmpty(attr.Name) ? attr.Name : stem;
                    try
                    {
                        // A static Install may already have side effects when it throws.
                        // Never call it twice for the same type in this process.
                        lock (SyncRoot)
                            if (!LegacyAttempts.Add(t)) throw new InvalidOperationException("静态入口已经调用过，请重启游戏。");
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
                            WorkshopModId = workshopModId,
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
                        attempt.Failure("静态入口异常：" + ex.Message, attr?.Id, attr?.Version);
                    }
                }
            }

            // A replacement is all-or-nothing. On first install independent entries
            // still keep the historical per-entry isolation.
            if ((slot.LivePlugins.Count > 0 || confirmInstall != null) && firstInitError != null && newScopes.Count > 0)
            {
                for (int i = newScopes.Count - 1; i >= 0; i--)
                    TeardownSingle(newPlugins[i], newScopes[i]);
                statusMessage = "插件含初始化失败的入口，已取消激活：" + firstInitError.Message;
                return false;
            }

            if (newRecords.Count == 0 && firstInitError == null && idleRecords.Count > 0)
            {
                statusMessage = BuiltInPlugins.Note;
                try { confirmInstall?.Invoke(); }
                catch (Exception ex)
                {
                    statusMessage = "插件安装确认失败：" + ex.Message;
                    return false;
                }
                StopSlotInstances(slot);
                slot.PluginDirectory = pluginDir;
                slot.WorkshopModId = workshopModId;
                slot.ActiveDllPath = dllPath;
                slot.ActiveAssemblyName = effectiveAsmName;
                slot.ActiveSha256 = newSha256;
                slot.PendingDllPath = slot.PendingSha256 = null;
                slot.Records = idleRecords;
                NotifyChanged();
                foreach (var record in idleRecords) Rested(record.Id);
                return true;
            }

            if (newRecords.Count == 0)
            {
                if (slot.LivePlugins.Count > 0)
                {
                    statusMessage = "新版本初始化失败，已自动回滚保留原版本：" + (firstInitError != null ? firstInitError.Message : "未找到有效入口");
                    return false;
                }

                Exception err = firstInitError ?? new InvalidOperationException("未找到 IXingShuPlugin 或 public static Install 入口");
                RecordSlotFailure(slot, stem, dllPath, pluginDir,
                    firstInitError != null ? "插件初始化阶段异常（已隔离）" : "未找到有效插件入口", err);
                statusMessage = err.Message;
                return false;
            }

            // Publish only after every candidate has initialized. A registry can
            // itself throw (e.g. a page listener). Restore previous bindings then.
            var undo = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                bool published = false;
                XingShuCenterPluginHost.BeginPageUpdate();
                try
                {
                    for (int i = 0; i < newScopes.Count; i++) newScopes[i].Publish();
                    published = true;
                }
                finally { XingShuCenterPluginHost.EndPageUpdate(published); }
                // Confirm the install before retiring the old instance. A failed
                // journal write still rolls the staged preferences and UI back.
                bool save = false;
                foreach (var scope in newScopes) save |= scope.Config.Apply(undo);
                if (save) XingShuConfigService.Save();
                confirmInstall?.Invoke();
                foreach (var scope in newScopes) scope.Config.Accept();
            }
            catch (Exception ex)
            {
                PluginConfigStoreImpl.Rollback(undo);
                XingShuCenterPluginHost.BeginPageUpdate();
                try
                {
                    for (int i = newScopes.Count - 1; i >= 0; i--)
                        TeardownSingle(newPlugins[i], newScopes[i]);
                    for (int i = 0; i < slot.LiveScopes.Count; i++) slot.LiveScopes[i].RestoreBindings();
                }
                finally
                {
                    try { XingShuCenterPluginHost.EndPageUpdate(true); }
                    catch (Exception notify) { XingShuRuntimeHost.LogLifecycle("恢复插件页面通知失败：" + notify.Message); }
                }
                if (slot.LivePlugins.Count == 0)
                    RecordSlotFailure(slot, stem, dllPath, pluginDir, "插件资源注册失败", ex);
                statusMessage = "插件资源或安装确认失败：" + ex.Message;
                if (newRecords[0].IsLegacyEntry) statusMessage += " 静态入口已经执行，请重启游戏。";
                attempt.Failure(statusMessage, newRecords[0].Id, newRecords[0].Version);
                return false;
            }

            if (slot.LivePlugins.Count > 0 || slot.LiveScopes.Count > 0)
            {
                // The old instance can still flush unrelated preferences during
                // Shutdown, but it must not overwrite newly committed values.
                foreach (var scope in slot.LiveScopes) scope.Config.Protect(undo);
                StopSlotInstances(slot);
            }

            slot.PluginDirectory = pluginDir;
            slot.WorkshopModId = workshopModId;
            slot.ActiveDllPath = dllPath;
            slot.ActiveAssemblyName = effectiveAsmName;
            slot.ActiveSha256 = newSha256;
            slot.PendingDllPath = slot.PendingSha256 = null;
            slot.LegacyActive = newRecords[0].IsLegacyEntry;
            slot.LivePlugins = newPlugins;
            slot.LiveScopes = newScopes;
            slot.Records = newRecords;

            NotifyChanged();
            string label = newRecords[0].Name + " v" + newRecords[0].Version;
            statusMessage = sameAssemblyRestart
                ? $"已热重载 {label}"
                : $"已热激活 {label}";
            foreach (var record in newRecords)
                Diagnostic("activated", record.Id, record.Version, "外部插件已激活");
            // From the same file, but not running: it is listed after those that are.
            foreach (var record in idleRecords)
            {
                slot.Records.Add(record);
                Rested(record.Id);
            }
            if (idleRecords.Count > 0) NotifyChanged();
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

            try { PluginInstallTransaction.Recover(dir, message => XingShuRuntimeHost.LogLifecycle(message)); }
            catch (Exception ex) { XingShuRuntimeHost.LogLifecycle("插件恢复目录不可用：" + ex.Message); return; }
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
                        if (PluginInstallTransaction.Incomplete(subDirs[d])) continue;

                        // If subfolder declares an active DLL via plugin.json / mod.json / .xingshu-plugin-meta.json,
                        // load ONLY that declared active DLL (never double-load rollback DLLs in hotpatches/).
                        XingShuPluginSidecar sidecar = XingShuPluginMetadata.TryReadSidecar(subDirs[d]);
                        if (sidecar != null && !string.IsNullOrEmpty(sidecar.File)
                            && XingShuPluginMetadata.IsSafeRelativePath(sidecar.File.Replace('\\', '/')))
                        {
                            string declared = Path.GetFullPath(Path.Combine(subDirs[d], sidecar.File.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar)));
                            if (File.Exists(declared) && declared.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                                && !IsReservedSystemDll(Path.GetFileName(declared)))
                            {
                                result.Add(declared);
                                continue;
                            }
                        }

                        if (PluginInstallTransaction.Pending(subDirs[d])) continue;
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
                    string candidate = Path.GetFullPath(Path.Combine(dllOrFolderPath, sc.File.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar)));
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
                if (full.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    && SlotsByKey.TryGetValue(ComputeSlotKey(PluginsDirectory, full), out PluginSlot owner))
                    return owner;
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

        /// <summary>A module can also be turned on while its old plugin is running already.</summary>
        internal static void RestReplacedPlugins()
        {
            var slots = new List<PluginSlot>();
            lock (SyncRoot) slots.AddRange(SlotsByKey.Values);
            bool any = false;
            foreach (PluginSlot slot in slots)
            {
                for (int i = slot.LiveScopes.Count - 1; i >= 0; i--)
                {
                    PluginScope scope = slot.LiveScopes[i];
                    if (!BuiltInPlugins.Replaces(scope.PluginId)) continue;
                    IXingShuPlugin plugin = slot.LivePlugins[i];
                    slot.LivePlugins.RemoveAt(i);
                    slot.LiveScopes.RemoveAt(i);
                    TeardownSingle(plugin, scope);
                    foreach (XingShuPluginRecord record in slot.Records)
                    {
                        if (!string.Equals(record.Id, scope.PluginId, StringComparison.OrdinalIgnoreCase)) continue;
                        record.State = XingShuPluginState.Stopped;
                        record.StatusNote = BuiltInPlugins.Note;
                    }
                    Rested(scope.PluginId);
                    any = true;
                }
            }
            if (any) NotifyChanged();
        }

        private static void Rested(string id)
        {
            try { BuiltInPlugins.Adopt(id, new PluginConfigStoreImpl(id)); }
            catch (Exception ex) { XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 沿用旧插件的设置失败：" + id + " " + ex.Message); }
            XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 已自带，不再运行：" + id);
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
            PluginScope previous = _callbackScope;
            _callbackScope = scope;
            if (scope != null)
            {
                scope.Stopping = true;
                scope.Events.Stop();
            }
            try
            {
                if (plugin != null) plugin.Shutdown();
            }
            catch (Exception ex) { Diagnostic("callback", scope?.PluginId, scope?.Version, "Shutdown：" + ex.Message); }
            finally
            {
                try { scope?.Release(); }
                finally { _callbackScope = previous; }
            }
        }

        private static void RecordSlotFailure(PluginSlot slot, string stem, string dllPath, string pluginDir, string desc, Exception ex)
        {
            if (slot.LivePlugins.Count > 0 || slot.LegacyActive) return;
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

        private enum BindingKind { Page, QuickAction, MonsterBadge, CardBadge, RoomBanner }

        private sealed class PluginBinding
        {
            internal BindingKind Kind;
            internal string Id;
            internal Action Register;
            internal Action RemoveIfMatch;
            internal bool Published;

            internal void Publish()
            {
                // A registry may notify listeners after having already installed the entry.
                Published = true;
                Register();
            }

            internal void Remove()
            {
                if (!Published) return;
                Published = false;
                try { RemoveIfMatch(); } catch { }
            }
        }

        private sealed class PluginScope
        {
            internal readonly string PluginId;
            internal readonly PluginSlot Slot;
            internal readonly PluginConfigStoreImpl Config;
            internal readonly XingShuEngineEvents Events = new XingShuEngineEvents();
            internal string Version;
            private readonly Dictionary<string, int> _lastFailure = new Dictionary<string, int>();
            private readonly object _pluginInstance;
            private readonly List<Component> _components = new List<Component>();
            private readonly List<PluginBinding> _bindings = new List<PluginBinding>();
            private readonly List<Action> _cleanups = new List<Action>();
            private bool _published;
            internal bool Stopping;
            internal bool Released { get; private set; }

            // Destroy is deferred to the end of the frame. Do not retain destroyed
            // objects, but remember plugin-created components across rapid restarts.
            private static readonly List<WeakReference> OwnedComponents = new List<WeakReference>();

            internal PluginScope(PluginSlot slot, string pluginId, object pluginInstance, string version)
            {
                Slot = slot;
                PluginId = pluginId ?? string.Empty;
                Version = version;
                Events.ReportCallbackFailure = ReportCallbackFailure;
                Config = new PluginConfigStoreImpl(PluginId);
                _pluginInstance = pluginInstance;
            }

            private void ReportCallbackFailure(string name, Exception error)
            {
                // Bound disk writes for a broken high-frequency handler. The key
                // space is the fixed event bus, and is private to this instance.
                int now = Environment.TickCount;
                lock (_lastFailure)
                {
                    if (_lastFailure.TryGetValue(name, out int last) && unchecked((uint)(now - last)) < 5000) return;
                    _lastFailure[name] = now;
                }
                Diagnostic("callback", PluginId, Version, name + "：" + error.GetType().Name + ": " + error.Message);
            }

            internal T AddComponent<T>(GameObject host) where T : Component
            {
                if (Stopping || host == null) return null;
                for (int i = 0; i < _components.Count; i++)
                    if (_components[i] is T own && own != null) return own;

                T existing = host.GetComponent<T>();
                bool borrowed = existing != null;
                for (int i = OwnedComponents.Count - 1; i >= 0; i--)
                {
                    Component item = OwnedComponents[i].Target as Component;
                    if (item == null) OwnedComponents.RemoveAt(i);
                    else if (ReferenceEquals(item, existing)) borrowed = false;
                }
                // A component supplied by the host belongs to the host. A component
                // supplied by another instance must never be reused by its successor.
                if (borrowed) return existing;
                T component = host.AddComponent<T>();
                if (component == null || ReferenceEquals(component, existing))
                    throw new InvalidOperationException("无法为插件创建独立组件：" + typeof(T).Name);
                _components.Add(component);
                OwnedComponents.Add(new WeakReference(component));
                return component;
            }

            internal void AddCleanup(Action action)
            {
                if (action == null) return;
                lock (SyncRoot)
                {
                    if (!Released) _cleanups.Add(action);
                }
            }

            internal void Bind(BindingKind kind, string id, Action register, Action removeIfMatch)
            {
                if (Stopping || string.IsNullOrEmpty(id)) return;
                var entry = new PluginBinding { Kind = kind, Id = id, Register = register, RemoveIfMatch = removeIfMatch };
                int index = Find(kind, id);
                if (index >= 0) _bindings[index] = entry;
                else _bindings.Add(entry);
                if (_published) RunOwned(entry.Publish);
            }

            internal void RunOwned(Action callback)
            {
                PluginScope previous = _callbackScope;
                _callbackScope = this;
                try { callback(); }
                finally { _callbackScope = previous; }
            }

            private int Find(BindingKind kind, string id)
            {
                StringComparison comparison = kind == BindingKind.MonsterBadge || kind == BindingKind.QuickAction
                    ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                for (int i = 0; i < _bindings.Count; i++)
                    if (_bindings[i].Kind == kind && string.Equals(_bindings[i].Id, id, comparison)) return i;
                return -1;
            }

            internal void Unbind(BindingKind kind, string id)
            {
                int index = Find(kind, id);
                if (index < 0 || Released) return;
                PluginBinding entry = _bindings[index];
                _bindings.RemoveAt(index);
                entry.Remove();
            }

            internal void Publish()
            {
                for (int i = 0; i < _bindings.Count; i++) RunOwned(_bindings[i].Publish);
                XSRuntimeBridge.RegisterPlugin(PluginId, _pluginInstance);
                SharedEvents.RoundStarted += Events.RaiseRoundStarted;
                SharedEvents.SkillUsed += Events.RaiseSkillUsed;
                SharedEvents.MapEventTriggered += Events.RaiseMapEventTriggered;
                SharedEvents.ActionActorChanged += Events.RaiseActionActorChanged;
                _published = true;
            }

            internal void RestoreBindings()
            {
                if (!_published || Released) return;
                for (int i = 0; i < _bindings.Count; i++)
                {
                    try { RunOwned(_bindings[i].Publish); }
                    catch (Exception ex) { XingShuRuntimeHost.LogLifecycle("[XingShuPluginEngine] 恢复插件注册失败：" + ex.Message); }
                }
                XSRuntimeBridge.RegisterPlugin(PluginId, _pluginInstance);
            }

            internal void Release()
            {
                lock (SyncRoot)
                {
                    if (Released) return;
                    Released = true;
                }
                SharedEvents.RoundStarted -= Events.RaiseRoundStarted;
                SharedEvents.SkillUsed -= Events.RaiseSkillUsed;
                SharedEvents.MapEventTriggered -= Events.RaiseMapEventTriggered;
                SharedEvents.ActionActorChanged -= Events.RaiseActionActorChanged;

                for (int i = _cleanups.Count - 1; i >= 0; i--)
                {
                    try { _cleanups[i](); } catch { }
                }
                _cleanups.Clear();
                Config.Close();

                for (int i = _bindings.Count - 1; i >= 0; i--) _bindings[i].Remove();
                _bindings.Clear();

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

        // Pages can be cached across same-assembly restarts. Keep their dynamic
        // properties, but give each registration an owner-specific identity.
        private sealed class ScopedPage : IXingShuExternalPage
        {
            private readonly PluginScope _owner;
            private readonly IXingShuExternalPage _page;
            public string Id { get; }
            public string Title => _page.Title;
            public string Category => _page.Category;
            public string Subtitle => _page.Subtitle;
            public int Order => _page.Order;

            internal ScopedPage(PluginScope owner, IXingShuExternalPage page)
            {
                _owner = owner;
                _page = page;
                Id = page.Id;
            }

            public bool IsAvailable() => !_owner.Stopping && _page.IsAvailable();
            public void BuildContent(GameObject parent) { if (!_owner.Stopping) _owner.RunOwned(() => _page.BuildContent(parent)); }
            public void OnSync()
            {
                if (_owner.Stopping) return;
                PluginScope previous = _callbackScope;
                _callbackScope = _owner;
                try { _page.OnSync(); }
                finally { _callbackScope = previous; }
            }
        }

        private sealed class PluginConfigStoreImpl : IXingShuConfigStore
        {
            // The ID length is part of the key. A separate prefix prevents a
            // legacy ID from imitating the new format by choosing a special name.
            private readonly string _prefix;
            private readonly string _legacyPrefix;
            private Dictionary<string, string> _pending = new Dictionary<string, string>(StringComparer.Ordinal);
            private Dictionary<string, string> _protected;
            private bool _save;
            private bool _closed;
            private const string Deleted = "-";

            internal PluginConfigStoreImpl(string pluginId)
            {
                string id = string.IsNullOrEmpty(pluginId) ? "ext" : pluginId;
                _prefix = "XINGSHU_V2EXT_" + id.Length.ToString(CultureInfo.InvariantCulture) + "_" + id + "_";
                _legacyPrefix = "XINGSHU_EXT_" + id.Trim().Replace(' ', '_') + "_";
            }

            // Store one tagged string per key so the previous value can be
            // restored even when a plugin changes a preference's type.
            private string Read(string key)
            {
                string name = _prefix + key;
                if (_pending != null && _pending.TryGetValue(name, out string staged)) return staged;
                return XingShuConfigService.HasKey(name) ? XingShuConfigService.GetString(name, Deleted) : null;
            }

            private void Write(string key, string value)
            {
                string name = _prefix + key;
                if (_closed || (_protected != null && _protected.ContainsKey(name))) return;
                if (_pending != null) _pending[name] = value;
                else XingShuConfigService.SetString(name, value);
            }

            public bool HasKey(string key)
            {
                string value = Read(key);
                return value != null ? value != Deleted : XingShuConfigService.HasKey(_legacyPrefix + key);
            }

            public bool GetBool(string key, bool defaultValue = false)
            {
                return GetInt(key, defaultValue ? 1 : 0) != 0;
            }

            public void SetBool(string key, bool value) => SetInt(key, value ? 1 : 0);

            public int GetInt(string key, int defaultValue = 0)
            {
                string value = Read(key);
                if (value == null && XingShuConfigService.HasKey(_legacyPrefix + key))
                {
                    int old = XingShuConfigService.GetInt(_legacyPrefix + key, defaultValue);
                    SetInt(key, old);
                    return old;
                }
                return value != null && value.StartsWith("i", StringComparison.Ordinal)
                    && int.TryParse(value.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                    ? parsed : defaultValue;
            }

            public void SetInt(string key, int value) => Write(key, "i" + value.ToString(CultureInfo.InvariantCulture));

            public float GetFloat(string key, float defaultValue = 0f)
            {
                string value = Read(key);
                if (value == null && XingShuConfigService.HasKey(_legacyPrefix + key))
                {
                    float old = XingShuConfigService.GetFloat(_legacyPrefix + key, defaultValue);
                    SetFloat(key, old);
                    return old;
                }
                return value != null && value.StartsWith("f", StringComparison.Ordinal)
                    && float.TryParse(value.Substring(1), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                    ? parsed : defaultValue;
            }

            public void SetFloat(string key, float value)
            {
                if (!float.IsNaN(value) && !float.IsInfinity(value))
                    Write(key, "f" + value.ToString("R", CultureInfo.InvariantCulture));
            }

            public string GetString(string key, string defaultValue = "")
            {
                string value = Read(key);
                if (value == null && XingShuConfigService.HasKey(_legacyPrefix + key))
                {
                    string old = XingShuConfigService.GetString(_legacyPrefix + key, defaultValue);
                    SetString(key, old);
                    return old;
                }
                return value != null && value.StartsWith("s", StringComparison.Ordinal) ? value.Substring(1) : defaultValue;
            }

            public void SetString(string key, string value) => Write(key, "s" + (value ?? string.Empty));

            // A tombstone prevents fallback from resurrecting an old value.
            // Never delete a legacy key: it may also match a different plugin.
            public void ResetKey(string key) => Write(key, Deleted);

            public void Save()
            {
                if (_closed) return;
                if (_pending != null) _save = true;
                else XingShuConfigService.Save();
            }

            internal bool Apply(Dictionary<string, string> undo)
            {
                foreach (var pair in _pending)
                {
                    if (!undo.ContainsKey(pair.Key))
                        undo[pair.Key] = XingShuConfigService.HasKey(pair.Key)
                            ? XingShuConfigService.GetString(pair.Key, Deleted) : null;
                    XingShuConfigService.SetString(pair.Key, pair.Value);
                }
                return _save;
            }

            internal static void Rollback(Dictionary<string, string> undo)
            {
                if (undo.Count == 0) return;
                foreach (var pair in undo)
                {
                    try
                    {
                        if (pair.Value == null) XingShuConfigService.ResetKey(pair.Key);
                        else XingShuConfigService.SetString(pair.Key, pair.Value);
                    }
                    catch (Exception ex) { XingShuRuntimeHost.LogLifecycle("插件配置恢复失败：" + ex.Message); }
                }
                try { XingShuConfigService.Save(); }
                catch (Exception ex) { XingShuRuntimeHost.LogLifecycle("保存恢复的插件配置失败：" + ex.Message); }
            }

            internal void Accept() => _pending = null;
            internal void Protect(Dictionary<string, string> committed) => _protected = committed;
            internal void Close() { _closed = true; _pending = null; _protected = null; }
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
            public XingShuEngineEvents Events => _scope.Events;

            internal PluginContextImpl(string pluginId, GameObject host, string pluginsDir, PluginScope scope)
            {
                _pluginId = pluginId ?? "ext";
                _scope = scope;
                HostObject = host;
                PluginsDirectory = pluginsDir ?? string.Empty;
                Config = scope.Config;
            }

            public T AddComponent<T>() where T : Component => _scope.AddComponent<T>(HostObject);

            public void RegisterSettingsPage(IXingShuExternalPage page)
            {
                if (_scope.Stopping || page == null || string.IsNullOrEmpty(page.Title)) return;
                var owned = new ScopedPage(_scope, page);
                _scope.Bind(BindingKind.Page, owned.Id, () => XingShuCenterPluginHost.RegisterPage(owned),
                    () => XingShuCenterPluginHost.UnregisterPageIfMatch(owned.Id, owned));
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
                RegisterSettingsPage(new DelegateExternalPage(id, title, category, subtitle, order,
                    isAvailable, buildContent, onSync));
            }

            public void RegisterQuickAction(XingShuQuickActionSpec spec)
            {
                if (spec == null || string.IsNullOrEmpty(spec.Title) || spec.OnClick == null) return;
                string id = string.IsNullOrEmpty(spec.Id) ? (_pluginId + "." + spec.Title) : spec.Id;
                string title = spec.Title;
                string description = spec.Description ?? string.Empty;
                string icon = string.IsNullOrEmpty(spec.Icon) ? "✦" : spec.Icon;
                int order = spec.Order;
                Action wrapped = () =>
                {
                    if (_scope.Released) return;
                    try { spec.OnClick(); }
                    catch (Exception ex) { LogError("QuickAction failed (" + id + "): " + ex.Message); }
                };
                Func<bool> active = spec.IsActive == null ? null : (Func<bool>)(() =>
                {
                    try { return !_scope.Released && spec.IsActive(); }
                    catch { return false; }
                });
                _scope.Bind(BindingKind.QuickAction, id,
                    () => AssistBall.RegisterAction(id, title, wrapped, order, description, icon, active),
                    () => AssistBall.UnregisterIfMatch(id, wrapped));
            }

            public void RegisterMonsterHeadBadge(string providerId, int order, MonsterHeadBadgeProvider provider)
            {
                if (provider == null) return;
                MonsterHeadBadgeProvider wrapped = monster => _scope.Released ? null : provider(monster);
                _scope.Bind(BindingKind.MonsterBadge, providerId,
                    () => MonsterHeadBadgeHost.RegisterProvider(providerId, order, wrapped),
                    () => MonsterHeadBadgeHost.UnregisterProviderIfMatch(providerId, wrapped));
            }

            public void UnregisterMonsterHeadBadge(string providerId)
            {
                _scope.Unbind(BindingKind.MonsterBadge, providerId);
            }

            public void RegisterPlayerCardBadge(string providerId, int order, PlayerCardBadgeProvider provider)
            {
                if (provider == null) return;
                PlayerCardBadgeProvider wrapped = (playerId, scene) => _scope.Released ? null : provider(playerId, scene);
                _scope.Bind(BindingKind.CardBadge, providerId,
                    () => PlayerCardBadgeHost.RegisterCardProvider(providerId, order, wrapped),
                    () => PlayerCardBadgeHost.UnregisterCardProviderIfMatch(providerId, wrapped));
            }

            public void UnregisterPlayerCardBadge(string providerId)
            {
                _scope.Unbind(BindingKind.CardBadge, providerId);
            }

            public void RegisterRoomBanner(string providerId, int order, RoomBannerProvider provider)
            {
                if (provider == null) return;
                RoomBannerProvider wrapped = scene => _scope.Released ? null : provider(scene);
                _scope.Bind(BindingKind.RoomBanner, providerId,
                    () => PlayerCardBadgeHost.RegisterBannerProvider(providerId, order, wrapped),
                    () => PlayerCardBadgeHost.UnregisterBannerProviderIfMatch(providerId, wrapped));
            }

            public void UnregisterRoomBanner(string providerId)
            {
                _scope.Unbind(BindingKind.RoomBanner, providerId);
            }

            public void LogInfo(string message)
            {
                XingShuRuntimeHost.LogLifecycle("[Plugin:" + PluginDiagnostic.Token(_pluginId) + "] " + LogText(message));
            }

            public void LogWarn(string message)
            {
                Debug.LogWarning("[XingShu Plugin:" + PluginDiagnostic.Token(_pluginId) + "] [WARN] " + LogText(message));
            }

            public void LogError(string message)
            {
                Debug.LogError("[XingShu Plugin:" + PluginDiagnostic.Token(_pluginId) + "] [ERROR] " + LogText(message));
            }

            private string LogText(string message)
            {
                return "[version=" + PluginDiagnostic.Token(_scope.Version) + "] " + PluginDiagnostic.SingleLine(message);
            }
        }
    }
}
