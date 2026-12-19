import assert from 'node:assert/strict';
import { gameCatalog } from '../shared/gameLibrary.ts';
import { checkReplayReport } from '../shared/replayReport.ts';
import type {
  ReplayAnalysisReport, ReplayEconomyEvent, ReplayStepPlayerState, ReplayTransferEvent,
} from '../shared/webCloudClient.ts';
import data from '../pages/player/replay/replayRoleData.generated.json' with { type: 'json' };
import { analyzeReplayTransfers as analyze } from '../pages/player/replay/replayTransfers.ts';
import { findReplayMoments } from '../pages/player/replay/replayMoments.ts';
import { reportObservations } from '../pages/player/replay/replayExports.ts';
import { replayEventTargets } from '../pages/player/replay/replayNavigation.ts';
import { buildReplayShare, resolveReplayStep } from '../pages/player/replay/replayLink.ts';

function game(ids = [307, 101, 308, 104], funds = [20, 10, 10, 10], stars = [0, 0, 0, 0]) {
  const players = ids.map((heroId, i) => ({
    id: 's' + i, label: 'P' + (i + 1), slot: i + 1, heroId, heroName: '角色', nick: 'private',
    totalDamage: 0, level: 50, relics: [], missedShopRounds: [],
  }));
  const r = {
    replayId: '0123456789012345', server: 'cn',
    meta: { modeId: 4, rounds: 10, mapName: '训练', version: '3.3.0', difficultyName: '', roomMode: '' },
    players, transfers: [], steps: [], transferSummary: { opportunities: [] }, missions: [],
    economyEvents: [], roundEconomy: [], roundTrends: [], highlights: [], chipEvents: [],
    board: { nodes: [], edges: [], shopNodes: [] },
  } as unknown as ReplayAnalysisReport;
  const wallet: ReplayStepPlayerState[] = players.map(({ id }, i) => ({
    pid: id, gold: funds[i], stars: stars[i], hp: 9, maxHp: 9, atk: 1, def: 1, node: 1, cards: [], relics: [],
  }));
  function frame(round: number, kind: string, a = 0, b = 0, title = '', detail = '') {
    r.steps.push({ round, kind, actorPid: players[a].id, targetPid: players[b].id,
      title, detail, players: structuredClone(wallet), monsters: [], index: r.steps.length });
  }
  function change(round: number, i: number, delta: number, kind: string, extra: Partial<ReplayEconomyEvent> = {}) {
    wallet[i].gold += delta;
    r.economyEvents!.push({ round, pid: players[i].id, delta, kind, gold: wallet[i].gold, ...extra });
  }
  function pay(round: number, a: number, b: number, amount = 5, source = '远程商店代付') {
    const from = players[a], to = players[b];
    const event: ReplayTransferEvent = {
      round, source, amount, fromPid: from.id, toPid: to.id, fromLabel: from.label, toLabel: to.label,
      fromName: from.heroName, toName: to.heroName, index: r.transfers.length + 1, stepIndex: r.steps.length - 1,
    };
    change(round, a, -amount, 'transfer_out', { peerPid: to.id });
    change(round, b, amount, 'transfer_in', { peerPid: from.id });
    r.transfers.push(event);
    frame(round, 'transfer', a, b, from.label + ' → ' + to.label + ' ' + amount + ' 星币', source);
    return event;
  }
  function star(round: number, i: number, bonus = false) {
    const cost = [15, 20, 25][wallet[i].stars];
    change(round, i, -cost, 'star', { stars: ++wallet[i].stars });
    if (bonus) change(round, i, 10, 'star_bonus');
    wallet[i].maxHp += 2;
    frame(round, 'chip', i, i, '选择筹码', '来源：升 ' + wallet[i].stars + ' 星');
  }
  frame(1, 'init');
  return { r, change, pay, star, frame };
}

