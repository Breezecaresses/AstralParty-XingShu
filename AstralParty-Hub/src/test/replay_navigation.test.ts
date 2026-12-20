import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import {
  playbackTargets, recordedTransfers, replayEventTargets, replayRoundPositionLabel, roundStarts, tileLabel,
  transferParticipants, transferSummaryNotice, updateBoardDisplay,
} from '../pages/player/replay/replayNavigation.ts';
import type {
  ReplayAnalysisReport, ReplayChipEvent, ReplayPlayerReport, ReplayStep, ReplayTransferEvent, ReplayTransferOpportunity,
} from '../shared/webCloudClient.ts';

function step(index: number, kind: string, fields: Partial<ReplayStep> = {}): ReplayStep {
  return {
    index, kind, round: 2, actorPid: 'a', targetPid: '', title: '', detail: '',
    players: [], monsters: [], ...fields,
  };
}
function chip(order: number, name: string, pid = 'a'): ReplayChipEvent {
  return {
    round: 2, pid, order, chosenId: order, chosen: { id: order, name },
    playerLabel: pid, playerName: pid, source: '', rerollCount: 0, pools: [],
  };
}
function payment(index: number, stepIndex: number, amount = 5, toPid = 'b'): ReplayTransferEvent {
  return {
    index, stepIndex, round: 2, fromPid: 'a', toPid, amount, fromLabel: 'A', fromName: 'a',
    toLabel: 'B', toName: 'b', source: '远程商店代付',
  };
}
function opportunity(roll: number, fromNode: number, isRemote = false): ReplayTransferOpportunity {
  return {
    round: 2, pid: 'a', playerLabel: 'A', playerName: 'a', gold: 7, roll, fromNode,
    reachableShops: [], paid: false, transferred: false, missedShop: false, openedShop: false, isRemote,
  };
}
function targets(steps: ReplayStep[], fields: {
  transfers?: ReplayTransferEvent[]; chips?: ReplayChipEvent[]; opportunities?: ReplayTransferOpportunity[];
}) {
  return replayEventTargets({
    steps, transfers: fields.transfers || [], chipEvents: fields.chips || [],
    transferSummary: {
      count: 0, totalGold: 0, missedCount: 0, opportunityCount: 0, opportunities: fields.opportunities || [],
    },
  });
}
const exact = (position: number) => ({ position, precision: 'step' });
const start = { position: 0, precision: 'round' };

// Two choices in the same round, interleaved seats, non-contiguous step IDs and session-wide order.
const one = chip(4, '循环往复');
const two = chip(5, '招财');
const other = chip(3, '招财', 'b');
const chips = [two, other, one];
const options = [
  step(40, 'round'),
  step(54, 'chip', { title: 'P1 选择筹码「循环往复」' }),
  step(60, 'chip', { actorPid: 'b', title: 'P2 选择筹码「招财」' }),
  step(70, 'chip', { title: 'P1 选择筹码「招财」' }),
];
const selected = targets(options, { chips });
assert.deepEqual(selected.get(one), exact(1));
assert.deepEqual(selected.get(other), exact(2));
assert.deepEqual(selected.get(two), exact(3));
const inconsistentChip = { ...one, chosenId: 99 };
assert.deepEqual(targets(options, { chips: [inconsistentChip, two] }).get(inconsistentChip), start);
const repeatedChoice = { ...one };
const sameOptions = [options[0], options[1], { ...options[1], index: 60 }];
const repeatedTargets = targets(sameOptions, { chips: [one, repeatedChoice] });
assert.deepEqual(repeatedTargets.get(one), start);
assert.deepEqual(repeatedTargets.get(repeatedChoice), start);
assert.deepEqual(chips, [two, other, one], 'UI filtering must not change the report order');
assert.deepEqual(targets(options.slice(0, 3), { chips }).get(two), start);
assert.deepEqual(targets([step(40, 'round'), step(54, 'chip')], { chips }).get(one), start);
assert.equal(targets([step(1, 'round', { round: 3 })], { chips }).get(one), undefined);

