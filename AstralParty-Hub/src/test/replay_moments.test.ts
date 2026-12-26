import assert from 'node:assert/strict';
import {
  cooperativeContributions, findReplayMoments, highestHit, momentParticipants, unplacedHit,
} from '../pages/player/replay/replayMoments.ts';
import { buildReplayShare, resolveReplayStep } from '../pages/player/replay/replayLink.ts';
import { isReplayPayment, replayPerspective, stepKindMeta } from '../pages/player/replay/replayShared.ts';
import { boardSeats, emptyEventText, TEMP_SEAT_COLOR } from '../pages/player/replay/replayBoard.ts';
import { recordedTransfers, replayEventTargets } from '../pages/player/replay/replayNavigation.ts';
import { analyzeReplayTransfers } from '../pages/player/replay/replayTransfers.ts';
import { checkReplayReport } from '../shared/replayReport.ts';
import type {
  ReplayAnalysisReport, ReplayPlayerReport, ReplayRoundTrendItem, ReplayStep,
} from '../shared/webCloudClient.ts';

type Kind = ReturnType<typeof findReplayMoments>[number]['kind'];

// The board uses each player's string id, not their numeric UID or their seat number.
function player(slot: number, stats: Partial<ReplayPlayerReport> = {}): ReplayPlayerReport {
  return {
    id: 'seat-' + slot, pid: 7000 + slot, slot, label: 'P' + slot, nick: '玩家' + slot,
    heroId: 100 + slot, heroName: '角色' + slot, level: 1, initGold: 0,
    killCount: 0, totalDamage: 0, realDamage: 0, taskMonsterDamage: 0, bossDamage: 0,
    totalDie: 0, totalInjured: 0, treatmentScore: 0, movePoint: 0, totalGold: 0,
    transferOut: 0, transferIn: 0, stolenGold: 0, starSpend: 0, netEconomy: 0,
    conversionRatio: 0, pre6PayCount: 0, pre6OppCount: 0, pre6Willingness: null,
    missedShopRounds: [], finalKillBoss: false, relics: [], ...stats,
  };
}

const roster = [1, 2, 3, 4].map(slot => player(slot, { pkDamageMax: 0 }));
const [a, b] = roster;

function step(round: number, kind = 'battle', stars = [0, 0, 0, 0]): ReplayStep {
  return {
    index: 100 + round, round, kind, actorPid: a.id, targetPid: b.id, title: '', detail: '',
    players: roster.map(({ id }, i) => ({
      pid: id, node: i, hp: 10, maxHp: 10, gold: 0, stars: stars[i],
      atk: 1, def: 1, cards: [], relics: [],
    })),
    monsters: [],
  };
}

function report(steps: ReplayStep[], fields: Partial<ReplayAnalysisReport> = {}): ReplayAnalysisReport {
  return {
    replayId: '0123456789012345', server: 'cn',
    meta: {
      mapId: 82016, mapName: '测试地图', difficulty: 0, difficultyName: '',
      modeId: 1, modeName: '标准模式', version: 'test', rounds: steps[steps.length - 1]?.round ?? 0,
      durationSec: 120, win: true, roomMode: '', startTime: 0, finishTime: 120,
    },
    players: roster, transfers: [], missions: [], roundTrends: [], roundEconomy: [],
    transferSummary: { count: 0, totalGold: 0, missedCount: 0, opportunityCount: 0, opportunities: [] },
    chipEvents: [], highlights: [], board: { nodes: [], edges: [], shopNodes: [] },
    steps, ...fields,
  };
}

function trend(round: number, totalDamage: number, killCount = 0): ReplayRoundTrendItem {
  return {
    round, players: { [a.id]: { totalDamage, killCount, totalGold: 0, movePoint: 0, totalInjured: 0, totalDie: 0 } },
  };
}

function expectMoment(input: ReplayAnalysisReport, kind: Kind, position: number,
  precision = kind === 'comeback' || kind === 'turning' || kind === 'support' ? 'step' : 'round') {
  const found = findReplayMoments(input).filter(m => m.kind === kind);
  assert.equal(found.length, 1, 'expected one ' + kind);
  const [m] = found;
  assert.equal(m.stepIndex, position, kind + ' must use array offsets, not step.index');
  assert.equal(m.round, input.steps[position].round);
  assert.equal(m.precision, precision);
  assert.ok(m.title.trim() && m.detail.trim());
  return m;
}

assert.deepEqual(findReplayMoments(report([])), []);

// Single-hit peak 30 can only fit in round 2 (increments 15, 33, 4).
const hit = report([step(1), step(2), step(3)], {
  players: [player(1, { totalDamage: 52, pkDamageMax: 30 }), ...roster.slice(1)],
  roundTrends: [trend(1, 15), trend(2, 48), trend(3, 52)],
});
assert.equal(expectMoment(hit, 'damage', 1).player?.id, a.id);
assert.deepEqual(findReplayMoments(hit), findReplayMoments(hit), 'selection is deterministic');

// When exact battle step index is provided, '最强一击' lands directly on that step.
const exactHit = report([step(1, 'move'), step(1, 'battle'), step(2, 'battle'), step(3, 'move')], {
  players: [player(1, { totalDamage: 52, pkDamageMax: 30, maxHitStepIndex: 2, maxHitRound: 2, maxHitTarget: '典狱长' }), ...roster.slice(1)],
  roundTrends: [trend(1, 30), trend(2, 52), trend(3, 52)],
});
const exactMoment = expectMoment(exactHit, 'damage', 2, 'step');
assert.equal(exactMoment.player?.id, a.id);
assert.match(exactMoment.detail, /30 点.*典狱长/);
assert.equal(unplacedHit(exactHit), undefined);

