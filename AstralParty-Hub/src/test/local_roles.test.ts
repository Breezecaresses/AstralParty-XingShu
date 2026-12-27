import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { mock } from 'node:test';
import { runInNewContext } from 'node:vm';
import { GameAccountService, MemoryStorage } from '../services/gameAccountService.ts';
import { sameSnapshot, serialRefresh } from '../shared/serialRefresh.ts';

const source = readFileSync(new URL('../xs/launcher/account/useLocalRoles.ts', import.meta.url), 'utf8')
  .replace(/^import .*$/gm, '').replace(/^export /gm, '');
const document = Object.assign(new EventTarget(), { hidden: false });
const visible = (shown: boolean) => {
  document.hidden = !shown;
  document.dispatchEvent(new Event('visibilitychange'));
};
const settle = () => new Promise(resolve => setImmediate(resolve));
const tick = async (ms: number) => { mock.timers.tick(ms); await settle(); };
const service = new GameAccountService(new MemoryStorage());
service.bindAccount(41, 'MAIN', 'STEAM_CN');
service.bindAccount(42, 'USER_SPECTATOR', 'TAPTAP');
let writes = 0, reads = 0, hands = 0;
service.subscribe(() => writes++);
const main = { connectionId: 'm', platformId: 'STEAM_CN', playerId: 41 };
const alt = { connectionId: 'a', platformId: 'TAPTAP', playerId: 42 };
const pending = { ...alt, playerId: null };
let devices: unknown[] = [main, alt];
let sessions = async (): Promise<unknown[]> => devices;
let payload: unknown;
let hand = async (): Promise<unknown> => payload;
const state: unknown[] = [];
const effects: (() => (() => void) | undefined)[] = [];
let slot = 0;
const now = Date.UTC(2026, 11, 26, 12, 0);
mock.timers.enable({ apis: ['Date', 'setInterval', 'setTimeout'], now });
const hook = runInNewContext(stripTypeScriptTypes(source) + '\nuseLocalRoles;', {
  document, Date, setTimeout, clearTimeout, window: { setInterval, clearInterval },
  gameAccountService: service, isTauriRuntime: () => true, serialRefresh, sameSnapshot,
  api: {
    getRuntimeSessions: async () => { reads++; return sessions(); },
    getSpectatorHandPayload: async () => { hands++; return hand(); },
  },
  useState: (init: unknown) => {
    const i = slot++;
    if (!(i in state)) state[i] = typeof init === 'function' ? init() : init;
    return [state[i], (next: unknown) => { state[i] = typeof next === 'function' ? next(state[i]) : next; }];
  },
  useRef: (init: unknown) => state[slot++] ??= { current: init },
  useCallback: (fn: unknown) => fn,
  useEffect: (fn: () => () => void) => effects.push(fn),
});
const render = () => { slot = 0; effects.length = 0; return hook(); };
const first = render();
const cleanup = effects.map(fn => fn());
const unmount = () => { for (const off of cleanup.splice(0)) off?.(); };
try {
  await settle();
  const stable = render().running;
  assert.equal(stable.length, 2);
  assert.equal(writes, 2);
  for (let i = 0; i < 29; i++) await tick(2000);
  assert.deepEqual({ reads, hands, writes }, { reads: 30, hands: 0, writes: 2 });
  assert.equal(render().running, stable);
  await tick(2000);
  assert.equal(writes, 4, 'last seen is displayed to the minute');
  visible(false);
  await tick(60_000);
  assert.deepEqual({ reads, hands, writes }, { reads: 31, hands: 0, writes: 4 });
  visible(true);
  await settle();
  assert.deepEqual({ reads, hands, writes }, { reads: 32, hands: 0, writes: 6 });
  first.bind('USER_SPECTATOR', 42, 'TAPTAP', 'new');
  await settle();
  assert.equal(writes, 8, 'a new binding needs an immediate observation');
  first.unbind(render().alt.bindingId);
  await settle();
  assert.equal(render().alt, null);
  assert.equal(render().unassigned[0].playerId, 42);

  let finish!: (value: unknown) => void;
  devices = [pending];
  hand = () => new Promise(resolve => { finish = resolve; });
  const slow = first.refresh();
  await settle();
  const before = reads;
  await tick(6000);
  assert.equal(reads, before, 'a slow hand read cannot overlap another poll');
  devices = [main];
  first.bind('USER_SPECTATOR', 43, 'TAPTAP', null);
  const updated = first.refresh();
  let resolved = false;
  void updated.then(() => { resolved = true; });
  await settle();
  assert.equal(resolved, false, 'manual callers wait for their own refresh');
  finish({ connectionId: 'a', spectatorAccountPlayerId: 43 });
  await Promise.all([slow, updated]);
  assert.equal(reads, before + 1);
  assert.equal(render().running[0].playerId, 41);
  assert.equal(render().alt.lastSeenAt, null, 'a retired hand cannot mark a new binding live');

  const spectator = { spectatorAccountPlayerId: 43, playerId: 999, roomId: 4 };
  hand = async () => payload;
  devices = [{ ...pending, connectedAt: new Date(now).toISOString(), internalRoomId: 4 }];
  for (const override of [{ connectionId: 'other' }, { platformId: 'STEAM_CN' }, { roomId: 5 },
    { snapshotTimestamp: new Date(now - 1).toISOString() }, { spectatorAccountPlayerId: undefined }]) {
    payload = { ...spectator, connectionId: 'a', ...override };
    await first.refresh();
    assert.equal(render().pendingCount, 1);
    assert.equal(render().running.length, 0);
  }
  for (const connectedAt of [now, now / 1000]) {
    devices = [{ ...pending, connectedAt }];
    payload = { ...spectator, connectionId: 'a', snapshotTimestamp: new Date(now - 1).toISOString() };
    await first.refresh();
    assert.equal(render().pendingCount, 1);
    payload = { ...spectator, connectionId: 'a', snapshotTimestamp: new Date(now).toISOString() };
    await first.refresh();
    assert.equal(render().running[0].playerId, 43);
  }
  payload = spectator;
  devices = [main, pending];
  await first.refresh();
  assert.equal(render().running[1].playerId, 43, 'unique legacy spectator without connection or time');
  devices = [pending, { ...pending, connectionId: 'b' }];
  await first.refresh();
  assert.equal(render().pendingCount, 2, 'ambiguous untagged snapshots stay unresolved');
  payload = { ...spectator, connectionId: 'b' };
  await first.refresh();
  assert.equal(render().running[0].connectionId, 'b');
  assert.equal(render().pendingCount, 1);
  devices = [pending, { ...alt, connectionId: 'b', playerId: 43 }];
  payload = spectator;
  await first.refresh();
  assert.equal(render().running[0].connectionId, 'b', 'a reporting connection owns its own identity');
  assert.equal(render().pendingCount, 1);
  devices = [pending, { ...alt, connectionId: 'b' }];
  await first.refresh();
  assert.equal(render().pendingCount, 1, 'another possible source makes an untagged snapshot ambiguous');
  devices = [{ ...pending, platformId: 'BILIBILI', boundRole: 'USER_SPECTATOR' }];
  await first.refresh();
  assert.equal(render().running[0].playerId, 43, 'legacy spectator on another supported channel');
  const beforeOffline = hands;
  devices = [{ ...pending, status: 'DISCONNECTED' }, { ...pending, connectionState: 'DISCONNECTED' }];
  await first.refresh();
  assert.equal(render().running.length, 0);
  assert.equal(render().pendingCount, 0);
  assert.equal(hands, beforeOffline, 'offline sessions never consult a stale payload');
  devices = [{ ...pending, livePlayerId: 47 }];
  await first.refresh();
  assert.equal(render().running[0].playerId, 47);
  assert.equal(hands, beforeOffline, 'a reported live UID needs no spectator fallback');

  devices = [main, pending];
  hand = async () => { throw new Error('offline'); };
  await first.refresh();
  assert.equal(render().running[0].playerId, 41);
  assert.equal(render().pendingCount, 1);
  sessions = async () => { throw new Error('offline'); };
  await first.refresh();
  assert.equal(render().running.length, 0);
  sessions = () => new Promise(resolve => { finish = value => resolve(value as unknown[]); });
  const pendingRead = first.refresh();
  await settle();
  visible(false);
  finish([main]);
  await pendingRead;
  assert.equal(render().running.length, 0);
  visible(true);
  await settle();
  const previous = { reads, hands, writes };
  unmount();
  finish([main]);
  await settle();
  await tick(6000);
  assert.deepEqual({ reads, hands, writes }, previous);
  assert.equal(render().running.length, 0);
} finally {
  unmount();
  mock.timers.reset();
}
console.log('PASS local role polling, binding changes, spectator identity, hidden pages and stale responses');
