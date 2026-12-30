using System;
using System.Collections.Generic;
using System.IO;

namespace XingShuRuntime.SkinEngine
{
    public enum SkinPackFormat
    {
        XingShuNative = 0,
        ContentPatcherCompat = 1,
    }

    public enum SkinTriggerPhase
    {
        None = 0,
        DefenderChosen = 1,
        AttackerRolled = 2,
        DefenderDefend = 3,
        ForegroundVideoEnded = 4,
    }

    public sealed class SkinAtlasFrame
    {
        public int Page;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public bool HasPivot;
        public float PivotX;
        public float PivotY;
    }

    public sealed class SkinAtlasData
    {
        public string AtlasFilePath = string.Empty;
        public string AtlasDirectory = string.Empty;
        public string[] Pages = Array.Empty<string>();
        public SkinAtlasFrame[] Frames = Array.Empty<SkinAtlasFrame>();
        public float DefaultFps = 30f;
        public int PageWidth;
        public int PageHeight;
        public bool TopLeftOrigin = true;
    }

    public enum SkinBattleRole
    {
        Any = 0,
        Attacker = 1,
        Defender = 2,
    }

    public sealed class SkinHitCue
    {
        public float Time;
        public string AudioPath = string.Empty;
        public float Volume = 1f;
        public bool VictimPlayHit;
        public float VictimKnockback;
        public float KnockbackDuration = 0.2f;
        public bool VictimFlash;
        public string VictimFlashColorHex = string.Empty;
        public float FlashDuration = 0.16f;
        public float CameraShake;
        public float ShakeDuration = 0.15f;
        public string VfxPath = string.Empty;
        public string VfxTarget = "attacker"; // attacker | victim | between
        public float VfxScale = 1.2f;
        public float VfxDuration = 0.34f;
        public float VfxOffsetX;
        public float VfxOffsetY;
        public float VfxMoveX;
        public float VfxMoveY;
        public float VfxSpinDeg;
        public string VfxBurstPath = string.Empty;
        public int VfxBurstCount;
    }

    public sealed class SkinAnimRule
    {
        public string PackId = string.Empty;
        public string PackRoot = string.Empty;
        public int SkinId;
        public int HeroId;
        public string ClipName = string.Empty;
        public string AtlasFullPath = string.Empty;
        public float FrameRate;
        public float PixelsPerUnit = 100f;
        public float Scale = 1f;
        public bool HasCustomPivot;
        public float PivotX = 0.5f;
        public float PivotY = 0f;
        public bool Loop = true;
        public bool RespectTimeScale = true;
        public bool CompleteBeforeYield;
        public bool HoldAfter;
        public SkinTriggerPhase TriggerPhase = SkinTriggerPhase.None;
        public SkinBattleRole BattleRole = SkinBattleRole.Any;
        public bool SelfOnly;
        public SkinHitCue[] HitCues = Array.Empty<SkinHitCue>();
    }

    public sealed class SkinTextureRule
    {
        public string PackId = string.Empty;
        public string TargetKey = string.Empty;
        public string FullPath = string.Empty;
        public bool AutoSfw = true;
        public bool SelfOnly;
        public bool IsBornLand;
        public bool IsDynamicCardVideo;
    }

    public sealed class SkinVideoVariant
    {
        public int? MinDice;
        public int? MaxDice;
        public float Weight = 1f;
        public string FullPath = string.Empty;
        public string[] VoiceFullPaths = Array.Empty<string>();
    }

    public sealed class SkinVideoRule
    {
        public string PackId = string.Empty;
        public string TargetKey = string.Empty;
        public int SkinId;
        public string FullPath = string.Empty;
        public bool WaitForPhaseAnim;
        public bool OncePerAttack;
        public bool Foreground;
        public int SortingOrder = 1000;
        public float FadeInSec = 0.05f;
        public float FadeOutSec = 0.1f;
        public float ZoomFrom = 1f;
        public float ZoomTo = 1f;
        public float MaxWaitSec = 4f;
        public float Volume = 1f;
        public bool RespectTimeScale = true;
        public bool SelfOnly;
        public SkinVideoVariant[] Variants = Array.Empty<SkinVideoVariant>();
    }

    public sealed class SkinAudioRule
    {
        public string PackId = string.Empty;
        public string EventName = string.Empty;
        public string FullPath = string.Empty; // Empty string => mute vanilla event
        public float Volume = 1f;
        public bool SelfOnly;
        public bool IsMute => string.IsNullOrEmpty(FullPath);
    }

    public sealed class SkinVfxRule
    {
        public string PackId = string.Empty;
        public int SkinId;
        public string TargetPattern = string.Empty;
        public string FullPath = string.Empty;
        public bool Hide;