// A payment can refer to the movement immediately before the transfer.
const first = payment(1, 8);
const second = payment(2, 13);
const third = payment(3, 15, 5, 'c');
const transfers = [second, third, first];
const paidStep = { targetPid: 'b', title: 'P1 远野汉娜 → P4 二阶堂希罗 5 星币', detail: '远程商店代付' };
const payments = [
  step(5, 'round'), step(8, 'move'), step(9, 'transfer', paidStep),
  step(13, 'move'), step(14, 'transfer', paidStep),
  step(15, 'transfer', { ...paidStep, targetPid: 'c', title: 'A → C 5 星币' }),
];
const paid = targets(payments, { transfers });
assert.deepEqual(paid.get(first), exact(2));
assert.deepEqual(paid.get(second), exact(4));
assert.deepEqual(paid.get(third), exact(5));
assert.deepEqual(targets(payments, { transfers: [second] }).get(second), exact(4));
const wrongAmount = payment(1, 9, 8);
assert.deepEqual(targets(payments, { transfers: [wrongAmount] }).get(wrongAmount), start);
const ambiguous = payment(1, -1);
assert.deepEqual(targets(payments, { transfers: [ambiguous] }).get(ambiguous), start);
const repeated = payment(2, -1);
const same = targets(payments, { transfers: [ambiguous, repeated] });
assert.deepEqual(same.get(ambiguous), start);
assert.deepEqual(same.get(repeated), start);

// A preceding-frame offset can itself point at a transfer. Resolve all
// four indexing conventions consistently, even with shuffled rows.
const consecutive = [step(70, 'init'), step(71, 'transfer', paidStep), step(72, 'transfer', paidStep)];
for (const [a, b] of [[0, 1], [1, 2], [70, 71], [71, 72]]) {
  const firstPay = payment(1, a);
  const secondPay = payment(2, b);
  const group = targets(consecutive, { transfers: [secondPay, firstPay] });
  assert.deepEqual(group.get(firstPay), exact(1));
  assert.deepEqual(group.get(secondPay), exact(2));
}
const partial = payment(2, 1);
assert.deepEqual(targets(consecutive, { transfers: [partial] }).get(partial), start);
const duplicateIds = [step(70, 'round'), step(1, 'transfer', paidStep), step(80, 'move'), step(1, 'transfer', paidStep)];
assert.deepEqual(targets(duplicateIds, { transfers: [partial] }).get(partial), start, 'ambiguous frame ID vetoes exact array position');
const pair = [payment(1, 1), payment(2, 2)];
const opposite = targets([step(70, 'round'), step(2, 'transfer', paidStep), step(1, 'transfer', paidStep)], { transfers: pair });
for (const t of pair) assert.deepEqual(opposite.get(t), start, 'two valid but incompatible conventions');

// Keep one copy of a repeated wire row, without merging genuine repeated
// payments. The raw report (including its original summary) stays intact.
const row = payment(1, 0);
const next = payment(2, 1);
const input = {
  meta: { rounds: 2 }, transfers: [row, { ...row }, next],
  transferSummary: { count: 0, totalGold: 0, opportunities: [] },
} as unknown as ReplayAnalysisReport;
const before = JSON.stringify(input);
const details = recordedTransfers(input);
assert.deepEqual(details, { count: 2, total: 10, rows: [row, next], omitted: 0, duplicates: 1 });
assert.match(transferSummaryNotice(input.transferSummary, details)!, /0 笔、0 星币.*不一致/);
assert.equal(transferSummaryNotice({ count: 2, totalGold: 10 }, details), undefined);
assert.equal(transferSummaryNotice({}, details), undefined);
assert.match(transferSummaryNotice({ count: -1 }, details)!, /无效/);
const noRows = recordedTransfers({ ...input, transfers: [] });
assert.equal(noRows.count, 0);
assert.equal(noRows.total, 0);
assert.match(transferSummaryNotice({ count: 1, totalGold: 5 }, noRows)!, /1 笔、5 星币.*未找到/);
const noIds = { ...row, index: undefined, stepIndex: undefined } as unknown as ReplayTransferEvent;
assert.equal(recordedTransfers({ ...input, transfers: [noIds, { ...noIds }] }).count, 2);
const noSummary = { ...input, transferSummary: { opportunities: [] } as unknown as ReplayAnalysisReport['transferSummary'] };
assert.deepEqual(recordedTransfers(noSummary), details);
const dupeTargets = targets(consecutive, { transfers: input.transfers });
assert.deepEqual(dupeTargets.get(row), exact(1));
assert.deepEqual(dupeTargets.get(next), exact(2));
assert.equal(JSON.stringify(input), before);

