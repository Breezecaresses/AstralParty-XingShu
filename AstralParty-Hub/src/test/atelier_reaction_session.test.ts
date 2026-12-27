import assert from 'node:assert/strict';

// Only synthetic responses and a process-local guest store. Never contact the service.
const rows = new Map<string, string>();
let guestWrites = 0, rejectGuestWrite = false;
Object.defineProperty(globalThis, 'localStorage', { value: {
  getItem: (key: string) => rows.get(key) ?? null,
  setItem: (key: string, value: string) => {
    if (key === 'xingshu.guest.reactions.v1') {
      guestWrites++;
      if (rejectGuestWrite) throw Error('storage unavailable');
    }
    rows.set(key, value);
  },
  removeItem: (key: string) => rows.delete(key),
} });
Object.defineProperty(globalThis, 'window', { value: Object.assign(new EventTarget(), { localStorage }) });
const api = await import('../shared/platformAccountClient.ts');
const posts: { modId: string; emoteId: string; signal?: AbortSignal | null; finish: (value: Response) => void }[] = [];
const checks: ((value: Response) => void)[] = [];
const favorites: ((value: Response) => void)[] = [];
globalThis.fetch = async (path, options) => {
  path = new URL(String(path), 'https://fixture.invalid').pathname;
  if (path === '/api/platform/me') return new Promise(resolve => checks.push(resolve));
  if (path === '/api/platform/favorites/toggle') return new Promise(resolve => favorites.push(resolve));
  if (path === '/api/platform/reactions/set') return new Promise((finish, reject) => {
    const { modId, emoteId } = JSON.parse(String(options?.body));
    const signal = options?.signal;
    signal?.addEventListener('abort', () => reject(signal.reason), { once: true });
    posts.push({ modId, emoteId, signal, finish });
  });
  if (path === '/api/platform/login') return Response.json({
    token: 'mock-login', user: { id: 'B', username: 'test' }, reactionsMulti: { other: ['star'] },
  });
  throw Error('unexpected request');
};
function finish(id: string, extra: Record<string, unknown> = {}) {
  const post = posts.shift();
  assert.equal(post?.emoteId, id);
  post!.finish(Response.json({
    modId: post!.modId, viewerEmoteIds: [id], reactions: [{ emoteId: id, count: 1 }], reactionTotal: 1, ...extra,
  }));
}
rejectGuestWrite = true;
const first = api.setPlatformModReaction('item', 'first');
finish('first');
assert.deepEqual((await first).viewerEmoteIds, ['first']);
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti.item, ['first']);
rejectGuestWrite = false;
const guest = api.getPlatformAccountSnapshot();
for (let i = 0; i < 3; i++) {
  const again = api.setPlatformModReaction('item', 'first', 'set');
  finish('first');
  await again;
  assert.equal(api.getPlatformAccountSnapshot(), guest);
}
assert.equal(guestWrites, 2, 'retry unavailable storage once, then skip redundant guest saves');
const guestBefore = rows.get('xingshu.guest.reactions.v1');
assert.deepEqual(JSON.parse(guestBefore!), { item: ['first'] });
const stale = api.setPlatformModReaction('item', 'late');
const queued = api.setPlatformModReaction('item', 'queued');
assert.equal(posts.length, 1, 'two entrances to the same mod share one write queue');
await api.loginPlatformAccount({ username: 'user', password: 'synthetic-only' });
const state = api.getPlatformAccountSnapshot();
const active = api.setPlatformModReaction('item', 'fresh');
assert.equal(posts.length, 2, 'the new session does not wait behind the guest');
finish('late');
await Promise.all([assert.rejects(stale, /账号已切换/), assert.rejects(queued, /账号已切换/)]);
assert.equal(api.getPlatformAccountSnapshot(), state);
assert.equal(rows.get('xingshu.guest.reactions.v1'), guestBefore);
assert.equal(posts.length, 1, 'a queued guest write is never sent as the signed-in user');
finish('fresh');
await active;
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti, { other: ['star'], item: ['fresh'] });

const a = api.setPlatformModReaction('a', 'one');
const b = api.setPlatformModReaction('b', 'two');
assert.equal(posts.length, 2, 'different cards run in parallel');
posts.reverse();
finish('two', { userReactionsMulti: { a: ['one'], b: ['two'] }, userReactions: { a: 'one', b: 'two' } });
await b;
finish('one', { userReactionsMulti: { a: ['one'] }, userReactions: { a: 'one' } });
await a;
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti, { a: ['one'], b: ['two'] });
assert.deepEqual(api.getPlatformAccountSnapshot().reactions, { a: 'one', b: 'two' });

