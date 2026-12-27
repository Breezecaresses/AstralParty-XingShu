import assert from 'node:assert/strict';
import { mock } from 'node:test';
import type { BridgeConnectionState, BridgeLogEntry } from '../shared/types/index.ts';
import { bridgeRefresh } from '../xs/launcher/tools/bridgeRefresh.ts';

const tick = () => new Promise<void>((done) => setImmediate(done));
const page = Object.assign(new EventTarget(), { hidden: false });
function visible(value: boolean) {
  page.hidden = !value;
  page.dispatchEvent(new Event('visibilitychange'));
}
type Snapshot = BridgeConnectionState | null;
const reads: Array<ReturnType<typeof Promise.withResolvers<Snapshot>>> = [];
const snapshots: Snapshot[] = [];
function read() {
  const request = Promise.withResolvers<Snapshot>();
  reads.push(request);
  return request.promise;
}
const row = (id: string, timestamp: number, direction: 'IN' | 'OUT' = 'OUT', requestId = id): BridgeLogEntry =>
  ({ id, timestamp, direction, messageType: 'TEST_EVENT', rawJson: JSON.stringify({ requestId }), summary: '' });
async function reply(recentMessages: BridgeLogEntry[], pid = 1) {
  reads.at(-1)!.resolve({ gamePid: pid, recentMessages } as BridgeConnectionState);
  await tick();
}
const list = () => snapshots.at(-1)!.recentMessages;

mock.timers.enable({ apis: ['Date', 'setTimeout'], now: 1_000_000 });
try {
  const watch = bridgeRefresh(read, (s) => snapshots.push(s), page);
  mock.timers.tick(4500);
  assert.equal(reads.length, 1, '慢读取不并发');
  visible(false);
  await reply([]);
  mock.timers.tick(15_000);
  assert.equal(reads.length, 1);
  assert.equal(snapshots.length, 0, '后台丢弃迟到的结果');
  visible(true);
  assert.equal(reads.length, 2);
  // 清空或主动刷新淘汰正在读取的旧日志，只追加一次最新读取。
  for (let n = 0; n < 20; n++) watch.refresh();
  await reply([row('old', 1)], 1);
  assert.equal(snapshots.length, 0);
  assert.equal(reads.length, 3);
  const logs = Array.from({ length: 100 }, (_, i) => row(String(i), i));
  await reply(logs, 2);
  const first = list();
  for (let n = 0; n < 20; n++) {
    mock.timers.tick(1500);
    await reply(structuredClone(logs), 3 + n);
    assert.equal(list(), first);
    assert.equal(snapshots.at(-1)?.gamePid, 3 + n, '日志相同时连接信息仍会更新');
  }
  mock.timers.tick(1500);
  const shifted = structuredClone(logs.slice(1));
  shifted[3].rawJson = 'changed';
  shifted.push(row('100', 100));
  await reply(shifted);
  assert.deepEqual(list(), shifted);
  assert.notEqual(list(), first);
  assert.equal(list().filter((r, i) => r === first[i + 1]).length, 98);

  watch.setLive(false);
  const paused = reads.length;
  visible(false);
  visible(true);
  mock.timers.tick(15_000);
  assert.equal(reads.length, paused);
  watch.refresh();
  reads.at(-1)!.reject(Error('unavailable'));
  await tick();
  assert.equal(snapshots.at(-1), null);
  mock.timers.tick(3000);
  assert.equal(reads.length, paused + 1);

  // 自动刷新关闭也能测试。时间相同的旧回执和更早的陌生回执不能用于本次发送。
  const now = Date.now();
  const old = [row('sent', now), row('answer', now + 7, 'IN', 'sent')];
  let took: number | null | undefined;
  const wait = watch.waitForAnswer(now, old, 'mine').then((value) => { took = value; });
  mock.timers.tick(250);
  await reply(old);
  assert.equal(took, undefined);
  mock.timers.tick(250);
  await reply([row('past', now - 20), row('other', now - 2, 'IN', 'past')]);
  assert.equal(took, undefined);
  const ping = (id: string, direction: 'IN' | 'OUT', time: number, eventName: string, requestId: string, message: string) => ({
    ...row(id, time, direction), rawJson: JSON.stringify({ requestId, payload: { eventName, message } }),
  });
  mock.timers.tick(250);
  await reply([
    ping('from-game', 'IN', now + 2, 'PING_TEST', 'game', 'from game'),
    ping('auto-ack', 'OUT', now + 3, 'PING_TEST_ACK', 'game', 'Hub acknowledged: from game'),
  ]);
  assert.equal(took, undefined, '游戏发起的测试和启动器自动回复不属于本次发送');
  mock.timers.tick(250);
  await reply([
    ping('other-sent', 'OUT', now + 1, 'PING_TEST', 'parallel', 'another'),
    ping('other-reply', 'IN', now + 6, 'PING_TEST_ACK', 'parallel', 'ok'),
    ping('next', 'OUT', now + 1, 'PING_TEST', 'next', 'mine'),
    row('foreign', now + 7, 'IN', 'wrong'),
  ]);
  assert.equal(took, undefined);
  mock.timers.tick(250);
  await reply([ping('new', 'IN', now + 39, 'PING_TEST_ACK', 'next', 'ok')]);
  await wait;
  assert.equal(took, 38);
  const hiddenAt = Date.now();
  const inGame = watch.waitForAnswer(hiddenAt, [], 'playing');
  const pending = reads.length;
  visible(false);
  mock.timers.tick(250);
  assert.equal(reads.length, pending + 1, '切回游戏后仍能完成已发起的测试');
  await reply([row('playing', hiddenAt), row('ok', hiddenAt + 17, 'IN', 'playing')]);
  assert.equal(await inGame, 17);
  mock.timers.tick(10_000);
  assert.equal(reads.length, pending + 1, '回执完成后后台不再轮询');
  visible(true);
  const done = reads.length;
  mock.timers.tick(10000);
  assert.equal(reads.length, done);

  // 测试时只有一个读取者。5 秒按墙钟计，不能被卡住的 IPC 拖长。
  watch.setLive(true);
  const timeout = watch.waitForAnswer(Date.now(), [], 'timeout');
  mock.timers.tick(5000);
  assert.equal(await timeout, null);
  assert.equal(reads.length, done + 1);
  await reply([]);
  assert.equal(reads.length, done + 2);
  const leaving = watch.waitForAnswer(Date.now(), [], 'leaving');
  const count = snapshots.length;
  watch.stop();
  assert.equal(await leaving, null);
  await reply(logs);
  visible(false);
  visible(true);
  watch.refresh();
  mock.timers.tick(15_000);
  await tick();
  assert.equal(reads.length, done + 2);
  assert.equal(snapshots.length, count);
  console.log('PASS bridge: serialized IPC, browser visibility, 100 logs x 20 unchanged polls, stale replies and cleanup');
} finally {
  mock.timers.reset();
}
