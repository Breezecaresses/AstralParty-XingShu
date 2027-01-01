using System;
using System.Collections.Generic;
using System.Text;
using Core.Scene;
using GameLogic;
using Tools;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using party.protocol;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Standalone Monster Status runtime (<c>monster-status</c>, Tab 12).
/// Adds counter, defeat reward and active skill cooldown to the native plate.
/// Preserves the <c>MonsterCooldownRuntime</c> type name and static <c>Observe*</c> callbacks
/// hooked by <c>tools/patch_thinking_clock.cs</c>.
/// </summary>
public sealed class MonsterCooldownRuntime : MonoBehaviour
{
    private const string StatsBadgeProviderId = "xingshu.monster-status-attrs";
    private const string CooldownBadgeProviderId = "xingshu.monster-skill-cd";
    private const string HeadBadgeProviderId = "xingshu.monster-head";

    private static MonsterCooldownRuntime _instance;
    private readonly MonsterCooldownLedger _ledger = new MonsterCooldownLedger();
    private readonly Dictionary<long, BattlePlayerData> _players = new Dictionary<long, BattlePlayerData>();
    private readonly HashSet<long> _seen = new HashSet<long>();
    private readonly List<long> _remove = new List<long>();
    private BattleLogic _battle;
    private RoomInfo _room;
    private Signal<HeroHpChangeS2C, bool> _lifeSignal;
    private double _lastClock = ThinkingClock.RealSeconds(), _clock, _nextTick, _nextError;

    private bool _enabled = XingShuConfigKeys.MonsterCooldownEnabledDefault;
    private bool _showReward = XingShuConfigKeys.MonsterStatusShowRewardDefault;
    private bool _showCounter = XingShuConfigKeys.MonsterStatusShowCounterDefault;
    private bool _showCooldown = XingShuConfigKeys.MonsterStatusShowCooldownDefault;
    private bool _showHead = XingShuConfigKeys.MonsterStatusShowHeadDefault;
    private float _scale = XingShuConfigKeys.MonsterStatusScaleDesktopDefault;

    internal static float DefaultScale => XingShuMobileUIHelper.IsMobile
        ? XingShuConfigKeys.MonsterStatusScaleMobileDefault
        : XingShuConfigKeys.MonsterStatusScaleDesktopDefault;

