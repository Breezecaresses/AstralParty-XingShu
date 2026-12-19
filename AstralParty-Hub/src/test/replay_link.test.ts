import assert from 'node:assert/strict';
import {
  buildReplayLink, buildReplayShare, matchReplayPath, parseReplayStep, readReplayRoute, resolveReplayStep,
} from '../pages/player/replay/replayLink.ts';
import { replayLookupId } from '../shared/matchResults.ts';
import { findReplayMoments } from '../pages/player/replay/replayMoments.ts';
import type { ReplayAnalysisReport, ReplayStep } from '../shared/webCloudClient.ts';

function step(round: number, kind: string, hp = 8): ReplayStep {
  return {
    index: 40 + round, round, kind, actorPid: 'actor-account', targetPid: 'target-account',
    title: 'private title', detail: 'private detail',
    players: ['actor-account', 'target-account'].map((pid, node) => ({
      pid, node, hp, maxHp: 10, gold: 80, stars: node, atk: 2, def: 1, cards: [9123456], relics: [8765432],
    })),
    monsters: [],
  };
}

const report = {
  replayId: '0123456789012345', server: 'cn',
  steps: [step(1, 'move'), step(2, 'round'), step(2, 'battle')],
  meta: { watchCode: 'private' }, note: 'local note',
};
const base = 'https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/player/replay' +
  '?mid=0123456789012345&server=cn&history=off';
assert.equal(buildReplayLink(report), base);
assert.equal(buildReplayLink({ replayId: report.replayId, server: 'cn' }, 0), null);
for (const platform of ['STEAM_GLOBAL', 'unknown', '']) {
  assert.equal(matchReplayPath(platform, report.replayId), undefined, 'no guessed CN lookup for other platforms');
}
for (const id of [' 0000 ', '0000000000000000', '0'.repeat(64), 'abc', 'a'.repeat(65), 'real&server=cn']) {
  assert.equal(replayLookupId(id), '');
  assert.equal(matchReplayPath('STEAM_CN', id), undefined);
  assert.equal(readReplayRoute(new URLSearchParams({ mid: id })).invalid, true);
}
for (const mid of [report.replayId, 'a-B_', '0'.repeat(63) + '1']) {
  const path = matchReplayPath('PHONE_CN', ' ' + mid + ' ');
  assert.equal(path, '/player/replay?mid=' + mid + '&server=cn');
  assert.equal(matchReplayPath('STEAM_CN', mid), path);
  assert.equal(readReplayRoute(new URL(path!, base).searchParams).mid, mid);
}
function share(index: number) {
  const link = buildReplayLink(report, index);
  assert.ok(link && link.startsWith(base + '&step=' + index + '&at='));
  const params = new URL(link).searchParams;
  assert.deepEqual([...params.keys()], ['mid', 'server', 'history', 'step', 'at']);
  assert.match(params.get('at')!, /^2\.\d+\.[0-9a-z]{1,7}$/);
  return params;
}
for (const index of [0, 1, 2]) {
  const params = share(index);
  assert.equal(parseReplayStep(params.get('step'), report.steps.length), index);
  assert.deepEqual(resolveReplayStep(report, params), { index, notice: '' });
}

const original = share(2);
const [opening, roundStart, battle] = report.steps;
const moved = (steps: ReplayStep[]) => resolveReplayStep({ ...report, steps }, original);
// The old position may now hold another battle, or be out of bounds.
const shifted = moved([opening, roundStart, step(2, 'battle', 3), { ...battle, index: 900 }]);
assert.equal(shifted.index, 3);
assert.match(shifted.notice, /重新定位/);
assert.equal(moved([roundStart, battle]).index, 1);
// Never silently pick the old position when more than one frame matches.
const duplicate = moved([opening, roundStart, battle, battle]);
assert.equal(duplicate.index, 1);
assert.match(duplicate.notice, /多个/);
const missing = moved([opening, roundStart, step(2, 'battle', 4), step(3, 'battle')]);
assert.equal(missing.index, 1);
assert.match(missing.notice, /开头/);
assert.equal(moved([opening]).index, null);
assert.match(moved([]).notice, /总览/);

