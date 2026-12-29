using System;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Intensity preset for the in-match animation skip module (<c>skip-animation</c>).
/// </summary>
public enum SkipAnimationMode
{
    /// <summary>Fast-forward battle cutscenes, skills, dice/walk, and waits while keeping key numbers legible.</summary>
    Fast = 0,

    /// <summary>Ultra-fast / single-frame skip for farming and speedruns.</summary>
    Instant = 1,

    /// <summary>Preserve normal walking/dice feel; only skip battle cutscenes, full-screen videos, and long delays.</summary>
    LongOnly = 2,
}

/// <summary>
/// User-configured toggles for <c>skip-animation</c>.
/// </summary>
internal struct SkipAnimationConfig
{
    internal bool Enabled;
    internal SkipAnimationMode Mode;
    internal bool SkipBattleCutscene;
    internal bool SkipSkillPerform;
    internal bool SkipDiceAndMove;
    internal bool SkipCameraBlend;
    internal bool SkipBanners;
    internal bool SkipInSpectateOrReplay;
    internal bool PreserveOwnBattle;

    internal static SkipAnimationConfig Defaults => new SkipAnimationConfig
    {
        Enabled = true,
        Mode = SkipAnimationMode.Fast,
        SkipBattleCutscene = true,
        SkipSkillPerform = true,
        SkipDiceAndMove = true,
        SkipCameraBlend = true,
        SkipBanners = true,
        SkipInSpectateOrReplay = true,
        PreserveOwnBattle = false,
    };
}

/// <summary>
/// Live match context snapshot evaluated by <see cref="SkipAnimationPolicy"/>.
/// </summary>
internal struct SkipAnimationContext
{
    internal bool ModuleLoaded;
    internal bool InBattleScene;
    internal bool BattleClientReady;
    internal bool LoadingShowing;
    internal bool IsSpectating;
    internal bool IsReplay;
    internal bool InBattleShow;
    internal bool IsOwnBattle;
    internal bool BannerShowing;
}

/// <summary>
/// Pure, Unity-free decision policy for <c>skip-animation</c> (「跳过动画」).
/// Guarantees:
/// 1. Zero side effects when module is not loaded, disabled, outside an active ready Battle scene, or while loading.
/// 2. Never decreases native game speed and never outputs invalid/zero/negative speeds or delays.
/// 3. Minimum 15ms async delay floor so every <c>UniTask.Delay</c> yields at least one frame and never cancels <c>CtsInfo</c>.
/// 4. Optional protection for own battles (<c>PreserveOwnBattle</c>) and spectate/replay viewing.
/// </summary>
internal static class SkipAnimationPolicy
{
    internal const int MinSkipDelayMs = 15;
    internal const int LongOnlyDelayThresholdMs = 600;
    internal const int BannerFallbackDelayThresholdMs = 700;

    internal static SkipAnimationMode SanitizeMode(int raw)
    {
        if (raw == (int)SkipAnimationMode.Instant) return SkipAnimationMode.Instant;
        if (raw == (int)SkipAnimationMode.LongOnly) return SkipAnimationMode.LongOnly;
        return SkipAnimationMode.Fast;
    }

    internal static float SanitizeSpeed(float speed)
    {
        if (float.IsNaN(speed) || float.IsInfinity(speed) || speed <= 0f) return 1f;
        return speed;
    }

    internal static bool IsActive(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (!ctx.ModuleLoaded || !cfg.Enabled) return false;
        if (!ctx.InBattleScene || !ctx.BattleClientReady || ctx.LoadingShowing) return false;
        if ((ctx.IsSpectating || ctx.IsReplay) && !cfg.SkipInSpectateOrReplay) return false;
        return true;
    }

    internal static bool IsBattleProtected(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return cfg.PreserveOwnBattle && ctx.InBattleShow && ctx.IsOwnBattle;
    }

    internal static float ResolveRoleSpeed(float original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        float safe = SanitizeSpeed(original);
        if (!IsActive(in cfg, in ctx) || IsBattleProtected(in cfg, in ctx)) return safe;

        if (ctx.InBattleShow)
        {
            if (!cfg.SkipBattleCutscene) return safe;
            float target = cfg.Mode switch
            {
                SkipAnimationMode.Instant => 24f,
                SkipAnimationMode.LongOnly => 12f,
                _ => 10f,
            };
            return Math.Max(safe, target);
        }

        if (!cfg.SkipDiceAndMove) return safe;
        float moveTarget = cfg.Mode switch
        {
            SkipAnimationMode.Instant => 10f,
            SkipAnimationMode.LongOnly => safe,
            _ => 4.5f,
        };
        return Math.Max(safe, moveTarget);
    }

    internal static float ResolveDiceSpeed(float original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        float safe = SanitizeSpeed(original);
        if (!IsActive(in cfg, in ctx) || !cfg.SkipDiceAndMove || IsBattleProtected(in cfg, in ctx)) return safe;
        float target = cfg.Mode switch
        {
            SkipAnimationMode.Instant => 20f,
            SkipAnimationMode.LongOnly => safe,
            _ => 8f,
        };
        return Math.Max(safe, target);
    }

