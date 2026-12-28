using System;
using System.Collections.Generic;
using System.Globalization;

namespace XingShuRuntime.MatchPort
{
    /// <summary>
    /// Pure-C# live teammate-buff & chip synergy tracker for in-game 星枢评分 v3.
    /// Mirrors XingShu-Server/xingshu_server/support_synergy.py (zero Unity dependencies for unit tests).
    /// </summary>
    internal sealed class SupportSynergyLedger
    {
        internal const int ChipKnifeBasic = 50010;
        internal const int ChipKnifeSharp = 50011;
        internal const int ChipAPotion = 50027;
        internal const int ChipStew = 50034;
        internal const int ChipBadge = 50041;
        internal const int ChipAtm = 50042;
        internal const int ChipEagleScope = 50044;
        internal const int ChipBankUnlimited = 50017;
        internal const int ChipSeaCharm = 50056;
        internal const int ChipFlowerCrown = 50101;

        private const double WEquivAtk = 1.5;
        private const double WPlainCure = 0.8;
        private const double WCardGift = 1.8;
        private const double WMovePt = 0.6;
        private const double WHaste = 2.5;
        private const double WDefPt = 1.5;
        private const double WCounterStack = 2.0;
        private const double WCleanse = 2.5;
        private const double WMind = 1.8;
        private const double WStarlight = 1.5;
        private const double WEcoCoin = 0.5;
        private const double WMarkAmpBase = 1.2;
        private const double WDebuffApply = 0.8;
        private const double WDebuffHitUnit = 1.2;

        internal sealed class Summary
        {
            internal double Points;
            internal double EquivAtk;
            internal int CureStacks;
            internal int BadgeCureStacks;
            internal int APotionTriggers;
            internal int CardsGiven;
            internal int ShieldControl;
            internal int MovePoints;
            internal int HasteCount;
            internal int TeamDebuffHits;
            internal int StarlightGiven;
            internal int EconomyBonus;

            internal string CompactText()
            {
                if (Points <= 0.05) return "";
                var parts = new List<string>(4);
                if (EquivAtk > 0.05) parts.Add("+" + FormatNum(EquivAtk) + "攻");
                if (CardsGiven > 0) parts.Add("喂" + CardsGiven + "牌");
                if (CureStacks > 0) parts.Add("治愈" + CureStacks);
                if (ShieldControl > 0) parts.Add("护" + ShieldControl);
                if (HasteCount > 0) parts.Add("加急" + HasteCount);
                else if (MovePoints > 0) parts.Add("移+" + MovePoints);
                if (StarlightGiven > 0) parts.Add("星光+" + StarlightGiven);
                string tail = parts.Count > 0 ? " (" + string.Join(" ", parts.GetRange(0, Math.Min(3, parts.Count))) + ")" : "";
                return "增益" + Points.ToString("0.0", CultureInfo.InvariantCulture) + tail;
            }

            private static string FormatNum(double v)
            {
                double r = Math.Floor(v * 10.0 + 0.5) / 10.0;
                return Math.Abs(r - Math.Round(r)) < 0.001
                    ? ((int)Math.Round(r)).ToString(CultureInfo.InvariantCulture)
                    : r.ToString("0.0", CultureInfo.InvariantCulture);
            }
        }

        private struct AllyBuffSpec
        {
            internal double EquivAtk, DefPts, MovePts, ShieldPts;
            internal bool IsHaste;
            internal AllyBuffSpec(double eq, double def, double mov, double sh, bool haste)
            {
                EquivAtk = eq; DefPts = def; MovePts = mov; ShieldPts = sh; IsHaste = haste;
            }
        }

        private struct MonsterDebuffSpec
        {
            internal double VulnDmg, DefShred, CtrlPts;
            internal MonsterDebuffSpec(double vuln, double def, double ctrl)
            {
                VulnDmg = vuln; DefShred = def; CtrlPts = ctrl;
            }
        }

