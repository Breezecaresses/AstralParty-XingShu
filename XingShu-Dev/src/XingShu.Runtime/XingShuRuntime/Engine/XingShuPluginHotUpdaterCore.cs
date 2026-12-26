using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Remote community external `.dll` plugin catalog entry parsed from XingShu Workshop API.
    /// </summary>
    public sealed class XingShuWorkshopPluginItem
    {
        public string Id = string.Empty;
        public string Slug = string.Empty;
        public string Name = string.Empty;
        public string Author = string.Empty;
        public string Version = string.Empty;
        public string Description = string.Empty;
        public string InstallKind = string.Empty;
        public string DownloadUrl = string.Empty;
        public string Sha256 = string.Empty;
        public long SizeBytes;
        public string TargetInfo = string.Empty;
        public List<string> Targets = new List<string>();
        public List<string> Platforms = new List<string>();
    }

    /// <summary>
    /// Pure-C# (zero UnityEngine dependency) staging, ZIP validation, hotpatch pruning, and
    /// Workshop catalog filtering core used by <see cref="XingShuPluginHotUpdater"/> and unit tests.
    /// </summary>
    public static class XingShuPluginHotUpdaterCore
    {
        private const int MaxPrunedHotpatchesToKeep = 3;

        public static string ExtractAndStagePluginZip(
            string pluginsRoot,
            byte[] zipBytes,
            string workshopModId,
            string modName,
            string version,
            string expectedZipSha256,
            out string installedFolder)
        {
            return StagePluginZip(pluginsRoot, zipBytes, workshopModId, modName, version, expectedZipSha256, false, out installedFolder);
        }

        internal static string StagePluginZip(
            string pluginsRoot, byte[] zipBytes, string workshopModId, string modName, string version,
            string expectedZipSha256, bool activateLater, out string installedFolder)
        {
            if (string.IsNullOrEmpty(pluginsRoot))
                throw new InvalidOperationException("插件目录不可用。");
            if (zipBytes == null || zipBytes.Length < 22)
                throw new FormatException("下载的插件包为空或损坏。");

            if (!XingShuPluginMetadata.IsValidSha256(expectedZipSha256))
                throw new FormatException("缺少有效的下载包 SHA-256 校验值，已中止安装。");
            string actualZipSha = XingShuPluginMetadata.ComputeSha256Hex(zipBytes);
            if (!string.Equals(actualZipSha, expectedZipSha256, StringComparison.OrdinalIgnoreCase))
                throw new FormatException("下载包 SHA-256 校验不匹配，已中止安装。");

            string fullRoot = Path.GetFullPath(pluginsRoot);
            Directory.CreateDirectory(fullRoot);

            var reader = new XingShuZipReader(zipBytes);
            if (reader.Entries.Count == 0)
                throw new FormatException("插件 ZIP 压缩包中没有任何文件。");

            var payloadEntries = new List<XingShuZipReader.Entry>();
            var dllEntries = new List<XingShuZipReader.Entry>();
            var directories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string commonTopDir = null;
            bool hasMultipleTopDirs = false;
            bool hasRootFiles = false;

            for (int i = 0; i < reader.Entries.Count; i++)
            {
                XingShuZipReader.Entry e = reader.Entries[i];
                string rel = e.Name;
                if (rel.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (string part in rel.Split('/'))
                    if (part.StartsWith(".", StringComparison.Ordinal) || part.StartsWith(" ", StringComparison.Ordinal))
                        throw new FormatException("插件路径不能使用隐藏名称或以空格开头：" + rel);
                if (Encoding.UTF8.GetByteCount(rel) > 200 || directories.ContainsKey(rel) || !files.Add(rel))
                    throw new FormatException("插件路径重复、冲突或过长：" + rel);
                for (int end = rel.IndexOf('/'); end >= 0; end = rel.IndexOf('/', end + 1))
                {
                    string prefix = rel.Substring(0, end);
                    if (files.Contains(prefix) || (directories.TryGetValue(prefix, out string exact) && exact != prefix))
                        throw new FormatException("插件目录大小写不一致或与文件同名：" + prefix);
                    directories[prefix] = prefix;
                }
                int slash = rel.IndexOf('/');
                if (slash < 0 && (rel.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || rel.EndsWith(".md", StringComparison.OrdinalIgnoreCase)))
                    continue;

                if (XingShuPluginMetadata.IsForbiddenExtension(rel))
                    throw new FormatException("插件包包含禁止的危险文件类型: " + rel);

                if (rel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    string dllFileName = Path.GetFileName(rel);
                    if (XingShuPluginMetadata.IsReservedSystemDll(dllFileName))
                        throw new FormatException("插件包禁止包含系统或星枢保留 DLL: " + dllFileName);
                    dllEntries.Add(e);
                }

                if (slash < 0)
                {
                    hasRootFiles = true;
                }
                else
                {
                    string top = rel.Substring(0, slash);
                    if (commonTopDir == null) commonTopDir = top;
                    else if (!string.Equals(commonTopDir, top, StringComparison.OrdinalIgnoreCase)) hasMultipleTopDirs = true;
                }

                payloadEntries.Add(e);
            }

            if (dllEntries.Count == 0)
                throw new FormatException("插件包内未找到任何有效的 .dll 插件程序集。");

            bool stripCommonTop = !hasRootFiles && !hasMultipleTopDirs && !string.IsNullOrEmpty(commonTopDir)
                && !string.Equals(commonTopDir, "hotpatches", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(commonTopDir, "assets", StringComparison.OrdinalIgnoreCase);

            string folderName = stripCommonTop
                ? SanitizeFolderName(commonTopDir)
                : SanitizeFolderName(!string.IsNullOrEmpty(workshopModId) ? workshopModId : Path.GetFileNameWithoutExtension(dllEntries[0].Name));

            string stageBase = Path.Combine(fullRoot, ".stage");
            XingShuPluginMetadata.RejectEscapingOrSymlink(fullRoot, stageBase);
            Directory.CreateDirectory(stageBase);
            string stageDir = Path.Combine(stageBase, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stageDir);

            try
            {
                var relPaths = new List<string>();
                var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string manifestRel = null;
                string primaryDllRel = null;
                byte[] primaryDllBytes = null;

                for (int i = 0; i < payloadEntries.Count; i++)
                {
                    XingShuZipReader.Entry e = payloadEntries[i];
                    string innerRel = stripCommonTop ? e.Name.Substring(commonTopDir.Length + 1) : e.Name;
                    if (!XingShuPluginMetadata.IsSafeRelativePath(innerRel)
                        || innerRel.StartsWith(".", StringComparison.Ordinal)
                        || innerRel.Equals("plugin.previous", StringComparison.OrdinalIgnoreCase)
                        || innerRel.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
                        || !unique.Add(innerRel))
                        throw new FormatException("解压路径非法: " + innerRel);

                    byte[] fileBytes = reader.ReadEntry(e);
                    if (innerRel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!XingShuPluginMetadata.HasPeMzHeader(fileBytes))
                            throw new FormatException("插件 DLL 文件头损坏（非有效 PE 程序集）: " + innerRel);
                        string peInternalName = XingShuPluginMetadata.TryReadPeAssemblySimpleName(fileBytes);
                        if (!string.IsNullOrEmpty(peInternalName) && XingShuPluginMetadata.IsReservedSystemDll(peInternalName))
                            throw new FormatException("插件 DLL 内部程序集名称命中系统或星枢保留名单: " + peInternalName);
                        if (primaryDllRel == null)
                        {
                            primaryDllRel = innerRel;
                            primaryDllBytes = fileBytes;
                        }
                    }

                    if (string.Equals(innerRel, XingShuPluginMetadata.PluginManifestFileName, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(innerRel, XingShuPluginMetadata.AltModManifestFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        if (manifestRel != null) throw new FormatException("插件包应只声明一个入口清单。");
                        manifestRel = innerRel;
                    }

                    string stagedFile = Path.Combine(stageDir, innerRel.Replace('/', Path.DirectorySeparatorChar));
                    XingShuPluginMetadata.RejectEscapingOrSymlink(stageDir, stagedFile);
                    string stagedParent = Path.GetDirectoryName(stagedFile);
                    if (!string.IsNullOrEmpty(stagedParent)) Directory.CreateDirectory(stagedParent);
                    File.WriteAllBytes(stagedFile, fileBytes);
                    relPaths.Add(innerRel);
                }

                if (!string.IsNullOrEmpty(manifestRel))
                {
                    XingShuPluginSidecar declaredSidecar = XingShuPluginMetadata.TryReadSidecar(stageDir);
                    if (declaredSidecar == null || (dllEntries.Count > 1 && string.IsNullOrEmpty(declaredSidecar.File)))
                        throw new FormatException("清单损坏或未指明多个 DLL 中的主入口。");
                    if (!string.IsNullOrEmpty(declaredSidecar.File)
                        && XingShuPluginMetadata.IsSafeRelativePath(declaredSidecar.File.Replace('\\', '/')))
                    {
                        string normalizedDeclared = declaredSidecar.File.Replace('\\', '/');
                        string declaredPath = Path.Combine(stageDir, normalizedDeclared.Replace('/', Path.DirectorySeparatorChar));
                        if (File.Exists(declaredPath) && declaredPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                        {
                            primaryDllRel = normalizedDeclared;
                            primaryDllBytes = File.ReadAllBytes(declaredPath);
                        }
                        else throw new FormatException("清单指定的入口 DLL 不存在。");
                    }
                }

                if (dllEntries.Count > 1 && manifestRel == null)
                    throw new FormatException("多 DLL 插件包需要清单指明主入口。");
                if (string.IsNullOrEmpty(primaryDllRel) || primaryDllBytes == null)
                    throw new FormatException("未能定位主插件 DLL。");

                string targetDir = Path.Combine(fullRoot, folderName);
                XingShuPluginMetadata.RejectEscapingOrSymlink(fullRoot, targetDir);
                var declared = XingShuPluginMetadata.TryReadSidecar(stageDir);
                if (declared != null &&
                    ((!string.IsNullOrEmpty(declared.File) && !XingShuPluginMetadata.IsSafeRelativePath(declared.File.Replace('\\','/'))) ||
                     (!string.IsNullOrEmpty(declared.Sha256) && !string.Equals(
                        XingShuPluginMetadata.ComputeSha256Hex(primaryDllBytes), declared.Sha256, StringComparison.OrdinalIgnoreCase))))
                    throw new FormatException("插件入口或摘要与清单不一致。");

                string dllSha = XingShuPluginMetadata.ComputeSha256Hex(primaryDllBytes);
                string asmName = XingShuPluginMetadata.TryReadPeAssemblySimpleName(primaryDllBytes) ?? Path.GetFileNameWithoutExtension(primaryDllRel);
                var meta = new XingShuPluginSidecar
                {
                    Id = !string.IsNullOrEmpty(workshopModId) ? workshopModId : folderName,
                    WorkshopModId = workshopModId ?? string.Empty,
                    Name = modName ?? folderName,
                    Version = version ?? "1.0.0",
                    File = primaryDllRel,
                    Assembly = asmName,
                    Sha256 = dllSha,
                    InstalledFiles = relPaths,
                };
                PluginInstallTransaction.Publish(fullRoot, stageDir, targetDir, meta, activateLater);

                installedFolder = targetDir;
                return Path.GetFullPath(Path.Combine(targetDir, primaryDllRel.Replace('/', Path.DirectorySeparatorChar)));
            }
            finally
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, recursive: true); } catch { }
                try
                {
                    if (Directory.Exists(stageBase) && Directory.GetFileSystemEntries(stageBase).Length == 0)
                        Directory.Delete(stageBase);
                }
                catch { }
            }
        }

        public static List<XingShuWorkshopPluginItem> ParseCommunityPluginsFromCatalogJson(string json, bool isAndroid)
        {
            return ParseCommunityPluginsFromCatalogJson(json, isAndroid ? "ANDROID_CN" : "PC");
        }

        private static bool IsSafeWorkshopSegment(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 96 || value.IndexOf("..", StringComparison.Ordinal) >= 0)
                return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                    || c == '.' || c == '-' || c == '_';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>
        /// Mirrors desktop <c>workshop.rs</c> download path validation: strictly restricts in-game
        /// plugin hot-update URLs to relative hosted Workshop endpoints under <c>/api/workshop/mods/&lt;id&gt;/...</c>
        /// with optional <c>?h=&lt;hex&gt;</c> cache tag, rejecting any external host, scheme, or traversal.
        /// </summary>
        public static bool IsAllowedWorkshopDownloadPath(string modId, string rawUrl)
        {
            if (!IsSafeWorkshopSegment(modId) || string.IsNullOrEmpty(rawUrl) || rawUrl.Length > 320)
                return false;
            for (int i = 0; i < rawUrl.Length; i++)
            {
                char c = rawUrl[i];
                if (c <= 0x20 || c == 0x7f || c == '\\' || c == '#') return false;
            }
            if (rawUrl.StartsWith("//", StringComparison.Ordinal) || rawUrl.IndexOf("://", StringComparison.Ordinal) >= 0)
                return false;

            string path = rawUrl;
            int q = rawUrl.IndexOf('?');
            if (q >= 0)
            {
                string query = rawUrl.Substring(q + 1);
                path = rawUrl.Substring(0, q);
                if (!query.StartsWith("h=", StringComparison.Ordinal)) return false;
                string tag = query.Substring(2);
                if (tag.Length < 4 || tag.Length > 64) return false;
                for (int i = 0; i < tag.Length; i++)
                {
                    char c = tag[i];
                    bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                    if (!hex) return false;
                }
            }

            string modBase = "/api/workshop/mods/" + modId + "/";
            if (!path.StartsWith(modBase, StringComparison.Ordinal)) return false;
            string tail = path.Substring(modBase.Length);
            if (string.Equals(tail, "download", StringComparison.Ordinal)) return true;
            if (tail.StartsWith("versions/", StringComparison.Ordinal) && tail.EndsWith("/download", StringComparison.Ordinal))
            {
                int vidStart = "versions/".Length;
                int vidLen = tail.Length - vidStart - "/download".Length;
                if (vidLen <= 0) return false;
                string vid = tail.Substring(vidStart, vidLen);
                return IsSafeWorkshopSegment(vid);
            }
            return false;
        }

        private static bool Supports(List<string> platforms, string channel)
        {
            if (platforms.Count == 0) return true;
            if (channel == "PC")
                return DesktopChannels.Exists(p => ContainsIgnoreCase(platforms, p));
            if (channel == "ANDROID_CN")
                return ContainsIgnoreCase(platforms, channel) || ContainsIgnoreCase(platforms, "PE")
                    || ContainsIgnoreCase(platforms, "MOBILE") || ContainsIgnoreCase(platforms, "ANDROID");
            return ContainsIgnoreCase(platforms, "PC") || ContainsIgnoreCase(platforms, "WINDOWS")
                || (!string.IsNullOrEmpty(channel) && channel != "UNKNOWN" && ContainsIgnoreCase(platforms, channel));
        }

        private static readonly List<string> DesktopChannels = new List<string>
            { "STEAM_CN", "STEAM_GLOBAL", "TAPTAP", "BILIBILI", "WEGAME", "PC", "WINDOWS" };

        public static List<XingShuWorkshopPluginItem> ParseCommunityPluginsFromCatalogJson(string json, string channel)
        {
            var result = new List<XingShuWorkshopPluginItem>();
            if (string.IsNullOrEmpty(json)) return result;
            channel = (channel ?? string.Empty).Trim().ToUpperInvariant();
            if (channel == "ANDROID" || channel == "PE" || channel == "MOBILE") channel = "ANDROID_CN";

            object parsed = XingShuPluginMetadata.ParseJson(json);
            List<object> rawItems = null;
            if (parsed is Dictionary<string, object> root)
            {
                if (root.TryGetValue("items", out object itemsObj) && itemsObj is List<object> list)
                    rawItems = list;
            }
            else if (parsed is List<object> directList)
            {
                rawItems = directList;
            }

            if (rawItems == null) return result;

            for (int i = 0; i < rawItems.Count; i++)
            {
                if (!(rawItems[i] is Dictionary<string, object> d)) continue;
                string id = GetStr(d, "id");
                if (string.IsNullOrEmpty(id)) continue;

                string installKind = GetStr(d, "installKind");
                string targetInfo = GetStr(d, "targetInfo");
                List<string> targets = GetStrList(d, "targets");
                List<string> tags = GetStrList(d, "tags");
                List<string> platforms = GetStrList(d, "platforms");

                Dictionary<string, object> selected = d;
                d.TryGetValue("versions", out object versObj);
                if (versObj != null && !(versObj is List<object>)) continue;
                if (versObj is List<object> vers && vers.Count > 0)
                {
                    selected = null;
                    foreach (object value in vers)
                    {
                        if (!(value is Dictionary<string, object> row)) continue;
                        var channels = GetStrList(row, "platforms");
                        if (!Supports(channels.Count > 0 ? channels : platforms, channel)) continue;
                        long rowSize = GetLong(row, "sizeBytes");
                        if (rowSize < 0 || rowSize > XingShuZipReader.MaxArchiveBytes) continue;
                        string kind = GetStr(row, "installKind");
                        string track = GetStr(row, "channel");
                        if (!string.IsNullOrEmpty(track) && !string.Equals(track, "release", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!IsCommunityDllPlugin(string.IsNullOrEmpty(kind) ? installKind : kind, targetInfo, targets, tags)) continue;
                        string label = GetStr(row, "version");
                        string rowUrl = GetStr(row, "downloadUrl");
                        if (string.IsNullOrEmpty(label)
                            || !IsAllowedWorkshopDownloadPath(id, rowUrl)
                            || !XingShuPluginMetadata.IsValidSha256(GetStr(row, "sha256"))) continue;
                        if (selected == null || XingShuPluginMetadata.CompareVersions(label, GetStr(selected, "version")) > 0)
                            selected = row;
                    }
                    // Never silently fall back to a package for a different platform.
                    if (selected == null) continue;
                    var rowPlatforms = GetStrList(selected, "platforms");
                    if (rowPlatforms.Count > 0) platforms = rowPlatforms;
                    if (!string.IsNullOrEmpty(GetStr(selected, "installKind"))) installKind = GetStr(selected, "installKind");
                }
                else if (!Supports(platforms, channel) || !IsCommunityDllPlugin(installKind, targetInfo, targets, tags)) continue;
                string dlUrl = GetStr(selected, "downloadUrl");
                string sha = GetStr(selected, "sha256");
                if (!XingShuPluginMetadata.IsValidSha256(sha)) continue;
                long sz = GetLong(selected, "sizeBytes");
                if (sz < 0 || sz > XingShuZipReader.MaxArchiveBytes) continue;

                if (string.IsNullOrEmpty(dlUrl))
                    dlUrl = "/api/workshop/mods/" + id + "/download";
                if (!IsAllowedWorkshopDownloadPath(id, dlUrl)) continue;

                result.Add(new XingShuWorkshopPluginItem
                {
                    Id = id,
                    Slug = GetStr(d, "slug"),
                    Name = GetStr(d, "name"),
                    Author = GetStr(d, "author"),
                    Version = GetStr(selected, "version"),
                    Description = GetStr(d, "description"),
                    InstallKind = installKind,
                    DownloadUrl = dlUrl,
                    Sha256 = sha,
                    SizeBytes = sz,
                    TargetInfo = targetInfo,
                    Targets = targets,
                    Platforms = platforms,
                });
            }

            return result;
        }

        public static bool IsCommunityDllPlugin(string installKind, string targetInfo, List<string> targets, List<string> tags)
        {
            if (string.Equals(installKind, "plugin_mod", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.Equals(installKind, "external_archive", StringComparison.OrdinalIgnoreCase))
                return false;

            if (!string.IsNullOrEmpty(targetInfo)
                && (targetInfo.IndexOf("xingshu/plugins", StringComparison.OrdinalIgnoreCase) >= 0
                    || targetInfo.IndexOf(".dll", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    if (targets[i].IndexOf("xingshu/plugins", StringComparison.OrdinalIgnoreCase) >= 0
                        || targets[i].EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            if (tags != null)
            {
                for (int i = 0; i < tags.Count; i++)
                {
                    if (tags[i].IndexOf("星枢插件", StringComparison.OrdinalIgnoreCase) >= 0
                        || tags[i].IndexOf(".dll", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            return false;
        }


        internal static void PruneOldHotpatches(string targetDir, XingShuPluginSidecar meta)
        {
            string activeRel = meta.File;
            string previousRel = meta.PreviousFile;
            string hotDir = Path.Combine(targetDir, "hotpatches");
            if (!Directory.Exists(hotDir)) return;
            try
            {
                XingShuPluginMetadata.RejectEscapingOrSymlink(targetDir, hotDir);
                var protectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string incoming in meta.InstalledFiles)
                    protectedSet.Add(Path.GetFullPath(Path.Combine(targetDir, incoming.Replace('/', Path.DirectorySeparatorChar))));
                if (!string.IsNullOrEmpty(activeRel))
                    protectedSet.Add(Path.GetFullPath(Path.Combine(targetDir, activeRel.Replace('/', Path.DirectorySeparatorChar))));
                if (!string.IsNullOrEmpty(previousRel) && XingShuPluginMetadata.IsSafeRelativePath(previousRel.Replace('\\', '/')))
                    protectedSet.Add(Path.GetFullPath(Path.Combine(targetDir, previousRel.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar))));

                string[] files = Directory.GetFiles(hotDir, "*.dll");
                var list = new List<string>();
                foreach (string file in files)
                {
                    // Carried-forward patches have a recorded hash only when their original
                    // bytes have been verified. Local DLLs never count toward retention.
                    if (protectedSet.Contains(Path.GetFullPath(file)) ||
                        meta.InstalledHashes.ContainsKey("hotpatches/" + Path.GetFileName(file))) list.Add(file);
                }
                list.Sort((a, b) =>
                {
                    int pa = protectedSet.Contains(Path.GetFullPath(b)).CompareTo(protectedSet.Contains(Path.GetFullPath(a)));
                    if (pa != 0) return pa;
                    int cmp = File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                    return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a, b);
                });

                for (int i = MaxPrunedHotpatchesToKeep; i < list.Count; i++)
                {
                    string full = Path.GetFullPath(list[i]);
                    if (!protectedSet.Contains(full))
                    {
                        try { File.Delete(full); } catch { }
                    }
                }
            }
            catch { }
        }

        private static string SanitizeFolderName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "community_plugin";
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_')
                    sb.Append(c);
                else
                    sb.Append('_');
            }
            string clean = sb.ToString().Trim('.', '_', ' ');
            return string.IsNullOrEmpty(clean) ? "community_plugin" : clean;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            return d.TryGetValue(key, out object v) && v != null ? Convert.ToString(v) ?? string.Empty : string.Empty;
        }

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            if (!d.TryGetValue(key, out object v) || v == null) return 0;
            return long.TryParse(Convert.ToString(v), out long size) ? size : -1;
        }

        private static List<string> GetStrList(Dictionary<string, object> d, string key)
        {
            var list = new List<string>();
            if (!d.TryGetValue(key, out object v) || v == null) return list;
            if (v is List<object> raw)
            {
                for (int i = 0; i < raw.Count; i++)
                {
                    string s = Convert.ToString(raw[i])?.Trim();
                    if (!string.IsNullOrEmpty(s)) list.Add(s);
                }
                if (raw.Count > 0 && list.Count == 0 && key == "platforms") list.Add("INVALID");
            }
            else if (key == "platforms")
                list.Add(v is string platform ? platform.Trim() : "INVALID");
            return list;
        }

        private static bool ContainsIgnoreCase(List<string> list, string target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