// Missing, ambiguous, or inconsistent settlement evidence must not imply a precise hit.
for (const stats of [
  { totalDamage: 52 },
  { totalDamage: 52, pkDamageMax: 12 },
  { totalDamage: 54, pkDamageMax: 30 },
]) {
  const uncertain = { ...hit, players: [player(1, stats), ...roster.slice(1)] };
  assert.ok(!findReplayMoments(uncertain).some(m => m.kind === 'damage'));
  expectMoment(uncertain, 'burst', 1);
}
const truncated = { ...hit, meta: { ...hit.meta, rounds: 4 } };
assert.ok(!findReplayMoments(truncated).some(m => m.kind === 'damage'));
const impossibleHit = checkReplayReport({
  ...hit, players: [player(1, { totalDamage: 30, pkDamageMax: 30 }), ...roster.slice(1)],
  roundTrends: [trend(1, 10), trend(2, 20), trend(3, 30)],
});
assert.equal(unplacedHit(impossibleHit), undefined, 'three complete rounds of ten cannot contain a hit of thirty');
assert.equal(expectMoment(impossibleHit, 'burst', 0).detail, '单轮输出 10 点伤害');
assert.equal(unplacedHit(truncated)?.value, 30, 'missing rounds leave the settlement peak unplaced');
assert.equal(unplacedHit({ ...impossibleHit, roundTrends: [trend(3, 30)] })?.value, 30);
assert.equal(unplacedHit({ ...impossibleHit, players: [
  impossibleHit.players[0], player(2, { totalDamage: 30, pkDamageMax: 30 }), ...roster.slice(2),
] })?.player.id, b.id, 'a tied peak can still be credible for the other player');
const missingOpponent = { ...hit, players: [hit.players[0], player(2), ...roster.slice(2)] };
assert.ok(!findReplayMoments(missingOpponent).some(m => m.kind === 'damage'),
  'an incomplete settlement cannot prove the best hit across the roster');

// Do not let the first tied player hide another player's provable hit.
function tiedHits(first: number[], second: number[]) {
  const rows = first.map((amount, i) => {
    const row = trend(i + 1, amount);
    row.players[b.id] = { ...row.players[a.id], totalDamage: second[i] };
    return row;
  });
  return report([step(1), step(2)], {
    players: [player(2, { totalDamage: second[1], pkDamageMax: 20 }),
      player(1, { totalDamage: first[1], pkDamageMax: 20 }), ...roster.slice(2)],
    roundTrends: rows.reverse(),
  });
}
const tied = tiedHits([20, 40], [1, 21]);
assert.equal(expectMoment(tied, 'damage', 1).player?.id, b.id);
assert.deepEqual(tied.roundTrends.map(row => row.round), [2, 1], 'do not reorder the source report');
assert.deepEqual(findReplayMoments(tied), findReplayMoments({
  ...tied, players: [...tied.players].reverse(), roundTrends: [...tied.roundTrends].reverse(),
}));
assert.equal(highestHit(tied.players)?.player.id, a.id, 'settlement ties use seat order');
assert.equal(expectMoment(tiedHits([1, 21], [20, 21]), 'damage', 0).player?.id, b.id);
assert.equal(expectMoment(tiedHits([1, 21], [1, 21]), 'damage', 1).player?.id, a.id);
assert.equal(expectMoment(tiedHits([20, 40], [20, 40]), 'burst', 0).player?.id, a.id);

// Cumulative kills 0, 2, 5, 6 mean the best round is #3, not the last round.
const battles = [step(1), step(2), step(3), step(4)];
const combo = report(battles, {
  players: [player(1, { killCount: 6 }), ...roster.slice(1)],
  roundTrends: [trend(1, 0), trend(2, 0, 2), trend(3, 0, 5), trend(4, 0, 6)],
});
assert.equal(expectMoment(combo, 'multi', 2).player?.id, a.id);
const gap = report(battles, {
  players: [player(1, { killCount: 5, totalDamage: 75, pkDamageMax: 50 }), ...roster.slice(1)],
  roundTrends: [trend(1, 5, 1), trend(3, 65, 4), trend(4, 75, 5)],
});
assert.ok(!findReplayMoments(gap).some(m => m.kind === 'damage' || m.kind === 'multi' || m.round === 3),
  'missing round 2 must not turn a two-round gap into a single-round record');
expectMoment(gap, 'burst', 3);

// A round-0 counter is a baseline, never an award. It can already contain the peak hit.
const baseline = report([step(1), step(2)], {
  players: [player(1, { killCount: 2, totalDamage: 41, pkDamageMax: 20 }), ...roster.slice(1)],
  roundTrends: [trend(0, 20, 2), trend(1, 21, 2), trend(2, 41, 2)],
});
assert.deepEqual(findReplayMoments(baseline).map(m => m.kind), ['burst']);
assert.match(expectMoment(baseline, 'burst', 1).detail, /20/);
expectMoment({ ...hit, roundTrends: [trend(0, 0), ...hit.roundTrends] }, 'damage', 1);

// Conflicting snapshots invalidate both adjacent differences. Identical repeats are harmless.
const duplicates = [trend(1, 20, 2), trend(1, 10, 0), trend(2, 40, 2)];
for (const rows of [duplicates, [...duplicates].reverse()]) {
  const conflict = report([step(1), step(2)], {
    players: [player(1, { killCount: 2, totalDamage: 40, pkDamageMax: 20 }), ...roster.slice(1)],
    roundTrends: rows,
  });
  assert.deepEqual(findReplayMoments(conflict), []);
}
expectMoment({ ...hit, roundTrends: [...hit.roundTrends, trend(2, 48)] }, 'damage', 1);
expectMoment({ ...combo, roundTrends: [...combo.roundTrends, trend(1, 0, 1)] }, 'multi', 2);

// Older endpoints can return separate metric rows for a single round and player.
const fragment = (round: number, stats: Record<string, number | null>) =>
  ({ round, players: { [a.id]: stats } } as unknown as ReplayRoundTrendItem);
const fragments = report([step(1), step(2)], {
  players: [player(1, { killCount: 2, totalDamage: 8, pkDamageMax: 8 }), ...roster.slice(1)],
  roundTrends: [fragment(2, { killCount: 2 }), trend(1, 0),
    fragment(2, { totalDamage: 8 }), fragment(2, { killCount: null, movePoint: 7 })],
});
for (const input of [fragments, checkReplayReport(fragments)]) {
  assert.deepEqual(findReplayMoments(input).map(m => m.kind), ['multi', 'damage']);
}
const unknownStart = {
  ...fragments, roundTrends: [fragment(0, { movePoint: 3 }), trend(1, 8, 2), trend(2, 8, 2)],
};
for (const input of [unknownStart, checkReplayReport(unknownStart)]) {
  assert.deepEqual(findReplayMoments(input), [], 'an explicit setup row with missing counters is not zero');
}
const knownStart = { ...unknownStart, roundTrends: [...unknownStart.roundTrends, trend(0, 0)] };
assert.deepEqual(findReplayMoments(knownStart).map(m => m.kind), ['multi', 'damage']);