const old = api.setPlatformModReaction('a', 'more');
const clear = api.setPlatformModReaction('b', 'two', 'remove');
posts.reverse();
finish('two', { viewerEmoteIds: [], userReactionsMulti: { a: ['more'] } });
await clear;
finish('more', { userReactionsMulti: { a: ['more'], b: ['two'] } });
await old;
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti, { a: ['more'] }, 'removed reaction stays removed');

const turn = api.setPlatformModReaction('a', 'toggle');
const undo = api.setPlatformModReaction('a', 'undo');
assert.equal(posts.length, 1);
finish('toggle');
await turn;
finish('undo', { viewerEmoteIds: [], userReactionsMulti: { synced: ['outside'] } });
await undo;
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti, { synced: ['outside'] }, 'uncontested response still syncs the whole table');
const failing = api.setPlatformModReaction('a', 'failure');
const retry = api.setPlatformModReaction('a', 'retry');
posts.shift()!.finish(Response.json({ error: 'failed' }, { status: 500 }));
await assert.rejects(failing);
finish('retry');
await retry;
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti, { synced: ['outside'], a: ['retry'] });

// A background account check can be older than several completed writes.
const user = { id: 'B', username: 'test' };
const refresh = api.refreshPlatformAccount();
const add = api.setPlatformModReaction('a', 'new');
const remove = api.setPlatformModReaction('synced', 'outside', 'remove');
finish('new');
finish('outside', { viewerEmoteIds: [] });
await Promise.all([add, remove]);
checks.shift()!(Response.json({ user, reactions: { a: 'retry', synced: 'outside', b: 'other' } }));
await refresh;
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti, { a: ['new'], b: ['other'] },
  'keep newer receipts and import untouched server rows');
assert.deepEqual(api.getPlatformAccountSnapshot().reactions, { a: 'new', b: 'other' });

const table = Object.fromEntries(Array.from({ length: 2000 }, (_, i) => ['mod-' + i, ['one', 'two']]));
async function recheck(name = 'test') {
  const pending = api.refreshPlatformAccount();
  checks.shift()!(Response.json({ user: { ...user, username: name }, reactionsMulti: table }));
  return pending;
}
const baseline = await recheck();
assert.equal(baseline.reactions.a, undefined, 'a later account check is authoritative again');
let confirmations = 0;
const unsubscribe = api.subscribePlatformAccount(() => confirmations++);
for (let i = 0; i < 8; i++) {
  const next = await recheck();
  assert.ok(next === baseline, 'duplicate checks do not invalidate every account component');
}
unsubscribe();
assert.equal(confirmations, 8, 'explicit subscribers still receive every confirmation');
const renamed = await recheck('renamed');
assert.notEqual(renamed.user, baseline.user);
assert.ok(renamed.reactionsMulti === baseline.reactionsMulti);
table['mod-6'] = ['two', 'one'];
const reordered = await recheck('renamed');
assert.equal(reordered.reactions['mod-6'], 'two');
assert.equal(reordered.user, renamed.user);
assert.equal(reordered.reactionsMulti['mod-7'], renamed.reactionsMulti['mod-7']);
assert.equal(renamed.reactions['mod-6'], 'one');

// Partial receipts, full confirmations and repeated clears still deliver the
// per-card result. None should invalidate the whole account on every click.
let events = 0;
const detach = api.subscribePlatformAccount(() => events++);
const delayed = api.setPlatformModReaction('slow', 'late');
for (let i = 0; i < 8; i++) {
  const duplicate = api.setPlatformModReaction(i === 7 ? 'missing' : 'mod-7', 'one', i === 7 ? 'clear' : 'set');
  posts.reverse();
  finish('one', { viewerEmoteIds: i === 7 ? [] : ['one', 'two'], reactionTotal: i,
    ...(i % 2 === 0 ? { userReactionsMulti: table } : {}) });
  assert.equal((await duplicate).reactionTotal, i);
  assert.ok(api.getPlatformAccountSnapshot() === reordered);
}
detach();
assert.equal(events, 8);
finish('late', { userReactionsMulti: { slow: ['late'], stale: ['obsolete'] } });
await delayed;
const late = api.getPlatformAccountSnapshot();
assert.equal(late.reactionsMulti.stale, undefined, 'an unchanged receipt still fences older snapshots');
assert.equal(late.reactionsMulti['mod-7'], reordered.reactionsMulti['mod-7']);
assert.equal(late.reactions.slow, 'late');
const extra = api.setPlatformModReaction('slow', 'second', 'set');
finish('second', { viewerEmoteIds: ['late', 'second'] });
await extra;
assert.equal(api.getPlatformAccountSnapshot().reactions, late.reactions, 'the first emote is unchanged');
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti.slow, ['late', 'second']);
assert.deepEqual(late.reactionsMulti.slow, ['late']);
const removed = api.setPlatformModReaction('slow', 'late', 'clear');
finish('late', { viewerEmoteIds: [] });
await removed;
assert.equal(api.getPlatformAccountSnapshot().reactions.slow, undefined);
assert.equal(late.reactions.slow, 'late', 'prior snapshots stay immutable');

