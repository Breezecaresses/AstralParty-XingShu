using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using XingShuRuntime.Social;

internal static class ColorNameTests
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Test failed: " + message);
        _checks++;
    }

    public static int Main()
    {
        try
        {
            return RunAll();
        }
        catch (Exception ex)
        {
            Console.WriteLine("EXCEPTION: " + ex.GetType().FullName + " :: " + ex.Message);
            return 1;
        }
    }

    private static int RunAll()
    {
        TestPalettesAndCatalogs();
        TestGradientModesAndSolid();
        TestSixFancyPatternsAndTriMidpoint();
        TestSegmentedSizeAndAlpha();
        TestFairyToUnityPreviewConversion();
        TestRawUbbSanitization();
        TestGraceful1200CharDowngrade();
        TestStripSizeTagsAndFlowAlias();
        TestProfileSerializationAndPerUidStore();
        TestColorNamePolicyBackwardCompatibility();

        Console.WriteLine("PASS: " + _checks + " color-nickname checks");
        return 0;
    }

    private static void TestPalettesAndCatalogs()
    {
        Check(ColorNamePalettes.ClearColorEntry.Name == "原色" && ColorNamePalettes.ClearColorEntry.Hex == string.Empty,
            "clear entry is 原色 with empty hex");
        Check(ColorNamePalettes.SolidColors.Length == 55, "exact 55 solid colors");
        var solidNames = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < ColorNamePalettes.SolidColors.Length; i++)
        {
            var e = ColorNamePalettes.SolidColors[i];
            Check(!string.IsNullOrWhiteSpace(e.Name), "solid color name non-empty at " + i);
            Check(solidNames.Add(e.Name), "unique solid color name: " + e.Name);
            Check(e.Hex.Length == 7 && e.Hex[0] == '#' && ColorNamePalettes.IsValidHexColor(e.Hex),
                "valid #RRGGBB hex for " + e.Name + ": " + e.Hex);
        }

        Check(ColorNamePalettes.Gradients.Length == 49, "exact 49 curated gradients");
        var gradNames = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < ColorNamePalettes.Gradients.Length; i++)
        {
            var g = ColorNamePalettes.Gradients[i];
            Check(!string.IsNullOrWhiteSpace(g.Name), "gradient name non-empty at " + i);
            Check(gradNames.Add(g.Name), "unique gradient name: " + g.Name);
            Check(g.StartHex.Length == 7 && ColorNamePalettes.IsValidHexColor(g.StartHex), "valid start hex: " + g.Name);
            Check(g.EndHex.Length == 7 && ColorNamePalettes.IsValidHexColor(g.EndHex), "valid end hex: " + g.Name);
        }

        Check(ColorNamePalettes.FlowPresetNames.Length == 5, "5 XingShu flow presets");
        Check(ColorNamePalettes.AtomicEffects.Length == 6, "6 atomic effects");
        Check(ColorNamePalettes.FontSizes.Length == 11 && ColorNamePalettes.FontSizes[0] == 0 && ColorNamePalettes.FontSizes[10] == 180,
            "11 font sizes 0..180");
        Check(ColorNamePalettes.GradientDirectionLabels.Length == 3, "3 gradient directions");
        Check(ColorNamePalettes.PatternLabels.Length == 6, "6 fancy patterns");
    }

    private static void TestGradientModesAndSolid()
    {
        var p = new ColorNameProfile { SolidColor = "#FF6FAE", Effects = "b,i,strike", FontSize = 72 };
        Check(ColorNameRenderer.ComposeUbb(p, "星枢", out string full, out string compact), "solid compose succeeds");
        Check(full == "[color=#FF6FAE][size=72][b][i][strike]星枢[/strike][/i][/b][/size][/color]"
              || (full.Contains("[color=#FF6FAE]") && full.Contains("[size=72]") && full.Contains("[b]") && full.Contains("[strike]")),
            "solid + size + effects composed: " + full);
        Check(!compact.Contains("[size=") && !compact.Contains("[/size]"), "compact strips size tags: " + compact);

        // Direction 0: vertical [color=a,b]
        var g0 = new ColorNameProfile { GradStart = "#FF6FAE", GradEnd = "#B173FF", GradDirection = ColorNameRenderer.GradDirVertical };
        Check(ColorNameRenderer.ComposeUbb(g0, "星枢", out string u0, out _), "vertical gradient");
        Check(u0 == "[color=#FF6FAE,#B173FF]星枢[/color]", "vertical format: " + u0);

        // Direction 1: horizontal [color=a,a,b,b]
        var g1 = new ColorNameProfile { GradStart = "#FF6FAE", GradEnd = "#B173FF", GradDirection = ColorNameRenderer.GradDirHorizontal };
        Check(ColorNameRenderer.ComposeUbb(g1, "星枢", out string u1, out _), "horizontal gradient");
        Check(u1 == "[color=#FF6FAE,#FF6FAE,#B173FF,#B173FF]星枢[/color]", "horizontal quad format: " + u1);

        // Direction 2: per-char lerp + surrogate pair safety
        var g2 = new ColorNameProfile { GradStart = "#FF0000", GradEnd = "#0000FF", GradDirection = ColorNameRenderer.GradDirPerChar };
        Check(ColorNameRenderer.ComposeUbb(g2, "A🌟B", out string u2, out _), "per-char gradient with emoji");
        Check(u2.Contains("[color=#FF0000]A[/color]") && u2.Contains("🌟[/color]") && u2.Contains("[color=#0000FF]B[/color]"),
            "per-char keeps surrogate pair intact: " + u2);
    }

    private static void TestSixFancyPatternsAndTriMidpoint()
    {
        // Pattern 1: Alternating colors
        var p1 = new ColorNameProfile { GradStart = "#FF6FAE", GradEnd = "#5AA9FF", Pattern = ColorNameRenderer.PatAltColor };
        Check(ColorNameRenderer.ComposeUbb(p1, "星枢派对", out string u1, out _), "alt pattern");
        Check(u1 == "[color=#FF6FAE]星[/color][color=#5AA9FF]枢[/color][color=#FF6FAE]派[/color][color=#5AA9FF]对[/color]",
            "alt color exact: " + u1);

        // Pattern 2: Tri-gradient MUST have a distinct brightened/hue-shifted midpoint (NOT identical to linear lerp!)
        for (int i = 0; i < ColorNamePalettes.Gradients.Length; i++)
        {
            var g = ColorNamePalettes.Gradients[i];
            ColorNamePalettes.TryParseHexRgb(g.StartHex, out byte ar, out byte ag, out byte ab);
            ColorNamePalettes.TryParseHexRgb(g.EndHex, out byte br, out byte bg, out byte bb);
            ColorNamePalettes.LerpRgb(ar, ag, ab, br, bg, bb, 0.5d, out byte lr, out byte lg, out byte lb);
            ColorNamePalettes.ComputeDistinctTriMidpoint(ar, ag, ab, br, bg, bb, out byte mr, out byte mg, out byte mb);
            int distSq = ColorNamePalettes.ColorDistanceSq(mr, mg, mb, lr, lg, lb);
            Check(distSq >= 40 * 40, "tri-gradient midpoint pops vs linear for " + g.Name + " (distSq=" + distSq + ")");
        }

        var p2 = new ColorNameProfile { GradStart = "#FF0000", GradEnd = "#0000FF", Pattern = ColorNameRenderer.PatTriGradient };
        Check(ColorNameRenderer.ComposeUbb(p2, "ABC", out string u2, out _), "tri pattern 3 chars");
        Check(u2.StartsWith("[color=#FF0000]A[/color]", StringComparison.Ordinal)
              && u2.EndsWith("[color=#0000FF]C[/color]", StringComparison.Ordinal)
              && !u2.Contains("[color=#800080]B[/color]"),
            "tri-gradient middle char is NOT dull linear #800080: " + u2);

        // Pattern 3: Rainbow cycle
        var p3 = new ColorNameProfile { Pattern = ColorNameRenderer.PatRainbow };
        Check(ColorNameRenderer.ComposeUbb(p3, "12345678", out string u3, out _), "rainbow pattern");
        Check(u3.Contains("[color=#FF4D4D]1[/color]") && u3.Contains("[color=#B173FF]7[/color]") && u3.Contains("[color=#FF4D4D]8[/color]"),
            "rainbow cycles 7 stops: " + u3);

        // Pattern 4: Wave size (full keeps [size], compact strips [size]!)
        var p4 = new ColorNameProfile { GradStart = "#3CE0D8", GradEnd = "#5AA9FF", FontSize = 80, Pattern = ColorNameRenderer.PatWaveSize };
        Check(ColorNameRenderer.ComposeUbb(p4, "波浪测试", out string u4Full, out string u4Compact), "wave size pattern");
        Check(u4Full.Contains("[size=80]") && u4Full.Contains("[size=50]"), "wave alternates 80 and 50: " + u4Full);
        Check(!u4Compact.Contains("[size=") && !u4Compact.Contains("[/size]"), "wave compact strips all sizes: " + u4Compact);

        // Pattern 5: Bounce sup/sub
        var p5 = new ColorNameProfile { SolidColor = "#FFD54A", Pattern = ColorNameRenderer.PatBounce };
        Check(ColorNameRenderer.ComposeUbb(p5, "跳跳", out string u5, out _), "bounce pattern");
        Check(u5 == "[sup][color=#FFD54A]跳[/color][/sup][sub][color=#FFD54A]跳[/color][/sub]", "bounce exact: " + u5);
    }

    private static void TestSegmentedSizeAndAlpha()
    {
        var p = new ColorNameProfile
        {
            CustomText = "{48}星{88:50}枢",
            SolidColor = "#FF6FAE",
        };
        Check(ColorNameRenderer.ComposeUbb(p, "原名", out string full, out string compact), "segmented size + alpha");
        Check(full.Contains("[size=48]") && full.Contains("[size=88]"), "both segment sizes emitted: " + full);
        // 50% alpha -> round(50 * 2.55) = 128 = 0x80 -> FairyGUI #80FF6FAE
        Check(full.Contains("[color=#80FF6FAE]"), "FairyGUI #AARRGGBB alpha applied: " + full);
        Check(!compact.Contains("[size="), "segmented compact strips sizes: " + compact);

        // Alpha-only segment with NO color selected should still apply alpha to white (#80FFFFFF)
        var pNoCol = new ColorNameProfile { CustomText = "{:50}半透" };
        Check(ColorNameRenderer.ComposeUbb(pNoCol, "原名", out string noColFull, out _), "alpha-only without color");
        Check(noColFull.Contains("[color=#80FFFFFF]半透[/color]"), "alpha without color tints white: " + noColFull);

        // Suffix form segment
        var pSuffix = new ColorNameProfile { CustomText = "星{60}枢{90}", SolidColor = "#3CE0D8" };
        Check(ColorNameRenderer.ComposeUbb(pSuffix, "原名", out string sufFull, out _), "suffix segments");
        Check(sufFull.Contains("[size=60]星[/size]") && sufFull.Contains("[size=90]枢[/size]"), "suffix segments parsed: " + sufFull);
    }

    private static void TestFairyToUnityPreviewConversion()
    {
        // #AARRGGBB -> #RRGGBBAA
        Check(ColorNameRenderer.FairyColorToUnityHex("#80FF6FAE") == "#FF6FAE80", "Fairy #AARRGGBB converts to UGUI #RRGGBBAA");
        Check(ColorNameRenderer.FairyColorToUnityHex("#3CE0D8") == "#3CE0D8", "6-digit RGB unchanged");

        string fairyUbb = "[b][color=#80FF6FAE][size=180]星[/size][/color][color=#FF0000,#0000FF]红蓝[/color][u][strike]线[/strike][/u][/b]";
        string preview = ColorNameRenderer.FormatPreviewForUnityRichText(fairyUbb, 24);
        Check(preview.Contains("<color=#FF6FAE80>"), "UGUI preview moves alpha to back: " + preview);
        Check(preview.Contains("<b>") && preview.Contains("</b>"), "UGUI preview preserves bold: " + preview);
        Check(preview.Contains("<color=#FF0000>红</color><color=#0000FF>蓝</color>"), "UGUI preview expands multi-stop gradient: " + preview);
        Check(!preview.Contains("[u]") && !preview.Contains("[strike]") && !preview.Contains("[size="),
            "UGUI preview leaves no raw UBB tags: " + preview);

        Match sizeMatch = Regex.Match(preview, @"<size=(\d+)>");
        Check(sizeMatch.Success, "UGUI preview emits clamped <size>");
        int mappedSize = int.Parse(sizeMatch.Groups[1].Value);
        Check(mappedSize >= 14 && mappedSize <= 42, "preview size clamped safely for box legibility: " + mappedSize);

        // Mode 0 live flow preview
        string flowPrev = ColorNameRenderer.FormatFlowPreviewForUnityRichText("星枢", 1, 0.35d, true, true);
        Check(flowPrev.StartsWith("<b><i><color=#", StringComparison.Ordinal) && flowPrev.EndsWith("</i></b>", StringComparison.Ordinal),
            "flow preview produces UGUI colored glyphs: " + flowPrev);
    }

    private static void TestRawUbbSanitization()
    {
        // Plain player bracket tag MUST NOT trigger raw UBB mode
        Check(!ColorNameRenderer.ContainsUserRawUbb("[萌新]张三"), "plain brackets not raw UBB");

        string hostile = "[img]https://evil.example/a.png[/img][img=ui://pkg/res][url=https://bad.site]点我[/url][size=999]大[/size][size=2]小[/size][size=abc]坏[/size][color=#FF6FAE]星[b]枢";
        var p = new ColorNameProfile { CustomText = hostile };
        Check(ColorNameRenderer.ComposeUbb(p, "原名", out string full, out string compact), "sanitized raw UBB succeeds");
        Check(full.IndexOf("img", StringComparison.OrdinalIgnoreCase) < 0 && !full.Contains("evil.example"),
            "all [img] blocks and URLs stripped: " + full);
        Check(full.IndexOf("[url", StringComparison.OrdinalIgnoreCase) < 0 && !full.Contains("bad.site") && full.Contains("点我"),
            "[url] stripped while keeping label text: " + full);
        Check(full.Contains("[size=200]大[/size]") && full.Contains("[size=8]小[/size]") && !full.Contains("[size=999]") && !full.Contains("[size=abc]"),
            "[size] clamped to 8..200 and invalid size dropped: " + full);
        Check(full.EndsWith("[/b][/color]", StringComparison.Ordinal), "unclosed tags balanced: " + full);
        Check(!compact.Contains("[size="), "raw UBB compact strips sizes: " + compact);
    }

    private static void TestGraceful1200CharDowngrade()
    {
        // 80 chars * ~24 chars per glyph = ~1920 chars > 1200 -> must gracefully downgrade under 1200!
        string longName = new string('星', 80);
        var p = new ColorNameProfile
        {
            CustomText = longName,
            GradStart = "#FF6FAE",
            GradEnd = "#5AA9FF",
            GradDirection = ColorNameRenderer.GradDirPerChar,
            Pattern = ColorNameRenderer.PatWaveSize,
            Effects = "b,i,u,strike",
            FontSize = 96,
        };
        Check(ColorNameRenderer.ComposeUbb(p, "原名", out string full, out string compact), "long text downgrades cleanly");
        Check(full.Length <= ColorNameRenderer.MaxLocalChars, "downgraded length <= 1200: " + full.Length);
        Check(full.Contains(longName), "downgraded text preserves all characters");
        Check(full.Contains("[color=#FF6FAE,#5AA9FF]"), "downgraded to compact 2-stop vertical gradient: " + full.Substring(0, 40));
        Check(!compact.Contains("[size="), "downgraded compact has no size tag");
    }

    private static void TestStripSizeTagsAndFlowAlias()
    {
        string stripped = ColorNameRenderer.StripSizeTags("[color=#FF6FAE][size=120]星[/size][/color][SIZE=48]枢[/SIZE]");
        Check(stripped == "[color=#FF6FAE]星[/color]枢", "StripSizeTags case-insensitive: " + stripped);

        var p = new ColorNameProfile
        {
            CustomText = "{72}星枢猫耳",
            SolidColor = "#FF4D4D",
            Effects = "b,strike",
        };
        Check(ColorNameRenderer.ComposeFlowAlias(p, "原名", out string aFull, out string aCompact), "flow alias composed");
        Check(!aFull.Contains("[color=") && !aFull.Contains("[size=") && aFull.Contains("[strike]星枢猫耳[/strike]"),
            "flow alias strips color/segments and keeps flow-safe effects: " + aFull);
        Check(aFull == aCompact, "flow alias compact matches");
    }

    private static void TestProfileSerializationAndPerUidStore()
    {
        var orig = new ColorNameProfile
        {
            CustomText = "{48:80}星|枢=100% [萌新]",
            SolidColor = "",
            GradStart = "#FF6FAE",
            GradEnd = "#B173FF",
            GradDirection = 2,
            FontSize = 72,
            Pattern = 2,
            Effects = "b,u,strike",
        };
        string blob = orig.Serialize();
        ColorNameProfile restored = ColorNameProfile.Deserialize(blob);
        Check(restored.CustomText == orig.CustomText, "roundtrip preserves | = % and segments: " + restored.CustomText);
        Check(restored.GradStart == "#FF6FAE" && restored.GradEnd == "#B173FF", "roundtrip preserves gradient");
        Check(restored.GradDirection == 2 && restored.FontSize == 72 && restored.Pattern == 2, "roundtrip preserves numeric settings");
        Check(restored.Effects == "b,u,strike", "roundtrip preserves canonical effects: " + restored.Effects);

        // Per-UID isolation & account switching & monotonic Version
        var mem = new Dictionary<string, string>(StringComparer.Ordinal);
        int saves = 0;
        ColorNameProfileStore.ConfigureStorageForTests(
            k => mem.TryGetValue(k, out string v) ? v : string.Empty,
            (k, v) => mem[k] = v,
            k => mem.Remove(k),
            () => saves++);

        int v0 = ColorNameProfileStore.Version;
        Check(ColorNameProfileStore.SyncActiveAccount(1001L, "一号玩家"), "sync UID 1001");
        int v1 = ColorNameProfileStore.Version;
        Check(v1 > v0, "version incremented on login");
        Check(!ColorNameProfileStore.HasActiveCustomStyle, "fresh account has no custom style");

        ColorNameProfileStore.MutateAndSave(p =>
        {
            p.SolidColor = "#FF6FAE";
            p.FontSize = 88;
        });
        int v2 = ColorNameProfileStore.Version;
        Check(v2 > v1 && saves > 0, "MutateAndSave persists and bumps version");
        Check(ColorNameProfileStore.HasActiveCustomStyle, "UID 1001 custom style active");
        Check(ColorNameProfileStore.UbbFull.Contains("[size=88]") && !ColorNameProfileStore.UbbCompact.Contains("[size="),
            "compiled UbbFull has size and UbbCompact strips size");

        // Switch to UID 2002 -> isolated profile!
        Check(ColorNameProfileStore.SyncActiveAccount(2002L, "[color=#00FF00]二号玩家[/color]"), "switch to UID 2002");
        Check(ColorNameProfileStore.ActiveUid == 2002L && ColorNameProfileStore.ActivePlainNick == "二号玩家",
            "UID 2002 nick stripped cleanly");
        Check(!ColorNameProfileStore.HasActiveCustomStyle && ColorNameProfileStore.Current.SolidColor == string.Empty,
            "UID 2002 does NOT inherit UID 1001 style");

        // Switch back to UID 1001 -> reloads saved profile!
        Check(ColorNameProfileStore.SyncActiveAccount(1001L, "一号玩家"), "switch back to UID 1001");
        Check(ColorNameProfileStore.Current.SolidColor == "#FF6FAE" && ColorNameProfileStore.Current.FontSize == 88,
            "UID 1001 profile reloaded from storage");

        // Logout -> resets safely
        Check(ColorNameProfileStore.SyncActiveAccount(0L, string.Empty), "logout clears active account");
        Check(ColorNameProfileStore.ActiveUid == 0L && !ColorNameProfileStore.HasActiveCustomStyle, "logout clears active style");

        // ResetCurrent clears storage
        Check(ColorNameProfileStore.SyncActiveAccount(1001L, "一号玩家"), "re-login UID 1001");
        ColorNameProfileStore.ResetCurrent();
        Check(!ColorNameProfileStore.HasActiveCustomStyle && !mem.ContainsKey(ColorNameProfileStore.BuildStorageKey(1001L)),
            "ResetCurrent removes stored key");
    }

    private static void TestColorNamePolicyBackwardCompatibility()
    {
        Check(!ColorNamePolicy.ContainsRichTags("[萌新]张三"), "policy plain bracket check");
        Check(ColorNamePolicy.StripRichTags("[color=#FF69B4]古明地猫耳[/color]") == "古明地猫耳", "policy strip check");
        Check(ColorNamePolicy.TruncatePreservingUbb("[color=#FF69B4]一二三四五六七八[/color]", 14) == "[color=#FF69B4]一二三四五六七[/color]",
            "policy truncate check");
        Check(ColorNamePolicy.FormatForUnityRichText("[color=#80FF69B4]猫耳[/color]", 7) == "<color=#FF69B480>猫耳</color>",
            "policy FormatForUnityRichText handles FairyGUI #AARRGGBB cleanly");
        ColorNamePolicy.EvaluatePresetColorAt(2, 0.25d, out byte r, out byte g, out byte b);
        Check((r | g | b) != 0, "policy EvaluatePresetColorAt returns bright color");
    }
}
