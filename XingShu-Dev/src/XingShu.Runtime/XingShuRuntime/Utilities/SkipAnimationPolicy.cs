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
/// The switches on the settings page; every wait, video and transition belongs to exactly one.
/// The value is the bit it is stored under, so a new one goes to the end.
/// </summary>
internal enum SkipPart
{
    /// <summary>Clashes, strikes, points and the videos of ultimates.</summary>
    Battle,
    /// <summary>Skills, cards, chips, events and gimmicks: whatever has no switch of its own.</summary>
    Skill,
    DiceMove,
    Camera,
    Banner,
    BattleIntro,
    BattleEnding,
    BossVideo,
    Opening,
    OpeningVideo,
    MonsterShow,
    SkillVideo,
    PlayedCard,
    StarUp,
    Victory,
    Count,
}

/// <summary>What a native <c>Delay</c> is for. The answer decides how far it may be shortened.</summary>
internal enum SkipWaitKind
{
    /// <summary>Waits for an animation that is itself sped up: divide by the same speed.</summary>
    Motion,

    /// <summary>Holds a result, banner or number on screen: shorten, but keep it readable.</summary>
    Reading,

    /// <summary>Holds a played card, including the flip that happens inside the wait.</summary>
    CardFace,

    /// <summary>Already divided by the game, or does not hold the match up: leave alone.</summary>
    Untouched,

    /// <summary>A notice that goes away by itself while the match goes on: there is nothing to gain from shortening it.</summary>
    Lingering,
}

internal readonly struct SkipWait
{
    internal readonly SkipPart Part;
    internal readonly SkipWaitKind Kind;

    internal SkipWait(SkipPart part, SkipWaitKind kind)
    {
        Part = part;
        Kind = kind;
    }
}

/// <summary>
/// User-configured toggles for <c>skip-animation</c>.
/// </summary>
internal struct SkipAnimationConfig
{
    internal bool Enabled;
    internal SkipAnimationMode Mode;

    /// <summary>One bit for each part that keeps its original animation. A part added later is skipped until told otherwise.</summary>
    internal int Kept;

    /// <summary>Played cards do not stop to be read.</summary>
    internal bool CardsPassBy;
    internal bool SkipInSpectateOrReplay;
    internal bool PreserveOwnBattle;

    internal bool Skips(SkipPart part) => (Kept & (1 << (int)part)) == 0;

    internal void Set(SkipPart part, bool skip)
    {
        int bit = 1 << (int)part;
        Kept = skip ? Kept & ~bit : Kept | bit;
    }

    internal static SkipAnimationConfig Defaults => new SkipAnimationConfig
    {
        Enabled = true,
        Mode = SkipAnimationMode.Fast,
        Kept = 0,
        CardsPassBy = false,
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

    /// <summary>The characters are making their entrance; the match itself has not been released yet.</summary>
    internal bool OpeningShow;

    /// <summary>The settlement panel is up. The game clears its ready flag before this.</summary>
    internal bool SettlementShowing;

    /// <summary>Novice / guide maps: the guide counts on the original waits.</summary>
    internal bool Guided;

    /// <summary>How many times faster the whole game runs through the speed-up feature. 0 or 1 when it does not.</summary>
    internal float ClockSpeed;

    /// <summary>The share of it that comes from the system clock. Videos follow that by themselves.</summary>
    internal float SystemSpeed;

    /// <summary>Whether speeding up stretches readable card/result holds to real time (opt-in; default false).</summary>
    internal bool KeepReadable;

    /// <summary>Slowing the game down is meant to be seen, so only a faster clock is made up for.</summary>
    internal readonly float Clock => ClockSpeed > 1f && !float.IsInfinity(ClockSpeed) ? ClockSpeed : 1f;
}

/// <summary>
/// Pure, Unity-free decision policy for <c>skip-animation</c> (「跳过动画」).
/// Guarantees:
/// 1. Zero side effects when module is not loaded, disabled, outside an active ready Battle scene, or while loading.
/// 2. Never decreases native game speed and never outputs invalid/zero/negative speeds or delays.
/// 3. Minimum 15ms async delay floor so every <c>UniTask.Delay</c> yields at least one frame and never cancels <c>CtsInfo</c>.
/// 4. Optional protection for own battles (<c>PreserveOwnBattle</c>) and spectate/replay viewing.
/// 5. Results, banners and played cards stay on screen long enough to read, in every mode.
/// 6. Each switch only affects its own part.
/// 7. Played cards only pass by without a stop when the player asked for that.
/// 8. The speed-up feature runs every wait and movement faster as well. Everything then takes the faster of the two
///    instead of both, and whatever is there to be read stays long enough in real time, even with nothing skipped.
/// </summary>
internal static class SkipAnimationPolicy
{
    internal const int MinSkipDelayMs = 15;
    internal const int LongOnlyDelayThresholdMs = 600;

