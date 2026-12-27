using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace XingShuRuntime.Engine
{
    public enum AndroidCoreUpdateState
    {
        Unknown = 0,
        UpToDate = 1,
        UpdateAvailable = 2,
        PendingRestart = 3,
        IncompatibleGameVersion = 4,
        UnknownBundleConflict = 5,
        MissingLocalFiles = 6,
    }

    public sealed class AndroidOfficialModuleSpec
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        public string Description = string.Empty;
        public string Group = string.Empty;
    }

    public sealed class AndroidCoreManifest
    {
        public int FormatVersion;
        public string RuntimeVersion = string.Empty;
        public string GameVersion = string.Empty;
        public string ResourceVersion = string.Empty;
        public string CatalogRelativePath = string.Empty;
        public string CatalogSha256 = string.Empty;
        public string BundleRelativePath = string.Empty;
        public string PatchSha256 = string.Empty;
        public string VanillaSha256 = string.Empty;
        public string CandidateUrl = string.Empty;
        public long CandidateSize;
        public readonly List<string> PreviousHashes = new List<string>();
        public readonly List<AndroidOfficialModuleSpec> OfficialModules = new List<AndroidOfficialModuleSpec>();
    }

    public sealed class AndroidCoreEvaluation
    {
        public AndroidCoreUpdateState State;
        public string LocalCatalogSha256 = string.Empty;
        public string LocalBundleSha256 = string.Empty;
        public string TargetBundlePath = string.Empty;
        public string Summary = string.Empty;
    }

    /// <summary>
    /// Pure-C# (zero UnityEngine dependency) Android in-game core hot-updater engine:
    /// strict official manifest validation, numeric preview version ordering, local catalog/bundle
    /// integrity checks, UnityFS header verification, transactional backup + unlink-and-rename swap
    /// with automatic rollback, and official <c>.module</c> toggle I/O.
    /// </summary>
    public static class AndroidCoreHotUpdaterCore
    {
        public const string OfficialHost = "astralparty-xingshu.lanxichaxu.cn";
        public const string FallbackHost = "124.221.176.134";
        public const string RuntimePathPrefix = "/xingshu-hub/assets/launcher-runtime/";
        public const string OfficialManifestUrl = "https://" + OfficialHost + RuntimePathPrefix + "android-core-manifest.json";
        public const string FallbackManifestUrl = "https://" + FallbackHost + RuntimePathPrefix + "android-core-manifest.json";
        public const long MinPayloadBytes = 1024L;
        public const long MaxPayloadBytes = 128L * 1024L * 1024L;

        private static readonly byte[] UnityFsMagic = { 0x55, 0x6E, 0x69, 0x74, 0x79, 0x46, 0x53, 0x00 }; // "UnityFS\0"

        public static bool IsSafeVersionToken(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                    || c == '.' || c == '-' || c == '_';
                if (!ok) return false;
            }
            return true;
        }

        public static bool IsSafeModuleId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length < 2 || id.Length > 48) return false;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        public static bool IsValidBundleRelativePath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath) || !XingShuPluginMetadata.IsSafeRelativePath(relPath)) return false;
            const string prefix = "com.unity.addressables/AssetBundles/";
            if (!relPath.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string rest = relPath.Substring(prefix.Length);
            string[] parts = rest.Split('/');
            if (parts.Length != 3 || parts[2] != "__data") return false;
            return IsHexOfLength(parts[0], 32) && IsHexOfLength(parts[1], 32);
        }

        public static bool TryExtractBundleId(string bundleRelativePath, out string bundleId)
        {
            bundleId = string.Empty;
            if (!IsValidBundleRelativePath(bundleRelativePath)) return false;
            const string prefix = "com.unity.addressables/AssetBundles/";
            string[] parts = bundleRelativePath.Substring(prefix.Length).Split('/');
            if (parts.Length != 3) return false;
            bundleId = parts[1].ToLowerInvariant();
            return true;
        }

        /// <summary>
        /// Streaming low-memory check verifying whether a local <c>catalog_*.json</c> still references
        /// the exact managed runtime bundle hash (<c>/{bundleId}.bundle</c> or <c>\{bundleId}.bundle</c>).
        /// Allows safe in-game hot-updates across non-code asset/banner hotfixes while still blocking
        /// genuine game code updates that rotate the managed runtime bundle ID.
        /// </summary>
        public static bool CatalogReferencesBundle(string catalogPath, string bundleId)
        {
            const long maxCatalogBytes = 32L * 1024L * 1024L;
            if (string.IsNullOrEmpty(catalogPath) || !IsHexOfLength(bundleId, 32) || !File.Exists(catalogPath))
            {
                return false;
            }
            try
            {
                long len = new FileInfo(catalogPath).Length;
                if (len <= 0L || len > maxCatalogBytes) return false;

                string lowerId = bundleId.ToLowerInvariant();
                byte[] needleSlash = Encoding.ASCII.GetBytes("/" + lowerId + ".bundle");
                byte[] needleBackslash = Encoding.ASCII.GetBytes("\\" + lowerId + ".bundle");
                int needleLen = needleSlash.Length;
                int overlap = needleLen - 1;
                byte[] buffer = new byte[65536 + overlap];
                int carry = 0;

                using (var fs = new FileStream(catalogPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                {
                    while (true)
                    {
                        int read = fs.Read(buffer, carry, 65536);
                        if (read <= 0) break;
                        int total = carry + read;

                        if (ContainsAsciiNeedleLower(buffer, total, needleSlash)
                            || ContainsAsciiNeedleLower(buffer, total, needleBackslash))
                        {
                            return true;
                        }

                        if (total >= overlap)
                        {
                            Buffer.BlockCopy(buffer, total - overlap, buffer, 0, overlap);
                            carry = overlap;
                        }
                        else
                        {
                            carry = total;
                        }
                    }
                }
            }
            catch
            {
                return false;
            }
            return false;
        }

        private static bool ContainsAsciiNeedleLower(byte[] haystack, int length, byte[] lowerNeedle)
        {
            int nLen = lowerNeedle.Length;
            if (length < nLen) return false;
            byte first = lowerNeedle[0];
            int limit = length - nLen;
            for (int i = 0; i <= limit; i++)
            {
                byte b0 = haystack[i];
                if (b0 != first) continue;
                int j = 1;
                for (; j < nLen; j++)
                {
                    byte hb = haystack[i + j];
                    if (hb >= (byte)'A' && hb <= (byte)'Z') hb = (byte)(hb + 32);
                    if (hb != lowerNeedle[j]) break;
                }
                if (j == nLen) return true;
            }
            return false;
        }

        public static bool IsValidCatalogRelativePath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath) || !XingShuPluginMetadata.IsSafeRelativePath(relPath)) return false;
            if (!relPath.StartsWith("com.unity.addressables/catalog_", StringComparison.Ordinal)) return false;
            if (!relPath.EndsWith(".json", StringComparison.Ordinal)) return false;
            return relPath.IndexOf('/', "com.unity.addressables/".Length) < 0;
        }

        public static bool IsAllowedOfficialRuntimeUrl(string url)
        {
            if (string.IsNullOrEmpty(url) || url.Length > 256) return false;
            const string expectedPrefix = "https://" + OfficialHost + RuntimePathPrefix;
            if (!url.StartsWith(expectedPrefix, StringComparison.Ordinal)) return false;
            string tail = url.Substring(expectedPrefix.Length);
            if (string.IsNullOrEmpty(tail) || tail.IndexOf("..", StringComparison.Ordinal) >= 0
                || tail.IndexOf("//", StringComparison.Ordinal) >= 0
                || tail.IndexOf('?') >= 0 || tail.IndexOf('#') >= 0 || tail.IndexOf('\\') >= 0)
            {
                return false;
            }
            for (int i = 0; i < tail.Length; i++)
            {
                char c = tail[i];
                if (c <= 0x20 || c >= 0x7F) return false;
            }
            return tail.EndsWith("/candidate.__data", StringComparison.Ordinal);
        }

        public static string BuildFallbackCandidateUrl(string officialCandidateUrl)
        {
            if (!IsAllowedOfficialRuntimeUrl(officialCandidateUrl)) return string.Empty;
            const string officialPrefix = "https://" + OfficialHost;
            return "https://" + FallbackHost + officialCandidateUrl.Substring(officialPrefix.Length);
        }

        public static string ShortVersionLabel(string runtimeVersion)
        {
            if (string.IsNullOrEmpty(runtimeVersion)) return string.Empty;
            int idx = runtimeVersion.LastIndexOf("preview", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) return "p" + runtimeVersion.Substring(idx + 7);
            int rIdx = runtimeVersion.LastIndexOf("-r", StringComparison.OrdinalIgnoreCase);
            if (rIdx >= 0 && rIdx + 1 < runtimeVersion.Length) return runtimeVersion.Substring(rIdx + 1);
            return runtimeVersion;
        }

        /// <summary>
        /// Compares two Android runtime versions numerically (e.g. <c>1.0.0-android-preview8.98</c> vs
        /// <c>1.0.0-android-preview8.100</c> returns -1).
        /// </summary>
        public static int CompareRuntimeVersions(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return 0;
            bool pa = TryExtractPreviewNumbers(a, out int aMaj, out int aMin);
            bool pb = TryExtractPreviewNumbers(b, out int bMaj, out int bMin);
            if (pa && pb)
            {
                int cmp = aMaj.CompareTo(bMaj);
                return cmp != 0 ? cmp : aMin.CompareTo(bMin);
            }
            return XingShuPluginMetadata.CompareVersions(a, b);
        }

        private static bool TryExtractPreviewNumbers(string version, out int major, out int minor)
        {
            major = 0;
            minor = 0;
            if (string.IsNullOrEmpty(version)) return false;
            int idx = version.LastIndexOf("preview", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return false;
            string tail = version.Substring(idx + 7);
            int dot = tail.IndexOf('.');
            if (dot <= 0 || dot >= tail.Length - 1) return false;
            return int.TryParse(tail.Substring(0, dot), out major)
                && int.TryParse(tail.Substring(dot + 1), out minor);
        }

        public static AndroidCoreManifest ParseManifestJson(string json, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(json))
            {
                error = "远端核心清单内容为空。";
                return null;
            }
            object parsed;
            try
            {
                parsed = XingShuPluginMetadata.ParseJson(json.TrimStart('\uFEFF'));
            }
            catch (Exception ex)
            {
                error = "解析核心清单 JSON 失败：" + ex.Message;
                return null;
            }
            if (!(parsed is Dictionary<string, object> root))
            {
                error = "远端核心清单根结构无效。";
                return null;
            }

            long fmt = ReadLong(root, "formatVersion");
            if (fmt != 1)
            {
                error = "不支持的核心清单格式版本：" + fmt;
                return null;
            }

            string runtimeVersion = ReadStr(root, "runtimeVersion");
            string gameVersion = ReadStr(root, "gameVersion");
            string resourceVersion = ReadStr(root, "resourceVersion");
            string catalogRel = ReadStr(root, "catalogRelativePath");
            string catalogSha = ReadStr(root, "catalogSha256").ToLowerInvariant();
            string bundleRel = ReadStr(root, "bundleRelativePath");
            string patchSha = ReadStr(root, "patchSha256").ToLowerInvariant();
            string vanillaSha = ReadStr(root, "vanillaSha256").ToLowerInvariant();
            string candidateUrl = ReadStr(root, "candidateUrl");
            long candidateSize = ReadLong(root, "candidateSize");

            if (!IsSafeVersionToken(runtimeVersion) || !IsSafeVersionToken(gameVersion))
            {
                error = "核心清单版本号字段非法。";
                return null;
            }
            if (!IsValidCatalogRelativePath(catalogRel))
            {
                error = "核心清单 catalogRelativePath 非法。";
                return null;
            }
            if (!IsValidBundleRelativePath(bundleRel))
            {
                error = "核心清单 bundleRelativePath 非法。";
                return null;
            }
            if (!XingShuPluginMetadata.IsValidSha256(catalogSha)
                || !XingShuPluginMetadata.IsValidSha256(patchSha)
                || !XingShuPluginMetadata.IsValidSha256(vanillaSha))
            {
                error = "核心清单缺少有效的 SHA-256 校验值。";
                return null;
            }
            if (!IsAllowedOfficialRuntimeUrl(candidateUrl))
            {
                error = "核心清单下载地址不在星枢官方受信任路径内。";
                return null;
            }
            if (candidateSize < MinPayloadBytes || candidateSize > MaxPayloadBytes)
            {
                error = "核心清单载荷大小超出安全范围。";
                return null;
            }

            var manifest = new AndroidCoreManifest
            {
                FormatVersion = (int)fmt,
                RuntimeVersion = runtimeVersion,
                GameVersion = gameVersion,
                ResourceVersion = resourceVersion,
                CatalogRelativePath = catalogRel,
                CatalogSha256 = catalogSha,
                BundleRelativePath = bundleRel,
                PatchSha256 = patchSha,
                VanillaSha256 = vanillaSha,
                CandidateUrl = candidateUrl,
                CandidateSize = candidateSize,
            };

            if (root.TryGetValue("previousHashes", out object prevObj) && prevObj is List<object> prevList)
            {
                for (int i = 0; i < prevList.Count; i++)
                {
                    string h = Convert.ToString(prevList[i])?.Trim().ToLowerInvariant();
                    if (XingShuPluginMetadata.IsValidSha256(h)) manifest.PreviousHashes.Add(h);
                }
            }

            if (root.TryGetValue("officialModules", out object modsObj) && modsObj is List<object> modsList)
            {
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < modsList.Count; i++)
                {
                    if (!(modsList[i] is Dictionary<string, object> row)) continue;
                    string id = ReadStr(row, "id").ToLowerInvariant();
                    string name = ReadStr(row, "name");
                    if (!IsSafeModuleId(id) || string.IsNullOrEmpty(name) || !seenIds.Add(id)) continue;
                    manifest.OfficialModules.Add(new AndroidOfficialModuleSpec
                    {
                        Id = id,
                        Name = name,
                        Description = ReadStr(row, "description"),
                        Group = ReadStr(row, "group"),
                    });
                }
            }

            return manifest;
        }

        public static AndroidCoreEvaluation EvaluateLocalState(
            string filesRoot,
            string runningVersion,
            AndroidCoreManifest manifest)
        {
            var eval = new AndroidCoreEvaluation();
            if (string.IsNullOrEmpty(filesRoot) || manifest == null || !Directory.Exists(filesRoot))
            {
                eval.State = AndroidCoreUpdateState.MissingLocalFiles;
                eval.Summary = "未找到游戏数据目录，无法执行局内更新校验。";
                return eval;
            }

            string catalogPath = ResolveContainedPath(filesRoot, manifest.CatalogRelativePath);
            string bundlePath = ResolveLocalBundlePath(filesRoot, manifest);
            eval.TargetBundlePath = bundlePath;

            if (!File.Exists(catalogPath))
            {
                eval.State = AndroidCoreUpdateState.IncompatibleGameVersion;
                eval.Summary = $"当前游戏目录缺少 catalog_{manifest.GameVersion}.json，可能已升级游戏大版本，暂不自动覆盖。";
                return eval;
            }

            eval.LocalCatalogSha256 = ComputeFileSha256Hex(catalogPath);
            bool catalogExactMatch = string.Equals(eval.LocalCatalogSha256, manifest.CatalogSha256, StringComparison.OrdinalIgnoreCase);
            bool catalogCompatible = catalogExactMatch
                || (TryExtractBundleId(manifest.BundleRelativePath, out string expectedBundleId)
                    && CatalogReferencesBundle(catalogPath, expectedBundleId));
            if (!catalogCompatible)
            {
                eval.State = AndroidCoreUpdateState.IncompatibleGameVersion;
                eval.Summary = $"游戏资源清单已变化（核心代码定位已偏离适配基线 res {manifest.ResourceVersion}），已安全暂停热更以防冲突。";
                return eval;
            }

            if (!File.Exists(bundlePath))
            {
                eval.State = AndroidCoreUpdateState.MissingLocalFiles;
                eval.Summary = "未定位到目标核心资源文件，请改用安卓启动器重新安装一次核心。";
                return eval;
            }

            eval.LocalBundleSha256 = ComputeFileSha256Hex(bundlePath);
            int verCmp = CompareRuntimeVersions(runningVersion, manifest.RuntimeVersion);

            if (string.Equals(eval.LocalBundleSha256, manifest.PatchSha256, StringComparison.OrdinalIgnoreCase))
            {
                if (verCmp < 0)
                {
                    eval.State = AndroidCoreUpdateState.PendingRestart;
                    eval.Summary = $"已写入最新核心 {ShortVersionLabel(manifest.RuntimeVersion)}，完全关闭并重启游戏即可生效。";
                }
                else
                {
                    eval.State = AndroidCoreUpdateState.UpToDate;
                    eval.Summary = $"当前已是最新安卓核心 {ShortVersionLabel(runningVersion)}（res {manifest.ResourceVersion}）。";
                }
                return eval;
            }

            bool knownHash = string.Equals(eval.LocalBundleSha256, manifest.VanillaSha256, StringComparison.OrdinalIgnoreCase);
            if (!knownHash)
            {
                for (int i = 0; i < manifest.PreviousHashes.Count; i++)
                {
                    if (string.Equals(eval.LocalBundleSha256, manifest.PreviousHashes[i], StringComparison.OrdinalIgnoreCase))
                    {
                        knownHash = true;
                        break;
                    }
                }
            }

            if (!knownHash)
            {
                eval.State = AndroidCoreUpdateState.UnknownBundleConflict;
                eval.Summary = "检测到当前核心文件指纹不在已知官方历史列表中，为防误覆盖已停止热更。";
                return eval;
            }

            if (verCmp >= 0)
            {
                eval.State = AndroidCoreUpdateState.UpToDate;
                eval.Summary = $"当前运行核心 {ShortVersionLabel(runningVersion)} 已不低于远端 {ShortVersionLabel(manifest.RuntimeVersion)}。";
                return eval;
            }

            eval.State = AndroidCoreUpdateState.UpdateAvailable;
            eval.Summary = $"发现新版安卓核心 {ShortVersionLabel(manifest.RuntimeVersion)}（当前 {ShortVersionLabel(runningVersion)}），支持局内一键热更（免启动器/免权限）。";
            return eval;
        }

        public static bool HasUnityFsHeader(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                byte[] head = new byte[UnityFsMagic.Length];
                using (var fs = File.OpenRead(path))
                {
                    if (fs.Read(head, 0, head.Length) != head.Length) return false;
                }
                for (int i = 0; i < UnityFsMagic.Length; i++)
                {
                    if (head[i] != UnityFsMagic[i]) return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool CommitStagedBundle(
            string filesRoot,
            string runningVersion,
            AndroidCoreManifest manifest,
            string stagedPath,
            out string message)
        {
            message = string.Empty;
            if (string.IsNullOrEmpty(filesRoot) || manifest == null || string.IsNullOrEmpty(stagedPath))
            {
                message = "热更参数无效，已取消写入。";
                return false;
            }

            AndroidCoreEvaluation eval = EvaluateLocalState(filesRoot, runningVersion, manifest);
            if (eval.State == AndroidCoreUpdateState.PendingRestart || eval.State == AndroidCoreUpdateState.UpToDate)
            {
                TryDeleteFile(stagedPath);
                message = eval.Summary;
                return true;
            }
            if (eval.State != AndroidCoreUpdateState.UpdateAvailable)
            {
                TryDeleteFile(stagedPath);
                message = eval.Summary;
                return false;
            }

            if (!File.Exists(stagedPath))
            {
                message = "未找到已下载的暂存核心文件。";
                return false;
            }

            long stagedSize = new FileInfo(stagedPath).Length;
            if (stagedSize != manifest.CandidateSize)
            {
                TryDeleteFile(stagedPath);
                message = $"下载文件大小不匹配（期望 {manifest.CandidateSize} B，实际 {stagedSize} B），已自动清理。";
                return false;
            }

            if (!HasUnityFsHeader(stagedPath))
            {
                TryDeleteFile(stagedPath);
                message = "下载文件不是有效的 UnityFS 资源包，已拒绝写入。";
                return false;
            }

            string stagedSha = ComputeFileSha256Hex(stagedPath);
            if (!string.Equals(stagedSha, manifest.PatchSha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteFile(stagedPath);
                message = "下载核心 SHA-256 校验未通过，已拒绝写入原文件。";
                return false;
            }

            string targetPath = eval.TargetBundlePath;
            string workDir = Path.Combine(Path.GetFullPath(filesRoot), "xingshu", "core-update");
            XingShuPluginMetadata.RejectEscapingOrSymlink(filesRoot, workDir);
            Directory.CreateDirectory(workDir);

            string backupPath = Path.Combine(workDir, "last-known.__data");
            long originalSize = new FileInfo(targetPath).Length;
            try
            {
                File.Copy(targetPath, backupPath, overwrite: true);
                if (!File.Exists(backupPath) || new FileInfo(backupPath).Length != originalSize)
                {
                    throw new IOException("备份原核心文件完整性校验失败。");
                }
                if (string.Equals(eval.LocalBundleSha256, manifest.VanillaSha256, StringComparison.OrdinalIgnoreCase))
                {
                    string vanillaBackup = Path.Combine(workDir, "vanilla.__data");
                    if (!File.Exists(vanillaBackup))
                    {
                        File.Copy(targetPath, vanillaBackup, overwrite: true);
                    }
                }
            }
            catch (Exception ex)
            {
                TryDeleteFile(stagedPath);
                message = "备份当前核心失败，未改动游戏文件：" + ex.Message;
                return false;
            }

            // Inode-safe swap: unlink old path first, then atomic rename on same filesystem.
            try
            {
                if (File.Exists(targetPath)) File.Delete(targetPath);
                File.Move(stagedPath, targetPath);

                string verifySha = ComputeFileSha256Hex(targetPath);
                if (!string.Equals(verifySha, manifest.PatchSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("替换后二次校验 SHA-256 不一致。");
                }
            }
            catch (Exception ex)
            {
                // Auto-rollback from verified backup
                try
                {
                    if (File.Exists(backupPath))
                    {
                        if (File.Exists(targetPath)) File.Delete(targetPath);
                        File.Copy(backupPath, targetPath, overwrite: true);
                    }
                }
                catch { }
                TryDeleteFile(stagedPath);
                message = "写入新核心失败并已自动回滚：" + ex.Message;
                return false;
            }

            // Record lightweight receipt for diagnostics
            try
            {
                string receiptPath = Path.Combine(workDir, "last-hot-update.txt");
                File.WriteAllText(receiptPath,
                    "version=" + manifest.RuntimeVersion + "\n"
                    + "sha256=" + manifest.PatchSha256 + "\n"
                    + "previous=" + runningVersion + "\n",
                    Encoding.UTF8);
            }
            catch { }

            message = $"已成功热更新至 {ShortVersionLabel(manifest.RuntimeVersion)}！请完全关闭并重启游戏生效。";
            return true;
        }

        public static bool SetOfficialModuleEnabled(string pluginsDir, string moduleId, bool enabled, out string message)
        {
            message = string.Empty;
            if (string.IsNullOrEmpty(pluginsDir))
            {
                message = "未定位到官方模块目录。";
                return false;
            }
            string cleanId = (moduleId ?? string.Empty).Trim().ToLowerInvariant();
            if (!IsSafeModuleId(cleanId))
            {
                message = "无效的官方模块标识：" + moduleId;
                return false;
            }

            try
            {
                Directory.CreateDirectory(pluginsDir);
                string markerPath = Path.Combine(pluginsDir, "xingshu.launcher." + cleanId + ".module");
                XingShuPluginMetadata.RejectEscapingOrSymlink(pluginsDir, markerPath);
                if (enabled)
                {
                    File.WriteAllText(markerPath, "xingshu-module-v1:" + cleanId + "\n", new UTF8Encoding(false));
                    message = "已开启模块并准备局内热载：" + cleanId;
                }
                else
                {
                    if (File.Exists(markerPath)) File.Delete(markerPath);
                    message = "已关闭模块（重启游戏后彻底停用）：" + cleanId;
                }
                return true;
            }
            catch (Exception ex)
            {
                message = "写入模块开关失败：" + ex.Message;
                return false;
            }
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return string.Empty;
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static string ResolveLocalBundlePath(string filesRoot, AndroidCoreManifest manifest)
        {
            string primary = ResolveContainedPath(filesRoot, manifest.BundleRelativePath);
            if (File.Exists(primary)) return primary;
            if (!TryExtractBundleId(manifest.BundleRelativePath, out string bundleId)) return primary;

            try
            {
                string abRoot = ResolveContainedPath(filesRoot, "com.unity.addressables/AssetBundles");
                if (!Directory.Exists(abRoot)) return primary;

                string[] bucketDirs = Directory.GetDirectories(abRoot);
                for (int i = 0; i < bucketDirs.Length; i++)
                {
                    string bucketName = Path.GetFileName(bucketDirs[i]);
                    if (string.IsNullOrEmpty(bucketName) || bucketName.Contains("..")) continue;
                    if (!IsHexOfLength(bucketName, 32) && !IsHexOfLength(bucketName, 2)) continue;

                    string candidate = Path.GetFullPath(Path.Combine(bucketDirs[i], bundleId, "__data"));
                    XingShuPluginMetadata.RejectEscapingOrSymlink(filesRoot, candidate);
                    if (File.Exists(candidate)) return candidate;
                }

                string flat = Path.GetFullPath(Path.Combine(abRoot, bundleId, "__data"));
                XingShuPluginMetadata.RejectEscapingOrSymlink(filesRoot, flat);
                if (File.Exists(flat)) return flat;
            }
            catch
            {
            }

            return primary;
        }

        private static string ResolveContainedPath(string rootDir, string relPath)
        {
            string fullRoot = Path.GetFullPath(rootDir);
            string combined = Path.GetFullPath(Path.Combine(fullRoot, relPath.Replace('/', Path.DirectorySeparatorChar)));
            XingShuPluginMetadata.RejectEscapingOrSymlink(fullRoot, combined);
            return combined;
        }

        private static void TryDeleteFile(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
        }

        private static bool IsHexOfLength(string s, int len)
        {
            if (string.IsNullOrEmpty(s) || s.Length != len) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        private static string ReadStr(Dictionary<string, object> dict, string key)
        {
            return dict.TryGetValue(key, out object v) && v != null ? (Convert.ToString(v) ?? string.Empty).Trim() : string.Empty;
        }

        private static long ReadLong(Dictionary<string, object> dict, string key)
        {
            if (!dict.TryGetValue(key, out object v) || v == null) return 0L;
            if (v is long l) return l;
            if (v is int i) return i;
            if (v is double d) return (long)d;
            return long.TryParse(Convert.ToString(v), out long parsed) ? parsed : 0L;
        }
    }
}
