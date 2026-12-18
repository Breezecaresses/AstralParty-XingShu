using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using XingShuRuntime.Engine;

public static class PluginHotReloadTests
{
    private static int _passed;
    private static int _failed;

    private static void Assert(bool cond, string name)
    {
        if (cond) _passed++;
        else
        {
            _failed++;
            Console.WriteLine("FAIL: " + name);
        }
    }

    private static byte[] BuildSyntheticZip(Dictionary<string, byte[]> entries, bool deflate = true)
    {
        using (var ms = new MemoryStream())
        {
            var central = new List<byte[]>();
            foreach (var kv in entries)
            {
                byte[] nameBytes = Encoding.UTF8.GetBytes(kv.Key);
                byte[] raw = kv.Value ?? Array.Empty<byte>();
                byte[] payload = raw;
                ushort method = 0;
                if (deflate && raw.Length > 0)
                {
                    using (var cms = new MemoryStream())
                    {
                        using (var ds = new DeflateStream(cms, CompressionMode.Compress, leaveOpen: true))
                            ds.Write(raw, 0, raw.Length);
                        payload = cms.ToArray();
                        method = 8;
                    }
                }

                uint localOffset = (uint)ms.Position;
                using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
                {
                    bw.Write(0x04034B50u);
                    bw.Write((ushort)20);
                    bw.Write((ushort)0x0800);
                    bw.Write(method);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write(0u);
                    bw.Write((uint)payload.Length);
                    bw.Write((uint)raw.Length);
                    bw.Write((ushort)nameBytes.Length);
                    bw.Write((ushort)0);
                    bw.Write(nameBytes);
                    bw.Write(payload);
                }

                using (var cm = new MemoryStream())
                using (var cw = new BinaryWriter(cm, Encoding.UTF8, leaveOpen: true))
                {
                    cw.Write(0x02014B50u);
                    cw.Write((ushort)20);
                    cw.Write((ushort)20);
                    cw.Write((ushort)0x0800);
                    cw.Write(method);
                    cw.Write((ushort)0);
                    cw.Write((ushort)0);
                    cw.Write(0u);
                    cw.Write((uint)payload.Length);
                    cw.Write((uint)raw.Length);
                    cw.Write((ushort)nameBytes.Length);
                    cw.Write((ushort)0);
                    cw.Write((ushort)0);
                    cw.Write((ushort)0);
                    cw.Write((ushort)0);
                    cw.Write(0u);
                    cw.Write(localOffset);
                    cw.Write(nameBytes);
                    cw.Flush();
                    central.Add(cm.ToArray());
                }
            }

            uint cdOffset = (uint)ms.Position;
            uint cdSize = 0;
            for (int i = 0; i < central.Count; i++)
            {
                ms.Write(central[i], 0, central[i].Length);
                cdSize += (uint)central[i].Length;
            }

            using (var ew = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                ew.Write(0x06054B50u);
                ew.Write((ushort)0);
                ew.Write((ushort)0);
                ew.Write((ushort)central.Count);
                ew.Write((ushort)central.Count);
                ew.Write(cdSize);
                ew.Write(cdOffset);
                ew.Write((ushort)0);
            }
            return ms.ToArray();
        }
    }

    private static byte[] MakeMinimalMzPayload(int size, byte tag)
    {
        byte[] b = new byte[size];
        b[0] = 0x4D; // 'M'
        b[1] = 0x5A; // 'Z'
        b[2] = 0x90;
        b[3] = tag;
        return b;
    }