const review = (r: ReplayAnalysisReport, t: ReplayTransferEvent) => analyze(r).reviews.get(t)!;
const moment = (r: ReplayAnalysisReport) => findReplayMoments(r).find(m => m.kind === 'support');
const ids = gameCatalog.characters.filter(c => !c.preview).map(c => c.id).sort((a, b) => a - b);
assert.deepEqual(data.characters.map(c => c.id), ids);
const roster = analyze(game(ids).r).roles;
const role = (id: number) => roster.get('s' + ids.indexOf(id))!;
assert.equal([...roster.values()].filter(r => r.firstStarRebate).length, 9);
assert.ok([...roster.values()].every(r => r.side !== 'unknown'));
assert.deepEqual(role(308).weights, { attack: 60, card: 60, support: 15, tank: 15 });
assert.deepEqual(role(101).weights, { attack: 15, card: 60, support: 60, tank: 15 });
assert.equal(role(115).weights!.attack, 100, 'an attacker can have zero base ATK');
for (const id of [103, 109, 115, 126, 307]) assert.equal(role(id).label, '物理 C');
for (const id of [104, 121, 122, 129]) assert.equal(role(id).label, '法 C');
for (const id of [101, 102, 305]) assert.equal(role(id).label, '钱辅');
for (const id of [107, 112, 123, 308]) assert.equal(role(id).label, '功能辅');
const offMeta = game().r;
offMeta.players[2].totalDamage = 90;
offMeta.players[2].relics = [50039, 50081].map(id => ({ id, name: '', tag: 'Card' }));
assert.equal(analyze(offMeta).roles.get('s2')!.label, '法 C');
assert.equal(analyze(game([101, 9999]).r).roles.get('s1')!.side, 'unknown');

// Several transfers without an actual upgrade are never a highlight.
const early = game(undefined, [0, 35, 10, 10]);
early.pay(1, 1, 0);
early.pay(7, 1, 0, 8);
assert.equal(analyze(early.r).best, undefined);
const priorities = [1, 2, 4, 7].map(round => {
  const g = game(undefined, [5, 10, 10, 10]);
  g.frame(round, 'round');
  g.pay(round, 1, 0);
  g.pay(round, 1, 0);
  g.star(round, 0);
  assert.equal(analyze(g.r).best!.funding!.items.size, 2);
  assert.equal(analyze({ ...g.r, economyEvents: undefined }).best!.funding!.items.size, 2);
  assert.equal(moment(g.r)!.detail, '2 笔代付 10 星币 · 帮助二阶堂希罗升到 1 星');
  return analyze(g.r).best!.priority;
});
assert.ok(priorities.every((v, i) => !i || v < priorities[i - 1]));
assert.equal(priorities[0] - priorities[2], 1);
const direct = game(undefined, [10, 18, 10, 8]);
direct.pay(1, 2, 3);
const support = direct.pay(1, 1, 0);
direct.star(1, 0);
assert.equal(moment(direct.r), undefined);
assert.match(review(direct.r, support).short, /补齐第 1 星/);
assert.match(review(direct.r, direct.r.transfers[0]).short, /法 C/);

// Two copies of one board sequence, even with separate step identifiers,
// cannot turn one contribution to the first star into a two-payment series.
const copied = game(undefined, [10, 20, 0, 0]);
const only = copied.pay(1, 1, 0);
copied.star(1, 0);
const offset = copied.r.steps.length;
copied.r.steps.push(...copied.r.steps.map((s, i) => ({ ...s, index: offset + i })));
copied.r.transfers.push({ ...only, index: only.index + 1, stepIndex: only.stepIndex + offset });
for (const economyEvents of [copied.r.economyEvents, undefined]) {
  const raw = checkReplayReport({ ...copied.r, economyEvents });
  assert.ok(review(raw, only).positive);
  assert.equal(moment(raw), undefined);
}

