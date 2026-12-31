namespace XingShuRuntime.Utilities;

// Corrections to one normal hit, on a monster or on a player. The numbers of a fight leave out what
// states do to the damage. In the replays a hit takes at least 1 after the defense, then the states
// take off and add theirs, and what is left can be 0. A limit for one hit comes last.
internal struct MonsterHitRules
{
    internal const int TreasureBarrel = 1059;
    internal const int SwordSpirit = 1041;
    internal const int MandarinDuck = 1047;
    internal const int PairDebuff = 10470101;
    // 赛克斯. Some states only count for his hits.
    internal const int Sykes = 129;
    // It dodges with whatever its die shows.
    internal const int AnyPoint = 7;

    private bool _capOne, _immune, _unresolved;
    private long _reduction, _amplification;
    // What it can still lose before the limit of the two bosses stops it.
    private int _spare;
    internal int EntryDefense { get; private set; }
    // What whoever attacks it gains with the challenge.
    internal int EntryAttack { get; private set; }
    // Always dodges, with this point. 0: it is taken to defend.
    internal int Dodge { get; private set; }
    // For the advice on defending, which weighs the cards on its own.
    internal int Less => (int)System.Math.Min(_reduction, 1000000);
    internal int More => (int)System.Math.Min(_amplification, 1000000);
    internal bool CapOne => _capOne;
    internal bool Immune => _immune;
    // It cannot fall below so many percent for now, or 0.
    internal int LockPercent { get; private set; }
    internal string LockNote => LockPercent > 0 && !_immune ? "锁血，最多降到 " + LockPercent + "%" : "";

    // The two bosses of the academy, until their deputy is there (STRSkill 101813 and 101913). values:
    // that share of the HP in thousandths, the round in which the deputy comes at the latest, and who
    // that is. called: the deputy has been seen. carried: it has the state of that skill, which goes
    // with it. watched: from the first round on, so that nobody can have come and gone before. A boss
    // can be healed above the limit again, so its HP alone prove nothing. Whatever is not certain
    // counts as no limit.
    internal void OnLock(System.Collections.Generic.IReadOnlyList<int> values, int hp, int maxHp, int round, bool called, bool carried, bool watched)
    {
        if (called || !carried && !watched || values == null || values.Count < 3 || values[0] <= 0 || values[0] >= 1000 || maxHp <= 0 || round <= 0 || round >= values[1]) return;
        int floor = (int)((long)maxHp * values[0] / 1000);
        if (floor <= 0 || hp < floor) return;
        LockPercent = values[0] / 10;
        _spare = hp - floor;
    }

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

    // A mark on a player, whatever its number of layers. Monsters have theirs handed in with the odds.
    internal void OnMark() => _amplification += 1;

    // Once for every state that is there: two of a kind count twice. Left out is 1201302 防火墙, which
    // only helps against monsters more than two tiles away.
    internal void Observe(int buffId, int layers, bool bySykes = false)
    {
        switch (buffId)
        {
            // Fixed damage is a presence effect, including zero-progress rows.
            case 20002:
            case 10591101: _capOne = true; break;
            case 20000:
            case 1030201: _immune = true; break; // 遮蔽气息
            case 10331101: _immune |= layers > 0; break; // 深度改造
            case 20004: if (Dodge == 0) Dodge = AnyPoint; break; // 闪身
            case 5007002: // 大铜锣
            case 5007502: // 自适应核心
            case 5008202: _reduction += 1; break; // 磨刀石
            case 4000301: // 好运
            case 8000001: _reduction += 2; break; // 圣剑守护
            case 1071102: // 护盾 of 鼠鼠
            case 6020102: _reduction += 3; break; // 餐点护盾: gone after one hit
            case 3002001: _reduction += 10; break; // 人人平等
            case 1071101: _reduction += 99; break; // 护盾 of 鼠鼠, against monsters
            case 5006001:
            case 10261101: AddLayers(ref _reduction, layers, 2); break; // 逆鳞
            case 1261101: // 湖沼之王
            case 10531201: // 灰烬
            case 10551101: AddLayers(ref _reduction, layers, 1); break;
            case 1101101: // The passive skill of 110 has no text of its own (STRSkill 110110)
            case 1140101: // 宿命回响
            case 1140102: // 虚弱印记
            case 2000801: _amplification += 1; break; // 狂暴
            case 3200501: // The next hit, without a name
            case 4000401: // 霉运
            case 10671302: _amplification += 2; break; // 真凶
            case 10141101: AddLayers(ref _amplification, layers, 1); break;
            case 1291202: if (bySykes) AddLayers(ref _amplification, layers, 1); break; // 渊蚀印记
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
            string states = States, held = LockNote;
            return held.Length == 0 ? states : states.Length == 0 ? held : states + "；" + held;
        }
    }