// Stale or missing wire names on either kind of row never change identity.
const identities = transferParticipants({
  players: [{ id: 'a', label: 'P1', heroName: '远野汉娜', heroId: 305, slot: 1 },
    { id: 'b', label: 'P2', heroName: '', heroId: 307, slot: 2 }] as ReplayPlayerReport[],
  steps: [step(70, 'init', { players: [{ pid: 'missing' }] as ReplayStep['players'] })],
});
assert.equal(identities.get(row.fromPid)?.name, 'P1 远野汉娜');
assert.equal(identities.get(opportunity(3, 5).pid)?.name, 'P1 远野汉娜');
assert.equal(identities.get(row.toPid)?.name, 'P2 二阶堂希罗');
assert.equal(identities.get('missing')?.name, '临1 未列入结算');

// Equal amounts and seats cannot make a skill, a local purchase and a remote payment interchangeable.
const skill = { ...first, source: '角色技能转账' };
const shop = { ...second, source: '卡牌商店代付' };
const remotePayment = { ...ambiguous, source: ' 远程商店代付 ' };
const mixed = [
  step(5, 'round'), step(9, 'transfer', paidStep),
  step(12, 'transfer', { ...paidStep, detail: '卡牌商店代付' }),
  step(15, 'transfer', { ...paidStep, detail: '角色技能转账' }),
];
const located = targets(mixed, { transfers: [skill, shop, remotePayment] });
assert.deepEqual(located.get(remotePayment), exact(1));
assert.deepEqual(located.get(shop), exact(2));
assert.deepEqual(located.get(skill), exact(3));
for (const change of [
  { detail: '' }, { detail: '角色技能转账' }, { detail: '卡牌商店代付' }, { detail: '未代付' },
  { title: '' }, { title: 'A → B' }, { title: 'A → B 15 星币' }, { title: 'A → B -5 星币' },
  { title: 'A → B 1.5 星币' }, { title: 'A → B 5 星币券' }, { actorPid: 'b' }, { targetPid: 'c' },
]) {
  const steps = [step(5, 'round'), step(8, 'transfer', { ...paidStep, ...change })];
  assert.deepEqual(targets(steps, { transfers: [first] }).get(first), start, JSON.stringify(change));
}
for (const source of ['', '代付机会', undefined]) {
  const missing = { ...first, source: source as string };
  assert.deepEqual(targets(mixed, { transfers: [missing] }).get(missing), start);
}
const duplicateHint = { ...second, stepIndex: first.stepIndex };
const conflict = targets(payments, { transfers: [first, duplicateHint] });
assert.deepEqual(conflict.get(first), start);
assert.deepEqual(conflict.get(duplicateHint), start);
const unrelated = payments.map(s => s.index === 8 ? step(8, 'chip') : s);
assert.deepEqual(targets(unrelated, { transfers: [first] }).get(first), start);
const otherMove = payments.map(s => s.index === 8 ? { ...s, actorPid: 'b' } : s);
assert.deepEqual(targets(otherMove, { transfers: [first] }).get(first), start);
const colliding = payments.map(s => s.index === 14 ? { ...s, index: 2 } : s);
const atTwo = payment(1, 2);
assert.deepEqual(targets(colliding, { transfers: [atTwo] }).get(atTwo), start,
  'an array index and a different action ID must not both claim the same event');