// A reset invalidates that counter only. Never count the rebound as output or kills.
const reset = report([step(1), step(2), step(3)], {
  players: [player(1, { killCount: 3, totalDamage: 27, pkDamageMax: 20 }), ...roster.slice(1)],
  roundTrends: [trend(1, 10, 1), trend(2, 0, 3), trend(3, 27, 3)],
});
assert.deepEqual(findReplayMoments(reset).map(m => m.kind), ['multi']);
const killReset = { ...reset, roundTrends: [trend(1, 5, 2), trend(2, 7, 0), trend(3, 27, 3)] };
assert.deepEqual(findReplayMoments(killReset).map(m => m.kind), ['damage']);

// Neither a high single-hit settlement nor a cumulative counter can exceed the final total.
const conflicting = report([step(1), step(2)], {
  players: [player(1, { killCount: 1, totalDamage: 5, pkDamageMax: 90 }), ...roster.slice(1)],
  roundTrends: [trend(1, 3, 1), trend(2, 73, 4)],
});
assert.equal(highestHit(conflicting.players), undefined);
assert.deepEqual(findReplayMoments(checkReplayReport(conflicting)), []);
const badKills = { ...conflicting, players: [player(1, { killCount: 1, totalDamage: 73, pkDamageMax: 70 }), ...roster.slice(1)] };
assert.deepEqual(findReplayMoments(badKills).map(m => m.kind), ['damage']);
const badDamage = { ...conflicting, players: [player(1, { killCount: 4, totalDamage: 5 }), ...roster.slice(1)] };
assert.deepEqual(findReplayMoments(badDamage).map(m => m.kind), ['multi']);
for (const limit of [-1, 0, 1.5]) {
  const unusable = { ...conflicting, players: [player(1, { killCount: limit, totalDamage: limit }), ...roster.slice(1)] };
  assert.deepEqual(findReplayMoments(unusable), []);
}
const oldPlayer = player(1, { killCount: undefined, totalDamage: undefined });
const legacy = { ...conflicting, players: [oldPlayer, ...roster.slice(1)] };
assert.deepEqual(findReplayMoments(checkReplayReport(legacy)).map(m => m.kind), ['multi', 'burst']);
const other = tiedHits([1, 21], [20, 21]);
other.players[0].totalDamage = 20;
assert.equal(expectMoment(other, 'damage', 1).player?.id, a.id, 'exclude only the inconsistent tied player');

// Economy rows are already per-round net values. Ignore setup balance and expenses.
const economy = report([step(1, 'shop'), step(2, 'shop'), step(3, 'shop')], {
  roundEconomy: [500, -120, 45, 28].map((net, round) => ({
    round, label: '', players: { [a.id]: { net, monster: 0, transfer: 0, chip: 0, other: Math.max(0, net), out: Math.max(0, -net) } },
  })),
});
assert.equal(expectMoment(economy, 'economy', 1).player?.id, a.id);
assert.equal(expectMoment(economy, 'economy', 1).detail, '个人单轮净经济 +45 星币');
assert.ok(!findReplayMoments({ ...economy, roundEconomy: economy.roundEconomy.slice(0, 2) })
  .some(m => m.kind === 'economy'));
const duplicateNet = { ...economy.roundEconomy[3], round: 2 };
expectMoment({ ...economy, roundEconomy: [duplicateNet, ...economy.roundEconomy] }, 'economy', 2);
const tieNet = { ...economy.roundEconomy[3], round: 1 };
expectMoment({ ...economy, roundEconomy: [economy.roundEconomy[3], tieNet] }, 'economy', 0);

const comeback = report([
  step(1, 'star', [0, 2, 1, 1]), step(2, 'star', [1, 2, 1, 1]),
  step(3, 'star', [2, 2, 1, 1]), step(4, 'star', [3, 2, 1, 1]),
], { players: roster.map(p => ({ ...p, rank: p.slot })) });
assert.equal(expectMoment(comeback, 'comeback', 3).player?.id, a.id);
expectMoment({ ...comeback, meta: { ...comeback.meta, modeId: 3 } }, 'comeback', 3);
for (const modeId of [7, 11, 999]) {
  const special = { ...comeback, meta: { ...comeback.meta, modeId } };
  assert.deepEqual(findReplayMoments(special), [], 'do not infer individual results from stars in mode ' + modeId);
  assert.deepEqual(findReplayMoments({ ...special, players: roster }), []);
}

// Neither the top of the player table nor a star lead nor meta.win identifies the winner.
for (const invalid of [
  { ...comeback, players: roster },
  { ...comeback, players: roster.map(p => ({ ...p, rank: 1 })) },
  { ...comeback, players: roster.map(p => ({ ...p, rank: p.slot === 2 ? 1 : 2 })) },
  { ...comeback, meta: { ...comeback.meta, modeId: 4, modeName: '合作挑战' } },
]) {
  assert.ok(!findReplayMoments(invalid).some(m => m.kind === 'comeback'));
}
expectMoment({ ...comeback, players: roster }, 'turning', 3);

// The same player appears twice with different star counts. Never let the wire order
// determine whether the eventual winner was two stars behind.
const ambiguous = step(1, 'star', [2, 2, 0, 0]);
ambiguous.players.push({ ...ambiguous.players[0], stars: 0 });
for (const snapshots of [ambiguous.players, [...ambiguous.players].reverse()]) {
  const duplicate = { ...comeback, steps: [{ ...ambiguous, players: snapshots }, comeback.steps[3]] };
  assert.deepEqual(findReplayMoments(duplicate), []);
  assert.deepEqual(findReplayMoments(checkReplayReport(duplicate)), []);
}