    /// <summary>The video player accepts at most triple speed, and still raises every cue point at that rate.</summary>
    internal const float VideoSpeed = 3f;

    /// <summary>A wait the game has just divided itself is short. Anything longer in the same frame is another wait.</summary>
    internal const int AlreadyScaledCapMs = 600;

    /// <summary>A page of story. It takes all of its time to read.</summary>
    private const int StoryPageMs = 5000;

    internal static SkipAnimationMode SanitizeMode(int raw)
    {
        if (raw == (int)SkipAnimationMode.Instant) return SkipAnimationMode.Instant;
        if (raw == (int)SkipAnimationMode.LongOnly) return SkipAnimationMode.LongOnly;
        return SkipAnimationMode.Fast;
    }

    /// <summary>Before there was a switch for every part there were five, each for a group of them.</summary>
    internal static int KeptFromGroups(bool battle, bool skill, bool diceMove, bool camera, bool banner)
    {
        SkipAnimationConfig cfg = default;
        foreach (SkipPart part in new[] { SkipPart.Battle, SkipPart.BattleIntro, SkipPart.BattleEnding, SkipPart.BossVideo }) cfg.Set(part, battle);
        foreach (SkipPart part in new[] { SkipPart.Skill, SkipPart.Opening, SkipPart.OpeningVideo, SkipPart.MonsterShow, SkipPart.SkillVideo, SkipPart.PlayedCard }) cfg.Set(part, skill);
        foreach (SkipPart part in new[] { SkipPart.Banner, SkipPart.StarUp, SkipPart.Victory }) cfg.Set(part, banner);
        cfg.Set(SkipPart.DiceMove, diceMove);
        cfg.Set(SkipPart.Camera, camera);
        return cfg.Kept;
    }

    internal static float SanitizeSpeed(float speed)
    {
        if (float.IsNaN(speed) || float.IsInfinity(speed) || speed <= 0f) return 1f;
        return speed;
    }

    internal static bool IsActive(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsAllowed(in cfg, in ctx) && ctx.BattleClientReady;
    }

    /// <summary>Entrances run before the match is released, when little else may be touched.</summary>
    internal static bool IsOpening(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsAllowed(in cfg, in ctx) && !ctx.BattleClientReady && ctx.OpeningShow;
    }

    internal static bool IsSettling(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsAllowed(in cfg, in ctx) && ctx.SettlementShowing;
    }

    private static bool IsAllowed(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (!ctx.ModuleLoaded || !cfg.Enabled) return false;
        if (!ctx.InBattleScene || ctx.LoadingShowing) return false;
        return !(ctx.IsSpectating || ctx.IsReplay) || cfg.SkipInSpectateOrReplay;
    }

    internal static bool IsBattleProtected(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return cfg.PreserveOwnBattle && ctx.InBattleShow && ctx.IsOwnBattle;
    }

    // "Long only" is the gentle mode, so none of its speeds may exceed the ones of the fast mode.
    private static float BattleSpeed(SkipAnimationMode mode) => Pick(mode, 10f, 24f, 8f);
    private static float SkillSpeed(SkipAnimationMode mode) => Pick(mode, 8f, 18f, 4f);
    private static float PerformSpeed(SkipAnimationMode mode) => Pick(mode, 12f, 30f, 6f);
    private static float WalkSpeed(SkipAnimationMode mode) => Pick(mode, 4.5f, 10f, 1f);
    private static float DiceSpeed(SkipAnimationMode mode) => Pick(mode, 8f, 20f, 1f);

