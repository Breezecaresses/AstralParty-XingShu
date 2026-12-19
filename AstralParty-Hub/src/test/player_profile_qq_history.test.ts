import assert from 'node:assert/strict';
import { cachedProfileHistory, loadProfileHistory, refreshAfter } from '../shared/profileHistoryLoader.ts';
import { profileRequests, PROFILE_CACHE_MS } from '../shared/profileRequests.ts';

const originalNow = Date.now;
let now = Date.UTC(2026, 8, 18, 12);
Date.now = () => now;
const iso = (time = now) => new Date(time).toISOString();
const signal = new AbortController().signal;
const uid = '45678';
const base = { id: 'b1', platform: 'STEAM_CN', gameUid: uid, verified: true };
const grant = { version: 1, scope: 'profile.read', status: 'linked', grantId: 'delegation-test', expiresAt: now + 86_400_000 } as const;
const binding = { ...base, qqBotAccess: grant };
let bindings: unknown[] = [binding];

const storage = new Map([['xingshu.platform.token', 'synthetic-platform'], ['xingshu.web.cloudToken', 'synthetic-web']]);
const local = {
  getItem: (key: string) => storage.get(key) ?? null,
  setItem: (key: string, value: string) => storage.set(key, value),
  removeItem: (key: string) => storage.delete(key),
};
Object.defineProperty(globalThis, 'localStorage', { value: local });
Object.defineProperty(globalThis, 'window', { value: Object.assign(new EventTarget(), { localStorage: local, setTimeout }) });

const row = (heroId: number, time = now - heroId * 1000) => ({
  time, rank: 1, heroId, mapId: 1, index: 0, replayId: '', version: '1',
});
const account = (hero: number) => ({
  platform: 'PHONE_CN', role: 'MAIN', observedAt: iso(),
  snapshot: { playerId: Number(uid), name: 'player', level: 7, exp: 0, heroes: [], skins: [], altArts: [], matches: [row(hero)] },
});
const delegated = () => ({
  bindingId: binding.id, gameUid: uid, platform: binding.platform, scope: grant.scope, grantId: grant.grantId,
  account: { ...account(10), official: { career: { matches: 999, wins: 777 } } },
});
const stale = () => {
  const value = delegated();
  value.account.observedAt = iso(now - 900_000);
  value.account.snapshot.matches = [row(10, now - 900_000)];
  return value;
};
const calls: string[] = [];
const expectCalls = (...expected: string[]) => assert.deepEqual(calls.splice(0), expected);
const bot = '/api/platform/game-accounts/b1/qq-bot/profile';
const auth = '/auth/me', data = '/account/data', lookup = '/api/player/public';
let qqResponse: () => Response | Promise<Response> = () => Response.json(delegated());
let publicResponse: () => Response | Promise<Response> = () => Response.json({ player: { uid, nick: 'public', matches: [row(1)] } });
globalThis.fetch = async path => {
  if (path === '/api/platform/me') return Response.json({ user: { id: 'test' }, gameBindings: bindings });
  calls.push(String(path));
  if (path === bot) return qqResponse();
  if (path === auth) return Response.json({ account: { uid } });
  if (path === data) return Response.json({ identity: { uid }, account: account(20) });
  if (path === lookup) return publicResponse();
  throw new Error('Unexpected request');
};
const platform = await import('../shared/platformAccountClient.ts');
await platform.refreshPlatformAccount();
const native = {
  async page() {
    calls.push('device');
    return { playerId: uid, platform: base.platform, observedAt: iso(), name: 'local', level: 5, matches: [row(3)], next: null };
  },
  async identify() { calls.push('identify'); },
  async cloud() { calls.push('cloud'); return { identity: { uid }, account: account(20) }; },
};
const read = (force = false) => loadProfileHistory(binding, 'web', signal, force);
const ids = (result: Awaited<ReturnType<typeof read>>) => result.history?.records.map(record => record.heroId);

