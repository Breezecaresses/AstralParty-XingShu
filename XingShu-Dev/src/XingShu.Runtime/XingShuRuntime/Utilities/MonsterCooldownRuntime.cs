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
/// Displays each live monster's real-time HP, ATK, DEF, Counter-attack capability (可反击/不反击),
/// and Active Skill Cooldown via <see cref="MonsterHeadBadgeHost"/> — completely decoupled from
/// <c>knockback-preview</c> and <c>monster-route</c>.
/// Preserves the <c>MonsterCooldownRuntime</c> type name and static <c>Observe*</c> callbacks
/// hooked by <c>tools/patch_thinking_clock.cs</c>.
/// </summary>
public sealed class MonsterCooldownRuntime : MonoBehaviour
{
    private const string StatsBadgeProviderId = "xingshu.monster-status-attrs";
    private const string CooldownBadgeProviderId = "xingshu.monster-skill-cd";

    private static MonsterCooldownRuntime _instance;
    private readonly MonsterCooldownLedger _ledger = new MonsterCooldownLedger();
    private readonly Dictionary<long, BattlePlayerData> _players = new Dictionary<long, BattlePlayerData>();
    private readonly HashSet<long> _seen = new HashSet<long>();
    private readonly List<long> _remove = new List<long>();
    private BattleLogic _battle;
    private double _lastClock = ThinkingClock.RealSeconds(), _clock, _nextTick, _nextError;

    private bool _enabled = XingShuConfigKeys.MonsterCooldownEnabledDefault;
    private bool _showHp = XingShuConfigKeys.MonsterStatusShowHpDefault;
    private bool _showAtkDef = XingShuConfigKeys.MonsterStatusShowAtkDefDefault;
    private bool _showCounter = XingShuConfigKeys.MonsterStatusShowCounterDefault;
    private bool _showCooldown = XingShuConfigKeys.MonsterStatusShowCooldownDefault;