    public static int Main(string[] args)
    {
        // 1. HybridCLR 4-tier Assembly Load Budget tests
        var budget = new XingShuAssemblyLoadBudget();
        Assert(budget.UsedCount == 0 && budget.MaxCount == 168, "Budget initial stats");
        Assert(!budget.TryReserve("", 1024, out _), "Budget rejects empty identity");
        Assert(!budget.TryReserve("Test.Asm", 0, out _), "Budget rejects zero length");

        // Small DLL (< 1 MB) maps to bucket 3 (safe half capacity = 127)
        int[] emptyBuckets = { 0, 0, 0, 0 };
        Assert(XingShuAssemblyLoadBudget.PredictBucket(100 * 1024, emptyBuckets) == 3, "Small DLL maps to bucket 3");
        Assert(XingShuAssemblyLoadBudget.PredictBucket(2 * 1024 * 1024, emptyBuckets) == 2, "2 MB DLL maps to bucket 2");
        Assert(XingShuAssemblyLoadBudget.PredictBucket(10 * 1024 * 1024, emptyBuckets) == 1, "10 MB DLL maps to bucket 1");

        for (int i = 0; i < 127; i++)
        {
            Assert(budget.TryReserve("Small_" + i, 64 * 1024, out _), "Reserve small slot #" + i);
        }
        Assert(!budget.TryReserve("Small_Overflow", 64 * 1024, out string overflowMsg) && !string.IsNullOrEmpty(overflowMsg), "128th small DLL blocked by safe half watermark");
        // Medium bucket (bucket 2) still has independent headroom!
        Assert(budget.TryReserve("Medium_0", 2 * 1024 * 1024, out _), "Bucket 2 still available when bucket 3 reaches half");

        // 2. Semantic version comparator
        Assert(XingShuPluginMetadata.CompareVersions("1.0.0", "1.0.1") < 0, "1.0.0 < 1.0.1");
        Assert(XingShuPluginMetadata.CompareVersions("v1.2.0", "1.1.9") > 0, "v1.2.0 > 1.1.9");
        Assert(XingShuPluginMetadata.CompareVersions("1.0.0-beta.1", "1.0.0") < 0, "prerelease < release");
        Assert(XingShuPluginMetadata.CompareVersions("1.0.0", "1.0.0") == 0, "equal versions");

        // 3. Path & extension security
        Assert(XingShuPluginMetadata.IsSafeRelativePath("XingShu.LowHpMusic/XingShu.LowHpMusic.dll"), "Safe plugin relative path");
        Assert(!XingShuPluginMetadata.IsSafeRelativePath("../evil.dll"), "Reject parent traversal");
        Assert(!XingShuPluginMetadata.IsSafeRelativePath("/abs/evil.dll"), "Reject leading slash");
        Assert(!XingShuPluginMetadata.IsSafeRelativePath("dir/CON.dll"), "Reject Windows reserved device name");
        Assert(XingShuPluginMetadata.IsForbiddenExtension("payload.exe"), "Reject .exe");
        Assert(XingShuPluginMetadata.IsForbiddenExtension("xingshu.launcher.hand-monitor.module"), "Reject .module");
        Assert(!XingShuPluginMetadata.IsForbiddenExtension("XingShu.LowHpMusic.dll"), "Allow .dll");
        Assert(!XingShuPluginMetadata.IsForbiddenExtension("lowhp_yuai_dj.mp3"), "Allow .mp3");

        // 4. PE/CLI Assembly Simple Name parser on REAL compiled DLLs (passed via args!)
        for (int a = 0; a + 1 < args.Length; a += 2)
        {
            string dllPath = args[a];
            string expectedAsm = args[a + 1];
            if (File.Exists(dllPath))
            {
                byte[] peBytes = File.ReadAllBytes(dllPath);
                string parsedName = XingShuPluginMetadata.TryReadPeAssemblySimpleName(peBytes);
                Assert(string.Equals(parsedName, expectedAsm, StringComparison.Ordinal),
                    "PE metadata AssemblyName for " + Path.GetFileName(dllPath) + " expected=" + expectedAsm + " got=" + parsedName);
            }
        }

        // 5. Real lowhp-music ZIP read in RAM (verifies DeflateStream + PE AssemblyName on real Workshop package!)
        string realZipPath = @"E:\工作流\星引擎插件\XingShu-Server\xingshu_server\workshop_packages\xingshu-lowhp-music-v1.0.zip";
        if (File.Exists(realZipPath))
        {
            byte[] realZipBytes = File.ReadAllBytes(realZipPath);
            var zr = new XingShuZipReader(realZipBytes);
            Assert(zr.Entries.Count >= 3, "Real lowhp-music ZIP has >= 3 entries");
            XingShuZipReader.Entry dllEntry = null;
            for (int i = 0; i < zr.Entries.Count; i++)
            {
                if (zr.Entries[i].Name.EndsWith("XingShu.LowHpMusic.dll", StringComparison.OrdinalIgnoreCase))
                    dllEntry = zr.Entries[i];
            }
            Assert(dllEntry != null, "Real lowhp-music ZIP contains XingShu.LowHpMusic.dll");
            if (dllEntry != null)
            {
                byte[] lowhpDll = zr.ReadEntry(dllEntry);
                Assert(XingShuPluginMetadata.HasPeMzHeader(lowhpDll), "Extracted LowHpMusic.dll has MZ header");
                string asmName = XingShuPluginMetadata.TryReadPeAssemblySimpleName(lowhpDll);
                Assert(asmName == "XingShu.LowHpMusic", "Real LowHpMusic.dll PE AssemblyName == XingShu.LowHpMusic (got: " + asmName + ")");
            }
        }

        // 6. Synthetic ZIP reader (Stored + Deflate) + staged extraction + hotpatch pruning + security rejections
        string tempRoot = Path.Combine(Path.GetTempPath(), "xingshu_hotreload_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            // 6a. Install v1.0.0 with plugin.json -> hotpatches/demo_v1.dll, then upgrade through v1.0.4
            string folderOut = null;
            for (int v = 1; v <= 5; v++)
            {
                byte[] dllV = MakeMinimalMzPayload(256, (byte)v);
                string dllSha = XingShuPluginMetadata.ComputeSha256Hex(dllV);
                string manifestJson = "{\"id\":\"demo.hot\",\"name\":\"Demo Hot\",\"version\":\"1.0." + v
                    + "\",\"file\":\"hotpatches/demo_v" + v + ".dll\",\"assembly\":\"DemoHot.v" + v
                    + "\",\"sha256\":\"" + dllSha + "\"}";
                byte[] zip = BuildSyntheticZip(new Dictionary<string, byte[]>
                {
                    ["DemoHot/plugin.json"] = Encoding.UTF8.GetBytes(manifestJson),
                    ["DemoHot/hotpatches/demo_v" + v + ".dll"] = dllV,
                    ["DemoHot/assets/sound.mp3"] = new byte[] { 1, 2, 3, 4, 5 },
                    ["安装说明.txt"] = Encoding.UTF8.GetBytes("readme"),
                }, deflate: (v % 2 == 1));

                string zipSha = XingShuPluginMetadata.ComputeSha256Hex(zip);
                string activeDll = XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(
                    tempRoot, zip, "xingshu.community.demo-hot", "Demo Hot", "1.0." + v, zipSha, out folderOut);
                Assert(File.Exists(activeDll), "Active DLL exists for v1.0." + v);
                Assert(activeDll.EndsWith("demo_v" + v + ".dll", StringComparison.OrdinalIgnoreCase), "Active DLL points to v" + v);
                Assert(!File.Exists(Path.Combine(folderOut, "安装说明.txt")), "Loose README skipped");
            }

            // After 5 upgrades, hotpatches should be pruned to max 3 while keeping v5 (active) & v4 (previous)!
            string[] keptHotpatches = Directory.GetFiles(Path.Combine(folderOut, "hotpatches"), "*.dll");
            Assert(keptHotpatches.Length == 3, "PruneOldHotpatches keeps exactly 3 DLLs (got " + keptHotpatches.Length + ")");
            Assert(File.Exists(Path.Combine(folderOut, "hotpatches", "demo_v5.dll")), "Active v5 preserved");
            Assert(File.Exists(Path.Combine(folderOut, "hotpatches", "demo_v4.dll")), "Previous rollback v4 preserved");
            Assert(File.Exists(Path.Combine(folderOut, "plugin.previous")), "plugin.previous backup created");

            XingShuPluginSidecar readBack = XingShuPluginMetadata.TryReadSidecar(folderOut);
            Assert(readBack != null && readBack.WorkshopModId == "xingshu.community.demo-hot", "Sidecar workshopModId round-trip");
            Assert(readBack != null && readBack.Version == "1.0.5", "Sidecar version == 1.0.5");

            // 6b. Security rejections
            byte[] badReservedZip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["Bad/XingShu.Runtime.dll"] = MakeMinimalMzPayload(256, 1),
            });
            bool threwReserved = false;
            try { XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(tempRoot, badReservedZip, "bad", "Bad", "1.0.0", "", out _); }
            catch (FormatException) { threwReserved = true; }
            Assert(threwReserved, "Rejects reserved XingShu.Runtime.dll prefix");