// Only some rolls lead to transfer opportunities. Match both the dice and starting tile.
const rollA = opportunity(3, 16);
const rollB = opportunity(1, 19);
const remote = opportunity(0, 0, true);
const rolls = [
  step(100, 'round'), step(101, 'card'),
  step(102, 'roll', { title: 'P1 掷出 3 点', detail: '当前第 2 格 · 星币 5' }),
  step(103, 'roll', { title: 'P1 掷出 3 点', detail: '当前第 16 格 · 星币 7' }),
  step(107, 'shop', { title: '普通商店' }),
  step(108, 'roll', { title: 'P1 掷出 1 点', detail: '当前第 19 格 · 星币 7' }),
  step(113, 'shop', { title: '远程商店' }),
];
const chances = targets(rolls, { opportunities: [rollB, remote, rollA] });
assert.deepEqual(chances.get(rollA), exact(3));
assert.deepEqual(chances.get(rollB), exact(5));
assert.deepEqual(chances.get(remote), exact(6));
assert.deepEqual(targets(rolls.slice(0, 6), { opportunities: [remote] }).get(remote), start);
assert.deepEqual(targets([...rolls, rolls[3]], { opportunities: [rollA] }).get(rollA), start);

// Two remote visits by one actor can arrive in the reverse order. A count
// match alone cannot justify pairing either visit with a particular payment.
const visit = (gold: number, node = 2): ReplayStep => step(100 + gold, 'shop', {
  title: 'P1 远程商店', players: [{ pid: 'a', gold, node } as ReplayStep['players'][number]],
});
const early = { ...remote, fromNode: 2, gold: 1 };
const late = { ...remote, fromNode: 2, gold: 10, paid: true };
const visits = [rolls[0], visit(1), visit(10)];
const remoteTargets = targets(visits, { opportunities: [late, early] });
assert.deepEqual(remoteTargets.get(early), exact(1));
assert.deepEqual(remoteTargets.get(late), exact(2));
assert.deepEqual(targets(visits, { opportunities: [late] }).get(late), exact(2));
assert.deepEqual(targets([rolls[0], visit(1)], { opportunities: [late] }).get(late), start);
assert.deepEqual(targets([rolls[0], visit(10, 4), visit(10)], { opportunities: [late] }).get(late), exact(2));
for (const options of [
  [rolls[0], visit(10), visit(10)], [rolls[0], visit(10), rolls[6]], [rolls[0], visit(10, 4)],
]) {
  assert.deepEqual(targets(options, { opportunities: [late] }).get(late), start);
}
assert.deepEqual(targets(visits, { opportunities: [late, { ...late }] }).get(late), start);

// Unknown roll / origin and contradictory balances cannot establish a visit.
const unknownRoll = step(1, 'roll');
for (const action of [
  unknownRoll, { ...unknownRoll, title: '掷出 3 点' }, { ...unknownRoll, detail: '当前第 16 格' },
  { ...rolls[3], detail: '当前第 16 格 · 星币 5' }, { ...rolls[3], players: visit(7, 18).players },
]) {
  assert.deepEqual(targets([rolls[0], action], { opportunities: [rollA] }).get(rollA), start);
}
const secondRoll = { ...rollA, gold: 12 };
const taggedRolls = [rolls[0], rolls[3], { ...rolls[3], detail: '当前第 16 格 · 星币 12' }];
const rollTargets = targets(taggedRolls, { opportunities: [secondRoll, rollA] });
assert.deepEqual(rollTargets.get(rollA), exact(1));
assert.deepEqual(rollTargets.get(secondRoll), exact(2));
assert.deepEqual(targets([rolls[0], rolls[3], rolls[3]], { opportunities: [rollA, { ...rollA }] }).get(rollA), start);
const noText = { ...rolls[3], detail: '', players: visit(7, 16).players };
assert.deepEqual(targets([rolls[0], noText], { opportunities: [rollA] }).get(rollA), exact(1));
const afterEnd = replayEventTargets({
  meta: { rounds: 1 }, steps: rolls, chipEvents: [], transfers: [],
  transferSummary: { count: 0, totalGold: 0, missedCount: 0, opportunityCount: 1, opportunities: [rollA] },
});
assert.equal(afterEnd.has(rollA), false);