        public bool Matches(string textureName)
        {
            if (string.IsNullOrEmpty(TargetPattern) || string.IsNullOrEmpty(textureName))
            {
                return false;
            }
            if (TargetPattern.EndsWith("*", StringComparison.Ordinal))
            {
                string prefix = TargetPattern.Substring(0, TargetPattern.Length - 1);
                return textureName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }
            return string.Equals(TargetPattern, textureName, StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class SkinAmbientVfxRule
    {
        public string PackId = string.Empty;
        public int SkinId;
        public string Scope = "battle"; // battle | board | both
        public string Mode = "petals";  // petals | wisps | ring
        public string FullPath = string.Empty;
        public int Count = 14;
        public float Scale = 0.55f;
        public float Speed = 1.0f;
        public float Alpha = 0.88f;
        public int SortingOffset = 2;
    }

    public sealed class SkinEffectPresetRule
    {
        public string PackId = string.Empty;
        public int SkinId;
        public int FromSkinId;
        public bool CopyFightBackGround = true;
        public bool CopyFightBgm = true;
        public bool CopySoundBanks = true;
        public bool CopyMoveVfx;
        public string FightBackGroundOverride = string.Empty;
        public int? FightBackGroundPpOverride;
        public int? FightBgmOverride;
        public int? MoveVfxIdOverride;
        public string CustomFightBgmPath = string.Empty;
        public float CustomFightBgmVolume = 0.72f;
    }

    public sealed class SkinPackManifest
    {
        public string Id = string.Empty;
        public string Name = string.Empty;
        public string Version = "1.0.0";
        public string Author = string.Empty;
        public int Priority;
        public string RootDirectory = string.Empty;
        public bool Enabled = true;
        public SkinPackFormat Format = SkinPackFormat.XingShuNative;
        public string LoadError = string.Empty;

        public Dictionary<string, string> Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<SkinTextureRule> Textures = new List<SkinTextureRule>();
        public List<SkinAnimRule> Animations = new List<SkinAnimRule>();
        public List<SkinVideoRule> Videos = new List<SkinVideoRule>();
        public List<SkinAudioRule> Audios = new List<SkinAudioRule>();
        public List<SkinVfxRule> VfxRules = new List<SkinVfxRule>();
        public List<SkinAmbientVfxRule> AmbientVfxs = new List<SkinAmbientVfxRule>();
        public List<SkinEffectPresetRule> EffectPresets = new List<SkinEffectPresetRule>();
    }

    public static class SkinPathSecurity
    {
        /// <summary>
        /// Resolves <paramref name="relativePath"/> strictly inside <paramref name="rootDirectory"/>.
        /// Rejects rooted paths, drive specifiers, UNC paths, NUL bytes, and parent-directory escapes.
        /// </summary>
        public static bool TryResolveSafePath(string rootDirectory, string relativePath, out string fullPath)
        {
            fullPath = string.Empty;
            if (string.IsNullOrEmpty(rootDirectory) || string.IsNullOrEmpty(relativePath))
            {
                return false;
            }
            if (relativePath.IndexOf('\0') >= 0)
            {
                return false;
            }

            string trimmed = relativePath.Trim();
            if (trimmed.Length == 0)
            {
                return false;
            }

            // Reject absolute paths, drive letters (C:), and UNC prefixes
            if (trimmed[0] == '/' || trimmed[0] == '\\' || trimmed.IndexOf(':') >= 0)
            {
                return false;
            }

            string normalizedRel = trimmed.Replace('\\', '/');
            string[] segments = normalizedRel.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == "..")
                {
                    return false;
                }
            }

            try
            {
                string rootFull = Path.GetFullPath(rootDirectory);
                string rootWithSep = rootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                string combined = Path.GetFullPath(Path.Combine(rootFull, normalizedRel.Replace('/', Path.DirectorySeparatorChar)));

                StringComparison cmp = Path.DirectorySeparatorChar == '\\'
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal;

                if (!combined.StartsWith(rootWithSep, cmp) && !string.Equals(combined, rootFull, cmp))
                {
                    return false;
                }

                fullPath = combined;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static int DeriveHeroIdFromSkinId(int skinId)
        {
            // Official Astral Party skin IDs follow 100<heroId><skinIndex:03d>, e.g.:
            // 100115001 -> Hero 115, 100114002 -> Hero 114, 100307001 -> Hero 307.
            if (skinId >= 100000000 && skinId < 200000000)
            {
                return (skinId - 100000000) / 1000;
            }
            if (skinId > 0 && skinId < 10000)
            {
                return skinId;
            }
            return 0;
        }
    }
}