    internal static bool IsEnabled => _instance != null
        ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterCooldownEnabled, XingShuConfigKeys.MonsterCooldownEnabledDefault);

    internal static bool ShowHp => _instance != null
        ? _instance._showHp
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowHp, XingShuConfigKeys.MonsterStatusShowHpDefault);

    internal static bool ShowAtkDef => _instance != null
        ? _instance._showAtkDef
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowAtkDef, XingShuConfigKeys.MonsterStatusShowAtkDefDefault);

    internal static bool ShowCounter => _instance != null
        ? _instance._showCounter
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowCounter, XingShuConfigKeys.MonsterStatusShowCounterDefault);

    internal static bool ShowCooldown => _instance != null
        ? _instance._showCooldown
        : XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowCooldown, XingShuConfigKeys.MonsterStatusShowCooldownDefault);

    internal static void SetEnabled(bool enabled)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MonsterCooldownEnabled, enabled);
        XingShuConfigService.Save();
        if (_instance != null) _instance._enabled = enabled;
    }

    internal static void SetShowHp(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MonsterStatusShowHp, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._showHp = value;
    }

    internal static void SetShowAtkDef(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MonsterStatusShowAtkDef, value);
        XingShuConfigService.Save();
        if (_instance != null) _instance._showAtkDef = value;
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

    internal static void Install(GameObject host)
    {
        if (!LauncherModules.CanLoad(nameof(MonsterCooldownRuntime))) return;
        if (host != null && host.GetComponent<MonsterCooldownRuntime>() == null) host.AddComponent<MonsterCooldownRuntime>();
    }

    internal static int Read(long monster, int skill, out bool estimated)
    {
        estimated = false;
        return _instance == null || !_instance.Context() ? -1 : _instance._ledger.Read(monster, skill, out estimated);
    }

    /// <summary>
    /// Pure, Unity-independent formatter for a monster's real-time HP, ATK/DEF, and counter status line.
    /// </summary>
    internal static string FormatMonsterStatsMarkup(
        int hp,
        int maxHp,
        int atk,
        int def,
        bool canCounter,
        int counterCount,
        bool showHp,
        bool showAtkDef,
        bool showCounter)
    {
        var sb = new StringBuilder(96);
        if (showHp)
        {
            int safeMax = Math.Max(maxHp, hp);
            string hpColor = (safeMax > 0 && hp * 100 <= safeMax * 35) ? "#FF6B6B" : "#FCA5A5";
            sb.Append("[color=").Append(hpColor).Append("]血").Append(hp);
            if (safeMax > 0) sb.Append('/').Append(safeMax);
            sb.Append("[/color]");
        }
        if (showAtkDef)
        {
            if (sb.Length > 0) sb.Append("  ");
            sb.Append("[color=#FDBA74]攻").Append(atk).Append("[/color] ");
            sb.Append("[color=#7DD3FC]防").Append(def).Append("[/color]");
        }
        if (showCounter)
        {
            if (sb.Length > 0) sb.Append("  ");
            if (canCounter)
            {
                sb.Append("[color=#FF8A65]可反击");
                if (counterCount > 0) sb.Append('×').Append(counterCount);
                sb.Append("[/color]");
            }
            else
            {
                sb.Append("[color=#94A3B8]不反击[/color]");
            }
        }
        return sb.Length > 0 ? sb.ToString() : null;
    }

    private static bool ReadMonsterCanCounter(BattlePlayerData monster)
    {
        if (monster?.Property?.Counter != null)
        {
            return monster.Property.Counter.Value;
        }
        if (monster?.player?.characterConfig != null)
        {
            return monster.player.characterConfig.CanCounter;
        }
        return false;
    }

    private static int ReadMonsterCounterCount(BattlePlayerData monster)
    {
        if (monster?.Property?.CounterCount != null && monster.Property.CounterCount.property != null)
        {
            return monster.Property.CounterCount.property.Value;
        }
        return 0;
    }

    internal static string GetStatusSummary()
    {
        var self = _instance;
        if (self == null || !self.Context(false))
        {
            return "当前未在对局中；进入 PVE 对局后将自动实时显示场上怪物的血量、攻防、是否反击与主动技能冷却。";
        }
        var sb = new StringBuilder();
        sb.Append("当前回合：第 ").Append(self._ledger.Round).Append(" 轮\n");
        int shown = 0;
        foreach (var kv in self._players)
        {
            var p = kv.Value;
            if (p == null || p.player?.Hero == null || p.Property?.HP == null || p.Property.HP.Value <= 0) continue;
            string name = CharacterHandle.GetCharacterName(p.player.characterConfig.Id, p.player.characterConfig.CharacterType);
            int hp = p.Property.HP.Value;
            int maxHp = Math.Max(p.Property.maxHP, hp);
            int atk = p.Property.ATK != null ? p.Property.ATK.Value : 0;
            int def = p.Property.DEF != null ? p.Property.DEF.Value : 0;
            bool canCounter = ReadMonsterCanCounter(p);
            int counterCount = ReadMonsterCounterCount(p);
            string counterStr = canCounter ? (counterCount > 0 ? $"可反击×{counterCount}" : "可反击") : "不反击";

            int skill = p.player.GetBattleActiveSkillId();
            string cdStr;
            if (skill <= 0)
            {
                cdStr = "无主动技";
            }
            else
            {
                bool est;
                int cd = self._ledger.Read(kv.Key, skill, out est);
                cdStr = cd < 0 ? "未知" : (cd == 0 ? "就绪 (0)" : $"CD {cd}");
                if (est && cd >= 0) cdStr += " (推演)";
            }

            if (shown > 0) sb.Append('\n');
            sb.Append("• ").Append(name)
              .Append("：血 ").Append(hp).Append('/').Append(maxHp)
              .Append(" · 攻 ").Append(atk)
              .Append(" · 防 ").Append(def)
              .Append(" · ").Append(counterStr)
              .Append(" · 技能 ").Append(cdStr);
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
        _showHp = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowHp, XingShuConfigKeys.MonsterStatusShowHpDefault);
        _showAtkDef = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowAtkDef, XingShuConfigKeys.MonsterStatusShowAtkDefDefault);
        _showCounter = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowCounter, XingShuConfigKeys.MonsterStatusShowCounterDefault);
        _showCooldown = XingShuConfigService.GetBool(XingShuConfigKeys.MonsterStatusShowCooldown, XingShuConfigKeys.MonsterStatusShowCooldownDefault);

        MonsterHeadBadgeHost.RegisterProvider(StatsBadgeProviderId, 5, ProvideMonsterStatsBadge);
        MonsterHeadBadgeHost.RegisterProvider(CooldownBadgeProviderId, 20, ProvideMonsterCooldownBadge);
        Log("MonsterStatus monitor installed (HP/ATK/DEF/Counter/SkillCD via MonsterHeadBadgeHost, decoupled from knockback-preview)");
    }

    private void OnDestroy()
    {
        MonsterHeadBadgeHost.UnregisterProvider(StatsBadgeProviderId);
        MonsterHeadBadgeHost.UnregisterProvider(CooldownBadgeProviderId);
        Reset();
        if (_instance == this) _instance = null;
    }

    private string ProvideMonsterStatsBadge(BattlePlayerData monster)
    {
        if (!_enabled || (!_showHp && !_showAtkDef && !_showCounter)) return null;
        if (monster?.player == null || monster.characterType != CharacterType.Monster || monster.Property == null) return null;
        int hp = monster.Property.HP != null ? monster.Property.HP.Value : 0;
        if (hp <= 0) return null;
        int maxHp = Math.Max(monster.Property.maxHP, hp);
        int atk = monster.Property.ATK != null ? monster.Property.ATK.Value : 0;
        int def = monster.Property.DEF != null ? monster.Property.DEF.Value : 0;
        bool canCounter = ReadMonsterCanCounter(monster);
        int counterCount = ReadMonsterCounterCount(monster);
        return FormatMonsterStatsMarkup(hp, maxHp, atk, def, canCounter, counterCount, _showHp, _showAtkDef, _showCounter);
    }

    private string ProvideMonsterCooldownBadge(BattlePlayerData monster)
    {
        if (!_enabled || !_showCooldown || monster?.player == null || monster.characterType != CharacterType.Monster) return null;
        int skillId = monster.player.GetBattleActiveSkillId();
        if (skillId <= 0) return null;
        if (!Context(false)) return null;
        bool estimated;
        int cd = _ledger.Read(monster.player.Id, skillId, out estimated);
        string text = MonsterCooldownLedger.Format(cd, estimated);
        if (string.IsNullOrEmpty(text)) return null;
        string color = cd < 0 ? "#BEC7D5" : (cd == 0 ? "#67E480" : "#73DAFF");
        return $"[color={color}]{text}[/color]";
    }

    private void Reset()
    {
        _ledger.Reset(); _players.Clear(); _seen.Clear();
        _battle = null;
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
        { _players.Clear(); _seen.Clear(); }
        _battle = battle;
        _ledger.ObserveRound(room.Round);
        return true;
    }

    private BattlePlayerData Monster(long id)
    {
        var data = _battle?.GetPlayerDataById(id);
        return data?.player?.Hero != null && data.characterType == CharacterType.Monster &&
            data.player.GetBattleActiveSkillId() > 0 ? data : null;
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
                int skill = player.player.GetBattleActiveSkillId();
                if (skill <= 0) continue;
                int cd;
                bool explicitValue = player.player.Hero.SkillCds.TryGetValue(skill, out cd) && cd >= 0;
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
            int skill = monster.player.GetBattleActiveSkillId();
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
                int skill = monster.player.GetBattleActiveSkillId();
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
            if (model != null && model.UseSkill)
            {
                XingShuPluginEngine.Events.RaiseSkillUsed(model.PlayerId, model.SkillId);
            }
            var self = _instance;
            if (model == null || !model.UseSkill || self == null || !self.Context(false)) return;
            var monster = self.Monster(model.PlayerId);
            if (monster == null) return;
            int skill = monster.player.GetBattleActiveSkillId(), cd;
            bool hasCooldown = model.SkillCds.TryGetValue(skill, out cd);
            if (!self._ledger.ObserveSkillUse(model.PlayerId, skill, model.SkillId, hasCooldown, cd, self._clock)) return;
            if ((!hasCooldown || cd < 0) && StaticConfigure.Skill.InfoDict.TryGetValue(skill, out var config))
                self._ledger.ObserveEstimated(model.PlayerId, skill, config.Round, self._clock);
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
            if (model != null)
            {
                XingShuPluginEngine.Events.RaiseRoundStarted(model.Round);
            }
            var self = _instance;
            if (model == null || self == null || !self.Context(false)) return;
            int before = self._ledger.Round;
            self._ledger.ObserveRound(model.Round);
            // The packet's PlayerId scopes the map. Never apply a player's map
            // or its missing-key default to all monsters.
            var monster = self.Monster(model.PlayerId);
            int cd;
            if (monster != null)
            {
                int skill = monster.player.GetBattleActiveSkillId();
                if (model.SkillCds.TryGetValue(skill, out cd)) self._ledger.ObserveServer(model.PlayerId, skill, cd, self._clock);
            }
            if (self._ledger.Round != before) Log("Round observed: round=" + self._ledger.Round + ", actorScopedMonster=" + (monster != null));
        }
        catch (Exception) { }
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
            int skill = monster.player.GetBattleActiveSkillId();
            int cd = self._ledger.Read(previous, skill, out estimated);
            Log("Action ended; CD retained: monster=" + previous + ", skill=" + skill + ", round=" + self._ledger.Round +
                ", cd=" + cd + ", estimated=" + estimated);
        }
        catch (Exception) { }
    }
}
