import assert from 'node:assert/strict';
import { hasCompleteRoster, normalizeReplaySeats, replayMissions } from '../shared/replayEvidence.ts';
import { checkReplayReport, checkReplaySummary } from '../shared/replayReport.ts';
import { replayEventTargets } from '../pages/player/replay/replayNavigation.ts';
import { findReplayMoments } from '../pages/player/replay/replayMoments.ts';
import type { ReplayAnalysisReport, ReplayPlayerReport, ReplaySummaryReport } from '../shared/webCloudClient.ts';

const players: ReplayPlayerReport[] = [1, 2, 3, 4].map(slot => ({
  id: 'seat-' + slot, pid: 8000 + slot, slot, label: 'P' + slot, nick: '玩家' + slot,
  heroId: 100 + slot, heroName: '角色' + slot, level: 1, initGold: 0,
  killCount: 0, totalDamage: 0, realDamage: 0, taskMonsterDamage: 0, bossDamage: 0,
  totalDie: 0, totalInjured: 0, treatmentScore: 0, movePoint: 0, totalGold: 0,
  transferOut: 0, transferIn: 0, stolenGold: 0, starSpend: 0, netEconomy: 0,
  conversionRatio: 0, pre6PayCount: 0, pre6OppCount: 0, pre6Willingness: null,
  missedShopRounds: [], finalKillBoss: false, relics: [],
}));
const report: ReplayAnalysisReport = {
  replayId: '0123456789012345', server: 'cn', players,
  meta: {
    mapId: 82016, mapName: '测试地图', difficulty: 0, difficultyName: '',
    modeId: 1, modeName: '标准模式', version: 'test', rounds: 1,
    durationSec: 60, win: true, roomMode: '', startTime: 0, finishTime: 60,
  },
  transfers: [], missions: [], roundTrends: [], roundEconomy: [],
  transferSummary: { count: 0, totalGold: 0, missedCount: 0, opportunityCount: 0, opportunities: [] },
  chipEvents: [], highlights: [], board: { nodes: [], edges: [], shopNodes: [] },
  steps: [10, 20].map(index => ({
    index, round: 1, kind: 'move', actorPid: players[0].id, targetPid: '', title: '移动', detail: '',
    players: players.map(({ id }, node) => ({
      pid: id, node, hp: 8, maxHp: 10, gold: 0, stars: 0, atk: 1, def: 1, cards: [101], relics: [],
    })),
    monsters: [],
  })),
};
const { replayId, server, meta, board, steps } = report;
const summary: ReplaySummaryReport = { replayId, server, meta, players, summaryOnly: true };
const invalid = /回放数据不完整|格式异常/;
const mismatch = /对局与请求不匹配/;

assert.deepEqual(checkReplaySummary(summary, replayId, server), summary);
assert.deepEqual(checkReplayReport(report, replayId, server), report);
assert.deepEqual(checkReplayReport({ ...report, steps: [] }).steps, []);
assert.throws(() => checkReplaySummary({ ...summary, players: [] }), invalid);
assert.throws(() => checkReplaySummary({ ...summary, players: [players[0], players[0]] }), invalid);
assert.throws(() => checkReplaySummary({ ...summary, meta: { ...meta, rounds: -1 } }), invalid);

// Older summaries may have a text UID, no optional counters and only partial round data.
const legacy = {
  id: 'legacy', pid: '12345', label: 'P1', slot: 0, heroId: 101, heroName: '角色', nick: '玩家',
  pre6Willingness: null, level: null, relics: [{ id: 1, name: '筹码', quality: 'gold' }],
};
const sparse = {
  ...report, players: [{ ...legacy, missedShopRounds: [] }],
  steps: [{ ...steps[0], players: [] }],
  roundTrends: [{ round: 1, players: { legacy: { totalDamage: 7 } } }],
  roundEconomy: [{ round: 1, players: {} }],
  missions: [{ title: '旧版任务', completedRound: 1, damageByPlayer: { legacy: null } }],
};
assert.deepEqual(checkReplayReport(sparse as unknown as ReplayAnalysisReport), sparse);

