using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace XingShuRuntime.Core
{
    /// <summary>
    /// Strict allowlist module registry for the independent XingShu Core Engine.
    /// In modular builds (<c>XINGSHU_MODULAR_LAUNCHER</c>):
    /// - Core engine infrastructure types are explicitly allowlisted and contain ZERO gameplay overlays.
    /// - Every gameplay / QoL module MUST be declared in <c>launcherModules.json</c> and activated by its
    ///   own <c>xingshu/plugins/xingshu.launcher.&lt;id&gt;.module</c> file.
    /// - Unmapped types NEVER leak into the core engine (<c>CanLoad</c> returns <c>false</c>).
    /// </summary>
    internal static class LauncherModules
    {
        internal const string MigrationV2Marker = ".migrated-modular-v3";

        internal static readonly HashSet<string> CoreInfrastructureTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "XingShuRuntimeHost",
            "RuntimeCompatibilityHost",
            "XingShuSceneWatcher",
            "XingShuCentralInputManager",
            "CharacterAnimProbe",
            "StarEngineDataService",
            "DiagnosticProbeHost",
            "MatchProtocolObserver",
            "XingShuUICenter",
            "AssistBallGUI",
            "LoseCardHitboxGuard",
            "UtilityRuntime",
            "XingShuPluginEngine",
            "MonsterHeadBadgeHost",
            "PlayerCardBadgeHost",
        };

        private sealed class LegacyMigrationRule
        {
            internal readonly string SourceId;
            internal readonly bool DeleteSource;
            internal readonly string[] Targets;

            internal LegacyMigrationRule(string sourceId, bool deleteSource, string[] targets)
            {
                SourceId = sourceId;
                DeleteSource = deleteSource;
                Targets = targets;
            }
        }

        /// <summary>
        /// One-time migration rules from older composite bundles into granular standalone mods.
        /// Composite source IDs with <c>deleteSource=true</c> are removed after splitting so users can
        /// freely toggle/uninstall each split mod individually.
        /// </summary>
        private static readonly LegacyMigrationRule[] LegacySplitMigrations =
        {
            new LegacyMigrationRule("monster-action", true, new[] { "monster-route", "monster-status", "event-spawn-preview" }),
            new LegacyMigrationRule("auto-social", true, new[] { "auto-thanks", "auto-praise", "auto-screenshot", "color-nickname" }),
            new LegacyMigrationRule("monster-targeting", true, new[] { "monster-route" }),
            new LegacyMigrationRule("monster-cooldown", true, new[] { "monster-status" }),
            new LegacyMigrationRule("monster-skill-cd", true, new[] { "monster-status" }),
            new LegacyMigrationRule("thinking-time", true, new[] { "game-speed" }),
            new LegacyMigrationRule("battle-card-points", true, new[] { "combat-card-points" }),
            new LegacyMigrationRule("quick-thanks", true, new[] { "auto-thanks" }),
            new LegacyMigrationRule("avatar-praise", true, new[] { "auto-praise" }),
            new LegacyMigrationRule("settlement-capture", true, new[] { "auto-screenshot" }),
            new LegacyMigrationRule("star-coin-shop", true, new[] { "lazy-helper" }),
            new LegacyMigrationRule("custom-lobby-bg", true, new[] { "lobby-background" }),
            new LegacyMigrationRule("defense-hint", false, new[] { "combat-card-points" }),
            new LegacyMigrationRule("battle-stats", false, new[] { "shop-tracker", "chip-tracker" }),
            new LegacyMigrationRule("megath-damage", false, new[] { "skill-choice-showcase" }),
        };

        internal static bool CanLoad(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            if (CoreInfrastructureTypes.Contains(typeName)) return true;
#if XINGSHU_MODULAR_LAUNCHER
            EnsureLoaded();
            return _enabledTypes.Contains(typeName);
#else
            return true;
#endif
        }

        internal static bool IsModuleActive(string moduleId)
        {
            if (string.IsNullOrEmpty(moduleId)) return false;
#if XINGSHU_MODULAR_LAUNCHER
            EnsureLoaded();
            return _enabledModuleIds.Contains(moduleId);
#else
            return true;
#endif
        }

        internal static string[] GetActiveModuleIds()
        {
#if XINGSHU_MODULAR_LAUNCHER
            EnsureLoaded();
            var list = new List<string>(_enabledModuleIds);
            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
#else
            return Array.Empty<string>();
#endif
        }

        internal static int TotalCatalogModuleCount
        {
            get
            {
#if XINGSHU_MODULAR_LAUNCHER
                return LauncherModuleCatalog.Modules.Length;
#else
                return 0;
#endif
            }
        }

        internal static string[] GetEnabledModuleTypeNames()
        {
#if XINGSHU_MODULAR_LAUNCHER
            EnsureLoaded();
            var list = new List<string>(_enabledTypes);
            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
#else
            return Array.Empty<string>();
#endif
        }

        /// <summary>
        /// Pure, Unity-independent one-time migration helper for unit testing and runtime boot.
        /// Splits obsolete composite <c>.module</c> markers into individual granular markers once,
        /// writes <see cref="MigrationV2Marker"/>, and never re-enables mods that the user later uninstalls.
        /// Fresh bare-engine installs with zero <c>.module</c> files remain at zero modules.
        /// </summary>
        internal static int MigrateLegacyDirectory(string directory)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return 0;
            string markerPath = Path.Combine(directory, MigrationV2Marker);
            if (File.Exists(markerPath)) return 0;

            int migratedCount = 0;
            try
            {
                bool anyExistingModule = false;
                string[] existingFiles = Directory.GetFiles(directory, "xingshu.launcher.*.module");
                anyExistingModule = existingFiles != null && existingFiles.Length > 0;

                if (anyExistingModule)
                {
                    for (int i = 0; i < LegacySplitMigrations.Length; i++)
                    {
                        var rule = LegacySplitMigrations[i];
                        if (!Installed(directory, rule.SourceId)) continue;
                        for (int t = 0; t < rule.Targets.Length; t++)
                        {
                            if (!Installed(directory, rule.Targets[t]))
                            {
                                WriteModuleMarker(directory, rule.Targets[t]);
                                migratedCount++;
                            }
                        }
                        if (rule.DeleteSource)
                        {
                            try
                            {
                                string oldPath = Path.Combine(directory, "xingshu.launcher." + rule.SourceId + ".module");
                                if (File.Exists(oldPath)) File.Delete(oldPath);
                            }
                            catch { }
                        }
                    }
                }

                // Always seal migration marker if directory already exists so fresh installs stay clean too.
                File.WriteAllText(markerPath, "migrated-v2\n");
            }
            catch
            {
            }
            return migratedCount;
        }

        internal static string ActivePluginsDirectory { get; private set; } = string.Empty;
        internal static string LastProbeError { get; private set; } = string.Empty;
        internal static int Revision { get; private set; }

        internal static bool Installed(string directory, string id)
        {
            try
            {
                if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(id)) return false;
                var path = Path.Combine(directory, "xingshu.launcher." + id + ".module");
                if (!File.Exists(path)) return false;
                using (var stream = File.OpenRead(path))
                using (var reader = new StreamReader(stream))
                {
                    var buffer = new char[128];
                    int count = reader.ReadBlock(buffer, 0, buffer.Length);
                    string raw = new string(buffer, 0, count);
                    if (raw.Length > 0 && raw[0] == '\uFEFF') raw = raw.Substring(1);
                    return string.Equals(raw.Trim(), "xingshu-module-v1:" + id, StringComparison.Ordinal);
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                if (string.IsNullOrEmpty(LastProbeError))
                    LastProbeError = "权限受限(" + id + "): " + ex.Message;
                return false;
            }
            catch (IOException ex)
            {
                if (string.IsNullOrEmpty(LastProbeError))
                    LastProbeError = "读取失败(" + id + "): " + ex.Message;
                return false;
            }
        }

        private static void WriteModuleMarker(string directory, string id)
        {
            try
            {
                var path = Path.Combine(directory, "xingshu.launcher." + id + ".module");
                File.WriteAllText(path, "xingshu-module-v1:" + id + "\n");
            }
            catch { }
        }

