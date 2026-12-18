using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Zero-dependency managed ZIP reader compatible with .NET 4.0 and Android HybridCLR AOT
    /// (requires only <c>System.IO.Compression.DeflateStream</c> in <c>System.dll</c>).
    /// Supports Stored (0) and Deflate (8) entries with strict zip-bomb and path-traversal guards.
    /// </summary>
    public sealed class XingShuZipReader
    {
        public const int MaxArchiveBytes = 64 * 1024 * 1024;
        public const int MaxEntryBytes = 48 * 1024 * 1024;
        public const long MaxTotalUncompressedBytes = 96L * 1024L * 1024L;
        public const int MaxEntryCount = 256;

        public sealed class Entry
        {
            public string Name;
            public int Method;
            public int CompressedSize;
            public int UncompressedSize;
            public int LocalHeaderOffset;
        }

        private readonly byte[] _data;
        private readonly List<Entry> _entries = new List<Entry>();

        public IList<Entry> Entries => _entries;

        public XingShuZipReader(byte[] zipBytes)
        {
            if (zipBytes == null || zipBytes.Length < 22)
                throw new FormatException("ZIP 压缩包无效或过小。");
            if (zipBytes.Length > MaxArchiveBytes)
                throw new FormatException("ZIP 压缩包超过 64 MB 安全限制。");

            _data = zipBytes;
            ParseCentralDirectory();
        }

        public byte[] ReadEntry(Entry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            int pos = entry.LocalHeaderOffset;
            if (pos < 0 || pos + 30 > _data.Length)
                throw new FormatException("ZIP 本地文件头越界。");
            if (ReadU32(_data, pos) != 0x04034B50u)
                throw new FormatException("ZIP 本地文件头签名损坏。");

            int nameLen = ReadU16(_data, pos + 26);
            int extraLen = ReadU16(_data, pos + 28);
            int dataOffset = pos + 30 + nameLen + extraLen;
            if (dataOffset < 0 || entry.CompressedSize < 0 || dataOffset + entry.CompressedSize > _data.Length)
                throw new FormatException("ZIP 条目数据区越界。");

            if (entry.Method == 0)
            {
                if (entry.CompressedSize != entry.UncompressedSize)
                    throw new FormatException("ZIP Stored 条目大小不一致。");
                byte[] copy = new byte[entry.UncompressedSize];
                Buffer.BlockCopy(_data, dataOffset, copy, 0, entry.UncompressedSize);
                return copy;
            }

            if (entry.Method == 8)
            {
                using (var src = new MemoryStream(_data, dataOffset, entry.CompressedSize, writable: false))
                using (var inflate = new DeflateStream(src, CompressionMode.Decompress))
                using (var dst = new MemoryStream(Math.Min(entry.UncompressedSize, 65536)))
                {
                    byte[] buffer = new byte[16384];
                    int total = 0;
                    int read;
                    while ((read = inflate.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += read;
                        if (total > MaxEntryBytes || total > entry.UncompressedSize + 4)
                            throw new FormatException("ZIP 解压体积超出声明大小。");
                        dst.Write(buffer, 0, read);
                    }
                    if (total != entry.UncompressedSize)
                        throw new FormatException("ZIP Deflate 解压字节数不匹配。");
                    return dst.ToArray();
                }
            }

            throw new FormatException("不支持的 ZIP 压缩算法: " + entry.Method);
        }

        private void ParseCentralDirectory()
        {
            int minOffset = Math.Max(0, _data.Length - 65557);
            int eocd = -1;
            for (int i = _data.Length - 22; i >= minOffset; i--)
            {
                if (_data[i] == 0x50 && _data[i + 1] == 0x4B && _data[i + 2] == 0x05 && _data[i + 3] == 0x06)
                {
                    int commentLen = ReadU16(_data, i + 20);
                    if (i + 22 + commentLen == _data.Length)
                    {
                        eocd = i;
                        break;
                    }
                }
            }
            if (eocd < 0)
                throw new FormatException("未找到有效的 ZIP 中央目录结尾标记。");

            int diskNo = ReadU16(_data, eocd + 4);
            int cdDisk = ReadU16(_data, eocd + 6);
            if (diskNo != 0 || cdDisk != 0)
                throw new FormatException("不支持分卷 ZIP 压缩包。");

            int count = ReadU16(_data, eocd + 10);
            long cdSize = ReadU32(_data, eocd + 12);
            long cdOffset = ReadU32(_data, eocd + 16);
            if (count > MaxEntryCount)
                throw new FormatException("ZIP 内文件数量超出上限 (" + MaxEntryCount + ")。");
            if (cdOffset < 0 || cdSize < 0 || cdOffset + cdSize > eocd)
                throw new FormatException("ZIP 中央目录范围无效。");

            int pos = (int)cdOffset;
            int end = (int)(cdOffset + cdSize);
            long totalUncompressed = 0;

            for (int i = 0; i < count; i++)
            {
                if (pos + 46 > end || ReadU32(_data, pos) != 0x02014B50u)
                    throw new FormatException("ZIP 中央目录条目损坏。");

                int flags = ReadU16(_data, pos + 8);
                int method = ReadU16(_data, pos + 10);
                long compSize = ReadU32(_data, pos + 20);
                long uncompSize = ReadU32(_data, pos + 24);
                int nameLen = ReadU16(_data, pos + 28);
                int extraLen = ReadU16(_data, pos + 30);
                int commentLen = ReadU16(_data, pos + 32);
                long localOff = ReadU32(_data, pos + 42);

                int next = pos + 46 + nameLen + extraLen + commentLen;
                if (next > end)
                    throw new FormatException("ZIP 中央目录条目越界。");

                if ((flags & 1) != 0)
                    throw new FormatException("不支持加密 ZIP 压缩包。");

                string rawName = Encoding.UTF8.GetString(_data, pos + 46, nameLen);
                pos = next;

                // Skip directory entries
                if (rawName.EndsWith("/", StringComparison.Ordinal) || rawName.EndsWith("\\", StringComparison.Ordinal))
                    continue;

                if (compSize > MaxArchiveBytes || uncompSize > MaxEntryBytes)
                    throw new FormatException("ZIP 内单文件体积超出安全限制: " + rawName);
                totalUncompressed += uncompSize;
                if (totalUncompressed > MaxTotalUncompressedBytes)
                    throw new FormatException("ZIP 解压总大小超出 96 MB 限制。");

                string normalized = rawName.Replace('\\', '/');
                if (!XingShuPluginMetadata.IsSafeRelativePath(normalized))
                    throw new FormatException("ZIP 包含非法路径条目: " + rawName);

                _entries.Add(new Entry
                {
                    Name = normalized,
                    Method = method,
                    CompressedSize = (int)compSize,
                    UncompressedSize = (int)uncompSize,
                    LocalHeaderOffset = (int)localOff,
                });
            }
        }

        private static int ReadU16(byte[] b, int o)
        {
            return b[o] | (b[o + 1] << 8);
        }

        private static uint ReadU32(byte[] b, int o)
        {
            return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        }
    }
}