// Duplicate rounds describe snapshots of the same counters. Merge complementary fields,
// retain meaningful zeros and do not count repeated economy rows twice.
const fragmented = {
  ...report, meta: { ...meta, rounds: 2 },
  roundTrends: [
    { round: 2, players: { a: { totalDamage: 9, movePoint: 0 } } },
    { round: 1, players: { a: { totalDamage: 5 } } },
    { round: 2, players: { a: { totalDamage: null, killCount: 2 }, b: { totalDamage: 11 } } },
    { round: 2, players: { a: { killCount: 3 } } },
    { round: 2, players: { a: { killCount: 2 } } },
  ],
  roundEconomy: [
    { round: 0, players: { a: { net: 100 } } },
    { round: 1, players: { a: { net: 7 }, b: { net: 8 } } },
    { round: 1, players: { a: { net: 7, chip: 2 }, b: { net: 6 } } },
  ],
} as unknown as ReplayAnalysisReport;
const coalesced = checkReplayReport(fragmented);
assert.deepEqual(coalesced.roundTrends.map(row => row.round), [1, 2]);
assert.deepEqual(coalesced.roundTrends[1].players, {
  a: { totalDamage: 9, movePoint: 0, killCount: null }, b: { totalDamage: 11 },
});
assert.deepEqual(coalesced.roundEconomy.map(row => row.round), [0, 1]);
assert.deepEqual(coalesced.roundEconomy[1].players, { a: { net: 7, chip: 2 }, b: { net: null } });
assert.deepEqual(checkReplayReport(coalesced), coalesced);
assert.equal(fragmented.roundTrends.length, 5);
assert.deepEqual(checkReplayReport({
  ...fragmented, roundTrends: [...fragmented.roundTrends].reverse(),
}).roundTrends, coalesced.roundTrends);

const numericFlags = {
  ...report, meta: { ...meta, win: 0 },
  players: players.map((p, i) => ({ ...p, finalKillBoss: i === 1 ? 1 : 0 })),
  board: { ...board, nodes: [{ id: 1, label: '格', x: 1, y: 1, isHome: 1, isShop: 0 }] },
  steps: [{ ...steps[0], monsters: [{ node: 1, name: '怪物', hp: 1, maxHp: 10, isBoss: 0 }] }],
  transferSummary: { ...report.transferSummary, opportunities: [
    { round: 1, pid: players[0].id, reachableShops: [], paid: 0, openedShop: 1, isRemote: 0 },
  ] },
} as unknown as ReplayAnalysisReport;
assert.equal(checkReplaySummary(numericFlags).players[0].finalKillBoss, false);
const booleanFlags = checkReplayReport(numericFlags);
assert.equal(booleanFlags.meta.win, false);
assert.equal(booleanFlags.players[1].finalKillBoss, true);
assert.equal(booleanFlags.board.nodes[0].isShop, false);
assert.equal(booleanFlags.steps[0].monsters[0].isBoss, false);
assert.equal(booleanFlags.transferSummary.opportunities[0].openedShop, true);
assert.equal(numericFlags.meta.win, 0, 'do not write into the response');

const legacyChips = {
  ...report,
  steps: [steps[0], { ...steps[1], kind: 'chip', title: 'P1 选择筹码「红色」' },
    { ...steps[1], kind: 'chip', title: 'P1 选择筹码「蓝色」' }],
  chipEvents: [{ pid: players[0].id, round: 1, chosen: { id: 3, name: '蓝色' }, pools: [] }],
} as unknown as ReplayAnalysisReport;
const normalizedChips = checkReplayReport(legacyChips);
assert.equal(normalizedChips.chipEvents[0].chosenId, 3);
const extraChips = checkReplayReport({ ...legacyChips,
  chipEvents: [0, 1, 2].map(round => ({ ...legacyChips.chipEvents[0], round })) });
assert.deepEqual(extraChips.chipEvents.map(e => e.round), [0, 1], 'keep setup chips but discard post-settlement choices');
assert.equal(extraChips.steps.length, legacyChips.steps.length);
const noLength = checkReplayReport({ ...legacyChips, meta: { ...meta, rounds: 0 },
  roundEconomy: [0, 1, 2].map(round => ({ round, label: '', players: {} })),
  roundTrends: [0, 1, 2].map(round => ({ round, players: {} })) });