// P2 funds a single upgrade in three payments. P1's two earlier payments
// helped two different upgrades, but must not outrank three useful payments.
const split = game([305, 308, 126, 307], [10, 15, 10, 0]);
split.pay(1, 0, 2);
split.star(1, 2);
split.change(2, 2, 15, 'reward');
split.frame(2, 'round');
split.pay(2, 0, 2);
split.star(2, 2);
const topUps = [3, 4, 5].map(round => split.pay(round, 1, 3));
split.star(5, 3);
for (const economyEvents of [split.r.economyEvents, undefined]) {
  for (const transfers of [split.r.transfers, [...split.r.transfers].reverse(), [...split.r.transfers, split.r.transfers[0]]]) {
    const r = { ...split.r, economyEvents, transfers };
    const selected = analyze(r).best!;
    assert.equal(selected.from.label, 'P2');
    assert.deepEqual([...selected.funding!.items.keys()], topUps);
    assert.equal(moment(r)!.detail, '3 笔代付 15 星币 · 帮助二阶堂希罗升到 1 星');
    assert.equal(moment(r)!.funding?.paid, '3 笔代付 15 星币');
    assert.deepEqual(moment(r)!.funding?.recipients[0].upgrades, [{ round: 5, stars: 1 }]);
    assert.equal(moment(r)!.stepIndex, selected.target.position);
    assert.ok(reportObservations(r).includes('全局升星支援 · 樱羽艾玛分 3 笔代付了 15 星币，帮助二阶堂希罗升到 1 星。'));
  }
}

// Two donors each send ten in two payments. Timing and the actual shortfall
// decide the tie. Kill income, round rewards and surplus are not credited.
const pooled = game([305, 308, 126, 307], [15, 15, 10, 6]);
const lead = pooled.pay(1, 0, 3);
pooled.change(1, 3, 6, 'kill');
pooled.star(1, 3);
const earlyTopUp = pooled.pay(2, 1, 3);
pooled.change(3, 3, 5, 'reward');
const middle = pooled.pay(3, 0, 3);
pooled.pay(3, 1, 3);
pooled.star(3, 3);
const grouped = checkReplayReport(pooled.r);
// Removing P1's first payment would otherwise crown P2. Retain the
// individually verified reviews, but never rank a truncated transfer table.
const missingPayment = { ...grouped, transfers: grouped.transfers.slice(1) };
assert.equal(analyze(missingPayment).incompletePayments, true);
assert.equal(moment(missingPayment), undefined);
assert.ok(review(missingPayment, earlyTopUp).positive);
const mismatchedReceipt = structuredClone(grouped);
mismatchedReceipt.economyEvents![0].peerPid = 'unknown';
assert.equal(analyze(mismatchedReceipt).incompletePayments, true);
assert.equal(moment(mismatchedReceipt), undefined);
assert.ok(review(mismatchedReceipt, mismatchedReceipt.transfers[1]).positive);
const missingSteps = { ...grouped, transferSummary: { ...grouped.transferSummary, count: grouped.transfers.length + 1 } };
assert.equal(moment(missingSteps), undefined);
// A duplicate or invalid detail row cannot fill a gap in the reported count.
for (const filler of [{ ...lead }, { ...lead, amount: 0 }]) {
  const paddedDetails = { ...missingSteps, transfers: [...missingSteps.transfers, filler] };
  assert.equal(analyze(paddedDetails).incompletePayments, true);
  assert.equal(moment(paddedDetails), undefined);
  assert.ok(review(paddedDetails, lead).positive);
}
const missingGold = { ...grouped, transferSummary: { ...grouped.transferSummary, totalGold: 25 } };
assert.equal(moment(missingGold), undefined);
const extraRound = { ...grouped, steps: [...grouped.steps, { ...grouped.steps[1], round: 99 }] };
assert.deepEqual(moment(extraRound), moment(grouped));
const incomplete = { ...grouped, players: grouped.players.filter(p => p.id !== 's2') };
assert.equal(moment(incomplete), undefined);
assert.ok(review(incomplete, lead).positive);
for (const r of [grouped, { ...grouped, players: [...grouped.players].reverse(), transfers: [...grouped.transfers].reverse() }]) {
  const pick = analyze(r).best!;
  assert.equal(pick.event, lead);
  assert.equal(pick.funding!.items.size, 2);
  assert.deepEqual([...pick.funding!.items.keys()], [lead, middle]);
  assert.deepEqual([...pick.funding!.items.values()].map(item => item.needed), [3, 5]);
  assert.match(review(r, earlyTopUp).reason, /第 3 轮升到 2 星/);
  assert.match(review(r, earlyTopUp).reason, /与后续代付一起/);
  const selected = moment(r)!;
  assert.equal(selected.title, '全局升星支援');
  assert.equal(selected.player?.id, 's0');
  assert.equal(selected.detail, '2 笔代付 10 星币 · 帮助二阶堂希罗先后升到 1、2 星');
  assert.deepEqual(selected.funding?.recipients[0].upgrades, [{ round: 1, stars: 1 }, { round: 3, stars: 2 }]);
  assert.equal(selected.stepIndex, 1);
  assert.ok(reportObservations(r).includes('全局升星支援 · 远野汉娜分 2 笔代付了 10 星币，帮助二阶堂希罗先后升到 1、2 星。'));
  const link = new URL(buildReplayShare(r, selected.stepIndex, false, 'support')!.url);
  assert.deepEqual(resolveReplayStep(r, link.searchParams, findReplayMoments(r)), { index: 1, notice: '' });
}
const multi = game([305, 308, 126, 307], [15, 15, 10, 10]);
multi.pay(1, 0, 2);
multi.star(1, 2);
multi.pay(2, 0, 3);
multi.star(2, 3);
assert.match(moment(multi.r)!.detail, /真梦梓、二阶堂希罗共升星 2 次/);
assert.deepEqual(moment(multi.r)!.funding?.recipients.map(t => [t.player.heroId, t.upgrades]),
  [[126, [{ round: 1, stars: 1 }]], [307, [{ round: 2, stars: 1 }]]]);
