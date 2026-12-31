using System;
using System.Collections.Generic;
using Core;
using Core.Unit;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using party.model;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities
{
/// <summary>
/// Standalone HUD module (#22 player-star-buffs) displaying filtered hero buffs
/// (疾行/移速, 角色专属/印记, 攻防战斗, 减益毒咒, 事件回复, 其他)
/// beside the name on each card of the left player panel (PlayerPanelBuffs), and the key
/// chips of a player under it (PlayerPanelChips), with a switch of their own.
/// </summary>
public sealed class PlayerStarBuffHud : MonoBehaviour
{
    private const float RefreshIntervalSeconds = 0.20f;

    internal struct BuffCatalogEntry
    {
        internal int BuffId;
        internal string Name;
        internal string Desc;
        internal StarBuffCategory Category;
        internal bool IsActiveInMatch;
        internal bool Enabled;
        // The game has some states twice, and they read the same word for word. They share a line, and it counts for all of them.
        internal List<int> Others;
    }

    private static readonly int[] PropertyBuffIds = { 10004, 10005, 10006, 10008, 10009, 10012, 10013, 10014 };
    private static PlayerStarBuffHud _instance;

    private readonly PlayerPanelChips _chips = new PlayerPanelChips(PlayerKeyChips.Read, PlayerKeyChips.Say);
    private readonly PanelGuard _buffGuard = new PanelGuard("buffs"), _chipGuard = new PanelGuard("chips");
    private PlayerPanelBuffs _buffs;
    private readonly List<BuffCatalogEntry> _cachedBaseCatalog = new List<BuffCatalogEntry>();
    private readonly HashSet<int> _cachedBaseIdSet = new HashSet<int>();
    private readonly Dictionary<int, StarBuffCategory> _categoryCache = new Dictionary<int, StarBuffCategory>();
    private readonly Dictionary<int, bool> _idleCache = new Dictionary<int, bool>();
    private LanguageType _language;
    private bool _languageKnown;
    private bool _catalogBuilt;
    private List<BuffCatalogEntry> _sharedLines;
    private static readonly List<BuffCatalogEntry> NoEntries = new List<BuffCatalogEntry>();

    private bool _enabled = XingShuConfigKeys.PlayerStarBuffsEnabledDefault;
    private int _maxIcons = XingShuConfigKeys.PlayerStarBuffsMaxIconsDefault;

    private bool _catMove = XingShuConfigKeys.PlayerStarBuffsCatMoveDefault;
    private bool _catHero = XingShuConfigKeys.PlayerStarBuffsCatHeroDefault;
    private bool _catCombat = XingShuConfigKeys.PlayerStarBuffsCatCombatDefault;
    private bool _catDebuff = XingShuConfigKeys.PlayerStarBuffsCatDebuffDefault;
    private bool _catEvent = XingShuConfigKeys.PlayerStarBuffsCatEventDefault;
    private bool _catOther = XingShuConfigKeys.PlayerStarBuffsCatOtherDefault;

    private HashSet<int> _disabledIds = new HashSet<int>();
    private HashSet<int> _enabledIds = new HashSet<int>();

    private float _nextRefresh;
    private static int _revision;

    internal static int Revision => _revision;

    internal static bool IsEnabled => _instance != null
        ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsEnabled, XingShuConfigKeys.PlayerStarBuffsEnabledDefault);

    internal static int MaxIcons => _instance != null
        ? _instance._maxIcons
        : Mathf.Clamp(
            XingShuConfigService.GetInt(XingShuConfigKeys.PlayerStarBuffsMaxIcons, XingShuConfigKeys.PlayerStarBuffsMaxIconsDefault),
            XingShuConfigKeys.PlayerStarBuffsMaxIconsMin, XingShuConfigKeys.PlayerStarBuffsMaxIconsMax);

    internal static bool GetCategoryEnabled(StarBuffCategory category)
    {
        if (_instance != null)
        {
            switch (category)
            {
                case StarBuffCategory.Move: return _instance._catMove;
                case StarBuffCategory.Hero: return _instance._catHero;
                case StarBuffCategory.Combat: return _instance._catCombat;
                case StarBuffCategory.Debuff: return _instance._catDebuff;
                case StarBuffCategory.Event: return _instance._catEvent;
                default: return _instance._catOther;
            }
        }
        switch (category)
        {
            case StarBuffCategory.Move: return XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatMove, XingShuConfigKeys.PlayerStarBuffsCatMoveDefault);
            case StarBuffCategory.Hero: return XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatHero, XingShuConfigKeys.PlayerStarBuffsCatHeroDefault);
            case StarBuffCategory.Combat: return XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatCombat, XingShuConfigKeys.PlayerStarBuffsCatCombatDefault);
            case StarBuffCategory.Debuff: return XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatDebuff, XingShuConfigKeys.PlayerStarBuffsCatDebuffDefault);
            case StarBuffCategory.Event: return XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatEvent, XingShuConfigKeys.PlayerStarBuffsCatEventDefault);
            default: return XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatOther, XingShuConfigKeys.PlayerStarBuffsCatOtherDefault);
        }
    }

    internal static int EnabledCategoryCount
    {
        get
        {
            int count = 0;
            if (GetCategoryEnabled(StarBuffCategory.Move)) count++;
            if (GetCategoryEnabled(StarBuffCategory.Hero)) count++;
            if (GetCategoryEnabled(StarBuffCategory.Combat)) count++;
            if (GetCategoryEnabled(StarBuffCategory.Debuff)) count++;
            if (GetCategoryEnabled(StarBuffCategory.Event)) count++;
            if (GetCategoryEnabled(StarBuffCategory.Other)) count++;
            return count;
        }
    }

    internal static int OverrideCount
    {
        get
        {
            if (_instance != null)
            {
                int count = _instance._disabledIds.Count + _instance._enabledIds.Count;
                if (count < 2) return count;
                // Those that share a line are one to whoever has ticked it.
                foreach (BuffCatalogEntry entry in _instance.SharedLines())
                {
                    int own = _instance.HasOverride(entry.BuffId) ? 1 : 0;
                    foreach (int other in entry.Others) if (_instance.HasOverride(other)) own++;
                    if (own > 1) count -= own - 1;
                }
                return count;
            }
            var dis = PlayerStarBuffPolicy.ParseIdSet(XingShuConfigService.GetString(XingShuConfigKeys.PlayerStarBuffsDisabledIds, XingShuConfigKeys.PlayerStarBuffsDisabledIdsDefault));
            var en = PlayerStarBuffPolicy.ParseIdSet(XingShuConfigService.GetString(XingShuConfigKeys.PlayerStarBuffsEnabledIds, XingShuConfigKeys.PlayerStarBuffsEnabledIdsDefault));
            return dis.Count + en.Count;
        }
    }

    internal static void SetEnabled(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsEnabled, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._enabled = value;
        }
        _revision++;
    }

    internal static void SetMaxIcons(int maxIcons)
    {
        int clamped = Mathf.Clamp(maxIcons, XingShuConfigKeys.PlayerStarBuffsMaxIconsMin, XingShuConfigKeys.PlayerStarBuffsMaxIconsMax);
        // Called for every step of a slider, and nothing in the list of buffs depends on it.
        if (clamped == MaxIcons) return;
        XingShuConfigService.SetInt(XingShuConfigKeys.PlayerStarBuffsMaxIcons, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._maxIcons = clamped;
        }
    }

    internal static void SetCategoryEnabled(StarBuffCategory category, bool enabled)
    {
        string key;
        switch (category)
        {
            case StarBuffCategory.Move: key = XingShuConfigKeys.PlayerStarBuffsCatMove; break;
            case StarBuffCategory.Hero: key = XingShuConfigKeys.PlayerStarBuffsCatHero; break;
            case StarBuffCategory.Combat: key = XingShuConfigKeys.PlayerStarBuffsCatCombat; break;
            case StarBuffCategory.Debuff: key = XingShuConfigKeys.PlayerStarBuffsCatDebuff; break;
            case StarBuffCategory.Event: key = XingShuConfigKeys.PlayerStarBuffsCatEvent; break;
            default: key = XingShuConfigKeys.PlayerStarBuffsCatOther; break;
        }
        XingShuConfigService.SetBool(key, enabled);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            switch (category)
            {
                case StarBuffCategory.Move: _instance._catMove = enabled; break;
                case StarBuffCategory.Hero: _instance._catHero = enabled; break;
                case StarBuffCategory.Combat: _instance._catCombat = enabled; break;
                case StarBuffCategory.Debuff: _instance._catDebuff = enabled; break;
                case StarBuffCategory.Event: _instance._catEvent = enabled; break;
                default: _instance._catOther = enabled; break;
            }
            _instance._nextRefresh = 0f;
        }
        _revision++;
    }

    internal static void SetAllCategories(bool enabled)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatMove, enabled);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatHero, enabled);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatCombat, enabled);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatDebuff, enabled);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatEvent, enabled);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatOther, enabled);
        XingShuConfigService.SetString(XingShuConfigKeys.PlayerStarBuffsDisabledIds, "");
        XingShuConfigService.SetString(XingShuConfigKeys.PlayerStarBuffsEnabledIds, "");
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._catMove = enabled;
            _instance._catHero = enabled;
            _instance._catCombat = enabled;
            _instance._catDebuff = enabled;
            _instance._catEvent = enabled;
            _instance._catOther = enabled;
            _instance._disabledIds.Clear();
            _instance._enabledIds.Clear();
            _instance._nextRefresh = 0f;
        }
        _revision++;
    }

    internal static void SetBuffOverride(int buffId, StarBuffCategory category, bool wantVisible)
    {
        if (buffId <= 0) return;
        bool catDefault = GetCategoryEnabled(category);
        if (_instance != null)
        {
            if (wantVisible == catDefault)
            {
                _instance._disabledIds.Remove(buffId);
                _instance._enabledIds.Remove(buffId);
            }
            else if (wantVisible)
            {
                _instance._enabledIds.Add(buffId);
                _instance._disabledIds.Remove(buffId);
            }
            else
            {
                _instance._disabledIds.Add(buffId);
                _instance._enabledIds.Remove(buffId);
            }
            XingShuConfigService.SetString(XingShuConfigKeys.PlayerStarBuffsDisabledIds, PlayerStarBuffPolicy.SerializeIdSet(_instance._disabledIds));
            XingShuConfigService.SetString(XingShuConfigKeys.PlayerStarBuffsEnabledIds, PlayerStarBuffPolicy.SerializeIdSet(_instance._enabledIds));
            XingShuConfigService.Save();
            _instance._nextRefresh = 0f;
        }
        else
        {
            var dis = PlayerStarBuffPolicy.ParseIdSet(XingShuConfigService.GetString(XingShuConfigKeys.PlayerStarBuffsDisabledIds, XingShuConfigKeys.PlayerStarBuffsDisabledIdsDefault));
            var en = PlayerStarBuffPolicy.ParseIdSet(XingShuConfigService.GetString(XingShuConfigKeys.PlayerStarBuffsEnabledIds, XingShuConfigKeys.PlayerStarBuffsEnabledIdsDefault));
            if (wantVisible == catDefault)
            {
                dis.Remove(buffId);
                en.Remove(buffId);
            }
            else if (wantVisible)
            {
                en.Add(buffId);
                dis.Remove(buffId);
            }
            else
            {
                dis.Add(buffId);
                en.Remove(buffId);
            }
            XingShuConfigService.SetString(XingShuConfigKeys.PlayerStarBuffsDisabledIds, PlayerStarBuffPolicy.SerializeIdSet(dis));
            XingShuConfigService.SetString(XingShuConfigKeys.PlayerStarBuffsEnabledIds, PlayerStarBuffPolicy.SerializeIdSet(en));
            XingShuConfigService.Save();
        }
        _revision++;
    }

    internal static void ResetLayout()
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsEnabled, XingShuConfigKeys.PlayerStarBuffsEnabledDefault);
        XingShuConfigService.SetInt(XingShuConfigKeys.PlayerStarBuffsMaxIcons, XingShuConfigKeys.PlayerStarBuffsMaxIconsDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatMove, XingShuConfigKeys.PlayerStarBuffsCatMoveDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatHero, XingShuConfigKeys.PlayerStarBuffsCatHeroDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatCombat, XingShuConfigKeys.PlayerStarBuffsCatCombatDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatDebuff, XingShuConfigKeys.PlayerStarBuffsCatDebuffDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatEvent, XingShuConfigKeys.PlayerStarBuffsCatEventDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerStarBuffsCatOther, XingShuConfigKeys.PlayerStarBuffsCatOtherDefault);
        XingShuConfigService.SetString(XingShuConfigKeys.PlayerStarBuffsDisabledIds, XingShuConfigKeys.PlayerStarBuffsDisabledIdsDefault);
        XingShuConfigService.SetString(XingShuConfigKeys.PlayerStarBuffsEnabledIds, XingShuConfigKeys.PlayerStarBuffsEnabledIdsDefault);
        XingShuConfigService.Save();
        PanelPlace.Buffs.Reset();
        if (_instance != null)
        {
            _instance.LoadConfig();
            _instance._nextRefresh = 0f;
        }
        _revision++;
    }

    // The settings ask for the count again and again, and the names do not change.
    private List<BuffCatalogEntry> SharedLines()
    {
        if (_sharedLines != null) return _sharedLines;
        var shared = new List<BuffCatalogEntry>();
        foreach (BuffCatalogEntry line in Merge(EnsureBaseCatalog())) if (line.Others != null) shared.Add(line);
        if (_catalogBuilt) _sharedLines = shared;
        return shared;
    }

    private bool HasOverride(int buffId) => _disabledIds.Contains(buffId) || _enabledIds.Contains(buffId);

    private static List<BuffCatalogEntry> Merge(List<BuffCatalogEntry> all)
    {
        var texts = new List<string>(all.Count);
        // Nobody knows whether two without a name are the same.
        foreach (BuffCatalogEntry entry in all) texts.Add(entry.Name == UnknownName ? entry.BuffId.ToString() : (int)entry.Category + "\n" + entry.Name + "\n" + entry.Desc);
        int[] first = PlayerStarBuffPolicy.FirstAlike(texts);
        var lines = new List<BuffCatalogEntry>(all.Count);
        var at = new int[all.Count];
        for (int i = 0; i < all.Count; i++)
        {
            BuffCatalogEntry entry = all[i];
            if (first[i] == i)
            {
                at[i] = lines.Count;
                entry.Others = null;
                lines.Add(entry);
                continue;
            }
            BuffCatalogEntry line = lines[at[first[i]]];
            (line.Others ??= new List<int>()).Add(entry.BuffId);
            line.IsActiveInMatch |= entry.IsActiveInMatch;
            // What a click undoes is the exception from the rest of its kind.
            line.Enabled = GetCategoryEnabled(entry.Category) ? line.Enabled && entry.Enabled : line.Enabled || entry.Enabled;
            lines[at[first[i]]] = line;
        }
        return lines;
    }

    internal static List<BuffCatalogEntry> GetCatalogEntries(string searchQuery, int filterTab)
    {
        var results = new List<BuffCatalogEntry>();
        var activeIds = CollectActiveMatchBuffIds();

        var sourceList = _instance != null ? _instance.EnsureBaseCatalog() : BuildStaticCatalogFallback(activeIds);
        var seen = new HashSet<int>();
        string query = string.IsNullOrEmpty(searchQuery) ? "" : searchQuery.Trim();

        // Collect all candidates first (base catalog + any live buff ID not already in base catalog)
        var all = new List<BuffCatalogEntry>(sourceList.Count + activeIds.Count);
        for (int i = 0; i < sourceList.Count; i++)
        {
            var e = sourceList[i];
            seen.Add(e.BuffId);
            e.IsActiveInMatch = activeIds.Contains(e.BuffId);
            e.Enabled = ShouldShowBuffId(e.BuffId, e.Category);
            all.Add(e);
        }

        foreach (int activeId in activeIds)
        {
            if (seen.Contains(activeId)) continue;
            seen.Add(activeId);
            var e = BuildEntryFromId(activeId, isPropertyBuff: Array.IndexOf(PropertyBuffIds, activeId) >= 0);
            e.IsActiveInMatch = true;
            e.Enabled = ShouldShowBuffId(e.BuffId, e.Category);
            all.Add(e);
        }

        all = Merge(all);
        for (int i = 0; i < all.Count; i++)
        {
            var item = all[i];
            if (!MatchesFilterTab(item, filterTab)) continue;
            if (!string.IsNullOrEmpty(query) && !MatchesSearch(item, query)) continue;
            results.Add(item);
        }

        results.Sort((a, b) =>
        {
            int act = b.IsActiveInMatch.CompareTo(a.IsActiveInMatch);
            if (act != 0) return act;
            int cat = ((int)a.Category).CompareTo((int)b.Category);
            if (cat != 0) return cat;
            return a.BuffId.CompareTo(b.BuffId);
        });
        return results;
    }

    private static bool MatchesFilterTab(BuffCatalogEntry entry, int filterTab)
    {
        switch (filterTab)
        {
            case 1: return entry.IsActiveInMatch;
            case 2: return entry.Category == StarBuffCategory.Move;
            case 3: return entry.Category == StarBuffCategory.Hero;
            case 4: return entry.Category == StarBuffCategory.Combat;
            case 5: return entry.Category == StarBuffCategory.Debuff;
            case 6: return entry.Category == StarBuffCategory.Event || entry.Category == StarBuffCategory.Other;
            default: return true;
        }
    }

    private static bool MatchesSearch(BuffCatalogEntry entry, string query)
    {
        // The list does not show the numbers, so a part of one would only find what nobody can explain.
        if (int.TryParse(query, out int id) && (entry.BuffId == id || entry.Others != null && entry.Others.Contains(id))) return true;
        if (!string.IsNullOrEmpty(entry.Name) && entry.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (!string.IsNullOrEmpty(entry.Desc) && entry.Desc.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static HashSet<int> CollectActiveMatchBuffIds()
    {
        var ids = new HashSet<int>();
        try
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return ids;
            var players = SimpleSingletonProvider<GameLogicManager>.inst.battle?.PlayerDatas;
            if (players == null) return ids;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null || p.characterType != CharacterType.Hero || p.buffContainer == null) continue;
                var pair = p.buffContainer.GetShowBuffs(p, isRegister: false);
                var buffs = pair.Item1;
                var propBuffs = pair.Item2;
                if (buffs != null)
                {
                    for (int j = 0; j < buffs.Count; j++)
                    {
                        if (buffs[j] != null && buffs[j].BuffId > 0) ids.Add(buffs[j].BuffId);
                    }
                }
                if (propBuffs != null)
                {
                    for (int j = 0; j < propBuffs.Count; j++)
                    {
                        if (propBuffs[j] != null && propBuffs[j].buffId > 0) ids.Add(propBuffs[j].buffId);
                    }
                }
            }
        }
        catch
        {
        }
        return ids;
    }

    public static void Install(GameObject host)
    {
        if (_instance != null || host == null) return;
        _instance = host.AddComponent<PlayerStarBuffHud>();
        _instance.LoadConfig();
    }

    private void LoadConfig()
    {
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsEnabled, XingShuConfigKeys.PlayerStarBuffsEnabledDefault);
        _maxIcons = Mathf.Clamp(
            XingShuConfigService.GetInt(XingShuConfigKeys.PlayerStarBuffsMaxIcons, XingShuConfigKeys.PlayerStarBuffsMaxIconsDefault),
            XingShuConfigKeys.PlayerStarBuffsMaxIconsMin, XingShuConfigKeys.PlayerStarBuffsMaxIconsMax);

        _catMove = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatMove, XingShuConfigKeys.PlayerStarBuffsCatMoveDefault);
        _catHero = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatHero, XingShuConfigKeys.PlayerStarBuffsCatHeroDefault);
        _catCombat = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatCombat, XingShuConfigKeys.PlayerStarBuffsCatCombatDefault);
        _catDebuff = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatDebuff, XingShuConfigKeys.PlayerStarBuffsCatDebuffDefault);
        _catEvent = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatEvent, XingShuConfigKeys.PlayerStarBuffsCatEventDefault);
        _catOther = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerStarBuffsCatOther, XingShuConfigKeys.PlayerStarBuffsCatOtherDefault);

        _disabledIds = PlayerStarBuffPolicy.ParseIdSet(XingShuConfigService.GetString(XingShuConfigKeys.PlayerStarBuffsDisabledIds, XingShuConfigKeys.PlayerStarBuffsDisabledIdsDefault));
        _enabledIds = PlayerStarBuffPolicy.ParseIdSet(XingShuConfigService.GetString(XingShuConfigKeys.PlayerStarBuffsEnabledIds, XingShuConfigKeys.PlayerStarBuffsEnabledIdsDefault));
    }

    private void LateUpdate()
    {
        bool inMatch = PlayerPanelRows.InMatch, fresh = Time.unscaledTime >= _nextRefresh;
        if (fresh) _nextRefresh = Time.unscaledTime + RefreshIntervalSeconds;
        _buffs ??= new PlayerPanelBuffs(ReadBuffs, SayBuff);
        if (_buffGuard.Ready)
        {
            try
            {
                if (_enabled && inMatch) _buffs.Tick(PanelPlace.Buffs, _maxIcons, fresh);
                else _buffs.Clear();
            }
            catch (Exception ex)
            {
                _buffGuard.Report(ex);
                _buffs.Clear();
            }
        }
        if (!_chipGuard.Ready) return;
        try
        {
            if (inMatch && PlayerKeyChips.Enabled) _chips.Tick(PanelPlace.Chips, fresh);
            else _chips.Clear();
        }
        catch (Exception ex)
        {
            _chipGuard.Report(ex);
            _chips.Clear();
        }
    }

    // The buffs with a value that every player has come first. They stay the longest.
    private void ReadBuffs(PanelRow row, List<PanelBuff> into)
    {
        BattlePlayerData player = row.Player;
        if (player.buffContainer == null) return;
        (List<Buff> buffs, List<PropertyData<int>> properties) = player.buffContainer.GetShowBuffs(player, isRegister: false);
        foreach (PropertyData<int> property in properties)
        {
            if (property?.property != null && property.property.Value > 0) Add(into, property.buffId, property.property.Value, 0, true);
        }
        foreach (Buff buff in buffs)
        {
            if (buff != null) Add(into, buff.BuffId, buff.Progress, buff.KeepRound, false);
        }
    }

    private void Add(List<PanelBuff> into, int buffId, int count, int rounds, bool isPropertyBuff)
    {
        BuffInfoConfigure cfg = buffId > 0 ? buffId.GetBuffConfigure() : null;
        if (cfg == null || string.IsNullOrEmpty(cfg.Icon)) return;
        if (!ShouldShowBuffId(buffId, GetCategoryForBuff(buffId, cfg, isPropertyBuff))) return;
        into.Add(new PanelBuff { Id = buffId, Icon = cfg.Icon, Count = count, Rounds = rounds, Idle = count <= 0 && IsIdle(buffId, cfg) });
    }

    private void SyncLanguage()
    {
        LanguageType current = GameSettings.languageType;
        if (_languageKnown && _language == current) return;
        _language = current;
        _languageKnown = true;
        _idleCache.Clear();
        _categoryCache.Clear();
    }

    private bool IsIdle(int buffId, BuffInfoConfigure cfg)
    {
        SyncLanguage();
        if (_idleCache.TryGetValue(buffId, out bool idle)) return idle;
        string text = SafeGetLocal(cfg.DescId);
        idle = CombatDetailHudPolicy.IsIdle(buffId, 0, text);
        // As long as there is no text yet, it is asked for again.
        if (text.Length > 0) _idleCache[buffId] = idle;
        return idle;
    }

    // What the panel says about a buff. brief: only one line.
    private static string SayBuff(PanelBuff buff, bool brief)
    {
        BuffInfoConfigure cfg = buff.Id.GetBuffConfigure();
        if (cfg == null) return "";
        string name = SafeGetLocal(cfg.NameId), text = SafeGetLocal(cfg.DescId), note = "";
        if (name.Length == 0) name = "状态";
        if (buff.Count > 0 || buff.Idle) note = CombatDetailHudPolicy.CountsLayers(buff.Id, text) ? buff.Count + " 层" : "当前 " + buff.Count;
        if (buff.Rounds > 0)
        {
            string unit = cfg.BuffRoundCountType == BuffRoundCountType.Round ? " 轮" : " 回合";
            note += (note.Length > 0 ? " · " : "") + "剩余 " + buff.Rounds + unit;
        }
        int ink = buff.Idle ? PanelInk.Soft : PanelInk.Text;
        return brief ? PanelTip.Line(name, ink, note)
            : PanelTip.Compose(name, ink, note, PanelTip.Body(text));
    }

    private StarBuffCategory GetCategoryForBuff(int buffId, BuffInfoConfigure cfg, bool isPropertyBuff)
    {
        SyncLanguage();
        if (_categoryCache.TryGetValue(buffId, out var cached))
        {
            return cached;
        }
        bool hasPoisonOrCurse = false;
        if (cfg != null && cfg.BuffTagType != null)
        {
            for (int i = 0; i < cfg.BuffTagType.Count; i++)
            {
                var tag = cfg.BuffTagType[i];
                if (tag == BuffTagType.Poison || tag == BuffTagType.Curse)
                {
                    hasPoisonOrCurse = true;
                    break;
                }
            }
        }
        string name = SafeGetLocal(cfg != null ? cfg.NameId : 0);
        string desc = SafeGetLocal(cfg != null ? cfg.DescId : 0);
        int buffTypeVal = cfg != null ? (int)cfg.BuffType : 0;
        StarBuffCategory cat = PlayerStarBuffPolicy.ClassifyBuff(buffId, buffTypeVal, hasPoisonOrCurse, isPropertyBuff, name, desc);
        _categoryCache[buffId] = cat;
        return cat;
    }

    private static string SafeGetLocal(int id)
    {
        if (id <= 0) return "";
        try
        {
            return id.GetLocal(UIStringType.Buff) ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static bool ShouldShowBuffId(int buffId, StarBuffCategory category)
    {
        if (_instance != null)
        {
            return PlayerStarBuffPolicy.ShouldShowBuff(
                buffId, category,
                _instance._catMove, _instance._catHero, _instance._catCombat,
                _instance._catDebuff, _instance._catEvent, _instance._catOther,
                _instance._disabledIds, _instance._enabledIds);
        }
        return PlayerStarBuffPolicy.ShouldShowBuff(
            buffId, category,
            GetCategoryEnabled(StarBuffCategory.Move),
            GetCategoryEnabled(StarBuffCategory.Hero),
            GetCategoryEnabled(StarBuffCategory.Combat),
            GetCategoryEnabled(StarBuffCategory.Debuff),
            GetCategoryEnabled(StarBuffCategory.Event),
            GetCategoryEnabled(StarBuffCategory.Other),
            PlayerStarBuffPolicy.ParseIdSet(XingShuConfigService.GetString(XingShuConfigKeys.PlayerStarBuffsDisabledIds, XingShuConfigKeys.PlayerStarBuffsDisabledIdsDefault)),
            PlayerStarBuffPolicy.ParseIdSet(XingShuConfigService.GetString(XingShuConfigKeys.PlayerStarBuffsEnabledIds, XingShuConfigKeys.PlayerStarBuffsEnabledIdsDefault)));
    }

    private List<BuffCatalogEntry> EnsureBaseCatalog()
    {
        if (_catalogBuilt) return _cachedBaseCatalog;
        // Before the game has read its tables there are no names, and the list would keep them like that.
        if (StaticConfigure.Buff?.Infos == null || StaticConfigure.STRBuff == null) return NoEntries;
        BuildCatalogInto(_cachedBaseCatalog, _cachedBaseIdSet, null);
        _catalogBuilt = _cachedBaseCatalog.Count > 0;
        return _cachedBaseCatalog;
    }

    private static List<BuffCatalogEntry> BuildStaticCatalogFallback(HashSet<int> activeIds)
    {
        var list = new List<BuffCatalogEntry>();
        var idSet = new HashSet<int>();
        BuildCatalogInto(list, idSet, activeIds);
        return list;
    }

    private static void BuildCatalogInto(List<BuffCatalogEntry> target, HashSet<int> idSet, HashSet<int> activeIds)
    {
        try
        {
            var infos = StaticConfigure.Buff?.Infos;
            if (infos != null)
            {
                for (int i = 0; i < infos.Count; i++)
                {
                    var cfg = infos[i];
                    if (cfg == null || cfg.Id <= 0 || !cfg.IsShow || string.IsNullOrEmpty(cfg.Icon)) continue;
                    if (!idSet.Add(cfg.Id)) continue;
                    bool isProp = Array.IndexOf(PropertyBuffIds, cfg.Id) >= 0;
                    var entry = BuildEntryFromConfig(cfg, isProp);
                    if (activeIds != null && activeIds.Contains(entry.BuffId)) entry.IsActiveInMatch = true;
                    target.Add(entry);
                }
            }
            for (int i = 0; i < PropertyBuffIds.Length; i++)
            {
                int pid = PropertyBuffIds[i];
                if (!idSet.Add(pid)) continue;
                var entry = BuildEntryFromId(pid, isPropertyBuff: true);
                if (activeIds != null && activeIds.Contains(pid)) entry.IsActiveInMatch = true;
                target.Add(entry);
            }
        }
        catch
        {
        }
    }

    private const string UnknownName = "未知 Buff";

    private static BuffCatalogEntry BuildEntryFromId(int buffId, bool isPropertyBuff)
    {
        BuffInfoConfigure cfg = null;
        try { cfg = buffId.GetBuffConfigure(); } catch { }
        return cfg != null
            ? BuildEntryFromConfig(cfg, isPropertyBuff)
            : new BuffCatalogEntry
            {
                BuffId = buffId,
                Name = UnknownName,
                Desc = "",
                Category = StarBuffCategory.Other,
                Enabled = ShouldShowBuffId(buffId, StarBuffCategory.Other),
            };
    }

    private static BuffCatalogEntry BuildEntryFromConfig(BuffInfoConfigure cfg, bool isPropertyBuff)
    {
        string name = SafeGetLocal(cfg.NameId);
        if (string.IsNullOrEmpty(name)) name = UnknownName;
        string desc = SafeGetLocal(cfg.DescId);
        StarBuffCategory cat = _instance != null
            ? _instance.GetCategoryForBuff(cfg.Id, cfg, isPropertyBuff)
            : PlayerStarBuffPolicy.ClassifyBuff(cfg.Id, (int)cfg.BuffType, false, isPropertyBuff, name, desc);
        return new BuffCatalogEntry
        {
            BuffId = cfg.Id,
            Name = name,
            Desc = desc,
            Category = cat,
            Enabled = ShouldShowBuffId(cfg.Id, cat),
        };
    }

    private void OnDestroy()
    {
        _buffs?.Clear();
        _chips.Clear();
        if (_instance == this) _instance = null;
    }
}
}