assert.deepEqual(noLength.roundEconomy.map(e => e.round), [0, 1]);
assert.deepEqual(noLength.roundTrends.map(e => e.round), [0, 1]);
assert.equal(noLength.meta.rounds, 0, 'missing match length must never infer a last round');
assert.deepEqual(replayEventTargets(noLength).get(noLength.chipEvents[0]), { position: 2, precision: 'step' });
for (const input of [legacyChips, normalizedChips]) {
  assert.deepEqual(replayEventTargets(input).get(input.chipEvents[0]), { position: 2, precision: 'step' });
}

for (const key of ['pid', 'pre6PayCount', 'pre6OppCount', 'pre6Willingness', 'killCount',
  'rank', 'totalDamage', 'chipDamage', 'chipDamageDetails', 'pkDamageMax', 'battleDiceSixCount', 'stars', 'finalKillBoss']) {
  assert.throws(() => checkReplaySummary({ ...summary, players: [{ ...players[0], [key]: {} }] }), invalid, key);
}
assert.throws(() => checkReplaySummary({ ...summary, players: [{ ...players[0], damageBreakdown: { chip: 'bad' } as unknown as ReplayPlayerReport['damageBreakdown'] }] }), invalid);
const withChipDamage = checkReplaySummary({
  ...summary,
  players: [{
    ...players[0],
    chipDamage: 153,
    damageBreakdown: { combat: 30, chip: 153, skill: 0, card: 5, other: 0 },
    chipDamageDetails: [{ id: 50079, name: '金色飞星', damage: 128 }, { id: 50078, name: '紫色飞星', damage: 25 }],
  }],
});
assert.equal(withChipDamage.players[0].chipDamage, 153);
assert.equal(withChipDamage.players[0].chipDamageDetails?.length, 2);

const enriched = checkReplayReport({
  ...report,
  players: [{
    ...players[0],
    maxHitStepIndex: 0,
    maxHitRound: 1,
    maxHitTarget: '典狱长',
    useCard: 6,
    useSkill: 3,
    effectCardCount: 4,
    battleCardCount: 2,
    battleStats: {
      attackCount: 5, defendCount: 2, fightBackCount: 1,
      dodgeAttempts: 2, dodgeSuccesses: 1,
      atkDiceAvg: 4.5, defDiceAvg: 3.0, diceOneCount: 1, diceSixCount: 2,
    },
    killMonsters: [{ id: 20010, name: '魔法茶壶', count: 3 }],
  }, ...players.slice(1)],
  roundTrends: [{
    round: 1,
    players: { [players[0].id]: { totalDamage: 12, killCount: 1, totalGold: 15, movePoint: 6, totalInjured: 2, totalDie: 0, treatmentScore: 4 } },
  }],
  starEvents: [{ round: 1, pid: players[0].id, stars: 1 }],
  deathEvents: [{ round: 1, pid: players[1].id, killerName: '典狱长', isSelf: false }],
  battles: [{
    index: 1, stepIndex: 0, round: 1, attackerPid: players[0].id, attackerName: 'P1 角色1', attackerIsPlayer: true,
    defenderPid: '70154', defenderName: '魔法茶壶', defenderIsPlayer: false, isFightBack: false,
    atkRoll: 6, atkTotal: 8, atkCards: ['攻击(中)'], defRoll: 2, defTotal: 3, defCards: [],
    dodge: false, dodgeSuccess: false, damage: 5, killed: true,
  }],
  matchEvents: [{ round: 1, stepIndex: 0, kind: 'map_event', eventId: 32121, title: '狱长降临', detail: '' }],
});
assert.equal(enriched.battles?.length, 1);
assert.equal(enriched.deathEvents?.[0].killerName, '典狱长');
assert.equal(enriched.roundTrends[0].players[players[0].id].treatmentScore, 4);
assert.throws(() => checkReplaySummary({ ...summary, players: [{ ...players[0], battleStats: { attackCount: 'bad' } as unknown as ReplayPlayerReport['battleStats'] }] }), invalid);
assert.throws(() => checkReplayReport({ ...report, battles: [{ round: 1, stepIndex: 'bad' }] as unknown as ReplayAnalysisReport['battles'] }), invalid);

