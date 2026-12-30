using System;
using System.Collections.Generic;
using Core;
using GameLogic;
using Tools;
using UI;
using XingShu.Runtime;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

/// <summary>Who comes in two versions or in older editions, as the page shows them. Nobody and no skin is in it that the game itself does not show yet.</summary>
internal static class CenterCast
{
    // In seconds. Skins come out while the game is running.
    private const double LookAgain = 30, TryAgain = 2;

    private static object _table, _bag;
    private static LanguageType _language;
    private static double _lookedAt, _notBefore;
    private static bool _told;

    /// <summary>In the order of their numbers. It is another list whenever something in it is different. Empty until the player has logged in.</summary>
    internal static List<CenterPortrait> All { get; private set; } = new List<CenterPortrait>();

    /// <summary>Why there is nobody.</summary>
    internal static string Note =>
        PortraitChoiceRecords.Missing.Length > 0 ? "这个版本的游戏不支持单独指定立绘版本。" :
        _table != null ? "这个版本的游戏里，没有角色带其他版本的立绘。" : "游戏还没有准备好，进入大厅后再来看看。";

    /// <summary>Returns whether there is another list.</summary>
    internal static bool Look()
    {
        double now = ThinkingClock.RealSeconds();
        if (now < _notBefore) return false;
        try
        {
            PortraitChoiceRecords records = PortraitChoiceRuntime.Records;
            // Whether something is out already is only known once the player has logged in.
            BagLogic bag = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst.bag : null;
            if (records == null || bag == null || StaticConfigure.Item?.InfoDict == null) return false;
            if (ReferenceEquals(_table, records.Table) && ReferenceEquals(_bag, bag) && _language == GameSettings.languageType && now - _lookedAt < LookAgain) return false;
            _lookedAt = now;
            List<CenterPortrait> all = Read(records);
            _table = records.Table;
            _bag = bag;
            _language = GameSettings.languageType;
            if (Same(all, All)) return false;
            All = all;
            return true;
        }
        catch (Exception ex)
        {
            // Something of the game is not there yet, as a rule.
            _notBefore = now + TryAgain;
            if (!_told) XingShuRuntimeHost.LogLifecycle("[XingShu PortraitChoice] The characters cannot be listed yet: " + ex);
            _told = true;
            return false;
        }
    }

    private static List<CenterPortrait> Read(PortraitChoiceRecords records)
    {
        var all = new List<CenterPortrait>();
        foreach (int id in records.Characters)
        {
            if (!Out(id, out _)) continue;
            var one = new CenterPortrait { Id = id, Name = GameTextResolver.GetHeroName(id) };
            foreach (PortraitChoiceRecords.Skin skin in records.Of(id))
            {
                if (!Out(skin.ItemId, out ItemInfoConfigure item) || !item.IsClientShow) continue;
                one.Skins++;
                PortraitEdition[] angels = skin.Editions(PortraitChoicePolicy.Angel), usuals = skin.Editions(PortraitChoicePolicy.Usual);
                if (!skin.Both && angels.Length + usuals.Length == 0) continue;
                skin.Pair(out string angel, out string usual, out bool fight);
                // Some of the older ones only have their large picture left, so that of the others is beside it.
                skin.Largest(out string angelLarge, out string usualLarge);
                bool whole = !fight && (Array.Exists(angels, edition => edition.At(angelLarge) != null) || Array.Exists(usuals, edition => edition.At(usualLarge) != null));
                if (whole)
                {
                    angel = angelLarge;
                    usual = usualLarge;
                }
                PortraitEdition old = Array.Find(angels, edition => !PortraitChoiceRuntime.Runs(edition)) ?? Array.Find(usuals, edition => !PortraitChoiceRuntime.Runs(edition));
                bool struck = !fight && !whole && old != null && old.At(angel) == null && old.At(usual) == null && skin.Struck(old, out _, out _);
                if (struck) skin.Struck(old, out angel, out usual);
                var worn = new CenterSkin { Id = skin.ItemId, Name = NameOf(item), Icon = string.IsNullOrEmpty(item.IconSfw) ? item.Icon : item.IconSfw, Angel = angel, Usual = usual, Fight = fight || struck, Elsewhere = struck, Single = !skin.HasAngel };
                AddEditions(worn, PortraitChoicePolicy.Angel, angels, angel);
                AddEditions(worn, PortraitChoicePolicy.Usual, usuals, usual);
                one.Both.Add(worn);
            }
            if (one.Both.Count > 0) all.Add(one);
        }
        all.Sort((a, b) => a.Id.CompareTo(b.Id));
        return all;
    }

    private static void AddEditions(CenterSkin skin, int version, PortraitEdition[] editions, string now)
    {
        if (editions.Length == 0) return;
        foreach (PortraitEdition one in editions)
        {
            bool runs = PortraitChoiceRuntime.Runs(one);
            skin.Editions.Add(new CenterEdition
            {
                Id = one.Id, Choice = runs ? version : version + CenterEdition.Step * one.Number, Name = one.Name, When = one.When, Note = one.Note,
                Art = runs ? now : (one.At(now) ?? one.Pictures[0]).Address,
            });
        }
        // The game has another one than these, or cannot be asked.
        if (!Array.Exists(editions, PortraitChoiceRuntime.Runs)) skin.Editions.Add(new CenterEdition { Choice = version, Name = "现用", Note = "游戏现在的图，尚未核对是第几版", Art = now });
    }

    private static bool Out(int id, out ItemInfoConfigure item) => StaticConfigure.Item.InfoDict.TryGetValue(id, out item) && item != null && item.IsVailItem();

    // The game writes "初始皮肤-阿兰娜". Whose skin it is stands above it already.
    private static string NameOf(ItemInfoConfigure item)
    {
        string name = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(item.NameID, UIStringType.Item));
        int end = name.LastIndexOf('-');
        return end > 0 ? name.Substring(0, end).Trim() : name.Length > 0 ? name : "皮肤 " + item.Id;
    }

    private static bool Same(List<CenterPortrait> a, List<CenterPortrait> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            CenterPortrait one = a[i], other = b[i];
            if (one.Id != other.Id || one.Name != other.Name || one.Skins != other.Skins || one.Both.Count != other.Both.Count) return false;
            for (int k = 0; k < one.Both.Count; k++)
                if (!Same(one.Both[k], other.Both[k])) return false;
        }
        return true;
    }

    private static bool Same(CenterSkin a, CenterSkin b) =>
        a.Id == b.Id && a.Name == b.Name && a.Icon == b.Icon && a.Angel == b.Angel && a.Usual == b.Usual && a.Fight == b.Fight && a.Elsewhere == b.Elsewhere
        && a.Single == b.Single && a.Editions.Count == b.Editions.Count && a.Editions.TrueForAll(one => Same(one, b.Editions[a.Editions.IndexOf(one)]));

    private static bool Same(CenterEdition a, CenterEdition b) =>
        a.Id == b.Id && a.Choice == b.Choice && a.Name == b.Name && a.When == b.When && a.Note == b.Note && a.Art == b.Art;
}