// The source can be ambiguous even when only one event survives on the recipient.
const twins = { ...report, steps: [...report.steps, { ...battle, title: 'second action' }] };
const roundShare = buildReplayShare(twins, 3);
assert.ok(roundShare?.roundOnly);
assert.equal(roundShare.url, base + '&step=1&at=2.2');
assert.equal(buildReplayLink(twins, 2), roundShare.url);
assert.equal(buildReplayShare(report, 1, true)?.url, roundShare.url);
const roundLink = new URL(roundShare.url).searchParams;
const surviving = resolveReplayStep(report, roundLink);
assert.equal(surviving.index, 1);
assert.match(surviving.notice, /第 2 轮.*开头/);
assert.equal(resolveReplayStep({ ...report, steps: [roundStart, battle] }, roundLink).index, 0);
assert.equal(resolveReplayStep({ ...report, steps: [opening] }, roundLink).index, null);

// Older checksums lack a source-uniqueness guarantee and must not be relocated.
const v1 = new URLSearchParams(original);
v1.set('at', '1.' + original.get('at')!.slice(2));
assert.equal(resolveReplayStep(report, v1).index, 2);
assert.match(resolveReplayStep(report, v1).notice, /无法确认/);
const oldMoved = resolveReplayStep({ ...report, steps: [opening, roundStart, step(2, 'roll'), battle] }, v1);
assert.equal(oldMoved.index, 1);
assert.match(oldMoved.notice, /无法确认.*开头/);

// Mission appearance and completion may be the only event on either side of
// a parser change, with identical players, monsters and step number.
const objective = (title: string) => ({ ...step(2, 'mission'), title });
const appeared = objective('任务出现：修复桥梁');
const completed = objective('任务完成：修复桥梁');
const task = { id: 321120, title: '修复桥梁', appearedRound: 2, completedRound: 2 };
const otherTask = { ...task, id: 321121, title: '修复栅栏' };
const withMissions = (...events: ReplayStep[]) => ({
  ...report, steps: [opening, roundStart, ...events], missions: [task, otherTask],
});
const completeLink = buildReplayLink(withMissions(completed), 2)!;
assert.ok(completeLink);
const renamed = 'private title 987654321';
assert.equal(completeLink, buildReplayLink({
  ...withMissions(objective('任务完成: ' + renamed)), missions: [{ ...task, title: renamed }],
}, 2), 'a verified objective uses its fixed game number, never free text');
assert.equal(buildReplayLink(withMissions(objective('任务完成: ' + renamed)), 2), roundShare.url);
assert.equal(buildReplayLink(withMissions(appeared), 2),
  buildReplayLink(withMissions(objective('新任务: 修复桥梁')), 2));
for (const [source, other] of [[completed, appeared], [appeared, completed]]) {
  const params = new URL(buildReplayLink(withMissions(source), 2)!).searchParams;
  assert.deepEqual(resolveReplayStep(withMissions(source), params), { index: 2, notice: '' });
  assert.equal(resolveReplayStep(withMissions(other, source), params).index, 3);
  for (const changed of [other, objective('未知任务状态')]) {
    const result = resolveReplayStep(withMissions(changed), params);
    assert.equal(result.index, 1);
    assert.match(result.notice, /开头/);
  }
}
assert.equal(buildReplayShare(withMissions(completed, appeared), 2)?.roundOnly, false);
const completeParams = new URL(completeLink).searchParams;
const different = objective('任务完成：修复栅栏');
assert.equal(buildReplayShare(withMissions(completed, different), 2)?.url, completeLink);
assert.equal(resolveReplayStep(withMissions(different, completed), completeParams).index, 3);
assert.equal(resolveReplayStep(withMissions(different), completeParams).index, 1);
assert.equal(resolveReplayStep(withMissions(objective('任务完成：未知目标')), completeParams).index, 1);
assert.equal(buildReplayShare(withMissions(completed, completed), 2)?.url, roundShare.url);
const sameFrames = withMissions(completed);
assert.equal(buildReplayLink(sameFrames, 2), completeLink);
const duplicatedTask = { ...sameFrames, missions: [task, { ...task, title: ' 修复桥梁 ' }] };
assert.equal(buildReplayLink(duplicatedTask, 2), completeLink);
assert.deepEqual(resolveReplayStep(duplicatedTask, completeParams), { index: 2, notice: '' });
assert.deepEqual(resolveReplayStep(sameFrames, new URL(buildReplayLink(duplicatedTask, 2)!).searchParams),
  { index: 2, notice: '' });