// Even if a newer /me was identical and retained the same React snapshot,
// an older full reaction table must not replace its other cards.
const early = api.setPlatformModReaction('early', 'picked');
const beforeCheck = api.getPlatformAccountSnapshot();
assert.equal(await recheck('renamed'), beforeCheck);
finish('picked', { userReactionsMulti: { early: ['picked'], stale: ['obsolete'] } });
await early;
assert.ok(api.getPlatformAccountSnapshot().reactionsMulti['mod-7'] === reordered.reactionsMulti['mod-7']);
assert.equal(api.getPlatformAccountSnapshot().reactionsMulti.stale, undefined);
assert.deepEqual(api.getPlatformAccountSnapshot().reactionsMulti.early, ['picked']);

// A changed full receipt may include edits elsewhere. Retain the old first
// emotes only when the complete projection, including its set of IDs, agrees.
const oneEach = api.setPlatformModReaction('mod-7', 'two', 'remove');
finish('two', { viewerEmoteIds: ['one'], userReactionsMulti: { ...table, 'mod-7': ['one'] } });
await oneEach;
const trimmed = api.getPlatformAccountSnapshot();
assert.equal(trimmed.reactions.early, undefined);
assert.equal(trimmed.reactionsMulti['mod-6'], reordered.reactionsMulti['mod-6']);
assert.deepEqual(trimmed.reactionsMulti['mod-7'], ['one']);
for (const includeLegacy of [false, true]) {
  const ids = includeLegacy ? ['one', 'three'] : ['one', 'two'];
  const additional = api.setPlatformModReaction('mod-7', ids[1], 'set');
  finish(ids[1], {
    viewerEmoteIds: ids, userReactionsMulti: { ...table, 'mod-7': ids },
    ...(includeLegacy ? { userReactions: trimmed.reactions } : {}),
  });
  await additional;
  const changed = api.getPlatformAccountSnapshot();
  assert.ok(changed.reactions === trimmed.reactions);
  assert.equal(changed.reactionsMulti['mod-6'], trimmed.reactionsMulti['mod-6']);
  assert.deepEqual(changed.reactionsMulti['mod-7'], ids);
}
assert.deepEqual(trimmed.reactionsMulti['mod-7'], ['one']);
const correctedReceipt = api.setPlatformModReaction('mod-7', 'one');
finish('one', { userReactionsMulti: { ...table, 'mod-6': ['new'], 'mod-7': ['one', null, '  '], 'mod-8': [] } });
await correctedReceipt;
const clean = api.getPlatformAccountSnapshot();
assert.equal(clean.reactions['mod-6'], 'new');
assert.equal(clean.reactions['mod-8'], undefined);
assert.deepEqual(clean.reactionsMulti['mod-7'], ['one']);
assert.equal(trimmed.reactions['mod-6'], 'two');

const receipt = (active: boolean, follows: string[], bookmarks: string[]) =>
  Response.json({ active, follows, bookmarks, counts: { follows: follows.length, bookmarks: bookmarks.length } });
const slowCheck = api.refreshPlatformAccount();
const followed = api.togglePlatformModFavorite('one', 'follow');
const bookmarked = api.togglePlatformModFavorite('two', 'bookmark');
assert.equal(favorites.length, 2, 'independent actions run in parallel');
favorites.pop()!(receipt(true, ['one'], ['two']));
await bookmarked;
favorites.shift()!(receipt(true, ['one'], []));
assert.deepEqual((await followed).bookmarks, ['two']);
checks.shift()!(Response.json({ user, follows: ['external'], bookmarks: [] }));
await slowCheck;
assert.deepEqual(api.getPlatformAccountSnapshot().follows, ['one', 'external']);
assert.deepEqual(api.getPlatformAccountSnapshot().bookmarks, ['two']);
const beforeRemove = api.refreshPlatformAccount();
const unbookmark = api.togglePlatformModFavorite('two', 'bookmark');
favorites.shift()!(receipt(false, ['external', 'one'], []));
await unbookmark;
checks.shift()!(Response.json({ user, follows: ['external', 'one'], bookmarks: ['two', 'other'] }));
await beforeRemove;
assert.deepEqual(api.getPlatformAccountSnapshot().bookmarks, ['other']);
const subsequent = api.refreshPlatformAccount();
checks.shift()!(Response.json({ user, follows: [], bookmarks: ['two'] }));
await subsequent;
assert.deepEqual(api.getPlatformAccountSnapshot().bookmarks, ['two'], 'later server reads are authoritative');
const on = api.togglePlatformModFavorite('a', 'follow');
const off = api.togglePlatformModFavorite('a', 'follow');
assert.equal(favorites.length, 1, 'same card and action preserve toggle order');
favorites.shift()!(receipt(true, ['a'], ['two']));
await on;
favorites.shift()!(receipt(false, [], ['two']));
await off;
assert.deepEqual(api.getPlatformAccountSnapshot().follows, []);