    private string States
    {
        get
        {
            if (_immune) return "当前不会受到伤害";
            if (_unresolved) return "效果层数异常";
            string head = _capOne ? "单次伤害至多 1 点"
                : EntryDefense > 0 ? "被挑战时防御 +" + EntryDefense
                : EntryAttack > 0 ? "攻击它时攻击力 +" + EntryAttack : "";
            if (_reduction == 0 && _amplification == 0) return head;
            string taken = "受到的伤害 " + (_reduction == 0 ? "+" + _amplification
                : "-" + _reduction + (_amplification == 0 ? "" : "，另有 +" + _amplification));
            return head.Length == 0 ? taken : head + "，" + taken;
        }
    }

    internal KillProbabilityMath.Result Evaluate(int minAtk, int maxAtk, int minDef, int maxDef, int hp,
        KillProbabilityMath.Distribution attack, KillProbabilityMath.Distribution defense,
        int point, bool estimated, int mark, KillProbabilityMath.Distribution attackDie = null,
        KillProbabilityMath.Distribution defenseDie = null, int more = 0)
    {
        if (_immune || LockPercent > 0 || _capOne && hp > 1) return new KillProbabilityMath.Result(0);
        if (_unresolved) return null;
        if (EntryAttack > 0)
        {
            if (maxAtk > int.MaxValue - EntryAttack) return null;
            minAtk += EntryAttack;
            maxAtk += EntryAttack;
            if (attack != null) attack = new KillProbabilityMath.Distribution(minAtk, attack.Weights);
        }
        // They come after the least damage of 1, so that they can count on the side of the HP.
        long threshold = (long)hp + _reduction - _amplification;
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
        if (_unresolved) return false;
        long weakest = KillProbabilityMath.Raised(minAtk + EntryAttack + MonsterDice.Least(attackDie), more);
        long strongest = KillProbabilityMath.Raised(maxAtk + EntryAttack + MonsterDice.Most(attackDie), more);
        if (Dodge == 0)
        {
            least = Taken(System.Math.Max(1, weakest - maxDef - EntryDefense - MonsterDice.Most(defenseDie)) + mark);
            most = Taken(System.Math.Max(1, strongest - minDef - EntryDefense - MonsterDice.Least(defenseDie)) + mark);
        }
        else
        {
            // Nothing, or all of it. With some dice it is only one of the two.
            if (Dodge == AnyPoint ? MonsterDice.Most(attackDie) > 0 : Dodge < 6 && MonsterDice.Most(attackDie) >= Dodge) most = Taken(strongest + mark);
            if (Dodge < 6 && MonsterDice.Least(attackDie) >= Dodge) least = Taken(weakest + mark);
        }
        if (LockPercent > 0)
        {
            least = System.Math.Min(least, _spare);
            most = System.Math.Min(most, _spare);
        }
        return true;
    }

    // What is left of a hit that gets through.
    private long Taken(long hit)
    {
        long left = System.Math.Max(0, hit - _reduction + _amplification);
        return _capOne ? System.Math.Min(left, 1) : left;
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
