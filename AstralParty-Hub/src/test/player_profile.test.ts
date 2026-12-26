import assert from 'node:assert/strict';
import { gameCatalog, type LibraryAccount } from '../shared/gameLibrary.ts';
import { heroCareerResults, rankCareerHeroes } from '../shared/heroUsage.ts';
import {
  calendarDay, calendarRange, DAY_MS, normalizeHistory, profilePeriod, profileReplayPath,
  publicHistory, savedHistory, supportsCnLookup, filteredPeriod, mergeProfileHistory, latestCareer,
} from '../shared/playerProfile.ts';
import { cardActiveDays, createCard, decodeCard, encodeCard, type ProfileCard } from '../shared/profileCard.ts';

const stamp = (month: number, date: number, hour = 12) => new Date(2024, month - 1, date, hour).getTime();
const t = stamp(2, 29);
const now = stamp(12, 31, 23);
const endDay = calendarDay(new Date(now));
const leap = calendarRange(endDay, 2024);
assert.equal(leap.end - leap.start + 1, 366);
assert.deepEqual(calendarRange(endDay), { start: leap.start + 1, end: leap.end });
assert.equal(calendarRange(calendarDay(new Date(t)), 2024).end, leap.start + 59);
assert.equal(calendarDay(new Date(stamp(3, 31, 23))), calendarDay(new Date(stamp(3, 31, 0))));
assert.equal(calendarDay(new Date(stamp(4, 1, 0))) - calendarDay(new Date(stamp(3, 31, 0))), 1);
assert.equal(calendarDay(new Date(stamp(10, 28, 0))) - calendarDay(new Date(stamp(10, 27, 0))), 1);
assert.equal(new Date(calendarDay(new Date(stamp(2, 29, 0))) * DAY_MS).toISOString().slice(0, 10), '2024-02-29');

const row = { time: t, rank: 1, mapId: 1, heroId: 102, index: 0, version: 'x', replayId: '0123456789012345' };
const records = normalizeHistory([
  row, { ...row, time: t / 1000, rank: 0, replayId: '' },
  { ...row, time: t + 1000, replayId: 'not-an-id' },
  ...[NaN, -1, 0, 0.1, now + 1].map(time => ({ ...row, time })),
], now);
assert.equal(records.length, 2);
assert.equal(records[0].time, t + 1000);
assert.equal(records[0].replayId, undefined);
assert.equal(records[1].replayId, row.replayId);
assert.equal(records[1].rank, 1);

assert.equal(normalizeHistory([row, { ...row, time: t + 123 }], now).length, 1);
assert.equal(normalizeHistory([row, { ...row, replayId: '0123456789012346' }], now).length, 2);
const noReplay = { ...row, replayId: '' };
const collision = { ...row, replayId: '0123456789012346', rank: 2 };
const ambiguous = { ...noReplay, rank: 3, resultAt: stamp(3, 5) };
for (const rows of [[ambiguous, row, collision], [row, ambiguous, collision], [row, collision, ambiguous]]) {
  assert.deepEqual(normalizeHistory(rows, now).map(m => [m.replayId, m.rank]),
    [[row.replayId, 1], [collision.replayId, 2]]);
}
assert.equal(normalizeHistory([row, { ...noReplay, time: t + 123 }, { ...row, time: t + 123 }], now).length, 1);
assert.equal(normalizeHistory([noReplay, { ...noReplay, time: t + 123, replayId: '0000000000000000' }], now).length, 2);
// A correction can arrive before an anonymous public row, and another
// normalization pass (e.g. cached history) must not forget its old tuple.
const shifted = { ...row, time: t + 777, resultAt: stamp(3, 5) };
const normalized = normalizeHistory(normalizeHistory([row, shifted], now), now);
for (const rows of [[...normalized, noReplay], [noReplay, ...normalized]]) {
  assert.deepEqual(normalizeHistory(rows, now), normalized);
}
assert.deepEqual(normalizeHistory([...normalized, collision, ambiguous], now).map(m => [m.replayId, m.rank]),
  [[row.replayId, 1], [collision.replayId, 2]], 'an old alias shared by another replay is ambiguous');