// A game UID, the old game-login flag and non-active grants never opt a user in.
for (const other of [base, { ...base, qqAuthorized: true }, { ...base, qqBotAccess: { ...grant, expiresAt: now } },
  { ...base, qqBotAccess: { ...grant, status: 'revoked' as const } }]) {
  const result = await loadProfileHistory(other, 'legacy', signal, true);
  assert.equal(result.qqStatus, undefined);
  assert.deepEqual(ids(result), [20]);
  expectCalls(auth, data);
}
profileRequests.clearPrivate();
const active = await loadProfileHistory(binding, 'desktop', signal, false, native);
assert.equal(active.qqStatus, 'active');
assert.equal(active.cloudStatus, undefined);
assert.equal(active.history?.cloudUid, undefined);
assert.equal(profileRequests.cloudOwner, null);
assert.deepEqual(ids(active), [3, 10]);
assert.equal(active.history?.career?.matches, 999);
assert.ok(!JSON.stringify(active).includes(grant.grantId));
assert.ok(!JSON.stringify([...storage]).includes(grant.grantId));
expectCalls('device', bot);
assert.equal(cachedProfileHistory('desktop', base), undefined);
assert.equal(cachedProfileHistory('desktop', { ...binding, qqBotAccess: { ...grant, grantId: 'new' } }), undefined);
now += PROFILE_CACHE_MS - 1;
assert.equal((await read()).qqStatus, 'active');
assert.equal(cachedProfileHistory('web', binding)?.expires, now + 1, 'a reused response does not gain a new lease');
expectCalls();

// An old observation may need a public lookup, shared by simultaneous readers.
now += PROFILE_CACHE_MS + 1;
qqResponse = () => Response.json(stale());
const [first, second] = await Promise.all([read(), read()]);
assert.deepEqual(ids(first), [1, 10]);
assert.deepEqual(ids(second), ids(first));
assert.equal(first.qqStatus, 'active');
assert.ok(first.history?.includesPublic);
assert.equal((await read()).qqStatus, 'active');
expectCalls(bot, lookup);

// A same-UID QR login never authorizes retaining prior QQ games or totals.
profileRequests.observeOwner(uid);
for (const status of [403, 404, 409, 410, 'mismatch', 'empty', 'offline', 501] as const) {
  now += 60_001;
  qqResponse = () => Response.json(delegated());
  assert.equal((await read(true)).qqStatus, 'active');
  assert.equal(profileRequests.cloudOwner, uid);
  expectCalls(bot);
  qqResponse = () => {
    if (status === 'offline') throw new Error('offline');
    if (status === 'empty') return Response.json({ ...delegated(), account: null });
    if (status === 'mismatch') return Response.json({ ...delegated(), gameUid: '45679' });
    return Response.json({}, { status });
  };
  const previews: number[] = [];
  const fallback = await loadProfileHistory(binding, 'web', signal, true, undefined,
    history => previews.push(...history.records.map(match => match.heroId)));
  assert.equal(fallback.qqStatus, status === 'empty' ? 'empty' : status === 'offline' || status === 501 ? 'unavailable' : 'denied');
  assert.equal(fallback.cloudStatus, 'signed-in');
  assert.ok(!previews.includes(10));
  assert.deepEqual(ids(fallback), [20]);
  assert.equal(fallback.history?.career, undefined);
  expectCalls(bot, auth, data);
}

// An explicit throttle stops all other HTTP, but preserves the local page.
now += 60_001;
qqResponse = () => Response.json({}, { status: 429, headers: { 'Retry-After': '90' } });
const limited = await loadProfileHistory(binding, 'desktop', signal, true, native);
assert.equal(limited.qqStatus, 'limit');
assert.deepEqual(ids(limited), [3]);
assert.equal(refreshAfter('desktop', binding), now + 90_000);
assert.equal((await read(true)).failure, 'limit');
expectCalls('device', bot);