// The first full snapshot after a missing seat is evidence of the new lead, not of
// the exact action that gained it. A round-only link must use the first array offset.
const deciding = step(4, 'star', [3, 2, 1, 1]);
deciding.players.pop();
const interrupted = { ...comeback, steps: [...comeback.steps.slice(0, 3), step(4, 'round', [2, 2, 1, 1]),
  deciding, step(4, 'round', [3, 2, 1, 1])] };
expectMoment(interrupted, 'comeback', 3, 'round');
const uncertainLead = expectMoment({ ...interrupted, players: roster }, 'turning', 3, 'round');
assert.doesNotMatch(uncertainLead.title + uncertainLead.detail, /打破并列|反超/);
const uncertainRound = { ...interrupted, steps: [...comeback.steps.slice(0, 3),
  { ...deciding, round: 3 }, step(4, 'round', [3, 2, 1, 1]), step(4, 'move', [3, 2, 1, 1])] };
assert.deepEqual(findReplayMoments(uncertainRound), [], 'do not shift the event into another round');
assert.deepEqual(findReplayMoments({ ...comeback, steps: [
  step(1, 'star', [0, 2, 0, 0]), { ...step(2), players: [] }, { ...step(1), players: [] },
  step(2, 'star', [3, 2, 0, 0]),
] }), [], 'all missing snapshots must fall within the candidate round');
assert.deepEqual(findReplayMoments({ ...comeback, steps: [comeback.steps[0], comeback.steps[3]] }), []);
const recovered = { ...interrupted, steps: [...interrupted.steps.slice(0, 5),
  step(4, 'move', [2, 2, 1, 1]), step(4, 'star', [3, 2, 1, 1])] };
expectMoment(recovered, 'comeback', 6, 'step');

// The first lead is provisional. Ties and a later loss of the lead invalidate it.
const swing = report([[0, 2], [1, 2], [2, 2], [2, 1], [2, 2], [1, 2], [2, 2], [3, 2]]
  .map((pair, i) => step(i + 1, 'star', [...pair, 0, 0])), { players: comeback.players });
assert.match(expectMoment(swing, 'comeback', 7).detail, /落后 2 星.*最终夺冠/);
assert.ok(findReplayMoments(swing).every(m => m.round === 8 || !/夺冠|翻盘/.test(m.title + m.detail)));
for (const length of [4, 5, 6, 7]) {
  const partial = { ...swing, steps: swing.steps.slice(0, length) };
  assert.ok(!findReplayMoments(partial).some(m => m.kind === 'comeback'));
}
const broken = { ...swing, steps: [...swing.steps, { ...step(8), players: [] }] };
assert.ok(!findReplayMoments(broken).some(m => m.kind === 'comeback'));
assert.equal(expectMoment({ ...swing, steps: swing.steps.slice(0, 5) }, 'turning', 3).title, '一度领先');
const tieBreak = report([[1, 0, 0], [1, 1, 1], [1, 2, 2], [1, 2, 3]]
  .map((stars, i) => step(i + 1, 'star', [...stars, 0])),
  { players: roster.map(p => ({ ...p, rank: p.slot === 3 ? 1 : 2 })) });
const tieChange = expectMoment(tieBreak, 'turning', 3);
assert.equal(tieChange.player?.label, 'P3');
assert.match(tieChange.detail, /打破并列/);
assert.doesNotMatch(tieChange.detail, /反超|P1/);
// Extra board frames never move the wire offsets or erase a valid last lead.
const outside = { ...step(99), players: [{ ...step(99).players[0], pid: 'outside' }] };
const padded = checkReplayReport({ ...comeback, steps: [...comeback.steps.slice(0, 3), outside, comeback.steps[3], outside] });
expectMoment(padded, 'comeback', 4);
assert.equal(padded.steps.length, 6);
const originalComeback = buildReplayShare(comeback, 3, false, 'comeback')!;
const relocated = resolveReplayStep(padded, new URL(originalComeback.url).searchParams, findReplayMoments(padded));
assert.equal(relocated.index, 4);
assert.match(relocated.notice, /重新定位到分享的事件/);
const race = (series: number[][]) => report(series.map((stars, i) => step(i + 1, 'star', [...stars, 0, 0])));
const overtake = race([[1, 0], [1, 2]]);
const leadChange = expectMoment(overtake, 'turning', 1);
assert.match(leadChange.detail, /反超帕露南/);
assert.equal(momentParticipants(leadChange, overtake.players), '芬妮');
const opener = race([[0, 0], [1, 0], [2, 0], [3, 0]]);
assert.equal(expectMoment(opener, 'turning', 1).title, '首次领先');
// A late start or missing snapshots cannot establish the first lead of the match.
const joinedLate = report([step(4), step(5, 'star', [1, 0, 0, 0])]);
assert.equal(expectMoment(joinedLate, 'turning', 1).title, '独占领先');
const missedOpener = report([step(1), { ...step(2), players: [] }, step(2, 'star', [1, 0, 0, 0])]);
assert.equal(expectMoment(missedOpener, 'turning', 1, 'round').title, '独占领先');
const rewound = report([step(1, 'star', [0, 2, 0, 0]), step(2, 'star', [3, 2, 0, 0]),
  step(1, 'star', [0, 2, 0, 0]), step(2, 'star', [3, 2, 0, 0])], { players: comeback.players });
assert.deepEqual(findReplayMoments(checkReplayReport(rewound)), [],
  'repeated round segments do not establish another lead change or a comeback');
expectMoment({ ...rewound, roundEconomy: economy.roundEconomy }, 'economy', 1);
assert.deepEqual(findReplayMoments({ ...opener, roundEconomy: economy.roundEconomy }).map(m => m.kind), ['economy']);
assert.deepEqual(findReplayMoments({ ...race([[0, 0], [0, 2], [2, 2], [3, 2]]),
  players: comeback.players }).map(m => m.kind), ['comeback']);
const changing = race([[0, 0], [1, 0], [1, 2], [3, 2], [3, 3], [4, 3]]);
assert.equal(expectMoment(changing, 'turning', 3).title, '领先易主',
  'a second takeover is more significant than breaking a late tie without a lead change');