            byte[] badExeZip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["Bad/Good.dll"] = MakeMinimalMzPayload(256, 1),
                ["Bad/evil.exe"] = new byte[] { 0x4D, 0x5A, 0x00, 0x00 },
            });
            bool threwExe = false;
            try { XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(tempRoot, badExeZip, "bad2", "Bad2", "1.0.0", "", out _); }
            catch (FormatException) { threwExe = true; }
            Assert(threwExe, "Rejects forbidden .exe payload");

            byte[] badNonMzZip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["Bad/Fake.dll"] = Encoding.UTF8.GetBytes("not a pe file at all"),
            });
            bool threwNonMz = false;
            try { XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(tempRoot, badNonMzZip, "bad3", "Bad3", "1.0.0", "", out _); }
            catch (FormatException) { threwNonMz = true; }
            Assert(threwNonMz, "Rejects non-MZ fake .dll");

            // 7. Workshop catalog parser filtering (PC vs Android)
            string sampleCatalog = "{\"items\":["
                + "{\"id\":\"xingshu.community.lowhp-music\",\"slug\":\"lowhp-music\",\"name\":\"半血雨爱DJ\",\"author\":\"抚夏\",\"version\":\"1.0.0\",\"installKind\":\"external_archive\",\"targetInfo\":\"xingshu/plugins/XingShu.LowHpMusic/XingShu.LowHpMusic.dll\",\"platforms\":[\"STEAM_CN\",\"ANDROID_CN\"],\"tags\":[\"星枢插件\"]},"
                + "{\"id\":\"xingshu.community.pc-only-plugin\",\"slug\":\"pc-only\",\"name\":\"PC专属插件\",\"author\":\"测试\",\"version\":\"1.0.0\",\"installKind\":\"plugin_mod\",\"platforms\":[\"STEAM_CN\"]},"
                + "{\"id\":\"xingshu.skin.demo\",\"slug\":\"skin\",\"name\":\"皮肤包\",\"author\":\"测试\",\"version\":\"1.0.0\",\"installKind\":\"modimg\",\"platforms\":[\"STEAM_CN\",\"ANDROID_CN\"]}"
                + "]}";
            var pcItems = XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(sampleCatalog, isAndroid: false);
            var peItems = XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(sampleCatalog, isAndroid: true);
            Assert(pcItems.Count == 2, "PC catalog returns both community DLL plugins (excludes modimg)");
            Assert(peItems.Count == 1 && peItems[0].Id == "xingshu.community.lowhp-music", "Android catalog returns only ANDROID_CN community DLL plugin");
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }

        Console.WriteLine($"PluginHotReloadTests: {_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }
}