const earlier = game([305, 308, 126, 307], [10, 15, 5, 0]);
earlier.pay(1, 0, 2);
earlier.pay(1, 0, 2);
earlier.star(1, 2);
earlier.pay(4, 1, 3, 8);
earlier.pay(4, 1, 3, 7);
earlier.star(4, 3);
assert.equal(moment(earlier.r)!.player?.id, 's0', 'earlier help outweighs a larger late payment');
const covered = game(undefined, [10, 15, 5, 0]);
const sufficient = covered.pay(1, 1, 0);
const excess = covered.pay(1, 2, 0);
covered.star(1, 0);
for (const economyEvents of [covered.r.economyEvents, undefined]) {
  const r = { ...covered.r, economyEvents };
  assert.equal(review(r, sufficient).title, '支援主力升星');
  assert.doesNotMatch(review(r, sufficient).reason, /后续代付/);
  assert.match(review(r, sufficient).reason, /第 1 轮升到 1 星/);
  assert.match(review(r, excess).reason, /转账前已够升星/);
  assert.equal(moment(r), undefined);
}
for (const interruption of ['surplus', 'shop', 'skill', 'stolen']) {
  const g = game(undefined, [10, 15, 5, 0]);
  g.pay(1, 1, 0);
  if (interruption !== 'surplus') g.change(1, 0, -5, interruption);
  g.pay(1, 1, 0);
  g.star(1, 0);
  assert.equal(moment(g.r), undefined, interruption + ' cannot turn one useful payment into two');
}

