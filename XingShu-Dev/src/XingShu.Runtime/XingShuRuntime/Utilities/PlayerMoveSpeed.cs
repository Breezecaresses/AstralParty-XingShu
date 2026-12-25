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
    // Until the server has said something about a player, what the match began with counts.
    private readonly HashSet<long> _playersWithServerAddMove = new HashSet<long>();
    private readonly Dictionary<long, int> _lastRawExtraMove = new Dictionary<long, int>(4);
    private readonly Dictionary<long, int> _baselinePermanentAdd = new Dictionary<long, int>(4);

    internal void Clear()
    {
        _playersWithServerAddMove.Clear();
        _lastRawExtraMove.Clear();
        _baselinePermanentAdd.Clear();
    }

    internal int Read(BattlePlayerData p)
    {
        if (p?.player?.Hero == null) return 0;
        long pid = p.player.Id;
        int extraAdd = p.Property?.ExtraAddMovePoint != null ? p.Property.ExtraAddMovePoint.Value : 0;
        int extraMinus = p.Property?.ExtraMinusMovePoint != null ? p.Property.ExtraMinusMovePoint.Value : 0;
        int rawNet = extraAdd - extraMinus;
        if (_lastRawExtraMove.TryGetValue(pid, out int prevRaw) && prevRaw != rawNet)
        {
            _playersWithServerAddMove.Add(pid);
        }
        _lastRawExtraMove[pid] = rawNet;
        if (extraAdd != 0 || extraMinus != 0)
        {
            _playersWithServerAddMove.Add(pid);
        }
        bool hasServerUpdate = _playersWithServerAddMove.Contains(pid);

        int additionMoveSum = 0;
        if (!hasServerUpdate && extraAdd == 0 && extraMinus == 0 && p.player.Hero.AdditionAttrs != null)
        {
            foreach (var kv in p.player.Hero.AdditionAttrs)
            {
                var attr = kv.Value;
                if (attr != null)
                {
                    additionMoveSum += attr.MovePoint + attr.NextMovePoint + attr.SkillAppendMovePoint2;
                }
            }
        }

        int buffTempAdd = CollectBuffTempMoveBonus(p);
        int fallbackAdd = Math.Max(0, additionMoveSum + p.player.Hero.AppendMovePoint1 + p.player.Hero.AppendMovePoint2);
        int observedAdd = (hasServerUpdate || extraAdd != 0 || extraMinus != 0) ? Math.Max(0, extraAdd) : fallbackAdd;

        if (!_baselinePermanentAdd.TryGetValue(pid, out int baselinePerm))
        {
            baselinePerm = buffTempAdd == 0 ? observedAdd : fallbackAdd;
            _baselinePermanentAdd[pid] = baselinePerm;
        }
        else if (buffTempAdd == 0)
        {
            // When no temporary speed buff is present, ExtraAddMovePoint tracks permanent move-speed sources.
            baselinePerm = observedAdd;
            _baselinePermanentAdd[pid] = baselinePerm;
        }

        int pveUpgradeMove = ComputePveStarUpgradeMoveBonus(p);

        PlayerCombatStatusPolicy.ResolveMoveSpeedBreakdown(
            extraAdd,
            extraMinus,
            hasServerUpdate,
            additionMoveSum,
            p.player.Hero.AppendMovePoint1,
            p.player.Hero.AppendMovePoint2,
            buffTempAdd,
            baselinePerm,
            pveUpgradeMove,
            out int permanentNet,
            out int tempAdd);

        return permanentNet + tempAdd;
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

    private static int CollectBuffTempMoveBonus(BattlePlayerData p)
    {
        var dict = p?.buffContainer?._buffDict;
        if (dict == null || dict.Count == 0) return 0;

        int loveStacks = 0;
        foreach (var kv in dict)
        {
            var b = kv.Value;
            if (b != null && b.BuffId == 3021101 && b.Progress > 0)
            {
                loveStacks += b.Progress;
            }
        }

        int sum = 0;
        foreach (var kv in dict)
        {
            var b = kv.Value;
            if (b == null || b.BuffId <= 0) continue;

            BuffInfoConfigure cfg = null;
            try { cfg = b.BuffId.GetBuffConfigure(); } catch { }
            string name = SafeGetBuffLocal(cfg != null ? cfg.NameId : 0);
            string desc = SafeGetBuffLocal(cfg != null ? cfg.DescId : 0);

            long param0 = 0L;
            long param1 = 0L;
            if (b.Params != null)
            {
                b.Params.TryGetValue(0, out param0);
                b.Params.TryGetValue(1, out param1);
            }

            if (PlayerCombatStatusPolicy.TryExtractBuffTempMoveDelta(
                b.BuffId,
                b.Progress,
                b.KeepRound,
                name,
                desc,
                param0,
                param1,
                loveStacks,
                out int delta) && delta > 0)
            {
                sum += delta;
            }
        }
        return sum;
    }

    private static string SafeGetBuffLocal(int id)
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
}
