import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { cloudSelected, serialPoll, STALE_TIMEOUT_MS } from '../pages/spectator/cloudWatch.ts';
import { INITIAL_ROOM_STATE, processSpectatorTransition } from '../pages/spectator/spectatorTransition.ts';
import { MemoryStorage, UserOwnedSpectatorAccountService } from '../services/spectatorAccountService.ts';

const source = readFileSync(new URL('../pages/spectator/useSpectatorState.ts', import.meta.url), 'utf8');
const screen = readFileSync(new URL('../xs/launcher/tools/spectator/SpectatorPage.tsx', import.meta.url), 'utf8');
const poll = source.slice(source.indexOf('const pollStatus ='), source.indexOf('const refreshLocal ='));
const options = screen.match(/= useSpectatorState\(([^)]*)\)/)?.[1] ?? '';
const diagnosticPage = !/diagnostics:\s*false/.test(options);
const tick = () => new Promise<void>((done) => setImmediate(done));
const main = { role: 'MAIN', processId: 7, playerId: 101, platformId: 'STEAM_CN' };
const alt = { role: 'ALT', processId: 8, playerId: 202, platformId: 'TAPTAP' };
const left = { ...alt, status: 'DISCONNECTED' };

function setup(diagnostics: boolean, cloud: boolean) {
  const calls = { sessions: 0, hand: 0, bridge: 0, process: 0 };
  const writes = { sessions: 0, follow: 0, hand: 0, bridge: 0, process: 0, disconnect: 0 };
  let history: { gameRunning: boolean; roomId: number | null; spectatorAccountPlayerId: number | null } | undefined;
  const mode = { current: cloud ? 'XINGSHU_MANAGED' : 'USER_OWNED' };
  const frame = { current: async () => [main, left, alt] };
  const api = {
    async getRuntimeSessions() { calls.sessions++; return frame.current(); },
    async getSpectatorHandPayload() { calls.hand++; return { roomId: 42 }; },
    async getBridgeStatus() { calls.bridge++; return { recentMessages: Array(100).fill(null) }; },
    async checkGameProcessStatus() { calls.process++; return { pid: 7 }; },
  };
  const hooks = {
    api, diagnostics, cloudSelected, accountModeRef: mode, managedProviderRef: { current: { executionMode: 'CLOUD_POOL' } },
    useCallback: (f: unknown) => f, lifecycleRef: { current: 'STREAMING' },
    spectatorSessionRef: { current: null }, roomStateRef: { current: { roomId: 42 } },
    setRuntimeSessions: () => { writes.sessions++; },
    gameAccountService: { getBindings: () => [] },
    runtimeSessionResolver: {
      setBindings: () => {},
      resolve: (rows: typeof main[]) => ({ spectatorSession: rows.find((row) => row.role === 'ALT') ?? null }),
    },
    autoFollowService: { updateRuntimeSessions: () => { writes.follow++; } },
    setGameProcess: () => { writes.process++; }, setBridgeStatus: () => { writes.bridge++; },
    livePlayerId: (session?: typeof main) => session?.playerId ?? null,
    userOwnedSpectatorAccountService: { syncAccountInfo: (value: unknown) => value },
    setUserAccountInfo: (value: typeof history) => { history = value; },
    handleIncomingPayload: () => { writes.hand++; },
    updateLifecycle: (next: string) => { if (next === 'DISCONNECTED') writes.disconnect++; },
  };
  const run = Function(...Object.keys(hooks), stripTypeScriptTypes(poll) + ';return pollStatus')(...Object.values(hooks));
  return { calls, writes, frame, mode, run, hooks, info: () => history };
}

const sample = [];
for (const cloud of [false, true]) {
  const ctx = setup(diagnosticPage, cloud);
  for (let i = 0; i < 40; i++) await ctx.run(() => true);
  console.log(cloud ? 'cloud' : 'local', ctx.calls);
  sample.push(ctx);
  assert.equal(ctx.writes.sessions, 40);
  assert.equal(ctx.writes.follow, 40);
  assert.equal(ctx.writes.hand, cloud ? 0 : 40);
  assert.equal(ctx.info()?.roomId, cloud ? null : 42);
  assert.equal(ctx.info()?.spectatorAccountPlayerId, alt.playerId);
}
for (const [i, ctx] of sample.entries()) {
  assert.deepEqual(ctx.calls, { sessions: 40, hand: i ? 0 : 40, bridge: 0, process: 0 });
}
const diagnostic = setup(true, false);
diagnostic.frame.current = async () => [main, left];
await diagnostic.run(() => true);
assert.equal(diagnostic.writes.bridge, 1);
assert.equal(diagnostic.writes.process, 1);
assert.equal(diagnostic.writes.disconnect, 1);
assert.equal(diagnostic.info()?.gameRunning, false, '主账号进程不能标记小号在线');
assert.equal(diagnostic.info()?.spectatorAccountPlayerId, null);