// A newer denial also withdraws an older view that has already received
// QQ data but is still awaiting the public supplement.
now += PROFILE_CACHE_MS + 1;
let resumePublic!: (response: Response) => void;
let fetchingPublic!: () => void;
const publicWait = new Promise<Response>(resolve => { resumePublic = resolve; });
const inPublic = new Promise<void>(resolve => { fetchingPublic = resolve; });
qqResponse = () => Response.json(stale());
publicResponse = () => { fetchingPublic(); return publicWait; };
const prior = read();
await inPublic;
qqResponse = () => Response.json({}, { status: 403 });
assert.equal((await loadProfileHistory(binding, 'other-view', signal, true)).qqStatus, 'denied');
resumePublic(Response.json({ player: { uid, nick: 'public', matches: [row(1)] } }));
const withdrawn = await prior;
assert.equal(withdrawn.qqStatus, 'denied');
assert.deepEqual(ids(withdrawn), [20]);
assert.equal(withdrawn.history?.career, undefined);
expectCalls(bot, lookup, bot, auth, data);

// A complete replacement (including an authoritative empty Bot account)
// wins over an older read that is still supplementing its public history.
for (const empty of [false, true]) {
  now += PROFILE_CACHE_MS + 1;
  const supplement = new Promise<Response>(resolve => { resumePublic = resolve; });
  const waiting = new Promise<void>(resolve => { fetchingPublic = resolve; });
  qqResponse = () => Response.json(stale());
  publicResponse = () => { fetchingPublic(); return supplement; };
  const older = read();
  await waiting;
  qqResponse = () => Response.json({ ...delegated(), account: empty ? null : account(99) });
  const newer = await read(true);
  assert.deepEqual(ids(newer), empty ? [20] : [99]);
  resumePublic(Response.json({ player: { uid, nick: 'public', matches: [row(1)] } }));
  assert.equal(await older, newer);
  assert.equal(cachedProfileHistory('web', binding)?.result, newer);
  expectCalls(bot, lookup, bot, ...(empty ? [auth, data] : []));
}

// Local and Bot rows agree on a replay ID but not its subsecond timestamp.
// The public row is still at the original time and no longer has the ID.
now += PROFILE_CACHE_MS + 1;
const initial = { ...row(3, now - 1_800_000), replayId: '1234567890123456' };
qqResponse = () => {
  const response = stale();
  response.account.snapshot.matches = [{ ...initial, time: initial.time + 777 }];
  return Response.json(response);
};
publicResponse = () => Response.json({ player: { uid, nick: 'public', matches: [{ ...initial, replayId: '', rank: 0 }] } });
const oneReplay = await loadProfileHistory(binding, 'aliases', signal, true, {
  ...native, async page() { return { ...await native.page(), matches: [initial] }; },
});
assert.deepEqual(ids(oneReplay), [3]);
assert.equal(oneReplay.history?.records[0].replayId, initial.replayId);
assert.equal(oneReplay.history?.records[0].time, initial.time + 777);
expectCalls('device', bot, lookup);

// A fresh Bot result without totals uses the overview's single public
// lookup. Keep its extra matches under the original Bot authorization.
now += PROFILE_CACHE_MS + 1;
qqResponse = () => Response.json({ ...delegated(), account: account(10) });
publicResponse = () => Response.json({ player: { uid, nick: 'public', career: { matches: 50, wins: 42 }, matches: [row(1)] } });
const dashboard = () => loadProfileHistory(binding, 'overview-bot', signal, true, undefined, undefined, { includeCareer: true });
const extended = await dashboard();
assert.equal(extended.qqStatus, 'active');
assert.equal(extended.history?.career?.matches, 50);
assert.deepEqual(ids(extended), [1, 10]);
expectCalls(bot, lookup);
qqResponse = () => Response.json(delegated());
assert.equal((await dashboard()).history?.career?.matches, 999);
expectCalls(bot);

