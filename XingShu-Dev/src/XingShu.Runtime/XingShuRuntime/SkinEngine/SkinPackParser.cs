using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using XingShu.Bridge;

namespace XingShuRuntime.SkinEngine
{
    /// <summary>
    /// Zero-dependency parser for both XingShu Native skin packs (<c>skin.json</c>)
    /// and ContentPatcher-compatible packs (<c>manifest.json</c> + <c>content.json</c>),
    /// plus multi-page sprite atlas metadata (<c>*.atlas.json</c>).
    /// Pure C# (no UnityEngine dependency) so it runs identically in unit tests, PC, and Android IL2CPP.
    /// </summary>
    public static class SkinPackParser
    {
        public static SkinPackManifest LoadPackDirectory(string packDirectory, Dictionary<string, bool> enabledOverrides = null)
        {
            if (string.IsNullOrEmpty(packDirectory) || !Directory.Exists(packDirectory))
            {
                return null;
            }

            string nativePath = Path.Combine(packDirectory, "skin.json");
            if (File.Exists(nativePath))
            {
                return ParseNativePack(packDirectory, nativePath, enabledOverrides);
            }

            string cpContentPath = Path.Combine(packDirectory, "content.json");
            if (File.Exists(cpContentPath))
            {
                string cpManifestPath = Path.Combine(packDirectory, "manifest.json");
                return ParseContentPatcherPack(packDirectory, cpManifestPath, cpContentPath, enabledOverrides);
            }

            return null;
        }

        public static SkinPackManifest ParseNativeJson(string rootDirectory, string jsonText, Dictionary<string, string> configOverrides = null)
        {
            var pack = new SkinPackManifest
            {
                RootDirectory = rootDirectory ?? string.Empty,
                Format = SkinPackFormat.XingShuNative,
            };

            if (string.IsNullOrEmpty(jsonText))
            {
                pack.LoadError = "skin.json 内容为空";
                return pack;
            }

            if (!(BridgeJson.Parse(StripUtf8BomAndComments(jsonText)) is Dictionary<string, object> root))
            {
                pack.LoadError = "skin.json 不是有效的 JSON 对象";
                return pack;
            }

            string folderName = Path.GetFileName(rootDirectory?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) ?? "skin");
            pack.Id = ReadString(root, "id", "UniqueID") ?? folderName;
            pack.Name = ReadString(root, "name", "Name") ?? pack.Id;
            pack.Version = ReadString(root, "version", "Version") ?? "1.0.0";
            pack.Author = ReadString(root, "author", "Author") ?? string.Empty;
            pack.Priority = ReadInt(root, 0, "priority", "Priority");
            pack.Enabled = ReadBool(root, true, "enabledByDefault", "enabled");

            if (TryGetDict(root, out var optDict, "options", "Options", "ConfigSchema"))
            {
                foreach (var kv in optDict)
                {
                    if (kv.Value is Dictionary<string, object> schemaObj)
                    {
                        string defVal = ReadScalarAsString(schemaObj, "Default", "default");
                        if (defVal != null) pack.Options[kv.Key] = defVal;
                    }
                    else
                    {
                        string scalar = ScalarToString(kv.Value);
                        if (scalar != null) pack.Options[kv.Key] = scalar;
                    }
                }
            }
            ApplyOptionOverrides(pack.Options, configOverrides);