const late = race([[0, 0], [1, 0], [1, 2], [2, 2], [2, 3]]);
assert.equal(expectMoment(late, 'turning', 4).title, '打破并列');
const noOpponent = { ...swing, players: swing.players.slice(0, 1),
  steps: swing.steps.map(s => ({ ...s, players: s.players.slice(0, 1) })) };
for (const modeId of [1, 2, 3, 5, 8, 11]) {
  assert.deepEqual(findReplayMoments({ ...noOpponent, meta: { ...noOpponent.meta, modeId } }), []);
}

const mission = report([step(1, 'round'), step(2, 'mission')], {
  missions: [{
    id: 1, title: '修复桥梁', isMonsterMission: false, progress: 3, total: 3,
    appearedRound: 1, completedRound: 2, damageByPlayer: {},
  }],
});
mission.meta.modeId = 4;
mission.meta.modeName = '合作挑战';
expectMoment(mission, 'turning', 1, 'round');
const objectives = { ...mission, steps: [step(1), step(2, 'round'),
  { ...step(2, 'mission'), title: '任务完成：修复桥梁' },
  { ...step(2, 'mission'), title: '新任务：封锁入口' }] };
expectMoment(objectives, 'turning', 2, 'step');
const several = {
  ...objectives, missions: [...mission.missions, { ...mission.missions[0], id: 2, title: '修复栅栏' }],
  steps: [...objectives.steps, { ...step(2, 'mission'), title: '任务完成: 修复栅栏' },
    { ...step(2, 'mission'), title: '任务完成：未核实的任务' }],
};
assert.match(expectMoment(several, 'turning', 4, 'step').detail, /修复栅栏/);
objectives.steps[2].title = '任务出现：修复桥梁';
expectMoment(objectives, 'turning', 1, 'round');

for (const [appearedRound, completedRound] of [[2, 1], [1, 3], [1.5, 2], [-1, 2]]) {
  const impossible = { ...mission, missions: [{ ...mission.missions[0], appearedRound, completedRound }] };
  assert.deepEqual(findReplayMoments(impossible), []);
  assert.deepEqual(findReplayMoments(checkReplayReport(impossible)), []);
}
const mixed = { ...mission, missions: [
  { ...mission.missions[0], title: '已核实', completedRound: 1 },
  { ...mission.missions[0], title: '发生在未来', appearedRound: 3 },
] };
assert.match(expectMoment(mixed, 'turning', 0, 'round').detail, /已核实/);

// Keep the same combat and star snapshots across modes. In co-op a change
// of star leader must never be treated as a victory over another player.
const payment = {
  round: 1, index: 1, stepIndex: 100, source: '远程商店代付',
  fromPid: b.id, toPid: a.id, fromLabel: b.label, toLabel: a.label, fromName: '', toName: '', amount: 5,
};
const team = report([
  step(1, 'round', [0, 2, 0, 0]),
  { ...step(1, 'transfer', [0, 2, 0, 0]), actorPid: b.id, targetPid: a.id, title: 'P2 → P1 5 星币', detail: '远程商店代付' },
  step(2, 'round', [2, 2, 0, 0]),
  { ...step(2, 'mission', [2, 2, 0, 0]), title: '任务完成：击倒大盗' },
  step(3, 'star', [3, 2, 0, 0]),
], {
  players: roster.map((p, i) => ({
    ...p, rank: i + 1, totalDamage: [80, 6, 14, 0][i], pkDamageMax: i ? 0 : 55,
    treatmentScore: i === 3 ? 17 : 0, killCount: i === 0 ? 3 : 0,
    bossDamage: [30, 0, 5, 0][i], finalKillBoss: i === 2,
  })),
  roundTrends: [[55, 0, 0, 0], [60, 2, 4, 0], [80, 6, 14, 0]].map((values, i) => ({
    round: i + 1, players: Object.fromEntries(roster.map((p, j) =>
      [p.id, trend(i + 1, values[j], j ? 0 : 3).players[a.id]])),
  })),
  roundEconomy: [[-5, 5, 0, 0], [10, -5, 4, 0], [1, 0, 0, 0]].map((values, i) => ({
    round: i + 1, label: '', players: Object.fromEntries(roster.map((p, j) =>
      [p.id, { ...economy.roundEconomy[0].players[a.id], net: values[j] }])),
  })),
  missions: [{ ...mission.missions[0], title: '击倒大盗', isMonsterMission: true,
    damageByPlayer: { [a.id]: 5, [b.id]: 0, [roster[2].id]: 4, anonymous: 30 } }],
  transfers: [payment, { ...payment, index: 2, amount: 12, source: '角色技能转账', round: 2 }],
});
team.meta.modeId = 4;
team.meta.win = false;
const initialTeam = structuredClone(team);
const teamMoments = findReplayMoments(team);
// A payment and a separate skill gift remain reviewable, but neither proves
// that this donor repeatedly helped a carry upgrade.
assert.equal(analyzeReplayTransfers(team).reviews.size, 2);
assert.deepEqual(replayEventTargets(team).get(payment), { position: 1, precision: 'step' });
assert.deepEqual(teamMoments.map(m => [m.kind, m.stepIndex, m.precision, momentParticipants(m, team.players)]), [
  ['teamEconomy', 2, 'round', '帕露南 +10 星币、芬妮 -5 星币、阿兰娜 +4 星币、小町 0 星币'],
  ['turning', 3, 'step', '任务伤害 · 帕露南 5 点、阿兰娜 4 点'],
  ['teamDamage', 4, 'round', '帕露南 20 点、芬妮 4 点、阿兰娜 10 点'],
]);
assert.deepEqual(teamMoments.map(m => m.detail), ['团队净经济 +9 星币', '击倒大盗', '3 人合计造成 34 点伤害']);
assert.deepEqual(cooperativeContributions(team), ['治疗量 小町 17 点', '2 人对 BOSS 造成 35 点伤害', 'BOSS 最后一击 · 阿兰娜']);
assert.ok(teamMoments.every(m => !m.player && !/夺冠|最强|最高|反超|翻盘|通关|治疗/.test(m.title + m.detail)));
for (const m of teamMoments) {
  const share = buildReplayShare(team, m.stepIndex, m.precision === 'round')!;
  assert.equal(share.roundOnly, m.precision === 'round');
  assert.equal(resolveReplayStep(team, new URL(share.url).searchParams).index, m.stepIndex);
}
assert.deepEqual(team, initialTeam, 'selection leaves the original report intact');
const reversed = { ...team, players: [...team.players].reverse(), transfers: [...team.transfers].reverse(),
  roundTrends: [...team.roundTrends].reverse(), roundEconomy: [...team.roundEconomy].reverse() };
