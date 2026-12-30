using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace XingShuRuntime.MatchPort;

internal sealed class MatchLedger
{
	internal sealed class Row
	{
		internal long Id;

		internal long Kills;

		internal long Damage;

		internal long Deaths, Taken, Healing, Coins, Turns, Gold;
		internal string Character;
		internal string HeadUrl;
		internal int HeroId;
		internal bool MetricsReady, HealingKnown = true, HealingFromServer, Settled;

		internal long Movement;

		internal long Transferred;

		internal int Slot;

		internal string Name;

		internal bool HpReady;

		internal bool MovementReady;

		internal bool TransferReady;

		internal bool KillsKnown = true;

		internal bool DamageKnown = true;

		internal long ActualDamage;

		internal bool ActualDamageReady;

		internal bool ActualDamageKnown = true;

		internal bool MovementKnown = true;

		internal bool TransferKnown = true;

		internal double SupportPoints;

		internal double SupportEquivAtk;

		internal string SupportSummary;

		// What came before is in it, except for the actual damage.
		internal bool CaughtUp, KillsAtLeast;

		// Steps that the tracker has not seen, and those it has.
		internal long MovementBefore, MovementSeen;
	}

	// What the server has counted for somebody since the match began.
	internal struct SoFar
	{
		internal long Kills, Deaths, Damage, Taken, Healing, Coins, Transferred, Movement;

		// Nobody has checked yet whether it is all of them.
		internal bool KillsAtLeast;

		internal bool Valid => Kills >= 0 && Deaths >= 0 && Damage >= 0 && Taken >= 0 && Healing >= 0 && Coins >= 0 && Transferred >= 0 && Movement >= 0;

		// Something has happened that is not in the row. The coins are no sign of it: some are there from the start.
		internal bool Ahead(Row row) => Kills > row.Kills || Deaths > row.Deaths || Damage > row.Damage || Taken > row.Taken ||
			Healing > row.Healing || Transferred > row.Transferred || Movement > row.Movement;

		internal bool Behind(Row row) => (!KillsAtLeast && Kills < row.Kills) || Deaths < row.Deaths || Damage < row.Damage || Taken < row.Taken ||
			Healing < row.Healing || Coins < row.Coins || Transferred < row.Transferred || Movement < row.Movement;
	}

	private sealed class Identity : IEqualityComparer<object>
	{
		public new bool Equals(object a, object b)
		{
			return a == b;
		}

		public int GetHashCode(object value)
		{
			return RuntimeHelpers.GetHashCode(value);
		}
	}

	internal readonly Dictionary<long, Row> Rows = new Dictionary<long, Row>();

	internal readonly HashSet<string> Issues = new HashSet<string>();

	private readonly HashSet<object> _hpSeen = new HashSet<object>(new Identity());

	private readonly Queue<object> _hpOrder = new Queue<object>();

	private readonly HashSet<string> _transfers = new HashSet<string>();

	internal string Key { get; private set; }

	// The match was already under way, so what has been added up here is too little.
	internal bool Late;

	private int _round;

	internal void Clear(string key)
	{
		Key = key;
		Late = false;
		_round = 0;
		Rows.Clear();
		Issues.Clear();
		_hpSeen.Clear();
		_hpOrder.Clear();
		_transfers.Clear();
	}

	// Whoever goes ahead in a replay, or was away for a while, has not seen what lies between.
	// Returns false for somebody who has gone back: what has been added up is not true any more.
	internal bool Follow(int round, bool replay)
	{
		if (_round > 0 && round > _round + 1)
		{
			Late = true;
			foreach (Row row in Rows.Values) row.CaughtUp = false;
		}
		bool back = replay && round < _round;
		_round = round;
		return !back;
	}

	// Less has happened there than has been added up here: somebody has gone back in a replay.
	internal bool Beyond(Dictionary<long, SoFar> everybody)
	{
		foreach (var one in everybody)
			if (one.Value.Valid && Rows.TryGetValue(one.Key, out Row row) && one.Value.Behind(row)) return true;
		return false;
	}

