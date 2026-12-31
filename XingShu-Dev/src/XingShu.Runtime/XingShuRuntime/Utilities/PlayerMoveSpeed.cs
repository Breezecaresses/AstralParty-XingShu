using System;
using System.Collections.Generic;
using Core;
using Core.Unit;
using GameLogic;
using Tools;
using UI;
using XingShuRuntime.Core;
using party.model;

namespace XingShuRuntime.Utilities;

// How many steps farther than the die says somebody moves, or how many fewer. The strip in
// the player panel, the plate over the head and the mark beside the move button can all be
// seen at once, so they all ask here. Whoever asks keeps one of these for as long as a match lasts.
internal sealed class PlayerMoveSpeed
{
    // What the server said about a player, and the object it was written to. There is a new object after
    // reconnecting and after a jump in a replay, and what was known about the old one does not count for it.
    private struct Heard
    {
        internal BattleProperty Property;
        internal int Add, Minus;
        internal bool Changed;
    }

    private readonly Dictionary<long, Heard> _heard = new Dictionary<long, Heard>(4);

    internal void Clear() => _heard.Clear();

    internal int Read(BattlePlayerData p)
    {
        if (p?.player?.Hero == null) return 0;
        long pid = p.player.Id;
        int add = p.Property?.ExtraAddMovePoint != null ? p.Property.ExtraAddMovePoint.Value : 0;
        int minus = p.Property?.ExtraMinusMovePoint != null ? p.Property.ExtraMinusMovePoint.Value : 0;
        // Both are 0 until the server says something, but it may also say 0.
        bool known = _heard.TryGetValue(pid, out Heard heard) && ReferenceEquals(heard.Property, p.Property);
        bool changed = add != 0 || minus != 0 || known && (heard.Changed || heard.Add != add || heard.Minus != minus);
        _heard[pid] = new Heard { Property = p.Property, Add = add, Minus = minus, Changed = changed };

        int sent = 0;
        if (!changed && p.player.Hero.AdditionAttrs != null)
        {
            foreach (var kv in p.player.Hero.AdditionAttrs)
            {
                var attr = kv.Value;
                if (attr != null) sent += attr.MovePoint + attr.NextMovePoint + attr.SkillAppendMovePoint2;
            }
        }

        return PlayerCombatStatusPolicy.ResolveExtraMoveSpeed(
            add,
            minus,
            changed,
            sent,
            p.player.Hero.AppendMovePoint1,
            p.player.Hero.AppendMovePoint2,
            ComputePveStarUpgradeMoveBonus(p));
    }

    private static int ComputePveStarUpgradeMoveBonus(BattlePlayerData p)
    {
        if (p?.player?.Hero == null) return 0;
        var roomInfo = GameLogicManager.inst?.room?.curRoomInfo;
        if (roomInfo == null || !roomInfo.IsPVE()) return 0;

        int heroId = p.player.Hero.HeroId;
        int star = p.Property?.level != null ? p.Property.level.Value : p.player.Hero.Lv;
        int pveLv = p.player.PVEHeroLV;
        if (p.player.Hero.PveHeroStrengthen != null && p.player.Hero.PveHeroStrengthen.Level > pveLv)
        {
            pveLv = p.player.Hero.PveHeroStrengthen.Level;
        }
        if (heroId <= 0 || star <= 0 || pveLv <= 0) return 0;

        int total = 0;
        try
        {
            var enhDict = StaticConfigure.PVENurturance?.EnhancementDict;
            if (enhDict == null || !enhDict.TryGetValue(heroId, out var enh) || enh?.PVENurturanceEnhancementConfigureItems == null)
            {
                return 0;
            }
            var strDict = StaticConfigure.STRPVENurturance?.LocalDict;
            var items = enh.PVENurturanceEnhancementConfigureItems;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null || item.Lv <= 0 || item.Lv > pveLv) continue;
                string desc = null;
                if (strDict != null && strDict.TryGetValue(item.DescriptionID, out var strCfg) && strCfg != null)
                {
                    desc = strCfg.Simplified;
                }
                if (string.IsNullOrEmpty(desc) && item.DescriptionID > 0)
                {
                    try { desc = item.DescriptionID.GetLocal(UIStringType.PVENurturance); } catch { }
                }
                if (!string.IsNullOrEmpty(desc)
                    && PlayerCombatStatusPolicy.TryParsePveStarMoveBonus(desc, star, out _, out int delta)
                    && delta > 0)
                {
                    total += delta;
                }
            }
        }
        catch
        {
            return total;
        }
        return total;
    }

}