    internal static float ResolveEffectSpeed(float original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        float safe = SanitizeSpeed(original);
        if (!IsActive(in cfg, in ctx) || IsBattleProtected(in cfg, in ctx)) return safe;

        if (ctx.InBattleShow && cfg.SkipBattleCutscene)
        {
            float battleVfx = cfg.Mode switch
            {
                SkipAnimationMode.Instant => 24f,
                SkipAnimationMode.LongOnly => 10f,
                _ => 10f,
            };
            return Math.Max(safe, battleVfx);
        }

        if (!cfg.SkipSkillPerform) return safe;
        float skillVfx = cfg.Mode switch
        {
            SkipAnimationMode.Instant => 18f,
            SkipAnimationMode.LongOnly => 4f,
            _ => 8f,
        };
        return Math.Max(safe, skillVfx);
    }

    internal static float ResolvePerformSpeed(float original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        float safe = SanitizeSpeed(original);
        if (!IsActive(in cfg, in ctx) || !cfg.SkipSkillPerform || IsBattleProtected(in cfg, in ctx)) return safe;
        float target = cfg.Mode switch
        {
            SkipAnimationMode.Instant => 30f,
            SkipAnimationMode.LongOnly => 6f,
            _ => 12f,
        };
        return Math.Max(safe, target);
    }

    internal static int ResolveDelayMs(int originalMs, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (originalMs <= MinSkipDelayMs) return originalMs;
        if (!IsActive(in cfg, in ctx) || IsBattleProtected(in cfg, in ctx)) return originalMs;

        bool allowed;
        if (ctx.InBattleShow)
        {
            allowed = cfg.SkipBattleCutscene;
        }
        else if (ctx.BannerShowing)
        {
            allowed = cfg.SkipBanners || cfg.SkipSkillPerform;
        }
        else
        {
            allowed = cfg.SkipSkillPerform || (cfg.SkipBanners && originalMs >= BannerFallbackDelayThresholdMs);
        }
        if (!allowed) return originalMs;

        switch (cfg.Mode)
        {
            case SkipAnimationMode.Instant:
                return Math.Min(originalMs, MinSkipDelayMs);

            case SkipAnimationMode.LongOnly:
                if (!ctx.InBattleShow && !ctx.BannerShowing && originalMs < LongOnlyDelayThresholdMs)
                {
                    return originalMs;
                }
                int longScaled = ClampInt(originalMs / 12, 20, 75);
                return Math.Min(originalMs, longScaled);

            default:
                int fastScaled = ClampInt(originalMs / 14, MinSkipDelayMs, 65);
                return Math.Min(originalMs, fastScaled);
        }
    }

    internal static TimeSpan ResolveDelayTimeSpan(TimeSpan original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        double totalMs = original.TotalMilliseconds;
        if (double.IsNaN(totalMs) || double.IsInfinity(totalMs) || totalMs <= MinSkipDelayMs) return original;
        int clampedMs = totalMs >= int.MaxValue ? int.MaxValue : (int)Math.Round(totalMs);
        int resolvedMs = ResolveDelayMs(clampedMs, in cfg, in ctx);
        return resolvedMs == clampedMs ? original : TimeSpan.FromMilliseconds(resolvedMs);
    }

    internal static bool ShouldSkipFullScreenVideo(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsActive(in cfg, in ctx) && cfg.SkipBattleCutscene && !IsBattleProtected(in cfg, in ctx);
    }

    internal static bool ShouldSkipBattleVideo(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsActive(in cfg, in ctx) && cfg.SkipBattleCutscene && !IsBattleProtected(in cfg, in ctx);
    }

    internal static bool ShouldSkipBattleHitStop(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsActive(in cfg, in ctx) && cfg.SkipBattleCutscene && !IsBattleProtected(in cfg, in ctx);
    }

    internal static float ResolveBattleTimelineSpeed(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (!IsActive(in cfg, in ctx) || !cfg.SkipBattleCutscene || IsBattleProtected(in cfg, in ctx)) return 0f;
        return cfg.Mode switch
        {
            SkipAnimationMode.Instant => 28f,
            SkipAnimationMode.LongOnly => 14f,
            _ => 12f,
        };
    }

    internal static float ResolveCameraBlendTime(float originalTime, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        float safe = float.IsNaN(originalTime) || float.IsInfinity(originalTime) || originalTime < 0f ? 0f : originalTime;
        if (!IsActive(in cfg, in ctx) || !cfg.SkipCameraBlend || IsBattleProtected(in cfg, in ctx)) return safe;
        return cfg.Mode switch
        {
            SkipAnimationMode.Instant => 0f,
            SkipAnimationMode.LongOnly => Math.Min(safe, 0.06f),
            _ => Math.Min(safe, 0.04f),
        };
    }

    internal static string ModeLabel(SkipAnimationMode mode)
    {
        return mode switch
        {
            SkipAnimationMode.Instant => "极致秒过",
            SkipAnimationMode.LongOnly => "仅跳过长演出",
            _ => "疾速跳过",
        };
    }

    private static int ClampInt(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}
