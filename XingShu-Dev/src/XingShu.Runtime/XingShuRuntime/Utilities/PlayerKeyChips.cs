using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Core;
using Core.Unit;
using GameLogic;
using Tools;
using UI;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities;

// Which chips somebody wants to see on the player column, and what is known about them.
internal static class PlayerKeyChips
{
    // A chip for the settings.
    internal struct Entry
    {
        internal int Id, Quality;
        internal string Name, Effect;
        internal bool Marked;
    }

    internal enum Filter { All, Marked, Recommended, Gold, Purple, Blue }

    // 青之诅咒, 赤红之毒 and 鸳鸯连理, which two of the chips ask for, and what the second
    // one gives for every bond that has been broken.
    private const int Curse = 10091202, Poison = 10081102, Bond = 10470101, Parting = 5006801;

    private static readonly Dictionary<int, string> Names = new Dictionary<int, string>();
    private static HashSet<int> _marked;
    private static bool _enabled;

    // Grows with every change of the settings.
    internal static int Version { get; private set; }

    internal static bool Enabled
    {
        get
        {
            Load();
            return _enabled;
        }
    }

    internal static int Count
    {
        get
        {
            Load();
            return _marked.Count;
        }
    }

    private static void Load()
    {
        if (_marked != null) return;
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.PlayerKeyChipsEnabled, XingShuConfigKeys.PlayerKeyChipsEnabledDefault);
        _marked = PlayerKeyChipPolicy.Parse(XingShuConfigService.GetString(XingShuConfigKeys.PlayerKeyChipsIds, ""));
    }

    internal static void SetEnabled(bool enabled)
    {
        Load();
        _enabled = enabled;
        Save();
    }

    internal static void Mark(int id, bool marked)
    {
        Load();
        if (marked ? _marked.Add(id) : _marked.Remove(id)) Save();
    }

    internal static void MarkRecommended()
    {
        Load();
        _marked = new HashSet<int>(PlayerKeyChipPolicy.Recommended);
        Save();
    }

    internal static void MarkNone()
    {
        Load();
        _marked.Clear();
        Save();
    }

    private static void Save()
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.PlayerKeyChipsEnabled, _enabled);
        XingShuConfigService.SetString(XingShuConfigKeys.PlayerKeyChipsIds, PlayerKeyChipPolicy.Serialize(_marked));
        XingShuConfigService.Save();
        Version++;
    }

    // The marked ones that a player has, in their order.
    internal static void Read(PanelRow row, List<PanelChip> into)
    {
        Load();
        List<int> ids = row.Player.GetRelicIds();
        if (ids == null || ids.Count == 0 || _marked.Count == 0) return;
        ChipFacts facts = Facts(row.Player);
        foreach (int id in ids)
        {
            if (!_marked.Contains(id)) continue;
            RelicInfoConfigure chip = id.GetRelicInfoConfigure();
            if (chip == null || string.IsNullOrEmpty(chip.Icon)) continue;
            into.Add(new PanelChip
            {
                Id = id, Quality = (int)chip.RelicQualityType, Icon = chip.Icon, Lit = PlayerKeyChipPolicy.Works(id, facts)
            });
        }
        if (into.Count > 1) into.Sort((a, b) => PlayerKeyChipPolicy.Compare(a.Id, a.Quality, b.Id, b.Quality));
    }

    private static ChipFacts Facts(BattlePlayerData player)
    {
        ChipFacts facts = ChipFacts.Unknown;
        if (player.buffContainer != null)
        {
            facts.Cursed = player.buffContainer.Contain(Curse) || player.buffContainer.Contain(Poison) ? 1 : 0;
            facts.Bound = player.buffContainer.Contain(Bond) ? 1 : 0;
            facts.Parted = player.buffContainer.GetBuff(Parting)?.Progress ?? 0;
        }
        BattleProperty property = player.Property;
        if (property == null) return facts;
        facts.MostHp = property.maxHP;
        if (property.HP != null) facts.Hp = property.HP.Value;
        if (property.gold != null) facts.Gold = property.gold.Value;
        facts.Salary = Layers(property.SalaryCount);
        facts.Energy = Layers(property.EnergyNum);
        facts.Crime = Layers(property.CrimeNum);
        facts.Refit = Layers(property.ModifyNum);
        // The game has another name for these layers.
        facts.Mind = Layers(property.UniqueNum);
        return facts;
    }

    private static int Layers(PropertyData<int> data) => data?.property != null ? data.property.Value : -1;

    internal static string Say(PanelChip chip)
    {
        bool waits = !chip.Lit && chip.Id != PlayerKeyChipPolicy.Broken;
        return PanelTip.Compose(NameOf(chip.Id), PanelInk.Quality(chip.Quality), QualityName(chip.Quality) + "筹码",
            PanelTip.Body(Effect(chip.Id)), waits ? "条件未满足，相关效果暂不生效" : null);
    }

    internal static string QualityName(int quality) => quality >= 3 ? "金色" : quality == 2 ? "紫色" : "蓝色";

    private static string NameOf(int id)
    {
        RelicInfoConfigure chip = id.GetRelicInfoConfigure();
        string name = chip == null ? "" : GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(chip.NameID, UIStringType.Relic));
        return name.Length > 0 ? name : "未知筹码";
    }

    private static string Effect(int id)
    {
        RelicInfoConfigure chip = id.GetRelicInfoConfigure();
        return chip == null ? "" : GameTextResolver.SafeGetLocal(chip.DescID, UIStringType.Relic);
    }

    // All chips of the game. Empty until it has read its tables.
    internal static List<Entry> Catalog(string search, Filter filter)
    {
        Load();
        var found = new List<Entry>();
        if (StaticConfigure.Relic?.Infos == null) return found;
        search = search?.Trim() ?? "";
        foreach (RelicInfoConfigure chip in StaticConfigure.Relic.Infos)
        {
            if (chip == null || chip.Id <= 0 || string.IsNullOrEmpty(chip.Icon)) continue;
            var entry = new Entry { Id = chip.Id, Quality = (int)chip.RelicQualityType, Marked = _marked.Contains(chip.Id) };
            if (!Fits(entry, filter)) continue;
            entry.Name = NameOf(chip.Id);
            entry.Effect = Plain(GameTextResolver.SafeGetLocal(chip.DescID, UIStringType.Relic));
            if (search.Length == 0 || Has(entry.Name, search) || Has(entry.Effect, search) || entry.Id.ToString() == search) found.Add(entry);
        }
        found.Sort((a, b) => PlayerKeyChipPolicy.Compare(a.Id, a.Quality, b.Id, b.Quality));
        return found;
    }

    private static bool Fits(Entry entry, Filter filter)
    {
        switch (filter)
        {
            case Filter.Marked: return entry.Marked;
            case Filter.Recommended: return PlayerKeyChipPolicy.Rank(entry.Id) >= 0;
            case Filter.Gold: return entry.Quality >= 3;
            case Filter.Purple: return entry.Quality == 2;
            case Filter.Blue: return entry.Quality <= 1;
            default: return true;
        }
    }

    private static bool Has(string text, string search) => text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;

    // The page cannot show the small pictures inside a text, so their names stand there.
    private static string Plain(string text) =>
        GameTextResolver.StripRichTags(Regex.Replace(text, "<img[^>]*ui://([a-z0-9]+)[^>]*>", match => Picture(match.Groups[1].Value)));

    private static string Picture(string item)
    {
        switch (item)
        {
            case "xuaw6o8jkva0b0": return Buff(10004);
            case "xuaw6o8jkva0b1": return Buff(10006);
            case "xuaw6o8jkva0b2": return Buff(10005);
            case "xuaw6o8jy4hks8r": return Buff(10014);
            default: return " ";
        }
    }

    private static string Buff(int id)
    {
        if (Names.TryGetValue(id, out string name)) return name;
        BuffInfoConfigure buff = id.GetBuffConfigure();
        name = buff == null ? "" : GameTextResolver.SafeGetLocal(buff.NameId, UIStringType.Buff);
        if (name.Length > 0) Names[id] = name;
        return name;
    }
}