assert.equal(normalizeHistory([...normalized, { ...noReplay, time: t + 1 }], now).length, 2);
assert.deepEqual(normalized, normalizeHistory([shifted], now), 'aliases remain private');
const binding = { platform: 'STEAM_CN', gameUid: '45678', verified: true };
const globalBinding = { ...binding, platform: 'STEAM_GLOBAL' };
const local: LibraryAccount = {
  platform: 'STEAM', role: 'MAIN', observedAt: '2024-03-01T10:11:12Z',
  snapshot: { playerId: 45678, name: '玩家', level: 10, exp: 0, heroes: [], skins: [], altArts: [], matches: [row] },
};
const cloud: LibraryAccount = {
  ...local, platform: 'PHONE_CN', observedAt: '2024-04-01T12:00:00Z',
  snapshot: { ...local.snapshot, name: '新昵称', level: 21, matches: [
    { ...row, time: t / 1000, replayId: '' }, { ...noReplay, time: stamp(3, 2), rank: 2 },
  ] },
};
assert.ok(!supportsCnLookup('STEAM_GLOBAL') && !supportsCnLookup('unknown'));
assert.ok(supportsCnLookup('ANDROID_CN'));
assert.equal(savedHistory(globalBinding, [local], cloud, '45678'), null);
assert.equal(savedHistory({ ...binding, gameUid: '45679' }, [local], cloud), null);
assert.equal(savedHistory(binding, [], cloud, '9999'), null);
assert.equal(savedHistory({ ...binding, verified: false }, [local], cloud, '45678'), null);
assert.equal(savedHistory(binding, [], cloud), null);
assert.equal(savedHistory(binding, [local], cloud, '9999')?.source, 'local');
assert.equal(savedHistory(globalBinding, [{ ...local, platform: 'STEAM_GLOBAL' }], cloud)?.source, 'local');
assert.equal(savedHistory(binding, [], cloud, '45678')?.source, 'cloud');
const ahead = Date.now() + 60_000;
const futureLocal = { ...local, snapshot: { ...local.snapshot, matches: [{ ...noReplay, time: ahead }] } };
const skewedCloud = { ...cloud, snapshot: { ...cloud.snapshot, matches: [{ ...row, time: ahead - 1000 }] } };
assert.deepEqual(savedHistory(binding, [futureLocal], skewedCloud, '45678', ahead)?.records.map(m => m.time),
  [ahead - 1000], 'adjusting the remote clock must not admit future device rows');
const combined = savedHistory(binding, [local], cloud, '45678');
assert.ok(combined);
assert.equal(combined.source, 'combined');
assert.equal(combined.name, '新昵称');
assert.equal(combined.level, 21);
assert.deepEqual(combined.records.map(m => m.time), [stamp(3, 2), t]);
assert.equal(combined.records[1].replayId, row.replayId);
const player = { uid: binding.gameUid, nick: '玩家', level: 1, online: false, matches: [row] };
assert.equal(publicHistory(binding, player).source, 'public');
assert.throws(() => publicHistory(globalBinding, player), /PROFILE_ID_MISMATCH/);
assert.throws(() => publicHistory(binding, { ...player, uid: '45679' }), /PROFILE_ID_MISMATCH/);

const history = normalizeHistory([
  { ...noReplay, time: stamp(1, 0) }, // previous year
  row, { ...noReplay, mapId: 4, time: t + 1000 }, { ...noReplay, mapId: 999, time: t + 2000 },
  { ...noReplay, time: stamp(3, 1, 0) }, { ...noReplay, rank: 2, heroId: 129, time: stamp(3, 1, 22) },
], now);
const fresh = publicHistory(binding, { ...player, matches: [{ ...row, time: t + 123 }, { ...noReplay, time: stamp(4, 1) }] });
assert.equal(mergeProfileHistory(combined, fresh)?.records.length, 3);
assert.equal(mergeProfileHistory(combined, fresh)?.records[0].time, stamp(4, 1));
assert.equal(mergeProfileHistory(combined), combined);
// A correction belongs to its replay and its own observation time. Do not
// turn it into a second match or overwrite it with an older cache or rank 0.
const legacy = { ...local, snapshot: { ...local.snapshot, matches: [{ ...row, rank: 2 }] } };
const oldLoss = savedHistory(binding, [legacy]);
const correction = publicHistory(binding, {
  ...player, observedAt: '2024-03-03T19:00:00Z', matches: [{ ...row, time: t + 123 }],
});
const corrected = mergeProfileHistory(oldLoss, correction)!;
assert.equal(corrected.records.length, 1);
assert.equal(corrected.records[0].rank, 1);
assert.equal(corrected.records[0].time, t + 123);
const correctedFields = publicHistory(binding, {
  ...player, observedAt: '2024-03-03T19:00:00Z', matches: [{ ...row, time: t / 1000 + 1, heroId: 129, mapId: 4 }],
});
const fixed = mergeProfileHistory(oldLoss, correctedFields)!;
assert.deepEqual(fixed.records.map(r => [r.time, r.heroId, r.mapId, r.rank]), [[t + 1000, 129, 4, 1]]);
const inventoryOnly = {
  ...legacy, observedAt: '2024-03-07T10:00:00Z',
  snapshot: { ...legacy.snapshot, matches: [{ ...row, rank: 2, resultAt: Date.parse('2024-03-01') }] },
};
const earlierResult = savedHistory(binding, [inventoryOnly]);
assert.deepEqual(mergeProfileHistory(earlierResult, correctedFields)?.records, fixed.records);
assert.deepEqual(mergeProfileHistory(savedHistory(binding, [{ ...legacy, observedAt: inventoryOnly.observedAt }]),
  correctedFields)?.records, fixed.records, 'inventory cannot timestamp an undated legacy game');