// A stalled write cannot occupy the shared per-card queue forever. No auto-replay.
const nativeTimeout = AbortSignal.timeout;
const deadline = new AbortController();
try {
  AbortSignal.timeout = ms => { assert.equal(ms, 15_000); return deadline.signal; };
  const stuck = api.setPlatformModReaction('stalled', 'first');
  const waiting = api.setPlatformModReaction('stalled', 'second');
  assert.equal(posts.shift()!.signal, deadline.signal);
  AbortSignal.timeout = nativeTimeout;
  deadline.abort();
  await assert.rejects(stuck);
  finish('second');
  await waiting;
} finally {
  AbortSignal.timeout = nativeTimeout;
}
assert.equal(posts.length, 0);

const pendingFollow = api.togglePlatformModFavorite('one', 'follow');
const queuedFollow = api.togglePlatformModFavorite('one', 'follow');
await api.loginPlatformAccount({ username: 'user', password: 'synthetic-only' });
const nextLogin = api.getPlatformAccountSnapshot();
favorites.shift()!(receipt(true, ['one'], ['two']));
await Promise.all([assert.rejects(pendingFollow, /账号已切换/), assert.rejects(queuedFollow, /账号已切换/)]);
assert.equal(favorites.length, 0, 'queued favorite writes cannot cross sessions');
assert.equal(api.getPlatformAccountSnapshot(), nextLogin);

// Desktop storage is asynchronous. A guest reaction may already be in flight
// while the host is still obtaining the remembered platform login.
let restore!: (state: string) => void;
Object.assign(globalThis, { isTauri: true });
Object.assign(window, { __TAURI_INTERNALS__: {
  invoke(command: string) {
    assert.equal(command, 'get_platform_login_state');
    return new Promise<string>(resolve => { restore = resolve; });
  },
} });
const desktop: typeof api = await import('../shared/platformAccountClient.ts?restore=' + 1);
const cold = desktop.refreshPlatformAccount();
const parallel = desktop.refreshPlatformAccount();
const duringRestore = desktop.setPlatformModReaction('item', 'pending');
const queuedGuest = desktop.setPlatformModReaction('item', 'queued');
assert.equal(posts.length, 1);
restore(JSON.stringify({ token: 'fixture-restored', savedAccounts: [] }));
await new Promise(resolve => setImmediate(resolve));
assert.equal(checks.length, 1);
assert.deepEqual(desktop.getPlatformAccountSnapshot().reactionsMulti, {}, 'clear guest art while verifying restored login');
checks.shift()!(Response.json({ user, reactionsMulti: { private: ['saved'] } }));
const restored = await cold;
assert.equal((await parallel).user?.id, user.id);
assert.deepEqual(restored.reactionsMulti, { private: ['saved'] });
finish('pending');
await Promise.all([assert.rejects(duringRestore, /账号已切换/), assert.rejects(queuedGuest, /账号已切换/)]);
assert.equal(posts.length, 0, 'queued guest action cannot run as the restored user');
assert.equal(desktop.getPlatformAccountSnapshot(), restored);
assert.equal(rows.get('xingshu.guest.reactions.v1'), guestBefore, 'account reactions never reach the guest store');
async function desktopCheck(data: Record<string, unknown>) {
  const pending = desktop.refreshPlatformAccount();
  checks.shift()!(Response.json({ user, ...data }));
  return pending;
}
const multiple = await desktopCheck({ reactionsMulti: table });
const legacy = Object.fromEntries(Object.entries(table).map(([id, ids]) => [id, ids[0]]));
const single = await desktopCheck({ reactions: legacy });
assert.deepEqual(single.reactionsMulti['mod-6'], ['two'], 'legacy confirmation can remove a second emote');
assert.deepEqual(multiple.reactionsMulti['mod-6'], ['two', 'one']);
assert.equal(await desktopCheck({ reactions: legacy }), single);
const corrected = await desktopCheck({ reactions: { ...legacy, 'mod-4': 'next' } });
assert.deepEqual(corrected.reactionsMulti['mod-4'], ['next']);
assert.equal(corrected.reactionsMulti['mod-6'], single.reactionsMulti['mod-6']);
assert.deepEqual((await desktopCheck({})).reactionsMulti, {}, 'omitted tables still clear the previous account data');
console.log('PASS guest, stale and signed-in workshop reactions, follow and bookmark ordering');