	// Goes on from what the server has counted. everybody: as it was when nothing after it had been added up yet.
	// fresh: nothing has been added up at all. Returns for how many of those who take part it was there.
	internal int CatchUp(string key, Dictionary<long, SoFar> everybody, HashSet<long> live, bool fresh)
	{
		if (Key == null || key != Key) return 0;
		int found = 0;
		bool ahead = false;
		foreach (long id in live)
		{
			if (!Rows.TryGetValue(id, out Row row) || row.Settled) continue;
			if (!everybody.TryGetValue(id, out SoFar so) || !so.Valid)
			{
				row.CaughtUp = false;
				continue;
			}
			found++;
			ahead |= so.Ahead(row);
			// Nothing that has been seen here goes away again because the server has left it out.
			row.Kills = Math.Max(row.Kills, so.Kills);
			row.Deaths = Math.Max(row.Deaths, so.Deaths);
			row.Damage = Math.Max(row.Damage, so.Damage);
			row.Taken = Math.Max(row.Taken, so.Taken);
			row.Healing = Math.Max(row.Healing, so.Healing);
			row.Coins = Math.Max(row.Coins, so.Coins);
			row.Transferred = Math.Max(row.Transferred, so.Transferred);
			row.Movement = Math.Max(row.Movement, so.Movement);
			row.MovementBefore = row.Movement - row.MovementSeen;
			row.KillsKnown = row.DamageKnown = row.HealingKnown = row.TransferKnown = row.MovementKnown = true;
			row.KillsAtLeast = so.KillsAtLeast;
			row.CaughtUp = true;
		}
		// Somebody can also come back to the very beginning.
		if (fresh && found > 0 && found == live.Count) Late = ahead;
		else Late |= ahead;
		return found;
	}

	internal void Issue(string text)
	{
		if (Issues.Count < 32)
		{
			Issues.Add(text);
		}
	}

	internal void Register(long id, int slot, string name)
	{
		if (slot < 0 || slot > 3)
		{
			Issue("席位异常");
			return;
		}
		if (!Rows.TryGetValue(id, out var value))
		{
			if (Rows.Count >= 16)
			{
				Issue("身份数量超限");
				return;
			}
			value = new Row
			{
				Id = id
			};
			Rows[id] = value;
		}
		value.Slot = slot;
		value.Name = name;
	}

	internal void Hp(string key, object token, long victim, long killer, int actualDelta, int oldHp, int? currentHp)
	{
		if (Key == null || key != Key || token == null || _hpSeen.Contains(token))
		{
			return;
		}
		Row frozen;
		if ((Rows.TryGetValue(victim, out frozen) && frozen.Settled) ||
			(Rows.TryGetValue(killer, out frozen) && frozen.Settled)) return;
		_hpSeen.Add(token);
		_hpOrder.Enqueue(token);
		if (_hpOrder.Count > 128)
		{
			_hpSeen.Remove(_hpOrder.Dequeue());
		}
		Row target;
		if (Rows.TryGetValue(victim, out target))
		{
			if (actualDelta < 0) target.Taken += -(long)actualDelta;
			if (oldHp > 0 && currentHp == 0) target.Deaths++;
		}
		if (actualDelta > 0)
		{
			// The protocol can report a positive effect even at full HP. Count only
			// the observed recovery, never a card description or an unclamped delta.
			long recovered = currentHp.HasValue && oldHp >= 0
				? Math.Min((long)actualDelta, Math.Max(0L, (long)currentHp.Value - oldHp)) : 0;
			if (currentHp.HasValue && recovered == 0) return;
			Row healer;
			// Killer is not a reliable healer for every regeneration/terrain event.
			// Once the official total is available, keep that snapshot until the next
			// reply instead of adding delayed animation events on top of it.
			if (Rows.TryGetValue(killer, out healer))
			{
				if (!healer.HealingFromServer)
				{
					if (currentHp.HasValue) healer.Healing += recovered;
					else healer.HealingKnown = false;
				}
			}
			else
			{
				foreach (var row in Rows.Values) if (!row.HealingFromServer) row.HealingKnown = false;
				Issue("部分回血来源未确认：治疗显示已确认下限，评分为估算，结算后校准");
			}
			return;
		}
		if (actualDelta == 0 || killer == victim || !Rows.TryGetValue(killer, out var value))
		{
			return;
		}
		checked
		{
			try
			{
				value.Damage -= actualDelta;
			}
			catch (OverflowException)
			{
				value.DamageKnown = false;
				Issue("伤害溢出");
			}
			if (actualDelta < 0)
			{
				if (!currentHp.HasValue || oldHp < 0)
				{
					value.ActualDamageKnown = false;
				}
				else
				{
					long actualHit = Math.Min(-(long)actualDelta, Math.Max(0L, (long)oldHp - currentHp.Value));
					try
					{
						value.ActualDamage += actualHit;
					}
					catch (OverflowException)
					{
						value.ActualDamageKnown = false;
						Issue("实际伤害溢出");
					}
				}
			}
			if (!currentHp.HasValue)
			{
				value.KillsKnown = false;
				Issue("击倒时目标 HP 不可确认");
			}
			else if (oldHp > 0 && currentHp.Value == 0)
			{
				try
				{
					value.Kills++;
				}
				catch (OverflowException)
				{
					value.KillsKnown = false;
					Issue("击倒计数溢出");
				}
			}
		}
	}

