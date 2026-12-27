import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { runInNewContext } from 'node:vm';

// Each request is resolved by the test. No network or browser storage.
const memory = new Map<string, string>();
const storage = {
  getItem: (id: string) => memory.get(id) ?? null,
  setItem: (id: string, value: string) => memory.set(id, value),
  removeItem: (id: string) => memory.delete(id),
};
Object.assign(globalThis, { localStorage: storage, window: Object.assign(new EventTarget(), { localStorage: storage }) });
const api = await import('../shared/platformAccountClient.ts');
const user = { id: 'owner', username: 'test' };
const folder = (id: string, ...modIds: string[]) => ({ id, name: id, userId: user.id, modIds });
const old = folder('a', 'one');
const other = folder('b', 'two');
const updated = folder('a', 'one', 'three');
const external = folder('outside');
const added = folder('new');
const calls: { path: string; signal?: AbortSignal | null; resolve: (response: Response) => void }[] = [];
globalThis.fetch = async (input, options) => {
  const path = String(input).replace('/api/platform/', '');
  if (path === 'login') return Response.json({ user, token: 'fixture-only', collections: [old, other] });
  return new Promise((resolve, reject) => {
    const signal = options?.signal;
    signal?.addEventListener('abort', () => reject(signal.reason), { once: true });
    calls.push({ path, signal, resolve });
  });
};
function respond(path: string, value: object, status = 200) {
  const index = calls.findIndex(call => call.path === path);
  assert.notEqual(index, -1, path);
  calls.splice(index, 1)[0].resolve(Response.json(value, { status }));
}
const login = () => api.loginPlatformAccount({ username: 'test', password: 'synthetic-only' });
const list = () => api.getPlatformAccountSnapshot().collections;
await login();
const data = api.refreshPlatformAccount();
const edit = api.updatePlatformCollectionMod('a', 'three');
const drop = api.deletePlatformCollection('b');
const create = api.createPlatformCollection({ name: 'new' });
assert.equal(calls.length, 4, 'different folders remain independent');
respond('collections', { collection: added, collections: [added, old, other] });
await create;
respond('collections/b', { collections: [old] });
await drop;
respond('collections/a/mods', { collection: updated, collections: [updated, other] });
await edit;
assert.deepEqual(list(), [added, updated], 'late replies cannot remove a new folder or restore a deleted one');
respond('me', { user, collections: [old, other, external] });
await data;
assert.deepEqual(list(), [added, updated, external], 'old background reads preserve receipts and unrelated server changes');
const next = api.refreshPlatformAccount();
respond('me', { user, collections: [old, other] });
await next;
assert.deepEqual(list(), [old, other]);
const first = api.updatePlatformCollectionMod('a', 'three');
const undo = api.updatePlatformCollectionMod('a', 'three', 'remove');
assert.equal(calls.length, 1);
respond('collections/a/mods', { collection: updated, collections: [updated, other] });
await first;
respond('collections/a/mods', { collection: old, collections: [old, other] });
await undo;
assert.deepEqual(list(), [old, other]);
const waiting = api.deletePlatformCollection('b');
const newer = api.refreshPlatformAccount();
respond('me', { user, collections: [external, old, other] });
await newer;
respond('collections/b', { collections: [old] });
await waiting;
assert.deepEqual(list(), [external, old]);
const fail = api.updatePlatformCollectionMod('a', 'three');
const retry = api.updatePlatformCollectionMod('a', 'three');
assert.ok(calls[0].signal, 'stalled writes have a deadline');
respond('collections/a/mods', {}, 500);
await assert.rejects(fail);
respond('collections/a/mods', { collection: updated, collections: [updated] });
await retry;
assert.deepEqual(list(), [updated]);
const previous = api.updatePlatformCollectionMod('a', 'one', 'remove');
const delayed = api.deletePlatformCollection('a');
await login();
respond('collections/a/mods', { collection: updated, collections: [updated] });
await Promise.all([assert.rejects(previous, /账号已切换/), assert.rejects(delayed, /账号已切换/)]);
assert.equal(calls.length, 0);
assert.deepEqual(list(), [old, other]);

// A response with only the list still confirms the requested row. Missing
// or unrelated data must never be treated as confirmation of a deletion.
const partial = api.updatePlatformCollectionMod('a', 'three');
const check = api.refreshPlatformAccount();
respond('me', { user, collections: [old, other, external] });
await check;
respond('collections/a/mods', { collections: [updated, other] });
assert.deepEqual(await partial, updated);
assert.deepEqual(list(), [updated, other, external]);
const absent = api.updatePlatformCollectionMod('a', 'three', 'remove');
respond('collections/a/mods', { collection: other, collections: [other] });
await assert.rejects(absent, /收藏夹/);
assert.deepEqual(list(), [updated, other, external]);
const missingId = api.createPlatformCollection({ name: 'new' });
respond('collections', { collections: [added, other] });
await assert.rejects(missingId, /收藏夹/);
assert.deepEqual(list(), [updated, other, external]);