    private static float Pick(SkipAnimationMode mode, float fast, float instant, float longOnly)
    {
        return mode switch
        {
            SkipAnimationMode.Instant => instant,
            SkipAnimationMode.LongOnly => longOnly,
            _ => fast,
        };
    }

    internal static float ResolveRoleSpeed(float original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        float safe = SanitizeSpeed(original);
        if (!IsActive(in cfg, in ctx) || IsBattleProtected(in cfg, in ctx)) return safe;
        if (ctx.InBattleShow) return cfg.Skips(SkipPart.Battle) ? Math.Max(safe, BattleSpeed(cfg.Mode) / ctx.Clock) : safe;
        return cfg.Skips(SkipPart.DiceMove) ? Math.Max(safe, WalkSpeed(cfg.Mode) / ctx.Clock) : safe;
    }

    internal static float ResolveDiceSpeed(float original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        float safe = SanitizeSpeed(original);
        if (!IsActive(in cfg, in ctx) || !cfg.Skips(SkipPart.DiceMove) || IsBattleProtected(in cfg, in ctx)) return safe;
        return Math.Max(safe, DiceSpeed(cfg.Mode) / ctx.Clock);
    }

    /// <summary>Whose performance is on the board: that of the players at the start, of a monster coming in, or any other.</summary>
    private static SkipPart PerformPart(in SkipAnimationConfig cfg, in SkipAnimationContext ctx, bool monsterEntering)
    {
        if (IsOpening(in cfg, in ctx)) return SkipPart.Opening;
        return monsterEntering ? SkipPart.MonsterShow : SkipPart.Skill;
    }

    internal static float ResolveEffectSpeed(float original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx, bool monsterEntering = false)
    {
        float safe = SanitizeSpeed(original);
        if (!IsOpening(in cfg, in ctx))
        {
            if (!IsActive(in cfg, in ctx) || IsBattleProtected(in cfg, in ctx)) return safe;
            if (ctx.InBattleShow) return cfg.Skips(SkipPart.Battle) ? Math.Max(safe, BattleSpeed(cfg.Mode) / ctx.Clock) : safe;
        }
        return cfg.Skips(PerformPart(in cfg, in ctx, monsterEntering)) ? Math.Max(safe, SkillSpeed(cfg.Mode) / ctx.Clock) : safe;
    }

    internal static float ResolvePerformSpeed(float original, in SkipAnimationConfig cfg, in SkipAnimationContext ctx, bool monsterEntering = false)
    {
        float safe = SanitizeSpeed(original);
        if (!cfg.Skips(PerformPart(in cfg, in ctx, monsterEntering))) return safe;
        if (!IsOpening(in cfg, in ctx) && (!IsActive(in cfg, in ctx) || IsBattleProtected(in cfg, in ctx))) return safe;
        return Math.Max(safe, PerformSpeed(cfg.Mode) / ctx.Clock);
    }

    /// <summary>
    /// Whose entrances happen on the spot instead of being played faster: SkipPart.Opening, SkipPart.MonsterShow, or
    /// null for nobody's. Known while the match is still loading, since the first entrance follows right after.
    /// </summary>
    internal static SkipPart? ResolveInstantEntrances(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (!ctx.ModuleLoaded || !cfg.Enabled || !ctx.InBattleScene || ctx.Guided || !JumpsToEnd(cfg.Mode)) return null;
        if ((ctx.IsSpectating || ctx.IsReplay) && !cfg.SkipInSpectateOrReplay) return null;
        SkipPart part = ctx.BattleClientReady ? SkipPart.MonsterShow : SkipPart.Opening;
        return cfg.Skips(part) ? part : (SkipPart?)null;
    }

