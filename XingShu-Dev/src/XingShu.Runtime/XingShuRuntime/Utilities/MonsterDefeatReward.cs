using System;
using GameLogic;

namespace XingShuRuntime.Utilities;

/// <summary>按当前携币和怪物被动估算击倒者所得的星币。</summary>
internal static class MonsterDefeatReward
{
    private const int Bandit = 1070;
    private const int BanditPassive = 107011; // 盗亦有道
    private const int StolenCoins = 10701102; // 意外之财

    internal static bool TryGet(BattlePlayerData monster, out int coins)
    {
        coins = 0;
        var player = monster?.player;
        var hero = player?.serverPlayer?.Hero;
        if (hero == null || hero.HeroId <= 0 || player.characterType != CharacterType.Monster ||
            (player.Property?.HP?.Value ?? hero.Hp) <= 0) return false;

        // 小偷、海盗鲨鱼等已将夺取的星币计入实时携币，无需再加被动层数。
        int carried = player.Property?.gold?.Value ?? hero.Gold;
        if (carried < 0) return false;
        if (hero.HeroId != Bandit && carried > 0)
        {
            coins = carried;
            return true;
        }

        var monsters = StaticConfigure.Monster?.InfoDict;
        if (monsters == null || !monsters.TryGetValue(hero.HeroId, out var info) ||
            info == null || info.Gold <= 0) return false;
        if (hero.HeroId != Bandit)
        {
            coins = info.Gold;
            return true;
        }

        // 3.3.0 的被动参数末两项为额外奖励的门槛和金额。配置结构不符时隐藏。
        var skills = StaticConfigure.Skill?.InfoDict;
        if (skills == null || !skills.TryGetValue(BanditPassive, out var skill) ||
            skill == null || skill.Params.Count != 5 || skill.BuffId.Count != 2 ||
            skill.BuffId[1] != StolenCoins) return false;
        int threshold = skill.Params[3], bonus = skill.Params[4];
        if (threshold <= 0 || bonus <= 0) return false;

        var buffs = player.buffContainer?._buffDict?.Values ?? hero.Buffs?.Values;
        if (buffs == null) return false;
        long stolen = 0;
        foreach (var buff in buffs)
        {
            if (buff?.BuffId == StolenCoins && buff.Progress > 0) stolen += buff.Progress;
        }

        // 大盗的夺取额可能同时出现在携币增量和「意外之财」中，只计算一次。
        stolen = Math.Max(stolen, carried - info.Gold);
        long total = info.Gold + stolen;
        if (stolen == 0 || stolen >= threshold) total += bonus;
        if (total > int.MaxValue) return false;
        coins = (int)total;
        return true;
    }
}
