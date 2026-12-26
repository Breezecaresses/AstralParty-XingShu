import assert from 'node:assert/strict';
import { cachedProfileHistory, loadProfileHistory, reserveRefresh, supplementProfileForShare } from '../shared/profileHistoryLoader.ts';
import { profileRequests } from '../shared/profileRequests.ts';
import { fetchPublicPlayer, refreshWebCloudState } from '../shared/webCloudClient.ts';

const originalNow = Date.now;
let now = Date.UTC(2026, 8, 18, 12);
Date.now = () => now;
const fiveMinutes = 300_000;
const day = 86_400_000;
const signal = new AbortController().signal;
const uid = '45678';
const binding = { platform: 'STEAM_CN', gameUid: uid, verified: true };
const match = (time: number) => ({
  time, rank: 1, heroId: 102, mapId: 1, index: 0, replayId: '', version: '1',
});
const local = (time: number) => ({
  platform: 'STEAM_CN', playerId: uid, name: 'local', level: 7, observedAt: new Date(now).toISOString(),
  matches: [match(time)], next: null,
});
const library = (time: number, observed = now) => ({
  platform: 'PHONE_CN', role: 'MAIN', observedAt: new Date(observed).toISOString(),
  snapshot: { playerId: Number(uid), name: 'cloud', level: 7, exp: 0, heroes: [], skins: [], altArts: [], matches: [match(time)] },
});
let page = local(now - 15_000);
let account = library(now - 10_000);
let offline = false;
let throttled = false;
let webUid = uid;
const calls: string[] = [];
function expectCalls(...expected: string[]) {
  assert.deepEqual(calls.splice(0), expected);
}
const native = {
  async page() { calls.push('device'); return page; },
  async cloud() { calls.push('cloud'); return { identity: { uid }, account }; },
};
const auth = '/auth/me', data = '/account/data', lookup = '/api/player/public';
const tokenKey = 'xingshu.web.cloudToken';
const storage = new Map<string, string>();
Object.defineProperty(globalThis, 'localStorage', {
  value: { getItem: (key: string) => storage.get(key) ?? null },
});
globalThis.fetch = async (url, init) => {
  calls.push(String(url));
  if (offline) throw new Error('test outage');
  if (throttled && url === data) return Response.json({}, { status: 429, headers: { 'Retry-After': '60' } });
  if (url === auth) return Response.json({ account: { uid: webUid } });
  if (url === data) return Response.json({ identity: { uid: webUid }, account });
  assert.equal(url, lookup);
  const target = JSON.parse(String(init?.body)).uid;
  return Response.json({ player: { uid: target, nick: 'public', matches: [match(now - 1000)] } });
};

// One fresh local match is sufficient, even in seconds. Checking the page
// again, switching tabs or opening the details must not cause another read.
page = local((now - 15_000) / 1000);
const first = await loadProfileHistory(binding, 'desktop', signal, false, native);
assert.ok(first.history);
assert.equal(first.history.source, 'local');
assert.equal(first.history.records[0].time, now - 15_000);
expectCalls('device');
now += fiveMinutes - 1;
for (let i = 0; i < 10; i++) {
  assert.equal(await loadProfileHistory(binding, 'desktop', signal, false, native), first);
}
expectCalls();
now++;
account = library(now - 60_000);
const previews: number[] = [];
const next = await loadProfileHistory(binding, 'desktop', signal, false, native, h => {
  assert.equal(calls.length, 0, 'cached view before revalidation');
  previews.push(h.records.length);
});
assert.deepEqual(previews, [1]);
assert.equal(next.history?.records.length, 2);
assert.equal(next.history?.source, 'combined');
expectCalls('device', 'cloud');

// Manual refresh bypasses all successes, but keeps its cooldown. A cloud
// response with current matches still needs no extra public query.
assert.ok(reserveRefresh('desktop', binding));
assert.ok(!reserveRefresh('desktop', binding));
page = local(now - 1000);
account = library(now - 500);
await loadProfileHistory(binding, 'desktop', signal, true, native);
expectCalls('device', 'cloud');
assert.equal(cachedProfileHistory('desktop', { ...binding, verified: false }), undefined);
profileRequests.clearPrivate();
assert.equal(cachedProfileHistory('desktop', binding), undefined);

// Account metadata may have just changed while the games are old. Show the
// local history before the cloud read and both sources before public lookup.
now += fiveMinutes;
page = local(now - day * 2);
account = library(now - day, now - fiveMinutes);
const merged = await loadProfileHistory(binding, 'stale', signal, false, native,
  h => calls.push('preview-' + h.records.length));
assert.equal(merged.history?.records.length, 3);
assert.ok(merged.history?.includesPublic);
expectCalls('device', 'preview-1', 'cloud', 'preview-2', lookup);
await loadProfileHistory(binding, 'stale', signal, false, native);
expectCalls();