// Exclude only the ambiguous participant. Do not shift later events or rewrite the raw data.
const conflict = { ...steps[0], players: [...steps[0].players, { ...steps[0].players[0], stars: 2 }] };
const normalized = checkReplayReport({ ...report, steps: [conflict, steps[1]] });
assert.deepEqual(normalized.steps[0].players, steps[0].players.slice(1));
assert.equal(normalized.steps[1], steps[1]);
assert.equal(conflict.players.length, 5);
const objective = {
  id: 1, title: '地图任务', total: 3, progress: 3, isMonsterMission: false, damageByPlayer: {},
  appearedRound: 1, completedRound: 1,
};
const objectives = [objective, { ...objective, appearedRound: 2 }, { ...objective, completedRound: 3 }];
assert.deepEqual(checkReplayReport({ ...report, missions: objectives }).missions.map(m => m.completedRound), [1, null, null]);
assert.deepEqual(objectives.map(m => m.completedRound), [1, 1, 3]);

// Never infer a fixed party size or demand a snapshot of every player each step.
assert.equal(hasCompleteRoster(summary), true);
assert.equal(hasCompleteRoster(checkReplayReport(sparse as unknown as ReplayAnalysisReport)), true);
const pair = { ...report, players: players.slice(0, 2), steps: [
  { ...steps[0], players: steps[0].players.slice(0, 1) },
  { ...steps[1], players: steps[1].players.slice(1, 2) },
] };
assert.equal(hasCompleteRoster(checkReplayReport(pair)), true);
const outOfRange = checkReplayReport({
  ...pair,
  roundEconomy: [{ round: 0, players: {} }, { round: 2, players: { extra: { net: 100 } } }],
  roundTrends: [{ round: 1, players: {} }, { round: 2, players: { extra: { totalDamage: 0 } } }],
  steps: [...pair.steps, { ...steps[0], round: 2 }],
} as ReplayAnalysisReport);
assert.deepEqual(outOfRange.roundEconomy.map(r => r.round), [0]);
assert.deepEqual(outOfRange.roundTrends.map(r => r.round), [1]);
assert.equal(outOfRange.steps.length, 3);
assert.equal(outOfRange.steps[2].players.length, 4, 'preserve even the extra seats on an out-of-range frame');
assert.equal(hasCompleteRoster(outOfRange), true);
assert.equal(hasCompleteRoster(checkReplayReport(outOfRange)), true);
assert.equal(hasCompleteRoster({ ...pair, steps: [{ ...steps[0], round: 0 }] }), false,
  'setup snapshots remain evidence of other seats');
for (const partial of [
  { ...pair, steps },
  { ...pair, roundEconomy: [{ round: 1, players: { extra: { net: 8 } } }] },
  { ...pair, roundTrends: [{ round: 1, players: { extra: { totalDamage: 7 } } }] },
  // An extra seat can survive only in the original response, before ambiguous
  // snapshots for its duplicate pid are dropped.
  { ...pair, steps: [{ ...steps[0], players: [steps[0].players[2], steps[0].players[2]] }] },
]) {
  const parsed = checkReplayReport(partial as ReplayAnalysisReport);
  assert.equal(hasCompleteRoster(parsed), false);
  assert.equal(hasCompleteRoster(checkReplayReport(parsed)), false);
}
assert.equal(hasCompleteRoster({ players: [] }), false);
assert.equal(hasCompleteRoster({ players: [players[0], players[0]] }), false);
assert.equal(hasCompleteRoster({ players: [{ id: ' ' }] }), false);
const anonymousDamage = { ...pair, missions: [{ ...objective, damageByPlayer: { anonymous: 8 } }] };
assert.equal(hasCompleteRoster(checkReplayReport(anonymousDamage)), true);
assert.equal(hasCompleteRoster({ ...checkReplayReport(report), players: pair.players }), false);

