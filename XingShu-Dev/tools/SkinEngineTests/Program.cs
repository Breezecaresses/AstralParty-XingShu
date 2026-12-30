using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using XingShuRuntime.SkinEngine;

internal static class Program
{
    private static int _passed;

    private static void Check(bool cond, string label)
    {
        if (!cond) throw new Exception("FAIL: " + label);
        _passed++;
        Console.WriteLine("PASS: " + label);
    }

    private static void Main()
    {
        TestPathSecurity();
        TestNativeSkinJsonAndRegistry();
        TestAtlasMetaPagesAndNegativePivot();
        TestPlaybackClockHitCuesAndTimeout();
        TestDiceVariantSelection();
        TestWavDecoderAllFormats();
        TestRealWorldContentPatcherPacks();
        Console.WriteLine($"\nALL {_passed} SKIN ENGINE TESTS PASSED!");
    }

    private static void TestPathSecurity()
    {
        string root = Path.Combine(Path.GetTempPath(), "xs_skin_test_root");
        Check(SkinPathSecurity.TryResolveSafePath(root, "assets/idle.png", out string okPath)
            && okPath.EndsWith("idle.png", StringComparison.OrdinalIgnoreCase), "safe relative path resolves");
        Check(!SkinPathSecurity.TryResolveSafePath(root, "../escape.png", out _), "parent traversal rejected");
        Check(!SkinPathSecurity.TryResolveSafePath(root, "a/../../escape.png", out _), "nested parent traversal rejected");
        Check(!SkinPathSecurity.TryResolveSafePath(root, "/etc/passwd", out _), "unix absolute path rejected");
        Check(!SkinPathSecurity.TryResolveSafePath(root, @"C:\Windows\win.ini", out _), "windows drive path rejected");
        Check(!SkinPathSecurity.TryResolveSafePath(root, @"\\server\share\a.png", out _), "UNC path rejected");
        Check(!SkinPathSecurity.TryResolveSafePath(root, "a\0b.png", out _), "NUL byte rejected");
        Check(SkinPathSecurity.DeriveHeroIdFromSkinId(100115001) == 115, "skinId 100115001 -> hero 115");
        Check(SkinPathSecurity.DeriveHeroIdFromSkinId(100307001) == 307, "skinId 100307001 -> hero 307");
    }