const knownNewer = savedHistory(binding, [{
  ...inventoryOnly, snapshot: { ...inventoryOnly.snapshot, matches: [{ ...row, rank: 2, resultAt: Date.parse('2024-03-06') }] },
}]);
assert.deepEqual(mergeProfileHistory(knownNewer, correctedFields)?.records, knownNewer?.records);
// A newer observation with a numeric rank but no known mode cannot erase
// a usable match, including its timestamp, hero, streak and replay link.
const unknownMode = { ...row, time: stamp(3, 2), heroId: 129, mapId: 999, resultAt: stamp(3, 4) };
// An explicit change to team/solo/practice play is not an absent result.
for (const mapId of [2, 5, 8, 11]) for (const rank of [0, 1]) {
  const personal = { ...row, resultAt: stamp(3, 1) };
  const revised = { ...row, mapId, rank, time: t + 2000, heroId: 129, resultAt: stamp(3, 2) };
  for (const rows of [[personal, revised], [revised, personal]]) {
    const result = normalizeHistory(rows, now);
    assert.deepEqual(result, normalizeHistory([revised], now));
    const stats = profilePeriod(result, gameCatalog.modes, leap.start, leap.end).stats;
    assert.equal(stats.total, 1);
    assert.equal(stats.winRate, null);
    assert.equal(stats.averagePvpRank, null);
    assert.deepEqual(normalizeHistory([...result, unknownMode, personal], now), result);
    assert.equal(normalizeHistory([...result, { ...personal, resultAt: stamp(3, 3) }], now)[0].mapId, 1);
  }
}
for (const rows of [[row, unknownMode], [unknownMode, row]]) {
  const resolved = normalizeHistory(rows, now);
  assert.deepEqual(resolved, normalizeHistory([row], now));
  assert.equal(profilePeriod(resolved, gameCatalog.modes, leap.start, leap.end).stats.wins, 1);
  assert.equal(normalizeHistory([...resolved, { ...row, rank: 2, resultAt: stamp(3, 3) }], now)[0].rank, 2);
}
assert.equal(profilePeriod(corrected.records, gameCatalog.modes, leap.start, leap.end).stats.wins, 1);
assert.equal(mergeProfileHistory(oldLoss, publicHistory(binding, player))?.records[0].rank, 1);
for (const [rank, observedAt] of [[2, '2024-03-02'], [0, '2024-03-04'], [75, '2024-03-04']] as const) {
  const other = publicHistory(binding, { ...player, observedAt, matches: [{ ...row, rank }] });
  assert.equal(mergeProfileHistory(corrected, other)?.records[0].rank, 1);
}
const newerLocal = { ...local, platform: 'STEAM_CN', observedAt: '2024-03-03T10:11:12Z',
  snapshot: { ...local.snapshot, matches: [row, { ...noReplay, time: t + 20_000 }] } };
