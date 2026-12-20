namespace XingShuRuntime.Targeting
{
    // Turn IDs can briefly be zero during animation. Keep the observed attack
    // until a real next turn or next round, rather than selecting another tile.
    // Also records the exact tile where the attack happened so we can distinguish
    // ON-FORK post-battle resume (100% Red>Yellow>Green) from BEFORE-FORK battle (98.6% keeps chasing).
    internal sealed class MonsterAttackWindow
    {
        private int _round = -1;
        private long _turn, _attacker;
        private int _attackNode = -1;

        internal void ObserveTurn(int round, long turn)
        {
            if (round != _round) { Clear(); _round = round; }
            if (turn != 0 && turn != _turn) { _turn = turn; _attacker = 0; _attackNode = -1; }
        }

        internal void ObserveAttack(long monster)
        {
            ObserveAttack(monster, -1);
        }

        internal void ObserveAttack(long monster, int nodeId)
        {
            if (monster != 0 && monster == _turn)
            {
                _attacker = monster;
                if (nodeId >= 0) _attackNode = nodeId;
            }
        }

        internal bool HasAttacked(long monster, int round)
        {
            return round == _round && monster != 0 && monster == _attacker;
        }

        internal bool AttackedOnNode(long monster, int round, int nodeId)
        {
            return HasAttacked(monster, round) && nodeId >= 0 && _attackNode == nodeId;
        }

        internal void Clear()
        {
            _round = -1;
            _turn = _attacker = 0;
            _attackNode = -1;
        }
    }
}
