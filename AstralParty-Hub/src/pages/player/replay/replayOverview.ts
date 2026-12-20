import type { ReplayAnalysisReport, ReplayMissionItem, ReplayPlayerReport, ReplayTransferOpportunity } from '../../../shared/webCloudClient.ts';
import { hasCompleteRoster } from '../../../shared/replayEvidence.ts';
import { mergeReplayRounds, validMissionCompletion } from '../../../shared/replayReport.ts';
import { sumKnown } from './replayCharts.ts';
import { bossDamageValue, formatInt, formatSignedInt, isCooperativeReplay, replayMode, teamBossDamage } from './replayShared.ts';

type OverviewPlayer = Pick<ReplayPlayerReport,
  'realDamage' | 'taskMonsterDamage' | 'treatmentScore' | 'netEconomy' | 'starSpend'> & { bossDamage?: number };

/** Settlement totals cover the entire roster, including both sides in team PvP. */
export function replayOverview(modeId: number, players: readonly OverviewPlayer[], complete = true) {
  const mode = replayMode(modeId, players.length);
  const cooperative = isCooperativeReplay(modeId, players.length);
  const total = (field: keyof OverviewPlayer) => {
    const values = players.map(player => player[field]);
    if (values.some(value => value == null || !Number.isSafeInteger(value) || (field !== 'netEconomy' && value < 0))) return '—';
    const sum = sumKnown(values);
    return Number.isSafeInteger(sum) ? formatInt(sum) : '—';
  };
  const scope = !complete ? '已记录成员' : cooperative ? '团队' : mode === 'pvp' ? '全场' : '本局';
  const economy = `${scope}净经济 ${total('netEconomy')} · 升星花费 ${total('starSpend')}`;

  if (!complete) {
    return {
      mode, cooperative, economy,
      heading: '已记录成员贡献',
      summary: '结算名单不完整，仅展示有记录的成员，不统计全场排名。',
      transfers: '转账明细',
      analysis: '本局观察',
      ledger: '已记录成员经济',
    };
  }
  if (cooperative) {
    const bossTotal = teamBossDamage(players);
    const bossSummary = bossTotal ? ' · BOSS 伤害 ' + formatInt(bossTotal) : '';
    return {
      mode, cooperative, economy, bossTotal,
      heading: '队伍贡献',
      summary: `全队有效伤害 ${total('realDamage')} · 任务怪伤害 ${total('taskMonsterDamage')}${bossSummary} · 结算治疗总量 ${total('treatmentScore')}`,
      transfers: '队内转账',
      analysis: '团队协作回顾',
      ledger: '队伍经济与资源分配',
    };
  }
  if (mode === 'pvp') {
    return {
      mode, cooperative, economy,
      heading: modeId === 11 ? '组队对战表现' : '对战表现',
      summary: modeId === 11 ? '按席位展示对战数据，击倒数包含怪物。' : '击倒数包含怪物，名次以对局结算为准。',
      transfers: '转账明细',
      analysis: '对战回顾',
      ledger: '个人经济与推进对比',
    };
  }
  return {
    mode, cooperative, economy,
    heading: mode === 'pve' ? '挑战表现' : '战斗总览',
    summary: '',
    transfers: '转账明细',
    analysis: mode === 'pve' ? '挑战回顾' : '本局观察',
    ledger: '推进与经济汇总',
  };
}

export function damageContribution(damage: number, total?: number) {
  if (!total || !Number.isSafeInteger(total) || bossDamageValue(damage) == null || damage > total) return;
  const percent = damage / total * 100;
  const rounded = (Math.round(damage * 1000 / total) / 10).toFixed(1);
  const label = damage > 0 && rounded === '0.0' ? '<0.1%' :
    damage < total && rounded === '100.0' ? '>99.9%' : rounded + '%';
  return { percent, label };
}

export const bossContribution = damageContribution;

export function formatBossDamage(damage: number, total?: number) {
  const share = bossContribution(damage, total);
  return formatInt(bossDamageValue(damage)) + (share ? '（' + share.label + '）' : '');
}

// Neither the treatment score nor the transfer total identifies a specific
// beneficiary. Keep them separate from the event-level shop payment details.
export function contributionStats(player: Pick<ReplayPlayerReport, 'totalDamage' | 'treatmentScore' | 'transferOut'>) {
  return [
    { label: '输出伤害', value: formatInt(player.totalDamage) },
    { label: '结算治疗', value: formatInt(player.treatmentScore) },
    { label: '转出星币', value: formatInt(player.transferOut) },
  ];
}

