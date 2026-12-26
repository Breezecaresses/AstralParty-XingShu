import assert from 'node:assert/strict';
import {
  CloudWatchLease, cloudSelected, modeFromSearch, matchForFollow, pauseForWatch, sameStoppedMatch, serialPoll, cloudHeadline, inspectCloudFrame, readCloudHands,
} from '../pages/spectator/cloudWatch.ts';

// A similar-looking query value must not opt the player in to cloud traffic.
assert.equal(modeFromSearch('?mode=managed'), 'XINGSHU_MANAGED');
assert.equal(modeFromSearch('?mode=USER_OWNED'), 'USER_OWNED');
assert.equal(modeFromSearch('?mode=entry'), null);
assert.equal(modeFromSearch('?othermode=managed'), undefined);
assert.equal(modeFromSearch('?mode=managed-test'), undefined);
assert.equal(modeFromSearch('?mode=user&mode=managed'), 'USER_OWNED');
const stopped = { owner: 3001, room: 20, code: 'A101' };
assert.equal(cloudSelected(null, 'CLOUD_POOL'), false);
assert.equal(cloudSelected('USER_OWNED', 'CLOUD_POOL'), false);
assert.equal(cloudSelected('XINGSHU_MANAGED', 'LOCAL_VALIDATION'), false);
assert.equal(cloudSelected('XINGSHU_MANAGED', 'CLOUD_POOL'), true);
assert.equal(matchForFollow(null, 3001), undefined);
assert.equal(matchForFollow({ matchState: 'MATCH_LOADING' }, 3001), undefined);
assert.equal(matchForFollow({ matchState: 'LOBBY' }, 3001), null);
assert.deepEqual(matchForFollow({ matchState: 'MAIN_IN_MATCH', internalRoomId: 20, spectatorCode: 'a101' }, 3001), stopped);
assert.equal(sameStoppedMatch(stopped, undefined), true, 'brief disconnect');
assert.equal(sameStoppedMatch(stopped, null), false, 'left the match');
assert.equal(sameStoppedMatch(stopped, { ...stopped, code: '' }), true);
assert.equal(sameStoppedMatch(stopped, { ...stopped, room: null, code: '' }), true);
assert.equal(sameStoppedMatch(stopped, { ...stopped, room: 21 }), false);
assert.equal(sameStoppedMatch(stopped, { ...stopped, room: null, code: 'B102' }), false);
assert.equal(sameStoppedMatch(stopped, { ...stopped, owner: 3002 }), false);
assert.equal(sameStoppedMatch(null, stopped), false, 'manual resume');

const manual = pauseForWatch(stopped, 3001, 'CODE22');
assert.equal(manual.manualCode, 'CODE22', 'resume the manually selected watch, not the main room');
assert.equal(sameStoppedMatch(manual, stopped), true);
assert.equal(sameStoppedMatch(manual, { ...stopped, room: 21 }), false);
assert.equal(sameStoppedMatch(manual, null), false);
for (const state of [null, undefined]) {
  const away = pauseForWatch(state, 3001, 'CODE22');
  assert.equal(away.manualCode, 'CODE22');
  assert.equal(sameStoppedMatch(away, null), true, 'manual watch can resume in the lobby');
  assert.equal(sameStoppedMatch(away, undefined), true, 'manual watch without a connected main');
  assert.equal(sameStoppedMatch(away, stopped), false, 'new automatic match');
  assert.equal(sameStoppedMatch(away, null, 3002), false, 'another owner cannot resume the previous watch');
}

// A successful HTTP response may refer to another match or to an older snapshot.
const now = Date.parse('2026-12-25T18:00:00Z');
const reply = { roomId: '20', watchCode: 'a101', observedAt: new Date(now - 1000).toISOString() };
const frame = (overrides: Partial<typeof reply>, room: number | null = 20, last = 0) =>
  inspectCloudFrame({ ...reply, ...overrides }, 'A101', room, last, now);