for (const missions of [
  [], [otherTask], [{ ...task, completedRound: 3 }], [{ ...task, appearedRound: 3 }], [{ ...task, id: -1 }],
  [task, { ...task, id: 789 }], [task, { ...otherTask, id: task.id }],
  [task, { ...task, appearedRound: 1 }],
]) {
  const uncertain = { ...sameFrames, missions };
  assert.equal(buildReplayLink(uncertain, 2), roundShare.url);
  assert.equal(resolveReplayStep(uncertain, completeParams).index, 1);
}
assert.equal(resolveReplayStep({ ...sameFrames, missions: [{ ...task, id: 321122 }] }, completeParams).index, 1,
  'reusing an array under a different mission list must not reuse stale event keys');
assert.equal(resolveReplayStep({ ...sameFrames, missions: [{ ...task, appearedRound: 1 }] }, completeParams).index, 1,
  'an earlier occurrence of the same objective must not claim its later completion');
for (const title of ['', '任务完成：  ', '任务取消：修复桥梁', '任务出现或任务完成：修复桥梁']) {
  assert.equal(buildReplayShare(withMissions(objective(title)), 2)?.url, roundShare.url);
}
for (const version of [1, 2]) {
  // Saved before mission phase was represented in the checksum.
  const old = new URLSearchParams('step=2&at=' + version + '.2.ygkmzn');
  assert.equal(resolveReplayStep(withMissions(appeared), old).index, 1);
  assert.match(resolveReplayStep(withMissions(completed), old).notice, /开头/);
}
const offsetMission = resolveReplayStep(withMissions(appeared), new URLSearchParams('step=2'));
assert.equal(offsetMission.index, 1);
assert.match(offsetMission.notice, /无法确认任务状态.*开头/);

// Matching a transfer requires its game action, amount and both public seats,
// even if the snapshots do not contain players. No names become link fields.
const seats = [{ id: 'actor-account', slot: 1 }, { id: 'target-account', slot: 2 }];
const payment = {
  ...step(2, 'transfer'), title: 'P1 远野汉娜 → P2 二阶堂希罗 5 星币', detail: '远程商店代付', players: [],
};
const withPlayers = (...events: ReplayStep[]) => ({ ...report, players: seats, steps: [opening, roundStart, ...events] });
const transferUrl = buildReplayLink(withPlayers(payment), 2)!;
const transferParams = new URL(transferUrl).searchParams;
assert.deepEqual(resolveReplayStep(withPlayers(payment), transferParams), { index: 2, notice: '' });
// A support marker is private-by-default even when the remaining link has
// been damaged. It never silently changes an ordinary or a competitive link.
assert.equal(readReplayRoute(new URLSearchParams({ mid: report.replayId, support: '1.a' })).privateLink, true);
assert.equal(readReplayRoute(new URLSearchParams('support=1.a')).invalid, true);
for (const suffix of ['support=1.a', 'moment=turning&support=1.a', 'moment=support&support=1.a&support=1.a',
  ...['', 'a', '1.', '2.1', '1.0x', '1.abc!', '1.zzzzzzz', '1.a.a'].map(id => 'moment=support&support=' + id)]) {
  const noisy = new URLSearchParams(transferParams + '&' + suffix);
  assert.match(resolveReplayStep(withPlayers(payment), noisy).notice, /无效/);
}
assert.match(resolveReplayStep(report, new URLSearchParams('support=1.a')).notice, /无效/);
assert.equal(buildReplayLink({
  ...withPlayers({ ...payment, title: renamed + ' 5 星币', actorPid: 'a', targetPid: 'b' }),
  players: [{ id: 'b', slot: 2 }, { id: 'a', slot: 1 }],
}, 2), transferUrl);
for (const change of [
  { title: 'A → B 10 星币' }, { detail: '角色技能转账' }, { detail: '卡牌商店代付' },
  { actorPid: payment.targetPid, targetPid: payment.actorPid },
]) {
  const changed = { ...payment, ...change };
  assert.equal(resolveReplayStep(withPlayers(changed), transferParams).index, 1);
  assert.equal(resolveReplayStep(withPlayers(changed, payment), transferParams).index, 3);
}
for (const change of [{ detail: '' }, { detail: renamed }, { title: '无金额' }, { actorPid: '' }]) {
  assert.equal(buildReplayLink(withPlayers({ ...payment, ...change }), 2), roundShare.url);
}
assert.equal(buildReplayLink({ ...withPlayers(payment), players: [] }, 2), roundShare.url);
assert.equal(buildReplayLink({ ...withPlayers(payment), players: seats.map(p => ({ ...p, slot: 1 })) }, 2),
  roundShare.url);