#if XINGSHU_MODULAR_LAUNCHER
        private static HashSet<string> _knownModuleTypes;
        private static HashSet<string> _enabledTypes;
        private static HashSet<string> _enabledModuleIds;
        private static bool _loaded;

        internal static void ResetForTests()
        {
            _loaded = false;
            _knownModuleTypes = null;
            _enabledTypes = null;
            _enabledModuleIds = null;
            ActivePluginsDirectory = string.Empty;
            LastProbeError = string.Empty;
        }

        internal static void LoadFromDirectory(string directory)
        {
            LastProbeError = string.Empty;
            ActivePluginsDirectory = directory ?? string.Empty;
            MigrateLegacyDirectory(directory);
            var known = new HashSet<string>(StringComparer.Ordinal);
            var enabled = new HashSet<string>(StringComparer.Ordinal);
            var activeIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (string[] module in LauncherModuleCatalog.Modules)
            {
                if (module == null || module.Length == 0) continue;
                string id = module[0];
                bool active = Installed(directory, id);
                if (active) activeIds.Add(id);
                for (int index = 1; index < module.Length; index++)
                {
                    known.Add(module[index]);
                    if (active) enabled.Add(module[index]);
                }
            }

            bool changed = !_loaded
                || _enabledModuleIds == null
                || _enabledModuleIds.Count != activeIds.Count
                || !_enabledModuleIds.SetEquals(activeIds);

            _knownModuleTypes = known;
            _enabledTypes = enabled;
            _enabledModuleIds = activeIds;
            _loaded = true;
            if (changed) Revision++;
        }

        private static string ResolveBestPluginsDirectory()
        {
#if XINGSHU_ANDROID_PREVIEW
            string primary = Path.Combine(Application.persistentDataPath ?? "", "xingshu/plugins");
            var candidates = new List<string>(3);
            if (!string.IsNullOrEmpty(primary)) candidates.Add(primary);
            try
            {
                string pkg = Application.identifier;
                if (!string.IsNullOrEmpty(pkg) && pkg.IndexOf('/') < 0 && pkg.IndexOf('\\') < 0 && !pkg.Contains(".."))
                {
                    string extEmulated = "/storage/emulated/0/Android/data/" + pkg + "/files/xingshu/plugins";
                    string extSdcard = "/sdcard/Android/data/" + pkg + "/files/xingshu/plugins";
                    if (!candidates.Contains(extEmulated)) candidates.Add(extEmulated);
                    if (!candidates.Contains(extSdcard)) candidates.Add(extSdcard);
                }
            }
            catch { }

            for (int i = 0; i < candidates.Count; i++)
            {
                string dir = candidates[i];
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    string[] mods = Directory.GetFiles(dir, "xingshu.launcher.*.module");
                    if (mods != null && mods.Length > 0)
                    {
                        return dir;
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    if (string.IsNullOrEmpty(LastProbeError))
                        LastProbeError = "目录权限受限(" + dir + "): " + ex.Message;
                }
                catch (IOException) { }
            }
            return primary;
#else
            var gameRoot = Path.GetDirectoryName(Application.dataPath);
            return Path.Combine(gameRoot ?? "", "xingshu/plugins");
#endif
        }

        internal static bool ReloadFromDisk()
        {
            int prevRev = Revision;
            string dir = ResolveBestPluginsDirectory();
            LoadFromDirectory(dir);
            return Revision != prevRev;
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            var directory = ResolveBestPluginsDirectory();
            LoadFromDirectory(directory);
        }
#endif
    }
}
