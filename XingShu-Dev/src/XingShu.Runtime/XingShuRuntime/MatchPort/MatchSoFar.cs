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
			long kills = counted.KillCount;
			if (cooperative)
			{
				// There it stays at zero. The settlement adds up the kinds of monsters.
				long monsters = 0;
				foreach (int number in counted.KillMonsters.Values) monsters += number;
				kills = Math.Max(kills, monsters);
			}
			anything |= kills != 0 || counted.TotalDie != 0 || counted.TotalDamage != 0 || counted.TotalInjured != 0 ||
				counted.TreatmentScore != 0 || counted.TransferGold != 0 || counted.MovePoint != 0;
			all[player.Id] = new MatchLedger.SoFar
			{
				Kills = kills, KillsAtLeast = !cooperative, Deaths = counted.TotalDie, Damage = counted.TotalDamage, Taken = counted.TotalInjured,
				Healing = counted.TreatmentScore, Coins = (long)counted.Gold + counted.InitGoldCount, Transferred = counted.TransferGold,
				Movement = counted.MovePoint
			};
		}
		// After the first round somebody has at least moved. The fields are there, but nobody has filled them in.
		if (!anything && room.Round > 1) all.Clear();
		return all;
	}
}
