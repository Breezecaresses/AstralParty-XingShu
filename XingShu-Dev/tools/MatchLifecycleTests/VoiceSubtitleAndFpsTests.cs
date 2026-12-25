using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using XingShuRuntime.VoiceSubtitle;

internal static class VoiceSubtitleAndFpsTests
{
    private sealed class FixedMeasure : IMeasure
    {
        public float[] Advances(string text, int size)
        {
            float[] res = new float[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                res[i] = text[i] < 128 ? size * 0.55f : size;
            }
            return res;
        }
    }

    private static int _passed;

    private static void Assert(bool cond, string message)
    {
        if (!cond) throw new Exception("ASSERT FAILED: " + message);
        _passed++;
    }

    private static void AssertEq<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception("ASSERT EQ FAILED (" + message + "): expected=" + expected + ", actual=" + actual);
        }
        _passed++;
    }

    public static int Main(string[] args)
    {
        try
        {
            TestLineTableAndData();
            TestCheerRule();
            TestLayoutWrapping();
            if (args.Length > 0 && File.Exists(args[0]))
            {
                TestCompiledAssemblyContracts(args[0]);
            }
            Console.WriteLine("VoiceSubtitleAndFpsTests PASSED (" + _passed + " assertions).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("TEST FAILED [" + ex.GetType().FullName + "]: " + ex.Message);
            if (ex.InnerException != null)
            {
                Console.Error.WriteLine("  Inner [" + ex.InnerException.GetType().FullName + "]: " + ex.InnerException.Message);
            }
            return 1;
        }
    }

    private static void TestLineTableAndData()
    {
        LineTable table = new LineTable(LineData.Heroes, LineData.Rows);
        string[] lines = LineData.Rows.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        AssertEq(2088, lines.Length, "LineData.Rows contains 2088 non-empty rows");
        AssertEq(2088, table.Count, "LineTable.Count matches all 2088 Wiki rows");

        // Verify hero alias & scene parsing
        AssertEq(130, LineTable.HeroOf("VO_1027_LvUp"), "1027 maps to hero 130");
        AssertEq(126, LineTable.HeroOf("VO_1026_Cheer"), "1026 maps to hero 126");
        AssertEq(105, LineTable.HeroOf("VO_105_Skill_01"), "standard hero id");
        AssertEq(0, LineTable.HeroOf("invalid"), "invalid event returns 0");
        AssertEq("lvup", LineTable.SceneOf("VO_105_LvUp"), "SceneOf extracts lowercase scene");
        AssertEq("skill_01", LineTable.SceneOf("VO_105_Skill_01"), "SceneOf preserves suffix");
        AssertEq("", LineTable.SceneOf("VO_105"), "SceneOf empty when missing third segment");

        // Verify lookup from actual LineData.Rows (extract first valid row)
        string[] first = lines[0].Split('|');
        AssertEq(6, first.Length, "row has 6 pipe-separated columns");
        uint mediaId = uint.Parse(first[1], System.Globalization.CultureInfo.InvariantCulture);
        string lang = first[0] == "J" ? "Japanese" : "Simplified Chinese";
        VoiceLine hit = table.Find(lang, mediaId);
        Assert(hit != null, "Find locates first embedded row");
        AssertEq(first[4], hit.Zh, "Zh subtitle matches");
        AssertEq(first[5], hit.Ja, "Ja subtitle matches");
        Assert(!string.IsNullOrEmpty(hit.Name), "Hero display name resolved");

        // Cross-language fallback: searching the opposite supported language still resolves
        string otherLang = lang == "Japanese" ? "Simplified Chinese" : "Japanese";
        VoiceLine fallback = table.Find(otherLang, mediaId);
        Assert(fallback != null, "Cross-language fallback resolves");

        // Unsupported language returns null
        Assert(table.Find("English", mediaId) == null, "Unsupported language returns null");
    }

    private static void TestCheerRule()
    {
        CheerRule rule = new CheerRule();
        Assert(!rule.Muted("VO_105_Cheer", 10f), "Not muted initially");
        rule.Played("VO_105_LvUp", 10f);
        Assert(rule.Muted("VO_105_Cheer", 10.1f), "Muted right after lvup");
        Assert(rule.Muted("VO_105_Cheer", 14.99f), "Muted within 5s window");
        Assert(!rule.Muted("VO_105_Cheer", 15.0f), "Unmuted at 5s boundary");
        Assert(!rule.Muted("VO_106_Cheer", 11.0f), "Other hero unaffected");
        Assert(!rule.Muted("VO_105_Skill", 11.0f), "Non-cheer scene unaffected");

        // Exempt heroes 109 and 112
        rule.Played("VO_109_LvUp", 20f);
        rule.Played("VO_112_LvUp", 20f);
        Assert(!rule.Muted("VO_109_Cheer", 21f), "Hero 109 exempt from cheer mute");
        Assert(!rule.Muted("VO_112_Cheer", 21f), "Hero 112 exempt from cheer mute");
    }

    private static void TestLayoutWrapping()
    {
        FixedMeasure measure = new FixedMeasure();
        AssertEq(0, Layout.Wrap(measure, "", 20, 200f).Length, "Empty text wraps to empty");
        string[] single = Layout.Wrap(measure, "你好世界", 20, 200f);
        AssertEq(1, single.Length, "Short text stays on single line");
        AssertEq("你好世界", single[0], "Single line content preserved");

        // Line break respects Chinese punctuation prohibition (no leading '，' or '。')
        string sample = "这是一句稍微长一点的测试台词，用来验证自动换行不会把标点放到行首。";
        string[] wrapped = Layout.Wrap(measure, sample, 20, 240f);
        Assert(wrapped.Length >= 2, "Long text wraps to multiple lines");
        AssertEq(sample, string.Concat(wrapped), "Wrapped concatenation matches original text");
        for (int i = 1; i < wrapped.Length; i++)
        {
            char first = wrapped[i][0];
            Assert(first != '，' && first != '。' && first != '！' && first != '？', "No prohibited leading punctuation on line " + i);
        }
    }

    private static void TestCompiledAssemblyContracts(string runtimeDllPath)
    {
        string baseDir = Path.GetDirectoryName(runtimeDllPath);
        string refsRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "references"));
        string[] searchDirs = new[]
        {
            baseDir,
            Path.Combine(refsRoot, "unity"),
            Path.Combine(refsRoot, "framework"),
            Path.Combine(refsRoot, "thirdparty"),
            Path.Combine(refsRoot, "updated_20261019_verified"),
        };
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string simple = new AssemblyName(e.Name).Name + ".dll";
            foreach (string dir in searchDirs)
            {
                string cand = Path.Combine(dir, simple);
                if (File.Exists(cand)) return Assembly.LoadFrom(cand);
            }
            return null;
        };

        Assembly asm = Assembly.LoadFrom(runtimeDllPath);

        // 1. SubtitleSettings.Valid & Step
        Type settingsType = asm.GetType("XingShuRuntime.VoiceSubtitle.SubtitleSettings", throwOnError: true);
        MethodInfo validMi = settingsType.GetMethod("Valid", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        MethodInfo stepMi = settingsType.GetMethod("Step", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Assert(validMi != null && stepMi != null, "SubtitleSettings.Valid and Step exist");
        AssertEq(0, Convert.ToInt32(validMi.Invoke(null, new object[] { 0 })), "Valid(0) == Caption");
        AssertEq(3, Convert.ToInt32(validMi.Invoke(null, new object[] { 3 })), "Valid(3) == Side");
        AssertEq(1, Convert.ToInt32(validMi.Invoke(null, new object[] { -1 })), "Valid(-1) falls back to Bar");
        AssertEq(1, Convert.ToInt32(validMi.Invoke(null, new object[] { 99 })), "Valid(99) falls back to Bar");
        Assert(Math.Abs((float)stepMi.Invoke(null, new object[] { 0.1f }) - 0.3f) < 0.0001f, "Step clamps min to 0.3");
        Assert(Math.Abs((float)stepMi.Invoke(null, new object[] { 1.5f }) - 1.0f) < 0.0001f, "Step clamps max to 1.0");
        Assert(Math.Abs((float)stepMi.Invoke(null, new object[] { 0.73f }) - 0.75f) < 0.0001f, "Step rounds to nearest 0.05");
        Assert(Math.Abs((float)stepMi.Invoke(null, new object[] { float.NaN }) - 1.0f) < 0.0001f, "Step NaN -> 1.0");

        // 2. FpsUnlockRuntime static pure helpers
        Type fpsType = asm.GetType("XingShuRuntime.Utilities.FpsUnlockRuntime", throwOnError: true);
        MethodInfo sanitizeMi = fpsType.GetMethod("SanitizeTarget", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        MethodInfo nextMi = fpsType.GetMethod("NextPreset", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        MethodInfo descMi = fpsType.GetMethod("DescribeTarget", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Assert(sanitizeMi != null && nextMi != null && descMi != null, "FpsUnlockRuntime pure helpers exist");

        int[] validPresets = { 90, 120, 144, 240, -1 };
        foreach (int p in validPresets)
        {
            AssertEq(p, (int)sanitizeMi.Invoke(null, new object[] { p }), "SanitizeTarget preserves " + p);
        }
        AssertEq(0, (int)sanitizeMi.Invoke(null, new object[] { 0 }), "SanitizeTarget(0) == 0");
        AssertEq(0, (int)sanitizeMi.Invoke(null, new object[] { 60 }), "SanitizeTarget(60) -> 0");
        AssertEq(0, (int)sanitizeMi.Invoke(null, new object[] { -2 }), "SanitizeTarget(-2) -> 0");

        // Verify full preset cycle: 0 -> 90 -> 120 -> 144 -> 240 -> -1 -> 0
        int cur = 0;
        int[] expectedCycle = { 90, 120, 144, 240, -1, 0 };
        foreach (int exp in expectedCycle)
        {
            cur = (int)nextMi.Invoke(null, new object[] { cur });
            AssertEq(exp, cur, "NextPreset cycle -> " + exp);
        }

        AssertEq("关闭（游戏默认设置）", (string)descMi.Invoke(null, new object[] { 0 }), "DescribeTarget(0)");
        AssertEq("不限", (string)descMi.Invoke(null, new object[] { -1 }), "DescribeTarget(-1)");
        AssertEq("144 FPS", (string)descMi.Invoke(null, new object[] { 144 }), "DescribeTarget(144)");

        // 3. Verify Install(GameObject) signature exists on both official modules
        Type vsType = asm.GetType("XingShuRuntime.VoiceSubtitle.VoiceSubtitleRuntime", throwOnError: true);
        Assert(vsType.GetMethod("Install", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null, "VoiceSubtitleRuntime.Install exists");
        Assert(fpsType.GetMethod("Install", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null, "FpsUnlockRuntime.Install exists");

        // 4. Verify LauncherModules.Generated.cs includes both voice-subtitle and fps-unlock
        //    (avoid triggering LauncherModules static ctor which calls UnityEngine.Application.dataPath ECall)
        string generatedPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "src", "XingShu.Runtime", "obj", "Release", "LauncherModules.Generated.cs"));
        Assert(File.Exists(generatedPath), "LauncherModules.Generated.cs exists");
        string generatedText = File.ReadAllText(generatedPath);
        Assert(generatedText.Contains("\"voice-subtitle\", \"VoiceSubtitleRuntime\""), "LauncherModules maps voice-subtitle -> VoiceSubtitleRuntime");
        Assert(generatedText.Contains("\"fps-unlock\", \"FpsUnlockRuntime\""), "LauncherModules maps fps-unlock -> FpsUnlockRuntime");

        // 5. Verify UI views & config keys exist in compiled assembly
        Assert(asm.GetType("XingShuRuntime.UI.XingShuVoiceSubtitleView", throwOnError: false) != null, "XingShuVoiceSubtitleView compiled");
        Assert(asm.GetType("XingShuRuntime.UI.XingShuFpsUnlockView", throwOnError: false) != null, "XingShuFpsUnlockView compiled");
        Assert(asm.GetType("XingShuRuntime.VoiceSubtitle.VoiceSubtitleAdjustBar", throwOnError: false) != null, "VoiceSubtitleAdjustBar compiled");
    }
}