const aliasHistory = savedHistory(binding, [newerLocal, legacy, { ...local, platform: 'STEAM_GLOBAL' }]);
assert.deepEqual(aliasHistory?.records.map(r => [r.time, r.rank]), [[t + 20_000, 1], [t, 1]]);
const period = profilePeriod(history, gameCatalog.modes, leap.start, leap.end);
assert.equal(period.stats.total, 5);
assert.equal(period.stats.winRate, 75);
assert.equal(period.stats.longestWinStreak, 2);
assert.deepEqual(period.stats.recentReplayIds, [row.replayId, undefined, undefined, undefined]);
assert.equal(profileReplayPath(row.replayId), '/player/replay?mid=0123456789012345&server=cn&history=off');
for (const bad of [undefined, '', '0000000000000000', '123456789012345', row.replayId + '&server=int', 'x'.repeat(16)]) {
  assert.equal(profileReplayPath(bad), undefined);
}
assert.equal(period.active, 2);
assert.deepEqual(period.days[59], { count: 3, wins: 2, decided: 2 });
assert.deepEqual(period.days[60], { count: 2, wins: 1, decided: 2 });
assert.deepEqual(period.heroes.map(g => g.id), [102, 129]);
assert.equal(profilePeriod([], [], leap.start, leap.end).stats.winRate, null);

const none = { name: false, results: false, heroes: false, calendar: false };
const name = '小星星 🌠';
// Cloud/task and device/card totals can overlap. The period is deliberately
// led by hero 102 while the top career hero never appeared in that period.
const heroUsage = [
  { id: 104, fightCount: 400, source: 'task', owned: false }, { id: 129, fightCount: 128 },
  { id: 102, fightCount: 109 }, { id: 150, fightCount: 11 }, { id: 160, fightCount: 3 },
  { id: 151, fightCount: 11 }, { id: 1, fightCount: 0 }, { id: 2, fightCount: 99.5 },
  { id: -1, fightCount: 500 }, { id: 123, fightCount: Infinity },
];
const countersCloud = { ...cloud, official: { inventory: [], heroUsage }, snapshot: { ...cloud.snapshot, matches: [] } };
const countersLocal = { ...local, snapshot: { ...local.snapshot, heroes: [
  { id: 104, fightCount: 386 }, { id: 102, fightCount: 150 }, { id: 177 },
] } };
const heroHistory = savedHistory(binding, [countersLocal], countersCloud, binding.gameUid)!;
assert.deepEqual(heroHistory.careerHeroes, [
  { id: 104, fightCount: 400 }, { id: 102, fightCount: 150 }, { id: 129, fightCount: 128 },
  { id: 150, fightCount: 11 }, { id: 151, fightCount: 11 },
]);
assert.equal(savedHistory(binding, [countersLocal], countersCloud, 'another')?.careerHeroes?.[0].fightCount, 386);
assert.equal(savedHistory({ ...binding, verified: false }, [countersLocal], countersCloud, binding.gameUid), null);
assert.equal(savedHistory(binding, [{ ...countersLocal, platform: 'STEAM_GLOBAL' }]), null);
const heroOnly = savedHistory(binding, [], countersCloud, binding.gameUid)!;
assert.equal(mergeProfileHistory(heroOnly, fresh)?.cloudUid, binding.gameUid);
assert.deepEqual(mergeProfileHistory(heroOnly, fresh)?.careerHeroes, heroOnly.careerHeroes);
assert.equal(fresh.careerHeroes, undefined);
const shareHeroes = { ...none, heroes: true };
const heroCard = createCard(period, name, shareHeroes, false, undefined, heroHistory.careerHeroes);
assert.deepEqual(heroCard, { ...leap, careerHeroes: heroHistory.careerHeroes });
assert.ok(encodeCard(heroCard).startsWith('#v4.'));
assert.deepEqual(decodeCard(encodeCard(heroCard)), heroCard);
assert.equal(decodeCard(encodeCard(heroCard).replace('#v4.', '#v3.')), null);
assert.deepEqual(createCard(period, name, none, false, undefined, heroHistory.careerHeroes), leap);
assert.deepEqual(createCard(period, name, shareHeroes, true, undefined, heroHistory.careerHeroes),
  { ...leap, filtered: true, heroes: [102, 129] });
const legacyPortraits = createCard(period, name, shareHeroes);
assert.deepEqual(decodeCard(encodeCard(legacyPortraits)), { ...leap, heroes: [102, 129] });

