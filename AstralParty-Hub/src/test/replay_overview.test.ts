import assert from 'node:assert/strict';
import {
  bossContribution, bossFinisher, contributionStats, economyNet, economyTotals, missionProgress, opportunityText, opportunityStatus, recordedOpportunities, replayOverview, trendReading,
} from '../pages/player/replay/replayOverview.ts';
import { trendCounter, trendGains } from '../pages/player/replay/replayCounters.ts';
import type { ReplayAnalysisReport, ReplayMissionItem, ReplayPlayerReport, ReplayRoundTrendItem } from '../shared/webCloudClient.ts';

const party = [
  { realDamage: 50, taskMonsterDamage: 31, treatmentScore: 0, netEconomy: -15, starSpend: 10 },
  { realDamage: 8, taskMonsterDamage: 2, treatmentScore: 12, netEconomy: 5, starSpend: 20 },
];
const text = (modeId: number, players = party) => Object.values(replayOverview(modeId, players)).join(' ');

for (const modeId of [4, 9, 12]) {
  const overview = replayOverview(modeId, party);
  assert.equal(overview.cooperative, true);
  assert.equal(overview.heading, '队伍贡献');
  assert.equal(overview.summary, '全队有效伤害 58 · 任务怪伤害 33 · 结算治疗总量 12');
  assert.equal(overview.economy, '团队净经济 -10 · 升星花费 30');
  assert.equal(overview.transfers, '队内转账');
  assert.doesNotMatch(text(modeId), /MVP|名次|排名|夺冠|意愿/);
  assert.deepEqual(replayOverview(modeId, [...party].reverse()), overview);
}

// Boss damage has its own denominator, independent of all other damage and the last hit.
const bossTeam = [21, 3, 23, 163].map((bossDamage, i) => ({
  ...party[i % party.length], bossDamage, finalKillBoss: i === 0,
}));
for (const mode of [4, 9, 12]) {
  const { bossTotal, summary } = replayOverview(mode, bossTeam);
  assert.equal(bossTotal, 210);
  assert.match(summary, /BOSS 伤害 210/);
  assert.deepEqual(bossTeam.map(p => bossContribution(p.bossDamage, bossTotal)?.label),
    ['10.0%', '1.4%', '11.0%', '77.6%']);
  assert.equal(replayOverview(mode, bossTeam, false).bossTotal, undefined);
  assert.equal(replayOverview(mode, bossTeam.slice(0, 1)).bossTotal, undefined);
}
for (const mode of [1, 3, 7, 11, 999]) assert.equal(replayOverview(mode, bossTeam).bossTotal, undefined);
const teamTotal = (...values: (number | undefined)[]) =>
  replayOverview(4, values.map(bossDamage => ({ ...party[0], bossDamage }))).bossTotal;
assert.equal(teamTotal(0, 0), undefined);
assert.equal(teamTotal(0, 18), 18);
for (const invalid of [undefined, -1, 1.1, NaN, Infinity, Number.MAX_SAFE_INTEGER]) {
  assert.equal(teamTotal(1, invalid), undefined);
}
assert.equal(bossContribution(21, undefined), undefined);
assert.equal(bossContribution(0, 0), undefined);
assert.deepEqual(bossContribution(0, 18), { percent: 0, label: '0.0%' });
assert.deepEqual(bossContribution(18, 18), { percent: 100, label: '100.0%' });
assert.equal(bossContribution(1, 5000)?.label, '<0.1%');
assert.equal(bossContribution(4999, 5000)?.label, '>99.9%');
assert.equal(bossContribution(3, 2000)?.label, '0.2%');
assert.equal(bossContribution(1999, 2000)?.label, '>99.9%');
assert.equal(bossContribution(2, 3)?.percent, 2 / 3 * 100);

// Their settlement counters do not say who was healed, or what part of the
// outgoing transfers was a shop payment. Missing healing is not a recorded 0.
assert.deepEqual(contributionStats({ totalDamage: 9, treatmentScore: 12, transferOut: 53 }), [
  { label: '输出伤害', value: '9' },
  { label: '结算治疗', value: '12' },
  { label: '转出星币', value: '53' },
]);
assert.deepEqual(contributionStats({ totalDamage: 0, transferOut: 0 } as Parameters<typeof contributionStats>[0])
  .map(s => s.value), ['0', '—', '0']);