        private static readonly Dictionary<int, AllyBuffSpec> AllyBuffs = new Dictionary<int, AllyBuffSpec>
        {
            { 2103201, new AllyBuffSpec(2.0, 0, 0, 0, false) },
            { 2000801, new AllyBuffSpec(3.0, 0, 0, 0, false) },
            { 3080101, new AllyBuffSpec(3.0, 0, 0, 0, false) },
            { 3080102, new AllyBuffSpec(0, 0, 2.0, 0, false) },
            { 3000201, new AllyBuffSpec(0, 0, 0, 0, true) },
            { 1071101, new AllyBuffSpec(0, 0, 0, 3.0, false) },
            { 1301205, new AllyBuffSpec(3.0, 0, 0, 0, false) },
            { 1301207, new AllyBuffSpec(4.0, 0, 2.0, 0, false) },
            { 3040201, new AllyBuffSpec(1.0, 0, 0, 0, false) },
            { 3031102, new AllyBuffSpec(0, 0, 3.0, 0, false) },
            { 10250101, new AllyBuffSpec(1.0, 1.0, 0, 0, false) },
            { 5007002, new AllyBuffSpec(1.0, 1.0, 0, 0, false) },
            { 5007102, new AllyBuffSpec(2.0, 0, 2.0, 0, false) },
            { 2101501, new AllyBuffSpec(3.0, 0, 2.0, 0, false) },
            { 1131201, new AllyBuffSpec(2.0, 2.0, 0, 0, false) },
            { 3051203, new AllyBuffSpec(0, 0, 2.0, 0, false) },
            { 3051302, new AllyBuffSpec(0, 0, 2.0, 0, false) },
            { 3061201, new AllyBuffSpec(1.0, 0, 0, 0, false) },
            { 210102, new AllyBuffSpec(0, 0, 2.0, 0, false) },
            { 1230201, new AllyBuffSpec(0, 0, 0, 0, false) }, // 白泽祝福
        };

        private static readonly Dictionary<int, MonsterDebuffSpec> MonsterDebuffs = new Dictionary<int, MonsterDebuffSpec>
        {
            { 1140102, new MonsterDebuffSpec(1.0, 0, 0) },
            { 1280201, new MonsterDebuffSpec(0, 2.0, 0) },
            { 1261203, new MonsterDebuffSpec(0, 3.0, 0.8) },
            { 10011, new MonsterDebuffSpec(0, 0, 2.0) },
            { 2100901, new MonsterDebuffSpec(0, 0, 2.5) },
            { 1120301, new MonsterDebuffSpec(0, 0, 1.0) },
            { 1290201, new MonsterDebuffSpec(0, 0, 0.8) },
            { 2002501, new MonsterDebuffSpec(0, 0, 0.8) },
        };

        private static readonly HashSet<int> CardGrantCards = new HashSet<int> { 21002, 21016 };
        private static readonly HashSet<int> CardGrantSkills = new HashSet<int> { 30802, 11802, 12602, 10702, 10703, 11313, 11314 };

        private struct CastCtx
        {
            internal int Seq;
            internal long Actor;
            internal int CardId, SkillId;
            internal long[] Targets;
        }

        private struct SelectCardCtx
        {
            internal int Seq;
            internal long Actor, Target;
            internal int SkillId;
        }

        private struct CardGrantEntry
        {
            internal int Seq;
            internal long Giver;
        }

        internal string Key { get; private set; }
        internal bool IsCoop { get; private set; }
        private int _seq;
        private CastCtx _cast;
        private SelectCardCtx _selectCard;

        private readonly Dictionary<long, Summary> _rows = new Dictionary<long, Summary>();
        private readonly Dictionary<long, int> _handCounts = new Dictionary<long, int>();
        private readonly Dictionary<long, int> _lastAtk = new Dictionary<long, int>();
        private readonly Dictionary<long, int> _lastDef = new Dictionary<long, int>();
        private readonly Dictionary<long, long> _baizeGiver = new Dictionary<long, long>();
        private readonly Dictionary<long, long> _buffOwner = new Dictionary<long, long>();
        private readonly Dictionary<long, Queue<CardGrantEntry>> _recentCardGrants = new Dictionary<long, Queue<CardGrantEntry>>();
        private readonly Dictionary<string, int> _recentBuffDedup = new Dictionary<string, int>();
        private readonly Dictionary<long, Queue<long>> _monsterMarks = new Dictionary<long, Queue<long>>();
        private readonly Dictionary<long, Dictionary<int, long>> _monsterDebuffs = new Dictionary<long, Dictionary<int, long>>();
        private readonly HashSet<int> _bankRoundsSeen = new HashSet<int>();

        internal void Clear(string key, bool isCoop)
        {
            Key = key;
            IsCoop = isCoop;
            _seq = 0;
            _cast = default;
            _selectCard = default;
            _rows.Clear();
            _handCounts.Clear();
            _lastAtk.Clear();
            _lastDef.Clear();
            _baizeGiver.Clear();
            _buffOwner.Clear();
            _recentCardGrants.Clear();
            _recentBuffDedup.Clear();
            _monsterMarks.Clear();
            _monsterDebuffs.Clear();
            _bankRoundsSeen.Clear();
        }

