/**
 * 不打开观战页时，自己的小号也跟着主账号进房。
 * 常驻的这一份不能替人启动游戏、不能把正在跟的打断，也不能和观战页两边同时跟。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { api } from '../shared/api/tauri.ts';
import { keepAccountsSent, ownAltChosen, startAltFollow } from '../services/altFollow.ts';
import { AutoFollowService } from '../services/autoFollowService.ts';
import { gameAccountService } from '../services/gameAccountService.ts';
import type { RuntimeSession } from '../types/runtimeSession.ts';

const MAIN = 101;
const ALT = 202;
const turn = () => new Promise<void>((done) => setImmediate(done));
const wait = (ms: number) => new Promise<void>((done) => setTimeout(done, ms));

const calls = { launch: 0, watch: [] as string[] };
api.launchGameUri = async () => {
  calls.launch++;
  return { success: true, uri: '', message: '' } as Awaited<ReturnType<typeof api.launchGameUri>>;
};
api.sendWatchTarget = async (connectionId: string, target: { spectatorCode: string }) => {
  calls.watch.push(`${connectionId}:${target.spectatorCode}`);
  return `request-${calls.watch.length}`;
};
const fresh = () => {
  calls.launch = 0;
  calls.watch = [];
};

let sequence = 0;
const mainGame = (room = 900, { state = 'MAIN_IN_MATCH', kind = 'PVE', code = 'ABC123' as string | null } = {}) => ({
  connectionId: 'main', platformId: 'STEAM_CN', processId: 11, status: 'CONNECTED', playerId: MAIN,
  matchContext: { connectionId: 'main', platformId: 'STEAM_CN', processId: 11, localPlayerId: MAIN, matchState: state, matchKind: kind,
    internalRoomId: room, spectatorCode: code, playerCount: 4, rosterPlayerIds: [MAIN], timestamp: Date.now(), sequence: ++sequence },
}) as unknown as RuntimeSession;
const altGame = (playerId: number | null = ALT, connectionId = 'alt') =>
  ({ connectionId, platformId: 'TAPTAP', processId: 22, status: 'CONNECTED', playerId }) as unknown as RuntimeSession;

gameAccountService.bindAccount(MAIN, 'MAIN', 'STEAM_CN');
gameAccountService.bindAccount(ALT, 'USER_SPECTATOR', 'TAPTAP');

const resident = () => {
  fresh();
  const service = new AutoFollowService();
  service.setUnattended(true);
  return service;
};

// 1. 观战页原来的行为不变：小号没开就启动它的游戏。
{
  fresh();
  const page = new AutoFollowService();
  page.updateRuntimeSessions([mainGame()]);
  await turn();
  assert.equal(calls.launch, 1);
  assert.equal(page.getState(), 'LAUNCHING_SPECTATOR_CLIENT');
  page.resetToIdle();
}

// 2. 常驻时不启动，停在等小号；小号后来自己连上，接着进房，而且只进一次。
{
  const service = resident();
  for (let i = 0; i < 3; i++) service.updateRuntimeSessions([mainGame()]);
  await turn();
  assert.equal(calls.launch, 0);
  assert.equal(service.getState(), 'SPECTATOR_CLIENT_OFFLINE');
  assert.equal(await service.launchSpectatorClient(), false);
  await service.retry();
  assert.equal(calls.launch, 0);

  service.updateRuntimeSessions([mainGame(), altGame(null)]);
  assert.equal(service.getState(), 'WAITING_SPECTATOR_LOGIN');
  assert.deepEqual(calls.watch, []);
  service.updateRuntimeSessions([mainGame(), altGame()]);
  await turn();
  service.updateRuntimeSessions([mainGame(), altGame()]);
  await turn();
  assert.deepEqual(calls.watch, ['alt:ABC123']);
  assert.equal(service.getState(), 'AUTO_JOINING');
  service.handleHandSnapshot(900);
  assert.equal(service.getState(), 'SPECTATING');

  // 3. 进出观战页：跟到哪一步还是哪一步，不重新进房。
  service.setUnattended(false);
  service.setExecutionMode('USER_OWNED');
  service.updateRuntimeSessions([mainGame(), altGame()]);
  service.setUnattended(true);
  service.setExecutionMode('USER_OWNED');
  service.updateRuntimeSessions([mainGame(), altGame()]);
  await turn();
  assert.equal(service.getState(), 'SPECTATING');
  assert.equal(service.getContext().activeTarget?.roomId, 900);
  assert.equal(calls.watch.length, 1);

  // 4. 小号中途断开：不启动，回来以后自己再进。
  service.updateRuntimeSessions([mainGame()]);
  await turn();
  assert.equal(service.getState(), 'AUTO_JOIN_FAILED');
  service.updateRuntimeSessions([mainGame()]);
  assert.equal(calls.launch, 0);
  service.updateRuntimeSessions([mainGame(), altGame(ALT, 'alt2')]);
  await turn();
  assert.deepEqual(calls.watch, ['alt:ABC123', 'alt2:ABC123']);
  assert.equal(service.getState(), 'AUTO_JOINING');

  // 5. 被房间拒绝的不反复试，等下一局。
  service.handleWatchResponse({ status: 'WATCH_JOIN_REJECTED', requestId: service.getContext().lastRequestId! });
  for (let i = 0; i < 3; i++) service.updateRuntimeSessions([mainGame(), altGame(ALT, 'alt2')]);
  await turn();
  assert.equal(service.getState(), 'AUTO_JOIN_FAILED');
  assert.equal(calls.watch.length, 2);
  service.updateRuntimeSessions([mainGame(901, { code: 'NEXT01' }), altGame(ALT, 'alt2')]);
  await turn();
  assert.equal(calls.watch.at(-1), 'alt2:NEXT01');
  assert.equal(calls.launch, 0);
}

// 5b. 小号在别的房间里进不来：退出那个房间以后再试一次，只试一次。
{
  const service = resident();
  const altIn = (room: number | null) => ({ ...altGame(), internalRoomId: room }) as RuntimeSession;
  service.updateRuntimeSessions([mainGame(), altIn(555)]);
  await turn();
  assert.equal(calls.watch.length, 1);
  service.handleWatchResponse({ status: 'WATCH_JOIN_REJECTED', requestId: service.getContext().lastRequestId! });
  for (let i = 0; i < 3; i++) service.updateRuntimeSessions([mainGame(), altIn(555)]);
  await turn();
  assert.equal(calls.watch.length, 1, '还在别的房间里，不反复试');
  service.updateRuntimeSessions([mainGame(), altIn(null)]);
  await turn();
  assert.equal(calls.watch.length, 2);
  service.handleWatchResponse({ status: 'WATCH_JOIN_REJECTED', requestId: service.getContext().lastRequestId! });
  for (let i = 0; i < 3; i++) service.updateRuntimeSessions([mainGame(), altIn(null)]);
  await turn();
  assert.equal(calls.watch.length, 2);
  assert.equal(calls.launch, 0);
}

// 6. 常驻时压下来的那次启动，打开观战页以后补上，只补一次；这一局打完就不补了。
{
  const service = resident();
  service.updateRuntimeSessions([mainGame()]);
  service.setUnattended(false);
  assert.equal(calls.launch, 0, '换过去这一下不启动，等看过两边的游戏再说');
  service.updateRuntimeSessions([mainGame()]);
  await turn();
  service.updateRuntimeSessions([mainGame()]);
  await turn();
  assert.equal(calls.launch, 1);
  service.resetToIdle();

  const late = resident();
  late.updateRuntimeSessions([mainGame(900, { code: null })]);
  late.updateRuntimeSessions([mainGame(900, { code: null })]);
  late.updateRuntimeSessions([mainGame()]);
  assert.equal(calls.launch, 0);
  assert.equal(late.getState(), 'SPECTATOR_CLIENT_OFFLINE');
  late.setUnattended(false);
  late.updateRuntimeSessions([mainGame()]);
  await turn();
  assert.equal(calls.launch, 1, '观战码晚到的那一局也一样');
  late.resetToIdle();

  const over = resident();
  over.updateRuntimeSessions([mainGame()]);
  over.updateRuntimeSessions([mainGame(900, { state: 'LOBBY' })]);
  over.setUnattended(false);
  over.updateRuntimeSessions([mainGame(900, { state: 'LOBBY' })]);
  await turn();
  assert.equal(calls.launch, 0);
}

// 7. 常驻时只跟合作局；观战页上已经在跟的对战局，离开页面不打断。
{
  const service = resident();
  service.updateRuntimeSessions([mainGame(900, { kind: 'PVP' }), altGame()]);
  await turn();
  assert.deepEqual(calls.watch, []);
  assert.equal(service.getState(), 'IDLE');
  service.setUnattended(false);
  service.updateRuntimeSessions([mainGame(900, { kind: 'PVP' }), altGame()]);
  await turn();
  service.handleHandSnapshot(900);
  service.setUnattended(true);
  service.updateRuntimeSessions([mainGame(900, { kind: 'PVP' }), altGame()]);
  assert.equal(service.getState(), 'SPECTATING');
  service.updateRuntimeSessions([mainGame(901, { kind: 'PVP' }), altGame()]);
  await turn();
  assert.equal(service.getState(), 'MAIN_MATCH_ENDED');
  assert.equal(calls.watch.length, 1);
}

// -- 计时的那一层 ------------------------------------------------------------
type Role = 'MAIN' | 'USER_SPECTATOR';
function book(...roles: Role[]) {
  const listeners = new Set<() => void>();
  let list = roles;
  return {
    getBindings: () => list.map((role) => ({ bindingId: role, role, platformId: role === 'MAIN' ? 'STEAM_CN' : 'TAPTAP', playerId: role === 'MAIN' ? MAIN : ALT, displayName: null, boundAt: '', lastSeenAt: null })),
    subscribe: (listener: () => void) => {
      listeners.add(listener);
      return () => void listeners.delete(listener);
    },
    say: () => listeners.forEach((listener) => listener()),
    set(...next: Role[]) {
      list = next;
      this.say();
    },
    listeners,
  };
}
function follower() {
  const seen = { unattended: [] as boolean[], modes: 0, modeList: [] as string[], updates: 0 };
  return {
    seen,
    setUnattended: (on: boolean) => void seen.unattended.push(on),
    setExecutionMode: (mode: string) => {
      seen.modes++;
      seen.modeList.push(mode);
    },
    updateRuntimeSessions: () => void seen.updates++,
  };
}

// 8. 没记录小号不计时，记上就开始；选了托管账号只看选择，不读游戏；窗口隐藏时照常。
{
  Object.assign(globalThis, { document: { hidden: true, addEventListener() {}, removeEventListener() {} } });
  const accounts = book('MAIN');
  const follow = follower();
  let own = true;
  let reads = 0;
  const loop = startAltFollow({ accounts, chosen: () => own, read: async () => (reads++, []), follow, every: 10, gap: 1 });
  await wait(40);
  assert.equal(reads, 0);
  accounts.set('MAIN', 'USER_SPECTATOR');
  for (let i = 0; i < 100 && reads < 3; i++) await wait(20);
  assert.ok(reads >= 3, `隐藏时也要继续读，只读了 ${reads} 次`);
  assert.equal(follow.seen.updates, reads);

  own = false;
  await wait(60);
  const before = reads;
  await wait(40);
  assert.equal(reads, before);
  assert.equal(follow.seen.modeList.at(-1), 'PAUSED', '改用云端托管时要暂停自动跟随');
  assert.deepEqual(follow.seen.unattended, [true]);
  own = true;
  for (let i = 0; i < 100 && reads === before; i++) await wait(20);
  assert.ok(reads > before, '改回自己的小号要自己接上');
  assert.equal(follow.seen.modeList.at(-1), 'USER_OWNED', '改回自己的小号要恢复跟随');
  accounts.set('MAIN');
  await wait(40);
  assert.equal(follow.seen.modeList.at(-1), 'PAUSED', '解绑小号后要暂停自动跟随');
  accounts.set('MAIN', 'USER_SPECTATOR');
  for (let i = 0; i < 100 && follow.seen.modeList.at(-1) !== 'USER_OWNED'; i++) await wait(20);
  assert.equal(follow.seen.modeList.at(-1), 'USER_OWNED');
  loop.stop();
  loop.stop();
  assert.deepEqual(follow.seen.unattended, [true, false]);
  assert.equal(accounts.listeners.size, 0);
  const after = reads;
  loop.kick();
  await wait(30);
  assert.equal(reads, after);
  Reflect.deleteProperty(globalThis, 'document');
}

// 9. 读到一半打开了观战页：这一份不再交出去，不会两边同时跟。
{
  const follow = follower();
  let answer: (value: RuntimeSession[]) => void = () => {};
  const loop = startAltFollow({ accounts: book('MAIN', 'USER_SPECTATOR'), chosen: () => true, read: () => new Promise((done) => { answer = done; }), follow });
  loop.stop();
  answer([]);
  await turn();
  assert.deepEqual([follow.seen.modes, follow.seen.updates], [0, 0]);
}

// 10. 后端的事件来得再密，也不会叠着读；读不到时下一次照常。
{
  const follow = follower();
  let reads = 0;
  let open = 0;
  let most = 0;
  const warn = console.warn;
  console.warn = () => {};
  const loop = startAltFollow({
    accounts: book('MAIN', 'USER_SPECTATOR'), chosen: () => true, follow, every: 10_000, gap: 30,
    read: async () => {
      most = Math.max(most, ++open);
      await wait(5);
      open--;
      if (++reads === 1) throw new Error('还没准备好');
      return [];
    },
  });
  const started = Date.now();
  for (let i = 0; i < 40; i++) {
    loop.kick();
    await wait(2);
  }
  await wait(60);
  loop.stop();
  console.warn = warn;
  assert.equal(most, 1);
  assert.ok(reads >= 2 && reads <= (Date.now() - started) / 25 + 2, `读了 ${reads} 次`);
  assert.equal(follow.seen.updates, reads - 1);
}

// 11. 记录：启动时交一次，变了再交，只是“上次见到”变了不交；没交成的过一会儿再试。
{
  const accounts = book('MAIN');
  let sends = 0;
  let broken = true;
  const stop = keepAccountsSent(accounts, async () => {
    sends++;
    if (broken) throw new Error('后端还没准备好');
  }, 10);
  await turn();
  assert.equal(sends, 1);
  broken = false;
  await wait(40);
  assert.equal(sends, 2);
  accounts.say();
  await wait(30);
  assert.equal(sends, 2);
  accounts.set('MAIN', 'USER_SPECTATOR');
  await turn();
  assert.equal(sends, 3);
  stop();
  accounts.set();
  await turn();
  assert.equal(sends, 3);
}

// 12. 观战方式和 useSpectatorState 存的是同样两处，先看这次打开选的。
{
  const store = (value: Record<string, string>) => ({ getItem: (key: string) => value[key] ?? null });
  const use = (session: Record<string, string>, local: Record<string, string>) => {
    Object.defineProperty(globalThis, 'sessionStorage', { value: store(session), configurable: true });
    Object.defineProperty(globalThis, 'localStorage', { value: store(local), configurable: true });
    return ownAltChosen();
  };
  const S = 'xingshu_spectator_selected_mode';
  const L = 'xingshu.spectator.accountMode';
  assert.equal(use({}, {}), false);
  assert.equal(use({}, { [L]: 'USER_OWNED' }), true);
  assert.equal(use({ [S]: 'XINGSHU_MANAGED' }, { [L]: 'USER_OWNED' }), false);
  assert.equal(use({ [S]: '' }, { [L]: 'USER_OWNED' }), true);
  const hook = readFileSync(new URL('../pages/spectator/useSpectatorState.ts', import.meta.url), 'utf8');
  for (const key of [S, L]) assert.ok(hook.includes(`setItem('${key}', mode)`), key);
}

gameAccountService.unbindRole('MAIN');
gameAccountService.unbindRole('USER_SPECTATOR');
console.log('PASS: unattended follow never launches, resumes, hands over cleanly and only follows co-op.');