    internal static int ResolveDelayMs(int originalMs, SkipWait wait, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (originalMs <= MinSkipDelayMs || ctx.Guided || wait.Kind == SkipWaitKind.Untouched) return originalMs;
        if (wait.Kind == SkipWaitKind.Lingering || !cfg.Skips(wait.Part)) return ReadableMs(originalMs, wait.Kind, in ctx);

        // Before the match is released, only a recognised banner may be shortened.
        bool openingBanner = wait.Part == SkipPart.Banner && wait.Kind == SkipWaitKind.Reading && IsOpening(in cfg, in ctx);
        if (!openingBanner && !IsActive(in cfg, in ctx) || IsBattleProtected(in cfg, in ctx)) return ReadableMs(originalMs, wait.Kind, in ctx);

        switch (wait.Kind)
        {
            case SkipWaitKind.Reading:
            {
                int target = (int)(Math.Min(originalMs, ReadingMs(originalMs, cfg.Mode)) * ctx.Clock);
                return ctx.KeepReadable ? target : Math.Min(originalMs, target);
            }
            case SkipWaitKind.CardFace:
            {
                if (cfg.CardsPassBy) return MinSkipDelayMs;
                int target = (int)(Math.Min(originalMs, CardMs(cfg.Mode)) * ctx.Clock);
                return ctx.KeepReadable ? target : Math.Min(originalMs, target);
            }
            default:
                return MotionMs(originalMs, wait.Part, cfg.Mode, ctx.Clock);
        }
    }

    /// <summary>With nothing skipped, a faster game still leaves the time to read only when KeepReadable is opted in.</summary>
    internal static bool KeepsReadable(in SkipAnimationContext ctx)
    {
        return ctx.KeepReadable && ctx.Clock > 1f && ctx.InBattleScene && !ctx.LoadingShowing && !ctx.Guided && (ctx.BattleClientReady || ctx.OpeningShow);
    }

    /// <summary>These are stretched to real time while KeepReadable is on and adjusted if speed changes mid-wait.</summary>
    internal static bool LastsInRealTime(SkipWaitKind kind, in SkipAnimationContext ctx)
    {
        return ctx.KeepReadable && ctx.InBattleScene && !ctx.LoadingShowing && !ctx.Guided && (kind == SkipWaitKind.Reading || kind == SkipWaitKind.CardFace || kind == SkipWaitKind.Lingering);
    }

    private static int ReadableMs(int originalMs, SkipWaitKind kind, in SkipAnimationContext ctx)
    {
        if (!KeepsReadable(in ctx)) return originalMs;
        int needed;
        switch (kind)
        {
            case SkipWaitKind.Reading: needed = ReadingMs(originalMs, SkipAnimationMode.LongOnly); break;
            case SkipWaitKind.CardFace: needed = CardMs(SkipAnimationMode.LongOnly); break;
            case SkipWaitKind.Lingering: needed = originalMs >= StoryPageMs ? originalMs : ReadingMs(originalMs, SkipAnimationMode.LongOnly); break;
            default: return originalMs;
        }
        return Math.Max(originalMs, (int)(Math.Min(originalMs, needed) * ctx.Clock));
    }

    private static int CardMs(SkipAnimationMode mode) => (int)Pick(mode, 900f, 500f, 1100f);

    private static int ReadingMs(int originalMs, SkipAnimationMode mode)
    {
        return mode switch
        {
            SkipAnimationMode.Instant => ClampInt(originalMs / 4, 250, 500),
            SkipAnimationMode.LongOnly => ClampInt((int)(originalMs * 0.6f), 600, 1200),
            _ => ClampInt((int)(originalMs * 0.45f), 450, 800),
        };
    }

    private static int MotionMs(int originalMs, SkipPart part, SkipAnimationMode mode, float clock)
    {
        if (mode == SkipAnimationMode.LongOnly && part != SkipPart.Battle)
        {
            if (part == SkipPart.DiceMove || originalMs < LongOnlyDelayThresholdMs) return originalMs;
        }

        float speed = part switch
        {
            SkipPart.Battle => BattleSpeed(mode),
            SkipPart.DiceMove => DiceSpeed(mode),
            _ => SkillSpeed(mode),
        };
        int cap = (int)(Pick(mode, 300f, 120f, 500f) * clock);
        return Math.Min(originalMs, ClampInt((int)Math.Round(originalMs / Math.Max(1f, speed / clock)), MinSkipDelayMs, cap));
    }

