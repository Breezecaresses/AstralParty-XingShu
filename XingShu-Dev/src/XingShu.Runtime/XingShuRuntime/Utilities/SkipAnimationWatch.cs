using System;
using System.Collections.Generic;
using System.Reflection;
using Core;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.Playables;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Looks at the windows the game has on screen, for two purposes: to tell what a wait is for, and to speed up the
/// interface transitions and videos the game waits on. It only observes and changes play rates, so the game still
/// walks through every step by itself. Each piece is guarded separately, see <see cref="SkipAnimationGuards"/>.
/// </summary>
internal sealed class SkipAnimationWatch
{
    private const int CardHoldMs = 1500;
    private const int ResultHoldMs = 1000;
    private const int BattleTextHoldMs = 600;
    private const int TipToleranceMs = 40;
    private const int VideoPlaying = 5;
    private const int VideoFinished = 6;
    private const double VeilSeconds = 0.2d;
    private const double EntranceSeconds = 5d;
    private const int MaxCachedClipControllers = 32;

    private readonly SkipAnimationGuards _guards;

    /// <summary>Everything whose rate we changed, with the rate it had.</summary>
    private readonly Dictionary<object, float> _rates = new Dictionary<object, float>();
    private readonly List<object> _released = new List<object>();

    // The game reads its own speed and divides by it right before some waits.
    private int _performReadFrame = -1;
    private bool _performKept;
    private bool _performEntering;
    private float _entranceUntil;
    private int _diceReadFrame = -1;
    private bool _diceBoosted;

    private object _video;
    private float _videoRate = 1f;

    private SkillWindow _skillWindow;
    private object _skillCts;
    private bool _skillPending;
    private double _skillSince;

    private CrabManager _crab;
    private MapGimmickManager _crabOwner;
    private PlayableDirector _crabDirector;

    private HastenRoadManager[] _roads;

    private GObject _veiled;
    private float _veiledAlpha;
    private double _veiledUntil;
    private bool _cardSeen;
    private readonly Dictionary<long, double> _hiddenSince = new Dictionary<long, double>();
    private readonly Dictionary<int, float[]> _characterClipDurations = new Dictionary<int, float[]>();

    // The battle video we have taken over: its first cue point is done, the rest follows once the stage is set.
    private FightWindow _intro;
    private object _introPlayer;
    private int _introFrame;
    private double _introStartTime;
    private const double IntroTimeoutSeconds = 5d;

    internal SkipAnimationWatch(SkipAnimationGuards guards)
    {
        _guards = guards;
    }

    // ── What is this wait for? ──────────────────────────────────────────────

    /// <param name="kept">This performance is to be played in full, so its waits stay as they are, however long.</param>
    internal void NotePerformRead(bool entering, bool kept)
    {
        _performReadFrame = Time.frameCount;
        _performEntering = entering;
        _performKept = kept;
    }

    internal void NoteDiceRead(bool boosted)
    {
        _diceReadFrame = Time.frameCount;
        _diceBoosted = boosted;
    }

    internal SkipWait Classify(int ms, bool isSpan, in SkipAnimationContext ctx, UIManager ui)
    {
        int frame = Time.frameCount;
        if (isSpan && _diceReadFrame == frame)
        {
            _diceReadFrame = -1;
            return new SkipWait(SkipPart.DiceMove, _diceBoosted ? SkipWaitKind.Untouched : SkipWaitKind.Motion);
        }
        // The first of these is as long as the whole entrance, and the match waits for it.
        if (!isSpan && _performReadFrame == frame && _performEntering)
        {
            _entranceUntil = Math.Max(_entranceUntil, Time.time + ms / 1000f);
        }
        if (!isSpan && _performReadFrame == frame && (_performKept || ms <= SkipAnimationPolicy.AlreadyScaledCapMs * ctx.Clock))
        {
            _performReadFrame = -1;
            return new SkipWait(SkipPart.Skill, SkipWaitKind.Untouched);
        }

        if (isSpan && ClaimTip(ms, ui, out SkipWait tip)) return tip;
        if (isSpan && IsCharacterClip(ms)) return new SkipWait(SkipPart.DiceMove, SkipWaitKind.Untouched);
        if (ctx.InBattleShow) return ClassifyBattle(ms, isSpan, ui);
        if (isSpan) return new SkipWait(SkipPart.Skill, IsDreamEffect(ms) ? SkipWaitKind.Untouched : SkipWaitKind.Motion);
        return ClassifyBoard(ms, ui);
    }

    /// <summary>
    /// A hold that goes with something we speed up. When that piece has failed and plays at its own pace again,
    /// the hold has to keep its own length too, or the window closes halfway through.
    /// </summary>
    private SkipWait Hold(SkipPart part, SkipItem item, SkipWaitKind kind = SkipWaitKind.Reading)
    {
        return new SkipWait(part, _guards.Ok(item) ? kind : SkipWaitKind.Untouched);
    }

