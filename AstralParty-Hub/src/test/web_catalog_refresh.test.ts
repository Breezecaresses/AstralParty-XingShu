import assert from 'node:assert/strict';
import { mock } from 'node:test';
import { fetchWorkshopMods, readCachedWorkshopMods, writeCachedWorkshopMods, workshopAssetUrl } from '../shared/workshopClient.ts';
import { countTypes, EVERYTHING, passes } from '../xs/web/mods/filters.ts';
import { catalogChanged, current, currentItems, ensureCatalog, reloadCatalog, subscribe } from '../xs/web/mods/catalogStore.ts';

const originalFetch = globalThis.fetch;
const originalWindow = Object.getOwnPropertyDescriptor(globalThis, 'window');
const rows = Array.from({ length: 50 }, (_, i) => ({ id: 'm' + i, name: '模组' + i, tags: ['棋盘'] }));
const list = (items: unknown[]) => ({ items, total: items.length, counts: {}, categories: [] });
const key = 'xingshu.workshop.catalog.cache.v1';
let saved: string | null = null;
let writes = 0;
let requests = 0;
let reply = async () => new Response(JSON.stringify(list(rows)));
const localStorage = {
  getItem: (name: string) => name === key ? saved : null,
  setItem: (name: string, value: string) => {
    assert.equal(name, key);
    saved = value;
    writes++;
  },
  removeItem: (name: string) => { if (name === key) saved = null; },
};
mock.timers.enable({ apis: ['Date'], now: 1_000_000 });
try {
  Object.defineProperty(globalThis, 'window', { configurable: true, value: Object.assign(new EventTarget(), { localStorage }) });
  globalThis.fetch = async () => { requests++; return reply(); };
  await fetchWorkshopMods();
  const valid = saved;
  assert.ok(valid);
  assert.equal(current().items.length, 50);
  const old = current().items;

  // 服务器说成功，实际一条能用的都没有。缓存、页面和下次离线启动都保留上次的。
  reply = async () => new Response(JSON.stringify(list([null, { id: 'two' }, { id: '  ', name: '无编号' }])));
  const bad = JSON.parse(await (await reply()).text());
  writeCachedWorkshopMods(bad);
  await assert.rejects(fetchWorkshopMods(), /格式异常/);
  const before = requests;
  ensureCatalog();
  ensureCatalog();
  await reloadCatalog();
  assert.equal(requests, before + 1);
  assert.equal(current().status, 'stale');
  assert.equal(current().items, old);
  assert.equal(saved, valid);
  assert.equal(readCachedWorkshopMods()?.items.length, 50);
  ensureCatalog();
  await Promise.resolve();
  assert.equal(requests, before + 1, 'a fast failure before mount does not cause a second request');

  // 手动重试不必等，筛选和多个订阅者同时进入时仍只有一次网络读取。
  reply = async () => new Response(JSON.stringify(list(rows)));
  let notices = 0;
  const leave = subscribe(() => { if (++notices === 1) ensureCatalog(); });
  const a = reloadCatalog();
  assert.equal(a, reloadCatalog());
  await a;
  leave();
  assert.equal(notices, 2);
  assert.equal(requests, before + 2);
  assert.equal(current().status, 'ready');
  assert.equal(current().items, old);
  const firstWrites = writes;
  assert.equal(firstWrites, 1, 'warm cache in the same minute is not rewritten');
  let changes = 0;
  const content = currentItems();
  const unwatch = subscribe(() => { if (content !== currentItems()) changes++; });
  for (let i = 0; i < 5; i++) await reloadCatalog();
  unwatch();
  assert.equal(changes, 0, 'same content remains stable throughout busy transitions');
  assert.equal(writes, firstWrites);
  assert.equal(current().items, old);
  ensureCatalog();
  await Promise.resolve();
  assert.equal(requests, before + 7);
  mock.timers.tick(60_001);
  ensureCatalog();
  await Promise.resolve();
  assert.equal(requests, before + 8);
  await reloadCatalog();
  assert.equal(writes, firstWrites + 1);

  // 部分坏行只移除坏行。条目数量一致但详情字段修正时也要更新。
  const mixed = [null, { id: 'm1' }, {
    ...rows[2], description: null, tags: ['棋盘', null, 2], categoryLabel: 25, secondaryCategories: {},
    previewUrl: 123, slug: 42, platforms: {}, versions: [null, { platforms: 0 }, { platforms: ['STEAM_CN'] }],
  }];
  reply = async () => new Response(JSON.stringify(list(mixed)));
  await reloadCatalog();
  const one = current().items;
  assert.equal(one.length, 1);
  assert.deepEqual(one[0].tags, ['棋盘']);
  assert.equal(countTypes([{ item: one[0] }]).all, 1);
  assert.equal(workshopAssetUrl(one[0].previewUrl), '');
  assert.equal(passes(one[0], { ...EVERYTHING, channel: 'PC' }), true);
  assert.equal(passes(one[0], { ...EVERYTHING, tag: '没有' }), false);
  assert.deepEqual(readCachedWorkshopMods()?.items, one);
  reply = async () => new Response(JSON.stringify(list([{ ...rows[2], description: '改过的介绍' }])));
  await reloadCatalog();
  assert.notEqual(current().items, one);
  assert.equal(current().items[0].description, '改过的介绍');

  // 发布时已有读操作，完成后再收一次最新清单。
  const gate = Promise.withResolvers<Response>();
  reply = () => gate.promise;
  const pending = reloadCatalog();
  await Promise.resolve();
  const afterChange = catalogChanged();
  reply = async () => new Response(JSON.stringify(list(rows)));
  gate.resolve(new Response(JSON.stringify(list([rows[1]]))));
  await Promise.all([pending, afterChange]);
  assert.equal(current().items.length, 50);
  assert.equal(current().busy, false);

  const snapshot = saved;
  for (const body of [{ items: [], total: 1 }, { items: [] }]) {
    reply = async () => new Response(JSON.stringify(body));
    await reloadCatalog();
    assert.equal(current().status, 'stale');
    assert.equal(current().items.length, 50);
    assert.equal(saved, snapshot);
  }
  reply = async () => new Response(JSON.stringify(list([])));
  await fetchWorkshopMods('skin', '搜索');
  assert.equal(saved, snapshot, 'filtered searches do not replace the complete list');
  await reloadCatalog();
  assert.equal(current().status, 'ready');
  assert.equal(current().items.length, 0);
  assert.equal(readCachedWorkshopMods(), null, 'an explicitly empty catalog cannot resurrect delisted entries');
  reply = async () => { throw new Error('offline'); };
  await reloadCatalog();
  assert.equal(current().status, 'failed');
  const start = requests;
  const first = subscribe(() => {});
  const second = subscribe(() => {});
  first();
  window.dispatchEvent(new Event('online'));
  await reloadCatalog();
  assert.equal(requests, start + 1);
  second();
  window.dispatchEvent(new Event('online'));
  await Promise.resolve();
  assert.equal(requests, start + 1, 'unmounted pages release the online listener');
  reply = async () => new Response(JSON.stringify(list(rows)));
  localStorage.setItem = () => { throw new Error('quota'); };
  await reloadCatalog();
  assert.equal(current().status, 'ready');
  assert.equal(current().items.length, 50);
} finally {
  mock.timers.reset();
  globalThis.fetch = originalFetch;
  if (originalWindow) Object.defineProperty(globalThis, 'window', originalWindow);
  else Reflect.deleteProperty(globalThis, 'window');
}
console.log('PASS workshop catalog safety, stable items, route reuse, retry, subscription, updates and cache expiry');