const incomplete = replayOverview(4, [party[0], { ...party[1], netEconomy: undefined, treatmentScore: null } as unknown as typeof party[number]]);
assert.equal(incomplete.summary, '全队有效伤害 58 · 任务怪伤害 33 · 结算治疗总量 —');
assert.equal(incomplete.economy, '团队净经济 — · 升星花费 30');
assert.match(replayOverview(4, [party[0], { ...party[1], treatmentScore: -2 }]).summary, /结算治疗总量 —/);

for (const modeId of [1, 3, 7, 11]) {
  const overview = replayOverview(modeId, party);
  assert.equal(overview.cooperative, false);
  assert.equal(overview.economy, '全场净经济 -10 · 升星花费 30');
  assert.match(overview.ledger, /个人经济/);
  assert.match(overview.summary, /击倒数包含怪物/);
  assert.doesNotMatch(text(modeId), /队伍贡献|队内转账|团队|通关|意愿/);
}
assert.equal(replayOverview(11, party).heading, '组队对战表现');
assert.doesNotMatch(text(11), /名次|排名|夺冠/);

// A solo/trial report may still contain extra seats. A truncated co-op
// roster and an unrecognized mode must not imply a team, either.
for (const modeId of [6, 10, 13, 999]) {
  assert.equal(replayOverview(modeId, party).cooperative, false);
  assert.doesNotMatch(text(modeId), /队伍|团队|队内|全队|名次|对战/);
}
assert.equal(replayOverview(999, party).heading, '战斗总览');
assert.equal(replayOverview(4, [party[0]]).cooperative, false);
assert.doesNotMatch(text(4, [party[0]]), /队伍|团队|队内|全队/);

const mission: ReplayMissionItem = {
  id: 1, title: '修复桥梁', isMonsterMission: false, appearedRound: 2, completedRound: 4, progress: 10, total: 10, damageByPlayer: {},
};
assert.deepEqual(missionProgress(mission, 5), { completed: true, percent: 100, status: '第 2 轮出现 · 第 4 轮完成' });
assert.equal(missionProgress({ ...mission, completedRound: null, progress: 0 }, 5).percent, 0);
assert.equal(missionProgress({ ...mission, progress: 2, total: 3 }, 5).percent, null,
  'an explicit completion step and a stale counter must not produce “completed (67%)”');
assert.equal(missionProgress({ ...mission, total: 0 }, 5).percent, null);
for (const completedRound of [null, 1, 6]) {
  assert.deepEqual(missionProgress({ ...mission, completedRound }, 5),
    { completed: false, percent: 100, status: '第 2 轮出现 · 未记录完成轮次' });
}
// Opportunities count player actions, not elapsed rounds.
const chances = Array.from({ length: 23 }, (_, i) => ({ round: 1 + i % 8 }));
assert.equal(opportunityText(23, chances, 9), '23 人次，涉及 8 轮');
assert.equal(opportunityText(2, [{ round: 3 }, { round: 3 }], 9), '2 人次，涉及 1 轮');
assert.equal(opportunityText(24, chances, 9), '24 人次');
assert.equal(opportunityText(23, chances, 7), '23 人次');
assert.equal(opportunityText(0, [], 9), '0 人次');
assert.equal(opportunityText(-1, [], 9), '—');
const opportunities = [
  { pid: 'a', round: 1, paid: true, missedShop: false }, { pid: 'b', round: 1, paid: false, missedShop: true },
  { pid: 'a', round: 2, paid: true, missedShop: true }, { pid: 'a', round: 10, missedShop: true },
  { pid: 'b', round: 0 }, { pid: '', round: 3 },
] as ReplayAnalysisReport['transferSummary']['opportunities'];
const actual = recordedOpportunities({ opportunities, count: 0, totalGold: 0, opportunityCount: 6, missedCount: 3 }, 9);
assert.deepEqual(actual.rows, opportunities.slice(0, 3));
assert.equal(actual.total, '3 人次，涉及 2 轮');
assert.equal(actual.missed, '至少 1 人次');
assert.ok(actual.incomplete);
assert.deepEqual(actual.rows.map(opportunityStatus), ['已代付', '可到店但未去', '到店状态待核实']);

const row = (round: number, totalDamage: number) =>
  ({ round, players: { a: { totalDamage } } } as unknown as ReplayRoundTrendItem);
