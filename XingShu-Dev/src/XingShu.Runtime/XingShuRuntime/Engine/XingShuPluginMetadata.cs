using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Sidecar manifest / receipt metadata for an external plugin folder.
    /// Supports both explicit <c>plugin.json</c> / <c>mod.json</c> (pointing to versioned DLLs for
    /// zero-restart atomic hot-swap) and launcher-generated <c>.xingshu-plugin-meta.json</c>.
    /// </summary>
    public sealed class XingShuPluginSidecar
    {
        public string Id = string.Empty;
        public string WorkshopModId = string.Empty;
        public string Name = string.Empty;
        public string Version = string.Empty;
        public string File = string.Empty;
        public string Assembly = string.Empty;
        public string Sha256 = string.Empty;
        public string PreviousFile = string.Empty;
        public List<string> InstalledFiles = new List<string>();
        public readonly Dictionary<string, string> InstalledHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Pure-managed PE/.NET CLR metadata reader, SHA-256 helper, semantic version comparator,
    /// path/symlink sanitizer, and atomic sidecar manifest I/O for <see cref="XingShuPluginEngine"/>.
    /// Zero external dependencies and 100% compatible with Windows and Android HybridCLR AOT.
    /// </summary>
    public static class XingShuPluginMetadata
    {
        public const string PluginManifestFileName = "plugin.json";
        public const string AltModManifestFileName = "mod.json";
        public const string SidecarMetaFileName = ".xingshu-plugin-meta.json";

        private static readonly string[] ForbiddenExtensions =
        {
            ".exe", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".msi",
            ".sh", ".so", ".dex", ".apk", ".jar", ".module",
        };

        private static readonly string[] ReservedSystemDllPrefixes =
        {
            "XingShu.Runtime",
            "XingShu.live2d",
            "XingShu.spine",
            "XingShu.dynamic",
            "AstralParty.",
            "Assembly-CSharp",
            "UnityEngine",
            "Unity.",
            "System.",
            "mscorlib.",
            "FairyGUI",
            "Google.",
            "Newtonsoft.",
            "HybridCLR",
            "DOTween",
            "UniTask",
            "EasySave3",
            "spine-",
            "Cinemachine",
            "0Harmony",
            "BepInEx",
            "MelonLoader",
        };

        private static readonly string[] ReservedSystemDllExactStems =
        {
            "System",
            "mscorlib",
        };

        public static bool IsReservedSystemDll(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return true;
            string trimmed = fileName.Trim();
            if (trimmed.Length == 0) return true;
            string stem = trimmed.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? trimmed.Substring(0, trimmed.Length - 4)
                : trimmed;
            for (int i = 0; i < ReservedSystemDllExactStems.Length; i++)
            {
                if (string.Equals(stem, ReservedSystemDllExactStems[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            for (int i = 0; i < ReservedSystemDllPrefixes.Length; i++)
            {
                if (trimmed.StartsWith(ReservedSystemDllPrefixes[i], StringComparison.OrdinalIgnoreCase)
                    || stem.StartsWith(ReservedSystemDllPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static string ComputeSha256Hex(byte[] bytes)
        {
            if (bytes == null) return string.Empty;
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        public static bool IsValidSha256(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 64) return false;
            for (int i = 0; i < hex.Length; i++)
            {
                char c = hex[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        public static bool HasPeMzHeader(byte[] bytes)
        {
            return bytes != null && bytes.Length >= 128 && bytes[0] == 0x4D && bytes[1] == 0x5A;
        }

        public static bool IsForbiddenExtension(string path)
        {
            if (string.IsNullOrEmpty(path)) return true;
            for (int i = 0; i < ForbiddenExtensions.Length; i++)
            {
                if (path.EndsWith(ForbiddenExtensions[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static bool IsSafeRelativePath(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return false;
            if (relativePath[0] == '/' || relativePath.IndexOf('\\') >= 0) return false;
            if (relativePath.IndexOfAny(new[] { ':', '<', '>', '|', '?', '*', '"' }) >= 0) return false;
            for (int i = 0; i < relativePath.Length; i++)
            {
                if (char.IsControl(relativePath[i])) return false;
            }

            string[] parts = relativePath.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length == 0 || part == "." || part == "..") return false;
                if (part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal)) return false;
                string stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
                if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || stem == "CONIN$" || stem == "CONOUT$") return false;
                if (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                    && "0123456789¹²³".IndexOf(stem[3]) >= 0)
                {
                    return false;
                }
            }
            return true;
        }

        public static void RejectEscapingOrSymlink(string rootDir, string candidatePath)
        {
            string fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string rootPrefix = fullRoot + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(candidatePath);

            if (!string.Equals(fullPath, fullRoot, StringComparison.OrdinalIgnoreCase)
                && !fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("插件路径越出安全根目录: " + candidatePath);
            }

            CheckNoReparsePoint(fullRoot);
            int idx = rootPrefix.Length;
            while (idx < fullPath.Length)
            {
                int sep = fullPath.IndexOf(Path.DirectorySeparatorChar, idx);
                if (sep < 0) sep = fullPath.Length;
                if (!CheckNoReparsePoint(fullPath.Substring(0, sep)))
                    break;
                idx = sep + 1;
            }
        }

        private static bool CheckNoReparsePoint(string path)
        {
            try
            {
                FileAttributes attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("插件目录禁止使用符号链接或目录联接: " + path);
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        /// <summary>
        /// Reads the managed .NET Assembly simple name directly from PE/CLI metadata bytes
        /// BEFORE calling <c>Assembly.Load(byte[])</c>, preventing accidental AssemblyName collisions
        /// inside HybridCLR.
        /// </summary>
        public static string TryReadPeAssemblySimpleName(byte[] pe)
        {
            try
            {
                if (!HasPeMzHeader(pe)) return null;
                int peOffset = ReadI32(pe, 0x3C);
                if (peOffset <= 0 || peOffset + 24 >= pe.Length) return null;
                if (ReadU32(pe, peOffset) != 0x00004550u) return null; // "PE\0\0"

                int numSections = ReadU16(pe, peOffset + 6);
                int optHeaderSize = ReadU16(pe, peOffset + 20);
                int optOffset = peOffset + 24;
                if (optOffset + optHeaderSize > pe.Length) return null;

                int magic = ReadU16(pe, optOffset);
                int ddOffset;
                if (magic == 0x10B) ddOffset = optOffset + 96;      // PE32
                else if (magic == 0x20B) ddOffset = optOffset + 112; // PE32+
                else return null;

                // CLI Header is Data Directory #14 (offset 14 * 8 = 112)
                int cliDirOff = ddOffset + 14 * 8;
                if (cliDirOff + 8 > optOffset + optHeaderSize) return null;
                uint cliRva = ReadU32(pe, cliDirOff);
                uint cliSize = ReadU32(pe, cliDirOff + 4);
                if (cliRva == 0 || cliSize < 16) return null;

                int secTableOff = optOffset + optHeaderSize;
                int cliOff = RvaToFileOffset(pe, secTableOff, numSections, cliRva);
                if (cliOff < 0 || cliOff + 16 > pe.Length) return null;

                uint metaRva = ReadU32(pe, cliOff + 8);
                uint metaSize = ReadU32(pe, cliOff + 12);
                if (metaRva == 0 || metaSize < 32) return null;

                int metaOff = RvaToFileOffset(pe, secTableOff, numSections, metaRva);
                if (metaOff < 0 || metaOff + 16 > pe.Length) return null;
                if (ReadU32(pe, metaOff) != 0x424A5342u) return null; // "BSJB"

                int verLen = ReadI32(pe, metaOff + 12);
                int flagsOff = metaOff + 16 + verLen;
                if (flagsOff + 4 > pe.Length) return null;
                int streamCount = ReadU16(pe, flagsOff + 2);
                int shOff = flagsOff + 4;

                int tablesOff = -1, tablesSize = 0;
                int stringsOff = -1, stringsSize = 0;

                for (int i = 0; i < streamCount; i++)
                {
                    if (shOff + 8 >= pe.Length) return null;
                    int sRel = ReadI32(pe, shOff);
                    int sSize = ReadI32(pe, shOff + 4);
                    int nameStart = shOff + 8;
                    int nameEnd = nameStart;
                    while (nameEnd < pe.Length && pe[nameEnd] != 0) nameEnd++;
                    string sName = Encoding.ASCII.GetString(pe, nameStart, nameEnd - nameStart);
                    int aligned = ((nameEnd - nameStart + 1) + 3) & ~3;
                    shOff = nameStart + aligned;

                    if (sName == "#~" || sName == "#-")
                    {
                        tablesOff = metaOff + sRel;
                        tablesSize = sSize;
                    }
                    else if (sName == "#Strings")
                    {
                        stringsOff = metaOff + sRel;
                        stringsSize = sSize;
                    }
                }

                if (tablesOff < 0 || stringsOff < 0 || tablesOff + 24 > pe.Length) return null;

                byte heapSizes = pe[tablesOff + 6];
                int strIdxSize = (heapSizes & 0x01) != 0 ? 4 : 2;
                int guidIdxSize = (heapSizes & 0x02) != 0 ? 4 : 2;
                int blobIdxSize = (heapSizes & 0x04) != 0 ? 4 : 2;

                ulong validMask = ReadU64(pe, tablesOff + 8);
                if ((validMask & (1UL << 0x20)) == 0) return null; // Assembly table (0x20) absent

                int[] rowCounts = new int[64];
                int cur = tablesOff + 24;
                for (int tid = 0; tid < 64; tid++)
                {
                    if ((validMask & (1UL << tid)) != 0)
                    {
                        if (cur + 4 > tablesOff + tablesSize) return null;
                        rowCounts[tid] = ReadI32(pe, cur);
                        cur += 4;
                    }
                }

                if (rowCounts[0x20] <= 0) return null;

                // Advance across tables 0x00 .. 0x1F to land squarely on Assembly table (0x20)
                for (int tid = 0; tid < 0x20; tid++)
                {
                    int rows = rowCounts[tid];
                    if (rows == 0) continue;
                    int rowSize = ComputeMetadataRowSize(tid, rowCounts, strIdxSize, guidIdxSize, blobIdxSize);
                    if (rowSize <= 0) return null;
                    cur += rows * rowSize;
                    if (cur > tablesOff + tablesSize) return null;
                }

                // Assembly table (0x20) layout:
                // HashAlgId(4) + Major(2)+Minor(2)+Build(2)+Rev(2) + Flags(4) + PublicKey(blobIdxSize) + Name(strIdxSize)
                int nameIdxOff = cur + 16 + blobIdxSize;
                if (nameIdxOff + strIdxSize > pe.Length) return null;
                int strIdx = strIdxSize == 4 ? ReadI32(pe, nameIdxOff) : ReadU16(pe, nameIdxOff);
                if (strIdx < 0 || strIdx >= stringsSize) return null;

                int start = stringsOff + strIdx;
                int end = start;
                int limit = Math.Min(pe.Length, stringsOff + stringsSize);
                while (end < limit && pe[end] != 0) end++;
                if (end <= start) return null;
                return Encoding.UTF8.GetString(pe, start, end - start);
            }
            catch
            {
                return null;
            }
        }

        private static int ComputeMetadataRowSize(int tid, int[] rc, int s, int g, int b)
        {
            Func<int, int> tbl = idx => rc[idx] < 65536 ? 2 : 4;
            Func<int, int[], int> coded = (bits, tables) =>
            {
                int threshold = 1 << (16 - bits);
                for (int i = 0; i < tables.Length; i++)
                {
                    if (rc[tables[i]] >= threshold) return 4;
                }
                return 2;
            };

            switch (tid)
            {
                case 0x00: return 2 + s + g + g + g;                                     // Module
                case 0x01: return coded(2, new[] { 0x00, 0x1A, 0x23, 0x01 }) + s + s;    // TypeRef
                case 0x02: return 4 + s + s + coded(2, new[] { 0x02, 0x01, 0x1B }) + tbl(0x04) + tbl(0x06); // TypeDef
                case 0x03: return tbl(0x04);                                              // FieldPtr
                case 0x04: return 2 + s + b;                                              // Field
                case 0x05: return tbl(0x06);                                              // MethodPtr
                case 0x06: return 4 + 2 + 2 + s + b + tbl(0x08);                          // MethodDef
                case 0x07: return tbl(0x08);                                              // ParamPtr
                case 0x08: return 2 + 2 + s;                                              // Param
                case 0x09: return tbl(0x02) + coded(2, new[] { 0x02, 0x01, 0x1B });       // InterfaceImpl
                case 0x0A: return coded(3, new[] { 0x02, 0x01, 0x1A, 0x06, 0x1B }) + s + b; // MemberRef
                case 0x0B: return 2 + coded(2, new[] { 0x04, 0x08, 0x17 }) + b;           // Constant
                case 0x0C: return coded(5, new[] { 0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0A, 0x00, 0x0E, 0x17, 0x14, 0x11, 0x1A, 0x1B, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2A, 0x2C, 0x2B })
                                + coded(3, new[] { 0x06, 0x0A }) + b;                     // CustomAttribute
                case 0x0D: return coded(1, new[] { 0x04, 0x08 }) + b;                     // FieldMarshal
                case 0x0E: return 2 + coded(2, new[] { 0x02, 0x06, 0x20 }) + b;           // DeclSecurity
                case 0x0F: return 2 + 4 + tbl(0x02);                                      // ClassLayout
                case 0x10: return 4 + tbl(0x04);                                          // FieldLayout
                case 0x11: return b;                                                      // StandAloneSig
                case 0x12: return tbl(0x02) + tbl(0x14);                                  // EventMap
                case 0x13: return tbl(0x14);                                              // EventPtr
                case 0x14: return 2 + s + coded(2, new[] { 0x02, 0x01, 0x1B });           // Event
                case 0x15: return tbl(0x02) + tbl(0x17);                                  // PropertyMap
                case 0x16: return tbl(0x17);                                              // PropertyPtr
                case 0x17: return 2 + s + b;                                              // Property
                case 0x18: return 2 + tbl(0x06) + coded(1, new[] { 0x14, 0x17 });         // MethodSemantics
                case 0x19: return tbl(0x02) + coded(1, new[] { 0x06, 0x0A }) + coded(1, new[] { 0x06, 0x0A }); // MethodImpl
                case 0x1A: return s;                                                      // ModuleRef
                case 0x1B: return b;                                                      // TypeSpec
                case 0x1C: return 2 + coded(1, new[] { 0x04, 0x06 }) + s + tbl(0x1A);     // ImplMap
                case 0x1D: return 4 + tbl(0x04);                                          // FieldRVA
                case 0x1E: return 4 + 4;                                                  // ENCLog
                case 0x1F: return 4;                                                      // ENCMap
                default: return -1;
            }
        }

        private static int RvaToFileOffset(byte[] pe, int secTableOff, int numSections, uint rva)
        {
            for (int i = 0; i < numSections; i++)
            {
                int off = secTableOff + i * 40;
                if (off + 40 > pe.Length) return -1;
                uint vSize = ReadU32(pe, off + 8);
                uint vAddr = ReadU32(pe, off + 12);
                uint rawSize = ReadU32(pe, off + 16);
                uint rawPtr = ReadU32(pe, off + 20);
                uint span = vSize > rawSize ? vSize : rawSize;
                if (rva >= vAddr && rva < vAddr + span)
                {
                    return (int)(rawPtr + (rva - vAddr));
                }
            }
            return -1;
        }

        public static XingShuPluginSidecar TryReadSidecar(string directory)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return null;

            XingShuPluginSidecar result = null;
            string[] candidates =
            {
                Path.Combine(directory, PluginManifestFileName),
                Path.Combine(directory, AltModManifestFileName),
                Path.Combine(directory, SidecarMetaFileName),
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string path = candidates[i];
                if (!File.Exists(path)) continue;
                try
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    object parsed = ParseJson(json);
                    if (!(parsed is Dictionary<string, object> dict)) continue;

                    if (result == null) result = new XingShuPluginSidecar();
                    MergeField(dict, "id", ref result.Id);
                    MergeField(dict, "name", ref result.Name);
                    MergeField(dict, "version", ref result.Version);
                    MergeField(dict, "file", ref result.File);
                    MergeField(dict, "activeDll", ref result.File);
                    MergeField(dict, "assembly", ref result.Assembly);
                    MergeField(dict, "sha256", ref result.Sha256);
                    MergeField(dict, "previousFile", ref result.PreviousFile);

                    // Ownership and cleanup data are written by the installer, never by plugin.json.
                    if (Path.GetFileName(path) != SidecarMetaFileName) continue;
                    MergeField(dict, "workshopModId", ref result.WorkshopModId);
                    if (dict.TryGetValue("installedHashes", out object hashes) && hashes is Dictionary<string, object> values)
                    {
                        foreach (var entry in values)
                            if (entry.Value is string hash && IsValidSha256(hash)) result.InstalledHashes[entry.Key] = hash;
                    }
                    if (result.InstalledFiles.Count == 0 && dict.TryGetValue("installedFiles", out object filesObj) && filesObj is List<object> list)
                    {
                        for (int j = 0; j < list.Count; j++)
                        {
                            string s = Convert.ToString(list[j]);
                            if (!string.IsNullOrEmpty(s)) result.InstalledFiles.Add(s);
                        }
                    }
                }
                catch { }
            }
            return result;
        }

        public static void WriteSidecarAtomically(string rootDir, string filePath, XingShuPluginSidecar sidecar, string backupPath = null)
        {
            if (sidecar == null || string.IsNullOrEmpty(filePath)) return;
            RejectEscapingOrSymlink(rootDir, filePath);
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var map = new Dictionary<string, object>
            {
                ["id"] = sidecar.Id ?? string.Empty,
                ["workshopModId"] = sidecar.WorkshopModId ?? string.Empty,
                ["name"] = sidecar.Name ?? string.Empty,
                ["version"] = sidecar.Version ?? string.Empty,
                ["file"] = sidecar.File ?? string.Empty,
                ["assembly"] = sidecar.Assembly ?? string.Empty,
                ["sha256"] = sidecar.Sha256 ?? string.Empty,
                ["previousFile"] = sidecar.PreviousFile ?? string.Empty,
                ["installedFiles"] = sidecar.InstalledFiles ?? new List<string>(),
            };
            var hashes = new Dictionary<string, object>();
            foreach (var pair in sidecar.InstalledHashes) hashes[pair.Key] = pair.Value;
            map["installedHashes"] = hashes;
            string json = SerializeJson(map);
            string tmp = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                if (File.Exists(filePath))
                {
                    if (!string.IsNullOrEmpty(backupPath))
                    {
                        RejectEscapingOrSymlink(rootDir, backupPath);
                        File.Replace(tmp, filePath, backupPath);
                    }
                    else
                    {
                        File.Replace(tmp, filePath, null);
                    }
                }
                else
                {
                    File.Move(tmp, filePath);
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        /// <summary>
        /// Compares two semantic version strings (e.g. "1.0.0" vs "1.0.1", "v1.2.0-beta.1").
        /// Returns &lt; 0 if left &lt; right, 0 if equal, &gt; 0 if left &gt; right.
        /// </summary>
        public static int CompareVersions(string left, string right)
        {
            SplitVersion(left, out int[] lCore, out string lPre);
            SplitVersion(right, out int[] rCore, out string rPre);

            int maxLen = Math.Max(lCore.Length, rCore.Length);
            for (int i = 0; i < maxLen; i++)
            {
                int lv = i < lCore.Length ? lCore[i] : 0;
                int rv = i < rCore.Length ? rCore[i] : 0;
                if (lv != rv) return lv.CompareTo(rv);
            }

            if (string.Equals(lPre, rPre, StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.IsNullOrEmpty(lPre)) return 1;
            if (string.IsNullOrEmpty(rPre)) return -1;
            return string.Compare(lPre, rPre, StringComparison.OrdinalIgnoreCase);
        }

        private static void SplitVersion(string raw, out int[] core, out string pre)
        {
            pre = string.Empty;
            if (string.IsNullOrEmpty(raw))
            {
                core = new[] { 0, 0, 0 };
                return;
            }
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int plus = s.IndexOf('+');
            if (plus >= 0) s = s.Substring(0, plus);
            int dash = s.IndexOf('-');
            if (dash >= 0)
            {
                pre = s.Substring(dash + 1);
                s = s.Substring(0, dash);
            }

            string[] parts = s.Split('.');
            core = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                int.TryParse(parts[i], out core[i]);
            }
        }

        private static void MergeField(Dictionary<string, object> dict, string key, ref string target)
        {
            if (!string.IsNullOrEmpty(target)) return;
            if (dict.TryGetValue(key, out object val) && val != null)
            {
                string s = Convert.ToString(val);
                if (!string.IsNullOrEmpty(s)) target = s.Trim();
            }
        }

        private static int ReadU16(byte[] b, int o) => b[o] | (b[o + 1] << 8);
        private static int ReadI32(byte[] b, int o) => b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
        private static uint ReadU32(byte[] b, int o) => (uint)ReadI32(b, o);
        private static ulong ReadU64(byte[] b, int o) => ReadU32(b, o) | ((ulong)ReadU32(b, o + 4) << 32);

        // ---- Self-contained minimal JSON reader/writer (zero external dependencies) ----

        public static object ParseJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int idx = 0;
            try
            {
                object result = ParseJsonValue(json, ref idx, 0);
                SkipWs(json, ref idx);
                return idx == json.Length ? result : null;
            }
            catch (FormatException) { return null; }
        }

        private static object ParseJsonValue(string s, ref int i, int depth)
        {
            SkipWs(s, ref i);
            if (i >= s.Length || depth > 64) throw new FormatException();
            char c = s[i];
            if (c == '{' || c == '[')
            {
                bool obj = c == '{';
                var dict = obj ? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) : null;
                var list = obj ? null : new List<object>();
                char end = obj ? '}' : ']';
                i++;
                SkipWs(s, ref i);
                if (i < s.Length && s[i] != end)
                {
                    while (true)
                    {
                        if (obj)
                        {
                            string key = ParseJsonString(s, ref i);
                            SkipWs(s, ref i);
                            if (key == null || dict.ContainsKey(key) || i >= s.Length || s[i++] != ':')
                                throw new FormatException();
                            dict.Add(key, ParseJsonValue(s, ref i, depth + 1));
                        }
                        else list.Add(ParseJsonValue(s, ref i, depth + 1));
                        SkipWs(s, ref i);
                        if (i >= s.Length || s[i] != ',') break;
                        i++;
                        SkipWs(s, ref i);
                    }
                }
                if (i >= s.Length || s[i++] != end) throw new FormatException();
                return obj ? (object)dict : list;
            }
            if (c == '"') return ParseJsonString(s, ref i);
            if (c == 't' && i + 4 <= s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
            if (c == 'f' && i + 5 <= s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
            if (c == 'n' && i + 4 <= s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
            if (c == '-' || (c >= '0' && c <= '9')) return ParseJsonNumber(s, ref i);
            throw new FormatException();
        }

        private static string ParseJsonString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') return null;
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c < ' ') throw new FormatException();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': case '\\': case '/': sb.Append(e); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 <= s.Length && int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        else throw new FormatException();
                        break;
                    default: throw new FormatException();
                }
            }
            throw new FormatException();
        }

        private static object ParseJsonNumber(string s, ref int i)
        {
            int start = i;
            bool isFloat = false;
            if (s[i] == '-') i++;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-'))
            {
                if (s[i] == '.' || s[i] == 'e' || s[i] == 'E') isFloat = true;
                i++;
            }
            string raw = s.Substring(start, i - start);
            if (!isFloat && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)) return l;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d;
            throw new FormatException();
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '\ufeff')) i++;
        }

        public static string SerializeJson(object obj)
        {
            var sb = new StringBuilder(256);
            WriteJsonValue(obj, sb);
            return sb.ToString();
        }

        private static void WriteJsonValue(object val, StringBuilder sb)
        {
            if (val == null) { sb.Append("null"); return; }
            if (val is string s) { WriteJsonString(s, sb); return; }
            if (val is bool b) { sb.Append(b ? "true" : "false"); return; }
            if (val is int || val is long) { sb.Append(Convert.ToString(val, CultureInfo.InvariantCulture)); return; }
            if (val is IDictionary<string, object> dict)
            {
                sb.Append('{');
                bool first = true;
                foreach (var kv in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteJsonString(kv.Key, sb);
                    sb.Append(':');
                    WriteJsonValue(kv.Value, sb);
                }
                sb.Append('}');
                return;
            }
            if (val is IList<string> slist)
            {
                sb.Append('[');
                for (int i = 0; i < slist.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteJsonString(slist[i], sb);
                }
                sb.Append(']');
                return;
            }
            WriteJsonString(Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty, sb);
        }

        private static void WriteJsonString(string s, StringBuilder sb)
        {
            sb.Append('"');
            if (s != null)
            {
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                            else sb.Append(c);
                            break;
                    }
                }
            }
            sb.Append('"');
        }
    }
}