    private SkipWait ClassifyBattle(int ms, bool isSpan, UIManager ui)
    {
        if (isSpan || ms < BattleTextHoldMs) return new SkipWait(SkipPart.Battle, SkipWaitKind.Motion);

        // The bystanders' "fight back or dodge" result hides itself later and nobody waits for it.
        FightWindow fight = ShownNativeWindows.Find<FightWindow>(ui);
        bool bystander = ms == CardHoldMs && fight?.contentPane is UIFightWindow win
            && win.group__audienceChoiceResult != null && win.group__audienceChoiceResult.visible;
        return Hold(SkipPart.Battle, SkipItem.BattleNumbers, bystander ? SkipWaitKind.Untouched : SkipWaitKind.Reading);
    }

    private SkipWait ClassifyBoard(int ms, UIManager ui)
    {
        if (ms == CardHoldMs && ShownNativeWindows.Find<CardWindow>(ui)?.contentPane is UICardWindow card
            && card.showContent.selectedIndex == 2)
        {
            return Hold(SkipPart.PlayedCard, SkipItem.PlayedCard, SkipWaitKind.CardFace);
        }
        if (IsRoadTurn(ms) || (ms == ResultHoldMs && IsMinimapFrame()))
        {
            return new SkipWait(SkipPart.Skill, SkipWaitKind.Untouched);
        }

        if (FindCrab(ms))
        {
            return new SkipWait(SkipPart.Skill, SkipWaitKind.Reading);
        }

        if (ms >= ResultHoldMs)
        {
            if (Shown<UpgradeWindow>(ui)) return Hold(SkipPart.StarUp, SkipItem.StarUp);
            if (Shown<LuckyStarMissionWindow>(ui) || Shown<RoomTermsWindow>(ui) || Shown<BattleHintWindow>(ui))
            {
                return new SkipWait(SkipPart.Banner, SkipWaitKind.Reading);
            }
            if (Shown<LandDivinationWindow>(ui) || Shown<LandLotteryWindow>(ui))
            {
                return Hold(SkipPart.Skill, SkipItem.EventResults);
            }
            if (Shown<LandEventWindow>(ui) || Shown<LandGambleWindow>(ui) || Shown<VoteRelicWindow>(ui) || Shown<AssistVoteBaseWindow>(ui))
            {
                return new SkipWait(SkipPart.Skill, SkipWaitKind.Reading);
            }
        }
        else if (ms == 500 && Shown<LandRollGoldWindow>(ui))
        {
            return new SkipWait(SkipPart.Skill, SkipWaitKind.Reading);
        }
        return new SkipWait(SkipPart.Skill, SkipWaitKind.Motion);
    }

    private static bool Shown<T>(UIManager ui) where T : BaseWindow => ShownNativeWindows.Find<T>(ui) != null;

    private sealed class Tip
    {
        internal readonly Func<UITipsWindow, GObject> Part;
        internal readonly int[] Ms;
        internal readonly bool HoldsMatch;
        internal float ClaimedUntil;

        internal Tip(Func<UITipsWindow, GObject> part, bool holdsMatch, params int[] ms)
        {
            Part = part;
            Ms = ms;
            HoldsMatch = holdsMatch;
        }

        internal bool Lasts(int ms)
        {
            foreach (int own in Ms)
            {
                if (Math.Abs(own - ms) <= TipToleranceMs) return true;
            }
            return false;
        }
    }

    private readonly Tip[] _tips =
    {
        // The lengths the game passes in, not the defaults of its methods.
        // The first three hide by themselves while the match goes on; shortening them saves nothing.
        new Tip(w => w.yourRoundStart, false, 1500),
        new Tip(w => w.com_RoundStart, false, 2000),
        new Tip(w => w.changeActionOrder, false, 1500),
        new Tip(w => w.common, true, 1000, 2000),
        new Tip(w => w.roundReward, true, 2000, 500),
        new Tip(w => w.passiveSkillTrigger, true, 500),
        new Tip(w => w.levelUp, true, 500),
        new Tip(w => w.lotteryRound, true, 2000, 1000),
        new Tip(w => w.com_ChosenOne, true, 1500, 1000),
        new Tip(w => w.com_HeroTrialTaskCompleteTip, true, 1500),
        new Tip(w => w.com_PveTaskTip, true, 1500, 500),
        new Tip(w => w.com_PveClueTaskTip, true, 1100),
        // A page of story, shown once; it takes its five seconds to read.
        new Tip(w => w.com_PveClueTaskTip, false, 5000),
    };

