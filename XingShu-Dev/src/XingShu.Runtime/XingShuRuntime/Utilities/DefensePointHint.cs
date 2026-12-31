using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Scene;
using Core.Unit;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using party.model;
using XingShu.Runtime;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Read-only advisor for the player's own fights, combining hand cards, combat rolls, and dodge odds: which cards to play, and
/// whether to defend or to dodge. The fight display says what it advises, and the cards worth playing get a rim.
/// </summary>
internal sealed class DefensePointHint : MonoBehaviour
{
    private static DefensePointHint _instance;
    private const string ConfigKey = "XINGSHU_DEFENSE_POINT_HINT";
    private static readonly FieldInfo DodgeNoAvailableField =
        typeof(FightWindow).GetField("dodgeNoAvailable", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo DefendCardCostField =
        typeof(FightWindow).GetField("defendCardCost", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo AttackCardCostField =
        typeof(FightWindow).GetField("attackCardCost", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    // The server confirms a played card within a second. After this long something went wrong with it.
    private const float MostUnderway = 3f;

    private readonly FightCardRim _rim = new FightCardRim();
    private readonly List<HandFightCard> _hand = new List<HandFightCard>();
    private readonly HashSet<int> _seenGuids = new HashSet<int>();
    private bool _enabled;
    private bool _attacks = XingShuConfigKeys.AttackHintEnabledDefault;
    private float _scale = XingShuConfigKeys.DefenseHintScaleDefault;
    private float _nextTick;
    // What was handed in last, and what it was worked out from.
    private FightAdvice _advice;
    private long _key;
    private int _recognized;
    private float _lookAgain;
    private float _underwaySince;
    private string _error;
    private float _errorAgain;

    internal static bool IsEnabled => _instance != null && _instance._enabled;
    /// <summary>Whether it also says which cards to play when he attacks.</summary>
    internal static bool Attacks => _instance != null
        ? _instance._attacks
        : XingShuConfigService.GetBool(XingShuConfigKeys.AttackHintEnabled, XingShuConfigKeys.AttackHintEnabledDefault);
    internal static float Scale => _instance != null
        ? _instance._scale
        : Mathf.Clamp(XingShuConfigService.GetFloat(XingShuConfigKeys.DefenseHintScale, XingShuConfigKeys.DefenseHintScaleDefault),
            XingShuConfigKeys.DefenseHintScaleMin, XingShuConfigKeys.DefenseHintScaleMax);

    internal static void SetEnabled(bool value)
    {
        if (_instance == null) return;
        _instance._enabled = value;
        XingShuConfigService.SetBool(ConfigKey, value);
        XingShuConfigService.Save();
        if (!value) _instance.Forget();
    }

    internal static void SetAttacks(bool value)
    {
        if (_instance != null) _instance._attacks = value;
        XingShuConfigService.SetBool(XingShuConfigKeys.AttackHintEnabled, value);
        XingShuConfigService.Save();
    }

    internal static void SetScale(float value)
    {
        float clamped = Mathf.Clamp(value, XingShuConfigKeys.DefenseHintScaleMin, XingShuConfigKeys.DefenseHintScaleMax);
        if (_instance != null) _instance._scale = clamped;
        XingShuConfigService.SetFloat(XingShuConfigKeys.DefenseHintScale, clamped);
        XingShuConfigService.Save();
    }

    public static void Install(GameObject host)
    {
        if (_instance != null) return;
        _instance = host.AddComponent<DefensePointHint>();
        _instance._enabled = XingShuConfigService.GetBool(ConfigKey, true);
        _instance._attacks = XingShuConfigService.GetBool(XingShuConfigKeys.AttackHintEnabled, XingShuConfigKeys.AttackHintEnabledDefault);
        _instance._scale = Mathf.Clamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.DefenseHintScale, XingShuConfigKeys.DefenseHintScaleDefault),
            XingShuConfigKeys.DefenseHintScaleMin,
            XingShuConfigKeys.DefenseHintScaleMax);
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + 0.1f;
        try { Tick(); }
        catch (Exception ex) { Fail(ex); }
    }

    // By now the game has dealt, moved and put away its cards for this frame, and nobody has seen them yet.
    private void LateUpdate()
    {
        try { _rim.Keep(); }
        catch (Exception ex)
        {
            RimFailed(ex);
            // The next tick works everything out anew and puts the rims back.
            _key = 0L;
        }
    }

    // The advice itself is still good, and it names the cards.
    private void RimFailed(Exception ex)
    {
        _rim.Clear();
        Report(ex);
    }

    // Nothing is handed in then, so that the display goes back to the odds after a moment.
    private void Fail(Exception ex)
    {
        Forget();
        Report(ex);
    }

    // The same error comes back with every tick, and once in ten seconds is enough of it.
    private void Report(Exception ex)
    {
        if (ex.Message == _error && Time.unscaledTime < _errorAgain) return;
        _error = ex.Message;
        _errorAgain = Time.unscaledTime + 10f;
        XingShuRuntimeHost.LogLifecycle("[XingShu DefenseHint] " + ex);
    }

    private void Forget()
    {
        _rim.Clear();
        _advice = null;
        _underwaySince = 0f;
    }

    private void Tick()
    {
        if (!_enabled || !SimpleSingletonProvider<SceneManager>.hasInstance ||
            SimpleSingletonProvider<SceneManager>.inst.currentType == null ||
            SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle ||
            !SimpleSingletonProvider<GameLogicManager>.hasInstance ||
            !SimpleSingletonProvider<UIManager>.hasInstance)
        {
            Forget();
            return;
        }
        // On the board already, so that the display is there when a fight begins.
        FightHudRuntime.Want();
        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        // A deputy can come and be gone again between two fights.
        MonsterKillProbability.WatchMonsters(logic);
        // Everything has been chosen already in a replay.
        if (logic.replay?.Session?.IsReplay == true)
        {
            Forget();
            return;
        }
        var fight = logic.fight?.battleFightData;
        if (fight == null || fight.isEnd)
        {
            Forget();
            // Before the next fight begins it is already clear who speaks to the defender. Otherwise the odds could flash up first.
            FightHudRuntime.LeaveAdvice(null, _scale);
            return;
        }
        if (fight.attackerInfo == null || fight.defenderInfo == null ||
            logic.account == null ||
            logic.battle?.PlayerDatas == null)
        {
            Forget();
            return;
        }
        long me = logic.account.GetPlayerID();
        bool defends = fight.defenderInfo.PlayerId == me;
        if (!defends && !(_attacks && fight.attackerInfo.PlayerId == me))
        {
            Forget();
            return;
        }
        // UIManager.Fight is a factory. Constructing it during login leaves CardPool
        // uninitialized and breaks the game's next scene unload in FightWindow.Dispose.
        var window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        var view = window?.contentPane as UIFightWindow;
        if (view == null || view.isDisposed || view.step == null ||
            view.step.selectedIndex < 2 || view.step.selectedIndex > 5)
        {
            Forget();
            return;
        }
        FightAdvice advice = defends ? Advise(logic, fight, window, view) : AdviseAttack(logic, fight, window, view);
        if (advice == null) Forget();
        // Null is handed in as well: as long as somebody advises the defender, the display leaves out the odds of a knock-out.
        FightHudRuntime.LeaveAdvice(advice, _scale);
    }

    /// <summary>Null while there is nothing to choose, and the very same object as long as the advice stays the same.</summary>
    private FightAdvice Advise(GameLogicManager logic, BattleFightData fight, FightWindow window, UIFightWindow view)
    {
        // Determine current combat sub-phase accurately:
        // - step == 3: card selection phase while Finish button is visible; once clicked READY, nothing is left to advise.
        // - step == 5: defend-vs-dodge choice phase while btn_Defend / btn_Dodge are visible;
        //              once clicked, both buttons hide while rolling dice into settlement.
        bool picking = IsPicking(view);
        bool choosing = view.step.selectedIndex == 5 &&
            ((view.btn_Defend != null && view.btn_Defend.visible) || (view.btn_Dodge != null && view.btn_Dodge.visible));
        if (!picking && !choosing) return null;
        if (!TryGetFighters(logic, fight, out BattlePlayerData attacker, out BattlePlayerData defender)) return null;

        int residueCost = 0;
        _hand.Clear();
        if (picking)
        {
            residueCost = ResolveResidueCost(logic, window, DefendCardCostField, defender, fight.defenderInfo, out bool underway);
            CollectHandFightCards(logic, view.com_Card, defender, fight.defenderInfo, EffectType.Defense, ref underway);
            if (WaitsForCard(underway, false)) return _advice;
        }

        int point = ResolveAttackPoint(fight.attackerInfo, choosing);
        long hp = defender.Property.HP.Value;
        long bonus = MonsterKillProbability.SyncedPveMarkDamage(attacker, defender);
        // The window learns whether he may dodge when it asks for it. Until then it still has the answer of an earlier fight.
        bool dodgeAvailable = choosing
            ? ResolveDodgeAvailable(window, view)
            : attacker.buffContainer == null || !attacker.buffContainer.Contain(CombatDetailHudPolicy.BuffFrenzy);
        DefenseHazardContext hazard = ReadDefenseHazards(attacker, defender);
        bool strikes = ReadDodgeCard(defender, fight.defenderInfo, out int dodgeMore);

        long key = Mix(Mix(Mix(Mix(fight.battleId, picking ? 1L : 2L), point), hp), bonus);
        key = Mix(Mix(Mix(key, residueCost), dodgeAvailable ? 1L : 0L), hazard.HasCounterPoison ? 1L : 0L);
        key = Mix(Mix(Mix(key, hazard.PendingPoisonDamage), hazard.FlatDamageReduction), hazard.FlatDamageIncrease);
        key = Mix(key, (hazard.Immune ? 1L : 0L) + (hazard.CapOne ? 2L : 0L) + (hazard.Airbag ? 4L : 0L));
        if (!HasChanged(MixTable(key, fight), fight, attacker, defender, out var atkDist, out var defDist)) return _advice;

        DefenseAdvicePlan plan = DefensePointMath.BuildAdvicePlan(
            atkDist,
            defDist,
            point,
            hp,
            bonus,
            _hand,
            residueCost,
            dodgeAvailable,
            hazard,
            picking ? DefenseAdvicePhase.CardSelect : DefenseAdvicePhase.DiceChoice,
            MonsterKillProbability.DieOf(attacker, true, defender),
            Math.Max(0, fight.attackerInfo.AttackBonus),
            MonsterKillProbability.DieOf(defender, false, attacker),
            MonsterKillProbability.DodgeDieOf(defender),
            dodgeMore);
        return Say(view, plan.RecommendedCards, Describe(plan, picking, dodgeAvailable, dodgeAvailable && strikes));
    }

    /// <summary>The same for whoever attacks. He has only his cards to choose, before anybody has rolled.</summary>
    private FightAdvice AdviseAttack(GameLogicManager logic, BattleFightData fight, FightWindow window, UIFightWindow view)
    {
        if (!IsPicking(view) || !TryGetFighters(logic, fight, out BattlePlayerData attacker, out BattlePlayerData defender)) return null;
        _hand.Clear();
        int cost = ResolveResidueCost(logic, window, AttackCardCostField, attacker, fight.attackerInfo, out bool underway);
        CollectHandFightCards(logic, view.com_Card, attacker, fight.attackerInfo, EffectType.Attack, ref underway);
        if (WaitsForCard(underway, true)) return _advice;

        int hp = defender.Property.HP.Value, mark = MonsterKillProbability.SyncedPveMarkDamage(attacker, defender), more = Math.Max(0, fight.attackerInfo.AttackBonus);
        MonsterHitRules rules = MonsterKillProbability.ReadMonsterRules(attacker, defender, true);
        // A player can still play cards himself, until he is READY.
        bool rival = defender.characterType != CharacterType.Monster && !(fight.isFinishCard != null && fight.isFinishCard.TryGetValue(defender.player.Id, out bool ready) && ready);
        long key = Mix(Mix(Mix(Mix(fight.battleId, 3L), hp), mark), more);
        long ruleFlags = (rules.Immune ? 1L : 0L) | (rules.CapOne ? 2L : 0L);
        key = Mix(Mix(Mix(Mix(key, cost), rules.Dodge), ruleFlags), rival ? 1L : 0L);
        key = Mix(Mix(Mix(Mix(Mix(key, rules.Less), rules.More), rules.EntryAttack), rules.EntryDefense), rules.LockPercent);
        if (!HasChanged(MixTable(key, fight), fight, attacker, defender, out var atkDist, out var defDist)) return _advice;

        KillProbabilityMath.Distribution attackDie = MonsterKillProbability.DieOf(attacker, true, defender), defenseDie = MonsterKillProbability.DieOf(defender, false, attacker);
        AttackAdvicePlan plan = AttackAdviceMath.Build(rules, atkDist, defDist, hp, mark, defenseDie, more, _hand, cost, attackDie);
        if (plan == null) return null;
        bool told = rules.TryDamage(atkDist.Min, atkDist.Max, defDist.Min, defDist.Max, mark, attackDie, defenseDie, more, out long least, out long most);
        var advice = new FightAdvice
        {
            Attacking = true,
            Picking = true,
            Rival = rival,
            Knock = FightHudDraw.Whole(100.0 * plan.Knock),
            After = FightHudDraw.Whole(100.0 * plan.With),
            Best = FightHudDraw.Whole(100.0 * plan.Best),
            Least = told ? least : -1L,
            Most = told ? most : -1L,
            Held = rules.LockNote,
            TooDear = plan.HasTooDear && !plan.HasPlayable,
            HasCards = plan.HasPlayable,
        };
        AddCards(advice, plan.Cards);
        return Say(view, plan.Cards, advice);
    }

    /// <summary>Cards can still be played. Once READY has been clicked, nothing is left to advise.</summary>
    private static bool IsPicking(UIFightWindow view) =>
        view.step.selectedIndex == 3 && view.com_Card?.btn_FinishPkCard != null && view.com_Card.btn_FinishPkCard.visible;

    private static bool TryGetFighters(GameLogicManager logic, BattleFightData fight, out BattlePlayerData attacker, out BattlePlayerData defender)
    {
        attacker = defender = null;
        foreach (var player in logic.battle.PlayerDatas)
        {
            if (player?.player == null) continue;
            if (player.player.Id == fight.attackerInfo.PlayerId) attacker = player;
            if (player.player.Id == fight.defenderInfo.PlayerId) defender = player;
        }
        if (attacker?.Property == null || defender?.Property == null || defender.Property.HP.Value <= 0) return false;
        return fight.attackerInfo.MinAtk <= fight.attackerInfo.MaxAtk && fight.defenderInfo.MinDef <= fight.defenderInfo.MaxDef &&
            fight.attackerInfo.MinAtk >= 0 && fight.defenderInfo.MinDef >= 0;
    }

    /// <summary>
    /// A card that was just played is gone and paid for, but adds nothing before the server has confirmed it. Worked out
    /// anew in the meantime, the advice would be to play another one.
    /// </summary>
    private bool WaitsForCard(bool underway, bool attacking)
    {
        if (!underway) _underwaySince = 0f;
        if (!underway || _advice == null || _advice.Attacking != attacking) return false;
        if (_underwaySince <= 0f) _underwaySince = Time.unscaledTime;
        return Time.unscaledTime - _underwaySince < MostUnderway;
    }

    /// <summary>False as long as the last advice still holds.</summary>
    private bool HasChanged(long key, BattleFightData fight, BattlePlayerData attacker, BattlePlayerData defender,
        out KillProbabilityMath.Distribution attack, out KillProbabilityMath.Distribution defense)
    {
        attack = defense = null;
        // The played cards are recognized a moment after they were played.
        bool same = _advice != null && key == _key;
        if (same && (_recognized == 3 || Time.unscaledTime < _lookAgain)) return false;
        int recognized = (TryReadPoints(fight.attackerInfo, true, attacker, out attack) ? 1 : 0) + (TryReadPoints(fight.defenderInfo, false, defender, out defense) ? 2 : 0);
        _lookAgain = Time.unscaledTime + 0.5f;
        if (same && recognized == _recognized) return false;
        _key = key;
        _recognized = recognized;
        return true;
    }

    private FightAdvice Say(UIFightWindow view, List<HandFightCard> cards, FightAdvice advice)
    {
        try { _rim.Show(view.com_Card, cards); }
        catch (Exception ex) { RimFailed(ex); }
        if (_advice == null || !IsSame(_advice, advice)) _advice = advice;
        return _advice;
    }

    private static long Mix(long key, long value) => unchecked(key * 1000003L ^ value);

    // What both have played, and what he still holds.
    private long MixTable(long key, BattleFightData fight)
    {
        key = Mix(Mix(key, fight.attackerInfo), fight.defenderInfo);
        for (int i = 0; i < _hand.Count; i++) key = Mix(Mix(Mix(key, _hand[i].Guid), _hand[i].Cost), _hand[i].MaxBonus);
        return key;
    }

    private static long Mix(long key, BattleRole role)
    {
        key = Mix(Mix(Mix(Mix(key, role.MinAtk), role.MaxAtk), role.MinDef), role.MaxDef);
        return Mix(Mix(Mix(key, role.UseCards.Count), role.CardCombatBonus.Count), role.AttackBonus);
    }

    /// <summary>False if only the range is known. Every value in it counts the same then.</summary>
    private static bool TryReadPoints(BattleRole role, bool attack, BattlePlayerData who, out KillProbabilityMath.Distribution points)
    {
        points = MonsterKillProbability.RoleDistribution(role, attack, who, out _);
        if (points != null) return true;
        points = attack ? KillProbabilityMath.Uniform(role.MinAtk, role.MaxAtk) : KillProbabilityMath.Uniform(role.MinDef, role.MaxDef);
        return false;
    }

    private static FightAdvice Describe(DefenseAdvicePlan plan, bool picking, bool dodgeAvailable, bool strikes)
    {
        var advice = new FightAdvice
        {
            Choosing = !picking,
            Picking = picking,
            CanDodge = dodgeAvailable,
            DodgeBetter = plan.RecommendDodge,
            Poisoned = plan.PoisonDecides,
            Survive = FightHudDraw.Whole(100.0 * (1.0 - plan.BaseKoProbability)),
            Escape = FightHudDraw.Whole(100.0 * plan.DodgeSuccessProbability),
            Least = plan.DefendLossMin,
            Most = plan.DefendLossMax,
            MissLeast = plan.DodgeFailLossMin,
            MissMost = plan.DodgeFailLossMax,
            Health = plan.HealthAfterPoison,
            Airbag = plan.AirbagDefends,
            MissAirbag = plan.AirbagDodges,
            Strikes = strikes,
            TooDear = plan.HasUnaffordableCards && !plan.HasPlayableCards,
            HasCards = plan.HasPlayableCards,
        };
        // The plan also knows what cards would do that it advises against.
        advice.After = plan.RecommendedCards.Count > 0 ? FightHudDraw.Whole(100.0 * (1.0 - plan.BestCardKoProbability)) : advice.Survive;
        AddCards(advice, plan.RecommendedCards);
        return advice;
    }

    private static void AddCards(FightAdvice advice, List<HandFightCard> cards)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            HandFightCard card = cards[i];
            advice.Play.Add(new FightCard
            {
                Id = card.CardId,
                Name = HandCardDock.PlainCardText(card.Name).Trim(),
                Pictures = ResolvePictures(card.CardId),
                Least = card.MinBonus,
                Most = card.MaxBonus,
            });
        }
    }

    private static List<string> ResolvePictures(int cardId)
    {
        try { return CardPictures.Of(cardId.GetCardConfigure(), 0L, true, out _, out _); }
        catch { return null; }
    }

    private static bool IsSame(FightAdvice a, FightAdvice b)
    {
        if (a.Attacking != b.Attacking || a.Rival != b.Rival || a.Knock != b.Knock || a.Best != b.Best || a.Choosing != b.Choosing || a.Picking != b.Picking || a.CanDodge != b.CanDodge || a.DodgeBetter != b.DodgeBetter ||
            a.Airbag != b.Airbag || a.MissAirbag != b.MissAirbag || a.Poisoned != b.Poisoned || a.Strikes != b.Strikes || a.TooDear != b.TooDear || a.HasCards != b.HasCards ||
            a.Survive != b.Survive || a.After != b.After || a.Escape != b.Escape || a.Health != b.Health ||
            a.Least != b.Least || a.Most != b.Most || a.MissLeast != b.MissLeast || a.MissMost != b.MissMost ||
            a.Held != b.Held || a.Play.Count != b.Play.Count) return false;
        for (int i = 0; i < a.Play.Count; i++)
        {
            if (a.Play[i].Id != b.Play[i].Id) return false;
        }
        return true;
    }

    /// <summary>Cards like 闪避反击 add to the die of a dodge, and strike back once it succeeds.</summary>
    private static bool ReadDodgeCard(BattlePlayerData defender, BattleRole defenderRole, out int more)
    {
        bool strikes = false;
        more = 0;
        var handArchive = defender.cardContainer?._HandCardData;
        if (handArchive == null) return false;
        for (int i = 0; i < defenderRole.UseCards.Count; i++)
        {
            if (!handArchive.TryGetValue(defenderRole.UseCards[i], out var played)) continue;
            var cfg = played?.Config;
            if (cfg == null || cfg.EffectType != EffectType.Dodge || cfg.Params == null || cfg.Params.Count < 3) continue;
            more += Math.Max(0, cfg.Params[2]);
            strikes |= cfg.Params.Count > 3 && cfg.Params[3] > 0;
        }
        return strikes;
    }

    /// <summary>0 as long as nobody knows. Before the roll the nameplate can still show the die of an earlier fight.</summary>
    private static int ResolveAttackPoint(BattleRole attackerRole, bool rolled)
    {
        int point = attackerRole.Point;
        var director = BattleSceneController.inst?.directorManager;
        var attackerUI = director?.attacker?._UI;
        if (rolled && (point < 1 || point > 6) && attackerUI != null && !attackerUI.isDisposed &&
            attackerUI.com_Attack.showPoint.selectedIndex > 0)
        {
            int.TryParse(attackerUI.com_Attack.com_Point.txt_Point.text, out point);
        }
        return point < 1 || point > 6 ? 0 : point;
    }

    private static DefenseHazardContext ReadDefenseHazards(BattlePlayerData attacker, BattlePlayerData defender)
    {
        // The same rules as for the odds of a knock-out, so that both always say the same.
        MonsterHitRules rules = MonsterKillProbability.ReadMonsterRules(attacker, defender, true);
        var ctx = new DefenseHazardContext
        {
            FlatDamageReduction = rules.Less,
            FlatDamageIncrease = rules.More,
            CapOne = rules.CapOne,
            Immune = rules.Immune,
            Airbag = DefensePointMath.AirbagReady(defender.GetRelicIds(), defender.Property.EnergyNum?.property?.Value ?? 0),
        };
        var dict = defender.buffContainer?._buffDict;
        if (dict == null) return ctx;
        foreach (var kv in dict)
        {
            var b = kv.Value;
            if (b != null) ctx.ObservePoison(b.BuffId);
        }
        return ctx;
    }

    private static bool ResolveDodgeAvailable(FightWindow window, UIFightWindow view)
    {
        if (DodgeNoAvailableField != null && window != null)
        {
            try
            {
                object raw = DodgeNoAvailableField.GetValue(window);
                if (raw is bool noDodge) return !noDodge;
            }
            catch { }
        }
        try
        {
            if (view?.btn_Dodge?.available != null) return view.btn_Dodge.available.selectedIndex == 0;
        }
        catch { }
        return true;
    }

    private static int ResolveCardCost(
        Dictionary<int, Card> cardActions,
        long playerId,
        HandCardData cardData,
        CardInfoConfigure cfg)
    {
        int fallbackCost = cardData != null && cardData.BattleCost >= 0 ? cardData.BattleCost : cfg.Cost;
        if (cardActions != null && playerId > 0 && cardActions.TryGetValue(cfg.Id, out var action) && action != null)
        {
            try
            {
                return Math.Max(0, action.GetCostValue(playerId, cardData));
            }
            catch { }
        }
        return Math.Max(0, fallbackCost);
    }

    /// <summary>What he can still pay. The window counts in the field what he has spent in this fight.</summary>
    private static int ResolveResidueCost(
        GameLogicManager logic,
        FightWindow window,
        FieldInfo spentField,
        BattlePlayerData fighter,
        BattleRole role,
        out bool underway)
    {
        underway = false;
        int serverResidue = role != null ? Math.Max(0, role.Cost) : 0;
        if (window == null || spentField == null) return serverResidue;

        int localSpent = 0;
        try
        {
            object raw = spentField.GetValue(window);
            if (raw is int v && v > 0) localSpent = v;
        }
        catch { return serverResidue; }

        if (localSpent <= 0) return serverResidue;

        // Calculate server-confirmed spent cost from UseCards so any in-flight drag-play
        // deduction (localSpent > serverSpent) is subtracted immediately before server ACK.
        int serverSpent = 0;
        var usedCards = role?.UseCards;
        var handArchive = fighter?.cardContainer?._HandCardData;
        var cardActions = logic?.card?.cardActions;
        long fighterId = fighter?.player != null ? fighter.player.Id : 0L;
        if (usedCards != null && handArchive != null)
        {
            for (int i = 0; i < usedCards.Count; i++)
            {
                if (handArchive.TryGetValue(usedCards[i], out var played) && played?.Config != null)
                {
                    serverSpent += ResolveCardCost(cardActions, fighterId, played, played.Config);
                }
            }
        }

        int pendingLocalDelta = Math.Max(0, localSpent - serverSpent);
        underway = pendingLocalDelta > 0;
        return Math.Max(0, serverResidue - pendingLocalDelta);
    }

    private void CollectHandFightCards(
        GameLogicManager logic,
        UIFight_Card table,
        BattlePlayerData fighter,
        BattleRole role,
        EffectType wanted,
        ref bool underway)
    {
        // IMPORTANT: Must read _HandCards (actual live hand), matching FightWindow.GetVailCard().
        // _HandCardData retains historical played/discarded cards for the whole match!
        var liveHand = fighter.cardContainer?._HandCards;
        if (liveHand == null || liveHand.Count == 0) return;

        _seenGuids.Clear();
        for (int i = 0; i < role.UseCards.Count; i++) _seenGuids.Add(role.UseCards[i]);
        // Also exclude any card currently hidden mid-play animation
        for (int i = 0; i < table.numChildren; i++)
        {
            if (!(table.GetChildAt(i) is UIHandCard_Button_Card item) || item.CardData == null) continue;
            if (item.com_Card != null && !item.com_Card.visible)
            {
                _seenGuids.Add(item.CardData.Guid);
                underway = true;
            }
        }

        long fighterId = fighter.player != null ? fighter.player.Id : 0L;
        var cardActions = logic?.card?.cardActions;

        for (int i = 0; i < liveHand.Count; i++)
        {
            var cardData = liveHand[i];
            if (cardData == null || !_seenGuids.Add(cardData.Guid)) continue;

            var cfg = cardData.Config;
            if (cfg == null || cfg.EffectType != wanted) continue;
            if (cfg.Params == null || cfg.Params.Count < 2) continue;

            int minBonus = cfg.Params[0];
            int maxBonus = cfg.Params[1];
            int more = 0;
            if (wanted == EffectType.Attack) MonsterKillProbability.Adds(cfg, fighter, out minBonus, out maxBonus, out more);
            // Some attack cards add nothing, and are cards that can be played all the same.
            if (maxBonus < minBonus || maxBonus < (wanted == EffectType.Attack ? 0 : 1)) continue;

            int cost = ResolveCardCost(cardActions, fighterId, cardData, cfg);

            string cardName = null;
            try { cardName = cfg.NameID.GetLocal(UIStringType.Card); } catch { }
            if (string.IsNullOrEmpty(cardName)) cardName = wanted == EffectType.Attack ? "攻击牌" : "防御牌";

            _hand.Add(new HandFightCard
            {
                Guid = cardData.Guid,
                CardId = cfg.Id,
                Name = cardName,
                MinBonus = minBonus,
                MaxBonus = maxBonus,
                Cost = cost,
                More = more,
                Back = wanted == EffectType.Attack && BattleCardPointsMath.GivesBack(cfg.Id, cfg.Params),
            });
        }
    }

    private void OnDestroy()
    {
        Forget();
        if (_instance == this) _instance = null;
    }
}