// The role card may have a larger count than the number of completed games.
// Both figures are independent of the selected year and the recorded results.
const cloudCounters = [
  { id: 104, fightCount: 400, doneCount: 360, winCount: 270, source: 'task' },
  { id: 129, fightCount: 200, doneCount: 200, winCount: 0 },
  { id: 102, fightCount: 150, doneCount: 150, winCount: 141 },
];
const withWinCounts = savedHistory(binding, [countersLocal], {
  ...cloud, official: { inventory: [], heroUsage: cloudCounters },
}, binding.gameUid)!;
const top = withWinCounts.careerHeroes!;
assert.deepEqual(top.map(heroCareerResults), [
  { matches: 360, wins: 270 }, { matches: 200, wins: 0 }, { matches: 150, wins: 141 },
]);
assert.equal(top[0].fightCount, 400);
assert.deepEqual(mergeProfileHistory(withWinCounts, fresh)?.careerHeroes, top);
assert.deepEqual(rankCareerHeroes(top, [{ id: 104, fightCount: 400 }]), top);
assert.deepEqual(rankCareerHeroes(top, [{ id: 104, fightCount: 401 }])?.[0], { id: 104, fightCount: 401 });
assert.deepEqual(rankCareerHeroes([{ id: 104, fightCount: 401 }], top)?.[0], { id: 104, fightCount: 401 });
assert.deepEqual(heroCareerResults({ id: 1, fightCount: 70, winCount: 63 }), { matches: 70, wins: 63 });
assert.equal(heroCareerResults({ id: 1, fightCount: 70 }), undefined);
for (const invalid of [
  { winCount: -1 }, { winCount: 8.5 }, { winCount: 21 }, { winCount: '8' }, { winCount: null },
  { doneCount: 0, winCount: 0 }, { doneCount: 7 }, { doneCount: 22 }, { doneCount: 8.5 }, { doneCount: null },
]) {
  const raw = { id: 1, fightCount: 20, doneCount: 20, winCount: 8, ...invalid } as typeof top[number];
  assert.equal(heroCareerResults(raw), undefined);
  assert.deepEqual(rankCareerHeroes([raw]), [{ id: 1, fightCount: 20 }]);
  assert.equal(decodeCard(encodeCard({ ...heroCard, careerHeroes: [raw] })), null);
}
const allStats = { ...shareHeroes, results: true };
const withRates = createCard(period, name, allStats, false, undefined, top);
assert.ok(encodeCard(withRates).startsWith('#v6.'));
assert.deepEqual(decodeCard(encodeCard(withRates))?.careerHeroes, top);
assert.equal(decodeCard(encodeCard(withRates).replace('#v6.', '#v5.')), null);
assert.equal(decodeCard(encodeCard({ ...withRates, filtered: true })), null);
assert.equal(decodeCard(encodeCard({ ...heroCard, careerHeroes: [{ id: 104, fightCount: 30, doneCount: 20 }] })), null);
const noRates = createCard(period, name, shareHeroes, false, undefined, top);
assert.deepEqual(noRates.careerHeroes, top.map(({ id, fightCount }) => ({ id, fightCount })));
assert.ok(encodeCard(noRates).startsWith('#v4.'));
assert.equal(createCard(period, name, { ...none, results: true }, false, undefined, top).careerHeroes, undefined);
assert.equal(createCard(period, name, allStats, true, undefined, top).careerHeroes, undefined);
assert.deepEqual(createCard(profilePeriod([], [], leap.start, leap.end), name, allStats, false, undefined, top).careerHeroes, top);
for (const invalid of [
  { filtered: true }, { heroes: [102] }, { careerHeroes: [] },
  { careerHeroes: [{ id: 104, fightCount: 400, playerId: 45678 }] },
  { careerHeroes: [{ id: 104, fightCount: 0 }] },
  { careerHeroes: [{ id: 102, fightCount: 1 }, { id: 102, fightCount: 1 }] },
  { careerHeroes: [{ id: 102, fightCount: 1 }, { id: 104, fightCount: 500 }] },
]) assert.equal(decodeCard(encodeCard({ ...heroCard, ...invalid } as ProfileCard)), null);
const card = createCard(period, name, { ...none, results: true });
assert.deepEqual(card, { ...leap, results: { total: 5, wins: 3, decided: 4, best: 2,
  form: ['win', 'win', 'win', 'loss'], formHeroIds: [102, 102, 102, 129], active: 2 } });
assert.deepEqual(decodeCard(encodeCard(card)), card);
assert.deepEqual(createCard(period, name, { ...none, heroes: true }), { ...leap, heroes: [102, 129] });
assert.deepEqual(createCard(period, name, { ...none, calendar: true }), { ...leap, days: period.days.map(d => d.count) });
assert.equal(decodeCard(encodeCard(createCard(period, name, none))), null);
const full = createCard(period, name + '\u202e', { name: true, results: true, heroes: true, calendar: true });
assert.equal(full.name, name);
assert.deepEqual(decodeCard(encodeCard(full)), full);
assert.ok(!JSON.stringify(full).includes(row.replayId));
assert.ok(!JSON.stringify(decodeCard(encodeCard(full))).includes(row.replayId));
assert.equal(decodeCard(encodeCard({ ...full, results: { ...full.results, replayId: row.replayId } } as ProfileCard)), null);
assert.ok(encodeCard(full).length < 2000);