assert.equal(frame({}).state, 'fresh');
assert.equal(frame({watchCode: 'B102'}).state, 'mismatch');
assert.equal(frame({roomId: '21'}).state, 'mismatch');
assert.equal(frame({roomId: '21'}, null).state, 'fresh', 'a manual code need not match the main room');
assert.equal(frame({roomId: '0'}).state, 'invalid');
assert.equal(frame({roomId: '2e1'}).state, 'invalid');
assert.equal(frame({observedAt: '2021-01-01T10:00:00Z'}).state, 'stale');
assert.equal(frame({observedAt: 'bad'}).state, 'stale');
assert.equal(frame({observedAt: new Date(now + 600000).toISOString()}).state, 'stale');
assert.equal(frame({}, 20, now - 500).state, 'stale', 'older snapshot in the same room');
assert.equal(frame({observedAt: undefined}).state, 'undated', 'older server without an observation timestamp');
assert.equal(frame({observedAt: undefined}, 20, now - 1000).state, 'stale', 'do not overwrite a dated snapshot');
// Client PC clocks skewed well beyond STALE_TIMEOUT_MS must stay live when serverTime (HTTP Date) is present.
const skewedAheadNow = now + 180_000;
const skewedBehindNow = now - 180_000;
const serverDateHeader = new Date(now).toUTCString();
const skewedAheadFrame = inspectCloudFrame({ ...reply, serverTime: serverDateHeader }, 'A101', 20, 0, skewedAheadNow);
assert.equal(skewedAheadFrame.state, 'fresh', 'live snapshot remains fresh when client clock is 3m ahead');
assert.equal(skewedAheadFrame.observedLocal, skewedAheadNow - 1000, 'local idle clock preserves 1s server age');
const skewedBehindFrame = inspectCloudFrame({ ...reply, serverTime: serverDateHeader }, 'A101', 20, 0, skewedBehindNow);
assert.equal(skewedBehindFrame.state, 'fresh', 'live snapshot remains fresh when client clock is 3m behind');
assert.equal(skewedBehindFrame.observedLocal, skewedBehindNow - 1000, 'local idle clock preserves 1s server age when behind');
assert.equal(
  inspectCloudFrame({ ...reply, observedAt: new Date(now - 20_000).toISOString(), serverTime: serverDateHeader }, 'A101', 20, 0, skewedAheadNow).state,
  'stale',
  'genuinely stale snapshot relative to serverTime is still rejected',
);
assert.equal(
  inspectCloudFrame({ ...reply, observedAt: new Date(now + 20_000).toISOString(), serverTime: serverDateHeader }, 'A101', 20, 0, skewedAheadNow).state,
  'stale',
  'far-future snapshot relative to serverTime is still rejected',
);
assert.doesNotMatch(cloudHeadline('stale', null, false, false, null, true), /实时|就绪/);
assert.match(cloudHeadline('mismatch', null, false, false, null, true), /不符/);
assert.match(cloudHeadline('ended', {status:'NO_ACCOUNT_AVAILABLE'}, false, false, null, true), /结束/);
assert.equal(sameStoppedMatch(stopped, { ...stopped, code: 'A109' }), false, 'a reused room with a new code');

const emptySeat = { playerId: '23', cardIds: [] };
assert.equal(readCloudHands([emptySeat])?.['23'].handSize, 0, 'a real empty hand');
assert.equal(readCloudHands([{ playerId: 23, cardIds: [17, 17] }])?.['23'].handSize, 2);
for (const invalid of [[], null, [null], [{playerId: 23}], [{ playerId: '2e1', cardIds: [] }],
  [emptySeat, { playerId: '023', cardIds: [22] }], [emptySeat, { playerId: 41, cardIds: ['bad'] }],
  [{ playerId: '88', cardIds: [0] }], [{ playerId: '88', cardIds: [-1, 5] }],
]) assert.equal(readCloudHands(invalid), null, 'malformed hands must not look live');
assert.match(cloudHeadline('incomplete', null, true, false, 20, true), /不完整/);

