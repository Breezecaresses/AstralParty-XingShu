using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace XingShuRuntime.Engine
{
    // Shared log format for recovery and the running engine. The standalone
    // package verifier builds this file without Unity or XingShuRuntimeHost.
    internal static class PluginDiagnostic
    {
        internal static string Token(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64) return "?";
            foreach (char c in value)
                if (!char.IsLetterOrDigit(c) && c != '.' && c != '-' && c != '_') return "?";
            return value;
        }

        internal static string SingleLine(string message)
        {
            return (message ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
        }

        internal static string Format(string kind, string id, string version, string detail)
        {
            string message = detail ?? string.Empty;
            if (message.Length > 1200) message = message.Substring(0, 1200) + "…";
            return "[XingShuPluginEngine] [plugin=" + Token(id) + " version=" + Token(version)
                + " event=" + kind + "] " + SingleLine(message);
        }
    }

    // One directory swap per plugin. No journal contains paths supplied by the package.
    // Before publication: "first" or "update" + optional old/. After publication:
    // pending -> activating -> committed. An interrupted activation restores the old tree.
    internal static class PluginInstallTransaction
    {
        internal const string DesktopOwner = ".xingshu-desktop-owner.json";
        internal const string Disabled = ".xingshu-disabled";
        private const string Transactions = ".xingshu-transactions";

        private static string FileDigest(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static string Child(string root, string relative)
        {
            if (!XingShuPluginMetadata.IsSafeRelativePath(relative))
                throw new InvalidOperationException("无效的插件路径：" + relative);
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            XingShuPluginMetadata.RejectEscapingOrSymlink(root, path);
            return path;
        }

        private static string Journal(string target)
        {
            return Child(Path.GetDirectoryName(target), Transactions + "/" + Path.GetFileName(target));
        }

        internal static void RequireDesktopReady(string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            DirectoryInfo xs = Directory.GetParent(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (xs?.Parent != null && xs.Name.Equals("xingshu", StringComparison.OrdinalIgnoreCase)
                && File.Exists(Child(xs.Parent.FullName, ".xingshu-mods/workshop-plugin-recovery.json")))
                throw new InvalidOperationException("桌面工坊上次操作未完成，请退出游戏并打开星枢启动器恢复。");
        }

        internal static void RequireGameOwner(string root, string target, string workshopId = null)
        {
            RequireDesktopReady(root);
            if (File.Exists(Child(target, DesktopOwner)))
                throw new InvalidOperationException("插件由桌面工坊管理，请在启动器中更新或卸载。");
            DirectoryInfo xs = Directory.GetParent(root);
            if (xs == null || xs.Parent == null || !xs.Name.Equals("xingshu", StringComparison.OrdinalIgnoreCase)) return;
            string receipts = Child(xs.Parent.FullName, ".xingshu-mods/workshop-receipts");
            if (!Directory.Exists(receipts)) return;
            string prefix = "xingshu/plugins/" + Path.GetFileName(target) + "/";
            foreach (string receipt in Directory.GetFiles(receipts, "*.json"))
            {
                XingShuPluginMetadata.RejectEscapingOrSymlink(receipts, receipt);
                var record = XingShuPluginMetadata.ParseJson(File.ReadAllText(receipt, Encoding.UTF8)) as Dictionary<string, object>;
                if (record == null) throw new InvalidOperationException("桌面工坊记录损坏，请先在启动器检查。");
                if (!record.TryGetValue("installKind", out object kind) || Convert.ToString(kind) != "plugin_mod") continue;
                if (record.TryGetValue("phase", out object phase) && Convert.ToString(phase) == "restored") continue;
                if (!string.IsNullOrEmpty(workshopId) && record.TryGetValue("modId", out object mod)
                    && string.Equals(Convert.ToString(mod), workshopId, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("此工坊作品已通过桌面安装，请从原渠道管理。");
                if (!record.TryGetValue("files", out object entries) || !(entries is List<object> files))
                    throw new InvalidOperationException("桌面插件记录不完整，请先在启动器检查。");
                foreach (object item in files)
                {
                    if (item is Dictionary<string, object> file && file.TryGetValue("target", out object rel)
                        && Convert.ToString(rel).Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("检测到桌面工坊安装记录，请从原渠道管理此插件。");
                }
            }
        }

        // Do not follow links even while copying an old user-created tree.
        private static IEnumerable<string> Walk(string root, string prefix = "")
        {
            foreach (string path in Directory.GetFileSystemEntries(prefix.Length == 0 ? root : Child(root, prefix)))
            {
                string name = (prefix.Length == 0 ? "" : prefix + "/") + Path.GetFileName(path);
                string child = Child(root, name);
                if (Directory.Exists(child))
                {
                    foreach (string nested in Walk(root, name)) yield return nested;
                }
                else yield return name;
            }
        }

        private static void PrepareOld(string target, string stage, XingShuPluginSidecar next)
        {
            if (!Directory.Exists(target)) return;
            string receipt = Child(target, XingShuPluginMetadata.SidecarMetaFileName);
            if (!File.Exists(receipt))
            {
                if (Directory.GetFileSystemEntries(target).Length != 0)
                    throw new InvalidOperationException("检测到手动安装目录，请先备份并移走旧版，再从工坊安装。");
                return;
            }
            var old = XingShuPluginMetadata.TryReadSidecar(target);
            if (old == null || string.IsNullOrEmpty(old.WorkshopModId)
                || !string.Equals(old.WorkshopModId, next.WorkshopModId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("目录属于其他插件或缺少有效的工坊记录，未覆盖。");
            var owned = new HashSet<string>(old.InstalledFiles, StringComparer.OrdinalIgnoreCase);
            var incoming = new HashSet<string>(next.InstalledFiles, StringComparer.OrdinalIgnoreCase);
            bool disabled = File.Exists(Child(target, Disabled));
            string legacyDisabledRel = null;
            if (!string.IsNullOrEmpty(old.File))
            {
                string file = old.File.Replace('\\', '/');
                legacyDisabledRel = file + ".disabled";
                disabled |= File.Exists(Child(target, legacyDisabledRel));
                if (!string.Equals(file, next.File, StringComparison.OrdinalIgnoreCase)) next.PreviousFile = file;
            }
            foreach (string rel in Walk(target))
            {
                if (rel.EndsWith(".module", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("插件目录中包含官方模块，无法自动更新。");
                if (rel.Equals(XingShuPluginMetadata.SidecarMetaFileName, StringComparison.OrdinalIgnoreCase)
                    || rel.Equals(Disabled, StringComparison.OrdinalIgnoreCase)
                    || rel.Equals("plugin.previous", StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrEmpty(legacyDisabledRel)
                        && rel.Equals(legacyDisabledRel, StringComparison.OrdinalIgnoreCase))) continue;
                if (rel.Equals("plugin.json", StringComparison.OrdinalIgnoreCase)
                    || rel.Equals("mod.json", StringComparison.OrdinalIgnoreCase))
                {
                    if (!owned.Contains(rel)) throw new InvalidOperationException("发现额外清单，请先备份：" + rel);
                    File.Copy(Child(target, rel), Child(stage, "plugin.previous"), true);
                    continue;
                }
                bool patch = rel.StartsWith("hotpatches/", StringComparison.OrdinalIgnoreCase)
                    && rel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
                if (owned.Contains(rel) && !patch) continue;
                if (incoming.Contains(rel))
                {
                    // Carried-forward patches are absent from InstalledFiles.
                    // Reuse a historical name only if its saved digest still matches.
                    if (patch && (owned.Contains(rel) ||
                        (old.InstalledHashes.TryGetValue(rel, out string digest) &&
                         string.Equals(digest, FileDigest(Child(target, rel)), StringComparison.OrdinalIgnoreCase)))) continue;
                    throw new InvalidOperationException("新版本与原有自定义文件同名，请先备份：" + rel);
                }
                string dest = Child(stage, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(Child(target, rel), dest);
                if (patch && old.InstalledHashes.TryGetValue(rel, out string known)
                    && string.Equals(known, FileDigest(dest), StringComparison.OrdinalIgnoreCase))
                    next.InstalledHashes[rel] = known;
            }
            if (disabled) File.WriteAllText(Child(stage, Disabled), "disabled-by-xingshu-engine\n");
        }

        private static void Mark(string dir, string state)
        {
            using (File.Create(Child(dir, state))) { }
        }

        internal static void Publish(string root, string stage, string target, XingShuPluginSidecar meta, bool activateLater)
        {
            RequireGameOwner(root, target, meta.WorkshopModId);
            if (!string.IsNullOrEmpty(meta.WorkshopModId))
            {
                foreach (string existing in Directory.GetDirectories(root))
                {
                    if (Path.GetFileName(existing).StartsWith(".", StringComparison.Ordinal)
                        || string.Equals(existing, target, StringComparison.Ordinal)) continue;
                    XingShuPluginMetadata.RejectEscapingOrSymlink(root, existing);
                    if (!File.Exists(Child(existing, XingShuPluginMetadata.SidecarMetaFileName))) continue;
                    var previous = XingShuPluginMetadata.TryReadSidecar(existing);
                    if (string.Equals(previous?.WorkshopModId, meta.WorkshopModId, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("此作品已安装在 " + Path.GetFileName(existing) + "，请保持原插件目录名。");
                }
            }
            string journal = Journal(target);
            if (Directory.Exists(journal))
                throw new InvalidOperationException("该插件上次更新尚未确认，请先启用或重启游戏。");
            PrepareOld(target, stage, meta);
            XingShuPluginHotUpdaterCore.PruneOldHotpatches(stage, meta);
            foreach (string key in new List<string>(meta.InstalledHashes.Keys))
                if (!File.Exists(Child(stage, key))) meta.InstalledHashes.Remove(key);
            foreach (string rel in meta.InstalledFiles)
            {
                string path = Child(stage, rel);
                if (!File.Exists(path)) throw new InvalidOperationException("新版本缺少文件：" + rel);
                meta.InstalledHashes[rel] = FileDigest(path);
            }
            if (File.Exists(Child(stage, "plugin.previous")))
                meta.InstalledHashes["plugin.previous"] = FileDigest(Child(stage, "plugin.previous"));
            XingShuPluginMetadata.WriteSidecarAtomically(stage, Child(stage, XingShuPluginMetadata.SidecarMetaFileName), meta);
            Directory.CreateDirectory(journal);
            try
            {
                bool update = Directory.Exists(target);
                Mark(journal, update ? "update" : "first");
                if (update) Directory.Move(target, Child(journal, "old"));
                Directory.Move(stage, target);
                Mark(journal, "pending");
                if (!activateLater) Commit(target);
            }
            catch
            {
                Rollback(target);
                throw;
            }
        }

        internal static bool Pending(string target)
        {
            string journal = Journal(target);
            return File.Exists(Child(journal, "pending")) && !File.Exists(Child(journal, "committed"));
        }

        internal static bool Incomplete(string target)
        {
            string journal = Journal(target);
            return Directory.Exists(journal) && !File.Exists(Child(journal, "committed"))
                && !File.Exists(Child(journal, "pending"));
        }

        internal static void Begin(string target)
        {
            string dir = Journal(target);
            File.Move(Child(dir, "pending"), Child(dir, "activating"));
        }

        internal static void Defer(string target)
        {
            string dir = Journal(target);
            File.Move(Child(dir, "activating"), Child(dir, "pending"));
        }

        // Archive user data outside scan paths. The most recent complete previous version
        // is kept separately from user-requested removals and failed candidates.
        internal static string ArchivePath(string root, string name, string reason)
        {
            string parent = Child(root, ".xingshu-" + reason);
            Directory.CreateDirectory(parent);
            return Child(parent, name + "-" + Guid.NewGuid().ToString("N"));
        }

        internal static string Retire(string root, string target, string full)
        {
            RequireDesktopReady(root);
            if (string.IsNullOrEmpty(target))
            {
                if (!File.Exists(full) || !full.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(Path.GetDirectoryName(full), root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("未找到要卸载的插件。");
                string dest = ArchivePath(root, Path.GetFileName(full), "removed");
                File.Move(full, dest);
                try { if (File.Exists(full + ".disabled")) File.Move(full + ".disabled", dest + ".disabled"); }
                catch { File.Move(dest, full); throw; }
                return dest;
            }
            string name = Path.GetFileName(target);
            if (!Directory.Exists(target) || name.StartsWith(".", StringComparison.Ordinal)
                || !string.Equals(Path.GetDirectoryName(target), root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("只能卸载独立插件目录。");
            RequireGameOwner(root, target);
            if (Incomplete(target)) throw new InvalidOperationException("更新尚未完成，请重启后再试。");
            foreach (string file in Walk(target))
                if (file.EndsWith(".module", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("目标目录包含官方模块，已取消卸载。");
            string backup = ArchivePath(root, name, "removed");
            string journal = Journal(target);
            bool waiting = Directory.Exists(journal);
            if (waiting) Mark(journal, "retiring");
            try
            {
                Directory.Move(target, backup);
                if (waiting)
                    Directory.Move(journal, ArchivePath(root, name + "-pending", "removed"));
            }
            catch
            {
                if (Directory.Exists(backup)) Directory.Move(backup, target);
                if (waiting) File.Delete(Child(journal, "retiring"));
                throw;
            }
            return backup;
        }

        internal static void Commit(string target)
        {
            string dir = Journal(target);
            Mark(dir, "committed");
            try { Finish(target); } catch { /* The durable marker makes cleanup retryable. */ }
        }

        private static void Finish(string target)
        {
            string root = Path.GetDirectoryName(target);
            string dir = Journal(target);
            string old = Child(dir, "old");
            if (Directory.Exists(old))
            {
                string backup = Child(root, ".xingshu-previous/" + Path.GetFileName(target));
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                if (Directory.Exists(backup))
                {
                    // Keep unique user data. Identical custom files already carried
                    // into the next backup do not require a separate full archive.
                    var previous = XingShuPluginMetadata.TryReadSidecar(backup);
                    string previousLegacyDisabled = previous != null && !string.IsNullOrEmpty(previous.File)
                        ? previous.File.Replace('\\', '/') + ".disabled" : null;
                    bool clean = previous != null && previous.InstalledHashes.Count > 0;
                    foreach (string rel in Walk(backup))
                    {
                        if (rel.Equals(XingShuPluginMetadata.SidecarMetaFileName, StringComparison.OrdinalIgnoreCase)
                            || rel.Equals(Disabled, StringComparison.OrdinalIgnoreCase)
                            || (!string.IsNullOrEmpty(previousLegacyDisabled)
                                && rel.Equals(previousLegacyDisabled, StringComparison.OrdinalIgnoreCase))) continue;
                        if (!clean) break;
                        string digest = FileDigest(Child(backup, rel));
                        if (previous.InstalledHashes.TryGetValue(rel, out string hash)
                            && string.Equals(hash, digest, StringComparison.OrdinalIgnoreCase)) continue;
                        string kept = Child(old, rel);
                        if (!File.Exists(kept) || FileDigest(kept) != digest) { clean = false; break; }
                    }
                    if (clean) Directory.Delete(backup, true);
                    else Directory.Move(backup, ArchivePath(root, Path.GetFileName(target), "preserved"));
                }
                Directory.Move(old, backup);
            }
            ClearJournal(dir);
        }

        private static void ClearJournal(string dir)
        {
            // Remove the terminal marker last, so a failed cleanup never reverses a commit.
            foreach (var state in new[] { "first", "update", "activating", "pending", "committed" })
                File.Delete(Child(dir, state));
            Directory.Delete(dir);
        }

        internal static void Rollback(string target)
        {
            string root = Path.GetDirectoryName(target);
            string dir = Journal(target);
            if (!Directory.Exists(dir)) return;
            if (File.Exists(Child(dir, "committed"))) { Finish(target); return; }
            string old = Child(dir, "old");
            if (Directory.Exists(old) || File.Exists(Child(dir, "first")))
            {
                if (Directory.Exists(old) && Directory.Exists(target) && File.Exists(Child(target, Disabled))
                    && !File.Exists(Child(old, Disabled)))
                    File.Copy(Child(target, Disabled), Child(old, Disabled));
                if (Directory.Exists(target))
                    Directory.Move(target, ArchivePath(root, Path.GetFileName(target), "rejected"));
                if (Directory.Exists(old)) Directory.Move(old, target);
            }
            ClearJournal(dir);
        }

        internal static bool ValidPending(string target)
        {
            if (!Directory.Exists(target) || !File.Exists(Child(target, XingShuPluginMetadata.SidecarMetaFileName))) return false;
            var meta = XingShuPluginMetadata.TryReadSidecar(target);
            string entry = meta?.File?.Replace('\\', '/');
            if (string.IsNullOrEmpty(entry) || !entry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                || !meta.InstalledHashes.TryGetValue(entry, out string expected)
                || !string.Equals(expected, meta.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
            bool found = false;
            foreach (string rel in meta.InstalledFiles)
            {
                if (!XingShuPluginMetadata.IsSafeRelativePath(rel)
                    || !meta.InstalledHashes.TryGetValue(rel, out string hash)) return false;
                string path = Child(target, rel);
                if (!File.Exists(path) || !string.Equals(hash, FileDigest(path), StringComparison.OrdinalIgnoreCase)) return false;
                found |= string.Equals(entry, rel, StringComparison.OrdinalIgnoreCase);
            }
            return found;
        }

        // Never guess a plugin ID from a directory or a versioned DLL stem.
        // A broken manifest must not prevent recovery or trigger a second failure.
        internal static XingShuPluginSidecar TryDiagnosticMetadata(string target)
        {
            try
            {
                if (!Directory.Exists(target)) return null;
                Child(target, XingShuPluginMetadata.PluginManifestFileName);
                Child(target, XingShuPluginMetadata.AltModManifestFileName);
                Child(target, XingShuPluginMetadata.SidecarMetaFileName);
                return XingShuPluginMetadata.TryReadSidecar(target);
            }
            catch { return null; }
        }

        internal static void Recover(string root, Action<string> log)
        {
            RequireDesktopReady(root);
            string parent = Child(root, Transactions);
            if (!Directory.Exists(parent)) return;
            foreach (string dir in Directory.GetDirectories(parent))
            {
                XingShuPluginSidecar candidate = null;
                try
                {
                    string name = Path.GetFileName(dir);
                    if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                    string target = Child(root, name);
                    XingShuPluginMetadata.RejectEscapingOrSymlink(parent, dir);
                    string retiring = Child(dir, "retiring");
                    if (File.Exists(retiring))
                    {
                        if (!Directory.Exists(target))
                        {
                            Directory.Move(dir, ArchivePath(root, name + "-pending", "removed"));
                            continue;
                        }
                        File.Delete(retiring);
                    }
                    if (File.Exists(Child(dir, "committed"))) Finish(target);
                    else
                    {
                        // Without first/old the original tree may still be in place,
                        // or rollback may already have restored it. Never blame it.
                        if (File.Exists(Child(dir, "first")) || Directory.Exists(Child(dir, "old")))
                            candidate = TryDiagnosticMetadata(target);
                        if (Pending(target) && ValidPending(target)) continue;
                        Rollback(target);
                        log?.Invoke(PluginDiagnostic.Format("failed", candidate?.Id, candidate?.Version,
                            "已撤回未完成或入口损坏的插件更新"));
                    }
                }
                catch (Exception ex)
                {
                    log?.Invoke(PluginDiagnostic.Format("failed", candidate?.Id, candidate?.Version,
                        "插件恢复失败：" + ex.Message));
                }
            }
        }
    }
}