// Lifetime totals must not replace the record count used for the calendar or the form.
const counters = { matches: 8200, wins: 4123 };
const extra = { ...counters, heroes: 47, privateId: 'private' };
const combinedCard = createCard(period, name, { name: true, results: true, heroes: true, calendar: true },
  false, extra, heroHistory.careerHeroes);
assert.deepEqual(decodeCard(encodeCard(combinedCard)), combinedCard);
assert.deepEqual(combinedCard.career, counters);
assert.deepEqual(combinedCard.careerHeroes, heroHistory.careerHeroes);
assert.equal(combinedCard.results?.total, 5);
assert.equal(combinedCard.heroes, undefined);
assert.ok(encodeCard(combinedCard).length < 2000);
const noGamesCard = createCard(profilePeriod([], [], leap.start, leap.end), name,
  { ...shareHeroes, results: true }, false, extra, heroHistory.careerHeroes);
assert.deepEqual(decodeCard(encodeCard(noGamesCard)), { ...heroCard, career: counters });
const lifetime = createCard(period, name, { ...none, results: true, calendar: true }, false, extra);
assert.deepEqual(lifetime.career, counters);
assert.equal(lifetime.results?.total, 5);
assert.equal(lifetime.days?.reduce((sum, n) => sum + n, 0), 5);
assert.deepEqual(lifetime.results?.form, card.results?.form);
assert.ok(encodeCard(lifetime).startsWith('#v6.'));
assert.deepEqual(decodeCard(encodeCard(lifetime)), lifetime);
const noCalendar = createCard(period, name, { ...none, results: true }, false, extra);
const decoded = decodeCard(encodeCard(noCalendar))!;
assert.equal(decoded.days, undefined);
assert.equal(cardActiveDays(decoded), 2);
assert.deepEqual(decoded.career, counters);
assert.equal(decoded.results?.decided, 4);
assert.equal(decoded.results?.wins, 3);
assert.equal(decodeCard(encodeCard(lifetime).replace('#v6.', '#v2.')), null);
assert.equal(decodeCard(encodeCard(card).replace('#v6.', '#v1.')), null);
const legacyRecord: ProfileCard = { ...leap, results: { total: 5, wins: 3, decided: 4, best: 2, form: ['win', 'win', 'win', 'loss'] } };
const legacyBoth = { ...legacyRecord, career: counters, days: lifetime.days };
const legacyActive = { ...legacyBoth, results: { ...legacyRecord.results!, active: 2 } };
const legacyRates = { ...legacyActive, careerHeroes: top };
for (const [prefix, oldCard] of [['#v3.', legacyActive], ['#v5.', legacyRates]] as const) {
  const hash = encodeCard(oldCard);
  assert.ok(hash.startsWith(prefix));
  assert.deepEqual(decodeCard(hash), oldCard);
  assert.equal(decodeCard(hash.replace(prefix, '#v6.')), null);
}
for (const [prefix, oldCard] of [['#v1.', legacyRecord], ['#v2.', legacyBoth]] as const) {
  const hash = encodeCard(oldCard);
  assert.ok(hash.startsWith(prefix));
  assert.deepEqual(decodeCard(hash), oldCard);
  assert.equal(decodeCard(hash.replace(prefix, '#v3.')), null);
}
assert.equal(cardActiveDays(legacyRecord), undefined);
assert.equal(cardActiveDays(legacyBoth), 2);
for (const active of [0, -1, 1.1, 6, '2', null, 3]) {
  assert.equal(decodeCard(encodeCard({ ...lifetime, results: { ...lifetime.results, active } } as ProfileCard)), null);
}
assert.equal(decodeCard(encodeCard({ ...noCalendar, end: leap.start })), null);
assert.equal(decodeCard(encodeCard({ ...lifetime, days: Array(366).fill(0) })), null);
assert.equal(decodeCard(encodeCard({ ...lifetime, career: extra })), null);
assert.equal(decodeCard(encodeCard({ ...lifetime, filtered: true })), null);
assert.deepEqual(createCard(period, name, { ...none, calendar: true }, false, extra),
  { ...leap, days: period.days.map(d => d.count) });