assert.deepEqual(findReplayMoments(reversed), teamMoments);
assert.deepEqual(findReplayMoments(checkReplayReport(team)), teamMoments);
for (const modeId of [4, 9, 12]) {
  const coop = { ...team, meta: { ...team.meta, win: true, modeId } };
  assert.equal(replayPerspective(modeId, coop.players.length), modeId === 9 ? '合作练习' : '合作通关');
  assert.deepEqual(findReplayMoments(coop), teamMoments);
}
for (const modeId of [1, 3, 7, 11, 6, 10, 13, 999]) {
  const otherMode = { ...team, meta: { ...team.meta, modeId } };
  const moments = findReplayMoments(otherMode);
  assert.ok(moments.every(m => !m.participants));
  assert.doesNotMatch(moments.map(m => m.title).join(), /合力|团队|队友|队内/);
  assert.deepEqual(cooperativeContributions(otherMode), []);
  assert.equal(moments.some(m => m.kind === 'comeback'), modeId === 1 || modeId === 3);
  if ([1, 3, 7, 11].includes(modeId)) {
    assert.ok(moments.some(m => m.kind === 'damage' && m.player?.id === a.id));
    assert.ok(moments.some(m => m.kind === 'multi' && m.detail.includes('怪物')));
    assert.ok(moments.every(m => !m.detail.includes('大盗')));
  }
}
assert.ok(findReplayMoments({ ...team, players: [a] }).every(m => !m.participants));
assert.equal(stepKindMeta('transfer').label, '转账');
assert.equal(stepKindMeta('init').label, '对局开始');
assert.equal(stepKindMeta('turn').label, '角色行动');
assert.equal(stepKindMeta('constructor').label, '其他事件');
assert.match(emptyEventText('battle', team), /未记录独立战斗步骤.*伤害走势/);
assert.doesNotMatch(emptyEventText('battle', report([])), /没有.*战斗|查看伤害走势/);
assert.doesNotMatch(emptyEventText('mission', team), /战斗/);
for (const s of ['卡牌商店代付', ' 远程商店代付 ', '代付']) assert.ok(isReplayPayment(s));
for (const s of ['角色技能转账', '未代付', '代付机会', undefined]) assert.ok(!isReplayPayment(s));
const justSkill = { ...team, transfers: team.transfers.slice(1) };
assert.ok(!findReplayMoments(justSkill).some(m => m.kind === 'support'));
assert.deepEqual(replayEventTargets(justSkill).get(justSkill.transfers[0]), { position: 2, precision: 'round' });
assert.equal(analyzeReplayTransfers(justSkill).reviews.get(justSkill.transfers[0])?.positive, false);
assert.ok(!findReplayMoments({ ...team, transfers: [
  { ...payment, toPid: b.id }, { ...payment, fromPid: 'unknown' }, { ...payment, amount: 0 },
  { ...payment, amount: -1 }, { ...payment, round: 99 },
] }).some(m => m.kind === 'support'));

// Missing counters cannot be treated as zero. A single player's high damage
// does not prove a coordinated attack. An HP change cannot identify a healer.
const sparseTeam = structuredClone(team);
delete sparseTeam.roundTrends[1].players[b.id];
delete sparseTeam.roundEconomy[1].players[b.id];
sparseTeam.roundEconomy.pop();
sparseTeam.steps[0].players[1].hp = 1;
sparseTeam.players.forEach(p => { p.treatmentScore = 0; p.finalKillBoss = true; });
Reflect.deleteProperty(sparseTeam.players[0], 'bossDamage');
assert.deepEqual(findReplayMoments(sparseTeam).map(m => m.kind), ['turning']);
assert.deepEqual(cooperativeContributions(sparseTeam), []);
const repeated = structuredClone(team);
repeated.missions.push({ ...repeated.missions[0], id: 2, damageByPlayer: { [b.id]: 3 } });
assert.equal(expectMoment(repeated, 'turning', 3).participants, undefined, 'ambiguous mission contributors');

// The last mission may be a minor solo objective. Confirmed collaboration
// beats either a later solo task or a later team task with no matching step.
const later = { ...team.missions[0], id: 2, completedRound: 3, title: '修复桥梁', isMonsterMission: false };
const priorities = { ...team, missions: [later, ...team.missions],
  steps: [...team.steps, { ...step(3, 'mission'), title: '任务完成：修复桥梁' }] };
assert.equal(expectMoment(priorities, 'turning', 3).detail, '击倒大盗');
const onlyRound = { ...priorities, steps: team.steps.map(s => s.kind === 'mission' ? step(2, 'move') : s)
  .concat(priorities.steps.slice(-1)) };
assert.equal(expectMoment(onlyRound, 'turning', 2, 'round').detail, '击倒大盗');
const fullyLocated = { ...priorities, missions: [{ ...later, isMonsterMission: true }, ...team.missions] };
assert.equal(expectMoment(fullyLocated, 'turning', 5).detail, '修复桥梁');
const short = { ...team, missions: [...team.missions, { ...later, isMonsterMission: true, progress: 2 }] };
assert.equal(expectMoment(checkReplayReport(short), 'turning', 3).detail, '击倒大盗');
const duplicateTask = checkReplayReport({ ...team, missions: [...team.missions, { ...team.missions[0] }] });
assert.deepEqual(findReplayMoments(duplicateTask), teamMoments);

// Compute both peaks even when the first record of that round has another event.
const both = structuredClone(team);
both.roundEconomy[2].players[a.id].net = 135;
const combined = expectMoment(both, 'teamBurst', 4);
assert.equal(combined.detail, '3 人合计造成 34 点伤害 · 团队净经济 +135 星币');
assert.equal(momentParticipants(combined, both.players),
  '帕露南 20 点 · +135 星币、芬妮 4 点 · 0 星币、阿兰娜 10 点 · 0 星币、小町 0 点 · 0 星币');