// Repair duplicate labels on both sides of a transfer, on chip choices and on
// payment opportunities. A fallback must never expose an internal player id.
const seats = players.map((p, i) => ({ ...p, label: [' ', ' p1 ', 'P1', '  旁观者  '][i] }));
const originalSeats = structuredClone(seats);
const repaired = checkReplayReport({
  ...legacyChips, players: seats, transferSummary: numericFlags.transferSummary,
  transfers: [{ fromPid: seats[0].id, toPid: seats[1].id, fromLabel: 'P1', toLabel: 'P1', round: 1, amount: 5 }],
} as ReplayAnalysisReport);
assert.deepEqual(repaired.players.map(p => p.label), ['P1', 'P2', 'P3', '旁观者']);
assert.deepEqual(checkReplaySummary({ ...summary, players: seats }).players, repaired.players);
assert.deepEqual([repaired.transfers[0].fromLabel, repaired.transfers[0].toLabel], ['P1', 'P2']);
assert.equal(repaired.chipEvents[0].playerLabel, 'P1');
assert.equal(repaired.transferSummary.opportunities[0].playerLabel, 'P1');
assert.deepEqual(checkReplayReport(repaired), repaired);
assert.deepEqual(seats, originalSeats);
const zeroBased = seats.map((p, slot) => ({ ...p, slot, label: '' }));
assert.deepEqual(normalizeReplaySeats(zeroBased).map(p => p.label), ['P1', 'P2', 'P3', 'P4']);
const colliding = zeroBased.map((p, i) => ({ ...p, slot: [0, 1, 1, 2][i], label: ['', 'P1', '', '角色1'][i] }));
const aliases = normalizeReplaySeats(colliding);
assert.equal(new Set(aliases.map(p => p.label)).size, 4);
assert.ok(aliases.every(p => p.label.trim() && !p.label.includes(p.id)));
assert.deepEqual(normalizeReplaySeats([...colliding].reverse()).reverse(), aliases);
assert.deepEqual(normalizeReplaySeats(aliases), aliases);

// Same occurrence, including legacy string ids, is counted once. Distinct ids
// and repeated objectives on other rounds should remain separate.
const duplicateMissions = {
  ...report, meta: { ...meta, rounds: 2 },
  missions: [
    { ...objective, damageByPlayer: { a: 12, b: 5 } },
    { ...objective, id: '1', damageByPlayer: { b: 5, a: 12 } },
    { ...objective, damageByPlayer: { a: 9, c: 2 } },
    { ...objective, id: 2 }, { ...objective, appearedRound: 2, completedRound: 2 },
  ],
} as ReplayAnalysisReport;
const originalMissions = structuredClone(duplicateMissions.missions);
const checkedMissions = checkReplayReport(duplicateMissions);
const distinct = replayMissions(checkedMissions);
assert.equal(distinct, replayMissions(checkedMissions), 'reuse the checked report index');
assert.equal(distinct.length, 3);
assert.deepEqual(distinct[0].damageByPlayer, { a: null, b: 5, c: 2 });
assert.deepEqual(duplicateMissions.missions, originalMissions);
assert.equal(replayMissions(sparse as unknown as ReplayAnalysisReport)[0].completedRound, 1);
const unfinished = { ...objective, progress: 2 };
const event = { ...steps[0], kind: 'mission', title: '任务完成：地图任务' };
const pending = { ...report, missions: [unfinished] };
for (const sample of [
  pending, { ...pending, missions: [objective, unfinished] },
  { ...pending, steps: [{ ...event, title: '任务出现：地图任务' }] },
  { ...pending, steps: [{ ...event, title: '任务完成：另一个任务' }] },
  { ...pending, steps: [{ ...event, kind: 'move' }] },
  { ...pending, steps: [{ ...event, round: 2 }] },
  { ...pending, missions: [unfinished, { ...unfinished, id: 2 }], steps: [event] },
  { ...pending, missions: [{ ...objective, completedRound: null }], steps: [event] },
  { ...pending, missions: [{ ...objective, appearedRound: 2 }], steps: [event] },
]) {
  assert.ok(replayMissions(sample).every(m => m.completedRound === null));
  assert.ok(replayMissions(checkReplayReport(sample)).every(m => m.completedRound === null));
}
assert.equal(replayMissions({ ...pending, steps: [event] })[0].completedRound, 1);
assert.equal(replayMissions({ ...pending, steps: [{ ...event, title: '任务完成: 地图任务' }] })[0].completedRound, 1);
assert.equal(unfinished.completedRound, 1);

