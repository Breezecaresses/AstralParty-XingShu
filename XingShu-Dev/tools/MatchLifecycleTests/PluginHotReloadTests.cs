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

    private static void CheckPublication(string sandbox)
    {
        var root = Path.Combine(sandbox, "game", "xingshu", "plugins");
        var target = Path.Combine(root, "org.demo");
        string Install(int n, bool deferred)
        {
            string file = "org.demo.v" + n + ".dll";
            var zip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["org.demo/" + file] = MakeMinimalMzPayload(256, (byte)n),
                ["org.demo/plugin.json"] = Encoding.UTF8.GetBytes("{\"workshopModId\":\"sample-id\",\"file\":\"" + file + "\",\"version\":\"" + n + "\"}"),
                ["org.demo/assets/help.txt"] = Encoding.UTF8.GetBytes("v" + n)
            });
            return XingShuPluginHotUpdaterCore.StagePluginZip(root, zip, "shop-42", "Demo", n.ToString(), XingShuPluginMetadata.ComputeSha256Hex(zip), deferred, out _);
        }
        string first = Install(1, false);
        Assert(XingShuPluginMetadata.TryReadSidecar(target).WorkshopModId == "shop-42", "installer owns the workshop identity");
        var renamed = BuildSyntheticZip(new Dictionary<string, byte[]>
        {
            ["new.folder/changed.dll"] = MakeMinimalMzPayload(256, 1)
        });
        bool duplicate = false;
        try { XingShuPluginHotUpdaterCore.StagePluginZip(root, renamed, "shop-42", "Demo", "2", XingShuPluginMetadata.ComputeSha256Hex(renamed), true, out _); }
        catch (InvalidOperationException) { duplicate = true; }
        Assert(duplicate && !Directory.Exists(Path.Combine(root, "new.folder")), "renamed ZIP cannot leave two active installations");
        string asset = Path.Combine(target, "assets", "help.txt");
        File.WriteAllText(Path.Combine(target, "custom.ini"), "mine");
        string other = Install(2, true);
        Assert(File.Exists(other) && !File.Exists(first) && File.ReadAllText(asset) == "v2", "single active release");
        PluginInstallTransaction.Begin(target);
        PluginInstallTransaction.Recover(root, null);
        Assert(File.Exists(first) && !File.Exists(other) && File.ReadAllText(asset) == "v1", "recover interrupted activation including resources");
        Assert(XingShuPluginMetadata.TryReadSidecar(target).Version == "1", "old manifest after interrupted activation");
        File.Delete(Install(2, true));
        PluginInstallTransaction.Recover(root, null);
        Assert(File.Exists(first) && !PluginInstallTransaction.Pending(target), "missing pending DLL restores former installation");
        File.WriteAllText(Install(2, true), "changed");
        PluginInstallTransaction.Recover(root, null);
        Assert(File.Exists(first) && !PluginInstallTransaction.Pending(target), "bad pending digest restores former installation");
        Install(2, true);
        File.Delete(asset);
        File.WriteAllText(Path.Combine(target, PluginInstallTransaction.Disabled), "disabled");
        PluginInstallTransaction.Recover(root, null);
        Assert(File.Exists(first) && File.ReadAllText(asset) == "v1" && File.Exists(Path.Combine(target, PluginInstallTransaction.Disabled)),
            "incomplete resources roll back and keep the latest disabled preference");
        File.Delete(Path.Combine(target, PluginInstallTransaction.Disabled));
        File.WriteAllText(first + ".disabled", "1");
        Install(2, true);
        Assert(File.Exists(Path.Combine(target, PluginInstallTransaction.Disabled)), "upgrade migrates disabled marker");
        PluginInstallTransaction.Begin(target);
        PluginInstallTransaction.Defer(target);
        PluginInstallTransaction.Recover(root, null);
        Assert(PluginInstallTransaction.Pending(target) && File.Exists(other), "deferred activation waits for enable");
        PluginInstallTransaction.Begin(target);
        PluginInstallTransaction.Commit(target);
        PluginInstallTransaction.Recover(root, null);
        Assert(File.Exists(other) && File.ReadAllText(Path.Combine(target, "custom.ini")) == "mine", "committed update preserves plugin data");
        Install(3, false);
        Assert(!File.Exists(other) && File.ReadAllText(asset) == "v3", "no stale dll after third version");
        Assert(!Directory.Exists(Path.Combine(root, ".xingshu-preserved")), "carried-forward custom files do not duplicate backups");
        string receipts = Path.Combine(sandbox, "game", ".xingshu-mods", "workshop-receipts");
        Directory.CreateDirectory(receipts);
        string desktop = Path.Combine(sandbox, "game", ".xingshu-mods", "workshop-plugin-recovery.json");
        File.WriteAllText(desktop, "{}");
        bool interrupted = false;
        try { PluginInstallTransaction.Recover(root, null); } catch (InvalidOperationException) { interrupted = true; }
        Assert(interrupted, "direct game start respects interrupted desktop transaction");
        File.Delete(desktop);
        string record = Path.Combine(receipts, "legacy.json");
        File.WriteAllText(record, "{\"installKind\":\"plugin_mod\",\"phase\":\"disabled\",\"files\":[{\"target\":\"xingshu/plugins/ORG.DEMO/plugin.json\"}]}");
        bool blocked = false;
        try { Install(4, false); } catch (InvalidOperationException) { blocked = true; }
        Assert(blocked && File.ReadAllText(asset) == "v3", "legacy desktop owner blocks mixed install");
        File.Delete(record);
        string owner = Path.Combine(target, PluginInstallTransaction.DesktopOwner);
        File.WriteAllText(owner, "{}");
        blocked = false;
        try { PluginInstallTransaction.Retire(root, target, target); } catch (InvalidOperationException) { blocked = true; }
        Assert(blocked && Directory.Exists(target), "desktop owner blocks in-game uninstall");
        File.Delete(owner);
        File.WriteAllText(Path.Combine(target, "core.module"), "protected");
        blocked = false;
        try { PluginInstallTransaction.Retire(root, target, target); } catch (InvalidOperationException) { blocked = true; }
        Assert(blocked && Directory.Exists(target), "module cancels retirement");
        File.Delete(Path.Combine(target, "core.module"));
        string saved = PluginInstallTransaction.Retire(root, target, target);
        Assert(!Directory.Exists(target) && File.ReadAllText(Path.Combine(saved, "custom.ini")) == "mine", "uninstall archives extra files");
        Install(4, true);
        PluginInstallTransaction.Begin(target);
        PluginInstallTransaction.Rollback(target);
        Assert(!Directory.Exists(target), "failed first install removed from scan");
        string txn = Path.Combine(root, ".xingshu-transactions", "org.demo");
        Directory.CreateDirectory(txn);
        File.WriteAllText(Path.Combine(txn, "pending"), "");
        File.WriteAllText(Path.Combine(txn, "committed"), "");
        Assert(!PluginInstallTransaction.Pending(target), "commit takes priority over leftover pending");
        PluginInstallTransaction.Recover(root, null);
        Install(4, false);
        Install(5, true);
        File.WriteAllText(Path.Combine(txn, "retiring"), "");
        Directory.Move(target, Path.Combine(root, ".removed-in-test"));
        PluginInstallTransaction.Recover(root, null);
        PluginInstallTransaction.Recover(root, null);
        Assert(!Directory.Exists(target) && !Directory.Exists(txn), "interrupted uninstall never reactivates old plugin");

        var multi = new Dictionary<string, byte[]>();
        for (byte i = 0; i < 5; i++) multi["multi/hotpatches/component" + i + ".dll"] = MakeMinimalMzPayload(256, i);
        void CheckInvalid(string label)
        {
            bool rejected = false;
            var multiZip = BuildSyntheticZip(multi);
            try { XingShuPluginHotUpdaterCore.StagePluginZip(root, multiZip, "multi", "Demo", "1", XingShuPluginMetadata.ComputeSha256Hex(multiZip), false, out _); }
            catch (FormatException) { rejected = true; }
            Assert(rejected && !Directory.Exists(Path.Combine(root, "multi")), label);
        }
        CheckInvalid("multiple DLLs require an explicit entry");
        multi["multi/plugin.json"] = Encoding.UTF8.GetBytes("{broken");
        CheckInvalid("damaged manifest does not fall back to first DLL");
        multi["multi/plugin.json"] = Encoding.UTF8.GetBytes("{\"file\":\"hotpatches/component0.dll\"}");
        multi["multi/Assets/readme.txt"] = Encoding.UTF8.GetBytes("a");
        multi["multi/assets/tip.txt"] = Encoding.UTF8.GetBytes("b");
        CheckInvalid("inconsistent ancestor spelling");
        multi.Remove("multi/Assets/readme.txt");
        var multiValidZip = BuildSyntheticZip(multi);
        string multiValidSha = XingShuPluginMetadata.ComputeSha256Hex(multiValidZip);
        XingShuPluginHotUpdaterCore.StagePluginZip(root, multiValidZip, "multi", "Demo", "1", multiValidSha, false, out string dir);
        string custom = Path.Combine(dir, "hotpatches", "custom.dll");
        File.WriteAllText(custom, "mine");
        XingShuPluginHotUpdaterCore.StagePluginZip(root, multiValidZip, "multi", "Demo", "2", multiValidSha, false, out _);
        Assert(File.ReadAllText(custom) == "mine" && Directory.GetFiles(Path.Combine(dir, "hotpatches"), "*.dll").Length == 6,
            "retention does not touch new dependencies or unowned DLLs");

        // Some authors alternate two patch names. A saved patch remains
        // installer-owned only while its bytes still match the old receipt.
        string InstallPatch(string entry, byte version)
        {
            var zip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["alternate/hotpatches/" + entry + ".dll"] = MakeMinimalMzPayload(256, version)
            });
            return XingShuPluginHotUpdaterCore.StagePluginZip(root, zip, "alternate", "Demo", version.ToString(), XingShuPluginMetadata.ComputeSha256Hex(zip), false, out _);
        }
        string patchA = InstallPatch("a", 1);
        string patchB = InstallPatch("b", 2);
        File.WriteAllText(patchA, "custom");
        bool protectedUserPatch = false;
        try { InstallPatch("a", 3); } catch (InvalidOperationException) { protectedUserPatch = true; }
        Assert(protectedUserPatch && File.ReadAllText(patchA) == "custom" && File.Exists(patchB),
            "modified historical DLL remains user-owned");
        File.WriteAllBytes(patchA, MakeMinimalMzPayload(256, 1));
        string reused = null;
        try { reused = InstallPatch("a", 3); }
        catch (InvalidOperationException ex) { Console.WriteLine(ex.Message); }
        Assert(reused == patchA && File.ReadAllBytes(patchA)[3] == 3 && File.Exists(patchB),
            "verified historical patch name can be reused by an upgrade");
    }

    private static void CheckChannelSelection()
    {
        string row(string platform, string version, char stamp) =>
            "{\"version\":\"" + version + "\",\"downloadUrl\":\"/api/workshop/mods/demo/versions/v" + version + "/download?h=deadbeef\",\"platforms\":[\"" + platform +
            "\"],\"sizeBytes\":" + version + ",\"sha256\":\"" + new string(stamp, 64) + "\"}";
        string catalog(string rows) => "[{\"id\":\"demo\",\"installKind\":\"plugin_mod\",\"version\":\"99\",\"downloadUrl\":\"/api/workshop/mods/demo/download\",\"versions\":[" + rows + "]}]";
        string mobile = row("ANDROID_CN", "4", 'a');
        string desktop = row("STEAM_CN", "2", 'b');
        foreach (string rows in new[] { mobile + "," + desktop, desktop + "," + mobile })
        {
            var pc = XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(rows), "STEAM_CN");
            Assert(pc.Count == 1 && pc[0].Version == "2" && pc[0].SizeBytes == 2 && pc[0].DownloadUrl == "/api/workshop/mods/demo/versions/v2/download?h=deadbeef" && pc[0].Sha256 == new string('b', 64), "channel fields from same record");
            var pe = XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(rows), true);
            Assert(pe.Count == 1 && pe[0].Version == "4", "Android selects compatible row");
        }
        // Reject external URLs, protocol-relative URLs, traversal, wrong mod id, and empty sha256
        Assert(XingShuPluginHotUpdaterCore.IsAllowedWorkshopDownloadPath("demo", "/api/workshop/mods/demo/download"), "allows canonical mod download path");
        Assert(XingShuPluginHotUpdaterCore.IsAllowedWorkshopDownloadPath("demo", "/api/workshop/mods/demo/versions/v1.2.0/download?h=0123abcd"), "allows version download path with hex cache tag");
        Assert(!XingShuPluginHotUpdaterCore.IsAllowedWorkshopDownloadPath("demo", "https://evil.example/a.zip"), "rejects external HTTPS downloadUrl");
        Assert(!XingShuPluginHotUpdaterCore.IsAllowedWorkshopDownloadPath("demo", "http://evil.example/a.zip"), "rejects external HTTP downloadUrl");
        Assert(!XingShuPluginHotUpdaterCore.IsAllowedWorkshopDownloadPath("demo", "//evil.example/api/workshop/mods/demo/download"), "rejects protocol-relative downloadUrl");
        Assert(!XingShuPluginHotUpdaterCore.IsAllowedWorkshopDownloadPath("demo", "/api/workshop/mods/other/download"), "rejects mismatched mod id in downloadUrl");
        Assert(!XingShuPluginHotUpdaterCore.IsAllowedWorkshopDownloadPath("demo", "/api/workshop/mods/demo/versions/../other/download"), "rejects traversal in version id");
        Assert(!XingShuPluginHotUpdaterCore.IsAllowedWorkshopDownloadPath("demo", "/api/workshop/mods/demo/download?h=nothex!"), "rejects non-hex cache tag");
        string evilRow = "{\"version\":\"9\",\"downloadUrl\":\"https://evil.example/p.zip\",\"platforms\":[\"STEAM_CN\"],\"sizeBytes\":9,\"sha256\":\"" + new string('e', 64) + "\"}";
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(evilRow), "STEAM_CN").Count == 0, "catalog rejects external downloadUrl in versions");
        string noShaTop = "[{\"id\":\"demo\",\"installKind\":\"plugin_mod\",\"version\":\"1.0.0\",\"platforms\":[\"STEAM_CN\"]}]";
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(noShaTop, "STEAM_CN").Count == 0, "catalog rejects top-level entry with empty sha256");
        string evilTop = "[{\"id\":\"demo\",\"installKind\":\"plugin_mod\",\"version\":\"1.0.0\",\"downloadUrl\":\"http://evil.example/x.zip\",\"sha256\":\"" + new string('c', 64) + "\",\"platforms\":[\"STEAM_CN\"]}]";
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(evilTop, "STEAM_CN").Count == 0, "catalog rejects top-level external downloadUrl");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(mobile), false).Count == 0, "no Android fallback on PC");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(mobile.Replace("[\"ANDROID_CN\"]", "\"ANDROID_CN\"")), false).Count == 0,
            "a single platform string is not a universal release");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(row("PE", "7", 'a')), true).Count == 1, "mobile alias");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(row("MOBILE", "7", 'a')), "STEAM_CN").Count == 0, "mobile alias excluded on desktop");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(desktop), true).Count == 0, "no PC fallback on Android");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(desktop), "WEGAME").Count == 0, "no Steam fallback on WeGame");
        string misleading = catalog(desktop).Replace("\"99\"", "\"99\",\"platforms\":[\"ANDROID_CN\"]");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(misleading, "STEAM_CN").Count == 1, "version platform overrides top level");
        string tooBig = row("STEAM_CN", "9", 'a').Replace("\"sizeBytes\":9", "\"sizeBytes\":90000000");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(tooBig + "," + desktop), "STEAM_CN")[0].Version == "2", "skip oversized version before ranking");
        Assert(XingShuPluginHotUpdaterCore.ParseCommunityPluginsFromCatalogJson(catalog(desktop + "," + row("STEAM_CN", "5", 'c')), "STEAM_CN")[0].Version == "5", "newest compatible release");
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
        foreach (var invalid in new[] { "COM¹.dll", "LPT².ini", "CONOUT$.png", "CONIN$.txt", "COM1 .txt" })
            Assert(!XingShuPluginMetadata.IsSafeRelativePath("a/" + invalid), "reserved " + invalid);
        foreach (var invalid in new[] { "{broken", "[oops]", "{\"a\":}", "{\"file\":1,\"file\":2}", "[1,]", "false trailing", new string('[', 80) })
            Assert(XingShuPluginMetadata.ParseJson(invalid) == null, "reject malformed JSON without looping");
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

        // 5. Optional real Workshop package read in RAM (when XINGSHU_TEST_LOWHP_ZIP is provided)
        string realZipPath = Environment.GetEnvironmentVariable("XINGSHU_TEST_LOWHP_ZIP") ?? string.Empty;
        if (!string.IsNullOrEmpty(realZipPath) && File.Exists(realZipPath))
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
            CheckPublication(tempRoot);
            CheckChannelSelection();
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
            Assert(!Directory.Exists(Path.Combine(tempRoot, ".xingshu-preserved")), "verified hotpatches do not grow the user backups");

            XingShuPluginSidecar readBack = XingShuPluginMetadata.TryReadSidecar(folderOut);
            Assert(readBack != null && readBack.WorkshopModId == "xingshu.community.demo-hot", "Sidecar workshopModId round-trip");
            Assert(readBack != null && readBack.Version == "1.0.5", "Sidecar version == 1.0.5");

            // 6b. Security rejections
            byte[] validMinZip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["Ok/Good.dll"] = MakeMinimalMzPayload(256, 1),
            });
            bool threwEmptySha = false;
            try { XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(tempRoot, validMinZip, "nosha", "NoSha", "1.0.0", "", out _); }
            catch (FormatException) { threwEmptySha = true; }
            Assert(threwEmptySha, "Rejects empty expectedZipSha256 (fail-closed)");

            byte[] badReservedZip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["Bad/XingShu.Runtime.dll"] = MakeMinimalMzPayload(256, 1),
            });
            bool threwReserved = false;
            try { XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(tempRoot, badReservedZip, "bad", "Bad", "1.0.0", XingShuPluginMetadata.ComputeSha256Hex(badReservedZip), out _); }
            catch (FormatException) { threwReserved = true; }
            Assert(threwReserved, "Rejects reserved XingShu.Runtime.dll prefix");

            byte[] badExeZip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["Bad/Good.dll"] = MakeMinimalMzPayload(256, 1),
                ["Bad/evil.exe"] = new byte[] { 0x4D, 0x5A, 0x00, 0x00 },
            });
            bool threwExe = false;
            try { XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(tempRoot, badExeZip, "bad2", "Bad2", "1.0.0", XingShuPluginMetadata.ComputeSha256Hex(badExeZip), out _); }
            catch (FormatException) { threwExe = true; }
            Assert(threwExe, "Rejects forbidden .exe payload");

            byte[] badNonMzZip = BuildSyntheticZip(new Dictionary<string, byte[]>
            {
                ["Bad/Fake.dll"] = Encoding.UTF8.GetBytes("not a pe file at all"),
            });
            bool threwNonMz = false;
            try { XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(tempRoot, badNonMzZip, "bad3", "Bad3", "1.0.0", XingShuPluginMetadata.ComputeSha256Hex(badNonMzZip), out _); }
            catch (FormatException) { threwNonMz = true; }
            Assert(threwNonMz, "Rejects non-MZ fake .dll");

            Assert(!XingShuPluginMetadata.IsReservedSystemDll("SystemInfo.dll"), "Allows SystemInfo.dll");
            Assert(!XingShuPluginMetadata.IsReservedSystemDll("SystemInfo"), "Allows SystemInfo assembly name");
            Assert(XingShuPluginMetadata.IsReservedSystemDll("System.dll"), "Rejects exact System.dll");
            Assert(XingShuPluginMetadata.IsReservedSystemDll("System"), "Rejects exact System assembly name");
            Assert(XingShuPluginMetadata.IsReservedSystemDll("System.Core.dll"), "Rejects System.Core.dll");
            Assert(XingShuPluginMetadata.IsReservedSystemDll("mscorlib.dll"), "Rejects exact mscorlib.dll");
            Assert(XingShuPluginMetadata.IsReservedSystemDll("0Harmony.dll"), "Rejects 0Harmony.dll");
            Assert(XingShuPluginMetadata.IsReservedSystemDll("BepInEx.Core.dll"), "Rejects BepInEx prefix");
            Assert(XingShuPluginMetadata.IsReservedSystemDll("MelonLoader.dll"), "Rejects MelonLoader prefix");

            // 7. Workshop catalog parser filtering (PC vs Android)
            string sha1 = new string('1', 64);
            string sha2 = new string('2', 64);
            string sha3 = new string('3', 64);
            string sampleCatalog = "{\"items\":["
                + "{\"id\":\"xingshu.community.lowhp-music\",\"slug\":\"lowhp-music\",\"name\":\"半血雨爱DJ\",\"author\":\"抚夏\",\"version\":\"1.0.0\",\"sha256\":\"" + sha1 + "\",\"installKind\":\"external_archive\",\"targetInfo\":\"xingshu/plugins/XingShu.LowHpMusic/XingShu.LowHpMusic.dll\",\"platforms\":[\"STEAM_CN\",\"ANDROID_CN\"],\"tags\":[\"星枢插件\"]},"
                + "{\"id\":\"xingshu.community.pc-only-plugin\",\"slug\":\"pc-only\",\"name\":\"PC专属插件\",\"author\":\"测试\",\"version\":\"1.0.0\",\"sha256\":\"" + sha2 + "\",\"installKind\":\"plugin_mod\",\"platforms\":[\"STEAM_CN\"]},"
                + "{\"id\":\"xingshu.skin.demo\",\"slug\":\"skin\",\"name\":\"皮肤包\",\"author\":\"测试\",\"version\":\"1.0.0\",\"sha256\":\"" + sha3 + "\",\"installKind\":\"modimg\",\"platforms\":[\"STEAM_CN\",\"ANDROID_CN\"]}"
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