const refund = game();
const gift = refund.pay(1, 0, 1);
refund.star(1, 1, true);
const original = JSON.stringify(refund.r);
const confirmed = checkReplayReport(refund.r);
assert.match(review(confirmed, gift).reason, /实返 10 星币.*生命上限 \+2.*已选筹码/);
assert.match(moment(confirmed)!.title, /首星/);
assert.ok(reportObservations(confirmed).some(s => s.includes('首星') && s.includes('实返 10')));
assert.equal(JSON.stringify(refund.r), original);
const share = new URL(buildReplayShare(confirmed, 1, false, 'support')!.url).searchParams;
assert.equal(share.get('moment'), 'support');
assert.deepEqual(resolveReplayStep(confirmed, share, findReplayMoments(confirmed)), { index: 1, notice: '' });
const revised = { ...confirmed, meta: { ...confirmed.meta, modeId: 11 } };
assert.match(resolveReplayStep(revised, share, findReplayMoments(revised)).notice, /无法确认.*支援/);
assert.match(resolveReplayStep(confirmed, share, []).notice, /无法确认.*支援/);
assert.equal(resolveReplayStep(revised, new URL(buildReplayShare(confirmed, 1)!.url).searchParams).index, 1);
const padded = structuredClone(confirmed);
padded.economyEvents!.push({ round: 11, pid: 's3', delta: 5, gold: 10, kind: 'skill' });
assert.deepEqual(moment(padded), moment(confirmed), 'events after settlement cannot erase an upgrade');
const wrongBalance = structuredClone(confirmed);
wrongBalance.steps[2].players[1].gold = 99;
assert.equal(moment(wrongBalance), undefined);
const otherBalance = structuredClone(confirmed);
otherBalance.economyEvents!.unshift({ round: 1, pid: 's1', delta: 1, gold: 30, kind: 'skill' });
assert.equal(moment(otherBalance), undefined, 'the previous wallet entry and the transfer cannot disagree');
const repeatedGift = game(undefined, [30, 5, 5, 5]);
repeatedGift.pay(1, 0, 1);
const second = repeatedGift.pay(1, 0, 1);
repeatedGift.star(1, 1, true);
assert.equal(analyze(repeatedGift.r).best!.event, second);
assert.match(review(repeatedGift.r, second).reason, /转后余 20.*10 → 15/);
assert.equal(moment(repeatedGift.r)!.stepIndex, 2);
const withoutLedger = { ...refund.r, economyEvents: undefined };
assert.doesNotMatch(review(withoutLedger, gift).reason, /实返/);
assert.match(review(withoutLedger, gift).reason, /生命上限.*已选筹码/);
const followUp = game(undefined, [20, 9, 0, 0]);
const help = followUp.pay(1, 0, 1);
followUp.change(1, 1, 1, 'skill');
followUp.star(1, 1, true);
assert.match(review(followUp.r, help).short, /助力首星.*实返/);
// The recipient's intermediate wallet can show the latest reward or still
// show the previous balance. A larger amount or an unexplained drop contradicts it.
for (const [first, next, confirmed] of [[15, 15, true], [15, 17, true], [18, 18, false], [17, 15, false]] as const) {
  const g = game();
  g.pay(1, 0, 1);
  g.change(1, 1, 2, 'kill');
  g.frame(1, 'move', 1);
  g.frame(1, 'move', 1);
  g.r.steps[2].players[1].gold = first;
  g.r.steps[3].players[1].gold = next;
  g.star(1, 1, true);
  assert.equal(!!moment(g.r), confirmed, 'wallet evidence ' + first + ' → ' + next);
}
const independent = game(undefined, [20, 9, 0, 0]);
const earlyGift = independent.pay(1, 0, 1);
independent.change(1, 1, 6, 'kill');
independent.star(1, 1, true);
assert.equal(review(independent.r, earlyGift).positive, false, 'the kill alone already covers the star');
const lateStar = game(undefined, [10, 20, 5, 0]);
lateStar.pay(1, 1, 2);
const confirmedLate = lateStar.pay(10, 1, 0);
lateStar.star(10, 0);
assert.equal(moment(lateStar.r), undefined);
assert.match(review(lateStar.r, confirmedLate).short, /补齐第 1 星/);
for (const invalid of [[null], {}, [...refund.r.economyEvents!, ...refund.r.economyEvents!]]) {
  const r = { ...refund.r, economyEvents: invalid } as unknown as ReplayAnalysisReport;
  assert.equal(review(r, gift).positive, false);
}
const noRefund = game();
const ordinary = noRefund.pay(1, 0, 1);
noRefund.star(1, 1);
assert.doesNotMatch(review(noRefund.r, ordinary).reason, /返/);
assert.match(review({ ...noRefund.r, economyEvents: [] }, ordinary).reason, /生命上限/);
const already = game(undefined, [30, 15, 5, 5]);
const surplus = already.pay(1, 0, 1);
already.star(1, 1, true);
assert.equal(review(already.r, surplus).positive, false);
const short = game(undefined, [19, 10, 5, 5]);
const risk = short.pay(1, 0, 1);
short.star(1, 1, true);
assert.match(review(short.r, risk).reason, /还差 1 星币/);
assert.equal(moment(short.r), undefined);
assert.equal(moment({ ...short.r, transfers: [risk, { ...risk }] }), undefined);
const wrongStars = game(undefined, [35, 10, 5, 5]);
wrongStars.star(1, 0);
const risk2 = wrongStars.pay(2, 0, 1);
wrongStars.star(2, 1, true);
assert.match(review(wrongStars.r, risk2).reason, /还差 5 星币升 2 星/);
const reset = structuredClone(wrongStars.r);
reset.steps[2].players[0].stars = 0;
assert.equal(moment(reset), undefined);
const overspent = game();
const spent = overspent.pay(10, 0, 1);
overspent.change(10, 1, -10, 'shop');
overspent.frame(10, 'shop', 1);
overspent.r.players[1].stars = 0;
assert.equal(review(overspent.r, spent).positive, false, 'known shopping spend does not fund a star');
// A roll by a different actor is also a turn boundary in sparse replays.
for (const boundary of ['turn', 'round', 'other-roll', 'own-roll', 'none']) {
  const action = game(undefined, [19, 10, 0, 0]);
  const tip = action.pay(1, 0, 1);
  const newTurn = boundary === 'turn' || boundary === 'other-roll' || boundary === 'round';
  if (boundary !== 'none') action.frame(1, boundary.endsWith('-roll') ? 'roll' : boundary, newTurn ? 2 : 0);
  action.change(1, 0, 1, 'kill');
  action.star(1, 0);
  action.star(1, 1, true);
  assert.equal(review(action.r, tip).positive, !newTurn);
  if (!newTurn) assert.match(review(action.r, tip).reason, /本次行动内.*升到 1 星/);
  const lowered = structuredClone(action.r);
  lowered.players[0].stars = 0;
  assert.equal(moment(lowered), undefined, 'settlement rules out the reported donor upgrade');
}
for (const independent of [false, true]) {
  const changeRound = game(undefined, [5, 10, 0, 0]);
  const hand = changeRound.pay(2, 1, 0);
  changeRound.change(2, 0, independent ? 10 : 5, 'reward');
  changeRound.frame(3, 'round');
  changeRound.star(3, 0);
  const result = review(changeRound.r, hand);
  if (independent) assert.doesNotMatch(result.title, /升星/);
  else assert.match(result.reason, /轮次奖励.*升到 1 星/);
}
for (const [stars, available] of [[1, 25], [2, 30], [3, 5]]) {
  const g = game(undefined, [available, 10, 0, 0], [stars, 0, 0, 0]);
  const t = g.pay(2, 0, 1);
  g.star(2, 1);
  assert.equal(review(g.r, t).positive, true);
}