        internal int NextSeq() => ++_seq;

        internal Summary GetSummary(long pid)
        {
            return _rows.TryGetValue(pid, out var s) ? s : null;
        }

        private Summary Row(long pid)
        {
            if (!_rows.TryGetValue(pid, out var s))
            {
                s = new Summary();
                _rows[pid] = s;
            }
            return s;
        }

        internal void SyncPlayerBaseline(long pid, int handCount, int atk, int def)
        {
            if (!_handCounts.ContainsKey(pid)) _handCounts[pid] = Math.Max(0, handCount);
            if (!_lastAtk.ContainsKey(pid)) _lastAtk[pid] = atk;
            if (!_lastDef.ContainsKey(pid)) _lastDef[pid] = def;
        }

        internal void RecordCardOrSkillCast(long actor, int cardId, int skillId, long[] targets)
        {
            _cast = new CastCtx
            {
                Seq = ++_seq,
                Actor = actor,
                CardId = cardId,
                SkillId = skillId,
                Targets = targets ?? Array.Empty<long>(),
            };
        }

        internal void RecordSelectCardOffer(long actor, long targetPid, int skillId)
        {
            _selectCard = new SelectCardCtx
            {
                Seq = ++_seq,
                Actor = actor,
                Target = targetPid,
                SkillId = skillId,
            };
        }

        internal long ResolveCaster(long actor, long tgt, int causeS, long causeId, int srcS, int srcId, Func<long, bool> isLivePlayer)
        {
            if (isLivePlayer(actor) && actor != tgt) return actor;
            if (causeS == 7 && _buffOwner.TryGetValue(causeId, out long own) && isLivePlayer(own) && own != tgt) return own;
            if (_cast.Actor != 0 && _seq - _cast.Seq <= 16 && isLivePlayer(_cast.Actor) && _cast.Actor != tgt)
            {
                if (srcS == 2 && srcId > 0 && _cast.CardId == srcId) return _cast.Actor;
                if (srcS == 1 && srcId > 0 && _cast.SkillId == srcId) return _cast.Actor;
                if (causeS == 0 && causeId == 0 && ContainsTarget(_cast.Targets, tgt)) return _cast.Actor;
            }
            if (_selectCard.Actor != 0 && _seq - _selectCard.Seq <= 14 && isLivePlayer(_selectCard.Actor) && _selectCard.Actor != tgt)
            {
                if (_selectCard.Target == 0 || _selectCard.Target == tgt) return _selectCard.Actor;
            }
            return actor;
        }

        private static bool ContainsTarget(long[] targets, long tgt)
        {
            if (targets == null) return false;
            for (int i = 0; i < targets.Length; i++) if (targets[i] == tgt) return true;
            return false;
        }

        internal void RecordBuffChange(long actor, long tgt, int op, long uniqueId, int buffId, int causeS, long causeId, int srcS, int srcId, Func<long, bool> isLivePlayer)
        {
            if (!IsCoop || buffId <= 0) return;
            if (op == 2)
            {
                if (buffId == 1230201) _baizeGiver.Remove(tgt);
                if (_monsterDebuffs.TryGetValue(tgt, out var md)) md.Remove(buffId);
                return;
            }
            long giver = ResolveCaster(actor, tgt, causeS, causeId, srcS, srcId, isLivePlayer);
            if ((op == 1 || op == 3) && uniqueId != 0 && isLivePlayer(giver)) _buffOwner[uniqueId] = giver;
            if (op != 1 || !isLivePlayer(giver)) return;

            if (isLivePlayer(tgt) && giver != tgt && AllyBuffs.TryGetValue(buffId, out var spec))
            {
                string dk = giver + ":" + tgt + ":" + buffId;
                if (_recentBuffDedup.TryGetValue(dk, out int prev) && _seq - prev <= 2) return;
                _recentBuffDedup[dk] = _seq;
                if (buffId == 1230201)
                {
                    _baizeGiver[tgt] = giver;
                    return;
                }
                var r = Row(giver);
                double pts = 0;
                if (spec.EquivAtk > 0) { r.EquivAtk += spec.EquivAtk; pts += spec.EquivAtk * WEquivAtk; }
                if (spec.DefPts > 0) { r.ShieldControl++; pts += spec.DefPts * WDefPt; }
                if (spec.MovePts > 0) { r.MovePoints += (int)spec.MovePts; pts += spec.MovePts * WMovePt; }
                if (spec.ShieldPts > 0) { r.ShieldControl++; pts += spec.ShieldPts; }
                if (spec.IsHaste) { r.HasteCount++; pts += WHaste; }
                r.Points += pts;
            }
            else if (!isLivePlayer(tgt) && MonsterDebuffs.TryGetValue(buffId, out var mspec))
            {
                if (!_monsterDebuffs.TryGetValue(tgt, out var md))
                {
                    md = new Dictionary<int, long>();
                    _monsterDebuffs[tgt] = md;
                }
                md[buffId] = giver;
                var r = Row(giver);
                if (mspec.CtrlPts > 0) { r.ShieldControl++; r.Points += mspec.CtrlPts; }
                else if (mspec.VulnDmg > 0 || mspec.DefShred > 0) r.Points += WDebuffApply;
            }
        }