// A fresh cloud sync remains useful for an inactive player. Missing,
// incompatible or older cloud records must not suppress the fallback.
now += fiveMinutes;
account = library(now - day);
await loadProfileHistory(binding, 'inactive', signal, false, native);
expectCalls('device', 'cloud');
now += fiveMinutes;
account = library(page.matches[0].time - 250);
page.matches[0].replayId = account.snapshot.matches[0].replayId = '1234567890123456';
await loadProfileHistory(binding, 'same-replay', signal, false, native);
expectCalls('device', 'cloud');
for (const key of ['behind', 'wrong-channel', 'empty', 'future', 'invalid-date']) {
  now += fiveMinutes;
  account = library(now - day);
  if (key === 'behind') account = library(now - day * 3);
  if (key === 'wrong-channel') account.platform = 'STEAM_GLOBAL';
  if (key === 'empty') account.snapshot.matches = [];
  if (key === 'future') account = library(now + day);
  if (key === 'invalid-date') account.observedAt = 'invalid';
  const result = await loadProfileHistory(binding, key, signal, false, native);
  assert.ok(result.history?.includesPublic, key);
  expectCalls('device', 'cloud', lookup);
}

now += fiveMinutes;
account = library(now - 1000);
const incomplete = {
  ...native,
  async page(args: { before: unknown }) {
    calls.push('device');
    if (args.before) throw new Error('second page failed');
    return { ...local(now - 2000), next: { playedAt: now - 2000, recordKey: 'next' } };
  },
};
assert.ok((await loadProfileHistory(binding, 'partial', signal, false, incomplete)).partial);
expectCalls('device', 'device', 'cloud');

// Switching or leaving while reading must not start any subsequent request.
const cancel = new AbortController();
await assert.rejects(loadProfileHistory(binding, 'leave', cancel.signal, false, native,
  () => cancel.abort()), { name: 'AbortError' });
expectCalls('device');
await assert.rejects(loadProfileHistory(binding, 'switch', signal, false, native,
  () => profileRequests.clearPrivate()), { name: 'AbortError' });
expectCalls('device');
assert.equal(cachedProfileHistory('switch', binding), undefined);

// Web requests go through the real request client with mock responses.
now += fiveMinutes;
storage.set(tokenKey, 'fake-login');
account = library(now - day);
const [a, b] = await Promise.all([0, 1].map(() => loadProfileHistory(binding, 'web', signal, false)));
assert.equal(a.history?.source, 'cloud');
assert.deepEqual(a, b);
expectCalls(auth, data);
now += fiveMinutes - 1;
await loadProfileHistory(binding, 'web', signal, false);
expectCalls();
now++;
account = library(now - day);
await loadProfileHistory(binding, 'web', signal, false);
expectCalls(auth, data);

profileRequests.clearPrivate();
await refreshWebCloudState();
expectCalls(auth, data);
await loadProfileHistory(binding, 'from-sync', signal, false);
expectCalls();
const different = await loadProfileHistory({ ...binding, gameUid: '67890' }, 'other', signal, false);
assert.equal(different.history?.source, 'public');
expectCalls(lookup);
await loadProfileHistory(binding, 'from-sync', signal, true);
expectCalls(auth, data);
profileRequests.clearPrivate();
webUid = '56789';
const other = await loadProfileHistory(binding, 'web', signal, false);
assert.equal(other.history?.source, 'public');
expectCalls(auth, lookup);
offline = true;
const fallback = await loadProfileHistory(binding, 'web', signal, true);
assert.equal(fallback.history, other.history);
assert.ok(fallback.partial);
expectCalls(auth, lookup);
await loadProfileHistory(binding, 'web', signal, false);
expectCalls();
offline = false;
profileRequests.clearPrivate();
storage.clear();
now += fiveMinutes;
const loggedOut = await loadProfileHistory(binding, 'web', signal, false);
assert.equal(loggedOut.history?.source, 'public');
expectCalls(lookup);
now += 30_000;
await loadProfileHistory({ ...binding, verified: false }, 'public-only', signal, false);
expectCalls();
await fetchPublicPlayer(uid);
expectCalls(lookup); // direct status lookups retain their 30-second window

now += fiveMinutes;
profileRequests.clearPrivate();
storage.set(tokenKey, 'fake-login');
webUid = uid;
throttled = true;
const limited = await loadProfileHistory(binding, 'limited', signal, false);
assert.equal(limited.failure, 'limit');
expectCalls(auth, data);
now += 16_000;
assert.ok(!reserveRefresh('limited', binding));
await loadProfileHistory(binding, 'limited', signal, false);
expectCalls();
now += 44_000;
throttled = false;
account = library(now - day);
assert.equal((await loadProfileHistory(binding, 'limited', signal, false)).history?.source, 'cloud');
expectCalls(data); // the identity lookup succeeded before the library returned 429