    /// <summary>The game shows a tip and starts its wait in one go, so the first matching wait is the tip's own.</summary>
    private bool ClaimTip(int ms, UIManager ui, out SkipWait wait)
    {
        wait = default;
        if (!(ShownNativeWindows.Find<TipsWindow>(ui)?.contentPane is UITipsWindow win)) return false;
        float now = Time.time;
        for (int i = 0; i < _tips.Length; i++)
        {
            Tip tip = _tips[i];
            if (now < tip.ClaimedUntil || !tip.Lasts(ms)) continue;
            GObject part = tip.Part(win);
            if (part == null || !part.visible) continue;
            // The caller reports the final length through NoteResolved.
            _claimed = tip;
            wait = new SkipWait(SkipPart.Banner, tip.HoldsMatch ? SkipWaitKind.Reading : SkipWaitKind.Lingering);
            return true;
        }
        return false;
    }

    private Tip _claimed;

    internal void NoteResolved(int originalMs, int resolvedMs)
    {
        if (_claimed != null)
        {
            _claimed.ClaimedUntil = Time.time + resolvedMs / 1000f - 0.02f;
            _claimed = null;
        }
        if (_crabDirector == null) return;
        PlayableGraph graph = _crabDirector.playableGraph;
        _crabDirector = null;
        if (resolvedMs >= originalMs || !graph.IsValid() || graph.GetRootPlayableCount() <= 0) return;
        graph.GetRootPlayable(0).SetSpeed(originalMs / (double)Math.Max(1, resolvedMs));
    }

    /// <summary>
    /// Falling, getting up and appearing: the game has already divided the clip by the speed the character moves at.
    /// </summary>
    private bool IsCharacterClip(int ms)
    {
        List<BattlePlayerData> players = SimpleSingletonProvider<GameLogicManager>.inst?.battle?.PlayerDatas;
        if (players == null) return false;
        foreach (BattlePlayerData data in players)
        {
            CharacterAnimator owner = data?.CharacterInst != null ? data.CharacterInst.characterAnimator : null;
            Animator animator = owner != null ? owner.animator : null;
            RuntimeAnimatorController controller = animator != null ? animator.runtimeAnimatorController : null;
            if (animator == null || animator.speed <= 0f || controller == null) continue;
            float[] lengths = CharacterClipLengths(controller);
            for (int i = 0; i < lengths.Length; i++)
            {
                if (Math.Abs(lengths[i] / animator.speed * 1000f - ms) <= 2f) return true;
            }
        }
        return false;
    }