assert.equal(buildReplayLink(withPlayers(payment, payment), 2), roundShare.url);

// Chip identity is established by the public choice record, not hand contents.
const chipReport = (id: number, name: string) => ({
  ...withPlayers({ ...step(2, 'chip'), title: 'P1 选择筹码「' + name + '」' }),
  chipEvents: [{ pid: seats[0].id, chosenId: id, chosen: { id, name }, round: 2 }],
});
const chipA = chipReport(101, '招财');
const chipB = chipReport(102, '循环往复');
const chipLink = buildReplayLink(chipA, 2)!;
assert.equal(buildReplayLink(chipReport(101, renamed), 2), chipLink);
assert.doesNotMatch(chipLink, /private|招财|actor-account/);
const chipParams = new URL(chipLink).searchParams;
assert.deepEqual(resolveReplayStep(chipA, chipParams), { index: 2, notice: '' });
assert.equal(resolveReplayStep(chipB, chipParams).index, 1);
for (const chipEvents of [
  [], chipB.chipEvents, [{ ...chipA.chipEvents[0], chosenId: 102 }],
  [...chipA.chipEvents, ...chipReport(102, '招财').chipEvents],
]) {
  assert.equal(buildReplayLink({ ...chipA, chipEvents }, 2), roundShare.url);
}
const dice = (roll: number) => ({ ...step(2, 'roll'), title: 'P1 掷出 ' + roll + ' 点', detail: '当前第 0 格 · 星币 80' });
const diceParams = new URL(buildReplayLink(withPlayers(dice(3)), 2)!).searchParams;
assert.deepEqual(resolveReplayStep(withPlayers(dice(3)), diceParams), { index: 2, notice: '' });
assert.equal(resolveReplayStep(withPlayers(dice(2)), diceParams).index, 1);
assert.equal(resolveReplayStep(withPlayers(dice(1), dice(3)), diceParams).index, 3);
assert.equal(buildReplayLink(withPlayers(step(2, 'roll')), 2), roundShare.url);
for (const source of [chipA, withPlayers(dice(3))]) {
  assert.equal(resolveReplayStep(source, new URLSearchParams('step=2')).index, 1);
}

// The same two public star counts on different seats imply a different leader.
const star = { ...step(2, 'star'), actorPid: '', targetPid: '' };
const starParams = new URL(buildReplayLink(withPlayers(star), 2)!).searchParams;
const swapped = { ...star, players: star.players.map((p, i) => ({ ...p, pid: seats[1 - i].id })) };
assert.equal(resolveReplayStep(withPlayers(swapped), starParams).index, 1);
assert.equal(resolveReplayStep(withPlayers(swapped, star), starParams).index, 3);
assert.equal(buildReplayLink(withPlayers({ ...star, players: star.players.slice(1) }), 2), roundShare.url);
for (const modeId of [1, 3]) {
  const competition = (event: ReplayStep) => ({ ...withPlayers({ ...event, kind: 'battle' }), meta: { modeId } });
  const params = new URL(buildReplayLink(competition(star), 2)!).searchParams;
  assert.deepEqual(resolveReplayStep(competition(star), params), { index: 2, notice: '' });
  assert.equal(resolveReplayStep(competition(swapped), params).index, 1);
}

