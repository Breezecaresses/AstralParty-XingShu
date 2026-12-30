using System;
using System.Collections.Generic;
using party.model;

namespace XingShuRuntime.MatchPort;

// The server sends the state of the whole room to whoever comes into a match that is under way: to watch it,
// after having lost the connection, or by going to another turn of a replay. With it comes what it has counted
// for everybody since the match began, for the settlement. It never says how much damage was not wasted.
internal static class MatchSoFar
{
	internal static Dictionary<long, MatchLedger.SoFar> Read(Room room, bool cooperative)
	{
		var all = new Dictionary<long, MatchLedger.SoFar>();
		bool anything = false;
		if (room?.Players == null) return all;
		foreach (Player player in room.Players)
		{
			ConditionalInfo counted = player?.Hero?.Cond;
			if (counted == null) continue;
			if (counted.KillCount < 0 || counted.TotalDie < 0 || counted.SelfDie < 0 || counted.Gold < 0 || counted.InitGoldCount < 0) continue;
			long kills = counted.KillCount;
			if (cooperative)
			{
				// There it stays at zero. The settlement adds up the kinds of monsters.
				// Iterate KeyValuePairs via GetEnumerator() rather than .Values (avoids uninstantiated MapField<int,int>.Values on Android IL2CPP).
				long monsters = 0;
				bool badMonster = false;
				if (counted.KillMonsters != null)
				{
					foreach (var entry in counted.KillMonsters)
					{
						if (entry.Value < 0) { badMonster = true; break; }
						monsters += entry.Value;
					}
				}
				if (badMonster) continue;
				kills = Math.Max(kills, monsters);
			}
			long deaths = (long)counted.TotalDie + counted.SelfDie;
			anything |= kills != 0 || deaths != 0 || counted.TotalDamage != 0 || counted.TotalInjured != 0 ||
				counted.TreatmentScore != 0 || counted.TransferGold != 0 || counted.MovePoint != 0;
			all[player.Id] = new MatchLedger.SoFar
			{
				Kills = kills, KillsAtLeast = !cooperative, Deaths = deaths, Damage = counted.TotalDamage, Taken = counted.TotalInjured,
				Healing = counted.TreatmentScore, Coins = (long)counted.Gold + counted.InitGoldCount, Transferred = counted.TransferGold,
				Movement = counted.MovePoint
			};
		}
		// After the first round somebody has at least moved. The fields are there, but nobody has filled them in.
		if (!anything && room.Round > 1) all.Clear();
		return all;
	}
}
