namespace XingShuRuntime.Utilities;

// Corrections to one normal defended hit. Keep the public dice distribution and
// player-versus-player logic independent of the PVE event and buff tables.
internal struct MonsterHitRules
{
    internal const int TreasureBarrel = 1059;
    internal const int SwordSpirit = 1041;
    internal const int MandarinDuck = 1047;
    internal const int PairDebuff = 10470101;
    // It dodges with whatever its die shows.
    internal const int AnyPoint = 7;

    private bool _capOne, _immune, _unresolved;
    private long _reduction, _amplification;
    internal int EntryDefense { get; private set; }
    // What whoever attacks it gains with the challenge.
    internal int EntryAttack { get; private set; }
    // Always dodges, with this point. 0: it is taken to defend.
    internal int Dodge { get; private set; }

    internal void OnChallenge(int monster, bool inFight, bool passiveActive, bool attackerTagged)
    {
        if (monster == TreasureBarrel) _capOne = true;
        // STRSkill 103011 and 104011, for every difficulty.
        if (monster == 1030 || monster == 3051) Dodge = AnyPoint;
        if (monster == 1040) Dodge = 4;
        // The live fight already reports the adjusted DEF. Only simulate the
        // passive at entry, and only if present for this difficulty.
        if (inFight || !passiveActive) return;
        if (monster == SwordSpirit) EntryDefense = 3;
        if (monster == MandarinDuck && attackerTagged) EntryDefense = 2;
    }

    // Two for every layer that counts against it: of 心智 for one monster (STRSkill 106512), and
    // for another of what the attacker has more of than the monster itself (STRBuff 10460101).
    // The live fight has them in its ATK already.
    internal void OnLayers(int layers)
    {
        EntryAttack = layers <= 0 ? 0 : (int)System.Math.Min(layers * 2L, 1000);
    }

    internal void Observe(int buffId, int layers)
    {
        switch (buffId)
        {
            // Fixed damage is a presence effect, including zero-progress rows.
            case 20002:
            case 10591101: _capOne = true; break;
            case 20000: _immune = true; break;
            case 10331101: _immune |= layers > 0; break; // 深度改造
            case 20004: if (Dodge == 0) Dodge = AnyPoint; break; // 闪身
            case 6020102: _reduction += 3; break; // 餐点护盾: gone after one hit
            case 10261101: AddLayers(ref _reduction, layers, 2); break; // 逆鳞
            case 10531201: // 灰烬
            case 10551101: AddLayers(ref _reduction, layers, 1); break;
            case 10141101: AddLayers(ref _amplification, layers, 1); break;
        }
    }

    private void AddLayers(ref long total, int layers, int perLayer)
    {
        if (layers < 0) _unresolved = true;
        else total += (long)layers * perLayer;
    }

    internal string Note
    {
        get
        {
            if (_immune) return "当前不会受到伤害";
            if (_capOne) return "单次伤害至多 1 点";
            if (_unresolved) return "效果层数异常";
            string entry = EntryDefense > 0 ? "被挑战时防御 +" + EntryDefense
                : EntryAttack > 0 ? "攻击它时攻击力 +" + EntryAttack : "";
            if (_reduction == 0 && _amplification == 0) return entry;
            string taken = "受到的伤害 " + (_reduction == 0 ? "+" + _amplification
                : "-" + _reduction + (_amplification == 0 ? "" : "，另有 +" + _amplification));
            return entry.Length == 0 ? taken : entry + "，" + taken;
        }
    }

