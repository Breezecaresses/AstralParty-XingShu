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
            if (string.IsNullOrEmpty(pluginsRoot))
                throw new InvalidOperationException("插件目录不可用。");
            if (zipBytes == null || zipBytes.Length < 22)
                throw new FormatException("下载的插件包为空或损坏。");

            if (XingShuPluginMetadata.IsValidSha256(expectedZipSha256))
            {
                string actualZipSha = XingShuPluginMetadata.ComputeSha256Hex(zipBytes);
                if (!string.Equals(actualZipSha, expectedZipSha256, StringComparison.OrdinalIgnoreCase))
                    throw new FormatException("下载包 SHA-256 校验不匹配，已中止安装。");
            }

            string fullRoot = Path.GetFullPath(pluginsRoot);
            Directory.CreateDirectory(fullRoot);

            var reader = new XingShuZipReader(zipBytes);
            if (reader.Entries.Count == 0)
                throw new FormatException("插件 ZIP 压缩包中没有任何文件。");

            var payloadEntries = new List<XingShuZipReader.Entry>();
            var dllEntries = new List<XingShuZipReader.Entry>();
            string commonTopDir = null;
            bool hasMultipleTopDirs = false;
            bool hasRootFiles = false;

            for (int i = 0; i < reader.Entries.Count; i++)
            {
                XingShuZipReader.Entry e = reader.Entries[i];
                string rel = e.Name;
                if (rel.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)) continue;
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
                string manifestRel = null;
                string primaryDllRel = null;
                byte[] primaryDllBytes = null;

                for (int i = 0; i < payloadEntries.Count; i++)
                {
                    XingShuZipReader.Entry e = payloadEntries[i];
                    string innerRel = stripCommonTop ? e.Name.Substring(commonTopDir.Length + 1) : e.Name;
                    if (!XingShuPluginMetadata.IsSafeRelativePath(innerRel))
                        throw new FormatException("解压路径非法: " + innerRel);

                    byte[] fileBytes = reader.ReadEntry(e);
                    if (innerRel.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!XingShuPluginMetadata.HasPeMzHeader(fileBytes))
                            throw new FormatException("插件 DLL 文件头损坏（非有效 PE 程序集）: " + innerRel);
                        if (primaryDllRel == null)
                        {
                            primaryDllRel = innerRel;
                            primaryDllBytes = fileBytes;
                        }
                    }

                    if (string.Equals(innerRel, XingShuPluginMetadata.PluginManifestFileName, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(innerRel, XingShuPluginMetadata.AltModManifestFileName, StringComparison.OrdinalIgnoreCase))
                    {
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
                    if (declaredSidecar != null && !string.IsNullOrEmpty(declaredSidecar.File)
                        && XingShuPluginMetadata.IsSafeRelativePath(declaredSidecar.File.Replace('\\', '/')))
                    {
                        string declaredPath = Path.Combine(stageDir, declaredSidecar.File.Replace('/', Path.DirectorySeparatorChar));
                        if (File.Exists(declaredPath))
                        {
                            primaryDllRel = declaredSidecar.File.Replace('\\', '/');
                            primaryDllBytes = File.ReadAllBytes(declaredPath);
                        }
                    }
                }

                if (string.IsNullOrEmpty(primaryDllRel) || primaryDllBytes == null)
                    throw new FormatException("未能定位主插件 DLL。");

                string targetDir = Path.Combine(fullRoot, folderName);
                XingShuPluginMetadata.RejectEscapingOrSymlink(fullRoot, targetDir);
                Directory.CreateDirectory(targetDir);

                XingShuPluginSidecar oldMeta = XingShuPluginMetadata.TryReadSidecar(targetDir);
                string previousFile = oldMeta != null ? oldMeta.File : string.Empty;

                for (int i = 0; i < relPaths.Count; i++)
                {
                    string rel = relPaths[i];
                    if (string.Equals(rel, manifestRel, StringComparison.OrdinalIgnoreCase)) continue;
                    string src = Path.Combine(stageDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    string dst = Path.Combine(targetDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    CopyFileAtomically(targetDir, src, dst);
                }

                if (!string.IsNullOrEmpty(manifestRel))
                {
                    string srcM = Path.Combine(stageDir, manifestRel.Replace('/', Path.DirectorySeparatorChar));
                    string dstM = Path.Combine(targetDir, manifestRel.Replace('/', Path.DirectorySeparatorChar));
                    string prevM = Path.Combine(targetDir, "plugin.previous");
                    CopyFileAtomically(targetDir, srcM, dstM, prevM);
                }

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
                    PreviousFile = !string.Equals(previousFile, primaryDllRel, StringComparison.OrdinalIgnoreCase) ? previousFile : string.Empty,
                    InstalledFiles = relPaths,
                };
                XingShuPluginMetadata.WriteSidecarAtomically(
                    fullRoot,
                    Path.Combine(targetDir, XingShuPluginMetadata.SidecarMetaFileName),
                    meta);

                PruneOldHotpatches(targetDir, primaryDllRel, previousFile);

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
            var result = new List<XingShuWorkshopPluginItem>();
            if (string.IsNullOrEmpty(json)) return result;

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

                if (!IsCommunityDllPlugin(installKind, targetInfo, targets, tags)) continue;
                if (isAndroid && platforms.Count > 0 && !ContainsIgnoreCase(platforms, "ANDROID_CN")) continue;

                string dlUrl = GetStr(d, "downloadUrl");
                string sha = GetStr(d, "sha256");
                long sz = GetLong(d, "sizeBytes");

                if (d.TryGetValue("versions", out object versObj) && versObj is List<object> vers && vers.Count > 0)
                {
                    for (int v = 0; v < vers.Count; v++)
                    {
                        if (!(vers[v] is Dictionary<string, object> vd)) continue;
                        List<string> vPlats = GetStrList(vd, "platforms");
                        if (isAndroid && vPlats.Count > 0 && !ContainsIgnoreCase(vPlats, "ANDROID_CN")) continue;
                        string vDl = GetStr(vd, "downloadUrl");
                        if (!string.IsNullOrEmpty(vDl)) dlUrl = vDl;
                        string vSha = GetStr(vd, "sha256");
                        if (XingShuPluginMetadata.IsValidSha256(vSha)) sha = vSha;
                        long vSz = GetLong(vd, "sizeBytes");
                        if (vSz > 0) sz = vSz;
                        break;
                    }
                }

                if (string.IsNullOrEmpty(dlUrl))
                    dlUrl = "/api/workshop/mods/" + Uri.EscapeDataString(id) + "/download";

                result.Add(new XingShuWorkshopPluginItem
                {
                    Id = id,
                    Slug = GetStr(d, "slug"),
                    Name = GetStr(d, "name"),
                    Author = GetStr(d, "author"),
                    Version = GetStr(d, "version"),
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

        private static void CopyFileAtomically(string rootDir, string src, string dst, string backup = null)
        {
            XingShuPluginMetadata.RejectEscapingOrSymlink(rootDir, dst);
            string parent = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            string tmp = dst + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(src, tmp, overwrite: true);
                if (File.Exists(dst))
                {
                    if (!string.IsNullOrEmpty(backup))
                    {
                        XingShuPluginMetadata.RejectEscapingOrSymlink(rootDir, backup);
                        File.Replace(tmp, dst, backup);
                    }
                    else
                    {
                        File.Replace(tmp, dst, null);
                    }
                }
                else
                {
                    File.Move(tmp, dst);
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        private static void PruneOldHotpatches(string targetDir, string activeRel, string previousRel)
        {
            string hotDir = Path.Combine(targetDir, "hotpatches");
            if (!Directory.Exists(hotDir)) return;
            try
            {
                XingShuPluginMetadata.RejectEscapingOrSymlink(targetDir, hotDir);
                var protectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(activeRel))
                    protectedSet.Add(Path.GetFullPath(Path.Combine(targetDir, activeRel.Replace('/', Path.DirectorySeparatorChar))));
                if (!string.IsNullOrEmpty(previousRel) && XingShuPluginMetadata.IsSafeRelativePath(previousRel.Replace('\\', '/')))
                    protectedSet.Add(Path.GetFullPath(Path.Combine(targetDir, previousRel.Replace('/', Path.DirectorySeparatorChar))));

                string[] files = Directory.GetFiles(hotDir, "*.dll");
                var list = new List<string>(files);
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
            try { return Convert.ToInt64(v); } catch { return 0; }
        }

        private static List<string> GetStrList(Dictionary<string, object> d, string key)
        {
            var list = new List<string>();
            if (d.TryGetValue(key, out object v) && v is List<object> raw)
            {
                for (int i = 0; i < raw.Count; i++)
                {
                    string s = Convert.ToString(raw[i]);
                    if (!string.IsNullOrEmpty(s)) list.Add(s);
                }
            }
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
