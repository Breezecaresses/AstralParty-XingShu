using System;

namespace XingShuRuntime.MatchPort
{
    // Keep strictly in sync with:
    // - XingShu-Server/xingshu_server/match_rating.py (v3)
    // - AstralParty-Hub/src/shared/matchRating.ts (v3)
    internal static class MatchRating
    {
        internal const int Version = 3;

        internal sealed class Input
        {
            internal double? Kills, Deaths, Damage, RealDamage, Healing, Coins, Transfer, BuffPoints;
        }

        internal sealed class Detail
        {
            internal double Score, Balanced, Offense, Support, SupportWork, BuffPoints, DeathPenalty;
            internal string Track, TrackLabel;
            internal bool Mvp;
        }

        internal static Detail[] RateDetailed(Input[] players)
        {
            var result = new Detail[players.Length];
            if (players.Length == 0) return result;

            int n = players.Length;
            var dmg = new double[n];
            var realDmg = new double[n];
            var heal = new double[n];
            var kills = new double[n];
            var transfer = new double[n];
            var coins = new double[n];
            var buff = new double[n];
            var deaths = new double[n];

            bool allHaveReal = true;
            double maxDmg = 0, maxRealDmg = 0, maxHeal = 0, maxKills = 0, maxTransfer = 0, maxCoins = 0, maxBuff = 0;
            for (int i = 0; i < n; i++)
            {
                var p = players[i];
                if (p == null || !Valid(p.Deaths) || !Valid(p.Damage) || !Valid(p.Healing) ||
                    !Valid(p.Kills) || !Valid(p.Transfer) || !Valid(p.Coins))
                {
                    return result;
                }
                dmg[i] = p.Damage.Value;
                heal[i] = p.Healing.Value;
                kills[i] = p.Kills.Value;
                transfer[i] = p.Transfer.Value;
                coins[i] = p.Coins.Value;
                deaths[i] = p.Deaths.Value;
                buff[i] = Valid(p.BuffPoints) ? p.BuffPoints.Value : 0;
                if (Valid(p.RealDamage))
                {
                    realDmg[i] = p.RealDamage.Value;
                    maxRealDmg = Math.Max(maxRealDmg, realDmg[i]);
                }
                else
                {
                    allHaveReal = false;
                }
                maxDmg = Math.Max(maxDmg, dmg[i]);
                maxHeal = Math.Max(maxHeal, heal[i]);
                maxKills = Math.Max(maxKills, kills[i]);
                maxTransfer = Math.Max(maxTransfer, transfer[i]);
                maxCoins = Math.Max(maxCoins, coins[i]);
                maxBuff = Math.Max(maxBuff, buff[i]);
            }

            bool useRealDmg = allHaveReal && maxRealDmg > 0;
            double balActive = (maxDmg > 0 ? .28 : 0) + (maxBuff > 0 ? .20 : 0) + (maxTransfer > 0 ? .20 : 0) +
                (maxHeal > 0 ? .15 : 0) + (maxKills > 0 ? .12 : 0) + (maxCoins > 0 ? .05 : 0);
            if (balActive <= 0) return result;

            double offActive = (maxDmg > 0 ? .75 : 0) + (maxKills > 0 ? .25 : 0);
            double supActive = (maxBuff > 0 ? .40 : 0) + (maxTransfer > 0 ? .35 : 0) + (maxHeal > 0 ? .25 : 0);

            double bestScore = 0;
            for (int i = 0; i < n; i++)
            {
                double rDmg = maxDmg > 0 ? dmg[i] / maxDmg : 0;
                double rReal = useRealDmg ? realDmg[i] / maxRealDmg : rDmg;
                double rEffDmg = useRealDmg ? (.80 * rReal + .20 * rDmg) : rDmg;
                double rHeal = maxHeal > 0 ? heal[i] / maxHeal : 0;
                double rKills = maxKills > 0 ? kills[i] / maxKills : 0;
                double rTransfer = maxTransfer > 0 ? transfer[i] / maxTransfer : 0;
                double rCoins = maxCoins > 0 ? coins[i] / maxCoins : 0;
                double rBuff = maxBuff > 0 ? buff[i] / maxBuff : 0;

                double rHealBal = maxHeal > 0 ? heal[i] / Math.Max(maxHeal, 15.0) : 0;
                double rTransferBal = maxTransfer > 0 ? transfer[i] / Math.Max(maxTransfer, 20.0) : 0;
                double rBuffBal = maxBuff > 0 ? buff[i] / Math.Max(maxBuff, 15.0) : 0;

                double balanced = 10.0 * (.28 * rEffDmg + .20 * rBuffBal + .20 * rTransferBal +
                    .15 * rHealBal + .12 * rKills + .05 * rCoins) / balActive;
                double offense = offActive > 0 ? 10.0 * (.75 * rEffDmg + .25 * rKills) / offActive : 0;

                double supportWork = transfer[i] + .6 * heal[i] + buff[i];
                double workFactor = Math.Min(supportWork / 24.0, 1.0);
                double rSup = supActive > 0 ? (.40 * rBuff + .35 * rTransfer + .25 * rHeal) / supActive : 0;
                double fullness = Math.Min(supportWork / 48.0, 1.0);
                double support = workFactor * Math.Min(10.0, 5.0 + 3.0 * rSup + 2.0 * fullness);

                string track = "balanced";
                string trackLabel = "综合定分";
                double rawBest = balanced;
                if (offense >= balanced && offense >= support)
                {
                    track = "offense";
                    trackLabel = "输出定分";
                    rawBest = offense;
                }
                else if (support >= balanced && support >= offense)
                {
                    track = "support";
                    trackLabel = "辅助定分";
                    rawBest = support;
                }

                double deathDivisor = 1.0 + deaths[i] * .15;
                double score = Round2(rawBest / deathDivisor);
                if (score > bestScore) bestScore = score;

                result[i] = new Detail
                {
                    Score = score,
                    Balanced = Round2(balanced),
                    Offense = Round2(offense),
                    Support = Round2(support),
                    Track = track,
                    TrackLabel = trackLabel,
                    SupportWork = Round2(supportWork),
                    BuffPoints = Round2(buff[i]),
                    DeathPenalty = Round2(1.0 / deathDivisor),
                    Mvp = false,
                };
            }

            if (n > 1 && bestScore > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    if (result[i].Score == bestScore) result[i].Mvp = true;
                }
            }
            return result;
        }

        internal static double?[] Rate(Input[] players)
        {
            var detailed = RateDetailed(players);
            var result = new double?[detailed.Length];
            for (int i = 0; i < detailed.Length; i++)
            {
                if (detailed[i] != null) result[i] = detailed[i].Score;
            }
            return result;
        }

        private static double Round2(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) return 0;
            return Math.Floor(value * 100.0 + .5) / 100.0;
        }

        private static bool Valid(double? value) => value.HasValue && value.Value >= 0 && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
    }
}