// One receipt can fund only one use. A second payment after the upgrade
// in the same round must not get credit for that upgrade.
const sameRound = game(undefined, [27, 15, 10, 0], [1, 1, 0, 0]);
const topUp = sameRound.pay(5, 1, 2);
sameRound.star(5, 2);
const later = sameRound.pay(5, 0, 2);
assert.match(review(sameRound.r, topUp).reason, /生命上限/);
assert.equal(review(sameRound.r, later).positive, false);
assert.doesNotMatch(review(sameRound.r, later).reason, /生命上限|已选筹码/);

function relay({ id = 101, gold = 5, income = 1, prior = true, paid = true, round = 5, reserve = 25 } = {}) {
  const g = game([307, id, 308, 104], [reserve, gold, 10, 0], [1, 1, 0, 0]);
  if (prior) g.pay(4, 1, 3);
  const t = g.pay(4, 0, 1);
  g.frame(5, 'round');
  if (income) g.change(5, 1, income, income === 1 ? 'skill' : 'reward');
  if (paid) g.pay(round, 1, 3);
  return { ...g, t };
}
const chain = relay();
assert.equal(analyze(chain.r).best!.event, chain.t);
assert.match(review(chain.r, chain.t).reason, /第 5 轮又代付 5/);
assert.match(moment(chain.r)!.title, /接力/);
assert.equal(moment(chain.r)!.stepIndex, 2);
const merchantCarry = structuredClone(chain.r);
merchantCarry.players[1].totalDamage = 90;
merchantCarry.players[1].relics = [50001, 50002].map(id => ({ id, name: '', tag: 'Attack' }));
assert.equal(analyze(merchantCarry).roles.get('s1')!.side, 'carry');
assert.match(review(merchantCarry, merchantCarry.transfers[1]).title, /接力/);
for (const args of [{ id: 102 }, { gold: 10 }, { income: 5 }, { prior: false, gold: 0 }, { paid: false },
  { round: 6 }, { reserve: 24 }]) {
  const { r, t } = relay(args);
  assert.equal(review(r, t).positive, false, JSON.stringify(args));
}
const legacy = relay({ income: 0 });
assert.match(review({ ...legacy.r, economyEvents: [] }, legacy.t).title, /接力/);
assert.match(review({ ...chain.r, economyEvents: [] }, chain.t).title, /接力/);
const legacyShop = structuredClone(chain.r);
delete legacyShop.economyEvents;
const shop = structuredClone(legacyShop.steps[3]);
shop.kind = 'shop';
shop.actorPid = 's1';
shop.players[1].gold++;
legacyShop.steps.splice(4, 0, shop);
assert.match(review(legacyShop, legacyShop.transfers[1]).title, /接力/);
const reward = relay({ income: 5 });
assert.equal(review({ ...reward.r, economyEvents: [] }, reward.t).positive, false);
const skill = game();
const skillGift = skill.pay(1, 0, 1, 5, '角色技能转账');
skill.star(1, 1, true);
assert.equal(review(skill.r, skillGift).positive, false);
const ambiguous = { ...refund.r, steps: [...refund.r.steps.slice(0, 2), refund.r.steps[1], refund.r.steps[2]],
  transfers: [{ ...gift, stepIndex: 9999 }] };
