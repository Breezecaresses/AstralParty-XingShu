import assert from 'node:assert/strict';
import { mock } from 'node:test';
import { boardStatus, emptyTitle } from '../xs/web/home/board/status.ts';
import { current, ensureCatalog, reloadCatalog, subscribe } from '../xs/web/mods/catalogStore.ts';

const originalFetch = globalThis.fetch;
const originalWindow = Object.getOwnPropertyDescriptor(globalThis, 'window');
const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, 'navigator');
const connection = { onLine: false };
const tick = () => new Promise<void>((resolve) => setImmediate(resolve));
const good = () => Response.json({ items: [{ id: 'm', name: 'one' }], total: 1 });
let calls = 0;
let reply = async () => { if (!connection.onLine) throw Error('offline'); return good(); };
const mount = () => {
  const leave = subscribe(() => {});
  ensureCatalog();
  return leave;
};
mock.timers.enable({ apis: ['Date', 'setTimeout'], now: 1_000_000 });
try {
  Object.defineProperty(globalThis, 'window', { configurable: true, value: new EventTarget() });
  Object.defineProperty(globalThis, 'navigator', { configurable: true, value: connection });
  globalThis.fetch = () => { calls++; return reply(); };

  // 路由先读，失败后网络恢复，组件这时还没装好，收不到刚才的 online。
  ensureCatalog();
  await tick();
  assert.equal(current().status, 'failed');
  assert.equal(boardStatus(current()), 'failed');
  connection.onLine = true;
  window.dispatchEvent(new Event('online'));
  const a = mount(), b = mount();
  a();
  mock.timers.tick(1499);
  await tick();
  assert.equal(calls, 1);
  mock.timers.tick(1);
  await tick();
  assert.equal(current().status, 'ready');
  assert.equal(calls, 2);
  b();

  // 即使有本地旧表也要恢复，离开后撤销定时器。失败重试本身不会变成轮询。
  reply = async () => { throw Error('offline'); };
  await reloadCatalog();
  assert.equal(current().status, 'stale');
  assert.equal(boardStatus(current()), 'ready');
  mount()();
  mock.timers.tick(1500);
  await tick();
  assert.equal(calls, 3);
  const c = mount();
  await tick();
  assert.equal(calls, 4);
  const other = mount();
  mock.timers.tick(1500);
  await tick();
  mock.timers.tick(30_000);
  await tick();
  assert.equal(calls, 5);
  other();
  c();

  // 一直离线时不空转，恢复时只读一次。手动重试也会取消排队的任务。
  await reloadCatalog();
  connection.onLine = false;
  const d = mount();
  mock.timers.tick(1500);
  await tick();
  assert.equal(calls, 6);
  connection.onLine = true;
  reply = async () => good();
  window.dispatchEvent(new Event('online'));
  await tick();
  assert.equal(calls, 7);
  assert.equal(current().status, 'ready');
  reply = async () => { throw Error('offline'); };
  await reloadCatalog();
  const e = mount();
  await reloadCatalog();
  mock.timers.tick(2000);
  await tick();
  assert.equal(calls, 9);
  // online 比旧请求的网络错误更早到达，多个组件同时等待也只补读一次。
  const pending = Promise.withResolvers<Response>();
  reply = () => pending.promise;
  const stale = reloadCatalog();
  await tick();
  window.dispatchEvent(new Event('online'));
  window.dispatchEvent(new Event('online'));
  reply = async () => good();
  pending.reject(Error('offline'));
  await stale;
  await tick();
  assert.equal(current().status, 'ready');
  assert.equal(calls, 11);
  reply = async () => Response.json({ items: [], total: 0 });
  await reloadCatalog();
  assert.equal(boardStatus(current()), 'empty');
  assert.equal(emptyTitle(true), '暂时没有模组。');
  assert.equal(emptyTitle(false), 'no mods yet.');
  assert.equal(boardStatus({ items: [], status: 'loading', busy: true }), 'loading');
  reply = async () => Response.json({ items: [], total: 3 });
  await reloadCatalog();
  assert.equal(boardStatus(current()), 'failed', '总数矛盾仍应报错');
  reply = async () => good();
  await reloadCatalog();
  assert.equal(boardStatus(current()), 'ready');
  d();
  e();

  // 网络已经恢复、页面刚刚订阅，逾时的旧请求才把断网错误交回来。
  const hanging = Promise.withResolvers<Response>();
  reply = () => hanging.promise;
  const late = reloadCatalog();
  await tick();
  window.dispatchEvent(new Event('online'));
  const f = mount();
  reply = async () => good();
  hanging.reject(Error('offline'));
  await late;
  const before = calls;
  mock.timers.tick(1500);
  await tick();
  assert.equal(current().status, 'ready');
  assert.equal(calls, before + 1);
  f();

  // 旧页面发起读取后离开，两个页面交接的空档刚好错过 online。新页面接手时旧请求尚未失败。
  const source = mount();
  connection.onLine = false;
  const gap = Promise.withResolvers<Response>();
  reply = () => gap.promise;
  const inFlight = reloadCatalog();
  await tick();
  source();
  connection.onLine = true;
  window.dispatchEvent(new Event('online'));
  const dest = mount();
  const during = calls;
  reply = async () => good();
  gap.reject(Error('offline'));
  await inFlight;
  mock.timers.tick(1499);
  await tick();
  assert.equal(calls, during);
  mock.timers.tick(1);
  await tick();
  assert.equal(current().status, 'ready');
  assert.equal(calls, during + 1);
  dest();
} finally {
  mock.timers.reset();
  globalThis.fetch = originalFetch;
  for (const [key, descriptor] of [['window', originalWindow], ['navigator', originalNavigator]] as const) {
    if (descriptor) Object.defineProperty(globalThis, key, descriptor);
    else Reflect.deleteProperty(globalThis, key);
  }
}
console.log('PASS missed reconnect before mount, shared retry, no polling and unmount cleanup');