    internal static TimeSpan ResolveDelayTimeSpan(TimeSpan original, SkipWait wait, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        int originalMs = ToMs(original);
        if (originalMs <= MinSkipDelayMs) return original;
        int resolvedMs = ResolveDelayMs(originalMs, wait, in cfg, in ctx);
        return resolvedMs == originalMs ? original : TimeSpan.FromMilliseconds(resolvedMs);
    }

    internal static int ToMs(TimeSpan span)
    {
        double totalMs = span.TotalMilliseconds;
        return totalMs >= int.MaxValue ? int.MaxValue : totalMs <= 0d ? 0 : (int)Math.Round(totalMs);
    }

    internal static bool ShouldSkipFullScreenVideo(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsActive(in cfg, in ctx) && cfg.Skips(SkipPart.BossVideo) && !IsBattleProtected(in cfg, in ctx);
    }

    internal static bool ShouldSkipBattleVideo(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsActive(in cfg, in ctx) && cfg.Skips(SkipPart.Battle) && !IsBattleProtected(in cfg, in ctx);
    }

    internal static bool ShouldSkipBattleHitStop(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        return IsActive(in cfg, in ctx) && cfg.Skips(SkipPart.Battle) && !IsBattleProtected(in cfg, in ctx);
    }

    internal static float ResolveBattleTimelineSpeed(in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (!IsActive(in cfg, in ctx) || !cfg.Skips(SkipPart.Battle) || IsBattleProtected(in cfg, in ctx)) return 0f;
        return Math.Max(1f, Pick(cfg.Mode, 12f, 28f, 8f) / ctx.Clock);
    }

    /// <summary>
    /// Play rate for the interface transitions the game waits on (card reveal, wheel, battle ending, star-up, victory).
    /// 1 means the original pace.
    /// </summary>
    internal static float ResolveTransitionRate(SkipPart part, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (ctx.Guided || !cfg.Skips(part) || IsBattleProtected(in cfg, in ctx)) return 1f;
        bool ending = part == SkipPart.Victory && IsSettling(in cfg, in ctx);
        if (!ending && !IsActive(in cfg, in ctx)) return 1f;
        // Anything above 1 says that this one is skipped.
        return Math.Max(1.001f, Pick(cfg.Mode, 4f, 8f, 3f) / ctx.Clock);
    }

    /// <summary>1 means the original pace. Cue points still fire, so no step of the game is lost.</summary>
    internal static float ResolveVideoRate(SkipPart part, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        if (ctx.Guided || !cfg.Skips(part) || IsBattleProtected(in cfg, in ctx)) return 1f;
        bool opening = part == SkipPart.OpeningVideo && IsOpening(in cfg, in ctx);
        return opening || IsActive(in cfg, in ctx) ? Math.Max(1.001f, VideoSpeed / Math.Max(1f, ctx.SystemSpeed)) : 1f;
    }

    /// <summary>
    /// Whether videos and full-screen transitions go straight to their end instead of playing faster.
    /// Characters and monsters then appear on the spot, and a played card lies face up at once.
    /// Cards, points and results are still held long enough to read, in every mode.
    /// </summary>
    internal static bool JumpsToEnd(SkipAnimationMode mode) => mode == SkipAnimationMode.Instant;

    /// <summary>How long a character's skill video stays up before it is ended, so it is clear whose skill it was.</summary>
    internal static float SkillVideoSeconds(SkipAnimationMode mode) => Pick(mode, 0.7f, 0f, 0.9f);

    /// <summary>Real-time hold before ending a character's skill video; scales down with game speed unless KeepReadable is on.</summary>
    internal static float SkillVideoSeconds(SkipAnimationMode mode, in SkipAnimationContext ctx)
    {
        float seconds = SkillVideoSeconds(mode);
        if (seconds <= 0f || ctx.KeepReadable) return seconds;
        return seconds / ctx.Clock;
    }