    private static void TestNativeSkinJsonAndRegistry()
    {
        string root = Path.Combine(Path.GetTempPath(), "xs_skin_native");
        string json = @"{
            ""schemaVersion"": ""xingshu-skin/1.0"",
            ""id"": ""xingshu.skin.murasame.v2"",
            ""name"": ""丛雨精细皮肤"",
            ""version"": ""2.0.0"",
            ""priority"": 100,
            ""options"": { ""EnableDynamicCards"": false },
            ""entries"": [
                { ""kind"": ""Texture"", ""target"": ""UT_Hero_Card_115"", ""file"": ""textures/card.png"", ""autoSfw"": true },
                { ""kind"": ""CardVideoFull"", ""target"": ""UT_HandCard_10001"", ""file"": ""cards/10001.usm"", ""when"": { ""EnableDynamicCards"": ""true"" } },
                { ""kind"": ""CharacterAnim"", ""skinId"": 100115001, ""clip"": ""Idle"", ""atlas"": ""anims/Idle.atlas.json"", ""fps"": 60, ""scale"": 0.84, ""pivotX"": 0.5, ""pivotY"": 0.0, ""loop"": true },
                { ""kind"": ""CharacterAnim"", ""skinId"": 100115001, ""clip"": ""Fight-iaido"", ""triggerPhase"": ""DefenderChosen"", ""battleRole"": ""Attacker"", ""atlas"": ""anims/Iaido.atlas.json"", ""fps"": 60, ""scale"": 1.0, ""loop"": false, ""respectTimeScale"": false, ""completeBeforeYield"": true, ""holdAfter"": true, ""hitCues"": [
                    { ""time"": 0.06, ""audio"": ""audio/draw.wav"", ""volume"": 0.9 },
                    { ""time"": 0.45, ""audio"": ""audio/slash.wav"", ""victimPlayHit"": true, ""victimKnockback"": 0.6, ""victimFlash"": ""#FF3044"", ""cameraShake"": 0.12 }
                ]},
                { ""kind"": ""Audio"", ""event"": ""Voice_115_atk_01"", ""file"": """" },
                { ""kind"": ""VfxTexture"", ""skinId"": 100115001, ""target"": ""115-Fight-bg*"", ""hide"": true }
            ]
        }";

        SkinPackManifest pack = SkinPackParser.ParseNativeJson(root, json);
        Check(string.IsNullOrEmpty(pack.LoadError), "native skin.json parses cleanly");
        Check(pack.Textures.Count == 1, "When-gated dynamic card skipped when option=false");
        Check(pack.Animations.Count == 2, "native pack loads 2 animation rules");
        Check(pack.Animations[1].HitCues.Length == 2 && pack.Animations[1].HitCues[1].VictimFlash, "native HitCues parse flash hex and knockback");
        Check(pack.Audios.Count == 1 && pack.Audios[0].IsMute, "empty Audio file parses as mute rule");

        var reg = new SkinRegistry();
        reg.Rebuild(new[] { pack });
        Check(reg.TryGetTexture("UT_Hero_Card_115_sfw", out _), "AutoSfw resolves _sfw texture fallback");
        Check(reg.TryGetAnimation(100115001, "Idle", out var idleRule) && Math.Abs(idleRule.Scale - 0.84f) < 0.001f, "registry resolves board Idle with scale 0.84");
        Check(reg.TryGetPhaseAnimation(100115001, SkinTriggerPhase.DefenderChosen, out var phaseRule) && phaseRule.CompleteBeforeYield, "registry resolves DefenderChosen phase rule");
        Check(reg.TryMatchVfx(100115001, "115-Fight-bg-front", out var vfxRule) && vfxRule.Hide, "VfxTexture wildcard prefix matches cleanly");
    }

    private static void TestAtlasMetaPagesAndNegativePivot()
    {
        string atlasJson = @"{
            ""meta"": {
                ""app"": ""AstralParty.Toys.SpriteAtlasPacker"",
                ""image"": ""Fight-iaido_p0.png"",
                ""size"": { ""w"": 2032, ""h"": 1808 },
                ""pages"": [
                    { ""image"": ""Fight-iaido_p0.png"", ""w"": 2032, ""h"": 1808 },
                    { ""image"": ""Fight-iaido_p1.png"", ""w"": 2032, ""h"": 2048 }
                ]
            },
            ""frames"": [
                { ""filename"": ""0000"", ""page"": 0, ""frame"": { ""x"": 2, ""y"": 2, ""w"": 289, ""h"": 358 }, ""pivot"": { ""x"": 0.45329, ""y"": -0.6045 } },
                { ""filename"": ""0001"", ""page"": 1, ""frame"": { ""x"": 10, ""y"": 20, ""w"": 745, ""h"": 375 }, ""pivot"": { ""x"": -4.037, ""y"": 0.10133 } }
            ]
        }";

        SkinAtlasData atlas = SkinPackParser.ParseAtlasJson(@"C:\packs\anims\Fight-iaido.atlas.json", atlasJson);
        Check(atlas != null && atlas.Pages.Length == 2, "meta.pages extracts 2 atlas sheets");
        Check(atlas.Frames.Length == 2 && atlas.Frames[1].Page == 1, "frame page index preserved");
        Check(atlas.Frames[0].HasPivot && Math.Abs(atlas.Frames[0].PivotY - (-0.6045f)) < 0.0001f, "negative Y pivot preserved accurately");
        Check(atlas.Frames[1].HasPivot && Math.Abs(atlas.Frames[1].PivotX - (-4.037f)) < 0.0001f, "negative X off-body pivot preserved accurately");
    }

    private static void TestPlaybackClockHitCuesAndTimeout()
    {
        var frames = new SkinAtlasFrame[60];
        for (int i = 0; i < 60; i++) frames[i] = new SkinAtlasFrame { Width = 100, Height = 100 };
        var atlas = new SkinAtlasData { Pages = new[] { "p0.png" }, Frames = frames, DefaultFps = 60f };
        var rule = new SkinAnimRule
        {
            ClipName = "Fight-iaido",
            FrameRate = 60f,
            Loop = false,
            RespectTimeScale = false,
            CompleteBeforeYield = true,
            HoldAfter = true,
            HitCues = new[]
            {
                new SkinHitCue { Time = 0.06f, AudioPath = "draw.wav" },
                new SkinHitCue { Time = 0.45f, AudioPath = "slash.wav", VictimPlayHit = true },
                new SkinHitCue { Time = 0.90f, AudioPath = "zan.wav", CameraShake = 0.3f },
            },
        };

        var state = new SkinAnimPlaybackState(rule, atlas);
        var fired = new List<SkinHitCue>();
        // Simulate 10x game speedhack (scaledDt=0.5f) while real time is 1/60s (~0.01667s)
        for (int step = 0; step < 30; step++)
        {
            state.Advance(0.5f, 1f / 60f, fired);
        }
        Check(Math.Abs(state.ElapsedSeconds - 0.5f) < 0.01f, "RespectTimeScale=false ignores 10x scaledDt");
        Check(fired.Count == 2 && fired[0].AudioPath == "draw.wav" && fired[1].AudioPath == "slash.wav", "HitCues fire monotonically at exact timestamps");
        Check(state.IsHoldingYield, "CompleteBeforeYield holds while animation incomplete");

        // Finish remaining 0.55s
        for (int step = 0; step < 35; step++)
        {
            state.Advance(0.5f, 1f / 60f, fired);
        }
        Check(fired.Count == 3 && fired[2].AudioPath == "zan.wav", "final HitCue fires exactly once (zero duplicates)");
        Check(state.Completed && !state.IsHoldingYield && state.ShouldStayOnFinalFrame && state.CurrentFrameIndex == 59,
            "completed playback releases yield and holds final frame when HoldAfter=true");
    }

    private static void TestDiceVariantSelection()
    {
        var rule = new SkinVideoRule
        {
            TargetKey = "VFight_307_00_01",
            Variants = new[]
            {
                new SkinVideoVariant { MaxDice = 2, Weight = 1f, FullPath = "light.usm" },
                new SkinVideoVariant { MinDice = 4, Weight = 1f, FullPath = "heavy.usm" },
                new SkinVideoVariant { Weight = 3f, FullPath = "fallback_light.usm" },
                new SkinVideoVariant { Weight = 4f, FullPath = "fallback_heavy.usm" },
            },
        };

        Check(SkinVariantSelector.Select(rule, 2, 0.9)?.FullPath == "light.usm", "dice=2 prefers bounded MaxDice=2 over unbounded fallback");
        Check(SkinVariantSelector.Select(rule, 5, 0.1)?.FullPath == "heavy.usm", "dice=5 prefers bounded MinDice=4 over unbounded fallback");
        Check(SkinVariantSelector.Select(rule, 3, 0.2)?.FullPath == "fallback_light.usm", "dice=3 uses weighted fallback bucket 1");
        Check(SkinVariantSelector.Select(rule, 3, 0.8)?.FullPath == "fallback_heavy.usm", "dice=3 uses weighted fallback bucket 2");
    }

    private static void TestWavDecoderAllFormats()
    {
        byte[] wav16 = BuildTestWav(1, 2, 48000, 16, new byte[] { 0x00, 0x10, 0x00, 0x20, 0x00, 0x30, 0x00, 0x40 }, addJunkChunk: true);
        Check(SkinWavDecoder.TryDecode(wav16, out SkinPcmAudio pcm16, out string err16)
            && pcm16.SampleRate == 48000 && pcm16.Channels == 2 && pcm16.Pcm16Bytes.Length == 8,
            "WAV 16-bit PCM with JUNK chunk decodes cleanly: " + err16);

        byte[] floatBytes = new byte[8];
        Buffer.BlockCopy(BitConverter.GetBytes(0.5f), 0, floatBytes, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(-1.0f), 0, floatBytes, 4, 4);
        byte[] wavFloat = BuildTestWav(3, 1, 44100, 32, floatBytes, addJunkChunk: false);
        Check(SkinWavDecoder.TryDecode(wavFloat, out SkinPcmAudio pcmF, out _)
            && pcmF.Pcm16Bytes.Length == 4,
            "WAV 32-bit IEEE float normalizes to 16-bit PCM");

        byte[] scaled = SkinWavDecoder.ScalePcm16Volume(pcm16.Pcm16Bytes, 0.5f);
        short s0 = (short)(scaled[0] | (scaled[1] << 8));
        Check(s0 == 0x0800, "PCM16 software volume scaling accurate (0x1000 * 0.5 == 0x0800)");
        Check(!SkinWavDecoder.TryDecode(Encoding.ASCII.GetBytes("NOT_A_WAV_FILE_HEADER_123456789012345678901234567890"), out _, out _),
            "corrupted WAV rejected cleanly");
    }

    private static void TestRealWorldContentPatcherPacks()
    {
        string scratch = @"C:\Users\76501\.gemini\antigravity\brain\651af4ee-0903-490d-a710-55edae8ca12b\scratch\analyze_mods";
        string dsPath = Path.Combine(scratch, "deepseek_content.json");
        string muPath = Path.Combine(scratch, "murasame307_content.json");

        if (File.Exists(dsPath))
        {
            var ds = SkinPackParser.ParseContentPatcherJson(@"C:\packs\Char.Deepseek", "", File.ReadAllText(dsPath, Encoding.UTF8));
            Check(string.IsNullOrEmpty(ds.LoadError) && ds.Animations.Count == 24 && ds.Textures.Count == 13 && ds.Videos.Count == 1,
                $"real Char.Deepseek content.json parsed ({ds.Animations.Count} anims, {ds.Textures.Count} tex, {ds.Videos.Count} video)");
        }
        if (File.Exists(muPath))
        {
            var mu = SkinPackParser.ParseContentPatcherJson(@"C:\packs\Char.Murasame", "", File.ReadAllText(muPath, Encoding.UTF8));
            Check(string.IsNullOrEmpty(mu.LoadError) && mu.Animations.Count == 38 && mu.Audios.Count == 30 && mu.Videos.Count == 3 && mu.VfxRules.Count == 4,
                $"real char_murasame_307 content.json parsed ({mu.Animations.Count} anims, {mu.Audios.Count} audio, {mu.Videos.Count} video, {mu.VfxRules.Count} vfx)");
            var reg = new SkinRegistry();
            reg.Rebuild(new[] { mu });
            Check(reg.TryGetPhaseAnimation(100307001, SkinTriggerPhase.DefenderChosen, out var iaido) && iaido.HitCues.Length == 9 && iaido.CompleteBeforeYield && !iaido.RespectTimeScale,
                "real murasame_307 DefenderChosen iaido has all 9 HitCues + CompleteBeforeYield + wall-clock");
            Check(reg.TryGetVideo("VFight_307_00_01", out var vf) && vf.Variants.Length == 14 && vf.Foreground && vf.WaitForPhaseAnim,
                "real murasame_307 VFight_307_00_01 has 14 dice variants + Foreground + WaitForPhaseAnim");
        }

        // SkinEffectPreset native JSON parsing & registry resolution
        string presetJson = @"{
          ""schemaVersion"": ""xingshu-skin/1.0"",
          ""id"": ""test.preset.dragon"",
          ""name"": ""Dragon Preset Test"",
          ""priority"": 100,
          ""entries"": [
            {
              ""kind"": ""SkinEffectPreset"",
              ""skinId"": 100115001,
              ""fromSkinId"": 100115004,
              ""copyFightBackGround"": true,
              ""copyFightBgm"": true,
              ""copySoundBanks"": true,
              ""copyMoveVfx"": false
            }
          ]
        }";
        var presetPack = SkinPackParser.ParseNativeJson(@"C:\packs\preset", presetJson);
        Check(string.IsNullOrEmpty(presetPack.LoadError) && presetPack.EffectPresets.Count == 1,
            "native SkinEffectPreset parsed cleanly");
        var presetReg = new SkinRegistry();
        presetReg.Rebuild(new[] { presetPack });
        Check(presetReg.EffectPresetCount == 1
            && presetReg.TryGetEffectPreset(100115001, out var epRule)
            && epRule.FromSkinId == 100115004
            && epRule.CopyFightBackGround && epRule.CopyFightBgm && epRule.CopySoundBanks && !epRule.CopyMoveVfx,
            "SkinRegistry resolves SkinEffectPreset 100115001 <- 100115004");

        // 8. AmbientVfx & HitCue VFX fields
        string vfxJson = @"{
            ""id"": ""vfx.test"",
            ""name"": ""VFX Test"",
            ""entries"": [
                { ""kind"": ""AmbientVfx"", ""skinId"": 100115001, ""scope"": ""battle"", ""mode"": ""petals"", ""file"": ""vfx/petal.png"", ""count"": 12, ""scale"": 0.45 },
                { ""kind"": ""CharacterAnim"", ""skinId"": 100115001, ""clip"": ""Fight-attack"", ""atlas"": ""anims/a.atlas.json"",
                  ""hitCues"": [{ ""time"": 0.25, ""vfx"": ""vfx/slash.png"", ""vfxTarget"": ""between"", ""vfxScale"": 1.4, ""vfxBurst"": ""vfx/petal.png"", ""vfxBurstCount"": 10 }] }
            ]
        }";
        SkinPackManifest vfxPack = SkinPackParser.ParseNativeJson(@"C:\packs\vfx", vfxJson);
        Check(vfxPack.AmbientVfxs.Count == 1 && vfxPack.AmbientVfxs[0].Mode == "petals" && vfxPack.AmbientVfxs[0].Count == 12,
            "ParseNativeJson parses AmbientVfx rule");
        Check(vfxPack.Animations.Count == 1 && vfxPack.Animations[0].HitCues.Length == 1
            && vfxPack.Animations[0].HitCues[0].VfxPath.EndsWith("slash.png", StringComparison.OrdinalIgnoreCase)
            && vfxPack.Animations[0].HitCues[0].VfxBurstCount == 10,
            "ParseNativeJson parses HitCue VFX burst fields");
        var vfxReg = new SkinRegistry();
        vfxReg.Rebuild(new[] { vfxPack });
        Check(vfxReg.AmbientVfxCount == 1 && vfxReg.GetAmbientVfxsForSkin(100115001).Count == 1,
            "SkinRegistry indexes AmbientVfx rules by skinId");

        var battleAnims = new List<SkinAnimRule>();
        var boardAnims = new List<SkinAnimRule>();
        var worldTex = new List<string>();
        var vfxSprites = new List<string>();
        var bgmPaths = new List<string>();
        vfxReg.CollectPrewarmTargetsForSkin(100115001, battleAnims, boardAnims, worldTex, vfxSprites, bgmPaths);
        Check(battleAnims.Count == 1 && vfxSprites.Count == 2,
            "CollectPrewarmTargetsForSkin gathers battle anims and deduplicated VFX sprites");
    }

    private static byte[] BuildTestWav(ushort fmt, ushort ch, int sr, ushort bits, byte[] payload, bool addJunkChunk)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.ASCII);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(0);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        if (addJunkChunk)
        {
            bw.Write(Encoding.ASCII.GetBytes("JUNK"));
            bw.Write(4);
            bw.Write(new byte[] { 1, 2, 3, 4 });
        }
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write(fmt);
        bw.Write(ch);
        bw.Write(sr);
        bw.Write(sr * ch * (bits / 8));
        bw.Write((ushort)(ch * (bits / 8)));
        bw.Write(bits);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(payload.Length);
        bw.Write(payload);
        byte[] bytes = ms.ToArray();
        byte[] riffSize = BitConverter.GetBytes(bytes.Length - 8);
        Buffer.BlockCopy(riffSize, 0, bytes, 4, 4);
        return bytes;
    }
}