// Boundary controls cannot wrap, including the middle of the final round.
const starts = roundStarts([{ round: 1 }, { round: 1 }, { round: 4 }, { round: 4 }, { round: 4 }]);
assert.equal(replayRoundPositionLabel(step(7, 'round')), '轮初');
assert.equal(replayRoundPositionLabel(step(0, 'init', { round: 1 })), '轮初');
assert.equal(replayRoundPositionLabel(step(7, 'init')), '首条记录');
assert.equal(replayRoundPositionLabel(step(7, 'transfer')), '首条记录');
assert.equal(replayRoundPositionLabel(), '首条记录');
assert.deepEqual(playbackTargets(starts, 1, 0, 5), {
  previousRound: undefined, nextRound: 2, previousStep: undefined, nextStep: 1, canPlay: true,
});
assert.deepEqual(playbackTargets(starts, 4, 3, 5), {
  previousRound: 0, nextRound: undefined, previousStep: 2, nextStep: 4, canPlay: true,
});
assert.equal(playbackTargets(starts, 4, 4, 5).nextStep, undefined);
assert.deepEqual(playbackTargets(roundStarts([{ round: 1 }]), 1, 0, 1), {
  previousRound: undefined, nextRound: undefined, previousStep: undefined, nextStep: undefined, canPlay: false,
});

// Pinning and restoring follow do not require a transition to a different step.
const following = { pinnedNodeId: null, showIds: false };
const pinZero = updateBoardDisplay(following, { type: 'tile', id: 0 });
assert.equal(pinZero.pinnedNodeId, 0);
assert.deepEqual(updateBoardDisplay(pinZero, { type: 'tile', id: 0 }), following);
const pinNext = updateBoardDisplay(pinZero, { type: 'tile', id: 5 });
const numbered = updateBoardDisplay(pinNext, { type: 'toggleIds' });
assert.deepEqual(numbered, { pinnedNodeId: 5, showIds: true });
const restored = updateBoardDisplay(numbered, { type: 'follow' });
assert.deepEqual(restored, { pinnedNodeId: null, showIds: true });
assert.deepEqual(updateBoardDisplay(restored, { type: 'follow' }), restored);
assert.deepEqual(updateBoardDisplay(restored, { type: 'toggleIds' }), following);

const tile = { id: 15, isShop: false, isHome: false };
assert.equal(tileLabel(tile, false), '');
assert.equal(tileLabel(tile, true), '15');
assert.equal(tileLabel({ ...tile, isShop: true }, false), '商');
assert.equal(tileLabel({ ...tile, isShop: true }, true), '商15');
assert.equal(tileLabel({ ...tile, isHome: true }, false), '起');

// Both web and launcher provide panel and foreground tokens for their active theme.
const css = readFileSync(new URL('../pages/player/replay/replay.css', import.meta.url), 'utf8');
const tooltip = /\.replay-chart-tooltip\s*\{([^}]*)\}/.exec(css)?.[1] || '';
assert.match(tooltip, /background:\s*var\(--bg-panel\)/);
assert.match(tooltip, /\bcolor:\s*var\(--text-primary\)/);
// The web top bar is sticky. Scroll to the tabs, with any link warning
// immediately below the anchor rather than out of view above it.
const page = readFileSync(new URL('../pages/player/ReplayAnalyzerPage.tsx', import.meta.url), 'utf8');
// Two history entries can resolve to the very same frame. Both the board and
// the jump effect need to reset even if React reuses the loaded report.
assert.match(page, /key: routeKey\s*\} = useLocation\(\)/);
assert.match(page, /const playbackKey = routeKey[^;]*loaded\?\.revision/);
assert.match(page, /<ReplayBoardView\s+key=\{playbackKey\}/);
assert.match(page, /resolveReplayStep\(report, searchParams, moments\)[^}]*\}, \[playbackKey,[^\]]*moments/);
assert.match(page, /request\.current = requestForReplayRoute\(request\.current, queryMid, privateLink\)/);
assert.match(page, /params\.set\('history', 'off'\);\s*setSearchParams\(params, \{ replace: true/);
const momentsCss = readFileSync(new URL('../pages/player/replay/replayMoments.css', import.meta.url), 'utf8');
assert.match(page, /<nav className="replay-tabs[^>]*ref=\{tabsRef\}[\s\S]*?<\/nav>\s*\{linkNotice &&/);
assert.match(momentsCss, /\.replay-tabs[^{]*\{\s*scroll-margin-block-start:\s*(?:9\d|[1-9]\d{2,})px/);
console.log('Replay navigation tests passed.');