assert.equal(replayEventTargets(ambiguous).get(ambiguous.transfers[0])!.precision, 'round');
assert.equal(moment(ambiguous), undefined, 'an unverifiable payment by a carry is never promoted');
assert.equal(review(ambiguous, ambiguous.transfers[0]).positive, false);
for (const modeId of [1, 3, 6, 7, 10, 11, 13, 999]) {
  const r = { ...refund.r, meta: { ...refund.r.meta, modeId } };
  assert.equal(analyze(r).roles.size, 0);
  assert.equal(analyze(r).reviews.size, 0);
  assert.equal(moment(r), undefined);
}
for (const modeId of [4, 9, 12]) {
  assert.match(moment({ ...refund.r, meta: { ...refund.r.meta, modeId } })!.title, /首星/);
}

// The same transfer to the merchant can enable a first star or a next-round
// payment. Neither the tactic nor the relay amount is visible in the first frame.
{
  const scenarios = [0, 11, 12].map(amount => {
    const g = game([307, 101, 308, 104], [25, 15, 0, 0]);
    g.pay(4, 1, 3);
    g.pay(4, 0, 1);
    if (amount) {
      g.frame(5, 'round');
      g.pay(5, 1, 2, amount);
    } else g.star(4, 1, true);
    const r = checkReplayReport(g.r);
    assert.equal(moment(r)?.stepIndex, 2);
    assert.equal(moment(r)?.title, amount ? '接力开店' : '辅助首星到手');
    const params = new URL(buildReplayShare(r, 2, false, 'support')!.url).searchParams;
    return { r, params };
  });
  assert.equal(new Set(scenarios.map(s => s.params.get('at'))).size, 1);
  for (const source of scenarios) {
    for (const { r } of scenarios) {
      const result = resolveReplayStep(r, source.params, findReplayMoments(r));
      if (source.r === r) assert.deepEqual(result, { index: 2, notice: '' });
      else {
        assert.equal(result.index, 1);
        assert.match(result.notice, /无法确认.*支援/);
      }
    }
  }
}
console.log('PASS replay transfer reviews: roles, timing, budgets, rebates, shop relays, old ledgers and mode isolation');