    internal static float ResolveCameraBlendTime(float originalTime, in SkipAnimationConfig cfg, in SkipAnimationContext ctx)
    {
        float safe = float.IsNaN(originalTime) || float.IsInfinity(originalTime) || originalTime < 0f ? 0f : originalTime;
        if (!IsActive(in cfg, in ctx) || !cfg.Skips(SkipPart.Camera) || IsBattleProtected(in cfg, in ctx)) return safe;
        return Math.Min(safe, Pick(cfg.Mode, 0.04f, 0f, 0.06f) * ctx.Clock);
    }

    /// <summary>Walking and dice keep their pace in the gentle mode, so there is nothing to choose for them.</summary>
    internal static bool HasSay(SkipPart part, SkipAnimationMode mode) => part != SkipPart.DiceMove || mode != SkipAnimationMode.LongOnly;

    /// <summary>The order on the settings page: the further to the right, the more is skipped.</summary>
    internal static readonly SkipAnimationMode[] ModesByStrength = { SkipAnimationMode.LongOnly, SkipAnimationMode.Fast, SkipAnimationMode.Instant };

    internal static string ModeLabel(SkipAnimationMode mode)
    {
        return mode switch
        {
            SkipAnimationMode.Instant => "直接跳过",
            SkipAnimationMode.LongOnly => "只快进长的",
            _ => "全部快进",
        };
    }

    private static int ClampInt(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}

/// <summary>The separately guarded pieces of <c>skip-animation</c>. One failing never takes the others down.</summary>
internal enum SkipItem
{
    Speeds,
    Waits,
    Videos,
    Camera,
    BattleTimelines,
    BattleIntro,
    BattleNumbers,
    BattleEnding,
    PlayedCard,
    EventResults,
    SkillVideo,
    OpeningVideo,
    StarUp,
    Victory,
    Entrances,
    Count,
}

/// <summary>
/// Remembers which pieces threw. A tripped piece keeps the original animation until the match ends or the
/// player changes a setting, and is written to the log once.
/// </summary>
internal sealed class SkipAnimationGuards
{
    private readonly bool[] _tripped = new bool[(int)SkipItem.Count];
    private readonly Action<string> _log;

    internal SkipAnimationGuards(Action<string> log)
    {
        _log = log;
    }

    internal int TrippedCount { get; private set; }

    internal bool Ok(SkipItem item) => !_tripped[(int)item];

    internal void Trip(SkipItem item, Exception ex)
    {
        if (_tripped[(int)item]) return;
        _tripped[(int)item] = true;
        TrippedCount++;
        _log?.Invoke(item + ": " + (ex != null ? ex.GetType().Name + " " + ex.Message : "unknown"));
    }

    internal void Reset()
    {
        if (TrippedCount == 0) return;
        Array.Clear(_tripped, 0, _tripped.Length);
        TrippedCount = 0;
    }

    /// <summary>What the player sees on the settings page; empty while everything works.</summary>
    internal string Summary()
    {
        if (TrippedCount == 0) return string.Empty;
        string names = string.Empty;
        for (int i = 0; i < _tripped.Length; i++)
        {
            if (!_tripped[i]) continue;
            names += (names.Length == 0 ? string.Empty : "、") + Name((SkipItem)i);
        }
        return "本局有 " + TrippedCount + " 项出错，已恢复原版播放：" + names;
    }

    internal static string Name(SkipItem item)
    {
        return item switch
        {
            SkipItem.Speeds => "动画加速",
            SkipItem.Waits => "缩短等待",
            SkipItem.Videos => "全屏视频",
            SkipItem.Camera => "镜头瞬切",
            SkipItem.BattleTimelines => "战斗动作",
            SkipItem.BattleIntro => "进入战斗",
            SkipItem.BattleNumbers => "攻防点数",
            SkipItem.BattleEnding => "离开战斗",
            SkipItem.PlayedCard => "出牌翻面",
            SkipItem.EventResults => "占卜和轮盘",
            SkipItem.SkillVideo => "技能视频",
            SkipItem.OpeningVideo => "开局皮肤视频",
            SkipItem.StarUp => "升星",
            SkipItem.Victory => "胜利字样",
            SkipItem.Entrances => "瞬间登场",
            _ => "其他",
        };
    }
}