// A live device match has appearances but no career wins. A matching cloud
// login should obtain the latter without querying public history or each hero.
profileRequests.clearPrivate();
now += fiveMinutes;
profileRequests.observeOwner(uid);
const heroReader = {
  async page() {
    calls.push('device');
    return { ...local(now - 1000), heroes: [{ id: 102, fightCount: 123 }] };
  },
  async cloud() {
    calls.push('cloud');
    return { identity: { uid }, account: { ...library(now - day), official: {
      inventory: [], heroUsage: [{ id: 102, fightCount: 123, doneCount: 120, winCount: 60 }],
    } } };
  },
};
const heroView = await loadProfileHistory(binding, 'hero-view', signal, false, heroReader);
assert.deepEqual(heroView.history?.careerHeroes, [{ id: 102, fightCount: 123, doneCount: 120, winCount: 60 }]);
expectCalls('device', 'cloud');
assert.equal(await loadProfileHistory(binding, 'hero-view', signal, false, heroReader), heroView);
expectCalls();
profileRequests.clearPrivate('local-sync');
const reread = await loadProfileHistory(binding, 'hero-view', signal, false, heroReader);
assert.deepEqual(reread.history?.careerHeroes, heroView.history?.careerHeroes);
expectCalls('device');
profileRequests.clearPrivate();
profileRequests.observeOwner('9999');
const otherUser = await loadProfileHistory(binding, 'hero-view', signal, false, heroReader);
assert.deepEqual(otherUser.history?.careerHeroes, [{ id: 102, fightCount: 123 }]);
expectCalls('device');

// The dashboard used to read the same public payload for career totals alone.
// The games and corrections in that single response must reach both views.
now += fiveMinutes;
profileRequests.clearPrivate();
let total = 90;
const replayId = '1234567890123456';
page = local(now - 3000);
account = library(now - 2000, now - 1000);
account.snapshot.matches[0].replayId = replayId;
const regularFetch = globalThis.fetch;
globalThis.fetch = async (url, init) => {
  if (url !== lookup) return regularFetch(url, init);
  calls.push(lookup);
  return Response.json({ player: { uid, nick: 'updated', career: { matches: total, wins: 75 },
    matches: [{ ...match(now - 1000), heroId: 105 }, { ...match(now - 2000), replayId, rank: 2 }] } });
};
const overview = (key: string, force: boolean, source?: typeof native) =>
  loadProfileHistory(binding, key, signal, force, source, undefined, { includeCareer: true });
const recentDevice = await overview('overview-device', false, native);
assert.deepEqual(recentDevice.history?.records.map(m => m.heroId), [105, 102, 102]);
assert.equal(recentDevice.history?.career?.matches, 90);
expectCalls('device', lookup);
profileRequests.observeOwner(uid);
const recentCloud = await overview('overview-cloud', false, native);
assert.equal(recentCloud.history?.records.length, 3);
assert.equal(recentCloud.history?.records.find(m => m.replayId === replayId)?.rank, 2);
assert.ok(recentCloud.history?.includesPublic);
expectCalls('device', 'cloud'); // share the public cache with the earlier read
assert.equal(await overview('overview-cloud', false, native), recentCloud);
expectCalls();
total++;
const updated = await overview('overview-cloud', true, native);
assert.equal(updated.history?.career?.matches, 91);
expectCalls('device', 'cloud', lookup);
profileRequests.observeOwner(null);
const independent = cachedProfileHistory('overview-cloud', binding)?.result.history;
assert.equal(independent?.cloudUid, undefined);
assert.equal(independent?.career?.matches, 91);
assert.equal(independent?.records[0].heroId, 105);

now += fiveMinutes;
account = library(now - 1000);
const partialDashboard = await loadProfileHistory(binding, 'incomplete-overview', signal, true, incomplete,
  undefined, { includeCareer: true });
assert.ok(partialDashboard.partial && partialDashboard.history);
expectCalls('device', 'device', 'cloud');
const retried = await supplementProfileForShare(binding, partialDashboard.history, signal);
assert.equal(retried.career?.matches, 91);
assert.ok(retried.records.some(m => m.heroId === 105));
expectCalls(lookup);

profileRequests.clearPrivate();
now += fiveMinutes;
account = library(now - 1000);
const webOverview = await overview('overview-web', true);
assert.equal(webOverview.history?.career?.matches, 91);
assert.ok(webOverview.history?.records.some(m => m.heroId === 105));
expectCalls(auth, data, lookup);
Date.now = originalNow;
console.log('PASS profile request counts, local-first previews, cache boundaries, session invalidation and web fallback');