const calls: string[] = [];
let settle!: () => void;
const held = new Promise<void>((done) => { settle = done; });
const lease = new CloudWatchLease(async (params) => {
  if (params.release) calls.push('release');
  else {
    calls.push(params.watchCode!);
    if (params.watchCode === 'A101') await held;
  }
  return { status: 'ready' };
});
await lease.release();
assert.deepEqual(calls, [], 'no spurious release');
const first = lease.watch({ watchCode: 'A101' });
await new Promise(resolve => setImmediate(resolve));
const releasing = lease.release();
const again = lease.release();
const second = lease.watch({ watchCode: 'B102' });
await new Promise(resolve => setImmediate(resolve));
assert.deepEqual(calls, ['A101', 'release']);
settle();
assert.equal(await first, null, 'a stale request cannot restore old hands');
await Promise.all([releasing, again]);
assert.equal((await second)?.status, 'ready');
assert.deepEqual(calls, ['A101', 'release', 'release', 'B102'], 'late release precedes a new watch');
await lease.release();
assert.equal(calls.length, 5);

// Logging out while an old watch is in flight must not release the next account.
let ownerRevision = 1;
let finishOld!: () => void;
const oldRequest = new Promise<void>(done => { finishOld = done; });
const scopedCalls: string[] = [];
const scoped = new CloudWatchLease(async params => {
  scopedCalls.push(ownerRevision + '/' + (params.release ? 'release' : params.watchCode));
  if (params.watchCode === 'OLD1') await oldRequest;
  return {status:'ready'};
}, () => ownerRevision);
const old = scoped.watch({ watchCode: 'OLD1' });
await new Promise(resolve => setImmediate(resolve));
ownerRevision++;
const drained = scoped.release();
finishOld();
await drained;
assert.equal(await old, null);
await scoped.watch({ watchCode:'NEW2' });
await scoped.release();
assert.deepEqual(scopedCalls, ['1/OLD1', '2/NEW2', '2/release']);

let round = 0;
let unblock!: () => void;
const blocked = new Promise<void>((done) => { unblock = done; });
const poller = serialPoll(async () => { round++; await blocked; }, 5);
void poller.refresh();
void poller.refresh();
await new Promise(resolve => setTimeout(resolve, 18));
assert.equal(round, 1, 'no interval pileup');
poller.stop();
unblock();
await new Promise(resolve => setTimeout(resolve, 18));
assert.equal(round, 1, 'no further requests after unmount');
// A withdrawal landing while an old status request is in flight must not revive owner priority.
let finishPool!: () => void;
const slowPool = new Promise<void>((done) => { finishPool = done; });
const shown: number[] = [];
let reads = 0;
const pool = serialPoll(async (isCurrent) => {
  const request = ++reads;
  if (request === 1) await slowPool;
  if (isCurrent()) shown.push(request);
}, 10000);
await Promise.resolve();
pool.invalidate();
pool.invalidate();
assert.equal(reads, 1, 'overlapping writes do not launch concurrent pool reads');
finishPool();
await new Promise(resolve => setTimeout(resolve, 25));
pool.stop();
assert.deepEqual(shown, [2], 'only the fresh pool result is shown');

assert.match(cloudHeadline('idle', null, false, false, null, true), /正在/);
assert.match(cloudHeadline('idle', { status: 'LOGIN_REQUIRED' }, false, false, null, true), /登录/);
assert.match(cloudHeadline('idle', { status: 'AVAILABLE' }, false, false, null, true), /就绪/);
assert.match(cloudHeadline('idle', { status: 'ERROR' }, false, false, null, true), /无法/);
assert.match(cloudHeadline('stopped', { status: 'AVAILABLE' }, false, false, null, true), /已退出/);
assert.match(cloudHeadline('error', { status: 'AVAILABLE' }, true, false, 20, true), /上次|最后/);
assert.doesNotMatch(cloudHeadline('ready', { status: 'IN_USE' }, true, false, 20, false), /live|ready/i);
console.log('cloud selection, match pause, request races and state labels passed');