// A final 3:2 lead in the same frame can have a different history or result.
const race = (series: number[][], modeId = 1) => ({
  ...report, meta: { modeId, rounds: 4 }, players: seats.map(p => ({ ...p, rank: p.slot, label: 'P' + p.slot })),
  roundTrends: [], roundEconomy: [],
  steps: series.map((values, i) => {
    const s = step(Math.min(i + 1, 4), i === 3 ? 'round' : 'star');
    return { ...s, players: s.players.map((p, seat) => ({ ...p, stars: values[seat] })) };
  }),
} as unknown as ReplayAnalysisReport);
for (const modeId of [1, 3]) {
  const originalRace = race([[0, 2], [1, 2], [2, 2], [2, 2], [3, 2]], modeId);
  const held = race([[0, 0], [1, 0], [3, 2], [3, 2], [3, 2]], modeId);
  const minor = race([[1, 2], [1, 2], [2, 2], [2, 2], [3, 2]], modeId);
  const comeback = findReplayMoments(originalRace).find(m => m.kind === 'comeback')!;
  assert.equal(comeback.stepIndex, 4);
  const exact = new URL(buildReplayShare(originalRace, 4, false, comeback.kind)!.url).searchParams;
  assert.equal(exact.get('moment'), 'comeback');
  assert.deepEqual(resolveReplayStep(originalRace, exact, [comeback]), { index: 4, notice: '' });
  assert.equal(resolveReplayStep(held, exact, [comeback]).index, 3, 'prior stars must match even when category matches');
  assert.equal(resolveReplayStep(held, new URL(buildReplayLink(originalRace, 4)!).searchParams).index, 3);
  const replaced = resolveReplayStep(minor, exact, findReplayMoments(minor));
  assert.equal(replaced.index, 3);
  assert.match(replaced.notice, /竞技名场面/);
  assert.equal(resolveReplayStep(originalRace, exact, [{ ...comeback, precision: 'round' }]).index, 3);
  const otherWinner = { ...originalRace, players: originalRace.players.map(p => ({ ...p, rank: p.slot === 1 ? 2 : 1 })) };
  assert.equal(resolveReplayStep(otherWinner, exact, [comeback]).index, 3);
  const moved = { ...originalRace, steps: [...originalRace.steps.slice(0, 4), { ...originalRace.steps[3], kind: 'move' }, originalRace.steps[4]] };
  assert.equal(resolveReplayStep(moved, exact, findReplayMoments(moved)).index, 5);
  const old = resolveReplayStep(originalRace, new URLSearchParams('step=4'));
  assert.equal(old.index, 3);
  assert.match(old.notice, /无法确认/);
  const invalidTail = { ...originalRace, steps: [...originalRace.steps, step(5, 'star')] };
  assert.equal(buildReplayLink(invalidTail, 5), null);
  assert.equal(resolveReplayStep(invalidTail, new URLSearchParams('step=5&at=2.5')).index, null);
  assert.equal(buildReplayShare(originalRace, 4, true, 'comeback')!.url.includes('moment='), false);
  const noisy = new URLSearchParams(exact);
  noisy.append('moment', 'turning');
  assert.equal(resolveReplayStep(originalRace, noisy, [comeback]).index, null);
  assert.equal(resolveReplayStep(originalRace, new URLSearchParams('moment=turning')).index, null);
}
assert.equal(buildReplayShare(withMissions(completed), 2, false, 'turning')!.url, completeLink,
  'a cooperative mission is not a competitive lead change');
for (const [source, oldMarker] of [
  [withMissions(completed), 'm6ze42'], [withPlayers({ ...payment, players: battle.players }), '19z2qd4'],
  [withPlayers(step(2, 'star')), '6ua9nt'],
] as const) {
  for (const suffix of ['', '&at=2.2.' + oldMarker]) {
    const old = resolveReplayStep(source, new URLSearchParams('step=2' + suffix));
    assert.equal(old.index, 1);
    assert.match(old.notice, /开头/);
  }
}