            if (TryGetList(root, out var entries, "entries", "Entries"))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (!(entries[i] is Dictionary<string, object> entry)) continue;
                    if (!EvaluateWhenClause(entry, pack.Options)) continue;
                    ParseNativeEntry(pack, entry);
                }
            }

            return pack;
        }

        public static SkinPackManifest ParseContentPatcherJson(
            string rootDirectory,
            string manifestJson,
            string contentJson,
            Dictionary<string, string> configOverrides = null)
        {
            var pack = new SkinPackManifest
            {
                RootDirectory = rootDirectory ?? string.Empty,
                Format = SkinPackFormat.ContentPatcherCompat,
            };

            string folderName = Path.GetFileName(rootDirectory?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) ?? "skin");
            pack.Id = folderName;
            pack.Name = folderName;

            if (!string.IsNullOrEmpty(manifestJson)
                && BridgeJson.Parse(StripUtf8BomAndComments(manifestJson)) is Dictionary<string, object> mDict)
            {
                pack.Id = ReadString(mDict, "UniqueID", "id", "Id") ?? folderName;
                pack.Name = ReadString(mDict, "Name", "name") ?? pack.Id;
                pack.Version = ReadString(mDict, "Version", "version") ?? "1.0.0";
                pack.Author = ReadString(mDict, "Author", "author") ?? string.Empty;
                pack.Priority = ReadInt(mDict, 0, "Priority", "priority");
            }

            if (string.IsNullOrEmpty(contentJson))
            {
                pack.LoadError = "content.json 内容为空";
                return pack;
            }

            if (!(BridgeJson.Parse(StripUtf8BomAndComments(contentJson)) is Dictionary<string, object> cDict))
            {
                pack.LoadError = "content.json 不是有效的 JSON 对象";
                return pack;
            }

            if (TryGetDict(cDict, out var schemaDict, "ConfigSchema"))
            {
                foreach (var kv in schemaDict)
                {
                    if (kv.Value is Dictionary<string, object> item)
                    {
                        string defVal = ReadScalarAsString(item, "Default", "default");
                        if (defVal != null) pack.Options[kv.Key] = defVal;
                    }
                }
            }
            ApplyOptionOverrides(pack.Options, configOverrides);

            if (TryGetList(cDict, out var changes, "Changes", "changes"))
            {
                for (int i = 0; i < changes.Count; i++)
                {
                    if (!(changes[i] is Dictionary<string, object> ch)) continue;
                    if (!EvaluateWhenClause(ch, pack.Options)) continue;
                    ParseContentPatcherChange(pack, ch);
                }
            }

            return pack;
        }

        public static SkinAtlasData ParseAtlasFile(string atlasFullPath)
        {
            if (string.IsNullOrEmpty(atlasFullPath) || !File.Exists(atlasFullPath))
            {
                return null;
            }
            string json = File.ReadAllText(atlasFullPath, Encoding.UTF8);
            return ParseAtlasJson(atlasFullPath, json);
        }

        public static SkinAtlasData ParseAtlasJson(string atlasFullPath, string jsonText)
        {
            if (string.IsNullOrEmpty(jsonText)) return null;
            if (!(BridgeJson.Parse(StripUtf8BomAndComments(jsonText)) is Dictionary<string, object> root))
            {
                return null;
            }

            // Check both top-level and meta block (AstralParty.Toys.SpriteAtlasPacker stores image/size/pages inside meta).
            Dictionary<string, object> metaObj = null;
            TryGetDict(root, out metaObj, "meta", "Meta");

            string atlasDir = string.IsNullOrEmpty(atlasFullPath) ? string.Empty : (Path.GetDirectoryName(atlasFullPath) ?? string.Empty);
            var atlas = new SkinAtlasData
            {
                AtlasFilePath = atlasFullPath ?? string.Empty,
                AtlasDirectory = atlasDir,
                DefaultFps = ReadFloat(root, metaObj != null ? ReadFloat(metaObj, 30f, "fps", "Fps", "frameRate", "FrameRate") : 30f, "fps", "Fps", "frameRate", "FrameRate"),
                PageWidth = ReadInt(root, 0, "pageWidth", "PageWidth", "width", "Width"),
                PageHeight = ReadInt(root, 0, "pageHeight", "PageHeight", "height", "Height"),
                TopLeftOrigin = !string.Equals(ReadString(root, "origin", "Origin"), "bottom-left", StringComparison.OrdinalIgnoreCase),
            };
            if (metaObj != null && TryGetDict(metaObj, out var sizeObj, "size", "Size"))
            {
                if (atlas.PageWidth <= 0) atlas.PageWidth = ReadInt(sizeObj, 0, "w", "W", "width", "Width");
                if (atlas.PageHeight <= 0) atlas.PageHeight = ReadInt(sizeObj, 0, "h", "H", "height", "Height");
            }

            // Parse pages from root.pages OR meta.pages OR single image/texture
            var pages = new List<string>();
            List<object> pageList = null;
            if (!TryGetList(root, out pageList, "pages", "Pages", "textures", "Textures") && metaObj != null)
            {
                TryGetList(metaObj, out pageList, "pages", "Pages", "textures", "Textures");
            }

            if (pageList != null && pageList.Count > 0)
            {
                for (int i = 0; i < pageList.Count; i++)
                {
                    if (pageList[i] is string ps && !string.IsNullOrEmpty(ps))
                    {
                        pages.Add(ps);
                    }
                    else if (pageList[i] is Dictionary<string, object> po)
                    {
                        string pf = ReadString(po, "file", "File", "path", "Path", "texture", "Texture", "image", "Image");
                        if (!string.IsNullOrEmpty(pf)) pages.Add(pf);
                        if (atlas.PageWidth <= 0) atlas.PageWidth = ReadInt(po, 0, "width", "Width", "w");
                        if (atlas.PageHeight <= 0) atlas.PageHeight = ReadInt(po, 0, "height", "Height", "h");
                    }
                }
            }
            else
            {
                string singleTex = ReadString(root, "texture", "Texture", "image", "Image", "page", "Page");
                if (string.IsNullOrEmpty(singleTex) && metaObj != null)
                {
                    singleTex = ReadString(metaObj, "image", "Image", "texture", "Texture", "file", "File");
                }
                if (!string.IsNullOrEmpty(singleTex))
                {
                    pages.Add(singleTex);
                }
                else if (!string.IsNullOrEmpty(atlasFullPath))
                {
                    string fileName = Path.GetFileName(atlasFullPath);
                    if (fileName.EndsWith(".atlas.json", StringComparison.OrdinalIgnoreCase))
                    {
                        string stem = fileName.Substring(0, fileName.Length - ".atlas.json".Length);
                        pages.Add(stem + ".png");
                    }
                }
            }
            atlas.Pages = pages.ToArray();

            // Parse frames: supports array of frame objects (both flat x/y/w/h and nested rect/frame + pivot)
            var frames = new List<SkinAtlasFrame>();
            if (TryGetList(root, out var frameList, "frames", "Frames"))
            {
                for (int i = 0; i < frameList.Count; i++)
                {
                    if (!(frameList[i] is Dictionary<string, object> fo)) continue;
                    var f = new SkinAtlasFrame
                    {
                        Page = ReadInt(fo, 0, "page", "Page", "pageIndex", "PageIndex"),
                    };

                    if (TryGetDict(fo, out var rectObj, "rect", "Rect", "frame", "Frame"))
                    {
                        f.X = ReadInt(rectObj, 0, "x", "X");
                        f.Y = ReadInt(rectObj, 0, "y", "Y");
                        f.Width = ReadInt(rectObj, 0, "w", "W", "width", "Width");
                        f.Height = ReadInt(rectObj, 0, "h", "H", "height", "Height");
                    }
                    else
                    {
                        f.X = ReadInt(fo, 0, "x", "X");
                        f.Y = ReadInt(fo, 0, "y", "Y");
                        f.Width = ReadInt(fo, 0, "w", "W", "width", "Width");
                        f.Height = ReadInt(fo, 0, "h", "H", "height", "Height");
                    }

                    if (TryGetDict(fo, out var pivObj, "pivot", "Pivot"))
                    {
                        f.HasPivot = true;
                        f.PivotX = ReadFloat(pivObj, 0.5f, "x", "X");
                        f.PivotY = ReadFloat(pivObj, 0f, "y", "Y");
                    }
                    else if (HasAnyKey(fo, "pivotX", "PivotX", "pivotY", "PivotY"))
                    {
                        f.HasPivot = true;
                        f.PivotX = ReadFloat(fo, 0.5f, "pivotX", "PivotX");
                        f.PivotY = ReadFloat(fo, 0f, "pivotY", "PivotY");
                    }

                    if (f.Width > 0 && f.Height > 0)
                    {
                        frames.Add(f);
                    }
                }
            }
            atlas.Frames = frames.ToArray();
            return atlas;
        }

        private static SkinPackManifest ParseNativePack(string packDirectory, string nativePath, Dictionary<string, bool> enabledOverrides)
        {
            try
            {
                string json = File.ReadAllText(nativePath, Encoding.UTF8);
                var cfg = ReadConfigJsonOverrides(packDirectory);
                var pack = ParseNativeJson(packDirectory, json, cfg);
                ApplyEnabledOverride(pack, enabledOverrides);
                return pack;
            }
            catch (Exception ex)
            {
                return new SkinPackManifest
                {
                    Id = Path.GetFileName(packDirectory),
                    Name = Path.GetFileName(packDirectory),
                    RootDirectory = packDirectory,
                    Enabled = false,
                    LoadError = "解析 skin.json 失败: " + ex.Message,
                };
            }
        }

        private static SkinPackManifest ParseContentPatcherPack(
            string packDirectory,
            string manifestPath,
            string contentPath,
            Dictionary<string, bool> enabledOverrides)
        {
            try
            {
                string manifestJson = File.Exists(manifestPath) ? File.ReadAllText(manifestPath, Encoding.UTF8) : string.Empty;
                string contentJson = File.ReadAllText(contentPath, Encoding.UTF8);
                var cfg = ReadConfigJsonOverrides(packDirectory);
                var pack = ParseContentPatcherJson(packDirectory, manifestJson, contentJson, cfg);
                ApplyEnabledOverride(pack, enabledOverrides);
                return pack;
            }
            catch (Exception ex)
            {
                return new SkinPackManifest
                {
                    Id = Path.GetFileName(packDirectory),
                    Name = Path.GetFileName(packDirectory),
                    RootDirectory = packDirectory,
                    Enabled = false,
                    Format = SkinPackFormat.ContentPatcherCompat,
                    LoadError = "解析 content.json 失败: " + ex.Message,
                };
            }
        }

        private static Dictionary<string, string> ReadConfigJsonOverrides(string packDirectory)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string cfgPath = Path.Combine(packDirectory, "config.json");
                if (!File.Exists(cfgPath)) return result;
                string raw = File.ReadAllText(cfgPath, Encoding.UTF8);
                if (BridgeJson.Parse(StripUtf8BomAndComments(raw)) is Dictionary<string, object> dict)
                {
                    foreach (var kv in dict)
                    {
                        string val = ScalarToString(kv.Value);
                        if (val != null) result[kv.Key] = val;
                    }
                }
            }
            catch { }
            return result;
        }

        private static void ApplyOptionOverrides(Dictionary<string, string> options, Dictionary<string, string> overrides)
        {
            if (overrides == null) return;
            foreach (var kv in overrides)
            {
                options[kv.Key] = kv.Value;
            }
        }

        private static void ApplyEnabledOverride(SkinPackManifest pack, Dictionary<string, bool> enabledOverrides)
        {
            if (pack == null || enabledOverrides == null) return;
            if (enabledOverrides.TryGetValue(pack.Id, out bool enabled))
            {
                pack.Enabled = enabled;
            }
        }

        private static bool EvaluateWhenClause(Dictionary<string, object> entry, Dictionary<string, string> options)
        {
            if (!TryGetDict(entry, out var whenDict, "when", "When"))
            {
                return true;
            }

            foreach (var kv in whenDict)
            {
                string expected = ScalarToString(kv.Value) ?? string.Empty;
                options.TryGetValue(kv.Key, out string actual);
                actual = actual ?? string.Empty;
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return true;
        }

        private static void ParseNativeEntry(SkinPackManifest pack, Dictionary<string, object> entry)
        {
            string kind = (ReadString(entry, "kind", "Kind", "type", "Type") ?? string.Empty).Trim();
            if (string.Equals(kind, "Texture", StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, "BornLand", StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, "CardVideoFull", StringComparison.OrdinalIgnoreCase))
            {
                string target = ReadString(entry, "target", "Target");
                string relFile = ReadString(entry, "file", "File", "fromFile", "FromFile");
                if (string.IsNullOrEmpty(target) || !SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, relFile, out string fullPath))
                {
                    return;
                }
                pack.Textures.Add(new SkinTextureRule
                {
                    PackId = pack.Id,
                    TargetKey = target,
                    FullPath = fullPath,
                    AutoSfw = ReadBool(entry, true, "autoSfw", "AutoSfw"),
                    SelfOnly = ReadBool(entry, false, "selfOnly", "SelfOnly"),
                    IsBornLand = string.Equals(kind, "BornLand", StringComparison.OrdinalIgnoreCase),
                    IsDynamicCardVideo = string.Equals(kind, "CardVideoFull", StringComparison.OrdinalIgnoreCase),
                });
                return;
            }

            if (string.Equals(kind, "CharacterAnim", StringComparison.OrdinalIgnoreCase))
            {
                int skinId = ReadInt(entry, 0, "skinId", "SkinId");
                string clip = ReadString(entry, "clip", "Clip");
                string relAtlas = ReadString(entry, "atlas", "Atlas", "fromFile", "FromFile", "file", "File");
                if (skinId <= 0 || string.IsNullOrEmpty(clip) || !SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, relAtlas, out string atlasPath))
                {
                    return;
                }
                pack.Animations.Add(BuildAnimRule(pack, skinId, clip, atlasPath, entry));
                return;
            }

            if (string.Equals(kind, "Video", StringComparison.OrdinalIgnoreCase))
            {
                string target = ReadString(entry, "target", "Target");
                if (string.IsNullOrEmpty(target)) return;
                pack.Videos.Add(BuildVideoRule(pack, target, ReadInt(entry, 0, "skinId", "SkinId"), entry));
                return;
            }

            if (string.Equals(kind, "Audio", StringComparison.OrdinalIgnoreCase))
            {
                string evt = ReadString(entry, "event", "Event", "target", "Target");
                if (string.IsNullOrEmpty(evt)) return;
                string relFile = ReadString(entry, "file", "File", "fromFile", "FromFile") ?? string.Empty;
                string fullPath = string.Empty;
                if (!string.IsNullOrEmpty(relFile) && !SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, relFile, out fullPath))
                {
                    return;
                }
                pack.Audios.Add(new SkinAudioRule
                {
                    PackId = pack.Id,
                    EventName = evt,
                    FullPath = fullPath,
                    Volume = Clamp(ReadFloat(entry, 1f, "volume", "Volume"), 0f, 2f),
                    SelfOnly = ReadBool(entry, false, "selfOnly", "SelfOnly"),
                });
                return;
            }

            if (string.Equals(kind, "VfxTexture", StringComparison.OrdinalIgnoreCase))
            {
                string target = ReadString(entry, "target", "Target");
                if (string.IsNullOrEmpty(target)) return;
                bool hide = ReadBool(entry, false, "hide", "Hide");
                string relFile = ReadString(entry, "file", "File", "fromFile", "FromFile") ?? string.Empty;
                string fullPath = string.Empty;
                if (!hide && !string.IsNullOrEmpty(relFile) && !SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, relFile, out fullPath))
                {
                    return;
                }
                pack.VfxRules.Add(new SkinVfxRule
                {
                    PackId = pack.Id,
                    SkinId = ReadInt(entry, 0, "skinId", "SkinId"),
                    TargetPattern = target,
                    FullPath = fullPath,
                    Hide = hide,
                });
                return;
            }

            if (string.Equals(kind, "AmbientVfx", StringComparison.OrdinalIgnoreCase))
            {
                int skinId = ReadInt(entry, 0, "skinId", "SkinId");
                string relFile = ReadString(entry, "file", "File", "fromFile", "FromFile") ?? string.Empty;
                if (skinId <= 0 || string.IsNullOrEmpty(relFile)
                    || !SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, relFile, out string fullPath))
                {
                    return;
                }
                pack.AmbientVfxs.Add(new SkinAmbientVfxRule
                {
                    PackId = pack.Id,
                    SkinId = skinId,
                    Scope = (ReadString(entry, "scope", "Scope") ?? "battle").Trim().ToLowerInvariant(),
                    Mode = (ReadString(entry, "mode", "Mode") ?? "petals").Trim().ToLowerInvariant(),
                    FullPath = fullPath,
                    Count = Math.Max(1, Math.Min(36, ReadInt(entry, 14, "count", "Count"))),
                    Scale = Clamp(ReadFloat(entry, 0.55f, "scale", "Scale"), 0.05f, 6f),
                    Speed = Clamp(ReadFloat(entry, 1.0f, "speed", "Speed"), 0.1f, 5f),
                    Alpha = Clamp(ReadFloat(entry, 0.88f, "alpha", "Alpha"), 0.05f, 1f),
                    SortingOffset = ReadInt(entry, 2, "sortingOffset", "SortingOffset"),
                });
                return;
            }

            if (string.Equals(kind, "SkinEffectPreset", StringComparison.OrdinalIgnoreCase))
            {
                int skinId = ReadInt(entry, 0, "skinId", "SkinId");
                int fromSkinId = ReadInt(entry, 0, "fromSkinId", "FromSkinId");
                string bgOverride = ReadString(entry, "fightBackGround", "FightBackGround") ?? string.Empty;
                int? ppOverride = ReadNullableInt(entry, "fightBackGroundPP", "FightBackGroundPP");
                int? bgmOverride = ReadNullableInt(entry, "fightBgm", "FightBgm", "fightBGM", "FightBGM");
                int? moveVfxOverride = ReadNullableInt(entry, "moveVfxId", "MoveVfxId");
                string customBgmRel = ReadString(entry, "customFightBgm", "CustomFightBgm", "customFightBGM", "CustomFightBGM") ?? string.Empty;
                string customBgmFull = string.Empty;
                if (!string.IsNullOrEmpty(customBgmRel))
                {
                    SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, customBgmRel, out customBgmFull);
                }
                if (skinId <= 0 || (fromSkinId <= 0 && string.IsNullOrEmpty(bgOverride) && !ppOverride.HasValue && !bgmOverride.HasValue && !moveVfxOverride.HasValue && string.IsNullOrEmpty(customBgmFull)))
                {
                    return;
                }
                pack.EffectPresets.Add(new SkinEffectPresetRule
                {
                    PackId = pack.Id,
                    SkinId = skinId,
                    FromSkinId = fromSkinId,
                    CopyFightBackGround = ReadBool(entry, true, "copyFightBackGround", "CopyFightBackGround"),
                    CopyFightBgm = ReadBool(entry, true, "copyFightBgm", "CopyFightBgm", "copyFightBGM", "CopyFightBGM"),
                    CopySoundBanks = ReadBool(entry, true, "copySoundBanks", "CopySoundBanks"),
                    CopyMoveVfx = ReadBool(entry, false, "copyMoveVfx", "CopyMoveVfx"),
                    FightBackGroundOverride = bgOverride,
                    FightBackGroundPpOverride = ppOverride,
                    FightBgmOverride = bgmOverride,
                    MoveVfxIdOverride = moveVfxOverride,
                    CustomFightBgmPath = customBgmFull,
                    CustomFightBgmVolume = Clamp(ReadFloat(entry, 0.72f, "customFightBgmVolume", "CustomFightBgmVolume", "bgmVolume", "BgmVolume"), 0f, 1.5f),
                });
            }
        }

        private static void ParseContentPatcherChange(SkinPackManifest pack, Dictionary<string, object> ch)
        {
            if (!ReadBool(ch, true, "Enabled", "enabled")) return;

            string targetRaw = ReadString(ch, "Target", "target");
            if (string.IsNullOrEmpty(targetRaw)) return;

            int colon = targetRaw.IndexOf(':');
            if (colon <= 0 || colon >= targetRaw.Length - 1) return;

            string prefix = targetRaw.Substring(0, colon).Trim();
            string key = targetRaw.Substring(colon + 1).Trim();
            string fromFile = ReadString(ch, "FromFile", "fromFile");

            if (string.Equals(prefix, "Texture", StringComparison.OrdinalIgnoreCase)
                || string.Equals(prefix, "BornLand", StringComparison.OrdinalIgnoreCase)
                || string.Equals(prefix, "CardVideoFull", StringComparison.OrdinalIgnoreCase))
            {
                if (!SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, fromFile, out string fullPath)) return;
                pack.Textures.Add(new SkinTextureRule
                {
                    PackId = pack.Id,
                    TargetKey = key,
                    FullPath = fullPath,
                    AutoSfw = ReadBool(ch, true, "AutoSfw", "autoSfw"),
                    SelfOnly = ReadBool(ch, false, "SelfOnly", "selfOnly"),
                    IsBornLand = string.Equals(prefix, "BornLand", StringComparison.OrdinalIgnoreCase),
                    IsDynamicCardVideo = string.Equals(prefix, "CardVideoFull", StringComparison.OrdinalIgnoreCase),
                });
                return;
            }

            if (string.Equals(prefix, "CharacterAnim", StringComparison.OrdinalIgnoreCase))
            {
                // Supports BOTH "100307001/Idle" AND "307:100307001/Idle"
                int slash = key.IndexOf('/');
                if (slash <= 0 || slash >= key.Length - 1) return;
                string idPart = key.Substring(0, slash).Trim();
                int innerColon = idPart.LastIndexOf(':');
                if (innerColon >= 0 && innerColon < idPart.Length - 1)
                {
                    idPart = idPart.Substring(innerColon + 1).Trim();
                }
                if (!int.TryParse(idPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int skinId)) return;
                string clip = key.Substring(slash + 1).Trim();
                string atlasRel = ReadString(ch, "AtlasData", "atlasData", "Atlas", "atlas", "FromFile", "fromFile");
                if (string.IsNullOrEmpty(atlasRel))
                {
                    atlasRel = ReadString(ch, "AtlasFile", "atlasFile");
                }
                if (!SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, atlasRel, out string atlasPath)) return;
                pack.Animations.Add(BuildAnimRule(pack, skinId, clip, atlasPath, ch));
                return;
            }

            if (string.Equals(prefix, "Video", StringComparison.OrdinalIgnoreCase))
            {
                int skinId = ReadInt(ch, 0, "SkinId", "skinId");
                pack.Videos.Add(BuildVideoRule(pack, key, skinId, ch));
                return;
            }

            if (string.Equals(prefix, "Audio", StringComparison.OrdinalIgnoreCase))
            {
                string fullPath = string.Empty;
                if (!string.IsNullOrEmpty(fromFile))
                {
                    if (!SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, fromFile, out fullPath)) return;
                }
                pack.Audios.Add(new SkinAudioRule
                {
                    PackId = pack.Id,
                    EventName = key,
                    FullPath = fullPath,
                    Volume = Clamp(ReadFloat(ch, 1f, "Volume", "volume"), 0f, 2f),
                    SelfOnly = ReadBool(ch, false, "SelfOnly", "selfOnly"),
                });
                return;
            }

            if (string.Equals(prefix, "VfxTexture", StringComparison.OrdinalIgnoreCase))
            {
                bool hide = ReadBool(ch, false, "Hide", "hide");
                string fullPath = string.Empty;
                if (!hide && !string.IsNullOrEmpty(fromFile))
                {
                    if (!SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, fromFile, out fullPath)) return;
                }
                pack.VfxRules.Add(new SkinVfxRule
                {
                    PackId = pack.Id,
                    SkinId = ReadInt(ch, 0, "SkinId", "skinId"),
                    TargetPattern = key,
                    FullPath = fullPath,
                    Hide = hide,
                });
            }
        }

        private static SkinAnimRule BuildAnimRule(SkinPackManifest pack, int skinId, string clip, string atlasPath, Dictionary<string, object> d)
        {
            SkinTriggerPhase phase = ParseTriggerPhase(ReadString(d, "triggerPhase", "TriggerPhase"));
            bool defaultLoop = phase == SkinTriggerPhase.None && !IsNaturallyOneShotClip(clip);
            bool respectTs = ReadBool(d, true, "respectTimeScale", "RespectTimeScale");
            if (HasAnyKey(d, "respectBattleSpeed", "RespectBattleSpeed"))
            {
                respectTs = respectTs && ReadBool(d, true, "respectBattleSpeed", "RespectBattleSpeed");
            }

            var rule = new SkinAnimRule
            {
                PackId = pack.Id,
                PackRoot = pack.RootDirectory,
                SkinId = skinId,
                HeroId = SkinPathSecurity.DeriveHeroIdFromSkinId(skinId),
                ClipName = clip,
                AtlasFullPath = atlasPath,
                FrameRate = ReadFloat(d, 0f, "fps", "Fps", "frameRate", "FrameRate"),
                PixelsPerUnit = Math.Max(1f, ReadFloat(d, 100f, "pixelsPerUnit", "PixelsPerUnit", "ppu")),
                Scale = Math.Max(0.05f, ReadFloat(d, 1f, "scale", "Scale")),
                HasCustomPivot = HasAnyKey(d, "pivotX", "PivotX", "pivotY", "PivotY"),
                PivotX = ReadFloat(d, 0.5f, "pivotX", "PivotX"),
                PivotY = ReadFloat(d, 0f, "pivotY", "PivotY"),
                Loop = ReadBool(d, defaultLoop, "loop", "Loop"),
                RespectTimeScale = respectTs,
                CompleteBeforeYield = ReadBool(d, false, "completeBeforeYield", "CompleteBeforeYield"),
                HoldAfter = ReadBool(d, false, "holdAfter", "HoldAfter"),
                TriggerPhase = phase,
                BattleRole = ParseBattleRole(ReadString(d, "battleRole", "BattleRole")),
                SelfOnly = ReadBool(d, false, "selfOnly", "SelfOnly"),
            };

            if (TryGetList(d, out var cueList, "hitCues", "HitCues"))
            {
                var cues = new List<SkinHitCue>(cueList.Count);
                for (int i = 0; i < cueList.Count; i++)
                {
                    if (!(cueList[i] is Dictionary<string, object> co)) continue;
                    string audioRel = ReadString(co, "audio", "Audio", "sfx", "Sfx", "audioFile", "AudioFile", "sound", "Sound");
                    string audioFull = string.Empty;
                    if (!string.IsNullOrEmpty(audioRel))
                    {
                        SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, audioRel, out audioFull);
                    }
                    string flashHex = ReadString(co, "flashColor", "FlashColor", "victimFlashColor") ?? string.Empty;
                    bool victimFlashBool = ReadBool(co, false, "victimFlash", "VictimFlash");
                    // Native schema may pass victimFlash as hex string directly (e.g. "#FF3044")
                    string rawVictimFlashStr = ReadString(co, "victimFlash", "VictimFlash");
                    if (!string.IsNullOrEmpty(rawVictimFlashStr) && rawVictimFlashStr.StartsWith("#", StringComparison.Ordinal))
                    {
                        flashHex = rawVictimFlashStr;
                        victimFlashBool = true;
                    }
                    else if (!string.IsNullOrEmpty(flashHex))
                    {
                        victimFlashBool = true;
                    }

                    string vfxRel = ReadString(co, "vfx", "Vfx", "vfxFile", "VfxFile");
                    string vfxFull = string.Empty;
                    if (!string.IsNullOrEmpty(vfxRel))
                    {
                        SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, vfxRel, out vfxFull);
                    }
                    string vfxBurstRel = ReadString(co, "vfxBurst", "VfxBurst", "vfxBurstFile", "VfxBurstFile");
                    string vfxBurstFull = string.Empty;
                    if (!string.IsNullOrEmpty(vfxBurstRel))
                    {
                        SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, vfxBurstRel, out vfxBurstFull);
                    }

                    cues.Add(new SkinHitCue
                    {
                        Time = Math.Max(0f, ReadFloat(co, 0f, "time", "Time", "timeSec", "TimeSec", "at", "At")),
                        AudioPath = audioFull,
                        Volume = Clamp(ReadFloat(co, 1f, "volume", "Volume"), 0f, 2f),
                        VictimPlayHit = ReadBool(co, false, "victimPlayHit", "VictimPlayHit"),
                        VictimKnockback = ReadFloat(co, 0f, "victimKnockback", "VictimKnockback"),
                        KnockbackDuration = Math.Max(0.04f, ReadFloat(co, 0.2f, "knockbackDuration", "KnockbackDuration")),
                        VictimFlash = victimFlashBool,
                        VictimFlashColorHex = string.IsNullOrEmpty(flashHex) ? "#FF3044" : flashHex,
                        FlashDuration = Math.Max(0.04f, ReadFloat(co, 0.16f, "flashDuration", "FlashDuration")),
                        CameraShake = Math.Max(0f, ReadFloat(co, 0f, "cameraShake", "CameraShake")),
                        ShakeDuration = Math.Max(0.04f, ReadFloat(co, 0.15f, "shakeDuration", "ShakeDuration")),
                        VfxPath = vfxFull,
                        VfxTarget = (ReadString(co, "vfxTarget", "VfxTarget") ?? "attacker").Trim().ToLowerInvariant(),
                        VfxScale = Clamp(ReadFloat(co, 1.2f, "vfxScale", "VfxScale"), 0.05f, 8f),
                        VfxDuration = Math.Max(0.06f, ReadFloat(co, 0.34f, "vfxDuration", "VfxDuration")),
                        VfxOffsetX = ReadFloat(co, 0f, "vfxOffsetX", "VfxOffsetX"),
                        VfxOffsetY = ReadFloat(co, 0f, "vfxOffsetY", "VfxOffsetY"),
                        VfxMoveX = ReadFloat(co, 0f, "vfxMoveX", "VfxMoveX"),
                        VfxMoveY = ReadFloat(co, 0f, "vfxMoveY", "VfxMoveY"),
                        VfxSpinDeg = ReadFloat(co, 0f, "vfxSpinDeg", "VfxSpinDeg"),
                        VfxBurstPath = vfxBurstFull,
                        VfxBurstCount = Math.Max(0, Math.Min(32, ReadInt(co, 0, "vfxBurstCount", "VfxBurstCount"))),
                    });
                }
                cues.Sort((a, b) => a.Time.CompareTo(b.Time));
                rule.HitCues = cues.ToArray();
            }

            return rule;
        }

        private static SkinVideoRule BuildVideoRule(SkinPackManifest pack, string targetKey, int skinId, Dictionary<string, object> d)
        {
            string relFile = ReadString(d, "file", "File", "fromFile", "FromFile");
            string fullPath = string.Empty;
            if (!string.IsNullOrEmpty(relFile))
            {
                SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, relFile, out fullPath);
            }

            bool respectTs = ReadBool(d, true, "respectTimeScale", "RespectTimeScale");
            if (HasAnyKey(d, "respectBattleSpeed", "RespectBattleSpeed"))
            {
                respectTs = respectTs && ReadBool(d, true, "respectBattleSpeed", "RespectBattleSpeed");
            }

            var rule = new SkinVideoRule
            {
                PackId = pack.Id,
                TargetKey = targetKey,
                SkinId = skinId,
                FullPath = fullPath,
                WaitForPhaseAnim = ReadBool(d, false, "waitForPhaseAnim", "WaitForPhaseAnim"),
                OncePerAttack = ReadBool(d, false, "oncePerAttack", "OncePerAttack"),
                Foreground = ReadBool(d, false, "foreground", "Foreground"),
                SortingOrder = ReadInt(d, 1000, "sortingOrder", "SortingOrder"),
                FadeInSec = Math.Max(0f, ReadFloat(d, 0.05f, "fadeInSec", "FadeInSec")),
                FadeOutSec = Math.Max(0f, ReadFloat(d, 0.1f, "fadeOutSec", "FadeOutSec")),
                ZoomFrom = ReadFloat(d, 1f, "zoomFrom", "ZoomFrom", "fadeInScale", "FadeInScale", "startScale", "StartScale"),
                ZoomTo = ReadFloat(d, 1f, "zoomTo", "ZoomTo", "fadeOutScale", "FadeOutScale", "endScale", "EndScale"),
                MaxWaitSec = Math.Max(0.5f, ReadFloat(d, 4f, "maxWaitSec", "MaxWaitSec")),
                Volume = Clamp(ReadFloat(d, 1f, "volume", "Volume"), 0f, 2f),
                RespectTimeScale = respectTs,
                SelfOnly = ReadBool(d, false, "selfOnly", "SelfOnly"),
            };

            if (TryGetList(d, out var varList, "variants", "Variants"))
            {
                var variants = new List<SkinVideoVariant>(varList.Count);
                for (int i = 0; i < varList.Count; i++)
                {
                    if (!(varList[i] is Dictionary<string, object> vo)) continue;
                    string vf = ReadString(vo, "video", "Video", "file", "File", "fromFile", "FromFile");
                    if (!SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, vf, out string vFull)) continue;

                    var voices = new List<string>();
                    string singleVoice = ReadString(vo, "voice", "Voice");
                    if (!string.IsNullOrEmpty(singleVoice) && SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, singleVoice, out string svFull))
                    {
                        voices.Add(svFull);
                    }
                    if (TryGetList(vo, out var vList, "voices", "Voices", "voiceFiles", "VoiceFiles"))
                    {
                        for (int j = 0; j < vList.Count; j++)
                        {
                            if (vList[j] is string vs && SkinPathSecurity.TryResolveSafePath(pack.RootDirectory, vs, out string voiceFull))
                            {
                                voices.Add(voiceFull);
                            }
                        }
                    }

                    variants.Add(new SkinVideoVariant
                    {
                        MinDice = ReadNullableInt(vo, "minDice", "MinDice"),
                        MaxDice = ReadNullableInt(vo, "maxDice", "MaxDice"),
                        Weight = Math.Max(0.001f, ReadFloat(vo, 1f, "weight", "Weight")),
                        FullPath = vFull,
                        VoiceFullPaths = voices.ToArray(),
                    });
                }
                rule.Variants = variants.ToArray();
            }

            return rule;
        }

        public static SkinBattleRole ParseBattleRole(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return SkinBattleRole.Any;
            if (string.Equals(raw, "Attacker", StringComparison.OrdinalIgnoreCase)) return SkinBattleRole.Attacker;
            if (string.Equals(raw, "Defender", StringComparison.OrdinalIgnoreCase)) return SkinBattleRole.Defender;
            return SkinBattleRole.Any;
        }

        public static SkinTriggerPhase ParseTriggerPhase(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return SkinTriggerPhase.None;
            if (string.Equals(raw, "DefenderChosen", StringComparison.OrdinalIgnoreCase)) return SkinTriggerPhase.DefenderChosen;
            if (string.Equals(raw, "AttackerRolled", StringComparison.OrdinalIgnoreCase)) return SkinTriggerPhase.AttackerRolled;
            if (string.Equals(raw, "DefenderDefend", StringComparison.OrdinalIgnoreCase)) return SkinTriggerPhase.DefenderDefend;
            if (string.Equals(raw, "ForegroundVideoEnded", StringComparison.OrdinalIgnoreCase)) return SkinTriggerPhase.ForegroundVideoEnded;
            return SkinTriggerPhase.None;
        }

        private static bool IsNaturallyOneShotClip(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return false;
            return clip.StartsWith("Fight-attack", StringComparison.OrdinalIgnoreCase)
                || clip.StartsWith("Fight-fanfare", StringComparison.OrdinalIgnoreCase)
                || clip.Equals("Show", StringComparison.OrdinalIgnoreCase)
                || clip.Equals("Talent", StringComparison.OrdinalIgnoreCase)
                || clip.Equals("Die", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Strips UTF-8 BOM plus JSONC single-line (//) and block (/* */) comments outside string literals,
        /// so community content.json files with comments parse reliably.
        /// </summary>
        public static string StripUtf8BomAndComments(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            int start = input.Length > 0 && input[0] == '\uFEFF' ? 1 : 0;
            var sb = new StringBuilder(input.Length - start);
            bool inStr = false;
            bool escaped = false;
            for (int i = start; i < input.Length; i++)
            {
                char c = input[i];
                if (inStr)
                {
                    sb.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"')
                {
                    inStr = true;
                    sb.Append(c);
                    continue;
                }
                if (c == '/' && i + 1 < input.Length)
                {
                    char next = input[i + 1];
                    if (next == '/')
                    {
                        i += 2;
                        while (i < input.Length && input[i] != '\n') i++;
                        if (i < input.Length) sb.Append('\n');
                        continue;
                    }
                    if (next == '*')
                    {
                        i += 2;
                        while (i + 1 < input.Length && !(input[i] == '*' && input[i + 1] == '/')) i++;
                        i++;
                        continue;
                    }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool HasAnyKey(Dictionary<string, object> d, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (d.ContainsKey(keys[i])) return true;
            }
            return false;
        }

        private static bool TryGetDict(Dictionary<string, object> d, out Dictionary<string, object> value, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (d.TryGetValue(keys[i], out object obj) && obj is Dictionary<string, object> dict)
                {
                    value = dict;
                    return true;
                }
            }
            value = null;
            return false;
        }

        private static bool TryGetList(Dictionary<string, object> d, out List<object> value, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (d.TryGetValue(keys[i], out object obj) && obj is List<object> list)
                {
                    value = list;
                    return true;
                }
            }
            value = null;
            return false;
        }

        private static string ReadString(Dictionary<string, object> d, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (d.TryGetValue(keys[i], out object obj) && obj is string s)
                {
                    return s;
                }
            }
            return null;
        }

        private static string ReadScalarAsString(Dictionary<string, object> d, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (d.TryGetValue(keys[i], out object obj) && obj != null)
                {
                    return ScalarToString(obj);
                }
            }
            return null;
        }

        private static string ScalarToString(object obj)
        {
            if (obj == null) return null;
            if (obj is string s) return s;
            if (obj is bool b) return b ? "true" : "false";
            if (obj is IFormattable f) return f.ToString(null, CultureInfo.InvariantCulture);
            return obj.ToString();
        }

        private static bool ReadBool(Dictionary<string, object> d, bool fallback, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (!d.TryGetValue(keys[i], out object obj) || obj == null) continue;
                if (obj is bool b) return b;
                if (obj is string s && bool.TryParse(s, out bool parsed)) return parsed;
                try { return Convert.ToInt32(obj, CultureInfo.InvariantCulture) != 0; } catch { }
            }
            return fallback;
        }

        private static int ReadInt(Dictionary<string, object> d, int fallback, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (!d.TryGetValue(keys[i], out object obj) || obj == null) continue;
                try { return Convert.ToInt32(obj, CultureInfo.InvariantCulture); } catch { }
            }
            return fallback;
        }

        private static int? ReadNullableInt(Dictionary<string, object> d, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (!d.TryGetValue(keys[i], out object obj) || obj == null) continue;
                try { return Convert.ToInt32(obj, CultureInfo.InvariantCulture); } catch { }
            }
            return null;
        }

        private static float ReadFloat(Dictionary<string, object> d, float fallback, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (!d.TryGetValue(keys[i], out object obj) || obj == null) continue;
                try { return Convert.ToSingle(obj, CultureInfo.InvariantCulture); } catch { }
            }
            return fallback;
        }

        private static float Clamp(float v, float min, float max)
        {
            return v < min ? min : (v > max ? max : v);
        }
    }
}