// Bot lifetime totals are independent of both QR and public game lists.
now += PROFILE_CACHE_MS + 1;
const summary = () => {
  const value = delegated();
  value.account.snapshot.matches = [];
  return value;
};
qqResponse = () => Response.json(summary());
const totals = await loadProfileHistory(binding, 'web', signal, true, undefined, undefined, { includeCareer: true });
assert.deepEqual(ids(totals), [20]);
assert.equal(totals.qqStatus, 'active');
assert.equal(totals.qqSummaryOnly, true);
assert.equal(totals.cloudStatus, 'signed-in');
assert.equal(totals.history?.source, 'cloud');
assert.equal(totals.history?.cloudUid, uid);
assert.equal(totals.history?.career?.matches, 999);
expectCalls(bot, auth, data);

// Device history, QR role counters and the Bot summary must be separable.
const privateQr = () => {
  const qr = account(20);
  qr.snapshot.matches = [row(20, now - 500)];
  return { ...qr, official: { inventory: [], heroUsage: [{ id: 20, fightCount: 123 }] } };
};
const mixed = await loadProfileHistory(binding, 'mixed', signal, false, {
  ...native, async cloud() { calls.push('cloud'); return { identity: { uid }, account: privateQr() }; },
});
assert.deepEqual(ids(mixed), [20, 3]);
assert.equal(mixed.history?.source, 'combined');
assert.equal(mixed.history?.careerHeroes?.[0].id, 20);
expectCalls('device', 'cloud');
profileRequests.observeOwner('99999');
const safe = cachedProfileHistory('mixed', binding)?.result;
assert.ok(safe?.qqSummaryOnly && safe.qqStatus === 'active');
assert.deepEqual(ids(safe), [3]);
assert.equal(safe.history?.cloudUid, undefined);
assert.equal(safe.history?.source, 'local');
assert.equal(safe.history?.careerHeroes, undefined);
assert.equal(safe.history?.career?.matches, 999);
assert.deepEqual(cachedProfileHistory('web', binding)?.result.history?.records, []);
bindings = [base];
await platform.refreshPlatformAccount();
assert.equal(cachedProfileHistory('mixed', binding), undefined);
assert.equal(cachedProfileHistory('web', binding), undefined);
bindings = [binding];
await platform.refreshPlatformAccount();

// A role-only Bot response and a signed-out QR login use public matches.
now += PROFILE_CACHE_MS + 1;
qqResponse = () => {
  const value = summary();
  return Response.json({ ...value, account: { ...value.account, official: { heroUsage: [{ id: 11, fightCount: 56 }] } } });
};
publicResponse = () => Response.json({ player: { uid, nick: 'public', matches: [row(1)] } });
const fromPublic = await loadProfileHistory(binding, 'public-summary', signal, true, {
  async page() { return null; }, async cloud() { calls.push('cloud'); return { identity: null, account: null }; },
});
assert.deepEqual(ids(fromPublic), [1]);
assert.equal(fromPublic.history?.source, 'public');
assert.equal(fromPublic.history?.careerHeroes?.[0].id, 11);
assert.equal(fromPublic.qqSummaryOnly, true);
assert.equal(fromPublic.cloudStatus, 'signed-out');
expectCalls(bot, 'cloud', lookup);

// A QR owner change and return during a public read cannot revive old QR rows.
now += PROFILE_CACHE_MS + 1;
qqResponse = () => Response.json(summary());
publicResponse = () => {
  profileRequests.observeOwner('99999');
  profileRequests.observeOwner(uid);
  return Response.json({ player: { uid, nick: 'public', matches: [row(1)] } });
};
const switched = await loadProfileHistory(binding, 'switched', signal, true, {
  ...native, async cloud() {
    calls.push('cloud');
    const qr = privateQr();
    qr.observedAt = iso(now - 900_000);
    qr.snapshot.matches = [row(20, now - 900_000)];
    return { identity: { uid }, account: qr };
  },
});
assert.deepEqual(ids(switched), [1, 3]);
assert.equal(switched.history?.cloudUid, undefined);
assert.equal(switched.history?.careerHeroes, undefined);
assert.equal(switched.history?.career?.matches, 999);
assert.equal(switched.qqSummaryOnly, true);
expectCalls('device', bot, 'cloud', lookup);