    internal KillProbabilityMath.Result Evaluate(int minAtk, int maxAtk, int minDef, int maxDef, int hp,
        KillProbabilityMath.Distribution attack, KillProbabilityMath.Distribution defense,
        int point, bool estimated, int mark, KillProbabilityMath.Distribution attackDie = null,
        KillProbabilityMath.Distribution defenseDie = null, int more = 0)
    {
        if (_immune || _capOne && hp > 1) return new KillProbabilityMath.Result(0);
        if (_unresolved || (_reduction != 0 && _amplification != 0)) return null;
        if (EntryAttack > 0)
        {
            if (maxAtk > int.MaxValue - EntryAttack) return null;
            minAtk += EntryAttack;
            maxAtk += EntryAttack;
            if (attack != null) attack = new KillProbabilityMath.Distribution(minAtk, attack.Weights);
        }
        long threshold = (long)hp + _reduction - _amplification;
        // Above the damage floor, moving a flat modifier to the HP side is
        // equivalent for every die outcome. Near the floor compare the possible
        // orders (clamp before or after stacks). Do not publish a disputed %.
        if ((_reduction > 0 && hp <= 1L + mark) ||
            (_amplification > 0 && hp > 1L + mark && threshold <= 1L + mark))
            return null;
        if (Dodge != 0) return Dodged(minAtk, maxAtk, threshold - mark, attack, point, estimated, attackDie, more);
        if (threshold <= 0) return new KillProbabilityMath.Result(1);
        if (threshold > int.MaxValue) return null;
        if (EntryDefense > 0)
        {
            if (maxDef > int.MaxValue - EntryDefense) return null;
            minDef += EntryDefense;
            maxDef += EntryDefense;
            if (defense != null) defense = new KillProbabilityMath.Distribution(minDef, defense.Weights);
        }
        return KillProbabilityMath.Evaluate(minAtk, maxAtk, minDef, maxDef, (int)threshold,
            attack, defense, point, estimated, mark, attackDie, defenseDie, more);
    }

    // The least and the most a hit can take. False if that is not certain.
    internal bool TryDamage(int minAtk, int maxAtk, int minDef, int maxDef, int mark, KillProbabilityMath.Distribution attackDie,
        KillProbabilityMath.Distribution defenseDie, int more, out long least, out long most)
    {
        least = most = 0;
        if (_immune) return true;
        if (_unresolved || _reduction != 0 || _amplification != 0) return false;
        long weakest = KillProbabilityMath.Raised(minAtk + EntryAttack + MonsterDice.Least(attackDie), more);
        long strongest = KillProbabilityMath.Raised(maxAtk + EntryAttack + MonsterDice.Most(attackDie), more);
        if (Dodge == 0)
        {
            least = System.Math.Max(1, weakest - maxDef - EntryDefense - MonsterDice.Most(defenseDie)) + mark;
            most = System.Math.Max(1, strongest - minDef - EntryDefense - MonsterDice.Least(defenseDie)) + mark;
        }
        else
        {
            // Nothing, or all of it. With some dice it is only one of the two.
            if (Dodge == AnyPoint ? MonsterDice.Most(attackDie) > 0 : Dodge < 6 && MonsterDice.Most(attackDie) >= Dodge) most = strongest + mark;
            if (Dodge < 6 && MonsterDice.Least(attackDie) >= Dodge) least = weakest + mark;
        }
        if (!_capOne) return true;
        least = System.Math.Min(least, 1);
        most = System.Math.Min(most, 1);
        return true;
    }

    // It takes all of the attack or nothing (STRMessage 10010103): no defense counts, and there
    // is no least damage either. A dodge has to be higher than the die of the attacker, and a
    // six always is enough. Nobody has counted yet whether the die it dodges with is a fair one.
    private KillProbabilityMath.Result Dodged(int minAtk, int maxAtk, long needed,
        KillProbabilityMath.Distribution attack, int point, bool estimated, KillProbabilityMath.Distribution attackDie, int more)
    {
        // What the points and the die have to be together for that.
        if (more > 0 && needed > 0) needed = (needed - 1) * 100 / (100 + more) + 1;
        KillProbabilityMath.Distribution thrown = point != 0 ? KillProbabilityMath.Fixed(point) : attackDie ?? KillProbabilityMath.Uniform(1, 6);
        double sum = 0;
        for (int i = 0; i < thrown.Weights.Length; i++)
        {
            int die = thrown.Min + i;
            double hit = Dodge == AnyPoint ? System.Math.Min(die, 5) / 6d : Dodge < 6 && die >= Dodge ? 1 : 0;
            if (hit > 0) sum += thrown.Weights[i] * hit * AtLeast(needed - die, minAtk, maxAtk, attack);
        }
        return new KillProbabilityMath.Result(KillProbabilityMath.Certain(sum), estimated || attack == null && minAtk != maxAtk);
    }

    // How often the attack is that high. Without a distribution every value counts the same.
    private static double AtLeast(long needed, int min, int max, KillProbabilityMath.Distribution attack)
    {
        if (needed <= min) return 1;
        if (needed > max) return 0;
        if (attack == null) return (max - needed + 1d) / ((long)max - min + 1d);
        double sum = 0;
        for (int i = 0; i < attack.Weights.Length; i++)
            if ((long)attack.Min + i >= needed) sum += attack.Weights[i];
        return sum;
    }
}