assert.deepEqual(createCard(period, name, { ...none, results: true }, true, extra),
  { ...card, filtered: true });
const zeroWins = { matches: 7, wins: 0 };
const totalsOnly = createCard(profilePeriod([], [], leap.start, leap.end), name,
  { ...none, results: true, calendar: true }, false, zeroWins);
assert.deepEqual(decodeCard(encodeCard(totalsOnly)), { ...leap, career: zeroWins });
for (const invalid of [
  { matches: 20 }, { wins: 10 }, { matches: 0, wins: 0 }, { matches: 10, wins: -1 },
  { matches: 4, wins: 5 }, { matches: 7.5, wins: 2 }, { matches: 1, wins: 0.1 },
  { matches: Number.MAX_SAFE_INTEGER + 1, wins: 11 },
]) {
  assert.deepEqual(createCard(period, name, { ...none, results: true }, false, invalid), card);
  assert.equal(decodeCard(encodeCard({ ...lifetime, career: invalid } as ProfileCard)), null);
}
const totalsResponse = publicHistory(binding, { ...player, career: extra, matches: [] });
assert.deepEqual(mergeProfileHistory(combined, totalsResponse)?.career, counters);
assert.equal(mergeProfileHistory(combined, totalsResponse)?.records.length, combined.records.length);
const cloudOnlyTotals = { ...combined, career: counters, records: [] };
const mergedTotals = mergeProfileHistory(cloudOnlyTotals, { ...fresh, career: { matches: 9000 } });
assert.deepEqual(mergedTotals?.career, counters);
assert.equal(mergedTotals?.cloudUid, binding.gameUid);
assert.equal(mergedTotals?.records.length, fresh.records.length);

// A device inventory does not make earlier cloud totals fresher than a
// later public career, even if the public response has no match rows.
const priorCareer = { matches: 100, wins: 50, heroes: 1, adorns: 0, skins: 0 };
const laterCareer = { matches: 200, wins: 160 };
const device = { ...local, observedAt: '2024-05-03T00:00:00Z' };
const olderCloud = { ...cloud, observedAt: '2024-05-01T00:00:00Z', official: { career: priorCareer, inventory: [] } };
const deviceAndCloud = savedHistory(binding, [device], olderCloud, binding.gameUid)!;
assert.equal(deviceAndCloud.observedAt, Date.parse(device.observedAt));
assert.equal(deviceAndCloud.careerObservedAt, Date.parse(olderCloud.observedAt));
for (const matches of [[], [row]]) {
  const correctedCareer = publicHistory(binding, { ...player, career: laterCareer, matches, observedAt: '2024-05-02T00:00:00Z' });
  const merged = mergeProfileHistory(deviceAndCloud, correctedCareer)!;
  assert.deepEqual(merged.career, laterCareer);
  assert.equal(merged.careerObservedAt, correctedCareer.observedAt);
  assert.deepEqual(latestCareer(merged, deviceAndCloud).career, laterCareer);
  assert.deepEqual(mergeProfileHistory(merged, deviceAndCloud)?.career, laterCareer);
}
const middle = savedHistory(binding, [local, device], olderCloud, binding.gameUid)!;
assert.deepEqual(middle.career, { matches: 100, wins: 50 });
assert.equal(middle.careerObservedAt, Date.parse(olderCloud.observedAt));

const many = profilePeriod(normalizeHistory(Array.from({ length: 19 }, (_, i) =>
  ({ ...noReplay, time: stamp(3, i + 1), heroId: i < 10 ? 102 : 102 + i }))), gameCatalog.modes, leap.start, leap.end);
assert.equal(createCard(many, name, { ...none, heroes: true }).heroes?.length, 5);
assert.equal(many.stats.recentForm.length, 10);
assert.deepEqual(many.stats.recentHeroIds, [102, 112, 113, 114, 115, 116, 117, 118, 119, 120]);
const trendFields = { ...none, results: true };
// Include holes, an unknown result, a missing hero and more than a page of games.
const replayRows = Array.from({ length: 14 }, (_, i) => ({
  ...row, time: stamp(3, i + 1), rank: i === 12 ? 0 : i % 2 + 1, heroId: i === 11 ? 0 : 102,
  replayId: i === 9 ? '' : '00000000000001' + String(i).padStart(2, '0'),
}));
const replayPeriod = profilePeriod(normalizeHistory(replayRows), gameCatalog.modes, leap.start, leap.end);
assert.deepEqual(replayPeriod.stats.recentReplayIds,
  [3, 4, 5, 6, 7, 8, 9, 10, 11, 13].map(i => replayRows[i].replayId || undefined));