// An incomplete counter cannot establish that the party failed, and a full
// counter alone does not establish a completion round.
export function missionProgress(m: ReplayMissionItem, rounds: number) {
  const completed = validMissionCompletion(m, rounds);
  const appeared = Number.isSafeInteger(m.appearedRound) && m.appearedRound > 0 && m.appearedRound <= rounds;
  const status = (appeared ? `第 ${m.appearedRound} 轮出现 · ` : '') +
    (completed ? `第 ${m.completedRound} 轮完成` : '未记录完成轮次');
  const percent = Number.isFinite(m.progress) && m.progress >= 0 && Number.isFinite(m.total) && m.total > 0 &&
      !(completed && m.progress < m.total)
    ? Math.min(100, Math.round(100 * m.progress / m.total)) : null;
  return { status, completed, percent };
}

// The summary counts player opportunities, including several in the same round.
// Only give a round count when all of those records can be accounted for.
export function opportunityText(count: number, events: readonly Pick<ReplayTransferOpportunity, 'round'>[], rounds: number) {
  if (!Number.isSafeInteger(count) || count < 0) return '—';
  const label = formatInt(count) + ' 人次';
  if (!count || events.length !== count ||
      events.some(e => !Number.isSafeInteger(e.round) || e.round < 1 || e.round > rounds)) return label;
  return label + '，涉及 ' + new Set(events.map(e => e.round)).size + ' 轮';
}

export function recordedOpportunities(summary: ReplayAnalysisReport['transferSummary'], rounds: number) {
  const rows = summary.opportunities.filter(o => o.pid.trim() && Number.isSafeInteger(o.round) &&
    o.round > 0 && o.round <= rounds);
  const missed = rows.filter(o => o.missedShop && !o.paid && !o.openedShop);
  const uncertain = rows.some(o => o.missedShop ? o.paid || o.openedShop : o.missedShop == null && !o.paid && !o.openedShop);
  const conflict = (summary.opportunityCount != null && summary.opportunityCount !== rows.length) ||
    (summary.missedCount != null && (summary.missedCount < missed.length || (!uncertain && summary.missedCount !== missed.length)));
  return {
    rows,
    total: opportunityText(rows.length, rows, rounds),
    missed: uncertain ? (missed.length ? '至少 ' + formatInt(missed.length) + ' 人次' : '待核实') :
      opportunityText(missed.length, missed, rounds),
    incomplete: conflict || uncertain || rows.length !== summary.opportunities.length,
  };
}

export function opportunityStatus(o: ReplayTransferOpportunity) {
  if (o.missedShop && (o.paid || o.openedShop)) return '到店状态待核实';
  if (o.paid) return '已代付';
  if (o.missedShop) return '可到店但未去';
  if (o.paid == null) return '未记录代付状态';
  return o.openedShop ? '进店未代付' : '未代付';
}

export function trendReading(cumulative: number | undefined, increment: number | undefined) {
  return '累计 ' + formatInt(cumulative) + ' · 本轮 ' + formatSignedInt(increment);
}

export function economyNet(value?: number) {
  return Number.isSafeInteger(value) ? value : undefined;
}

export function economyTotals(report: Pick<ReplayAnalysisReport, 'players' | 'roundEconomy'> & { meta?: { rounds?: number } }) {
  // Setup is a starting balance, not a round of income. If the match length
  // is unknown, retain all recorded positive rounds and label the scope.
  const reported = report.meta?.rounds;
  const rounds = reported != null && Number.isSafeInteger(reported) && reported > 0 ? reported : undefined;
  const rows = mergeReplayRounds(report.roundEconomy.filter(row =>
    Number.isSafeInteger(row.round) && row.round > 0 && (rounds == null || row.round <= rounds)));
  const coverage = rows.length && rows.length !== rounds
    ? '仅统计已记录的 ' + rows.length + (rounds ? '/' + rounds : '') + ' 轮' : '';
  const entries = rows.flatMap(row => report.players.map(p => row.players[p.id]));
  const starting = sumKnown(report.players.map(p =>
    Number.isSafeInteger(p.initGold) && p.initGold >= 0 ? p.initGold : undefined));
  const total = (key: 'monster' | 'transfer' | 'chip' | 'other' | 'out' | 'net', sign: string) => {
    const value = sumKnown(entries.map(entry => {
      const amount = entry?.[key];
      return Number.isSafeInteger(amount) && (!sign || amount >= 0) ? amount : undefined;
    }));
    if (value == null || !Number.isSafeInteger(value)) return '—';
    return sign ? sign + formatInt(value) : formatSignedInt(value);
  };
  return {
    rows, coverage, opening: Number.isSafeInteger(starting) ? formatInt(starting) : '—', net: total('net', ''),
    monster: total('monster', '+'), transfer: total('transfer', ''), chip: total('chip', '+'),
    other: total('other', '+'), out: total('out', '-'),
  };
}

export function bossFinisher(report: Pick<ReplayAnalysisReport, 'players'>) {
  if (!hasCompleteRoster(report)) return;
  const players = report.players.filter(p => p.finalKillBoss === true);
  return players.length === 1 ? players[0] : undefined;
}