// Truncated rounds do not imply that the first surviving action began a round.
const truncated = { ...withMissions(completed), steps: [opening, battle, completed] };
for (const params of [roundLink, new URLSearchParams('step=2'), transferParams,
  new URLSearchParams('step=2&at=1.2.m6ze42')]) {
  const result = resolveReplayStep(truncated, params);
  assert.equal(result.index, 1);
  assert.match(result.notice, /第 2 轮首条记录/);
  assert.doesNotMatch(result.notice, /开头|轮初/);
}

// Renumbering, localized text, player IDs, roster order and private hands must
// neither affect nor leak into the locator, including the other indexed frames.
const anonymized = {
  ...battle, index: 99, title: '', detail: '', actorPid: 'a', targetPid: 'b',
  players: battle.players.map((p, i) => ({ ...p, pid: i ? 'b' : 'a', cards: [], relics: [] })).reverse(),
};
const guarded = structuredClone(roundStart);
const secret = () => { throw new Error('private data read'); };
for (const key of ['title', 'detail']) Object.defineProperty(guarded, key, { get: secret });
for (const key of ['cards', 'relics']) Object.defineProperty(guarded.players[0], key, { get: secret });
let reads = 0;
const isolated = [opening, guarded, anonymized];
Object.defineProperty(isolated, 1, { get() { reads++; return guarded; } });
const indexed = { ...report, steps: isolated };
assert.equal(buildReplayLink(indexed, 2), buildReplayLink(report, 2));
assert.equal(reads, 1, 'source uniqueness checked on the first link');
for (let i = 0; i < 10; i++) {
  buildReplayLink(indexed, i % 2 ? 0 : 2);
  assert.equal(resolveReplayStep(indexed, original).index, 2);
}
assert.equal(reads, 1, 'repeated playback and incoming links reuse the report index');
assert.equal(buildReplayLink({ ...report, steps: [step(-1, 'battle')] }, 0), null);
assert.equal(buildReplayLink({ ...report, steps: [step(1, '')] }, 0), null);

assert.deepEqual(resolveReplayStep(report, new URL(base).searchParams), { index: null, notice: '' });
const legacy = resolveReplayStep(report, new URLSearchParams('step=0'));
assert.equal(legacy.index, 0);
assert.match(legacy.notice, /无法确认/);
for (const query of ['step=3', 'step=0&step=2', 'at=1.2.test', 'step=0&at=', 'step=0&at=3.1.xyz',
  'step=1&at=1.2', 'step=1&at=2.02', 'step=0&at=2.1.', 'at=2.2',
  'step=1&at=1.02.test', original + '&at=1.2.test', original + '&step=0']) {
  const result = resolveReplayStep(report, new URLSearchParams(query));
  assert.equal(result.index, null);
  assert.match(result.notice, /无效/);
}

for (const replayId of ['', '0000000000000000', '012345678901234', '1'.repeat(17),
  'private-file.rep', report.replayId + '&token=private', report.replayId + '\n']) {
  assert.equal(buildReplayLink({ ...report, replayId }), null);
}
for (const server of ['', 'global', 'cn ', 'cn&history=on', 'https://example.invalid']) {
  assert.equal(buildReplayLink({ ...report, server }, 1), null);
}
for (const index of [-1, 1.5, 3, 42, Infinity, NaN, Number.MAX_SAFE_INTEGER]) {
  assert.equal(buildReplayLink(report, index), null);
}
assert.equal(buildReplayLink({ ...report, steps: [] }, 0), null);

for (const raw of [null, '', '00', '01', '-0', '-1', '+1', '.1', '1.0', '1e0', '0x1',
  ' 1', '1 ', '1\n', '１', '3', '99999999999999999999']) {
  assert.equal(parseReplayStep(raw, 3), null);
}
for (const count of [0, -1, 1.5, Infinity, NaN, Number.MAX_SAFE_INTEGER]) {
  assert.equal(parseReplayStep('0', count), null);
}

// Neither the desktop URL nor local query parameters should reach the recipient.
Object.assign(globalThis, {
  __TAURI_INTERNALS__: {},
  window: { location: new URL('http://tauri.localhost/player/replay?token=private#more') },
});
assert.equal(buildReplayLink(report, 2), base + '&step=2&at=' + original.get('at'));
console.log('PASS replay share links, stable event resolution, privacy and legacy offsets');