// Conflicting completion rounds describe one occurrence. A single matching
// event can settle the conflict, but the other row must not donate damage.
const rows = [
  { ...objective, isMonsterMission: true, damageByPlayer: { [players[0].id]: 6 } },
  { ...objective, isMonsterMission: true, completedRound: 2, damageByPlayer: { [players[1].id]: 7 } },
];
const missionReport = { ...report, meta: { ...meta, modeId: 4, rounds: 2 }, missions: rows };
const event2 = { ...event, round: 2 };
for (const missions of [rows, [...rows].reverse()]) {
  for (const boardSteps of [steps, [event, event2], [event, event]]) {
    const parsed = checkReplayReport({ ...missionReport, missions, steps: boardSteps });
    assert.deepEqual(replayMissions(parsed).map(m => m.completedRound), [null]);
    assert.ok(!findReplayMoments(parsed).some(m => m.kind === 'turning'));
  }
  const resolved = checkReplayReport({ ...missionReport, missions, steps: [steps[0], event2] });
  assert.deepEqual(replayMissions(resolved), [rows[1]]);
  const card = findReplayMoments(resolved).find(m => m.kind === 'turning');
  assert.equal(card?.round, 2);
  assert.equal(card?.participants, undefined);
  assert.equal(card?.stepIndex, 1);
}
const sharedName = checkReplayReport({
  ...missionReport, missions: [...rows, { ...rows[1], id: 2 }], steps: [event2],
});
assert.deepEqual(replayMissions(sharedName).map(m => m.completedRound), [null, 2]);

// Never infer collaboration by concatenating partial anonymous records.
for (const id of [null, undefined, '', 0, '0']) {
  const anonymous = rows.map(row => ({ ...row, id, completedRound: 1 }));
  const distinct = checkReplayReport({
    ...missionReport, missions: [...anonymous, { ...anonymous[0] }], steps: [event, event],
  } as unknown as ReplayAnalysisReport);
  const missions = replayMissions(distinct);
  assert.equal(missions.length, 2);
  assert.ok(missions.every(m => Object.keys(m.damageByPlayer).length === 1));
  const card = findReplayMoments(distinct).find(m => m.kind === 'turning');
  assert.equal(card?.title, '完成地图任务');
  assert.equal(card?.participants, undefined);
}
assert.equal(replayMissions({ ...pending, steps: [event, event] })[0].completedRound, null,
  'two ambiguous completion steps cannot override short progress');

