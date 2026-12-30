using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XingShuRuntime.MatchPort;

internal static class StatsWidgetPresenter
{
	internal static string Number(long value, bool ready, bool known)
	{
		if (!ready || !known || value < 0)
		{
			return "—";
		}
		if (value < 10000)
		{
			return value.ToString("N0", CultureInfo.InvariantCulture);
		}
		if (value >= 10000000000000000L)
		{
			return value.ToString("0.##E+0", CultureInfo.InvariantCulture);
		}
		decimal num = ((value >= 1000000000000L) ? 1000000000000m : ((value >= 100000000) ? 100000000m : 10000m));
		string text = ((num == 10000m) ? "万" : ((num == 100000000m) ? "亿" : "万亿"));
		return (decimal.Truncate((decimal)value / num * 10m) / 10m).ToString("0.#", CultureInfo.InvariantCulture) + text;
	}

	internal static string Name(string name)
	{
		return XingShuRuntime.Social.ColorNamePolicy.FormatForUnityRichText(name, 7);
	}

	internal static StatsWidgetFrame Build(MatchLedger ledger, HashSet<long> live, bool enabled, DateTime since, string details)
	{
		StatsWidgetFrame statsWidgetFrame = new StatsWidgetFrame
		{
			Enabled = enabled,
			Partial = (ledger.Issues.Count > 0),
			Details = (details ?? "")
		};
		StringBuilder stringBuilder = new StringBuilder();
		var ratingInputs = new MatchRating.Input[4];
		bool settled = false;
		bool estimatedHealing = false, caughtUp = true, somebody = false;
		for (int i = 0; i < 4; i++)
		{
			MatchLedger.Row row = null;
			int num = 0;
			foreach (MatchLedger.Row value in ledger.Rows.Values)
			{
				if (value.Slot == i && live.Contains(value.Id))
				{
					row = value;
					num++;
				}
			}
			if (num != 1)
			{
				row = null;
			}
			statsWidgetFrame.Cells[i, 0] = ((row == null) ? "—" : Name(row.Name));
			statsWidgetFrame.Cells[i, 1] = ((row == null) ? "—" : Number(row.Kills, row.HpReady, row.KillsKnown));
			statsWidgetFrame.Cells[i, 2] = ((row == null) ? "—" : Number(row.Damage, row.HpReady, row.DamageKnown));
			statsWidgetFrame.Cells[i, 3] = ((row == null) ? "—" : Number(row.Movement, row.MovementReady, row.MovementKnown));
			statsWidgetFrame.Cells[i, 4] = ((row == null) ? "—" : Number(row.Transferred, row.TransferReady, row.TransferKnown));
			if (row != null)
			{
				settled |= row.Settled;
				var player = new StatsWidgetFrame.Player { Name = row.Name, Character = row.Character, HeadUrl = row.HeadUrl, HeroId = row.HeroId, Id = row.Id, State = row.Settled ? "已结算" : "实时参考" };
				long[] values = { row.Kills, row.Deaths, row.Damage, row.Taken, row.Healing, row.Coins, row.Transferred, row.Turns, row.Movement, row.ActualDamage };
				bool[] known = { row.KillsKnown, true, row.DamageKnown, true, row.HealingKnown, true, row.TransferKnown, true, row.MovementKnown, row.ActualDamageKnown };
				for (int c = 0; c < values.Length; c++)
				{
					bool ready = c == 8 ? row.MovementReady : (c == 9 ? row.ActualDamageReady : row.MetricsReady);
					player.Metrics[c] = Number(values[c], ready, known[c]);
					if (ready && known[c] && values[c] >= 0) player.Values[c] = values[c];
				}
				if (row.MetricsReady && !row.HealingKnown && !row.Settled)
				{
					player.Metrics[4] = "≥" + Number(row.Healing, true, true);
					player.Values[4] = Math.Max(0L, row.Healing);
					player.Least[4] = true;
					estimatedHealing = true;
					statsWidgetFrame.Partial = true;
				}
				// The server has the rest of it at the end, except for the actual damage.
				caughtUp &= row.CaughtUp;
				somebody |= row.CaughtUp;
				if (ledger.Late) for (int c = 0; c < values.Length; c++)
				{
					// What came before has been added. That is all of it, as far as anybody knows it.
					if (row.CaughtUp && c != 9 && (c != 0 || !row.KillsAtLeast)) continue;
					if (!player.Values[c].HasValue || player.Least[c] || c == 7 || c == 4 && row.HealingFromServer || c != 9 && row.Settled) continue;
					player.Metrics[c] = "≥" + player.Metrics[c];
					player.Least[c] = true;
					statsWidgetFrame.Partial = true;
				}
				statsWidgetFrame.Players[i] = player;
				if (row.MetricsReady && row.KillsKnown && row.DamageKnown && row.TransferKnown && (row.HealingKnown || !row.Settled))
					ratingInputs[i] = new MatchRating.Input
					{
						Kills = row.Kills,
						Deaths = row.Deaths,
						Damage = row.Damage,
						RealDamage = (row.ActualDamageReady && row.ActualDamageKnown && !ledger.Late) ? (double?)row.ActualDamage : null,
						Healing = row.Healing,
						Coins = row.Coins,
						Transfer = row.Transferred,
						BuffPoints = row.SupportPoints > 0 ? (double?)row.SupportPoints : 0d,
					};
				player.SupportPoints = row.SupportPoints;
				player.SupportEquivAtk = row.SupportEquivAtk;
				player.SupportSummary = row.SupportSummary ?? "";
			}
			for (int j = 1; j < 5; j++)
			{
				if (statsWidgetFrame.Cells[i, j] == "—")
				{
					statsWidgetFrame.Partial = true;
				}
			}
			if (row != null)
			{
				stringBuilder.Append("P").Append(i + 1).Append(' ')
					.Append(XingShuRuntime.Social.ColorNamePolicy.StripRichTags(row.Name))
					.Append("\n");
				stringBuilder.Append(Exact(row.Kills, row.HpReady, row.KillsKnown)).Append(" / ").Append(Exact(row.Damage, row.HpReady, row.DamageKnown)).Append("(").Append(Exact(row.ActualDamage, row.ActualDamageReady, row.ActualDamageKnown)).Append(")")
					.Append(" / ")
					.Append(Exact(row.Movement, row.MovementReady, row.MovementKnown))
					.Append(" / ")
					.Append(Exact(row.Transferred, row.TransferReady, row.TransferKnown))
					.Append("\n");
			}
		}
		// Some modes have three players. Neither an empty seat nor somebody whom the settlement
		// leaves out keeps the others from being compared.
		var seats = new List<int>(4);
		for (int i = 0; i < 4; i++) if (statsWidgetFrame.Players[i] != null && (ratingInputs[i] != null || !settled)) seats.Add(i);
		var rated = new MatchRating.Input[seats.Count];
		for (int i = 0; i < rated.Length; i++) rated[i] = ratingInputs[seats[i]];
		var compared = MatchRating.RateDetailed(rated);
		var detailsBySeat = new MatchRating.Detail[4];
		for (int i = 0; i < compared.Length; i++) detailsBySeat[seats[i]] = compared[i];
		bool late = ledger.Late && !settled, estimated = estimatedHealing || late;
		double best = 0;
		foreach (var d in detailsBySeat) if (d != null) best = Math.Max(best, d.Score);
		for (int i = 0; i < detailsBySeat.Length; i++) if (statsWidgetFrame.Players[i] != null && detailsBySeat[i] != null)
		{
			var d = detailsBySeat[i];
			statsWidgetFrame.Players[i].Score = (estimated ? "≈" : "") + d.Score.ToString("0.00", CultureInfo.InvariantCulture);
			statsWidgetFrame.Players[i].Rating = d.Score;
			statsWidgetFrame.Players[i].OffenseScore = d.Offense;
			statsWidgetFrame.Players[i].SupportScore = d.Support;
			statsWidgetFrame.Players[i].BalancedScore = d.Balanced;
			statsWidgetFrame.Players[i].TrackLabel = d.TrackLabel ?? "";
			statsWidgetFrame.Players[i].Estimated = estimated;
			statsWidgetFrame.Players[i].Mvp = !estimated && best > 0 && d.Score == best;
		}
		statsWidgetFrame.Settled = settled;
		statsWidgetFrame.Status = !enabled ? "已关闭" : ledger.Key == null ? "等待对局" : settled ? "服务器结算 · 星枢评分 v3" : "实时参考 · 星枢评分 v3";
		statsWidgetFrame.Footer = !enabled ? "采集已关闭 · 设置中可重新开启" : ledger.Key == null ? "等待有效对局 · 缺失项显示 —" : settled ? "已按服务器结算校准" : since.ToString("HH:mm") + " 起 · 局内观察累计，结算后校准";
		if (estimatedHealing)
		{
			statsWidgetFrame.Footer = "治疗 ≥ 为已确认下限 · 评分 ≈ 为估算 · 结算后校准";
			statsWidgetFrame.Details += "\n治疗仅累计已确认来源的有效生命恢复；来源缺失时显示下限。评分使用这些已确认值估算，不作为官方结算或确定的 MVP。";
		}
		if (late) statsWidgetFrame.Footer = since.ToString("HH:mm") + (somebody && caughtUp
			? " 起观察，此前的数据已补上，实伤除外 · ≥ 为下限，评分 ≈ 为估算 · 结算后校准"
			: somebody ? " 起观察，此前的数据只补上了一部分 · ≥ 为下限，评分 ≈ 为估算 · 结算后校准"
			: " 起观察，未包含此前的数据 · ≥ 为下限，评分 ≈ 为估算 · 结算后校准");
		statsWidgetFrame.Details = statsWidgetFrame.Details + "\n\n精确数值（击倒 / 输出(实伤) / 步数 / 转出）\n" + stringBuilder;
		return statsWidgetFrame;
	}

	private static string Exact(long v, bool ready, bool known)
	{
		if (!(ready && known))
		{
			return "—";
		}
		return v.ToString(CultureInfo.InvariantCulture);
	}
}