const distinctRoles = structuredClone(both);
distinctRoles.roundEconomy[2].players[a.id].net = -2;
distinctRoles.roundEconomy[2].players[roster[3].id].net = 52;
const combinedRoles = expectMoment(distinctRoles, 'teamBurst', 4);
assert.equal(combinedRoles.detail, '3 人合计造成 34 点伤害 · 团队净经济 +50 星币');
assert.equal(momentParticipants(combinedRoles, distinctRoles.players),
  '帕露南 20 点 · -2 星币、芬妮 4 点 · 0 星币、阿兰娜 10 点 · 0 星币、小町 0 点 · +52 星币');
assert.deepEqual(combinedRoles.participants?.map(p => p.label), ['P1', 'P2', 'P3', 'P4']);
assert.deepEqual(expectMoment({ ...distinctRoles, players: [...distinctRoles.players].reverse() }, 'teamBurst', 4), combinedRoles);
assert.ok(!findReplayMoments(both).some(m => m.kind === 'teamEconomy' || m.kind === 'teamDamage'));
const coLocated = { ...both, missions: [later], steps: [...both.steps.slice(0, 4), priorities.steps[5]] };
expectMoment(coLocated, 'turning', 4, 'step');
expectMoment(coLocated, 'teamBurst', 4);
const conflictSource = structuredClone(team);
conflictSource.steps[1].detail = '角色技能转账';
conflictSource.transfers = [payment];
assert.ok(!findReplayMoments(conflictSource).some(m => m.kind === 'support'));
assert.deepEqual(replayEventTargets(conflictSource).get(payment), { position: 0, precision: 'round' });
for (const source of ['未代付', '代付机会', '转账失败', '取消转账', '已撤销', '未知来源', '']) {
  const fake = { ...payment, source, amount: 99 };
  assert.ok(!findReplayMoments({ ...team, transfers: [fake] }).some(m => m.kind === 'support'));
  const skill = { ...payment, source: '角色技能转账' };
  const ledger = recordedTransfers({ ...team, transfers: [fake, skill],
    transferSummary: { ...team.transferSummary, count: 2, totalGold: 104 } });
  assert.deepEqual(ledger, { rows: [skill], count: 1, total: 5, omitted: 1 });
  const actual = { ...conflictSource, transfers: [fake, skill] };
  assert.ok(!findReplayMoments(actual).some(m => m.kind === 'support'));
  const { reviews } = analyzeReplayTransfers(actual);
  assert.ok(!reviews.has(fake));
  assert.equal(reviews.get(skill)?.title, '技能转账');
  assert.equal(reviews.get(skill)?.positive, false);
  assert.deepEqual(replayEventTargets(actual).get(skill), { position: 1, precision: 'step' });
}
const mismatch = { ...conflictSource, transfers: [{ ...payment, amount: 99 }, { ...payment, source: '角色技能转账' }] };
const targets = replayEventTargets(mismatch);
assert.deepEqual(targets.get(mismatch.transfers[0]), { position: 0, precision: 'round' });
assert.deepEqual(targets.get(mismatch.transfers[1]), { position: 1, precision: 'step' });
assert.ok(!findReplayMoments(mismatch).some(m => m.kind === 'support'));

const shortRoster = checkReplayReport({ ...team, players: team.players.slice(0, 2) });
assert.ok(!findReplayMoments(shortRoster).some(m => m.kind.startsWith('team')));
assert.ok(!cooperativeContributions(shortRoster).some(note => /boss/i.test(note)));
const extraTeam = checkReplayReport({ ...team, steps: [...team.steps, outside] });
assert.deepEqual(findReplayMoments(extraTeam), teamMoments);
assert.deepEqual(cooperativeContributions(extraTeam), cooperativeContributions(team));
// A seat remains identifiable on the board, the tile and the hand panel,
// regardless of its position in that tile or the list of snapshots.
const seats = boardSeats(shortRoster);
assert.equal(seats.get(a.id)?.label, 'P1');
assert.equal(seats.get(roster[2].id)?.label, '临1');
assert.equal(seats.get(roster[3].id)?.label, '临2');
assert.equal(seats.get(roster[2].id)?.color, TEMP_SEAT_COLOR);
assert.equal(seats.get(roster[2].id)?.player, undefined);
assert.notEqual(seats.get(roster[2].id)?.color, seats.get(a.id)?.color);
const collision = boardSeats({ ...shortRoster, players: [{ ...a, label: '临1' }, b] });
assert.equal(collision.get(roster[2].id)?.label, '临2');
assert.equal(new Set([...collision.values()].map(s => s.label)).size, 4);
const renamed = checkReplayReport({ ...team, players: team.players.map(p => ({ ...p, label: p.slot === 3 ? ' ' : 'P1' })) });
assert.deepEqual([renamed.transfers[0].fromLabel, renamed.transfers[0].toLabel], ['P2', 'P1']);
assert.equal(momentParticipants(expectMoment(renamed, 'turning', 3, 'step'), renamed.players),
  '任务伤害 · 帕露南 5 点、阿兰娜 4 点');
const mirrors = structuredClone(team);
mirrors.players[3].heroId = mirrors.players[0].heroId;
assert.equal(momentParticipants(expectMoment(mirrors, 'turning', 3, 'step'), mirrors.players),
  '任务伤害 · 帕露南（1 号位） 5 点、阿兰娜 4 点');
assert.match(cooperativeContributions(mirrors)[0], /帕露南（4 号位）/);
mirrors.players[3].label = '临时别名';
assert.match(cooperativeContributions(mirrors)[0], /帕露南（同名 2）/);
mirrors.players[0].heroId = 9876543;
mirrors.players[0].label = '临时别名';
const masked = momentParticipants(expectMoment(mirrors, 'turning', 3, 'step'), mirrors.players);
assert.doesNotMatch(masked, /9876543|临时别名|玩家1|角色1|seat-1/);
assert.match(masked, /未识别角色 5 点/);