	internal void ServerHealing(string key, long id, long healing, bool authoritative = true)
	{
		Row row;
		// PVE uses hero-info for skill cooldowns; its treatment field has not been
		// validated as a live total. In that mode even a successful zero reply is
		// diagnostic only and must not suppress subsequent observed recovery.
		if (!authoritative || Key == null || key != Key || healing < 0 || !Rows.TryGetValue(id, out row) || row.Settled) return;
		row.Healing = healing;
		row.HealingKnown = row.HealingFromServer = true;
	}

	internal void Movement(string key, long id, long total)
	{
		if (Key != null && !(Key != key) && total >= 0 && Rows.TryGetValue(id, out var value) && !value.Settled)
		{
			value.MovementSeen = total;
			total += value.MovementBefore;
			if (total < value.Movement)
			{
				Issue("步数来源回退");
				value.MovementKnown = false;
			}
			else
			{
				value.Movement = total;
				value.MovementReady = true;
			}
		}
	}

	internal void Settlement(long id, long kills, long deaths, long damage, long taken, long healing, long coins, long transferred, long movement)
	{
		Row row;
		if (!Rows.TryGetValue(id, out row)) return;
		bool hadLiveHp = row.HpReady || row.ActualDamageReady;
		row.Kills = kills; row.Deaths = deaths; row.Damage = damage; row.Taken = taken;
		row.Healing = healing; row.Coins = coins; row.Transferred = transferred; row.Movement = movement;
		row.HpReady = row.TransferReady = true;
		row.ActualDamageReady = hadLiveHp;
		row.MovementReady = row.MovementKnown = movement >= 0;
		row.KillsKnown = row.DamageKnown = row.HealingKnown = row.TransferKnown = true;
		row.HealingFromServer = true;
		row.MetricsReady = row.Settled = true;
	}

	internal void Transfer(string key, string uniqueId, long sender, long recipient, long amount)
	{
		if (Key == null || key != Key || string.IsNullOrEmpty(uniqueId) || uniqueId.Length > 160 || amount <= 0 || sender == recipient || !Rows.TryGetValue(sender, out var value) || value.Settled || !Rows.ContainsKey(recipient) || _transfers.Contains(uniqueId))
		{
			return;
		}
		if (_transfers.Count >= 4096)
		{
			value.TransferKnown = false;
			Issue("转账去重容量已满");
			return;
		}
		_transfers.Add(uniqueId);
		value.TransferReady = true;
		checked
		{
			try
			{
				value.Transferred += amount;
			}
			catch (OverflowException)
			{
				value.TransferKnown = false;
				Issue("转账金额溢出");
			}
		}
	}
}