        internal void RecordAtkDefDelta(long actor, long tgt, int causeS, long causeId, bool isAtk, int currVal, Func<long, bool> isLivePlayer)
        {
            var map = isAtk ? _lastAtk : _lastDef;
            int prev = map.TryGetValue(tgt, out int pv) ? pv : currVal;
            map[tgt] = currVal;
            if (!IsCoop || causeS != 1 || causeId != 30302 || currVal <= prev) return;
            long giver = ResolveCaster(actor, tgt, causeS, causeId, 1, 30302, isLivePlayer);
            if (!isLivePlayer(giver) || !isLivePlayer(tgt) || giver == tgt) return;
            int delta = currVal - prev;
            var r = Row(giver);
            if (isAtk)
            {
                r.EquivAtk += delta;
                r.Points += delta * WEquivAtk;
            }
            else
            {
                r.ShieldControl += delta;
                r.Points += delta * WDefPt;
            }
        }

        internal void RecordCardHandSize(long actor, long tgt, int newCount, int causeS, long causeId, int targetHeroId, Func<long, bool> isLivePlayer)
        {
            int prev = _handCounts.TryGetValue(tgt, out int pv) ? pv : newCount;
            _handCounts[tgt] = newCount;
            int delta = newCount - prev;
            if (!IsCoop || delta <= 0 || !isLivePlayer(tgt)) return;
            long giver = 0;
            if (isLivePlayer(actor) && actor != tgt)
            {
                giver = actor;
                if (_cast.Actor == actor) _cast = default;
            }
            else if (causeS == 0 && causeId == 0)
            {
                if (_selectCard.Actor != 0 && _seq - _selectCard.Seq <= 12 && isLivePlayer(_selectCard.Actor) && _selectCard.Actor != tgt && (_selectCard.Target == 0 || _selectCard.Target == tgt))
                {
                    giver = _selectCard.Actor;
                    _selectCard = default;
                }
                else if (_cast.Actor != 0 && _seq - _cast.Seq <= 12 && isLivePlayer(_cast.Actor) && _cast.Actor != tgt &&
                    CardGrantSkills.Contains(_cast.SkillId) &&
                    (_cast.Targets.Length == 0 || ContainsTarget(_cast.Targets, tgt)))
                {
                    giver = _cast.Actor;
                    _cast = default;
                }
            }
            if (!isLivePlayer(giver) || giver == tgt) return;
            int count = Math.Min(delta, 5);
            if (!_recentCardGrants.TryGetValue(tgt, out var q))
            {
                q = new Queue<CardGrantEntry>();
                _recentCardGrants[tgt] = q;
            }
            for (int i = 0; i < count; i++) q.Enqueue(new CardGrantEntry { Seq = _seq, Giver = giver });
            while (q.Count > 16) q.Dequeue();

            var r = Row(giver);
            r.CardsGiven += count;
            r.Points += count * WCardGift;
            if (targetHeroId == 108 || targetHeroId == 122) r.Points += count * 0.4;
        }