// Simulate malformed JSON at the boundary. Never drop a damaged frame and shift later positions.
function rejectReport(payload: unknown, reason: string) {
  assert.throws(() => checkReplayReport(payload as ReplayAnalysisReport), invalid, reason);
}
for (const key of ['meta', 'players', 'board', 'steps', 'roundTrends', 'roundEconomy',
  'chipEvents', 'missions', 'transfers', 'transferSummary', 'highlights'] as const) {
  const partial: Partial<ReplayAnalysisReport> = { ...report };
  delete partial[key];
  rejectReport(partial, 'missing ' + key);
}
const badFrame = { ...steps[0], players: [{ ...steps[0].players[0], cards: null }] };
for (const patch of [
  { steps: [steps[0], badFrame, steps[1]] },
  { steps: [null] },
  { steps: [{ ...steps[0], players: [{ ...steps[0].players[0], gold: {} }] }] },
  { steps: [{ ...steps[0], monsters: [{ node: 1, name: '怪物', hp: null, maxHp: 10 }] }] },
  { steps: [{ ...steps[0], monsters: [{ id: {}, node: 1, name: '怪物', hp: 1, maxHp: 10 }] }] },
  { meta: { ...meta, rounds: 1e9 } },
  { meta: { ...meta, durationSec: {} } },
  { meta: { ...meta, win: 'false' } },
  { roundTrends: [{ round: 1, players: { a: { totalDamage: {} } } }] },
  { missions: [{ ...objective, damageByPlayer: { [players[0].id]: {} } }] },
  { transfers: [{ fromPid: 'a', toPid: 'b', round: 1, amount: 10, stepIndex: {} }] },
  { transferSummary: { ...report.transferSummary, opportunities: [{ round: 1, pid: 'a', reachableShops: [], paid: {} }] } },
  { transferSummary: { ...report.transferSummary, count: [] } },
  { players: [{ ...players[0], missedShopRounds: null }] },
  { players: [{ ...players[0], relics: [{ id: 1, name: '筹码', quality: {} }] }] },
  { board: { ...board, edges: [[1]] } },
  { board: { ...board, nodes: [{ id: 1, label: '格子', x: 1, y: 1, neighbors: '3,4' }] } },
  { board: { ...board, nodes: [{ id: 1, label: '格子', x: 1, y: 1, neighbors: [2, {}] }] } },
  { board: { ...board, nodes: [{ id: 1, label: '格子', x: 1, y: 1, jumpTo: {} }] } },
  { board: { ...board, nodes: [{ id: 1, label: '格子', x: 1, y: 1, gx: 1e9 }] } },
  { board: { ...board, nodes: [{ id: 0, label: '基地', x: 1, y: 1 }, { id: 0, label: '商店', x: 2, y: 3 }] } },
  { transferSummary: { ...report.transferSummary, opportunities: null } },
  { roundEconomy: [{ round: 1, players: { [players[0].id]: null } }] },
  { chipEvents: [{ round: 1, pid: players[0].id, chosen: { id: 1, name: '筹码' }, pools: [null] }] },
]) {
  rejectReport({ ...report, ...patch }, 'malformed ' + Object.keys(patch)[0]);
}

// Install all browser stubs before loading the client. No real credentials, files or requests.
const storage = { getItem: () => null };
Object.defineProperties(globalThis, {
  localStorage: { configurable: true, value: storage },
  sessionStorage: { configurable: true, value: storage },
});
let reply: unknown = { report };
const calls: { url: string; body: RequestInit['body'] }[] = [];
globalThis.fetch = async (input, init) => {
  assert.equal(init?.method, 'POST');
  assert.equal(new Headers(init?.headers).has('Authorization'), false);
  calls.push({ url: String(input), body: init?.body });
  return Response.json(reply);
};
const { analyzeReplayById, analyzeReplaySummaryById, uploadReplayFile } = await import('../shared/webCloudClient.ts');
assert.deepEqual(await analyzeReplayById(' ' + replayId + ' '), report);
assert.equal(calls[0].url, '/api/replay/analyze');
assert.deepEqual(JSON.parse(String(calls[0].body)), { replayId, server });
reply = summary;
assert.deepEqual(await analyzeReplaySummaryById(replayId), summary);
assert.deepEqual(JSON.parse(String(calls[1].body)), { replayId, server, summaryOnly: true });
await assert.rejects(analyzeReplayById(replayId), invalid);

reply = { report: { ...report, replayId: '0123456789012346' } };
await assert.rejects(analyzeReplayById(replayId), mismatch);
reply = { ...summary, server: 'global' };
await assert.rejects(analyzeReplaySummaryById(replayId), mismatch);
reply = null;
await assert.rejects(analyzeReplayById(replayId), invalid);
reply = { report: { ...summary, players: [null] } };
await assert.rejects(analyzeReplaySummaryById(replayId), invalid);

// A local upload has no requested server/ID pair but still requires a complete report.
const local = { ...report, server: 'local', replayId: 'test-upload', steps: [] };
const file = new File(['mock replay'], 'sample.rep');
reply = { report: local };
assert.deepEqual(await uploadReplayFile(file), local);
const upload = calls[calls.length - 1];
assert.equal(upload.url, '/api/replay/upload');
assert.ok(upload.body instanceof FormData);
assert.equal((upload.body.get('file') as File).name, file.name);
reply = { ...local, transferSummary: null };
await assert.rejects(uploadReplayFile(file), invalid);
console.log('PASS replay reports, summaries, identity checks and .rep upload validation');