// 旧页面已离开，后到的回复不能再写入全局服务或跟随旧玩家。
const slow = setup(false, false);
const late = Promise.withResolvers<typeof main[]>();
slow.frame.current = () => late.promise;
const job = serialPoll(slow.run, 1500);
await tick();
const active = job.refresh();
job.stop();
late.resolve([main, alt]);
await active;
assert.equal(slow.info(), undefined);
assert.deepEqual(Object.values(slow.writes), [0, 0, 0, 0, 0, 0]);
const switching = setup(false, false);
const flight = switching.run(() => true);
switching.mode.current = 'XINGSHU_MANAGED';
await flight;
assert.equal(switching.writes.hand, 0);
assert.equal(switching.info()?.roomId, null);
console.log('PASS spectator local and cloud reads, identity, diagnostics, leave and switch');

// 事件先到、轮询又取到同一帧是常态。用真实判帧和账号服务核对心跳与持久化次数。
const frames = setup(false, false);
let time = 30_000, writes = 0, accepted = 0, warnings = 0;
const storage = new MemoryStorage();
const save = storage.setItem.bind(storage);
storage.setItem = (key, json) => { writes++; save(key, json); };
const account = new UserOwnedSpectatorAccountService(storage);
const session = { ...alt, connectionId: 'live', platformId: 'BILIBILI' };
frames.frame.current = async () => [session];
const fresh = {
  connectionId: 'live', platformId: 'BILIBILI', roomId: 42, spectatorSessionEpoch: 5,
  spectatorAccountPlayerId: session.playerId, sequenceNumber: 1, roomPlayers: { '3': {} },
};
const clock = { current: 0 };
const life = { current: 'NOT_CONNECTED' };
const hooks = {
  ...frames.hooks,
  api: { ...frames.hooks.api, getSpectatorHandPayload: async () => ({ ...fresh }) },
  autoFollowService: {
    ...frames.hooks.autoFollowService, getState: () => 'STREAMING', getContext: () => ({}),
    handleHandSnapshot: () => { accepted++; },
  },
  roomStateRef: { current: INITIAL_ROOM_STATE }, retiredEpochRef: { current: 0 }, lastEventTimeRef: clock,
  userOwnedSpectatorAccountService: account, setRoomState: () => {},
  lifecycleRef: life, updateLifecycle: (next: string) => { life.current = next; },
  Date: { now: () => time }, console: { info: () => {}, warn: () => { warnings++; }, error: (e: unknown) => { throw e; } },
  processSpectatorTransition, STALE_TIMEOUT_MS, setInterval: (f: () => void) => f,
};
const feed = source.slice(source.indexOf('const handleIncomingPayload ='), source.indexOf('const refreshLocal ='));
const idle = source.slice(source.indexOf('const idleCheck = setInterval'), source.indexOf('return () => clearInterval(idleCheck)'));
const events = Function(...Object.keys(hooks).filter((k) => k !== 'handleIncomingPayload'),
  stripTypeScriptTypes(feed + idle) + ';return {pollStatus,handleIncomingPayload,idleCheck};'
)(...Object.entries(hooks).filter(([k]) => k !== 'handleIncomingPayload').map(([, v]) => v));
for (let n = 0; n < 40; n++) {
  fresh.sequenceNumber = n + 1;
  time += 1500;
  await events.pollStatus(() => true);
}
const saved = writes;
assert.equal(account.getAccountInfo().platformId, session.platformId);
assert.equal(account.getAccountInfo().currentSessionPlayerId, session.playerId);
const last = clock.current;
for (let n = 0; n < 12; n++) {
  time += 1500;
  await events.pollStatus(() => true);
  events.idleCheck();
}
console.log('40 fresh frames, metadata writes:', saved, '12 repeats, warnings:', warnings, 'state:', life.current);
assert.equal(saved, 40);
assert.equal(accepted, 40);
assert.equal(warnings, 0);
assert.equal(clock.current, last);
assert.equal(life.current, 'SNAPSHOT_STALE_IDLE');
events.handleIncomingPayload({ ...fresh, sequenceNumber: 39 });
events.handleIncomingPayload({ ...fresh, sequenceNumber: 41, connectionId: 'other' });
assert.equal(clock.current, last);
assert.equal(accepted, 40);
events.handleIncomingPayload({ ...fresh, sequenceNumber: 41 });
assert.equal(life.current, 'STREAMING');
assert.equal(accepted, 41);
assert.equal(clock.current, time);
frames.frame.current = async () => [];
await events.pollStatus(() => true);
assert.equal(life.current, 'DISCONNECTED');
assert.equal(account.getAccountInfo().currentSessionPlayerId, null);
assert.equal(account.getAccountInfo().lastKnownPlayerId, session.playerId);
