using System;
using System.Collections.Generic;

namespace XingShuRuntime.MatchPort;

internal struct SkillTransferGoldDelta
{
	internal long PlayerId;
	internal int ChangeGold;
}

internal struct SkillTransferEvent
{
	internal long Sender;
	internal long Recipient;
	internal long Amount;
}

/// <summary>
/// Pure helper that extracts cooperative PVE skill coin transfers (e.g. 远野汉娜
/// 「幻想千金」30512 passing an ally while 「飘浮魔法」3050101 is active) from an
/// UpdateHeroAttrS2C gold-effect payload.
///
/// Protocol invariant verified against real official PVE replays:
/// - Cause.S == Skill (1), Message.PlayerId == skill caster (sender)
/// - Sender has a negative gold delta (net &lt;= 0; for Hannah, +1 pass bonus - 3 transfer = -2)
/// - Recipient ally has a positive gold delta (+3), which is the exact amount counted by
///   official settlement GameFinishS2C.newAchieve[sender].pveTransferGold.
///
/// Rejects non-PVE matches, non-skill causes, steal skills (where actor gains gold),
/// team bonus grants (no actor outflow), and monster/non-human actors or targets.
/// </summary>
internal static class SkillTransferMatcher
{
	internal static List<SkillTransferEvent> Extract(
		bool isPve,
		bool isSkillCause,
		long actorPlayerId,
		IReadOnlyList<SkillTransferGoldDelta> goldEffects,
		Func<long, bool> isLiveHuman)
	{
		var results = new List<SkillTransferEvent>();
		if (!isPve || !isSkillCause || actorPlayerId <= 0 ||
			goldEffects == null || goldEffects.Count < 2 ||
			isLiveHuman == null || !isLiveHuman(actorPlayerId))
		{
			return results;
		}

		var netByPlayer = new Dictionary<long, long>();
		var order = new List<long>();
		bool actorHasNegative = false;

		for (int i = 0; i < goldEffects.Count; i++)
		{
			var item = goldEffects[i];
			if (item.PlayerId <= 0 || item.ChangeGold == 0)
			{
				continue;
			}
			if (item.PlayerId == actorPlayerId && item.ChangeGold < 0)
			{
				actorHasNegative = true;
			}
			if (netByPlayer.TryGetValue(item.PlayerId, out long current))
			{
				netByPlayer[item.PlayerId] = current + item.ChangeGold;
			}
			else
			{
				netByPlayer[item.PlayerId] = item.ChangeGold;
				order.Add(item.PlayerId);
			}
		}

		if (!actorHasNegative || !netByPlayer.TryGetValue(actorPlayerId, out long actorNet) || actorNet > 0)
		{
			return results;
		}

		for (int i = 0; i < order.Count; i++)
		{
			long recipientId = order[i];
			if (recipientId == actorPlayerId || !isLiveHuman(recipientId))
			{
				continue;
			}
			long amount = netByPlayer[recipientId];
			if (amount > 0)
			{
				results.Add(new SkillTransferEvent
				{
					Sender = actorPlayerId,
					Recipient = recipientId,
					Amount = amount
				});
			}
		}

		return results;
	}
}
