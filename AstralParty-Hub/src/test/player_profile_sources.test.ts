import assert from 'node:assert/strict';
import { loadProfileHistory, refreshAfter, reserveRefresh } from '../shared/profileHistoryLoader.ts';
import { readProfilePages, type HistoryPage } from '../shared/profileHistoryPages.ts';
import { profileRequests } from '../shared/profileRequests.ts';

const signal = new AbortController().signal;
const binding = { platform: 'STEAM_CN', gameUid: '45678', verified: true };
const globalBinding = { ...binding, platform: 'STEAM_GLOBAL' };
const time = Date.UTC(2024, 2, 1, 10);
const rows = Array.from({ length: 1123 }, (_, i) => ({
  time: time - i * 60000, rank: i % 3 + 1, heroId: 102, mapId: 1, replayId: String(1000000000000000 + i),
}));
const first = {
  platform: binding.platform, playerId: binding.gameUid, level: 7, name: 'local', observedAt: '2024-03-01',
  matches: rows.slice(0, 500), next: { playedAt: rows[499].time, recordKey: '499' },
};
let pages = 0, cloudReads = 0, lookups = 0;
const native = {
  async page({ platform, playerId, before }: {platform: string; playerId: string; before: HistoryPage['next']}) {
    pages++;
    assert.equal(playerId, binding.gameUid);
    const i = before ? Number(before.recordKey) + 1 : 0;
    const matches = rows.slice(i, i + 500);
    const next = i + 500 >= rows.length ? null : { playedAt: rows[i + 499].time, recordKey: String(i + 499) };
    const heroes = before ? undefined : [{ id: 129, fightCount: 1789 }];
    return { ...first, platform, playerId, matches, next, heroes };
  },
  async cloud() { cloudReads++; return {}; },
};
let offline = false;
globalThis.fetch = async (url, init) => {
  lookups++;
  assert.equal(String(url), '/api/player/public');
  assert.equal(new Headers(init?.headers).get('Authorization'), null);
  if (offline) throw new Error('test outage');
  return Response.json({ player: {
    uid: binding.gameUid, nick: 'public', level: 8,
    matches: [
      { ...rows[0], time: time + 123 }, // same replay, different precision
      { ...rows[0], time: time + 60000, replayId: '2000000000000000' },
    ],
  } });
};

const publicOnly = await loadProfileHistory({ ...binding, verified: false }, 'unverified', signal, false, native);
assert.equal(publicOnly.history?.source, 'public');
assert.equal(publicOnly.history?.records.length, 2);
assert.deepEqual([pages, cloudReads, lookups], [0, 0, 1]);
const denied = await loadProfileHistory({ ...globalBinding, verified: false }, 'global', signal, false, native);
assert.equal(denied.failure, 'unverified');
assert.deepEqual([pages, cloudReads, lookups], [0, 0, 1]);

const verified = await loadProfileHistory(binding, 'verified', signal, false, native);
assert.equal(verified.history?.records.length, 1124);
assert.deepEqual(verified.history?.careerHeroes, [{ id: 129, fightCount: 1789 }]);
assert.equal(verified.history?.records[0].time, time + 60000);
assert.equal(verified.history?.includesPublic, true);
assert.equal(verified.partial, false);
await loadProfileHistory(binding, 'verified', signal, false, native);
assert.deepEqual([pages, cloudReads, lookups], [3, 1, 1], 'reuse across route remounts');
assert.ok(reserveRefresh('verified', binding));
assert.ok(refreshAfter('verified', binding) > Date.now());
assert.ok(!reserveRefresh('verified', binding));
offline = true;
const fallback = await loadProfileHistory(binding, 'verified', signal, true, native);
assert.equal(fallback.partial, true);
assert.equal(fallback.history?.records.length, 1124, 'public lookup outage must not remove the earlier public game');
assert.equal(fallback.history?.records[0].time, time + 60000);
assert.deepEqual([pages, cloudReads, lookups], [6, 2, 2]);

const global = await loadProfileHistory(globalBinding, 'verified-global', signal, false, native);
assert.equal(global.history?.records.length, 1123);
assert.deepEqual([pages, cloudReads, lookups], [9, 2, 2]);
profileRequests.clearPrivate();
await loadProfileHistory(globalBinding, 'verified-global', signal, false, native);
assert.equal(pages, 12, 'account change invalidates private sources');

const partial = await readProfilePages(binding, async args => {
  if (args.before) throw new Error('simulated RPC failure');
  return first;
}, signal);
assert.equal(partial.partial, true);
assert.equal(partial.account?.snapshot.matches?.length, 500);
const cancel = new AbortController();
const timedOut = await readProfilePages(binding, async args => {
  if (!args.before) return first;
  cancel.abort();
  return new Promise<never>(() => {});
}, cancel.signal);
assert.equal(timedOut.account?.snapshot.matches?.length, 500);
assert.ok(timedOut.partial);
await assert.rejects(readProfilePages(binding, async args =>
  args.before ? { ...first, playerId: '99999' } : first, signal), /MISMATCH/);
const repeated = await readProfilePages(binding, async () => first, signal);
assert.ok(repeated.partial, 'a repeated cursor cannot loop forever');
const sameKey = await readProfilePages(binding, async ({ before }) => {
  const channel = !before ? 'STEAM_CN' : before.channel === 'STEAM_CN' ? 'STEAM' : null;
  return { ...first, matches: [rows[0]], next: channel ? { ...first.next, channel } : null };
}, signal);
assert.equal(sameKey.partial, false, 'a channel change breaks ties on the last row of the previous page');
assert.equal(sameKey.account?.snapshot.matches?.length, 3);
const foreign = await readProfilePages(binding, async () => ({
  ...first, next: { ...first.next, channel: 'STEAM_GLOBAL' },
}), signal);
assert.ok(foreign.partial);
// The same account can be saved between pages, even with equal wall clocks.
let reads = 0;
const interleaved = await readProfilePages(binding, async ({ before }) => {
  const revision = ++reads === 1 ? 1 : 2;
  const row = before ? rows[1] : rows[0];
  return { ...first, revision, level: revision, matches: [{ ...row, rank: revision }], next: before ? null : first.next };
}, signal);
assert.equal(reads, 4);
assert.equal(interleaved.partial, false);
assert.equal(interleaved.account?.snapshot.level, 2);
assert.deepEqual(interleaved.account?.snapshot.matches?.map(m => m.rank), [2, 2]);
reads = 0;
const changing = await readProfilePages(binding, async () => ({ ...first, revision: ++reads }), signal);
assert.equal(reads, 4, 'continual writes should not cause an unlimited retry loop');
assert.equal(changing.account, null);
assert.ok(changing.partial);
// A public profile with career counters but no match rows still supports a career card.
globalThis.fetch = async () => Response.json({
  player: { uid: '78236', nick: 'empty', matches: [], career: { matches: 5400, wins: 2650 } },
});
const totalsOnly = await loadProfileHistory({ ...binding, gameUid: '78236', verified: false }, 'career-only', signal, false);
assert.deepEqual(totalsOnly.history?.career, { matches: 5400, wins: 2650 });
assert.equal(totalsOnly.history?.records.length, 0);
assert.equal(totalsOnly.failure, undefined);
console.log('PASS profile permissions, public updates, paging over 1000, retry fallback and cache isolation');