    internal static float Scale => _instance != null
        ? _instance._scale
        : FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MonsterStatusScale, DefaultScale),
            XingShuConfigKeys.MonsterStatusScaleMin,
            XingShuConfigKeys.MonsterStatusScaleMax,
            DefaultScale);

    internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled && _instance._enabled &&
        (_instance._showReward || _instance._showCounter || _instance._showCooldown || _instance._showHead);

    internal static bool IsEnabled => _instance != null
        ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterCooldownEnabled, XingShuConfigKeys.MonsterCooldownEnabledDefault);

    internal static bool ShowReward => _instance != null
        ? _instance._showReward
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowReward, XingShuConfigKeys.MonsterStatusShowRewardDefault);

    internal static bool ShowCounter => _instance != null
        ? _instance._showCounter
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowCounter, XingShuConfigKeys.MonsterStatusShowCounterDefault);

    internal static bool ShowCooldown => _instance != null
        ? _instance._showCooldown
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowCooldown, XingShuConfigKeys.MonsterStatusShowCooldownDefault);

    internal static bool ShowHead => _instance != null
        ? _instance._showHead
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowHead, XingShuConfigKeys.MonsterStatusShowHeadDefault);

    internal static void SetEnabled(bool enabled)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MonsterCooldownEnabled, enabled);
        XingShuConfigService.Save();
        if (_instance != null) _instance._enabled = enabled;
    }

    internal static void SetShowReward(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MonsterStatusShowReward, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._showReward = value;
    }

    internal static void SetShowCounter(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MonsterStatusShowCounter, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._showCounter = value;
    }

    internal static void SetShowCooldown(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MonsterStatusShowCooldown, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._showCooldown = value;
    }

    internal static void SetShowHead(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MonsterStatusShowHead, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._showHead = value;
    }

    internal static void SetScale(float value)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(
            value,
            XingShuConfigKeys.MonsterStatusScaleMin,
            XingShuConfigKeys.MonsterStatusScaleMax,
            DefaultScale);
        XingShuConfigService.SetFloat(XingShuConfigKeys.MonsterStatusScale, clamped);
        XingShuConfigService.Save();
        if (_instance != null) _instance._scale = clamped;
    }

    internal static void ResetScale()
    {
        SetScale(DefaultScale);
    }

    internal static void Install(GameObject host)
    {
        if (!LauncherModules.CanLoad(nameof(MonsterCooldownRuntime))) return;
        if (host != null && host.GetComponent<MonsterCooldownRuntime>() == null) host.AddComponent<MonsterCooldownRuntime>();
        MonsterOrderRuntime.Install(host);
    }

    internal static int Read(long monster, int skill, out bool estimated)
    {
        estimated = false;
        return _instance == null || !_instance.Context() ? -1 : _instance._ledger.Read(monster, skill, out estimated);
    }

    // Rounds until this monster can use its skill. Below zero: nobody knows, or it may not use it in this round.
    internal static int UntilSkill(BattlePlayerData monster)
    {
        if (_instance == null || monster?.player?.Hero == null || !_instance.Context()) return -1;
        int skill = _instance.ActiveSkill(monster.player);
        return skill <= 0 || _instance._ledger.SkillBlocked(monster.player.Id, skill) ? -1 : _instance._ledger.Read(monster.player.Id, skill, out _);
    }

    // Match BattleMonsterWindow. A live false overrides the spawn snapshot, including
    // after a boss heals. Static character defaults cannot represent phase changes.
    private static bool CanCounter(BattlePlayerData monster) =>
        monster.Property?.Counter?.Value ?? monster.player?.serverPlayer?.Hero?.CanCounter ?? false;

    private static bool HasRevealBuff(RoomPlayer player)
    {
        // BuffEffectHandler_10671301 plays the actual reveal on progress 1.
        // The round and clue thresholds alone do not mark a phase change.
        var buffs = player.buffContainer?._buffDict?.Values ?? player.Hero.Buffs?.Values;
        if (buffs != null)
            foreach (var buff in buffs)
                if (buff != null && buff.BuffId == 10671301 && buff.Progress == 1) return true;
        return false;
    }

    internal static bool IsWardenRevealed(BattlePlayerData monster)
    {
        var player = monster?.player;
        if (player?.serverPlayer?.Hero?.HeroId != MonsterCooldownPolicy.Warden) return false;
        if (HasRevealBuff(player)) return true;
        var self = _instance;
        if (self != null && SimpleSingletonProvider<GameLogicManager>.hasInstance &&
            ReferenceEquals(self._room, SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo) &&
            self._ledger.Contains(player.Id, MonsterCooldownPolicy.Guilty)) return true;
        return MonsterCooldownPolicy.Select(MonsterCooldownPolicy.Warden, MonsterCooldownPolicy.Interrogate,
            0, 0, player.Hero.SkillCds, false, false, false) == MonsterCooldownPolicy.Guilty;
    }

    private int ActiveSkill(RoomPlayer player, IDictionary<int, int> cooldowns = null, int cast = 0)
    {
        int configured = player.GetBattleActiveSkillId();
        int character = player.Hero.HeroId;
        if (character != MonsterCooldownPolicy.Warden && character != MonsterCooldownPolicy.Referee)
            return configured;

        int previous = _ledger.ActiveSkill(player.Id, character);
        // Hero.SkillCds is the spawn/reconnect snapshot. Never rescan its
        // potentially stale keys once a live skill is known.
        if (previous == 0 && cooldowns == null) cooldowns = player.Hero.SkillCds;
        bool revealed = character == MonsterCooldownPolicy.Warden && HasRevealBuff(player);
        bool referee = character == MonsterCooldownPolicy.Referee;
        return MonsterCooldownPolicy.Select(character, configured, previous, cast, cooldowns, revealed,
            referee && _room.RoomTerms.Contains(60151), referee && _room.RoomTerms.Contains(60152));
    }

    private int CastEstimate(int rounds)
    {
        const int overload = 60011;
        if (!_room.RoomTerms.Contains(overload)) return rounds;
        var terms = StaticConfigure.Mutator?.InfoDict;
        if (terms == null || !terms.TryGetValue(overload, out var term) || term == null ||
            term.Params.Count == 0 || term.Params[0] >= 0) return -1;
        return MonsterCooldownPolicy.EstimateAfterCast(rounds, term.Params[0]);
    }

    private void ReadCooldown(BattlePlayerData monster, ref MonsterBadgeModel badge)
    {
        int skill = ActiveSkill(monster.player);
        if (skill <= 0) return;
        badge.Skill = skill;
        badge.Remaining = _ledger.Read(monster.player.Id, skill, out badge.Estimated);
        badge.JustUsed = _ledger.UsedThisRound(monster.player.Id, skill);
        badge.SkillBlocked = _ledger.SkillBlocked(monster.player.Id, skill);
        if (StaticConfigure.Skill?.InfoDict != null &&
            StaticConfigure.Skill.InfoDict.TryGetValue(skill, out var config) && config != null)
            badge.Total = config.Round;
    }

    internal static string GetStatusSummary()
    {
        var self = _instance;
        if (self == null || !self.Context(false))
        {
            return "进入 PVE 对局后可查看怪物的技能冷却、反击能力和预计击飞奖励。";
        }
        var sb = new StringBuilder();
        sb.Append("当前回合：第 ").Append(self._ledger.Round).Append(" 轮\n");
        int shown = 0;
        foreach (var kv in self._players)
        {
            var p = kv.Value;
            if (p == null || p.player?.Hero == null || p.Property?.HP == null || p.Property.HP.Value <= 0) continue;
            var config = p.player.characterConfig;
            if (config == null) continue;
            var badge = new MonsterBadgeModel();
            self.ReadCooldown(p, ref badge);
            if (shown > 0) sb.Append('\n');
            sb.Append("• ").Append(CharacterHandle.GetCharacterName(config.Id, config.CharacterType))
              .Append(' ').Append(p.player.Hero.MonsterIndex);
            if (badge.SkillBlocked) sb.Append(" · 本轮禁用主动技能");
            else if (badge.Remaining.HasValue)
                sb.Append(badge.Estimated && badge.Remaining.Value >= 0 ? " · 预计冷却 " : " · 冷却 ").Append(badge.CooldownText());
            sb.Append(CanCounter(p) ? " · 可反击" : " · 不反击");
            if (MonsterDefeatReward.TryGet(p, out int coins))
                sb.Append(" · 预计 +").Append(coins).Append(" 星币");
            shown++;
        }
        if (shown == 0)
        {
            sb.Append("场上暂无存活怪物。");
        }
        return sb.ToString();
    }

    private void Awake()
    {
        _instance = this;
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterCooldownEnabled, XingShuConfigKeys.MonsterCooldownEnabledDefault);
        _showReward = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowReward, XingShuConfigKeys.MonsterStatusShowRewardDefault);
        _showCounter = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowCounter, XingShuConfigKeys.MonsterStatusShowCounterDefault);
        _showCooldown = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowCooldown, XingShuConfigKeys.MonsterStatusShowCooldownDefault);
        _showHead = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowHead, XingShuConfigKeys.MonsterStatusShowHeadDefault);
        _scale = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MonsterStatusScale, DefaultScale),
            XingShuConfigKeys.MonsterStatusScaleMin,
            XingShuConfigKeys.MonsterStatusScaleMax,
            DefaultScale);

        MonsterHeadBadgeHost.RegisterBuiltIn(HeadBadgeProviderId, 1, ProvideMonsterHead);
        MonsterHeadBadgeHost.RegisterBuiltIn(StatsBadgeProviderId, 5, ProvideMonsterStatsBadge);
        MonsterHeadBadgeHost.RegisterBuiltIn(CooldownBadgeProviderId, 20, ProvideMonsterCooldownBadge);
        Log("MonsterStatus monitor installed (Reward/Counter/SkillCD via MonsterHeadBadgeHost, decoupled from knockback-preview)");
    }

    private void OnDestroy()
    {
        MonsterHeadBadgeHost.UnregisterProvider(HeadBadgeProviderId);
        MonsterHeadBadgeHost.UnregisterProvider(StatsBadgeProviderId);
        MonsterHeadBadgeHost.UnregisterProvider(CooldownBadgeProviderId);
        Reset();
        if (_instance == this) _instance = null;
    }

    // The same picture as on the minimap. Its number is on the plate already.
    private void ProvideMonsterHead(BattlePlayerData monster, ref MonsterBadgeModel badge)
    {
        if (_enabled && _showHead) badge.Avatar = monster.GetCharacterHeadUrl();
    }

    // Also with the hints put away.
    internal static string HeadOf(BattlePlayerData monster) =>
        _instance != null && _instance._enabled && _instance._showHead ? monster.GetCharacterHeadUrl() : null;

    private void ProvideMonsterStatsBadge(BattlePlayerData monster, ref MonsterBadgeModel badge)
    {
        if (!_enabled) return;
        badge.Counter = _showCounter && CanCounter(monster);
        if (_showReward && MonsterDefeatReward.TryGet(monster, out int coins)) badge.Coins = coins;
    }

    private void ProvideMonsterCooldownBadge(BattlePlayerData monster, ref MonsterBadgeModel badge)
    {
        if (_enabled && _showCooldown && monster.player?.serverPlayer?.Hero != null && Context(false))
            ReadCooldown(monster, ref badge);
    }

    private void Reset()
    {
        BindLifeSignal(null);
        _ledger.Reset(); _players.Clear(); _seen.Clear();
        _battle = null; _room = null;
    }

    private void OnDisable() => BindLifeSignal(null);

    private void BindLifeSignal(Signal<HeroHpChangeS2C, bool> signal)
    {
        if (ReferenceEquals(_lifeSignal, signal)) return;
        _lifeSignal?.RemoveListener(OnLifeChanged);
        _lifeSignal = signal;
        _lifeSignal?.AddListener(OnLifeChanged);
    }

    // The native signal covers battle damage and effects outside battle.
    // Count one real hit, never the HP difference accumulated between frames.
    private void OnLifeChanged(HeroHpChangeS2C hp, bool inFight)
    {
        try
        {
            if (hp == null || hp.RealChangeHp >= 0 || hp.PlayerId == 0 || !Context(false)) return;
            var actor = Monster(hp.PlayerId);
            if (actor == null || actor.player.Hero.HeroId != MonsterCooldownPolicy.LakeBoss) return;
            var skills = StaticConfigure.Skill?.InfoDict;
            if (skills == null || !skills.TryGetValue(MonsterCooldownPolicy.LakePassive, out var passive) ||
                passive == null || passive.Params.Count != 3) return;
            int skill = ActiveSkill(actor.player);
            if (skill <= 0) return;
            // A hit can arrive before the first polling tick. Seed once so a
            // restriction does not consume and lose the initial CD snapshot.
            if (!_ledger.Contains(hp.PlayerId, skill))
            {
                bool found = actor.player.Hero.SkillCds.TryGetValue(skill, out int cd);
                _ledger.ObserveSnapshot(hp.PlayerId, actor.player.Hero.HeroId, skill, found, cd, _clock);
            }
            _ledger.ObserveDamage(hp.PlayerId, actor.player.Hero.HeroId, skill, hp.RealChangeHp, passive.Params[2]);
        }
        catch (Exception) { } // No display failure may interrupt the native HP callback.
    }

    private static void Log(string message) { XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[MonsterStatus] " + message); }

    private bool Context(bool requireBattleView = true)
    {
        if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        var room = logic?.room?.curRoomInfo;
        var battle = logic?.battle;
        if (room?.info == null || room.info.Id <= 0 || room.info.StartTime <= 0 || battle?.PlayerDatas == null ||
            (requireBattleView && (!SimpleSingletonProvider<SceneManager>.hasInstance || SimpleSingletonProvider<SceneManager>.inst.currentType == null || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle)))
        { return false; } // A transient unavailable frame is not a new match.
        if (_ledger.BeginSession(room.info.Id, room.info.StartTime))
        { _players.Clear(); _seen.Clear(); _room = null; }
        _battle = battle;
        _ledger.ObserveRound(room.Round);
        if (!ReferenceEquals(room, _room))
        {
            var previous = _room;
            _room = room;
            BindLifeSignal(null);
            if (previous != null && !ReferenceEquals(previous.info, room.info) &&
                room.Round >= _ledger.Round && (previous.info == null || previous.UpdateTime <= 0 ||
                room.UpdateTime <= 0 || room.UpdateTime >= previous.UpdateTime))
                ObserveReconnect(previous, room);
        }
        if (isActiveAndEnabled) BindLifeSignal(battle.signal?.playerHpChange);
        return true;
    }

    private void ObserveReconnect(RoomInfo previous, RoomInfo room)
    {
        // SyncRunningGame can retain the outer BattlePlayerData while replacing
        // the RoomPlayer. Read the new room once, before replayed live pushes,
        // without applying the same cached snapshot again in Update.
        foreach (var player in room.Monsters)
        {
            if (player?.serverPlayer?.Hero == null || player.characterType != CharacterType.Monster) continue;
            if (previous.RoomActorDict.TryGetValue(player.Id, out var old) &&
                ReferenceEquals(old?.serverPlayer?.Hero, player.Hero)) continue;
            var map = player.Hero.SkillCds;
            int skill = ActiveSkill(player, map);
            if (skill <= 0 || !map.TryGetValue(skill, out int cd) || cd < 0) continue;
            _ledger.ObserveSnapshot(player.Id, player.Hero.HeroId, skill, true, cd, _clock, reconnected: true);
        }
    }

    private BattlePlayerData Monster(long id)
    {
        var data = _battle?.GetPlayerDataById(id);
        return data?.player?.Hero != null && data.characterType == CharacterType.Monster &&
            data.player.Id == id ? data : null;
    }

    private void Update()
    {
        double clock = ThinkingClock.RealSeconds();
        _clock += Math.Max(0d, clock - _lastClock); _lastClock = Math.Max(_lastClock, clock);
        if (_clock < _nextTick) return;
        _nextTick = _clock + 0.1d;
        try
        {
            if (!Context()) return;
            _seen.Clear();
            foreach (var player in _battle.PlayerDatas)
            {
                if (player?.player?.Hero == null || player.characterType != CharacterType.Monster) continue;
                long id = player.player.Id;
                BattlePlayerData previous;
                bool refreshed = _players.TryGetValue(id, out previous) && !ReferenceEquals(previous, player);
                _players[id] = player; _seen.Add(id);
                // Temporary HP/data gaps and a rebuilt BattlePlayerData must
                // not erase a server cast. Invisible/dead actors are not drawn.
                if (player.Property?.HP == null || player.Property.HP.Value <= 0) continue;
                int skill = ActiveSkill(player.player);
                if (skill <= 0) continue;
                int cd;
                bool explicitValue = player.player.Hero.SkillCds.TryGetValue(skill, out cd) && cd >= 0 &&
                    (_ledger.ActiveSkill(id, player.player.Hero.HeroId) == 0 || _ledger.Contains(id, skill));
                bool seeded = _ledger.ObserveSnapshot(id, player.player.Hero.HeroId, skill, explicitValue, cd, _clock);
                if (!seeded)
                {
                    if (refreshed) Log("Actor snapshot refreshed; CD retained: monster=" + id + ", skill=" + skill +
                        ", round=" + _ledger.Round + ", cd=" + _ledger.Read(id, skill));
                    continue;
                }
                // Official InitSkill uses this actor's Hero.SkillCds with a 0
                // default. Only use that default at first observation, marked
                // estimated; a missing entry in a shared round map is ignored.
                Log("Initial state: monster=" + id + ", skill=" + skill + ", round=" + _ledger.Round +
                    ", cd=" + _ledger.Read(id, skill) + ", estimated=" + !explicitValue);
            }
            _remove.Clear();
            foreach (long id in _players.Keys) if (!_seen.Contains(id)) _remove.Add(id);
            // Release client object references, retain bounded numeric history
            // until an actual match/actor identity change, not one missing frame.
            foreach (long id in _remove) _players.Remove(id);
        }
        catch (Exception ex)
        {
            if (_clock >= _nextError)
            { _nextError = _clock + 10d; Log("Read unavailable: " + ex.GetType().Name); }
        }
    }

    // Guarded protocol observers preserve the original official handlers.
    public static void ObserveHeroInfo(GetHeroInfoS2C model)
    {
        try
        {
            PlayerCombatStatusHud.ObserveHeroInfo(model);
            var self = _instance;
            if (model == null || self == null || !self.Context(false)) return;
            var monster = self.Monster(model.PlayerId);
            if (monster == null) return;
            if (model.Cd < 0 || model.PlayerId != monster.player.Id) return; // A zero/mismatched ID is not an NPC CD.
            int skill = self.ActiveSkill(monster.player);
            if (skill <= 0) return;
            self._ledger.ObserveServer(model.PlayerId, skill, model.Cd, self._clock);
            Log("Official info: monster=" + model.PlayerId + ", skill=" + skill + ", round=" + self._ledger.Round + ", cd=" + model.Cd);
        }
        catch (Exception) { }
    }

    public static void ObserveAttributes(UpdateHeroAttrS2C model)
    {
        try
        {
            PlayerCombatStatusHud.ObserveAttributes(model);
            var self = _instance;
            if (model == null || self == null || !self.Context(false)) return;
            foreach (var effect in model.EffectDatas)
            {
                var cd = effect?.Cd;
                if (cd == null || cd.Cd < 0) continue;
                if (cd.PlayerId != 0 && effect.PlayerId != 0 && cd.PlayerId != effect.PlayerId) continue;
                long id = cd.PlayerId != 0 ? cd.PlayerId : effect.PlayerId;
                var monster = self.Monster(id);
                if (monster == null) continue;
                int skill = self.ActiveSkill(monster.player);
                if (skill <= 0) continue;
                self._ledger.ObserveServer(id, skill, cd.Cd, self._clock);
                Log("Server push: monster=" + id + ", skill=" + skill + ", round=" + self._ledger.Round + ", cd=" + cd.Cd);
            }
        }
        catch (Exception) { }
    }

    public static void ObserveUse(UseEffectCardS2C model)
    {
        try
        {
            PlayerCombatStatusHud.ObserveUse(model);
            MutatorAidRuntime.ObserveUse(model);
            BattleStatsOverlay.ObserveCardOrSkillUse(model);
            if (model != null && model.UseSkill)
            {
                XingShuPluginEngine.Events.RaiseSkillUsed(model.PlayerId, model.SkillId);
            }
            var self = _instance;
            if (model == null || !model.UseSkill || self == null || !self.Context(false)) return;
            var monster = self.Monster(model.PlayerId);
            if (monster == null) return;
            int skill = self.ActiveSkill(monster.player, model.SkillCds, model.SkillId), cd;
            if (skill <= 0) return;
            bool hasCooldown = model.SkillCds.TryGetValue(skill, out cd);
            if (!self._ledger.ObserveSkillUse(model.PlayerId, skill, model.SkillId, hasCooldown, cd, self._clock)) return;
            if ((!hasCooldown || cd < 0) && StaticConfigure.Skill.InfoDict.TryGetValue(skill, out var config))
                self._ledger.ObserveEstimated(model.PlayerId, skill, self.CastEstimate(config.Round), self._clock);
            bool estimated;
            int value = self._ledger.Read(model.PlayerId, skill, out estimated);
            Log("Skill observed: monster=" + model.PlayerId + ", skill=" + skill + ", usedSkill=" + model.SkillId +
                ", round=" + self._ledger.Round + ", targetCount=" + model.TargetIds.Count + ", cd=" + value + ", estimated=" + estimated);
        }
        catch (Exception) { }
    }

    public static void ObserveRound(RoundStartS2C model)
    {
        try
        {
            PlayerCombatStatusHud.ObserveRound(model);
            MutatorAidRuntime.ObserveRound(model);
            if (model != null)
            {
                BattleStatsOverlay.ObserveRoundStart(model.Round);
                XingShuPluginEngine.Events.RaiseRoundStarted(model.Round);
            }
            var self = _instance;
            if (model == null || self == null || !self.Context(false)) return;
            if (model.Round < self._ledger.Round) return;
            int before = self._ledger.Round;
            self._ledger.ObserveRound(model.Round);
            // The packet's PlayerId scopes the map. Never apply a player's map
            // or its missing-key default to all monsters.
            var monster = model.PlayerId != 0 ? self.Monster(model.PlayerId) : null;
            int cd;
            if (monster != null)
            {
                int skill = self.ActiveSkill(monster.player, model.SkillCds);
                if (skill > 0 && model.SkillCds.TryGetValue(skill, out cd)) self._ledger.ObserveServer(model.PlayerId, skill, cd, self._clock);
            }
            // Steam 3.3.0 has per-actor maps. Prefer explicit entries over
            // the legacy top-level map, which is still used by older channels.
            MonsterRoundCooldowns.Visit(model, self.ApplyRoundCooldown);
            if (self._ledger.Round != before) Log("Round observed: round=" + self._ledger.Round + ", actorScopedMonster=" + (monster != null));
        }
        catch (Exception) { }
    }

    private void ApplyRoundCooldown(long id, IDictionary<int, int> cooldowns)
    {
        var actor = Monster(id);
        if (actor == null || actor.player.Id != id) return;
        int skill = ActiveSkill(actor.player, cooldowns);
        if (skill <= 0 || MonsterCooldownPolicy.MissingDynamicCooldown(skill, cooldowns)) return;
        int cd = MonsterRoundCooldowns.ReadActorMap(cooldowns, skill);
        if (cd >= 0) _ledger.ObserveServer(id, skill, cd, _clock);
    }

    public static void ObserveAction(ActionStartNotifyS2C model)
    {
        try
        {
            if (model != null)
            {
                XingShuPluginEngine.Events.RaiseActionActorChanged(model.PlayerId);
            }
            var self = _instance;
            if (model == null || self == null || !self.Context(false) || self._ledger.CurrentActor == model.PlayerId) return;
            long previous = self._ledger.ObserveAction(model.PlayerId);
            var monster = self.Monster(previous);
            if (monster == null) return;
            bool estimated;
            int skill = self.ActiveSkill(monster.player);
            if (skill <= 0) return;
            int cd = self._ledger.Read(previous, skill, out estimated);
            Log("Action ended; CD retained: monster=" + previous + ", skill=" + skill + ", round=" + self._ledger.Round +
                ", cd=" + cd + ", estimated=" + estimated);
        }
        catch (Exception) { }
    }
}