        internal void RecordCureChange(long actor, long tgt, int delta, int causeS, long causeId, int targetKnifeCount, Func<long, bool> isLivePlayer)
        {
            if (!IsCoop || delta <= 0 || !isLivePlayer(tgt)) return;
            long giver;
            int srcChip = causeS == 17 ? (int)causeId : 0;
            if (causeS == 17 && causeId == ChipAPotion)
            {
                if (!_recentCardGrants.TryGetValue(tgt, out var q)) return;
                while (q.Count > 0 && _seq - q.Peek().Seq > 12) q.Dequeue();
                if (q.Count == 0) return;
                giver = q.Dequeue().Giver;
            }
            else
            {
                giver = ResolveCaster(actor, tgt, causeS, causeId, 0, 0, isLivePlayer);
            }
            if (!isLivePlayer(giver) || giver == tgt) return;

            var r = Row(giver);
            r.CureStacks += delta;
            if (srcChip == ChipBadge) r.BadgeCureStacks += delta;
            else if (srcChip == ChipAPotion) r.APotionTriggers += delta;

            if (targetKnifeCount > 0)
            {
                double eq = delta * targetKnifeCount;
                r.EquivAtk += eq;
                r.Points += eq * WEquivAtk;
            }
            else
            {
                r.Points += delta * WPlainCure;
            }
        }

        internal void RecordStarlight(long actor, long tgt, int delta, int causeS, long causeId, Func<long, bool> isLivePlayer)
        {
            if (!IsCoop || delta <= 0 || !isLivePlayer(tgt)) return;
            long giver = ResolveCaster(actor, tgt, causeS, causeId, 0, 0, isLivePlayer);
            if (!isLivePlayer(giver) || giver == tgt) return;
            var r = Row(giver);
            r.StarlightGiven += delta;
            r.Points += delta * WStarlight;
        }

        internal void RecordCounterGiven(long actor, long tgt, int delta, int causeS, long causeId, Func<long, bool> isLivePlayer)
        {
            if (!IsCoop || delta <= 0 || !isLivePlayer(tgt)) return;
            long giver = ResolveCaster(actor, tgt, causeS, causeId, 0, 0, isLivePlayer);
            if (!isLivePlayer(giver) || giver == tgt) return;
            var r = Row(giver);
            r.ShieldControl += delta;
            r.Points += delta * WCounterStack;
        }

        internal void RecordModifyCleanse(long actor, long tgt, int delta, int causeS, long causeId, Func<long, bool> isLivePlayer)
        {
            if (!IsCoop || delta >= 0 || !isLivePlayer(tgt)) return;
            long giver = ResolveCaster(actor, tgt, causeS, causeId, 0, 0, isLivePlayer);
            if (!isLivePlayer(giver) || giver == tgt) return;
            var r = Row(giver);
            r.ShieldControl++;
            r.Points += WCleanse;
        }

        internal void RecordMindGiven(long actor, long tgt, int delta, int causeS, long causeId, Func<long, bool> isLivePlayer)
        {
            if (!IsCoop || delta <= 0 || causeS != 2 || causeId != 21024 || !isLivePlayer(tgt)) return;
            long giver = ResolveCaster(actor, tgt, causeS, causeId, 2, 21024, isLivePlayer);
            if (!isLivePlayer(giver) || giver == tgt) return;
            var r = Row(giver);
            r.ShieldControl += delta;
            r.Points += delta * WMind;
        }

        internal void RecordExtraEcoGold(long actor, long tgt, int delta, int causeS, long causeId, Func<long, bool> isLivePlayer)
        {
            if (!IsCoop || delta <= 0 || !isLivePlayer(tgt)) return;
            if (!((causeS == 17 && causeId == ChipAtm) || (causeS == 1 && causeId == 30103))) return;
            long giver = ResolveCaster(actor, tgt, causeS, causeId, 0, 0, isLivePlayer);
            if (!isLivePlayer(giver) || giver == tgt) return;
            var r = Row(giver);
            r.EconomyBonus += delta;
            r.Points += delta * WEcoCoin;
        }

        internal void RecordRoundBankAura(int round, IEnumerable<long> livePlayers, Func<long, int> bankChipCount)
        {
            if (!IsCoop || round <= 1 || !_bankRoundsSeen.Add(round)) return;
            var list = new List<long>(livePlayers);
            int teammates = Math.Max(0, list.Count - 1);
            if (teammates <= 0) return;
            for (int i = 0; i < list.Count; i++)
            {
                int cnt = bankChipCount(list[i]);
                if (cnt > 0)
                {
                    int coins = 3 * teammates * cnt;
                    var r = Row(list[i]);
                    r.EconomyBonus += coins;
                    r.Points += coins * WEcoCoin;
                }
            }
        }