// Run the launcher's Saved data preparation separately from its JSX.
const source = readFileSync(new URL('../xs/launcher/account/AccountPage.tsx', import.meta.url), 'utf8');
const body = source.slice(source.indexOf('  const { follows, bookmarks, collections } = platform;'), source.indexOf('  const create = async () => {', source.indexOf('function Saved(')));
let slot = 0, requests = 0, lookups = 0;
const slots: { value: unknown; deps: unknown[] }[] = [];
function useMemo(compute: () => unknown, deps: unknown[]) {
  const i = slot++;
  if (!slots[i] || deps.some((d, j) => d !== slots[i].deps[j])) slots[i] = { value: compute(), deps };
  return slots[i].value;
}
const catalog = Array.from({ length: 1000 }, (_, i) => ({ get id() { lookups++; return 'mod-' + i; } }));
const platform = { follows: ['mod-1', 'mod-4'], bookmarks: ['mod-1', 'mod-8'], collections: [folder('a', 'mod-5', 'mod-6')] };
let leave: (() => void) | undefined;
const context = {
  platform, zh: true, useMemo, useTask() {}, useReturnFocus() {}, AbortController,
  useCallback: (fn: unknown, deps: unknown[]) => useMemo(() => fn, deps),
  useEffect: (fn: () => void | (() => void), deps: unknown[]) => useMemo(() => {
    const cleanup = fn();
    if (cleanup) leave = cleanup;
  }, deps),
  useRef: (initial: unknown) => useMemo(() => ({ current: initial }), []),
  useState(initial: unknown) {
    const i = slot;
    const value = useMemo(() => typeof initial === 'function' ? initial() : initial, []);
    return [value, (next: unknown) => { slots[i].value = typeof next === 'function' ? next(slots[i].value) : next; }];
  },
  readCachedWorkshopMods: () => ({ items: catalog }),
  fetchWorkshopMods: async () => { requests++; return { items: catalog }; },
};
const draw = runInNewContext(stripTypeScriptTypes('() => {\n' + body + '\nreturn { ids, byId, setName }; }'), context);
async function render() {
  slot = 0;
  const state = draw();
  await new Promise(resolve => setImmediate(resolve));
  return state;
}
let view = await render();
assert.deepEqual(Array.from(view.ids), ['mod-1', 'mod-4', 'mod-8']);
for (let i = 0; i < 12; i++) {
  view.setName('name' + i);
  view = await render();
}
assert.equal(lookups, 1000, 'input should not recreate the thousand-item catalog index');
platform.collections = [folder('a', 'mod-5')];
await render();
assert.equal(requests, 1, 'removing an item does not download the catalog again');
platform.collections = [folder('a', 'new-id')];
await render();
assert.equal(requests, 2, 'same count with a new ID needs a fresh read');
platform.collections = [folder('a', 'new-id', 'mod-1')];
await render();
assert.equal(requests, 2, 'an ID already followed is not new');

// Keep the real cache writer. A response body may finish after cancellation.
const workshop = await import('../shared/workshopClient.ts');
Object.assign(context, { fetchWorkshopMods: workshop.fetchWorkshopMods });
const catalogReads: { signal?: AbortSignal | null; reply: (id: string) => void }[] = [];
globalThis.fetch = (_, options) => new Promise((resolve) => {
  catalogReads.push({
    signal: options?.signal,
    reply: (id) => resolve(Response.json({ items: [{ id, name: id }], total: 1 })),
  });
});
platform.collections = [folder('a', 'before')];
await render();
platform.collections = [folder('a', 'after')];
await render();
assert.equal(catalogReads.length, 2);
catalogReads[1].reply('after');
await render();
catalogReads[0].reply('before');
await render();
assert.deepEqual(Array.from((await render()).byId.keys()), ['after']);
assert.equal(workshop.readCachedWorkshopMods()?.items[0].id, 'after', 'an old response cannot replace the next launch catalog');
assert.equal(catalogReads[0].signal?.aborted, true);
platform.follows = ['other'];
await render();
leave?.();
assert.equal(catalogReads[2].signal?.aborted, true, 'leaving the account cancels the last read');
catalogReads[2].reply('other');
await new Promise(resolve => setImmediate(resolve));
assert.equal(workshop.readCachedWorkshopMods()?.items[0].id, 'after');
console.log('PASS collection races, login changes and saved catalog reuse');