// A newer denial while the summary is waiting for QR must also invalidate its
// lifetime counters. Keep only the independently authorized QR game list.
now += PROFILE_CACHE_MS + 1;
let resumeCloud!: () => void;
let startCloud!: () => void;
const cloudWait = new Promise<void>(resolve => { resumeCloud = resolve; });
const inCloud = new Promise<void>(resolve => { startCloud = resolve; });
const pendingSummary = loadProfileHistory(binding, 'pending-summary', signal, true, {
  async page() { return null; },
  async cloud() { startCloud(); await cloudWait; return native.cloud(); },
});
await inCloud;
qqResponse = () => Response.json({}, { status: 403 });
assert.equal((await read(true)).qqStatus, 'denied');
resumeCloud();
const deniedSummary = await pendingSummary;
assert.equal(deniedSummary.qqStatus, 'denied');
assert.equal(deniedSummary.qqSummaryOnly, undefined);
assert.deepEqual(ids(deniedSummary), [20]);
assert.equal(deniedSummary.history?.career, undefined);
assert.equal(cachedProfileHistory('pending-summary', binding), undefined);
expectCalls(bot, bot, auth, data, 'cloud');

// A /me revocation while reading aborts the private flight, even if fetch
// ignores cancellation and eventually reports success.
now += 90_001;
let release!: (response: Response) => void;
let started!: () => void;
const held = new Promise<Response>(resolve => { release = resolve; });
const pending = new Promise<void>(resolve => { started = resolve; });
qqResponse = () => { started(); return held; };
const late = assert.rejects(read(true), { name: 'AbortError' });
await pending;
bindings = [base];
await platform.refreshPlatformAccount();
release(Response.json(delegated()));
await late;
assert.equal(cachedProfileHistory('web', binding), undefined);
expectCalls(bot);

// Expiry can also occur after a valid response while public matches are pending.
bindings = [binding];
await platform.refreshPlatformAccount();
qqResponse = () => Response.json(stale());
publicResponse = () => {
  now = grant.expiresAt;
  return Response.json({ player: { uid, nick: 'public', matches: [row(1)] } });
};
const expired = await read(true);
assert.equal(expired.qqStatus, 'denied');
assert.deepEqual(ids(expired), [20]);
assert.equal(expired.history?.career, undefined);
expectCalls(bot, lookup, auth, data);
assert.equal(cachedProfileHistory('web', binding), undefined);
const renewed = { ...binding, qqBotAccess: { ...grant, grantId: 'renewed-test', expiresAt: now + 60_000 } };
bindings = [renewed];
await platform.refreshPlatformAccount();
qqResponse = () => Response.json({ ...summary(), grantId: renewed.qqBotAccess.grantId });
const expiredSummary = await loadProfileHistory(renewed, 'expired-summary', signal, true, {
  async page() { return null; },
  async cloud() { now = renewed.qqBotAccess.expiresAt; return native.cloud(); },
});
assert.equal(expiredSummary.qqStatus, 'denied');
assert.equal(expiredSummary.qqSummaryOnly, undefined);
assert.equal(expiredSummary.history?.career, undefined);
assert.deepEqual(ids(expiredSummary), [20]);
assert.equal(cachedProfileHistory('expired-summary', renewed), undefined);
expectCalls(bot, 'cloud');
Date.now = originalNow;
console.log('profile QQ history: grant gate, isolation, fallback, traffic and expiry passed');