        internal void RecordMonsterMark(long actor, long monsterId, int delta, int causeS, long causeId, Func<long, bool> isLivePlayer)
        {
            if (!IsCoop || isLivePlayer(monsterId)) return;
            if (!_monsterMarks.TryGetValue(monsterId, out var q))
            {
                q = new Queue<long>();
                _monsterMarks[monsterId] = q;
            }
            if (delta > 0)
            {
                long giver = ResolveCaster(actor, monsterId, causeS, causeId, 0, 0, isLivePlayer);
                if (isLivePlayer(giver))
                {
                    for (int i = 0; i < delta; i++) q.Enqueue(giver);
                }
            }
            else if (delta < 0)
            {
                int rem = Math.Min(-delta, q.Count);
                for (int i = 0; i < rem; i++) q.Dequeue();
            }
        }

        internal void RecordHpEvent(
            long actor,
            long tgt,
            int oriHp,
            int currHp,
            int maxHp,
            int changeHp,
            int damageType,
            long killer,
            int causeS,
            long causeId,
            int targetKnifeFlatAtk,
            bool attackerHasEagleScope,
            Func<long, bool> isLivePlayer)
        {
            if (!IsCoop) return;
            if (isLivePlayer(tgt) && changeHp > 0)
            {
                long giver = ResolveCaster(actor, tgt, causeS, causeId, 0, 0, isLivePlayer);
                if (causeS == 17 && causeId == ChipSeaCharm && _recentCardGrants.TryGetValue(tgt, out var q))
                {
                    while (q.Count > 0 && _seq - q.Peek().Seq > 12) q.Dequeue();
                    if (q.Count > 0) giver = q.Peek().Giver;
                }
                bool allyHeal = isLivePlayer(giver) && giver != tgt;
                if (allyHeal && maxHp > 0 && oriHp < maxHp && currHp >= maxHp && targetKnifeFlatAtk > 0)
                {
                    var r = Row(giver);
                    r.EquivAtk += targetKnifeFlatAtk;
                    r.Points += targetKnifeFlatAtk * WEquivAtk;
                }
                int overflow = maxHp > 0 ? Math.Max(0, (oriHp + changeHp) - maxHp) : 0;
                if (overflow > 0 && _baizeGiver.TryGetValue(tgt, out long bGiver) && isLivePlayer(bGiver) && bGiver != tgt)
                {
                    if (allyHeal && bGiver != giver)
                    {
                        double half = overflow * 0.5;
                        var rg = Row(giver); rg.EquivAtk += half; rg.Points += half * WEquivAtk;
                        var rb = Row(bGiver); rb.EquivAtk += half; rb.Points += half * WEquivAtk;
                    }
                    else
                    {
                        var rb = Row(bGiver); rb.EquivAtk += overflow; rb.Points += overflow * WEquivAtk;
                    }
                }
            }
            else if (!isLivePlayer(tgt) && changeHp < 0)
            {
                long attacker = killer != 0 ? killer : actor;
                bool isBattle = damageType == 7;
                if (isLivePlayer(attacker))
                {
                    if (_monsterMarks.TryGetValue(tgt, out var mq) && mq.Count > 0)
                    {
                        var byGiver = new Dictionary<long, int>();
                        foreach (long gp in mq)
                        {
                            if (isLivePlayer(gp) && gp != attacker)
                            {
                                byGiver[gp] = byGiver.TryGetValue(gp, out int c) ? c + 1 : 1;
                            }
                        }
                        foreach (var kv in byGiver)
                        {
                            var r = Row(kv.Key);
                            r.TeamDebuffHits++;
                            if (isBattle && attackerHasEagleScope)
                            {
                                double eq = Math.Min(kv.Value, 4) * 2.0;
                                r.EquivAtk += eq;
                                r.Points += eq * WEquivAtk;
                            }
                            else
                            {
                                r.EquivAtk += 1.0;
                                r.Points += WMarkAmpBase;
                            }
                        }
                    }
                    if (_monsterDebuffs.TryGetValue(tgt, out var md) && md.Count > 0)
                    {
                        foreach (var kv in md)
                        {
                            long gp = kv.Value;
                            if (!isLivePlayer(gp) || gp == attacker) continue;
                            if (!MonsterDebuffs.TryGetValue(kv.Key, out var ms)) continue;
                            double amp = ms.VulnDmg + (isBattle ? ms.DefShred : 0);
                            if (amp > 0)
                            {
                                var r = Row(gp);
                                r.TeamDebuffHits++;
                                r.EquivAtk += amp;
                                r.Points += amp * WDebuffHitUnit;
                            }
                        }
                    }
                }
                if (currHp <= 0)
                {
                    _monsterMarks.Remove(tgt);
                    _monsterDebuffs.Remove(tgt);
                }
            }
        }
    }
}