assert.equal(replayPeriod.stats.recentHeroIds[8], null);
const lossPeriod = filteredPeriod(replayPeriod, gameCatalog.modes, undefined, { outcome: 'loss' });
assert.deepEqual(lossPeriod.stats.recentReplayIds, [1, 3, 5, 7, 9, 11, 13].map(i => replayRows[i].replayId || undefined));
const sharedLoss = decodeCard(encodeCard(createCard(lossPeriod, name, trendFields, true)))!;
assert.deepEqual(sharedLoss.results?.formHeroIds, lossPeriod.stats.recentHeroIds);
assert.ok(!JSON.stringify(sharedLoss).includes('00000000000001'));
const trend = createCard(many, name, trendFields);
assert.ok(encodeCard(trend).startsWith('#v6.'));
assert.deepEqual(decodeCard(encodeCard(trend))?.results?.formHeroIds, many.stats.recentHeroIds);
assert.equal(decodeCard(encodeCard(trend).replace('#v6.', '#v3.')), null);
assert.equal(createCard(many, name, { ...trendFields, results: false }).results, undefined);
assert.deepEqual(full.results?.formHeroIds, period.stats.recentHeroIds);
assert.equal(trend.heroes, undefined);
const noHero = { ...many, stats: { ...many.stats, recentHeroIds: Array(10).fill(null) } };
assert.equal(createCard(noHero, name, trendFields).results?.formHeroIds, undefined);
const partialHero = { ...many, stats: { ...many.stats, recentHeroIds: [null, ...many.stats.recentHeroIds.slice(1)] } };
assert.deepEqual(decodeCard(encodeCard(createCard(partialHero, name, trendFields)))?.results?.formHeroIds,
  partialHero.stats.recentHeroIds);
for (const formHeroIds of [[], [102], Array(10).fill(null), Array(11).fill(129),
  ...[0, -1, 0.1, 1000001, '102', { id: 102 }].map(id => [id, ...many.stats.recentHeroIds.slice(1)])]) {
  const bad = { ...trend, results: { ...trend.results!, formHeroIds } } as ProfileCard;
  assert.equal(decodeCard(encodeCard(bad)), null);
}
const selected = filteredPeriod(period, gameCatalog.modes, leap.start + 60, { hero: '129', mode: '1', outcome: 'loss' });
assert.deepEqual(createCard(selected, name, trendFields, true).results?.formHeroIds, [129]);
const one = createCard(selected, name, { name: false, results: true, calendar: true, heroes: true }, true);
assert.deepEqual(decodeCard(encodeCard(one)), {
  start: leap.start + 60, end: leap.start + 60, filtered: true, days: [1], heroes: [129],
  results: { total: 1, decided: 1, wins: 0, best: 0, form: ['loss'], formHeroIds: [129], active: 1 },
});
assert.equal(filteredPeriod(period, gameCatalog.modes, undefined, { outcome: 'win' }).stats.longestWinStreak, 2);
assert.equal(filteredPeriod(period, gameCatalog.modes, undefined, { hero: '129', outcome: 'win' }).stats.total, 0);
assert.equal(filteredPeriod(period, gameCatalog.modes, undefined, {}), period);
for (const bad of ['', '#v1.', '#v1.A', '#v1.' + 'x'.repeat(3001), '#v2.e30', '#v1.%%%%']) {
  assert.equal(decodeCard(bad), null);
}
for (const bad of [
  { ...card, end: leap.start + 366 }, { ...card, days: [1] }, { ...card, heroes: [1, 1] },
  { ...card, results: { ...card.results, wins: 10 } }, { ...card, name: 'a'.repeat(33) },
  { ...card, results: null }, { ...card, heroes: [Number.MAX_SAFE_INTEGER] },
  { ...card, name: 'a\u202eb' }, { ...card, gameUid: '45678' }, { ...card, results: { ...card.results, active: 10 } },
  { ...full, days: Array(366).fill(0) }, { ...card, results: { ...card.results, form: ['win', 'win', 'win', 'win'] } },
]) {
  assert.equal(decodeCard(encodeCard(bad as ProfileCard)), null);
}
console.log('PASS player profile, calendar and share card', Intl.DateTimeFormat().resolvedOptions().timeZone);