const actors = [{ id: 'a', totalDamage: 310, finalKillBoss: true }, { id: 'b' }] as ReplayPlayerReport[];
const gains = (rows: ReplayRoundTrendItem[]) => trendGains(rows, actors, 'totalDamage').get('a')!;
assert.equal(trendReading(310, gains([row(7, 173), row(8, 310)]).get(8)), '累计 310 · 本轮 +137');
assert.equal(trendReading(310, gains([row(6, 173), row(8, 310)]).get(8)), '累计 310 · 本轮 —');
assert.equal(trendReading(0, 0), '累计 0 · 本轮 0');
assert.equal(gains([row(0, 5), row(1, 8)]).get(1), 3);
assert.equal(gains([row(1, 3), row(2, 1), row(3, 5)]).size, 0);
assert.equal(gains([row(1, 311)]).size, 0);
assert.equal(gains([row(1, 8)]).get(1), 8);
const counter = (r: ReplayRoundTrendItem) => trendCounter(r, actors[0], 'totalDamage');
const anomalous = [row(1, 10), row(2, -1), row(3, 312)];
assert.deepEqual(anomalous.map(counter), [10, undefined, undefined]);
assert.equal(gains(anomalous).size, 0, 'an overshoot still invalidates all increments');
assert.equal(trendReading(counter(anomalous[1]), undefined), '累计 — · 本轮 —');
assert.equal(counter(row(1, 7.5)), undefined);
assert.equal(counter(row(1, 0)), 0);
assert.equal(trendCounter(row(1, 23), { id: 'a' } as ReplayPlayerReport, 'totalDamage'), 23);

for (const mode of [1, 3, 4, 9, 11]) {
  const partial = replayOverview(mode, party, false);
  assert.match(partial.economy, /已记录成员净经济 -10/);
  assert.doesNotMatch(partial.summary, /全队|总量/);
  assert.match(partial.heading, /已记录成员/);
}
for (const mode of [1, 2, 5, 8]) assert.doesNotMatch(text(mode, [party[0]]), /对战表现|全场|名次/);
const ledger = {
  players: actors,
  roundEconomy: [{ round: 1, players: { a: { monster: 3, chip: 2 }, b: { monster: 5 }, extra: { monster: 999 } } }],
} as unknown as ReplayAnalysisReport;
assert.equal(economyTotals(ledger).monster, '+8');
assert.equal(economyTotals(ledger).chip, '—');
const income = (round: number, monster: number) => ({
  round, label: '', players: { a: { monster, net: monster, transfer: -2, out: 1, chip: 0, other: 0 } },
});
const recorded = [income(1, 8), income(2, 4), income(3, 2)];
const split = economyTotals({ players: [{ ...actors[0], initGold: 42 }],
  roundEconomy: [income(0, 42), income(1, 230)], meta: { rounds: 1 } });
assert.equal(split.opening, '42');
assert.equal(split.net, '+230');
assert.equal(economyTotals(ledger).net, '—');
const ledgerRows = (roundEconomy: ReplayAnalysisReport['roundEconomy'], rounds?: number) =>
  economyTotals({ players: actors.slice(0, 1), roundEconomy, meta: { rounds } });
for (const setup of [income(0, 500), { round: 0, label: '', players: {} }]) {
  const result = ledgerRows([setup, ...recorded, income(4, 47)], 3);
  assert.deepEqual(result.rows, recorded);
  assert.equal(result.coverage, '');
  assert.equal(result.monster, '+14');
  assert.equal(result.transfer, '-6');
}
const skipped = ledgerRows([recorded[0], recorded[2]], 3);
assert.match(skipped.coverage, /已记录.*2\/3/);
assert.equal(skipped.monster, '+10');
for (const rounds of [0, undefined]) {
  const partial = ledgerRows(recorded, rounds);
  assert.equal(partial.monster, '+14');
  assert.match(partial.coverage, /已记录.*3 轮/);
}
assert.equal(ledgerRows([...recorded, income(3, 4)], 3).monster, '—');
assert.equal(ledgerRows([income(1, 8.7)], 1).monster, '—');
assert.equal(ledgerRows([income(1, -3)], 1).monster, '—');
assert.deepEqual([0, -3, 8, 8.7, Number.MAX_SAFE_INTEGER + 1, undefined].map(economyNet),
  [0, -3, 8, undefined, undefined, undefined]);
assert.equal(bossFinisher(ledger), undefined);
assert.equal(bossFinisher({ players: actors }), actors[0]);
assert.equal(bossFinisher({ players: actors.map(p => ({ ...p, finalKillBoss: true })) }), undefined);
console.log('PASS replay overview: competitive results, cooperative contributions, opportunities and per-round deltas');