// Two different carries reach their first star with help from the same
// donor. Only the complete replay can substantiate this shared highlight.
{
  const steps = [step(1, 'init')];
  const transfers: ReplayAnalysisReport['transfers'] = [];
  const economyEvents: NonNullable<ReplayAnalysisReport['economyEvents']> = [];
  for (const seat of [1, 2, 3]) steps[0].players[seat].gold = 10;
  steps[0].players[1].gold = 25;
  for (const [round, seat] of [[1, 2], [2, 3]]) {
    const recipient = roster[seat];
    const paid = { ...structuredClone(steps[steps.length - 1]), round, index: steps.length, kind: 'transfer',
      actorPid: b.id, targetPid: recipient.id, title: 'P2 → ' + recipient.label + ' 5 星币', detail: payment.source };
    paid.players[1].gold -= 5;
    paid.players[seat].gold += 5;
    transfers.push({ ...payment, round, index: round, stepIndex: steps.length - 1,
      toPid: recipient.id, toLabel: recipient.label });
    const upgraded = { ...structuredClone(paid), index: steps.length + 1, kind: 'chip',
      actorPid: recipient.id, title: '选择筹码', detail: '来源：升 1 星' };
    upgraded.players[seat].stars = 1;
    upgraded.players[seat].gold = 0;
    steps.push(paid, upgraded);
    economyEvents.push(
      { round, pid: b.id, peerPid: recipient.id, kind: 'transfer_out', delta: -5, gold: paid.players[1].gold },
      { round, pid: recipient.id, peerPid: b.id, kind: 'transfer_in', delta: 5, gold: 15 },
      { round, pid: recipient.id, kind: 'star', delta: -15, gold: 0, stars: 1 },
    );
  }
  const funded = checkReplayReport(report(steps, { meta: { ...team.meta, rounds: 2 }, transfers, economyEvents }));
  const single = { ...funded, steps: funded.steps.slice(0, 3), transfers: funded.transfers.slice(0, 1),
    economyEvents: funded.economyEvents!.slice(0, 3) };
  assert.ok(analyzeReplayTransfers(single).reviews.get(single.transfers[0])?.positive);
  assert.ok(!findReplayMoments(single).some(m => m.kind === 'support'));
  const m = expectMoment(funded, 'support', 1, 'step');
  assert.equal(m.title, '全局升星支援');
  assert.equal(m.player?.id, b.id);
  assert.match(m.detail, /2 笔代付 10 星币.*阿兰娜、小町.*升星 2 次/);
  const reordered = { ...funded, transfers: [...funded.transfers].reverse() };
  assert.deepEqual(expectMoment(reordered, 'support', 1, 'step'), m);
  const params = new URL(buildReplayShare(funded, m.stepIndex, false, 'support')!.url).searchParams;
  assert.equal(params.get('history'), 'off');
  assert.match(params.get('support')!, /^1\.[0-9a-z]{1,7}$/);
  assert.equal(params.toString(), new URL(buildReplayShare(reordered, 1, false, 'support')!.url).searchParams.toString());
  assert.deepEqual(resolveReplayStep(funded, params, findReplayMoments(funded)), { index: 1, notice: '' });
  assert.match(resolveReplayStep(single, params, findReplayMoments(single)).notice, /无法确认.*支援/);

  // Only the second payment changes. The first step is still a valid
  // standalone link, but it no longer proves the same support highlight.
  const changed = structuredClone(funded);
  changed.transfers[1].amount++;
  changed.steps[3].title = changed.steps[3].title.replace('5 星币', '6 星币');
  for (const s of changed.steps.slice(3)) {
    s.players[1].gold--;
    s.players[3].gold++;
  }
  const entries = changed.economyEvents!;
  entries[3].delta--;
  entries[3].gold--;
  entries[4].delta++;
  entries[4].gold++;
  entries[5].gold++;
  assert.match(expectMoment(changed, 'support', 1).detail, /11 星币/);
  const ordinary = new URL(buildReplayShare(funded, 1)!.url).searchParams;
  assert.equal(ordinary.has('support'), false);
  assert.deepEqual(resolveReplayStep(changed, ordinary), { index: 1, notice: '' });
  const tactical = { ...single, players: single.players.map((p, i) => ({ ...p, heroId: [101, 307, 305, 126][i] })) };
  assert.equal(expectMoment(tactical, 'support', 1).title, '辅助首星到手');
  assert.equal(momentParticipants(expectMoment(tactical, 'support', 1), tactical.players), '二阶堂希罗 → 远野汉娜');
  const legacy = new URLSearchParams(params);
  legacy.delete('support');
  for (const different of [changed, tactical]) {
    const moments = findReplayMoments(different);
    const stale = resolveReplayStep(different, params, moments);
    assert.equal(stale.index, 0);
    assert.match(stale.notice, /无法确认.*支援/);
    const old = resolveReplayStep(different, legacy, moments);
    assert.equal(old.index, 1);
    assert.match(old.notice, /旧链接.*转账.*无法确认/);
  }
  const moved = { ...funded, steps: [step(1, 'round'), ...funded.steps] };
  assert.equal(resolveReplayStep(moved, params, findReplayMoments(moved)).index, 2);

  // Stable seat identities survive new player IDs, roster order and private hands.
  const anonymous = structuredClone(funded);
  const alias = (id: string) => 'private-' + id;
  for (const p of anonymous.players.reverse()) {
    p.id = alias(p.id);
    p.nick = 'private nick';
  }
  for (const s of anonymous.steps) {
    s.actorPid = alias(s.actorPid);
    s.targetPid = alias(s.targetPid);
    for (const p of s.players.reverse()) {
      p.pid = alias(p.pid);
      p.cards = [1234567];
    }
  }
  for (const t of anonymous.transfers) {
    t.fromPid = alias(t.fromPid);
    t.toPid = alias(t.toPid);
  }
  for (const e of anonymous.economyEvents!) {
    e.pid = alias(e.pid);
    if (e.peerPid) e.peerPid = alias(e.peerPid);
  }
  assert.equal(new URL(buildReplayShare(anonymous, 1, false, 'support')!.url).searchParams.toString(), params.toString());
}
console.log('PASS replay moments: competitive leads, co-op contributions, sparse rounds and share targets');