    private float[] CharacterClipLengths(RuntimeAnimatorController controller)
    {
        int key = controller.GetInstanceID();
        if (_characterClipDurations.TryGetValue(key, out float[] cached)) return cached;
        AnimationClip[] clips = controller.animationClips;
        int count = 0;
        if (clips != null)
        {
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip == null) continue;
                string name = clip.name;
                if (name == "Die" || name == "Sleep" || name == "Show") count++;
            }
        }
        float[] lengths = count == 0 ? Array.Empty<float>() : new float[count];
        if (count > 0 && clips != null)
        {
            int idx = 0;
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip == null) continue;
                string name = clip.name;
                if (name == "Die" || name == "Sleep" || name == "Show") lengths[idx++] = clip.length;
            }
        }
        if (_characterClipDurations.Count >= MaxCachedClipControllers) _characterClipDurations.Clear();
        _characterClipDurations[key] = lengths;
        return lengths;
    }

    /// <summary>
    /// Whether a monster is about to come in. It stands on the board out of sight until its entrance shows it, and the
    /// game reads the speed for the whole entrance before that. Some are kept out of sight on purpose, so one that stays
    /// like that no longer counts.
    /// </summary>
    internal bool MonsterEntering()
    {
        List<BattlePlayerData> players = SimpleSingletonProvider<GameLogicManager>.inst?.battle?.PlayerDatas;
        if (players == null) return false;
        // Once it is in sight, the rest of its entrance still belongs to it.
        if (Time.time < _entranceUntil) return true;
        double now = ThinkingClock.RealSeconds();
        for (int i = players.Count - 1; i >= 0; i--)
        {
            BattlePlayerData data = players[i];
            if (data == null || data.characterType != CharacterType.Monster || data.CharacterInst == null) continue;
            CharacterAnimator animator = data.CharacterInst.characterAnimator;
            if (animator == null || !Mathf.Approximately(animator.transform.localScale.x, 0f) || data.Property?.HP == null || data.Property.HP.Value <= 0 || data.player == null) continue;
            long id = data.player.Id;
            if (!_hiddenSince.TryGetValue(id, out double since)) _hiddenSince[id] = since = now;
            if (now - since < EntranceSeconds) return true;
        }
        return false;
    }

    /// <summary>The arrows on a speed road turn round at their own pace before the character sets off.</summary>
    private bool IsRoadTurn(int ms)
    {
        if (_roads == null) _roads = UnityEngine.Object.FindObjectsOfType<HastenRoadManager>();
        foreach (HastenRoadManager road in _roads)
        {
            if (road == null || road.MovingTransform == null || road.Components == null) continue;
            float seconds = road.TurnTime + road.TurnInterval * Math.Max(0, road.Components.Count - 1);
            if (Math.Abs(seconds * 1000f - ms) <= 2f) return true;
        }
        return false;
    }

    /// <summary>The frame shown where the minimap was clicked hides itself; the match does not wait for it.</summary>
    private static bool IsMinimapFrame()
    {
        GObject frame = SimpleSingletonProvider<GameLogicManager>.inst?.battle?.battleInfo?.UIObject?.com_MapInfo?.com_Minimap?.image_Frame;
        return frame != null && frame.visible;
    }

    /// <summary>The celebration on this map runs beside the match at its own pace and is hidden when its wait ends.</summary>
    private static bool IsDreamEffect(int ms)
    {
        if (!(Gimmick() is MapGimmickManager020 dream) || dream.DreamEffects == null) return false;
        foreach (GameObject effect in dream.DreamEffects)
        {
            if (effect == null || !effect.activeSelf) continue;
            Animator animator = effect.GetComponentInChildren<Animator>();
            if (animator != null && Math.Abs(animator.GetCurrentAnimatorStateInfo(0).length * 1000f - ms) <= 2f) return true;
        }
        return false;
    }

    private static MapGimmickManager Gimmick()
    {
        return SimpleSingletonProvider<LandManager>.hasInstance ? SimpleSingletonProvider<LandManager>.inst.MapGimmickManager : null;
    }

    /// <summary>
    /// The crab's timeline and the wait for it start together. Shortening one means speeding up the other,
    /// otherwise the crab is still walking when the match goes on.
    /// </summary>
    private bool FindCrab(int ms)
    {
        _crabDirector = null;
        if (!(Gimmick() is MapGimmickManager015 owner)) return false;
        if (_crabOwner != owner || _crab == null)
        {
            _crabOwner = owner;
            _crab = UnityEngine.Object.FindObjectOfType<CrabManager>();
        }
        PlayableDirector director = _crab != null ? _crab.GetComponent<PlayableDirector>() : null;
        if (director == null || director.state != PlayState.Playing || director.time > 0.05) return false;
        if ((int)Mathf.Ceil((float)director.duration * 1000f) != ms) return false;
        _crabDirector = director;
        return true;
    }

    // ── Every frame ─────────────────────────────────────────────────────────

    internal void Tick(in SkipAnimationConfig cfg, in SkipAnimationContext ctx, UIManager ui, GameLogicManager logic)
    {
        float battle = SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Battle, in cfg, in ctx);
        float skill = SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Skill, in cfg, in ctx);
        float ending = SkipAnimationPolicy.ResolveTransitionRate(SkipPart.BattleEnding, in cfg, in ctx);
        float played = SkipAnimationPolicy.ResolveTransitionRate(SkipPart.PlayedCard, in cfg, in ctx);
        float starUp = SkipAnimationPolicy.ResolveTransitionRate(SkipPart.StarUp, in cfg, in ctx);
        float victory = SkipAnimationPolicy.ResolveTransitionRate(SkipPart.Victory, in cfg, in ctx);
        bool jump = SkipAnimationPolicy.JumpsToEnd(cfg.Mode);
        FightWindow fightWindow = ShownNativeWindows.Find<FightWindow>(ui);
        UIFightWindow fight = fightWindow?.contentPane as UIFightWindow;

        ContinueIntro(force: false);

        // One video at a time; the first one playing sets the rate.
        GGraph video = null;
        float videoRate = 1f;
        SkipItem videoItem = SkipItem.BattleIntro;

        if (_guards.Ok(SkipItem.BattleIntro))
        {
            try
            {
                if (fight != null && fight.step.selectedIndex == 2 && _intro == null)
                {
                    video = fight.com_Show.loader_Movie;
                    videoRate = SkipAnimationPolicy.ResolveVideoRate(SkipPart.BattleIntro, in cfg, in ctx);
                    if (jump && videoRate > 1f && TakeOverIntro(fightWindow, video, logic)) video = null;
                }
            }
            catch (Exception ex) { _guards.Trip(SkipItem.BattleIntro, ex); }
        }

        if (_guards.Ok(SkipItem.BattleEnding))
        {
            try
            {
                if (fight != null) Hasten(fight.com_Show.fightOver, ending, jump);
            }
            catch (Exception ex) { _guards.Trip(SkipItem.BattleEnding, ex); }
        }

        if (_guards.Ok(SkipItem.BattleNumbers))
        {
            try
            {
                if (fight != null) TickBattleNumbers(fight, battle);
            }
            catch (Exception ex) { _guards.Trip(SkipItem.BattleNumbers, ex); }
        }

        if (_guards.Ok(SkipItem.PlayedCard))
        {
            try
            {
                TickPlayedCard(ShownNativeWindows.Find<CardWindow>(ui)?.contentPane as UICardWindow, played, jump, cfg.CardsPassBy);
            }
            catch (Exception ex)
            {
                _guards.Trip(SkipItem.PlayedCard, ex);
                Unveil();
            }
        }

        if (_guards.Ok(SkipItem.EventResults))
        {
            try
            {
                if (ShownNativeWindows.Find<LandLotteryWindow>(ui)?.contentPane is UILandLotteryWindow lottery)
                {
                    SetTween(lottery.com_lotteryTurntable, skill);
                }
                if (ShownNativeWindows.Find<LandDivinationWindow>(ui)?.contentPane is UILandDivinationWindow divination)
                {
                    SetTween(divination.btn_Divination_1, skill);
                    SetTween(divination.btn_Divination_2, skill);
                }
            }
            catch (Exception ex) { _guards.Trip(SkipItem.EventResults, ex); }
        }

        if (_guards.Ok(SkipItem.StarUp))
        {
            try
            {
                if (ShownNativeWindows.Find<UpgradeWindow>(ui)?.contentPane is UIUpgradeWindow upgrade && upgrade.type.selectedIndex == 0)
                {
                    Hasten(upgrade.com_PVPLabel.Cut_in_Lv1, starUp, jump);
                    Hasten(upgrade.com_PVPLabel.Cut_in_Lv2, starUp, jump);
                    Hasten(upgrade.com_PVPLabel.Cut_in_Lv3, starUp, jump);
                }
            }
            catch (Exception ex) { _guards.Trip(SkipItem.StarUp, ex); }
        }

        if (_guards.Ok(SkipItem.Victory))
        {
            try
            {
                if (ctx.SettlementShowing && ui.currentPanel is BattleSettlementPanel panel && panel.UIObject != null)
                {
                    Hasten(panel.UIObject.com_Victory.Victory_Cut_in, victory, jump);
                }
            }
            catch (Exception ex) { _guards.Trip(SkipItem.Victory, ex); }
        }

        if (_guards.Ok(SkipItem.OpeningVideo))
        {
            try
            {
                if (ctx.OpeningShow)
                {
                    video = logic?.battle?.battleInfo?.UIObject?.graph_ShowTime;
                    videoRate = SkipAnimationPolicy.ResolveVideoRate(SkipPart.OpeningVideo, in cfg, in ctx);
                    videoItem = SkipItem.OpeningVideo;
                    if (jump && videoRate > 1f && EndOpeningVideo(logic?.battle?.battleInfo, video)) video = null;
                }
            }
            catch (Exception ex) { _guards.Trip(SkipItem.OpeningVideo, ex); }
        }

        if (_guards.Ok(SkipItem.SkillVideo))
        {
            try
            {
                SkillWindow shown = ShownNativeWindows.Find<SkillWindow>(ui);
                float rate = SkipAnimationPolicy.ResolveVideoRate(SkipPart.SkillVideo, in cfg, in ctx);
                TickSkill(shown, rate, SkipAnimationPolicy.SkillVideoSeconds(cfg.Mode, in ctx));
            }
            catch (Exception ex) { _guards.Trip(SkipItem.SkillVideo, ex); }
        }

        if (_guards.Ok(videoItem))
        {
            try { TickVideo(video, videoRate); }
            catch (Exception ex) { _guards.Trip(videoItem, ex); }
        }
    }

    /// <summary>
    /// A card somebody played comes in with its back up and then turns. Skipped at once, it lies face up from the start.
    /// When cards are to pass by, it is not seen at all. The one the others may answer is a picture of its own.
    /// </summary>
    private void TickPlayedCard(UICardWindow card, float rate, bool jump, bool passBy)
    {
        bool shown = card != null && card.showContent.selectedIndex == 2;
        if (shown)
        {
            jump |= passBy;
            Hasten(card.com_CardResult.showCard, rate, jump);
            Hasten(card.com_CardResult.showWaitReverse, rate, jump);
            if (jump && rate > 1f) GTween.GetTween(card.com_CardResult.com_ShowCard)?.Kill(true);
            else SetTween(card.com_CardResult.com_ShowCard, rate);
        }

        // Only for the moment the window is up without need. If it stays, something in it is waiting for an answer.
        double now = ThinkingClock.RealSeconds();
        if (shown && !_cardSeen && passBy && rate > 1f)
        {
            _veiled = card.com_CardResult;
            _veiledAlpha = _veiled.alpha;
            _veiledUntil = now + VeilSeconds;
            _veiled.alpha = 0f;
        }
        else if (!shown || now >= _veiledUntil)
        {
            Unveil();
        }
        _cardSeen = shown;
    }

    private void Unveil()
    {
        GObject veiled = _veiled;
        _veiled = null;
        if (veiled != null && !veiled.isDisposed) veiled.alpha = _veiledAlpha;
    }

    private void TickBattleNumbers(UIFightWindow fight, float rate)
    {
        UIFight_Com_Value value = fight.com_value;
        if (value != null && value.visible)
        {
            SetRate(value.Cut_in, rate);
            RateCards(value.list_atk, rate);
            RateCards(value.list_def, rate);
        }

        global::BattleShowDirector show = BattleSceneController.inst != null ? BattleSceneController.inst.directorManager : null;
        if (show == null) return;
        UIFight_Com_Point attack = show.attacker != null ? show.attacker._UI?.com_Attack?.com_Point : null;
        UIFight_Com_Point defend = show.victim != null ? show.victim._UI?.com_Defend?.com_Point : null;
        if (attack != null) SetRate(attack.aMovie_Dice, rate);
        if (defend != null) SetRate(defend.aMovie_Dice, rate);
    }

    private void RateCards(GList list, float rate)
    {
        if (list == null) return;
        for (int i = 0; i < list.numChildren; i++)
        {
            if (!(list.GetChildAt(i) is UIFight_Com_Value_Card card)) continue;
            SetRate(card.Card_Cut_in, rate);
            // The staggered start is a separate timer that the transition's own rate does not reach.
            SetTween(card.Card_Cut_in, rate);
        }
    }

    /// <summary>
    /// Ends a character's skill video the way the game does when the video is over. The game creates a fresh wait
    /// token when the video becomes ready, so a token we have not seen before means this video is really playing.
    /// </summary>
    private void TickSkill(SkillWindow shown, float rate, float keepSeconds)
    {
        bool firstSight = shown != null && !ReferenceEquals(shown, _skillWindow);
        if (firstSight) _skillWindow = shown;
        if (_skillWindow == null) return;
        object cts = SkillCts.GetValue(_skillWindow);
        // What the window holds when it opens is left over from the previous video, unless OnVideoReady already started this one.
        if (shown == null)
        {
            _skillCts = cts;
            _skillPending = false;
            return;
        }
        if (firstSight)
        {
            _skillCts = cts;
            GGraph loader = (shown.contentPane as UISkillWindow)?.loader_Character;
            bool alreadyReady = cts is CtsInfo info && !info.IsCancellationRequested && loader != null && !loader.isDisposed && loader.visible && PlayingVideo(loader) != null;
            _skillPending = alreadyReady;
            if (alreadyReady) _skillSince = ThinkingClock.RealSeconds();
            else return;
        }
        else if (cts != null && !ReferenceEquals(cts, _skillCts))
        {
            _skillCts = cts;
            _skillPending = true;
            _skillSince = ThinkingClock.RealSeconds();
        }
        if (!_skillPending || rate <= 1f || ThinkingClock.RealSeconds() - _skillSince < keepSeconds) return;
        _skillPending = false;
        SkillFinished.Invoke(shown, new object[] { null, VideoFinished });
        SkippedVideos++;
    }

    /// <summary>
    /// Ends the video that opens a battle. The game sets the stage and brings the attacker in from two cue points
    /// inside that video, so both are carried out here, in order, before it is reported as finished.
    /// Returns false when the stage is already set; the video is then played faster instead.
    /// </summary>
    private bool TakeOverIntro(FightWindow window, GGraph graph, GameLogicManager logic)
    {
        if (logic?.fight == null || StageIsSet(window, logic)) return false;
        object player = graph != null && !graph.isDisposed && graph.visible ? PlayingVideo(graph) : null;
        if (player == null || IsPaused(player)) return false;

        // Look everything up before touching anything.
        _ = FightFinish;
        _ = CueType;
        FieldInfo callback = player.GetType().GetField("cuePointCallback", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingFieldException("CriMana cuePointCallback");
        FieldInfo statusCb = player.GetType().GetField("statusChangeCallback", BindingFlags.Instance | BindingFlags.Public);
        object original = callback.GetValue(player);
        object originalStatus = statusCb != null ? statusCb.GetValue(player) : null;
        try
        {
            // The video must not raise the same cue points or auto-finish before cue 1 runs. The game sets these anew for every video.
            callback.SetValue(player, null);
            if (statusCb != null) statusCb.SetValue(player, null);
            RaiseCue(window, player, 0);
        }
        catch
        {
            callback.SetValue(player, original);
            if (statusCb != null) statusCb.SetValue(player, originalStatus);
            throw;
        }
        _intro = window;
        _introPlayer = player;
        _introFrame = Time.frameCount;
        _introStartTime = ThinkingClock.RealSeconds();
        return true;
    }

    /// <summary>A strike back keeps the stage of the fight before it, with the two sides changed over.</summary>
    private static bool StageIsSet(FightWindow window, GameLogicManager logic)
    {
        if (!logic.fight.fightStatus) return false;
        global::BattleShowDirector show = BattleSceneController.inst != null ? BattleSceneController.inst.directorManager : null;
        if (show == null || !TryGetFighters(window, out long attacker, out long defender)) return true;
        return show.attackerId == attacker && show.defendeId == defender;
    }

    private static readonly FieldInfo AttackerField = typeof(FightWindow).GetField("_AttackerData", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo DefenderField = typeof(FightWindow).GetField("_DefenderData", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>The two sides the battle window was opened for.</summary>
    internal static bool TryGetFighters(FightWindow window, out long attacker, out long defender)
    {
        attacker = 0L;
        defender = 0L;
        if (window == null) return false;
        attacker = (AttackerField?.GetValue(window) as BattlePlayerData)?.player?.Id ?? 0L;
        defender = (DefenderField?.GetValue(window) as BattlePlayerData)?.player?.Id ?? 0L;
        return attacker != 0L && defender != 0L;
    }

    /// <summary>Continues any taken-over battle intro even while skipping is temporarily paused.</summary>
    internal void PollPendingIntro()
    {
        if (_intro != null) ContinueIntro(force: false);
    }

    /// <summary>The game pauses the video while it prepares the stage; once it runs again, the rest can follow.</summary>
    private void ContinueIntro(bool force)
    {
        if (_intro == null) return;
        bool timedOut = ThinkingClock.RealSeconds() - _introStartTime >= IntroTimeoutSeconds;
        bool windowGone = _intro.isDisposed || !_intro.isShowing;
        try
        {
            if (!force && !timedOut && !windowGone && (Time.frameCount == _introFrame || IsPaused(_introPlayer))) return;
        }
        catch (Exception ex) { _guards.Trip(SkipItem.BattleIntro, ex); }

        FightWindow window = _intro;
        object player = _introPlayer;
        _intro = null;
        _introPlayer = null;
        if (window.isDisposed) return;
        try
        {
            if (window.isShowing) RaiseCue(window, player, 1);
        }
        catch (Exception ex) { _guards.Trip(SkipItem.BattleIntro, ex); }
        // Whatever happened above, the match is waiting for this.
        try
        {
            if (!window.isDisposed)
            {
                FightFinish.Invoke(window, new object[] { null, VideoFinished });
                SkippedVideos++;
            }
        }
        catch (Exception ex) { _guards.Trip(SkipItem.BattleIntro, ex); }
    }

    private static void RaiseCue(FightWindow window, object player, int type)
    {
        object point = Activator.CreateInstance(FightCue.GetParameters()[0].ParameterType);
        CueType.SetValue(point, type);
        FightCue.Invoke(window, new[] { point, player });
    }

    /// <summary>Does what the game does when a character's entrance video is over.</summary>
    private bool EndOpeningVideo(BattleInfoPanel panel, GGraph graph)
    {
        if (panel == null || graph == null || graph.isDisposed || !graph.visible || PlayingVideo(graph) == null) return false;
        FieldInfo field = ShowTimeField ?? throw new MissingFieldException("BattleInfoPanel.showTimeTsc");
        if (!(field.GetValue(panel) is UniTaskCompletionSource waiting)) return false;
        waiting.TrySetResult();
        graph.shape.visible = false;
        SimpleSingletonProvider<CriMovieManager>.inst.StopAndDestroy(graph);
        SkippedVideos++;
        return true;
    }

    private static bool IsPaused(object player)
    {
        MethodInfo paused = player.GetType().GetMethod("IsPaused", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null)
            ?? throw new MissingMethodException("CriMana IsPaused");
        return (bool)paused.Invoke(player, null);
    }

    private static readonly MethodInfo FightCueMethod = typeof(FightWindow).GetMethod("FightCuePoint", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo FightFinishMethod = typeof(FightWindow).GetMethod("FightFinish", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo ShowTimeField = typeof(BattleInfoPanel).GetField("showTimeTsc", BindingFlags.Instance | BindingFlags.NonPublic);
    private static MethodInfo FightCue => FightCueMethod ?? throw new MissingMethodException("FightWindow.FightCuePoint");
    private static MethodInfo FightFinish => FightFinishMethod ?? throw new MissingMethodException("FightWindow.FightFinish");
    private static FieldInfo CueType => FightCue.GetParameters()[0].ParameterType.GetField("type", BindingFlags.Instance | BindingFlags.Public)
        ?? throw new MissingFieldException("CriMana EventPoint.type");

    internal int SkippedVideos { get; private set; }

    private static readonly FieldInfo SkillCtsField = typeof(SkillWindow).GetField("skillShowCts", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo SkillFinishedMethod = typeof(SkillWindow).GetMethod("OnVideoFinished", BindingFlags.Instance | BindingFlags.NonPublic);
    private static FieldInfo SkillCts => SkillCtsField ?? throw new MissingFieldException("SkillWindow.skillShowCts");
    private static MethodInfo SkillFinished => SkillFinishedMethod ?? throw new MissingMethodException("SkillWindow.OnVideoFinished");

    // ── Video rate. The player's assembly is not one we compile against. ────

    private void TickVideo(GGraph graph, float rate)
    {
        object player = graph != null && !graph.isDisposed && graph.visible ? PlayingVideo(graph) : null;
        if (player == null)
        {
            _video = null;
            _videoRate = 1f;
            return;
        }
        if (ReferenceEquals(player, _video) && Mathf.Approximately(rate, _videoRate)) return;
        if (!ReferenceEquals(player, _video) && rate <= 1f) return;
        if (!SpeedVideos.Has(player)) SetVideoSpeed(player, rate);
        if (rate > 1f && !ReferenceEquals(player, _video)) SkippedVideos++;
        _video = player;
        _videoRate = rate;
    }

    internal float VideoRate(object player) => player != null && ReferenceEquals(player, _video) ? _videoRate : 1f;

    private static object PlayingVideo(GGraph graph)
    {
        GameObject host = graph.shape?.gameObject;
        Component controller = host != null ? host.GetComponent(typeof(CriManaMovieControllerForGGraph)) : null;
        if (controller == null) return null;
        PropertyInfo playerProperty = typeof(CriManaMovieControllerForGGraph).GetProperty("player", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingMemberException("CriMana player");
        object player = playerProperty.GetValue(controller, null);
        if (player == null) return null;
        PropertyInfo status = player.GetType().GetProperty("status", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingMemberException("CriMana status");
        return Convert.ToInt32(status.GetValue(player, null)) == VideoPlaying ? player : null;
    }

    private static void SetVideoSpeed(object player, float rate)
    {
        MethodInfo setSpeed = player.GetType().GetMethod("SetSpeed", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(float) }, null)
            ?? throw new MissingMethodException("CriMana SetSpeed");
        setSpeed.Invoke(player, new object[] { rate });
    }

    // ── Play rates, and putting them back ───────────────────────────────────

    /// <summary>
    /// Plays a full-screen transition faster, or moves it straight to its last frame. Ending it this way still
    /// carries out the steps attached to it, in order; only transitions nested inside it (the stars) do not play.
    /// </summary>
    private void Hasten(Transition transition, float rate, bool jump)
    {
        if (!jump || rate <= 1f)
        {
            SetRate(transition, rate);
            return;
        }
        SetRate(transition, 1f);
        if (transition != null && transition.playing) transition.Stop(true, true);
    }

    private void SetRate(object target, float rate)
    {
        if (target == null) return;
        bool owned = _rates.TryGetValue(target, out float original);
        if (rate <= 1f)
        {
            if (!owned) return;
            WriteRate(target, original);
            _rates.Remove(target);
            return;
        }
        float current = ReadRate(target);
        if (!owned) _rates[target] = current;
        if (!Mathf.Approximately(current, rate)) WriteRate(target, rate);
    }

    private static float ReadRate(object target) => target is Transition t ? t.timeScale : ((GMovieClip)target).timeScale;

    private static void WriteRate(object target, float rate)
    {
        if (target is Transition transition) transition.timeScale = rate;
        else ((GMovieClip)target).timeScale = rate;
    }

    /// <summary>Tweens are thrown away after use, so there is nothing to put back.</summary>
    private static void SetTween(object target, float rate)
    {
        if (target != null && rate > 1f) GTween.GetTween(target)?.SetTimeScale(rate);
    }

    internal void Release(bool forceIntro = false)
    {
        // Only force-finish an in-progress battle intro when leaving the match (Forget); while paused mid-SyncBuffEffect,
        // PollPendingIntro() will finish it safely once FightCuePoint unpauses the CriMana.Player.
        ContinueIntro(force: forceIntro);
        Unveil();
        if (_rates.Count > 0)
        {
            _released.Clear();
            _released.AddRange(_rates.Keys);
            foreach (object target in _released)
            {
                // A window may be gone by now; the others still have to be put back.
                try { WriteRate(target, _rates[target]); }
                catch { }
            }
            _released.Clear();
            _rates.Clear();
        }
        if (_video != null)
        {
            object player = _video;
            _video = null;
            _videoRate = 1f;
            try { if (!SpeedVideos.Has(player)) SetVideoSpeed(player, 1f); }
            catch { }
        }
        _claimed = null;
        _crabDirector = null;
        _performReadFrame = -1;
        _diceReadFrame = -1;
        _skillPending = false;
    }

    /// <summary>Forget everything that belonged to the match that just ended.</summary>
    internal void Forget()
    {
        Release(forceIntro: true);
        _skillWindow = null;
        _skillCts = null;
        _crab = null;
        _crabOwner = null;
        _roads = null;
        _hiddenSince.Clear();
        _characterClipDurations.Clear();
        _entranceUntil = 0f;
        foreach (Tip tip in _tips) tip.ClaimedUntil = 0f;
    }
}
